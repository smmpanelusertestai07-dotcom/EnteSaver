"""COACH SHED: two sheets to look at, without Unity: the hall from the places a player sees most, and every model alone.

usage: python3 pictures.py out_dir [--dir models] [--views a,b] [--pieces a,b] [--size 960x540] [--low] [--noshadow]
  no --views and no --pieces: both sheets whole. BLENDER=... (or `blender` on the PATH); about a minute a picture.
"""
import json
import math
import os
import subprocess
import sys

import numpy as np
from PIL import Image

import shedlib as kit

# the hall in metres: x to the right, y up, z to the south; a camera's place is the eye behind a fighter's shoulder
VIEWS = {
    "spawn": dict(eye=[-25.2, 2.0, 12.0], at=[-12, 1.7, 6.0], fov=62),
    "platform": dict(eye=[-9.2, 3.0, 1.3], at=[8, 2.3, -0.6], fov=62),
    "coach": dict(eye=[-9.2, 2.85, 5.0], at=[-1.0, 2.5, 4.0], fov=68),
    "lane": dict(eye=[-19.5, 1.8, 12.4], at=[8, 1.9, 8.6], fov=58),
    "roof": dict(eye=[-19.5, 1.8, -9.5], at=[-3, 6.6, -2.0], fov=72),
    "crate": dict(eye=[-20.2, 4.1, -3.2], at=[-4, 1.2, -6.5], fov=62),
    "north": dict(eye=[-7.5, 1.8, -7.0], at=[14, 2.2, -12.5], fov=62),
    "middle": dict(eye=[0.0, 1.8, 9.0], at=[-14, 2.4, 7.0], fov=62),
    "end": dict(eye=[-3.0, 1.7, -9.5], at=[-21, 4.5, -2.0], fov=66),
    "bogie": dict(eye=[-9.2, 1.7, -6.2], at=[-5.5, 0.4, -10.0], fov=50),
    "tractor": dict(eye=[-11.8, 1.9, 6.6], at=[-17.0, 1.2, 2.4], fov=52),
    "ramp": dict(eye=[-15.2, 1.9, -1.6], at=[-7.0, 1.6, 1.8], fov=60),
    "far": dict(eye=[-20.4, 1.6, 8.8], at=[9.6, 1.2, 9.4], fov=40),
}
SIX = ("spawn", "platform", "coach", "lane", "roof", "crate")

# model: (its middle, its longest side) as it stands in its own space, and from where it is looked at
ROUND = ((0.72, 0.40, 0.62), (-0.70, 0.52, -0.55))
PIECES = {
    "coach_1": ((0.0, 2.0, 0.6), 15.0, ((-0.55, 0.30, 0.75), (-0.45, 0.34, -0.80))), "coach_2": ((0.0, 2.0, 0.6), 15.0, ((0.62, 0.30, 0.70), (0.45, 0.62, -0.60))),
    "platform": ((-6.4, 0.6, 0.0), 12.6, ((-0.60, 0.55, -0.62),)), "wheel_rack": ((0, 1.2, 0), 4.2, ROUND), "wheel_frame": ((0, 0.5, 0), 3.4, ROUND),
    "sleepers": ((0, 1.2, 0), 4.0, ROUND), "deck_load": ((0, 0.5, 0), 3.0, ROUND), "trolley": ((0, 0.5, 0), 2.0, ROUND),
    "bins": ((0.6, 1.2, 0), 2.4, ROUND), "cupboards": ((0, 1.4, 0), 3.2, ROUND), "tool_rack": ((0, 1.2, 0), 3.0, ROUND),
    "tractor": ((0, 1.3, 0), 4.6, ROUND), "store": ((0, 1.3, 0), 6.1, ((0.45, 0.35, 0.80),)), "walls": ((-12.0, 2.6, -14.0), 11.0, ((0.30, 0.12, 0.90),)),
    "roof": ((-11.0, 9.4, 0.0), 17.0, ((0.66, -0.45, 0.45),)), "floor": ((-8.0, 0.0, 2.0), 18.0, ((-0.45, 0.70, 0.55),)),
    "outside": ((0.0, 7.0, -32.0), 40.0, ((0.0, -0.10, 1.0),)),
}


def draw(pieces, views, folder, size, shadows=True):
    job = dict(pieces=pieces, views=views, atlas=os.path.abspath(folder), out=os.path.abspath(sys.argv[1]), size=size, samples=6, look="today", shadows=shadows)
    path = os.path.join(sys.argv[1], "job.json")
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(job, fh)
    r = subprocess.run([os.environ.get("BLENDER", "blender"), "-b", "-t", "2", "--python", os.path.join(kit.HERE, "render_views.py"), "--", path],
                       capture_output=True, text=True)
    os.remove(path)
    if r.stdout.count("PIC") < len(views):
        raise SystemExit("not all pictures were made:\n" + r.stdout[-800:] + r.stderr[-2000:])


def sheet(names, columns, size, path):
    rows = math.ceil(len(names) / columns)
    s = Image.new("RGB", (size[0] * columns, size[1] * rows), (90, 100, 98))
    for i, n in enumerate(names):
        s.paste(Image.open(os.path.join(sys.argv[1], n + ".png")).convert("RGB"), (i % columns * size[0], i // columns * size[1]))
    s.save(path, quality=88)
    print("made", path)


def main():
    a = sys.argv[2:]
    opt = lambda k, d: a[a.index(k) + 1] if k in a else d                      # noqa: E731
    out, folder, low = sys.argv[1], opt("--dir", kit.OUT), "--low" in a
    os.makedirs(out, exist_ok=True)
    whole = "--views" not in a and "--pieces" not in a
    size = [int(v) for v in opt("--size", "960x540").split("x")]
    with open(os.path.join(folder, "shed_layout.json"), encoding="utf-8") as fh:
        lay = json.load(fh)["pieces"]
    names = opt("--views", ",".join(SIX) if whole else "").split(",")
    if names != [""]:
        hall = [dict(glb=os.path.abspath(os.path.join(folder, (p["low"] if low else p["model"]) + ".glb")), at=p["at"], turn=p["turn"], no_shadow=not p["shadow"])
                for p in lay]
        draw(hall, [dict(name="view_" + n, **VIEWS[n]) for n in names], folder, size, "--noshadow" not in a)
        if len(names) > 1:
            sheet(["view_" + n for n in names], 2, size, os.path.join(out, "hall_low.jpg" if low else "hall.jpg"))
    names = opt("--pieces", ",".join(PIECES) if whole else "").split(",")
    if names != [""]:
        size = [480, 360]
        file = {p["model"]: p["low"] if low else p["model"] for p in lay}
        m = kit.Mesh("ground")
        m.mat = kit.FLOOR
        m.sheet((-30, -0.004, 30), (1, 0, 0), (0, 0, -1), [0, 60], [0, 60], tint=(0.60, 0.62, 0.58))
        ground = os.path.join(out, "ground.glb")
        kit.write_glb(ground, "ground", m.arrays())
        shown = []
        for n in names:
            mid, long, looks = PIECES[n]
            views = []
            for i, d in enumerate(looks):
                eye = np.array(mid) + kit.unit(d) * (long * (1.0 if long > 6 else 1.3) + 1.7)
                views.append(dict(name="piece_%s_%d" % (n, i), eye=eye.tolist(), at=list(mid), fov=44))
                shown.append("piece_%s_%d" % (n, i))
            under = [] if n in ("floor", "roof", "outside") else [dict(glb=os.path.abspath(ground))]
            draw(under + [dict(glb=os.path.abspath(os.path.join(folder, file[n] + ".glb")))], views, folder, size)
        os.remove(ground)
        sheet(shown, min(6, len(shown)), size, os.path.join(out, "pieces_low.jpg" if low else "pieces.jpg"))


main()
