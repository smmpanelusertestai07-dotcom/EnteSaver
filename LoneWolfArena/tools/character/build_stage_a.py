"""Stage A: build the MPFB humans (macros tuned to the target height) and their game_engine rigs:
 - the GAMEPLAY body (char_config.RIG_MACRO / RIG_TARGETS): only its rig is kept, "Armature", the
   skeleton the game has always had (hit zones, camera, aim and every animation follow it);
 - the VISIBLE body (char_config.MACRO / EXTRA_TARGETS) with its own rig "Armature_Body", its
   eyes/eyebrows/eyelashes (the MakeHuman hair too when char_config.HAIR is "proxy") and every
   outfit piece of every bundle, all fitted and weighted by MPFB (stage B moves them all onto
   "Armature" and makes the hair).
Saves WORK/stage_a.blend."""
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import numpy as np
import mpfb_boot
import char_config as CFG

t0 = time.time()
S = mpfb_boot.boot(verbose=True)
os.makedirs(CFG.WORK, exist_ok=True)


def clear_scene():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.armatures, bpy.data.materials, bpy.data.images):
        for item in list(coll):
            if item.users == 0:
                coll.remove(item)


def body_height(bm):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = bm.evaluated_get(dg)
    me = ev.to_mesh()
    co = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    ev.to_mesh_clear()
    co = co.reshape(-1, 3)
    return co[:, 2].max() - co[:, 2].min()


def make_human(height_macro, macro_cfg, targets):
    macro = dict(macro_cfg)
    macro["race"] = dict(macro_cfg["race"])
    macro["height"] = height_macro
    bm = S.HumanService.create_human(mask_helpers=True, detailed_helpers=True, extra_vertex_groups=True,
                                     feet_on_ground=True, scale=0.1, macro_detail_dict=macro)
    for rel, w in targets:
        full = S.LocationService.get_mpfb_data(os.path.join("targets", rel + ".target.gz"))
        S.TargetService.load_target(bm, full, weight=w)
    return bm


def solve_height(macro_cfg, targets, label):
    """Secant search on the height macro to hit TARGET_HEIGHT; returns the human and its macro."""
    h_lo, h_hi = 0.3, 0.7
    vals = {}
    for h in (h_lo, h_hi):
        bm = make_human(h, macro_cfg, targets)
        vals[h] = body_height(bm)
        bpy.data.objects.remove(bm, do_unlink=True)
    h = h_lo + (CFG.TARGET_HEIGHT - vals[h_lo]) * (h_hi - h_lo) / (vals[h_hi] - vals[h_lo])
    for it in range(8):
        bm = make_human(h, macro_cfg, targets)
        cur = body_height(bm)
        print("%s: height macro %.4f -> %.4f m" % (label, h, cur))
        if abs(cur - CFG.TARGET_HEIGHT) < 0.003 or it == 7:
            break
        bpy.data.objects.remove(bm, do_unlink=True)
        vals[h] = cur
        ks = sorted(vals.keys(), key=lambda k: abs(vals[k] - CFG.TARGET_HEIGHT))[:2]
        a, b = ks
        h = a + (CFG.TARGET_HEIGHT - vals[a]) * (b - a) / (vals[b] - vals[a])
    print("%s: final height macro %s height %s" % (label, h, body_height(bm)))
    return bm, h


clear_scene()
# --- the gameplay skeleton: the 1.12 / 1.13 build's rig; its body is not kept
rig_body, RIG_HEIGHT_MACRO = solve_height(CFG.RIG_MACRO, CFG.RIG_TARGETS, "gameplay body")
rig = S.HumanService.add_builtin_rig(rig_body, "game_engine", import_weights=True)
rig.name = "Armature"
rig.data.name = "Armature"
print("gameplay rig bones", len(rig.data.bones))
bpy.data.objects.remove(rig_body, do_unlink=True)

# --- the visible body, with a rig of its own that MPFB fits and weights everything with
bm, HEIGHT_MACRO = solve_height(CFG.MACRO, CFG.EXTRA_TARGETS, "visible body")
bm.name = "Human"
basemesh = bm
body_rig = S.HumanService.add_builtin_rig(basemesh, "game_engine", import_weights=True)
body_rig.name = "Armature_Body"
body_rig.data.name = "Armature_Body"
assert rig.name == "Armature", rig.name

# --- bodyparts
names = {"Eyes": "Eyes", "Eyebrows": "Eyebrows", "Eyelashes": "Eyelashes", "Hair": "Hair_Default"}
for atype, path in CFG.BODYPARTS.items():
    if atype == "Hair" and CFG.HAIR != "proxy":
        continue                # stage B makes the hair (make_hair.py)
    ob = S.HumanService.add_mhclo_asset(path, basemesh, asset_type=atype, subdiv_levels=0, material_type="MAKESKIN")
    ob.name = names[atype]
    ob.data.name = ob.name      # the mesh keeps our name, not the upstream asset's (it ships in the GLB)
    ob["mhclo"] = path
    print("added", ob.name, len(ob.data.polygons))

# --- clothes for every bundle
for bid, disp, parts in CFG.BUNDLES:
    for part, path in parts:
        ob = S.HumanService.add_mhclo_asset(path, basemesh, asset_type="Clothes", subdiv_levels=0, material_type="MAKESKIN")
        ob.name = "Outfit_%s_%s" % (bid, part)
        ob.data.name = ob.name
        ob["mhclo"] = path
        ob["bundle"] = bid
        ob["part"] = part
        print("added", ob.name, len(ob.data.polygons), "faces")

# remove the delete-group mask modifiers from the body (game toggles body parts instead)
for m in list(basemesh.modifiers):
    if m.type == 'MASK' and m.name != "Hide helpers":
        basemesh.modifiers.remove(m)

basemesh["height_macro"] = HEIGHT_MACRO
basemesh["rig_height_macro"] = RIG_HEIGHT_MACRO
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(CFG.WORK, "stage_a.blend"))
print("STAGE A DONE in %.1fs" % (time.time() - t0))
