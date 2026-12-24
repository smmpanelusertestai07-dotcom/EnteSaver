# The game's own places in the monsoon, painted by Blender alone (no pictures, no models of others): slate clouds with one low
# warm sun under them, two-tone walls, wet concrete, the flooded yard and the works beyond it in the haze.
#   blender -b --factory-startup -P Tools/look/monsoon_hall.py -- <view> <out> <width> <samples>
# Views:
#   result  the goods hall behind the results' hero (Resources/Art/Look/results_place.jpg, 1600, 28), seen by the hero's own
#           camera (Screens/Results/HeroView.cs), so that he stands on its floor
#   yard    the card behind the lobby's stage (Resources/Art/UI/lobby_skyline.png, 2048, 20), seen by the lobby's camera; its
#           upper edge and its sides fade into the stage's own sky
#   key     the game's one large picture, behind the boot page, the loading page and the log-in (Resources/Art/UI/keyart_clean.jpg,
#           1920, 20): the same hall from deeper inside, a player on its wet floor looking out into the light. He stands between the
#           words at the lower left and what the loading page teaches; the upper right is the dark roof under the logo
#   duel    two players facing each other in that hall, the picture of the 1 VS 1 (Resources/Art/Look/duel.jpg, 1600, 20; and
#           640 wide as Resources/Art/UI/mode_lonewolf.jpg)
import json
import math
import os
import random
import sys

import bpy
import numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
view, out, width, samples = args[0], args[1], int(args[2]), int(args[3])
random.seed(7)
GAME = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def srgb(hexa, k=1.0):
    v = [int(hexa[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple((c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4) * k for c in v) + (1.0,)


SUN_AZ = math.radians(40 if view == "yard" else 24)     # to the right of straight ahead (the lobby's sun: LobbyStage.SUN_TOWARD)
SUN_EL = math.radians(8)
FOG = srgb("93A5A6")
FOG_WARM = srgb("D9C3A6") if view == "yard" else srgb("F0BE8C")
WARM_FROM = 0.45 if view == "yard" else 0.86            # how far from the sun the haze starts to take its warmth (a cosine)
FAR_FOG = 0.0098 if view == "yard" else 0.0085
FOG_FROM = 92.0 if view == "yard" else 0.0              # m from the camera: the haze of the yard's card begins just before its first row
MIST = 3.2 if view == "yard" else 0.0                   # m: mist that lies on the water, thinner with the height


# ------------------------------------------------------------------ the sky: slate clouds over one warm band
def sky():
    w = bpy.data.worlds.new("Sky")
    scene.world = w
    w.use_nodes = True
    n, l = w.node_tree.nodes, w.node_tree.links
    n.clear()
    geo = n.new("ShaderNodeTexCoord")
    sep = n.new("ShaderNodeSeparateXYZ")
    l.new(geo.outputs["Generated"], sep.inputs[0])

    def m(op, a, b=None, c=None):
        x = n.new("ShaderNodeMath")
        x.operation = op
        for i, v in enumerate((a, b, c)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                x.inputs[i].default_value = v
            else:
                l.new(v, x.inputs[i])
        return x.outputs[0]

    z = m("MAXIMUM", sep.outputs[2], 0.0)
    # the clouds lie on a plane overhead: the direction over its height
    h = m("ADD", z, 0.06)
    px, py = m("DIVIDE", sep.outputs[0], h), m("DIVIDE", sep.outputs[1], h)
    comb = n.new("ShaderNodeCombineXYZ")
    l.new(m("MULTIPLY", px, 0.55), comb.inputs[0])
    l.new(m("MULTIPLY", py, 0.42), comb.inputs[1])

    def noise(scale, detail, rough, shift):
        t = n.new("ShaderNodeTexNoise")
        t.inputs["Scale"].default_value = scale
        t.inputs["Detail"].default_value = detail
        t.inputs["Roughness"].default_value = rough
        t.inputs["Distortion"].default_value = 0.35
        o = n.new("ShaderNodeVectorMath")
        o.operation = "ADD"
        o.inputs[1].default_value = shift
        l.new(comb.outputs[0], o.inputs[0])
        l.new(o.outputs[0], t.inputs["Vector"])
        return t.outputs[0]

    big = noise(0.55, 9.0, 0.56, (3.1, 1.7, 0.0))
    low = noise(0.55, 9.0, 0.56, (3.1, 1.52, 0.0))        # the same clouds a little nearer: their lit undersides
    ramp = n.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "EASE"
    e = ramp.color_ramp.elements
    e[0].position, e[0].color = 0.30, srgb("46525A")
    e[1].position, e[1].color = 0.72, srgb("A3ABA9")
    x = e.new(0.52)
    x.color = srgb("6E787C")
    l.new(big, ramp.inputs[0])
    # the warm band over the horizon, strongest toward the sun
    sun = (math.sin(SUN_AZ), math.cos(SUN_AZ), 0.05)
    dot = n.new("ShaderNodeVectorMath")
    dot.operation = "DOT_PRODUCT"
    dot.inputs[1].default_value = sun
    nor = n.new("ShaderNodeVectorMath")
    nor.operation = "NORMALIZE"
    l.new(geo.outputs["Generated"], nor.inputs[0])
    l.new(nor.outputs[0], dot.inputs[0])
    toward = m("MAXIMUM", dot.outputs["Value"], 0.0)
    band = m("POWER", m("SUBTRACT", 1.0, m("MINIMUM", m("DIVIDE", z, m("ADD", 0.055, m("MULTIPLY", big, 0.12))), 1.0)), 1.15)
    side = m("ADD", 0.34, m("MULTIPLY", m("POWER", toward, 6.0), 0.8))
    warm = m("MULTIPLY", band, side)
    mix = n.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    l.new(m("MINIMUM", warm, 1.0), mix.inputs[0])
    l.new(ramp.outputs[0], mix.inputs[6])
    mix.inputs[7].default_value = srgb("F4C48E")
    # the undersides of the clouds toward the sun
    under = m("MULTIPLY", m("MAXIMUM", m("SUBTRACT", big, low), 0.0), m("MULTIPLY", m("POWER", toward, 3.0), 9.0))
    under = m("MULTIPLY", under, m("MAXIMUM", m("SUBTRACT", 1.0, m("MULTIPLY", z, 1.7)), 0.0))
    mix2 = n.new("ShaderNodeMix")
    mix2.data_type = "RGBA"
    l.new(m("MINIMUM", under, 0.85), mix2.inputs[0])
    l.new(mix.outputs[2], mix2.inputs[6])
    mix2.inputs[7].default_value = srgb("EFC998")
    # the sun behind the band: a soft core
    core = m("MULTIPLY", m("POWER", toward, 90.0), band)
    add = n.new("ShaderNodeMix")
    add.data_type = "RGBA"
    add.blend_type = "ADD"
    l.new(m("MINIMUM", m("MULTIPLY", core, 0.9), 1.0), add.inputs[0])
    l.new(mix2.outputs[2], add.inputs[6])
    add.inputs[7].default_value = srgb("FFE2B4", 1.4)
    bg = n.new("ShaderNodeBackground")
    bg.inputs[1].default_value = 1.0
    l.new(add.outputs[2], bg.inputs[0])
    o = n.new("ShaderNodeOutputWorld")
    l.new(bg.outputs[0], o.inputs[0])


# ------------------------------------------------------------------ materials, each with the haze in it
def material(name, colour, rough=0.8, metal=0.0, paint=None, sheet=0.0, dirt=0.35, wet=False, fog=0.006, bump=0.25, emit=None, leaves=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    n, l = mat.node_tree.nodes, mat.node_tree.links
    n.clear()
    o = n.new("ShaderNodeOutputMaterial")
    p = n.new("ShaderNodeBsdfPrincipled")
    pos = n.new("ShaderNodeNewGeometry")
    base = n.new("ShaderNodeRGB")
    base.outputs[0].default_value = srgb(colour)
    col = base.outputs[0]

    def noise(scale, detail=6.0, rough_=0.6, stretch=(1, 1, 1)):
        mp = n.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = stretch
        l.new(pos.outputs["Position"], mp.inputs[0])
        t = n.new("ShaderNodeTexNoise")
        t.inputs["Scale"].default_value = scale
        t.inputs["Detail"].default_value = detail
        t.inputs["Roughness"].default_value = rough_
        l.new(mp.outputs[0], t.inputs["Vector"])
        return t.outputs[0]

    def ramp(v, a, b, lo=0.0, hi=1.0):
        r = n.new("ShaderNodeMapRange")
        r.inputs[1].default_value, r.inputs[2].default_value = a, b
        r.inputs[3].default_value, r.inputs[4].default_value = lo, hi
        l.new(v, r.inputs[0])
        return r.outputs[0]

    def mixc(f, a, b, blend="MIX"):
        x = n.new("ShaderNodeMix")
        x.data_type = "RGBA"
        x.blend_type = blend
        if isinstance(f, (int, float)):
            x.inputs[0].default_value = f
        else:
            l.new(f, x.inputs[0])
        for i, v in ((6, a), (7, b)):
            if isinstance(v, tuple):
                x.inputs[i].default_value = v
            else:
                l.new(v, x.inputs[i])
        return x.outputs[2]

    if paint:                           # two-tone wall: `paint` up to a height, the colour over it
        s = n.new("ShaderNodeSeparateXYZ")
        l.new(pos.outputs["Position"], s.inputs[0])
        edge = ramp(s.outputs[2], paint[1] - 0.012, paint[1] + 0.012)
        col = mixc(edge, srgb(paint[0]), col)
    # stains: broad, and streaks running down
    col = mixc(ramp(noise(0.7), 0.35, 0.75, 0.0, dirt), col, srgb("333C3B"))
    col = mixc(ramp(noise(2.2, 8.0, 0.65, (1.0, 1.0, 0.12)), 0.52, 0.8, 0.0, dirt * 1.2), col, srgb("4B463A"))
    l.new(col, p.inputs["Base Color"])
    p.inputs["Metallic"].default_value = metal
    if wet:                             # puddles: smooth where the ground is low
        pud = ramp(noise(0.42, 5.0, 0.55), 0.44, 0.60)
        l.new(ramp(pud, 0.0, 1.0, 0.07, rough), p.inputs["Roughness"])
        col2 = mixc(ramp(pud, 0.0, 1.0, 0.55, 0.0), col, srgb("1B2426"))
        l.new(col2, p.inputs["Base Color"])
        b = n.new("ShaderNodeBump")
        b.inputs["Distance"].default_value = 0.012
        l.new(noise(9.0, 8.0, 0.7), b.inputs["Height"])
        l.new(ramp(pud, 0.2, 1.0, 0.0, bump), b.inputs["Strength"])
        l.new(b.outputs[0], p.inputs["Normal"])
    else:
        l.new(ramp(noise(3.0), 0.3, 0.7, rough * 0.8, min(1.0, rough * 1.15)), p.inputs["Roughness"])
        b = n.new("ShaderNodeBump")
        b.inputs["Distance"].default_value = 0.01
        b.inputs["Strength"].default_value = bump
        l.new(noise(14.0, 6.0, 0.7), b.inputs["Height"])
        l.new(b.outputs[0], p.inputs["Normal"])
    d = n.new("ShaderNodeLightPath")
    far = n.new("ShaderNodeMath")
    far.operation = "MULTIPLY"
    far.inputs[1].default_value = -fog
    if FOG_FROM:
        past = n.new("ShaderNodeMath")
        past.operation = "SUBTRACT"
        past.use_clamp = False
        past.inputs[1].default_value = FOG_FROM
        l.new(d.outputs["Ray Length"], past.inputs[0])
        over = n.new("ShaderNodeMath")
        over.operation = "MAXIMUM"
        over.inputs[1].default_value = 0.0
        l.new(past.outputs[0], over.inputs[0])
        l.new(over.outputs[0], far.inputs[0])
    else:
        l.new(d.outputs["Ray Length"], far.inputs[0])
    ex = n.new("ShaderNodeMath")
    ex.operation = "EXPONENT"
    l.new(far.outputs[0], ex.inputs[0])
    inv = n.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    l.new(ex.outputs[0], inv.inputs[1])
    amount = inv.outputs[0]
    if MIST:
        s = n.new("ShaderNodeSeparateXYZ")
        l.new(pos.outputs["Position"], s.inputs[0])
        low = ramp(s.outputs[2], 0.0, MIST, 1.0, 0.0)
        thick = n.new("ShaderNodeMath")
        thick.operation = "MULTIPLY"
        l.new(low, thick.inputs[0])
        l.new(low, thick.inputs[1])
        clear = n.new("ShaderNodeMath")
        clear.operation = "MULTIPLY_ADD"                # what the mist leaves of the clear part
        clear.inputs[1].default_value, clear.inputs[2].default_value = -0.9, 1.0
        l.new(thick.outputs[0], clear.inputs[0])
        left = n.new("ShaderNodeMath")
        left.operation = "MULTIPLY"
        l.new(ex.outputs[0], left.inputs[0])
        l.new(clear.outputs[0], left.inputs[1])
        both = n.new("ShaderNodeMath")
        both.operation = "SUBTRACT"
        both.inputs[0].default_value = 1.0
        l.new(left.outputs[0], both.inputs[1])
        amount = both.outputs[0]
    # the haze takes the warm light toward the sun
    inc = n.new("ShaderNodeVectorMath")
    inc.operation = "DOT_PRODUCT"
    inc.inputs[1].default_value = (-math.sin(SUN_AZ), -math.cos(SUN_AZ), 0.0)
    l.new(pos.outputs["Incoming"], inc.inputs[0])
    hz = n.new("ShaderNodeEmission")
    l.new(mixc(ramp(inc.outputs["Value"], WARM_FROM, 1.0, 0.0, 0.8), FOG, FOG_WARM), hz.inputs[0])
    hz.inputs[1].default_value = 0.85
    mx = n.new("ShaderNodeMixShader")
    l.new(amount, mx.inputs[0])
    l.new(p.outputs[0], mx.inputs[1])
    l.new(hz.outputs[0], mx.inputs[2])
    if emit:
        p.inputs["Emission Color"].default_value = srgb(emit[0])
        p.inputs["Emission Strength"].default_value = emit[1]
    if leaves:                          # a crown is leaves and gaps, thinner toward its edge
        gap = n.new("ShaderNodeBsdfTransparent")
        air = n.new("ShaderNodeMixShader")
        l.new(ramp(noise(leaves, 5.0, 0.7), 0.50, 0.56), air.inputs[0])
        l.new(mx.outputs[0], air.inputs[1])
        l.new(gap.outputs[0], air.inputs[2])
        l.new(air.outputs[0], o.inputs[0])
    else:
        l.new(mx.outputs[0], o.inputs[0])
    return mat


def add(name, verts, faces, mat, smooth=False):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    me.materials.append(mat)
    if smooth:
        for poly in me.polygons:
            poly.use_smooth = True
    return ob


def box(name, c, s, mat, yaw=0.0, bevel=0.0):
    x, y, z = (v * 0.5 for v in s)
    v = [(-x, -y, -z), (x, -y, -z), (x, y, -z), (-x, y, -z), (-x, -y, z), (x, -y, z), (x, y, z), (-x, y, z)]
    f = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    ob = add(name, v, f, mat)
    ob.location = c
    ob.rotation_euler[2] = math.radians(yaw)
    if bevel:
        b = ob.modifiers.new("b", "BEVEL")
        b.width = bevel
        b.segments = 2
    return ob


def bar(name, a, b, r, mat):
    """A steel angle from a to b."""
    ax = [b[i] - a[i] for i in range(3)]
    L = math.sqrt(sum(v * v for v in ax))
    ob = box(name, [(a[i] + b[i]) * 0.5 for i in range(3)], (r, r, L), mat)
    from mathutils import Vector
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(Vector(ax).normalized())
    return ob


def sheet(name, a, b, c, mat, wave=0.18, depth=0.035):
    """Corrugated sheet over the parallelogram a, a + (b - a), a + (c - a): the ribs run from a to c."""
    from mathutils import Vector
    a, b, c = Vector(a), Vector(b), Vector(c)
    u, v = b - a, c - a
    nrm = u.cross(v).normalized()
    k = max(2, int(u.length / wave) * 4)
    vs, fs = [], []
    for i in range(k + 1):
        t = i / k
        off = nrm * depth * math.sin(t * u.length / wave * 2 * math.pi)
        vs += [a + u * t + off, a + u * t + v + off]
    for i in range(k):
        fs.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1))
    return add(name, [tuple(p) for p in vs], fs, mat, True)


# ------------------------------------------------------------------ the hall
W, OPEN, EAVE, RIDGE = 8.0, 10.0, 5.15, 7.6


def hall():
    floor = material("Floor", "868880", 0.55, wet=True, dirt=0.3, bump=0.35)
    steel = material("Steel", "49605A", 0.55, 0.3, dirt=0.5)
    wall = material("Wall", "CFC4AB", 0.85, paint=("55695C", 1.45), dirt=0.42)
    roof = material("Roof", "5F6B70", 0.6, 0.35, dirt=0.5)
    gable = material("Gable", "52645F", 0.62, 0.25, dirt=0.4)
    light = material("Skylight", "C9D2C8", 0.35, emit=("BFD0CC", 0.55), dirt=0.25)
    edge = material("Edge", "CFC4AB", 0.7, dirt=0.55)
    n = 40
    # the floor up to the loading edge
    add("Floor", [(-W, -14, 0), (W, -14, 0), (W, OPEN, 0), (-W, OPEN, 0)], [(0, 1, 2, 3)], floor)
    add("Dock", [(-W, OPEN, 0), (W, OPEN, 0), (W, OPEN, -1.2), (-W, OPEN, -1.2)], [(0, 3, 2, 1)], wall)
    box("Kerb", (0, OPEN - 0.14, 0.03), (2 * W, 0.28, 0.06), edge, bevel=0.015)
    # a worn painted line along the edge and two lanes
    for x in (-3.1, 3.1):
        for y in range(-3, 10, 2):
            box("Lane", (x, y + 0.5, 0.002), (0.11, 1.2, 0.004), edge)
    # side walls with a band of windows
    for s in (-1, 1):
        for y0 in range(-14, 10, 6):
            box("WallLow", (s * (W + 0.12), y0 + 3, 1.3), (0.24, 6, 2.6), wall)
            box("WallTop", (s * (W + 0.12), y0 + 3, EAVE - 0.35), (0.24, 6, 0.7), wall)
            for k in range(5):
                box("Mullion", (s * (W + 0.05), y0 + 0.6 + k * 1.2, (2.6 + EAVE - 0.7) * 0.5), (0.07, 0.07, EAVE - 3.3), steel)
            for z in (2.6, (2.6 + EAVE - 0.7) * 0.5, EAVE - 0.7):
                box("Rail", (s * (W + 0.05), y0 + 3, z), (0.07, 6, 0.06), steel)
    # columns, crane-free: plain rolled sections with a foot
    for s in (-1, 1):
        for y in (-8, -2, 4, OPEN - 0.2):
            x = s * (W - 0.32)
            box("Web", (x, y, EAVE * 0.5), (0.26, 0.03, EAVE), steel)
            for q in (-1, 1):
                box("Flange", (x + q * 0.13, y, EAVE * 0.5), (0.03, 0.26, EAVE), steel)
            box("Foot", (x, y, 0.12), (0.62, 0.52, 0.24), edge, bevel=0.03)
            bar("Knee", (x - s * 0.1, y, EAVE - 1.0), (x - s * 1.2, y, EAVE + 0.02), 0.09, steel)
    # trusses
    for y in (-8, -2, 4, OPEN - 0.2):
        bar("Chord", (-W, y, EAVE), (W, y, EAVE), 0.13, steel)
        for s in (-1, 1):
            bar("Rafter", (s * W, y, EAVE + 0.12), (0, y, RIDGE), 0.13, steel)
            for k in range(1, 5):
                x0, x1 = s * W * (1 - k / 5), s * W * (1 - (k - 1) / 5)
                z0 = EAVE + 0.12 + (RIDGE - EAVE - 0.12) * k / 5
                bar("Post", (x0, y, EAVE), (x0, y, z0), 0.075, steel)
                bar("Brace", (x1, y, EAVE), (x0, y, z0), 0.065, steel)
    for s in (-1, 1):
        for k in range(1, 6):
            x = s * W * (1 - k / 6)
            z = EAVE + 0.2 + (RIDGE - EAVE - 0.1) * k / 6
            bar("Purlin", (x, -14, z), (x, OPEN + 0.5, z), 0.09, steel)
    # the roof: sheets with clear ones between
    for s in (-1, 1):
        y = -14.0
        i = 0
        while y < OPEN + 0.6:
            y1 = min(y + (0.95 if i % 5 == 3 else 1.9), OPEN + 0.7)
            a, b, c = (s * (W + 0.6), y, EAVE + 0.14), (s * (W + 0.6), y1, EAVE + 0.14), (0, y, RIDGE + 0.24)
            clear = i % 5 == 3 and not (view == "key" and s > 0)        # (the logo stands over the right side of the key picture's roof)
            sheet("Sheet", a, b, c, light if clear else roof)
            y, i = y1, i + 1
    # the closed gable over the opening
    for k in range(16):
        x0, x1 = -W + k, -W + k + 1
        def top(x):
            return EAVE + 0.1 + (RIDGE - EAVE) * (1 - abs(x) / W)
        vs, fs = [], []
        m = 24
        for i in range(m + 1):
            x = x0 + (x1 - x0) * i / m
            off = 0.03 * math.sin(i / m * 6 * 2 * math.pi)
            vs += [(x, OPEN + 0.02 + off, EAVE - 0.35), (x, OPEN + 0.02 + off, top(x))]
        for i in range(m):
            fs.append((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2))
        add("Gable", vs, fs, gable, True)
    bar("Lintel", (-W, OPEN - 0.05, EAVE - 0.36), (W, OPEN - 0.05, EAVE - 0.36), 0.2, steel)
    bar("Gutter", (-W - 0.6, OPEN + 0.75, EAVE - 0.5), (W + 0.6, OPEN + 0.75, EAVE - 0.5), 0.12, roof)


def goods():
    wood = material("Wood", "9A7B55", 0.8, dirt=0.45)
    jute = material("Jute", "A8926C", 0.95, dirt=0.35)
    teal = material("Teal", "0FA69B", 0.5, 0.1, dirt=0.45)
    brick = material("Brick", "96685A", 0.6, 0.1, dirt=0.45)

    def crate(x, y, z, s, yaw):
        box("Crate", (x, y, z + s / 2), (s * 0.96, s * 0.96, s * 0.96), wood, yaw)
        c, q = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
        for dx, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            ox, oy = dx * s * 0.46, dy * s * 0.46
            box("Edge", (x + ox * c - oy * q, y + ox * q + oy * c, z + s / 2), (s * 0.11, s * 0.11, s), wood, yaw, 0.01)
        for h in (0.05, 0.95):
            for dy in (-1, 1):
                ox, oy = 0, dy * s * 0.47
                box("Batten", (x - oy * q, y + oy * c, z + s * h), (s * 0.98, s * 0.09, s * 0.1), wood, yaw, 0.008)
                box("Batten", (x + dy * s * 0.47 * c, y + dy * s * 0.47 * q, z + s * h), (s * 0.09, s * 0.98, s * 0.1), wood, yaw, 0.008)

    def drum(x, y, mat):
        k = 28
        prof = [(0.29, 0.0), (0.30, 0.02), (0.29, 0.04), (0.285, 0.28), (0.30, 0.30), (0.285, 0.32), (0.285, 0.58), (0.30, 0.60),
                (0.285, 0.62), (0.285, 0.86), (0.30, 0.88), (0.29, 0.90), (0.27, 0.885)]
        vs = [(x + r * math.cos(2 * math.pi * i / k), y + r * math.sin(2 * math.pi * i / k), h) for r, h in prof for i in range(k)]
        fs = [(j * k + i, j * k + (i + 1) % k, (j + 1) * k + (i + 1) % k, (j + 1) * k + i) for j in range(len(prof) - 1) for i in range(k)]
        fs.append(tuple((len(prof) - 1) * k + i for i in range(k)))
        add("Drum", vs, fs, mat, True)

    def sack(x, y, z, yaw):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, location=(x, y, z + 0.13))
        ob = bpy.context.object
        ob.scale = (0.42, 0.27, 0.14)
        ob.rotation_euler[2] = math.radians(yaw)
        for poly in ob.data.polygons:
            poly.use_smooth = True
        ob.data.materials.append(jute)

    crate(-5.6, 7.2, 0, 1.05, 8)
    crate(-6.4, 8.5, 0, 1.05, -5)
    crate(-5.75, 7.35, 1.05, 0.8, 23)
    sack(-4.35, 7.0, 0.0, 12)
    sack(-4.45, 7.6, 0.0, -8)
    sack(-4.4, 7.25, 0.24, 4)
    drum(5.2, 7.6, teal)
    drum(5.85, 8.1, brick)
    drum(5.95, 7.35, teal)
    crate(6.6, 8.9, 0, 1.0, -14)
    if view == "duel":                          # along the wall behind the second player
        crate(6.5, -0.4, 0, 1.05, 4)
        crate(6.45, 0.95, 0, 1.05, -6)
        crate(6.5, 0.2, 1.05, 0.8, 17)
        drum(6.6, 2.1, teal)
        for k, (x, y) in enumerate(((2.6, 2.4), (3.4, 2.15), (4.2, 1.9))):      # and a low row of sacks between the two
            sack(x, y, 0.0, -17)
            sack(x + 0.02, y, 0.24, -14)
            if k < 2:
                sack(x + 0.4, y - 0.12, 0.48, -18)
    # a stack of pallets
    for k in range(5):
        for j in range(5):
            box("Slat", (4.0, 8.62 + j * 0.2, 0.13 + k * 0.15), (1.1, 0.13, 0.025), wood, 3)
        for j in (-1, 0, 1):
            box("Runner", (4.0 + j * 0.48, 9.02, 0.07 + k * 0.15), (0.09, 0.95, 0.1), wood, 3)


# ------------------------------------------------------------------ outside: the flooded yard and the works beyond it
def water(near, level):
    mat = bpy.data.materials.new("Water")
    mat.use_nodes = True
    n, l = mat.node_tree.nodes, mat.node_tree.links
    n.clear()
    o = n.new("ShaderNodeOutputMaterial")
    p = n.new("ShaderNodeBsdfPrincipled")
    p.inputs["Base Color"].default_value = srgb("54706A")
    p.inputs["Roughness"].default_value = 0.06
    p.inputs["IOR"].default_value = 1.33
    pos = n.new("ShaderNodeNewGeometry")
    mp = n.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (0.8, 2.4, 1.0)
    l.new(pos.outputs["Position"], mp.inputs[0])
    t = n.new("ShaderNodeTexNoise")
    t.inputs["Scale"].default_value = 1.7
    t.inputs["Detail"].default_value = 5.0
    l.new(mp.outputs[0], t.inputs["Vector"])
    b = n.new("ShaderNodeBump")
    b.inputs["Strength"].default_value = 0.22
    b.inputs["Distance"].default_value = 0.06
    l.new(t.outputs[0], b.inputs["Height"])
    l.new(b.outputs[0], p.inputs["Normal"])
    l.new(p.outputs[0], o.inputs[0])
    add("Water", [(-900, near, level), (900, near, level), (900, 2200, level), (-900, 2200, level)], [(0, 1, 2, 3)], mat)


def works(x, y, w, d, h, teeth, mat, roof):
    """A long shed with a saw-tooth roof."""
    box("Works", (x, y, h * 0.5 - 0.6), (w, d, h), mat)
    t = w / teeth
    for i in range(teeth):
        x0 = x - w / 2 + i * t
        vs = [(x0, y - d / 2, h - 0.6), (x0 + t, y - d / 2, h - 0.6), (x0, y - d / 2, h - 0.6 + t * 0.55),
              (x0, y + d / 2, h - 0.6), (x0 + t, y + d / 2, h - 0.6), (x0, y + d / 2, h - 0.6 + t * 0.55)]
        add("Tooth", vs, [(0, 1, 2), (3, 5, 4), (1, 4, 5, 2), (0, 2, 5, 3)], roof)


def stack(x, y, h, r, mat):
    """A round brick stack, a little wider at its foot, with a collar at its top."""
    k = 20
    rings = ((r, -1), (r * 0.63, h - 1), (r * 0.77, h - 0.8), (r * 0.77, h))
    vs = [(x + q * math.cos(2 * math.pi * i / k), y + q * math.sin(2 * math.pi * i / k), z) for q, z in rings for i in range(k)]
    fs = [(j * k + i, j * k + (i + 1) % k, (j + 1) * k + (i + 1) % k, (j + 1) * k + i) for j in range(3) for i in range(k)]
    fs.append(tuple(3 * k + i for i in range(k)))
    add("Stack", vs, fs, mat, True)


def tank(x, y, h, size, mat):
    """A water tank on four legs."""
    e = size * 0.36
    for dx in (-e, e):
        for dy in (-e, e):
            box("Leg", (x + dx, y + dy, h * 0.5 - 0.6), (size * 0.075, size * 0.075, h), mat)
    for z in (0.35, 0.7):
        for dy in (-e, e):
            box("Tie", (x, y + dy, h * z), (2 * e, size * 0.05, size * 0.05), mat)
    box("Tank", (x, y, h + size * 0.32 - 0.6), (size, size, size * 0.64), mat, bevel=size * 0.08)


def tree(x, y, h, r, wood, leaf):
    """A rain tree: a trunk that forks low, a wide crown, flat below and round above, made of many clumps of leaves."""
    fork = h * 0.3
    bar("Trunk", (x, y, -0.6), (x + r * 0.03, y, fork), r * 0.07, wood)
    for q in range(6):
        a = 2 * math.pi * (q + random.uniform(-0.3, 0.3)) / 6
        reach = r * random.uniform(0.42, 0.7)
        bar("Limb", (x + r * 0.03, y, fork - 0.05 * h), (x + math.cos(a) * reach, y + math.sin(a) * reach, h * 0.72), r * 0.03, wood)
    tex = bpy.data.textures.new("Leaves", "CLOUDS")
    tex.noise_scale = 0.16 * r
    for q in range(26):
        a, out_ = random.uniform(0, 6.28), math.sqrt(random.uniform(0.0, 1.0)) * 0.88
        size = r * random.uniform(0.2, 0.32) * (1.15 - 0.35 * out_)
        rise = (1.0 - out_ * out_) * h * 0.24 * random.uniform(0.35, 1.0)
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=size, location=(
            x + math.cos(a) * r * out_, y + math.sin(a) * r * out_, h * 0.72 + rise))
        ob = bpy.context.object
        ob.scale = (1.25, 1.25, 0.62)
        dm = ob.modifiers.new("Leaves", "DISPLACE")
        dm.texture = tex
        dm.texture_coords = "GLOBAL"
        dm.strength = 0.16 * r
        ob.data.materials.append(leaf)


def palm(x, y, h, lean, wood, leaf):
    pts, k = 8, h / 9.5
    for i in range(pts):
        a, b = i / pts, (i + 1) / pts
        bar("PalmTrunk", (x + lean * h * a * a, y, h * a - 0.6), (x + lean * h * b * b, y, h * b - 0.6), (0.26 - 0.1 * a) * k, wood)
    cx, cz = x + lean * h, h - 0.6
    for q in range(13):
        a = 2 * math.pi * q / 13 + random.uniform(-0.15, 0.15)
        up = random.uniform(-0.1, 0.75)
        long_ = random.uniform(2.3, 3.0) * k
        vs, fs = [], []
        for i in range(9):
            t = i / 8
            r = long_ * t
            z = cz + up * r - 0.55 * r * r / long_
            wide = (0.34 * math.sin(math.pi * min(1.0, t * 0.92 + 0.08)) + 0.02) * k
            px, py = cx + math.cos(a) * r, y + math.sin(a) * r
            nx, ny = -math.sin(a), math.cos(a)
            vs += [(px + nx * wide, py + ny * wide, z - 0.18 * wide), (px, py, z + 0.05 * k), (px - nx * wide, py - ny * wide, z - 0.18 * wide)]
        for i in range(8):
            fs += [(3 * i, 3 * i + 1, 3 * i + 4, 3 * i + 3), (3 * i + 1, 3 * i + 2, 3 * i + 5, 3 * i + 4)]
        add("Frond", vs, fs, leaf)


def wires(places, h, mat):
    """Poles with three sagging wires from one to the next."""
    k = h / 7.9
    for x, y in places:
        box("Pole", (x, y, h * 0.5 - 0.4), (0.22 * k, 0.22 * k, h + 0.7), mat)
        box("Arm", (x, y, h - 0.5 * k), (2.0 * k, 0.14 * k, 0.14 * k), mat)
    for (x0, y0), (x1, y1) in zip(places, places[1:]):
        for off in (-0.85 * k, 0.0, 0.85 * k):
            last = None
            for i in range(13):
                t = i / 12
                q = (x0 + (x1 - x0) * t + off, y0 + (y1 - y0) * t, h - 0.35 * k - 4.4 * k * t * (1 - t))
                if last:
                    bar("Wire", last, q, 0.045 * k, mat)
                last = q


def outside():
    far = material("Far", "6B6F6A", 0.9, fog=FAR_FOG, dirt=0.3)
    brick = material("FarBrick", "96685A", 0.9, fog=FAR_FOG, dirt=0.3)
    roof = material("FarRoof", "55656A", 0.7, 0.2, fog=FAR_FOG, dirt=0.3)
    leaf = material("Leaf", "4D6350", 0.9, fog=FAR_FOG, dirt=0.2, leaves=1.1 if view == "yard" else 2.2)
    pole = material("Pole", "4F5652", 0.8, fog=FAR_FOG, dirt=0.3)
    if view == "yard":                          # (all beyond the 99 m where the lobby's card stands)
        water(94, -0.2)
        for x, y, w, h, teeth, mat in ((-66, 150, 74, 9.0, 7, brick), (24, 200, 104, 11.0, 10, far), (112, 146, 56, 9.5, 5, brick),
                                       (-150, 215, 90, 12.0, 8, far), (190, 220, 90, 12.0, 8, far)):
            works(x, y, w, 20, h, teeth, mat, roof)
        stack(-26, 168, 32, 2.3, brick)
        stack(70, 214, 34, 2.6, far)
        stack(-112, 170, 25, 2.0, brick)
        tank(52, 138, 14, 7.0, far)
        for x, y, h, r in ((-96, 124, 13, 7), (-86, 130, 10, 6), (-47, 138, 11, 6), (-10, 150, 12, 7), (6, 144, 9.5, 5.5), (36, 132, 11, 6),
                           (80, 128, 13, 7), (90, 134, 10, 6), (140, 130, 13, 8), (-134, 140, 13, 8), (-30, 240, 17, 12), (120, 250, 17, 12)):
            tree(x, y, h, r, pole, leaf)
        for x, y, h, lean in ((-40, 112, 15, 0.10), (-45.5, 116, 12.5, -0.08), (22, 118, 15, -0.09), (27, 122, 12, 0.06), (98, 114, 15.5, 0.08),
                              (-78, 118, 14, 0.05)):
            palm(x, y, h, lean, pole, leaf)
        wires([(-104, 106), (-62, 109), (-20, 112), (22, 115), (64, 118), (106, 121), (148, 124)], 10.5, pole)
        return
    water(OPEN, -0.55)
    works(-26, 74, 30, 14, 5.2, 5, brick, roof)
    works(12, 96, 44, 16, 5.0, 7, far, roof)
    works(58, 84, 26, 14, 6.0, 4, brick, roof)
    works(-74, 110, 46, 16, 6.0, 7, far, roof)
    stack(-9, 104, 23, 1.5, brick)
    tank(24, 92, 11, 4.6, far)
    for x, y, h, r in ((-44, 66, 7.5, 3.6), (-39, 72, 6.0, 3.0), (-15, 86, 6.8, 3.3), (30, 70, 6.2, 2.9), (44, 72, 8.0, 3.8),
                       (49, 77, 6.0, 3.0), (78, 80, 8, 4), (-60, 82, 7, 3.6), (-6, 120, 8, 5), (66, 120, 9, 6), (-96, 90, 9, 5)):
        tree(x, y, h, r, pole, leaf)
    for x, y, h, lean in ((-22, 58, 9.5, 0.10), (-25, 61, 8.0, -0.08), (36, 60, 10.0, -0.09), (17, 72, 9, 0.05)):
        palm(x, y, h, lean, pole, leaf)
    wires([(-20, 40), (2, 47), (25, 54), (50, 61)], 7.9, pole)
    # the yard's low wall, broken in the middle, and its two posts
    wall = material("YardWall", "CFC4AB", 0.9, paint=("96685A", 0.35), fog=FAR_FOG, dirt=0.5)
    box("YardWall", (-46, 38, 0.1), (56, 0.3, 1.5), wall)
    box("YardWall", (52, 38, 0.1), (56, 0.3, 1.5), wall)
    for x in (-18, 24):
        box("Post", (x, 38, 0.6), (0.7, 0.7, 2.6), wall, bevel=0.05)


# ------------------------------------------------------------------ the player, seen from behind (the game's own model, pose and gun)
def player(x, y, yaw, second, outfit="desert"):
    from mathutils import Matrix, Vector
    here = os.path.join(GAME, "assets", "character")
    gun = os.path.join(GAME, "Unity", "Assets", "WolfArena", "Resources", "Art", "weapons", "weapon_ar.glb")
    with open(os.path.join(here, "manifest.json"), encoding="utf-8") as f:
        wear = next(b for b in json.load(f)["bundles"] if b["id"] == outfit)
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(here, "character.glb"))
    new = [o for o in scene.objects if o not in before]
    rig = next(o for o in new if o.type == "ARMATURE")
    for ob in new:
        part = ob.name.split(".")[0]
        if ob.type == "MESH" and (part in wear.get("hide", []) or part.startswith("Outfit_") and part not in wear["meshes"]):
            bpy.data.objects.remove(ob, do_unlink=True)
    moves = rig.animation_data
    for t in list(moves.nla_tracks):
        moves.nla_tracks.remove(t)
    act = next(a for a in bpy.data.actions if a.name.split(".")[0].replace("_Armature", "") == "idle")
    moves.action = act
    moves.action_slot = act.slots[0]
    scene.frame_set(int(round(second * scene.render.fps)))
    rig.rotation_mode = "XYZ"
    rig.location = (x, y, 0.0)
    rig.rotation_euler = (0.0, 0.0, math.radians(180.0 - yaw))      # (the model looks at the viewer; yaw: to the right of straight ahead)
    bpy.context.view_layer.update()

    def bone(name):
        return rig.matrix_world @ rig.pose.bones[name].head

    hand, fore = bone("hand_r"), bone("lowerarm_r")
    grip = hand + (hand - fore).normalized() * 0.055                # (CharacterModel.GunPose)
    other = (bone("hand_l") + bone("middle_01_l")) * 0.5
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=gun)
    parts = [o for o in scene.objects if o not in before]
    body = next(o for o in parts if o.type == "MESH")
    ahead = other - grip
    ahead.z *= 0.5
    ahead.normalize()
    side = ahead.cross(Vector((0, 0, 1))).normalized()
    up = side.cross(ahead)
    body.matrix_world = Matrix.Translation(grip) @ Matrix((side, ahead, up)).transposed().to_4x4()
    for ob in parts:
        if ob.type != "MESH":
            ob.hide_render = True


def lights():
    s = bpy.data.lights.new("Sun", "SUN")
    s.color = (1.0, 0.72, 0.44)
    s.energy = 5.2 if view in ("result", "yard") else 6.4
    s.angle = math.radians(2.6)
    ob = bpy.data.objects.new("Sun", s)
    scene.collection.objects.link(ob)
    from mathutils import Vector
    d = Vector((-math.sin(SUN_AZ) * math.cos(SUN_EL), -math.cos(SUN_AZ) * math.cos(SUN_EL), -math.sin(SUN_EL)))
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = Vector((0, 0, -1)).rotation_difference(d)
    # the hall's cool shade: light from the open side behind the camera
    if view == "yard":
        return
    a = bpy.data.lights.new("Shade", "AREA")
    a.shape = "RECTANGLE"
    a.size, a.size_y = 14, 5
    a.color = (0.62, 0.80, 0.84)
    a.energy = {"key": 420, "duel": 460}.get(view, 620)
    ob = bpy.data.objects.new("Shade", a)
    ob.location = (0, -12, 3.2)
    ob.rotation_euler = (math.radians(82), 0, 0)
    scene.collection.objects.link(ob)


def camera():
    c = bpy.data.cameras.new("Camera")
    ob = bpy.data.objects.new("Camera", c)
    scene.collection.objects.link(ob)
    scene.camera = ob
    c.sensor_width = 36.0
    if view == "result":
        # HeroView's camera: (0, 1.0, 3.9) at (0, 0.92, 0), 36 degrees in a box from 20 to 99 % of the page's height
        aspect = 20.0 / 9.0
        box_h = 0.79
        half = math.tan(math.radians(18)) / box_h           # the page's half height at 1 m
        c.lens = 18.0 / (half * aspect)
        c.shift_y = (0.595 - 0.5) / aspect
        ob.location = (0.0, -3.9, 1.0)
        ob.rotation_euler = (math.radians(90) - math.atan2(0.08, 3.9), 0, 0)
        return aspect
    if view == "yard":
        # the lobby's main camera (0, 0.95, 3.18) and the card of LobbyStage.SKYLINE_W metres at its SKYLINE_XZ (14, -96), whose lower
        # 8 % lie under the floor: what the camera sees through that frame
        wide, high, away = 215.0, 215.0 * 384 / 2048, 99.18
        c.lens = 36.0 * away / wide
        c.shift_x = 14.0 / wide
        c.shift_y = (high * 0.42 - 0.95) / wide
        c.clip_end = 3000
        ob.location = (0.0, -3.18, 0.95)
        ob.rotation_euler = (math.radians(90), 0, 0)
        return 2048 / 384
    if view == "key":
        c.lens = 28.0
        ob.location = (-0.98, -8.4, 1.12)
        ob.rotation_euler = (math.radians(90.2), 0, math.radians(-3.0))
        return 16 / 9
    if view == "duel":
        c.lens = 30.0
        ob.location = (-5.9, -8.0, 1.2)
        ob.rotation_euler = (math.radians(90.0), 0, math.radians(-40.0))
        return 16 / 9
    raise SystemExit("no view " + view)


sky()
if view != "yard":
    hall()
    goods()
outside()
if view == "key":
    player(-1.62, -4.55, 42.0, 0.6)
if view == "duel":                      # across the camera's way, 3.8 m apart, both turned to it a little
    player(-4.02, -2.80, 142.0, 0.6, "default")
    player(-1.10, -5.24, 298.0, 1.1, "desert")
lights()
aspect = camera()
r = scene.render
r.engine = "CYCLES"
r.resolution_x, r.resolution_y = width, int(round(width / aspect))
r.resolution_percentage = 100
r.filepath = out if view == "yard" else out.rsplit(".", 1)[0] + ".raw.png"
r.image_settings.file_format = "PNG"
cy = scene.cycles
cy.samples = samples
cy.use_denoising = True
cy.denoiser = "OPENIMAGEDENOISE"
cy.max_bounces = 6
cy.diffuse_bounces = 3
cy.glossy_bounces = 3
cy.use_adaptive_sampling = True
cy.adaptive_threshold = 0.03
cy.sample_clamp_indirect = 4.0
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"
scene.view_settings.exposure = 0.45
bpy.ops.render.render(write_still=True)
raw = bpy.data.images.load(r.filepath)
if view == "yard":
    # the edges fade out: the upper sixth into the stage's sky, the sides over 3 %
    w, h = raw.size
    px = np.empty(w * h * 4, np.float32)
    raw.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)                    # (rows from the bottom up)
    up = np.clip((h - 1 - np.arange(h)) / (h / 6.0), 0.0, 1.0)
    side = np.clip(np.minimum(np.arange(w), w - 1 - np.arange(w)) / (w * 0.03), 0.0, 1.0)
    fade = np.minimum(up[:, None], side[None, :])
    px[..., 3] = fade * fade * (3.0 - 2.0 * fade)
    raw.pixels.foreach_set(px.ravel())
    raw.filepath_raw, raw.file_format = out, "PNG"
    raw.save()
else:
    r.image_settings.file_format = "JPEG"
    r.image_settings.quality = 88
    scene.view_settings.view_transform = "Standard"     # (the picture has its look already)
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    raw.save_render(out, scene=scene)
print("PLACE", view, r.resolution_x, r.resolution_y, "written", out)
