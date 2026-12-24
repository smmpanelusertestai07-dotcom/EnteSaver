"""Closes the hole in the hood of BLAZE RUNNER (meshy/orange.glb): one triangle of its outer shell was missing on his
left side, about 3 by 4 cm, and the dark lining showed through it like a black mark.

One point and one triangle go in at the end of their lists; everything else in the file stays as it is. The point is a
copy of the shell's own corner there (its place, normal and bones) with a place of its own on the colour map, in the
hood's white cloth: the corner's old place on the map belongs to an orange strap.
Works on the built file, after meshy_fit.py and the paint. A file that is closed already is left alone.

usage: python3 tools/character/meshy_mend.py [GLB ...]           (default: the Unity app's orange.glb; its line in the
                                                                  manifest.json beside it is written too)
       python3 tools/character/meshy_mend.py --check [GLB ...]   exit 1 if the hole is open
"""
import json
import os
import struct
import sys

import numpy as np

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
GLB = os.path.join(ROOT, "Unity", "Assets", "WolfArena", "Resources", "Art", "character", "meshy", "orange.glb")
CORNERS = ((0.1128, 1.5614, 0.0179), (0.1234, 1.5255, 0.0390), (0.1273, 1.5335, 0.0095))   # m: the hole's, the last one gets a point
CLOTH_UV = (0.34101, 0.79027)      # the last corner's place on the colour map, beside the other two corners'
NEAR = 0.0002                      # m
TYPES = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def read(path):
    data = open(path, "rb").read()
    n = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20: 20 + n].decode("utf-8")), data[20 + n + 8:]


def rows(js, blob, i):
    a = js["accessors"][i]
    v = js["bufferViews"][a["bufferView"]]
    w = WIDTH[a["type"]]
    return np.frombuffer(blob, TYPES[a["componentType"]], a["count"] * w, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(a["count"], w)


def write(path, js, tables):
    """The file again: every accessor in a view of its own, in the order they had, each on a multiple of four."""
    blob = b""
    for i, a in enumerate(js["accessors"]):
        if a["bufferView"] != i or a.get("byteOffset"):
            raise SystemExit("not one view an accessor")
        a["count"] = len(tables[i])
        view = js["bufferViews"][i]
        view["byteOffset"], view["byteLength"] = len(blob), tables[i].nbytes
        blob += tables[i].tobytes()
        blob += b"\0" * (-len(blob) % 4)
    js["buffers"][0]["byteLength"] = len(blob)
    text = json.dumps(js, separators=(",", ":")).encode("utf-8")
    text += b" " * (-len(text) % 4)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob)) + struct.pack("<I4s", len(text), b"JSON") + text
                + struct.pack("<I4s", len(blob), b"BIN\0") + blob)


def open_edges(pos, tris):
    """meshy_fit.py open_edges(): the edges that only one triangle has, points at one place being one."""
    _, at = np.unique(np.round(np.asarray(pos, np.float64), 6), axis=0, return_inverse=True)
    t = at.ravel()[tris]
    e = np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), 1)
    return int((np.unique(e, axis=0, return_counts=True)[1] == 1).sum())


def mend(path, check):
    js, blob = read(path)
    prim = js["meshes"][0]["primitives"][0]
    at = prim["attributes"]
    tables = [rows(js, blob, i) for i in range(len(js["accessors"]))]
    pos, tris = tables[at["POSITION"]], tables[prim["indices"]].reshape(-1, 3).astype(np.int64)
    there = [np.where(np.abs(pos - np.array(c)).max(1) < NEAR)[0] for c in CORNERS]
    if any(len(t) == 0 for t in there):
        raise SystemExit("%s: no such corners: another body" % path)
    if any(all(np.isin(there[k], t).any() for k in range(3)) for t in tris):
        print("%s: the hood is closed" % path)
        return 0
    if check:
        print("%s: the hood has its hole" % path)
        return 1
    # the shell's own points there: the two corners share a triangle, the last corner one with the second
    one, two = next((a, b) for t in tris for a in there[0] for b in there[1] if a in t and b in t)
    last = next(c for t in tris for c in there[2] if two in t and c in t)
    for i in at.values():
        tables[i] = np.concatenate([tables[i], tables[i][last: last + 1]])
    uv = tables[at["TEXCOORD_0"]]
    uv[-1] = CLOTH_UV
    new = np.array([[one], [two], [len(pos)]], tables[prim["indices"]].dtype)
    tables[prim["indices"]] = np.concatenate([tables[prim["indices"]], new])
    write(path, js, tables)
    count = len(tables[prim["indices"]]) // 3
    print("%s: the hood is closed: %d triangles, %d points" % (path, count, len(uv)))
    book = os.path.join(os.path.dirname(path), "manifest.json")
    if os.path.exists(book):
        text = open(book, encoding="utf-8").read()
        entry = next(c for c in json.loads(text)["characters"] if c["file"] == os.path.basename(path))
        edges = open_edges(tables[at["POSITION"]], tables[prim["indices"]].reshape(-1, 3).astype(np.int64))
        a = text.index('"file": "%s"' % entry["file"])
        b = text.find('"file"', a + 6)
        part = text[a: b if b > 0 else len(text)]
        for key, now in (("triangles", count), ("vertices", len(uv)), ("open_edges", edges)):
            was = '"%s": %d,' % (key, entry[key])
            if part.count(was) != 1:
                raise SystemExit("%s: %s" % (book, key))
            part = part.replace(was, '"%s": %d,' % (key, now))
        open(book, "w", encoding="utf-8").write(text[:a] + part + (text[b:] if b > 0 else ""))
    return 0


def main(args):
    check = "--check" in args
    return max(mend(p, check) for p in [a for a in args if a != "--check"] or [GLB])


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
