#!/usr/bin/env python3
"""Keeps every game file on the phone: no cloud backup and no transfer to another phone.

The presets' user_data_backup/allow=false gives the manifest android:allowBackup="false". That stops
Android's cloud backup, but from Android 12 on it no longer stops a device-to-device transfer (a new
phone copying the old one's apps together with their files) for an app that targets Android 12 or
later, as the game does. So <application> also gets
  android:fullBackupContent="@xml/wa_backup_rules"              read by Android 6 to 11
  android:dataExtractionRules="@xml/wa_data_extraction_rules"   read by Android 12 and later, for
                                                                cloud backup, device transfer and
                                                                (Android 16 QPR2 on) the transfer to
                                                                another platform's phone
and both files exclude every place an app can keep files (DOMAINS). The last section has no
<platform-specific-params>: that element is what makes an app part of such a transfer. Older
versions skip it. The Unity build carries the same two files.

  apk_backup_rules.py gradle <build dir>       the Gradle build of the App Bundle (android/build):
                                               writes res/xml/<rules>.xml and adds the two
                                               attributes to src/main/AndroidManifest.xml
  apk_backup_rules.py apk <in.apk> <out.apk>   an exported APK (no Gradle): adds the compiled rule
                                               files, their two entries in resources.arsc and the
                                               two attributes to the compiled manifest; writes an
                                               UNSIGNED copy: zipalign and sign it after
  apk_backup_rules.py check <in.apk>           exit 1 unless the APK's manifest points at both rule
                                               files and they exclude every domain
"""
import os
import re
import struct
import sys
import zipfile

sys.dont_write_bytecode = True       # no __pycache__ left in tools/ by a build
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from apk_config_changes import rewrite_apk  # noqa: E402  (the same zip rewrite as configChanges)

DOMAINS = ("root", "file", "database", "sharedpref", "external",
           "device_root", "device_file", "device_database", "device_sharedpref")
BACKUP_RULES = "wa_backup_rules"
EXTRACTION_RULES = "wa_data_extraction_rules"


def _excludes():
    return [("exclude", [("domain", d), ("path", ".")], []) for d in DOMAINS]


# Each file as (tag, [(attribute, value)], [children]).
RULES = {
    BACKUP_RULES: ("full-backup-content", [], _excludes()),
    EXTRACTION_RULES: ("data-extraction-rules", [], [
        ("cloud-backup", [], _excludes()),
        ("device-transfer", [], _excludes()),
        ("cross-platform-transfer", [("platform", "ios")], _excludes()),
    ]),
}
FULL_BACKUP_CONTENT = 0x010104EB    # android:fullBackupContent
DATA_EXTRACTION_RULES = 0x0101063E  # android:dataExtractionRules
ATTRS = ((FULL_BACKUP_CONTENT, "fullBackupContent", BACKUP_RULES),
         (DATA_EXTRACTION_RULES, "dataExtractionRules", EXTRACTION_RULES))
ANDROID_NS = "http://schemas.android.com/apk/res/android"

STRING_POOL = 0x0001
RES_TABLE = 0x0002
RES_XML = 0x0003
NS_START, NS_END, ELEMENT_START, ELEMENT_END, CDATA = 0x0100, 0x0101, 0x0102, 0x0103, 0x0104
RESOURCE_MAP = 0x0180
PACKAGE, TYPE, TYPE_SPEC = 0x0200, 0x0201, 0x0202
NONE = 0xFFFFFFFF
TYPE_REFERENCE = 0x01
TYPE_STRING = 0x03
UTF8_FLAG = 0x100


# ---- the rule files ---------------------------------------------------------------------------

def _rules_lines(name):
    """[(line text, node)] of one rule file as text; node is (tag, attrs, depth, opens) or None."""
    out = [('<?xml version="1.0" encoding="utf-8"?>', None),
           ("<!-- Written by tools/apk_backup_rules.py: no game file leaves the phone. -->", None)]

    def walk(node, depth):
        tag, attrs, kids = node
        text = "    " * depth + "<" + tag + "".join(' %s="%s"' % kv for kv in attrs)
        if kids:
            out.append((text + ">", (tag, attrs, depth, True)))
            for kid in kids:
                walk(kid, depth + 1)
            out.append(("    " * depth + "</%s>" % tag, (tag, attrs, depth, False)))
        else:
            out.append((text + " />", (tag, attrs, depth, None)))
    walk(RULES[name], 0)
    return out


def rules_text(name):
    """One rule file as XML text (the Gradle build compiles it)."""
    return "\n".join(line for line, _node in _rules_lines(name)) + "\n"


def _len8(n):
    if n < 0x80:
        return bytes([n])
    if n < 0x8000:
        return bytes([0x80 | (n >> 8), n & 0xFF])
    raise ValueError("string too long for a string pool")


def _pool_bytes(strings, utf8):
    """A string pool chunk (no styles) holding strings in this order."""
    data = bytearray()
    offsets = []
    for s in strings:
        offsets.append(len(data))
        u16 = s.encode("utf-16-le")
        if utf8:
            b = s.encode("utf-8")
            data += _len8(len(u16) // 2) + _len8(len(b)) + b + b"\0"
        else:
            n = len(u16) // 2
            data += (struct.pack("<H", n) if n < 0x8000 else struct.pack("<HH", 0x8000 | (n >> 16), n & 0xFFFF))
            data += u16 + b"\0\0"
    while len(data) % 4:
        data.append(0)
    start = 28 + 4 * len(strings)
    return (struct.pack("<HHIIIIII", STRING_POOL, 28, start + len(data), len(strings), 0,
                        UTF8_FLAG if utf8 else 0, start, 0)
            + struct.pack("<%dI" % len(strings), *offsets) + bytes(data))


def _read_pool(data, off):
    """(strings, utf8) of the string pool chunk at off."""
    _kind, header_size, size, count, styles, flags, start, _styles_start = struct.unpack_from(
        "<HHIIIIII", data, off)
    if styles:
        raise ValueError("a string pool with styles: not handled")
    utf8 = bool(flags & UTF8_FLAG)
    offsets = struct.unpack_from("<%dI" % count, data, off + header_size)
    out = []
    for o in offsets:
        p = off + start + o
        if utf8:
            p += 2 if data[p] & 0x80 else 1                 # length in UTF-16 units
            n = data[p]
            if n & 0x80:
                n = ((n & 0x7F) << 8) | data[p + 1]
                p += 2
            else:
                p += 1
            out.append(data[p:p + n].decode("utf-8"))
        else:
            n = struct.unpack_from("<H", data, p)[0]
            p += 2
            if n & 0x8000:
                n = ((n & 0x7FFF) << 16) | struct.unpack_from("<H", data, p)[0]
                p += 2
            out.append(data[p:p + 2 * n].decode("utf-16-le"))
        if p > off + size:
            raise ValueError("a string runs past its pool")
    return out, utf8


def _chunks(data, start, end):
    off = start
    while off < end:
        kind, header_size, size = struct.unpack_from("<HHI", data, off)
        if size < 8 or header_size > size or off + size > end:
            raise ValueError("broken chunk at %d" % off)
        yield kind, header_size, off, size
        off += size


def _xml_bytes(strings, utf8, ids, nodes):
    body = (_pool_bytes(strings, utf8)
            + struct.pack("<HHI", RESOURCE_MAP, 8, 8 + 4 * len(ids)) + struct.pack("<%dI" % len(ids), *ids)
            + b"".join(bytes(n) for n in nodes))
    return struct.pack("<HHI", RES_XML, 8, 8 + len(body)) + body


def rules_axml(name):
    """One rule file compiled as Android binary XML (what aapt2 would put in an APK)."""
    strings = []

    def ref(s):
        if s not in strings:
            strings.append(s)
        return strings.index(s)
    nodes = []
    for line, (text, node) in enumerate(_rules_lines(name), 1):
        if node is None:
            continue
        tag, attrs, _depth, opens = node
        if opens is not False:
            body = struct.pack("<IIHHHHHH", NONE, ref(tag), 20, 20, len(attrs), 0, 0, 0)
            for key, value in sorted(attrs):     # no namespace and no resource id: sorted by name
                body += struct.pack("<IIIHBBI", NONE, ref(key), ref(value), 8, 0, TYPE_STRING, ref(value))
            nodes.append(struct.pack("<HHIII", ELEMENT_START, 16, 16 + len(body), line, NONE) + body)
        if opens is not True:
            nodes.append(struct.pack("<HHIIIII", ELEMENT_END, 16, 24, line, NONE, NONE, ref(tag)))
    return _xml_bytes(strings, True, [], nodes)


# ---- compiled XML -----------------------------------------------------------------------------

def _xml_parts(data):
    """(strings, utf8, resource ids, [node chunks as bytearray]) of a compiled XML file."""
    kind, header_size, size = struct.unpack_from("<HHI", data, 0)
    if kind != RES_XML or size != len(data):
        raise ValueError("not a compiled Android XML file")
    strings, utf8, ids, nodes = None, False, [], []
    for kind, chunk_header, off, chunk_size in _chunks(data, header_size, size):
        if kind == STRING_POOL and strings is None:
            strings, utf8 = _read_pool(data, off)
        elif kind == RESOURCE_MAP and not ids:
            ids = list(struct.unpack_from("<%dI" % ((chunk_size - chunk_header) // 4), data, off + chunk_header))
        elif kind in (NS_START, NS_END, ELEMENT_START, ELEMENT_END, CDATA) and strings is not None:
            nodes.append(bytearray(data[off:off + chunk_size]))
        else:
            raise ValueError("unexpected chunk 0x%04x at %d" % (kind, off))
    if strings is None or len(ids) > len(strings):
        raise ValueError("a compiled XML file without a matching string pool")
    return strings, utf8, ids, nodes


def _remap(node, fix):
    """Passes every string reference of one XML node chunk through fix(index) -> index."""
    kind, header_size, _size = struct.unpack_from("<HHI", node, 0)

    def ref(at):
        value = struct.unpack_from("<I", node, at)[0]
        if value != NONE:
            struct.pack_into("<I", node, at, fix(value))
    ref(12)                                       # the node's comment
    ext = header_size
    if kind in (NS_START, NS_END, ELEMENT_END):
        ref(ext)                                  # prefix / namespace
        ref(ext + 4)                              # uri / name
    elif kind == CDATA:
        ref(ext)
        if node[ext + 7] == TYPE_STRING:
            ref(ext + 8)
    elif kind == ELEMENT_START:
        ref(ext)
        ref(ext + 4)
        start, size, count = struct.unpack_from("<HHH", node, ext + 8)
        for i in range(count):
            a = ext + start + i * size
            ref(a)                                # namespace
            ref(a + 4)                            # name
            ref(a + 8)                            # raw value
            if node[a + 15] == TYPE_STRING:
                ref(a + 16)


def _attrs(node):
    """[(namespace, name, raw value, type, data)] of an element start chunk."""
    header_size = struct.unpack_from("<H", node, 2)[0]
    start, size, count = struct.unpack_from("<HHH", node, header_size + 8)
    out = []
    for i in range(count):
        ns, name, raw, _vsize, _res0, vtype, value = struct.unpack_from(
            "<IIIHBBI", node, header_size + start + i * size)
        out.append((ns, name, raw, vtype, value))
    return out


def xml_tree(data):
    """A compiled XML file as nested (tag, {attribute: (resource id, raw string, type, data)}, children).

    An attribute is keyed by its name, or by its resource id when it has one."""
    strings, _utf8, ids, nodes = _xml_parts(data)
    top = ("", {}, [])
    stack = [top]
    for node in nodes:
        kind, header_size, _size = struct.unpack_from("<HHI", node, 0)
        if kind == ELEMENT_START:
            name = struct.unpack_from("<I", node, header_size + 4)[0]
            attrs = {}
            for _ns, aname, raw, vtype, value in _attrs(node):
                rid = ids[aname] if aname < len(ids) else 0
                attrs[rid or strings[aname]] = (rid, None if raw == NONE else strings[raw], vtype, value)
            element = (strings[name], attrs, [])
            stack[-1][2].append(element)
            stack.append(element)
        elif kind == ELEMENT_END:
            stack.pop()
    if len(top[2]) != 1:
        raise ValueError("a compiled XML file without one root element")
    return top[2][0]


def patch_manifest(data, refs):
    """The compiled manifest with <application> pointing at the rule files.

    refs: {attribute resource id: resource id of its rule file}. The attribute names go in at the end
    of the strings that have a resource id (the resource map), every later string reference moves
    up, and the attributes keep the order Android reads them in: by resource id."""
    strings, utf8, ids, nodes = _xml_parts(data)
    mapped = len(ids)
    names, added, added_ids = {}, [], []
    for rid, name, _file in ATTRS:
        if rid in ids:
            names[rid] = ids.index(rid)
        else:
            names[rid] = mapped + len(added)
            added.append(name)
            added_ids.append(rid)
    if added:
        shift = len(added)
        for node in nodes:
            _remap(node, lambda i: i + shift if i >= mapped else i)
        strings = strings[:mapped] + added + strings[mapped:]
        ids = ids + added_ids
    if ANDROID_NS not in strings:
        raise ValueError("the manifest has no android namespace")
    android = strings.index(ANDROID_NS)
    found, depth = [], 0
    for node in nodes:
        kind, header_size, _size = struct.unpack_from("<HHI", node, 0)
        if kind == ELEMENT_START:
            depth += 1
            name = struct.unpack_from("<I", node, header_size + 4)[0]
            if depth == 2 and strings[name] == "application":
                found.append(node)
        elif kind == ELEMENT_END:
            depth -= 1
    if len(found) != 1:
        raise ValueError("expected one <application> in the manifest, found %d" % len(found))
    node = found[0]
    header_size = struct.unpack_from("<H", node, 2)[0]
    ext = header_size
    start, size, count, id_at, class_at, style_at = struct.unpack_from("<HHHHHH", node, ext + 8)
    if start != 20 or size != 20 or len(node) != ext + start + size * count:
        raise ValueError("an <application> with an unexpected attribute layout")
    attrs = [bytes(node[ext + start + i * size:ext + start + (i + 1) * size]) for i in range(count)]

    def rid_of(attr):
        name = struct.unpack_from("<I", attr, 4)[0]
        return ids[name] if name < len(ids) else 0
    for rid, _name, _file in ATTRS:
        have = [rid_of(a) for a in attrs]
        if rid in have:
            raise ValueError("<application> already sets attribute 0x%08x: check it by hand" % rid)
        at = next((i for i, h in enumerate(have) if h == 0 or h > rid), len(attrs))
        attrs.insert(at, struct.pack("<IIIHBBI", android, names[rid], NONE, 8, 0, TYPE_REFERENCE, refs[rid]))
        id_at, class_at, style_at = [v + 1 if v > at else v for v in (id_at, class_at, style_at)]
    have = [rid_of(a) for a in attrs]
    with_id = [h for h in have if h]
    if with_id != sorted(with_id) or len(set(with_id)) != len(with_id) or have[:len(with_id)] != with_id:
        raise ValueError("<application>'s attributes are not in resource id order")
    new = bytearray(node[:ext + start]) + b"".join(attrs)
    struct.pack_into("<I", new, 4, len(new))
    struct.pack_into("<HHHHHH", new, ext + 8, start, size, len(attrs), id_at, class_at, style_at)
    nodes[nodes.index(node)] = new
    return _xml_bytes(strings, utf8, ids, nodes)


# ---- resources.arsc ---------------------------------------------------------------------------

def _table(data):
    """(global pool (strings, utf8), package header bytearray, [package children as [kind, bytes]])."""
    kind, header_size, size, packages = struct.unpack_from("<HHII", data, 0)
    if kind != RES_TABLE or size != len(data) or packages != 1 or header_size != 12:
        raise ValueError("not a resource table with one package")
    pool = package = None
    for kind, chunk_header, off, chunk_size in _chunks(data, header_size, size):
        if kind == STRING_POOL and pool is None:
            pool = _read_pool(data, off)
        elif kind == PACKAGE and package is None:
            package = (chunk_header, off, chunk_size)
        else:
            raise ValueError("unexpected chunk 0x%04x in resources.arsc" % kind)
    if pool is None or package is None:
        raise ValueError("resources.arsc without its string pool or package")
    chunk_header, off, chunk_size = package
    head = bytearray(data[off:off + chunk_header])
    if chunk_header < 288 or struct.unpack_from("<I", head, 8)[0] != 0x7F or struct.unpack_from("<I", head, 284)[0]:
        raise ValueError("not the app's own package (0x7f)")
    type_at, _last_type, key_at, _last_key = struct.unpack_from("<IIII", head, 268)
    children = []
    for kind, _h, c_off, c_size in _chunks(data, off + chunk_header, off + chunk_size):
        rel = c_off - off
        children.append(["types" if rel == type_at else "keys" if rel == key_at else kind,
                         bytearray(data[c_off:c_off + c_size])])
    if [c[0] for c in children].count("types") != 1 or [c[0] for c in children].count("keys") != 1:
        raise ValueError("resources.arsc's package without its type and key strings")
    return pool, head, children


def _xml_type(children):
    """(type id, its type spec chunk, its one type chunk) of the "xml" resources."""
    types, _ = _read_pool(next(c[1] for c in children if c[0] == "types"), 0)
    if "xml" not in types:
        raise ValueError("resources.arsc has no xml resources")
    tid = types.index("xml") + 1
    specs = [c for c in children if c[0] == TYPE_SPEC and c[1][8] == tid]
    chunks = [c for c in children if c[0] == TYPE and c[1][8] == tid]
    if len(specs) != 1 or len(chunks) != 1:
        raise ValueError("expected one xml type spec and one xml type chunk, found %d and %d"
                         % (len(specs), len(chunks)))
    chunk = chunks[0][1]
    header_size = struct.unpack_from("<H", chunk, 2)[0]
    flags, count, entries_at = chunk[9], struct.unpack_from("<I", chunk, 12)[0], struct.unpack_from("<I", chunk, 16)[0]
    if flags:
        raise ValueError("xml resources with sparse or 16-bit entry offsets (flags 0x%x): not handled" % flags)
    if any(chunk[24:header_size]) or entries_at < header_size + 4 * count:
        raise ValueError("the xml resources are not one plain default configuration")
    if count != struct.unpack_from("<I", specs[0][1], 12)[0]:
        raise ValueError("the xml type and its spec count different entries")
    return tid, specs[0], chunks[0]


def xml_files(data):
    """{resource id: file path} of the xml resources in resources.arsc."""
    (strings, _utf8), _head, children = _table(data)
    keys, _ = _read_pool(next(c[1] for c in children if c[0] == "keys"), 0)
    tid, _spec, (_kind, chunk) = _xml_type(children)
    header_size = struct.unpack_from("<H", chunk, 2)[0]
    count, entries_at = struct.unpack_from("<II", chunk, 12)
    out = {}
    for i, o in enumerate(struct.unpack_from("<%dI" % count, chunk, header_size)):
        if o == NONE:
            continue
        size, flags, key = struct.unpack_from("<HHI", chunk, entries_at + o)
        if flags & 0x0008:                                 # a compact entry: key, type and value in 8 bytes
            key, vtype, value = size, flags >> 8, key
        elif flags & 0x0001:                               # a complex (bag) entry is no file
            continue
        else:
            _vsize, _res0, vtype, value = struct.unpack_from("<HBBI", chunk, entries_at + o + size)
        if key >= len(keys):
            continue
        if vtype == TYPE_STRING and value < len(strings):
            out[0x7F000000 | (tid << 16) | i] = strings[value]
    return out


def patch_arsc(data, files):
    """(resources.arsc with one more xml resource per (name, path) in files, {name: resource id})."""
    (strings, utf8), head, children = _table(data)
    for name, path in files:
        if path in strings:
            raise ValueError("resources.arsc already names " + path)
    values = {}
    for name, path in files:
        values[name] = len(strings)
        strings.append(path)
    key_chunk = next(c for c in children if c[0] == "keys")
    keys, keys_utf8 = _read_pool(key_chunk[1], 0)
    old_keys = len(keys)
    for name, _path in files:
        if name not in keys:
            keys.append(name)
    key_chunk[1] = bytearray(_pool_bytes(keys, keys_utf8))
    tid, spec, chunk = _xml_type(children)
    count = struct.unpack_from("<I", spec[1], 12)[0]
    spec_header = struct.unpack_from("<H", spec[1], 2)[0]
    spec[1] = spec[1][:spec_header + 4 * count] + bytearray(4 * len(files))
    struct.pack_into("<I", spec[1], 4, len(spec[1]))
    struct.pack_into("<I", spec[1], 12, count + len(files))
    old = chunk[1]
    header_size = struct.unpack_from("<H", old, 2)[0]
    entries_at = struct.unpack_from("<I", old, 16)[0]
    offsets = list(struct.unpack_from("<%dI" % count, old, header_size))
    entries = bytearray(old[entries_at:])
    if len(entries) % 4:
        raise ValueError("xml entries not 4-byte aligned")
    ids = {}
    for name, _path in files:
        ids[name] = 0x7F000000 | (tid << 16) | len(offsets)
        offsets.append(len(entries))
        entries += struct.pack("<HHI", 8, 0, keys.index(name)) + struct.pack("<HBBI", 8, 0, TYPE_STRING, values[name])
    new = bytearray(old[:header_size]) + struct.pack("<%dI" % len(offsets), *offsets) + entries
    struct.pack_into("<I", new, 4, len(new))
    struct.pack_into("<II", new, 12, len(offsets), header_size + 4 * len(offsets))
    chunk[1] = new
    body = bytearray()
    for kind, chunk_bytes in children:
        if kind == "types":
            struct.pack_into("<I", head, 268, len(head) + len(body))
        elif kind == "keys":
            struct.pack_into("<I", head, 276, len(head) + len(body))
        body += chunk_bytes
    if struct.unpack_from("<I", head, 280)[0] == old_keys:       # lastPublicKey: every key
        struct.pack_into("<I", head, 280, len(keys))
    struct.pack_into("<I", head, 4, len(head) + len(body))
    rest = _pool_bytes(strings, utf8) + bytes(head) + bytes(body)
    return struct.pack("<HHII", RES_TABLE, 12, 12 + len(rest), 1) + rest, ids


# ---- the three ways in ------------------------------------------------------------------------

def patch_apk(src, dst):
    files = [(name, "res/xml/%s.xml" % name) for _rid, _attr, name in ATTRS]
    with zipfile.ZipFile(src) as z:
        arsc, ids = patch_arsc(z.read("resources.arsc"), files)
        manifest = patch_manifest(z.read("AndroidManifest.xml"), {rid: ids[name] for rid, _attr, name in ATTRS})
    rewrite_apk(src, dst, {"resources.arsc": lambda _old: arsc, "AndroidManifest.xml": lambda _old: manifest},
                [(path, rules_axml(name)) for name, path in files])
    for _rid, attr, name in ATTRS:
        print("android:%s -> @0x%08x (res/xml/%s.xml)" % (attr, ids[name], name))


def rules_problems(tree, name):
    """What differs between a parsed rule file and RULES[name] (an empty list when nothing does)."""
    def norm(node):
        tag, attrs, kids = node
        return (tag, sorted(attrs), [norm(k) for k in kids])

    def norm_tree(node):
        tag, attrs, kids = node
        return (tag, sorted((k, v[1]) for k, v in attrs.items()), [norm_tree(k) for k in kids])
    return [] if norm_tree(tree) == norm(RULES[name]) else ["%s is not the rule file this tool writes" % name]


def check_apk(path):
    """Problems of an APK's backup rules (an empty list when it keeps every file on the phone)."""
    problems = []
    with zipfile.ZipFile(path) as z:
        tag, attrs, kids = xml_tree(z.read("AndroidManifest.xml"))
        apps = [k for k in kids if k[0] == "application"]
        if tag != "manifest" or len(apps) != 1:
            return ["no <application> in the manifest"]
        app = apps[0][1]
        allow = app.get(0x01010280)
        if allow is None or allow[3] != 0:
            problems.append("android:allowBackup is not false")
        files = xml_files(z.read("resources.arsc"))
        for rid, attr, name in ATTRS:
            value = app.get(rid)
            if value is None or value[2] != TYPE_REFERENCE:
                problems.append("android:%s is missing" % attr)
                continue
            target = files.get(value[3])
            if target is None or target not in z.namelist():
                problems.append("android:%s points at no xml file (@0x%08x)" % (attr, value[3]))
                continue
            problems += rules_problems(xml_tree(z.read(target)), name)
            print("android:%s -> %s" % (attr, target))
    return problems


def patch_gradle(build_dir):
    folder = os.path.join(build_dir, "res", "xml")
    os.makedirs(folder, exist_ok=True)
    for _rid, _attr, name in ATTRS:
        with open(os.path.join(folder, name + ".xml"), "w", encoding="utf-8") as f:
            f.write(rules_text(name))
    path = os.path.join(build_dir, "src", "main", "AndroidManifest.xml")
    text = open(path, encoding="utf-8").read()
    found = list(re.finditer(r"<application\b", text))
    if len(found) != 1:
        raise ValueError("expected one <application> in " + path)
    end = text.index(">", found[0].end())
    for _rid, attr, _name in ATTRS:
        if "android:%s=" % attr in text[found[0].start():end]:
            raise ValueError("<application> already sets android:%s: check it by hand" % attr)
    add = "".join('\n        android:%s="@xml/%s"' % (attr, name) for _rid, attr, name in ATTRS)
    text = text[:found[0].end()] + add + text[found[0].end():]
    with open(path, "w", encoding="utf-8") as f:
        f.write(text)
    print("backup rules: %s and res/xml/{%s}.xml" % (path, ",".join(n for _r, _a, n in ATTRS)))


def main(argv):
    if len(argv) == 3 and argv[1] == "gradle":
        patch_gradle(argv[2])
    elif len(argv) == 4 and argv[1] == "apk":
        patch_apk(argv[2], argv[3])
    elif len(argv) == 3 and argv[1] == "check":
        problems = check_apk(argv[2])
        for p in problems:
            print("ERROR: " + p)
        return 1 if problems else 0
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
