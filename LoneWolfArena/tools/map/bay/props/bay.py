"""reads the big map's own file (bay.bytes, written by ../make_bay.py) for the scripts that put things into it.
x west to east, z north to south, y up, metres. A shape's own axes: x along its length, z across, turned by its yaw"""
import math, struct
import numpy as np

FORMS = ['Box', 'Prism', 'Post', 'Palm', 'Tree', 'Banana', 'Bamboo', 'Tuft', 'Wire', 'Sign']
SOLID, DETAIL, GROUND, LEAF, HIDDEN = 1, 2, 4, 8, 16
PIPES = {'pipe_low': .38, 'pipe_high': .50}; LENGTH = 5.6; LIFT = {'pipe_low': 3.9, 'pipe_high': 4.3}        # the pipes over the wall: their slopes, the length of one form, how long its legs are


class Bay:
    def __init__(s, path):
        d = s.data = open(path, 'rb').read(); s.at = 4
        if d[:4] != b'BAY2': raise SystemExit('not the big map: ' + path)
        def I(): s.at += 4; return struct.unpack_from('<i', d, s.at - 4)[0]
        def F(n=1): s.at += 4 * n; v = struct.unpack_from('<%df' % n, d, s.at - 4 * n); return v if n > 1 else v[0]
        def S(): n = d[s.at]; s.at += 1 + n; return d[s.at - n:s.at].decode()
        n = [I() for _ in range(10)]; s.groups = []
        for _ in range(n[0]): k = S(); a, b = struct.unpack_from('<bb', d, s.at); s.at += 2; s.groups.append((k, a, b))
        s.kind = np.zeros((n[1], 7), int); s.box = np.zeros((n[1], 8))
        for i in range(n[1]): s.kind[i] = list(d[s.at:s.at + 7]); s.at += 8; s.box[i] = F(8)
        s.places = []
        for _ in range(n[2]): p = dict(name=S(), gate=S(), x=F(), z=F(), field=I()); p['corners'] = np.array(F(8)).reshape(4, 2); p['turn'], p['gx'], p['gz'], p['gyaw'] = F(4); s.places.append(p)
        s.landings = np.array([F(4) for _ in range(n[3])]); s.loot = []
        for _ in range(n[4]): s.loot.append(F(3)); I()
        s.houses = []
        for _ in range(n[5]): h = F(5); t, f = I(), I(); s.houses.append((*h, t, f, F()))
        s.signs = []
        for _ in range(n[6]): v = F(6); s.at += 6; s.signs.append((v, S()))
        s.ways_at = s.at; s.ways = np.array([F(3) for _ in range(n[7])]); s.pairs = []
        for _ in range(n[8]): s.pairs.append(struct.unpack_from('<HH', d, s.at)); s.at += 4
        s.waters = []
        for _ in range(n[9]): k = I(); s.waters.append((k, np.array(F(12)).reshape(4, 3)))
        assert s.at == len(d), 'bytes left over'
        s.form, s.flags = s.kind[:, 0], s.kind[:, 1]; s.cos, s.sin = np.cos(s.box[:, 6]), np.sin(s.box[:, 6])

    def own(s, i, x, z): dx, dz = x - s.box[i, 0], z - s.box[i, 2]; return dx * s.cos[i] - dz * s.sin[i], dx * s.sin[i] + dz * s.cos[i]

    def tops(s, x, z, grow=0.0):
        """the shapes over or under a point: their numbers and how high they reach there (ramps rise along their length)"""
        dx, dz = x - s.box[:, 0], z - s.box[:, 2]; u, v = dx * s.cos - dz * s.sin, dx * s.sin + dz * s.cos; k = (abs(u) <= s.box[:, 3] + grow) & (abs(v) <= s.box[:, 5] + grow) & (s.form <= 2) & (s.flags & SOLID > 0); i = np.nonzero(k)[0]; return i, s.box[i, 1] + s.box[i, 4] + np.tan(s.box[i, 7]) * u[i]

    def ground(s, x, z):
        """the top of the ground (not of houses, crates or walls) at a point; None over water"""
        i, t = s.tops(x, z); k = s.flags[i] & GROUND > 0; return float(t[k].max()) if k.any() else None


def spot(p, u, v):
    """a place's own measure (u to its right, v towards its front, turned with it) as x, z of the map"""
    c, n = math.cos(p['turn']), math.sin(p['turn']); return p['x'] + u * c + v * n, p['z'] - u * n + v * c


def own(p, x, z): c, n = math.cos(p['turn']), math.sin(p['turn']); dx, dz = x - p['x'], z - p['z']; return dx * c - dz * n, dx * n + dz * c
