#!/usr/bin/env python3
"""Our own paint over the maps of the characters made in Meshy (assets/character/meshy/, made by
tools/character/meshy_fit.py), where Meshy copied what must not ship or left an artefact:
- MARKS: a sportswear brand's check on the shoes' side panels (NIGHT ALPHA's grey check and VOID
  PHANTOM's purple one on the white panels, GOLD STRIKE's grey one with its long brown tail on the
  yellow panels; both shoes, both sides). shoe_marks finds them as what a side panel of the panel's
  colour (PANELS) encloses, each shoe seen from either side (side_views); paint fills their texels
  with the panel around them (fill: a smooth fill from the panel's texels at the mark's edge), the
  normal and roughness maps too, so no outline is left in the light;
- PATCHES (per body): parts of a body painted over with the cloth around them: GOLD STRIKE's mirrored
  pseudo-letters down its left thigh (fill again, from the thigh's black round them) and the blurred
  picture on its left chest (a part of the map of its own: all of it, and the gutter round it, the
  colour of the jacket round it on the body). Each is a box on the map, the bones of the body part
  it is on (another part in the box is left alone) and the cloth's colour test;
- ON_BODY (per body): what else looks like a brand's mark, letters or a logo: scripts and emblems on
  the jackets, a hood, the cap, the ear cups, the socks and the key tag, a sign like initials on a
  mask, labels on the shoes' tongues, heels and soles, letters down a thigh, a sleeve and a jacket's
  front, signs on the straps and on a buckle, small pictures of a tag, rings and scribbles on the
  trousers, the rest of a check. Each is an outline drawn on the body as it is seen straight from one
  side (centimetres in our rest pose, so it runs over the seams of the map), how deep it reaches, and
  the cloth it lies on: what is not of the cloth's colour in there is painted with the cloth round it
  on the body (body_fill). The game's own motif stays: the wolf's face and claws, the paws, the flames.
The fitter runs it on every body it writes (meshy_fit.py), so a body fitted again keeps it; run
alone it paints the maps in place, and the glow map made of the base colour (meshy_glow.py) again. A
painted map has nothing left to paint: the same output every run.
Pure Python (numpy, Pillow, scipy).

usage: python3 tools/character/meshy_paint.py [KEY ...] [--check] [--dir DIR]
  KEY      the bodies (default: every body in DIR's manifest.json)
  --check  paint nothing: list the marks and patches left; exit 1 if there is one

The game's own tests of the painted maps: tests/meshy_char_unit.gd and, on the Unity copies,
Unity/Assets/WolfArena/Tests/Game/Fighters/CharacterPaintTests.cs (the marks' and the patches' texels).
"""
import argparse
import json
import os
import sys

import numpy as np
from PIL import Image
from scipy import ndimage
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from scipy.spatial import cKDTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gltf_read import Glb  # noqa: E402
import meshy_glow  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
DIR = os.path.join(ROOT, "assets", "character", "meshy")

# --- the shoes' side panels
SHOES = (("foot_l", "ball_l"), ("foot_r", "ball_r"))
# A texel is on a side of a shoe when its normal faces that way this much (the x of the unit normal).
SIDE_FACING = 0.35
# The side view's grid (m) and how many cells a gap in it may be (the texels are 1 to 2 mm apart).
CELL_M = 0.002
GAP_CELLS = 2
MARGIN_CELLS = 6
# A light texel (the panel's white): bright and grey enough.
LIGHT_VALUE = 0.68
LIGHT_SAT = 0.28
# A yellow one (GOLD STRIKE's panels): a full, bright yellow (hue in degrees). The brown of the check's
# tail (value 0.7 to 0.78) and the khaki collar over the panel (0.7) are not.
YELLOW_VALUE = 0.8
YELLOW_SAT = 0.45
YELLOW_HUE = (34.0, 56.0)
# The side panels' colour of a body whose panels are not light (panel_ok).
PANELS = {"yellow": "yellow"}
# A mark: a part of the shoe that is not light, MARK_M2 big (m^2; the checks are 4 to 10 cm^2, the
# shoes' colour blocks 20 cm^2 and more), with light round most of it, split from the shoe's other
# colours where they meet at a thin neck: (an opening of so many cells, the share of light round the
# part it leaves). NIGHT ALPHA's grey checks touch the panel's edge at the tail (3 cells); VOID
# PHANTOM's purple ones come apart from the purple blocks at 2, where the blocks are 0.6 to 0.8 light
# round, the checks 0.87 and up.
MARK_M2 = (0.0003, 0.0015)
MARK_OPENINGS = ((3, 0.7), (2, 0.85))
# How far round a mark its paint reaches into the panel (cells: its soft edge), and how many texels
# more the normal and roughness maps are filled (the check's embossed outline).
MARK_GROW = 2
AUX_GROW = 2
# A grey mark (NIGHT ALPHA's: its median saturation at most GREY_SAT) also takes the cells of its own
# grey next to it, up to TAIL_CELLS away: the tail the opening cut off where it meets the panel's
# black edge (value from the mark's 5th percentile less TAIL_VALUE_DOWN up to TAIL_VALUE_MAX). And the
# texels up to MARK_TEXEL_GROW round a mark's that are neither light nor black (value over
# BLACK_VALUE) nor coloured join it: a view keeps one texel a cell, so its edge misses some.
GREY_SAT = 0.25
TAIL_CELLS = 10
TAIL_VALUE_DOWN = 0.04
TAIL_VALUE_MAX = 0.5
MARK_TEXEL_GROW = 2
BLACK_VALUE = 0.15
# On a yellow panel the tail is a long brown line to the heel, apart from the dark blocks by yellow:
# every cell next to the mark, up to YELLOW_TAIL_CELLS away, that is neither the panel's yellow nor
# as dark as the blocks and their soft edges (value over YELLOW_TAIL_VALUE).
YELLOW_TAIL_CELLS = 40
YELLOW_TAIL_VALUE = 0.38
# Rounds of the fill (the widest mark is about 30 texels across).
FILL_ROUNDS = 300

# --- patches: body key -> [(what, the box on the map (x0, y0, x1, y1: texels of a PATCH_MAP map),
# the bones of the body part it is on (the texels of its triangles at least half on them), the
# cloth's colour test, how)]. The cloth test keeps a texel as it is when it passes: "dark" (value at
# most DARK_VALUE, a grey: max - min at most DARK_CHROMA; the letters' yellow halo is not). How:
# "in part" paints the texels in the box that fail the test, and PATCH_GROW texels round them (the
# halo), with the part's cloth round them (fill); "whole part" paints every texel of the part in the
# box, and the gutter up to GUTTER_PX round it that is nearer it than any other part (its padding: no
# old colour bleeds into the mipmaps), with the median colour of the cloth within AROUND_M of it on
# the body (other parts of the map: the part is the picture and nothing else).
DARK_VALUE = 0.24
DARK_CHROMA = 0.1
PATCH_MAP = 2048
PATCH_GROW = 3
GUTTER_PX = 8
AROUND_M = 0.03
PATCHES = {
    "yellow": [
        ("the mirrored pseudo-letters down the left thigh", (1362, 1362, 1449, 1485), ("thigh_l",), "dark", "in part"),
        ("the blurred picture on the left chest", (1765, 0, 1868, 68), ("spine_03", "clavicle_l", "upperarm_l"),
         "dark", "whole part"),
    ],
}

# --- marks on the body: body key -> [(what, the side it is seen from, the outline, how deep, the
# cloth)]. The outline: its corners in centimetres as seen straight from that side (SIDES: along the
# body's x, to its left, or z, to its front, and up; from under it: x and z), how deep: from and to
# along the look (cm), so what lies far behind or in front is left alone. Of that, one part of the
# surface is painted, one that hangs together facing the look: of those that hold PART_SHARE of the
# outline's biggest part or more, the nearest (the shoe's tongue, not the sock behind it; a stud or a
# draw-string over the cloth stays), and of it what is not hidden BEHIND_M or more behind itself (the
# hem tab, not the trousers it hangs over; the tongue, not its rolled top's back).
# The cloth (CLOTHS): the texels in the outline that are not of it are the mark; they and PATCH_GROW
# texels round them take the cloth's colour round them on the body (body_fill: the cloth's texels
# within CLOTH_M of the mark), at the outline's own edge running out over EDGE_M (where it crosses the
# cloth nothing shows; where the cloth ends there, its new edge is as soft as the map's others). At
# most LEFT_SHARE of the outline inside that edge may stay off the cloth's colour: the picture's own
# noise, not a mark. A cloth named with RAISED before it: the mark stands out in the relief too (the
# normal map), so all of the outline is painted, its texels of the cloth's colour as well.
SIDES = {"front": (0, 1, 2, 1.0), "back": (0, 1, 2, -1.0), "left": (2, 1, 0, 1.0), "right": (2, 1, 0, -1.0),
         "sole": (0, 2, 1, -1.0)}
CLOTH_M = 0.012
EDGE_M = 0.0015
LEFT_SHARE = 0.015
PART_SHARE = 0.25
BEHIND_M = 0.015
RAISED = "raised on "
OUTER_L, INNER_L, INNER_R, OUTER_R = (21.0, 40.0), (10.0, 21.0), (-21.0, -10.0), (-40.0, -21.0)   # (the shoes)
FRONT, TOE, HEEL, UNDER = (5.0, 20.0), (3.0, 20.0), (-20.0, 3.0), (-3.0, 8.0)
ON_BODY = {
    "hero_75": [
        ("the script on the right chest", "front",
         ((-19.6, 141.0), (-16.2, 141.0), (-15.7, 140.2), (-14.6, 140.2), (-11.0, 138.9), (-11.0, 137.3), (-14.2, 136.5),
          (-16.0, 135.2), (-19.6, 136.7)), FRONT, "black"),
        ("the crown on the left chest", "front",
         ((9.45, 138.4), (9.15, 137.2), (8.9, 136.0), (8.7, 134.9), (9.6, 132.7), (16.7, 133.3), (17.4, 135.2), (18.4, 138.0),
          (18.4, 140.2), (16.9, 140.2), (15.9, 138.3), (15.4, 137.3), (13.7, 139.4), (12.5, 139.2), (11.7, 137.4)),
         FRONT, "no cyan"),
        ("the small emblem on the hood's back", "back",
         ((-14.9, 155.0), (-13.4, 155.9), (-12.7, 155.7), (-12.3, 154.9), (-12.2, 153.4), (-13.2, 153.0), (-14.3, 153.3), (-14.9, 154.2)),
         (-25.0, 0.0), "plain black"),
        ("the letters down the left sleeve", "left",
         ((2.75, 148.8), (4.1, 148.8), (4.3, 147.0), (3.9, 145.6), (3.8, 144.0), (3.6, 142.2), (3.5, 140.9), (3.0, 139.2), (2.1, 139.2),
          (2.0, 140.2), (2.05, 141.4), (2.15, 142.6), (2.3, 143.8), (2.4, 145.0), (2.45, 145.9), (2.75, 146.4)), (15.0, 45.0), "black"),
        ("the small badge on the right thigh", "front",
         ((-16.6, 87.2), (-16.2, 88.2), (-14.5, 88.7), (-12.6, 89.3), (-11.3, 88.9), (-10.6, 86.2), (-9.0, 85.4), (-8.9, 83.7),
          (-9.8, 82.8), (-10.9, 82.9), (-11.7, 83.4), (-13.4, 82.7), (-15.6, 82.3), (-17.0, 83.0)), (0.0, 20.0), RAISED + "black"),
        ("the sign on the right strap", "right",
         ((-0.75, 75.6), (-0.4, 76.9), (0.1, 77.3), (0.65, 77.0), (0.45, 76.2), (0.35, 75.5), (0.1, 75.1), (-0.55, 75.1)),
         (-30.0, -12.0), "strap grey"),
        ("the sign on the left strap's end", "left", ((3.05, 67.7), (4.1, 67.6), (4.15, 65.1), (3.1, 65.1)), (12.0, 30.0), "strap grey"),
        ("the spot beside the right strap's end", "right",
         ((4.55, 71.2), (5.0, 71.9), (6.4, 71.8), (7.0, 71.3), (6.9, 70.5), (6.2, 69.9), (5.1, 70.0), (4.6, 70.4)), (-30.0, -12.0), "black"),
        ("the script on the left ankle", "left",
         ((-4.9, 12.9), (-2.4, 13.8), (0.4, 14.4), (2.5, 14.0), (2.3, 12.7), (0.0, 11.3), (-2.6, 10.2), (-4.6, 10.3)),
         (15.0, 40.0), "no cyan"),
        ("the script inside the left ankle", "right",
         ((-1.6, 12.4), (4.0, 14.3), (5.2, 13.7), (4.5, 11.9), (0.2, 10.6), (-1.6, 10.8)), INNER_L, "no cyan"),
        ("the script inside the right ankle", "left",
         ((-2.8, 11.7), (3.4, 14.1), (4.9, 13.7), (4.3, 12.1), (-0.6, 10.0), (-2.8, 10.0)), INNER_R, "no cyan"),
        ("the script on the right ankle", "right",
         ((-4.9, 13.1), (-2.4, 14.1), (0.4, 14.8), (2.5, 14.4), (2.3, 12.8), (0.0, 11.6), (-2.6, 10.8), (-4.9, 10.8)),
         (-40.0, -15.0), "no cyan"),
        ("the crown on the left heel", "back",
         ((14.7, 14.1), (17.0, 14.4), (17.8, 15.2), (18.8, 14.4), (21.1, 14.2), (20.8, 10.5), (15.2, 10.0)), HEEL, "no cyan"),
        ("the crown on the right heel", "back",
         ((-21.8, 14.1), (-19.4, 14.5), (-18.5, 15.1), (-17.6, 14.5), (-15.7, 14.1), (-14.8, 12.8), (-14.8, 10.5), (-20.8, 9.9)),
         HEEL, "no cyan"),
        ("the label on the left heel", "back", ((15.5, 9.8), (20.9, 9.8), (20.7, 5.3), (15.5, 5.3)), HEEL, "black"),
        ("the label on the right heel", "back", ((-21.2, 9.7), (-15.6, 9.7), (-15.8, 5.3), (-20.8, 5.3)), HEEL, "black"),
        ("the badge on the left tongue", "front", ((18.9, 17.9), (22.7, 17.9), (22.4, 13.7), (19.2, 13.7)), TOE, "light"),
        ("the badge on the right tongue", "front", ((-23.3, 18.1), (-19.3, 18.1), (-19.6, 13.8), (-22.9, 13.8)), TOE, "light"),
        ("the rest of the check behind the left shoe's outer panel", "left",
         ((-2.9, 9.05), (-1.1, 9.05), (-1.0, 8.05), (-1.3, 7.45), (-1.45, 6.9), (-2.9, 7.4)), OUTER_L, "black"),
        ("the rest of the check in the left shoe's outer panel", "left",
         ((-0.4, 7.95), (0.7, 8.5), (0.9, 7.4), (-0.4, 7.4)), OUTER_L, "light"),
        ("the rest of the check behind the right shoe's outer panel", "right",
         ((-2.8, 9.1), (-1.1, 9.1), (-1.1, 8.1), (-1.7, 7.9), (-2.0, 7.55), (-2.8, 7.7)), OUTER_R, "black"),
        ("the rest of the check in the right shoe's inner panel", "left",
         ((1.5, 7.75), (3.4, 8.1), (4.15, 8.05), (4.15, 6.7), (2.4, 6.7)), INNER_R, "light"),
        ("the emblem under the left sole", "sole",
         ((21.2, 7.1), (25.35, 6.75), (24.9, 4.4), (24.5, 3.45), (23.2, 3.75), (21.2, 5.4)), UNDER, "silver"),
        ("the emblem under the right sole", "sole",
         ((-26.3, 6.9), (-22.2, 7.0), (-22.2, 5.5), (-24.0, 3.9), (-25.5, 3.5), (-26.0, 4.8)), UNDER, "silver"),
        ("the letters under the left heel", "sole", ((16.2, -3.9), (20.6, -4.1), (20.9, -6.0), (18.2, -6.0), (16.2, -5.3)),
         UNDER, "grey rubber"),
        ("the letters under the right heel", "sole", ((-21.0, -4.0), (-16.6, -3.9), (-16.6, -5.3), (-18.6, -6.0), (-21.3, -6.0)),
         UNDER, "grey rubber"),
        ("the sign on the mask's front", "front",
         ((-4.3, 160.1), (-2.9, 160.1), (-1.4, 159.0), (0.9, 159.0), (2.4, 160.1), (3.7, 160.1), (3.7, 158.6), (2.5, 157.2), (2.4, 154.9),
          (-2.7, 154.9), (-2.8, 157.2), (-4.3, 158.6)), FRONT, "black"),
        ("the small signs down the jacket's right front", "front",
         ((-10.4, 134.8), (-9.4, 134.8), (-9.15, 134.0), (-8.95, 133.0), (-8.8, 132.0), (-8.6, 129.0), (-8.7, 128.4), (-10.0, 128.4),
          (-10.4, 131.0)), FRONT, "black"),
        ("the small emblem inside the right sock", "left", ((1.2, 16.25), (-0.4, 16.25), (-0.4, 15.05), (1.2, 15.15)), INNER_R, "black"),
        ("the script under the left toe", "sole",
         ((22.8, 21.35), (23.3, 21.35), (23.95, 20.8), (24.6, 20.55), (25.35, 20.3), (25.55, 20.85), (26.1, 20.9), (26.35, 20.45), (26.65, 20.2),
          (26.5, 19.9), (25.85, 19.9), (25.45, 19.65), (25.0, 19.7), (24.25, 19.95), (23.4, 20.35), (22.8, 21.0)), UNDER, "grey rubber"),
        ("the script under the right toe", "sole",
         ((-23.45, 21.35), (-23.95, 21.35), (-24.6, 20.8), (-25.25, 20.55), (-26.0, 20.3), (-26.2, 20.85), (-26.75, 20.9), (-27.0, 20.45),
          (-27.3, 20.2), (-27.15, 19.9), (-26.5, 19.9), (-26.1, 19.65), (-25.65, 19.7), (-24.9, 19.95), (-24.05, 20.35), (-23.45, 21.0)),
         UNDER, "grey rubber"),
    ],
    "orange": [
        ("the check's strip on the left shoe's outer panel", "left",
         ((-0.6, 8.0), (1.6, 8.35), (3.0, 8.6), (6.3, 7.8), (6.3, 5.6), (3.4, 5.6), (0.3, 7.0)), OUTER_L, "grey panel"),
        ("the check's strip on the left shoe's inner panel", "right",
         ((1.2, 7.9), (3.3, 8.25), (6.0, 8.1), (9.1, 7.4), (9.1, 5.2), (6.4, 5.2), (1.9, 6.9)), INNER_L, "grey panel"),
        ("the check's strip on the right shoe's inner panel", "left",
         ((1.2, 7.9), (3.3, 8.2), (6.0, 8.1), (9.1, 7.4), (9.1, 5.2), (6.4, 5.2), (1.9, 6.9)), INNER_R, "grey panel"),
        ("the check's strip on the right shoe's outer panel", "right",
         ((-0.4, 7.75), (1.7, 8.25), (3.4, 8.5), (6.6, 8.3), (6.6, 5.7), (3.4, 5.5), (0.5, 6.8)), OUTER_R, "grey panel"),
        ("the letters down the right thigh", "front",
         ((-18.9, 77.4), (-15.2, 77.4), (-15.2, 69.6), (-16.4, 65.0), (-16.8, 58.0), (-17.6, 53.6), (-20.0, 53.6), (-19.8, 60.0),
          (-19.2, 66.0)), (0.0, 20.0), "cold black"),
        ("the small picture on the right thigh", "front",
         ((-16.9, 84.8), (-15.6, 85.4), (-14.5, 85.2), (-13.6, 84.3), (-12.7, 84.9), (-12.0, 84.7), (-11.5, 83.3), (-10.7, 81.8),
          (-10.9, 80.7), (-12.6, 80.4), (-14.4, 80.2), (-15.5, 80.4), (-16.9, 81.0)), (0.0, 20.0), "cold black"),
        ("the small picture on the left thigh", "front",
         ((9.6, 84.2), (10.9, 84.7), (11.9, 85.2), (12.3, 86.4), (12.9, 87.7), (14.0, 87.7), (14.3, 85.7), (15.3, 85.2), (15.8, 83.0),
          (14.8, 82.9), (13.0, 83.0), (12.0, 82.9), (11.3, 82.2), (10.3, 82.3), (9.6, 83.0)), (0.0, 20.0), "cold black"),
        ("the triangle and the stroke on the left chest", "front",
         ((12.75, 146.4), (14.0, 145.6), (17.4, 145.1), (17.4, 143.9), (15.4, 142.2), (15.0, 141.3), (12.7, 138.9), (12.0, 139.1),
          (12.15, 142.0), (12.45, 145.0)),
         FRONT, "pale cloth"),
        ("the strokes under the chest pocket", "front",
         ((8.6, 125.6), (9.7, 125.85), (10.4, 126.1), (11.3, 126.25), (11.3, 125.1), (9.9, 122.9), (9.9, 121.3), (8.5, 121.3)),
         (0.0, 20.0), "white cloth"),
        ("the badge on the left tongue", "front", ((18.4, 19.3), (21.7, 19.3), (21.5, 15.9), (18.7, 15.9)), TOE, "orange"),
        ("the badge on the right tongue", "front", ((-22.3, 19.3), (-19.4, 19.3), (-19.5, 15.8), (-22.1, 15.8)), TOE, "orange"),
        ("the letters on the left hem tab", "front", ((8.9, 106.15), (12.0, 106.1), (12.3, 100.9), (9.3, 101.0)), FRONT, "full orange"),
        ("the letters on the right hem tab", "front", ((-12.2, 106.1), (-9.0, 106.15), (-9.4, 101.4), (-12.4, 101.4)), FRONT, "full orange"),
    ],
    "purple": [
        ("the rest of the check in the left shoe's inner panel", "right",
         ((1.35, 8.05), (2.6, 8.3), (5.2, 7.4), (5.2, 5.6), (4.0, 5.6), (3.0, 6.4), (2.0, 7.2), (1.4, 7.6)), INNER_L, "light"),
        ("the rest of the check in the right shoe's outer panel", "right",
         ((3.2, 8.5), (4.7, 8.5), (4.7, 4.6), (3.2, 4.6)), OUTER_R, "light"),
        ("the label on the left tongue", "front", ((18.5, 17.8), (22.3, 17.8), (21.8, 14.5), (19.0, 14.5)), TOE, "light"),
        ("the label on the right tongue", "front", ((-23.2, 18.6), (-19.3, 18.6), (-19.9, 14.6), (-22.6, 14.6)), TOE, "light"),
        ("the emblem on the left chest", "front",
         ((8.2, 140.6), (12.9, 141.1), (17.9, 140.9), (17.9, 138.4), (16.6, 136.9), (16.2, 135.3), (12.0, 134.5), (10.6, 134.5),
          (9.6, 134.9), (8.2, 135.4)), FRONT, "lilac"),
    ],
    "yellow": [
        ("the badge on the cap's front", "front",
         ((-3.5, 176.6), (-0.3, 177.4), (2.6, 176.6), (2.6, 172.9), (-0.6, 172.45), (-3.5, 172.9)), (0.0, 20.0), "dark"),
        ("the script on the right chest", "front",
         ((-19.35, 140.6), (-15.2, 140.6), (-10.4, 139.6), (-10.4, 137.6), (-15.6, 134.3), (-19.2, 134.3)), FRONT, "dark grey"),
        ("the blurred emblem on the left ear cup", "front",
         ((5.9, 151.2), (6.2, 152.1), (7.0, 152.6), (8.2, 152.6), (8.3, 151.6), (7.7, 150.6), (7.3, 149.4), (6.6, 149.2), (5.9, 149.9)),
         (6.2, 20.0), "shell yellow"),
        ("the blurred emblem on the right ear cup", "front",
         ((-8.9, 152.7), (-7.5, 152.7), (-6.2, 152.4), (-5.9, 151.5), (-5.9, 150.2), (-6.4, 149.2), (-7.7, 149.1), (-8.4, 150.2),
          (-8.9, 151.5)), (6.2, 20.0), "shell yellow"),
        ("the blurred picture on the jacket's right front", "front",
         ((-7.0, 129.9), (-8.2, 129.9), (-9.6, 129.2), (-10.0, 128.3), (-10.6, 127.7), (-13.4, 127.7), (-14.5, 126.9), (-14.3, 125.2),
          (-13.6, 123.4), (-12.9, 122.0), (-11.2, 121.6), (-8.6, 120.0), (-8.2, 120.2), (-8.2, 122.4), (-7.75, 124.2),
          (-7.3, 125.4), (-6.75, 126.6), (-6.75, 128.4), (-6.85, 129.2)), FRONT, "cold black"),
        ("the small picture on the right thigh", "front",
         ((-16.5, 87.2), (-15.3, 87.3), (-13.4, 86.9), (-12.0, 87.5), (-11.5, 87.3), (-11.5, 85.5), (-9.3, 83.4), (-9.3, 82.5),
          (-10.4, 82.4), (-12.2, 83.0), (-13.8, 82.3), (-16.3, 82.3), (-16.5, 84.0)), (0.0, 20.0), "black"),
        ("the spot under it", "front", ((-16.1, 78.3), (-14.7, 78.3), (-14.7, 76.4), (-16.1, 76.4)), (0.0, 20.0), "cold black"),
        ("the rest of the letters on the left thigh", "front",
         ((5.2, 69.4), (9.6, 71.4), (11.2, 71.4), (11.3, 68.0), (7.3, 65.7), (5.5, 65.7)), (0.0, 20.0), "cold black"),
        ("the scribble on the back of the left thigh", "back",
         ((7.2, 69.6), (7.2, 70.6), (10.0, 72.3), (10.8, 71.6), (10.2, 70.3), (12.4, 70.3), (14.6, 70.5), (17.4, 71.2), (18.0, 70.3),
          (14.8, 69.0), (13.2, 68.6), (10.2, 68.6), (9.0, 69.6)), (-25.0, 0.0), "black"),
        ("the scribble on the back of the right thigh", "back",
         ((-12.3, 72.9), (-10.4, 72.9), (-10.4, 69.2), (-12.1, 69.2), (-12.4, 70.2), (-14.1, 70.3), (-14.0, 71.4), (-12.5, 71.4)),
         (-25.0, 0.0), "cold black"),
        ("the spot on the jacket's right side", "right", ((-6.2, 118.4), (-4.0, 118.4), (-3.8, 116.4), (-6.2, 116.3)), (-25.0, -8.0),
         "cold black"),
        ("the letters on the key tag", "front",
         ((12.3, 86.2), (15.1, 85.9), (16.6, 80.9), (15.7, 79.7), (12.7, 79.7), (12.1, 81.5)), (12.0, 20.0), "gold"),
        ("the badge on the left tongue", "front", ((18.4, 18.8), (22.2, 18.8), (22.2, 14.9), (18.4, 14.9)), TOE, "bright"),
        ("the badge on the right tongue", "front", ((-23.1, 18.8), (-19.3, 18.8), (-19.3, 14.9), (-23.1, 14.9)), TOE, "bright"),
        ("the ring and the dot on the left sock", "left", ((1.35, 18.3), (-1.75, 18.3), (-1.75, 16.45), (1.35, 16.65)), OUTER_L, "dark"),
        ("the small emblem inside the left sock", "right", ((-0.45, 17.6), (1.3, 17.6), (1.3, 15.65), (-0.45, 15.5)), INNER_L, "dark"),
        ("the small emblem inside the right sock", "left", ((1.35, 17.8), (-0.35, 17.8), (-0.35, 15.55), (1.35, 15.75)), INNER_R, "dark"),
        ("the ring on the right thigh", "front", ((-17.4, 73.2), (-15.7, 73.2), (-15.7, 71.4), (-17.4, 71.4)), (0.0, 20.0), "dark"),
        ("the signs on the belt's buckle", "front", ((0.15, 106.5), (2.3, 106.5), (2.3, 105.6), (1.3, 105.5), (0.15, 105.5)), FRONT, "dark"),
    ],
}


def unit_rows(v):
    return v / np.maximum(np.linalg.norm(v, axis=1, keepdims=True), 1e-12)


class Body:
    """A fitted body's mesh: positions (our rest pose), normals, UVs, triangles, skin weights by bone."""

    def __init__(self, pos, nor, uv, tris, joints, weights, names):
        self.pos = np.asarray(pos, np.float64)
        self.nor = unit_rows(np.asarray(nor, np.float64))
        self.uv = np.asarray(uv, np.float64)
        self.tris = np.asarray(tris, np.int64).reshape(-1, 3)
        joints = np.asarray(joints, np.int64)
        weights = np.asarray(weights, np.float64)
        self.w = np.zeros((len(self.pos), len(names)))
        for k in range(joints.shape[1]):
            np.add.at(self.w, (np.arange(len(self.pos)), joints[:, k]), weights[:, k])
        self.names = list(names)
        self._places = None
        self._covered = {}

    def parts(self, tris):
        """The parts of the surface that some triangles (their numbers) make: a number for each of them,
        the same for those that hang together by their corners' places (a seam of the map splits a corner
        in two at one place)."""
        if self._places is None:
            self._places = np.unique(np.round(self.pos / 2e-5).astype(np.int64), axis=0, return_inverse=True)[1].reshape(-1)
        t = self._places[self.tris[tris]]
        n = int(self._places.max()) + 1
        joined = coo_matrix((np.ones(2 * len(t)), (np.r_[t[:, 0], t[:, 1]], np.r_[t[:, 1], t[:, 2]])), shape=(n, n))
        return connected_components(joined, directed=False)[1][t[:, 0]]

    @classmethod
    def from_glb(cls, glb_path):
        g = Glb(glb_path)
        js = g.js
        prim = js["meshes"][0]["primitives"][0]
        at = prim["attributes"]
        return cls(g.accessor(at["POSITION"]), g.accessor(at["NORMAL"]), g.accessor(at["TEXCOORD_0"]),
                   g.accessor(prim["indices"]), g.accessor(at["JOINTS_0"]), g.accessor(at["WEIGHTS_0"]),
                   [js["nodes"][j]["name"] for j in js["skins"][0]["joints"]])

    def covered(self, size):
        """The texels of a size x size map that any triangle covers (the rest is the gutter)."""
        if size not in self._covered:
            self._covered[size] = texel_mask(self.texels(np.ones(len(self.tris), bool), size)[0], size)
        return self._covered[size]

    def weight(self, bones):
        return self.w[:, [self.names.index(b) for b in bones]].sum(1)

    def texels(self, tri_sel, size):
        """Every texel (centre) of a size x size map that the chosen triangles cover: its pixel
        (x, y), its place and normal on the body (barycentric) and its triangle."""
        out_px, out_p, out_n, out_t = [], [], [], []
        for t in np.nonzero(tri_sel)[0]:
            tri = self.tris[t]
            uvp = self.uv[tri] * size
            lo = np.floor(uvp.min(0)).astype(int)
            hi = np.ceil(uvp.max(0)).astype(int)
            xs, ys = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
            c = np.stack([xs.ravel() + 0.5, ys.ravel() + 0.5], 1)
            a = uvp[0]
            m = np.array([uvp[1] - a, uvp[2] - a]).T
            det = np.linalg.det(m)
            if abs(det) < 1e-9:
                continue
            l12 = np.linalg.solve(m, (c - a).T).T
            bary = np.column_stack([1.0 - l12.sum(1), l12])
            ok = (bary >= -1e-6).all(1)
            if not ok.any():
                continue
            bary = bary[ok]
            out_px.append(np.floor(c[ok]).astype(np.int64))
            out_p.append(bary @ self.pos[tri])
            out_n.append(bary @ self.nor[tri])
            out_t.append(np.full(len(bary), t))
        if not out_px:
            return np.zeros((0, 2), np.int64), np.zeros((0, 3)), np.zeros((0, 3)), np.zeros(0, np.int64)
        px = np.clip(np.concatenate(out_px), 0, size - 1)
        return px, np.concatenate(out_p), unit_rows(np.concatenate(out_n)), np.concatenate(out_t)


def light(rgb):
    """Light and greyish texels (rgb in 0..255, (n, 3))."""
    v, s = value_sat(rgb)
    return (v >= LIGHT_VALUE) & (s <= LIGHT_SAT)


def yellow(rgb):
    """Bright, full yellow texels (rgb in 0..255, (n, 3))."""
    v, s = value_sat(rgb)
    r, g, b = (rgb[..., i].astype(np.float64) for i in range(3))
    hue = 60.0 * (g - b) / np.maximum(r - b, 1e-6)         # (red the most, blue the least: checked)
    return (v >= YELLOW_VALUE) & (s >= YELLOW_SAT) & (r >= g) & (g >= b) & (hue >= YELLOW_HUE[0]) & (hue <= YELLOW_HUE[1])


def panel_ok(rgb, panel):
    """The texels of a side panel's colour ("light", "yellow")."""
    return yellow(rgb) if panel == "yellow" else light(rgb)


def side_views(body, img):
    """Each shoe seen from either side: [(name, texel index arrays per cell, the view's grids)].
    A view's cells hold the outermost texel facing it (the panel, not the lining behind)."""
    size = img.shape[0]
    views = []
    for s, bones in enumerate(SHOES):
        tri_sel = body.weight(bones)[body.tris].mean(1) >= 0.5
        px, p, n, _ = body.texels(tri_sel, size)
        for sgn in (1.0, -1.0):
            sel = np.nonzero(n[:, 0] * sgn > SIDE_FACING)[0]
            if len(sel) == 0:
                continue
            q = p[sel]
            z0, y0 = q[:, 2].min(), q[:, 1].min()
            cu = ((q[:, 2] - z0) / CELL_M).astype(np.int64) + MARGIN_CELLS     # (room round the shoe)
            cv = ((q[:, 1] - y0) / CELL_M).astype(np.int64) + MARGIN_CELLS
            w, h = int(cu.max()) + 1 + MARGIN_CELLS, int(cv.max()) + 1 + MARGIN_CELLS
            cell = cv * w + cu
            order = np.lexsort((-q[:, 0] * sgn, cell))        # per cell, the outermost first
            first = np.ones(len(order), bool)
            first[1:] = cell[order][1:] != cell[order][:-1]
            top = sel[order[first]]
            grid_idx = np.full(w * h, -1, np.int64)
            grid_idx[cell[order[first]]] = top
            views.append({"name": "%s %s" % ("left" if s == 0 else "right", "+X" if sgn > 0 else "-X"),
                          "px": px, "texel": sel, "cell": cell, "grid": grid_idx.reshape(h, w), "w": w, "h": h})
    return views


def view_marks(view, img, panel="light"):
    """The marks a view shows: ([a boolean grid each], every cell to paint, the panel's cells). A mark
    is a part of the shoe that is not of the panel's colour and that a panel all but encloses: the
    shoe's other colours split from it where they meet at a thin neck (MARK_OPENINGS), the part MARK_M2
    big with the panel round most of it; its tail, lost to the opening, grows back from it over cells
    of no other part (cells to paint, even the few it leaves apart)."""
    grid = view["grid"]
    seen = grid >= 0
    rgb = np.zeros(grid.shape + (3,), np.uint8)
    px = view["px"]
    rgb[seen] = img[px[grid[seen], 1], px[grid[seen], 0]]
    is_light = np.zeros(grid.shape, bool)
    is_light[seen] = panel_ok(rgb[seen], panel)
    # cells the view has no texel for, inside the shoe: as their neighbours (a gap in the sampling)
    covered = ndimage.binary_closing(seen, iterations=GAP_CELLS) | seen
    gap = covered & ~seen
    is_light |= gap & ndimage.binary_dilation(is_light, iterations=GAP_CELLS)
    other = covered & ~is_light
    disk = ndimage.generate_binary_structure(2, 1)
    found = np.zeros(grid.shape, bool)
    for cells, enough in MARK_OPENINGS:
        parts = ndimage.binary_opening(other, structure=disk, iterations=cells)
        lab, n = ndimage.label(parts)
        for k in range(1, n + 1):
            m = lab == k
            area = m.sum() * CELL_M * CELL_M
            ring = ndimage.binary_dilation(m, iterations=2) & ~m          # (outside the shoe: not light)
            enclosed = (ring & is_light).sum() / max(1, ring.sum())
            if not (MARK_M2[0] <= area <= MARK_M2[1]) or enclosed < enough:
                continue
            rest = ndimage.binary_dilation(parts & ~m, iterations=1)
            found |= m | (ndimage.binary_dilation(m, iterations=cells + 2) & other & ~rest)
    lab, n = ndimage.label(found)
    marks = [lab == k for k in range(1, n + 1) if (lab == k).sum() * CELL_M * CELL_M >= MARK_M2[0] * 0.5]
    # a grey mark's tail: the cells of its own grey next to it (the panel's edge is black); on a yellow
    # panel the brown line it runs out in
    val, sat = value_sat(rgb)
    for i, m in enumerate(marks):
        core = m & seen & (val < TAIL_VALUE_MAX)
        if panel == "yellow":
            like, far = seen & ~is_light & (val > YELLOW_TAIL_VALUE), YELLOW_TAIL_CELLS
        elif core.any() and np.median(sat[core]) <= GREY_SAT:
            like = seen & ~is_light & (val >= np.percentile(val[core], 5) - TAIL_VALUE_DOWN) & (val <= TAIL_VALUE_MAX) \
                & (sat <= GREY_SAT)
            far = TAIL_CELLS
        else:
            continue
        g = m
        for _ in range(far):
            g = ndimage.binary_dilation(g) & (like | m)
        marks[i] = g
        found |= g
    return marks, found, is_light


def value_sat(rgb):
    """Value and saturation (0..1) of rgb (0..255, any shape (..., 3))."""
    c = rgb.astype(np.float64) / 255.0
    v = c.max(-1)
    return v, np.where(v > 1e-6, (v - c.min(-1)) / np.maximum(v, 1e-6), 0.0)


def shoe_marks(body, img, panel="light"):
    """[(view name, area m^2)] of the marks on a body's shoes (img: its base colour map, an array)."""
    out = []
    for v in side_views(body, img):
        marks, _, _ = view_marks(v, img, panel)
        out += [(v["name"], float(m.sum() * CELL_M * CELL_M)) for m in marks]
    return out


def fill(img, mask, source):
    """img with the texels of mask filled smoothly from the texels of source next to them (a
    harmonic fill: each masked texel the mean of its masked or source neighbours, many rounds),
    every channel, each patch of the mask on its own. Texels outside both are not used (another
    island, the map's gutter)."""
    if not mask.any():
        return img
    out = img.astype(np.float64)
    lab, _ = ndimage.label(mask)
    for sl in ndimage.find_objects(lab):
        pad = 4
        y0, y1 = max(sl[0].start - pad, 0), min(sl[0].stop + pad, img.shape[0])
        x0, x1 = max(sl[1].start - pad, 0), min(sl[1].stop + pad, img.shape[1])
        m = mask[y0:y1, x0:x1]
        src = source[y0:y1, x0:x1] & ~m
        sub = out[y0:y1, x0:x1]
        ring = ndimage.binary_dilation(m, iterations=2) & src
        sub[m] = np.median(sub[ring], axis=0) if ring.any() else sub[~m].mean(0)
        wgt = (src | m).astype(np.float64)
        wgt[0, :] = wgt[-1, :] = 0.0               # (np.roll wraps round: the box's edge gives nothing)
        wgt[:, 0] = wgt[:, -1] = 0.0
        for _ in range(FILL_ROUNDS):
            acc = np.zeros_like(sub)
            cnt = np.zeros(m.shape)
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                acc += np.roll(sub * wgt[..., None], (dy, dx), (0, 1))
                cnt += np.roll(wgt, (dy, dx), (0, 1))
            upd = m & (cnt > 0)
            sub[upd] = acc[upd] / cnt[upd][:, None]
        out[y0:y1, x0:x1] = sub
    return np.clip(np.rint(out), 0, 255).astype(np.uint8)


def mark_texels(body, img, panel_colour="light"):
    """Masks (the base colour map's size) of the texels to paint over a body's shoe marks and of the
    panel round them, and the marks found [(view, m^2)]."""
    big = img.shape[0]
    mask = np.zeros((big, big), bool)
    panel = np.zeros((big, big), bool)
    found = []
    for v in side_views(body, img):
        marks, cells, is_light = view_marks(v, img, panel_colour)
        found += [(v["name"], float(m.sum() * CELL_M * CELL_M)) for m in marks]
        if not cells.any():
            continue
        grown = cells | (ndimage.binary_dilation(cells, iterations=MARK_GROW) & is_light)   # (its soft edge)
        ring = ndimage.binary_dilation(grown, iterations=3) & ~grown
        hit = grown.reshape(-1)[v["cell"]]
        near = ring.reshape(-1)[v["cell"]]
        px = v["px"][v["texel"]]
        mask[px[hit, 1], px[hit, 0]] = True
        panel[px[near, 1], px[near, 0]] = True
    is_light = panel_ok(img.reshape(-1, 3), panel_colour).reshape(big, big)
    if mask.any():
        val, sat = value_sat(img)
        mask |= ndimage.binary_dilation(mask, iterations=MARK_TEXEL_GROW) & ~is_light & (val > BLACK_VALUE) \
            & (sat <= GREY_SAT)
    panel &= is_light & ~mask
    return mask, panel, found


def patch_texels(key, body, img):
    """The texels of a body's PATCHES (the base colour map's size): those to fill and the cloth's
    round them ("in part"), those to paint one colour ([(mask, rgb)], "whole part"), and
    [(what, texels)]."""
    size = img.shape[0]
    mask = np.zeros((size, size), bool)
    cloth = np.zeros((size, size), bool)
    flat = []
    done = []
    uvp = body.uv[body.tris] * size
    for what, box, bones, test, how in PATCHES.get(key, []):
        x0, y0, x1, y1 = (int(round(v * size / PATCH_MAP)) for v in box)
        cen = uvp.mean(1)
        part = ((cen[:, 0] >= x0) & (cen[:, 0] <= x1) & (cen[:, 1] >= y0) & (cen[:, 1] <= y1)
                & (body.weight(bones)[body.tris].mean(1) >= 0.5))
        px, p, _, _ = body.texels(part, size)
        inb = (px[:, 0] >= x0) & (px[:, 0] <= x1) & (px[:, 1] >= y0) & (px[:, 1] <= y1)
        px, p = px[inb], p[inb]
        ok = cloth_ok(img[px[:, 1], px[:, 0]], test)
        m = np.zeros((size, size), bool)
        if how == "in part":
            on = np.zeros((size, size), bool)
            on[px[:, 1], px[:, 0]] = True
            on |= ndimage.binary_closing(on, iterations=1)      # (texels between its triangles too)
            m[px[~ok, 1], px[~ok, 0]] = True
            m = ndimage.binary_dilation(m, iterations=PATCH_GROW) & on
            c = on & ~m
            mask |= m
            cloth |= c
        elif how == "whole part":
            if ok.all():
                done.append((what, 0))
                continue
            m[px[:, 1], px[:, 0]] = True
            # the gutter round it: texels no triangle covers, nearer it than any other part
            g0, g1 = max(x0 - GUTTER_PX - 2, 0), min(x1 + GUTTER_PX + 3, size)
            h0, h1 = max(y0 - GUTTER_PX - 2, 0), min(y1 + GUTTER_PX + 3, size)
            near = ((uvp[:, :, 0].max(1) >= g0) & (uvp[:, :, 0].min(1) <= g1)
                    & (uvp[:, :, 1].max(1) >= h0) & (uvp[:, :, 1].min(1) <= h1))
            cpx, _, _, _ = body.texels(near, size)
            covered = np.zeros((size, size), bool)
            covered[cpx[:, 1], cpx[:, 0]] = True
            win = (slice(h0, h1), slice(g0, g1))
            ours = m[win]
            d_ours = ndimage.distance_transform_edt(~ours)
            others = covered[win] & ~ours
            d_others = ndimage.distance_transform_edt(~others) if others.any() else np.full(ours.shape, np.inf)
            m[win] |= ~covered[win] & (d_ours <= GUTTER_PX) & (d_ours < d_others)
            # the cloth round it on the body: texels of the other triangles near it in 3D
            tree = cKDTree(p)
            lo, hi = p.min(0) - AROUND_M, p.max(0) + AROUND_M
            close = ((body.pos >= lo) & (body.pos <= hi)).all(1)[body.tris].any(1) & ~part
            qx, q, _, _ = body.texels(close, size)
            d, _ = tree.query(q)
            rgb = img[qx[:, 1], qx[:, 0]]
            keep = (d <= AROUND_M) & cloth_ok(rgb, test)
            if not keep.any():
                raise SystemExit("%s: no cloth round %s" % (key, what))
            flat.append((m, np.median(rgb[keep].astype(np.float64), axis=0)))
        else:
            raise ValueError(how)
        done.append((what, int(m.sum())))
    return mask, cloth & ~mask, flat, [(w, n) for w, n in done if n > 0]


# The cloths' colours (red, green, blue in 0..255: which texels are of the cloth), and those the paint
# is mixed of where that is less (the crown's black, not the draw-string's grey beads beside it; the
# full orange of a tongue and a tab, not the letters' blurred edges).
CLOTHS = {
    "dark": lambda r, g, b: (np.maximum(np.maximum(r, g), b) <= DARK_VALUE * 255.0)
    & (np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b) <= DARK_CHROMA * 255.0),
    "dark grey": lambda r, g, b: CLOTHS["dark"](r, g, b) & (np.maximum(np.maximum(r, g), b) >= 15.0),   # (not a script's shadow)
    "black": lambda r, g, b: (np.maximum(np.maximum(r, g), b) <= 40.0) & (np.maximum(g, b) - r <= 14.0),
    "cold black": lambda r, g, b: (np.maximum(np.maximum(r, g), b) <= DARK_VALUE * 255.0) & (r - b <= 5.0),
    "no cyan": lambda r, g, b: np.maximum(g, b) - r <= 14.0,
    "plain black": lambda r, g, b: np.maximum(g, b) - r <= 8.0,
    "light": lambda r, g, b: light(np.stack([r, g, b], -1)),
    "bright": lambda r, g, b: r >= 208.0,
    "gold": lambda r, g, b: (r >= 188.0) & (r - b >= 140.0),
    "shell yellow": lambda r, g, b: (r >= 164.0) & (r - b >= 132.0),
    "orange": lambda r, g, b: (r >= 140.0) & (r - b >= 84.0),
    "full orange": lambda r, g, b: (r >= 150.0) & (r - b >= 120.0),
    "lilac": lambda r, g, b: b >= 145.0,
    "white cloth": lambda r, g, b: b >= 156.0,
    "pale cloth": lambda r, g, b: (b >= 180.0) & (b - r >= 4.0),   # (the jacket in the light: not the grey in the triangle)
    "grey panel": lambda r, g, b: (np.maximum(r, b) >= 88.0) & (b >= 74.0),
    "silver": lambda r, g, b: g >= 136.0,
    "strap grey": lambda r, g, b: (r >= 40.0) & (b <= 82.0) & (b - r <= 28.0),
    "grey rubber": lambda r, g, b: g >= 88.0,
}
MIXED_OF = {
    "no cyan": lambda r, g, b: (np.maximum(g, b) - r <= 14.0) & (np.maximum(np.maximum(r, g), b) <= 60.0),
    "orange": lambda r, g, b: (r >= 158.0) & (r - b >= 112.0),
    "full orange": lambda r, g, b: (r >= 168.0) & (r - b >= 150.0),
}


def cloth_ok(rgb, test, rules=None):
    c = rgb.astype(np.float64)
    return (rules or CLOTHS).get(test, CLOTHS[test])(c[..., 0], c[..., 1], c[..., 2])


def in_outline(q, corners):
    """Which points (n, 2) lie inside an outline (its corners, in order)."""
    c = np.asarray(corners, np.float64)
    inside = np.zeros(len(q), bool)
    for (x0, y0), (x1, y1) in zip(c, np.roll(c, -1, axis=0)):
        cross = (y0 > q[:, 1]) != (y1 > q[:, 1])
        if cross.any():
            at = x0 + (q[:, 1] - y0) * (x1 - x0) / (y1 - y0 if y1 != y0 else 1.0)
            inside ^= cross & (q[:, 0] < at)
    return inside


def to_outline(q, corners):
    """How far points (n, 2) are from an outline's nearest side."""
    c = np.asarray(corners, np.float64)
    best = np.full(len(q), np.inf)
    for a, b in zip(c, np.roll(c, -1, axis=0)):
        s = np.clip(((q - a) @ (b - a)) / max(((b - a) ** 2).sum(), 1e-12), 0.0, 1.0)
        best = np.minimum(best, np.linalg.norm(q - a - s[:, None] * (b - a), axis=1))
    return best


def behind(q, depth, corners, depths):
    """Which points (their places across the look (n, 2), how near they are to the looker (n)) lie
    BEHIND_M or more behind one of some triangles (their corners' places (m, 3, 2) and nearness (m, 3))."""
    out = np.zeros(len(q), bool)
    for c, d in zip(corners, depths):
        m = np.array([c[1] - c[0], c[2] - c[0]]).T
        at = np.nonzero(~out & (q >= c.min(0)).all(1) & (q <= c.max(0)).all(1))[0]
        if len(at) == 0 or abs(np.linalg.det(m)) < 1e-12:
            continue
        s = np.linalg.solve(m, (q[at] - c[0]).T).T
        over = (s >= 0.0).all(1) & (s.sum(1) <= 1.0) & (d[0] + s @ (d[1:] - d[0]) - depth[at] >= BEHIND_M)
        out[at[over]] = True
    return out


def on_body_texels(key, body, img):
    """A body's ON_BODY marks on its base colour map: [(what, the texels to paint (n, 2), their places
    on the body, how much of the paint each takes (1, less at the outline's edge), the cloth's texels
    round them (m, 2), their places)], those with something left to paint only. A texel of the gutter
    beside one of the body's counts as it does: the picture is read there too, along a seam."""
    size = img.shape[0]
    out = []
    for what, side, corners, deep, test in ON_BODY.get(key, []):
        raised, test = test.startswith(RAISED), test.removeprefix(RAISED)
        iu, iv, iw, sgn = SIDES[side]
        cm = np.asarray(corners) / 100.0
        lo, hi = cm.min(0) - CLOTH_M, cm.max(0) + CLOTH_M
        c = body.pos[body.tris]
        near = ((c[:, :, iu].max(1) >= lo[0]) & (c[:, :, iu].min(1) <= hi[0]) & (c[:, :, iv].max(1) >= lo[1])
                & (c[:, :, iv].min(1) <= hi[1]) & (c[:, :, iw].max(1) >= deep[0] / 100.0) & (c[:, :, iw].min(1) <= deep[1] / 100.0))
        px, p, n, t = body.texels(near, size)
        faces = (n[:, iw] * sgn > 0.0) & (p[:, iw] >= deep[0] / 100.0) & (p[:, iw] <= deep[1] / 100.0)
        px, p, t = px[faces], p[faces], t[faces]
        within = in_outline(p[:, (iu, iv)], cm)
        if not within.any():
            raise SystemExit("%s: nothing of the body under %s" % (key, what))
        facing = np.unique(t)
        part = body.parts(facing)[np.searchsorted(facing, t)]
        held = np.bincount(part[within])
        large = np.nonzero(held >= PART_SHARE * held.max())[0]
        main = part == max(large, key=lambda k: sgn * p[within & (part == k), iw].mean())
        c = body.pos[body.tris[np.unique(t[main])]]
        main[main] = ~behind(p[main][:, (iu, iv)], sgn * p[main, iw], c[:, :, (iu, iv)], sgn * c[:, :, iw])
        px, p, within = px[main], p[main], within[main]
        beside = ndimage.binary_dilation(texel_mask(px, size), np.ones((3, 3), bool)) & ~body.covered(size)
        bx = np.argwhere(beside)[:, ::-1]
        of = cKDTree(px).query(bx)[1] if len(bx) else np.zeros(0, np.int64)
        px, p, within = np.concatenate([px, bx]), np.concatenate([p, p[of]]), np.concatenate([within, within[of]])
        ok = cloth_ok(img[px[:, 1], px[:, 0]], test)
        full = np.clip(to_outline(p[:, (iu, iv)], cm) / EDGE_M, 0.0, 1.0)
        inner = within & (full >= 1.0)
        if (inner & ~ok).sum() <= LEFT_SHARE * inner.sum():
            continue
        if raised:
            ok &= ~within
        mark = ndimage.binary_dilation(texel_mask(px[within & ~ok], size), iterations=PATCH_GROW)[px[:, 1], px[:, 0]]
        hit = within & mark
        cloth = cloth_ok(img[px[:, 1], px[:, 0]], test, MIXED_OF) & ~mark
        d, _ = cKDTree(p[hit]).query(p[cloth], distance_upper_bound=CLOTH_M)
        keep = np.nonzero(cloth)[0][np.isfinite(d)]
        if len(keep) == 0:
            raise SystemExit("%s: no cloth round %s" % (key, what))
        out.append((what, px[hit], p[hit], full[hit], px[keep], p[keep]))
    return out


def texel_mask(px, size):
    """The texels px (n, 2) as a mask of the map."""
    m = np.zeros((size, size), bool)
    m[px[:, 1], px[:, 0]] = True
    return m


def body_fill(arr, px, p, much, cpx, cp):
    """arr with the texels px (their places on the body: p) in the cloth's colour round them, as much
    of it as each takes (much, 0..1): the mean of the cloth's texels cpx (their places: cp), the nearer
    the more (1 / distance^3), so the paint runs into the cloth on every side, over the map's seams."""
    src = arr[cpx[:, 1], cpx[:, 0]].astype(np.float64)
    out = arr.copy()
    for i in range(0, len(px), 512):
        d2 = ((p[i:i + 512, None, :] - cp[None, :, :]) ** 2).sum(-1) + (0.001 ** 2)
        w = d2 ** -1.5
        x, y, m = px[i:i + 512, 0], px[i:i + 512, 1], much[i:i + 512, None]
        out[y, x] = np.clip(np.rint(m * (w @ src) / w.sum(1, keepdims=True) + (1.0 - m) * arr[y, x]), 0, 255)
    return out


def body_fill_scaled(arr, size, px, p, cpx, cp):
    """body_fill on another map of the body (arr: its size a part of the base colour map's size, whose
    texels px and cpx are), over AUX_GROW more of its texels round the mark (its embossed outline)."""
    k = size // arr.shape[0]
    near = ndimage.binary_dilation(texel_mask(px, size), iterations=AUX_GROW * k)[cpx[:, 1], cpx[:, 0]]
    if near.all():
        near[:] = False
    big = body_fill(arr.repeat(k, 0).repeat(k, 1), np.concatenate([px, cpx[near]]), np.concatenate([p, cp[near]]),
                    np.ones(len(px) + int(near.sum())), cpx[~near], cp[~near])
    small = np.rint(big.reshape(arr.shape[0], k, arr.shape[1], k, 3).mean((1, 3))).astype(np.uint8)
    out = arr.copy()
    hit = texel_mask(np.concatenate([px, cpx[near]]) // k, arr.shape[0])
    out[hit] = small[hit]
    return out


def gutter(body, arr, painted):
    """arr with the painted texels' colour run out over the map's gutter beside them (the texels no
    triangle covers, up to two GUTTER_PX away, a block of the JPEG, and nearer a painted texel than
    another one), so no old colour bleeds in through the mipmaps or the JPEG's blocks."""
    size = arr.shape[0]
    covered = body.covered(size)
    d, (iy, ix) = ndimage.distance_transform_edt(~covered, return_indices=True)
    edge = ~covered & (d <= 2 * GUTTER_PX) & painted[iy, ix]
    out = arr.copy()
    out[edge] = arr[iy[edge], ix[edge]]
    return out


def scaled(a, size):
    """A mask at another map's size (a texel of it is in when any texel under it is)."""
    if a.shape[0] == size:
        return a
    return np.asarray(Image.fromarray(a.astype(np.uint8) * 255).resize((size, size), Image.BOX)) > 0


def paint_maps(key, body, maps):
    """Paints a body's maps ({kind: PIL image}: "albedo", and "normal" and "orm" when it has them):
    ({kind: the painted image}, [what was painted]). Where the albedo is painted, the normal and
    roughness maps are filled too (over AUX_GROW more texels: the check's embossed outline), from
    the texels round it, so no outline is left in the light."""
    alb = np.asarray(maps["albedo"].convert("RGB"))
    mask, panel, found = mark_texels(body, alb, PANELS.get(key, "light"))
    pmask, cloth, flat, patches = patch_texels(key, body, alb)
    marks = on_body_texels(key, body, alb)
    did = ["a mark on the %s side of a shoe (%.1f cm2)" % (n, a * 1e4) for n, a in found]
    did += ["%s (%d texels)" % (w, n) for w, n in patches]
    did += ["%s (%d texels)" % (m[0], len(m[1])) for m in marks]
    out = {}
    for kind, im in maps.items():
        arr = np.asarray(im.convert("RGB"))
        size = arr.shape[0]
        if kind == "albedo":
            arr = fill(fill(arr, mask, panel), pmask, cloth)
            for m, rgb in flat:
                arr = arr.copy()
                arr[m] = np.clip(np.rint(rgb), 0, 255).astype(np.uint8)
            for _, px, p, much, cpx, cp in marks:
                arr = body_fill(arr, px, p, much, cpx, cp)
        else:
            for m in [mask, pmask] + [f[0] for f in flat]:
                m = ndimage.binary_dilation(scaled(m, size), iterations=AUX_GROW)
                arr = fill(arr, m, ~m)
            for _, px, p, _, cpx, cp in marks:
                arr = body_fill_scaled(arr, alb.shape[0], px, p, cpx, cp)
        if marks:
            px = np.concatenate([m[1] for m in marks]) // (alb.shape[0] // size)
            arr = gutter(body, arr, texel_mask(px, size))
        out[kind] = Image.fromarray(arr)
    return out, did


def paint(key, dir_=DIR):
    """Paints a body's maps in place (a body fitted before this step; the fitter paints them before it
    first saves them); returns what it painted."""
    entry = next((c for c in json.load(open(os.path.join(dir_, "manifest.json")))["characters"] if c["key"] == key), None)
    if entry is None:
        raise SystemExit("no body " + key)
    files = entry["textures"]
    maps = {kind: Image.open(os.path.join(dir_, name)) for kind, name in files.items()}
    painted, did = paint_maps(key, Body.from_glb(os.path.join(dir_, key + ".glb")), maps)
    if did:
        for kind, name in files.items():
            save_map(painted[kind], kind, os.path.join(dir_, name))
        if "glow" in entry:
            meshy_glow.make(key, {"characters": [entry]}, dir_)
    return did


def save_map(im, kind, path):
    """As the fitter saves its maps (meshy_fit.write_textures)."""
    if kind == "albedo":
        im.save(path, quality=92, optimize=True, progressive=False)
    elif kind == "orm":
        im.save(path, quality=92, optimize=True, subsampling=0)
    else:
        im.save(path, optimize=True)


def manifest_keys(dir_):
    return [c["key"] for c in json.load(open(os.path.join(dir_, "manifest.json"))).get("characters", [])]


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\nusage:")[0],
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("keys", nargs="*")
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--dir", default=DIR)
    a = ap.parse_args()
    keys = a.keys or manifest_keys(a.dir)
    bad = 0
    for k in keys:
        if a.check:
            img = np.asarray(Image.open(os.path.join(a.dir, k + "_albedo.jpg")).convert("RGB"))
            body = Body.from_glb(os.path.join(a.dir, k + ".glb"))
            marks = shoe_marks(body, img, PANELS.get(k, "light"))
            for n, area in marks:
                print("%s: a mark on the %s side of a shoe (%.1f cm2)" % (k, n, area * 1e4))
            left = patch_texels(k, body, img)[3] + [(m[0], len(m[1])) for m in on_body_texels(k, body, img)]
            for w, n in left:
                print("%s: %s still to paint (%d texels)" % (k, w, n))
            bad += len(marks) + len(left)
            if not marks and not left:
                print("%s: no mark left, nothing to paint" % k)
        else:
            for line in paint(k, a.dir):
                print("%s: painted %s" % (k, line))
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
