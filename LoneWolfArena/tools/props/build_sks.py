"""weapon_sks.glb - the SKS: a semi-automatic carbine (~1.0 m) in red-brown wood - a one-piece stock with a
straight wrist (the hand point), the fixed box magazine ahead of the long trigger guard, the gas
tube under its upper handguard, the front sight block and the folded blade bayonet lying back under
the barrel. Its kit (DEFS "attach"): a SCOPE 2X on a mount over the receiver cover and a MUZZLE brake.
One material (gunlib). Origin = grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
ST = sw('Steel')
GM = sw('GunMetal')
WD = sw('Wood')
PO = sw('Polymer')
CH = sw('Chrome')
LN = sw('Lens')
AC = sw('Orange')
ZB = 0.088          # bore axis

# ---------------------------------------------------------------- receiver, cover, bolt handle, rear sight
part(bm_prism([(-0.062, 0.060), (0.180, 0.060), (0.180, 0.100), (-0.050, 0.100), (-0.062, 0.092)], 'X',
              -0.0145, 0.0145), ST, bevel=0.002, name='receiver')
cover = [(-0.068, 0.096), (-0.068, 0.104), (-0.058, 0.114), (0.120, 0.116), (0.140, 0.110), (0.140, 0.096)]
part(bm_prism(cover, 'X', -0.0140, 0.0140), GM, bevel=0.0035, segs=2, name='cover')
part(bm_box(0.0143, 0.0158, 0.040, 0.120, 0.080, 0.097), PO, name='port')
part(bm_box(0.0140, 0.0300, 0.118, 0.130, 0.083, 0.095), ST, bevel=0.002, name='bolt_handle')
part(bm_box(-0.0100, 0.0100, 0.166, 0.200, 0.098, 0.110), GM, bevel=0.0015, name='rs_base')
part(bm_prism([(0.160, 0.110), (0.200, 0.110), (0.200, 0.115), (0.166, 0.121)], 'X', -0.0080, 0.0080), ST,
     name='rs_leaf')

# ---------------------------------------------------------------- fixed magazine, guard, trigger
part(bm_prism([(0.072, 0.056), (0.154, 0.056), (0.150, 0.010), (0.140, -0.006), (0.082, -0.006), (0.076, 0.004)],
              'X', -0.0130, 0.0130), ST, bevel=0.002, name='mag')
guard = [(0.010, 0.046), (0.014, 0.030), (0.024, 0.020), (0.060, 0.020), (0.068, 0.030), (0.068, 0.046),
         (0.062, 0.046), (0.062, 0.032), (0.058, 0.027), (0.028, 0.027), (0.020, 0.034), (0.018, 0.046)]
part(bm_prism(guard, 'X', -0.0058, 0.0058), ST, bevel=0.0012, name='guard')
part(bm_prism([(0.040, 0.046), (0.044, 0.036), (0.043, 0.028), (0.0395, 0.025), (0.0375, 0.028), (0.0395, 0.036),
               (0.036, 0.046)], 'X', -0.003, 0.003), AC, name='trigger')

# ---------------------------------------------------------------- one-piece wood stock (straight wrist)
stock = [(0.432, 0.084), (0.180, 0.084), (0.180, 0.064), (-0.062, 0.064), (-0.070, 0.074), (-0.130, 0.068),
         (-0.300, 0.054), (-0.314, 0.052), (-0.318, -0.090), (-0.302, -0.094), (-0.060, -0.046), (-0.022, -0.032),
         (0.002, -0.008), (0.014, 0.020), (0.024, 0.044), (0.200, 0.046), (0.420, 0.054), (0.432, 0.066)]
def taper(u, v):
    hw = 0.0175 if u > 0.17 else 0.0150 + min(max(-u - 0.06, 0.0), 0.25) * 0.026
    return (-hw, hw)
part(bm_prism(stock, 'X', 0, 0, hw_fn=taper), WD, bevel=0.004, segs=2, name='stock')
part(bm_prism([(-0.314, 0.056), (-0.318, -0.094), (-0.326, -0.096), (-0.322, 0.058)], 'X', -0.0222, 0.0222), ST,
     bevel=0.002, name='buttplate')
part(bm_prism([(0.200, 0.098), (0.200, 0.122), (0.210, 0.130), (0.400, 0.128), (0.412, 0.120), (0.412, 0.098)], 'X',
              -0.0135, 0.0135), WD, bevel=0.004, segs=2, name='upper_hg')

# ---------------------------------------------------------------- barrel, gas tube + block, front sight
part(bm_cyl(0.0092, 0.0085, (0, 0.180, ZB), (0, 0.652, ZB), sides=10, caps=False), ST, name='barrel')
part(bm_cyl(0.0095, 0.0095, (0, 0.190, ZB + 0.024), (0, 0.470, ZB + 0.024), sides=10), ST, name='gas_tube')
part(bm_prism([(0.462, ZB - 0.012), (0.490, ZB - 0.012), (0.490, ZB + 0.030), (0.472, ZB + 0.036),
               (0.462, ZB + 0.036)], 'X', -0.0115, 0.0115), GM, bevel=0.0018, name='gas_block')
part(bm_box(-0.0105, 0.0105, 0.560, 0.590, ZB - 0.012, ZB + 0.012), GM, bevel=0.0018, name='fs_block')
front_post(GM, 0.575, ZB + 0.012, h=0.028, name='fs')

# ---------------------------------------------------------------- the folded bayonet (hinge at the sight block)
part(bm_box(-0.0070, 0.0070, 0.552, 0.580, ZB - 0.030, ZB - 0.010), GM, bevel=0.0015, name='bay_hinge')
part(bm_box(-0.0058, 0.0058, 0.500, 0.556, ZB - 0.031, ZB - 0.014), ST, bevel=0.0012, name='bay_handle')
part(bm_prism([(0.505, ZB - 0.016), (0.340, ZB - 0.018), (0.322, ZB - 0.026), (0.505, ZB - 0.030)], 'X', -0.0030,
              0.0030), CH, name='bay_blade')

# ---------------------------------------------------------------- SCOPE 2X over the receiver cover
part(bm_box(-0.0090, 0.0090, -0.042, 0.088, 0.112, 0.119), GM, bevel=0.0012, name='scope_base')
scope(PO, LN, GM, -0.072, 0.110, 0.146, 0.118, r_tube=0.0135, r_obj=0.0195, r_eye=0.0185, rings=(-0.026, 0.070),
      turret=(0.022, AC))

# ---------------------------------------------------------------- MUZZLE brake
muzzle_brake(GM, PO, 0.650, ZB, r=0.0115, length=0.050, ports=2)

finish('weapon_sks', 'Weapon_SKS', 3000, (0, 0.700, ZB), (-0.024, 0.300, 0.019))
