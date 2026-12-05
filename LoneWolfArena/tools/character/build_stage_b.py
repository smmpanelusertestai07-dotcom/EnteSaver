"""Stage B: turn the MPFB scene into game-ready meshes.
 - bake MakeHuman targets, delete helper geometry, strip MPFB extras
 - rename Root -> root
 - ROOKIE shorts: cut the wool pants above the knee (with a folded hem)
 - subdivide the very low-poly cargo pants, decimate heavy meshes (symmetric collapse)
 - limit weights to 4 / normalise
 - make the hair (char_config.HAIR: our sculpted locks, make_hair.py, or the MakeHuman proxy) and
   paint its short dark tone on the scalp (the locks: a fade down the sides and the nape)
 - split body into 8 skinned parts by dominant bone weights, with custom normals copied
   from the unsplit body so the seams are invisible
 - simple Principled BSDF materials with processed, downscaled textures
 - per-bundle coverage analysis -> which body parts can be hidden
Saves WORK/stage_b.blend and WORK/coverage.json"""
import os
import sys
import json
import math
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import bmesh
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from PIL import Image, ImageDraw

import char_config as CFG
import textures as TX

t0 = time.time()
bpy.ops.wm.open_mainfile(filepath=os.path.join(CFG.WORK, "stage_a.blend"))
arm = bpy.data.objects["Armature"]
body = bpy.data.objects["Human"]

# ----------------------------------------------------------------------------- helpers


def override(ob):
    return bpy.context.temp_override(object=ob, active_object=ob, selected_objects=[ob],
                                     selected_editable_objects=[ob])


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def apply_shape_keys(ob):
    if ob.data.shape_keys:
        bpy.context.view_layer.objects.active = ob
        with override(ob):
            bpy.ops.object.shape_key_remove(all=True, apply_mix=True)


def strip_modifiers(ob):
    for m in list(ob.modifiers):
        ob.modifiers.remove(m)


def apply_modifier(ob, mod):
    bpy.context.view_layer.objects.active = ob
    with override(ob):
        bpy.ops.object.modifier_apply(modifier=mod.name)


BONES = set(b.name for b in arm.data.bones)
if "Root" in arm.data.bones:
    arm.data.bones["Root"].name = "root"
    BONES = set(b.name for b in arm.data.bones)


def clean_vgroups(ob, keep_delete=False):
    for g in list(ob.vertex_groups):
        if g.name == "Root":
            g.name = "root"
        if keep_delete and g.name.startswith("Delete."):
            continue
        if g.name not in BONES:
            ob.vertex_groups.remove(g)


def decimate(ob, target_tris, symmetric=True, vgroup=None, factor=1.0):
    n = tri_count(ob)
    if n <= target_tris:
        return n
    m = ob.modifiers.new("Decimate", 'DECIMATE')
    m.decimate_type = 'COLLAPSE'
    m.ratio = target_tris / n
    m.use_symmetry = symmetric
    m.symmetry_axis = 'X'
    m.use_collapse_triangulate = False
    if vgroup:
        m.vertex_group = vgroup
        m.vertex_group_factor = factor
    apply_modifier(ob, m)
    return tri_count(ob)


def limit_normalize(ob, limit=4):
    me = ob.data
    nv = len(me.vertices)
    gidx = {g.index: g.name for g in ob.vertex_groups}
    bone_gi = set(g.index for g in ob.vertex_groups if g.name in BONES)
    for v in me.vertices:
        ws = [(g.group, g.weight) for g in v.groups if g.weight > 1e-4 and g.group in bone_gi]
        ws.sort(key=lambda x: -x[1])
        keep = ws[:limit]
        tot = sum(w for _, w in keep)
        drop = [gi for gi, _ in ws[limit:]] + [g.group for g in v.groups if g.weight <= 1e-4 and g.group in bone_gi]
        for gi in drop:
            ob.vertex_groups[gi].remove([v.index])
        if tot > 0:
            for gi, w in keep:
                ob.vertex_groups[gi].add([v.index], w / tot, 'REPLACE')
        else:
            # unweighted vertex: bind to nearest sensible bone later (head for face parts)
            pass


def world_co(ob):
    me = ob.data
    co = np.empty(len(me.vertices) * 3, dtype=np.float64)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    M = np.array(ob.matrix_world)
    return co @ M[:3, :3].T + M[:3, 3]


# ----------------------------------------------------------------------------- body cleanup
apply_shape_keys(body)
strip_modifiers(body)
me = body.data
vg_body = body.vertex_groups["body"].index
keep = np.zeros(len(me.vertices), dtype=bool)
for v in me.vertices:
    for g in v.groups:
        if g.group == vg_body and g.weight > 0.5:
            keep[v.index] = True
bm = bmesh.new()
bm.from_mesh(me)
bm.verts.ensure_lookup_table()
bmesh.ops.delete(bm, geom=[bm.verts[i] for i in np.where(~keep)[0]], context='VERTS')
bm.to_mesh(me)
bm.free()
clean_vgroups(body, keep_delete=True)
print("body verts", len(me.vertices), "tris", tri_count(body))

# ----------------------------------------------------------------------------- other meshes
others = [o for o in bpy.data.objects if o.type == 'MESH' and o != body]
for ob in others:
    apply_shape_keys(ob)
    strip_modifiers(ob)
    clean_vgroups(ob)
    ob.parent = None
    ob.matrix_world = ob.matrix_world.copy()


# ----------------------------------------------------------------------------- onto the gameplay skeleton
def remap_to_rig(obs, src, dst):
    """Stage A fitted the visible body, and everything MPFB put on it, to that body's own rig `src`;
    the game's skeleton is `dst` (char_config.RIG_MACRO). Moves every vertex the way its bones move
    from src's rest pose to dst's (linear blend skinning with the vertex's own weights, each bone's
    transform dst_bone @ src_bone^-1): each part follows its joints, so the body keeps its shape and
    its joints land exactly on the gameplay skeleton's."""
    def key(n):
        return "root" if n == "Root" else n
    T = {}
    for b in src.data.bones:
        d = dst.data.bones.get(b.name) or dst.data.bones.get(key(b.name))
        Ms = src.matrix_world @ b.matrix_local
        Md = dst.matrix_world @ d.matrix_local
        T[key(b.name)] = np.array(Md @ Ms.inverted())
    worst = 0.0
    for ob in obs:
        me_ = ob.data
        n = len(me_.vertices)
        M = np.array(ob.matrix_world)
        co = world_co(ob)
        gname = {g.index: key(g.name) for g in ob.vertex_groups}
        acc = np.zeros((n, 3))
        wsum = np.zeros(n)
        for v in me_.vertices:
            for g in v.groups:
                nm = gname.get(g.group)
                if nm in T and g.weight > 1e-5:
                    Tb = T[nm]
                    acc[v.index] += g.weight * (Tb[:3, :3] @ co[v.index] + Tb[:3, 3])
                    wsum[v.index] += g.weight
        ok = wsum > 1e-6
        new = co.copy()
        new[ok] = acc[ok] / wsum[ok, None]
        worst = max(worst, float(np.linalg.norm(new - co, axis=1).max()))
        loc = (new - M[:3, 3]) @ np.linalg.inv(M[:3, :3]).T
        me_.vertices.foreach_set("co", loc.astype(np.float32).ravel())
        me_.update()
        if (~ok).any():
            print("remap_to_rig %s: %d vertices without weights left in place" % (ob.name, int((~ok).sum())))
    print("remap_to_rig: %d meshes onto %s, largest move %.4f m" % (len(obs), dst.name, worst))


body_arm = bpy.data.objects.get("Armature_Body")
if body_arm is not None:
    mw = body.matrix_world.copy()
    body.parent = None
    body.matrix_world = mw
    remap_to_rig([body] + others, body_arm, arm)
    bpy.data.objects.remove(body_arm, do_unlink=True)

# --- consistent outward winding for garments (some source meshes contain flipped faces that a
#     single-sided game material would cull, showing as holes)
for ob in [o for o in others if o.name.startswith("Outfit_")]:
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()

# knee height from the rig
knee_z = (arm.matrix_world @ arm.data.bones["calf_l"].head_local).z
ankle_z = (arm.matrix_world @ arm.data.bones["foot_l"].head_local).z
print("knee z %.3f ankle z %.3f" % (knee_z, ankle_z))

# --- ROOKIE shorts: cut the wool pants above the knee + inward folded hem
sh = bpy.data.objects["Outfit_default_Shorts"]
cut_z = knee_z + 0.075
bm = bmesh.new()
bm.from_mesh(sh.data)
bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, cut_z),
                       plane_no=(0, 0, 1), clear_inner=True)
bm.normal_update()
boundary = [e for e in bm.edges if e.is_boundary and all(abs(v.co.z - cut_z) < 0.01 for v in e.verts)]
res = bmesh.ops.extrude_edge_only(bm, edges=boundary)
new_verts = [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]
for v in new_verts:
    # move inward (towards the leg centre) and up: an inner hem visible from below
    cx = 0.10 if v.co.x > 0 else -0.10
    d = Vector((cx - v.co.x, 0.0 - v.co.y, 0.0))
    d.z = 0
    if d.length > 1e-6:
        d.normalize()
    v.co += d * 0.006 + Vector((0, 0, 0.025))
bm.to_mesh(sh.data)
bm.free()
print("shorts cut at %.3f, tris %d" % (cut_z, tri_count(sh)))

# --- subdivide the very low-poly cargo pants (MPFB would subdivide them at render time)
for name in ["Outfit_desert_Pants", "Outfit_shadow_Pants", "Outfit_wolf_Joggers"]:
    ob = bpy.data.objects[name]
    m = ob.modifiers.new("Subsurf", 'SUBSURF')
    m.levels = 1
    m.render_levels = 1
    m.quality = 3
    apply_modifier(ob, m)
    # compensate subdivision shrink: push 4 mm along normals
    me2 = ob.data
    for v in me2.vertices:
        v.co += v.normal * 0.004
    print(name, "subdivided ->", tri_count(ob))

# --- NIGHT ALPHA (wolf, 1.14: the owner's concept piece by piece): the knit top made into a cropped
#     zip jacket worn open with its sleeves pushed up, a tucked tee under it, the monk's hood lying
#     off the head made shorter and laid on the back like a hoodie's, the sneakers' sock widened into
#     high-top shafts, the cargo pants tapered into joggers whose cuffs end over the shafts (the
#     textures: tools/character/make_wolf_bundle.py)
def linked_parts(bm_):
    """Lists of faces, one per connected piece of a bmesh."""
    bm_.faces.ensure_lookup_table()
    seen, out = set(), []
    for f in bm_.faces:
        if f.index in seen:
            continue
        seen.add(f.index)
        stack, part = [f], []
        while stack:
            g = stack.pop()
            part.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen:
                        seen.add(h.index)
                        stack.append(h)
        out.append(part)
    return out


def smooth01(t):
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3 - 2 * t)


def cut_by(ob, fn, what):
    """Cuts a mesh along the zero set of fn (rest positions (n, 3) -> values (n,)): every edge that
    crosses it is split where fn is 0 (UVs and weights interpolated), the faces are split there and
    the side where fn < 0 is removed. Returns the indices of the cut's vertices (its new open edge)."""
    # (BMesh elements are looked up by index and tag here: their Python wrappers do not hash
    # stably across an operator in Blender 5)
    bm_ = bmesh.new()
    bm_.from_mesh(ob.data)
    bm_.verts.ensure_lookup_table()
    bm_.verts.index_update()
    f = np.asarray(fn(np.array([v.co[:] for v in bm_.verts])), float)
    f = np.where(np.abs(f) < 1e-6, 1e-6, f)            # no vertex right on the cut (no slivers)
    for v in bm_.verts:
        v.tag = False
    pct = {}
    for e in bm_.edges:
        fa, fb = f[e.verts[0].index], f[e.verts[1].index]
        if fa * fb < 0:
            pct[e] = fa / (fa - fb)                     # from e.verts[0]
    new = []
    if pct:
        res = bmesh.ops.bisect_edges(bm_, edges=list(pct), cuts=1, edge_percents=pct)
        new = [g for g in res["geom_split"] if isinstance(g, bmesh.types.BMVert)]
        err = float(np.abs(np.asarray(fn(np.array([v.co[:] for v in new])), float)).max())
        assert err < 1e-3, "cut_by %s: split off the cut by %.4f" % (what, err)
        for v in new:
            v.tag = True                                # on the cut (new vertices: index >= len(f))
        bmesh.ops.connect_verts(bm_, verts=new, check_degenerate=False)
    kill = [fc for fc in bm_.faces if all(v.tag or f[v.index] < 0 for v in fc.verts)]
    bmesh.ops.delete(bm_, geom=kill, context='FACES')
    bmesh.ops.delete(bm_, geom=[v for v in bm_.verts if not v.link_faces], context='VERTS')
    bm_.verts.index_update()
    edge = sorted(v.index for v in bm_.verts if v.tag)
    for v in bm_.verts:
        v.tag = False
    bm_.to_mesh(ob.data)
    bm_.free()
    ob.data.update()
    print("cut %s: %d faces removed, %d on the new edge, tris now %d" % (what, len(kill), len(edge), tri_count(ob)))
    return edge


# NIGHT ALPHA's jacket: the knit top (the SHADOW OPS sweater's pattern) made into the concept's cropped
# zip jacket worn open. Its sleeves are cut WJ_SLEEVE of the way from the elbow to the wrist (pushed up
# there: the forearms show) and bunched fuller over the last WJ_BUNCH[0] m; its body is cut at the belt
# line (WJ_HEM_Z: the rib hem goes); its front is cut open from the neckline down, the gap's half-width
# growing from the collar to the hem (WJ_OPEN: (height, half-width), m), the tee showing in it. The cut
# edges get their facings and folds after every layer pass (wolf_jacket_edges).
WJ_SLEEVE = 0.45
WJ_BUNCH = (0.09, 0.22)
WJ_HEM_Z = 1.045
WJ_OPEN = [(0.98, 0.104), (1.10, 0.098), (1.22, 0.088), (1.32, 0.077), (1.42, 0.060), (1.50, 0.046), (1.60, 0.040)]
wj = bpy.data.objects["Outfit_wolf_Jacket"]
arm_w = arm.matrix_world
WJ_FOREARM = {}
for side, sfx in ((1, "l"), (-1, "r")):
    el = np.array(arm_w @ arm.data.bones["lowerarm_" + sfx].head_local)
    wr = np.array(arm_w @ arm.data.bones["hand_" + sfx].head_local)
    WJ_FOREARM[side] = (el, wr, el + (wr - el) * WJ_SLEEVE)


def _sleeve_f(co):
    out = np.ones(len(co))
    for side, (el, wr, c) in WJ_FOREARM.items():
        up = (el - wr) / np.linalg.norm(el - wr)
        on = side * co[:, 0] > 0.3
        out[on] = (co[on] - c) @ up
    return out


cut_by(wj, _sleeve_f, "wolf jacket's sleeves at mid-forearm")
for v in wj.data.vertices:
    p = np.array(v.co[:])
    side = 1 if p[0] > 0 else -1
    el, wr, c = WJ_FOREARM[side]
    if side * p[0] <= 0.3:
        continue
    up = (el - wr) / np.linalg.norm(el - wr)
    d = float((p - c) @ up)                             # how far above the sleeve's end
    if d < 0 or d > WJ_BUNCH[0]:
        continue
    radial = (p - el) - ((p - el) @ up) * up
    v.co = p + radial * WJ_BUNCH[1] * float(smooth01(1.0 - d / WJ_BUNCH[0]))
cut_by(wj, lambda co: np.where(np.abs(co[:, 0]) < 0.3, co[:, 2] - WJ_HEM_Z, 1.0), "wolf jacket at the belt line")


def _open_f(co):
    w = np.interp(co[:, 2], [z for z, _ in WJ_OPEN], [h for _, h in WJ_OPEN])
    return np.where(co[:, 1] < -0.02, np.abs(co[:, 0]) - w, 1.0)


WJ_OPEN_EDGE = cut_by(wj, _open_f, "wolf jacket open down the front")

# the tucked tee: it ended at the waist (higher at the back), above the joggers' low front; its lower
# part is drawn down to TEE_HEM_Z all round and laid on the body: it ends under the gear's belt, as the
# joggers' cut waistband does (the belt covers both edges, so the two never need to lie one over the
# other: no layer pass between them)
wt = bpy.data.objects["Outfit_wolf_Tee"]
TEE_HEM_Z = 0.986
TEE_TOP = 1.15
bvh_body0 = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
tco = np.array([v.co[:] for v in wt.data.vertices])
t_cy = float(tco[:, 1].mean())
t_bins = 36
t_ang = np.floor((np.arctan2(tco[:, 0], -(tco[:, 1] - t_cy)) + np.pi) / (2 * np.pi) * t_bins).astype(int) % t_bins
hem_z = np.full(t_bins, np.inf)
np.minimum.at(hem_z, t_ang[tco[:, 2] < TEE_TOP], tco[tco[:, 2] < TEE_TOP, 2])
hem_z = np.where(np.isfinite(hem_z), hem_z, np.nanmin(np.where(np.isfinite(hem_z), hem_z, np.nan)))
hem_z = np.minimum.reduce([np.roll(hem_z, k) for k in (-1, 0, 1)])     # (no step between two bins)
for v in wt.data.vertices:
    if v.co.z >= TEE_TOP:
        continue
    loc, nrm_, idx_, dist = bvh_body0.find_nearest(v.co)
    off = min(max(dist, 0.006), 0.012) if loc is not None else 0.008
    h = hem_z[t_ang[v.index]]
    v.co.z = TEE_TOP - (TEE_TOP - v.co.z) * (TEE_TOP - TEE_HEM_Z) / max(TEE_TOP - h, 1e-3)
    loc, nrm_, idx_, dist = bvh_body0.find_nearest(v.co)
    if loc is not None:
        d = v.co - loc
        v.co = loc + (d.normalized() if d.length > 1e-4 and d.normalized().dot(nrm_) > 0 else nrm_) * off
print("wolf tee: its lower part drawn down from %.3f..%.3f to %.3f" % (hem_z.min(), hem_z.max(), TEE_HEM_Z))
# its sleeves never show under the jacket's, and their hems pushed the jacket's sleeves out into folds
# at the elbows: they go before any layer pass (the rest of what the jacket hides goes after them)
bm = bmesh.new()
bm.from_mesh(wt.data)
kill = [f for f in bm.faces if all(abs(v.co.x) > 0.19 for v in f.verts)]
bmesh.ops.delete(bm, geom=kill, context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
bm.to_mesh(wt.data)
bm.free()
print("wolf tee: sleeves removed (%d faces)" % len(kill))

# the joggers end under the gear's belt (BELT_Z): their waistband (a low front, flaps of the cargo
# pants' pockets) is cut away flat at JOG_TOP_Z, under the belt
BELT_Z = (0.978, 1.016)
JOG_TOP_Z = 1.0
jog = bpy.data.objects["Outfit_wolf_Joggers"]
bm = bmesh.new()
bm.from_mesh(jog.data)
bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, JOG_TOP_Z),
                       plane_no=(0, 0, 1), clear_outer=True)
bm.to_mesh(jog.data)
bm.free()
# their waist stood off the slim body's lower back (3 cm): drawn in to JOG_WAIST_GAP off the skin above
# the hips (fully above JOG_WAIST_Z[1]), so the belt sits snug on them
JOG_WAIST_Z = (0.90, 0.95)
JOG_WAIST_GAP = 0.009
n_in = 0
for v in jog.data.vertices:
    w = float(smooth01((v.co.z - JOG_WAIST_Z[0]) / (JOG_WAIST_Z[1] - JOG_WAIST_Z[0])))
    if w <= 0:
        continue
    loc, nrm_, idx_, dist = bvh_body0.find_nearest(v.co, 0.1)
    if loc is None or dist <= JOG_WAIST_GAP:
        continue
    d = (v.co - loc).normalized()
    if d.dot(nrm_) < 0:
        continue
    v.co = loc + d * (dist - (dist - JOG_WAIST_GAP) * w)
    n_in += 1
print("wolf joggers: cut flat at %.3f under the belt, %d waist verts drawn in, tris %d" % (JOG_TOP_Z, n_in, tri_count(jog)))


# the high-tops: the sneakers' second loose piece, the sock, becomes a padded shaft. Round the
# ankle (each foot's sock axis) it sits flush with the outside of the shoe's collar where it comes
# out of the shoe (the upper runs on into the shaft: no lip), grows 1 cm fuller above it and rolls
# out at its top; just under the collar it stays inside the upper's wall, deeper down it is left
# as it was.
boots = bpy.data.objects["Outfit_wolf_Shoes"]
bm = bmesh.new()
bm.from_mesh(boots.data)
sock_ids, shoe_ids = set(), set()
for part in linked_parts(bm):
    ids = {v.index for f in part for v in f.verts}
    (sock_ids if max(v.co.z for f in part for v in f.verts) > 0.2 else shoe_ids).update(ids)
bm.free()
bco = np.array([v.co[:] for v in boots.data.vertices])
for side in (1, -1):
    sock = np.array(sorted(i for i in sock_ids if np.sign(bco[i, 0]) == side))
    shoe = np.array(sorted(i for i in shoe_ids if np.sign(bco[i, 0]) == side))
    # the sock's axis leans with the shin: its centre at the collar and at its top
    c_lo = bco[sock[(bco[sock, 2] > 0.09) & (bco[sock, 2] < 0.13)], :2].mean(0)
    c_hi = bco[sock[bco[sock, 2] > 0.2], :2].mean(0)

    def axis(z):
        return c_lo + (c_hi - c_lo) * ((np.asarray(z, float) - 0.11) / 0.11)[..., None]

    def polar(p):
        """Offset from the axis at the point's height, its angle and radius (p: (3,) or (n, 3))."""
        d_ = p[..., :2] - axis(p[..., 2])
        return d_, np.arctan2(d_[..., 1], d_[..., 0]), np.linalg.norm(d_, axis=-1)
    _, th_up, r_up = polar(bco[shoe])
    z_up = bco[shoe, 2]
    moved = 0
    for i in sock.tolist():
        v = boots.data.vertices[i]
        d, th, r = polar(np.array(v.co[:]))
        if r < 1e-6:
            continue
        dth = np.abs((th_up - th + np.pi) % (2 * np.pi) - np.pi)
        # the collar right round the sock at this angle (not the throat under the tongue, not the toe)
        wedge = (dth < 0.35) & (r_up < r + 0.025)
        if not wedge.any():
            continue
        h = z_up[wedge].max()                             # the collar's height at this angle
        rr = r_up[wedge & (z_up > h - 0.006)].max()       # the collar's outside radius there
        z = v.co.z
        if z >= h:
            s = smooth01((z - h) / 0.035)
            target = (rr + 0.0012) * (1 - s) + (r + 0.010) * s + 0.003 * smooth01((z - 0.205) / 0.025)
        elif z > h - 0.025:
            below = wedge & (np.abs(z_up - z) < 0.01)
            if not below.any():
                continue
            target = r_up[below].max() - 0.0015           # hidden just inside the upper's wall
        else:
            continue
        target = min(max(target, r), r + 0.016)           # only outwards, never more than 1.6 cm
        v.co.x, v.co.y = (np.array(v.co[:2]) - d) + d / r * target
        moved += 1
    print("wolf shoes: side %+d, %d sock verts reshaped into the shaft" % (side, moved))
# chunkier high-tops, as the concept's: each shoe grown across and along the foot round its own
# centre, fully from the sole up to WOLF_CHUNKY's first height, easing out by its second (the
# collar, where the shaft comes out of the shoe); the soles stay on the ground, the shafts and so
# the joggers' cuffs over them as they are
WOLF_CHUNKY = (1.09, 0.075, 0.115)
bco = np.array([v.co[:] for v in boots.data.vertices])
for side in (1, -1):
    mine = np.array(sorted(i for i in shoe_ids if np.sign(bco[i, 0]) == side))
    c_foot = bco[mine, :2].mean(0)
    k_max, z_full, z_none = WOLF_CHUNKY
    grown = 0
    for v in boots.data.vertices:
        if np.sign(v.co.x) != side or v.co.z >= z_none:
            continue
        k = 1.0 + (k_max - 1.0) * smooth01((z_none - v.co.z) / (z_none - z_full))
        v.co.x, v.co.y = c_foot + (np.array(v.co[:2]) - c_foot) * k
        grown += 1
    print("wolf shoes: side %+d, %d verts grown up to %.2fx" % (side, grown, k_max))
jog = bpy.data.objects["Outfit_wolf_Joggers"]
CUFF_Z = 0.185                     # the joggers end 3.5 cm under the shafts' top: the cuff overlaps it
bco = np.array([v.co[:] for v in boots.data.vertices])
# relaxed joggers: the thighs and knees eased out round each leg's own axis (up to 1.6 cm at the
# front, back and outside, little on the inside where the legs meet), nothing at the waistband
# under the jacket; below the knee the taper takes over
jco = np.array([v.co[:] for v in jog.data.vertices])
for side in (1, -1):
    on = np.sign(jco[:, 0]) == side
    for v in jog.data.vertices:
        if np.sign(v.co.x) != side:
            continue
        z = v.co.z
        w = smooth01((0.80 - z) / 0.12) * smooth01((z - (knee_z - 0.1)) / 0.12)
        if w <= 0:
            continue
        sl = jco[on & (np.abs(jco[:, 2] - z) < 0.02)]
        d = np.array(v.co[:2]) - sl[:, :2].mean(0)
        r = np.linalg.norm(d)
        if r < 1e-6:
            continue
        outer = d[0] / r * side                           # +1 outside, -1 inside
        amt = 0.016 * w * (0.55 + 0.45 * outer)
        v.co.x, v.co.y = np.array(v.co[:2]) + d / r * amt
print("wolf joggers: eased out at the thighs and knees")
jco = np.array([v.co[:] for v in jog.data.vertices])
for side in (1, -1):
    ring = bco[(np.sign(bco[:, 0]) == side) & (np.abs(bco[:, 2] - CUFF_Z) < 0.02)]
    c_cuff = ring[:, :2].mean(0)
    r_boot = np.linalg.norm(ring[:, :2] - c_cuff, axis=1).mean()
    knee = jco[(np.sign(jco[:, 0]) == side) & (np.abs(jco[:, 2] - knee_z) < 0.03)]
    c_knee = knee[:, :2].mean(0)
    low = jco[(np.sign(jco[:, 0]) == side) & (np.abs(jco[:, 2] - CUFF_Z) < 0.03)]
    c_low = low[:, :2].mean(0)
    r_low = np.linalg.norm(low[:, :2] - c_low, axis=1).mean()
    k_min = (r_boot + 0.008) / r_low
    for v in jog.data.vertices:
        if np.sign(v.co.x) != side or v.co.z >= knee_z - 0.04:
            continue
        t = np.clip((knee_z - 0.04 - v.co.z) / (knee_z - 0.04 - CUFF_Z), 0, 1)
        t = t * t * (3 - 2 * t)
        # the leg's centre at this height, from the knee to the boot's collar
        c = c_knee + (c_cuff - c_knee) * np.clip((knee_z - v.co.z) / (knee_z - CUFF_Z), 0, 1)
        k = 1.0 + (k_min - 1.0) * t
        rel = np.array(v.co[:2]) - c
        v.co.x, v.co.y = c + rel * k
    print("wolf joggers: side %+d tapered to %.3f (boot collar r %.3f)" % (side, k_min, r_boot))


def cut_legs(ob, z_cut):
    """Cuts a garment's legs off below z_cut; returns the bmesh (the caller saves and frees it)
    and the cut's open edges."""
    bm_ = bmesh.new()
    bm_.from_mesh(ob.data)
    bmesh.ops.bisect_plane(bm_, geom=bm_.verts[:] + bm_.edges[:] + bm_.faces[:], plane_co=(0, 0, z_cut),
                           plane_no=(0, 0, 1), clear_inner=True)
    bm_.normal_update()
    return bm_, [e for e in bm_.edges if e.is_boundary and all(abs(v.co.z - z_cut) < 0.002 for v in e.verts)]


# a first cut 3 cm under the cuff: the legs never reach the shoes, so the layer passes below leave
# the cuff alone; the cuff itself is cut and folded after them (wolf_cuffs)
bm, _ = cut_legs(jog, CUFF_Z - 0.03)
bm.to_mesh(jog.data)
bm.free()


# the cuffs gathered on the high-tops (1.14, the owner's concept): the joggers' last WJ_GATHER[2] m
# over CUFF_Z drawn in round each shaft, the ribbed cuff (the lowest WJ_GATHER[1] m) WJ_GATHER[0] off
# the shaft's outside at every angle (under its top it follows the shaft, over it the shaft's top), the
# cloth easing back out to the taper's width above it; over the rib it bunches in fold rings: rings of
# vertices cut at WJ_FOLDS' heights over CUFF_Z, each standing out by its amount (a negative one: a
# valley between two folds). The cuff's lower part moves with the shaft it is gathered on (its skin
# weights are the shoe's: wolf_cuff_weights), so it keeps its gap in every pose.
WJ_GATHER = (0.003, 0.03, 0.075)
WJ_FOLDS = ((0.044, 0.005), (0.054, -0.002), (0.064, 0.0035))


def wolf_cuffs():
    """The joggers' cuffs, made after every layer pass (they push vertices along their normals,
    which drove the fold out through the cuff): cut at CUFF_Z, gathered on the shafts with their
    fold rings, and folded inside, each fold vertex moved 2 mm towards its own leg's centre (inside
    the gap to the shaft) and 2 cm up, so it has a thickness seen from below and can never come out
    through the cloth."""
    bm_, edge = cut_legs(jog, CUFF_Z)
    ring = {v for e in edge for v in e.verts}
    centre = {s: np.mean([v.co[:2] for v in ring if np.sign(v.co.x) == s], axis=0) for s in (1, -1)}
    for h, _ in WJ_FOLDS:
        bmesh.ops.bisect_plane(bm_, geom=bm_.verts[:] + bm_.edges[:] + bm_.faces[:], plane_co=(0, 0, CUFF_Z + h),
                               plane_no=(0, 0, 1))
    gap, rib, top = WJ_GATHER
    bvh_s = BVHTree.FromObject(boots, bpy.context.evaluated_depsgraph_get())
    sco = np.array([v.co[:] for v in boots.data.vertices])
    above = np.array([v.co[:] for v in bm_.verts if CUFF_Z + top + 0.01 < v.co.z < CUFF_Z + top + 0.06])
    gathered = 0
    pulled = []
    for s in (1, -1):
        s_top = float(sco[np.sign(sco[:, 0]) == s, 2].max()) - 0.005     # just under the shaft's rolled top
        c_hi = above[np.sign(above[:, 0]) == s, :2].mean(0)
        for v in bm_.verts:
            h = v.co.z - CUFF_Z
            if np.sign(v.co.x) != s or h < -0.001 or h > top:
                continue
            c = centre[s] + (c_hi - centre[s]) * min(max(h, 0.0) / (top + 0.035), 1.0)
            d = np.array(v.co[:2]) - c
            r = float(np.linalg.norm(d))
            if r < 1e-6:
                continue
            d /= r
            z_ray = min(v.co.z, s_top)
            hit = bvh_s.ray_cast(Vector((c[0] + d[0] * 0.15, c[1] + d[1] * 0.15, z_ray)),
                                 Vector((-d[0], -d[1], 0.0)), 0.15)
            if hit[0] is None:
                continue
            base = float(np.hypot(hit[0].x - c[0], hit[0].y - c[1])) + gap
            w = float(smooth01((h - rib) / (top - rib)))
            target = base * (1.0 - w) + r * w
            for hf, amt in WJ_FOLDS:
                if abs(h - hf) < 0.002:
                    target += amt
            target = max(target, base)
            pulled.append(r - target)
            v.co.x, v.co.y = c + d * target
            gathered += 1
    res = bmesh.ops.extrude_edge_only(bm_, edges=edge)
    for v in [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]:
        d = Vector((*(centre[1 if v.co.x > 0 else -1] - np.array(v.co[:2])), 0.0))
        if d.length > 1e-6:
            d.normalize()
        v.co += d * 0.002 + Vector((0, 0, 0.02))
    bm_.normal_update()
    bm_.to_mesh(jog.data)
    bm_.free()
    print("wolf joggers: cut at %.3f, %d verts gathered on the shafts (drawn in up to %.1f mm), %d fold rings, "
          "folded, tris %d" % (CUFF_Z, gathered, max(pulled) * 1000, sum(a > 0 for _, a in WJ_FOLDS), tri_count(jog)))

hood = bpy.data.objects["Outfit_wolf_Hood"]
jbvh = BVHTree.FromObject(wj, bpy.context.evaluated_depsgraph_get())
HOOD_TOP = 1.47                    # below this the monk's long point is drawn up (half as long)
for v in hood.data.vertices:
    if v.co.z < HOOD_TOP:
        v.co.z = HOOD_TOP - (HOOD_TOP - v.co.z) * 0.5
    loc, nrm_, idx_, dist = jbvh.find_nearest(v.co, 0.3)
    if loc is not None and dist > 0.02 and v.co.y > 0.0:
        # lie on the back: half of what stands off the jacket by more than 2 cm
        v.co = loc + (v.co - loc).normalized() * (0.02 + (dist - 0.02) * 0.5)
# its UVs fill the texture (the monk's hood used a corner of the robe's atlas)
uvl = hood.data.uv_layers.active.data
uv_ = np.array([d.uv[:] for d in uvl])
lo_, hi_ = uv_.min(0), uv_.max(0)
for d in uvl:
    d.uv = tuple(0.02 + 0.96 * (np.array(d.uv[:]) - lo_) / (hi_ - lo_))
print("wolf hood: shortened, laid on the back, its UVs spread over the texture")

# --- helmet: remove the dense camouflage-net shell (largest loose part), keep shell/band/strap/buckles
hel = bpy.data.objects["Outfit_shadow_Helmet"]
bm = bmesh.new()
bm.from_mesh(hel.data)
bm.verts.ensure_lookup_table()
seen = set()
comps = []
for v in bm.verts:
    if v.index in seen:
        continue
    stack, comp = [v], []
    seen.add(v.index)
    while stack:
        x = stack.pop()
        comp.append(x)
        for e in x.link_edges:
            o = e.other_vert(x)
            if o.index not in seen:
                seen.add(o.index)
                stack.append(o)
    comps.append(comp)
comps.sort(key=len, reverse=True)
if len(comps[0]) > 20000:
    bmesh.ops.delete(bm, geom=comps[0], context='VERTS')
bm.to_mesh(hel.data)
bm.free()
print("helmet after net removal tris", tri_count(hel))

# --- eyes: delete the cornea shell (faces whose UVs sample the transparent part of the iris texture)
eyes_ob = bpy.data.objects["Eyes"]
eye_rgba = TX.load_rgba(CFG.EYE_TEXTURE)
eh, ew = eye_rgba.shape[:2]
emesh = eyes_ob.data
euv = emesh.uv_layers.active.data
kill = []
for p in emesh.polygons:
    u = sum(euv[li].uv[0] for li in p.loop_indices) / p.loop_total
    v = sum(euv[li].uv[1] for li in p.loop_indices) / p.loop_total
    px = min(ew - 1, max(0, int(u * ew)))
    py = min(eh - 1, max(0, int((1 - v) * eh)))
    if eye_rgba[py, px, 3] < 0.5:
        kill.append(p.index)
bm = bmesh.new()
bm.from_mesh(emesh)
bm.faces.ensure_lookup_table()
bmesh.ops.delete(bm, geom=[bm.faces[i] for i in kill], context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
bm.to_mesh(emesh)
bm.free()
print("eyes: removed %d cornea faces, tris now %d" % (len(kill), tri_count(eyes_ob)))

# --- face mask: pull it 55%% of the way towards a 7 mm offset from the face so it reads as fitted
mask_ob = bpy.data.objects.get("Outfit_neon_Mask")
if mask_ob is not None:
    face_bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    mw = mask_ob.matrix_world
    for v in mask_ob.data.vertices:
        w = mw @ v.co
        loc, nrm_, idx_, dist = face_bvh.find_nearest(w)
        if loc is None or dist > 0.08:
            continue
        target = loc + (w - loc).normalized() * 0.007
        v.co = mw.inverted() @ (w.lerp(target, 0.55))

# --- NIGHT ALPHA's own mask (1.14, the owner's concept: fitted black cloth from the nose bridge to
#     under the chin): a new front panel laid over the face, with the NEON STRIKER mask's ear loops.
#     The panel is a grid of rays toward WM_ORIGIN (inside the head, behind the mouth; the head
#     bone's rest position + WM_ORIGIN): columns at azimuths -WM_SIDE..WM_SIDE (deg, 0 = the front,
#     + toward his left), rows from the lower edge's elevation to the top edge's (WM_TOP, WM_BOTTOM:
#     (|azimuth|, elevation) points, deg). Each ray's outermost hit on the skin, WM_OFFSET off it;
#     then drawn taut (a radius never under its neighbours' mean, WM_TAUT passes) so the cloth spans
#     the hollows beside the nose and under the lips instead of following them. Its top edge peaks over
#     the nose bridge and dips under the eyes, its sides end where the ear loops start, its lower edge
#     cups the chin; the middle column stands WM_SEAM proud from the bridge down (the centre seam).
#     The loops are the NEON STRIKER mask's faces beyond WM_SIDE (their UVs squeezed into a strip
#     under the panel's: tools/character/make_wolf_bundle.py paints the panel by 3D position).
WM_ORIGIN = (0.0, -0.023, -0.030)
WM_SIDE = 57.0
WM_GRID = (13, 12)                     # columns (odd: one on the middle), rows
WM_TOP = [(0, 37.5), (8, 35.5), (16, 31.5), (24, 28.0), (36, 26.5), (48, 28.0), (57, 30.5)]
WM_BOTTOM = [(0, -52.0), (15, -50.0), (30, -46.0), (45, -42.0), (57, -39.0)]
WM_OFFSET = 0.0075
WM_TAUT = 10
WM_SEAM = 0.0015
WM_LOOPS_UV = (0.02, 0.01, 0.98, 0.17)


def make_wolf_mask(src):
    ob = src.copy()
    ob.data = src.data.copy()
    ob.name = ob.data.name = "Outfit_wolf_Mask"
    bpy.context.scene.collection.objects.link(ob)
    mw = ob.matrix_world.copy()
    mwi = mw.inverted()
    hd = arm.matrix_world @ arm.data.bones["head"].head_local
    O = np.array(hd[:]) + np.array(WM_ORIGIN)
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())

    def azimuth(p):
        return math.degrees(math.atan2(p[0] - O[0], -(p[1] - O[1])))
    # the loops: the source's faces beyond the panel's sides
    bm_ = bmesh.new()
    bm_.from_mesh(ob.data)
    uvl = bm_.loops.layers.uv.active
    kill = [f for f in bm_.faces if abs(azimuth(np.array((mw @ f.calc_center_median())[:]))) < WM_SIDE]
    bmesh.ops.delete(bm_, geom=kill, context='FACES')
    bmesh.ops.delete(bm_, geom=[v for v in bm_.verts if not v.link_faces], context='VERTS')
    uvs = np.array([lp[uvl].uv[:] for f in bm_.faces for lp in f.loops])
    lo, hi = uvs.min(0), uvs.max(0)
    u0, v0, u1, v1 = WM_LOOPS_UV
    for f in bm_.faces:
        for lp in f.loops:
            t = (np.array(lp[uvl].uv[:]) - lo) / np.maximum(hi - lo, 1e-6)
            lp[uvl].uv = (u0 + (u1 - u0) * t[0], v0 + (v1 - v0) * t[1])
    n_loops = len(bm_.faces)
    # the panel
    nc, nr = WM_GRID
    tops = lambda a: float(np.interp(abs(a), [p for p, _ in WM_TOP], [e for _, e in WM_TOP]))
    bots = lambda a: float(np.interp(abs(a), [p for p, _ in WM_BOTTOM], [e for _, e in WM_BOTTOM]))
    az = np.linspace(-WM_SIDE, WM_SIDE, nc)
    dirs = np.zeros((nr, nc, 3))
    rad = np.zeros((nr, nc))
    reach = 0.2
    for j, a in enumerate(az):
        e0, e1 = bots(a), tops(a)
        for i in range(nr):
            el = math.radians(e0 + (e1 - e0) * i / (nr - 1))
            ar = math.radians(a)
            d = np.array([math.sin(ar) * math.cos(el), -math.cos(ar) * math.cos(el), math.sin(el)])
            hit = bvh.ray_cast(Vector(O + d * reach), Vector(-d), reach)
            assert hit[0] is not None, "the wolf mask's ray (%.0f, %.0f) missed the face" % (a, math.degrees(el))
            dirs[i, j] = d
            rad[i, j] = (Vector(hit[0]) - Vector(O)).length + WM_OFFSET
    lifted = rad.copy()
    for _ in range(WM_TAUT):
        p = np.pad(lifted, 1, mode="edge")
        lifted = np.maximum(lifted, (p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:] + 2 * lifted) / 6.0)
    lifted[1:, nc // 2] += WM_SEAM
    pts = O + dirs * lifted[..., None]
    grid = [[bm_.verts.new(mwi @ Vector(pts[i, j])) for j in range(nc)] for i in range(nr)]
    for i in range(nr - 1):
        for j in range(nc - 1):
            f = bm_.faces.new([grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]])
            f.smooth = True
            for lp, (ii, jj) in zip(f.loops, ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))):
                lp[uvl].uv = (jj / (nc - 1), 0.2 + 0.78 * ii / (nr - 1))
    bm_.normal_update()
    bm_.to_mesh(ob.data)
    bm_.free()
    ob.data.update()
    print("wolf mask: a fitted panel (%d x %d, lifted up to %.1f mm by the taut cloth) and %d faces of loops, tris %d"
          % (nc, nr, (lifted - rad).max() * 1000, n_loops, tri_count(ob)))
    return ob


wolf_mask = make_wolf_mask(mask_ob)

# --- helmet: make it a deeper M1-style shell (stretch downwards from the crown), strap unscaled
hel = bpy.data.objects["Outfit_shadow_Helmet"]
bm = bmesh.new()
bm.from_mesh(hel.data)
bm.verts.ensure_lookup_table()
seen = set()
for v in bm.verts:
    if v.index in seen:
        continue
    stack, comp = [v], []
    seen.add(v.index)
    while stack:
        x = stack.pop()
        comp.append(x)
        for e in x.link_edges:
            o = e.other_vert(x)
            if o.index not in seen:
                seen.add(o.index)
                stack.append(o)
    if min(c.co.z for c in comp) < 1.60:      # chin strap: leave as is
        continue
    for c in comp:
        c.co.x = c.co.x * 1.10
        c.co.y = -0.061 + (c.co.y + 0.061) * 1.08
        c.co.z = 1.797 + (c.co.z - 1.797) * 1.25
bm.to_mesh(hel.data)
bm.free()


def resolve_layers(outer, inner, margin=0.006, reach=0.03):
    """Push vertices of `outer` garment outside the `inner` garment surface (rest pose)."""
    dg = bpy.context.evaluated_depsgraph_get()
    bvh = BVHTree.FromObject(inner, dg)
    me_ = outer.data
    n = len(me_.vertices)
    push = np.zeros(n)
    dirs = np.zeros((n, 3))
    for v in me_.vertices:
        loc, nrm_, idx_, dist = bvh.find_nearest(v.co, reach)
        if loc is None:
            continue
        side = (v.co - loc).dot(nrm_)
        if side < margin:
            push[v.index] = margin - side
            # push along the garment's own normal (pushing along the inner surface normal can fold
            # faces inside concavities such as the navel); fall back to the inner normal
            vn = v.normal
            dirs[v.index] = vn if vn.dot(nrm_) > 0.3 else nrm_
    # falloff to neighbours so the push is smooth
    adj = [[] for _ in range(n)]
    for e in me_.edges:
        a, b = e.vertices
        adj[a].append(b)
        adj[b].append(a)
    for it in range(4):
        newp = push.copy()
        for i in range(n):
            if adj[i]:
                m = max(push[j] for j in adj[i]) * 0.6
                if m > newp[i]:
                    newp[i] = m
                    if not dirs[i].any():
                        j = max(adj[i], key=lambda j: push[j])
                        dirs[i] = dirs[j]
        push = newp
    cnt = 0
    for v in me_.vertices:
        if push[v.index] > 0 and dirs[v.index].any():
            v.co += Vector(dirs[v.index]) * push[v.index]
            cnt += 1
    print("resolve_layers %s over %s: moved %d verts" % (outer.name, inner.name, cnt))


def fix_dents(ob, thresh=0.006, iters=4):
    """Pull vertices that sit noticeably inward of their neighbours (e.g. pinned into the navel
    cavity by the clothes fitting) back to the neighbour average."""
    me_ = ob.data
    adj = [[] for _ in me_.vertices]
    for e in me_.edges:
        a, b = e.vertices
        adj[a].append(b)
        adj[b].append(a)
    moved = 0
    for it in range(iters):
        me_.update()
        co = [v.co.copy() for v in me_.vertices]
        for v in me_.vertices:
            if len(adj[v.index]) < 3:
                continue
            avg = sum((co[j] for j in adj[v.index]), Vector()) / len(adj[v.index])
            d = (avg - co[v.index]).dot(v.normal)
            if d > thresh:
                v.co = co[v.index].lerp(avg, 0.85)
                moved += 1
    print("fix_dents %s: %d moves" % (ob.name, moved))


for ob in [o for o in bpy.data.objects if o.name.startswith("Outfit_")]:
    fix_dents(ob)

# --- trousers under a top: cut them 2.5 cm above the top's hem (all of it is hidden under the top).
#     Their thick waistband (belt loops, a folded band) sits well above the hem; pushing the top out
#     over it folded the top's lower part (a slim body leaves little room), and the folds showed as
#     holes. Both garments' waists move with the skin (transfer_weights_from_body), so the hem never
#     rides above the cut.
def hem_loop(outer):
    """Vertex indices of the top's hem: its lowest open edge around the trunk."""
    bm_ = bmesh.new()
    bm_.from_mesh(outer.data)
    bm_.verts.ensure_lookup_table()
    parent = {}

    def find(a):
        while parent.setdefault(a, a) != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    for e in bm_.edges:
        if e.is_boundary:
            a, b = find(e.verts[0].index), find(e.verts[1].index)
            parent[a] = b
    loops = {}
    for i in list(parent):
        loops.setdefault(find(i), []).append(i)
    co = [v.co.copy() for v in bm_.verts]
    bm_.free()
    trunk = [lp for lp in loops.values() if len(lp) > 12 and abs(sum(co[i].x for i in lp) / len(lp)) < 0.05]
    return min(trunk, key=lambda lp: sum(co[i].z for i in lp) / len(lp))


def hem_profile(outer, bins=72):
    """The top's hem as heights over the angle around the vertical axis: (centre y, [highest hem
    point per bin])."""
    hem = [outer.data.vertices[i].co.copy() for i in hem_loop(outer)]
    cy = sum(c.y for c in hem) / len(hem)
    prof = [None] * bins
    for c in hem:
        b = int((math.atan2(c.x, c.y - cy) + math.pi) / (2 * math.pi) * bins) % bins
        prof[b] = c.z if prof[b] is None else max(prof[b], c.z)
    for it in range(bins):
        if all(x is not None for x in prof):
            break
        prof = [x if x is not None else max([y for y in (prof[i - 1], prof[(i + 1) % bins]) if y is not None], default=None)
                for i, x in enumerate(prof)]
    return cy, prof


def cut_under_hem(inner, outer, above=0.025):
    cy, prof = hem_profile(outer)
    bins = len(prof)
    bm_ = bmesh.new()
    bm_.from_mesh(inner.data)

    def hidden(v):
        b = int((math.atan2(v.co.x, v.co.y - cy) + math.pi) / (2 * math.pi) * bins) % bins
        return v.co.z > prof[b] + above
    kill = [f for f in bm_.faces if all(hidden(v) for v in f.verts)]
    bmesh.ops.delete(bm_, geom=kill, context='FACES')
    bmesh.ops.delete(bm_, geom=[v for v in bm_.verts if not v.link_faces], context='VERTS')
    bm_.to_mesh(inner.data)
    bm_.free()
    print("cut_under_hem %s under %s: hem z %.3f..%.3f, removed %d faces" % (
        inner.name, outer.name, min(prof), max(prof), len(kill)))


# the DESERT FOX polo's hem is a separate band lapping over the shirt's lower edge; fitted on the
# body the two cross each other (a saw-tooth hem). Drop the band: the shirt ends at its own edge.
def drop_lowest_island(ob, max_top_z):
    bm_ = bmesh.new()
    bm_.from_mesh(ob.data)
    bm_.verts.ensure_lookup_table()
    seen, isl = set(), []
    for v in bm_.verts:
        if v.index in seen:
            continue
        st, comp = [v], []
        seen.add(v.index)
        while st:
            x = st.pop()
            comp.append(x)
            for e in x.link_edges:
                w = e.other_vert(x)
                if w.index not in seen:
                    seen.add(w.index)
                    st.append(w)
        isl.append(comp)
    low = [c for c in isl if max(v.co.z for v in c) < max_top_z and len(c) > 50]
    kill = [f for c in low for f in set(f for v in c for f in v.link_faces)]
    bmesh.ops.delete(bm_, geom=kill, context='FACES')
    bmesh.ops.delete(bm_, geom=[v for v in bm_.verts if not v.link_faces], context='VERTS')
    bm_.to_mesh(ob.data)
    bm_.free()
    print("drop_lowest_island %s: removed %d faces (%d islands)" % (ob.name, len(kill), len(low)))


drop_lowest_island(bpy.data.objects["Outfit_desert_Shirt"], 1.02)


# the SHADOW OPS sweater's rib hem and cuffs are folded (an inner layer turned up inside); after the
# fitting passes the inner layer slips out under the outer one at the lower back and shows its back
# (culled: a see-through strip). Drop the linings near the hem and the cuffs (faces turned to the
# body within 4 cm of those open edges); the collar keeps its inside (seen looking into it).
def drop_linings(ob, reach=0.04):
    from mathutils.kdtree import KDTree
    bm_ = bmesh.new()
    bm_.from_mesh(ob.data)
    bm_.verts.ensure_lookup_table()
    bm_.faces.ensure_lookup_table()
    parent = {}

    def find(a):
        while parent.setdefault(a, a) != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    for e in bm_.edges:
        if e.is_boundary:
            a, b = find(e.verts[0].index), find(e.verts[1].index)
            parent[a] = b
    loops = {}
    for i in list(parent):
        loops.setdefault(find(i), []).append(i)
    trunk = [lp for lp in loops.values() if abs(sum(bm_.verts[i].co.x for i in lp) / len(lp)) < 0.05 and len(lp) > 12]
    neck = max(trunk, key=lambda lp: sum(bm_.verts[i].co.z for i in lp) / len(lp)) if trunk else []
    edge_vs = [i for lp in loops.values() if lp is not neck and len(lp) > 12 for i in lp]
    kd = KDTree(len(edge_vs))
    for k, i in enumerate(edge_vs):
        kd.insert(bm_.verts[i].co, k)
    kd.balance()
    bvh_b = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    kill = []
    for f in bm_.faces:
        c = f.calc_center_median()
        if kd.find(c)[2] > reach:
            continue
        loc, nrm_, idx_, dist = bvh_b.find_nearest(c, 0.15)
        if loc is not None and dist > 0.001 and (c - loc).normalized().dot(f.normal) < -0.3:
            kill.append(f)
    bmesh.ops.delete(bm_, geom=kill, context='FACES')
    bmesh.ops.delete(bm_, geom=[v for v in bm_.verts if not v.link_faces], context='VERTS')
    bm_.to_mesh(ob.data)
    bm_.free()
    print("drop_linings %s: removed %d faces" % (ob.name, len(kill)))


drop_linings(bpy.data.objects["Outfit_shadow_Top"])


# a hem cut in teeth (the polo's edge under its dropped band, a step in the tee's front) reads as
# torn: raise each hem point to the highest hem point within +-15 degrees around the trunk
def level_hem(ob, window_deg=15.0):
    vs = ob.data.vertices
    ring = hem_loop(ob)
    cy = sum(vs[i].co.y for i in ring) / len(ring)
    ang = [math.degrees(math.atan2(vs[i].co.x, vs[i].co.y - cy)) for i in ring]
    zs = [vs[i].co.z for i in ring]
    moved = 0
    for k, i in enumerate(ring):
        top = max(z for z, b in zip(zs, ang) if abs((b - ang[k] + 180.0) % 360.0 - 180.0) <= window_deg)
        if top - vs[i].co.z > 0.001:
            vs[i].co.z = top
            moved += 1
    print("level_hem %s: raised %d of %d hem points (hem z %.3f..%.3f)" % (ob.name, moved, len(ring), min(zs), max(zs)))


for nm in ["Outfit_desert_Shirt", "Outfit_default_Top"]:
    level_hem(bpy.data.objects[nm])

for inner_n, outer_n in [("Outfit_default_Shorts", "Outfit_default_Top"), ("Outfit_desert_Pants", "Outfit_desert_Shirt"),
                         ("Outfit_shadow_Pants", "Outfit_shadow_Top")]:
    cut_under_hem(bpy.data.objects[inner_n], bpy.data.objects[outer_n])

for outer_n, inner_n in [("Outfit_default_Top", "Outfit_default_Shorts"), ("Outfit_desert_Shirt", "Outfit_desert_Pants"),
                         ("Outfit_shadow_Top", "Outfit_shadow_Pants"), ("Outfit_desert_Pants", "Outfit_desert_Boots"),
                         ("Outfit_shadow_Pants", "Outfit_shadow_Boots"), ("Outfit_shadow_Top", "Outfit_shadow_Gloves"),
                         ("Outfit_wolf_Jacket", "Outfit_wolf_Tee"),
                         ("Outfit_wolf_Jacket", "Outfit_wolf_Joggers"), ("Outfit_wolf_Joggers", "Outfit_wolf_Shoes"),
                         ("Outfit_wolf_Hood", "Outfit_wolf_Jacket")]:
    resolve_layers(bpy.data.objects[outer_n], bpy.data.objects[inner_n])

# --- footwear: lift so the sole sits exactly on Z=0 (feet are always hidden under footwear)
for nm in [o.name for o in bpy.data.objects if o.name.startswith("Outfit_") and o.name.split("_")[-1] in ("Shoes", "Boots")]:
    ob = bpy.data.objects[nm]
    mz = min(v.co.z for v in ob.data.vertices)
    if mz < -0.002:
        for v in ob.data.vertices:
            v.co.z -= mz
        print("lifted %s by %.3f m" % (nm, -mz))

# --- decimate heavy meshes
DEC_TARGETS = {
    "Outfit_shadow_Helmet": 2600, "Outfit_desert_Cap": 1800, "Outfit_royal_Suit": 7600, "Outfit_desert_Shirt": 3000,
    "Outfit_shadow_Gloves": 1800, "Outfit_desert_Boots": 2400, "Outfit_shadow_Boots": 2400,
    "Outfit_royal_Shoes": 2200, "Outfit_default_Shoes": 2200, "Outfit_neon_Shoes": 2200,
    "Outfit_neon_Jacket": 5200, "Outfit_shadow_Top": 3600, "Hair_Default": 3500,
    "Outfit_wolf_Jacket": 3660, "Outfit_wolf_Tee": 2000, "Outfit_wolf_Hood": 1100, "Outfit_wolf_Shoes": 2200,
}
for name, tgt in DEC_TARGETS.items():
    ob = bpy.data.objects.get(name)
    if ob is None:
        continue
    before = tri_count(ob)
    after = decimate(ob, tgt, symmetric=True)
    print("decimate %s %d -> %d" % (name, before, after))

# --- body decimation by region (hands / head+neck / rest), each pass only touches its region
def region_of_vertex(v, gnames):
    acc = {"hands": 0.0, "head": 0.0, "rest": 0.0}
    for g in v.groups:
        n = gnames.get(g.group)
        if n is None or n not in BONES:
            continue
        if n.startswith(CFG.HAND_BONE_PREFIXES):
            acc["hands"] += g.weight
        elif n in ("head", "neck_01"):
            acc["head"] += g.weight
        elif n.startswith(("foot_", "ball_")):
            acc["feet"] = acc.get("feet", 0.0) + g.weight
        else:
            acc["rest"] += g.weight
    return max(acc, key=acc.get)


def region_tris(ob, region):
    gn = {g.index: g.name for g in ob.vertex_groups}
    reg = [region_of_vertex(v, gn) for v in ob.data.vertices]
    n = 0
    for p in ob.data.polygons:
        if all(reg[i] == region for i in p.vertices):
            n += len(p.vertices) - 2
    return n, reg


REGION_TARGETS = [("hands", 3900), ("head", 6900), ("feet", 1000), ("rest", 8700)]
before = tri_count(body)
for region, tgt in REGION_TARGETS:
    cur, reg = region_tris(body, region)
    if cur <= tgt:
        continue
    vg = body.vertex_groups.new(name="_decimate")
    for v in body.data.vertices:
        vg.add([v.index], 1.0 if reg[v.index] == region else 0.0, 'REPLACE')
    total = tri_count(body)
    want = total - (cur - tgt)
    m = body.modifiers.new("Decimate", 'DECIMATE')
    m.decimate_type = 'COLLAPSE'
    m.ratio = want / total
    m.use_symmetry = True
    m.symmetry_axis = 'X'
    m.vertex_group = "_decimate"
    m.vertex_group_factor = 1.0
    apply_modifier(body, m)
    body.vertex_groups.remove(body.vertex_groups["_decimate"])
    print("body region %s: %d -> %d (total %d)" % (region, cur, region_tris(body, region)[0], tri_count(body)))
print("decimate body %d -> %d" % (before, tri_count(body)))

# --- garments vs the final (decimated) body: push garment verts that sit inside the skin outwards
for gname in ["Outfit_default_Top", "Outfit_default_Shorts", "Outfit_desert_Shirt", "Outfit_desert_Pants",
              "Outfit_neon_Jacket", "Outfit_shadow_Top", "Outfit_shadow_Pants", "Outfit_royal_Suit",
              "Outfit_shadow_Gloves", "Outfit_neon_Mask", "Outfit_wolf_Mask", "Outfit_wolf_Tee", "Outfit_wolf_Jacket",
              "Outfit_wolf_Joggers", "Outfit_wolf_Hood"]:
    resolve_layers(bpy.data.objects[gname], body, margin=0.007, reach=0.03)
# the thin, skin-tight ROOKIE tee: inflate it away from the skin so it never intersects when posed
def inflate_from_body(ob, amount):
    bvh_b = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
    for v in ob.data.vertices:
        loc, nrm_, idx_, dist = bvh_b.find_nearest(v.co, 0.15)
        if loc is None:
            continue
        d = (v.co - loc)
        dirv = d.normalized() if d.length > 0.001 and d.normalized().dot(nrm_) > 0 else nrm_
        v.co += dirv * amount


inflate_from_body(bpy.data.objects["Outfit_default_Top"], 0.005)

# re-run the garment-over-garment pass so the outer layers stay outside after the body pass
for outer_n, inner_n in [("Outfit_default_Top", "Outfit_default_Shorts"), ("Outfit_desert_Shirt", "Outfit_desert_Pants"),
                         ("Outfit_shadow_Top", "Outfit_shadow_Pants"), ("Outfit_wolf_Jacket", "Outfit_wolf_Tee"),
                         ("Outfit_wolf_Jacket", "Outfit_wolf_Joggers")]:
    resolve_layers(bpy.data.objects[outer_n], bpy.data.objects[inner_n], margin=0.012, reach=0.045)

# --- inner garments: delete faces that are deeply covered by the outer garment (the outer layer
#     extends >= 4.5 cm below them), so waistbands can never poke through shirt hems when posed
def cull_hidden_inner(inner, outer, below=0.03, reach=0.06, keep=None):
    """keep(co) -> True: a vertex never counts as covered (e.g. near an open front's edges)."""
    dg = bpy.context.evaluated_depsgraph_get()
    bvh = BVHTree.FromObject(outer, dg)
    me_ = inner.data
    cov = np.zeros(len(me_.vertices), dtype=bool)
    for v in me_.vertices:
        if keep is not None and keep(v.co):
            continue
        n = v.normal
        ok = True
        for dz in (0.0, -below):
            o = v.co + Vector((0, 0, dz)) - n * 0.002
            if bvh.ray_cast(o, n, reach)[0] is None:
                ok = False
                break
        cov[v.index] = ok
    bm_ = bmesh.new()
    bm_.from_mesh(me_)
    bm_.faces.ensure_lookup_table()
    kill = [f for f in bm_.faces if all(cov[v.index] for v in f.verts)]
    bmesh.ops.delete(bm_, geom=kill, context='FACES')
    bmesh.ops.delete(bm_, geom=[v for v in bm_.verts if not v.link_faces], context='VERTS')
    bm_.to_mesh(me_)
    bm_.free()
    print("cull_hidden_inner %s under %s: removed %d faces" % (inner.name, outer.name, len(kill)))


for inner_n, outer_n in [("Outfit_default_Shorts", "Outfit_default_Top"), ("Outfit_desert_Pants", "Outfit_desert_Shirt"),
                         ("Outfit_shadow_Pants", "Outfit_shadow_Top"), ("Outfit_wolf_Joggers", "Outfit_wolf_Jacket")]:
    cull_hidden_inner(bpy.data.objects[inner_n], bpy.data.objects[outer_n])
# NIGHT ALPHA's tee under the jacket: only its front between the open jacket's edges (and 6 cm under
# them, seen when looking in at an angle) and its waist under the hem show; the rest (its sleeves,
# whose hems came out through the jacket's sleeves, its back, its shoulders) goes
cull_hidden_inner(wt, wj, keep=lambda co: co.y < 0.02 and abs(co.x) < np.interp(co.z, [z for z, _ in WJ_OPEN],
                                                                                [h for _, h in WJ_OPEN]) + 0.06)

# --- reverse pass: body vertices that poke through the interior of (large) garment faces push
#     that face's vertices outwards
def resolve_inner_points(outer, inner, margin=0.006, reach=0.04, iters=3, flat=False):
    """flat: push only across (no height change): the inner layer's normals turn down at the waist
    and drew NIGHT ALPHA's cropped hem down in teeth."""
    me_o = outer.data
    ivs = inner.data.vertices
    for it in range(iters):
        me_o.update()
        bvh_o = BVHTree.FromObject(outer, bpy.context.evaluated_depsgraph_get())
        push = {}
        for v in ivs:
            loc, n_o, fidx, dist = bvh_o.find_nearest(v.co, reach)
            if loc is None:
                continue
            n_out = v.normal
            side = (v.co - loc).dot(n_out)          # > 0: body point is outside the garment surface
            if side > -margin:
                amt = side + margin
                for vi in me_o.polygons[fidx].vertices:
                    if amt > push.get(vi, (0.0, None))[0]:
                        push[vi] = (amt, n_out.copy())
        for vi, (amt, d) in push.items():
            if flat:
                d = Vector((d.x, d.y, 0.0))
                if d.length < 0.3:
                    continue
                d.normalize()
            me_o.vertices[vi].co += d * amt
        print("resolve_inner_points %s (pass %d): pushed %d verts" % (outer.name, it, len(push)))
        if not push:
            break


for nm in ["Outfit_default_Top", "Outfit_desert_Shirt", "Outfit_shadow_Top", "Outfit_neon_Jacket", "Outfit_royal_Suit",
           "Outfit_default_Shorts", "Outfit_desert_Pants", "Outfit_shadow_Pants", "Outfit_wolf_Tee", "Outfit_wolf_Jacket",
           "Outfit_wolf_Joggers"]:
    resolve_inner_points(bpy.data.objects[nm], body)
for outer_n, inner_n in [("Outfit_default_Top", "Outfit_default_Shorts"), ("Outfit_desert_Shirt", "Outfit_desert_Pants"),
                         ("Outfit_shadow_Top", "Outfit_shadow_Pants"), ("Outfit_wolf_Jacket", "Outfit_wolf_Tee"),
                         ("Outfit_wolf_Jacket", "Outfit_wolf_Joggers")]:
    resolve_inner_points(bpy.data.objects[outer_n], bpy.data.objects[inner_n], margin=0.006, iters=2,
                         flat=outer_n.startswith("Outfit_wolf_"))

# NIGHT ALPHA's cuffs, now that no pass moves the joggers any more
wolf_cuffs()

# NIGHT ALPHA's jacket: its cut edges (the hem at the belt line, the fronts' zip edges, the pushed-up
# sleeves' ends; not the collar, which keeps its own folded rib above WJ_COLLAR_Z) each turned inside
# as a facing WJ_FACING[1] deep, WJ_FACING[0] under the cloth: seen from the side an edge has a
# thickness, and looking into the open jacket shows a folded edge, not a paper-thin cut.
WJ_COLLAR_Z = 1.47
WJ_FACING = (0.005, 0.016)


def wolf_jacket_edges():
    bm_ = bmesh.new()
    bm_.from_mesh(wj.data)
    bm_.normal_update()
    edges = [e for e in bm_.edges if e.is_boundary and all(v.co.z < WJ_COLLAR_Z for v in e.verts)]
    move = {}
    for v in {v for e in edges for v in e.verts}:
        n = v.normal
        into = Vector()
        for e in v.link_edges:
            if not e.is_boundary:
                into += e.other_vert(v).co - v.co
        into -= n * into.dot(n)
        if into.length > 1e-6:
            move[tuple(v.co)] = -n * WJ_FACING[0] + into.normalized() * WJ_FACING[1]
    res = bmesh.ops.extrude_edge_only(bm_, edges=edges)
    moved = 0
    for v in [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]:
        d = move.get(tuple(v.co))
        if d is not None:
            v.co += d
            moved += 1
    bm_.normal_update()
    bm_.to_mesh(wj.data)
    bm_.free()
    print("wolf jacket: %d cut edges faced (%d facing verts), tris %d" % (len(edges), moved, tri_count(wj)))


wolf_jacket_edges()


# NIGHT ALPHA's gear: one mesh with its own small texture (make_wolf_bundle.py paints it by the UV
# rectangles CFG.WOLF_GEAR_UV), built on the fitted garments in the rest pose, as the owner's concept
# has them: a belt (BELT_Z) with a buckle over the joggers' cut waistband and the tee's tucked hem; a
# band round each wrist over the gloves' cuff, a watch on the left one; straps from under the belt
# down the FRONT of the thighs where the lobby's camera sees them (a wide studded one across the
# right thigh, a short buckled tab beside it, a long buckled one down the left thigh, a studded one
# hanging straight down the middle of its front and a lit one hanging down its outside), two buckled
# straps round the left thigh, a cargo pocket with a flap on
# the outside of the right thigh; a chain looping from the belt over the left hip. Every part keeps
# GEAR_GAP clear of the cloth under it.
GEAR_GAP = 0.004
# straps (on the front, where the hands hanging beside the thighs leave them in sight): side (+1 the
# left thigh, -1 the right), its path from its free end up to the belt as
# (angle round the thigh from its front toward the outside, rad; height, m) points (the top one's
# height None: just under the belt), half width (m), UV rectangle, the heights of its buckles
WOLF_STRAPS = [
    (-1, [(0.66, 0.565), (0.58, 0.66), (0.36, 0.76), (0.0, 0.88), (-0.30, None)], 0.017, "strap0", []),
    (-1, [(0.92, 0.845), (0.86, None)], 0.012, "strap1", [0.885]),
    (1, [(0.46, 0.60), (0.40, 0.75), (0.30, None)], 0.013, "strap2", [0.80]),
    (1, [(-0.10, 0.645), (-0.09, 0.78), (-0.05, None)], 0.011, "strap0", [0.78]),
    (1, [(1.78, 0.53), (1.72, None)], 0.011, "strap2", []),
]
STRAP_V_LEN = 0.65            # the straps' texture runs this long (m): studs and tips keep their size
# straps round the left thigh: heights (m), half width, the buckle's angle round the thigh
WOLF_THIGH_BANDS = ([0.72, 0.665], 0.008, 1.05)
# the cargo pocket on the outside of the right thigh: angles round the thigh, heights, its flap's top
WOLF_POCKET = ((1.25, 2.05), (0.60, 0.775), 0.81)
# the chain: angles round the waist (from the front toward the left), its lowest point's height
WOLF_CHAIN = (0.55, 2.25, 0.875)


class MeshBuilder:
    def __init__(self):
        self.co, self.faces, self.uvs = [], [], []

    def vert(self, p):
        self.co.append(tuple(float(c) for c in p))
        return len(self.co) - 1

    def face(self, idx, uv):
        self.faces.append(tuple(idx))
        self.uvs.append([tuple(float(c) for c in t) for t in uv])

    def box(self, c, ax, ay, az, size, uv_front, uv_side):
        """A box centred on c with axes ax, ay (its face) and az (its normal), size (w, h, d); its
        face (+az) on uv_front, the other five on uv_side."""
        w, h, d = (s * 0.5 for s in size)
        ids = {}
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    ids[sx, sy, sz] = self.vert(c + ax * (sx * w) + ay * (sy * h) + az * (sz * d))
        u0, v0, u1, v1 = uv_front
        self.face([ids[-1, -1, 1], ids[1, -1, 1], ids[1, 1, 1], ids[-1, 1, 1]], [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
        s0, t0, s1, t1 = uv_side
        side_uv = [(s0, t0), (s1, t0), (s1, t1), (s0, t1)]
        for quad in ([(-1, -1, -1), (-1, 1, -1), (1, 1, -1), (1, -1, -1)],          # back
                     [(-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)],          # bottom
                     [(-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1)],              # top
                     [(-1, -1, -1), (-1, -1, 1), (-1, 1, 1), (-1, 1, -1)],          # left
                     [(1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)]):             # right
            self.face([ids[k] for k in quad], side_uv)

    def band(self, rings, uv_out, uv_edge, closed=True):
        """A band from rings (k, n, 3): k rows round it (bottom to top) of n points; the outside on
        uv_out (u round it, v up), the band's thickness (each row's own inner ring, GEAR_GAP in)
        as its top and bottom edges on uv_edge."""
        k, n, _ = rings.shape
        cols = n + 1 if closed else n
        u0, v0, u1, v1 = uv_out
        grid = [[self.vert(rings[r, j % n]) for j in range(cols)] for r in range(k)]
        for r in range(k - 1):
            for j in range(cols - 1):
                ua, ub = u0 + (u1 - u0) * j / (cols - 1), u0 + (u1 - u0) * (j + 1) / (cols - 1)
                va, vb = v0 + (v1 - v0) * r / (k - 1), v0 + (v1 - v0) * (r + 1) / (k - 1)
                self.face([grid[r][j], grid[r][j + 1], grid[r + 1][j + 1], grid[r + 1][j]],
                          [(ua, va), (ub, va), (ub, vb), (ua, vb)])
        e0, f0, e1, f1 = uv_edge
        axis = rings[-1].mean(0) - rings[0].mean(0)
        axis /= max(np.linalg.norm(axis), 1e-9)
        for r, top in ((0, False), (k - 1, True)):
            row = rings[r]
            centre = row.mean(0)
            inner = []
            for j in range(n):
                d = row[j] - centre
                d -= axis * (d @ axis)                              # straight in toward the axis
                inner.append(row[j] - d / max(np.linalg.norm(d), 1e-9) * GEAR_GAP)
            ids_in = [self.vert(p) for p in inner]
            for j in range(cols - 1):
                a, b = grid[r][j], grid[r][j + 1]
                c_, d_ = ids_in[(j + 1) % n], ids_in[j % n]
                ua, ub = e0 + (e1 - e0) * j / (cols - 1), e0 + (e1 - e0) * (j + 1) / (cols - 1)
                if top:                                             # faces up the axis
                    self.face([a, b, c_, d_], [(ua, f1), (ub, f1), (ub, f0), (ua, f0)])
                else:                                               # faces down it
                    self.face([a, d_, c_, b], [(ua, f1), (ua, f0), (ub, f0), (ub, f1)])

    def ribbon(self, pts, nrm, half, uv, v_len=None):
        """A strap along pts (n, 3) lying on normals nrm, half wide; u across, v up it (pts[0] is
        its lower end): spread over the rectangle, or v_len metres of strap to its full height."""
        u0, v0, u1, v1 = uv
        n = len(pts)
        ids = []
        for i in range(n):
            t = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
            w = np.cross(nrm[i], t)
            w /= max(np.linalg.norm(w), 1e-9)
            ids.append((self.vert(pts[i] - w * half), self.vert(pts[i] + w * half)))
        if v_len:
            arc = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
            vs = v0 + (v1 - v0) * np.minimum(arc / v_len, 1.0)
        else:
            vs = v0 + (v1 - v0) * np.arange(n) / (n - 1)
        for i in range(n - 1):
            va, vb = vs[i], vs[i + 1]
            # (wound so its normal faces out, away from the leg)
            self.face([ids[i][1], ids[i][0], ids[i + 1][0], ids[i + 1][1]], [(u1, va), (u0, va), (u0, vb), (u1, vb)])

    def tube(self, pts, nrm, r, uv):
        """A four-sided tube (a chain's links read from any side) along pts on normals nrm."""
        u0, v0, u1, v1 = uv
        n = len(pts)
        rings = []
        for i in range(n):
            t = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
            t /= max(np.linalg.norm(t), 1e-9)
            b = np.cross(t, nrm[i])
            b /= max(np.linalg.norm(b), 1e-9)
            rings.append([self.vert(pts[i] + d * r) for d in (nrm[i], b, -nrm[i], -b)])
        for i in range(n - 1):
            va, vb = v0 + (v1 - v0) * i / (n - 1), v0 + (v1 - v0) * (i + 1) / (n - 1)
            for k in range(4):
                ua, ub = u0 + (u1 - u0) * k / 4, u0 + (u1 - u0) * (k + 1) / 4
                self.face([rings[i][k], rings[i][(k + 1) % 4], rings[i + 1][(k + 1) % 4], rings[i + 1][k]],
                          [(ua, va), (ub, va), (ub, vb), (ua, vb)])

    def face_out(self, idx, uv, out):
        """A face wound so its normal points along out (its corners in either order)."""
        p = [np.array(self.co[i]) for i in idx[:3]]
        if np.cross(p[1] - p[0], p[2] - p[1]) @ out < 0:
            idx, uv = idx[::-1], uv[::-1]
        self.face(idx, uv)

    def slab(self, outer, inner, uv_face, uv_side, out):
        """A raised patch (a pocket, its flap): outer (k, n, 3) rows (bottom to top) of n points
        across it, inner the same points down on the cloth; its face on uv_face (u across, v up)
        facing out, the walls round it on uv_side."""
        k, n, _ = outer.shape
        u0, v0, u1, v1 = uv_face
        go = [[self.vert(outer[r, j]) for j in range(n)] for r in range(k)]
        gi = [[self.vert(inner[r, j]) for j in range(n)] for r in range(k)]
        for r in range(k - 1):
            for j in range(n - 1):
                ua, ub = u0 + (u1 - u0) * j / (n - 1), u0 + (u1 - u0) * (j + 1) / (n - 1)
                va, vb = v0 + (v1 - v0) * r / (k - 1), v0 + (v1 - v0) * (r + 1) / (k - 1)
                self.face_out([go[r][j], go[r][j + 1], go[r + 1][j + 1], go[r + 1][j]],
                              [(ua, va), (ub, va), (ub, vb), (ua, vb)], out)
        ring = ([(0, j) for j in range(n)] + [(r, n - 1) for r in range(1, k)]
                + [(k - 1, j) for j in range(n - 2, -1, -1)] + [(r, 0) for r in range(k - 2, 0, -1)])
        centre = outer.reshape(-1, 3).mean(0)
        s0, t0, s1, t1 = uv_side
        m = len(ring)
        for i in range(m):
            (ra, ja), (rb, jb) = ring[i], ring[(i + 1) % m]
            mid = (outer[ra, ja] + outer[rb, jb]) * 0.5
            ua, ub = s0 + (s1 - s0) * i / m, s0 + (s1 - s0) * (i + 1) / m
            self.face_out([go[ra][ja], gi[ra][ja], gi[rb][jb], go[rb][jb]],
                          [(ua, t1), (ua, t0), (ub, t0), (ub, t1)], mid - centre)

    def object(self, name):
        me_ = bpy.data.meshes.new(name)
        me_.from_pydata(self.co, [], self.faces)
        uvl = me_.uv_layers.new(name="UVMap").data
        for p, uv in zip(me_.polygons, self.uvs):
            for li, t in zip(p.loop_indices, uv):
                uvl[li].uv = t
        me_.validate()
        me_.update()
        ob_ = bpy.data.objects.new(name, me_)
        bpy.context.scene.collection.objects.link(ob_)
        return ob_


def profile_round(points, centre, bins=96):
    """The outermost radius per angle round a vertical axis through centre (x, y) of points (n, 3):
    angle 0 at the front (-y), growing toward +x; empty bins filled from their neighbours, then a
    max of each bin's neighbours (no dip between two vertices)."""
    rel = points[:, :2] - np.asarray(centre)
    th = np.arctan2(rel[:, 0], -rel[:, 1])
    r = np.hypot(rel[:, 0], rel[:, 1])
    b = (np.floor((th + np.pi) / (2 * np.pi) * bins).astype(int)) % bins
    out = np.zeros(bins)
    np.maximum.at(out, b, r)
    for _ in range(bins):
        empty = out <= 0
        if not empty.any():
            break
        out = np.where(empty, np.maximum(np.roll(out, 1), np.roll(out, -1)), out)
    out = np.maximum.reduce([np.roll(out, k) for k in (-2, -1, 0, 1, 2)])
    return lambda t: np.interp((np.asarray(t) + np.pi) / (2 * np.pi) * bins - 0.5, np.arange(-1, bins + 1),
                               np.concatenate([[out[-1]], out, [out[0]]]))


def ray_to_axis(bvh, origin_axis, d, reach=0.4):
    """The outermost hit of a ray from origin_axis + d * reach back toward the axis: (point, normal)."""
    hit = bvh.ray_cast(Vector(origin_axis + d * reach), Vector(-d), reach)
    if hit[0] is None:
        return None, None
    nrm_ = np.array(hit[1][:])
    if nrm_ @ d < 0:
        nrm_ = -nrm_
    return np.array(hit[0][:]), nrm_


def make_wolf_gear():
    UV = CFG.WOLF_GEAR_UV
    g = MeshBuilder()
    dg = bpy.context.evaluated_depsgraph_get()
    jog_co = np.array([v.co[:] for v in jog.data.vertices])
    tee_co = np.array([v.co[:] for v in wt.data.vertices])
    body_co = np.array([v.co[:] for v in body.data.vertices])
    cy = float(jog_co[(jog_co[:, 2] > 0.95) & (jog_co[:, 2] < JOG_TOP_Z), 1].mean())
    # --- the belt: outside the joggers' waistband and the tee's tucked hem all round
    z0, z1 = BELT_Z
    # (the trunk only: in the rest pose the hands hang at the belt's height)
    pts = np.concatenate([a[(a[:, 2] > z0 - 0.012) & (a[:, 2] < z1 + 0.012) & (np.abs(a[:, 0]) < 0.25)]
                          for a in (jog_co, tee_co, body_co)])
    prof = profile_round(pts, (0.0, cy))
    nb = 48
    th = np.linspace(0.0, 2 * np.pi, nb, endpoint=False)          # from the front round to the left
    th = (th + np.pi) % (2 * np.pi) - np.pi
    r = prof(th) + GEAR_GAP + 0.002
    ring = lambda z: np.stack([np.sin(th) * r, cy - np.cos(th) * r, np.full(nb, z)], 1)
    g.band(np.stack([ring(z0), ring((z0 + z1) / 2), ring(z1)]), UV["belt"], UV["belt_edge"])
    # its buckle at the front
    r0 = float(prof(0.0)) + GEAR_GAP + 0.002
    g.box(np.array([0.0, cy - r0 - 0.004, (z0 + z1) / 2]), np.array([1.0, 0, 0]), np.array([0, 0, 1.0]),
          np.array([0, -1.0, 0]), (0.052, 0.034, 0.008), UV["buckle"], UV["buckle_side"])
    # --- the straps, from under the belt down the thighs; their buckles; the straps round the left
    # thigh; the cargo pocket on the right one
    bvh_j = BVHTree.FromObject(jog, dg)

    def thigh_axis(side, z):
        sfx = "l" if side > 0 else "r"
        hip = np.array(arm.matrix_world @ arm.data.bones["thigh_" + sfx].head_local)
        knee = np.array(arm.matrix_world @ arm.data.bones["calf_" + sfx].head_local)
        c = hip + (knee - hip) * ((hip[2] - z) / (hip[2] - knee[2]))
        return np.array([c[0], c[1], z])

    def on_thigh(side, ang, z, lift, reach=0.4):
        """The joggers' outside round the thigh at (ang, z), lifted off it; a short reach keeps the
        ray off the other leg on the inner side."""
        d = np.array([side * math.sin(ang), -math.cos(ang), 0.0])
        p, n_ = ray_to_axis(bvh_j, thigh_axis(side, z), d, reach)
        return (None, None, d) if p is None else (p + n_ * lift, n_, d)

    def buckle_at(ps, ns, z, half):
        i = int(np.argmin(np.abs(ps[:, 2] - z)))
        t = ps[min(i + 1, len(ps) - 1)] - ps[max(i - 1, 0)]
        t /= max(np.linalg.norm(t), 1e-9)
        w = np.cross(ns[i], t)
        w /= max(np.linalg.norm(w), 1e-9)
        g.box(ps[i] + ns[i] * 0.003, w, t, ns[i], (2 * half + 0.008, 0.024, 0.005), UV["sbuckle"], UV["metal"])

    z_top = z0 + 0.012
    for side, path, half, uv_key, buckles in WOLF_STRAPS:
        angs = np.array([a for a, _ in path])
        zs = np.array([z_top if h is None else h for _, h in path])
        # resampled evenly along the path (about 2.5 cm a segment)
        seg = np.hypot(np.diff(angs) * 0.09, np.diff(zs))
        arc = np.concatenate([[0.0], np.cumsum(seg)])
        n_seg = max(2, int(math.ceil(arc[-1] / 0.025)))
        ps, ns = [], []
        for a in np.linspace(0.0, arc[-1], n_seg + 1):
            p, n_, _ = on_thigh(side, float(np.interp(a, arc, angs)), float(np.interp(a, arc, zs)), GEAR_GAP + 0.005)
            if p is not None:
                ps.append(p)
                ns.append(n_)
        ps, ns = np.array(ps), np.array(ns)
        g.ribbon(ps, ns, half, UV[uv_key], v_len=STRAP_V_LEN)
        for zb in buckles:
            buckle_at(ps, ns, zb, half)
    heights, b_half, b_ang = WOLF_THIGH_BANDS
    for zb in heights:
        nb_ = 20
        angs = np.linspace(-np.pi, np.pi, nb_, endpoint=False)
        rows = []
        for dz in (-b_half, b_half):
            row = []
            for a in angs:
                p, n_, d = on_thigh(1, float(a), zb + dz, GEAR_GAP + 0.002, 0.13)
                row.append(p if p is not None else thigh_axis(1, zb + dz) + d * 0.08)
            rows.append(row)
        g.band(np.array(rows), UV["legband"], UV["band_edge"])
        p, n_, _ = on_thigh(1, b_ang, zb, GEAR_GAP + 0.004, 0.13)
        up = np.array([0.0, 0.0, 1.0])
        w = np.cross(up, n_)
        w /= np.linalg.norm(w)
        g.box(p, w, up, n_, (0.026, 2 * b_half + 0.008, 0.005), UV["sbuckle"], UV["metal"])
    # the pocket: a slab on the thigh, fuller in the middle; its flap over the top, a little wider
    (pa0, pa1), (pz0, pz1), fz1 = WOLF_POCKET
    for a0_, a1_, za, zb_, lift, bulge, uv_face, k_rows in ((pa0, pa1, pz0, pz1, 0.006, 0.006, "pocket", 5),
                                                         (pa0 - 0.06, pa1 + 0.06, pz1 - 0.028, fz1, 0.013, 0.002, "flap", 2)):
        outer, inner = [], []
        for r in range(k_rows):
            z = za + (zb_ - za) * r / (k_rows - 1)
            ro, ri = [], []
            for j in range(6):
                f = j / 5
                p, n_, d = on_thigh(-1, a0_ + (a1_ - a0_) * f, z, 0.0)
                if p is None:
                    p, n_ = thigh_axis(-1, z) + d * 0.09, d
                full = bulge * math.sin(math.pi * f) * math.sin(math.pi * (0.15 + 0.7 * r / (k_rows - 1)))
                ro.append(p + n_ * (GEAR_GAP + lift + full))
                ri.append(p - n_ * 0.002)
            outer.append(ro)
            inner.append(ri)
        mid_a = (a0_ + a1_) * 0.5
        out_dir = np.array([-math.sin(mid_a), -math.cos(mid_a), 0.0])
        g.slab(np.array(outer), np.array(inner), UV[uv_face], UV["pocket_side"], out_dir)
    # --- the chain over the left hip: from the belt's lower edge, sagging round to the back
    a0, a1, z_low = WOLF_CHAIN
    ps, ns = [], []
    n_seg = 22
    for i in range(n_seg + 1):
        f = i / n_seg
        ang = a0 + (a1 - a0) * f
        z = z0 + 0.004 - (z0 + 0.004 - z_low) * math.sin(math.pi * f)
        d = np.array([math.sin(ang), -math.cos(ang), 0.0])
        p, n_ = ray_to_axis(bvh_j, np.array([0.0, cy, z]), d, 0.5)
        if p is None:
            continue
        ps.append(p + n_ * (GEAR_GAP + 0.009))           # (over the straps it crosses)
        ns.append(n_)
    g.tube(np.array(ps), np.array(ns), 0.0035, UV["chain"])
    # --- the wrist bands over the gloves' cuff, the watch on the left wrist's back
    gl = bpy.data.objects["Outfit_shadow_Gloves"]
    gl_co = np.array([v.co[:] for v in gl.data.vertices])
    for side, sfx in ((1, "l"), (-1, "r")):
        el = np.array(arm.matrix_world @ arm.data.bones["lowerarm_" + sfx].head_local)
        hd = np.array(arm.matrix_world @ arm.data.bones["hand_" + sfx].head_local)
        ax = (hd - el) / np.linalg.norm(hd - el)                    # toward the hand
        mine = gl_co[side * gl_co[:, 0] > 0.3]
        t_cuff = float(((mine - hd) @ ax).min())                    # the glove's cuff (behind the wrist)
        e1 = np.cross(ax, np.array([0.0, 0.0, 1.0]))
        e1 /= np.linalg.norm(e1)
        e2 = np.cross(ax, e1)
        near = np.concatenate([mine, body_co[side * body_co[:, 0] > 0.3]])
        t_all = (near - hd) @ ax
        t0_, t1_ = t_cuff - 0.012, t_cuff + 0.016
        sel = near[(t_all > t0_ - 0.01) & (t_all < t1_ + 0.01)]
        rel = sel - hd
        rel = rel - np.outer(rel @ ax, ax)
        phi = np.arctan2(rel @ e2, rel @ e1)
        rr = np.linalg.norm(rel, axis=1)
        nbin = 32
        bi = np.floor((phi + np.pi) / (2 * np.pi) * nbin).astype(int) % nbin
        rad = np.zeros(nbin)
        np.maximum.at(rad, bi, rr)
        rad = np.maximum.reduce([np.roll(rad, k) for k in (-1, 0, 1)])
        rad = np.where(rad > 0, rad, rad.max())
        nseg = 16
        ph = np.linspace(-np.pi, np.pi, nseg, endpoint=False)
        rv = np.interp((ph + np.pi) / (2 * np.pi) * nbin - 0.5, np.arange(-1, nbin + 1),
                       np.concatenate([[rad[-1]], rad, [rad[0]]])) + GEAR_GAP
        rows = []
        for t in (t0_, t1_):
            c = hd + ax * t
            rows.append(c + (np.outer(np.cos(ph), e1) + np.outer(np.sin(ph), e2)) * rv[:, None])
        g.band(np.stack(rows), UV["band_" + sfx], UV["band_edge"])
        if side > 0:
            # the back of the hand: away from the palm (palm = axis x thumb-side, for the left hand)
            mid = np.array(arm.matrix_world @ arm.data.bones["middle_01_l"].head_local)
            idx = np.array(arm.matrix_world @ arm.data.bones["index_01_l"].head_local)
            pnk = np.array(arm.matrix_world @ arm.data.bones["pinky_01_l"].head_local)
            a_h = (mid - hd) / np.linalg.norm(mid - hd)
            palm = np.cross(a_h, (idx - pnk) / np.linalg.norm(idx - pnk))
            back = -palm - ax * float(-palm @ ax)
            back /= np.linalg.norm(back)
            ang_b = math.atan2(back @ e2, back @ e1)
            r_b = float(np.interp((ang_b + np.pi) / (2 * np.pi) * nbin - 0.5, np.arange(-1, nbin + 1),
                                  np.concatenate([[rad[-1]], rad, [rad[0]]]))) + GEAR_GAP
            across = np.cross(back, ax)
            g.box(hd + ax * (t0_ + t1_) * 0.5 + back * (r_b + 0.004), ax, across, back, (0.03, 0.026, 0.008),
                  UV["watch"], UV["watch_side"])
    gear = g.object("Outfit_wolf_Gear")
    gear["mhclo"] = ""
    print("wolf gear: %d tris (belt, buckle, %d straps, %d thigh straps, pocket, chain, wrist bands, watch)"
          % (tri_count(gear), len(WOLF_STRAPS), len(WOLF_THIGH_BANDS[0])))
    return gear


wolf_gear = make_wolf_gear()


def fill_hem_notches(ob, depth=0.003):
    """A top's hem (its longest open loop round the trunk) without notches: a hem point more than
    `depth` under both its neighbours along the hem is lifted to their mean height, and nothing of
    the top hangs under the hem at the back (a vertex under the hem points within 10 deg round the
    trunk is lifted to their height; SHADOW OPS' sweater: a scrap of its folded hem, a 1.3 cm tab at
    the middle of the back, hung over the pants)."""
    bm_ = bmesh.new()
    bm_.from_mesh(ob.data)
    bm_.verts.ensure_lookup_table()
    nxt = {}
    for e in bm_.edges:
        if e.is_boundary:
            a, b = e.verts[0].index, e.verts[1].index
            nxt.setdefault(a, []).append(b)
            nxt.setdefault(b, []).append(a)
    bm_.free()
    vs = ob.data.vertices
    seen, loops = set(), []
    for start in nxt:
        if start in seen:
            continue
        lp, prev, cur = [], None, start
        while cur is not None and cur not in seen:
            seen.add(cur)
            lp.append(cur)
            step = [n for n in nxt[cur] if n != prev and n not in seen]
            prev, cur = cur, (step[0] if step else None)
        loops.append(lp)
    trunk = [lp for lp in loops if len(lp) > 12 and abs(sum(vs[i].co.x for i in lp) / len(lp)) < 0.05
             and sum(vs[i].co.z for i in lp) / len(lp) < 1.1]
    hem = max(trunk, key=len)
    filled = 0
    for k, i in enumerate(hem):
        za, zb = vs[hem[k - 1]].co.z, vs[hem[(k + 1) % len(hem)]].co.z
        if vs[i].co.z < min(za, zb) - depth:
            vs[i].co.z = (za + zb) * 0.5
            filled += 1
    hco = np.array([vs[i].co[:] for i in hem])
    cx, cy = hco[:, 0].mean(), hco[:, 1].mean()
    h_ang = np.arctan2(hco[:, 0] - cx, hco[:, 1] - cy)
    on_hem = set(hem)
    hung = 0
    for v in vs:
        if v.index in on_hem or v.co.z > hco[:, 2].max() or v.co.y < cy:
            continue
        a = math.atan2(v.co.x - cx, v.co.y - cy)
        near = np.abs((h_ang - a + np.pi) % (2 * np.pi) - np.pi) < math.radians(10.0)
        if near.any() and v.co.z < hco[near, 2].min() - 0.002:
            v.co.z = float(hco[near, 2].min())
            hung += 1
    ob.data.update()
    print("fill_hem_notches %s: %d of %d hem points lifted, %d vertices under the hem lifted to it"
          % (ob.name, filled, len(hem), hung))


fill_hem_notches(bpy.data.objects["Outfit_shadow_Top"])

# --- tight tops: copy skin weights from the nearest body surface so they deform exactly with the
#     skin underneath (keeps the rest-pose clearance in every pose)
def transfer_weights_from_body(ob, max_dist=0.08, blend=None, src=None):
    """Skin weights of the nearest body surface, so the garment deforms exactly with the skin under
    it. blend=(z0, z1): only above z1 (rest pose, m); below z0 the garment keeps its own weights, in
    between a mix (the pants: their waist moves with the skin like the top over it, their legs with
    their own weights, like the boots under their cuffs); with z0 > z1 the other way round (only
    below z1). A vertex with no skin within max_dist keeps its own weights. src: another mesh to take
    them from instead of the body."""
    src = src or body
    bvh_b = BVHTree.FromObject(src, bpy.context.evaluated_depsgraph_get())
    bgn = {g.index: g.name for g in src.vertex_groups if g.name in BONES}
    bw = [dict() for _ in src.data.vertices]
    for v in src.data.vertices:
        for g in v.groups:
            if g.group in bgn and g.weight > 1e-4:
                bw[v.index][bgn[g.group]] = g.weight
    ogn = {g.index: g.name for g in ob.vertex_groups if g.name in BONES}
    newval = {}
    for v in ob.data.vertices:
        s_ = 1.0
        if blend is not None:
            s_ = float(smooth01((v.co.z - blend[0]) / (blend[1] - blend[0])))
            if s_ <= 0.0:
                continue
        loc, nrm_, fidx, dist = bvh_b.find_nearest(v.co, max_dist)
        if loc is None:
            continue
        poly = src.data.polygons[fidx]
        acc = {}
        tw = 0.0
        for vi in poly.vertices:
            w = 1.0 / max(1e-4, (src.data.vertices[vi].co - loc).length)
            tw += w
            for n, x in bw[vi].items():
                acc[n] = acc.get(n, 0.0) + x * w
        ws = {n: s_ * x / tw for n, x in acc.items()}
        if s_ < 1.0:
            own = {ogn[g.group]: g.weight for g in v.groups if g.group in ogn and g.weight > 1e-5}
            tot = sum(own.values()) or 1.0
            for n, x in own.items():
                ws[n] = ws.get(n, 0.0) + (1.0 - s_) * x / tot
        newval[v.index] = ws
    names = set(n for ws in newval.values() for n in ws)
    for vi in newval:
        for g in ob.vertex_groups:
            if g.name in BONES:
                g.remove([vi])
    for vi, ws in newval.items():
        for n, x in ws.items():
            g = ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
            g.add([vi], x, 'REPLACE')
    print("transfer_weights_from_body %s (from %s): %d verts (%d bones)" % (ob.name, src.name, len(newval), len(names)))


for nm in ["Outfit_default_Top", "Outfit_desert_Shirt", "Outfit_shadow_Top", "Outfit_wolf_Tee", "Outfit_wolf_Jacket",
           "Outfit_wolf_Gear", "Outfit_wolf_Mask"]:
    transfer_weights_from_body(bpy.data.objects[nm])
# the pants under those tops: the waist (under the top's hem) moves with the skin like the top, so
# the waistband never comes out through the hem when the body bends (crouch, run, lean)
for nm in ["Outfit_default_Shorts", "Outfit_desert_Pants", "Outfit_shadow_Pants", "Outfit_wolf_Joggers"]:
    transfer_weights_from_body(bpy.data.objects[nm], blend=(knee_z + 0.05, knee_z + 0.2))
# NIGHT ALPHA's cuffs gathered on the high-tops move with the shafts under them (WJ_GATHER: fully over
# the rib, easing back to the joggers' own weights by the gathers' top)
transfer_weights_from_body(jog, max_dist=0.03, blend=(CUFF_Z + WJ_GATHER[2], CUFF_Z + WJ_GATHER[1]), src=boots)

# triangulate nothing; limit/normalise weights everywhere
for ob in [body] + others + [wolf_gear, wolf_mask]:
    limit_normalize(ob)

# ----------------------------------------------------------------------------- the hair
# "locks": made here on the finished head (make_hair.py: every vertex on the head bone, its own
# texture, the fade painted below); "proxy": the MakeHuman hair stage A fitted.
import make_hair as MHAIR  # noqa: E402
bco = world_co(body)
hair_frame = MHAIR.HeadFrame.from_head(bco, float(world_co(bpy.data.objects["Eyes"])[:, 2].mean()))
print("hair %s, head centre %s" % (CFG.HAIR, np.round(hair_frame.c, 4)))
if CFG.HAIR == "proxy":
    hair = bpy.data.objects["Hair_Default"]
else:
    hair = MHAIR.build(bpy, body, hair_frame)

# ----------------------------------------------------------------------------- skin texture + scalp
skin, ref = TX.grade_skin(CFG.SKIN_SRC)
H, W = skin.shape[:2]
print("skin ref colour", ref)

bme = body.data
bme.update()
nrm = np.empty(len(bme.vertices) * 3)
bme.vertices.foreach_get("normal", nrm)
nrm = nrm.reshape(-1, 3)
head_z = (arm.matrix_world @ arm.data.bones["head"].head_local).z
covered = np.zeros(len(bco))
if CFG.HAIR == "proxy":
    # under the hair cards: skin points whose normal meets the hair within 6 cm
    hair_bvh = BVHTree.FromObject(hair, bpy.context.evaluated_depsgraph_get())
    for i in np.where(bco[:, 2] > head_z)[0]:
        o = Vector(bco[i]) - Vector(nrm[i]) * 0.002
        hit = hair_bvh.ray_cast(o, Vector(nrm[i]), 0.06)
        if hit[0] is not None:
            covered[i] = 1.0
uv = bme.uv_layers.active.data
from PIL import ImageFilter
if CFG.HAIR == "proxy":
    mask_im = Image.new("L", (W, H), 0)
    dr = ImageDraw.Draw(mask_im)
    for p in bme.polygons:
        vals = [covered[bme.loops[li].vertex_index] for li in p.loop_indices]
        val = sum(vals) / len(vals)
        if val <= 0:
            continue
        pts = [(uv[li].uv[0] * W, (1 - uv[li].uv[1]) * H) for li in p.loop_indices]
        dr.polygon(pts, fill=int(val * 255))
    mask = np.asarray(mask_im.filter(ImageFilter.GaussianBlur(22))).astype(np.float32) / 255.0
    mask = np.clip((mask - 0.25) / 0.5, 0, 1)
    mask = mask * mask * (3 - 2 * mask)   # smoothstep -> soft, clean hairline
else:
    # the mask worked out for every texel of the head's faces (from its point on the skin, the
    # faces' corners interpolated): a crisp hairline whatever the mesh's density; grown past the UV
    # islands' edges (no light seam where the texture is filtered across one), lightly softened
    tris_uv, tris_pos = [], []
    for p in bme.polygons:
        vis = [bme.loops[li].vertex_index for li in p.loop_indices]
        if bco[vis, 2].max() < head_z - 0.1:
            continue
        lis = list(p.loop_indices)
        for k in range(1, len(lis) - 1):
            tri = (lis[0], lis[k], lis[k + 1])
            tris_uv.append([tuple(uv[li].uv) for li in tri])
            tris_pos.append([bco[bme.loops[li].vertex_index] for li in tri])
    pos, cov = TX.raster_uv(tris_uv, tris_pos, W, H, channels=3)
    img = np.zeros((H, W), dtype=np.float32)
    img[cov] = MHAIR.scalp_mask(pos[cov], hair_frame)
    covered = MHAIR.scalp_mask(bco, hair_frame)
    img = TX.extend(img, cov)
    mask = TX.soften(img, 1.0)
if CFG.HAIR == "proxy":
    skin = TX.paint_scalp(skin, mask)
else:
    skin = TX.paint_scalp(skin, mask, color=MHAIR.SCALP_COLOR, strength=1.0)
print("scalp verts covered", round(float(covered.sum()), 1))

# ----------------------------------------------------------------------------- body split
# store original (full body) vertex normals
full_normals = nrm.copy()
oi = bme.attributes.new("orig_idx", 'INT', 'POINT')
oi.data.foreach_set("value", np.arange(len(bme.vertices), dtype=np.int32))

gnames = {g.index: g.name for g in body.vertex_groups}
part_names = CFG.BODY_PARTS
pidx = {n: i for i, n in enumerate(part_names)}
vpart = np.zeros((len(bme.vertices), len(part_names)))
for v in bme.vertices:
    for g in v.groups:
        if gnames[g.group] in BONES:
            vpart[v.index, pidx[CFG.part_for_bone(gnames[g.group])]] += g.weight
fpart = np.zeros(len(bme.polygons), dtype=np.int32)
fscore = np.zeros((len(bme.polygons), len(part_names)))
for p in bme.polygons:
    s = vpart[list(p.vertices)].sum(axis=0)
    fscore[p.index] = s
    fpart[p.index] = int(np.argmax(s))
# majority smoothing over edge-adjacent faces (removes jagged islands)
edge_faces = {}
for p in bme.polygons:
    for ek in p.edge_keys:
        edge_faces.setdefault(ek, []).append(p.index)
nbrs = [[] for _ in bme.polygons]
for fl in edge_faces.values():
    if len(fl) == 2:
        a, b = fl
        nbrs[a].append(b)
        nbrs[b].append(a)
for it in range(3):
    newp = fpart.copy()
    for f in range(len(fpart)):
        if not nbrs[f]:
            continue
        cnt = np.bincount(fpart[nbrs[f]], minlength=len(part_names))
        best = int(np.argmax(cnt))
        if best != fpart[f] and cnt[best] > len(nbrs[f]) / 2 and fscore[f, best] > 0.05:
            newp[f] = best
    fpart = newp
# the neck under the collars (1.14): an outfit that hides the torso part (SHADOW OPS, ROYAL GOLD)
# showed the sky between its collar and the head part's lowest edge, which the split puts up to
# 1.548 m at the back of the neck (over SHADOW OPS' crew neck there). The torso part's faces round
# the neck (every vertex over NECK_RING[0] m and within NECK_RING[1] m of the neck's axis through
# neck_01's head) go to the head part: a ring of skin under those collars (the head part's lowest
# edge at least 3 mm under each collar's top, tests/hero_body_unit.gd), which every other outfit
# shows as before, with the torso. The ring's faces keep the body's skin (M_Skin_Body).
NECK_RING = (1.47, 0.09)
neck_c = arm.matrix_world @ arm.data.bones["neck_01"].head_local
n_ring = 0
for p in bme.polygons:
    if fpart[p.index] == pidx["Body_Torso"] and all(
            bme.vertices[i].co.z > NECK_RING[0]
            and math.hypot(bme.vertices[i].co.x - neck_c.x, bme.vertices[i].co.y - neck_c.y) < NECK_RING[1]
            for i in p.vertices):
        fpart[p.index] = pidx["Body_Head"]
        n_ring += 1
print("neck ring: %d faces of the torso part round the neck go to the head part" % n_ring)
print("faces per part", {part_names[i]: int((fpart == i).sum()) for i in range(len(part_names))})

parts = {}
for i, pname in enumerate(part_names):
    ob = body.copy()
    ob.data = body.data.copy()
    ob.name = pname
    ob.data.name = pname
    bpy.context.scene.collection.objects.link(ob)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if fpart[f.index] != i], context='FACES')
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS')
    bm.to_mesh(ob.data)
    bm.free()
    m2 = ob.data
    idx = np.empty(len(m2.vertices), dtype=np.int32)
    m2.attributes["orig_idx"].data.foreach_get("value", idx)
    m2.normals_split_custom_set_from_vertices([Vector(full_normals[j]) for j in idx])
    m2.attributes.remove(m2.attributes["orig_idx"])
    parts[pname] = ob
bpy.data.objects.remove(body, do_unlink=True)

# ----------------------------------------------------------------------------- materials


def make_mat(name, tex=None, color=(1, 1, 1, 1), alpha=False, rough=0.8, metal=0.0, double=False, spec=0.5):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    p = nt.nodes.new("ShaderNodeBsdfPrincipled")
    p.location = (-300, 0)
    out.location = (100, 0)
    nt.links.new(p.outputs[0], out.inputs[0])
    p.inputs["Base Color"].default_value = color
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if "Specular IOR Level" in p.inputs:
        p.inputs["Specular IOR Level"].default_value = spec
    if tex:
        img = bpy.data.images.load(tex, check_existing=True)
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = img
        t.location = (-700, 0)
        nt.links.new(t.outputs["Color"], p.inputs["Base Color"])
        if alpha:
            mth = nt.nodes.new("ShaderNodeMath")
            mth.operation = 'GREATER_THAN'
            mth.inputs[1].default_value = 0.5
            mth.location = (-480, -200)
            nt.links.new(t.outputs["Alpha"], mth.inputs[0])
            nt.links.new(mth.outputs[0], p.inputs["Alpha"])
    mat.use_backface_culling = not double
    try:
        mat.surface_render_method = 'DITHERED'
    except Exception:
        pass
    return mat


def set_mat(ob, mat):
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    for p in ob.data.polygons:
        p.material_index = 0


# skin: body atlas 1024 + head crop
skin_body_path = TX.save(skin, "skin_body", 1024, quality=90)
M_SKIN = make_mat("M_Skin_Body", skin_body_path, rough=0.55, spec=0.45)
for pname, ob in parts.items():
    set_mat(ob, M_SKIN)

head = parts["Body_Head"]
hm = head.data
huv = hm.uv_layers.active.data
head_faces = []
for p in hm.polygons:
    c = sum((huv[li].uv[0] for li in p.loop_indices)) / p.loop_total
    if c > 0.55:
        head_faces.append(p.index)
us = [huv[li].uv[0] for f in head_faces for li in hm.polygons[f].loop_indices]
vs = [huv[li].uv[1] for f in head_faces for li in hm.polygons[f].loop_indices]
u0, u1, v0, v1 = min(us) - 0.004, max(us) + 0.004, min(vs) - 0.004, max(vs) + 0.004
u0, v0 = max(0.0, u0), max(0.0, v0)
u1, v1 = min(1.0, u1), min(1.0, v1)
print("head uv box", u0, u1, v0, v1)
x0, x1 = int(u0 * W), int(math.ceil(u1 * W))
y0, y1 = int((1 - v1) * H), int(math.ceil((1 - v0) * H))
crop = skin[y0:y1, x0:x1]
skin_head_path = TX.save(crop, "skin_head", 1024, quality=92)
# exact UV box of the crop in pixel units
cu0, cu1 = x0 / W, x1 / W
cv0, cv1 = 1 - y1 / H, 1 - y0 / H
M_HEAD = make_mat("M_Skin_Head", skin_head_path, rough=0.5, spec=0.45)
hm.materials.append(M_HEAD)
done = set()
for f in head_faces:
    p = hm.polygons[f]
    p.material_index = 1
    for li in p.loop_indices:
        if li in done:
            continue
        done.add(li)
        u, v = huv[li].uv
        huv[li].uv = ((u - cu0) / (cu1 - cu0), (v - cv0) / (cv1 - cv0))
# loops shared between head-island faces and others are not possible (UVs are per loop), fine.

# eyes / brows / lashes / hair
eyes = bpy.data.objects["Eyes"]
eye_tex = TX.load_rgba(CFG.EYE_TEXTURE)
eye_tex[..., 3] = 1.0
# dark eyes: the reddish-brown irises (and the pupils in them) a deep, near-black brown
iris = TX.soften(TX.hue_mask(eye_tex, 345, 45, sat_min=0.3, val_min=0.04), 1.5)
dark = eye_tex[..., :3] * np.array([0.42, 0.40, 0.40])
eye_tex[..., :3] = eye_tex[..., :3] * (1 - iris[..., None]) + dark * iris[..., None]
set_mat(eyes, make_mat("M_Eyes", TX.save(eye_tex, "eyes", 512, quality=92), rough=0.15, spec=0.6))


def mhmat_textures(mhclo_path):
    d = os.path.dirname(mhclo_path)
    mat = None
    for line in open(mhclo_path, errors="ignore"):
        if line.startswith("material "):
            mat = os.path.join(d, line.split(None, 1)[1].strip())
    tex = {}
    if mat and os.path.exists(mat):
        md = os.path.dirname(mat)
        for line in open(mat, errors="ignore"):
            parts_ = line.strip().split(None, 1)
            if len(parts_) == 2 and parts_[0] in ("diffuseTexture", "normalmapTexture"):
                tex[parts_[0]] = os.path.join(md, parts_[1].strip())
    return tex


brow = bpy.data.objects["Eyebrows"]
t = mhmat_textures(CFG.BODYPARTS["Eyebrows"])["diffuseTexture"]
a = TX.load_rgba(t)
# thick, full brows: the strands' alpha spread a few pixels up and down and softened (the game's
# alpha scissor keeps a full brow, near and in the small mip levels far off), the strands' own edge
# kept; dense strands near-black, the gaps between them dark brown
al = a[..., 3].copy()
thick = al.copy()
for dy in range(-6, 7):
    thick = np.maximum(thick, np.roll(al, dy, axis=0) * (1.0 - abs(dy) / 8.0))
a[..., 3] = np.clip(np.maximum(al * 1.6, TX.soften(thick, 2.5) * 2.0), 0, 1)
dens = np.clip(al * 1.4, 0, 1)[..., None]
a[..., :3] = np.array([0.17, 0.115, 0.085]) * (1 - dens) + np.array([0.035, 0.027, 0.022]) * dens
set_mat(brow, make_mat("M_Eyebrows", TX.save(a, "eyebrows", 256, alpha=True), alpha=True, rough=0.9, double=True))

lash = bpy.data.objects["Eyelashes"]
t = mhmat_textures(CFG.BODYPARTS["Eyelashes"])["diffuseTexture"]
a = TX.load_rgba(t)
a[..., :3] = np.array([0.03, 0.025, 0.02])
set_mat(lash, make_mat("M_Eyelashes", TX.save(a, "eyelashes", 256, alpha=True), alpha=True, rough=0.9, double=True))

if CFG.HAIR == "proxy":
    t = mhmat_textures(CFG.BODYPARTS["Hair"])["diffuseTexture"]
    a = TX.load_rgba(t)
    lum = TX.luminance(a[..., :3])
    lum = lum / max(np.percentile(lum[a[..., 3] > 0.5], 90), 1e-3)
    base = np.array([0.055, 0.04, 0.03])
    a[..., :3] = np.clip(base[None, None, :] * (0.55 + 0.9 * lum[..., None]), 0, 1)
    set_mat(hair, make_mat("M_Hair", TX.save(a, "hair", 512, alpha=True), alpha=True, rough=0.6, double=True, spec=0.35))
else:
    # the sculpted mass: opaque and one-sided (a shell over the skin, its edge just off it all round)
    set_mat(hair, make_mat("M_Hair", TX.save(MHAIR.strand_texture(), "hair", 512, quality=92), rough=0.8, spec=0.2))

# ----------------------------------------------------------------------------- NIGHT ALPHA's UV atlases
# One texture for the jacket and the hood (the hood's islands at WOLF_HOOD_UV_SCALE of the jacket's
# texel density); the tee alone, its front between the open jacket's edges with WOLF_TEE_FRONT_UV
# times the density of the rest (only a band of its back shows, under the jacket's hem). The islands
# are first scaled to one texel density (their 3D area), then packed.
WOLF_HOOD_UV_SCALE = 0.75
WOLF_TEE_FRONT_UV = 1.6


def uv_island_faces(me_):
    """A mesh's UV islands: lists of polygon indices (faces joined across an edge whose two ends have
    the same UVs on both sides)."""
    uvl = me_.uv_layers.active.data
    parent = list(range(len(me_.polygons)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    seen = {}
    for p in me_.polygons:
        li = list(p.loop_indices)
        for k in range(len(li)):
            l0, l1 = li[k], li[(k + 1) % len(li)]
            v0, v1 = me_.loops[l0].vertex_index, me_.loops[l1].vertex_index
            u0 = tuple(round(c, 5) for c in uvl[l0].uv)
            u1 = tuple(round(c, 5) for c in uvl[l1].uv)
            key = (min(v0, v1), max(v0, v1), (u0, u1) if v0 < v1 else (u1, u0))
            if key in seen:
                parent[find(p.index)] = find(seen[key])
            else:
                seen[key] = p.index
    groups = {}
    for p in me_.polygons:
        groups.setdefault(find(p.index), []).append(p.index)
    return list(groups.values())


def scale_islands(ob, factor):
    """Scales each UV island of ob about its centre by factor(the island's mean rest position)."""
    me_ = ob.data
    uvl = me_.uv_layers.active.data
    for faces in uv_island_faces(me_):
        loops = [li for fi in faces for li in me_.polygons[fi].loop_indices]
        k = factor(np.mean([me_.vertices[me_.loops[li].vertex_index].co[:] for li in loops], axis=0))
        uv = np.array([uvl[li].uv[:] for li in loops])
        c = uv.mean(0)
        for li, t in zip(loops, uv):
            uvl[li].uv = tuple(c + (t - c) * k)


def pack_atlas(obs, factors, margin):
    """Packs the UV islands of obs together into the 0..1 square at one texel density (then each
    object's islands scaled by factors[name](island centre)), rotating them to fit."""
    for o in bpy.data.objects:
        if o.name in bpy.context.view_layer.objects:
            o.select_set(False)
    for o in obs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.context.scene.tool_settings.use_uv_select_sync = True
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode='OBJECT')
    for o in obs:
        if o.name in factors:
            scale_islands(o, factors[o.name])
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin=margin)
    bpy.ops.object.mode_set(mode='OBJECT')
    for o in obs:
        o.select_set(False)
        uv = np.array([d.uv[:] for d in o.data.uv_layers.active.data])
        assert uv.min() >= -1e-4 and uv.max() <= 1 + 1e-4, o.name
    print("pack_atlas %s" % ", ".join(o.name for o in obs))


pack_atlas([wj, hood], {hood.name: lambda c: WOLF_HOOD_UV_SCALE}, 0.006)
pack_atlas([wt], {wt.name: lambda c: WOLF_TEE_FRONT_UV if c[1] < 0.0 else 1.0}, 0.008)

# ----------------------------------------------------------------------------- clothes materials
import recolor  # noqa: E402  (bundle specific recolour recipes)
for ob in [o for o in bpy.data.objects if o.name.startswith("Outfit_")]:
    texs = mhmat_textures(ob["mhclo"]) if ob.get("mhclo") else {}      # (NIGHT ALPHA's gear has none)
    spec_ = recolor.recipe(ob.name, texs)
    mat = make_mat("M_" + ob.name[len("Outfit_"):], spec_.get("tex"), color=spec_.get("color", (1, 1, 1, 1)),
                   rough=spec_.get("rough", 0.8), metal=spec_.get("metal", 0.0), double=True)   # garments: double-sided
    set_mat(ob, mat)

# ----------------------------------------------------------------------------- re-attach to armature
for ob in [o for o in bpy.data.objects if o.type == 'MESH']:
    ob.parent = arm
    ob.matrix_parent_inverse = arm.matrix_world.inverted()
    m = ob.modifiers.new("Armature", 'ARMATURE')
    m.object = arm
    # any vertex without weights -> bind to head (face parts) or nearest bone heuristic
    unweighted = [v.index for v in ob.data.vertices if len(v.groups) == 0]
    if unweighted:
        print("WARNING unweighted verts", ob.name, len(unweighted))
        gname = "head" if ob.name in ("Eyes", "Eyebrows", "Eyelashes", "Hair_Default", "Body_Head") else "pelvis"
        g = ob.vertex_groups.get(gname) or ob.vertex_groups.new(name=gname)
        g.add(unweighted, 1.0, 'REPLACE')

# ----------------------------------------------------------------------------- coverage per bundle
deps = bpy.context.evaluated_depsgraph_get()
coverage = {}
for bid, disp, plist in CFG.BUNDLES:
    obs = [bpy.data.objects["Outfit_%s_%s" % (bid, p)] for p, _ in plist]
    # merged BVH of the bundle (rest pose, world space)
    verts, polys = [], []
    for o in obs:
        co = world_co(o)
        off = len(verts)
        verts.extend([tuple(c) for c in co])
        polys.extend([tuple(off + i for i in p.vertices) for p in o.data.polygons])
    bvh = BVHTree.FromPolygons(verts, polys)
    cov = {}
    dgroups = set()
    for p_, path_ in plist:
        if bid == "default" and p_ == "Shorts":
            continue   # pants were cut into shorts: their delete group no longer applies
        dgroups.add("Delete." + os.path.basename(path_).replace(".mhclo", "").replace(" ", "_"))
    for pname, ob in parts.items():
        gi = [g.index for g in ob.vertex_groups if g.name in dgroups]
        nin = 0
        for v in ob.data.vertices:
            if any(g.group in gi and g.weight > 0.5 for g in v.groups):
                nin += 1
        cov[pname + "#del"] = nin / max(1, len(ob.data.vertices))
    for pname, ob in list(parts.items()) + [("Hair_Default", hair)]:
        co = world_co(ob)
        m2 = ob.data
        nn = np.empty(len(m2.vertices) * 3)
        m2.vertices.foreach_get("normal", nn)
        nn = nn.reshape(-1, 3)
        hits = 0
        for i in range(len(co)):
            n = Vector(nn[i])
            o = Vector(co[i]) - n * 0.003
            h = bvh.ray_cast(o, n, 0.09)
            if h[0] is not None:
                hits += 1
        cov[pname] = hits / max(1, len(co))
    coverage[bid] = cov
    print(bid, {k: round(v, 3) for k, v in cov.items()})
with open(os.path.join(CFG.WORK, "coverage.json"), "w") as f:
    json.dump(coverage, f, indent=1)
for ob in parts.values():
    for g in list(ob.vertex_groups):
        if g.name.startswith("Delete."):
            ob.vertex_groups.remove(g)

# report
tot = {o.name: tri_count(o) for o in bpy.data.objects if o.type == 'MESH'}
print("TRIS", json.dumps(tot, indent=0))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(CFG.WORK, "stage_b.blend"))
print("STAGE B DONE %.1fs" % (time.time() - t0))
