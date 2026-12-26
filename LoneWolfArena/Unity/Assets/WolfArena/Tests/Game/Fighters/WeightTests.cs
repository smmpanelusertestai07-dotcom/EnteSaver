// The weight of a man who moves, on the real rig (Resources/Art/character), a body run over a floor by hand: wherever he
// runs his drawn head and chest are near the hit zones the match server has for him (StandInSkeleton: one still pose a
// stance), nearer than in the clips alone; a foot that stands does not slide while he turns or changes sides; no foot is in
// the floor and no leg longer than it is; and he leans into his run. Not in the Godot game (Tools/ported_from/body.txt).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class WeightTests
    {
        static readonly float Run = (float)FighterMotion.RUN_SPEED, Sprint = (float)FighterMotion.SPRINT_SPEED, Crouched = (float)FighterMotion.CROUCH_SPEED;

        const double Dt = 1.0 / 60.0;
        const float Ankle = 0.073f, Ball = 0.008f;      // the bones of a foot that stands flat, over the floor

        GameObject parent;
        CharacterModel m;
        Func<double> clock;
        double now;
        Vector3 speed, want;                            // m/s in the world
        float yaw, turn;                                // degrees, degrees/s (+ = to his right)
        Stance stance;
        bool sprint, aiming;

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            CharacterModel.DetailEnabled = false;                       // (his legs are his own however far he runs from a camera)
            parent = new GameObject(nameof(WeightTests));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            m.SetLoadout("weapon_ar");
            speed = want = Vector3.zero;
            yaw = turn = 0f;
            stance = Stance.Stand;
            sprint = aiming = false;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
            CharacterModel.DetailEnabled = true;
        }

        // a tick and a picture: his speed goes to what he wants as the game's fighters' does (38 m/s2), the body over the floor
        void Frame()
        {
            now += Dt;
            yaw += turn * (float)Dt;
            speed = Vector3.MoveTowards(speed, want, 38f * (float)Dt);
            parent.transform.position += speed * (float)Dt;
            parent.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 own = Quaternion.Inverse(parent.transform.rotation) * speed;
            m.Tick(new GVec2(own.x, own.z), stance, true, sprint, aiming, Dt);
            m.SetAim(0f, parent.transform.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        void Frames(double seconds, Action after = null)
        {
            for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
            {
                Frame();
                after?.Invoke();
            }
        }

        // off his feet, in the way he faces: right, up, ahead
        Vector3 Own(Vector3 at) => Quaternion.Inverse(parent.transform.rotation) * (at - parent.transform.position);

        Vector3 Bone(string name) => m.Bone(name).position;

        static Vector3 Zone(Stance s, int i)
        {
            StandInSkeleton.Zone(s, i, out GVec3 at, out _, out _, out _);
            return GodotSpace.ToUnity(at);
        }

        static string Cm(float m) => (m * 100f).ToString("F1", CultureInfo.InvariantCulture);

        /// <summary>
        /// How he moves (m/s to his right and ahead, degrees/s) and how far the middle of his drawn head and of his chest may
        /// be from their zones (cm, the mean of 72 pictures); beside them what the clips alone had.
        /// </summary>
        static IEnumerable<TestCaseData> Ways()
        {
            TestCaseData Way(string name, float right, float ahead, Stance s, bool sprint, bool aiming, float turn, float head, float chest) =>
                new TestCaseData(name, right, ahead, s, sprint, aiming, turn, head, chest);
            float run = Run, d = run * 0.7071f, firing = run * (float)Weapons.DEFS["ar"].FireMove;
            yield return Way("standing", 0f, 0f, Stance.Stand, false, false, 0f, 1f, 1f);                   // 6.7, 1.8
            yield return Way("walking", 0f, 1.85f, Stance.Stand, false, false, 0f, 4.4f, 3.6f);             // 4.5, 3.6
            yield return Way("running", 0f, run, Stance.Stand, false, false, 0f, 7f, 6f);                   // 8.0, 6.5
            yield return Way("running, aiming", 0f, firing, Stance.Stand, false, true, 0f, 5f, 4.5f);         // 7.5, 6.1
            yield return Way("running to the left", -run, 0f, Stance.Stand, false, false, 0f, 5f, 4.5f);    // 5.7, 5.5
            yield return Way("running to the right", run, 0f, Stance.Stand, false, false, 0f, 5f, 4.5f);    // 5.7, 5.4
            yield return Way("running back", 0f, -run, Stance.Stand, false, false, 0f, 5.5f, 4.6f);         // 7.5, 4.6
            yield return Way("running ahead to the left", -d, d, Stance.Stand, false, false, 0f, 6f, 5.6f); // 6.0, 6.0
            yield return Way("running ahead to the right", d, d, Stance.Stand, false, false, 0f, 5.7f, 5.2f); // 5.9, 5.9
            yield return Way("sprinting", 0f, Sprint, Stance.Stand, true, false, 0f, 10.5f, 8.6f);            // 24.7, 9.0
            yield return Way("running a curve", 0f, run, Stance.Stand, false, false, 90f, 8.2f, 7f);        // 13.5, 10.4
            yield return Way("running a narrow curve", 0f, run, Stance.Stand, false, false, 180f, 10.5f, 8.4f); // 20.2, 14.9
            yield return Way("crouching", 0f, 0f, Stance.Crouch, false, false, 0f, 1f, 1f);                 // 0.2, 0.2
            yield return Way("walking in a crouch", 0f, Crouched, Stance.Crouch, false, false, 0f, 3f, 3f);     // 6.0, 5.4
        }

        [TestCaseSource(nameof(Ways))]
        public void HeadAndChestAreDrawnWhereHeCanBeHitOnTheServer(string way, float right, float ahead, Stance s, bool sprints, bool aims,
            float turns, float head, float chest)
        {
            stance = s;
            sprint = sprints;
            aiming = aims;
            turn = turns;
            void Way() => want = Quaternion.Euler(0f, yaw, 0f) * new Vector3(right, 0f, ahead);
            Way();
            Frames(2.5, Way);
            Vector3 h = Vector3.zero, c = Vector3.zero;
            Frames(1.2, () =>
            {
                Way();
                h += (Own(Bone("head")) + Vector3.up * 0.025f) / 72f;
                c += Own((Bone("spine_02") + Bone("spine_03")) * 0.5f) / 72f;
            });
            float headOff = Vector3.Distance(h, Zone(s, 0)) * 100f, chestOff = Vector3.Distance(c, Zone(s, 2)) * 100f;
            Debug.Log("WolfArena test: WEIGHT " + way + ": the drawn head " + Cm(headOff / 100f) + " cm, the chest " + Cm(chestOff / 100f) + " cm off the server's");
            Assert.That(headOff, Is.LessThan(head), way + ": cm the head's middle is off its zone's");
            Assert.That(chestOff, Is.LessThan(chest), way + ": cm the chest is off its zone's middle");
        }

        /// <summary>
        /// A man who crouches is two thirds of his standing height: his hips go down with his hit zones (CharacterWeight.CROUCH_LOW),
        /// his feet stay on the floor where they stand and his knees over it.
        /// </summary>
        [Test]
        public void ACrouchingManKneelsLowWithHisFeetOnTheFloor()
        {
            Frames(0.5);
            float stood = Own(Bone("head")).y, hips = Own(Bone("pelvis")).y;
            stance = Stance.Crouch;
            float knee = float.MaxValue, foot = float.MaxValue;
            void Low()
            {
                knee = Mathf.Min(knee, Mathf.Min(Own(Bone("calf_l")).y, Own(Bone("calf_r")).y));
                foot = Mathf.Min(foot, Mathf.Min(Mathf.Min(Own(Bone("foot_l")).y, Own(Bone("foot_r")).y) - Ankle,
                    Mathf.Min(Own(Bone("ball_l")).y, Own(Bone("ball_r")).y) - Ball));
            }
            Frames(1.0, Low);
            float head = Own(Bone("head")).y, share = (head + HeadTop) / (stood + HeadTop);
            Debug.Log("WolfArena test: WEIGHT crouched " + Cm(head) + " of " + Cm(stood) + " cm, " + (share * 100f).ToString("F0", CultureInfo.InvariantCulture)
                + " %, hips " + Cm(Own(Bone("pelvis")).y) + " of " + Cm(hips) + ", the lower knee " + Cm(knee) + ", the lowest foot " + Cm(foot) + " over the floor");
            Assert.That(share, Is.InRange(0.64f, 0.69f), "the share of his standing height");
            for (int i = 0; i < Legs.Length; i++)
            {
                StandInSkeleton.Zone(Stance.Crouch, 10 + i, out GVec3 at, out GVec3 axis, out float r, out float h);
                GVec3 start = at - axis * (h * 0.5f - r);
                Assert.That(Vector3.Distance(Own(Bone(Legs[i])), GodotSpace.ToUnity(start)), Is.LessThan(0.03f), Legs[i] + ": m the drawn leg is off where it can be hit");
            }
            Assert.That(knee, Is.GreaterThan(0.05f), "his knees do not go through the floor");
            Assert.That(foot, Is.GreaterThan(-0.005f), "nor his feet");
            // walking so, every way, he goes over his knees (the one he knelt on comes up with his first step)
            string worst = "";
            for (int k = 0; k < 8; k++)
            {
                want = Vector3.zero;
                Frames(0.8);
                want = Quaternion.Euler(0f, k * 45f, 0f) * new Vector3(0f, 0f, Crouched);
                knee = foot = float.MaxValue;
                Frames(0.5, Low);
                float first = knee;
                knee = float.MaxValue;
                Frames(1.0, Low);
                worst += " " + (k * 45) + ": " + Cm(first) + ", " + Cm(knee) + " / " + Cm(foot);
                Assert.That(first, Is.GreaterThan(-0.01f), "his knees as he goes off, " + k * 45 + " degrees to his right");
                Assert.That(knee, Is.GreaterThan(0.06f), "his knees, walking " + k * 45 + " degrees to his right");
                Assert.That(foot, Is.GreaterThan(-0.005f), "his feet, walking " + k * 45 + " degrees to his right");
            }
            Debug.Log("WolfArena test: WEIGHT walking in a crouch, the lower knee as he goes off and on his way / the lowest foot (cm) by his way:" + worst);
        }

        const float HeadTop = 0.145f;                   // the top of his head over the head's bone
        static readonly string[] Legs = { "thigh_l", "thigh_r", "calf_l", "calf_r", "foot_l", "foot_r" };

        /// <summary>Another of an online match who runs another way than he aims (CharacterModel.ZonesTurn): the room has his hit
        /// zones along his aim, their head up to 30 cm from where he would be drawn. The body goes that way and its trunk stays
        /// upright: a shot at the middle of the head that is seen, from where he aims, is a headshot. (A sprint goes ahead.)</summary>
        [TestCase(-180f, false)]
        [TestCase(-135f, false)]
        [TestCase(-90f, false)]
        [TestCase(-45f, false)]
        [TestCase(45f, false)]
        [TestCase(90f, false)]
        [TestCase(135f, false)]
        [TestCase(-45f, true)]
        [TestCase(45f, true)]
        public void RunningAnotherWayThanHeAimsHisHeadIsDrawnInItsZone(float off, bool sprints)
        {
            sprint = sprints;
            m.ZonesTurn = off * Mathf.Deg2Rad;
            want = new Vector3(0f, 0f, sprints ? Sprint : Run);
            Frames(2.5);
            Vector3 h = Vector3.zero, c = Vector3.zero;
            Frames(1.2, () =>
            {
                h += (Own(Bone("head")) + Vector3.up * 0.025f) / 72f;
                c += Own((Bone("spine_02") + Bone("spine_03")) * 0.5f) / 72f;
            });
            Quaternion back = Quaternion.Euler(0f, -off, 0f);   // (he is turned to his left: his aim is that much to his right)
            Vector3 head = back * h - Zone(Stance.Stand, 0), chest = back * c - Zone(Stance.Stand, 2);
            Debug.Log("WolfArena test: WEIGHT turned " + off + (sprints ? " sprinting" : " running") + ": the drawn head " + Cm(head.magnitude) + " cm (" +
                Cm(new Vector2(head.x, head.y).magnitude) + " across his aim), the chest " + Cm(chest.magnitude) + " cm (" + Cm(new Vector2(chest.x, chest.y).magnitude) +
                ") off the server's");
            Assert.That(new Vector2(head.x, head.y).magnitude * 100f, Is.LessThan(12f), "seen from where he aims the head's middle is in its zone (a ball of 12 cm)");
            Assert.That(head.magnitude * 100f, Is.LessThan(14f), "and next to it from everywhere");
            Assert.That(chest.magnitude * 100f, Is.LessThan(18f), "the chest is in its zone (18 cm round its middle line)");
        }

        // ------------------------------------------------------------------ the feet

        struct Foot
        {
            public string AnkleBone, BallBone;
            public Vector3 Was;
            public bool WasDown;
        }

        // `seconds` of it: how far both feet slid over the floor while they were on it, the lowest a foot was over the floor,
        // the farthest an ankle was from its hip against the leg's length, the most a foot moved in one picture
        void Watch(double seconds, out float slid, out float lowest, out float stretch, out float jump, Action each = null)
        {
            var feet = new[] { new Foot { AnkleBone = "foot_l", BallBone = "ball_l" }, new Foot { AnkleBone = "foot_r", BallBone = "ball_r" } };
            float s = 0f, low = 9f, far = 0f, most = 0f;
            bool first = true;
            Frames(seconds, () =>
            {
                each?.Invoke();
                for (int i = 0; i < 2; i++)
                {
                    Vector3 ankle = Bone(feet[i].AnkleBone), ball = Bone(feet[i].BallBone);
                    float over = Mathf.Min(ball.y - Ball, ankle.y - Ankle);
                    low = Mathf.Min(low, over);
                    string side = i == 0 ? "_l" : "_r";
                    float leg = Vector3.Distance(Bone("thigh" + side), Bone("calf" + side)) + Vector3.Distance(Bone("calf" + side), ankle);
                    far = Mathf.Max(far, Vector3.Distance(Bone("thigh" + side), ankle) / leg);
                    Vector3 flat = new Vector3(ball.x, 0f, ball.z);
                    bool down = over < 0.025f;
                    if (!first)
                    {
                        most = Mathf.Max(most, Vector3.Distance(flat, feet[i].Was));
                        if (down && feet[i].WasDown)
                            s += Vector3.Distance(flat, feet[i].Was);
                    }
                    feet[i].Was = flat;
                    feet[i].WasDown = down;
                }
                first = false;
            });
            slid = s;
            lowest = low;
            stretch = far;
            jump = most;
        }

        void Sound(float lowest, float stretch, string what)
        {
            Assert.That(lowest, Is.GreaterThan(-0.004f), what + ": no foot in the floor (m)");
            Assert.That(stretch, Is.LessThanOrEqualTo(1.0005f), what + ": no leg longer than it is");
        }

        [Test]
        public void AFootThatStandsStaysWhereItIsWhileHeTurnsAndChangesSides()
        {
            // what the clips alone had: 0.62, 1.24, 0.55, 1.04, 0.84, 0.40, 0.29, 0.32 m
            Frames(1.5);
            turn = 180f;
            Watch(0.5, out float a, out float low, out float far, out _);
            turn = 0f;
            Watch(0.5, out float b, out float low2, out float far2, out _);
            Assert.That(a + b, Is.LessThan(0.2f), "turning 90 degrees on the spot (m)");
            Sound(Mathf.Min(low, low2), Mathf.Max(far, far2), "turning");
            Frames(1.0);
            turn = -360f;
            Watch(0.5, out a, out low, out far, out _);
            turn = 0f;
            Watch(0.5, out b, out low2, out far2, out _);
            Assert.That(a + b, Is.LessThan(0.4f), "half a turn on the spot");
            Sound(Mathf.Min(low, low2), Mathf.Max(far, far2), "turning round");
            Frames(1.0);
            turn = 40f;
            Watch(0.5, out a, out _, out _, out _);
            turn = -40f;
            Watch(0.5, out b, out _, out _, out _);
            turn = 0f;
            Assert.That(a + b, Is.LessThan(0.02f), "a look to the side and back");
            Vector3 right = parent.transform.right, ahead = parent.transform.forward;
            // wherever his stride is when he changes (eight moments of it, 75 ms apart)
            void Change(Vector3 from, Vector3 to, float most, float usual, string what)
            {
                float all = 0f;
                for (int i = 0; i < 8; i++)
                {
                    want = from;
                    Frames(1.5 + i * 0.075);
                    want = to;
                    Watch(0.5, out float slid, out float lowest, out float stretch, out _);
                    Assert.That(slid, Is.LessThan(most), what + $" (m), moment {i} of 8");
                    Sound(lowest, stretch, what);
                    all += slid / 8f;
                }
                Assert.That(all, Is.LessThan(usual), what + ": on the average (m)");
            }

            Change(right * -Run, right * Run, 0.42f, 0.23f, "from left to right at a run");      // (the clips alone: 1.10 on the average, 1.58 at most)
            Change(ahead * Run, ahead * -Run, 0.36f, 0.2f, "from ahead to back");                // (1.02, 1.70)
            Change(Vector3.zero, ahead * Run, 0.25f, 0.14f, "a start");                           // (0.50, 0.86)
            Change(ahead * Run, Vector3.zero, 0.15f, 0.08f, "a stop");                            // (0.33, 0.43)
        }

        [Test]
        public void TheFeetGoWithTheFloorInEveryWayHeRuns()
        {
            foreach ((string name, Vector3 v, Stance s) in new[]
            {
                ("walking", new Vector3(0f, 0f, 1.85f), Stance.Stand), ("running", new Vector3(0f, 0f, Run), Stance.Stand),
                ("running to the right", new Vector3(Run, 0f, 0f), Stance.Stand), ("running to the left", new Vector3(-Run, 0f, 0f), Stance.Stand),
                ("running back", new Vector3(0f, 0f, -Run), Stance.Stand), ("back to the right", new Vector3(Run * 0.7071f, 0f, -Run * 0.7071f), Stance.Stand),
                ("walking in a crouch", new Vector3(0f, 0f, Crouched), Stance.Crouch), ("in a crouch to the right", new Vector3(Crouched, 0f, 0f), Stance.Crouch),
            })
            {
                want = v;
                stance = s;
                Frames(2.0);
                Watch(1.2, out float slid, out float lowest, out float stretch, out float jump);
                Assert.That(slid / 1.2f, Is.LessThan(0.25f), name + ": m/s a standing foot slides, its touchdown too (the back diagonal had 2.5)");
                Assert.That(jump, Is.LessThan(0.34f), name + ": no foot jumps (m from one picture to the next)");
                Sound(lowest, stretch, name);
            }
        }

        // ------------------------------------------------------------------ the lean

        // degrees the line from his hips to his neck leans forward and to his right
        Vector2 Trunk()
        {
            Vector3 d = Own(Bone("neck_01")) - Own(Bone("pelvis"));
            return new Vector2(Mathf.Atan2(d.x, d.y), Mathf.Atan2(d.z, d.y)) * Mathf.Rad2Deg;
        }

        Vector2 MeanTrunk(double seconds)
        {
            Vector2 sum = Vector2.zero;
            int n = 0;
            Frames(seconds, () =>
            {
                sum += Trunk();
                n++;
            });
            return sum / n;
        }

        [Test]
        public void HeLeansIntoHisRunHisCurveAndHisStart()
        {
            Frames(2.0);
            Vector2 still = MeanTrunk(0.6);
            float most = 0f;
            want = Vector3.forward * Run;
            Frames(0.4, () => most = Mathf.Max(most, Trunk().y));
            Frames(1.5);
            Vector2 run = MeanTrunk(1.2);
            Debug.Log("WolfArena test: WEIGHT leans " + (run.y - still.y).ToString("0.0") + " degrees farther forward at a run than standing, " + (most - still.y).ToString("0.0") + " as he starts");
            Assert.That(run.y - still.y, Is.InRange(9f, 13f), "degrees farther forward at a run than standing");
            Assert.That(most, Is.GreaterThan(run.y + 3.5f), "and more than that as he starts");
            float least = 90f;
            want = Vector3.zero;
            Frames(0.4, () => least = Mathf.Min(least, Trunk().y));
            Assert.That(least, Is.LessThan(still.y - 0.5f), "a short lean back as he stops");
            sprint = true;
            want = Vector3.forward * Sprint;
            Frames(2.0);
            float fast = MeanTrunk(1.2).y - still.y;
            Debug.Log("WolfArena test: WEIGHT leans " + fast.ToString("0.0") + " degrees at a sprint");
            Assert.That(fast, Is.InRange(14f, 17f), "a sprint");
            sprint = false;
            turn = 120f;
            for (int i = 0; i < 90; i++)
            {
                want = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * Run;
                Frame();
            }
            Vector2 curve = Vector2.zero;
            for (int i = 0; i < 72; i++)
            {
                want = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * Run;
                Frame();
                curve += Trunk() / 72f;
            }
            Assert.That(curve.x - run.x, Is.InRange(2.5f, 9f), "into a curve to the right");
        }

        // m by which a level shot at this place (off his feet, in the way he faces), from before him or from his side, passes the
        // nearest of the zones a standing man has on the server (less than 0: it meets one)
        static float Past(Vector3 at, bool fromHisSide)
        {
            float nearest = float.MaxValue;
            Vector2 Seen(Vector3 v) => new Vector2(fromHisSide ? v.z : v.x, v.y);
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                StandInSkeleton.Zone(Stance.Stand, i, out GVec3 centre, out GVec3 axis, out float radius, out float height);
                Vector3 middle = GodotSpace.ToUnity(centre), half = GodotSpace.ToUnity(axis) * Mathf.Max(height * 0.5f - radius, 0f);
                Vector2 a = Seen(middle - half), b = Seen(middle + half), p = Seen(at), d = b - a;
                float along = d.sqrMagnitude < 1e-8f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
                nearest = Mathf.Min(nearest, (a + d * along - p).magnitude - radius);
            }
            return nearest;
        }

        /// <summary>
        /// Out of a stand he throws himself into his run, the right leg far behind him, and is up again as his left foot lands. For
        /// that moment his head is drawn under its zone: it is no farther before it than at a sprint, a shot at it from the front
        /// meets him, and one from his side passes him by 2.5 cm at most (4.4 as he started without it).
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void OutOfAStandHeThrowsHimselfIntoHisRun(bool sprints)
        {
            Frames(2.0);
            float still = Trunk().y, hips = Own(Bone("pelvis")).y, most = 0f, at = 0f, low = hips, before = 0f, under = 0f, side = -1f, behind = 0f, later = 1f;
            sprint = sprints;
            want = Vector3.forward * (sprints ? Sprint : Run);
            int i = 0;
            Frames(0.6, () =>
            {
                i++;
                float t = Trunk().y;
                if (t > most)
                {
                    most = t;
                    at = i / 60f;
                }
                low = Mathf.Min(low, Own(Bone("pelvis")).y);
                Vector3 head = Own(Bone("head")) + Vector3.up * 0.025f, off = head - Zone(Stance.Stand, 0);
                if (i == 8)
                {
                    before = off.z;
                    under = -off.y;
                    behind = Own(Bone("pelvis")).z - Own(Bone("foot_r")).z;
                }
                if (i == 24)
                    later = (float)m.Locomotion.Weight.Dive;
                string when = (i / 60f).ToString("0.00", CultureInfo.InvariantCulture) + " s after the stick: ";
                Assert.That(off.z, Is.LessThan(0.105f), when + "m his head is before its zone");
                Assert.That(Past(head, false), Is.LessThan(0f), when + "m by which a shot at his head from the front passes him");
                side = Mathf.Max(side, Past(head, true));
            });
            Debug.Log("WolfArena test: WEIGHT dives into a " + (sprints ? "sprint" : "run") + ": the trunk " + still.ToString("0") + " > " + most.ToString("0") + " degrees at "
                + at.ToString("0.00", CultureInfo.InvariantCulture) + " s; the hips " + Cm(hips - low) + " cm lower; at 0.13 s the right foot is " + Cm(behind) + " cm behind them, the head "
                + Cm(before) + " cm before its zone and " + Cm(under) + " under it; from his side a shot at it passes him by " + Cm(side));
            Assert.That(most - still, Is.InRange(20f, 30f), "degrees his trunk goes down");
            Assert.That(at, Is.InRange(0.12f, 0.2f), "s after the stick");
            Assert.That(behind, Is.GreaterThan(0.2f), "m his right foot is behind his hips at 0.13 s");
            Assert.That(later, Is.LessThan(0.015f), "rad of it at 0.4 s: he is up again");
            Assert.That(side, Is.LessThan(0.025f), "m by which a shot at his head from his side passes him");
        }

        /// <summary>
        /// Running ahead with the gun low there is a swing in every stride: his chest nods as each foot lands and turns to each side
        /// against the leading leg. His head stays where it was without it (a centimetre) and looks ahead, and with the gun up there
        /// is none of it.
        /// </summary>
        [TestCase(false, 9f, 12f)]
        [TestCase(true, 17f, 22f)]
        public void EveryStrideSwingsHisTrunkAndHisHeadStaysWhereItIs(bool sprints, float turnsLeast, float turnsMost)
        {
            Frames(2.0);
            Quaternion still = Quaternion.Inverse(parent.transform.rotation) * m.Bone("spine_03").rotation;
            sprint = sprints;
            want = Vector3.forward * (sprints ? Sprint : Run);
            void Watch(out float nods, out float turns, out float against, out Vector3 head)
            {
                Vector2 low = Vector2.one * 999f, high = -low;
                Vector3 least = Vector3.one * 999f, most = -least;
                float lead = 0f, turned = 0f, both = 0f;
                Frames(1.5, () =>
                {
                    Quaternion own = Quaternion.Inverse(parent.transform.rotation) * m.Bone("spine_03").rotation * Quaternion.Inverse(still);
                    Vector3 up = own * Vector3.up, right = own * Vector3.right, h = Own(Bone("head"));
                    var chest = new Vector2(Mathf.Atan2(up.z, up.y), Mathf.Atan2(-right.z, right.x)) * Mathf.Rad2Deg;
                    low = Vector2.Min(low, chest);
                    high = Vector2.Max(high, chest);
                    least = Vector3.Min(least, h);
                    most = Vector3.Max(most, h);
                    float left = Own(Bone("foot_l")).z - Own(Bone("foot_r")).z;
                    lead += left / 90f;
                    turned += chest.y / 90f;
                    both += left * chest.y / 90f;
                });
                nods = high.x - low.x;
                turns = high.y - low.y;
                against = both - lead * turned;
                head = most - least;
            }

            Frames(2.0);
            Watch(out float nods, out float turns, out float against, out Vector3 head);
            Debug.Log("WolfArena test: WEIGHT swings at a " + (sprints ? "sprint" : "run") + ": the chest nods " + nods.ToString("0.0") + " degrees and turns " + turns.ToString("0.0")
                + "; the head goes " + Cm(head.z) + " cm ahead and back, " + Cm(head.x) + " to the sides");
            Assert.That(nods, Is.InRange(5f, 7f), "degrees his chest nods, from the one end to the other (the clip's own half a degree with it)");
            Assert.That(turns, Is.InRange(turnsLeast, turnsMost), "degrees it turns, from the one side to the other");
            Assert.That(against, Is.LessThan(0f), "against the leading leg");
            Assert.That(head.z, Is.LessThan(0.02f), "m his head goes ahead and back");
            Assert.That(head.x, Is.LessThan(0.03f), "m and to the sides");
            sprint = false;
            aiming = true;
            Frames(0.6);
            Watch(out nods, out turns, out _, out _);
            Assert.That(nods, Is.LessThan(2f), "the gun up");
            Assert.That(turns, Is.LessThan(2f), "the gun up");
        }

        [Test]
        public void HisHeadStaysLevelAndLooksAhead()
        {
            // the way the head points in his own frame, standing still
            Frames(2.0);
            Quaternion still = Quaternion.Inverse(parent.transform.rotation) * m.Bone("head").rotation;
            foreach (Vector3 v in new[] { new Vector3(0f, 0f, Run), new Vector3(Run, 0f, 0f), new Vector3(-Run, 0f, 0f), new Vector3(0f, 0f, -Run) })
            {
                want = v;
                float most = 0f, sum = 0f;
                Frames(0.5);
                Frames(1.2, () =>
                {
                    Quaternion own = Quaternion.Inverse(parent.transform.rotation) * m.Bone("head").rotation;
                    float off = Quaternion.Angle(own, still);
                    most = Mathf.Max(most, off);
                    sum += off / 72f;
                });
                Assert.That(sum, Is.LessThan(8f), v + ": degrees the head is turned off where it looks standing still");
                Assert.That(most, Is.LessThan(10f), v + ": and at the most");
            }
        }

        [Test]
        public void NothingJumpsFromOnePictureToTheNext()
        {
            var r = new System.Random(5);
            string[] bones = { "pelvis", "spine_03", "head", "calf_l", "calf_r", "foot_l", "foot_r" };
            var was = new Vector3[bones.Length];
            Frames(1.0);
            for (int i = 0; i < bones.Length; i++)
                was[i] = Own(Bone(bones[i]));
            for (int k = 0; k < 24; k++)
            {
                float a = (float)(r.NextDouble() * 2.0 * Math.PI);
                want = r.Next(4) == 0 ? Vector3.zero : new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * Run;
                turn = (float)(r.NextDouble() - 0.5) * 500f;
                aiming = r.Next(2) == 0;
                Frames(0.4, () =>
                {
                    for (int i = 0; i < bones.Length; i++)
                    {
                        Vector3 at = Own(Bone(bones[i]));
                        float most = i < 3 ? 0.06f : i < 5 ? 0.24f : 0.42f;
                        Assert.That(Vector3.Distance(at, was[i]), Is.LessThan(most), bones[i] + " in his own frame, m from one picture to the next");
                        was[i] = at;
                    }
                });
            }
        }

        [Test]
        public void ItAllocatesNothing()
        {
            want = new Vector3(3f, 0f, 3f);
            turn = 90f;
            Frames(1.0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                m.UpdateSkeleton();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
        }
    }
}
