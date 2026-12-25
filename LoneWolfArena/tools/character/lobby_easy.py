"""How a man stands in the lobby when nobody asks anything of him: one loop of 6 s on the characters' own 53 bones, for every
body of the game, written here as keyframes (nothing recorded, nothing copied: ours, CC0 like the character) and put beside
the other lobby clips into Unity/Assets/WolfArena/Resources/Art/character/anims_extra2.glb: that file is the Godot game's
(assets/character/anims_extra2.glb) with this clip more, so the game reads no further file for it.

  lobby_easy   6.0 s   loop: the weight on his left leg, the other foot turned out and a little before him, the arms beside
                       him and one elbow a little bent; two breaths, and once the weight goes over and comes back

Both feet stand where they stand for the whole loop. Run headless (Blender 5):
  blender -b --factory-startup -P tools/character/lobby_easy.py -- [--glb X.glb] [--npz X.npz] [--no-export]
(--glb keeps the clip's own file), or with a clip file that is there already, without Blender:
  python3 tools/character/lobby_easy.py --from X.glb
The strips and the measures on every body: emotes_look.py reads the --npz file (strip, measure)."""
import json
import os
import struct
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
if "--from" not in sys.argv:
    import anim_extra as AE  # noqa: E402
    import animlib as A  # noqa: E402
    import emotes as EM  # noqa: E402
    from animlib import lerp  # noqa: E402

PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
BESIDE = os.path.join(PROJECT, "assets", "character", "anims_extra2.glb")
OUT = os.path.join(PROJECT, "Unity", "Assets", "WolfArena", "Resources", "Art", "character", "anims_extra2.glb")
NAME = "lobby_easy"
EVERY = 2                           # every second picture of 30 a second is kept: he moves slowly
T = 6.0
BREATH = 3.0
OVER = 0.036                        # so far his hips stand over the leg that carries him (m)
TURNED = -7.4                       # he stands turned a little to his right, whatever stands him before a camera (degrees)
CARRIES = (0.135, -0.137, 1.6)      # the foot under him, and the free one: its ball's place, and how far it is turned out
FREE = (0.218, -0.151, 32.4)        # (both turned with him: 9 and 25 degrees out from how he stands)

TRACKS = None


def weight(t):
    """1: on his left leg; it goes over to the other one once in a round and comes back."""
    return EM.K(t % T, (0.0, 1.0), (2.45, 1.0), (3.45, -0.62), (4.35, -0.55), (5.55, 1.0), (T, 1.0))


def tracks():
    return {
        # what hangs on him comes after his hips: the chest a little, the arms and the head more
        "chest": EM.Follow(lambda t: weight(t - 0.10), T, hz=2.2, damp=0.8, loop=True),
        "arms": EM.Follow(lambda t: weight(t - 0.16), T, hz=1.5, damp=0.62, loop=True),
        "head": EM.Follow(lambda t: EM.K(t % T, (0.0, 3.0), (1.5, 3.4), (2.9, -4.5), (4.4, -5.0), (5.6, 2.4), (T, 3.0)), T, hz=1.6, damp=0.8, loop=True),
    }


def hang(pose, s, dx, dy, dz):
    """An arm that hangs with its elbow behind it, not beside it (EM.hanging's is out)."""
    k = EM.side(s)
    EM.arm(pose, s, EM.hang(s, dx, dy, dz), (k * 0.16, 0.95, 0.05), (k * EM.HANG_F[0], EM.HANG_F[1], EM.HANG_F[2]), EM.hang_p(s), EM.RELAX)


def easy_pose(t):
    global TRACKS
    TRACKS = TRACKS or tracks()
    t = t % T
    w, c, a, h = weight(t), TRACKS["chest"](t), TRACKS["arms"](t), TRACKS["head"](t)
    air = EM.sway(t, BREATH)                    # 0: breathed out, 1: in
    late = EM.sway((t - 0.18) % T, BREATH)      # (the shoulders and the arms come after the chest)
    pose = A.Pose()
    low = 0.010 * (1.0 - min(1.0, abs(w))) + 0.004
    EM.body(pose, (OVER * w, 0.006 - 0.004 * w, EM.STAND_Z - low + 0.0015 * air),
            (0.8, -4.4 * w, TURNED + 3.0 * w),
            (1.4 - 2.6 * air, 5.6 * c, -4.0 * c),
            (-1.0 - 0.8 * air, -1.6 * c, h - 0.8 * TURNED),
            up=(1.0 - 1.6 * c + 2.9 * late, 1.0 + 1.6 * c + 2.9 * late), fore=(-0.8 * late, 1.5 - 0.8 * late))
    EM.legs(pose, {"l": EM.Foot("l", at=CARRIES).pose(t), "r": EM.Foot("r", at=FREE).pose(t)},
            knee_out=(0.06, lerp(0.10, 0.22, 0.5 + 0.5 * w)))
    # the arms beside him, nearer than a soldier's; the right elbow a little bent
    hang(pose, "l", -0.030 - 0.010 * a, -0.012 + 0.010 * a, 0.004 + 0.004 * late)
    hang(pose, "r", -0.030 + 0.004 * a, -0.056 - 0.014 * a, 0.036 + 0.004 * late)
    return pose


def read_glb(path):
    with open(path, "rb") as f:
        d = f.read()
    n = struct.unpack_from("<I", d, 12)[0]
    head = json.loads(d[20:20 + n])
    at = 20 + n
    size = struct.unpack_from("<I", d, at)[0]
    return head, bytearray(d[at + 8:at + 8 + size])


def write_glb(path, head, body):
    text = json.dumps(head, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    body += b"\0" * (-len(body) % 4)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(body)))
        f.write(struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(body), b"BIN\0") + bytes(body))


def put_beside(clip_path, beside, out):
    """The clip of `clip_path` as one more animation of the file `beside`: the same bones, found by their names."""
    clip, keys = read_glb(clip_path)
    head, body = read_glb(beside)
    node = {n.get("name"): i for i, n in enumerate(head["nodes"])}
    act = next(a for a in clip["animations"] if a["name"] == NAME)
    assert all(a["name"] != NAME for a in head["animations"])
    wide = {"SCALAR": 4, "VEC3": 12, "VEC4": 16}
    moved = {}

    def bring(index):
        if index in moved:
            return moved[index]
        acc = dict(clip["accessors"][index])
        view = clip["bufferViews"][acc["bufferView"]]
        assert acc["componentType"] == 5126 and "byteStride" not in view and "sparse" not in acc
        w, at = wide[acc["type"]], view.get("byteOffset", 0) + acc.pop("byteOffset", 0)
        rows = [bytes(keys[at + w * i:at + w * (i + 1)]) for i in range(acc["count"])]
        if len(rows) > 2:
            rows = rows[:-1:EVERY] + rows[-1:]
        body.extend(b"\0" * (-len(body) % 4))
        head["bufferViews"].append({"buffer": 0, "byteOffset": len(body), "byteLength": w * len(rows)})
        body.extend(b"".join(rows))
        acc["bufferView"], acc["count"] = len(head["bufferViews"]) - 1, len(rows)
        head["accessors"].append(acc)
        moved[index] = len(head["accessors"]) - 1
        return moved[index]

    samplers = [dict(s, input=bring(s["input"]), output=bring(s["output"])) for s in act["samplers"]]
    channels = []
    for c in act["channels"]:
        name = clip["nodes"][c["target"]["node"]]["name"]
        channels.append({"sampler": c["sampler"], "target": {"node": node[name], "path": c["target"]["path"]}})
    head["animations"].append({"name": NAME, "samplers": samplers, "channels": channels})
    head["buffers"][0]["byteLength"] = len(body) + (-len(body) % 4)
    write_glb(out, head, body)
    print("put", NAME, "beside the clips of", os.path.basename(beside), len(channels), "channels,", os.path.getsize(out) // 1024, "KB")


def main(argv):
    def arg(name, default=None):
        return argv[argv.index(name) + 1] if name in argv else default
    if arg("--from"):
        put_beside(arg("--from"), BESIDE, OUT)
        return
    AE.load_character()
    EM.ANIMS = [(NAME, T, True, easy_pose)]
    info = EM.build()
    if arg("--npz"):
        EM.write_npz(info, arg("--npz"))
    if "--no-export" not in argv:
        AE.strip_for_export(set(info.keys()))
        with tempfile.TemporaryDirectory() as tmp:
            glb = arg("--glb", os.path.join(tmp, "easy.glb"))
            AE.export(glb)
            put_beside(glb, BESIDE, OUT)


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:])
