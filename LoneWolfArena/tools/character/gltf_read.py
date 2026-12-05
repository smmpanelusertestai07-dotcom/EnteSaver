"""Minimal reader for the character's .glb (pure Python + numpy, no Blender): meshes (positions,
normals, UVs, joints, weights, triangles), the skin's bone names and rest positions, and the
embedded images. Used by tools/character/make_wolf_bundle.py to paint textures in UV space."""
import json
import struct

import numpy as np

_CT = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
_NC = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class Glb:
    def __init__(self, path):
        data = open(path, "rb").read()
        magic, _, length = struct.unpack_from("<III", data, 0)
        if magic != 0x46546C67:
            raise ValueError("not a .glb: " + path)
        off = 12
        chunks = []
        while off < length:
            clen, _ = struct.unpack_from("<II", data, off)
            chunks.append(data[off + 8:off + 8 + clen])
            off += 8 + clen
        self.js = json.loads(chunks[0])
        self.bin = chunks[1]

    def accessor(self, i):
        a = self.js["accessors"][i]
        bv = self.js["bufferViews"][a["bufferView"]]
        dt = np.dtype(_CT[a["componentType"]])
        n = _NC[a["type"]]
        start = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        stride = bv.get("byteStride", 0) or dt.itemsize * n
        cnt = a["count"]
        raw = np.frombuffer(self.bin, dtype=np.uint8, count=stride * (cnt - 1) + dt.itemsize * n, offset=start)
        rows = np.lib.stride_tricks.as_strided(raw, shape=(cnt, dt.itemsize * n), strides=(stride, 1)).copy()
        arr = rows.view(dt).reshape(cnt, n)
        if a.get("normalized"):
            arr = arr.astype(np.float32) / np.iinfo(dt).max
        return arr

    def mesh(self, name):
        """{'POSITION', 'NORMAL', 'TEXCOORD_0', 'JOINTS_0', 'WEIGHTS_0', 'indices' (n, 3)} of the first
        primitive of the named mesh (glTF axes: Y up, the character faces +Z, its left on +X)."""
        for m in self.js["meshes"]:
            if m["name"] == name:
                pr = m["primitives"][0]
                d = {k: self.accessor(v) for k, v in pr["attributes"].items()}
                d["indices"] = self.accessor(pr["indices"]).reshape(-1, 3).astype(np.int64)
                return d
        raise KeyError(name)

    def mesh_names(self):
        return [m["name"] for m in self.js["meshes"]]

    def bone_names(self):
        sk = self.js["skins"][0]
        return [self.js["nodes"][j]["name"] for j in sk["joints"]]

    def bone_heads(self):
        """Bone name -> rest (bind) position of its head, from the inverse bind matrices."""
        sk = self.js["skins"][0]
        ibm = self.accessor(sk["inverseBindMatrices"]).reshape(-1, 4, 4)
        out = {}
        for name, m in zip(self.bone_names(), ibm):
            g = np.linalg.inv(m.T)          # glTF matrices are column-major
            out[name] = g[:3, 3].copy()
        return out

    def image(self, name):
        """The bytes of an embedded image by its glTF name (e.g. 'neon_Jacket'), None if absent."""
        for img in self.js.get("images", []):
            if img.get("name") == name and "bufferView" in img:
                bv = self.js["bufferViews"][img["bufferView"]]
                s = bv.get("byteOffset", 0)
                return self.bin[s:s + bv["byteLength"]]
        return None
