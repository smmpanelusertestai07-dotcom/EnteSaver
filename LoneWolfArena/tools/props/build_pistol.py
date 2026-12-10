"""weapon_pistol.glb - the BRUTE .50: a heavy .50 pistol (~0.27 m) with a big, tall slide, a bright barrel
block with a top rail running out ahead of it, an exposed hammer, a squared trigger guard and a
large grip with rubber panels. No attachments (DEFS "attach" is empty). One material (gunlib).
Origin = grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
CH = sw('Chrome')
PO = sw('Polymer')
RB = sw('Rubber')
AC = sw('Orange')
ZB = 0.086

frame = [(0.150, 0.068), (0.150, 0.050), (0.112, 0.048), (0.100, 0.043), (0.044, 0.042), (0.038, 0.040),
         (0.028, 0.010), (0.022, -0.012), (0.015, -0.028), (0.012, -0.042), (0.004, -0.066), (-0.048, -0.066),
         (-0.036, -0.022), (-0.020, 0.020), (-0.022, 0.034), (-0.040, 0.048), (-0.046, 0.056), (-0.046, 0.068)]
part(bm_prism(frame, 'X', -0.0165, 0.0165), PO, bevel=0.0025, name='frame')
panel = [(0.020, 0.028), (0.016, 0.004), (0.010, -0.020), (0.007, -0.056), (-0.040, -0.058), (-0.030, -0.020),
         (-0.016, 0.028)]
part(bm_prism(panel, 'X', -0.0175, 0.0175), RB, bevel=0.001, name='grip_panel')
guard = [(0.038, 0.044), (0.044, 0.012), (0.056, 0.002), (0.098, 0.002), (0.104, 0.010), (0.104, 0.044),
         (0.096, 0.044), (0.096, 0.016), (0.092, 0.010), (0.060, 0.010), (0.050, 0.018), (0.046, 0.044)]
part(bm_prism(guard, 'X', -0.0068, 0.0068), PO, bevel=0.0012, name='guard')
part(bm_prism([(0.066, 0.042), (0.070, 0.030), (0.069, 0.020), (0.065, 0.016), (0.063, 0.019), (0.065, 0.029),
               (0.062, 0.042)], 'X', -0.0032, 0.0032), AC, name='trigger')
part(bm_prism([(0.006, -0.064), (0.005, -0.072), (0.000, -0.075), (-0.050, -0.075), (-0.049, -0.064)], 'X',
              -0.0172, 0.0172), AC, bevel=0.0015, name='magbase')

# the big slide: tall, flat-sided, a chamfered top; rear serrations, the port on the right
slide = [(-0.0150, 0.068), (0.0150, 0.068), (0.0150, 0.098), (0.0105, 0.108), (-0.0105, 0.108), (-0.0150, 0.098)]
part(bm_prism(slide, 'Y', -0.052, 0.122), GM, bevel=0.0024, name='slide')
for k in range(5):
    y = -0.046 + k * 0.007
    part(bm_box(-0.0156, 0.0156, y, y + 0.0032, 0.072, 0.100), GM, name='serration')
part(bm_box(0.0148, 0.0160, 0.028, 0.078, 0.084, 0.102), PO, name='port')
part(bm_box(-0.0162, -0.0145, 0.004, 0.040, 0.070, 0.080), GM, bevel=0.0006, name='slide_stop')
# the barrel block ahead of the slide (bright), its top rail and the muzzle
blk = [(-0.0130, 0.068), (0.0130, 0.068), (0.0130, 0.094), (0.0070, 0.105), (-0.0070, 0.105), (-0.0130, 0.094)]
part(bm_prism(blk, 'Y', 0.120, 0.212), CH, bevel=0.0018, name='barrel_block')
part(bm_box(-0.0060, 0.0060, 0.128, 0.204, 0.105, 0.110), CH, bevel=0.0006, name='barrel_rail')
part(bm_cyl(0.0068, 0.0068, (0, 0.2122, ZB), (0, 0.2128, ZB), sides=10), PO, name='bore')
# exposed hammer, sights
part(bm_prism([(-0.050, 0.082), (-0.062, 0.100), (-0.058, 0.108), (-0.046, 0.098)], 'X', -0.0045, 0.0045), GM,
     bevel=0.0008, name='hammer')
part(bm_box(-0.0090, -0.0026, -0.046, -0.036, 0.106, 0.115), PO, name='rsight_l')
part(bm_box(0.0026, 0.0090, -0.046, -0.036, 0.106, 0.115), PO, name='rsight_r')
part(bm_box(-0.0090, 0.0090, -0.046, -0.036, 0.106, 0.109), PO, name='rsight_b')
part(bm_box(-0.0022, 0.0022, 0.194, 0.202, 0.108, 0.117), AC, name='fsight')

finish('weapon_pistol', 'Weapon_Pistol', 1200, (0, 0.213, ZB), (-0.014, 0.004, -0.020))
