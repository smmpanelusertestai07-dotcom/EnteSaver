// A pose never jumps: every change of what a fighter does (a shot, a hit, a throw, a heal, another gun, crouching, lying down,
// getting up), on the real rig (Resources/Art/character) at 60 pictures a second. No picture moves a hand, the gun, a knee or
// the head farther than a man can, no change is over in a picture or two, no foot and no knee is in the floor, and the gun is
// always there: in the hands, in the left hand while the right one throws, on the back or at the hip. In the Godot game's
// clips a gun change moved a hand 59 cm and the gun 43 cm in one picture, a hit threw the left hand 35 cm off the gun, and a
// man lying down had his feet 42 cm in the floor (Tools/ported_from/body.txt). A change made in the middle of another (up again
// on the way down, FIRE, a run or a jump while he gets up) goes on from the pose he is in.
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
    public sealed class PoseChangesTests
    {
        const double Dt = 1.0 / 60.0;
        static readonly float Run = (float)FighterMotion.RUN_SPEED;

        static readonly string[] Joints =
        {
            "hand_l", "hand_r", "lowerarm_l", "lowerarm_r", "head", "pelvis", "calf_l", "calf_r", "foot_l", "foot_r", "ball_l", "ball_r",
        };

        static readonly float Stoop = (float)FighterMotion.CROUCH_SPEED, Crawl = (float)FighterMotion.PRONE_SPEED;

        GameObject parent;
        CharacterModel m;
        Func<double> clock;
        static double starts;
        double now;
        Vector3 speed, want;
        Stance stance;
        bool aiming, onFloor;
        float height, rises;
        Transform[] joints;

        [SetUp]
        public void MakeTheBody()
        {
            clock = FighterBase.Clock;
            now = starts += 100.0;                          // (the shots of the test before are long past)
            FighterBase.Clock = () => now;
            CharacterModel.DetailEnabled = false;           // (his arms and legs are his own however far he runs from a camera)
            parent = new GameObject(nameof(PoseChangesTests));
            m = Body(parent);
            joints = Array.ConvertAll(Joints, m.Bone);
            speed = want = Vector3.zero;
            stance = Stance.Stand;
            aiming = false;
            onFloor = true;
            height = rises = 0f;
        }

        static CharacterModel Body(GameObject at)
        {
            CharacterModel body = CharacterModel.Create(at.transform, "default");
            Assert.That(body, Is.Not.Null, "the character model (Resources/Art/character)");
            return body;
        }

        [TearDown]
        public void RemoveIt()
        {
            m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            CharacterModel.DetailEnabled = true;
            FighterBase.Clock = clock;
        }

        void Frame()
        {
            now += Dt;
            speed = Vector3.MoveTowards(speed, want, (onFloor ? 38f : 9f) * (float)Dt);
            if (!onFloor)
            {
                rises -= (float)(FighterMotion.GRAVITY * Dt);
                height = Mathf.Max(height + rises * (float)Dt, 0f);
                onFloor = height <= 0f;
            }
            Vector3 p = parent.transform.position + speed * (float)Dt;
            p.y = height;
            parent.transform.position = p;
            Quaternion faces = parent.transform.rotation;
            Vector3 v = Quaternion.Inverse(faces) * speed;
            m.Tick(new GVec2(v.x, v.z), stance, onFloor, false, aiming, Dt);
            m.SetAim(0f, faces * Vector3.forward);
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
        }

        void Frames(double seconds)
        {
            for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
                Frame();
        }

        sealed class Change
        {
            public string Name;
            public Action<PoseChangesTests> Before, Go, Then;   // (Then: in the middle of it,
            public double After;                                // so many s after Go)
            public float Head = 1f, Knee = 4f, Foot = 4f, Hand = 18f;   // cm in one picture, at most
            public double Takes = 0.08;                         // s, at least
            public bool Gun = true;                             // a gun in the hands before and after
        }

        static readonly Change[] Changes =
        {
            new Change { Name = "a shot", Go = t => t.m.RaiseGun() },
            new Change { Name = "a hit", Go = t => t.m.PlayHit(), Head = 4f, Hand = 4f },
            new Change { Name = "a hit while he aims", Before = t => t.aiming = true, Go = t => t.m.PlayHit(), Head = 4f, Hand = 4f },
            new Change { Name = "a throw", Go = Throws, Head = 3f },
            new Change { Name = "a throw while he aims", Before = t => t.aiming = true, Go = Throws, Head = 3f },
            new Change { Name = "a throw in the middle of a throw", Go = Throws, Then = Throws, After = FighterRules.THROW_RELEASE, Head = 3f },
            new Change { Name = "a throw at the end of a throw", Go = Throws, Then = Throws, After = 0.8, Head = 3f },
            new Change { Name = "a heal", Go = t => t.m.PlayHeal(true) },
            new Change { Name = "a heal's end", Before = t => t.m.PlayHeal(true), Go = t => t.m.PlayHeal(false) },
            new Change { Name = "a shot after a heal", Before = t => t.m.PlayHeal(true), Hand = 19f, Go = t => { t.m.PlayHeal(false); t.m.RaiseGun(); } },
            new Change { Name = "the sidearm", Go = t => t.m.PlaySwap("weapon_sidearm", 0.15f), Takes = 0.25 },
            new Change { Name = "the gun again", Before = t => t.m.PlaySwap("weapon_sidearm", 0.15f), Go = t => t.m.PlaySwap(t.gun, 0.35f), Takes = 0.25 },
            new Change { Name = "the fists", Go = t => t.m.PlaySwap("", 0.2f), Takes = 0.2, Gun = false },
            new Change { Name = "from the fists", Before = t => t.m.PlaySwap("", 0.2f), Go = t => t.m.PlaySwap(t.gun, 0.35f), Takes = 0.2 },
            new Change { Name = "a reload", Go = t => t.m.PlayReload(2.4f) },
            // (a crouch takes a seventh of a second, not a fifth: 8 cm of the 56 in a picture, 7 of 41 before it was 15 cm lower)
            new Change { Name = "crouching", Go = t => t.stance = Stance.Crouch, Head = 8f, Knee = 8.5f },
            new Change { Name = "up from the crouch", Before = t => t.stance = Stance.Crouch, Go = t => t.stance = Stance.Stand, Head = 8f, Knee = 7f, Foot = 5f },
            new Change { Name = "lying down", Go = t => t.stance = Stance.Prone, Head = 11f, Knee = 13f, Foot = 15f, Takes = 0.25 },
            // (his gun goes low as he gets up, and his chest turns along)
            new Change { Name = "getting up", Before = t => t.stance = Stance.Prone, Go = t => t.stance = Stance.Stand, Head = 11.5f, Knee = 22f, Foot = 24f, Takes = 0.4 },
            new Change { Name = "from lying to the crouch", Before = t => t.stance = Stance.Prone, Go = t => t.stance = Stance.Crouch, Head = 11f, Knee = 15f, Foot = 16f, Takes = 0.25 },
            new Change { Name = "from the crouch to the floor", Before = t => t.stance = Stance.Crouch, Go = t => t.stance = Stance.Prone, Head = 11f, Knee = 13f, Foot = 15f, Takes = 0.25 },
            new Change { Name = "lying down at a run", Before = t => t.want = new Vector3(0f, 0f, Run), Head = 12f, Knee = 16f, Foot = 18f, Takes = 0.25,
                Go = t => { t.stance = Stance.Prone; t.want = new Vector3(0f, 0f, (float)FighterMotion.PRONE_SPEED); } },
            new Change { Name = "lying down as he backs off to a side", Before = t => t.want = new Vector3(0.6f, 0f, -0.8f) * Run, Head = 12f, Knee = 16f, Foot = 17f, Takes = 0.25,
                Go = t => { t.stance = Stance.Prone; t.want = new Vector3(0.6f, 0f, -0.8f) * Crawl; } },
            new Change { Name = "to the floor from a walk in the crouch", Before = t => { t.stance = Stance.Crouch; t.want = new Vector3(0f, 0f, Stoop); }, Head = 11f, Knee = 17f, Foot = 17f, Takes = 0.25, Go = Crawls },
            new Change { Name = "getting up into a run", Before = t => t.stance = Stance.Prone, Head = 12.5f, Knee = 18f, Foot = 15f, Takes = 0.25,
                Go = t => { t.stance = Stance.Stand; t.want = new Vector3(0f, 0f, Run); } },
            new Change { Name = "up again on the way down", Go = Lies, Then = Stands, After = 0.13, Head = 11f, Knee = 13f, Foot = 15f, Takes = 0.2 },
            new Change { Name = "FIRE with the tap that gets him up", Before = Lies, Go = Stands, Then = Fires, After = 0.017, Head = 11f, Knee = 13f, Foot = 16f, Takes = 0.2 },
            // (his left hand comes up from the floor to the gun at his shoulder: nearly a metre)
            new Change { Name = "FIRE as he gets up", Before = Lies, Go = Stands, Then = Fires, After = 0.083, Head = 11f, Knee = 16f, Foot = 17f, Hand = 26f, Takes = 0.2 },
            new Change { Name = "FIRE as he gets up from a crawl", Before = Crawls, Go = Stands, Then = Fires, After = 0.017, Head = 11f, Knee = 13f, Foot = 16f, Takes = 0.2 },
            new Change { Name = "down again as he gets up", Before = Lies, Go = Stands, Then = Lies, After = 0.117, Head = 12f, Knee = 16f, Foot = 20f, Takes = 0.2 },
            new Change { Name = "a jump as he gets up", Before = Lies, Go = Stands, Then = Jumps, After = 0.1, Head = 11f, Knee = 22f, Foot = 24f, Takes = 0.2 },
        };

        static void Lies(PoseChangesTests t) => t.stance = Stance.Prone;

        static void Crawls(PoseChangesTests t)
        {
            t.stance = Stance.Prone;
            t.want = new Vector3(0f, 0f, Crawl);
        }

        static void Stands(PoseChangesTests t) => t.stance = Stance.Stand;

        static void Fires(PoseChangesTests t) => t.m.RaiseGun();

        static void Throws(PoseChangesTests t) => t.m.PlayThrow();

        static void Jumps(PoseChangesTests t)
        {
            t.m.OnJump();
            t.onFloor = false;
            t.rises = (float)FighterMotion.JUMP_V;
        }

        string gun;

        static IEnumerable<TestCaseData> ChangesAndGuns()
        {
            foreach (Change c in Changes)
                foreach (string gun in new[] { "weapon_ar", "weapon_sniper", "weapon_pistol" })
                    yield return new TestCaseData(c.Name, gun);
        }

        [TestCaseSource(nameof(ChangesAndGuns))]
        public void NoPictureJumps(string change, string weapon)
        {
            gun = weapon;
            m.SetLoadout(gun);
            Change c = Array.Find(Changes, x => x.Name == change);
            c.Before?.Invoke(this);
            Frames(2.0);
            c.Go(this);
            var was = new Vector3[Joints.Length];
            var most = new float[Joints.Length];
            float gunMost = 0f, gunTurn = 0f, low = 9f;
            Vector3 gunWas = default;
            Quaternion turnWas = Quaternion.identity;
            Transform gunOf = null;
            double last = 0.0;
            bool seen = true;
            int went = 0;
            for (int i = 0; i <= 84; i++)
            {
                Vector3 at = parent.transform.position;
                float moved = 0f;
                for (int j = 0; j < Joints.Length; j++)
                {
                    Vector3 p = joints[j].position - at;
                    low = Mathf.Min(low, p.y * 100f);
                    if (i > 0)
                    {
                        float d = Vector3.Distance(p, was[j]) * 100f;
                        most[j] = Mathf.Max(most[j], d);
                        if (j < 6)
                            moved = Mathf.Max(moved, d);
                    }
                    was[j] = p;
                }
                if (moved > 0.35f)
                    last = i * Dt;
                Transform w = m.Weapon;
                if (c.Gun && i > 0)
                {
                    // (no holster holds a handgun: it is seen while his hand has it, AHandgunIsSeenOnlyWhileHisHandHasIt)
                    bool there = w != null && w.gameObject.activeSelf;
                    Assert.That(there || m.WeaponId == "weapon_pistol" || m.WeaponId == "weapon_sidearm", Is.True, change + ": the gun is there, " + i + " pictures in");
                    if (seen && !there)
                        went++;
                    seen = there;
                }
                if (i > 1 && w != null && w == gunOf)
                {
                    gunMost = Mathf.Max(gunMost, Vector3.Distance(w.position - at, gunWas) * 100f);
                    gunTurn = Mathf.Max(gunTurn, Quaternion.Angle(w.rotation, turnWas));
                }
                gunOf = i > 0 ? w : null;
                if (w != null)
                {
                    gunWas = w.position - at;
                    turnWas = w.rotation;
                }
                if (c.Then != null && i == (int)Math.Round(c.After / Dt))
                    c.Then(this);
                Frame();
            }
            string said = string.Format(CultureInfo.InvariantCulture,
                "hands {0:F1} {1:F1} cm, elbows {2:F1} {3:F1}, head {4:F1}, hips {5:F1}, knees {6:F1} {7:F1}, feet {12:F1} {13:F1}, the gun {8:F1} and {9:F0} degrees in one picture; {10:F0} ms; the lowest joint {11:F1} cm",
                most[0], most[1], most[2], most[3], most[4], most[5], most[6], most[7], gunMost, gunTurn, last * 1000.0, low,
                Mathf.Max(most[8], most[10]), Mathf.Max(most[9], most[11]));
            Debug.Log("WolfArena test: POSES " + change + " (" + weapon + "): " + said);
            Assert.That(went, Is.LessThan(2), change + ": a handgun that his hand left is back once, and stays");
            Assert.That(seen, Is.EqualTo(change != "a heal" || weapon != "weapon_pistol"), change + ": and is there at the end, but for a heal that goes on");
            for (int j = 0; j < Joints.Length; j++)
            {
                float limit = j < 4 ? c.Hand : j < 6 ? c.Head : j < 8 ? c.Knee : c.Foot;
                Assert.That(most[j], Is.LessThan(limit), change + ": cm " + Joints[j] + " moves in one picture. " + said);
            }
            Assert.That(gunMost, Is.LessThan(change == "a shot after a heal" ? 22f : c.Hand), change + ": cm the gun moves in one picture. " + said);
            Assert.That(gunTurn, Is.LessThan(37f), change + ": degrees the gun turns in one picture. " + said);
            Assert.That(last, Is.GreaterThanOrEqualTo(c.Takes - 1e-6), change + ": s it takes");
            Assert.That(low, Is.GreaterThan(-0.5f), change + ": cm the lowest joint is over the floor");
        }

        /// <summary>
        /// The firing hand goes round his right side between the gun on his back (a handgun at his hip) and his fists or the kit
        /// before him, at any moment of his stride: not through him, and no picture flings the arm.
        /// </summary>
        [Test]
        public void TheFiringHandGoesRoundHisSideToTheGunOnHisBackAndFromThere(
            [Values("to the fists", "from the fists", "a heal", "a heal's end")] string change, [Values(Stance.Stand, Stance.Crouch, Stance.Prone)] Stance as_)
        {
            Transform hand = m.Bone("hand_r"), elbow = m.Bone("lowerarm_r"), low = m.Bone("pelvis"), top = m.Bone("spine_03");
            float handMost = 0f, elbowMost = 0f, near = 99f;
            string handAt = "", elbowAt = "", nearAt = "";
            foreach (string weapon in new[] { "weapon_ar", "weapon_kar98k", "weapon_pistol" })
                for (int step = 0; step < 6; step++)
                {
                    m.Revive();
                    m.SetLoadout(weapon);
                    stance = as_;
                    want = new Vector3(0f, 0f, step == 0 ? 0f : as_ == Stance.Prone ? Crawl : as_ == Stance.Crouch ? Stoop : Run);
                    if (change == "from the fists")
                        m.PlaySwap("", 0.2f);
                    if (change == "a heal's end")
                        m.PlayHeal(true);
                    Frames(1.5 + step * 0.11);
                    switch (change)
                    {
                        case "to the fists": m.PlaySwap("", 0.2f); break;
                        case "from the fists": m.PlaySwap(weapon, 0.35f); break;
                        default: m.PlayHeal(change == "a heal"); break;
                    }
                    Vector3 handWas = hand.position - parent.transform.position, elbowWas = elbow.position - parent.transform.position;
                    for (int i = 1; i <= 50; i++)
                    {
                        Frame();
                        Vector3 at = parent.transform.position, h = hand.position - at, e = elbow.position - at;
                        string when = weapon + ", step " + step + ", picture " + i;
                        Most(ref handMost, Vector3.Distance(h, handWas) * 100f, ref handAt, when);
                        Most(ref elbowMost, Vector3.Distance(e, elbowWas) * 100f, ref elbowAt, when);
                        handWas = h;
                        elbowWas = e;
                        // his spine, from the hips to the chest, and how near the wrist comes to it
                        Vector3 a = low.position, way = top.position - a;
                        float along = Vector3.Dot(hand.position - a, way) / way.sqrMagnitude;
                        if (along > -0.1f && along < 1.1f)
                        {
                            float off = Vector3.Distance(hand.position, a + way * along) * 100f;
                            if (off < near)
                            {
                                near = off;
                                nearAt = when;
                            }
                        }
                    }
                    if (change == "a heal")
                        m.PlayHeal(false);
                }
            string said = string.Format(CultureInfo.InvariantCulture, "the hand {0:F1} cm ({1}), the elbow {2:F1} cm ({3}) in one picture at most; the wrist {4:F1} cm from the middle of his trunk ({5})",
                handMost, handAt, elbowMost, elbowAt, near, nearAt);
            Debug.Log("WolfArena test: ROUND HIS SIDE " + change + ", " + as_ + ": " + said);
            Assert.That(handMost, Is.LessThan(as_ == Stance.Prone ? 28f : 20f), said);       // (lying the way is half as long again)
            Assert.That(elbowMost, Is.LessThan(as_ == Stance.Prone ? 28f : 20f), said);
            Assert.That(near, Is.GreaterThan(17f), said);
        }

        /// <summary>
        /// At any moment of a punch the right hand may go to the handgun at his hip: the elbow goes round to its other side with
        /// it, it does not spring there in one picture.
        /// </summary>
        [Test]
        public void OutOfAPunchTheElbowComesRoundToTheGunAtHisHip([Values(Stance.Stand, Stance.Crouch, Stance.Prone)] Stance as_)
        {
            Transform elbow = m.Bone("lowerarm_r");
            float most = 0f;
            string where = "";
            for (int way = 0; way < 4; way++)
                for (int late = 0; late < 10; late++)
                {
                    m.Revive();
                    m.SetLoadout("weapon_ar");
                    stance = as_;
                    want = new Vector3(Mathf.Sin(way * Mathf.PI * 0.5f), 0f, Mathf.Cos(way * Mathf.PI * 0.5f)) * (as_ == Stance.Prone ? Crawl : as_ == Stance.Crouch ? Stoop : Run);
                    m.PlaySwap("", 0.2f);
                    Frames(1.5);
                    m.OnPunch();
                    Frames(0.0834 + late * 0.0334);                  // (his fist is out)
                    m.PlaySwap("weapon_sidearm", 0.5f);
                    Vector3 was = elbow.position - parent.transform.position;
                    for (int i = 1; i <= 40; i++)
                    {
                        Frame();
                        Vector3 e = elbow.position - parent.transform.position;
                        Most(ref most, Vector3.Distance(e, was) * 100f, ref where, way * 90 + " degrees, " + late * 2 + " pictures later, picture " + i);
                        was = e;
                    }
                }
            string said = string.Format(CultureInfo.InvariantCulture, "the elbow {0:F1} cm in one picture at most ({1})", most, where);
            Debug.Log("WolfArena test: OUT OF A PUNCH " + as_ + ": " + said);
            // (the gun he takes goes low in 0.18 s, not 0.45, and his elbow with it)
            Assert.That(most, Is.LessThan(as_ == Stance.Prone ? 30f : 25f), said);
        }

        /// <summary>Down to the floor and up from it his left hand is on the floor before him, not in it, and no gun goes through it.</summary>
        [Test]
        public void HisLeftHandIsOnTheFloorOnHisWayDownAndUp([Values("weapon_ar", "weapon_smg", "weapon_sniper", "weapon_pistol")] string gun, [Values(false, true)] bool up)
        {
            m.SetLoadout(gun);
            if (up)
                stance = Stance.Prone;
            Frames(2.0);
            stance = up ? Stance.Stand : Stance.Prone;
            float hand = 9f, muzzle = 9f;
            int down = 0;
            for (int i = 0; i < 40; i++)
            {
                Frame();
                float at = m.Bone("hand_l").position.y - parent.transform.position.y;
                hand = Mathf.Min(hand, at);
                if (at < 0.12f && m.Locomotion.HandDown > 0.5)
                    down++;
                muzzle = Mathf.Min(muzzle, m.MuzzlePosition().y - parent.transform.position.y);
            }
            Debug.Log("WolfArena test: HAND ON THE FLOOR " + gun + (up ? " up" : " down") + ": the wrist down to " + (hand * 100f).ToString("0.0") + " cm, there for " + down + " pictures; the muzzle down to " + (muzzle * 100f).ToString("0.0") + " cm");
            Assert.That(down, Is.GreaterThanOrEqualTo(3), "pictures with the hand on the floor");
            Assert.That(hand, Is.GreaterThan(0.02f), "on it, not in it");
            Assert.That(muzzle, Is.GreaterThan(-0.005f), "the gun over it");
        }

        /// <summary>
        /// A shot turns a man who ran another way to his aim in one picture: he is drawn coming round to it, no part of him
        /// springs, and when his first bullet leaves (8 pictures after the finger) the gun points along it, or nearly, had he run
        /// straight away from it; a shot leaves from the aim's muzzle at any time.
        /// </summary>
        [Test]
        public void AManWhoRanAnotherWayIsDrawnComingRoundToHisAim([Values(Stance.Stand, Stance.Crouch)] Stance as_,
            [Values("weapon_ar", "weapon_sniper", "weapon_pistol", "")] string weapon)
        {
            m.Posed += () => { };                           // (his hit zones stand on the drawn bones)
            var most = new float[Joints.Length];
            var where = new string[Joints.Length];
            var was = new Vector3[Joints.Length];
            Transform pelvis = m.Bone("pelvis");
            foreach (float off in new[] { 45f, 90f, 135f, 180f, -90f, -135f })
                for (int step = 0; step < 4; step++)
                {
                    m.Revive();
                    m.SetLoadout(weapon);
                    stance = as_;
                    parent.transform.rotation = Quaternion.Euler(0f, off, 0f);
                    want = parent.transform.forward * (as_ == Stance.Crouch ? Stoop : Run);
                    speed = want;
                    Frames(1.0 + step * 0.1);
                    for (int j = 0; j < joints.Length; j++)
                        was[j] = joints[j].position - parent.transform.position;
                    Quaternion hips = pelvis.rotation;
                    parent.transform.rotation = Quaternion.identity;          // (Player.FaceAim)
                    m.PlaceGun();
                    for (int i = 1; i <= 8; i++)
                    {
                        Frame();
                        for (int j = 0; j < joints.Length; j++)
                        {
                            Vector3 p = joints[j].position - parent.transform.position;
                            Most(ref most[j], Vector3.Distance(p, was[j]) * 100f, ref where[j], off + " degrees, step " + step + ", picture " + i);
                            was[j] = p;
                        }
                        Assert.That(Quaternion.Angle(pelvis.rotation, hips), Is.LessThan(40f), "his hips turn in steps (" + off + ")");
                        hips = pelvis.rotation;
                        if (weapon.Length > 0)
                            Assert.That(Vector3.Angle(m.MuzzlePosition() - joints[3].position, Vector3.forward), Is.LessThan(70f), "a shot leaves ahead of him, along his aim");
                    }
                    if (weapon.Length > 0)
                        Assert.That(Vector3.Angle(m.Weapon.forward, Vector3.forward), Is.LessThan(off == 180f ? 30f : 2f), "his gun is on the aim in time for the first bullet (" + off + ")");
                }
            string said = "";
            for (int j = 0; j < Joints.Length; j++)
                said += string.Format(CultureInfo.InvariantCulture, "{0}{1} {2:F1} cm ({3})", j > 0 ? ", " : "", Joints[j], most[j], where[j]);
            Debug.Log("WolfArena test: COMES ROUND " + as_ + " " + (weapon.Length > 0 ? weapon : "fists") + ": " + said);
            for (int j = 0; j < Joints.Length; j++)
                Assert.That(most[j], Is.LessThan(Joints[j].StartsWith("hand_") ? 40f : Joints[j] == "head" ? 8f : 28f), Joints[j] + " (cm in one picture)");
        }

        /// <summary>Another phone's man (who is not hit where he is drawn) faces the way his room has him, at once.</summary>
        [Test]
        public void AnotherPhonesManFacesTheWayHisRoomHasHim([Values(false, true)] bool here)
        {
            if (here)
                m.Posed += () => { };
            Transform l = m.Bone("thigh_l"), r = m.Bone("thigh_r");
            parent.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            want = speed = parent.transform.forward * Run;
            Frames(1.0);
            Vector3 hips = Quaternion.Inverse(parent.transform.rotation) * (r.position - l.position);
            parent.transform.rotation = Quaternion.identity;
            Frame();
            float off = Vector3.Angle(hips, r.position - l.position);
            Assert.That(off, here ? Is.InRange(50f, 80f) : Is.LessThan(15f), "how far his hips are behind the way he faces (degrees)");
        }

        /// <summary>
        /// He goes down, and comes up again, out of any step of a walk in the crouch and of a run, whichever way he goes: no
        /// picture throws a foot or a knee farther than the steps of the run themselves.
        /// </summary>
        [Test]
        public void OutOfAnyStepNoFootIsThrownOnTheWayToTheFloorAndUpFromIt([Values(Stance.Crouch, Stance.Stand)] Stance from,
            [Values("down", "up")] string way, [Values(0, 90, 180, 270)] int to)
        {
            m.SetLoadout("weapon_ar");
            float footMost = 0f, kneeMost = 0f;
            string footAt = "", kneeAt = "";
            var was = new Vector3[Joints.Length];
            var dir = new Vector3(Mathf.Sin(to * Mathf.Deg2Rad), 0f, Mathf.Cos(to * Mathf.Deg2Rad));
            for (int step = 0; step < 24; step++)
            {
                m.Revive();
                stance = way == "down" ? from : Stance.Prone;
                want = dir * (way != "down" ? Crawl : from == Stance.Stand ? Run : Stoop);
                Frames(1.2 + step * 0.0334);
                stance = way == "down" ? Stance.Prone : from;
                want = dir * (way == "down" ? Crawl : from == Stance.Stand ? Run : Stoop);
                Vector3 at = parent.transform.position;
                for (int j = 6; j < Joints.Length; j++)
                    was[j] = joints[j].position - at;
                for (int i = 1; i <= 40; i++)
                {
                    Frame();
                    at = parent.transform.position;
                    for (int j = 6; j < Joints.Length; j++)
                    {
                        Vector3 p = joints[j].position - at;
                        float d = Vector3.Distance(p, was[j]) * 100f;
                        was[j] = p;
                        string when = "step " + step + ", picture " + i + ", " + Joints[j];
                        if (j < 8)
                            Most(ref kneeMost, d, ref kneeAt, when);
                        else
                            Most(ref footMost, d, ref footAt, when);
                    }
                }
            }
            string said = string.Format(CultureInfo.InvariantCulture, "a knee {0:F1} cm ({1}), a foot {2:F1} cm ({3}) in one picture at most", kneeMost, kneeAt, footMost, footAt);
            Debug.Log("WolfArena test: ANY STEP " + from + " " + way + ", " + to + " degrees: " + said);
            Assert.That(kneeMost, Is.LessThan(from == Stance.Crouch ? 20f : 27f), said);
            Assert.That(footMost, Is.LessThan(from == Stance.Crouch ? 23f : 27f), said);
        }

        static void Most(ref float most, float now, ref string at, string when)
        {
            if (now <= most)
                return;
            most = now;
            at = when;
        }

        static readonly Change[] LyingChanges =
        {
            new Change { Name = "a throw", Go = Throws, Hand = 16f },
            new Change { Name = "a throw in the middle of a throw", Go = Throws, Then = Throws, After = FighterRules.THROW_RELEASE },
            new Change { Name = "a heal", Go = t => t.m.PlayHeal(true) },
            new Change { Name = "a heal's end", Before = t => t.m.PlayHeal(true), Go = t => t.m.PlayHeal(false), Hand = 22f },
            new Change { Name = "a shot after a heal", Before = t => t.m.PlayHeal(true), Go = t => { t.m.PlayHeal(false); t.m.RaiseGun(); }, Hand = 32f },
            new Change { Name = "a reload", Go = t => t.m.PlayReload(1.6f) },
            new Change { Name = "the sidearm", Go = t => t.m.PlaySwap("weapon_sidearm", 0.22f), Hand = 24f },
            new Change { Name = "the gun again", Before = t => t.m.PlaySwap("weapon_sidearm", 0.22f), Go = t => t.m.PlaySwap(t.gun, 0.35f), Hand = 24f },
            new Change { Name = "a throw with bare hands", Before = t => t.m.PlaySwap("", 0.2f), Go = Throws, Hand = 16f },
            new Change { Name = "a punch", Before = t => t.m.PlaySwap("", 0.2f), Go = t => t.m.OnPunch() },
            new Change { Name = "the other fist", Before = t => { t.m.PlaySwap("", 0.2f); t.m.OnPunch(); }, Go = t => t.m.OnPunch(), Hand = 22f },
        };

        static readonly string[] Arms =
        {
            "hand_l", "hand_r", "lowerarm_l", "lowerarm_r", "index_01_l", "index_01_r", "pinky_01_l", "pinky_01_r",
        };

        static IEnumerable<TestCaseData> WhatHeDoesLying()
        {
            foreach (Change c in LyingChanges)
                foreach (string gun in new[] { "weapon_ar", "weapon_sniper", "weapon_pistol" })
                    foreach (bool crawls in new[] { false, true })
                        yield return new TestCaseData(c.Name, gun, crawls);
        }

        /// <summary>
        /// Whatever a man who lies does with his hands, his head stays up where it is and his arms stay over the floor; he
        /// throws over his shoulder, hits ahead of him, has the kit on the floor before him, and the gun goes to his back along
        /// the floor. (The clips are a standing man's: they laid his face on the floor and a hand 20 to 48 cm into it.)
        /// </summary>
        [TestCaseSource(nameof(WhatHeDoesLying))]
        public void LyingHisHeadStaysUpAndHisArmsOverTheFloor(string change, string weapon, bool crawls)
        {
            m.SetLoadout(gun = weapon);
            Change c = Array.Find(LyingChanges, x => x.Name == change);
            stance = Stance.Prone;
            want = new Vector3(0f, 0f, crawls ? Crawl : 0f);
            Frames(1.0);
            c.Before?.Invoke(this);
            Frames(2.0);
            Transform head = m.Bone("head"), left = m.Bone("hand_l"), right = m.Bone("hand_r"), shoulder = m.Bone("upperarm_r"), chest = m.Bone("spine_03");
            Transform[] arms = Array.ConvertAll(Arms, m.Bone);
            float rest = head.position.y, most = 0f, low = 9f, lowGun = 9f, up = 0f, ahead = 0f;
            var was = new Vector3[4];
            for (int i = 0; i <= 96; i++)
            {
                if (i == 1)
                    c.Go(this);
                if (c.Then != null && i == 1 + (int)Math.Round(c.After / Dt))
                    c.Then(this);
                if (i > 0)
                    Frame();
                Vector3 at = parent.transform.position;
                for (int j = 0; j < arms.Length; j++)
                {
                    Vector3 p = arms[j].position - at;
                    low = Mathf.Min(low, p.y * 100f);
                    if (j >= was.Length)
                        continue;
                    if (i > 0)
                        most = Mathf.Max(most, Vector3.Distance(p, was[j]) * 100f);
                    was[j] = p;
                }
                if (m.Weapon != null)
                    lowGun = Mathf.Min(lowGun, LowestOfTheGun() * 100f);
                up = Mathf.Max(up, right.position.y - shoulder.position.y);
                ahead = Mathf.Max(ahead, Mathf.Max(right.position.z, left.position.z) - chest.position.z);
                Assert.That((head.position.y - rest) * 100f, Is.InRange(-6f, 8f), change + ": cm his head goes up, " + i + " pictures in");
            }
            string said = string.Format(CultureInfo.InvariantCulture, "the lowest of his arms {0:F1} cm over the floor, of the gun {2:F1}, {1:F1} cm in one picture at most", low, most, lowGun);
            Debug.Log("WolfArena test: LYING " + change + " (" + weapon + (crawls ? ", crawling): " : "): ") + said);
            Assert.That(low, Is.GreaterThan(1.5f), change + ": " + said);
            Assert.That(lowGun, Is.GreaterThan(-3f), change + ": " + said);
            Assert.That(most, Is.LessThan(c.Hand), change + ": " + said);
            if (change.StartsWith("a throw", StringComparison.Ordinal))
                Assert.That(up, Is.GreaterThan(0.2f), "over his shoulder");
            if (change == "a punch" || change == "the other fist")
                Assert.That(ahead, Is.GreaterThan(0.45f), "ahead of him");
            if (change == "a heal")
            {
                Assert.That(left.position.z - chest.position.z, Is.GreaterThan(0.2f), "before him");
                Assert.That(Vector3.Distance(right.position, left.position), Is.LessThan(0.32f), "both hands at the kit");
            }
        }

        // its butt, its magazine, its muzzle or its grip
        float LowestOfTheGun()
        {
            GunShape g = m.Shape;
            Transform w = m.Weapon;
            float y = Mathf.Min(w.position.y, w.TransformPoint(new Vector3(0f, g.BoreY, g.MuzzleZ)).y);
            y = Mathf.Min(y, w.TransformPoint(new Vector3(0f, g.MagY, g.MagZ)).y);
            y = Mathf.Min(y, w.TransformPoint(new Vector3(0f, g.ButtY - g.ButtHalf, -g.ButtBack)).y);
            return Mathf.Min(y, w.TransformPoint(new Vector3(0f, g.ButtY + g.ButtHalf, -g.ButtBack)).y) - parent.transform.position.y;
        }

        [Test]
        public void InAHealTheGunIsOnTheBackAndTheRightHandAtTheKit([Values("weapon_ar", "weapon_sniper", "weapon_groza")] string weapon)
        {
            m.SetLoadout(weapon);
            Frames(2.0);
            m.PlayHeal(true);
            Frames(0.6);
            for (int i = 0; i < 90; i++)
            {
                Frame();
                Vector3 back = m.Bone("spine_03").position;
                Assert.That(m.Weapon.position.z - back.z, Is.InRange(-0.30f, -0.08f), "behind the chest");
                Assert.That(Mathf.Abs(m.Weapon.position.x - back.x), Is.LessThan(0.2f));
                Assert.That(m.Weapon.TransformPoint(m.MuzzleLocal).y, Is.GreaterThan(back.y + 0.05f), "the muzzle up");
                Assert.That(m.KitShown, Is.True);
                Assert.That(Vector3.Distance(m.Bone("hand_r").position, m.Bone("hand_l").position), Is.LessThan(0.32f), "both hands at the kit");
            }
        }

        [Test]
        public void WhileHeThrowsTheLeftHandHoldsTheGunBeforeTheChest([Values("weapon_ar", "weapon_sniper", "weapon_pistol", "weapon_m1917")] string weapon)
        {
            m.SetLoadout(weapon);
            Frames(2.0);
            m.PlayThrow();
            Frames(0.2);
            for (int i = 0; i < 24; i++)
            {
                Frame();
                Assert.That(m.HoldErrorLeft, Is.LessThan(0.015f), "the left palm on it");
                Assert.That(m.Weapon.position.z - m.Bone("spine_03").position.z, Is.GreaterThan(0.05f), "before him");
                Assert.That(m.Weapon.position.y, Is.GreaterThan(m.Bone("pelvis").position.y - 0.05f), "not under his hips");
            }
        }

        [Test]
        public void AGunChangeGoesByTheBackAndTheHip()
        {
            m.SetLoadout("weapon_ar");
            Frames(2.0);
            m.PlaySwap("weapon_sidearm", 0.3f);
            bool back = false, hip = false;
            for (int i = 0; i < 30; i++)
            {
                Frame();
                Vector3 off = m.Weapon.position - m.Bone("spine_03").position;
                if (m.WeaponId == "weapon_ar")
                    back |= off.z < -0.08f;
                else
                    hip |= (m.Weapon.position - m.Bone("pelvis").position).x > 0.15f && Mathf.Abs(m.Weapon.position.y - m.Bone("pelvis").position.y) < 0.15f;
                Assert.That(m.HoldErrorRight, Is.LessThan(0.02f), "the firing hand on the one it has");
            }
            Assert.That(back, Is.True, "the rifle goes to the back");
            Assert.That(hip, Is.True, "the handgun comes from the hip");
            Assert.That(m.WeaponId, Is.EqualTo("weapon_sidearm"));
            Assert.That(m.HolsterShown, Is.True, "the round's gun is on the back");
            Frames(0.5);
            Vector3 rests = m.Holster.position - m.Bone("spine_03").position;
            Assert.That(rests.z, Is.InRange(-0.30f, -0.08f), "it lies on the back");
        }

        /// <summary>With the gun up at his shoulder (he walks in a crouch, he is in the air) a wall where he aims has it down, too.</summary>
        [Test]
        public void AGunHeldUpGoesDownBeforeAWall([Values("weapon_ar", "weapon_sniper", "weapon_pistol")] string weapon)
        {
            void Up(double seconds, Action each = null)
            {
                for (int i = (int)Math.Round(seconds / Dt); i > 0; i--)
                {
                    m.RaiseGun();
                    Frame();
                    each?.Invoke();
                }
            }
            m.SetLoadout(weapon);
            Up(1.5);
            Assert.That(m.Locomotion.GunRaised, Is.GreaterThan(0.95), "(it is up)");
            float face = parent.transform.position.z + 0.45f, free = 9f;
            Assert.That(m.Weapon.TransformPoint(m.MuzzleLocal).z, Is.GreaterThan(face), "(and reaches farther than the wall to come)");
            var wall = new GameObject("wall") { layer = Layers.World };
            try
            {
                wall.transform.position = new Vector3(parent.transform.position.x, 1f, face + 0.1f);
                wall.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, 0.2f);
                Physics.SyncTransforms();
                Up(0.5);
                Up(0.5, () => free = Mathf.Min(free, face - Mathf.Max(m.Weapon.TransformPoint(m.MuzzleLocal).z, m.Weapon.position.z)));
                Assert.That(m.Locomotion.GunRaised, Is.LessThan(0.01));
                Assert.That(free, Is.GreaterThan(0.01f), "m the gun is before the wall");
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Physics.SyncTransforms();
            }
            Up(0.4);
            Assert.That(m.Locomotion.GunRaised, Is.GreaterThan(0.95), "up again");
        }

        /// <summary>
        /// Close to a wall at his left, before him or at his right no gun is in it, and both hands stay on it. A shot has the gun up at
        /// his shoulder at once, and without the wall it is where it always was.
        /// </summary>
        [Test]
        public void CloseToAWallHisGunIsNotInIt([Values("weapon_ar", "weapon_kar98k", "weapon_sniper", "weapon_pistol")] string weapon,
            [Values(-90f, -40f, 0f, 60f)] float turned, [Values(Stance.Stand, Stance.Crouch)] Stance as_, [Values(0.38f, 0.6f)] float far)
        {
            stance = as_;
            m.SetLoadout(weapon);
            Frames(2.0);
            Assert.That(m.WallNear, Is.EqualTo(0f), "no wall");
            Vector3 to = Quaternion.Euler(0f, turned, 0f) * Vector3.forward, face = parent.transform.position + to * far;
            float before = Vector3.Dot(face - m.Weapon.TransformPoint(m.MuzzleLocal), to);
            var wall = new GameObject("wall") { layer = Layers.World };
            try
            {
                wall.transform.SetPositionAndRotation(face + to * 0.1f + Vector3.up, Quaternion.LookRotation(to));
                wall.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, 0.2f);
                Physics.SyncTransforms();
                Frames(1.2);
                float muzzle = 9f, grip = 9f, right = 0f, left = 0f;
                for (int i = 0; i < 40; i++)
                {
                    Frame();
                    muzzle = Mathf.Min(muzzle, Vector3.Dot(face - m.Weapon.TransformPoint(m.MuzzleLocal), to));
                    grip = Mathf.Min(grip, Vector3.Dot(face - m.Weapon.position, to));
                    right = Mathf.Max(right, m.HoldErrorRight);
                    left = Mathf.Max(left, m.HoldErrorLeft);
                }
                string said = string.Format(CultureInfo.InvariantCulture, "m before the wall: the muzzle {0:F3} (it was {1:F3}), the grip {2:F3}; the hands off it {3:F3} and {4:F3}",
                    muzzle, before, grip, right, left);
                Debug.Log("WolfArena test: WALL " + weapon + " " + turned.ToString(CultureInfo.InvariantCulture) + " " + as_ + " " + far.ToString(CultureInfo.InvariantCulture) + ": " + said);
                Assert.That(Mathf.Min(muzzle, grip), Is.GreaterThan(0.01f), said);
                if (before < 0f)
                    Assert.That(m.WallNear, Is.EqualTo(1f), "it stood in it");
                if (before > 0.06f)
                    Assert.That(m.WallNear, Is.EqualTo(0f), "a wall it does not reach changes nothing");
                Assert.That(right, Is.LessThan(0.02f), "the firing hand on it");
                Assert.That(left, Is.LessThan(0.05f), "the other one too");
                m.OnFire();
                Frames(0.2);
                Assert.That(m.Locomotion.GunRaised, Is.GreaterThan(0.95), "a shot has it up");
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Physics.SyncTransforms();
            }
            Frames(0.7);
            Assert.That(m.WallNear, Is.EqualTo(0f));
        }

        /// <summary>
        /// No holster holds a handgun at his hip: it is seen while his hand has it and never hangs there alone, on the way from another
        /// gun, from the fists or into a heal and out of it.
        /// </summary>
        [Test]
        public void AHandgunIsSeenOnlyWhileHisHandHasIt([Values("from the rifle", "from the fists", "a heal", "a heal's end")] string change,
            [Values(Stance.Stand, Stance.Crouch)] Stance as_)
        {
            stance = as_;
            m.SetLoadout(change == "from the rifle" ? "weapon_ar" : "weapon_pistol");
            if (change == "from the fists")
                m.PlaySwap("", 0.2f);
            if (change == "a heal's end")
                m.PlayHeal(true);
            Frames(2.0);
            if (change.StartsWith("from", StringComparison.Ordinal))
                m.PlaySwap("weapon_pistol", 0.3f);
            else
                m.PlayHeal(change == "a heal");
            int seen = 0;
            float most = 0f;
            for (int i = 0; i < 60; i++)
            {
                Frame();
                if (m.WeaponId != "weapon_pistol" || !m.WeaponShown)
                    continue;
                Assert.That(m.Weapon.gameObject.activeSelf, Is.True);
                seen++;
                most = Mathf.Max(most, Vector3.Distance(m.Bone("hand_r").position, m.Weapon.position));
            }
            Assert.That(most, Is.LessThan(0.24f), "m from his wrist to its grip, whenever it is seen");
            Assert.That(seen, Is.GreaterThan(change == "a heal" ? 3 : 25), "pictures of the sixty it is seen in");
            Assert.That(m.WeaponShown, Is.EqualTo(change != "a heal"), "at the end");
        }

        /// <summary>He gives way to the shot that hits him: from before him, from behind, from a side; nobody seen: to his front.</summary>
        [TestCase(0f, 12f, 0f, -1f)]
        [TestCase(0f, -12f, 0f, 1f)]
        [TestCase(12f, 0f, -1f, 0f)]
        [TestCase(-9f, 9f, 0.7071f, -0.7071f)]
        [TestCase(0f, 0f, 0f, -1f)]
        public void AHitTurnsHimAwayFromTheShot(float fromRight, float fromAhead, float right, float ahead)
        {
            m.SetLoadout("weapon_ar");
            Frames(2.0);
            Vector3 still = m.Bone("spine_03").position - m.Bone("pelvis").position;
            Quaternion chest = m.Bone("spine_03").rotation;
            var other = new GameObject("Shooter");
            CharacterModel shooter = Body(other);
            try
            {
                if (fromRight != 0f || fromAhead != 0f)
                {
                    other.transform.position = new Vector3(fromRight, 0f, fromAhead);
                    shooter.SetAim(0f, -other.transform.position.normalized);
                    shooter.OnFire();
                }
                m.PlayHit();
                float most = 0f;
                Vector3 way = Vector3.zero;
                for (int i = 0; i < 20; i++)
                {
                    Frame();
                    Vector3 trunk = m.Bone("spine_03").position - m.Bone("pelvis").position;
                    float deg = Quaternion.Angle(chest, m.Bone("spine_03").rotation);
                    if (deg > most)
                    {
                        most = deg;
                        way = trunk - still;
                    }
                    Assert.That(m.HoldErrorLeft, Is.LessThan(0.015f), "both hands on the gun");
                    Assert.That(m.HoldErrorRight, Is.LessThan(0.015f));
                }
                Assert.That(most, Is.InRange(5f, 9f), "degrees his chest gives");
                way.y = 0f;
                Assert.That(Vector3.Dot(way.normalized, new Vector3(right, 0f, ahead)), Is.GreaterThan(0.9f), "away from the shot");
            }
            finally
            {
                shooter.ReleaseGraph();
                Object.DestroyImmediate(other);
            }
        }
    }
}
