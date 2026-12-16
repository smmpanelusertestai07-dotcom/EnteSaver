"""weapon_sidearm.glb - the WREN 9: the kit's compact 9 mm pistol (~0.18 m): a short slide with front and
rear serrations, a graphite frame with an accessory rail under the dust cover, an undercut guard
and a short grip with a flared magazine base. Teal accents tell it apart from the pickable
pistols at a glance. No attachments. One material (gunlib). Origin = grip hand point.
Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
GR = sw('Graphite')
PO = sw('Polymer')
AC = sw('Teal')
ZB = 0.074

frame = [(0.124, 0.058), (0.124, 0.044), (0.092, 0.043), (0.084, 0.038), (0.036, 0.037), (0.032, 0.037),
         (0.024, 0.010), (0.020, -0.008), (0.013, -0.020), (0.012, -0.030), (0.004, -0.046), (-0.038, -0.046),
         (-0.028, -0.016), (-0.015, 0.018), (-0.016, 0.029), (-0.030, 0.041), (-0.033, 0.048), (-0.033, 0.058)]
part(bm_prism(frame, 'X', -0.0138, 0.0138), GR, bevel=0.0022, name='frame')
part(bm_prism([(0.016, 0.022), (0.012, 0.002), (0.007, -0.016), (0.004, -0.038), (-0.030, -0.040), (-0.023, -0.010),
               (-0.012, 0.022)], 'X', -0.0145, 0.0145), PO, bevel=0.0008, name='grip_texture')
guard = [(0.028, 0.040), (0.032, 0.012), (0.042, 0.004), (0.078, 0.004), (0.086, 0.012), (0.088, 0.026),
         (0.087, 0.040), (0.080, 0.040), (0.079, 0.022), (0.074, 0.011), (0.046, 0.011), (0.038, 0.018), (0.036, 0.040)]
part(bm_prism(guard, 'X', -0.0060, 0.0060), GR, bevel=0.0012, name='guard')
part(bm_prism([(0.056, 0.038), (0.060, 0.027), (0.059, 0.018), (0.055, 0.014), (0.053, 0.017), (0.055, 0.026),
               (0.052, 0.038)], 'X', -0.0030, 0.0030), AC, name='trigger')
part(bm_prism([(0.008, -0.044), (0.007, -0.052), (0.002, -0.055), (-0.042, -0.055), (-0.040, -0.044)], 'X',
              -0.0152, 0.0152), AC, bevel=0.0014, name='magbase')
# accessory rail under the dust cover
for y0 in (0.094, 0.108):
    part(bm_box(-0.0100, 0.0100, y0, y0 + 0.008, 0.039, 0.044), GR, name='rail_slot')

slide = [(-0.0118, 0.058), (0.0118, 0.058), (0.0118, 0.081), (0.0085, 0.088), (-0.0085, 0.088), (-0.0118, 0.081)]
part(bm_prism(slide, 'Y', -0.036, 0.140), GM, bevel=0.0020, name='slide',
     cutters=[(bm_box(-0.0030, 0.0180, 0.040, 0.074, 0.0800, 0.1000), PO)])
part(bm_box(-0.0058, 0.0058, 0.042, 0.072, 0.072, 0.0835), GM, name='hood')
for k in range(4):
    y = -0.031 + k * 0.0058
    part(bm_box(-0.0123, 0.0123, y, y + 0.0026, 0.062, 0.080), GM, name='serration_r')
    y = 0.112 + k * 0.0058
    part(bm_box(-0.0123, 0.0123, y, y + 0.0026, 0.062, 0.080), GM, name='serration_f')
part(bm_cyl(0.0058, 0.0058, (0, 0.138, ZB), (0, 0.1465, ZB), sides=10), GM, name='barrel')
part(bm_cyl(0.0034, 0.0034, (0, 0.1466, ZB), (0, 0.1470, ZB), sides=8), PO, name='bore')
part(bm_box(-0.0080, 0.0080, -0.032, -0.023, 0.088, 0.0945), PO, name='rsight')
part(bm_box(-0.0020, 0.0020, 0.128, 0.135, 0.088, 0.0945), AC, name='fsight')

finish('weapon_sidearm', 'Weapon_Sidearm', 1200, (0, 0.147, ZB), (-0.012, 0.000, -0.012))
