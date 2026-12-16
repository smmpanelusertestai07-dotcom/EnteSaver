"""weapon_smg.glb - the MP40: a WWII-type submachine gun (~0.72 m with the stock out). A round receiver
tube, the long straight 32-round magazine in its housing ahead of the grip, a dark moulded lower and
grip, the under-folding steel stock (extended: two pressed arms to a curved butt plate), the barrel
with its resting bar under the muzzle and a hooded front sight; the cocking handle on the left. No
attachments (DEFS "attach" is empty): iron sights. One material (gunlib). Origin = pistol grip hand
point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
ST = sw('Steel')
BK = sw('Bakelite')
AC = sw('Yellow')
ZB = 0.090

# ---------------------------------------------------------------- receiver tube, rear cap, sights
part(bm_cyl(0.0175, 0.0175, (0, -0.075, ZB), (0, 0.205, ZB), sides=12), ST, bevel=0.0015, name='receiver')
part(bm_cyl(0.0190, 0.0190, (0, -0.088, ZB), (0, -0.072, ZB), sides=12), ST, bevel=0.002, name='endcap')
part(bm_cyl(0.0185, 0.0185, (0, 0.196, ZB), (0, 0.216, ZB), sides=12), GM, bevel=0.0015, name='barrel_nut')
# rear sight (flip leaf) on top of the tube
part(bm_box(-0.009, 0.009, 0.020, 0.044, ZB + 0.012, ZB + 0.024), GM, bevel=0.0015, name='rs_base')
part(bm_prism([(0.026, ZB + 0.024), (0.040, ZB + 0.024), (0.038, ZB + 0.036), (0.030, ZB + 0.036)], 'X', -0.006,
              0.006), ST, name='rs_leaf')
# cocking handle on the LEFT, in its slot
part(bm_box(-0.0185, -0.0165, 0.040, 0.160, ZB - 0.004, ZB + 0.004), BK, name='slot')
part(bm_cyl(0.0050, 0.0050, (-0.017, 0.140, ZB), (-0.036, 0.140, ZB + 0.004), sides=8), GM, name='cocking')
part(bm_cyl(0.0068, 0.0068, (-0.034, 0.140, ZB + 0.004), (-0.040, 0.140, ZB + 0.005), sides=8), GM, name='cock_knob')

# ---------------------------------------------------------------- lower (moulded) + grip + guard + trigger
lower = [(-0.060, ZB - 0.010), (0.130, ZB - 0.010), (0.130, 0.052), (0.100, 0.046), (0.030, 0.046),
         (-0.040, 0.050), (-0.060, 0.060)]
part(bm_prism(lower, 'X', -0.0155, 0.0155), BK, bevel=0.003, name='lower')
grip = [(0.026, 0.050), (0.022, 0.030), (0.0150, 0.004), (0.0080, -0.020), (0.0040, -0.040), (-0.002, -0.060),
        (-0.042, -0.062), (-0.040, -0.040), (-0.030, -0.010), (-0.022, 0.020), (-0.020, 0.050)]
part(bm_prism(grip, 'X', -0.0150, 0.0150), BK, bevel=0.004, segs=2, name='grip')
for zz in (-0.010, 0.006, 0.022):        # moulded grip ribs
    part(bm_box(-0.0156, 0.0156, -0.030 + (0.010 - zz) * 0.25, 0.008 + (0.010 - zz) * 0.25, zz, zz + 0.004), ST,
         name='grip_rib')
part(bm_prism([(0.030, 0.046), (0.036, 0.022), (0.048, 0.014), (0.080, 0.014), (0.086, 0.022), (0.086, 0.046),
               (0.079, 0.046), (0.079, 0.026), (0.075, 0.021), (0.051, 0.021), (0.043, 0.028), (0.038, 0.046)], 'X',
              -0.0055, 0.0055), ST, bevel=0.0012, name='guard')
part(bm_prism([(0.058, 0.046), (0.062, 0.036), (0.061, 0.028), (0.0575, 0.024), (0.0555, 0.027), (0.0575, 0.036),
               (0.054, 0.046)], 'X', -0.003, 0.003), AC, name='trigger')

# ---------------------------------------------------------------- magazine housing + long straight magazine
part(bm_prism([(0.094, 0.074), (0.142, 0.074), (0.142, 0.008), (0.138, 0.000), (0.098, 0.000), (0.094, 0.008)],
              'X', -0.0150, 0.0150), ST, bevel=0.002, name='mag_housing')
part(bm_box(-0.0115, 0.0115, 0.100, 0.136, -0.205, 0.004), ST, bevel=0.0018, name='mag')
for zz in (-0.060, -0.120):
    part(bm_box(-0.0122, 0.0122, 0.100, 0.136, zz, zz + 0.006), GM, name='mag_rib')
part(bm_box(-0.0135, 0.0135, 0.097, 0.139, -0.214, -0.203), AC, bevel=0.0015, name='mag_base')

# ---------------------------------------------------------------- barrel, resting bar, hooded front sight
part(bm_cyl(0.0095, 0.0095, (0, 0.212, ZB), (0, 0.418, ZB), sides=10, caps=False), ST, name='barrel')
part(bm_cyl(0.0110, 0.0110, (0, 0.406, ZB), (0, 0.420, ZB), sides=10), GM, bevel=0.001, name='crown')
part(bm_prism([(0.330, ZB - 0.008), (0.362, ZB - 0.008), (0.362, ZB - 0.030), (0.352, ZB - 0.034), (0.330, ZB - 0.034)],
              'X', -0.0095, 0.0095), BK, bevel=0.002, name='rest_bar')
part(bm_box(-0.010, 0.010, 0.330, 0.362, ZB - 0.014, ZB + 0.002), GM, bevel=0.0015, name='rest_clamp')
part(bm_box(-0.0055, 0.0055, 0.388, 0.414, ZB + 0.008, ZB + 0.030), GM, bevel=0.001, name='fs_base')
part(bm_cyl(0.0120, 0.0120, (0, 0.390, ZB + 0.030), (0, 0.412, ZB + 0.030), sides=10, caps=False), GM, name='fs_hood')
part(bm_box(-0.0015, 0.0015, 0.398, 0.404, ZB + 0.020, ZB + 0.036), AC, name='fs_post')

# ---------------------------------------------------------------- under-folding stock, extended
for x in (-0.0120, 0.0120):
    part(bm_prism([(-0.050, 0.058), (-0.050, 0.044), (-0.262, 0.064), (-0.262, 0.078)], 'X', x - 0.0022, x + 0.0022),
         GM, bevel=0.0008, name='stock_arm')
part(bm_cyl(0.0060, 0.0060, (-0.016, -0.045, 0.052), (0.016, -0.045, 0.052), sides=8), ST, name='stock_pivot')
part(bm_cyl(0.0045, 0.0045, (-0.0115, -0.150, 0.066), (0.0115, -0.150, 0.066), sides=6), GM, name='stock_brace')
butt = [(-0.262, 0.124), (-0.282, 0.126), (-0.290, 0.104), (-0.292, 0.034), (-0.284, 0.012), (-0.262, 0.014),
        (-0.268, 0.040), (-0.268, 0.100)]
part(bm_prism(butt, 'X', -0.0170, 0.0170), GM, bevel=0.002, name='buttplate')

finish('weapon_smg', 'Weapon_SMG', 2000, (0, 0.420, ZB), (-0.022, 0.176, 0.046))
