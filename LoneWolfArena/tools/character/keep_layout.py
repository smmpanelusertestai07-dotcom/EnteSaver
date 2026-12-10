"""Keeps the committed character.glb's layout (triangle order, and on request UV layout) in a rebuilt
one, so a rebuild differs from the committed file only where the geometry changed.

Why: stage B deletes faces gathered in Python sets (bmesh.ops.delete), and BMesh hands the freed
slots to the faces made after them in that set's order, which follows memory addresses. Two runs of
the same scripts can therefore list a mesh's triangles in another order (Outfit_default_Shorts,
Outfit_wolf_Jacket and Outfit_wolf_Joggers do), and Blender's island packer, fed that order, can lay
NIGHT ALPHA's jacket and hood atlas out differently (its islands moved, the jacket's UVs up to 0.23
apart). Nothing about the shapes changes, but the file does, and so does NIGHT ALPHA's jacket texture:
make_wolf_bundle.py bakes the meshes triangle by triangle into UV space (textures.raster_uv), where
two triangles meet the later one paints their shared edge's texels, and the atlas decides where all
of it goes.

Run after the last step that rewrites the GLB (debrand_shoes.py) and before make_wolf_bundle.py
(which then bakes on the kept layout). Each mesh is compared with the reference's mesh of its name;
its geometry is the same when every vertex attribute but the UVs is byte for byte the reference's and
its triangles are the same ones, each with its corners in the same winding (corners told apart by the
attributes that are the same in both files: with other UVs, the two copies of a vertex on a UV seam
count as one corner, so they may trade places). Then:
- the same UVs, the triangles in another order: the reference's index list goes back (always);
- other UVs: left as built, index list included (a UV change may be meant), unless --only names the
  meshes the rebuild was meant to change and this is not one of them: then the reference's UVs and
  index list go back, and the mesh is the reference's again, byte for byte.
With --only, a mesh outside the list whose geometry changed (or that is new) is an error: the step
exits 1 and writes nothing. Everything is written in place (as long as before: nothing else moves).
Only the meshes are compared: skins, animations, materials and images are the build's.

usage: python3 tools/character/keep_layout.py [--only MESH[,MESH...]] [REFERENCE.glb] [GLB]
  REFERENCE: default the committed file (git show HEAD:./assets/character/character.glb in the game's
  folder); none found: the GLB is left as built. GLB: default assets/character/character.glb.
  Example (only the hair was rebuilt): keep_layout.py --only Hair_Default
"""
import json
import os
import struct
import subprocess
import sys
from collections import Counter

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
GLB = os.path.join(ROOT, "assets", "character", "character.glb")
COMP_SIZE = {5120: 1, 5121: 1, 5122: 2, 5123: 2, 5125: 4, 5126: 4}
INDEX_FMT = {5121: "B", 5123: "H", 5125: "I"}
NCOMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT2": 4, "MAT3": 9, "MAT4": 16}
TRIANGLES = 4


def parse(data):
    """(json, offset of the BIN chunk's data in data) of a GLB file's bytes."""
    magic, _version, length = struct.unpack_from("<III", data, 0)
    if magic != 0x46546C67:
        raise ValueError("not a GLB file")
    off = 12
    js, bin_off = None, None
    while off < length:
        clen, ctype = struct.unpack_from("<II", data, off)
        if ctype == 0x4E4F534A:
            js = json.loads(bytes(data[off + 8: off + 8 + clen]).decode("utf-8"))
        elif ctype == 0x004E4942:
            bin_off = off + 8
        off += 8 + clen
    if js is None or bin_off is None or len(js.get("buffers", [])) != 1:
        raise ValueError("expected a JSON chunk and one BIN buffer")
    return js, bin_off


class Glb:
    def __init__(self, data):
        self.data = data
        self.js, self.bin_off = parse(data)

    def acc(self, idx):
        return self.js["accessors"][idx]

    def raw(self, idx):
        """An accessor's elements as bytes (packed, whatever the view's stride) and where they start in
        the file when they lie packed there (else None); (None, None) for a sparse accessor."""
        a = self.acc(idx)
        if "sparse" in a or "bufferView" not in a:
            return None, None
        bv = self.js["bufferViews"][a["bufferView"]]
        size = COMP_SIZE[a["componentType"]] * NCOMP[a["type"]]
        start = self.bin_off + bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        stride = bv.get("byteStride", size)
        if stride == size:
            return bytes(self.data[start:start + size * a["count"]]), start
        return b"".join(bytes(self.data[start + i * stride:start + i * stride + size]) for i in range(a["count"])), None

    def corners(self, p, atts):
        """For each vertex of primitive p, the first vertex with the same bytes in every attribute of
        atts: the corners a triangle is told apart by (the two copies of a vertex on a UV seam are one
        corner when the UVs are left out)."""
        cols = []
        for att in atts:
            a = self.acc(p["attributes"][att])
            size = COMP_SIZE[a["componentType"]] * NCOMP[a["type"]]
            raw = self.raw(p["attributes"][att])[0]
            cols.append([raw[i * size:(i + 1) * size] for i in range(a["count"])])
        first = {}
        return [first.setdefault(key, i) for i, key in enumerate(zip(*cols))]

    def triangles(self, idx, corner):
        """The triangles of an index accessor as corners, each rotated to start at its smallest."""
        a = self.acc(idx)
        ix = struct.unpack("<%d%s" % (a["count"], INDEX_FMT[a["componentType"]]), self.raw(idx)[0])
        out = Counter()
        for k in range(0, len(ix) - 2, 3):
            t = (corner[ix[k]], corner[ix[k + 1]], corner[ix[k + 2]])
            r = t.index(min(t))
            out[t[r:] + t[:r]] += 1
        return out


def same_format(a, b):
    return (a["count"], a["type"], a["componentType"], a.get("normalized", False)) == \
        (b["count"], b["type"], b["componentType"], b.get("normalized", False))


def compare(new, ref, p, q):
    """Primitive p of new against q of ref: None when the geometry differs, else (whether its UVs
    moved, what puts the reference's layout back: [(offset in new, the reference's bytes)], its UVs
    when they moved and its index list)."""
    if p.get("mode", TRIANGLES) != TRIANGLES or q.get("mode", TRIANGLES) != TRIANGLES:
        return None
    if sorted(p["attributes"]) != sorted(q["attributes"]) or "indices" not in p or "indices" not in q:
        return None
    moved, kept = [], []
    for att in sorted(p["attributes"]):
        ia, ib = p["attributes"][att], q["attributes"][att]
        if not same_format(new.acc(ia), ref.acc(ib)):
            return None
        (va, at), (vb, _) = new.raw(ia), ref.raw(ib)
        if va is None or vb is None:
            return None
        if va == vb:
            kept.append(att)
        elif att.startswith("TEXCOORD_") and at is not None:
            moved.append((at, vb))
        else:
            return None
    ia, ib = p["indices"], q["indices"]
    a, b = new.acc(ia), ref.acc(ib)
    if (a["count"], a["componentType"]) != (b["count"], b["componentType"]) or a["componentType"] not in INDEX_FMT:
        return None
    (va, at), (vb, _) = new.raw(ia), ref.raw(ib)
    if va is None or vb is None or at is None:
        return None
    # (kept: the same bytes in both files, so one corner list serves both)
    corner = new.corners(p, kept)
    if new.triangles(ia, corner) != ref.triangles(ib, corner):
        return None
    return bool(moved), moved + ([(at, vb)] if va != vb else [])


def reference_bytes(arg):
    if arg:
        with open(arg, "rb") as f:
            return f.read(), arg
    try:
        out = subprocess.run(["git", "-C", ROOT, "show", "HEAD:./assets/character/character.glb"],
                             capture_output=True, check=True).stdout
        return out, "the committed character.glb (HEAD)"
    except (OSError, subprocess.CalledProcessError):
        return None, None


def main():
    args = sys.argv[1:]
    only = None
    if "--only" in args:
        k = args.index("--only")
        only = set(n for n in args[k + 1].split(",") if n)
        del args[k:k + 2]
    ref_data, ref_name = reference_bytes(args[0] if args else "")
    path = args[1] if len(args) > 1 else GLB
    if ref_data is None:
        print("keep_layout: no committed character.glb to follow: the layout is left as built")
        return 0
    with open(path, "rb") as f:
        new = Glb(bytearray(f.read()))
    ref = Glb(ref_data)
    ref_meshes = {m.get("name"): m for m in ref.js["meshes"]}
    order, uvs, same, own_uv, changed, wrong = [], [], [], [], [], []
    writes = []
    for m in new.js["meshes"]:
        name = m.get("name")
        r = ref_meshes.get(name)
        found = None
        if r is not None and len(r["primitives"]) == len(m["primitives"]):
            found = [compare(new, ref, p, q) for p, q in zip(m["primitives"], r["primitives"])]
            if None in found:
                found = None
        if found is None:
            changed.append(name)
            if only is not None and name not in only:
                wrong.append(name)
            continue
        uv_moved = any(f[0] for f in found)
        back = [w for f in found for w in f[1]]
        if uv_moved and (only is None or name in only):
            # its own UVs: its index list stays too (a seam's two copies of a vertex may have traded
            # places with the UVs, and the reference's list would join the wrong ones)
            own_uv.append(name)
            continue
        if not back:
            same.append(name)
            continue
        writes += back
        (uvs if uv_moved else order).append(name)
    print("keep_layout: following %s%s" % (ref_name, "; only %s meant to change" % ", ".join(sorted(only)) if only else ""))
    print("  the reference's triangle order given back (%d): %s" % (len(order), ", ".join(order) or "-"))
    print("  the reference's UV layout and triangle order given back (%d): %s" % (len(uvs), ", ".join(uvs) or "-"))
    print("  as in the reference already (%d)" % len(same))
    print("  same geometry, UV layout of its own, left as built (%d): %s" % (len(own_uv), ", ".join(own_uv) or "-"))
    print("  geometry changed or new, left as built (%d): %s" % (len(changed), ", ".join(changed) or "-"))
    if wrong:
        print("keep_layout: FAILED: %s changed, but the rebuild was meant to change only %s; nothing written"
              % (", ".join(wrong), ", ".join(sorted(only))))
        return 1
    if writes:
        for at, raw in writes:
            new.data[at:at + len(raw)] = raw
        with open(path, "wb") as f:
            f.write(new.data)
    return 0


if __name__ == "__main__":
    sys.exit(main())
