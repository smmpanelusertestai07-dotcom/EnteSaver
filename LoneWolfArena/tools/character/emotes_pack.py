"""The emotes' keys for the app, from the GLB emotes.py exports: one small file the game reads itself
(Core.Rules/Character/EmoteMoves.cs), 53 bones, no clip of the engine's own, nothing to import.

  python3 tools/character/emotes_pack.py X.glb Unity/Assets/WolfArena/Resources/Art/character/emotes.bytes

emotes.py calls pack() itself after its export. The file (little endian):
  "EMOT", version 1, how many bones, how many clips, pictures a second
  a bone:  its parent (255: none), its place in the parent at rest (3 floats), its name (length, letters)
  a clip:  its name, how many pictures (u16), the hips' place in each picture (3 x i16, tenths of a millimetre), then for
           each bone the step between its keys (0: one key for the whole clip) and the keys (4 x i16, x y z w x 32767)
Everything is in Unity's axes as glTFast imports the characters (x mirrored). A bone gets a key every third picture where
the turns between come out the same within TOLERANCE, else one each picture; a bone that keeps still gets one."""
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gltf_read import Glb  # noqa: E402

FPS = 30
# degrees a bone may be off between its keys: what carries a foot hardly, the arms a little, fingers and toes more
TOLERANCE = (("thigh", 0.04), ("calf", 0.04), ("foot", 0.1), ("pelvis", 0.03), ("root", 0.01), ("spine", 0.05), ("clavicle", 0.1),
             ("upperarm", 0.1), ("lowerarm", 0.15), ("hand", 0.25), ("neck", 0.1), ("head", 0.1), ("ball", 0.8), ("", 2.5))


def degrees(a, b):
    d = np.abs(np.sum(a * b, axis=1)) / (np.linalg.norm(a, axis=1) * np.linalg.norm(b, axis=1))
    return np.degrees(2.0 * np.arccos(np.clip(d, -1.0, 1.0))).max()


def between(keys, step, frames):
    x = np.arange(frames) / step
    i = np.minimum(x.astype(int), len(keys) - 2)
    f = (x - i)[:, None]
    q = keys[i] * (1.0 - f) + keys[i + 1] * f
    return q / np.linalg.norm(q, axis=1)[:, None]


def track(q, name):
    """(step, keys) of one bone's turns."""
    q = q / np.linalg.norm(q, axis=1)[:, None]
    for k in range(1, len(q)):
        if np.dot(q[k], q[k - 1]) < 0.0:
            q[k] = -q[k]
    most = next(d for n, d in TOLERANCE if name.startswith(n))
    whole = np.round(q * 32767.0).astype(np.int16)
    one = q[len(q) // 2:len(q) // 2 + 1]
    if degrees(q, np.repeat(one, len(q), axis=0)) < min(most, 0.02):
        return 0, whole[len(q) // 2:len(q) // 2 + 1]
    if (len(q) - 1) % 3 == 0 and degrees(q, between(whole[::3] / 32767.0, 3, len(q))) < most:
        return 3, whole[::3]
    return 1, whole


def text(s):
    b = s.encode("ascii")
    return struct.pack("<B", len(b)) + b


def pack(glb_path, out_path, order=None):
    g = Glb(glb_path)
    js = g.js
    bones = g.bone_names()
    node = {n["name"]: i for i, n in enumerate(js["nodes"])}
    parent = {js["nodes"][k]["name"]: n["name"] for n in js["nodes"] for k in n.get("children", [])}
    clips = {a["name"]: a for a in js["animations"]}
    names = [n for n in (order or sorted(clips)) if n in clips]
    out = [b"EMOT", struct.pack("<BBBB", 1, len(bones), len(names), FPS)]
    for b in bones:
        at = js["nodes"][node[b]].get("translation", (0.0, 0.0, 0.0))
        out.append(struct.pack("<B3f", bones.index(parent[b]) if parent[b] in bones else 255, -at[0], at[1], at[2]) + text(b))
    say = []
    for name in names:
        a = clips[name]
        keys = {}
        for c in a["channels"]:
            s = a["samplers"][c["sampler"]]
            keys[js["nodes"][c["target"]["node"]]["name"], c["target"]["path"]] = g.accessor(s["output"]).astype(np.float64)
        frames = max(len(v) for v in keys.values())
        out.append(text(name) + struct.pack("<H", frames))
        hips = keys["pelvis", "translation"] * (-1.0, 1.0, 1.0)
        out.append(np.round(np.repeat(hips, frames, axis=0)[:frames] * 1e4 if len(hips) < 3 else hips * 1e4).astype("<i2").tobytes())
        steps = [0, 0, 0]
        for b in bones:
            if b != "pelvis":
                at = keys[b, "translation"]
                rest = np.array(js["nodes"][node[b]].get("translation", (0.0, 0.0, 0.0)))
                assert np.abs(at - rest).max() < 1e-4, (name, b, "is moved in its parent")
            q = keys[b, "rotation"] * (1.0, -1.0, -1.0, 1.0)
            if len(q) < frames:
                q = np.repeat(q[:1], frames, axis=0)
            step, k = track(q.copy(), b)
            steps[(0, 3, 1).index(step)] += 1
            out.append(struct.pack("<B", step) + k.astype("<i2").tobytes())
        say.append("%s %d pictures: %d bones still, %d with a key in three, %d in each" % (name, frames, *steps))
    data = b"".join(out)
    with open(out_path, "wb") as f:
        f.write(data)
    print("\n".join(say))
    print("%s: %d bytes" % (os.path.basename(out_path), len(data)))


if __name__ == "__main__":
    pack(sys.argv[1], sys.argv[2])
