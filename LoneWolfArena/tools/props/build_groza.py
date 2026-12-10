"""weapon_groza.glb - the GROZA: a compact bullpup rifle (~0.68 m). The pistol grip sits in front of
the curved 30-round magazine, the long receiver runs back to a rubber butt pad, the short barrel
leaves a handguard under the top rail. Sand and graphite furniture. Its kit (DEFS "attach"): a
MUZZLE brake, a vertical FOREGRIP under the handguard and a SCOPE 2X on the rail. One material
(gunlib). Origin = pistol grip hand point. Barrel +Y, top +Z, right +X."""
import os
import sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunlib import *

reset()
GM = sw('GunMetal')
ST = sw('Steel')
SA = sw('Sand')
GR = sw('Graphite')
PO = sw('Polymer')
RB = sw('Rubber')
AC = sw('Orange')
LN = sw('Lens')
ZB = 0.088

# ---------------------------------------------------------------- body: the bullpup receiver
body = [(-0.278, 0.032), (-0.278, 0.112), (-0.250, 0.120), (0.150, 0.120), (0.170, 0.112), (0.170, 0.058),
        (0.080, 0.050), (0.040, 0.050), (-0.040, 0.030), (-0.130, 0.024), (-0.230, 0.020)]
part(bm_prism(body, 'X', -0.0200, 0.0200), SA, bevel=0.004, segs=2, name='body')
# cheek rest panel (graphite) and the ejection port on the right, behind the magazine
part(bm_prism([(-0.250, 0.104), (-0.090, 0.112), (-0.090, 0.090), (-0.250, 0.084)], 'X', -0.0212, 0.0212), GR,
     bevel=0.002, name='cheek')
part(bm_box(0.0195, 0.0215, -0.075, -0.020, 0.070, 0.094), ST, name='port')
part(bm_box(0.0195, 0.0340, -0.020, -0.008, 0.078, 0.090), ST, bevel=0.0015, name='bolt_handle')
# butt: a rubber pad at the back of the body
part(bm_prism([(-0.278, 0.116), (-0.278, 0.018), (-0.292, 0.014), (-0.294, 0.118)], 'X', -0.0225, 0.0225), RB,
     bevel=0.003, name='buttpad')

# ---------------------------------------------------------------- grip + the long trigger guard
part(bm_prism([(0.040, 0.052), (0.033, 0.036), (0.0258, 0.012), (0.0214, -0.008), (0.0130, -0.024),
               (0.0122, -0.038), (0.0019, -0.058), (-0.003, -0.066), (-0.043, -0.068), (-0.044, -0.060),
               (-0.036, -0.032), (-0.0215, 0.004), (-0.014, 0.030), (-0.010, 0.052)], 'X', -0.0150, 0.0150), GR,
     bevel=0.003, name='grip')
guard = [(0.012, 0.030), (0.018, 0.016), (0.100, 0.012), (0.108, 0.020), (0.108, 0.056), (0.100, 0.056),
         (0.100, 0.024), (0.094, 0.020), (0.022, 0.022), (0.020, 0.030)]
part(bm_prism(guard, 'X', -0.0060, 0.0060), GR, bevel=0.0015, name='guard')
part(bm_prism([(0.052, 0.050), (0.056, 0.038), (0.055, 0.029), (0.0515, 0.026), (0.0495, 0.029), (0.0515, 0.038),
               (0.048, 0.050)], 'X', -0.003, 0.003), AC, name='trigger')

# ---------------------------------------------------------------- curved magazine behind the grip
mag = []
back = []
for k in range(7):
    t = k / 6.0
    z = 0.026 - 0.150 * t
    yf = -0.074 + 0.040 * t * t + 0.008 * t
    mag.append((yf, z))
    back.append((yf - 0.046 - 0.003 * t, z))
part(bm_prism([(-0.072, 0.026)] + mag + back[::-1] + [(-0.120, 0.026)], 'X', -0.0130, 0.0130), PO, bevel=0.002,
     name='mag')
yl, zl = mag[-1]
part(bm_prism([(yl - 0.051, zl + 0.004), (yl + 0.004, zl + 0.006), (yl + 0.005, zl - 0.008), (yl - 0.050, zl - 0.010)],
              'X', -0.0142, 0.0142), AC, bevel=0.0015, name='mag_base')
part(bm_box(-0.0215, 0.0215, -0.126, -0.066, 0.016, 0.034), GR, bevel=0.002, name='magwell')

# ---------------------------------------------------------------- handguard, barrel, MUZZLE brake
hg = [(0.150, 0.058), (0.150, 0.112), (0.300, 0.112), (0.312, 0.104), (0.312, 0.064), (0.300, 0.054), (0.170, 0.050)]
part(bm_prism(hg, 'X', -0.0195, 0.0195), GR, bevel=0.004, segs=2, name='handguard')
for yy in (0.200, 0.235, 0.270):
    part(bm_box(-0.0203, 0.0203, yy, yy + 0.020, 0.074, 0.092), PO, name='hg_vent')
part(bm_cyl(0.0100, 0.0100, (0, 0.300, ZB), (0, 0.360, ZB), sides=10, caps=False), ST, name='barrel')
muzzle_brake(GM, PO, 0.356, ZB, r=0.0150, length=0.060, ports=3)

# ---------------------------------------------------------------- top rail (body to handguard) + SCOPE 2X
rail(GM, -0.150, 0.300, 0.120, hw=0.0110)
scope(PO, LN, GM, -0.110, 0.060, 0.162, 0.1265, r_tube=0.0145, r_obj=0.0205, r_eye=0.0180,
      rings=(-0.060, 0.020), turret=(-0.020, AC), name='scope2x')
# folding front iron sight at the rail's front end
part(bm_prism([(0.270, 0.126), (0.296, 0.126), (0.296, 0.134), (0.284, 0.150), (0.276, 0.150)], 'X', -0.006, 0.006),
     GM, bevel=0.001, name='fsight')

# ---------------------------------------------------------------- FOREGRIP under the handguard, where the support
# hand holds the gun (LeftHand's y: the palm on it)
vertical_grip(PO, AC, 0.200, 0.051, height=0.056, depth=0.026)

finish('weapon_groza', 'Weapon_GROZA', 3000, (0, 0.416, ZB), (-0.022, 0.200, 0.022))
