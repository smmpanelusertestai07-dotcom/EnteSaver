"""weapon_ak.glb - the AK47: a stamped-receiver rifle (~0.9 m) with red-brown wood furniture (stock,
lower handguard, upper handguard over the gas tube), a strongly curved 30-round magazine, the gas
block with its slanted port, a front sight block with ears near the muzzle and a rear leaf sight.
Its kit (DEFS "attach"): a slant MUZZLE brake and a vertical FOREGRIP on a short rail under the
lower handguard. One material (gunlib). Origin = pistol grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
ST = sw('Steel')
WD = sw('Amber')
PO = sw('Polymer')
AC = sw('Orange')
ZB = 0.090          # bore axis

# ---------------------------------------------------------------- receiver (stamped box + top cover)
part(bm_prism([(-0.078, 0.054), (0.205, 0.054), (0.205, 0.104), (-0.070, 0.104), (-0.078, 0.098)],
              'X', -0.0155, 0.0155), GM, bevel=0.002, name='receiver')
cover = [(-0.084, 0.100), (-0.084, 0.106), (-0.076, 0.116), (0.120, 0.120), (0.150, 0.114), (0.150, 0.100)]
part(bm_prism(cover, 'X', -0.0150, 0.0150), GM, bevel=0.0035, segs=2, name='cover')
# ejection port, bolt carrier handle (right), the long safety lever (right)
part(bm_box(0.0153, 0.0168, 0.060, 0.135, 0.084, 0.100), ST, name='port')
part(bm_box(0.0150, 0.0300, 0.128, 0.140, 0.086, 0.098), ST, bevel=0.002, name='bolt_handle')
part(bm_prism([(-0.040, 0.094), (0.075, 0.094), (0.080, 0.088), (0.068, 0.084), (-0.040, 0.088)], 'X',
              0.0155, 0.0185), ST, bevel=0.001, name='safety')
# rear sight block + leaf (front of the receiver)
part(bm_box(-0.011, 0.011, 0.205, 0.245, 0.098, 0.118), GM, bevel=0.002, name='rs_block')
part(bm_prism([(0.200, 0.118), (0.245, 0.118), (0.245, 0.124), (0.205, 0.130)], 'X', -0.009, 0.009), ST,
     bevel=0.001, name='rs_leaf')

# ---------------------------------------------------------------- trigger, grip, magazine
part(bm_prism([(0.016, 0.054), (0.016, 0.040), (0.028, 0.028), (0.086, 0.028), (0.090, 0.040), (0.090, 0.054),
               (0.082, 0.054), (0.082, 0.036), (0.030, 0.036), (0.024, 0.046), (0.024, 0.054)], 'X',
              -0.0055, 0.0055), ST, bevel=0.001, name='guard')
part(bm_prism([(0.052, 0.054), (0.056, 0.044), (0.055, 0.035), (0.0515, 0.032), (0.0495, 0.035), (0.0515, 0.044),
               (0.048, 0.054)], 'X', -0.003, 0.003), AC, name='trigger')
grip = [(0.020, 0.056), (0.014, 0.036), (0.006, 0.010), (-0.004, -0.018), (-0.012, -0.044), (-0.016, -0.062),
        (-0.050, -0.064), (-0.050, -0.052), (-0.040, -0.024), (-0.028, 0.008), (-0.018, 0.036), (-0.016, 0.056)]
part(bm_prism(grip, 'X', -0.0150, 0.0150), WD, bevel=0.004, segs=2, name='grip')
# curved 30-round magazine with its ribs
mag = []
for k in range(9):
    t = k / 8.0
    a = math.radians(4 + 40 * t)                 # the curve opens forward going down
    yf = 0.136 + 0.180 * (1 - math.cos(a * 0.9)) * 0.9 + 0.16 * t * math.sin(a) * 0.5
    z = 0.056 - 0.180 * t
    mag.append((yf + 0.004 * t, z))
back = [(y - 0.050 - 0.004 * (k / 8.0), z) for k, (y, z) in enumerate(mag)]
outline = [(0.088, 0.056)] + mag + back[::-1]
part(bm_prism(outline, 'X', -0.0130, 0.0130), ST, bevel=0.002, name='mag')
for k in (2, 4, 6):
    y, z = mag[k]
    yb, zb = back[k]
    part(bm_prism([(yb - 0.001, zb + 0.004), (y + 0.001, z + 0.004), (y + 0.001, z - 0.004), (yb - 0.001, zb - 0.004)],
                  'X', -0.0138, 0.0138), ST, name='mag_rib')
yl, zl = mag[-1]
part(bm_prism([(yl - 0.054, zl + 0.004), (yl + 0.004, zl + 0.006), (yl + 0.006, zl - 0.008), (yl - 0.052, zl - 0.010)],
              'X', -0.0145, 0.0145), AC, bevel=0.0015, name='mag_base')

# ---------------------------------------------------------------- stock (wood, dropped comb) + butt plate
stock = [(-0.078, 0.100), (-0.078, 0.060), (-0.100, 0.040), (-0.150, 0.016), (-0.285, -0.040), (-0.285, 0.080),
         (-0.200, 0.088), (-0.110, 0.098)]
def taper(u, v):
    hw = 0.0150 + min(max(-u - 0.08, 0.0), 0.21) * 0.028
    return (-hw, hw)
part(bm_prism(stock, 'X', 0, 0, hw_fn=taper), WD, bevel=0.004, segs=2, name='stock')
part(bm_prism([(-0.285, 0.084), (-0.285, -0.044), (-0.296, -0.047), (-0.297, 0.086)], 'X', -0.0215, 0.0215), ST,
     bevel=0.002, name='buttplate')

# ---------------------------------------------------------------- handguards, gas tube, barrel
lower = [(0.205, 0.100), (0.212, 0.050), (0.240, 0.044), (0.300, 0.046), (0.330, 0.042), (0.360, 0.046),
         (0.418, 0.050), (0.420, 0.100)]
def lw(u, v):
    hw = 0.0205 - max(0.0, 0.074 - v) * 0.10
    return (-hw, hw)
part(bm_prism(lower, 'X', 0, 0, hw_fn=lw), WD, bevel=0.004, segs=2, name='lower_hg')
# finger grooves along the lower handguard's sides (dark strips)
for zz in (0.064, 0.080):
    part(bm_box(-0.0212, 0.0212, 0.255, 0.395, zz, zz + 0.004), PO, name='groove')
part(bm_cyl(0.0105, 0.0105, (0, 0.215, ZB + 0.030), (0, 0.445, ZB + 0.030), sides=10), ST, name='gas_tube')
upper = [(0.250, 0.108), (0.250, 0.128), (0.258, 0.136), (0.380, 0.136), (0.392, 0.128), (0.392, 0.108)]
part(bm_prism(upper, 'X', -0.0150, 0.0150), WD, bevel=0.004, segs=2, name='upper_hg')
part(bm_cyl(0.0095, 0.0095, (0, 0.205, ZB), (0, 0.572, ZB), sides=10, caps=False), ST, name='barrel')
# gas block with the slanted port joining the gas tube
part(bm_prism([(0.430, ZB - 0.013), (0.462, ZB - 0.013), (0.462, ZB + 0.030), (0.452, ZB + 0.042),
               (0.430, ZB + 0.042)], 'X', -0.0125, 0.0125), GM, bevel=0.002, name='gas_block')
# cleaning rod under the barrel
part(bm_cyl(0.0035, 0.0035, (0, 0.420, ZB - 0.018), (0, 0.556, ZB - 0.018), sides=6), ST, name='rod')
# front sight block: a triangle on the barrel with the ears and the post
part(bm_prism([(0.530, ZB - 0.014), (0.566, ZB - 0.014), (0.566, ZB + 0.020), (0.552, ZB + 0.030),
               (0.542, ZB + 0.030)], 'X', -0.0105, 0.0105), GM, bevel=0.0018, name='fs_block')
front_post(GM, 0.552, ZB + 0.020, h=0.030, name='fs')

# ---------------------------------------------------------------- MUZZLE: slant brake
part(bm_cyl(0.0125, 0.0125, (0, 0.570, ZB), (0, 0.614, ZB), sides=10), GM, bevel=0.0015, name='brake')
part(bm_prism([(0.596, ZB + 0.0130), (0.616, ZB + 0.0130), (0.616, ZB - 0.0060), (0.604, ZB - 0.0060)], 'X',
              -0.0128, 0.0128), GM, bevel=0.001, name='brake_slant')
part(bm_box(-0.0129, 0.0129, 0.580, 0.592, ZB - 0.003, ZB + 0.006), PO, name='brake_port')

# ---------------------------------------------------------------- FOREGRIP on a short rail under the handguard,
# where the support hand holds the gun (LeftHand's y: the palm on it)
rail(PO, 0.270, 0.330, 0.0395, hw=0.0095, teeth=False, name='hg_rail')
vertical_grip(PO, AC, 0.300, 0.040, height=0.058, depth=0.026)

finish('weapon_ak', 'Weapon_AK', 3000, (0, 0.616, ZB), (-0.024, 0.300, 0.015))
