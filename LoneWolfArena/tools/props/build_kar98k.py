"""weapon_kar98k.glb - the KAR98K: a long bolt-action rifle (~1.1 m) in walnut - a stock with a semi-pistol
wrist (the hand point) and the steel disc on the butt, the round receiver with the turned-down bolt
handle, the upper handguard, two barrel bands, the nose cap with the bayonet lug and cleaning rod,
the flush magazine floor plate and a hooded front sight. Its kit (DEFS "attach"): a long SCOPE 8X
in high rings. One material (gunlib). Origin = grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
ST = sw('Steel')
GM = sw('GunMetal')
WN = sw('Walnut')
PO = sw('Polymer')
LN = sw('Lens')
AC = sw('Orange')
ZB = 0.082          # bore axis

# ---------------------------------------------------------------- receiver, bolt, rear sight
part(bm_cyl(0.0165, 0.0165, (0, -0.062, ZB), (0, 0.150, ZB), sides=12, rot=math.pi / 12), ST, bevel=0.0015,
     name='receiver')
part(bm_cyl(0.0185, 0.0185, (0, 0.150, ZB), (0, 0.192, ZB), sides=12, rot=math.pi / 12), ST, bevel=0.0018,
     name='receiver_ring')
part(bm_cyl(0.0110, 0.0110, (0, -0.094, ZB), (0, -0.060, ZB), sides=10), ST, bevel=0.0015, name='bolt_shroud')
part(bm_box(-0.0022, 0.0022, -0.090, -0.074, ZB + 0.008, ZB + 0.021), ST, bevel=0.0006, name='safety_flag')
part(bm_cyl(0.0045, 0.0045, (0.012, -0.030, ZB + 0.004), (0.046, -0.040, ZB - 0.024), sides=6), ST,
     name='bolt_handle')
part(bm_cyl(0.0095, 0.0095, (0.040, -0.039, ZB - 0.019), (0.054, -0.041, ZB - 0.031), sides=8), ST, bevel=0.0025,
     name='bolt_knob')
part(bm_box(-0.0105, 0.0105, 0.196, 0.236, ZB + 0.004, ZB + 0.017), ST, bevel=0.0015, name='rs_base')
part(bm_prism([(0.192, ZB + 0.017), (0.236, ZB + 0.017), (0.236, ZB + 0.021), (0.198, ZB + 0.026)], 'X', -0.0085,
              0.0085), ST, name='rs_leaf')

# ---------------------------------------------------------------- guard, trigger, floor plate
guard = [(0.010, 0.042), (0.016, 0.024), (0.028, 0.014), (0.058, 0.014), (0.066, 0.024), (0.066, 0.042),
         (0.060, 0.042), (0.060, 0.026), (0.056, 0.021), (0.030, 0.021), (0.022, 0.030), (0.018, 0.042)]
part(bm_prism(guard, 'X', -0.0058, 0.0058), ST, bevel=0.0012, name='guard')
part(bm_prism([(0.040, 0.042), (0.044, 0.032), (0.043, 0.024), (0.0395, 0.021), (0.0375, 0.024), (0.0395, 0.032),
               (0.036, 0.042)], 'X', -0.003, 0.003), AC, name='trigger')
part(bm_box(-0.0125, 0.0125, 0.068, 0.160, 0.034, 0.046), ST, bevel=0.0015, name='floor_plate')

# ---------------------------------------------------------------- walnut stock (semi-pistol wrist), butt plate, disc
stock = [(0.566, ZB - 0.002), (0.192, ZB - 0.002), (0.192, 0.066), (-0.062, 0.066), (-0.072, 0.074),
         (-0.140, 0.064), (-0.360, 0.044), (-0.372, 0.042), (-0.380, -0.096), (-0.360, -0.100), (-0.090, -0.034),
         (-0.066, -0.054), (-0.030, -0.060), (-0.004, -0.042), (0.010, -0.012), (0.018, 0.016), (0.026, 0.040),
         (0.170, 0.042), (0.400, 0.050), (0.548, 0.056), (0.566, 0.066)]
def taper(u, v):
    hw = 0.0170 if u > 0.18 else 0.0150 + min(max(-u - 0.07, 0.0), 0.30) * 0.022
    return (-hw, hw)
part(bm_prism(stock, 'X', 0, 0, hw_fn=taper), WN, bevel=0.004, segs=2, name='stock')
part(bm_prism([(-0.372, 0.046), (-0.380, -0.100), (-0.388, -0.100), (-0.380, 0.048)], 'X', -0.0225, 0.0225), ST,
     bevel=0.002, name='buttplate')
part(bm_cyl(0.0110, 0.0110, (0.0170, -0.200, -0.004), (0.0196, -0.200, -0.004), sides=10), ST, name='disc')
part(bm_prism([(0.240, ZB + 0.000), (0.240, ZB + 0.014), (0.250, ZB + 0.021), (0.384, ZB + 0.021),
               (0.394, ZB + 0.014), (0.394, ZB + 0.000)], 'X', -0.0125, 0.0125), WN, bevel=0.004, segs=2,
     name='upper_hg')

# ---------------------------------------------------------------- barrel, bands, nose cap, lug, rod, front sight
part(bm_cyl(0.0105, 0.0085, (0, 0.190, ZB), (0, 0.738, ZB), sides=10, caps=False), ST, name='barrel')
part(bm_cyl(0.0042, 0.0042, (0, 0.7382, ZB), (0, 0.7386, ZB), sides=8), PO, name='bore')
part(bm_box(-0.0185, 0.0185, 0.395, 0.411, 0.046, ZB + 0.024), ST, bevel=0.002, name='band_lower')
part(bm_box(-0.0180, 0.0180, 0.536, 0.566, 0.052, ZB + 0.013), ST, bevel=0.002, name='nose_cap')
part(bm_box(-0.0060, 0.0060, 0.548, 0.600, 0.048, 0.060), ST, bevel=0.0012, name='bay_lug')
part(bm_cyl(0.0036, 0.0036, (0, 0.560, ZB - 0.018), (0, 0.606, ZB - 0.018), sides=6), ST, name='rod')
part(bm_cyl(0.0055, 0.0055, (0, 0.604, ZB - 0.018), (0, 0.612, ZB - 0.018), sides=8), ST, name='rod_tip')
front_post(ST, 0.716, ZB + 0.008, h=0.024, name='fs')
part(bm_prism([(-0.0105, ZB + 0.020), (-0.0105, ZB + 0.034), (-0.0050, ZB + 0.040), (0.0050, ZB + 0.040),
               (0.0105, ZB + 0.034), (0.0105, ZB + 0.020), (0.0085, ZB + 0.020), (0.0085, ZB + 0.032),
               (0.0040, ZB + 0.036), (-0.0040, ZB + 0.036), (-0.0085, ZB + 0.032), (-0.0085, ZB + 0.020)], 'Y',
              0.706, 0.726), ST, name='fs_hood')

# ---------------------------------------------------------------- SCOPE 8X in high rings
scope(PO, LN, ST, -0.118, 0.290, 0.150, 0.097, r_tube=0.0155, r_obj=0.029, r_eye=0.0215, rings=(-0.040, 0.160),
      turret=(0.060, AC))

finish('weapon_kar98k', 'Weapon_KAR98K', 3000, (0, 0.739, ZB), (-0.024, 0.300, 0.016))
