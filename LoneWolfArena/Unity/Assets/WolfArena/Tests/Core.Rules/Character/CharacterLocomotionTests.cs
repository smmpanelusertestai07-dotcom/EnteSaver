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
            Assert.That(CharacterGait.READY_HOLD, Is.InRange(1.2, 1.5));
            r.Tick(0f, 0f, Stance.Stand, true, 1.2 - 0.1);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "still up 1.2 s after the shot");
            // down softly: it starts slowly, no picture takes more than an eighth of the way, low within half a second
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
            Assert.That(most, Is.LessThan(0.125));
            Assert.That(first, Is.LessThan(0.03));
            Assert.That(last, Is.LessThan(0.02), "all but the last of the way, softly");
            r.Tick(0f, 0f, Stance.Stand, true, 0.3);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0), "low");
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
                Assert.That(was - r.M.GunRaised, Is.InRange(0.0, 0.125), "down softly");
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
        public void LyingAndGettingUpTheGunStaysUpAndCrouchedOrInTheAirItIsLow()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Crouch, true, 2.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0), "crouched");
            r.Tick(0f, 3f, Stance.Stand, false, 0.5);
            Assert.That(r.M.GunRaised, Is.EqualTo(0.0), "in the air");
            Assert.That(r.M.HoldWeight, Is.EqualTo(1.0));
            r.Tick(0f, 0f, Stance.Prone, true, 1.0);
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0), "lying");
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
            double most = 0.27 * 0.5 / 0.7, dip = most * Math.Sin(Math.PI * Math.Pow(Dt / 0.25, 0.75));
            Assert.That(r.M.LandDip(), Is.EqualTo(dip).Within(1e-4));
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(r.M.LandDip()).Within(1e-9));
            double deepest = 0.0;
            for (int i = 2; i <= 9; i++)
            {
                r.Tick(0f, 3f, Stance.Stand, true, Dt);
                deepest = Math.Max(deepest, r.Tree.CrouchBlend);
            }
            Assert.That(deepest, Is.EqualTo(most).Within(1e-3), "within 0.15 s");
            r.Tick(0f, 3f, Stance.Stand, true, 0.1 + Eps);
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.0).Within(Eps), "over after a quarter of a second");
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
            Assert.That(deepest, Is.EqualTo(0.5).Within(5e-3), "half the way down to a crouch");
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
            // the gun stays at the shoulder while getting up
            Assert.That(r.M.GunRaised, Is.EqualTo(1.0));
            // moving off at a walk fades it out early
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
