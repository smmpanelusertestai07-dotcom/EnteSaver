// A jump on the real rig (Resources/Art/character) at 60 pictures a second, lifted as the rules lift it (FighterMotion.JUMP_V,
// GRAVITY): the knees bend in the picture of the tap, the legs are drawn up while he is in the air, landing they give and are
// up again within a quarter of a second, and nothing jumps on the way. In the Godot game's clips the legs came up a third of
// a second after the tap, and landing he stood still and went into a crouch for 0.4 s (Tools/ported_from/body.txt).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class JumpTests
    {
        const double Dt = 1.0 / 60.0;

        static readonly string[] Joints =
        {
            "hand_l", "hand_r", "lowerarm_l", "lowerarm_r", "head", "pelvis", "calf_l", "calf_r", "foot_l", "foot_r", "ball_l", "ball_r",
        };

        static readonly string[] Guns = { "weapon_ar", "weapon_sniper", "weapon_pistol", "" };

        GameObject parent;
        CharacterModel m;
        Func<double> clock;
        static double starts;
        double now;
        Vector3 speed, want;
        float height, rises;
        bool onFloor, aiming;
        Transform[] joints;

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;                          // (the shots of the test before are long past)
            FighterBase.Clock = () => now;
            CharacterModel.DetailEnabled = false;           // (his legs are his own however far he runs from a camera)
            parent = new GameObject(nameof(JumpTests));
            m = CharacterModel.Create(parent.transform, "default");
            Assert.That(m, Is.Not.Null, "the character model (Resources/Art/character)");
            joints = Array.ConvertAll(Joints, m.Bone);
            speed = want = Vector3.zero;
            height = rises = 0f;
            onFloor = true;
            aiming = false;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            FighterBase.Clock = clock;
            CharacterModel.DetailEnabled = true;
        }

        void Frame()
        {
            now += Dt;
            speed = Vector3.MoveTowards(speed, want, (onFloor ? 38f : 9f) * (float)Dt);
            if (!onFloor)
            {
                rises -= (float)(FighterMotion.GRAVITY * Dt);
                height += rises * (float)Dt;
                if (height <= 0f)
                {
                    height = 0f;
                    onFloor = true;
                }
            }
            Vector3 p = parent.transform.position + speed * (float)Dt;
            p.y = height;
            parent.transform.position = p;
            m.Tick(new GVec2(speed.x, speed.z), Stance.Stand, onFloor, false, aiming, Dt);
            m.SetAim(0f, Vector3.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        void Frames(double seconds)
        {
            for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
                Frame();
        }

        // the tap, in the tick of its picture
        void Jump()
        {
            m.OnJump();
            onFloor = false;
            rises = (float)FighterMotion.JUMP_V;
        }

        // how far a knee is bent (degrees; 0: a straight leg)
        float Knee(string side)
        {
            Vector3 knee = m.Bone("calf_" + side).position;
            return Vector3.Angle(knee - m.Bone("thigh_" + side).position, m.Bone("foot_" + side).position - knee);
        }

        float Knees() => Mathf.Min(Knee("l"), Knee("r"));

        float Head() => m.Bone("head").position.y - parent.transform.position.y;

        static IEnumerable<TestCaseData> Ways()
        {
            foreach (string gun in Guns)
                foreach (string how in new[] { "standing", "running", "aiming" })
                    if (gun != "" || how != "aiming")
                        yield return new TestCaseData(gun, how);
        }

        [TestCaseSource(nameof(Ways))]
        public void TheKneesBendWithTheTapTheLegsAreDrawnUpAndTheyGiveShortlyAsHeLands(string gun, string how)
        {
            string who = (gun == "" ? "the fists" : gun) + ", " + how;
            m.SetLoadout(gun);
            aiming = how == "aiming";
            want = how == "running" ? new Vector3(0f, 0f, (float)FighterMotion.RUN_SPEED) : Vector3.zero;
            Frames(1.5);
            float still = Knees(), stands = 0f, lowest = 9f;
            for (int i = 0; i < 40; i++)
            {
                Frame();
                stands += Head() / 40f;
                lowest = Mathf.Min(lowest, Head());
            }
            Vector3 root = parent.transform.position;
            Vector3[] was = Array.ConvertAll(joints, j => j.position - root);

            Jump();
            float under = 0f, landed = -1f, after = 0f;
            for (int i = 1; i <= 80; i++)
            {
                Frame();
                double t = i * Dt;
                string when = who + ", " + t.ToString("0.000") + " s after the tap: ";
                root = parent.transform.position;
                if (i == 1)
                    Assert.That(Knees(), Is.GreaterThan(how == "running" ? 42f : still + 20f), when + "the knees bent");
                if (t > 0.2 && t < 0.5)
                    Assert.That(Knees(), Is.GreaterThan(80f), when + "the legs drawn up");
                if (onFloor && landed < 0f)
                    landed = (float)t;
                if (landed >= 0f)
                {
                    float down = (how == "running" ? lowest : stands) - Head();
                    if (down > under)
                        under = down;
                    if (t - landed > 0.2 && how != "running")
                        after = Mathf.Max(after, Mathf.Abs(down));
                }
                bool low = landed >= 0f && t - landed > 0.15;       // (the gun goes down after it, in 0.18 s)
                for (int k = 0; k < joints.Length; k++)
                {
                    Vector3 p = joints[k].position - root;
                    float moved = Vector3.Distance(p, was[k]), most = k < 4 ? gun == "" ? 0.12f : low ? 0.14f : 0.09f : k < 6 ? 0.08f : i == 1 && how == "running" ? 0.16f : 0.13f;
                    Assert.That(moved, Is.LessThan(most), when + Joints[k] + " moves " + (moved * 100f).ToString("0.0") + " cm in one picture");
                    was[k] = p;
                }
                Assert.That(Mathf.Min(m.Bone("ball_l").position.y, m.Bone("ball_r").position.y) - root.y, Is.GreaterThan(-0.005f), when + "no foot in the floor");
                if (gun != "")
                {
                    Assert.That(m.HoldErrorRight, Is.LessThan(0.01f), when + "the firing hand on the gun");
                    Assert.That(m.HoldErrorLeft, Is.LessThan(0.01f), when + "the other hand on the gun");
                }
            }
            Assert.That(landed, Is.InRange(0.6f, 0.75f), who + ": the rules' time in the air");
            Assert.That(under, how == "running" ? Is.InRange(0.04f, 0.13f) : Is.InRange(0.07f, 0.13f), who + ": how far he gives as he lands (m)");
            Assert.That(after, Is.LessThan(0.03f), who + ": up again after a fifth of a second");
        }

        /// The tap comes at any point of his stride: no foot is thrown (half of the jump's clip in the first picture threw one
        /// 27 cm; running, a foot goes 9 cm in a picture).
        [Test]
        public void AtARunNoFootIsThrownWhereverTheStrideIs([NUnit.Framework.Range(0, 13)] int phase)
        {
            m.SetLoadout("weapon_ar");
            want = new Vector3(0f, 0f, (float)FighterMotion.RUN_SPEED);
            Frames(1.5 + phase * 0.05);
            Vector3 root = parent.transform.position;
            Vector3[] was = Array.ConvertAll(joints, j => j.position - root);
            Jump();
            for (int i = 1; i <= 8; i++)
            {
                Frame();
                root = parent.transform.position;
                for (int k = 0; k < joints.Length; k++)
                {
                    Vector3 p = joints[k].position - root;
                    Assert.That(Vector3.Distance(p, was[k]), Is.LessThan(Joints[k][0] == 'b' ? 0.21f : 0.18f), "picture " + i + " after the tap: " + Joints[k]);
                    was[k] = p;
                }
            }
        }

        [Test]
        public void AStepDownIsNoLanding()
        {
            m.SetLoadout("weapon_ar");
            Frames(1.0);
            float stands = Head();
            onFloor = false;
            height = 0.2f;
            Frames(0.15);
            Assert.That(onFloor, Is.True);
            for (int i = 0; i < 20; i++)
            {
                Frame();
                Assert.That(Head(), Is.EqualTo(stands).Within(0.05f));
            }
        }
    }
}
