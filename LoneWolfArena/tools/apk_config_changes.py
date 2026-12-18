#!/usr/bin/env python3
"""Lets the game ride out more Android setting changes instead of closing.

Android recreates an activity for every configuration change the activity does not list in
android:configChanges. The engine (Godot 4.7.2) does not survive that: it ends its instance and
the process quits. Seen on a phone: changing the system font size closed the game.
The engine's manifest lists layoutDirection|locale|orientation|keyboardHidden|screenSize|
smallestScreenSize|density|keyboard|navigation|screenLayout|uiMode. This adds the rest an app can
list: mcc|mnc|touchscreen|fontScale|fontWeightAdjustment|colorMode|grammaticalGender. The game
draws nothing differently for any of them (its text has its own sizes; it uses no SIM, gender or
wide-colour resources), so it just keeps running. A recreation no app can opt out of (new resource
overlays, e.g. while Android is still settling a fresh install) still closes it: the engine's
limit, which tools/ci/emulator_test.sh works around at the first launch.

  apk_config_changes.py manifest <AndroidManifest.xml>   text manifest (the Gradle build of the App
                                                         Bundle): edited in place
  apk_config_changes.py apk <in.apk> <out.apk>           compiled manifest in an exported APK: writes
                                                         an UNSIGNED copy; zipalign and sign it after
  apk_config_changes.py check <in.apk>                   prints what the APK lists; exit 1 if short
"""
import re
import struct
import sys
import zipfile
import zlib

ADD = {
    "mcc": 0x0001,
    "mnc": 0x0002,
    "touchscreen": 0x0008,
    "colorMode": 0x4000,
    "grammaticalGender": 0x8000,
    "fontWeightAdjustment": 0x10000000,
    "fontScale": 0x40000000,
}
ADD_MASK = 0
for _bit in ADD.values():
    ADD_MASK |= _bit
CONFIG_CHANGES = 0x0101001F        # android:configChanges
ORIENTATION = 0x0080               # every activity that already handles rotation (the game's) gets the rest
GAME_ACTIVITY = "com.godot.game.GodotApp"

RES_XML = 0x0003
STRING_POOL = 0x0001
RESOURCE_MAP = 0x0180
START_ELEMENT = 0x0102
TYPE_INT_DEC = 0x10
TYPE_INT_HEX = 0x11
TYPE_STRING = 0x03


def _strings(data, off):
    """The string pool at off: a list of str."""
    _type, header_size, _size, count, _styles, flags, strings_start, _styles_start = struct.unpack_from(
        "<HHIIIIII", data, off)
    utf8 = bool(flags & 0x100)
    offsets = struct.unpack_from("<%dI" % count, data, off + header_size)
    base = off + strings_start
    out = []
    for o in offsets:
        p = base + o
        if utf8:
            n = data[p]
            p += 2 if n & 0x80 else 1        # length in characters
            n = data[p]
            if n & 0x80:
                n = ((n & 0x7F) << 8) | data[p + 1]
                p += 2
            else:
                p += 1
            out.append(data[p:p + n].decode("utf-8", "replace"))
        else:
            n = struct.unpack_from("<H", data, p)[0]
            p += 2
            if n & 0x8000:
                n = ((n & 0x7FFF) << 16) | struct.unpack_from("<H", data, p)[0]
                p += 2
            out.append(data[p:p + 2 * n].decode("utf-16-le", "replace"))
    return out


def _config_attrs(data):
    """(element name, android:name value, offset of the typed data, value) of every configChanges."""
    kind, header_size, size = struct.unpack_from("<HHI", data, 0)
    if kind != RES_XML or size > len(data):
        raise ValueError("not a compiled Android XML file")
    strings, res_ids, found = [], [], []
    off = header_size
    while off + 8 <= size:
        kind, h_size, c_size = struct.unpack_from("<HHI", data, off)
        if c_size < 8:
            raise ValueError("broken chunk at %d" % off)
        if kind == STRING_POOL:
            strings = _strings(data, off)
        elif kind == RESOURCE_MAP:
            res_ids = list(struct.unpack_from("<%dI" % ((c_size - h_size) // 4), data, off + h_size))
        elif kind == START_ELEMENT:
            ext = off + h_size
            _ns, name, attr_start, attr_size, attr_count = struct.unpack_from("<IIHHH", data, ext)
            element = strings[name] if name < len(strings) else ""
            label, hit = "", None
            for i in range(attr_count):
                a = ext + attr_start + i * attr_size
                _ans, aname, raw, _vsize, _res0, vtype, value = struct.unpack_from("<IIIHBBI", data, a)
                rid = res_ids[aname] if aname < len(res_ids) else 0
                if rid == 0x01010003:          # android:name
                    if raw != 0xFFFFFFFF and raw < len(strings):
                        label = strings[raw]
                    elif vtype == TYPE_STRING and value < len(strings):
                        label = strings[value]
                elif rid == CONFIG_CHANGES and vtype in (TYPE_INT_DEC, TYPE_INT_HEX):
                    hit = (a + 16, value)
            if hit:
                found.append((element, label, hit[0], hit[1]))
        off += c_size
    return found


def patch_compiled(data):
    """The compiled manifest with the game activity's configChanges widened."""
    out = bytearray(data)
    done = 0
    for element, label, at, value in _config_attrs(data):
        if element == "activity" and value & ORIENTATION:
            struct.pack_into("<I", out, at, value | ADD_MASK)
            print("configChanges of %s: 0x%08x -> 0x%08x" % (label or element, value, value | ADD_MASK))
            done += 1
    if done == 0:
        raise ValueError("no activity with configChanges found in the manifest")
    return bytes(out)


def patch_text(path):
    text = open(path, encoding="utf-8").read()
    acts = [m for m in re.finditer(r"<activity\b[^>]*>", text, re.S) if "configChanges" in m.group(0)]
    if not acts:
        raise ValueError("no activity with configChanges in " + path)
    for m in reversed(acts):
        tag = m.group(0)
        cm = re.search(r'android:configChanges="([^"]*)"', tag)
        have = [v for v in cm.group(1).split("|") if v]
        if "orientation" not in have:
            continue
        new = have + [k for k in ADD if k not in have]
        tag2 = tag[:cm.start(1)] + "|".join(new) + tag[cm.end(1):]
        text = text[:m.start()] + tag2 + text[m.end():]
        print("configChanges: " + "|".join(new))
    open(path, "w", encoding="utf-8").write(text)


def _dos_time(date_time):
    y, mo, d, h, mi, s = date_time
    return (h << 11) | (mi << 5) | (s // 2), ((max(y, 1980) - 1980) << 9) | (mo << 5) | d


def _packed(data, method):
    """(compressed bytes, method): deflated unless the entry was stored (resources.arsc must stay
    uncompressed)."""
    if method == zipfile.ZIP_STORED:
        return data, zipfile.ZIP_STORED
    packer = zlib.compressobj(9, zlib.DEFLATED, -15)
    return packer.compress(data) + packer.flush(), zipfile.ZIP_DEFLATED


def rewrite_apk(src, dst, edits=None, extra=()):
    """A copy of the APK with some entries edited, some added, and without the old signature files.

    edits: {entry name: function(bytes) -> bytes}, by default the manifest's configChanges; an
    edited entry keeps its compression method. extra: (name, bytes) pairs, new entries (deflated)
    after the others. Every other entry keeps its compressed bytes exactly as the export wrote them
    (nothing is compressed again), so the copy differs from the export only in those entries and
    the zip headers, and an update from one to the other stays small."""
    if edits is None:
        edits = {"AndroidManifest.xml": patch_compiled}
    central = []
    with zipfile.ZipFile(src) as zin, open(src, "rb") as f, open(dst, "wb") as out:
        infos = zin.infolist()
        names = {info.filename for info in infos}
        for name in edits:
            if name not in names:
                raise ValueError("the APK has no " + name)
        for name, _data in extra:
            if name in names:
                raise ValueError("the APK already has " + name)

        def put(info, raw, crc, method, size):
            if len(raw) >= 0xFFFFFFFF or size >= 0xFFFFFFFF:
                raise ValueError("entry too large for this tool: " + info.filename)
            flags = info.flag_bits & ~0x08      # the sizes go in the header: no data descriptor
            encoded = info.filename.encode("utf-8" if flags & 0x800 else "cp437")
            dos_t, dos_d = _dos_time(info.date_time)
            offset = out.tell()
            out.write(struct.pack("<4sHHHHHIIIHH", b"PK\x03\x04", info.extract_version, flags, method,
                                  dos_t, dos_d, crc, len(raw), size, len(encoded), 0))
            out.write(encoded)
            out.write(raw)
            central.append(struct.pack("<4sHHHHHHIIIHHHHHII", b"PK\x01\x02",
                                       (info.create_system << 8) | info.create_version, info.extract_version,
                                       flags, method, dos_t, dos_d, crc, len(raw), size, len(encoded), 0, 0, 0,
                                       info.internal_attr, info.external_attr, offset) + encoded)

        for info in infos:
            name = info.filename
            if name.startswith("META-INF/") and (
                    name == "META-INF/MANIFEST.MF" or name.endswith((".SF", ".RSA", ".DSA", ".EC"))):
                continue        # the old JAR signature: the APK is signed again after this
            f.seek(info.header_offset)
            head = f.read(30)
            if head[:4] != b"PK\x03\x04":
                raise ValueError("no local header for " + name)
            name_len, extra_len = struct.unpack("<HH", head[26:30])
            if name in edits:
                data = edits[name](zin.read(name))
                raw, method = _packed(data, info.compress_type)
                crc, size = zlib.crc32(data) & 0xFFFFFFFF, len(data)
            else:
                f.seek(info.header_offset + 30 + name_len + extra_len)
                raw = f.read(info.compress_size)
                crc, method, size = info.CRC, info.compress_type, info.file_size
            put(info, raw, crc, method, size)
        for name, data in extra:
            info = zipfile.ZipInfo(name, infos[0].date_time if infos else (1980, 1, 1, 0, 0, 0))
            info.create_system, info.create_version, info.extract_version = 0, 20, 20
            raw, method = _packed(data, zipfile.ZIP_DEFLATED)
            put(info, raw, zlib.crc32(data) & 0xFFFFFFFF, method, len(data))
        start = out.tell()
        for record in central:
            out.write(record)
        out.write(struct.pack("<4sHHHHIIH", b"PK\x05\x06", 0, 0, len(central), len(central),
                              out.tell() - start, start, 0))
    with zipfile.ZipFile(dst) as z:
        bad = z.testzip()
        if bad:
            raise ValueError("the rewritten APK has a broken entry: " + bad)


def check_apk(path):
    with zipfile.ZipFile(path) as z:
        found = _config_attrs(z.read("AndroidManifest.xml"))
    ok = False
    for element, label, _at, value in found:
        if element == "activity" and value & ORIENTATION:
            missing = [k for k, bit in ADD.items() if not value & bit]
            print("%s configChanges 0x%08x%s" % (label, value, "; missing: " + ", ".join(missing) if missing else ""))
            ok = ok or (label == GAME_ACTIVITY and not missing)
    return ok


def main(argv):
    if len(argv) == 3 and argv[1] == "manifest":
        patch_text(argv[2])
    elif len(argv) == 4 and argv[1] == "apk":
        rewrite_apk(argv[2], argv[3])
    elif len(argv) == 3 and argv[1] == "check":
        return 0 if check_apk(argv[2]) else 1
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
