// Chars lane, tests only: character_model.gd's update_locomotion and its helpers (CharacterLocomotion) driving the
// tree as the fighter's physics tick drives them: idle and run blends, the gun low and up and the fists, the crouch backwards,
// the landing, the fall off an edge, the stand-up from prone, the lean, the sprint, the kick.
using System;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class CharacterLocomotionTests
    {
        const double Dt = 1.0 / 60.0;
        const double Eps = 1e-3;

        sealed class Rig
        {
            public readonly CharacterLocomotion M = new CharacterLocomotion();
            public double Now = 100.0;
            public double Yaw;
            public double TurnRate;

            public Rig(bool weapon)
            {
                M.WeaponId = weapon ? "weapon_ar" : "";
                M.Setup(Now);
            }

            public T Tree => M.Tree;

            /// `seconds` of physics ticks, each followed by one frame of the tree (as the scene runs them).
            public void Tick(float vx, float vy, Stance stance, bool floor, double seconds)
            {
                int n = (int)Math.Round(seconds / Dt);
                for (int i = 0; i < n; i++)
                {
                    M.UpdateLocomotion(new GVec2(vx, vy), stance, floor, Dt, Now, Yaw);
                    M.Tree.Process(Dt);
                    Now += Dt;
                    Yaw += TurnRate * Dt;
                }
            }
        }

        /// (not the Godot game's carry in one hand at the thigh: Tools/ported_from/body.txt)
        [Test]
        public void StandingWithAGunItComesDownAcrossTheChestInBothHandsAfterTheFirstHalfSecond()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, true, 0.4);
            Assert.That(r.M.GunUp(r.Now), Is.True);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0));
            Assert.That(r.Tree.ClipWeight(T.Idle), Is.EqualTo(1f));
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            Assert.That(r.M.GunUp(r.Now), Is.False);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0), "low");
            Assert.That(r.M.Carry, Is.EqualTo(1.0));
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0), "both hands on it");
            Assert.That(r.Tree.IdleCarry, Is.EqualTo(0.0), "he stands on both feet, one knee soft: never the relaxed clip");
            Assert.That(r.Tree.ClipWeight(T.Idle), Is.EqualTo(1f));
            Assert.That(r.Tree.LayerWeight(T.LayerCarry), Is.EqualTo(1f), "the hands closed round a gun, whatever the legs do");
        }

        /// The first bullet leaves 0.13 s after the finger: the gun is at the shoulder before it, and stays READY_HOLD s.
        [Test]
        public void AShotBringsTheGunToTheShoulderWithinATenthOfASecond()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, true, 2.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0));
            r.M.RaiseGun(r.Now);
            double last = 0.0;
            for (int i = 0; i < 6; i++)
            {
                r.Tick(0f, 0f, Stance.Stand, true, Dt);
                Assert.That(r.M.GunRaised - last, Is.InRange(0.05, 0.26), "up in every picture, in none more than a quarter of the way");
                last = r.M.GunRaised;
            }
            Assert.That(last, Is.EqualTo(1.0), "at the shoulder after 0.1 s");
            Assert.That(r.M.ArmsUp(), Is.True);
            // (it was up for 1.35 s and half a second more on its way down: he stood stiff after every burst)
            Assert.That(CharacterGait.READY_HOLD, Is.InRange(0.2, 0.45));
            r.Tick(0f, 0f, Stance.Stand, true, 0.2 - 0.1);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "still up 0.2 s after the shot");
            // down softly: it starts slowly, no picture takes more than a fifth of the way, low within a quarter of a second
            double most = 0.0, first = -1.0;
            last = 1.0;
            for (int i = 0; i < 40; i++)
            {
                r.Tick(0f, 0f, Stance.Stand, true, Dt);
                double step = last - r.M.GunRaised;
                last = r.M.GunRaised;
                most = Math.Max(most, step);
                if (first < 0.0 && step > 0.0)
                    first = step;
            }
            Assert.That(most, Is.LessThan(0.2));
            Assert.That(first, Is.LessThan(0.11));
            Assert.That(last, Is.EqualTo(0.0), "low");
        }

        /// A slow gun (0.4 to 0.9 s from one shot to the next) stays at the shoulder between the shots of a row.
        [Test]
        public void BetweenTheShotsOfARowTheGunStaysUp([Values(0.1, 0.4, 0.8)] double gap)
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, true, 2.0);
            r.M.OnFire(r.Now);
            r.Tick(0f, 0f, Stance.Stand, true, gap);
            for (int shot = 0; shot < 3; shot++)
            {
                r.M.OnFire(r.Now);
                r.Tick(0f, 0f, Stance.Stand, true, 0.1);
                for (double t = 0.1; t < gap; t += Dt)
                {
                    r.Tick(0f, 0f, Stance.Stand, true, Dt);
                    Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "up between two shots " + gap + " s apart");
                }
            }
            r.Tick(0f, 0f, Stance.Stand, true, Math.Max(gap * 0.25, 0.25) + 0.3);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02), "low soon after the last one");
            r.Tick(0f, 0f, Stance.Stand, true, 3.0);
            r.M.OnFire(r.Now);
            r.Tick(0f, 0f, Stance.Stand, true, 0.6);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02), "a shot for itself: no row");
        }

        /// A gun that shoots slowly stays up until its next shot could leave it, and while its bolt is worked.
        [TestCase("weapon_ar", 0.25)]
        [TestCase("weapon_smg", 0.25)]
        [TestCase("weapon_lever", 0.35)]
        [TestCase("weapon_sg", 0.42)]
        [TestCase("weapon_sks", 0.46)]
        [TestCase("weapon_pistol", 0.55)]
        [TestCase("weapon_kar98k", GunLoading.CYCLE + 0.1)]
        [TestCase("weapon_sniper", GunLoading.CYCLE + 0.1)]
        public void AfterOneShotASlowGunStaysUpForTheNextAndForItsBolt(string gun, double up)
        {
            var r = new Rig(true);
            r.M.Equip(gun);
            r.Tick(0f, 0f, Stance.Stand, true, 2.0);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02), "low");
            r.M.OnFire(r.Now);
            r.Tick(0f, 0f, Stance.Stand, true, 0.12);
            for (double t = 0.12; t < up - 0.5 * Dt; t += Dt)
            {
                Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "up " + t + " s after it");
                r.Tick(0f, 0f, Stance.Stand, true, Dt);
            }
            r.Tick(0f, 0f, Stance.Stand, true, 0.55);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02), "and low soon after that");
        }

        /// He runs off after a shot: the gun is still up for the next shot of a burst, then it goes low as the sprint's own legs
        /// come (the chest turns so far in a sprint that the left hand does not reach a gun at the shoulder).
        [Test]
        public void ASprintTakesTheGunDownWithIt()
        {
            var r = new Rig(true);
            r.Tick(0f, 4.6f, Stance.Stand, true, 2.0);
            for (int burst = 0; burst < 3; burst++)
            {
                r.M.RaiseGun(r.Now);
                r.M.Sprint = false;                         // (FIRE stops the sprint, it comes back after the shot)
                r.Tick(0f, 4.6f, Stance.Stand, true, 0.13);
                Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "at the shoulder when the bullet leaves");
                r.M.OnFire(r.Now);
                r.M.Sprint = true;
                r.Tick(0f, 5.5f, Stance.Stand, true, 0.18);
                Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "still up for the next shot");
            }
            for (int i = 0; i < 60; i++)
            {
                double was = r.M.GunRaised;
                r.Tick(0f, 5.5f, Stance.Stand, true, Dt);
                Assert.That(was - r.M.GunRaised, Is.InRange(0.0, 0.2), "down softly");
                Assert.That(r.M.SprintAmount, Is.LessThan(1.25 - r.M.GunRaised), "the sprint's legs as the gun goes down");
                if (i == 30)
                    Assert.That(r.M.GunRaised, Is.LessThan(0.03), "low half a second after it began");
            }
            Assert.That(r.M.SprintAmount, Is.EqualTo(1.0));
            // back to a run, long before READY_HOLD is over: it stays low
            r.M.Sprint = false;
            for (int i = 0; i < 60; i++)
            {
                r.Tick(0f, 4.6f, Stance.Stand, true, Dt);
                Assert.That(r.M.GunRaised, Is.LessThan(0.03), "it does not come up again by itself");
            }
        }

        [Test]
        public void LyingAndGettingUpTheGunStaysUpAndCrouchedStillOrFallingItIsLow()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Crouch, true, 2.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0), "crouched");
            r.Tick(0f, 3f, Stance.Stand, false, 0.5);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0), "off an edge");
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0));
            r.Tick(0f, 0f, Stance.Prone, true, 1.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "lying");
        }

        /// On his way down to the floor the gun is low and his left hand goes to the floor before him; lying, both are up again.
        [Test]
        public void LyingDownHisLeftHandGoesToTheFloorAndTheGunIsLow()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, true, 2.0);
            for (double t = Dt; t < 0.6 * 0.4 - Dt; t += Dt)
            {
                r.Tick(0f, 0f, Stance.Prone, true, Dt);
                Assert.That(r.M.GunRaised, Is.LessThan(0.02), "low " + t + " s down");
            }
            r.Tick(0f, 0f, Stance.Prone, true, 0.05);
            Assert.That(r.M.HandDown, Is.EqualTo(1.0), "at the floor before he lies");
            r.Tick(0f, 0f, Stance.Prone, true, 0.4 - 0.6 * 0.4 - 0.05 + 3.0 * Dt);
            Assert.That(r.M.ProneAmount, Is.EqualTo(1.0), "he lies after 0.4 s");
            r.Tick(0f, 0f, Stance.Prone, true, 0.12);
            Assert.That(r.M.HandDown, Is.EqualTo(0.0), "back at the gun");
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "which is up");
        }

        /// A shot on his way down or up has the gun up in a tenth of a second and his left hand back at it.
        [Test]
        public void AShotOnTheWayDownHasBothHandsAtTheGun([Values(0.1, 0.2, 0.3)] double after, [Values(false, true)] bool up)
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, up ? Stance.Prone : Stance.Stand, true, 2.0);
            r.Tick(0f, 0f, up ? Stance.Stand : Stance.Prone, true, after);
            r.M.OnFire(r.Now);
            r.Tick(0f, 0f, up ? Stance.Stand : Stance.Prone, true, 0.12);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0));
            r.Tick(0f, 0f, up ? Stance.Stand : Stance.Prone, true, 0.05);
            Assert.That(r.M.HandDown, Is.EqualTo(0.0), "within 0.17 s");
        }

        /// A crouch, down and up: a seventh of a second (the rules have him low at once).
        [Test]
        public void HeIsDownInACrouchAndUpAgainInASeventhOfASecond()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            r.Tick(0f, 0f, Stance.Crouch, true, 0.1);
            Assert.That(r.M.CrouchAmount, Is.InRange(0.6, 0.85), "not in a picture");
            r.Tick(0f, 0f, Stance.Crouch, true, 0.05);
            Assert.That(r.M.CrouchAmount, Is.EqualTo(1.0));
            r.Tick(0f, 0f, Stance.Stand, true, 0.15);
            Assert.That(r.M.CrouchAmount, Is.EqualTo(0.0));
        }

        /// He sneaks with the gun at the shoulder, as long as he moves.
        [Test]
        public void WalkingInACrouchTheGunIsAtTheShoulder()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Crouch, true, 2.0);
            r.Tick(0f, 1.6f, Stance.Crouch, true, 0.32);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "up as he sets off");
            for (int i = 0; i < 120; i++)
            {
                r.Tick(0f, 1.6f, Stance.Crouch, true, Dt);
                Assert.That(r.M.GunRaised, Is.EqualTo(1.0));
            }
            r.Tick(0f, 0f, Stance.Crouch, true, 0.7);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02), "he stops: low again");
        }

        /// A jump takes the gun to the shoulder until he is down again.
        [Test]
        public void InAJumpTheGunIsAtTheShoulder()
        {
            var r = new Rig(true);
            r.Tick(0f, 4f, Stance.Stand, true, 2.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0));
            r.M.OnJump();
            r.Tick(0f, 4f, Stance.Stand, false, 0.27);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "within a quarter of a second, not in a picture");
            r.Tick(0f, 4f, Stance.Stand, false, 0.41);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "to the floor");
            r.Tick(0f, 4f, Stance.Stand, true, 0.14);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "while his knees give");
            r.Tick(0f, 4f, Stance.Stand, true, 0.26);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02), "low as he runs on");
        }

        [Test]
        public void WithNoGunTheFistsComeOutAndSwingWhenMoving()
        {
            var r = new Rig(false);
            r.Tick(0f, 0f, Stance.Stand, true, 0.5);
            Assert.That(r.Tree.FistsBlend, Is.EqualTo(1.0));
            Assert.That(r.Tree.FistsMove, Is.EqualTo(0.0));
            Assert.That(r.M.Carry, Is.EqualTo(0.0));
            Assert.That(r.Tree.LayerWeight(T.LayerFists), Is.EqualTo(1f));
            Assert.That(r.Tree.ClipWeight(T.FistsRest), Is.EqualTo(1f));
            r.Tick(0f, 3f, Stance.Stand, true, 1.0);
            Assert.That(r.Tree.FistsMove, Is.EqualTo(1.0));
            Assert.That(r.Tree.ClipWeight(T.FistsA) + r.Tree.ClipWeight(T.FistsB), Is.EqualTo(1f).Within(Eps));
            // prone, the arms crawl: no fists
            r.Tick(0f, 0f, Stance.Prone, true, 1.0);
            Assert.That(r.Tree.FistsBlend, Is.EqualTo(0.0));
        }

        [Test]
        public void AFullRunBlendsToTheRunAtTheRunsPace()
        {
            var r = new Rig(false);
            r.Tick(0f, (float)FighterMotion.RUN_SPEED, Stance.Stand, true, 1.0);
            Assert.That(r.M.Speed, Is.EqualTo(4.05).Within(Eps));
            Assert.That(r.Tree.LocoPosition.y, Is.EqualTo(1f).Within(Eps));
            Assert.That(r.Tree.LocoScale, Is.EqualTo(0.81).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.RunFwd), Is.EqualTo(1f).Within(Eps));
            // backwards and sideways
            r.Tick(0f, -4.6f, Stance.Stand, true, 1.0);
            Assert.That(r.Tree.ClipWeight(T.RunBack), Is.EqualTo(1f).Within(Eps));
            // (the Godot game ran to the side on the side's clip alone, hips to the front; now the hips turn toward the run)
            r.Tick(-4.6f, 0f, Stance.Stand, true, 2.0);
            Assert.That(r.Tree.ClipWeight(T.RunLeft) + r.Tree.ClipWeight(T.RunFwd), Is.EqualTo(1f).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.RunFwd), Is.InRange(0.35f, 0.75f));
            Assert.That(r.Tree.LocoPosition.Length(), Is.EqualTo(1f).Within(Eps), "all of the run");
        }

        [Test]
        public void AWalkIsHalfIdleHalfRun()
        {
            var r = new Rig(false);
            r.Tick(0f, 1.215f, Stance.Stand, true, 1.5);
            Assert.That(r.Tree.LocoPosition.y, Is.EqualTo(0.5f).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.Idle), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.RunFwd), Is.EqualTo(0.5f).Within(Eps));
            // (the run at the full-weight speed's pace: 2.43 / 5)
            Assert.That(r.Tree.LocoScale, Is.EqualTo(0.486).Within(Eps));
        }

        [Test]
        public void BackingUpCrouchedPlaysTheCrouchCycleBackwards()
        {
            var r = new Rig(true);
            r.Tick(0f, -1.6f, Stance.Crouch, true, 1.0);
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(1.0));
            Assert.That(r.Tree.CrouchScale, Is.EqualTo(-1.6).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.CrouchMove), Is.EqualTo(1f).Within(Eps));
            double before = r.Tree.ClipTime(T.CrouchMove);
            r.Tick(0f, -1.6f, Stance.Crouch, true, 0.1);
            double back = GMath.Fposmod(before - 0.1 * 1.6, 1.0);
            Assert.That(r.Tree.ClipTime(T.CrouchMove), Is.EqualTo(back).Within(Eps));
        }

        [Test]
        public void ALandingAtARunDipsTheKnees()
        {
            var r = new Rig(true);
            r.Tick(0f, 3f, Stance.Stand, true, 1.0);
            r.Tick(0f, 3f, Stance.Stand, false, 0.5);
            r.Tick(0f, 3f, Stance.Stand, true, Dt);
            // the dip: 0.27 of a crouch x 0.5 s of the 0.7 s in the air, quick down, slower up
            double most = 0.27 * 0.5 / 0.7, dip = most * Math.Sin(Math.PI * Math.Pow(Dt / 0.15, 0.75));
            Assert.That(r.M.LandDip(), Is.EqualTo(dip).Within(1e-4));
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(r.M.LandDip()).Within(1e-9));
            double deepest = 0.0;
            for (int i = 2; i <= 9; i++)
            {
                r.Tick(0f, 3f, Stance.Stand, true, Dt);
                deepest = Math.Max(deepest, r.Tree.CrouchBlend);
            }
            Assert.That(deepest, Is.EqualTo(most).Within(2e-3), "at once");
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.0).Within(Eps), "over after 0.15 s");
            Assert.That(r.Tree.ShotActive(T.ShotJumpLand), Is.False);
        }

        [Test]
        public void ALandingStandingStillDipsThemDeeperAndPlaysNoClip()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, false, 0.72);
            double deepest = 0.0;
            for (int i = 1; i <= 15; i++)
            {
                r.Tick(0f, 0f, Stance.Stand, true, Dt);
                deepest = Math.Max(deepest, r.Tree.CrouchBlend);
                Assert.That(r.Tree.ShotActive(T.ShotJumpLand), Is.False, "he does not stand rooted for a clip");
            }
            Assert.That(deepest, Is.EqualTo(0.35).Within(5e-3), "a third of the way down to a crouch");
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.0).Within(Eps), "over after a quarter of a second");
            // a short hop (under LAND_MIN_AIR) lands as it is
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            r.Tick(0f, 0f, Stance.Stand, false, 0.2);
            r.Tick(0f, 0f, Stance.Stand, true, Dt);
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.0));
        }

        [Test]
        public void WalkingOffAnEdgeStartsTheJumpAtItsFall()
        {
            var r = new Rig(true);
            r.Tick(0f, 2f, Stance.Stand, true, 0.5);
            r.Tick(0f, 2f, Stance.Stand, false, Dt);
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.EqualTo(CharacterGait.JUMP_FALL).Within(1e-9));
            Assert.That(r.Tree.AirBlend, Is.EqualTo(0.1).Within(1e-9));
        }

        [Test]
        public void AJumpStartsTheJumpAtItsTakeOff()
        {
            var r = new Rig(true);
            r.Tick(0f, 2f, Stance.Stand, true, 0.5);
            double hips = r.M.Weight.Rise;
            r.M.OnJump();
            r.Tick(0f, 2f, Stance.Stand, false, Dt);
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.EqualTo(0.0));
            Assert.That(r.Tree.AirBlend, Is.EqualTo(CharacterWeight.TAKE_OFF + 0.1).Within(1e-9));
            // (the knees give at once and the legs come up sooner than in the clip; its fall comes when it always did)
            Assert.That(r.M.Weight.Rise, Is.LessThan(hips - 0.05));
            for (int i = 0; i < 12; i++)
                r.Tick(0f, 2f, Stance.Stand, false, Dt);
            Assert.That(r.Tree.AirBlend, Is.EqualTo(1.0));
            Assert.That(r.Tree.ClipWeight(T.JumpAir), Is.EqualTo(1f));
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.EqualTo(CharacterWeight.DRAWN_UP).Within(0.03), "drawn up after 0.2 s");
            Assert.That(r.M.Weight.Rise, Is.GreaterThan(hips - 0.02));
            for (int i = 0; i < 21; i++)
                r.Tick(0f, 2f, Stance.Stand, false, Dt);
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.EqualTo(CharacterGait.JUMP_FALL).Within(0.03), "and coming down after 0.55 s");
        }

        [Test]
        public void GettingUpFromProneSlowlyPlaysProneUp()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Prone, true, 1.0);
            Assert.That(r.Tree.ProneBlend, Is.EqualTo(1.0));
            Assert.That(r.Tree.ClipWeight(T.ProneIdle), Is.EqualTo(1f).Within(Eps));
            r.Tick(0f, 0f, Stance.Stand, true, Dt);
            Assert.That(r.Tree.ShotActive(T.ShotProneUp), Is.True);
            Assert.That(r.M.StandingUp(r.Now), Is.True);
            // his gun goes low and his left hand pushes him up from the floor; standing, it is back at the gun
            r.Tick(0f, 0f, Stance.Stand, true, 0.2);
            Assert.That(r.M.GunRaised, Is.LessThan(0.02));
            Assert.That(r.M.HandDown, Is.EqualTo(1.0));
            r.Tick(0f, 0f, Stance.Stand, true, 0.3);
            Assert.That(r.M.HandDown, Is.EqualTo(0.0));
            Assert.That(r.M.StandingUp(r.Now), Is.False);
            // moving off at a walk fades it out early
            r.Tick(0f, 0f, Stance.Prone, true, 1.0);
            r.Tick(0f, 0f, Stance.Stand, true, Dt);
            Assert.That(r.M.StandingUp(r.Now), Is.True);
            r.Tick(0f, 2f, Stance.Stand, true, 0.3);
            Assert.That(r.M.StandingUp(r.Now), Is.False);
            r.Tick(0f, 2f, Stance.Stand, true, 0.3);
            Assert.That(r.Tree.ShotActive(T.ShotProneUp), Is.False);
        }

        /// (the Godot game rolled the whole model by 0.12 rad at most, about its feet, for the turn alone: the head went to
        /// the side; CharacterWeight tilts him about his middle, CharacterWeightTests has the rest)
        [Test]
        public void HeLeansIntoTurnsAtARun()
        {
            var r = new Rig(false) { TurnRate = 1.0 };
            r.Tick(0f, 4.6f, Stance.Stand, true, 3.0);
            double left = r.M.Weight.TiltRight;
            Assert.That(left, Is.InRange(-0.06, -0.03), "turning left (yaw up) at 1 rad/s at a full run (rad)");
            r.TurnRate = -10.0;
            r.Tick(0f, 4.6f, Stance.Stand, true, 2.0);
            Assert.That(r.M.Weight.TiltRight, Is.InRange(0.08, CharacterWeight.PUSH_MAX + 1e-3), "to the right, at the most");
            r.TurnRate = 1.0;
            r.Tick(0f, 0f, Stance.Stand, true, 3.0);
            Assert.That(r.M.Weight.TiltRight, Is.EqualTo(0.0).Within(Eps));
            Assert.That(r.M.Weight.TiltForward, Is.EqualTo(0.0).Within(Eps));
        }

        [Test]
        public void ToTheSideTheHipsTurnAndTheRunsCycleGoesOnInThem()
        {
            var r = new Rig(true);
            r.Tick(4.6f, 0f, Stance.Stand, true, 1.5);
            Assert.That(r.M.Weight.HipsYaw, Is.EqualTo(CharacterWeight.HIPS_LOW).Within(Eps));
            Assert.That(r.Tree.LocoPosition.y, Is.GreaterThan(0.7f), "ahead in his hips");
            Assert.That(r.Tree.LocoPosition.x, Is.InRange(0.3f, 0.7f));
            Assert.That(r.M.AimKick, Is.EqualTo(0.0), "nothing of it bends the aim");
            r.Tick(-3f, -3f, Stance.Stand, true, 1.5);
            Assert.That(r.M.Weight.Backward, Is.True);
            Assert.That(r.Tree.LocoPosition.y, Is.LessThan(-0.85f), "back and to the left: straight back in his hips");
            Assert.That(r.Tree.LocoPosition.x, Is.EqualTo(0f).Within(0.02f));
        }

        /// However long he stood, a run begins with the same step: the right foot, the one behind, pushes him off, and the left one
        /// lands first. A sprint goes on with the run's step, and the run after it with the sprint's.
        [Test]
        public void ARunBeginsWithTheSameStepAndASprintGoesOnWithIt()
        {
            double At(Rig r, int clip) => r.Tree.ClipTime(clip) / r.Tree.ClipLength(clip);
            double Apart(Rig r) => Math.Abs(GMath.Fposmod(At(r, T.Sprint) - At(r, T.RunFwd) + 0.5, 1.0) - 0.5);
            double first = -1.0;
            for (int stood = 0; stood < 6; stood++)
            {
                var r = new Rig(true);
                r.Tick(0f, 0f, Stance.Stand, true, 2.0 + stood * 0.11);
                r.Tick(0f, 2f, Stance.Stand, true, Dt);
                double begins = At(r, T.RunFwd);
                if (stood == 0)
                    first = begins;
                Assert.That(begins, Is.EqualTo(first).Within(1e-9), "after a stand of " + (2.0 + stood * 0.11) + " s");
                Assert.That(begins, Is.InRange(CharacterGait.STEP_OFF, CharacterGait.STEP_OFF + 0.05));
                Assert.That(r.Tree.ClipWeight(T.RunFwd), Is.LessThan(0.2f), "nothing of his legs jumps");
                r.Tick(0f, 4f, Stance.Stand, true, 0.3 + stood * 0.07);
                double before = At(r, T.RunFwd);
                r.Tick(0f, 4f, Stance.Stand, true, Dt);
                Assert.That(GMath.Fposmod(At(r, T.RunFwd) - before, 1.0), Is.InRange(0.0, 0.05), "and it goes on from there");
                r.M.Sprint = true;
                for (int i = 0; i < 12; i++)
                {
                    r.Tick(0f, 5.65f, Stance.Stand, true, Dt);
                    Assert.That(Apart(r), Is.LessThan(0.05), "of a cycle apart, into the sprint, picture " + i);
                }
                Assert.That(r.Tree.ClipWeight(T.Sprint), Is.EqualTo(1f));
                r.Tick(0f, 5.65f, Stance.Stand, true, 1.0 + stood * 0.05);
                r.M.Sprint = false;
                for (int i = 0; i < 14; i++)
                {
                    r.Tick(0f, 4.05f, Stance.Stand, true, Dt);
                    Assert.That(Apart(r), Is.LessThan(0.06), "and out of it, picture " + i);
                }
            }
        }

        [Test]
        public void ASprintBlendsToTheSprintCycleAndBendsTheChest()
        {
            var r = new Rig(true);
            r.M.Sprint = true;
            r.Tick(0f, 5.5f, Stance.Stand, true, 1.0);
            Assert.That(r.M.SprintAmount, Is.EqualTo(1.0));
            Assert.That(r.Tree.SprintBlend, Is.EqualTo(1.0));
            Assert.That(r.Tree.SprintScale, Is.EqualTo(1.0).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.Sprint), Is.EqualTo(1f));
            Assert.That(r.Tree.CarryBlend, Is.EqualTo(1.0), "the sprint's legs under arms that hold a gun");
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0));
            r.Tick(0f, 5.5f, Stance.Stand, true, 1.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0));
            Assert.That(r.M.Weight.LeanForward, Is.EqualTo(CharacterWeight.SPRINT_LEAN).Within(Eps), "from the hips up");
            Assert.That(r.M.AimKick, Is.EqualTo(0.0), "not by the aim's bend of the chest");
            // crouched: no sprint
            r.Tick(0f, 1.6f, Stance.Crouch, true, 1.0);
            Assert.That(r.Tree.SprintBlend, Is.EqualTo(0.0));
        }

        [Test]
        public void AShotKicksAndTheKickEasesBack()
        {
            var r = new Rig(true);
            r.M.OnFire(r.Now);
            Assert.That(r.M.Kick, Is.EqualTo(0.035).Within(1e-12));
            r.M.OnFire(r.Now);
            r.M.OnFire(r.Now);
            Assert.That(r.M.Kick, Is.EqualTo(0.09).Within(1e-12));
            r.Tick(0f, 0f, Stance.Stand, true, 0.1);
            Assert.That(r.M.Kick, Is.EqualTo(0.09 - 0.06).Within(1e-9));
            Assert.That(r.M.GunUp(r.Now), Is.True);
        }

        [Test]
        public void ADeadModelLeavesItsTreeAlone()
        {
            var r = new Rig(false);
            r.Tick(0f, 4.6f, Stance.Stand, true, 1.0);
            r.M.Die();
            Assert.That(r.M.Dead, Is.True);
            GVec2 loco = r.Tree.LocoPosition;
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            Assert.That(r.Tree.LocoPosition, Is.EqualTo(loco));
            r.M.Revive(r.Now);
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            Assert.That(r.Tree.LocoPosition.y, Is.EqualTo(0f).Within(Eps));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void TheLocomotionAllocatesNothingPerTick()
        {
            var r = new Rig(true) { TurnRate = 0.5 };
            Allocations.AssertNone("CharacterLocomotion.UpdateLocomotion", () =>
            {
                r.Tick(0f, 4.6f, Stance.Stand, true, 0.5);
                r.Tick(1f, 0f, Stance.Stand, false, 0.5);
                r.Tick(0f, 0f, Stance.Stand, true, 0.5);
                r.Tick(0f, -1f, Stance.Crouch, true, 0.5);
                r.Tick(0f, 0.2f, Stance.Prone, true, 0.5);
            });
        }
    }
}
