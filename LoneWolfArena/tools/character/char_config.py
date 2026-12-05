"""Shared configuration for the hero character pipeline."""
import os

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
# MakeHuman / MPFB inputs (not in the repository): MH_ROOT, default ~/mh (see mpfb_boot.py).
MH_ROOT = os.environ.get("MH_ROOT", os.path.expanduser("~/mh"))
D = os.path.join(MH_ROOT, "mpfb_user_data")   # merged MPFB user data (symlinks into MH_ROOT/ext/packs/*)
OUT_DIR = os.path.join(ROOT, "assets", "character")
PREVIEW_DIR = os.path.join(ROOT, "tools", "character", "previews")   # outside res:// (git-ignored)
WORK = os.path.join(ROOT, "tools", "character", "work")   # intermediate .blend + processed textures (git-ignored)
TEX_DIR = os.path.join(WORK, "tex")

TARGET_HEIGHT = 1.78

# THE GAMEPLAY SKELETON. The rig (every bone's rest position, so the hit zones that follow the bones,
# the camera and the aim, and every animation made on it, tools/character/anim_extra.py's too) is
# fitted to THIS body: the hero's build of 1.12 and 1.13. It must never change: players of older
# games meet newer ones online, and the hit zones must be the same on both phones.
# tests/hero_body_unit.gd checks character.glb's bones and gameplay clips against it. MakeHuman macro sliders
# (age 0.5 == 25 years) and extra detail targets (relative to MPFB data/targets, weight).
RIG_MACRO = {
    "gender": 1.0, "age": 0.5, "muscle": 0.78, "weight": 0.54, "proportions": 0.9,
    "height": 0.45, "cupsize": 0.5, "firmness": 0.5,
    "race": {"asian": 0.30, "caucasian": 0.50, "african": 0.20},
}
RIG_TARGETS = [
    ("head/head-square", 0.35),
    ("chin/chin-width-incr", 0.30), ("chin/chin-prominent-incr", 0.25), ("chin/chin-bones-incr", 0.25),
    ("cheek/l-cheek-bones-incr", 0.25), ("cheek/r-cheek-bones-incr", 0.25),
    ("neck/measure-neck-circ-incr", 0.55),
    ("nose/nose-flaring-incr", 0.15), ("nose/nose-point-width-incr", 0.15), ("nose/nose-scale-vert-decr", 0.20),
    ("mouth/mouth-scale-horiz-incr", 0.15), ("mouth/mouth-lowerlip-volume-incr", 0.20),
    ("mouth/mouth-upperlip-volume-incr", 0.10),
    ("forehead/forehead-scale-vert-decr", 0.20),
    ("eyebrows/eyebrows-trans-down", 0.20),
    ("eyes/l-eye-scale-incr", 0.12), ("eyes/r-eye-scale-incr", 0.12),
    ("torso/torso-vshape-incr", 0.45), ("torso/torso-muscle-pectoral-incr", 0.25),
    ("torso/torso-muscle-dorsi-incr", 0.30), ("torso/measure-shoulder-dist-incr", 0.20),
    ("torso/measure-waist-circ-decr", 0.20),
]

# THE BODY PLAYERS SEE (1.14, the owner's concept): a tall, slim-athletic young man - less muscle
# and weight than the gameplay build, no V-shape / pectoral / shoulder targets, a narrower waist, a
# slimmer neck, a cleaner and less square jaw. Same height. Its own MPFB rig only fits the clothes
# and gives the weights: stage B moves every mesh onto the gameplay skeleton (remap_to_rig; the
# joints differ by about 1 cm at most, at the hands), so nothing of the gameplay changes.
MACRO = {
    "gender": 1.0, "age": 0.5, "muscle": 0.70, "weight": 0.32, "proportions": 1.0,
    "height": 0.45, "cupsize": 0.5, "firmness": 0.5,
    "race": {"asian": 0.30, "caucasian": 0.50, "african": 0.20},
}
EXTRA_TARGETS = [
    ("head/head-square", 0.10),
    ("chin/chin-width-incr", 0.12), ("chin/chin-prominent-incr", 0.25), ("chin/chin-bones-incr", 0.25),
    ("cheek/l-cheek-bones-incr", 0.25), ("cheek/r-cheek-bones-incr", 0.25),
    ("neck/measure-neck-circ-incr", 0.15),
    ("nose/nose-flaring-incr", 0.15), ("nose/nose-point-width-incr", 0.15), ("nose/nose-scale-vert-decr", 0.20),
    ("mouth/mouth-scale-horiz-incr", 0.15), ("mouth/mouth-lowerlip-volume-incr", 0.20),
    ("mouth/mouth-upperlip-volume-incr", 0.10),
    ("forehead/forehead-scale-vert-decr", 0.20),
    ("eyebrows/eyebrows-trans-down", 0.20),
    ("eyes/l-eye-scale-incr", 0.12), ("eyes/r-eye-scale-incr", 0.12),
    ("torso/measure-waist-circ-decr", 0.25),
]

SKIN_SRC = D + "/skins/young_caucasian_male/young_lightskinned_male_diffuse.png"

BODYPARTS = {
    "Eyes": D + "/eyes/high-poly/high-poly.mhclo",
    "Eyebrows": D + "/eyebrows/eyebrow004/eyebrow004.mhclo",     # thick, straight, tapered (1.13: eyebrow009)
    "Eyelashes": D + "/eyelashes/eyelashes02/eyelashes02.mhclo",
    "Hair": D + "/hair/culturalibre_hair_05/culturalibre_hair_05.mhclo",
}
# The hero's hair. "locks" (since 1.14): our own sculpted locks over a faded scalp, made by
# make_hair.py in stage B (no external input); "proxy": the MakeHuman hair BODYPARTS["Hair"], fitted
# by MPFB in stage A (1.12 and 1.13 wore culturalibre_hair_02). LW_HAIR=proxy builds the proxy to
# compare the two.
HAIR = os.environ.get("LW_HAIR", "locks")
EYE_TEXTURE = D + "/eyes/materials/brown_eye.png"

C = D + "/clothes"
# bundle id -> display name, list of (Part, mhclo path)
BUNDLES = [
    ("default", "ROOKIE", [
        ("Top", C + "/elvs_crude_t-shirt_male/elvs_crude_t-shirt_male.mhclo"),
        ("Shorts", C + "/toigo_wool_pants/toigo_wool_pants.mhclo"),   # cut to knee length in stage B
        ("Shoes", C + "/shoes05/shoes05.mhclo"),
    ]),
    ("desert", "DESERT FOX", [
        ("Shirt", C + "/namuhekam_male_polo_shirt/namuhekam_male_polo_shirt.mhclo"),
        ("Pants", C + "/cortu_cargo_pants/cortu_cargo_pants.mhclo"),
        ("Boots", C + "/toigo_ankle_boots_male/toigo_ankle_boots_male.mhclo"),
        ("Cap", C + "/toigo_maga_hat/toigo_maga_hat.mhclo"),
    ]),
    ("neon", "NEON STRIKER", [
        ("Jacket", C + "/male_casualsuit05/male_casualsuit05.mhclo"),
        ("Shoes", C + "/shoes05/shoes05.mhclo"),
        ("Mask", C + "/joepal_medical_mouth_protection/joepal_medical_mouth_protection.mhclo"),
    ]),
    ("shadow", "SHADOW OPS", [
        ("Top", C + "/toigo_fisherman_sweater/toigo_fisherman_sweater.mhclo"),
        ("Pants", C + "/cortu_cargo_pants/cortu_cargo_pants.mhclo"),
        ("Boots", C + "/shoes03/shoes03.mhclo"),
        ("Helmet", C + "/mrgreaterthan_m1_helmet/mrgreaterthan_m1_helmet.mhclo"),
        ("Gloves", C + "/toigo_gloves_short/toigo_gloves_short.mhclo"),
    ]),
    ("royal", "ROYAL GOLD", [
        ("Suit", C + "/thegreatengineer_galactic_warrior_uniform/thegreatengineer_galactic_warrior_uniform.mhclo"),
        ("Shoes", C + "/shoes01/shoes01.mhclo"),
    ]),
    # NIGHT ALPHA (1.14, piece by piece as the owner's concept): the knit top made into a cropped zip
    # jacket worn open, its sleeves pushed up to mid-forearm; a tucked tee under it; a hood lying
    # behind the neck; the cargo pants tapered into joggers that end on the high-tops; the sneakers'
    # sock grown into a high-top's shaft, a fitted mask of its own from the nose bridge to under the
    # chin (Outfit_wolf_Mask, on the NEON STRIKER mask's ear loops; all in stage B). It also wears
    # pieces of other bundles (SHARED_PARTS); tools/character/make_wolf_bundle.py paints all of them.
    ("wolf", "NIGHT ALPHA", [
        ("Jacket", C + "/toigo_fisherman_sweater/toigo_fisherman_sweater.mhclo"),
        ("Tee", C + "/toigo_basic_tucked_t-shirt/toigo_basic_tucked_t-shirt.mhclo"),
        ("Hood", C + "/donitz_monk_robe_hood_off/donitz_monk_robe_hood_off.mhclo"),
        ("Joggers", C + "/cortu_cargo_pants/cortu_cargo_pants.mhclo"),
        ("Shoes", C + "/shoes05/shoes05.mhclo"),
    ]),
]
# Pieces a bundle wears from other bundles (the same mesh in the GLB, its own textures).
SHARED_PARTS = {
    "wolf": ["Outfit_shadow_Gloves"],
}
# NIGHT ALPHA's gear (one mesh, "Outfit_wolf_Gear", built by stage B on the fitted outfit: a belt and
# its buckle, a lit band round each wrist and a watch on the left one, straps down the thighs with
# their buckles, two straps round the left thigh, a cargo pocket and its flap on the right thigh, a
# chain over the left hip): where each part lies in its texture, (u0, v0, u1, v1) in Blender's UV
# space (v up). tools/character/make_wolf_bundle.py paints the texture by these rectangles; along a
# strap or the chain v runs up (v0 at its free end; a strap's rectangle holds build_stage_b's
# STRAP_V_LEN metres of it), round the belt and the bands u runs from the front.
WOLF_GEAR_UV = {
    "belt": (0.0, 0.86, 1.0, 1.0), "belt_edge": (0.0, 0.81, 1.0, 0.845),
    "band_l": (0.0, 0.71, 0.5, 0.79), "band_r": (0.5, 0.71, 1.0, 0.79), "band_edge": (0.0, 0.655, 1.0, 0.695),
    "buckle": (0.02, 0.43, 0.22, 0.61), "buckle_side": (0.24, 0.43, 0.30, 0.61),
    "watch": (0.33, 0.43, 0.47, 0.61), "watch_side": (0.49, 0.43, 0.53, 0.61),
    "strap0": (0.58, 0.02, 0.68, 0.62), "strap1": (0.71, 0.02, 0.81, 0.62), "strap2": (0.84, 0.02, 0.94, 0.62),
    "chain": (0.03, 0.02, 0.13, 0.40),
    "legband": (0.15, 0.02, 0.56, 0.08), "pocket": (0.15, 0.10, 0.33, 0.41), "flap": (0.35, 0.29, 0.56, 0.41),
    "pocket_side": (0.35, 0.235, 0.56, 0.27), "sbuckle": (0.35, 0.10, 0.44, 0.215), "metal": (0.46, 0.10, 0.56, 0.215),
}

BODY_PARTS = ["Body_Head", "Body_Torso", "Body_ArmsUpper", "Body_ArmsLower", "Body_Hands",
              "Body_LegsUpper", "Body_LegsLower", "Body_Feet"]

# dominant bone -> body part
BONE_TO_PART = {
    "head": "Body_Head", "neck_01": "Body_Head",
    "pelvis": "Body_Torso", "spine_01": "Body_Torso", "spine_02": "Body_Torso", "spine_03": "Body_Torso",
    "clavicle_l": "Body_Torso", "clavicle_r": "Body_Torso", "root": "Body_Torso", "Root": "Body_Torso",
    "upperarm_l": "Body_ArmsUpper", "upperarm_r": "Body_ArmsUpper",
    "lowerarm_l": "Body_ArmsLower", "lowerarm_r": "Body_ArmsLower",
    "thigh_l": "Body_LegsUpper", "thigh_r": "Body_LegsUpper",
    "calf_l": "Body_LegsLower", "calf_r": "Body_LegsLower",
    "foot_l": "Body_Feet", "foot_r": "Body_Feet", "ball_l": "Body_Feet", "ball_r": "Body_Feet",
}
# anything containing these goes to hands
HAND_BONE_PREFIXES = ("hand_", "thumb_", "index_", "middle_", "ring_", "pinky_")


def part_for_bone(name):
    if name in BONE_TO_PART:
        return BONE_TO_PART[name]
    if name.startswith(HAND_BONE_PREFIXES):
        return "Body_Hands"
    return "Body_Torso"


# Body parts / hair hidden per bundle (decided from coverage.json + visual checks: a part is
# hidden only when the outfit fully encloses it, so hiding never opens a visible hole).
BUNDLE_HIDE = {
    "default": ["Body_Feet"],
    "desert": ["Body_LegsUpper", "Body_LegsLower", "Body_Feet", "Hair_Default"],
    "neon": ["Body_ArmsUpper", "Body_ArmsLower", "Body_LegsUpper", "Body_LegsLower", "Body_Feet"],
    "shadow": ["Body_Torso", "Body_ArmsUpper", "Body_Hands", "Body_LegsUpper", "Body_LegsLower", "Body_Feet", "Hair_Default"],
    "royal": ["Body_Torso", "Body_ArmsUpper", "Body_ArmsLower", "Body_LegsUpper", "Body_LegsLower", "Body_Feet"],
    # NIGHT ALPHA's sleeves are pushed up to mid-forearm: the forearms show
    "wolf": ["Body_ArmsUpper", "Body_LegsUpper", "Body_LegsLower", "Body_Feet"],
}
