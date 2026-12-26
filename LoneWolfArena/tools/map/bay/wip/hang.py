# hang.py <folder with bay.bytes and props/>: what touches nothing that stands on the ground (drawn shapes and finished things)
import json, math, os, struct, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path[:0] = [HERE, os.path.join(HERE, '..'), os.path.join(HERE, '..', 'props')]
sys.dont_write_bytecode = True
import faces, place
F = sys.argv[1]; d, at, e = faces.read(F + '/bay.bytes'); n = len(e); gone = faces.taken(F, n)
raw = open(F + '/props/stands.bytes', 'rb').read(); _, k, m = struct.unpack_from('<Iii', raw, 4)
T = next(v for v in vars(place).values() if isinstance(v, type) and 'boxes' in (v.__init__.__code__.co_names if hasattr(v, '__init__') and hasattr(v.__init__, '__code__') else ()))(F + '/props/things.bytes')
names = [a for a, _ in sorted(T.no.items(), key=lambda q: q[1])] if hasattr(T, 'no') else []
st = [struct.unpack_from('<HbB7f', raw, 16 + 32 * i) for i in range(k)]
print('stands', k, 'names', len(names), [q for q in dir(T) if not q.startswith('_')])
# everything drawn: my shapes that no finished thing replaces, and each finished thing as one box of its size
H_ = 16
fm = e[next(q for q in e.dtype.names if q in ('form', 'type', 't'))]
own = np.nonzero((e["flags"] & H_ == 0) & ~gone & ((fm < 3) | (fm == 8)))[0]          # (plants stand on the ground by themselves; a sign, smoke, birds: not asked)
c_, h_, y_, p_ = (e[q][own].astype(float).copy() for q in ('c', 'h', 'yaw', 'pitch')); w_ = fm[own] == 8; d_ = h_[w_] - c_[w_]; l_ = np.maximum(np.linalg.norm(d_, axis=1), 1e-6)      # a wire: from one end to the other
c_[w_] = (c_[w_] + h_[w_]) / 2; h_[w_] = np.stack([l_ / 2, np.full(len(l_), .03), np.full(len(l_), .03)], 1); y_[w_] = np.arctan2(-d_[:, 2], d_[:, 0]); p_[w_] = np.arcsin(np.clip(d_[:, 1] / l_, -1, 1)); print('odd sizes', int((h_ < 0).any(1).sum()), 'wires', int(w_.sum()))
C = [c_]; H = [h_]; Y = [y_]; P = [p_]; what = [('shape', int(i)) for i in own]
for s in st:
    i, x, y, z, yaw, sx, sy, sz = s[0], *s[3:]; lo, hi = T.lo[i] * (sx, sy, sz), T.hi[i] * (sx, sy, sz); c, h = (lo + hi) / 2, np.abs(hi - lo) / 2; A = place.axes(yaw)
    p = np.array((x, z)) + A[0] * c[0] - A[1] * c[2]; C.append(np.array([[p[0], y + c[1], p[1]]])); H.append(h[None]); Y.append(np.array([yaw])); P.append(np.array([0.0])); what.append(('thing', names[i]))
C, H, Y, P = np.concatenate(C), np.concatenate(H), np.concatenate(Y), np.concatenate(P); N = len(C)
cy, sy, cp, sp, z0 = np.cos(Y), np.sin(Y), np.cos(P), np.sin(P), np.zeros(N)
A = np.stack([np.stack([cy * cp, sp, -sy * cp], 1), np.stack([-cy * sp, cp, sy * sp], 1), np.stack([sy, z0, cy], 1)], 1)
R = np.einsum('nij,ni->nj', np.abs(A), H); lo, hi = C - R, C + R; TOL = .05; cells = {}
for i in range(N):
    for a in range(int((lo[i, 0] + 400) // 6), int((hi[i, 0] + 400) // 6) + 1):
        for b in range(int((lo[i, 2] + 400) // 6), int((hi[i, 2] + 400) // 6) + 1): cells.setdefault((a, b), []).append(i)
cells = {q: np.array(v) for q, v in cells.items()}; up = list(range(N))
def root(i):
    while up[i] != i: up[i] = up[up[i]]; i = up[i]
    return i
def touch(i, k):
    D = C[k] - C[i]; ok = np.ones(len(k), bool); Ai, Hi = A[i], H[i] + TOL / 2; Ak, Hk = A[k], H[k] + TOL / 2
    for q in range(3):
        L = Ai[q]; ok &= np.abs(D @ L) <= Hi[q] + (np.abs(np.einsum('kaj,j->ka', Ak, L)) * Hk).sum(1)
        L = Ak[:, q]; ok &= np.abs((D * L).sum(1)) <= Hk[:, q] + (np.abs(L @ Ai.T) * Hi).sum(1)
    return k[ok]
for i in range(N):
    k = np.unique(np.concatenate([cells[q] for q in ((a, b) for a in range(int((lo[i, 0] + 400) // 6), int((hi[i, 0] + 400) // 6) + 1) for b in range(int((lo[i, 2] + 400) // 6), int((hi[i, 2] + 400) // 6) + 1))]))
    k = k[(k > i) & (lo[k] <= hi[i] + TOL).all(1) & (hi[k] >= lo[i] - TOL).all(1)]
    if len(k):
        for j in touch(i, k): a, b = root(i), root(int(j)); up[a] = b
flag = np.zeros(N, 'i4'); flag[:len(own)] = e['flags'][own]; roots = {}
for i in range(N): roots.setdefault(root(i), []).append(i)
big = max(roots.values(), key=len); print('drawn', N, 'groups', len(roots), 'the land', len(big))
def spot(i): f = min(M, key=lambda q: math.hypot(q[1] - C[i, 0], q[2] - C[i, 2])); return '%s %+.1f %+.1f' % (f[0], C[i, 0] - f[1], C[i, 2] - f[2])
M = [(p['name'], p['x'], p['z']) for p in json.load(open(F + '/places_mid.json'))] if os.path.exists(F + '/places_mid.json') else [('at', 0, 0)]
LAYER = 'PLASTER BRICK PLANK IRON TILE CONCRETE EARTH GRASS ROAD THATCH STONE CRATE LEAVES BARK SACK PANEL STAIRS BAGS'.split()
out = [g for g in roots.values() if g is not big and not any(flag[i] & 4 for i in g)]; out.sort(key=lambda g: -max(H[i].max() for i in g))
PL = [(p[0], p[2], p[3]) for p in __import__('rd').read(F + '/bay.bytes')['places']][:9]
def where(x, z): f = min(PL, key=lambda q: max(abs(q[1] - x), abs(q[2] - z))); return f[0] if max(abs(f[1] - x), abs(f[2] - z)) < 46 else 'river land'
rows = []
for g in out:
    G = set(g); low = min(g, key=lambda q: lo[q, 1]); y = lo[low, 1]; best = -9.0
    for q in g:                                                          # what lies under any part of it that is about as low
        if lo[q, 1] > y + .4: continue
        for a in range(int((lo[q, 0] + 400) // 6), int((hi[q, 0] + 400) // 6) + 1):
            for b in range(int((lo[q, 2] + 400) // 6), int((hi[q, 2] + 400) // 6) + 1):
                k = cells.get((a, b), np.zeros(0, int)); k = k[(hi[k, 1] <= lo[q, 1] + .12) & (lo[k, 0] < C[q, 0] + H[q].min()) & (hi[k, 0] > C[q, 0] - H[q].min()) & (lo[k, 2] < C[q, 2] + H[q].min()) & (hi[k, 2] > C[q, 2] - H[q].min())]
                for j in k:
                    if int(j) not in G: best = max(best, hi[j, 1])
    i = max(g, key=lambda q: H[q].prod()); w = what[i]; rows.append((y - best, len(g), i, w, float(y), max(float(H[q].max()) for q in g), w_[i] if i < len(own) else False))
kind = {}
for gap, n, i, w, y, big_, wire in rows:
    nm = w[1] if w[0] == 'thing' else ('WIRE ' if wire else '') + LAYER[e['layer'][w[1]]] + ' %02X%02X%02X' % tuple(e['rgb'][w[1]]); kind.setdefault((nm, w[0] == 'thing' or tuple((2 * H[i]).round(1))), []).append((round(gap, 2), n, C[i].round(1).tolist(), where(C[i, 0], C[i, 2]), i))
sel = [(q, [r for r in v if r[0] > .12]) for q, v in kind.items()]; sel = [q for q in sel if q[1] and q[0][0] != 'boat']; sel.sort(key=lambda q: -len(q[1]))
print('kinds that float', len(sel), 'groups', sum(len(v) for _, v in sel))
for (nm, size), v in sel[:int(sys.argv[2]) if len(sys.argv) > 2 else 60]: print(len(v), nm, size if size is not True else 'thing', 'gap', min(r[0] for r in v), 'to', max(r[0] for r in v), 'e.g.', [(r[3], r[2], r[0]) for r in v[:2]])
