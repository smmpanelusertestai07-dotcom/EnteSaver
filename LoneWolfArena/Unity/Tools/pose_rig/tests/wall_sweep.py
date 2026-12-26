# python3 -I wall_sweep.py : writes WallSweep.cs beside this file (PoseChangesTests' own body and clock + one test: every gun, every
# 15 degrees, five distances to a wall, standing and crouching). Then ./run.sh 'Name~EveryGun' ; its lines begin with SWEEP and BAD.
import os, sys
here=os.path.dirname(os.path.abspath(__file__))
src=os.path.join(here,'../../../Assets/WolfArena/Tests/Game/Fighters/PoseChangesTests.cs')
s=open(src).read().replace('PoseChangesTests','WallSweepRig')
i=s.rindex('    }\n}')
t='''
        [Test]
        public void EveryGunAtEveryAngle([Values("weapon_ar","weapon_ak","weapon_groza","weapon_smg","weapon_bizon","weapon_sg","weapon_lever","weapon_sks","weapon_kar98k","weapon_m1917","weapon_sniper","weapon_pistol","weapon_sidearm")] string weapon,
            [Values(Stance.Stand, Stance.Crouch)] Stance as_)
        {
            stance = as_;
            m.SetLoadout(weapon);
            Frames(1.5);
            float wm = 9f, wg = 9f, wr = 0f, wl = 0f; string am = "", ag = "", ar = "", al = ""; int bad = 0, n = 0;
            var wall = new GameObject("wall") { layer = Layers.World };
            wall.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, 0.2f);
            foreach (float d in new[] { 0.36f, 0.42f, 0.5f, 0.62f, 0.8f })
                for (int turned = -180; turned < 180; turned += 15)
                {
                    Vector3 to = Quaternion.Euler(0f, turned, 0f) * Vector3.forward, face = parent.transform.position + to * d;
                    wall.transform.SetPositionAndRotation(face + to * 0.1f + Vector3.up, Quaternion.LookRotation(to));
                    Physics.SyncTransforms();
                    Frames(0.6);
                    float mu = 9f, gr = 9f, ri = 0f, le = 0f;
                    for (int i = 0; i < 6; i++)
                    {
                        Frame();
                        mu = Mathf.Min(mu, Vector3.Dot(face - m.Weapon.TransformPoint(m.MuzzleLocal), to));
                        gr = Mathf.Min(gr, Vector3.Dot(face - m.Weapon.position, to));
                        ri = Mathf.Max(ri, m.HoldErrorRight);
                        le = Mathf.Max(le, m.HoldErrorLeft);
                    }
                    string at = turned + " deg " + d.ToString(CultureInfo.InvariantCulture) + " m";
                    n++;
                    if (mu < 0.01f || gr < 0.01f || ri > 0.02f || le > 0.05f) { bad++; if (bad <= 6) Debug.Log("WolfArena test: BAD " + weapon + " " + as_ + " " + at + string.Format(CultureInfo.InvariantCulture, ": muzzle {0:F3} grip {1:F3} right {2:F3} left {3:F3} near {4:F2}", mu, gr, ri, le, m.WallNear)); }
                    if (mu < wm) { wm = mu; am = at; }
                    if (gr < wg) { wg = gr; ag = at; }
                    if (ri > wr) { wr = ri; ar = at; }
                    if (le > wl) { wl = le; al = at; }
                }
            Object.DestroyImmediate(wall);
            Debug.Log("WolfArena test: SWEEP " + weapon + " " + as_ + string.Format(CultureInfo.InvariantCulture, ": bad {0} of {1}; worst muzzle {2:F3} ({3}), grip {4:F3} ({5}), right {6:F3} ({7}), left {8:F3} ({9})", bad, n, wm, am, wg, ag, wr, ar, wl, al));
        }
'''
open(sys.argv[1] if len(sys.argv)>1 else os.path.join(here,'WallSweep.cs'),'w').write(s[:i]+t+s[i:])
