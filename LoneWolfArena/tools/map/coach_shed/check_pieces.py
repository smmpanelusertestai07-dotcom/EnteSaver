"""COACH SHED: lays the finished models over the hall's box list and measures both against each other (plain Python).

usage: python3 check_pieces.py [--low] [--dir folder] [--only model,model] [--places]
What it finds, for every model on both sides:
  outside  part of a model that stands out of every box by more than five centimetres (a player or a shot goes there)
  hole     a place of a box's face where a viewer looks through, although the box stops him
  flat     how much of a box's face is nearer than five centimetres to the model (the rest is relief inside the box)
  flicker  two faces that lie in one plane, one over the other
  normals  corners whose normal is not one metre long or looks away from its face
  stretch  how much of a model has its picture pulled more than three times
Ends with 1 if something is wrong.
"""
import json
import os
import sys
import time

import numpy as np

import shedlib as kit

NEAR = 0.05                 # metres a model may differ from its box
NOTCH = 0.03                # square metres of a face that may be open: the round corners of a sack or a bogie
SPLIT = 0.0025              # two faces nearer than this flicker
FREE_FROM = 7.3             # under the roof, above every way: lamps and girders
HALL = [((-21.0, 0.0, -14.0), (21.0, 9.0, 14.0)), ((-27.0, 0.0, 8.0), (-21.0, 4.6, 14.0)), ((21.0, 0.0, -14.0), (27.0, 4.6, -8.0))]
FLAT = {"tool_rack": 0.12, "wheel_rack": 0.25, "frame_1": 0.25, "frame_2": 0.25, "tractor": 0.45, "coach_base": 0.35, "bins": 0.5, "bin_step": 0.5,
        "sleepers": 0.55, "deck_load": 0.5, "trolley": 0.4}      # these are open or round on purpose: relief inside their box
BUDGET = {"coach_1": 9000, "coach_2": 9000, "wheel_rack": 3300, "walls": 6000, "roof": 5000, "floor": 2000, "platform": 1500, "outside": 1500, "marks": 2500}
WHOLE, WHOLE_LOW = 88000, 50000


def load(folder, low):
    lay = json.load(open(os.path.join(folder, "shed_layout.json"), encoding="utf-8"))
    files, out = {}, []
    for i, p in enumerate(lay["pieces"]):
        name = p["low"] if low else p["model"]
        if name not in files:
            files[name] = kit.read_glb(os.path.join(folder, name + ".glb"))
        R = kit.rot("y", p["turn"])
        for pr in files[name]:
            out.append(dict(piece=p["model"], has=pr["has"], place=i, mat=pr["name"], P=pr["P"] @ R.T + np.array(p["at"], float), N=pr["N"] @ R.T, T=pr["T"], F=pr["F"].reshape(-1, 3)))
    return lay, out


def gather(parts):
    V, N, T, who, mat, place = [], [], [], [], [], []
    names = []
    for p in parts:
        if p["piece"] not in names:
            names.append(p["piece"])
        V.append(p["P"][p["F"]])
        N.append(p["N"][p["F"]])
        T.append(p["T"][p["F"]])
        who.append(np.full(len(p["F"]), names.index(p["piece"])))
        mat.append(np.full(len(p["F"]), kit.MATERIALS.index(p["mat"])))
        place.append(np.full(len(p["F"]), p["place"]))
    return np.concatenate(V), np.concatenate(N), np.concatenate(T), np.concatenate(who), np.concatenate(mat), names, np.concatenate(place)


def hits(tri, u0, v0, nu, nv, step):
    """Every cell of a grid each triangle covers (tri: corners as u, v, depth): cell, depth, triangle."""
    a, b, c = tri[:, 0], tri[:, 1], tri[:, 2]
    area = (b[:, 0] - a[:, 0]) * (c[:, 1] - a[:, 1]) - (b[:, 1] - a[:, 1]) * (c[:, 0] - a[:, 0])
    lo = np.ceil((tri[:, :, :2].min(1) - (u0, v0)) / step - 0.5 - 1e-6).astype(int)
    hi = np.floor((tri[:, :, :2].max(1) - (u0, v0)) / step - 0.5 + 1e-6).astype(int) + 1
    lo, hi = np.maximum(lo, 0), np.minimum(hi, (nu, nv))
    w, h = hi[:, 0] - lo[:, 0], hi[:, 1] - lo[:, 1]
    use = np.nonzero((w > 0) & (h > 0) & (area > 1e-10))[0]
    cells, depth, ids, well = [], [], [], []
    n = (w * h)[use]
    at = 0
    while at < len(use):                    # in portions, so that a wall does not fill the memory
        k = at + max(1, int(np.searchsorted(np.cumsum(n[at:]), 3000000)))
        t, m = use[at:k], n[at:k]
        r = np.repeat(np.arange(len(t)), m)
        q = np.arange(m.sum()) - np.repeat(np.cumsum(m) - m, m)
        i, j = lo[t, 0][r] + q % w[t][r], lo[t, 1][r] + q // w[t][r]
        x, y = u0 + (i + 0.5) * step, v0 + (j + 0.5) * step
        A, B, C, S = a[t][r], b[t][r], c[t][r], area[t][r]
        wb = ((x - A[:, 0]) * (C[:, 1] - A[:, 1]) - (y - A[:, 1]) * (C[:, 0] - A[:, 0])) / S
        wc = ((B[:, 0] - A[:, 0]) * (y - A[:, 1]) - (B[:, 1] - A[:, 1]) * (x - A[:, 0])) / S
        wa = 1 - wb - wc
        m = np.minimum(np.minimum(wa, wb), wc)
        ok = m > -1e-6                      # a cell on the seam of two faces belongs to both, but is not one over the other
        cells.append((i * nv + j)[ok])
        depth.append((A[:, 2] * wa + B[:, 2] * wb + C[:, 2] * wc)[ok])
        ids.append(t[r[ok]])
        well.append(m[ok] > 1e-4)
        at = k
    if not cells:
        return np.zeros(0, int), np.zeros(0), np.zeros(0, int), np.zeros(0, bool)
    return np.concatenate(cells), np.concatenate(depth), np.concatenate(ids), np.concatenate(well)


def view(V, right, up, out, origin, w, h, step, thick, solid):
    """The nearest and the next face seen from outside through each cell of a rectangle; depth 0 = in its plane."""
    M = np.stack([right, up, -out], 1)
    lo = np.minimum(origin, origin + right * w + up * h)
    hi = np.maximum(origin, origin + right * w + up * h)
    lo, hi = np.minimum(lo, lo - out * thick), np.maximum(hi, hi - out * thick)
    lo, hi = np.minimum(lo, lo + out * 0.06), np.maximum(hi, hi + out * 0.06)
    sel = np.nonzero(solid & (V.max(1) >= lo).all(1) & (V.min(1) <= hi).all(1))[0]
    nu, nv = max(1, int(round(w / step))), max(1, int(round(h / step)))
    t = (V[sel] - origin) @ M
    cell, d, ids, well = hits(t, 0.0, 0.0, nu, nv, step)
    ok = d > -0.06
    cell, d, ids, well = cell[ok], d[ok], sel[ids[ok]], well[ok]
    near, who = nearest(cell, d, ids, nu * nv)
    cell, d, ids = cell[well], d[well], ids[well]
    a, first = nearest(cell, d, ids, nu * nv)
    rest = ids != first[cell]
    b, second = nearest(cell[rest], d[rest], ids[rest], nu * nv)
    with np.errstate(invalid="ignore"):
        double = np.isfinite(b) & (np.abs(b - a) < SPLIT) & (np.abs(a - near) < SPLIT)
    return near.reshape(nu, nv), who.reshape(nu, nv), double.reshape(nu, nv), first.reshape(nu, nv), second.reshape(nu, nv)


def nearest(cell, d, ids, n):
    o = np.lexsort((d, cell))
    cell, d, ids = cell[o], d[o], ids[o]
    f = np.ones(len(cell), bool)
    f[1:] = cell[1:] != cell[:-1]
    near, who = np.full(n, np.inf), np.full(n, -1)
    near[cell[f]], who[cell[f]] = d[f], ids[f]
    return near, who


def inside(p, boxes, grow):
    ok = np.zeros(len(p), bool)
    left = np.arange(len(p))
    a, b = p.min(0) if len(p) else 0, p.max(0) if len(p) else 0
    for lo, hi in boxes:
        lo, hi = lo - grow, hi + grow
        if not len(left):
            break
        if (lo > b).any() or (hi < a).any():
            continue
        q = p[left]
        k = (q[:, 0] > lo[0]) & (q[:, 0] < hi[0]) & (q[:, 2] > lo[2]) & (q[:, 2] < hi[2]) & (q[:, 1] > lo[1]) & (q[:, 1] < hi[1])
        ok[left[k]] = True
        left = left[~k]
    return ok


def spread(V, step):
    """Points all over the triangles, at most about step apart, and the triangle of each."""
    e = np.maximum(np.linalg.norm(V[:, 1] - V[:, 0], axis=1), np.maximum(np.linalg.norm(V[:, 2] - V[:, 0], axis=1), np.linalg.norm(V[:, 2] - V[:, 1], axis=1)))
    n = np.minimum(np.ceil(e / step).astype(int), 60)
    P, W = [], []
    for k in np.unique(n):
        t = np.nonzero(n == k)[0]
        i, j = np.meshgrid(np.arange(k + 1), np.arange(k + 1), indexing="ij")
        ok = i + j <= k
        a, b = i[ok] / k, j[ok] / k
        P.append((V[t][:, None, 0] * (1 - a - b)[None, :, None] + V[t][:, None, 1] * a[None, :, None] + V[t][:, None, 2] * b[None, :, None]).reshape(-1, 3))
        W.append(np.repeat(t, ok.sum()))
    return np.concatenate(P), np.concatenate(W)


def lap(what):
    if "--time" in sys.argv:
        print("  %-10s %.1f s of work" % (what, time.process_time()), flush=True)


def main():
    args = sys.argv[1:]
    low = "--low" in args
    folder = args[args.index("--dir") + 1] if "--dir" in args else kit.OUT
    only = args[args.index("--only") + 1].split(",") if "--only" in args else None
    lay, parts = load(folder, low)
    bad = []
    V, N, T, who, mat, names, place = gather(parts)
    for n in names:                                         # else Unity's importer makes a mesh of each kind of part
        if len({tuple(p["has"]) for p in parts if p["piece"] == n}) > 1:
            bad.append("corners: the parts of %s do not carry the same things" % n)
    half = np.array([k % 2 == 0 or lay["pieces"][k]["model"] == "marks" for k in range(len(lay["pieces"]))])[place]
    for k in range(0, len(lay["pieces"]) - 1, 2):
        a, b = lay["pieces"][k], lay["pieces"][k + 1]
        if b["turn"] != (a["turn"] + 180) % 360 or [round(-v, 3) + 0.0 for v in (a["at"][0], a["at"][2])] != [v + 0.0 for v in (b["at"][0], b["at"][2])]:
            bad.append("place: %s on side B is not side A's place turned" % b["model"])
    box = kit.boxes()
    lims = [(np.array(b["c"]) - np.array(b["size"]) / 2, np.array(b["c"]) + np.array(b["size"]) / 2) for b in box]
    # the ramps are tilted: their own corners stand for them
    slant = [k for k, b in enumerate(box) if abs(b["ax"][1]) > 1e-6]
    fn = np.cross(V[:, 1] - V[:, 0], V[:, 2] - V[:, 0])
    area = np.linalg.norm(fn, axis=1) / 2
    fn = fn / np.maximum(2 * area[:, None], 1e-12)

    # ---- normals
    ln = np.linalg.norm(N, axis=2)
    look = np.einsum("tij,tj->ti", N, fn)
    wrong = ((np.abs(ln - 1) > 0.01) | (look < 0.05)).any(1) & (area > 1e-7)
    for i, n in enumerate(names):
        k = int((wrong & (who == i)).sum())
        if k:
            bad.append("normals: %s has %d faces with a wrong normal" % (n, k))

    lap("normals")
    # ---- parts that stand in a free way (side B is side A turned: one side is enough)
    first = np.nonzero(half)[0]
    P, w = spread(V[first], 0.15)
    w = first[w]
    free = np.zeros(len(P), bool)
    for lo, hi in HALL:
        free |= ((P > np.array(lo) + 1e-4) & (P < np.array(hi) - 1e-4)).all(1)
    free &= P[:, 1] < FREE_FROM
    ok = ~free
    straight = [x for k, x in enumerate(lims) if k not in slant]
    ok |= inside(P, straight, NEAR + 0.0015)
    for k in slant:
        b = box[k]
        R = tilt(b)
        q = (P - np.array(b["c"])) @ R
        s = np.array(b["size"]) / 2 + NEAR + 0.0015
        ok |= (np.abs(q) < s).all(1)
        ok |= under(P, b)
    for i, n in enumerate(names):
        t = np.nonzero(~ok & (who[w] == i))[0]
        if len(t):
            q = P[t]
            far = np.full(len(q), np.inf)
            for lo, hi in straight:
                far = np.minimum(far, np.linalg.norm(np.maximum(np.maximum(lo - q, q - hi), 0), axis=1))
            m = int(np.argmax(far))
            bad.append("outside: %s, %d places, up to %.0f cm at %s" % (n, len(t), far[m] * 100, np.round(q[m], 2).tolist()))

    lap("free ways")
    # ---- every face of every box, seen from the free side
    solid = mat != kit.MARKS
    rows = []
    for k, b in enumerate(box):
        if k in slant or b["side"] == "B" or (only and b["name"] not in only):
            continue
        lo, hi = lims[k]
        seen = close = 0
        deep = 0.0
        for letter, (axis, sign, right, up) in kit.FACES.items():
            right, up = np.array(right, float), np.array(up, float)
            out = np.cross(right, up)
            c = np.array(b["c"], float) + out * (np.array(b["size"])[axis] / 2)
            wd, hg = abs(np.dot(right, b["size"])), abs(np.dot(up, b["size"]))
            step = 0.04 if wd * hg < 40 else 0.10 if wd * hg < 500 else 0.20
            nu, nv = max(1, int(round(wd / step))), max(1, int(round(hg / step)))
            o = c - right * wd / 2 - up * hg / 2
            g = o + right * ((np.arange(nu) + 0.5) * wd / nu)[:, None, None] + up * ((np.arange(nv) + 0.5) * hg / nv)[None, :, None]
            q = (g + out * 0.03).reshape(-1, 3)
            vis = np.zeros(len(q), bool)
            for l2, h2 in HALL:
                vis |= ((q > np.array(l2)) & (q < np.array(h2))).all(1)
            others = [x for j, x in enumerate(lims) if j != k and j not in slant]
            vis &= ~inside(q, others, -0.001)
            for j in slant:
                vis &= ~under(q, box[j])
            if vis.sum() < 4:
                continue
            face = (fn @ out) > 0.02
            near, nid, double, one, two = view(V, right, up, out, o, wd, hg, step, b["size"][axis], solid & face)
            vis = vis.reshape(nu, nv)
            vis &= ~edge_of(vis)
            if b["name"] == "wall_long":        # open to the sky over the wall's own height, on purpose
                vis &= g[:, :, 1] < 4.55
            hole = vis & (near > max(b["size"][axis] - 0.01, NEAR))
            if hole.sum() * step * step > NOTCH:
                i, j = np.argwhere(hole)[len(np.argwhere(hole)) // 2]
                bad.append("hole: %s %s face %s, %.2f m2, near %s" % (b["side"], b["name"], letter, hole.sum() * step * step, np.round(g[i, j], 2).tolist()))
            seen += vis.sum()
            close += (vis & (near < NEAR + 0.002)).sum()
            dd = near[vis & np.isfinite(near)]
            deep = max(deep, float(np.percentile(dd, 99)) if len(dd) else 0)
            both = vis & double
            if both.any():
                both[both] = np.einsum("ij,ij->i", fn[one[both]], fn[two[both]]) > 0.995
            if both.sum() >= 3:
                i, j = np.argwhere(both)[len(np.argwhere(both)) // 2]
                bad.append("flicker: %s %s face %s, %d cells, %s with %s near %s, %s and %s" % (
                    b["side"], b["name"], letter, both.sum(), names[who[one[i, j]]], names[who[two[i, j]]], np.round(g[i, j], 2).tolist(),
                    np.round(V[one[i, j]].mean(0), 3).tolist(), np.round(V[two[i, j]].mean(0), 3).tolist()))
        if seen:
            rows.append((b["side"], b["name"], close / seen, deep))
            want = FLAT.get(b["name"], 0.80) * (0.8 if low else 1.0)
            if close / seen < want:
                bad.append("flat: %s %s, only %.0f %% of its face is where the box is (wanted %.0f)" % (b["side"], b["name"], 100 * close / seen, 100 * want))

    lap("faces")
    # ---- the roof from below
    if not only:
        up = np.array([0, 1.0, 0])
        face = (fn @ -up) > 0.02
        near, nid, double, one, two = view(V, np.array([1.0, 0, 0]), np.array([0, 0, 1.0]), -up, np.array([-20.9, FREE_FROM, -13.9]), 41.8, 27.8, 0.08, 6.0, solid & face)
        gap = ~np.isfinite(near)
        if gap.sum() > 6:
            i, j = np.argwhere(gap)[len(np.argwhere(gap)) // 2]
            bad.append("hole: the roof from below, %.2f m2, near x %.2f z %.2f" % (gap.sum() * 0.0064, -20.9 + 0.08 * i, -13.9 + 0.08 * j))
        if double.sum() > 6:
            i, j = np.argwhere(double)[len(np.argwhere(double)) // 2]
            bad.append("flicker: the roof from below, %d cells, near x %.2f z %.2f, %s and %s" % (
                double.sum(), -20.9 + 0.08 * i, -13.9 + 0.08 * j, np.round(V[one[i, j]].mean(0), 3).tolist(), np.round(V[two[i, j]].mean(0), 3).tolist()))

    lap("roof")
    # ---- pictures pulled out of shape
    for i, n in enumerate(names):
        t = np.nonzero((who == i) & (mat == kit.SHED) & (area > 0.004) & half)[0]
        if not len(t):
            continue
        s = pull(V[t], T[t])
        far = s > 3.0
        part = (area[t] * far).sum() / area[t].sum()
        if part > 0.06:
            w = t[far][np.argsort(-area[t[far]])[:3]]
            bad.append("stretch: %.0f %% of %s has its picture pulled more than three times: %s" % (100 * part, n, "; ".join(
                "%s %.2f m2 at %s" % (band_of(T[k]), area[k], np.round(V[k].mean(0), 2).tolist()) for k in w)))

    # ---- how many triangles
    total = 0
    for i, n in enumerate(names):
        k = int((who == i).sum()) // max(1, sum(p["model"] == n for p in lay["pieces"]))
        total += int((who == i).sum())
        if not low and k > BUDGET.get(n, 3000):
            bad.append("budget: %s has %d triangles" % (n, k))
    if total > (WHOLE_LOW if low else WHOLE):
        bad.append("budget: the whole hall has %d triangles" % total)
    if "--places" in args:
        for s, n, c, d in rows:
            if s == "A":
                print("  %-14s %3.0f %% of its faces within 5 cm, relief to %.0f cm" % (n, 100 * c, 100 * d))
    print("%s: %d boxes, %d models, %d triangles%s" % ("FAULTS %d" % len(bad) if bad else "ALL GOOD", len(box), len(names), total, " (LOW)" if low else ""))
    for x in bad:
        print("  " + x)
    return 1 if bad else 0


def tilt(b):
    """The frame of a sloping box: its length, its upper side, across."""
    a = kit.unit(b["ax"])
    c = kit.unit(np.cross(a, (0, 1.0, 0)))
    return np.stack([a, np.cross(c, a), c], 1)


def under(p, b):
    """Below the upper side of a ramp, over its own footprint."""
    R = tilt(b)
    c, h = np.array(b["c"], float), np.array(b["size"], float) / 2
    n = R[:, 1]
    top = c + n * h[1]
    q = (p - c) @ R
    y = top[1] - ((p[:, 0] - top[0]) * n[0] + (p[:, 2] - top[2]) * n[2]) / n[1]
    return (np.abs(q[:, 0]) < h[0] + NEAR) & (np.abs(q[:, 2]) < h[2] + NEAR) & (p[:, 1] < y + NEAR) & (p[:, 1] > -NEAR)


def edge_of(vis):
    """Cells at the border of what is seen (a worn edge is cut there)."""
    m = np.pad(vis, 1)
    full = m[1:-1, 1:-1] & m[:-2, 1:-1] & m[2:, 1:-1] & m[1:-1, :-2] & m[1:-1, 2:]
    return vis & ~full


def band_of(T):
    row = T[:, 1].mean() * kit.ATLAS
    return next(n for n, (y0, h, _, _) in kit.BANDS.items() if y0 <= row < y0 + h)


def pull(V, T):
    """How many times longer one way than the other a picture's square is on each face, against its band's own shape."""
    e1, e2 = V[:, 1] - V[:, 0], V[:, 2] - V[:, 0]
    d1, d2 = T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]
    row = T[:, :, 1].mean(1) * kit.ATLAS
    want = np.ones(len(V))
    plain = np.zeros(len(V), bool)
    for name, (y0, h, tall, wide) in kit.BANDS.items():
        k = (row >= y0) & (row < y0 + h)
        want[k] = (wide / 1.0) / (tall * kit.ATLAS / (h - 2 * kit.PAD))
        plain |= k & (name in ("flat", "edge", "endgrain", "kerb", "glass", "tin"))
    det = d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]
    bad = np.abs(det) < 1e-12
    det = np.where(bad, 1, det)
    du = (e1 * d2[:, 1:2] - e2 * d1[:, 1:2]) / det[:, None]
    dv = (e2 * d1[:, 0:1] - e1 * d2[:, 0:1]) / det[:, None]
    r = np.linalg.norm(du, axis=1) / np.maximum(np.linalg.norm(dv, axis=1), 1e-9) / want
    r = np.maximum(r, 1 / np.maximum(r, 1e-9))
    return np.where(plain | bad, 1.0, r)


if __name__ == "__main__":
    sys.exit(main())
