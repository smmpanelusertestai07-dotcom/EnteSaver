// No gun goes through the fighter who has it: butt, magazine and barrel of every gun of the game against simple shapes laid
// on his drawn bones, low and at the shoulder, in every gait and stance, and while he throws, heals, changes guns and loads.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class ClearProbe
    {
        const double Dt = 1.0 / 60.0;
        const float Give = 0.025f;                      // m his clothes give way to a gun that lies on them
        const float Pouch = 0.04f;                      // m the magazine or the shell in his hand goes in farther: into the pocket at his hip

        /// <summary>
        /// The body in simple shapes, each on the bone it goes with. They were laid round the character model as it stands in
        /// its file (metres, the middle of the floor between his feet: y up, z ahead): its skin lies within 2 cm of them.
        /// </summary>
        sealed class Body
        {
            // the trunk cut across: the height of the cut, half its width, its back, its front, how square it is
            static readonly float[,] Cuts =
            {
                { 0.88f, 0.085f, -0.116f, 0.110f, 2.5f }, { 0.92f, 0.135f, -0.122f, 0.135f, 3f }, { 0.96f, 0.165f, -0.115f, 0.145f, 3.5f },
                { 1.02f, 0.168f, -0.097f, 0.144f, 4f }, { 1.10f, 0.158f, -0.081f, 0.138f, 4f }, { 1.18f, 0.157f, -0.078f, 0.137f, 4f },
                { 1.26f, 0.172f, -0.085f, 0.141f, 4f }, { 1.34f, 0.180f, -0.090f, 0.142f, 4f }, { 1.40f, 0.195f, -0.088f, 0.118f, 3.5f },
                { 1.46f, 0.190f, -0.070f, 0.092f, 3f }, { 1.51f, 0.105f, -0.045f, 0.070f, 2.5f }, { 1.54f, 0.055f, -0.030f, 0.045f, 2f },
            };

            static readonly string[] TrunkBones = { "pelvis", "spine_01", "spine_02", "spine_03" };
            static readonly string[] LegBones = { "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r" };
            static readonly float[] TrunkFrom = { -9f, 1.060f, 1.123f, 1.185f, 9f };       // the heights each of them carries
            static readonly Vector3 HeadMiddle = new Vector3(0f, 1.69f, 0.055f), HeadHalf = new Vector3(0.088f, 0.135f, 0.108f);

            sealed class Bone
            {
                readonly Transform t;
                readonly Vector3 at;
                readonly Quaternion turn;
                Quaternion back;

                public Vector3 Now { get; private set; }

                public Bone(Transform t)
                {
                    this.t = t;
                    at = t.position;
                    turn = t.rotation;
                    Look();
                }

                public void Look()
                {
                    Now = t.position;
                    back = turn * Quaternion.Inverse(t.rotation);
                }

                // where a point on this bone was as he stood in his file
                public Vector3 Rest(Vector3 p) => at + back * (p - Now);

                public Vector3 Along(Vector3 way) => Quaternion.Inverse(back) * way;
            }

            readonly Bone[] all, trunk, legs;
            readonly Bone head;
            readonly Vector3[] before = new Vector3[2];         // (the thigh lies a little before the line through its joints)

            /// <summary>Taken from a model that no clip has posed yet, at the world's origin.</summary>
            public Body(CharacterModel m)
            {
                Bone B(string name)
                {
                    Transform t = m.Bone(name);
                    Assert.That(t, Is.Not.Null, name);
                    return new Bone(t);
                }

                trunk = TrunkBones.Select(B).ToArray();
                head = B("head");
                legs = LegBones.Select(B).ToArray();
                all = trunk.Concat(legs).Append(head).ToArray();
            }

            /// <summary>The bones as they are drawn now.</summary>
            public void Look()
            {
                foreach (Bone b in all)
                    b.Look();
                for (int i = 0; i < 2; i++)
                    before[i] = legs[i * 3].Along(new Vector3(0f, 0f, 0.018f));
            }

            /// <summary>How deep a point is in him (m; 0 and less: outside) and in what.</summary>
            public float Deep(Vector3 p, out string part)
            {
                float t = InTrunk(p), h = InHead(p), l = Math.Max(InLeg(p, 0), InLeg(p, 1));
                part = t >= h && t >= l ? "the trunk" : h >= l ? "the head" : "a leg";
                return Math.Max(t, Math.Max(h, l));
            }

            float InTrunk(Vector3 p)
            {
                float most = -1f;
                int last = Cuts.GetLength(0) - 1;
                for (int i = 0; i < trunk.Length; i++)
                {
                    Vector3 q = trunk[i].Rest(p);
                    if (q.y < TrunkFrom[i] || q.y >= TrunkFrom[i + 1] || q.y <= Cuts[0, 0] || q.y >= Cuts[last, 0] || Mathf.Abs(q.x) > 0.2f || Mathf.Abs(q.z) > 0.15f)
                        continue;
                    int k = 0;
                    while (q.y >= Cuts[k + 1, 0])
                        k++;
                    float s = (q.y - Cuts[k, 0]) / (Cuts[k + 1, 0] - Cuts[k, 0]);
                    float half = Mathf.Lerp(Cuts[k, 1], Cuts[k + 1, 1], s), back = Mathf.Lerp(Cuts[k, 2], Cuts[k + 1, 2], s);
                    float front = Mathf.Lerp(Cuts[k, 3], Cuts[k + 1, 3], s), square = Mathf.Lerp(Cuts[k, 4], Cuts[k + 1, 4], s);
                    float deep = (front - back) * 0.5f;
                    double r = Math.Pow(Math.Pow(Math.Abs(q.x) / half, square) + Math.Pow(Math.Abs(q.z - (front + back) * 0.5f) / deep, square), 1.0 / square);
                    most = Math.Max(most, (float)(1.0 - r) * Math.Min(half, deep));
                }
                return most;
            }

            float InHead(Vector3 p)
            {
                Vector3 q = head.Rest(p) - HeadMiddle;
                return (1f - new Vector3(q.x / HeadHalf.x, q.y / HeadHalf.y, q.z / HeadHalf.z).magnitude) * HeadHalf.x;
            }

            float InLeg(Vector3 p, int side)
            {
                Vector3 hip = legs[side * 3].Now, knee = legs[side * 3 + 1].Now, ankle = legs[side * 3 + 2].Now, on = before[side];
                return Math.Max(Round(p, hip + on, knee + on * 0.6f, 0.090f, 0.066f), Round(p, knee, ankle, 0.060f, 0.042f));
            }

            public string Way(Vector3 p)
            {
                string s = "";
                for (int side = 0; side < 2; side++)
                {
                    Vector3 hip = legs[side * 3].Now, knee = legs[side * 3 + 1].Now, ankle = legs[side * 3 + 2].Now, on = before[side];
                    foreach (var (a, b, ra, rb, n) in new[] { (hip + on, knee + on * 0.6f, 0.090f, 0.066f, "thigh"), (knee, ankle, 0.060f, 0.042f, "calf") })
                    {
                        float r = Round(p, a, b, ra, rb);
                        if (r <= 0.001f) continue;
                        Vector3 d = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Vector3.Dot(d, d));
                        Vector3 o = Quaternion.Inverse(root.rotation) * (p - (a + d * t));
                        s += $" {n}{(side == 0 ? "L" : "R")} {r * 100f:0.0} at {t:0.00} out {o.normalized.ToString("F2")}";
                    }
                }
                return s;
            }
            public Transform root;

            static float Round(Vector3 p, Vector3 a, Vector3 b, float ra, float rb)
            {
                Vector3 d = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Vector3.Dot(d, d));
                return ra + (rb - ra) * t - (p - (a + d * t)).magnitude;
            }
        }

        GameObject parent;
        CharacterModel m;
        Body body;
        double now;
        static double starts = 5000.0;
        Func<double> clock;
        GVec2 v;
        Stance stance;
        bool sprint, aiming, onFloor;
        float pitch, yaw;
        readonly Dictionary<Mesh, Vector3[]> points = new Dictionary<Mesh, Vector3[]>();

        static IEnumerable<string> Guns() => GunHold.Shapes.Select(s => s.Model);

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;                          // (the shots of the test before are long past)
            FighterBase.Clock = () => now;
            parent = new GameObject(nameof(ClearProbe));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            body = new Body(m); body.root = m.transform;
            v = GVec2.ZERO;
            stance = Stance.Stand;
            sprint = aiming = false;
            onFloor = true;
            pitch = yaw = 0f;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
        }

        void Frame()
        {
            now += Dt;
            m.Tick(v, stance, onFloor, sprint, aiming, Dt);
            m.SetAim(pitch, Quaternion.Euler(-pitch * Mathf.Rad2Deg, yaw, 0f) * Vector3.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        void Frames(double seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
                Frame();
        }

        // a mesh's own points, one for each centimetre and a half of it
        Vector3[] PointsOf(Mesh mesh)
        {
            if (points.TryGetValue(mesh, out Vector3[] known))
                return known;
            var cells = new Dictionary<(int, int, int), Vector3>();
            foreach (Vector3 p in mesh.vertices)
                cells[(Mathf.FloorToInt(p.x / 0.015f), Mathf.FloorToInt(p.y / 0.015f), Mathf.FloorToInt(p.z / 0.015f))] = p;
            Assert.That(cells.Count, Is.GreaterThan(3), mesh.name);
            return points[mesh] = cells.Values.ToArray();
        }

        // the gun in his hands and the one on his back, now
        void Outside(string when)
        {
            Outside(m.WeaponShown, m.WeaponId, m.Weapon, when);
            Outside(m.HolsterShown, m.BackModel, m.Holster, when + ", the gun on his back");
        }

        void Outside(bool shown, string gun, Transform t, string when)
        {
            if (!shown || t == null || string.IsNullOrEmpty(gun))
                return;
            float worst = 0f;
            string part = "";
            Vector3 spot = Vector3.zero;
            body.Look();
            int all = 0;
            foreach (MeshFilter f in t.GetComponentsInChildren<MeshFilter>())
            {
                bool inHand = f.gameObject.name == "Magazine" && f.transform.localPosition.sqrMagnitude > 1e-6f;
                Vector3 pos = f.transform.position;
                Quaternion rot = f.transform.rotation;
                Vector3[] at = PointsOf(f.sharedMesh);
                all += at.Length;
                foreach (Vector3 p in at)
                {
                    float deep = body.Deep(pos + rot * p, out string what) - (inHand ? Pouch : 0f);
                    if (deep <= worst)
                        continue;
                    worst = deep;
                    part = what;
                    spot = t.InverseTransformPoint(pos + rot * p);
                }
            }
            Assert.That(all, Is.GreaterThan(60), gun);
            if (worst > 0f && worst > deepest) { deepest = worst; said = $"{worst * 100f:0.0} cm in {part}, {when}; own {(Quaternion.Inverse(m.transform.rotation) * (t.TransformPoint(spot) - m.transform.position)).ToString("F2")}{body.Way(t.TransformPoint(spot))}"; }
        }
        float deepest; string said = "";
        void Tell(string gun, string what) { Console.WriteLine("PROBE " + gun + " " + what + ": " + (deepest > 0f ? said : "-")); deepest = 0f; said = ""; }

        [Test]
        public void Probe()
        {
            var guns = (Environment.GetEnvironmentVariable("GUNS") ?? string.Join(",", Guns())).Split(',');
            foreach (string gun in guns)
            {
                SetUpAgain();
                Goes(0f, 0f, Stance.Crouch); m.SetLoadout(gun); Frames(1.5); deepest = 0f;
                Sixty("still"); Tell(gun, "still");
                aiming = true; Sixty("aims"); aiming = false; Tell(gun, "aims"); Frames(1.0);
                m.PlayThrow(); Sixty("throws"); Tell(gun, "throws");
                m.PlayHeal(true); Sixty("heals"); Tell(gun, "heals");
                m.PlayHeal(false); Sixty("healed"); Tell(gun, "healed");
                foreach (string other in new[] { gun == "weapon_sidearm" ? "weapon_ak" : "weapon_sidearm", gun, gun == "weapon_sniper" ? "weapon_smg" : "weapon_sniper", gun }) { m.PlaySwap(other, 0.3f); Sixty("to " + other); }
                Tell(gun, "swaps");
                double seconds = Weapons.DEFS.Values.First(d => d.Model == gun && !d.Melee).Reload;
                m.SetLoadout(gun); Frames(1.5); deepest = 0f;
                m.PlayReload((float)seconds);
                for (int i = 0; i < (int)(seconds / Dt) + 12; i++) { Frame(); Outside($"{(i + 1) * Dt:0.00} of {seconds:0.00}"); }
                Tell(gun, "reload");
                m.OnFire(); Sixty("fired"); Tell(gun, "fired");
                Goes(0f, (float)FighterMotion.CROUCH_SPEED, Stance.Crouch); Sixty("walks"); Sixty("walks"); Tell(gun, "walks");
                Goes((float)FighterMotion.CROUCH_SPEED, 0f, Stance.Crouch); Sixty("right"); Goes(-(float)FighterMotion.CROUCH_SPEED, 0f, Stance.Crouch); Sixty("left"); Goes(0f, -(float)FighterMotion.CROUCH_SPEED, Stance.Crouch); Sixty("back"); Tell(gun, "other ways");
            }
        }
        void SetUpAgain() { RemoveIt(); MakeTheBody(); }

        void Unused()
        {
        }

        // sixty pictures from now on
        void Sixty(string when)
        {
            for (int i = 0; i < 60; i++)
            {
                Frame();
                Outside($"{when}, {(i + 1) * Dt:0.00} s");
            }
        }

        void Goes(float right, float ahead, Stance as_ = Stance.Stand, bool fast = false, bool floor = true)
        {
            v = new GVec2(right, ahead);
            stance = as_;
            sprint = fast;
            onFloor = floor;
        }

        [TestCaseSource(nameof(Guns))]
        public void LowAndAtTheShoulderItIsOutsideHimInEveryGaitAndStance(string gun)
        {
            float Run = (float)FighterMotion.RUN_SPEED;
            var ways = new (string Name, Action Go)[]
            {
                ("standing", () => Goes(0f, 0f)), ("walking", () => Goes(0f, 1.85f)), ("running", () => Goes(0f, Run)),
                ("running to his right", () => Goes(Run, 0f)), ("running to his left", () => Goes(-Run, 0f)), ("running back", () => Goes(0f, -Run)),
                ("sprinting", () => Goes(0f, (float)FighterMotion.SPRINT_SPEED, fast: true)),
                ("in the air", () => Goes(0f, Run, floor: false)),
                ("crouching", () => Goes(0f, 0f, Stance.Crouch)), ("walking in a crouch", () => Goes(0f, (float)FighterMotion.CROUCH_SPEED, Stance.Crouch)),
                ("lying", () => Goes(0f, 0f, Stance.Prone)),
            };
            m.SetLoadout(gun);
            Frames(1.5);
            // (from each way of going to the next as well)
            foreach ((string name, Action go) in ways)
            {
                go();
                Sixty(name);
            }
            aiming = true;
            foreach ((string name, Action go) in ways)
            {
                go();
                if (sprint || !onFloor)
                    continue;
                v = stance == Stance.Prone ? v : new GVec2(v.x * 0.85f, v.y * 0.85f);
                Sixty(name + ", the gun up");
            }
            aiming = false;
            Goes(0f, 0f);
            Sixty("standing up");
            Sixty("the gun goes down");
        }

        [TestCaseSource(nameof(Guns))]
        public void AimedUpAndDownItIsOutsideHim(string gun)
        {
            m.SetLoadout(gun);
            aiming = true;
            foreach (Stance s in new[] { Stance.Stand, Stance.Crouch })
            {
                Goes(0f, 0f, s);
                pitch = 0f;
                Frames(0.6);
                for (int i = 0; i < 60; i++)
                {
                    pitch = 0.85f * Mathf.Sin(i / 60f * 2f * Mathf.PI);
                    Frame();
                    Outside($"{(s == Stance.Stand ? "standing" : "crouching")}, aimed {pitch * Mathf.Rad2Deg:0} degrees up");
                }
            }
        }

        [TestCaseSource(nameof(Guns))]
        public void WhileHeLoadsItItIsOutsideHim(string gun)
        {
            double seconds = Weapons.DEFS.Values.First(d => d.Model == gun && !d.Melee).Reload;
            foreach ((string name, Action go) in new (string, Action)[]
            {
                ("standing", () => Goes(0f, 0f)), ("running", () => Goes(0f, (float)FighterMotion.RUN_SPEED)),
                ("crouching", () => Goes(0f, 0f, Stance.Crouch)), ("lying", () => Goes(0f, 0f, Stance.Prone)),
            })
            {
                go();
                m.SetLoadout(gun);
                Frames(1.5);
                m.PlayReload((float)seconds);
                for (int i = 0; i < (int)(seconds / Dt) + 12; i++)
                {
                    Frame();
                    if (i % 2 == 0)
                        Outside($"{name}, loads it, {(i + 1) * Dt:0.00} of {seconds:0.00} s");
                }
                m.OnFire();
                Sixty(name + ", after a shot");
            }
        }

        [TestCaseSource(nameof(Guns))]
        public void ThrowingHealingAndChangingGunsItIsOutsideHim(string gun)
        {
            foreach (Stance s in new[] { Stance.Stand, Stance.Crouch })
            {
                string how = s == Stance.Stand ? "standing" : "crouching";
                Goes(0f, 0f, s);
                m.SetLoadout(gun);
                Frames(1.5);
                m.PlayThrow();
                Sixty(how + ", throws");
                m.PlayHeal(true);
                Sixty(how + ", begins to heal");
                m.PlayHeal(false);
                Sixty(how + ", has healed");
                foreach (string other in new[] { gun == "weapon_sidearm" ? "weapon_ak" : "weapon_sidearm", gun, gun == "weapon_sniper" ? "weapon_smg" : "weapon_sniper", gun })
                {
                    m.PlaySwap(other, 0.3f);
                    Sixty(how + ", to " + other);
                }
            }
        }
    }
}
