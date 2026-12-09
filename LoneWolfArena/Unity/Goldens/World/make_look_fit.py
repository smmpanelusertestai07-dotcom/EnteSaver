#!/usr/bin/env python3
"""The map's ambient light as the Unity port draws it (lanes/world.txt STEP 1f), fitted to Godot's own frames.

Godot lights the map with the ambient of its procedural sky (map_builder.gd _build_environment: ambient_light_source
SKY, ambient_light_energy 0.5): the Compatibility renderer draws the sky into a cubemap, filters it and reads its last
mip in the normal's direction. The result depends only on the normal's height n.y (the sky is the same all round), and
Goldens/World/look_dump.json "ambient" holds it, measured on a white sphere lit by nothing else. This script fits it
with one quadratic in n.y below the horizon and one above, meeting at n.y = 0 (least squares on the linear values that
Godot's linear_to_srgb turned into the pixels), and prints the constants of Scripts/Game/World/MapLook.cs (AMBIENT_*)
and the fit's worst miss in bytes. Run it when the golden is made again (the pin moved and map_builder.gd changed):
    python3 Goldens/World/make_look_fit.py Goldens/World/look_dump.json
Deterministic; reads only the file it is given and writes only to the screen.
"""
import json
import math
import sys


def linear_to_srgb(c):
    """Godot's approximation (the Compatibility renderer's linear_to_srgb)."""
    return max(1.055 * max(c, 0.0) ** 0.416666667 - 0.055, 0.0)


def srgb_to_linear_inverse(b):
    """The linear value Godot's linear_to_srgb turns into the byte b (its exact inverse)."""
    return ((b / 255.0 + 0.055) / 1.055) ** 2.4


def basis(y):
    """[1, y, y^2 below the horizon, y, y^2 above it]: the two quadratics share their value at y = 0."""
    below = y < 0.0
    return [1.0, y if below else 0.0, y * y if below else 0.0, 0.0 if below else y, 0.0 if below else y * y]


def solve(a, b):
    n = len(b)
    a = [row[:] for row in a]
    b = b[:]
    for i in range(n):
        p = max(range(i, n), key=lambda r: abs(a[r][i]))
        a[i], a[p] = a[p], a[i]
        b[i], b[p] = b[p], b[i]
        for j in range(i + 1, n):
            f = a[j][i] / a[i][i]
            for k in range(n):
                a[j][k] -= f * a[i][k]
            b[j] -= f * b[i]
    x = [0.0] * n
    for i in reversed(range(n)):
        x[i] = (b[i] - sum(a[i][k] * x[k] for k in range(i + 1, n))) / a[i][i]
    return x


def main():
    if len(sys.argv) != 2:
        print("usage: make_look_fit.py <look_dump.json>")
        return 2
    with open(sys.argv[1], encoding="utf-8") as f:
        samples = json.load(f)["ambient"]
    coef = []
    for ch in range(3):
        m = [[0.0] * 5 for _ in range(5)]
        t = [0.0] * 5
        for s in samples:
            bs = basis(s["n"][1])
            v = srgb_to_linear_inverse(s["pixel"][ch])
            for i in range(5):
                t[i] += bs[i] * v
                for j in range(5):
                    m[i][j] += bs[i] * bs[j]
        coef.append(solve(m, t))
    worst = 0
    for s in samples:
        bs = basis(s["n"][1])
        for ch in range(3):
            v = sum(c * b for c, b in zip(coef[ch], bs))
            worst = max(worst, abs(math.floor(linear_to_srgb(v) * 255.0 + 0.5) - s["pixel"][ch]))
    names = ["AMBIENT_HORIZON", "AMBIENT_BELOW_1", "AMBIENT_BELOW_2", "AMBIENT_ABOVE_1", "AMBIENT_ABOVE_2"]
    for i, name in enumerate(names):
        r, g, b = (coef[ch][i] for ch in range(3))
        print("public static readonly Vector3 %s = new Vector3(%.6ff, %.6ff, %.6ff);" % (name, r, g, b))
    print("worst miss: %d / 255 over %d samples" % (worst, len(samples)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
