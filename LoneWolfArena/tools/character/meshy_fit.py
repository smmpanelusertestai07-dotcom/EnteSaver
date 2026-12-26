#!/usr/bin/env python3
"""Puts a character made in Meshy (image to 3D, auto-rigged by Meshy on its Mixamo skeleton) on OUR
skeleton: the 53 bones of assets/character/character.glb (the MPFB "game_engine" rig) as they are,
with our bone names, our hierarchy and our rest pose (rotations and offsets), the mesh re-posed and
re-proportioned onto it (step 5). So every clip of character.glb, anims_extra.glb and
anims_extra2.glb plays on it unchanged, the code that names bones (hand_r, spine_03, ...) works as it
is, and the game changes nothing of the skeleton for a body: the hit zones, the muzzle and the eyes
are ROOKIE's in every outfit. Pure Python (numpy, Pillow; scipy.ndimage for the paint, step 7); no
Blender, no network.

usage: python3 tools/character/meshy_fit.py SRC.glb KEY [--tex 2048] [--aux-tex 1024] [--out DIR]
  SRC.glb   Meshy's rigged character (its "rigged character" GLB: one skinned mesh, Mixamo bones with
            fingers, A-pose). Kept outside the repository: only what this script makes goes in.
  KEY       the name of the files made (assets/character/meshy/KEY.glb, KEY_albedo.jpg, ...)
  --tex     size of the base colour map (px, square); --aux-tex the normal and roughness maps

What it writes in --out (default assets/character/meshy/):
  KEY.glb          one skinned mesh (Char_KEY), one material (M_Char_KEY), the skin on our 53 bones
                   (nodes named and nested as in character.glb: Armature/root/pelvis/...), no clips. Its
                   images are plain files beside it (the glTF images point at them by name), so Godot
                   imports them with their own settings (VRAM compressed, mipmaps: tools/qa/
                   texture_import.py) and a second engine reads the same files.
  KEY_albedo.jpg   base colour; KEY_normal.png and KEY_orm.jpg (R 1, G roughness, B metal) when the
                   source has them (meshy-7.5 with PBR); our paint on them (step 7).
  manifest.json    one entry per character (see manifest_entry): triangles, textures, its height and
                   its head's centre, the source body's measures and how much the fit stretched each
                   part (a body fitted again keeps what other tools added to its entry: KEPT_KEYS,
                   the glow map of tools/character/meshy_glow.py).

HOW THE FIT WORKS (all in glTF space: Y up, the character faces +Z, its left on +X, feet at y = 0)
1. Scale: the Meshy body is scaled so its top (hair included) is at our character's top (hair
   included) and moved so its hip joints' centre is over ours.
2. Our joints on this body (where each of our bones' part of it hinges, step 5): the limb joints
   are Meshy's own (shoulder, elbow, wrist, the finger joints, hip, knee, ball of the foot, the
   clavicle's root): Meshy's auto-rig puts them at the body's joints and its skin weights bend
   there. The ankle is the exception: Meshy's sits at the top of a high shoe, ours at the true
   ankle (ANKLE_M), on the same shin line. The axial joints are placed by OUR rig's rules instead:
   our pelvis sits just above the hip joints, our three spine joints low in the torso and the head
   bone in the middle of the skull; Mixamo's sit much higher in the torso and at the chin. So each
   axial joint gets the height it has on our body, mapped piecewise linearly between landmarks both
   bodies have (the floor, the hip joints, the shoulder joints, the jaw line - our neck_01 joint and
   Mixamo's Head joint both sit just under the chin - and the top of the head), at the depth of
   Meshy's own spine; the head bone sits as far into the skull (front to back, scaled by the head's
   depth) as ours. Each part of the torso and the head so goes onto the same part of ours.
3. Bone rotations: the skeleton's rest (glTF node rotations and translations) is OURS, copied
   number for number, so a clip's rotations (absolute, relative to the parent) mean exactly what
   they mean on our body, and a track Godot dropped as equal to the rest is equal to this rest too.
   Where the two A-poses differ, each arm, finger and leg bone of this body is our rest bone turned
   by the smallest rotation that lays it along the Meshy limb (the turn of the parent carried down
   the chain first), and the hand also turns about its own axis until the palm faces as Meshy's does
   (palm_twist_deg); bones whose two rests already agree on the body (pelvis, spine, neck, head,
   clavicles, feet and toes flat on the floor) keep our rest. Step 5 turns each limb back onto ours.
4. Skin weights: the limb, clavicle, neck and head weights are Meshy's, renamed to our bones
   (fingers, toes included; the tip bones Meshy adds carry none): Mixamo's Head covers the face from
   the chin up and its Neck the neck, as our head and neck_01 do. The torso weight of a vertex
   (Meshy's Hips, Spine, Spine1, Spine2) is shared out again among our pelvis and spine_01..03 with
   OUR rig's profile along the body's height (character.glb's own weights, at the matching height),
   so the torso bends where our joints are. 4 influences a vertex, normalised.
5. Onto our skeleton: the mesh is re-posed and re-proportioned into OUR rest pose, so the skin's
   bind pose is our rest (the inverse of character.glb's bone matrices) and every clip poses a body
   as it poses ROOKIE (tests/body_parity_unit.gd). Each of our bones maps the part of the body it
   carries (Fit._maps), p -> c_o + L (p - c_m): its joint on this body (step 2) onto ours, its
   segment (to its child's joint) turned onto ours and stretched, along itself only, to our length;
   the girth stays the body's (manifest "stretch"). The pelvis, spine_01..03 and neck_01 go to the
   next one up; the head is moved, not stretched; a clavicle runs from where spine_03's map puts our
   clavicle's root to the shoulder; a limb bone turns by step 3's rotation and stretches to our
   bone; a fingertip stretches as its middle bone; the shoe moves as it is over our shin, to the
   height where it meets the shin (its size is the body's: the game's BodyFitModifier lifts it onto
   the floor where it would sink). A vertex moves by its bones' maps blended by its skin weights,
   as a pose would move it, and its normal by the maps' inverse transposes.
6. The material: one (M_Char_KEY) with the maps above. The meshy-t2.5 bodies are not closed:
   hair, hood, collar and strap sheets have open edges whose backs are seen from some angles, so
   their material is double-sided (as the game's alpha outfits are); a closed body (the meshy-7.5
   one) keeps back-face culling. manifest.json says which (open_edges, double_sided).
7. Our paint over the maps before they are saved (tools/character/meshy_paint.py): the sportswear
   brand's check Meshy copied onto some shoes' side panels painted out with the panel round it (the
   normal and roughness maps too), and each body's artefacts and what else looks like a brand's
   letters or a logo (scripts, emblems, labels), listed there, painted over with the cloth round
   them. Fitted again, a body gets the same paint.
"""
import argparse
import io
import json
import os
import struct
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import meshy_paint  # noqa: E402
from gltf_read import Glb  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OURS = os.path.join(ROOT, "assets", "character", "character.glb")
OUT_DIR = os.path.join(ROOT, "assets", "character", "meshy")
# What other tools add to a body's manifest entry, kept when the body is fitted again
# (update_manifest): "glow", tools/character/meshy_glow.py's glow map.
KEPT_KEYS = ("glow",)
PREFIX = "mixamorig:"
AXIAL = ["pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head"]
# The axial bones' segments (step 5): each bone to the next one up.
AXIAL_NEXT = dict(zip(AXIAL[:-1], AXIAL[1:]))
MESHY_AXIAL = ["Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "HeadTop_End", "headfront"]
# Meshy's torso joints, whose weights are shared out again along our rig's profile (TORSO); the
# neck's and the head's weights go to our neck_01 and head as they are (HEAD_NECK).
MESHY_TORSO = ["Hips", "Spine", "Spine1", "Spine2"]
TORSO = ["pelvis", "spine_01", "spine_02", "spine_03"]
HEAD_NECK = {"Neck": "neck_01", "Head": "head", "HeadTop_End": "head", "headfront": "head"}
FINGERS = (("thumb", "Thumb"), ("index", "Index"), ("middle", "Middle"), ("ring", "Ring"), ("pinky", "Pinky"))
MAX_TRIANGLES = 20000
# The ankle: Meshy's auto-rig puts the ankle joint at the top of a high shoe (0.15-0.16 m above the
# sole), so every turn of the foot swung the whole shoe, collar included, round its top. The foot
# turns at the true ankle instead, ANKLE_M above the sole (in a shoe with a 3 cm sole), on Meshy's
# shin line; the shoe below ANKLE_M - 2 cm is the foot's, above ANKLE_M + 3 cm the shin's. (Where
# the feet meet the floor in the crouch and the prone hardly depends on it: 0.07-0.105 m move the
# lowest point by under 1 cm. The legs' proportions decide that: a Meshy thigh is shorter for its
# hip height than ours, so with the knees bent the feet end 2-5 cm lower than ours.)
ANKLE_M = 0.105
ANKLE_BLEND_M = (0.02, 0.03)


def bone_map():
    """Our bone -> Meshy's (without the mixamorig: prefix), for every bone that has one."""
    m = {"pelvis": "Hips", "spine_01": "Spine", "spine_02": "Spine1", "spine_03": "Spine2",
         "neck_01": "Neck", "head": "Head"}
    for s, side in (("l", "Left"), ("r", "Right")):
        m.update({"clavicle_" + s: side + "Shoulder", "upperarm_" + s: side + "Arm",
                  "lowerarm_" + s: side + "ForeArm", "hand_" + s: side + "Hand",
                  "thigh_" + s: side + "UpLeg", "calf_" + s: side + "Leg", "foot_" + s: side + "Foot",
                  "ball_" + s: side + "ToeBase"})
        for f, mf in FINGERS:
            for k in (1, 2, 3):
                m["%s_%02d_%s" % (f, k, s)] = "%sHand%s%d" % (side, mf, k)
    return m


def limb_child():
    """Limb bone -> the joint its direction points at, ours and Meshy's (None: our bone's own axis,
    Meshy's next joint). These bones get the bind-pose correction; the others keep our rest."""
    c = {}
    for s, side in (("l", "Left"), ("r", "Right")):
        c["upperarm_" + s] = ("lowerarm_" + s, side + "ForeArm")
        c["lowerarm_" + s] = ("hand_" + s, side + "Hand")
        c["hand_" + s] = ("middle_01_" + s, side + "HandMiddle1")
        c["thigh_" + s] = ("calf_" + s, side + "Leg")
        c["calf_" + s] = ("foot_" + s, side + "Foot")
        for f, mf in FINGERS:
            for k in (1, 2, 3):
                ours = "%s_%02d_%s" % (f, k + 1, s) if k < 3 else None
                c["%s_%02d_%s" % (f, k, s)] = (ours, "%sHand%s%d" % (side, mf, k + 1))
    return c


# --------------------------------------------------------------------------------------- math

def q2m(q):
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def unit(v):
    return v / np.linalg.norm(v)


def swing(a, b):
    """The smallest rotation taking direction a to direction b."""
    a, b = unit(a), unit(b)
    v = np.cross(a, b)
    c = float(np.dot(a, b))
    if c < -0.9999:
        raise ValueError("opposite directions")
    vx = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + vx + vx @ vx / (1.0 + c)


def axis_angle(axis, ang):
    x, y, z = unit(axis)
    c, s = np.cos(ang), np.sin(ang)
    C = 1 - c
    return np.array([[c + x * x * C, x * y * C - z * s, x * z * C + y * s],
                     [y * x * C + z * s, c + y * y * C, y * z * C - x * s],
                     [z * x * C - y * s, z * y * C + x * s, c + z * z * C]])


class Rig:
    """A glTF skin's joints: names (skin order), parent joint names, node rest TRS, world rest."""

    def __init__(self, glb, strip=""):
        js = glb.js
        nodes = js["nodes"]
        parent = {}
        for i, n in enumerate(nodes):
            for c in n.get("children", []):
                parent[c] = i
        skin = js["skins"][0]
        self.joint_nodes = skin["joints"]
        self.names = [nodes[j]["name"].replace(strip, "") if strip else nodes[j]["name"] for j in self.joint_nodes]
        by_node = dict(zip(self.joint_nodes, self.names))
        self.parent = {}
        self.node = {}
        self.world = {}
        for j, name in zip(self.joint_nodes, self.names):
            p = parent.get(j)
            self.parent[name] = by_node.get(p)
            self.node[name] = nodes[j]
            m = self._local(nodes[j])
            k = j
            while k in parent:
                k = parent[k]
                m = self._local(nodes[k]) @ m
            self.world[name] = m
        ibm = glb.accessor(skin["inverseBindMatrices"]).reshape(-1, 4, 4)
        self.bind_error = max(float(np.abs(np.linalg.inv(m.T) - self.world[n]).max())
                              for n, m in zip(self.names, ibm))

    @staticmethod
    def _local(n):
        m = np.eye(4)
        m[:3, :3] = q2m(n.get("rotation", [0, 0, 0, 1])) * np.array(n.get("scale", [1, 1, 1]))
        m[:3, 3] = n.get("translation", [0, 0, 0])
        return m

    def pos(self, name):
        return self.world[name][:3, 3].copy()

    def rot(self, name):
        return self.world[name][:3, :3].copy()

    def order(self):
        """Names, every parent before its children."""
        out, seen = [], set()

        def visit(n):
            if n in seen:
                return
            if self.parent[n] is not None:
                visit(self.parent[n])
            seen.add(n)
            out.append(n)
        for n in self.names:
            visit(n)
        return out


def skin_weights(glb, mesh_name, n_joints):
    d = glb.mesh(mesh_name)
    w = np.zeros((len(d["POSITION"]), n_joints))
    for k in range(d["JOINTS_0"].shape[1]):
        np.add.at(w, (np.arange(len(w)), d["JOINTS_0"][:, k].astype(np.int64)), d["WEIGHTS_0"][:, k])
    return d, w


# --------------------------------------------------------------------------------------- our side

class Ours:
    """Our skeleton and the measures the fit needs, from character.glb."""

    def __init__(self, path=OURS):
        self.glb = Glb(path)
        self.rig = Rig(self.glb)
        r = self.rig
        self.hip = (r.pos("thigh_l") + r.pos("thigh_r")) * 0.5
        self.shoulder = (r.pos("upperarm_l") + r.pos("upperarm_r")) * 0.5
        allpos, head_pos, axial_pos, axial_frac = [], [], [], []
        hi = r.names.index("head")
        ax = [r.names.index(a) for a in AXIAL]
        for mn in self.glb.mesh_names():
            d, w = skin_weights(self.glb, mn, len(r.names))
            allpos.append(d["POSITION"])
            if mn.startswith("Body_") or mn in ("Eyes", "Eyebrows", "Eyelashes", "Hair_Default"):
                head_pos.append(d["POSITION"][w[:, hi] > 0.9])
            if mn.startswith("Body_"):
                mass = w[:, ax].sum(1)
                keep = mass > 0.3
                axial_pos.append(d["POSITION"][keep])
                axial_frac.append(w[keep][:, ax] / mass[keep, None])
        self.top = float(np.concatenate(allpos)[:, 1].max())
        hp = np.concatenate(head_pos)
        self.head_lo, self.head_hi = hp.min(0), hp.max(0)
        self.head_center = (self.head_lo + self.head_hi) * 0.5
        self.head_depth = float(self.head_hi[2] - self.head_lo[2])
        self.profile_y, self.profile = self._profile(np.concatenate(axial_pos)[:, 1], np.concatenate(axial_frac))

    @staticmethod
    def _profile(y, frac, step=0.01):
        """Mean share of each axial bone (AXIAL) along the height, 1 cm bins, smoothed over 2 cm;
        bins with no vertex take their neighbours' (the ends: all pelvis below, all head above)."""
        lo, hi = float(y.min()), float(y.max())
        ys = np.arange(lo, hi + step, step)
        prof = np.full((len(ys), len(AXIAL)), np.nan)
        b = np.clip(((y - lo) / step).astype(int), 0, len(ys) - 1)
        for i in range(len(ys)):
            s = b == i
            if s.sum() >= 3:
                prof[i] = frac[s].mean(0)
        good = ~np.isnan(prof[:, 0])
        for k in range(len(AXIAL)):
            prof[:, k] = np.interp(ys, ys[good], prof[good, k])
        kern = np.exp(-0.5 * (np.arange(-4, 5) * step / 0.02) ** 2)
        kern /= kern.sum()
        pad = np.pad(prof, ((4, 4), (0, 0)), mode="edge")
        prof = np.stack([np.convolve(pad[:, k], kern, mode="valid") for k in range(len(AXIAL))], 1)
        prof /= prof.sum(1, keepdims=True)
        return ys, prof

    def shares(self, y):
        """Axial shares (n, 6) at our heights y."""
        return np.stack([np.interp(y, self.profile_y, self.profile[:, k]) for k in range(len(AXIAL))], 1)


# --------------------------------------------------------------------------------------- the fit

class Fit:
    def __init__(self, src, ours):
        self.ours = ours
        self.glb = Glb(src)
        js = self.glb.js
        if len(js.get("skins", [])) != 1 or len(js["meshes"]) != 1 or len(js["meshes"][0]["primitives"]) != 1:
            raise SystemExit("expected one skinned mesh with one primitive: " + src)
        self.rig = Rig(self.glb, strip=PREFIX)
        need = set(bone_map().values()) | {"HeadTop_End"}
        missing = sorted(need - set(self.rig.names))
        if missing:
            raise SystemExit("not a Meshy Mixamo rig with fingers (missing %s)" % ", ".join(missing))
        if self.rig.bind_error > 1e-4:
            raise SystemExit("the rig's bind pose is not its rest pose (%.5f)" % self.rig.bind_error)
        mesh_name = self.glb.mesh_names()[0]
        self.src_mesh, self.src_w = skin_weights(self.glb, mesh_name, len(self.rig.names))
        r = self.rig
        if not (r.pos("LeftUpLeg")[0] > 0 and r.pos("LeftToeBase")[2] > r.pos("LeftFoot")[2]):
            raise SystemExit("the character does not face +Z with its left on +X")
        pos = self.src_mesh["POSITION"].astype(np.float64)
        # 1. scale and place
        self.scale = (ours.top - 0.0) / float(pos[:, 1].max() - pos[:, 1].min())
        hip_m = (r.pos("LeftUpLeg") + r.pos("RightUpLeg")) * 0.5
        self.offset = np.array([-hip_m[0] * self.scale, -pos[:, 1].min() * self.scale,
                                ours.hip[2] - hip_m[2] * self.scale])
        self.pos = pos * self.scale + self.offset
        self.normal = self.src_mesh["NORMAL"].astype(np.float64)
        self.mp = {n: r.pos(n) * self.scale + self.offset for n in r.names}   # Meshy joints, placed
        self.hip = (self.mp["LeftUpLeg"] + self.mp["RightUpLeg"]) * 0.5
        self.shoulder = (self.mp["LeftArm"] + self.mp["RightArm"]) * 0.5
        self.hip_ratio = float(self.hip[1] / ours.hip[1])       # (step 2: the pelvis on this body)
        hi = r.names.index("Head")
        head = self.pos[self.src_w[:, hi] > 0.9]
        self.head_lo, self.head_hi = head.min(0), head.max(0)
        self.head_center = (self.head_lo + self.head_hi) * 0.5
        self.head_depth = float(self.head_hi[2] - self.head_lo[2])
        self.bind_pos = self._positions()
        self.bind_rot, self.twist = self._rotations()
        self.weights = self._weights()
        self.maps = self._maps()
        self.out_pos, self.out_normal = self._onto_ours()

    # 2. positions -----------------------------------------------------------------------------
    def _landmarks(self):
        """Heights both bodies have, ours and this one's: the floor, the hip joints, the shoulder
        joints, the jaw line (our neck_01 and Mixamo's Head joint both sit there, about 1.5 cm
        under the chin) and the top of the head (hair included)."""
        o, m = self.ours, self
        xo = [0.0, o.hip[1], o.shoulder[1], o.rig.pos("neck_01")[1], o.top]
        xm = [0.0, m.hip[1], m.shoulder[1], m.mp["Head"][1], float(m.pos[:, 1].max())]
        return xo, xm

    def to_meshy_height(self, y_ours):
        """Our height -> this body's: piecewise linear between the landmarks."""
        xo, xm = self._landmarks()
        return np.interp(y_ours, xo, xm)

    def to_ours_height(self, y_meshy):
        xo, xm = self._landmarks()
        return np.interp(y_meshy, xm, xo)

    def _spine_curve(self, y):
        """x, z of Meshy's own axial joints at height y (the middle of the body's depth there)."""
        pts = np.array([self.mp[n] for n in ("Hips", "Spine", "Spine1", "Spine2", "Neck", "Head")])
        order = np.argsort(pts[:, 1])
        pts = pts[order]
        return float(np.interp(y, pts[:, 1], pts[:, 0])), float(np.interp(y, pts[:, 1], pts[:, 2]))

    def _positions(self):
        o = self.ours
        out = {}
        bm = bone_map()
        for name in o.rig.names:
            if name in bm and name not in AXIAL:
                out[name] = self.mp[bm[name]].copy()
        for side in ("l", "r"):
            knee, ankle = out["calf_" + side], out["foot_" + side]
            if ankle[1] > ANKLE_M:
                out["foot_" + side] = knee + (ankle - knee) * (ANKLE_M - knee[1]) / (ankle[1] - knee[1])
        out["root"] = o.rig.pos("root")
        k = self.hip_ratio
        out["pelvis"] = self.hip + (o.rig.pos("pelvis") - o.hip) * k
        for name in ("spine_01", "spine_02", "spine_03", "neck_01"):
            y = float(self.to_meshy_height(o.rig.pos(name)[1]))
            x, z = self._spine_curve(y)
            out[name] = np.array([x, y, z])
        # the head bone: its height by the landmarks (between the jaw and the top), its depth where
        # ours is in our head (from the head's centre, front to back)
        y = float(self.to_meshy_height(o.rig.pos("head")[1]))
        z = self.head_center[2] + (o.rig.pos("head")[2] - o.head_center[2]) * self.head_depth / o.head_depth
        out["head"] = np.array([self._spine_curve(y)[0], y, z])
        return out

    # 3. rotations -----------------------------------------------------------------------------
    def _rotations(self):
        o = self.ours
        lc = limb_child()
        corr = {}
        twist = {}
        for name in o.rig.order():
            if name not in lc:
                corr[name] = np.eye(3)
                continue
            parent = o.rig.parent[name]
            base = corr.get(parent, np.eye(3)) if parent in lc else np.eye(3)
            ours_child, meshy_child = lc[name]
            d_o = (o.rig.pos(ours_child) - o.rig.pos(name)) if ours_child else o.rig.rot(name)[:, 1]
            d_m = self.mp[meshy_child] - self.bind_pos[name]
            c = swing(base @ d_o, d_m) @ base
            if name.startswith("hand_"):
                s = name[-1]
                side = "Left" if s == "l" else "Right"
                long_m = unit(d_m)
                a_o = c @ (o.rig.pos("index_01_" + s) - o.rig.pos("pinky_01_" + s))
                a_m = self.mp[side + "HandIndex1"] - self.mp[side + "HandPinky1"]
                a_o = unit(a_o - long_m * np.dot(a_o, long_m))
                a_m = unit(a_m - long_m * np.dot(a_m, long_m))
                ang = float(np.arctan2(np.dot(np.cross(a_o, a_m), long_m), np.dot(a_o, a_m)))
                twist[name] = float(np.degrees(ang))
                c = axis_angle(long_m, ang) @ c
            corr[name] = c
        return {n: corr[n] @ o.rig.rot(n) for n in o.rig.names}, twist

    # 4. weights ---------------------------------------------------------------------------------
    def _weights(self):
        o = self.ours
        names = o.rig.names
        idx = {n: i for i, n in enumerate(names)}
        bm = bone_map()
        inv = {v: k for k, v in bm.items()}
        w_src = self.src_w
        out = np.zeros((len(self.pos), len(names)))
        torso_mass = np.zeros(len(self.pos))
        for j, mname in enumerate(self.rig.names):
            col = w_src[:, j]
            if not col.any():
                continue
            if mname in HEAD_NECK:
                out[:, idx[HEAD_NECK[mname]]] += col
                continue
            if mname in MESHY_TORSO:
                torso_mass += col
                continue
            target = inv.get(mname)
            if target is None:   # a tip bone (…4, …Toe_End) or anything else: its parent's
                p = self.rig.parent[mname]
                while p is not None and p not in inv and p not in MESHY_AXIAL:
                    p = self.rig.parent[p]
                if p is None or p in MESHY_TORSO:
                    torso_mass += col
                    continue
                target = HEAD_NECK[p] if p in HEAD_NECK else inv[p]
            out[:, idx[target]] += col
        # the torso: our rig's shares of pelvis, spine_01..03 at the matching height (renormalised
        # among those four; where ours has none, as at the neck, all to spine_03)
        shares = o.shares(self.to_ours_height(self.pos[:, 1]))[:, [AXIAL.index(a) for a in TORSO]]
        total = shares.sum(1, keepdims=True)
        shares = np.where(total > 1e-6, shares / np.maximum(total, 1e-9), np.array([[0.0, 0.0, 0.0, 1.0]]))
        for k, a in enumerate(TORSO):
            out[:, idx[a]] += torso_mass * shares[:, k]
        # the lower leg round the ankle: the foot's (with its toes' part kept) below the ankle, the
        # shin's above, a smooth step between
        y = self.pos[:, 1]
        lo, hi = ANKLE_M - ANKLE_BLEND_M[0], ANKLE_M + ANKLE_BLEND_M[1]
        t = np.clip((y - lo) / (hi - lo), 0.0, 1.0)
        foot = 1.0 - t * t * (3.0 - 2.0 * t)
        for side in ("l", "r"):
            c, f, b = idx["calf_" + side], idx["foot_" + side], idx["ball_" + side]
            leg = out[:, c] + out[:, f] + out[:, b]
            near = (leg > 1e-6) & (y < hi + 0.07)
            fb = out[:, f] + out[:, b]
            toe = np.where(fb > 1e-9, out[:, b] / np.maximum(fb, 1e-9), 0.0)
            out[near, c] = leg[near] * (1.0 - foot[near])
            out[near, f] = leg[near] * foot[near] * (1.0 - toe[near])
            out[near, b] = leg[near] * foot[near] * toe[near]
        # 4 influences, normalised
        top = np.argsort(-out, axis=1)[:, :4]
        tw = np.take_along_axis(out, top, 1)
        tw = np.where(tw > 1e-4, tw, 0.0)
        tw /= tw.sum(1, keepdims=True)
        return top.astype(np.uint8), tw.astype(np.float32)

    # 5. onto our skeleton ---------------------------------------------------------------------
    def _shin_point(self, side, y):
        """The point of OUR shin line (knee to ankle) at height y."""
        o = self.ours.rig
        knee, ankle = o.pos("calf_" + side), o.pos("foot_" + side)
        return knee + (ankle - knee) * (knee[1] - y) / (knee[1] - ankle[1])

    def _maps(self):
        """Each of our bones' map from this body onto our skeleton, p -> c_o + L (p - c_m), as
        {bone: (c_m, c_o, L, N, stretch)} (N maps the normals: the inverse transpose of L). A bone
        with a segment turns it (from its joint on this body to its child's, steps 2 and 3) onto
        ours and stretches it, along itself only, to our length; the part of the body it carries
        comes along (the girth stays the body's). See the file's help, step 5, for each kind."""
        o = self.ours.rig
        lc = limb_child()
        maps = {}

        def seg(c_m, child_m, c_o, child_o, turn=None, stretch=None):
            d_m, d_o = child_m - c_m, child_o - c_o
            r = swing(d_m, d_o) if turn is None else turn
            s = float(np.linalg.norm(d_o) / np.linalg.norm(d_m)) if stretch is None else stretch
            u = unit(d_m)
            return (c_m, c_o, r @ (np.eye(3) + (s - 1.0) * np.outer(u, u)),
                    r @ (np.eye(3) + (1.0 / s - 1.0) * np.outer(u, u)), s)

        for name in o.order():
            c_m, c_o = self.bind_pos.get(name), o.pos(name)
            side = name[-1]
            if o.parent[name] is None:
                maps[name] = (c_o, c_o, np.eye(3), np.eye(3), 1.0)
            elif name in AXIAL_NEXT:
                nxt = AXIAL_NEXT[name]
                maps[name] = seg(c_m, self.bind_pos[nxt], c_o, o.pos(nxt))
            elif name == "head":
                maps[name] = (c_m, c_o, np.eye(3), np.eye(3), 1.0)
            elif name.startswith("clavicle_"):
                # its root where spine_03's map puts ours (the rigs place the clavicle's root
                # differently: Mixamo's behind the neck, ours at the breastbone), its tip the shoulder
                pm, po, pl = maps["spine_03"][:3]
                root = pm + np.linalg.solve(pl, c_o - po)
                up = "upperarm_" + side
                maps[name] = seg(root, self.bind_pos[up], c_o, o.pos(up))
            elif name.startswith("foot_") or name.startswith("ball_"):
                # the shoe as it is, moved over our shin at the height where it meets the shin
                a = self.bind_pos["foot_" + side]
                t = self._shin_point(side, a[1])
                maps[name] = (a, t, np.eye(3), np.eye(3), 1.0)
            elif name in lc:
                turn = o.rot(name) @ self.bind_rot[name].T           # this body's bone onto ours
                ours_child, meshy_child = lc[name]
                if name.startswith("calf_"):
                    a = self.bind_pos["foot_" + side]
                    maps[name] = seg(c_m, a, c_o, self._shin_point(side, a[1]), turn)
                elif ours_child is None:         # a finger's tip: its middle bone's stretch
                    s = maps[o.parent[name]][4]
                    maps[name] = seg(c_m, self.mp[meshy_child], c_o, c_o + turn @ (self.mp[meshy_child] - c_m) * s, turn, s)
                else:
                    maps[name] = seg(c_m, self.bind_pos[ours_child], c_o, o.pos(ours_child), turn)
            else:
                raise SystemExit("no map for our bone " + name)
        return maps

    def _onto_ours(self):
        """The mesh in OUR rest pose: each vertex moved by its bones' maps, blended by its skin
        weights (as a pose would move it); the normals likewise."""
        names = self.ours.rig.names
        idx, w = self.weights
        c_m = np.array([self.maps[n][0] for n in names])
        c_o = np.array([self.maps[n][1] for n in names])
        lin = np.array([self.maps[n][2] for n in names])
        nor = np.array([self.maps[n][3] for n in names])
        pos = np.zeros_like(self.pos)
        nrm = np.zeros_like(self.normal)
        for k in range(idx.shape[1]):
            j = idx[:, k].astype(np.int64)
            wk = w[:, k].astype(np.float64)[:, None]
            pos += wk * (c_o[j] + np.einsum("nij,nj->ni", lin[j], self.pos - c_m[j]))
            nrm += wk * np.einsum("nij,nj->ni", nor[j], self.normal)
        nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-9)
        return pos, nrm

    def stretch(self, name):
        """How much the fit lengthened (> 1) or shortened a bone's segment of this body."""
        return self.maps[name][4]

    # glTF nodes -----------------------------------------------------------------------------
    def inverse_bind(self, name):
        """Our rest pose's (the mesh is in it)."""
        return np.linalg.inv(self.ours.rig.world[name])


# --------------------------------------------------------------------------------------- textures

def source_images(glb):
    """The material's maps as PIL images: base, normal, metallic_roughness (None when absent)."""
    js = glb.js
    mat = js["materials"][0]
    pbr = mat.get("pbrMetallicRoughness", {})

    def img(ref):
        if not ref:
            return None
        tex = js["textures"][ref["index"]]
        im = js["images"][tex["source"]]
        bv = js["bufferViews"][im["bufferView"]]
        s = bv.get("byteOffset", 0)
        return Image.open(io.BytesIO(glb.bin[s:s + bv["byteLength"]])).convert("RGB")
    return {"base": img(pbr.get("baseColorTexture")), "normal": img(mat.get("normalTexture")),
            "mr": img(pbr.get("metallicRoughnessTexture")),
            "metallic": float(pbr.get("metallicFactor", 1.0)), "roughness": float(pbr.get("roughnessFactor", 1.0))}


def make_maps(src, size, aux_size):
    """The maps at their sizes ({kind: PIL image}): "albedo", and "normal" and "orm" when the source
    has them."""
    maps = {"albedo": src["base"].resize((size, size), Image.LANCZOS)}
    if src["normal"] is not None:
        maps["normal"] = src["normal"].resize((aux_size, aux_size), Image.LANCZOS)
    if src["mr"] is not None:
        mr = np.asarray(src["mr"].resize((aux_size, aux_size), Image.LANCZOS)).copy()
        mr[:, :, 0] = 255          # no occlusion: R = 1 (the glTF ORM convention, G roughness, B metal)
        maps["orm"] = Image.fromarray(mr)
    return maps


def paint_maps(fit, key, maps):
    """Step 7 (meshy_paint.paint_maps on the fitted mesh, as meshy_paint reads it from the GLB)."""
    body = meshy_paint.Body(fit.out_pos.astype(np.float32), fit.out_normal.astype(np.float32),
                            fit.src_mesh["TEXCOORD_0"].astype(np.float32), fit.src_mesh["indices"],
                            fit.weights[0], np.asarray(fit.weights[1], np.float32), fit.ours.rig.names)
    return meshy_paint.paint_maps(key, body, maps)


def write_textures(maps, key, out_dir):
    """Saves the maps (meshy_paint.save_map); {kind: file name}."""
    names = {"albedo": key + "_albedo.jpg", "normal": key + "_normal.png", "orm": key + "_orm.jpg"}
    files = {}
    for kind, im in maps.items():
        files[kind] = names[kind]
        meshy_paint.save_map(im, kind, os.path.join(out_dir, names[kind]))
    return files


# --------------------------------------------------------------------------------------- GLB writer

class GlbWriter:
    def __init__(self):
        self.bin = bytearray()
        self.js = {"asset": {"version": "2.0", "generator": "Lone Wolf Arena tools/character/meshy_fit.py"},
                   "buffers": [], "bufferViews": [], "accessors": []}

    def view(self, data, target=None):
        while len(self.bin) % 4:
            self.bin.append(0)
        v = {"buffer": 0, "byteOffset": len(self.bin), "byteLength": len(data)}
        if target:
            v["target"] = target
        self.bin.extend(data)
        self.js["bufferViews"].append(v)
        return len(self.js["bufferViews"]) - 1

    def accessor(self, arr, ctype, atype, target=None, minmax=False, normalized=False):
        arr = np.ascontiguousarray(arr)
        a = {"bufferView": self.view(arr.tobytes(), target), "componentType": ctype,
             "count": int(arr.shape[0]), "type": atype}
        if normalized:
            a["normalized"] = True
        if minmax:
            a["min"] = [float(v) for v in arr.min(0)]
            a["max"] = [float(v) for v in arr.max(0)]
        self.js["accessors"].append(a)
        return len(self.js["accessors"]) - 1

    def save(self, path):
        while len(self.bin) % 4:
            self.bin.append(0)
        self.js["buffers"] = [{"byteLength": len(self.bin)}]
        j = json.dumps(self.js, separators=(",", ":")).encode()
        j += b" " * ((4 - len(j) % 4) % 4)
        total = 12 + 8 + len(j) + 8 + len(self.bin)
        with open(path, "wb") as f:
            f.write(struct.pack("<III", 0x46546C67, 2, total))
            f.write(struct.pack("<II", len(j), 0x4E4F534A) + j)
            f.write(struct.pack("<II", len(self.bin), 0x004E4942) + bytes(self.bin))


def open_edges(pos, tris):
    """Edges of the surface with one triangle only (positions welded across UV seams): 0 for a
    closed body; the T2.5 models have open sheets (hair, hood, straps) whose back must be drawn."""
    _, weld = np.unique(np.round(pos / 1e-5).astype(np.int64), axis=0, return_inverse=True)
    f = weld.reshape(-1)[tris]
    e = np.sort(np.concatenate([f[:, [0, 1]], f[:, [1, 2]], f[:, [2, 0]]]), axis=1)
    _, count = np.unique(e, axis=0, return_counts=True)
    return int((count == 1).sum())


def write_glb(fit, key, tex_files, src_tex, path):
    o = fit.ours.rig
    w = GlbWriter()
    src = fit.src_mesh
    n_tri = len(src["indices"])
    if n_tri > MAX_TRIANGLES:
        raise SystemExit("%d triangles: over the budget of %d" % (n_tri, MAX_TRIANGLES))
    attrs = {
        "POSITION": w.accessor(fit.out_pos.astype(np.float32), 5126, "VEC3", 34962, minmax=True),
        "NORMAL": w.accessor(fit.out_normal.astype(np.float32), 5126, "VEC3", 34962),
        "TEXCOORD_0": w.accessor(src["TEXCOORD_0"].astype(np.float32), 5126, "VEC2", 34962),
        "JOINTS_0": w.accessor(fit.weights[0], 5121, "VEC4", 34962),
        "WEIGHTS_0": w.accessor(fit.weights[1], 5126, "VEC4", 34962),
    }
    idx = src["indices"].reshape(-1)
    ind = w.accessor(idx.astype(np.uint16 if idx.max() < 65535 else np.uint32),
                     5123 if idx.max() < 65535 else 5125, "SCALAR", 34963)
    ibm = np.stack([fit.inverse_bind(n).T.reshape(-1) for n in o.names]).astype(np.float32)
    ibm_acc = w.accessor(ibm, 5126, "MAT4")
    # nodes: 0 Armature, 1 the mesh, then our bones in the skin's order, with our rest exactly
    nodes = [{"name": "Armature", "children": [1, 2 + o.names.index("root")]},
             {"name": "Char_" + key, "mesh": 0, "skin": 0}]
    for n in o.names:
        node = {"name": n, "rotation": [float(v) for v in o.node[n].get("rotation", [0, 0, 0, 1])],
                "translation": [float(v) for v in o.node[n].get("translation", [0, 0, 0])]}
        kids = [2 + o.names.index(c) for c in o.names if o.parent[c] == n]
        if kids:
            node["children"] = kids
        nodes.append(node)
    images, textures = [], []

    def tex(file):
        images.append({"uri": file, "mimeType": "image/png" if file.endswith(".png") else "image/jpeg"})
        textures.append({"sampler": 0, "source": len(images) - 1})
        return len(textures) - 1
    pbr = {"baseColorTexture": {"index": tex(tex_files["albedo"])}, "metallicFactor": 0.0,
           "roughnessFactor": 0.8}
    mat = {"name": "M_Char_" + key, "pbrMetallicRoughness": pbr}
    if open_edges(fit.pos, src["indices"]) > 0:
        mat["doubleSided"] = True
    if "orm" in tex_files:
        pbr["metallicRoughnessTexture"] = {"index": tex(tex_files["orm"])}
        pbr["metallicFactor"] = 1.0
        pbr["roughnessFactor"] = 1.0
    if "normal" in tex_files:
        mat["normalTexture"] = {"index": tex(tex_files["normal"])}
    w.js.update({
        "scene": 0, "scenes": [{"name": "Scene", "nodes": [0]}], "nodes": nodes,
        "meshes": [{"name": "Char_" + key, "primitives": [{"attributes": attrs, "indices": ind, "material": 0}]}],
        "skins": [{"name": "Armature", "inverseBindMatrices": ibm_acc, "joints": [2 + i for i in range(len(o.names))]}],
        "materials": [mat], "images": images, "textures": textures,
        "samplers": [{"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 10497}],
    })
    w.save(path)
    return n_tri


# --------------------------------------------------------------------------------------- manifest

def manifest_entry(fit, key, tex_files, n_tri, sizes):
    o = fit.ours.rig
    idx, w = fit.weights
    head = fit.out_pos[idx[np.arange(len(idx)), w.argmax(1)] == o.names.index("head")]

    def arm(pos):
        return float(np.linalg.norm(pos("lowerarm_l") - pos("upperarm_l")) + np.linalg.norm(pos("hand_l") - pos("lowerarm_l")))

    def torso(pos):
        return float(np.linalg.norm(pos("neck_01") - pos("pelvis")))
    return {
        "key": key,
        "file": key + ".glb",
        "triangles": int(n_tri),
        "vertices": int(len(fit.out_pos)),
        "material": "M_Char_" + key,
        "open_edges": open_edges(fit.pos, fit.src_mesh["indices"]),
        "double_sided": open_edges(fit.pos, fit.src_mesh["indices"]) > 0,
        "textures": tex_files,
        "texture_px": sizes,
        "skeleton": "character.glb",
        "height_m": round(float(fit.out_pos[:, 1].max()), 3),
        "head_center_m": [round(float(v), 4) for v in (head.min(0) + head.max(0)) * 0.5],
        "source": {
            "hip_height_m": round(float(fit.hip[1]), 4),
            "arm_length_m": round(arm(lambda n: fit.bind_pos[n]), 4),
            "shoulder_width_m": round(float(np.linalg.norm(fit.bind_pos["upperarm_l"] - fit.bind_pos["upperarm_r"])), 4),
            "torso_m": round(torso(lambda n: fit.bind_pos[n]), 4),
        },
        "stretch": {k: round(fit.stretch(b), 3) for k, b in (
            ("thigh", "thigh_l"), ("shin", "calf_l"), ("torso", None), ("neck", "neck_01"), ("clavicle", "clavicle_l"),
            ("upperarm", "upperarm_l"), ("forearm", "lowerarm_l"), ("hand", "hand_l")) if b} | {
            "torso": round(torso(o.pos) / torso(lambda n: fit.bind_pos[n]), 3)},
        "palm_twist_deg": {k: round(v, 1) for k, v in fit.twist.items()},
    }


def update_manifest(out_dir, entry):
    path = os.path.join(out_dir, "manifest.json")
    man = {}
    if os.path.exists(path):
        man = json.load(open(path))
    man["about"] = ("Characters made in Meshy, fitted onto our skeleton by tools/character/meshy_fit.py: the bones "
                    "of character.glb as they are (names, hierarchy, rest pose), each body re-posed and "
                    "re-proportioned onto them. The clips of character.glb, anims_extra.glb and anims_extra2.glb "
                    "play on them unchanged, on an unchanged skeleton.")
    old = next((c for c in man.get("characters", []) if c.get("key") == entry["key"]), {})
    for k in KEPT_KEYS:
        if k in old and k not in entry:
            entry[k] = old[k]
    chars = [c for c in man.get("characters", []) if c.get("key") != entry["key"]]
    chars.append(entry)
    man["characters"] = sorted(chars, key=lambda c: c["key"])
    with open(path, "w") as f:
        json.dump(man, f, indent=1)
        f.write("\n")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\nWhat it writes")[0],
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("src")
    ap.add_argument("key")
    ap.add_argument("--tex", type=int, default=2048)
    ap.add_argument("--aux-tex", type=int, default=1024)
    ap.add_argument("--out", default=OUT_DIR)
    a = ap.parse_args()
    if not a.key.replace("_", "").isalnum() or not a.key.islower():
        raise SystemExit("KEY: lower-case letters, digits and _")
    os.makedirs(a.out, exist_ok=True)
    ours = Ours()
    fit = Fit(a.src, ours)
    src_tex = source_images(fit.glb)
    maps, painted = paint_maps(fit, a.key, make_maps(src_tex, a.tex, a.aux_tex))
    for line in painted:
        print("%s: painted %s" % (a.key, line), file=sys.stderr)
    files = write_textures(maps, a.key, a.out)
    n_tri = write_glb(fit, a.key, files, src_tex, os.path.join(a.out, a.key + ".glb"))
    sizes = {k: (a.tex if k == "albedo" else a.aux_tex) for k in files}
    entry = manifest_entry(fit, a.key, files, n_tri, sizes)
    update_manifest(a.out, entry)
    print(json.dumps(entry, indent=1))


if __name__ == "__main__":
    main()
