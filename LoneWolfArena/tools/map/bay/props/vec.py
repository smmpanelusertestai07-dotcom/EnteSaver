"""points and turns for the things (kit.py): what a part needs to stand, turn and grow, and nothing more"""
import math


class Vector:
    __slots__ = ('x', 'y', 'z')

    def __init__(s, v=(0.0, 0.0, 0.0)): s.x, s.y, s.z = float(v[0]), float(v[1]), float(v[2])
    def __getitem__(s, i): return (s.x, s.y, s.z)[i]
    def __len__(s): return 3
    def __iter__(s): return iter((s.x, s.y, s.z))
    def __add__(s, o): return Vector((s.x + o[0], s.y + o[1], s.z + o[2]))
    def __radd__(s, o): return s if isinstance(o, int) and o == 0 else Vector((s.x + o[0], s.y + o[1], s.z + o[2]))
    def __sub__(s, o): return Vector((s.x - o[0], s.y - o[1], s.z - o[2]))
    def __mul__(s, k): return Vector((s.x * k, s.y * k, s.z * k))
    __rmul__ = __mul__
    def __truediv__(s, k): return Vector((s.x / k, s.y / k, s.z / k))
    def __neg__(s): return Vector((-s.x, -s.y, -s.z))
    def __matmul__(s, o): return s.x * o[0] + s.y * o[1] + s.z * o[2]
    dot = __matmul__
    def cross(s, o): return Vector((s.y * o[2] - s.z * o[1], s.z * o[0] - s.x * o[2], s.x * o[1] - s.y * o[0]))
    @property
    def length(s): return math.sqrt(s.x * s.x + s.y * s.y + s.z * s.z)
    def normalized(s): L = s.length; return Vector((s.x / L, s.y / L, s.z / L)) if L > 1e-12 else Vector()
    def normalize(s): v = s.normalized(); s.x, s.y, s.z = v.x, v.y, v.z
    def copy(s): return Vector(s)
    def lerp(s, o, t): return s + (Vector(o) - s) * t


class Matrix:
    __slots__ = ('r', 't')

    def __init__(s, r=((1, 0, 0), (0, 1, 0), (0, 0, 1)), t=(0, 0, 0)): s.r, s.t = r, t
    @staticmethod
    def Translation(v): return Matrix(t=tuple(v))
    @staticmethod
    def Scale(k, _=4): return Matrix(((k, 0, 0), (0, k, 0), (0, 0, k)))
    @staticmethod
    def Rotation(a, _, axis):
        c, s = math.cos(a), math.sin(a); return Matrix({'X': ((1, 0, 0), (0, c, -s), (0, s, c)), 'Y': ((c, 0, s), (0, 1, 0), (-s, 0, c)), 'Z': ((c, -s, 0), (s, c, 0), (0, 0, 1))}[axis])
    def __matmul__(s, o):
        if isinstance(o, Matrix): b = tuple(zip(*o.r)); return Matrix(tuple(tuple(sum(p * q for p, q in zip(row, col)) for col in b) for row in s.r), tuple(sum(p * q for p, q in zip(row, o.t)) + t for row, t in zip(s.r, s.t)))
        return Vector([row[0] * o[0] + row[1] * o[1] + row[2] * o[2] + t for row, t in zip(s.r, s.t)])
    def to_3x3(s): return Matrix(s.r)


def along(v):
    """the turn that lays the z axis along v, its y axis as upright as it can be"""
    z = Vector(v).normalized(); u = Vector((0, 0, 1)) if abs(z.z) < .999 else Vector((0, 1, 0)); x = u.cross(z).normalized(); y = z.cross(x); return Matrix(((x.x, y.x, z.x), (x.y, y.y, z.y), (x.z, y.z, z.z)))
