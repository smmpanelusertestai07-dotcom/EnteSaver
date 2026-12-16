"""Shared helpers for the gun models: tools/props/build_<id>.py writes assets/props/weapon_<id>.glb for
every gun in scripts/weapons.gd DEFS (the 12 pickable guns and the WREN 9 sidearm), each its own model.

ONE MATERIAL PER GUN. The parts are built with swatch materials (sw('Wood'), sw('GunMetal'), ...: the
names in PALETTE). finalize_gun() joins them and points every face's UVs at the centre of its swatch
in a small palette texture (base colour) and its twin with glTF's metallic-roughness channels
(G = roughness, B = metallic), both embedded in the GLB. So a gun is one surface (one draw call, one
shadow mesh) with metal, polymer, wood and accent parts. All UVs of a face are one point, so the GPU
reads the full-size level at the swatch's centre at any distance (no colour bleeding between
swatches). The game imports the GLBs with gltf/embedded_image_handling=3 (embed as uncompressed): no
extracted texture files next to them.

Conventions (as build_ar.py): Blender Z-up, metres, barrel along +Y, top +Z, right side +X. Origin =
the right hand's pistol-grip point (the centre of the grip where the palm closes). Markers: "Muzzle"
(the barrel tip: shots and the flash start there) and "LeftHand" (where the support hand holds the
gun: handguard, foregrip, magazine or, on a pistol, the front of the grip). The game's hold
(scripts/gun_hold_ik.gd) puts the right hand's knuckles on the grip and the left palm on LeftHand.

Our own finish: the game's gunmetal, black polymer, woods and the orange / yellow accents.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *  # noqa: F401,F403  (reset, part, bm_*, empty, report, export, ...)
import lib

# name, sRGB hex, metallic, roughness. The order is the palette's layout: never reorder, only append.
PALETTE = [
    ('GunMetal', '#4f555d', 0.70, 0.40),     # receivers, rails, slides (the house gunmetal)
    ('Steel', '#2b2f35', 0.75, 0.36),        # blued steel: barrels, bolts, revolver frames
    ('Polymer', '#1d1e21', 0.00, 0.62),      # black furniture
    ('Graphite', '#3a3d42', 0.00, 0.58),     # dark grey polymer
    ('Olive', '#39452f', 0.00, 0.60),        # FALCON SR furniture
    ('Sand', '#8c7a58', 0.00, 0.62),         # GROZA furniture
    ('Wood', '#83502b', 0.00, 0.55),         # the house wood
    ('Walnut', '#5c3a22', 0.00, 0.50),       # dark oiled wood
    ('Amber', '#97532a', 0.00, 0.46),        # red-brown laminate
    ('Oak', '#a2703f', 0.00, 0.52),          # light wood
    ('Orange', '#f2781c', 0.10, 0.45),       # house accent
    ('Yellow', '#f2c200', 0.10, 0.45),       # SMG accent
    ('Lens', '#5aa7d8', 0.20, 0.08),         # scope glass
    ('Brass', '#c79a3e', 0.85, 0.32),        # case-hardened / brass parts
    ('Chrome', '#a7adb4', 0.90, 0.28),       # bright steel
    ('Rubber', '#111214', 0.00, 0.85),       # butt pads, grip panels
    ('Red', '#e0432f', 0.10, 0.40),          # red-dot emitter
    ('Teal', '#1fb5a8', 0.10, 0.45),         # accent
    ('Bakelite', '#2a201b', 0.00, 0.45),     # dark brown moulded grip
]
INDEX = {p[0]: i for i, p in enumerate(PALETTE)}
SW = 4          # pixels per swatch side
COLS = 8
ROWS = (len(PALETTE) + COLS - 1) // COLS
_images = {}


def sw(name):
    """The (tag) material of a palette swatch. Parts are built with these; finalize_gun replaces them
    by the one gun material and the swatch's UV point."""
    if name not in INDEX:
        raise KeyError('no swatch ' + name)
    m = bpy.data.materials.get('sw_' + name)
    if m is None:
        m = bpy.data.materials.new('sw_' + name)
        _, hexc, metal, rough = PALETTE[INDEX[name]]
        c = hex2lin(hexc)
        m.diffuse_color = (*c, 1.0)
    return m


def swatch_uv(i):
    c, r = i % COLS, i // COLS
    return ((c + 0.5) / COLS, (r + 0.5) / ROWS)


def _palette_images():
    if _images:
        return _images['base'], _images['mr']
    import numpy as np
    W, H = COLS * SW, ROWS * SW
    base = np.ones((H, W, 4), np.float32)
    mr = np.ones((H, W, 4), np.float32)
    for i, (_, hexc, metal, rough) in enumerate(PALETTE):
        c, r = i % COLS, i // COLS
        h = hexc.lstrip('#')
        rgb = [int(h[k:k + 2], 16) / 255.0 for k in (0, 2, 4)]     # sRGB values as stored in the PNG
        base[r * SW:(r + 1) * SW, c * SW:(c + 1) * SW, :3] = rgb
        mr[r * SW:(r + 1) * SW, c * SW:(c + 1) * SW, 0] = 1.0
        mr[r * SW:(r + 1) * SW, c * SW:(c + 1) * SW, 1] = rough
        mr[r * SW:(r + 1) * SW, c * SW:(c + 1) * SW, 2] = metal
    out = []
    for name, px, cs in (('GunPalette', base, 'sRGB'), ('GunPaletteMR', mr, 'Non-Color')):
        img = bpy.data.images.new(name, W, H, alpha=False)
        img.colorspace_settings.name = cs
        img.pixels.foreach_set(px.ravel())
        img.file_format = 'PNG'
        img.pack()
        out.append(img)
    _images['base'], _images['mr'] = out
    return out


def gun_material():
    m = bpy.data.materials.get('Gun')
    if m is not None:
        return m
    base, mrimg = _palette_images()
    m = bpy.data.materials.new('Gun')
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    bsdf = [n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'][0]
    tb = nt.nodes.new('ShaderNodeTexImage')
    tb.image = base
    tb.interpolation = 'Closest'
    tm = nt.nodes.new('ShaderNodeTexImage')
    tm.image = mrimg
    tm.interpolation = 'Closest'
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(tb.outputs['Color'], bsdf.inputs['Base Color'])
    nt.links.new(tm.outputs['Color'], sep.inputs['Color'])
    nt.links.new(sep.outputs['Green'], bsdf.inputs['Roughness'])
    nt.links.new(sep.outputs['Blue'], bsdf.inputs['Metallic'])
    m.diffuse_color = (0.08, 0.09, 0.1, 1.0)
    return m


def finalize_gun(name, objs=None):
    """Joins the parts into one mesh with the one gun material; each face's UVs on its swatch."""
    ob = lib.join(lib.PARTS if objs is None else objs, name)
    me = ob.data
    slot_idx = []
    for m in me.materials:
        nm = m.name[3:] if m and m.name.startswith('sw_') else None
        if nm not in INDEX:
            raise ValueError('part with a material outside the palette: %s' % (m.name if m else None))
        slot_idx.append(INDEX[nm])
    if not me.uv_layers:
        me.uv_layers.new(name='UVMap')
    uvl = me.uv_layers[0]
    for p in me.polygons:
        u, v = swatch_uv(slot_idx[p.material_index])
        for li in p.loop_indices:
            uvl.data[li].uv = (u, v)
    for p in me.polygons:
        p.material_index = 0
    me.materials.clear()
    me.materials.append(gun_material())
    return ob


def swatches_used(ob):
    """Names of the swatches a finished gun's faces point at (report)."""
    me = ob.data
    uvl = me.uv_layers[0]
    seen = set()
    for p in me.polygons:
        u, v = uvl.data[p.loop_indices[0]].uv
        c, r = int(u * COLS), int(v * ROWS)
        seen.add(PALETTE[r * COLS + c][0])
    return sorted(seen)


def finish(name, label, budget, muzzle, left_hand):
    """finalize_gun + the two markers + the report + the GLB export. Returns the mesh object."""
    ob = finalize_gun(label)
    empty('Muzzle', tuple(muzzle))
    empty('LeftHand', tuple(left_hand))
    report(ob, name, budget)
    print('[%s] swatches=%s' % (name, swatches_used(ob)))
    export(name)
    return ob


# ----------------------------------------------------------------- shared parts
GRIP_AR = [(0.040, 0.056), (0.033, 0.040), (0.0258, 0.015), (0.0214, -0.005), (0.0130, -0.022),
           (0.0122, -0.036), (0.0019, -0.056), (-0.003, -0.064), (-0.043, -0.066), (-0.044, -0.058),
           (-0.036, -0.030), (-0.0215, 0.005), (-0.014, 0.030), (-0.012, 0.056)]


def pistol_grip(m, pts=None, half=0.0145, bevel=0.003, dz=0.0, dy=0.0, name='grip'):
    """The AR-type pistol grip (profile in (y, z)), moved by (dy, dz)."""
    pts = GRIP_AR if pts is None else pts
    return part(bm_prism([(y + dy, z + dz) for (y, z) in pts], 'X', -half, half), m, bevel=bevel, name=name)


def trigger_group(m_guard, m_trig, y0=0.024, dz=0.0, half=0.0055, name='guard'):
    """A rifle trigger guard (y0 = its rear end) and trigger, as on the AR."""
    g = [(0.000, 0.022), (0.006, 0.011), (0.056, 0.011), (0.063, 0.018), (0.063, 0.040),
         (0.057, 0.040), (0.057, 0.021), (0.053, 0.017), (0.009, 0.017), (0.004, 0.026)]
    part(bm_prism([(y0 + y, z + dz) for (y, z) in g], 'X', -half, half), m_guard, bevel=0.0012, name=name)
    t = [(0.026, 0.046), (0.030, 0.034), (0.029, 0.024), (0.0255, 0.020), (0.0235, 0.023),
         (0.0255, 0.033), (0.022, 0.046)]
    part(bm_prism([(y0 + y, z + dz) for (y, z) in t], 'X', -0.003, 0.003), m_trig, name='trigger')


def rail(m, y0, y1, z, hw=0.0106, teeth=True, pitch=0.020, name='rail'):
    """A picatinny-style top rail from y0 to y1 sitting on z (teeth on top)."""
    part(bm_prism([(-hw * 0.75, z), (hw * 0.75, z), (hw, z + 0.0035), (hw, z + 0.0067), (-hw, z + 0.0067),
                   (-hw, z + 0.0035)], 'Y', y0, y1), m, bevel=0.0007, name=name)
    if not teeth:
        return
    y = y0 + 0.006
    tt = []
    while y + 0.0085 < y1:
        tt.append(bm_box(-hw, hw, y, y + 0.0085, z + 0.006, z + 0.0123))
        y += pitch
    if tt:
        tb = bm_merge(tt)
        bmesh.ops.delete(tb, geom=[f for f in tb.faces if f.normal.z < -0.9], context='FACES')
        part(tb, m, name=name + '_teeth')


def red_dot(m_body, m_hood, m_mount, y, z, name='reddot'):
    """A compact tube red dot on a rail at height z, centred at y."""
    part(bm_box(-0.0118, 0.0118, y - 0.028, y + 0.028, z, z + 0.019), m_mount, bevel=0.0018, name=name + '_mount')
    zc = z + 0.0335
    part(bm_cyl(0.0168, 0.0168, (0, y - 0.032, zc), (0, y + 0.032, zc), sides=12, rot=math.pi / 12), m_body,
         bevel=0.0018, name=name + '_body')
    part(bm_cyl(0.0188, 0.0188, (0, y + 0.026, zc), (0, y + 0.039, zc), sides=12, rot=math.pi / 12), m_hood,
         bevel=0.0012, name=name + '_hood')
    part(bm_cyl(0.0060, 0.0060, (0.012, y, zc), (0.0225, y, zc), sides=8), m_mount, name=name + '_knob')


def scope(m_tube, m_lens, m_ring, y_eye, y_obj, zc, z_base, r_tube=0.016, r_obj=0.026, r_eye=0.022,
          rings=(), turret=None, name='scope'):
    """A riflescope along y (eyepiece at y_eye, objective at y_obj) with its axis at zc; ring mounts at
    the y values in `rings`, standing on z_base. Bell and eyepiece flare to r_obj / r_eye."""
    L = y_obj - y_eye
    e1 = y_eye + 0.16 * L
    o0 = y_obj - 0.22 * L
    part(bm_cyl(r_eye, r_eye, (0, y_eye, zc), (0, y_eye + 0.07 * L, zc), sides=14), m_tube, bevel=0.0015,
         name=name + '_eye')
    part(bm_cyl(r_eye, r_tube, (0, y_eye + 0.07 * L, zc), (0, e1, zc), sides=14, caps=False), m_tube,
         name=name + '_eyecone')
    part(bm_cyl(r_tube, r_tube, (0, e1, zc), (0, o0, zc), sides=14, caps=False), m_tube, name=name + '_tube')
    part(bm_cyl(r_tube, r_obj, (0, o0, zc), (0, y_obj - 0.09 * L, zc), sides=14, caps=False), m_tube,
         name=name + '_bellcone')
    part(bm_cyl(r_obj, r_obj, (0, y_obj - 0.09 * L, zc), (0, y_obj, zc), sides=14), m_tube, bevel=0.0018,
         name=name + '_bell')
    part(bm_cyl(r_obj * 0.86, r_obj * 0.86, (0, y_obj - 0.001, zc), (0, y_obj + 0.0012, zc), sides=14), m_lens,
         name=name + '_lens')
    part(bm_cyl(r_eye * 0.8, r_eye * 0.8, (0, y_eye - 0.0012, zc), (0, y_eye + 0.001, zc), sides=14), m_lens,
         name=name + '_lens_back')
    for yr in rings:
        part(bm_box(-0.0115, 0.0115, yr - 0.009, yr + 0.009, z_base, zc - r_tube * 0.6), m_ring, bevel=0.0018,
             name=name + '_ring')
        part(bm_cyl(r_tube + 0.0035, r_tube + 0.0035, (0, yr - 0.008, zc), (0, yr + 0.008, zc), sides=14), m_ring,
             bevel=0.001, name=name + '_band')
    if turret is not None:
        yt, m_cap = turret
        part(bm_cyl(0.0095, 0.0095, (0, yt, zc + r_tube - 0.002), (0, yt, zc + r_tube + 0.017), sides=10), m_cap,
             bevel=0.001, name=name + '_turret')
        part(bm_cyl(0.0095, 0.0095, (r_tube - 0.002, yt, zc), (r_tube + 0.016, yt, zc), sides=10), m_tube,
             bevel=0.001, name=name + '_turret_side')


def vertical_grip(m, m_cap, y, z_top, height=0.062, depth=0.030, half=0.0125, name='vfg'):
    """A vertical foregrip hanging from z_top, centred at y (a slight forward rake, a cap at its base)."""
    d = depth / 2
    pts = [(y - d - 0.003, z_top), (y + d + 0.003, z_top), (y + d + 0.004, z_top - height * 0.35),
           (y + d + 0.002, z_top - height), (y - d + 0.004, z_top - height), (y - d, z_top - height * 0.35)]
    part(bm_prism(pts, 'X', -half, half), m, bevel=0.003, name=name)
    part(bm_prism([(y - d + 0.002, z_top - height + 0.004), (y + d + 0.004, z_top - height + 0.004),
                   (y + d + 0.004, z_top - height - 0.006), (y - d + 0.003, z_top - height - 0.006)], 'X',
                  -half - 0.0008, half + 0.0008), m_cap, bevel=0.0018, name=name + '_cap')
    part(bm_box(-0.010, 0.010, y - d - 0.006, y + d + 0.006, z_top - 0.002, z_top + 0.004), m, bevel=0.001,
         name=name + '_clamp')


def muzzle_brake(m, m_port, y0, zb, r=0.0125, length=0.052, ports=2, name='brake'):
    """A box-section muzzle brake from y0 forward, with dark side ports."""
    part(bm_box(-r * 1.15, r * 1.15, y0, y0 + length, zb - r, zb + r), m, bevel=0.0022, name=name)
    step = length / (ports + 1)
    for k in range(ports):
        yy = y0 + step * (k + 0.6)
        part(bm_box(-r * 1.15 - 0.0008, r * 1.15 + 0.0008, yy, yy + step * 0.5, zb - r * 0.55, zb + r * 0.55), m_port,
             name=name + '_port')


def compensator(m, m_slot, y0, zb, r=0.0115, length=0.040, name='comp'):
    """A round compensator with three top slots (a muzzle device that reads at a glance)."""
    part(bm_cyl(r, r, (0, y0, zb), (0, y0 + length, zb), sides=12), m, bevel=0.0012, name=name)
    for k in range(3):
        yy = y0 + length * (0.2 + 0.25 * k)
        part(bm_box(-r * 0.45, r * 0.45, yy, yy + length * 0.12, zb + r * 0.55, zb + r + 0.0006), m_slot,
             name=name + '_slot')


def front_post(m, y, zb, h=0.040, name='fsight'):
    """A front sight post with protective ears on a barrel at zb."""
    part(bm_box(-0.009, 0.009, y - 0.010, y + 0.010, zb - 0.010, zb + 0.012), m, bevel=0.0015, name=name + '_base')
    for sx in (-1, 1):
        x0, x1 = (0.0045, 0.0085) if sx > 0 else (-0.0085, -0.0045)
        part(bm_box(x0, x1, y - 0.006, y + 0.006, zb + 0.010, zb + h), m, bevel=0.0008, name=name + '_ear')
    part(bm_box(-0.0016, 0.0016, y - 0.004, y + 0.004, zb + 0.010, zb + h - 0.006), m, name=name + '_post')
