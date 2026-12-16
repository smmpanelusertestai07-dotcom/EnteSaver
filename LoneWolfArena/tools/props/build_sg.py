"""weapon_sg.glb - the M1014: a semi-automatic combat shotgun (~0.95 m) with a pistol grip, a stock with a
cheek rest, a railed receiver with ghost-ring rear and winged front sights, the barrel over its
tube magazine, a ribbed polymer forend and the twin gas pistons ahead of the receiver. Its kit
(DEFS "attach") is the STOCK, with its cheek rest. Semi-automatic: nothing to pump. One material (gunlib).
Origin = grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
ST = sw('Steel')
PO = sw('Polymer')
GR = sw('Graphite')
AC = sw('Orange')
ZB, ZM = 0.080, 0.052

# ---------------------------------------------------------------- receiver with the ejection port and handle
rec = [(0.022, 0.050), (0.022, 0.098), (0.034, 0.104), (0.232, 0.104), (0.238, 0.098), (0.238, 0.026),
       (0.150, 0.022), (0.060, 0.022), (0.040, 0.030)]
part(bm_prism(rec, 'X', -0.0190, 0.0190), GM, bevel=0.0025, name='receiver')
part(bm_box(0.0185, 0.0200, 0.100, 0.176, 0.060, 0.088), ST, name='port')
part(bm_cyl(0.0050, 0.0050, (0.019, 0.150, 0.074), (0.036, 0.150, 0.074), sides=8), ST, name='handle')
part(bm_cyl(0.0075, 0.0075, (0.034, 0.150, 0.074), (0.042, 0.150, 0.074), sides=10), AC, name='handle_knob')
part(bm_box(-0.0200, -0.0185, 0.060, 0.090, 0.040, 0.050), AC, name='carrier_release')
rail(GM, 0.040, 0.232, 0.104, hw=0.0100)
# ghost-ring rear sight: a ring between two wings
for sx in (-1, 1):
    x0, x1 = (0.006, 0.0105) if sx > 0 else (-0.0105, -0.006)
    part(bm_box(x0, x1, 0.050, 0.070, 0.110, 0.134), GM, bevel=0.001, name='gr_wing')
gr = []
for k in range(13):
    a = math.radians(360 * k / 12)
    gr.append((0.0058 * math.cos(a), 0.060, 0.124 + 0.0058 * math.sin(a)))
part(bm_tube(gr, 0.0017, sides=6, caps=False), ST, name='gr_ring')

# ---------------------------------------------------------------- grip, guard, trigger, stock
pistol_grip(PO, dz=-0.004)
trigger_group(PO, AC, y0=0.026, dz=-0.004)
stock = [(0.022, 0.098), (0.022, 0.040), (-0.020, 0.030), (-0.090, 0.050), (-0.150, 0.026), (-0.270, -0.018),
         (-0.282, -0.026), (-0.282, 0.110), (-0.240, 0.112), (-0.120, 0.102), (-0.040, 0.100)]
part(bm_prism(stock, 'X', -0.0165, 0.0165), PO, bevel=0.003, name='stock',
     cutters=[(bm_prism([(-0.110, 0.082), (-0.115, 0.064), (-0.200, 0.040), (-0.250, 0.024), (-0.250, 0.082)], 'X',
                        -0.03, 0.03), PO)])
part(bm_prism([(-0.230, 0.112), (-0.120, 0.104), (-0.120, 0.122), (-0.226, 0.130)], 'X', -0.0150, 0.0150), GR,
     bevel=0.003, name='cheek')
part(bm_prism([(-0.282, 0.114), (-0.282, -0.030), (-0.296, -0.033), (-0.298, 0.118)], 'X', -0.0185, 0.0185), sw('Rubber'),
     bevel=0.003, name='buttpad')
part(bm_box(-0.0172, 0.0172, -0.200, -0.170, 0.100, 0.104), AC, name='stock_stripe')

# ---------------------------------------------------------------- barrel, magazine tube, gas pistons, forend
part(bm_cyl(0.0118, 0.0118, (0, 0.238, ZB), (0, 0.598, ZB), sides=12, caps=False), ST, name='barrel')
part(bm_cyl(0.0126, 0.0126, (0, 0.586, ZB), (0, 0.600, ZB), sides=12), GM, bevel=0.0012, name='crown')
part(bm_cyl(0.0062, 0.0062, (0, 0.6005, ZB), (0, 0.6010, ZB), sides=8), PO, name='bore')
part(bm_cyl(0.0108, 0.0108, (0, 0.238, ZM), (0, 0.540, ZM), sides=12, caps=False), ST, name='magtube')
part(bm_cyl(0.0120, 0.0112, (0, 0.538, ZM), (0, 0.560, ZM), sides=12), GM, bevel=0.0015, name='magcap')
part(bm_box(-0.0135, 0.0135, 0.505, 0.520, ZM - 0.010, ZB + 0.008), GM, bevel=0.002, name='clamp')
for sx in (-1, 1):
    part(bm_cyl(0.0048, 0.0048, (sx * 0.0125, 0.430, ZM + 0.012), (sx * 0.0125, 0.478, ZM + 0.012), sides=8), GM,
         name='piston')
fore = [(0.244, 0.098), (0.424, 0.098), (0.434, 0.090), (0.434, 0.044), (0.424, 0.034), (0.254, 0.034),
        (0.244, 0.044)]
part(bm_prism(fore, 'X', -0.0215, 0.0215), PO, bevel=0.004, segs=2, name='forend')
for zz in (0.050, 0.064, 0.078):
    part(bm_box(-0.0222, 0.0222, 0.268, 0.410, zz, zz + 0.006), GR, name='fore_rib')
# winged front sight at the muzzle
part(bm_box(-0.0060, 0.0060, 0.556, 0.576, ZB + 0.010, ZB + 0.022), GM, bevel=0.001, name='fs_base')
for sx in (-1, 1):
    x0, x1 = (0.0045, 0.0080) if sx > 0 else (-0.0080, -0.0045)
    part(bm_box(x0, x1, 0.558, 0.574, ZB + 0.020, ZB + 0.040), GM, bevel=0.0008, name='fs_wing')
part(bm_box(-0.0016, 0.0016, 0.562, 0.570, ZB + 0.020, ZB + 0.036), AC, name='fs_blade')

finish('weapon_sg', 'Weapon_SG', 3000, (0, 0.601, ZB), (-0.024, 0.300, 0.003))
