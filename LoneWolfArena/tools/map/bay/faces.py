"""MONSOON BAY, the last step after make_bay.py and props/place.py: which sides of the map's boxes nobody ever sees, because they stand
on the ground, against a wall or inside another box. It writes them into the eighth byte of each shape in bay.bytes (one bit a side, in
the box's own axes: 1 back, 2 front, 4 left, 8 right, 16 top, 32 bottom) and the app leaves them out. Without this step all sides are
drawn and nothing breaks.
python3 faces.py <folder with bay.bytes and props/>"""
import os, struct, sys
import numpy as np

SOLID, DETAIL, GROUND, LEAF, HIDDEN = 1, 2, 4, 8, 16
SIDES = ((2, -1), (2, 1), (0, -1), (0, 1), (1, 1), (1, -1))                 # the bit's axis and direction
OUT, STEP, NEAR = 0.015, 0.25, 0.012                                          # how far before a side one looks, how closely, how near to its edges


def read(path):
    d = bytearray(open(path, 'rb').read()); n = struct.unpack_from('<10i', d, 4); at = 44
    for _ in range(n[0]): at += 1 + d[at] + 2
    e = np.frombuffer(d, np.dtype([('form', 'u1'), ('flags', 'u1'), ('layer', 'u1'), ('group', 'u1'), ('rgb', 'u1', 3), ('hides', 'u1'), ('c', '<f4', 3), ('h', '<f4', 3), ('yaw', '<f4'), ('pitch', '<f4')]), n[1], at)
    return d, at, e


def taken(folder, n):
    """the shapes that props/stands.bytes draws in a finished form of its own"""
    path = os.path.join(folder, 'props', 'stands.bytes'); t = np.zeros(n, bool)
    if os.path.exists(path):
        d = open(path, 'rb').read(); _, k, m = struct.unpack_from('<Iii', d, 4); i = np.frombuffer(d, '<u2' if len(d) - 16 - 32 * k == 2 * m else '<i4', m, 16 + 32 * k); t[i[i < n]] = True
    return t


def hidden(e, gone):
    n = len(e); C = e['c'].astype(float); H = e['h'].astype(float); cy, sy, cp, sp = np.cos(e['yaw']), np.sin(e['yaw']), np.cos(e['pitch']), np.sin(e['pitch']); z = np.zeros(n)
    A = np.stack([np.stack([cy * cp, sp, -sy * cp], 1), np.stack([-cy * sp, cp, sy * sp], 1), np.stack([sy, z, cy], 1)], 1)      # own axes: x, y, z
    box = (e['form'] == 0) & (e['flags'] & HIDDEN == 0) & ~gone; R = np.einsum('nij,ni->nj', np.abs(A), np.where(box[:, None], H, 0)); lo, hi = C - R, C + R
    cover = box & (e['flags'] & LEAF == 0) & (H.min(1) > .008); cells = {}
    for i in np.nonzero(cover)[0]:
        for a in range(int((lo[i, 0] + 400) // 8), int((hi[i, 0] + 400) // 8) + 1):
            for b in range(int((lo[i, 2] + 400) // 8), int((hi[i, 2] + 400) // 8) + 1): cells.setdefault((a, b), []).append(i)
    cells = {k: np.array(v) for k, v in cells.items()}; out = np.zeros(n, 'u1'); small = e['flags'] & DETAIL != 0; group = e['group']
    def seen(P, k):
        """is one of the points P outside of all the boxes k?"""
        L = np.abs(np.einsum('pkj,kaj->pka', P[:, None] - C[k][None], A[k])); return not (L <= H[k] + .002).all(2).any(1).all()
    for i in np.nonzero(box)[0]:
        near = [cells[q] for q in ((a, b) for a in range(int((lo[i, 0] + 400) // 8), int((hi[i, 0] + 400) // 8) + 1) for b in range(int((lo[i, 2] + 400) // 8), int((hi[i, 2] + 400) // 8) + 1)) if q in cells]
        if not near: continue
        k = np.unique(np.concatenate(near)); k = k[(k != i) & (lo[k] <= hi[i] + .02).all(1) & (hi[k] >= lo[i] - .02).all(1) & ((group[k] == 0) | (group[k] == group[i]))]
        if not small[i]: k = k[~small[k]]                                    # (what is drawn from afar is hidden only by what is drawn from afar)
        if not len(k): continue
        for bit, (axis, way) in enumerate(SIDES):
            u, v = [q for q in (0, 1, 2) if q != axis]; m = C[i] + A[i, axis] * way * (H[i, axis] + OUT); eu, ev = max(H[i, u] - NEAR, 0), max(H[i, v] - NEAR, 0); U, V = A[i, u] * eu, A[i, v] * ev
            if seen(np.array([m, m - U - V, m + U - V, m - U + V, m + U + V]), k): continue
            s, t = (np.linspace(-1, 1, max(3, int(2 * q / STEP) + 2)) for q in (eu, ev)); s, t = (a.ravel() for a in np.meshgrid(s, t)); P = m + s[:, None] * U + t[:, None] * V
            if not any(seen(P[a:a + 400], k) for a in range(0, len(P), 400)): out[i] |= 1 << bit
    return out, box


def main(folder):
    path = os.path.join(folder, 'bay.bytes'); d, at, e = read(path); gone = taken(folder, len(e)); h, box = hidden(e, gone); w = np.frombuffer(d, 'u1').copy(); w[at + 7:at + 7 + 40 * len(e):40] = h
    open(path, 'wb').write(w.tobytes()); print('faces: %d boxes, %d of %d sides are never seen' % (box.sum(), sum(int((h[box] >> b & 1).sum()) for b in range(6)), 6 * box.sum()))


if __name__ == '__main__': main(sys.argv[1])
