"""MONSOON BAY, the things from afar (beyond about 50 m, where a cart is a finger wide): a few cards with cut-out edges, or a box, with
pictures of the thing taken straight from the front, the side and above. They share the plants' picture, so that all of it is one drawing"""
import numpy as np

PX = 50                                                                      # picture elements a metre
BOX = ('crate', 'sacks', 'sack_wall', 'brick_stack', 'brick_stack_b', 'brick_row', 'brick_row_b', 'jute_heap')      # whole blocks; the others are cards


def view(p, u, t, pic, way, k=PX, fine=3):
    """a straight look at a thing: way 0 from the front, 1 from its right, 2 from above -> picture with alpha, its two ends"""
    a, b, c = ((p[:, 0], p[:, 1], p[:, 2]), (p[:, 2], p[:, 1], -p[:, 0]), (p[:, 0], p[:, 2], -p[:, 1]))[way]; lo, hi = np.array((a.min(), b.min())), np.array((a.max(), b.max())); lo[1] = max(lo[1], 0) if way < 2 else lo[1]
    w, h = (np.maximum(np.ceil((hi - lo) * k), 4)).astype(int); W, H = w * fine, h * fine; x, y = (a - lo[0]) / (hi[0] - lo[0]) * W, (hi[1] - b) / (hi[1] - lo[1]) * H; Z = np.full((H, W), 1e9); out = np.zeros((H, W, 4)); ph, pw = pic.shape[:2]
    for q in t:
        X, Y = x[q], y[q]; x0, x1, y0, y1 = max(0, int(X.min())), min(W - 1, int(X.max()) + 1), max(0, int(Y.min())), min(H - 1, int(Y.max()) + 1); area = (X[1] - X[0]) * (Y[2] - Y[0]) - (X[2] - X[0]) * (Y[1] - Y[0])
        if x1 < x0 or y1 < y0 or abs(area) < 1e-6: continue
        gy, gx = np.mgrid[y0:y1 + 1, x0:x1 + 1]; gx, gy = gx.ravel(), gy.ravel(); fx, fy = gx + .5, gy + .5
        w1 = ((X[2] - X[1]) * (fy - Y[1]) - (Y[2] - Y[1]) * (fx - X[1])) / area; w2 = ((X[0] - X[2]) * (fy - Y[2]) - (Y[0] - Y[2]) * (fx - X[2])) / area; W3 = np.stack([w1, w2, 1 - w1 - w2], 1); m = (W3 > -1e-6).all(1)
        if not m.any(): continue
        W3, gx, gy = W3[m], gx[m], gy[m]; z = W3 @ c[q]; m = z < Z[gy, gx]; W3, gx, gy = W3[m], gx[m], gy[m]; Z[gy, gx] = z[m]; uv = W3 @ u[q]; out[gy, gx, :3] = pic[np.clip(((1 - uv[:, 1]) * ph).astype(int), 0, ph - 1), np.clip((uv[:, 0] * pw).astype(int), 0, pw - 1)]; out[gy, gx, 3] = 1
    out = out.reshape(h, fine, w, fine, 4); a = out[..., 3].sum((1, 3)); rgb = (out[..., :3] * out[..., 3:]).sum((1, 3)) / np.maximum(a, 1e-6)[..., None]; return np.concatenate([rgb, (a / fine ** 2)[..., None]], 2), lo, hi


def bleed(im, n=6):
    """the colour of the edge goes on outside it, so that no dark rim is drawn"""
    c, a = im[..., :3] * (im[..., 3:] > .3), (im[..., 3] > .3).astype(float)
    for _ in range(n):
        s, m = np.zeros_like(c), np.zeros_like(a)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)): s += np.roll(c * a[..., None], (dy, dx), (0, 1)); m += np.roll(a, (dy, dx), (0, 1))
        new = (a == 0) & (m > 0); c[new] = s[new] / m[new][:, None]; a[new] = 1
    return np.concatenate([c, im[..., 3:]], 2)


def forms(things, size=(1024, 1024)):
    """{name: (near form: places, sides, uv, triangles; picture)} -> the sheet and {name: the form from afar}, uv within the sheet"""
    sheet = np.zeros((size[1], size[0], 4)); shots = {}
    for n, (p, u, t, pic) in things.items(): shots[n] = [view(p, u, t, pic, w) for w in range(3)]
    todo = sorted(((im.shape[0], im.shape[1], n, w) for n, v in shots.items() for w, (im, _, _) in enumerate(v)), reverse=True); x = y = 4; row = 0; at = {}
    for h, w, n, k in todo:
        if x + w + 4 > size[0]: x = 4; y += row + 8; row = 0
        if y + h + 4 > size[1]: raise SystemExit('the sheet of the things from afar is full')
        sheet[y:y + h, x:x + w] = shots[n][k][0]; at[n, k] = (x, y, w, h); x += w + 8; row = max(row, h)
    out = {}
    for n, v in shots.items():
        P, N, U, T = [], [], [], []
        def card(k, q, side):
            x, y, w, h = at[n, k]; i = len(P); P.extend(q); N.extend([side] * 4); U.extend([((x + a * w) / size[0], 1 - (y + (1 - b) * h) / size[1]) for a, b in ((0, 0), (1, 0), (1, 1), (0, 1))]); T.extend([(i, i + 2, i + 1), (i, i + 3, i + 2)])
        (x0, y0), (x1, y1) = v[0][1:]; (z0, _), (z1, _) = v[1][1:]; y0 = max(y0, 0)
        for z, s in ((z0, -1), (z1, 1)) if n in BOX else (((z0 + z1) / 2, -.35),): card(0, [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], (0, (1 - s * s) ** .5, s))
        for x, s in ((x0, -1), (x1, 1)) if n in BOX else (((x0 + x1) / 2, .35),): card(1, [(x, y0, z0), (x, y0, z1), (x, y1, z1), (x, y1, z0)], (s, (1 - s * s) ** .5, 0))
        y = y1 if n in BOX else y0 + (y1 - y0) * .55; card(2, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], (0, 1, 0)); out[n] = tuple(np.array(a, float) for a in (P, N, U)) + (np.array(T),)
    return bleed(sheet), out
