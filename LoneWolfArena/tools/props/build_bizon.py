"""weapon_bizon.glb - the BIZON: a compact submachine gun (~0.68 m) on a short stamped receiver with the
big helical magazine under the barrel (a ribbed cylinder that is also the forend the support hand
holds), an AK-type pistol grip and guard. Its kit (DEFS "attach"): a MUZZLE compensator and the
STOCK, a skeleton stock folded out. One material (gunlib). Origin = pistol grip hand point.
Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
ST = sw('Steel')
PO = sw('Polymer')
GR = sw('Graphite')
AC = sw('Yellow')
ZB = 0.092

# ---------------------------------------------------------------- receiver + top cover + rear sight
part(bm_prism([(-0.070, 0.056), (0.165, 0.056), (0.165, 0.104), (-0.064, 0.104), (-0.070, 0.098)], 'X',
              -0.0150, 0.0150), GM, bevel=0.002, name='receiver')
part(bm_prism([(-0.076, 0.100), (-0.076, 0.106), (-0.068, 0.116), (0.110, 0.118), (0.140, 0.112), (0.140, 0.100)],
              'X', -0.0146, 0.0146), GM, bevel=0.0035, segs=2, name='cover')
part(bm_box(0.0148, 0.0163, 0.040, 0.112, 0.084, 0.100), ST, name='port')
part(bm_box(0.0145, 0.0290, 0.104, 0.116, 0.086, 0.097), ST, bevel=0.0018, name='bolt_handle')
part(bm_prism([(-0.035, 0.094), (0.060, 0.094), (0.064, 0.088), (0.054, 0.084), (-0.035, 0.088)], 'X', 0.0150,
              0.0180), ST, bevel=0.001, name='safety')
part(bm_box(-0.010, 0.010, 0.140, 0.165, 0.102, 0.120), GM, bevel=0.0015, name='rs_block')

# ---------------------------------------------------------------- grip + guard + trigger
part(bm_prism([(0.016, 0.056), (0.016, 0.042), (0.028, 0.030), (0.084, 0.030), (0.088, 0.042), (0.088, 0.056),
               (0.080, 0.056), (0.080, 0.038), (0.030, 0.038), (0.024, 0.048), (0.024, 0.056)], 'X', -0.0055, 0.0055),
     ST, bevel=0.001, name='guard')
part(bm_prism([(0.052, 0.056), (0.056, 0.046), (0.055, 0.037), (0.0515, 0.034), (0.0495, 0.037), (0.0515, 0.046),
               (0.048, 0.056)], 'X', -0.003, 0.003), AC, name='trigger')
grip = [(0.020, 0.058), (0.014, 0.038), (0.006, 0.012), (-0.004, -0.016), (-0.012, -0.042), (-0.016, -0.060),
        (-0.050, -0.062), (-0.050, -0.050), (-0.040, -0.022), (-0.028, 0.010), (-0.018, 0.038), (-0.016, 0.058)]
part(bm_prism(grip, 'X', -0.0150, 0.0150), PO, bevel=0.004, segs=2, name='grip')

# ---------------------------------------------------------------- helical magazine (the forend)
ZM, RM = 0.030, 0.0300
part(bm_cyl(RM, RM, (0, 0.078, ZM), (0, 0.300, ZM), sides=14), GR, bevel=0.003, name='helimag')
for k in range(7):                       # the helix ribs, a little slanted
    y0 = 0.100 + k * 0.028
    ring = bm_cyl(RM + 0.0022, RM + 0.0022, (0, y0, ZM), (0, y0 + 0.008, ZM), sides=14, caps=False)
    bm_transform(ring, Matrix.Translation((0, y0 + 0.004, ZM)) @ Matrix.Rotation(math.radians(8), 4, 'Z') @
                 Matrix.Rotation(math.radians(-10), 4, 'X') @ Matrix.Translation((0, -(y0 + 0.004), -ZM)))
    part(ring, PO, name='helix_rib')
part(bm_cyl(RM * 0.92, RM * 0.92, (0, 0.298, ZM), (0, 0.312, ZM), sides=14), AC, bevel=0.002, name='mag_cap')
part(bm_box(-0.016, 0.016, 0.074, 0.110, ZM + 0.010, 0.060), ST, bevel=0.002, name='mag_catch')

# ---------------------------------------------------------------- barrel, front sight, MUZZLE compensator
part(bm_cyl(0.0095, 0.0095, (0, 0.165, ZB), (0, 0.360, ZB), sides=10, caps=False), ST, name='barrel')
part(bm_box(-0.0105, 0.0105, 0.300, 0.322, ZB - 0.012, ZB + 0.012), GM, bevel=0.0015, name='fs_base')
front_post(GM, 0.312, ZB + 0.010, h=0.032, name='fs')
compensator(GM, PO, 0.352, ZB, r=0.0130, length=0.046)

# ---------------------------------------------------------------- STOCK: skeleton, folded out
stock = [(-0.070, 0.104), (-0.070, 0.064), (-0.270, 0.036), (-0.282, 0.030), (-0.288, 0.040), (-0.288, 0.112),
         (-0.282, 0.122), (-0.200, 0.112)]
hole = [(-0.100, 0.096), (-0.100, 0.074), (-0.262, 0.050), (-0.262, 0.104), (-0.200, 0.100)]
st_bm = bm_prism(stock, 'X', -0.0115, 0.0115)
part(st_bm, PO, bevel=0.0025, name='stock',
     cutters=[(bm_prism(hole, 'X', -0.03, 0.03), PO)])
part(bm_box(-0.0165, 0.0165, -0.090, -0.070, 0.064, 0.104), ST, bevel=0.0015, name='hinge')
part(bm_prism([(-0.286, 0.118), (-0.286, 0.030), (-0.297, 0.028), (-0.298, 0.120)], 'X', -0.0170, 0.0170), GR,
     bevel=0.003, name='buttpad')

finish('weapon_bizon', 'Weapon_BIZON', 2000, (0, 0.398, ZB), (-0.024, 0.236, -0.020))
