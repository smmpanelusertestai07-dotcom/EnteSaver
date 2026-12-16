"""weapon_m1917.glb - the M1917: a six-shot service revolver (~0.24 m) - the fluted cylinder in its frame
window, the round barrel with the ejector rod under it, the hammer spur and a round-butt grip with
walnut panels. Its kit (DEFS "attach") turns it into a little carbine: a skeleton shoulder STOCK
hinged on the frame's right side and folded forward along it (so the pistol hold's wrist and forearm
stay clear) and a FOREGRIP clamped under the barrel. One material (gunlib), within the
pistol budget. Origin = grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
ST = sw('Steel')
GM = sw('GunMetal')
WN = sw('Walnut')
PO = sw('Polymer')
RB = sw('Rubber')
AC = sw('Orange')
BR = sw('Brass')
ZB = 0.080           # bore
ZC = 0.066           # cylinder axis (the top chamber lines up with the bore)

# ---------------------------------------------------------------- frame around the cylinder window
part(bm_prism([(-0.020, 0.036), (-0.020, 0.080), (-0.010, 0.094), (0.032, 0.094), (0.032, 0.036)], 'X', -0.0130, 0.0130),
     ST, bevel=0.002, name='recoil_shield')
part(bm_box(-0.0105, 0.0105, 0.030, 0.104, 0.086, 0.096), ST, bevel=0.0015, name='top_strap')
part(bm_box(-0.0120, 0.0120, 0.030, 0.104, 0.036, 0.046), ST, bevel=0.0015, name='bottom_strap')
part(bm_prism([(0.096, 0.040), (0.096, 0.096), (0.112, 0.094), (0.114, 0.050)], 'X', -0.0120, 0.0120), ST,
     bevel=0.0015, name='front_frame')
# fluted cylinder (the chambers' brass rims show at the back)
part(bm_cyl(0.0195, 0.0195, (0, 0.035, ZC), (0, 0.095, ZC), sides=12, rot=math.pi / 12), GM, bevel=0.0015,
     name='cylinder')
for k in range(6):
    a = math.radians(30 + 60 * k)
    fl = bm_box(-0.0030, 0.0030, 0.048, 0.086, -0.0016, 0.0016)
    bm_transform(fl, Matrix.Translation((0, 0, ZC)) @ Matrix.Rotation(a, 4, 'Y') @ Matrix.Translation((0, 0, 0.0192)))
    part(fl, ST, name='flute')
part(bm_cyl(0.0172, 0.0172, (0, 0.0335, ZC), (0, 0.0350, ZC), sides=12), BR, name='rims')

# ---------------------------------------------------------------- barrel, ejector rod, front sight
part(bm_cyl(0.0085, 0.0085, (0, 0.112, ZB), (0, 0.232, ZB), sides=10), ST, name='barrel')
part(bm_cyl(0.0034, 0.0034, (0, 0.2322, ZB), (0, 0.2326, ZB), sides=8), PO, name='bore')
part(bm_cyl(0.0042, 0.0042, (0, 0.100, ZC - 0.002), (0, 0.196, ZC - 0.002), sides=8), ST, name='ejector_rod')
part(bm_box(-0.0050, 0.0050, 0.186, 0.200, ZC - 0.008, ZB - 0.004), ST, name='rod_lug')
part(bm_prism([(0.208, ZB + 0.007), (0.226, ZB + 0.007), (0.226, ZB + 0.016), (0.214, ZB + 0.018)], 'X', -0.0022,
              0.0022), AC, name='fsight')
part(bm_box(-0.0032, 0.0032, 0.020, 0.030, 0.094, 0.099), ST, name='rsight')

# ---------------------------------------------------------------- hammer, trigger, guard, grip
part(bm_prism([(-0.012, 0.084), (-0.030, 0.104), (-0.026, 0.110), (-0.006, 0.096)], 'X', -0.0045, 0.0045), ST,
     bevel=0.0008, name='hammer')
guard = [(0.022, 0.038), (0.026, 0.014), (0.040, 0.004), (0.064, 0.006), (0.072, 0.018), (0.072, 0.038),
         (0.064, 0.038), (0.064, 0.022), (0.060, 0.013), (0.042, 0.012), (0.033, 0.020), (0.030, 0.038)]
part(bm_prism(guard, 'X', -0.0060, 0.0060), ST, bevel=0.0012, name='guard')
part(bm_prism([(0.046, 0.038), (0.050, 0.026), (0.048, 0.016), (0.044, 0.014), (0.043, 0.018), (0.045, 0.026),
               (0.042, 0.038)], 'X', -0.0030, 0.0030), BR, name='trigger')
grip = [(-0.018, 0.040), (0.016, 0.036), (0.012, 0.000), (0.006, -0.040), (-0.002, -0.058), (-0.020, -0.064),
        (-0.036, -0.058), (-0.040, -0.040), (-0.034, 0.000), (-0.026, 0.030)]
part(bm_prism(grip, 'X', -0.0150, 0.0150), WN, bevel=0.003, name='grip')
part(bm_prism([(-0.020, 0.040), (-0.026, 0.030), (-0.034, 0.000), (-0.040, -0.040), (-0.044, -0.040),
               (-0.038, 0.000), (-0.030, 0.034), (-0.022, 0.044)], 'X', -0.0080, 0.0080), ST, name='backstrap')

# ---------------------------------------------------------------- STOCK: skeleton, folded forward on the right
# (hinged on the frame above the grip, the rods along the frame clear of the cylinder, the butt pad by
# the ejector rod's lug: nothing behind the grip, where the pistol hold's wrist and forearm are)
part(bm_box(0.0110, 0.0300, 0.022, 0.040, 0.040, 0.092), GM, bevel=0.0015, name='stock_hinge')
part(bm_cyl(0.0052, 0.0052, (0.0262, 0.032, 0.084), (0.0262, 0.192, 0.084), sides=6), GM, name='stock_top')
part(bm_cyl(0.0052, 0.0052, (0.0262, 0.032, 0.048), (0.0262, 0.192, 0.048), sides=6), GM, name='stock_bottom')
part(bm_prism([(0.190, 0.100), (0.190, 0.032), (0.204, 0.028), (0.206, 0.104)], 'X', 0.0120, 0.0420), RB,
     bevel=0.0025, name='buttpad')

# ---------------------------------------------------------------- FOREGRIP clamped under the barrel
part(bm_box(-0.0105, 0.0105, 0.146, 0.176, ZB - 0.016, ZB + 0.004), GM, bevel=0.0015, name='fg_clamp')
part(bm_prism([(0.148, ZB - 0.016), (0.174, ZB - 0.016), (0.176, ZB - 0.040), (0.172, ZB - 0.070),
               (0.152, ZB - 0.070), (0.149, ZB - 0.040)], 'X', -0.0115, 0.0115), PO, bevel=0.0025, name='foregrip')
part(bm_box(-0.0122, 0.0122, 0.151, 0.173, ZB - 0.078, ZB - 0.068), AC, bevel=0.0015, name='fg_cap')

finish('weapon_m1917', 'Weapon_M1917', 1200, (0, 0.2326, ZB), (-0.024, 0.162, 0.036))
