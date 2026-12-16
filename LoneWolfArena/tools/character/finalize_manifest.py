"""Merge export info + validation into assets/character/manifest.json (pure python)."""
import os
import sys
import json

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import char_config as CFG

m = json.load(open(os.path.join(CFG.WORK, "manifest_partial.json")))
v = json.load(open(os.path.join(CFG.WORK, "validation.json")))

# triangle counts as re-imported from the GLB
for mesh in m["meshes"]:
    if mesh["name"] in v["meshes"]:
        mesh["triangles"] = v["meshes"][mesh["name"]]["triangles"]
tri = {x["name"]: x["triangles"] for x in m["meshes"]}
base = sum(t for n, t in tri.items() if n.startswith("Body_") or n in ("Eyes", "Eyebrows", "Eyelashes", "Hair_Default"))
for b in m["bundles"]:
    b["outfit_triangles"] = sum(tri[n] for n in b["meshes"])
    b["total_triangles_with_full_body_hair"] = base + b["outfit_triangles"]
    b["visible_triangles_when_hide_applied"] = base + b["outfit_triangles"] - sum(tri.get(h, 0) for h in b["hide"])
m["triangles_body_head_hair_face"] = base
m["glb_size_mb"] = v["size_mb"]
m["textures"] = v["textures"]
m["validation"] = {"bone_count": v["bone_count"], "skins": v["skins"], "skin_joints": v["skin_joints"],
                   "animations_reimported_frame_ranges_at_30fps": v["animations"],
                   "gltf_animation_durations_s": {a["name"]: a["duration_s"] for a in v["gltf_animations"]},
                   "meshes_with_morph_targets": v["gltf_meshes_with_morphs"],
                   "materials": v["materials"]}
m["notes"] = [
    "Built with MPFB 2.0.18 (MakeHuman) inside Blender 5.0.1 from two bodies of the same height (1.78 m, height macro "
    "solved numerically). The GAMEPLAY skeleton is fitted to the 1.12 / 1.13 build (char_config.RIG_MACRO: male, age 25, "
    "muscle 0.78, weight 0.54, proportions 0.9, race mix caucasian 0.5 / asian 0.3 / african 0.2, face and torso "
    "targets). The body players see (1.14, char_config.MACRO) is slim-athletic: muscle 0.70, weight 0.32, proportions "
    "1.0, a narrower waist, a slimmer neck, a less square jaw. It and every outfit are fitted with its own MPFB rig, then "
    "moved onto the gameplay skeleton by linear-blend skinning (build_stage_b.remap_to_rig: the joints differ by 1.2 cm "
    "at most, at the hands), so the bones, the hit zones, the camera, the aim and every clip are bit-identical to 1.13's "
    "(tests/hero_body_unit.gd checks the bones and the gameplay clips). Skin = MakeHuman young_caucasian_male texture "
    "graded to a warm light brown (textures.SKIN_TARGET).",
    "Licences: the base mesh and its targets (MPFB 2.0.18), the skin young_caucasian_male and the eyes (high-poly, with "
    "brown_eye.png) are MakeHuman system assets, CC0 1.0, as are the clothes, eyebrows and eyelashes from the MakeHuman "
    "system assets and asset packs (the game's credits: scripts/licences.gd).",
    "Face (1.14): eyebrow004 (MakeHuman system assets, CC0), thickened and darkened in stage B; the irises darkened to a "
    "near-black brown. The lobby lights the face with a narrow, shadowless spot (Lobby.face_light).",
    "Hair (1.14): our own sculpted mass, made by tools/character/make_hair.py (procedural and seeded, no external input): "
    "a quiff swept up and to his right, chunky clumps with a strand texture and a warm highlight, opaque and single-sided, "
    "every vertex on the head bone, its crown at most FIT_END_M past the head hit zone along the head's up "
    "(tests/head_share_check.gd's rule; make_hair.MAX_Z builds it under that, tests/hero_body_unit.gd checks it). "
    "LW_HAIR=proxy builds the "
    "MakeHuman hair culturalibre_hair_05 (CC-0, author culturalibre) instead; 1.12 / 1.13 wore culturalibre_hair_02.",
    "Rig = MPFB 'game_engine' (53 deform bones incl. fingers). MPFB names its root bone 'Root'; it was renamed to 'root'.",
    "Body was decimated from 26.8k to ~19.5k triangles with per-region budgets (head 6.9k, hands 3.9k, feet 1k), then split "
    "by dominant bone weight into 8 parts. Seam vertices are duplicated with identical skin weights and the unsplit body's "
    "normals are stored as custom normals, so the parts are watertight and seamless when all are shown.",
    "Body_Head uses its own 453x1024 crop of the 2048 source skin atlas (material M_Skin_Head) for a sharper face; the rest "
    "of the body uses M_Skin_Body (1024). The scalp is painted with the hair's near-black brown, under the hair and as a "
    "short fade down the sides and the nape (make_hair.scalp_mask, worked out per texel), so the head reads as short "
    "faded hair where Hair_Default is hidden.",
    "Hair_Default is hidden in DESERT FOX (cap) and SHADOW OPS (helmet): the quiff would come through the cap / helmet "
    "crown; the painted fade shows under them.",
    "Body_Feet is hidden in every bundle (all have footwear; footwear soles were lifted 3-26 mm so they sit on Z=0). "
    "Bundle 'hide' lists only contain parts fully enclosed by that outfit (ray-cast coverage + MakeHuman delete groups + "
    "visual checks), so applying them never opens a hole; parts not listed may be partially covered and stay visible.",
    "Clothes: ROOKIE = elvs crude t-shirt (flat white), toigo wool pants cut 7.5 cm above the knee into charcoal shorts "
    "(no male shorts in the packs; MakeHuman jeans shorts are hot-pants), shoes05 white sneakers. DESERT FOX = namuhekam "
    "polo (khaki), cortu cargo pants (olive, subdivided once), toigo ankle boots (brown), toigo baseball cap re-coloured "
    "plain tan (original print removed). NEON STRIKER = male_casualsuit05 jacket+shirt+jeans re-coloured black jacket / "
    "cyan striped shirt / dark jeans, shoes05 with cyan accents, medical mouth mask re-coloured black with cyan edges and "
    "tightened to the face. SHADOW OPS = fisherman sweater (black), cargo pants (black), shoes03 boots (black), M1 helmet "
    "(dense camouflage-net shell removed, shell deepened, matte black), toigo short gloves (black). ROYAL GOLD = galactic "
    "warrior uniform re-coloured white with gold panels, shoes01 re-coloured gold (metallic 0.6).",
    "Layered garments were de-intersected in the rest pose (outer layers pushed outside inner layers / skin). Trousers "
    "under a top are cut 2.5 cm above the top's hem (their waistband and belt loops never come through it); the DESERT "
    "FOX polo's separate hem band is dropped and its hem levelled, like the ROOKIE tee's; the SHADOW OPS sweater's "
    "folded hem and cuff linings are dropped (they slipped out under the hem). The tops and the trousers' waists take "
    "the skin's weights (the trousers blend back to their own weights 20 to 5 cm above the knee), so hems and waists "
    "move together. Minor clipping can still appear at extreme joint angles (e.g. death pose hips, deep crouch).",
    "All animations are 30 fps, baked FK (rotation keys on all bones, location on pelvis; root never moves). Locomotion is "
    "in place: run cycles 0.7 s / stride 1.4 m (2.0 m/s at 1x), crouch_fwd 1.0 s / 1.0 m. death translates the pelvis "
    "~0.5 m backwards while falling (root stays at origin). Looping clips have last frame == first frame.",
    "Gameplay clips (idle, run_*, crouch_*, jump) keep both wrists at a fixed grip relative to spine_03 (rifle follows "
    "the chest). The gun is not in the file; previews show a placeholder rifle parented to hand_r.",
    "glTF/Godot axes: Blender (x, y, z) -> glTF (x, z, -y). The character faces +Z in Godot; *_godot rifle positions are "
    "already converted.",
    "All outfit materials are double-sided (glTF doubleSided) because garments contain legitimate inner faces "
    "(collars, hems, liners, cap brim); body, eyes and hair are single-sided.",
    "The skin-tight ROOKIE tee is grown 6 mm along its normals in the game (CharacterModel.TEE_GROW_M) so the skin and "
    "the shorts stay under it in every pose.",
    "No twist bones in the game_engine rig: forearm roll is carried by the hand bone, so extreme wrist twists can pinch "
    "slightly at the wrist.",
]
out = os.path.join(CFG.OUT_DIR, "manifest.json")
with open(out, "w") as f:
    json.dump(m, f, indent=1)
print("wrote", out)
