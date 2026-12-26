"""MONSOON BAY, the list: which thing stands where. WISH names it in each place's own measure (metres from its middle, u to its
right, v towards its front, turned with it) and place.py finds the nearest free ground: never on a way of the bots, never within
2.5 m of a landing, never in a wall, a door or another thing. The map's own plants, boats, crates and landmarks get their finished
form at their own spot. It writes stands.bytes (for the app, BayPropList.cs) and puts
the solid boxes of the things into bay.bytes, the one file that the app, the match server and the bots read, and a soft shade under each
into the ground's picture (bay_ground.png): run it after ../make_bay.py.
python3 place.py <folder with bay.bytes and props/> [check]      check: only looks whether the list still fits the map
                 ... was <old things.bytes>: after a change of the things themselves (new names, another order), on a map that has them already"""
import json, os, struct, sys, zlib
import numpy as np
from PIL import Image, PngImagePlugin
from bay import *

HERE = os.path.dirname(os.path.abspath(__file__)); BODY = (1, 2, 3)          # the colour of a thing's body in bay.bytes
WISH = {
    'TEA GARDEN': [('teashed', 9, -15, 4), ('sacks', 15.5, -11, 10), ('sacks', 17, -12.5, 40), ('jute_heap', 2, -10, 80), ('hand_cart', 0, -14, 25), ('tea_stall', 17, 17, -70), ('rickshaw', -3, 23, 60),
        ('barrel_group', -13, -9, 0), ('trolley_wood', 19, -8, 70), ('tractor', -14, 8, 100), ('trailer', -14, 13, 95, -20, 20, 95, 20, 22, 10, 8, 26, 80), ('hand_pump', 24, 12, 0), ('banyan', 30, 26, 30)],
    'COACH YARD': [('signal', -33, 2, 0), ('trailer', -17, -4, 15), ('trolley_wood', -4, 17, 90), ('trolley_wood', 25, -5, 20), ('barrel_group', -18, -15, 0), ('barrel_group', 15, 21, 0), ('cement_pipes', 29, 6, 10),
        ('water_pump', -18, 9, 90), ('hand_cart', 0, -15, 60), ('bus', 33, -14, 96), ('wall_corner', -36, -16, 0), ('jute_heap', 16, -20, 0)],
    'BRICK FIELD': [('brick_stack', -10, -15, 8), ('brick_stack_b', -12.5, -18, 98), ('brick_stack', 16, -11, 0), ('brick_stack_b', 20, 22, 90), ('brick_stack', -8, 23, 0), ('brick_row', -17, -3, 6), ('brick_row', -17, 1, 6),
        ('brick_row', 25, -5, 90), ('brick_row', 27, -6, -90), ('clay_mixer', -13, 6, 40), ('hand_cart', -9, 10, 70), ('hand_cart', 18, 12, -30), ('tractor', 22, -17, 170), ('trailer', 26, -17, 172), ('water_pump', -27, 5, 0),
        ('hand_pump', 33, 20, 0), ('tea_stall', -28, 18, 90), ('trolley_wood', 12, 20, 0)],
    'TIMBER YARD': [('rack', 22, -2, 90), ('rack', 22, 4, 90), ('rack', -15, -20, 0), ('rack', 12, 20, 0), ('trolley_wood', 12, 11, 30), ('trolley_wood', -18, 4, 80), ('hand_cart', 12, -20, 0), ('tractor', 31, 8, 90),
        ('trailer', 31, 13, 92), ('barrel_group', -20, 21, 0), ('water_pump', -14, 22, 20), ('tea_stall', 32, -12, -90), ('jute_heap', -30, 4, 0)],
    'MAIN MARKET': [('banyan', -31, -17, 0, -28, 28, 0, 24, 33, 0, -20, -34, 0), ('tea_stall', 6, 13, 180), ('tea_stall', -34, 6, 90), ('rickshaw', 9, 29, 80), ('rickshaw', 11.5, 30.5, 78), ('rickshaw', 3, -26, -20), ('rickshaw', 34, 2, 0), ('hand_cart', -18, 14, 30),
        ('hand_cart', 6, -20, 110), ('sacks', -14, -27, 0), ('sacks', -13, -25.6, 30), ('sacks', 30, 24, 10), ('jute_heap', 32, -18, 90), ('hand_pump', -22, 22, 0), ('wall_corner', -36, 22, 0), ('barrel_group', 10, 4, 0), ('sack_wall', -24, -22, 0)],
    'CHILLI YARD': [('chilli', -24, -17, 0), ('chilli', 27, 14, 90), ('chilli', -3, 20, 0), ('chilli', 12, -30, 90), ('sack_wall', -16, 3, 90), ('sack_wall', 26, -6, 0), ('sacks', 13, -12, 0), ('sacks', 14.4, -11, 30), ('sacks', -17, 12, 0),
        ('jute_heap', -6, -17, 0), ('hand_cart', 8, 14, 40), ('hand_cart', -22, 8, 10), ('trailer', 28, 24, 80), ('hand_pump', -30, 14, 0), ('tea_stall', 26, -26, 180)],
    'CINEMA': [('tea_stall', -17, 14, 90), ('rickshaw', -14, -12, 100), ('rickshaw', -14, -9.6, 96), ('market_stall', -17, -7, 90), ('hand_pump', 20, 12, 0), ('wall_corner', 30, 4, 90), ('bus', 18, 13, 8), ('barrel_group', 30, -4, 0),
        ('sacks', -4, 17, 0), ('hand_cart', 14, -14, 20), ('banyan', 33, 28, 0, 24, -28, 0, 4, 28, 0, -8, 24, 0)],
    'PUMP HOUSE': [('pump', -14, -14, 60), ('cement_pipes', 16, -16, 0), ('cement_pipes', 19.5, -16, 0), ('cement_pipes', -18, 22, 90), ('water_pump', 8, -12, 90), ('water_pump', -9, -22, 0), ('hand_pump', 18, 14, 0), ('barrel_group', 12, 8, 0),
        ('trolley_wood', 14, 22, 0), ('nets', -30, -12, 0), ('hand_cart', -14, 16, 30), ('jute_heap', 28, 12, 0)],
    'BUS STAND': [('stand', 14, -13, 0, -24, -8, 90, 2, 27, 180, 12, 30, 180), ('bus', 29, 16, 80, 4, 28, 0, -24, 0, 90, 30, -14, 90), ('rickshaw', 6, -10, 95), ('rickshaw', 6, -12.4, 92), ('rickshaw', -18, 2, 0), ('tea_stall', 24, -6, -90), ('hand_cart', -20, -10, 30), ('sacks', 4, 14, 0), ('sacks', 5.4, 15, 40),
        ('hand_pump', -26, 14, 0), ('barrel_group', 28, 0, 0), ('trolley_wood', -14, 26, 0)],
    'NET RACKS': [('nets', -6, 8, 0), ('nets', -8, 12, 30), ('nets', -5, -9, 90), ('boat', -13, 5, 80, 12, 8, 80, 2, -18, 10), ('boat', -14, -8, 100, 16, -8, 100, -4, 20, 10), ('barrel_group', 3, 4, 0), ('sacks', 4, -6, 0), ('hand_cart', 8, 9, 10)],
    'LOTUS POND': [('banyan', -7, 30, 0), ('hand_pump', 11, 14, 0), ('tea_stall', 11, 0, -90, -14, 12, 90, 0, 22, 180, 18, -16, 0), ('hand_cart', -6, -10, 20), ('nets', -6, 12, 0), ('sacks', 6, 9, 0)],
    'WASHING STONES': [('banyan', -16, -4, 0), ('hand_pump', 6, -6, 0), ('hand_cart', -8, 4, 0), ('sacks', 9, 3, 0), ('barrel_group', -4, 8, 0)],
    'SALT PANS': [('sack_wall', -8, 6, 0), ('sack_wall', -8, 9, 0, 12, 12, 0, -16, -8, 90, 8, -15, 0), ('sacks', -4, 8, 0), ('hand_cart', -14, 4, 20), ('trolley_wood', 12, -8, 0), ('water_pump', 24, 8, 0)],
    'BETEL ROWS': [('hand_cart', 3, 6, 0), ('jute_heap', -5, 9, 90), ('water_pump', 9, -8, 0), ('sacks', -4, -8, 0), ('trailer', -10, 0, 90)],
    'BOAT STEPS': [('nets', 9, 5, 0), ('nets', 7, -9, 60), ('barrel_group', -4, 8, 0), ('tea_stall', -7, -4, 90)],
    'RICE STEPS': [('tractor', -14, 9, 90), ('trailer', -10, 9, 92), ('sacks', 4, 6, 0), ('sacks', 5.3, 7, 30), ('hand_cart', -6, 6, 0), ('jute_heap', 9, 8, 0), ('hand_pump', 14, 4, 0)],
    'FERRY ROPE': [('boat', -14, -8, 20), ('sack_wall', 5, 5, 0), ('sacks', 9, 4, 0), ('barrel_group', 0, -6, 0), ('nets', 12, 8, 0)],
}
OPEN = ('banyan', 'stand', 'signal')                                         # one walks through between their legs
MEADOW = 1500                                                                # so many bunches of grass and flowers more than the map itself has
SMALLER = {'chilli': (1.0, .8, .62)}                                          # may come in a smaller size where the full one finds no room
BIG = ('teashed', 'signal', 'bus', 'stand', 'pump', 'banyan', 'chilli')      # may stand on open ground where bots walk, if every way round it stays


class Things:
    """things.bytes: names, solid boxes (z towards the back) and the size of the near form"""
    def __init__(s, path):
        d = open(path, 'rb').read(); n = struct.unpack_from('<i', d, 4)[0]; at = 8; s.names, s.boxes, s.lo, s.hi, s.plant = [], [], [], [], []
        for _ in range(n):
            k = d[at]; s.names.append(d[at + 1:at + 1 + k].decode()); at += 1 + k; s.plant.append(d[at] == 1); m = d[at + 1]; at += 2; s.boxes.append(np.frombuffer(d, '<f4', m * 6, at).reshape(-1, 6).astype(float)); at += 24 * m
            a, b, c, e, f, g = struct.unpack_from('<6H', d, at); at += 12; p = np.frombuffer(d, np.dtype([('p', '<i2', 3), ('r', 'V8')]), a, at)['p'] / 1000.0; s.lo.append(p.min(0)); s.hi.append(p.max(0)); at += 14 * (a + c + f) + 6 * (b + e + g)
        assert at == len(d)
        s.no = {n: i for i, n in enumerate(s.names)}


def axes(yaw): c, n = math.cos(yaw), math.sin(yaw); return np.array(((c, -n), (n, c)))         # a turned thing's right and front, as x, z of the map


def apart(c, h, A, C, H, B):
    """how far two turned rectangles (middle, half size, axes) are from touching: over 0 = apart. Many second ones at once"""
    d = C - c; out = np.full(len(C), -1e9)
    for i in range(2): r = (np.abs(np.einsum('nij,j->ni', B, A[i])) * H).sum(1); out = np.maximum(out, np.abs(d @ A[i]) - h[i] - r)
    for i in range(2): out = np.maximum(out, np.abs(np.einsum('ni,ni->n', d, B[:, i])) - H[:, i] - (np.abs(np.einsum('kj,nj->nk', A, B[:, i])) * h).sum(1))
    return out


class Map(Bay):
    """the map with what one asks of it at a spot: only what is near is looked at (come)"""
    def __init__(s, path):
        super().__init__(path); s.body = (s.kind[:, 4:7] == BODY).all(1) & (s.flags & HIDDEN > 0); box = s.box; s.at2, s.reach = box[:, [0, 2]], np.hypot(box[:, 3], box[:, 5])
        s.solids = np.nonzero((s.flags & SOLID > 0) & (s.flags & (GROUND | LEAF) == 0) & (s.form <= 2) & ~s.body)[0]; s.grounds = np.nonzero((s.flags & SOLID > 0) & (s.flags & GROUND > 0) & (s.form <= 2))[0]
        s.AX = np.stack([np.stack([s.cos, -s.sin], 1), np.stack([s.sin, s.cos], 1)], 1); s.put_c, s.put_h, s.put_a = [], [], []; s.lo = np.array(s.loot); s.trunks = np.nonzero((s.flags & LEAF > 0) & (s.form >= 3) & (s.form <= 4))[0]
        e = np.array(s.pairs); a, b = s.ways[e[:, 0]], s.ways[e[:, 1]]; n = np.maximum(2, (np.linalg.norm(b - a, axis=1) / .4).astype(int) + 1); s.steps = np.concatenate([(a[n == k][:, None] + (b[n == k] - a[n == k])[:, None] * np.linspace(0, 1, k)[None, :, None]).reshape(-1, 3) for k in np.unique(n)]); 
        def inside(q): return np.array([any(abs(e[0]) < h[3] / 2 + .3 and abs(e[1]) < h[4] / 2 + .3 for h in s.houses if abs(h[0] - x) + abs(h[2] - z) < 22 for e in [axes(h[7]) @ (x - h[0], z - h[2])]) for x, _, z in q])
        i = inside(s.ways); s.e = e; s.hard = i[e[:, 0]] | i[e[:, 1]] | (np.abs(a[:, 1] - b[:, 1]) > .2); s.cut = np.zeros(len(e), bool); s.of = np.concatenate([np.repeat(np.nonzero(n == k)[0], k) for k in np.unique(n)]); s.come(0, 0, 999)

    def come(s, x, z, r):
        """from now on only what lies within r of a spot is looked at"""
        c = np.array((x, z)); pick = lambda q: q[np.hypot(*(s.at2[q] - c).T) - s.reach[q] < r]; s.g, s.s, s.t = pick(s.grounds), pick(s.solids), pick(s.trunks); k = np.hypot(s.steps[:, 0] - x, s.steps[:, 2] - z) < r; s.w, s.wo = s.steps[k], s.of[k]; return s

    def floor(s, x, z):
        """the top of the ground at a spot, None over water"""
        q = s.g; b = s.box[q]; dx, dz = x - b[:, 0], z - b[:, 2]; u, v = dx * s.cos[q] - dz * s.sin[q], dx * s.sin[q] + dz * s.cos[q]; c = np.cos(b[:, 7]); k = (np.abs(u) <= b[:, 3] * c) & (np.abs(v) <= b[:, 5])
        return float((b[k, 1] + b[k, 4] * c[k] + u[k] * np.tan(b[k, 7])).max()) if k.any() else None

    def flat(s, c, h, A):
        """the ground under a foot: its height if it is even, else None"""
        g = [s.floor(*(c + A[0] * h[0] * a + A[1] * h[1] * b)) for a, b in ((0, 0), (1, 1), (1, -1), (-1, 1), (-1, -1), (1, 0), (-1, 0), (0, 1), (0, -1))]
        return None if None in g or max(g) - min(g) > .16 else min(g)

    def crossed(s, rects, y):
        """the ways a big thing stands on, or None when a door, a stair or the only way past would be lost"""
        k = (s.w[:, 1] > y - 1.7) & (s.w[:, 1] < y + 3.4); w, o = s.w[k][:, [0, 2]], s.wo[k]; hit = np.zeros(len(w), bool)
        for q, h, A in rects:
            d = np.hypot(*np.maximum(np.abs((w - q) @ A.T) - h, 0).T); hit |= d < .5
            if (s.hard[o] & (d < 1.1)).any(): return None
        lost = np.zeros(len(s.e), bool); lost[o[hit]] = True; lost |= s.cut; near = np.unique(s.wo); left = near[~lost[near]]; new = np.unique(o[hit]); ends = set()
        full = {int(q) for q in s.e[new].ravel() if any(np.hypot(*np.maximum(np.abs((s.ways[q][[0, 2]] - c) @ A.T) - h, 0)) < .5 for c, h, A in rects)}
        ends = {int(q) for q in s.e[new].ravel()} - full; root = {}
        def top(q):
            while root.setdefault(q, q) != q: q = root[q]
            return q
        for q in left: a, b = top(int(s.e[q, 0])), top(int(s.e[q, 1])); root[a] = b
        return new if len({top(q) for q in ends}) <= 1 and len(full) <= 6 else None

    def way_gap(s, rects, y):
        """how near a way comes to the solid rectangles"""
        w = s.w[(s.w[:, 1] > y - 1.7) & (s.w[:, 1] < y + 3.4)][:, [0, 2]]; best = 9.0
        for q, h, A in rects if len(w) else (): best = min(best, float(np.hypot(*np.maximum(np.abs((w - q) @ A.T) - h, 0).T).min()))
        return best

    def why_not(s, T, i, x, z, yaw, y=None, scale=1.0, wide=.12):
        """None when thing i may stand there, else the reason (and the height of its foot)"""
        A = axes(yaw); at = np.array((x, z)); lo, hi = T.lo[i][[0, 2]] * scale, T.hi[i][[0, 2]] * scale; mid = at + A[0] * (lo[0] + hi[0]) / 2 - A[1] * (lo[1] + hi[1]) / 2; half = (hi - lo) / 2; tall = T.hi[i][1] * scale; new = y is None
        rects = [(at + A[0] * b[0] * scale - A[1] * b[2] * scale, b[3:6:2] * scale / 2, A) for b in T.boxes[i] if b[1] - b[4] / 2 < 2.2] or [(mid, np.minimum(half, 1.0), A)]; foot = rects if T.names[i] in OPEN else [(mid, half, A)]
        if new: y = s.floor(*mid)
        if y is None: return 'water', 0
        if np.hypot(s.landings[:, 0] - mid[0], s.landings[:, 2] - mid[1]).min() < half.max() + 2.5: return 'landing', y
        l = s.lo[np.abs(s.lo[:, 1] - y) < 2.5][:, [0, 2]]
        if any((np.hypot(*np.maximum(np.abs((l - c) @ B.T) - h, 0).T) < .5).any() for c, h, B in foot): return 'loot', y
        if T.names[i] not in BIG and s.way_gap(rects, y) < .62: return 'way', y
        b = s.box[s.s]; k = s.s[(b[:, 1] + b[:, 4] > y + .12) & (b[:, 1] - b[:, 4] < y + tall)]
        for c, h, B in foot:
            if len(k) and apart(c, h + wide, B, s.at2[k], s.box[k][:, [3, 5]], s.AX[k]).min() < 0: return 'wall', y
            if s.put_c and apart(c, h + wide, B, np.array(s.put_c), np.array(s.put_h), np.array(s.put_a)).min() < 0: return 'thing', y
            t = s.box[s.t]; e = np.maximum(np.abs((t[:, [0, 2]] - c) @ B.T) - h, 0)
            if ((np.hypot(e[:, 0], e[:, 1]) < .5) & (np.abs(t[:, 1] - y) < 3)).any(): return 'tree', y
        if new:
            g = [s.floor(*c) for c, h, B in rects] if T.names[i] in OPEN else [s.flat(mid, half * .96, A)]; y = None if None in g or max(g) - min(g) > .12 else min(g)
            if y is None: return 'uneven', 0
            if T.names[i] in BIG:
                s.lost = s.crossed(rects, y)
                if s.lost is None: return 'way', y
        return None, y

    def keep(s, T, i, x, z, yaw, scale=1.0):
        A = axes(yaw); at = np.array((x, z)); lo, hi = T.lo[i][[0, 2]] * scale, T.hi[i][[0, 2]] * scale
        for c, h in [(at + A[0] * b[0] * scale - A[1] * b[2] * scale, b[3:6:2] * scale / 2) for b in T.boxes[i]] if T.names[i] in OPEN else [(at + A[0] * (lo[0] + hi[0]) / 2 - A[1] * (lo[1] + hi[1]) / 2, (hi - lo) / 2)]: s.put_c.append(c); s.put_h.append(h); s.put_a.append(A)


def wishes(m, T, say):
    """every wish at the nearest free spot; a wish may name more than one spot, the next one counts when the first is full"""
    def find(n, p, i, spots, why, size):
        for u, v, turn in zip(spots[::3], spots[1::3], spots[2::3]):
            m.come(*spot(p, u, v), 26)
            for r in np.arange(0, 13.01, .75):
                q = max(1, int(r * 5))
                for k in range(q):
                    a = k * 2 * math.pi / q + r; x, z = spot(p, u + r * math.cos(a), v + r * math.sin(a))
                    for more in (0, 90) if r > 3 else (0,):
                        yaw = p['turn'] + math.radians(turn + more); w, y = m.why_not(T, i, x, z, yaw, None, size)
                        if w is None and n > 8 and not 4.3 < y < 5.3: w = 'level'          # (a village's things stay off the ring road and off the bank)
                        if w is None: return x, y, z, yaw
                        why[w] = why.get(w, 0) + 1
    out = []
    for n, p in enumerate(m.places):
        for name, *spots in WISH.get(p['name'], ()):
            i, why, at = T.no[name], {}, None
            for size in SMALLER.get(name, (1.0,)):
                at = find(n, p, i, spots, why, size)
                if at is not None: break
            if at is None: say.append('%s: no room for %s near %s (%s)' % (p['name'], name, spots, why)); continue
            m.cut[m.lost if name in BIG else []] = True; m.keep(T, i, at[0], at[2], at[3], size); out.append((i, n, *at, size, size, size, 0, 0))
            if name == 'banyan': out.append((T.no['banyan_top'], n, *at, 1.0, 1.0, 1.0, 0, 0))
    return out


def stood(folder, m, T, was):
    """the big things of an earlier run on this very map: they stay where their bodies are (its ways are cut for them already), so that
    a second run changes nothing but looks. None for a map fresh from ../make_bay.py. `was`: the names of the things when that list was made"""
    path = os.path.join(folder, 'props', 'stands.bytes')
    if not m.body.any() or not os.path.exists(path): return None
    d = open(path, 'rb').read(); k, n, _ = struct.unpack_from('<Iii', d, 4)
    if k != key(m): return None
    all_ = [struct.unpack_from('<HbB7f', d, 16 + 32 * q) for q in range(n)]; big = [(T.no.get(was[i], T.no.get(was[i][:-2], -1)), p, *v, 0, 0) for i, p, f, *v in all_ if i < len(was) and not f & 1 and was[i] not in ('reeds', 'grass', 'flowers')]
    lost = [s for s in big if s[0] < 0 or any(not (m.body & (np.abs(m.box[:, :3] - b[:3]) < .02).all(1)).any() for b in bodies(T, s))]
    if lost: raise SystemExit('the things have other numbers than in the last list (%d of them do not stand in their bodies): give the old things.bytes with "was", or make the map anew' % len(lost))
    return big


def own_forms(m, T, out, taken):
    """the finished form of what the map itself has: plants, landmarks, crates, heaps of sacks, market stalls, boats"""
    R = np.random.default_rng(5); K, F, L, box = m.kind, m.flags, m.kind[:, 2], m.box; free = (K[:, 3] == 0) & ~np.isin(np.arange(len(K)), list(taken)); rgb = K[:, 4] << 16 | K[:, 5] << 8 | K[:, 6]
    where = lambda x, z: next((n for n, p in enumerate(m.places) if max(map(abs, own(p, x, z))) < (57 if n < 9 else 30)), -1)
    def put(name, x, y, z, yaw, sx, sy=None, sz=None, flag=1): out.append((T.no[name], where(x, z), x, y, z, yaw, sx, sy or sx, sz or sx, flag, 0))
    def take(k): taken.update(int(i) for i in np.nonzero(k)[0])
    def place(n): return next(p for p in m.places if p['name'] == n)
    def around(x, z, r): return np.hypot(box[:, 0] - x, box[:, 2] - z) < r
    # ---- plants: each on its own foot, as high and as turned as the map says; none grows through a thing
    feet = [(np.array((q[2], q[4])) + A[0] * (lo[0] + hi[0]) / 2 - A[1] * (lo[2] + hi[2]) / 2, (hi[0] - lo[0]) / 2 + .3, (hi[2] - lo[2]) / 2 + .3, A) for q in out if not T.names[q[0]].startswith('banyan') for A, lo, hi in [(axes(q[5]), T.lo[q[0]] * q[6:9], T.hi[q[0]] * q[6:9])]]
    def on_foot(x, z): return any(abs(u) < a and abs(v) < b for c, a, b, A in feet for u, v in [A @ (np.array((x, z)) - c)])
    def in_thing(x, y, z, wide):
        """does a plant's foot stand in one of the big things or in a solid shape of the map itself (a crate, a wall, a heap)?"""
        if on_foot(x, z): return True
        q = m.come(x, z, 3).s; b = box[q]; e = np.abs(np.einsum('nij,nj->ni', m.AX[q], np.array((x, z)) - b[:, [0, 2]])) - b[:, [3, 5]]
        return bool(((e < wide).all(1) & (b[:, 1] + b[:, 4] > y + .3) & (b[:, 1] - b[:, 4] < y + .5)).any())
    fields = place('RICE STEPS'); rice, inside = [], []
    for i in np.nonzero(m.form >= 3)[0]:
        f, (x, y, z, hx, hy, hz, yaw, pitch) = m.form[i], box[i]
        if f > 7 or K[i, 3] > 0: continue
        if f > 4 and in_thing(x, y, z, {5: .3, 6: .5}.get(f, .05)): taken.add(int(i)); inside.append(f); continue
        if y > 1.9: g = m.come(x, z, 3).floor(x, z); y = g if g is not None and .15 < y - g < 2.2 else y            # (a few stand at the end of a bank, over its edge: down to the ground)
        if f == 3: put('palm' if hy < 8.4 else 'palm_tall', x, y - .1, z, yaw, hy / (7.6 if hy < 8.4 else 10.2))
        elif f == 4: put('tree', x, y - .1, z, yaw, hx / 3.0 * .98, hy / 6.4, hx / 3.0 * .98)
        elif f == 5: put('banana_plant', x, y - .05, z, R.uniform(0, 6.28), hy / 2.35)
        elif f == 6: put('bamboo', x, y - .05, z, R.uniform(0, 6.28), hy / 6.4)
        elif rgb[i] == 0x8AA455 and abs(y - 4.8) < .02 and math.hypot(x - fields['x'], z - fields['z']) < 45: rice.append((x, y, z))
        elif y < 1.9: put('reeds', x, max(y - .15, -.45), z, R.uniform(0, 6.28), hx / 1.9, hy / 1.45, hx / 1.9)       # (a clump of five, 2.6 m broad)
        else: put('grass', x, y - .05, z, R.uniform(0, 6.28), hx / 1.1, hy / .8, hx / 1.1)
        taken.add(int(i))
    own_r = np.random.default_rng(11)
    for i in np.nonzero((m.form == 2) & (L == 10) & (F == 2) & (K[:, 3] == 0) & (box[:, 3] < .65) & (box[:, 4] < .4))[0]:          # the stones in the mud: the map drives them .25 m into the bank
        x, y, z, r, h = box[i, :5]; put('stone', x, y - h + .24, z, own_r.uniform(0, 6.28), r / .45, max(.62, (2 * h - .12) / .46), r / .40); taken.add(int(i))
    kept = []
    for x, y, z in rice:
        if all(math.hypot(x - a, z - b) > 1.75 for a, b in kept): kept.append((x, z)); put('rice', x, y - .02, z, R.integers(4) * math.pi / 2 + R.uniform(-.1, .1), R.uniform(.8, .95))
    kept = []; pads = (m.form == 2) & (L == 12) & (F & DETAIL > 0) & (box[:, 4] < .05) & free
    for i in np.nonzero(pads)[0]:
        x, y, z = box[i, :3]
        if not on_foot(x, z) and all(math.hypot(x - a, z - b) > 1.5 for a, b in kept): kept.append((x, z)); put('lotus', x, y - .01, z, R.uniform(0, 6.28), R.uniform(.75, 1.05))
        take(pads & around(x, z, .3) | (m.form == 2) & (F & DETAIL > 0) & around(x, z, .3) & (box[:, 1] < 5.5) & (box[:, 1] > 4.9))
    print('plants that stood inside a thing or a wall, left out: %d' % len(inside))
    # ---- the landmarks, in their own measure (the walls behind the cinema's front stay)
    def mark(name, p, u, v, r, low, y, turn=0.0, k=1.0, but=None):
        x, z = spot(p, u, v); q = around(x, z, r) & (box[:, 1] - box[:, 4] >= low - .01) & (F & GROUND == 0) & free & (np.maximum(box[:, 3], box[:, 5]) < 7) & (box[:, 1] + box[:, 4] > low + .3)
        if but is not None: q &= but
        if q.sum() < 3: raise SystemExit(name + ' is not where it was')
        take(q); put(name, x, y, z, p['turn'] + math.radians(turn), k)
    P = place('BRICK FIELD'); i = min(np.nonzero((m.form == 2) & (box[:, 3] > 2.2) & (L == 1))[0], key=lambda i: math.hypot(*own(P, box[i, 0], box[i, 2]))); mark('chimney', P, *own(P, box[i, 0], box[i, 2]), 2.2, 7.8, 7.8)
    for name, k in (('PUMP HOUSE', 1.0), ('COACH YARD', .63)):
        P = place(name); q = [i for i in np.nonzero((m.form == 2) & (L == 5) & (np.abs(box[:, 3] - 2.7 * k) < .06) & (np.abs(box[:, 4] - 1.9 * k) < .15))[0] if max(map(abs, own(P, box[i, 0], box[i, 2]))) < 45]
        i = q[0]; low = 7.8 if k == 1 else 2.0; mark('tank', P, *own(P, box[i, 0], box[i, 2]), 3.6 * k, low, low, 0, k)
    P = place('BUS STAND'); i = next(i for i in np.nonzero((m.form == 0) & (np.abs(box[:, 3] - 1.7) < .01) & (np.abs(box[:, 4] - 6.5) < .1))[0]); mark('clock', P, *own(P, box[i, 0], box[i, 2]), 2.4, 7.8, 7.8)
    P = place('CINEMA'); i = next(i for i in np.nonzero((m.form == 0) & (np.abs(box[:, 3] - 6.7) < .01) & (np.abs(box[:, 5] - .25) < .01) & (box[:, 1] > 13))[0]); yaw = box[i, 6]; front = axes(yaw)[1]
    c = box[i, [0, 2]] - front * .25; d = np.stack([box[:, 0] - c[0], box[:, 2] - c[1]], 1); ahead = d @ front; side = np.abs(d @ axes(yaw)[0])
    q = (side < 7) & (ahead > -.4) & (ahead < 3) & (box[:, 1] - box[:, 4] > 10.8) & (F & GROUND == 0) & free & ((np.minimum(box[:, 3], box[:, 5]) > .2) | (box[:, 1] - box[:, 4] > 13.55)) & (np.minimum(box[:, 3], box[:, 5]) != .125)
    q |= (side < 3.05) & (ahead > .05) & (ahead < .25) & (np.abs(box[:, 1] - 12.35) < .5) & (m.form != 8)          # (the small board under the painted one says the same words: all of it or nothing, strokes of its letters too)
    take(q); put('cinema', c[0], 7.8, c[1], yaw, 1.0)
    # ---- crates, heaps of sacks, stalls, boats
    small = (m.form == 0) & (F == SOLID) & free & (box[:, 7] == 0) & (np.abs(box[:, 3] - box[:, 5]) < .02) & (box[:, 3] > .42) & (box[:, 3] < .7) & (np.abs(box[:, 4] - box[:, 3]) < .08) & ((L == 11) | (L == 14))
    for i in np.nonzero(small)[0]: x, y, z, hx, hy, hz, yaw = box[i, :7]; put('sacks' if L[i] == 14 or rgb[i] == 0xA8946C else 'crate', x, y - hy, z, yaw + int(R.integers(4)) * math.pi / 2, hx / (.6 if L[i] != 14 else .57), hy / (.6 if L[i] != 14 else .56)); taken.add(int(i))
    heap = (m.form == 0) & (F == SOLID) & free & (L == 14) & (np.abs(box[:, 3] - 1.1) < .02) & (np.abs(box[:, 5] - .45) < .02)
    for i in np.nonzero(heap)[0]: x, y, z, hx, hy, hz, yaw = box[i, :7]; put('sack_wall', x, y - hy, z, yaw + int(R.integers(2)) * math.pi, hx / 1.5, hy / .6, hz / .58); taken.add(int(i))
    for i in np.nonzero((m.form == 0) & (F == 0) & free & (L == 14) & (np.abs(box[:, 5] - 2.0) < .02) & (box[:, 3] > 1.5) & (box[:, 3] < 1.8) & (box[:, 1] < 5))[0]:
        x, y, z, yaw = *box[i, :3], box[i, 6]; a = yaw + math.pi / 2; q = around(x, z, 2.3) & (box[:, 1] + box[:, 4] < 4.9) & (box[:, 1] - box[:, 4] > 1.9) & (np.maximum(box[:, 3], box[:, 5]) < 2.1) & (F & GROUND == 0) & free & (m.form <= 2); put('market_stall', x, 2.0, z, a, 1.15); take(q)
    for i in np.nonzero((m.form == 0) & (F == 0) & free & (L == 2) & (np.abs(box[:, 3] - 2.7) < .02) & (np.abs(box[:, 5] - .72) < .02))[0]:
        x, y, z, yaw = *box[i, :3], box[i, 6]; put('boat', x, y - .2, z, yaw + int(R.integers(2)) * math.pi, 1.2); take(around(x, z, 3.6) & (F == 0) & free & (m.form == 0) & (np.abs(box[:, 1] - y) < 2) & ((L == 2) | (L == 9)))
    # ---- the great pipes over the wall at the pumps: lengths of pipe end to end; each is made for one slope and bends a little to the map's
    for i in np.nonzero((m.form == 0) & (F == SOLID) & free & (L == 15) & (np.abs(box[:, 4] - .65) < .01) & (np.abs(box[:, 5] - .65) < .01) & (box[:, 3] > 4) & (np.abs(box[:, 7]) > .25) & (np.abs(box[:, 7]) < .65))[0]:
        x, y, z, hx, yaw, pitch = box[i, [0, 1, 2, 3, 6, 7]]; name = min(PIPES, key=lambda n: abs(PIPES[n] - abs(pitch))); n = round(2 * hx / LENGTH); part = 2 * hx / n; a = axes(yaw)[0] * math.cos(pitch); high = part * abs(math.sin(pitch)) / (LENGTH * math.sin(PIPES[name]))
        for f in (np.arange(n) - (n - 1) / 2) * part: put(name, x + a[0] * f, y + math.sin(pitch) * f - LIFT[name] * high, z + a[1] * f, yaw + (math.pi if pitch < 0 else 0), part * math.cos(pitch) / (LENGTH * math.cos(PIPES[name])), high, 1.0)
        taken.add(int(i))
    # ---- reeds where the land goes into the river
    for i in np.nonzero((F & GROUND > 0) & (np.abs(box[:, 7]) > .1) & (box[:, 1] - np.abs(np.sin(box[:, 7])) * box[:, 3] < .9) & (box[:, 1] < 6) & (box[:, 5] > 2.5))[0]:
        x, y, z, hx, hy, hz, yaw, pitch = box[i]; s = math.sin(pitch); f = (1.0 - (y + hy * math.cos(pitch))) / s
        if abs(f) > hx: continue
        A = axes(yaw)
        for w in np.arange(-hz + .6, hz - .5, 2.4):
            if R.random() < .55: continue
            p = np.array((x, z)) + A[0] * (f * math.cos(pitch) + R.uniform(-.5, .5)) + A[1] * (w + R.uniform(-.6, .6)); g = m.come(*p, 3).floor(*p)
            if g is None or not .45 < g < 1.6 or np.hypot(m.landings[:, 0] - p[0], m.landings[:, 2] - p[1]).min() < 6 or m.way_gap([(p, np.array((.3, .3)), A)], g) < 1.5: continue
            put('reeds', p[0], max(g - .2, -.45), p[1], R.uniform(0, 6.28), R.uniform(.55, .8), R.uniform(.75, 1.15), None, 0)


def meadow(folder, m, T, out):
    """loose bunches of tall grass and small flowers on the open green, thicker where it is dark beside walls, banks and trees and nobody
    walks: never on a way of the bots, at a landing, in a house or in a thing"""
    im = np.asarray(Image.open(os.path.join(folder, 'bay_ground.png')).convert('RGB')).astype(float); n = len(im); R = np.random.default_rng(17); at = lambda x, z: im[min(n - 1, max(0, int((z + 200) / 400 * n))), min(n - 1, max(0, int((x + 200) / 400 * n)))]
    green = lambda c: c[1] > c[0] * 1.07 and c[1] > c[2] * 1.30; put = []; big = [q for q in out if not T.plant[q[0]]]
    feet = [(np.array((q[2], q[4])) + A[0] * (lo[0] + hi[0]) / 2 - A[1] * (lo[2] + hi[2]) / 2, (hi[0] - lo[0]) / 2 + .4, (hi[2] - lo[2]) / 2 + .4, A) for q in big for A, lo, hi in [(axes(q[5]), T.lo[q[0]] * q[6:9], T.hi[q[0]] * q[6:9])]]
    def good(x, z):
        if not green(at(x, z)): return None
        m.come(x, z, 4); y = m.floor(x, z)
        if y is None or y < 1.9 or np.hypot(m.landings[:, 0] - x, m.landings[:, 2] - z).min() < 3.5: return None
        if len(m.w) and (np.hypot(m.w[:, 0] - x, m.w[:, 2] - z)[np.abs(m.w[:, 1] - y) < 2.5] < 1.1).any(): return None
        if any(abs(e[0]) < h[3] / 2 + .5 and abs(e[1]) < h[4] / 2 + .5 for h in m.houses if abs(h[0] - x) + abs(h[2] - z) < 24 for e in [axes(h[7]) @ (x - h[0], z - h[2])]): return None
        if any(abs(u) < a and abs(v) < b for c, a, b, A in feet if abs(c[0] - x) + abs(c[1] - z) < 16 for u, v in [A @ (np.array((x, z)) - c)]): return None
        b = m.box[m.s]; e = np.abs(np.einsum('nij,nj->ni', m.AX[m.s], np.array((x, z)) - b[:, [0, 2]])) - b[:, [3, 5]]
        if ((e < .35).all(1) & (b[:, 1] + b[:, 4] > y + .2) & (b[:, 1] - b[:, 4] < y + .6)).any(): return None
        q = [m.floor(x + a, z + b) for a, b in ((.5, 0), (-.5, 0), (0, .5), (0, -.5))]; return None if None in q or max(q) - min(q) > .45 else min(y, *(v + .12 for v in q))
    for x, z in R.uniform(-192, 192, (6000, 2)):
        if len(put) >= MEADOW: break
        if R.random() > (.85 if at(x, z)[1] < 92 else .45): continue
        flowers = R.random() < .28; k = R.uniform(.62, 1.0)
        for a, b in R.normal(0, 1.15, (int(R.integers(3, 9)), 2)):
            y = good(x + a, z + b)
            if y is None or any(abs(q[1] - x - a) + abs(q[3] - z - b) < .7 for q in put[-9:]): continue
            v = flowers and R.random() < .7; s = k * R.uniform(.8, 1.15); put.append(('flowers' if v else 'grass', x + a, y - .05, z + b, s, s * R.uniform(.85, 1.2)))
    for name, x, y, z, s, h in put: out.append((T.no[name], next((q for q, p in enumerate(m.places) if max(map(abs, own(p, x, z))) < (57 if q < 9 else 30)), -1), x, y, z, R.uniform(0, 6.28), s, h, s, 0, 0))
    return len(put)


def given(m, T, out, taken, say):
    """places.json, written by ../make_bay.py: simple things of the map that have a finished form here: [name, x, y, z, turn, first shape,
    how many]. Their bodies stay as they are; the finished form is fitted to them"""
    path = os.path.join(HERE, 'places.json')
    for name, x, y, z, yaw, first, many in json.load(open(path)) if os.path.exists(path) else ():
        q = np.arange(first, first + many); floor = m.come(x, z, 3).floor(x, z); taken.update(int(v) for v in q if not m.flags[v] & HIDDEN)
        if floor is not None and floor - y > .6: say.append('%s of the map at %.1f, %.1f stands inside the ground: left out' % (name, x, z)); continue
        if floor is not None and floor - y > .1: y = floor - .05                                  # (a boat drawn up on the bank)
        i = T.no[name]; A = axes(yaw); b = m.box[q]; d = (b[:, [0, 2]] - (x, z)) @ A.T; t = b[:, 6] - yaw; c, e = np.abs(np.cos(t)), np.abs(np.sin(t)); hx, hz = b[:, 3] * c + b[:, 5] * e, b[:, 3] * e + b[:, 5] * c
        wide = np.array([(d[:, 0] + hx).max() - (d[:, 0] - hx).min(), (b[:, 1] + b[:, 4]).max() - y, (d[:, 1] + hz).max() - (d[:, 1] - hz).min()]); k = np.clip(wide / (T.hi[i] - np.minimum(T.lo[i], (99, 0, 99))), .8, 1.3)
        out.append((i, next((n for n, p in enumerate(m.places) if max(map(abs, own(p, x, z))) < (57 if n < 9 else 30)), -1), x, y, z, yaw, *k, 1, 0))


def key(m):
    """a number that changes when a shape of the map moves (the bodies of the things do not count): BayPropList.Key is its twin"""
    h = 2166136261
    for i in np.nonzero(~m.body)[0]:
        for q in struct.unpack('<3I', struct.pack('<3f', *m.box[i, [0, 2, 4]])): h = (h ^ q) * 16777619 & 0xffffffff
    return h


def bodies(T, s):
    """the solid boxes of one standing thing in the map's measure"""
    i, n, x, y, z, yaw, sx, sy, sz, flag, _ = s; A = axes(yaw); k = np.array((sx, sy, sz)); out = []
    for b in T.boxes[i]: c = b[:3] * k; h = b[3:] * k / 2; p = np.array((x, z)) + A[0] * c[0] - A[1] * c[2]; out.append([*(round(float(q), 3) for q in (p[0], y + c[1], p[1], *h)), round(float(yaw % (2 * math.pi)), 5)])
    return out


def write(folder, m, T, out, taken, fresh):
    d = bytearray(b'BST1') + struct.pack('<Iii', key(m), len(out), len(taken))
    for i, n, x, y, z, yaw, sx, sy, sz, flag, _ in out: d += struct.pack('<HbB7f', i, n, flag | (2 if flag == 0 and len(T.boxes[i]) else 0), x, y, z, yaw % (2 * math.pi), sx, sy, sz)
    rank = np.cumsum(~m.body) - 1; d += rank[sorted(taken)].astype('<u2').tobytes()                      # counted without the things' bodies: they may come and go
    open(os.path.join(folder, 'props', 'stands.bytes'), 'wb').write(d)
    if not fresh: return len(d), (int(m.body.sum()), 0, 0)                                               # (the map holds the bodies already, to the millimetre)
    return len(d), into_map(os.path.join(folder, 'bay.bytes'), m, [q for s in out if s[9] == 0 or T.names[s[0]] in ('cinema', 'chimney') for q in bodies(T, s)])


def on_way(m, b, wide):
    """the points of the ways (all steps along them) that come nearer than `wide` to a body"""
    x, y, z, hx, hy, hz, yaw = b; k = np.nonzero((np.abs(m.steps[:, 0] - x) < 12) & (np.abs(m.steps[:, 2] - z) < 12) & (m.steps[:, 1] > y - hy - 1.7) & (m.steps[:, 1] < y + hy - .1))[0]
    return k[np.hypot(*np.maximum(np.abs((m.steps[k][:, [0, 2]] - (x, z)) @ axes(yaw).T) - (hx, hz), 0).T) < wide]


def into_map(path, m, boxes):
    """the bodies become hidden solid shapes at the end of the map's own list, in the colour that says so (those of an earlier run go),
    and the few ways that a big thing stands on go: `crossed` has seen to it that there is another way round"""
    d = m.data; n = list(struct.unpack_from('<10i', d, 4)); at = 44
    for _ in range(n[0]): at += 3 + d[at]
    end = at + 40 * n[1]; own = [q for q in (d[i:i + 40] for i in range(at, end, 40)) if not (q[1] & HIDDEN and q[4:7] == b'\1\2\3')]
    new = [struct.pack('<8B8f', 0, SOLID | HIDDEN, 11, 0, 1, 2, 3, 0, *b, 0.0) for b in boxes]; n[1] = len(own) + len(new); cut = np.zeros(len(m.e), bool)
    for b in boxes: cut[m.of[on_way(m, b, .42)]] = True
    left = m.e[~cut]; top = list(range(len(m.ways)))
    def root(q):
        while top[q] != q: top[q] = top[top[q]]; q = top[q]
        return q
    for a, b in left: top[root(int(a))] = root(int(b))
    one = np.array([root(q) for q in range(len(top))]); most = np.bincount(one[left[:, 0]]).argmax(); left = left[one[left[:, 0]] == most]          # (a corner that a big thing shuts off is no way any more)
    stay = np.zeros(len(m.ways), bool); stay[left.ravel()] = True; no = np.cumsum(stay) - 1; n[7], n[8] = int(stay.sum()), len(left); w = m.ways_at; e = w + 12 * len(m.ways) + 4 * len(m.e)
    open(path, 'wb').write(d[:4] + struct.pack('<10i', *n) + d[44:at] + b''.join(own + new) + d[end:w] + m.ways[stay].astype('<f4').tobytes() + no[left].astype('<u2').tobytes() + d[e:]); return len(new), len(m.ways) - n[7], len(m.e) - n[8]


def shade(path, T, out):
    """a soft shade in the ground's own picture under all that stands on it, so that nothing seems to float; once: the picture keeps a note"""
    im = Image.open(path)
    if im.info.get('things'): return 0
    a = np.array(im); n = a.shape[0]; k = n / 400.0; light = np.ones((n, n)); X = (np.arange(n) + .5) / k - 200; done = 0
    for i, _, x, y, z, yaw, sx, sy, sz, flag, _ in out:
        name = T.names[i]; foot, dark = {'palm': (.5, .30), 'palm_tall': (.5, .30), 'tree': (2.3, .34), 'banyan_top': (5.0, .42), 'banana_plant': (.7, .30), 'bamboo': (.9, .34)}.get(name, (0, 0 if T.plant[i] or y > 9 else .46))
        if not dark: continue
        A = axes(yaw); lo, hi = T.lo[i][[0, 2]] * (sx, sz), T.hi[i][[0, 2]] * (sx, sz); mid, h = ((x, z), np.zeros(2)) if foot else (np.array((x, z)) + A[0] * (lo[0] + hi[0]) / 2 - A[1] * (lo[1] + hi[1]) / 2, np.maximum((hi - lo) / 2 - .1, .05)); soft = foot or .45; r = float(h.max()) * 1.42 + soft * 2.2
        c0, c1 = np.searchsorted(X, (mid[0] - r, mid[0] + r)); r0, r1 = np.searchsorted(X, (mid[1] - r, mid[1] + r)); gx, gz = np.meshgrid(X[c0:c1], X[r0:r1])
        if gx.size: d = np.stack([gx - mid[0], gz - mid[1]], 2) @ A.T; e = np.hypot(*np.moveaxis(np.maximum(np.abs(d) - h, 0), 2, 0)); q = light[r0:r1, c0:c1]; np.minimum(q, 1 - dark * np.exp(-(e / soft) ** 2), out=q); done += 1
    a[..., :3] = np.clip(a[..., :3] * light[..., None] + .5, 0, 255); note = PngImagePlugin.PngInfo(); note.add_text('things', str(done)); Image.fromarray(a, im.mode).save(path, pnginfo=note, optimize=True); return done


def main(folder, check=False):
    m, T, say = Map(os.path.join(folder, 'bay.bytes')), Things(os.path.join(folder, 'props', 'things.bytes')), []
    if check:
        d = open(os.path.join(folder, 'props', 'stands.bytes'), 'rb').read(); k, n, t = struct.unpack_from('<Iii', d, 4)
        if k != key(m): say.append('the map has changed: run place.py again')
        for q in range(n):
            i, p, f, *v = struct.unpack_from('<HbB7f', d, 16 + 32 * q)
            if not f & 2: continue
            w, y = m.come(v[0], v[2], 14).why_not(T, i, v[0], v[2], v[3], v[1], v[4], .05); m.keep(T, i, v[0], v[2], v[3], v[4])
            for b in bodies(T, (i, p, *v, 0, 0)):
                if len(on_way(m, b, .40)): w = w or 'a way of the bots'
                if not (m.body & (np.abs(m.box[:, :3] - b[:3]) < .02).all(1)).any(): w = w or 'the map does not hold its body'
            if w: say.append('%s at %.1f, %.1f: %s' % (T.names[i], v[0], v[2], w))
        print('%d stand, %d of the map\'s shapes get a new form, %d faults' % (n, t, len(say))); print('\n'.join(say)); sys.exit(1 if say else 0)
    taken, there = set(), []; given(m, T, there, taken, say); big = stood(folder, m, T, Things(sys.argv[sys.argv.index('was') + 1]).names if 'was' in sys.argv else T.names); out = (wishes(m, T, say) if big is None else big) + there; own_forms(m, T, out, taken); green = meadow(folder, m, T, out); size = write(folder, m, T, out, taken, big is None); ground = os.path.join(folder, 'bay_ground.png'); n = shade(ground, T, out) if os.path.exists(ground) else 0; print('\n'.join(say)); print('shade under', n); c = {}
    for s in out: c.setdefault(m.places[s[1]]['name'] if s[1] >= 0 else 'SHORE', {}).setdefault(T.names[s[0]], []).append(1)
    for n, q in c.items(): print('%-15s %s' % (n, ', '.join('%s %d' % (k, len(v)) for k, v in q.items())))
    print('grass and flowers on the open green: %d' % green)
    print('stands %d, new forms for %d shapes, %d bytes, %d bodies, %d points and %d ways less' % (len(out), len(taken), size[0], *size[1]))


if __name__ == '__main__': main(sys.argv[1], 'check' in sys.argv[2:])
