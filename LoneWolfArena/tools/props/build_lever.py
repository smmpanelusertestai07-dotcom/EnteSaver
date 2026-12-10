"""weapon_lever.glb - the M1887: a lever-action shotgun (~0.96 m) with a short barrel over its tube
magazine, a tall steel receiver with the hammer at its rear, the big brass finger lever looping
under the wrist (the fingers go through it), a light wooden forend and a wooden stock with a
semi-pistol grip (the hand point) and a crescent butt plate. No attachments (DEFS "attach" is
empty): a bead sight. One material (gunlib). Origin = grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
ST = sw('Steel')
GM = sw('GunMetal')
WD = sw('Oak')
BR = sw('Brass')
AC = sw('Orange')
ZB, ZM = 0.076, 0.048          # bore / magazine tube axes

# ---------------------------------------------------------------- receiver + hammer
rec = [(0.022, 0.024), (0.022, 0.082), (0.036, 0.106), (0.108, 0.106), (0.190, 0.094), (0.204, 0.088),
       (0.204, 0.030), (0.150, 0.014), (0.060, 0.016)]
part(bm_prism(rec, 'X', -0.0185, 0.0185), ST, bevel=0.0025, name='receiver')
part(bm_prism([(0.104, 0.048), (0.178, 0.048), (0.178, 0.082), (0.104, 0.094)], 'X', -0.0192, 0.0192), GM,
     bevel=0.0015, name='side_plate')
part(bm_prism([(0.026, 0.084), (0.030, 0.104), (0.020, 0.118), (0.012, 0.116), (0.018, 0.100), (0.016, 0.082)], 'X',
              -0.0050, 0.0050), ST, bevel=0.001, name='hammer')
part(bm_cyl(0.0045, 0.0045, (-0.020, 0.168, 0.022), (0.020, 0.168, 0.022), sides=8), GM, name='lever_pivot')

# ---------------------------------------------------------------- finger lever (brass loop) + trigger
loop = []
for k in range(19):
    a = math.radians(90 + 360 * k / 18)
    loop.append((0.0, 0.072 + 0.050 * math.cos(a), -0.018 + 0.034 * math.sin(a)))
part(bm_tube(loop, 0.0055, sides=8, caps=False), BR, name='lever_loop')
part(bm_tube([(0.0, 0.110, 0.008), (0.0, 0.140, 0.012), (0.0, 0.168, 0.016)], 0.0060, sides=8), BR, name='lever_bar')
part(bm_prism([(0.062, 0.018), (0.066, 0.008), (0.064, -0.002), (0.060, -0.005), (0.058, -0.002), (0.060, 0.008),
               (0.057, 0.018)], 'X', -0.003, 0.003), AC, name='trigger')

# ---------------------------------------------------------------- stock: semi-pistol grip around the hand point
stock = [(0.024, 0.086), (0.008, 0.058), (-0.012, 0.050), (-0.070, 0.050), (-0.300, 0.068), (-0.314, 0.064),
         (-0.318, -0.086), (-0.302, -0.092), (-0.160, -0.052), (-0.060, -0.040), (-0.036, -0.056), (-0.004, -0.058),
         (0.012, -0.030), (0.024, 0.014)]
def taper(u, v):
    hw = 0.0150 + min(max(-u - 0.05, 0.0), 0.25) * 0.026
    return (-hw, hw)
part(bm_prism(stock, 'X', 0, 0, hw_fn=taper), WD, bevel=0.005, segs=2, name='stock')
part(bm_prism([(-0.312, 0.070), (-0.322, 0.062), (-0.328, -0.010), (-0.322, -0.088), (-0.312, -0.094), (-0.318, -0.010)],
              'X', -0.0225, 0.0225), ST, bevel=0.002, name='buttplate')
part(bm_prism([(-0.040, -0.052), (-0.004, -0.054), (-0.002, -0.060), (-0.038, -0.060)], 'X', -0.0158, 0.0158), ST,
     bevel=0.001, name='grip_cap')

# ---------------------------------------------------------------- barrel, magazine tube, forend, band, bead
part(bm_cyl(0.0118, 0.0118, (0, 0.204, ZB), (0, 0.640, ZB), sides=12, caps=False), ST, name='barrel')
part(bm_cyl(0.0126, 0.0126, (0, 0.628, ZB), (0, 0.642, ZB), sides=12), GM, bevel=0.0012, name='crown')
part(bm_cyl(0.0062, 0.0062, (0, 0.6425, ZB), (0, 0.6430, ZB), sides=8), sw('Polymer'), name='bore')
part(bm_cyl(0.0105, 0.0105, (0, 0.204, ZM), (0, 0.530, ZM), sides=12, caps=False), ST, name='magtube')
part(bm_cyl(0.0114, 0.0108, (0, 0.528, ZM), (0, 0.546, ZM), sides=12), GM, bevel=0.0012, name='magcap')
fore = [(0.210, 0.086), (0.330, 0.086), (0.352, 0.078), (0.360, 0.060), (0.352, 0.038), (0.330, 0.030),
        (0.226, 0.030), (0.210, 0.042)]
part(bm_prism(fore, 'X', -0.0175, 0.0175), WD, bevel=0.005, segs=2, name='forend')
part(bm_box(-0.0145, 0.0145, 0.494, 0.510, ZM - 0.013, ZB + 0.010), ST, bevel=0.0025, name='band')
part(bm_cyl(0.0032, 0.0032, (0, 0.630, ZB + 0.010), (0, 0.630, ZB + 0.018), sides=8), AC, name='bead')

finish('weapon_lever', 'Weapon_LEVER', 3000, (0, 0.643, ZB), (-0.020, 0.286, -0.001))
