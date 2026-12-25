"""The guns as the page GUNS and the gun pick show them, up close (our own work, from our own models).

    blender -b --python show_guns.py -- <work folder> [id ...]        (every gun without ids; then: python3 pack_guns.py <work folder>)

The models in the fighters' hands (assets/props/weapon_*.glb, tools/props/build_*.py) have one plain colour a part: right for a
gun seen at arm's length, plain for one that fills the screen. For each gun this script takes that model and
  - leaves out the faces nobody can see (inside other parts),
  - puts screws in the corners of its flat plates and our own mark (a drop over two waves) on its biggest one, both sides,
  - gives every part its surface, worked out by rules from the shape itself, no picture drawn or bought: brushed gunmetal rubbed
    bright at its edges, moulded polymer with grey worn corners, oiled wood with its grain along the gun, paint chipped to the
    metal, dust and shade in the corners,
  - bakes that into two pictures of its own unfolding (colour; roughness, metal and height),
  - renders the gun for the pick (turned a little, a warm lamp from the upper left).
It writes <work>/<id>.mesh.npz, <id>.base.png, <id>.mask.png and <id>.pick.png; pack_guns.py makes the game's files from them.
Same input, same output (fixed seeds).
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'props'))
from gunlib import PALETTE, COLS, ROWS  # noqa: E402

MODELS = os.path.join(HERE, '..', '..', 'assets', 'props')
GUNS = ['ar', 'smg', 'lever', 'sg', 'pistol', 'sniper', 'ak', 'groza', 'bizon', 'm1917', 'sks', 'kar98k', 'sidearm']
SIZE = 1024         # the pictures' sides (the mask is made half as big)
PICK = (1024, 384)  # the pick's picture, twice its size
TURN = 12.0         # degrees the pick's gun is turned

NAMES = [p[0] for p in PALETTE] + ['Mark', 'ScrewHead', 'Slot']
OWN = {'Mark': ('#d8cdb0', 0.0, 0.55), 'ScrewHead': ('#8d9196', 0.9, 0.34), 'Slot': ('#0d0e10', 0.2, 0.7)}
METAL = {'GunMetal', 'Steel', 'Brass', 'Chrome', 'ScrewHead', 'Slot'}
WOOD = {'Wood', 'Walnut', 'Amber', 'Oak'}
PAINT = {'Orange', 'Yellow', 'Red', 'Teal', 'Mark'}
PLATES = {'GunMetal', 'Steel', 'Chrome', 'Brass', 'Graphite'}


def lin(h):
    h = h.lstrip('#')
    out = []
    for k in (0, 2, 4):
        c = int(h[k:k + 2], 16) / 255.0
        out.append(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4)
    return out


# ------------------------------------------------------------------------------------------------ the shape
def load(gid):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(MODELS, 'weapon_%s.glb' % gid))
    ob = [o for o in bpy.data.objects if o.type == 'MESH'][0]
    bpy.context.view_layer.objects.active = ob
    ob.data.transform(ob.matrix_world)
    ob.parent = None
    ob.matrix_world.identity()
    ob.rotation_mode = 'XYZ'
    for o in list(bpy.data.objects):
        if o is not ob:
            bpy.data.objects.remove(o)
    me = ob.data
    uv = me.uv_layers[0].data
    kind = []
    for p in me.polygons:
        u, v = uv[p.loop_indices[0]].uv
        kind.append(int(v * ROWS) * COLS + int(u * COLS))
    me.materials.clear()
    for n in NAMES:
        me.materials.append(bpy.data.materials.new(n))
    for p, k in zip(me.polygons, kind):
        p.material_index = k
    return ob


def sphere(n):
    """n directions, evenly over the sphere."""
    i = np.arange(n) + 0.5
    phi = np.arccos(1 - 2 * i / n)
    th = math.pi * (1 + 5 ** 0.5) * i
    return [Vector((math.cos(t) * math.sin(p), math.sin(t) * math.sin(p), math.cos(p))) for t, p in zip(th, phi)]


def drop_hidden(ob):
    """The faces no ray leaves the gun from are gone; the others keep their smooth or hard edges."""
    me = ob.data
    tree = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())
    dirs = sphere(160)
    gone = []
    for p in me.polygons:
        vs = [me.vertices[i].co for i in p.vertices]
        c = p.center
        spots = [c] + [c.lerp(v, 0.86) for v in vs] + [c.lerp((a + b) / 2, 0.86) for a, b in zip(vs, vs[1:] + vs[:1])]
        seen = False
        for s in spots:
            o = s + p.normal * 0.0002
            for d in dirs:
                if d.dot(p.normal) > 0.05 and tree.ray_cast(o, d, 3.0)[0] is None:
                    seen = True
                    break
            if seen:
                break
        if not seen:
            gone.append(p.index)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.faces[i] for i in gone], context='FACES')
    bm.to_mesh(me)
    bm.free()
    return len(gone)


STEP = 0.002


def side(ob, sx):
    """What one looks at from the side sx: for a grid of 2 mm the surface's x, whether it is flat, and its swatch."""
    tree = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())
    co = np.array([v.co for v in ob.data.vertices])
    lo, hi = co.min(0), co.max(0)
    ys, zs = np.arange(lo[1], hi[1], STEP), np.arange(lo[2], hi[2], STEP)
    x = np.full((len(ys), len(zs)), np.nan)
    kind = np.full(x.shape, -1, int)
    mats = [p.material_index for p in ob.data.polygons]
    for i, y in enumerate(ys):
        for j, z in enumerate(zs):
            hit, n, f, _ = tree.ray_cast(Vector((sx * 0.3, y, z)), Vector((-sx, 0, 0)))
            if hit is not None and n.x * sx > 0.995:
                x[i, j] = hit.x
                kind[i, j] = mats[f]
    return ys, zs, x, kind


def regions(x, kind):
    """Connected flat fields of one swatch and one height: a list of masks."""
    left = kind >= 0
    out = []
    while left.any():
        seed = tuple(np.argwhere(left)[0])
        m = np.zeros(x.shape, bool)
        m[seed] = True
        like = left & (kind == kind[seed]) & (np.abs(x - x[seed]) < 0.0003)
        while True:
            g = m.copy()
            g[1:] |= m[:-1]
            g[:-1] |= m[1:]
            g[:, 1:] |= m[:, :-1]
            g[:, :-1] |= m[:, 1:]
            g &= like
            if (g == m).all():
                break
            m = g
        left &= ~m
        if m.sum() * STEP * STEP > 0.00012:
            out.append(m)
    return out


def depth(m):
    """How far each cell of the field is from its edge (cells)."""
    d = np.zeros(m.shape, int)
    a = np.pad(m, 1)
    k = 0
    while a.any():
        k += 1
        d[a[1:-1, 1:-1]] = k
        a = a & np.roll(a, 1, 0) & np.roll(a, -1, 0) & np.roll(a, 1, 1) & np.roll(a, -1, 1)
    return d


def places(ob, sx):
    """Where the screws go (in the corners of the metal plates, never close together) and the mark (the widest field)."""
    ys, zs, x, kind = side(ob, sx)
    screws, best = [], None
    fields = sorted(regions(x, kind), key=lambda m: -m.sum())
    for m in fields:
        name = NAMES[kind[tuple(np.argwhere(m)[0])]]
        d = depth(m)
        i, j = np.unravel_index(np.argmax(d), d.shape)
        room = d[i, j] * STEP
        if name not in PAINT and (best is None or room > best[0] + 0.0015):
            best = (room, ys[i], zs[j], x[i, j], i, j)
        if name not in PLATES or d.max() < 4:
            continue
        ring = np.argwhere(d == 4)
        corner = []
        for i, j in ring:
            a = m[max(i - 6, 0):i + 7, max(j - 6, 0):j + 7]
            corner.append(a.sum())
        for k in np.argsort(corner, kind='stable'):
            i, j = ring[k]
            if corner[k] > 0.72 * 169 or len(screws) >= 7:
                break
            p = (ys[i], zs[j], x[i, j])
            if all(math.hypot(p[0] - q[0], p[1] - q[1]) > 0.034 for q in screws):
                screws.append(p)
    if best is not None:
        screws = [s for s in screws if math.hypot(s[0] - best[1], s[1] - best[2]) > best[0] + 0.004]
    return screws, best


def add(ob, parts):
    """Flat pieces (each: a list of rings of points, its swatch) join the gun; every piece faces out."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for polys, name in parts:
        for pts in polys:
            f = bm.faces.new([bm.verts.new(p) for p in pts])
            f.material_index = NAMES.index(name)
            f.smooth = False
    bm.to_mesh(ob.data)
    bm.free()


def screw(sx, y, z, x, turn, r=0.0031, h=0.0007):
    n = 10
    ring = [(math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)) for k in range(n)]
    low = [Vector((x - sx * 0.0004, y + r * a, z + r * b)) for a, b in ring]
    top = [Vector((x + sx * h, y + r * 0.8 * a, z + r * 0.8 * b)) for a, b in ring]
    polys = [top if sx > 0 else top[::-1]]
    for k in range(n):
        q = [low[k], low[(k + 1) % n], top[(k + 1) % n], top[k]]
        polys.append(q if sx > 0 else q[::-1])
    a = Vector((0, math.cos(turn), math.sin(turn)))
    b = Vector((0, -a.z, a.y))
    c = Vector((x + sx * (h + 0.00012), y, z))
    q = [c - a * r * 0.68 - b * r * 0.15, c + a * r * 0.68 - b * r * 0.15, c + a * r * 0.68 + b * r * 0.15, c - a * r * 0.68 + b * r * 0.15]
    return [(polys, 'ScrewHead'), ([q if sx > 0 else q[::-1]], 'Slot')]


def mark(sx, y, z, x, size):
    """Our own mark, painted: a drop over two waves, `size` metres high."""
    flip = 1.0 if sx > 0 else -1.0         # (it reads the same way from both sides)
    at = lambda a, b: Vector((x + sx * 0.00018, y + flip * a * size, z + b * size))
    drop = [(0.0, 0.52)] + [(0.17 * math.sin(t) * (1.0), 0.17 - 0.17 * math.cos(t)) for t in np.linspace(0.62 * math.pi, -0.62 * math.pi, 13)]
    polys = [[at(a, b) for a, b in drop]]
    for low in (-0.16, -0.36):
        us = np.linspace(-0.52, 0.52, 17)
        for u0, u1 in zip(us[:-1], us[1:]):
            w = lambda u: low + 0.055 * math.sin(u / 0.52 * 2 * math.pi)
            polys.append([at(u0, w(u0)), at(u1, w(u1)), at(u1, w(u1) + 0.085), at(u0, w(u0) + 0.085)])
    out = []
    for q in polys:
        n = (q[1] - q[0]).cross(q[2] - q[0])
        out.append(q if n.x * sx > 0 else q[::-1])
    return [(out, 'Mark')]


def dress(ob, rng):
    n = 0
    for sx in (1, -1):
        screws, best = places(ob, sx)
        parts = []
        for y, z, x in screws:
            parts += screw(sx, y, z, x, rng.uniform(0, math.pi))
        n += len(screws)
        if best is not None:
            parts += mark(sx, best[1], best[2], best[3], min(max(best[0] * 1.25, 0.010), 0.034))
        add(ob, parts)
    return n


# ------------------------------------------------------------------------------------------------ the surfaces
class Nodes:
    """A short hand for a material's sums."""

    def __init__(self, mat):
        mat.use_nodes = True
        self.t = mat.node_tree
        self.t.nodes.clear()
        self.co = self.new('ShaderNodeTexCoord').outputs['Object']

    def new(self, kind, **kw):
        n = self.t.nodes.new(kind)
        for k, v in kw.items():
            setattr(n, k, v)
        return n

    def put(self, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.t.links.new(v, sock)
        elif v is not None:
            sock.default_value = v if not isinstance(v, (tuple, list)) or len(v) != 3 or len(sock.default_value) == 3 else (*v, 1.0)

    def m(self, op, a, b=None, c=None):
        n = self.new('ShaderNodeMath', operation=op)
        for s, v in zip(n.inputs, (a, b, c)):
            self.put(s, v)
        return n.outputs[0]

    def mix(self, k, a, b):
        n = self.new('ShaderNodeMix', data_type='RGBA')
        self.put(n.inputs[0], k)
        self.put(n.inputs[6], a)
        self.put(n.inputs[7], b)
        return n.outputs[2]

    def noise(self, scale, by=(1, 1, 1), detail=2.0, seed=0.0, twist=0.0):
        mp = self.new('ShaderNodeMapping')
        self.put(mp.inputs['Vector'], self.co)
        mp.inputs['Scale'].default_value = by
        mp.inputs['Location'].default_value = (seed, seed * 1.7, seed * 0.3)
        n = self.new('ShaderNodeTexNoise')
        self.put(n.inputs['Vector'], mp.outputs[0])
        n.inputs['Scale'].default_value = scale
        n.inputs['Detail'].default_value = detail
        n.inputs['Distortion'].default_value = twist
        return n.outputs[0]

    def ramp(self, v, lo, hi):
        n = self.new('ShaderNodeMapRange', interpolation_type='SMOOTHSTEP')
        self.put(n.inputs[0], v)
        n.inputs[1].default_value, n.inputs[2].default_value = lo, hi
        return n.outputs[0]


def times(c, k):
    return tuple(min(v * k, 1.0) for v in c)


def surface(mat, name):
    """The part's colour, roughness and height from its swatch and the shape round it. Returns the three sockets and its metal."""
    if name in OWN:
        hexa, metal, rough = OWN[name]
    else:
        _, hexa, metal, rough = [p for p in PALETTE if p[0] == name][0]
    c = lin(hexa)
    n = Nodes(mat)
    # where two faces meet: the rounded normal leaves the face's own one there; only on edges that stand out
    bev = n.new('ShaderNodeBevel', samples=8)
    bev.inputs['Radius'].default_value = 0.0022
    geo = n.new('ShaderNodeNewGeometry')
    dot = n.new('ShaderNodeVectorMath', operation='DOT_PRODUCT')
    n.put(dot.inputs[0], bev.outputs[0])
    n.put(dot.inputs[1], geo.outputs['True Normal'])
    bend = n.m('SUBTRACT', 1.0, dot.outputs['Value'])
    ao = n.new('ShaderNodeAmbientOcclusion', samples=12)
    ao.inputs['Distance'].default_value = 0.022
    near = n.new('ShaderNodeAmbientOcclusion', samples=8)
    near.inputs['Distance'].default_value = 0.004
    out_edge = n.m('MULTIPLY', n.ramp(bend, 0.012, 0.16), n.ramp(near.outputs['AO'], 0.62, 0.95))
    big = n.noise(9.0, detail=3.0, seed=1.3)
    mid = n.noise(60.0, detail=4.0, seed=4.1)
    fine = n.noise(900.0, detail=1.0, seed=2.2)
    brush = n.noise(1.0, by=(900, 26, 900), detail=2.0, seed=7.0)
    shade = n.ramp(ao.outputs['AO'], 0.05, 0.92)
    patch = n.m('ADD', n.m('MULTIPLY', big, 0.65), n.m('MULTIPLY', mid, 0.35))
    if name == 'Lens':
        col = n.mix(n.ramp(big, 0.35, 0.65), (0.010, 0.050, 0.060), (0.03, 0.16, 0.17))
        r, h, metal = 0.06, 0.5, 0.0
    elif name in WOOD:
        grain = n.noise(1.0, by=(95, 4.2, 95), detail=5.0, seed=3.0, twist=1.6)
        pores = n.ramp(n.noise(1.0, by=(1000, 18, 1000), detail=1.0, seed=9.0), 0.62, 0.74)
        col = n.mix(n.ramp(grain, 0.34, 0.66), times(c, 0.42), times(c, 1.45))
        col = n.mix(n.m('MULTIPLY', pores, 0.55), col, times(c, 0.22))
        col = n.mix(n.m('MULTIPLY', out_edge, n.ramp(mid, 0.3, 0.6)), col, times((c[0], c[1] * 1.15, c[2] * 1.4), 2.1))
        r = n.m('SUBTRACT', n.m('ADD', 0.40, n.m('MULTIPLY', pores, 0.25)), n.m('MULTIPLY', out_edge, 0.08))
        h = n.m('SUBTRACT', 0.55, n.m('MULTIPLY', pores, 0.35))
    elif name in METAL:
        tone = n.m('ADD', n.m('MULTIPLY', brush, 0.45), n.m('MULTIPLY', patch, 0.55))
        col = n.mix(n.ramp(tone, 0.36, 0.64), times(c, 0.52), times(c, 1.5))
        rub = n.m('MULTIPLY', out_edge, n.ramp(mid, 0.30, 0.52))
        line = n.m('MULTIPLY', n.ramp(n.noise(1.0, by=(520, 9, 760), detail=0.0, seed=12.0, twist=0.4), 0.735, 0.775), n.ramp(big, 0.48, 0.60))
        line2 = n.m('MULTIPLY', n.ramp(n.noise(1.0, by=(300, 420, 16), detail=0.0, seed=15.0, twist=0.5), 0.75, 0.78), n.ramp(mid, 0.50, 0.62))
        bare = n.m('MINIMUM', n.m('ADD', rub, n.m('MULTIPLY', n.m('ADD', line, line2), 0.55)), 1.0)
        col = n.mix(bare, col, (0.46, 0.44, 0.40) if name != 'Brass' else (0.80, 0.62, 0.30))
        r = n.m('ADD', n.m('ADD', rough * 0.86, n.m('MULTIPLY', n.m('SUBTRACT', patch, 0.5), 0.5)), n.m('MULTIPLY', bare, -0.10))
        h = n.m('ADD', 0.42, n.m('MULTIPLY', brush, 0.22))
    elif name in PAINT:
        chip = n.m('MULTIPLY', n.ramp(n.m('ADD', n.m('MULTIPLY', out_edge, 0.55), mid), 0.86 if name != 'Mark' else 0.76, 0.94 if name != 'Mark' else 0.80), 1.0)
        col = n.mix(patch, times(c, 0.78), times(c, 1.12))
        col = n.mix(chip, col, (0.055, 0.058, 0.062))
        r = n.m('ADD', rough, n.m('MULTIPLY', n.m('SUBTRACT', patch, 0.5), 0.3))
        h = n.m('SUBTRACT', 0.6, n.m('MULTIPLY', chip, 0.4))
    else:       # polymer and rubber: moulded, grey where hands and slings rub
        col = n.mix(n.ramp(patch, 0.38, 0.62), times(c, 0.72), times(c, 1.45))
        worn = tuple(min(v * 2.6 + 0.035, 1.0) for v in c)
        col = n.mix(n.m('MULTIPLY', out_edge, n.ramp(mid, 0.28, 0.60)), col, worn)
        r = n.m('ADD', rough, n.m('MULTIPLY', n.m('SUBTRACT', patch, 0.5), 0.36))
        h = n.m('ADD', 0.3, n.m('MULTIPLY', n.ramp(fine, 0.35, 0.65), 0.4))
    # dust and shade lie in the corners
    dust = n.m('MULTIPLY', n.m('SUBTRACT', 1.0, shade), n.m('MULTIPLY', n.ramp(mid, 0.42, 0.62), 0.13))
    col = n.mix(dust, col, (0.15, 0.13, 0.105))
    k = n.m('ADD', 0.30, n.m('MULTIPLY', shade, 0.70))
    dark = n.new('ShaderNodeVectorMath', operation='SCALE')
    n.put(dark.inputs[0], col)
    n.put(dark.inputs['Scale'], k)
    return n, dark.outputs[0], col, r, h, metal


def dress_surfaces(ob):
    """Every used swatch's material, with three ways out: its colour, its mask, and lit (for the pick's picture)."""
    used = {p.material_index for p in ob.data.polygons}
    ways = {}
    for i in used:
        mat = ob.data.materials[i]
        n, col, bare, r, h, metal = surface(mat, NAMES[i])
        mask = n.new('ShaderNodeCombineColor')
        n.put(mask.inputs[0], r)
        mask.inputs[1].default_value = metal
        n.put(mask.inputs[2], h)
        em = [n.new('ShaderNodeEmission') for _ in range(2)]
        n.put(em[0].inputs[0], col)
        n.put(em[1].inputs[0], mask.outputs[0])
        lit = n.new('ShaderNodeBsdfPrincipled')
        n.put(lit.inputs['Base Color'], col)
        n.put(lit.inputs['Roughness'], r)
        lit.inputs['Metallic'].default_value = metal
        out = n.new('ShaderNodeOutputMaterial')
        ways[i] = (n, out, em[0].outputs[0], em[1].outputs[0], lit.outputs[0])
    return ways


def way(ways, k):
    for n, out, *e in ways.values():
        n.t.links.new(e[k], out.inputs[0])


def unfold(ob):
    me = ob.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name='UV')
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=0.0022, shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')


def bake(ob, ways, k, size, path, srgb):
    img = bpy.data.images.new('bake%d' % k, size, size, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    for n, *_ in ways.values():
        t = n.new('ShaderNodeTexImage')
        t.image = img
        n.t.nodes.active = t
    way(ways, k)
    bpy.ops.object.bake(type='EMIT', margin=6, use_clear=True)
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()


def cycles(samples):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.cycles.samples = samples
    sc.cycles.seed = 7
    sc.render.threads_mode = 'FIXED'
    sc.render.threads = 3
    return sc


def baked(ob, base, mask):
    """The whole gun in its two baked pictures: what the game shows, and far quicker to light than the rules they came from."""
    mat = bpy.data.materials.new('Baked')
    n = Nodes(mat)
    pic = []
    for path, space in ((base, 'sRGB'), (mask, 'Non-Color')):
        t = n.new('ShaderNodeTexImage')
        t.image = bpy.data.images.load(path)
        t.image.colorspace_settings.name = space
        pic.append(t)
    part = n.new('ShaderNodeSeparateColor')
    n.put(part.inputs[0], pic[1].outputs[0])
    lit = n.new('ShaderNodeBsdfPrincipled')
    n.put(lit.inputs['Base Color'], pic[0].outputs[0])
    n.put(lit.inputs['Roughness'], part.outputs[0])
    n.put(lit.inputs['Metallic'], part.outputs[1])
    out = n.new('ShaderNodeOutputMaterial')
    n.t.links.new(lit.outputs[0], out.inputs[0])
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.material_index = 0


def pick(ob, ways, path):
    """The pick's picture: the muzzle to the right as on every gun card, a warm lamp from the upper left, a thin light behind."""
    sc = cycles(16)
    sc.cycles.use_denoising = True
    sc.render.film_transparent = True
    sc.view_settings.view_transform = 'Standard'
    sc.render.resolution_x, sc.render.resolution_y = PICK
    w = bpy.data.worlds.new('W')
    sc.world = w
    w.use_nodes = True
    w.node_tree.nodes['Background'].inputs[0].default_value = (0.16, 0.20, 0.22, 1)
    if ways:
        way(ways, 2)
    turn = math.radians(-90 + TURN)
    co = np.array([v.co for v in ob.data.vertices])
    mid = (co.min(0) + co.max(0)) / 2
    ob.rotation_euler = (0, 0, turn)
    ob.location = -(ob.rotation_euler.to_matrix() @ Vector(mid))
    long_, high = np.ptp(co[:, 1]), np.ptp(co[:, 2])

    def lamp(at, size, watts, col):
        a = bpy.data.lights.new('L', 'AREA')
        a.size, a.energy, a.color = size, watts, col
        o = bpy.data.objects.new('L', a)
        o.location = at
        o.rotation_euler = (-Vector(at)).to_track_quat('-Z', 'Y').to_euler()
        sc.collection.objects.link(o)
    k = max(long_, 0.45)
    lamp((-1.0 * k, -1.6 * k, 1.5 * k), 1.1 * k, 95 * k * k, (1.0, 0.84, 0.62))
    lamp((1.3 * k, 1.1 * k, 0.9 * k), 0.8 * k, 85 * k * k, (1.0, 0.78, 0.50))
    lamp((-0.9 * k, 1.2 * k, 0.5 * k), 0.6 * k, 45 * k * k, (0.75, 0.95, 0.95))
    lamp((0.9 * k, -1.9 * k, -0.5 * k), 1.4 * k, 26 * k * k, (0.62, 0.90, 0.90))
    cd = bpy.data.cameras.new('C')
    cd.type = 'ORTHO'
    cd.ortho_scale = max(long_ * 1.07, high * 1.10 * PICK[0] / PICK[1])
    cam = bpy.data.objects.new('C', cd)
    cam.location = (0, -5, 0)
    cam.rotation_euler = (math.radians(90), 0, 0)
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def mesh_out(ob, path):
    me = ob.data
    me.calc_loop_triangles()
    n = len(me.loops)
    pos = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get('co', pos)
    vi = np.empty(n, np.int32)
    me.loops.foreach_get('vertex_index', vi)
    nor = np.array([c.vector for c in me.corner_normals], np.float32)
    uv = np.empty(n * 2, np.float32)
    me.uv_layers[0].data.foreach_get('uv', uv)
    tri = np.array([t.loops for t in me.loop_triangles], np.int32)
    np.savez(path, pos=pos.reshape(-1, 3)[vi], nor=nor, uv=uv.reshape(-1, 2), tri=tri)
    return len(tri)


def main():
    a = sys.argv[sys.argv.index('--') + 1:]
    only = '--pick' in a            # (the pick's pictures alone)
    a = [v for v in a if v != '--pick']
    work, ids = a[0], a[1:] or GUNS
    os.makedirs(work, exist_ok=True)
    for gid in ids:
        ob = load(gid)
        gone = drop_hidden(ob)
        screws = dress(ob, np.random.default_rng(1000 + GUNS.index(gid)))
        unfold(ob)
        tris = mesh_out(ob, os.path.join(work, gid + '.mesh.npz'))
        ways = dress_surfaces(ob)
        if not only:
            cycles(5)
            two = [os.path.join(work, gid + v) for v in ('.base.png', '.mask.png')]
            bake(ob, ways, 0, SIZE, two[0], True)
            bake(ob, ways, 1, SIZE // 2, two[1], False)
            ways = baked(ob, *two)
        pick(ob, ways, os.path.join(work, gid + '.pick.png'))
        print('== %s: %d triangles, %d hidden faces left out, %d screws' % (gid, tris, gone, screws), flush=True)


main()
