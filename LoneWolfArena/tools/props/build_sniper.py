"""weapon_sniper.glb - the FALCON SR: our own bolt-action sniper rifle (~1.37 m) - a round receiver with the
bolt and its orange knob, a fluted two-step barrel with a box muzzle brake, an olive thumbhole stock
with a cheek riser, a long forend with the bipod folded flush under it. Its kit (DEFS "attach"): the
big SCOPE 8X with a wide objective bell and an extended MAGAZINE (orange extension base).
One material (gunlib). Origin = pistol grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
PO = sw('Olive')
BL = sw('Polymer')
LN = sw('Lens')
AC = sw('Orange')
ZB = 0.092

# ---------------------------------------------------------------- receiver + bolt
part(bm_cyl(0.021, 0.021, (0, -0.060, ZB), (0, 0.230, ZB), sides=12, rot=math.pi / 12), GM, bevel=0.0015,
     name='receiver')
part(bm_cyl(0.0055, 0.0055, (0.012, 0.000, ZB + 0.004), (0.060, -0.012, ZB - 0.020), sides=6), GM, name='bolt')
part(bm_cyl(0.011, 0.011, (0.058, -0.013, ZB - 0.019), (0.072, -0.016, ZB - 0.026), sides=8), AC, name='bolt_knob')
# ---------------------------------------------------------------- barrel (two diameters) + muzzle brake
part(bm_cyl(0.0125, 0.0105, (0, 0.230, ZB), (0, 0.560, ZB), sides=10, caps=False), GM, name='barrel1')
part(bm_cyl(0.0105, 0.0095, (0, 0.560, ZB), (0, 0.860, ZB), sides=10, caps=False), GM, name='barrel2')
part(bm_box(-0.016, 0.016, 0.860, 0.915, ZB - 0.013, ZB + 0.013), GM, bevel=0.003, name='brake')
for y0 in (0.872, 0.892):
    part(bm_box(-0.0168, 0.0168, y0, y0 + 0.010, ZB - 0.007, ZB + 0.007), AC, name='brake_port')
# ---------------------------------------------------------------- thumbhole stock, cheek riser, buttpad, forend
stock = [(0.000, 0.070), (-0.060, 0.072), (-0.090, 0.080), (-0.300, 0.094), (-0.420, 0.104), (-0.432, 0.096),
         (-0.436, -0.040), (-0.420, -0.050), (-0.330, -0.040), (-0.250, -0.012), (-0.150, 0.010), (-0.070, 0.020),
         (-0.030, 0.040)]
part(bm_prism(stock, 'X', -0.019, 0.019), PO, bevel=0.004, name='stock')
part(bm_prism([(-0.140, 0.094), (-0.330, 0.100), (-0.330, 0.128), (-0.170, 0.124)], 'X', -0.016, 0.016), PO,
     bevel=0.004, name='cheek')
part(bm_prism([(-0.436, 0.108), (-0.436, -0.054), (-0.454, -0.056), (-0.458, 0.110)], 'X', -0.021, 0.021), AC,
     bevel=0.003, name='buttpad')
fore = [(0.010, 0.072), (0.520, 0.074), (0.540, 0.066), (0.540, 0.052), (0.300, 0.040), (0.120, 0.034), (0.020, 0.040)]
part(bm_prism(fore, 'X', -0.020, 0.020), PO, bevel=0.004, name='forend')
# ---------------------------------------------------------------- grip, guard, trigger
grip = [(0.040, 0.050), (0.033, 0.036), (0.0258, 0.013), (0.0214, -0.006), (0.0130, -0.022),
        (0.0122, -0.036), (0.0019, -0.054), (-0.003, -0.062), (-0.041, -0.064), (-0.042, -0.056),
        (-0.034, -0.030), (-0.0205, 0.004), (-0.014, 0.028), (-0.012, 0.050)]
part(bm_prism(grip, 'X', -0.0145, 0.0145), PO, bevel=0.003, name='grip')
part(bm_prism([(0.024, 0.026), (0.030, 0.015), (0.082, 0.015), (0.088, 0.021), (0.088, 0.044), (0.082, 0.044),
               (0.082, 0.024), (0.078, 0.020), (0.033, 0.020), (0.028, 0.029)], 'X', -0.0055, 0.0055), GM,
     bevel=0.0012, name='guard')
part(bm_prism([(0.052, 0.046), (0.056, 0.035), (0.055, 0.026), (0.0515, 0.023), (0.0495, 0.026), (0.0515, 0.035),
               (0.048, 0.046)], 'X', -0.003, 0.003), AC, name='trigger')
# ---------------------------------------------------------------- MAGAZINE: extended, with the orange extension base
part(bm_prism([(0.100, 0.050), (0.160, 0.050), (0.158, -0.032), (0.102, -0.032)], 'X', -0.016, 0.016), GM,
     bevel=0.002, name='mag')
part(bm_prism([(0.098, -0.030), (0.162, -0.030), (0.161, -0.048), (0.099, -0.048)], 'X', -0.0172, 0.0172), AC,
     bevel=0.002, name='mag_ext')
part(bm_box(-0.0166, 0.0166, 0.110, 0.150, -0.012, -0.006), BL, name='mag_line')
# ---------------------------------------------------------------- SCOPE 8X: big objective bell, high turrets
scope(BL, LN, GM, -0.152, 0.318, ZB + 0.072, ZB + 0.018, r_tube=0.019, r_obj=0.032, r_eye=0.025,
      rings=(0.000, 0.160), turret=(0.080, AC))
# ---------------------------------------------------------------- folded bipod under the forend tip
part(bm_box(-0.014, 0.014, 0.492, 0.522, 0.034, 0.054), GM, bevel=0.002, name='bipod_mount')
for x in (-0.010, 0.010):
    part(bm_cyl(0.0045, 0.0045, (x, 0.505, 0.0440), (x, 0.300, 0.0355), sides=6), GM, name='bipod')

finish('weapon_sniper', 'Weapon_Sniper', 3000, (0, 0.915, ZB), (-0.024, 0.300, 0.009))
