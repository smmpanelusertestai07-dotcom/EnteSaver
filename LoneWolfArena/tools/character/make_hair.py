"""The hero's hair since 1.14: near-black brown, a quiff swept up off the forehead and over to his
right, the top combed back flat behind its crest, chunky sculpted clumps with a soft warm highlight
across the top; the sides and the nape a short fade painted on the scalp (scalp_mask, stage B).

One sculpted mass: the scalp where hair grows, lifted (the quiff's volume over the forehead, a flatter
top, close sides and back) and grooved into clumps 2-3 cm wide that follow the comb. It is built on a
grid round the head: colatitude from a pole in front of the forehead (the comb runs along it: up the
forehead, back over the top, down the back) and longitude round that pole (across the comb), the
longitude drifting to his right as the hair goes back (the sweep). Each grid column is a quarter of a
clump: groove, flank, ridge, flank.

Run inside Blender by build_stage_b.py (char_config.HAIR == "locks"):
  build(bpy, head_ob, frame) -> the mesh object "Hair_Default", every vertex on the head bone
  strand_texture()           -> its texture (RGBA float, opaque): four clump variants side by side
  scalp_mask(points, frame)  -> how dark the scalp is painted at each skin point (0..1)
Seeded, so the same body gives the same hair. Our own procedural asset: no external input.

Head frame: the character faces -Y, his left is +X, Z is up (Blender, metres, rest pose).
Azimuth 0 = the forehead, +90 = his left ear, 180 = the nape; elevation from the cranium's centre.
"""
import math
import random

import numpy as np

SEED = 1114
# The hair and the head's hit zone, one rule: the hair's crown (its farthest point along the head's
# up, measured from the zone's centre) is at most FIT_END_M (0.02 m, tests/head_share_check.gd) past
# the zone. The zone is a sphere of HEAD_RADIUS (0.12 m) round a centre HEAD_LIFT (0.025 m) up the
# head bone's up axis from the bone (scripts/fighter.gd), so the crown may reach 0.14 m from that
# centre; tests/hero_body_unit.gd checks the built hair so, head_share_check.gd every outfit on a
# fighter in the arena (the hair is rigid on the head bone: the same number in every pose). The crown
# is on the quiff's crest, a little behind its front (the head's up leans 2 degrees back). MAX_Z (the
# crest's height at rest, m) keeps it under 0.138 m, so float and vertex-compression noise can never
# flip the check: +0.1375 m as built. A shot at the quiff is a headshot only inside the zone, not at
# the crest's top.
MAX_Z = 1.801
# Behind the crest the top slopes down CREST_DROP (m) toward the back of the head, combed back
# flatter. The crest came 3 mm down for the rule above (1.14's first hair: MAX_Z 1.804, CREST_DROP
# 0.014); the top at the back of the head stayed where it was: only the quiff's top moved.
CREST_DROP = 0.011

# Where the hair grows (the scalp paint): elevation (deg) of the hairline over |azimuth| (deg): the
# forehead's 4.5 cm over the brows, the temples, a short sideburn in front of the ear (az 68-82), an arc
# 1 cm over the ear (az 84-104, its top at el 2), down behind it to the nape.
HAIRLINE = [(0, 33.5), (25, 32.0), (45, 29.0), (60, 22.0), (70, -6.0), (80, -6.0), (86, 10.0),
            (102, 12.0), (114, -8.0), (130, -24.0), (155, -34.0), (180, -38.0)]
# Where the mass stands off the scalp (above this; between it and the hairline only the faded paint):
# the front from the hairline, the sides from 1.5 cm over the ear, the back down to the occiput.
MASS_FROM = [(0, 34.0), (25, 32.5), (45, 29.5), (60, 24.5), (90, 21.5), (115, 21.5), (140, 15.5),
             (165, 9.5), (180, 7.5)]

# The mass's thickness (m): close on the sides and the back, fuller on the top, the quiff over the
# forehead (fuller on his right, the side it is swept to).
MASS_SIDE = 0.0045
MASS_TOP = 0.0075
MASS_QUIFF = 0.034
# The clumps: ridge height and groove depth (m) off the mass, as thick as the mass allows.
RIDGE = 0.005
GROOVE = 0.006
# The grid: colatitude from the front pole (deg: first, last, step), longitude (deg: half range, step;
# a clump is four steps), the sweep (deg of longitude gained from the crest back; < 0: to his right,
# where the quiff is fuller).
GRID_T = (22.0, 178.0, 3.5)
GRID_P = (128.0, 4.0)
SWEEP_DEG = -24.0
# The mass's edge (and the whole mass) this far off the skin (m): the skin never shows through it.
EDGE_LIFT = 0.0006


def _interp(table, x):
    x = abs(x)
    for (x0, y0), (x1, y1) in zip(table, table[1:]):
        if x <= x1:
            return y0 + (y1 - y0) * (x - x0) / (x1 - x0)
    return table[-1][1]


def _smooth(t):
    t = min(1.0, max(0.0, t))
    return t * t * (3.0 - 2.0 * t)


class HeadFrame:
    """The cranium's centre, the angles of a point around it and the comb's pole."""

    def __init__(self, centre):
        self.c = np.array(centre, dtype=float)
        # the pole the comb runs from: in front of the forehead, a little over the centre
        a = np.array([0.0, -0.115, 0.02])
        self.a = a / np.linalg.norm(a)
        self.e2 = np.array([1.0, 0.0, 0.0])                 # his left
        self.e3 = np.cross(self.a, self.e2)                 # up (a little back)

    @staticmethod
    def from_head(head_co, eye_z):
        """head_co: (n, 3) skin points of the head; eye_z: the eyes' height."""
        band = head_co[np.abs(head_co[:, 2] - (eye_z + 0.025)) < 0.006]
        cy = 0.5 * (band[:, 1].min() + band[:, 1].max())
        return HeadFrame((0.0, cy, eye_z + 0.004))

    def angles(self, p):
        d = np.asarray(p, dtype=float) - self.c
        az = math.degrees(math.atan2(d[0], -d[1]))
        el = math.degrees(math.atan2(d[2], math.hypot(d[0], d[1])))
        return az, el

    def direction(self, th, ph):
        """The unit direction at colatitude th from the comb's pole, longitude ph (0 up, + his left)."""
        t, p = math.radians(th), math.radians(ph)
        return self.a * math.cos(t) + (self.e3 * math.cos(p) + self.e2 * math.sin(p)) * math.sin(t)


# The scalp's paint (sRGB): the hair's own near-black brown, so the fade meets the mass unseen.
SCALP_COLOR = (0.065, 0.05, 0.042)


def _smooth_v(t):
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def scalp_mask(points, frame):
    """Paint strength per skin point ((n, 3) array): 1 under the mass, a fade from 1 down to 0.5
    over the sides and the nape (short hair, a little skin showing low down), full under the
    quiff's front; the hairline crisp over the forehead, softer on the sides."""
    d = np.asarray(points, dtype=float) - frame.c
    a = np.abs(np.degrees(np.arctan2(d[:, 0], -d[:, 1])))
    el = np.degrees(np.arctan2(d[:, 2], np.hypot(d[:, 0], d[:, 1])))
    h = np.interp(a, [x for x, _ in HAIRLINE], [y for _, y in HAIRLINE])
    lo = np.interp(a, [x for x, _ in MASS_FROM], [y for _, y in MASS_FROM]) + 3.0
    w = 1.0 + 2.0 * _smooth_v((a - 30.0) / 30.0)                   # the hairline's softness (deg)
    edge = _smooth_v((el - h + w) / (w + 1.0))
    low = 0.5 + 0.5 * (1.0 - _smooth_v((a - 30.0) / 30.0))         # the fade's lightest
    fade = np.where(el < lo, low + (1.0 - low) * _smooth_v((el - h) / np.maximum(lo - h, 1.0)), 1.0)
    return np.where(el < h - w, 0.0, edge * fade).astype(np.float32)


# ----------------------------------------------------------------------------- the mass
def _top_line(y, frame):
    """The highest the hair may be at depth y: MAX_Z over the forehead (the quiff's crest), sloping
    down CREST_DROP toward the back of the head (combed back flatter behind the crest)."""
    return MAX_Z - CREST_DROP * _smooth((y - (frame.c[1] - 0.045)) / 0.09)


def _thickness(p, az, el):
    """The mass's thickness at skin point p (its angles az, el), before the top line; None: bare."""
    hl = _interp(MASS_FROM, az)
    if el < hl:
        return None
    a = abs(az)
    base = MASS_SIDE + (MASS_TOP - MASS_SIDE) * _smooth((el - 30.0) / 25.0)
    quiff = MASS_QUIFF * _smooth((el - hl) / 12.0) * (1.0 - _smooth((a - 30.0) / 30.0))
    quiff *= 1.0 + 0.15 * max(-1.0, min(1.0, -p[0] / 0.06))
    # its edge: a crisp rise at the quiff's base, a longer taper into the fade on the sides and back
    ramp = 8.0 + 8.0 * _smooth((a - 40.0) / 40.0)
    return max(base, quiff) * _smooth((el - hl) / ramp)


def _soft_min(x, m, knee=0.003):
    """x, eased into the ceiling m over the last knee (C1)."""
    if x <= m - knee:
        return x
    return m - knee * math.exp(-(x - (m - knee)) / knee)


def _swept(th, ph0):
    """The longitude of clump line ph0 at colatitude th: drifting SWEEP_DEG from the forehead back,
    fully on the top, not on the sides."""
    return ph0 + SWEEP_DEG * _smooth((th - 24.0) / 110.0) * (1.0 - _smooth((abs(ph0) - 20.0) / 70.0))


def build(bpy, head_ob, frame, name="Hair_Default", seed=SEED):
    """The hair mesh over head_ob's scalp (world space, rest pose); returns the new object."""
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    rng = random.Random(seed)
    bvh = BVHTree.FromObject(head_ob, bpy.context.evaluated_depsgraph_get())
    c = Vector(frame.c)
    t0, t1, dt = GRID_T
    ph_half, dp = GRID_P
    ths = [t0 + i * dt for i in range(int(round((t1 - t0) / dt)) + 1)]
    n_ph = int(round(2 * ph_half / dp))
    phs = [-ph_half + j * dp for j in range(n_ph + 1)]
    # every clump (four columns): its ridge, its texture column, the waves of its groove and ridge
    n_clumps = n_ph // 4 + 1
    clumps = [dict(ridge=RIDGE * rng.uniform(0.75, 1.2), col=rng.randrange(4),
                   gph=rng.uniform(0, 2 * math.pi), gfr=rng.uniform(1.5, 3.0),
                   rph=rng.uniform(0, 2 * math.pi)) for _ in range(n_clumps)]
    # every grid point: its place on the hair (None where the scalp is bare) and whether it is in the
    # mass; no key where the ray misses the head
    grid = {}
    for i, th in enumerate(ths):
        for j, ph0 in enumerate(phs):
            d = frame.direction(th, _swept(th, ph0))
            dv = Vector(d)
            hit = bvh.ray_cast(c, dv, 0.3)
            if hit[0] is None:
                continue
            p = np.array(hit[0])
            az, el = frame.angles(p)
            t = _thickness(p, az, el)
            r0 = (hit[0] - c).length
            if t is None:
                grid[(i, j)] = (None, False)
                continue
            # the clump profile across: groove, flank, ridge, flank
            q = j % 4
            cl = clumps[j // 4]
            k = (th - t0) / (t1 - t0)
            if q == 0:
                g = GROOVE * (0.35 + 0.65 * (0.5 + 0.5 * math.sin(2 * math.pi * cl["gfr"] * k + cl["gph"])))
                off = -g
            else:
                ridge = cl["ridge"] * (0.8 + 0.2 * math.sin(2 * math.pi * 1.7 * k + cl["rph"]))
                off = ridge * (1.0 if q == 2 else 0.7)
            # clumps as deep as the mass is thick; none at its edge
            off *= _smooth(t / 0.006)
            # under the top line: the mass eased down, its clumps kept
            if d[2] > 0.2:
                room = (_top_line(p[1], frame) - 0.001 - frame.c[2]) / d[2] - r0 - EDGE_LIFT
                t = _soft_min(t, room - max(off, 0.0))
            r = r0 + EDGE_LIFT + max(t + off, 0.25 * t)
            grid[(i, j)] = (c + dv * r, True)

    # the cells: whole where their four corners are in the mass, cut along the mass's edge where only
    # some are (marching squares: the edge found on the cell's sides, where the scalp crosses
    # MASS_FROM): the outline is that smooth line just off the skin, not the grid's steps
    def scalp(th, ph0):
        hit = bvh.ray_cast(c, Vector(frame.direction(th, _swept(th, ph0))), 0.3)
        return hit[0]

    def in_mass(pt):
        az, el = frame.angles(np.array(pt))
        return el >= _interp(MASS_FROM, az)
    verts, polys, uvs, index, edge_at = [], [], [], {}, {}

    def vid(key):
        if key not in index:
            index[key] = len(verts)
            verts.append(tuple(grid[key][0]))
        return index[key]

    def crossing(ka, kb):
        """The edge's vertex on the cell side from ka (in the mass) to kb (not): (index, s from ka)."""
        if (ka, kb) not in edge_at:
            (ia, ja), (ib, jb) = ka, kb
            lo_, hi_ = 0.0, 1.0
            for _ in range(14):
                mid = 0.5 * (lo_ + hi_)
                pt = scalp(ths[ia] + (ths[ib] - ths[ia]) * mid, phs[ja] + (phs[jb] - phs[ja]) * mid)
                if pt is not None and in_mass(pt):
                    lo_ = mid
                else:
                    hi_ = mid
            pt = scalp(ths[ia] + (ths[ib] - ths[ia]) * lo_, phs[ja] + (phs[jb] - phs[ja]) * lo_)
            edge_at[(ka, kb)] = (len(verts), lo_)
            verts.append(tuple(c + (pt - c).normalized() * ((pt - c).length + EDGE_LIFT)))
        return edge_at[(ka, kb)]
    corner_uv = ((0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0))
    for i in range(len(ths) - 1):
        for j in range(n_ph):
            # wound to face out: round to his left first, then back along the comb
            keys = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
            if not all(kk in grid for kk in keys):
                continue
            ins = [grid[kk][1] for kk in keys]
            if not any(ins):
                continue
            ring = []           # (vertex, (u, v) across the cell, a corner?)
            for n in range(4):
                if ins[n]:
                    ring.append((vid(keys[n]), corner_uv[n], True))
                if ins[n] != ins[(n + 1) % 4]:
                    a, b = (keys[n], keys[(n + 1) % 4]) if ins[n] else (keys[(n + 1) % 4], keys[n])
                    vi, s_ = crossing(a, b)
                    f = s_ if ins[n] else 1.0 - s_
                    (ua, va), (ub, vb) = corner_uv[n], corner_uv[(n + 1) % 4]
                    ring.append((vi, (ua + (ub - ua) * f, va + (vb - va) * f), False))
            if sum(ins) == 2 and ins[0] == ins[2]:
                # two opposite corners in the mass: a corner of mass each
                rings = [[ring[m - 1], ring[m], ring[(m + 1) % len(ring)]] for m in range(len(ring)) if ring[m][2]]
            else:
                rings = [ring]
            q = j % 4
            col = clumps[j // 4]["col"]
            v0 = (ths[i] - t0) / (t1 - t0)
            v1 = (ths[i + 1] - t0) / (t1 - t0)
            for rg in rings:
                polys.append(tuple(vi for vi, _, _ in rg))
                uvs.append([((col + 0.04 + 0.92 * (q + fu) / 4.0) / 4.0, v0 + (v1 - v0) * fv) for _, (fu, fv), _ in rg])
    verts = [(v[0], v[1], min(v[2], MAX_Z)) for v in verts]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], polys)
    me.update()
    uvl = me.uv_layers.new(name="UVMap")
    for poly, uv in zip(me.polygons, uvs):
        for kk, loop_index in enumerate(poly.loop_indices):
            uvl.data[loop_index].uv = uv[kk]
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    for poly in me.polygons:
        poly.use_smooth = True
    g = ob.vertex_groups.new(name="head")
    g.add(list(range(len(verts))), 1.0, 'REPLACE')
    ntri = sum(len(pp.vertices) - 2 for pp in me.polygons)
    top = max(v[2] for v in verts)
    print("make_hair: %d verts, %d tris, top z %.4f" % (len(verts), ntri, top))
    return ob


# ----------------------------------------------------------------------------- the texture
def strand_texture(size=512, seed=SEED):
    """Four clump variants side by side (U across a clump: its grooves at 0 and 1 of a column, its
    ridge in the middle; V along the comb, 0 at the front pole): near-black brown strands, darker
    down the grooves, a soft warm highlight across the quiff's crest (V 0.27, where the lobby's
    light and camera meet it) and a fainter one over the top (V 0.45)."""
    rng = np.random.default_rng(seed)
    h = w = size
    out = np.zeros((h, w, 4), dtype=np.float32)
    out[..., 3] = 1.0
    cols = 4
    cw = w // cols
    v = (np.arange(h, dtype=np.float32) + 0.5) / h            # rows: image top = V 1 (Blender UVs)
    v = v[::-1]
    base = np.array([0.10, 0.072, 0.055], dtype=np.float32)     # sRGB, near-black brown
    hi = np.array([0.55, 0.38, 0.25], dtype=np.float32)         # the warm highlight
    for c in range(cols):
        u = (np.arange(cw, dtype=np.float32) + 0.5) / cw
        # strands: thin streaks along V, wavering a little
        n_str = 48
        phase = rng.uniform(0, 2 * np.pi, n_str)
        freq = rng.uniform(10, 70, n_str)
        amp = rng.uniform(0.2, 1.0, n_str)
        uu = u[None, :] + 0.015 * np.sin(v[:, None] * 23.0 + c * 1.7)
        st = np.zeros((h, cw), dtype=np.float32)
        for k in range(n_str):
            st += amp[k] * np.sin(uu * freq[k] * np.pi + phase[k])
        st = 0.72 + 0.28 * st / np.abs(st).max()
        across = np.abs(2.0 * u - 1.0)[None, :]
        groove = 0.45 + 0.55 * (1.0 - across ** 2.0)
        ridge = 1.0 - across ** 1.3
        wave = 0.03 * np.sin(u * 2 * np.pi * 1.5 + c * 2.1)[None, :]
        crest = np.exp(-((v[:, None] - (0.27 + rng.uniform(-0.025, 0.025)) - wave) / 0.07) ** 2)
        top = 0.5 * np.exp(-((v[:, None] - (0.45 + rng.uniform(-0.03, 0.03)) + wave) / 0.06) ** 2)
        hl = (crest + top) * ridge * np.clip(st - 0.5, 0, None) * 1.6
        rgb = base[None, None, :] * (st * groove)[..., None] + hi[None, None, :] * (0.85 * hl)[..., None]
        out[:, c * cw:(c + 1) * cw, :3] = np.clip(rgb, 0, 1)
    return out
