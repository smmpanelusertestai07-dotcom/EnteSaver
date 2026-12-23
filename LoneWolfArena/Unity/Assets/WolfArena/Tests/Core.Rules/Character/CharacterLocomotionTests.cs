// Chars lane, tests only: character_model.gd's update_locomotion and its helpers (CharacterLocomotion) driving the
// tree as the fighter's physics tick drives them: idle and run blends, the carry and the fists, the crouch backwards,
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

        [Test]
        public void StandingWithAGunTheArmsGoDownToTheCarryAfterTheFirstHalfSecond()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, true, 0.4);
            Assert.That(r.M.GunUp(r.Now), Is.True);
            Assert.That(r.M.Carry, Is.EqualTo(0.0));
            Assert.That(r.Tree.ClipWeight(T.Idle), Is.EqualTo(1f));
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            Assert.That(r.M.GunUp(r.Now), Is.False);
            Assert.That(r.M.Carry, Is.EqualTo(1.0));
            Assert.That(r.Tree.IdleCarry, Is.EqualTo(1.0));
            Assert.That(r.Tree.ClipWeight(T.CarryIdle), Is.EqualTo(1f));
            // a shot: up at once (0.1 s), for READY_HOLD
            r.M.RaiseGun(r.Now);
            r.Tick(0f, 0f, Stance.Stand, true, 0.1);
            Assert.That(r.M.Carry, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(r.M.GunUp(r.Now + 1.8), Is.True);
            Assert.That(r.M.GunUp(r.Now + 2.0), Is.False);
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
            Assert.That(r.M.Speed, Is.EqualTo(4.6).Within(Eps));
            Assert.That(r.Tree.LocoPosition.y, Is.EqualTo(1f).Within(Eps));
            Assert.That(r.Tree.LocoScale, Is.EqualTo(0.92).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.RunFwd), Is.EqualTo(1f).Within(Eps));
            // backwards and sideways
            r.Tick(0f, -4.6f, Stance.Stand, true, 1.0);
            Assert.That(r.Tree.ClipWeight(T.RunBack), Is.EqualTo(1f).Within(Eps));
            r.Tick(-4.6f, 0f, Stance.Stand, true, 1.0);
            Assert.That(r.Tree.ClipWeight(T.RunLeft), Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void AWalkIsHalfIdleHalfRun()
        {
            var r = new Rig(false);
            r.Tick(0f, 1.38f, Stance.Stand, true, 1.5);
            Assert.That(r.Tree.LocoPosition.y, Is.EqualTo(0.5f).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.Idle), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(r.Tree.ClipWeight(T.RunFwd), Is.EqualTo(0.5f).Within(Eps));
            // (the run at the full-weight speed's pace: 2.76 / 5)
            Assert.That(r.Tree.LocoScale, Is.EqualTo(0.552).Within(Eps));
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
            // the dip: 0.425 (0.2 + 0.5 s x 0.45) x sin(pi (1 - left / 0.34))
            double dip = 0.425 * Math.Sin(Math.PI * Dt / CharacterGait.LAND_TIME);
            Assert.That(r.M.LandDip(), Is.EqualTo(dip).Within(1e-6));
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(dip).Within(1e-6));
            Assert.That(r.Tree.ShotActive(T.ShotJumpLand), Is.False);
            r.Tick(0f, 3f, Stance.Stand, true, 0.17 - Dt);
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.425).Within(Eps));
            r.Tick(0f, 3f, Stance.Stand, true, 0.2);
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.0));
        }

        [Test]
        public void ASlowLandingPlaysJumpLandInstead()
        {
            var r = new Rig(true);
            r.Tick(0f, 0f, Stance.Stand, false, 0.5);
            r.Tick(0f, 0f, Stance.Stand, true, Dt);
            Assert.That(r.Tree.ShotActive(T.ShotJumpLand), Is.True);
            Assert.That(r.Tree.CrouchBlend, Is.EqualTo(0.0));
            // a short hop (under LAND_MIN_AIR) lands as it is
            r.Tick(0f, 0f, Stance.Stand, true, 1.0);
            r.Tick(0f, 0f, Stance.Stand, false, 0.2);
            r.Tick(0f, 0f, Stance.Stand, true, Dt);
            Assert.That(r.Tree.ShotActive(T.ShotJumpLand), Is.False);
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
            r.M.OnJump();
            r.Tick(0f, 2f, Stance.Stand, false, Dt);
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.EqualTo(0.0));
            Assert.That(r.Tree.AirBlend, Is.EqualTo(0.6).Within(1e-9));
            r.Tick(0f, 2f, Stance.Stand, false, 0.5);
            Assert.That(r.Tree.AirBlend, Is.EqualTo(1.0));
            Assert.That(r.Tree.ClipWeight(T.JumpAir), Is.EqualTo(1f));
            Assert.That(r.Tree.ClipTime(T.JumpAir), Is.EqualTo(0.5).Within(1e-6));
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
            // the gun stays down while getting up
            Assert.That(r.M.Carry, Is.EqualTo(0.0));
            // moving off at a walk fades it out early
            r.Tick(0f, 2f, Stance.Stand, true, 0.3);
            Assert.That(r.M.StandingUp(r.Now), Is.False);
            r.Tick(0f, 2f, Stance.Stand, true, 0.3);
            Assert.That(r.Tree.ShotActive(T.ShotProneUp), Is.False);
        }

        [Test]
        public void TheModelLeansIntoTurnsAtARun()
        {
            var r = new Rig(false) { TurnRate = 1.0 };
            r.Tick(0f, 4.6f, Stance.Stand, true, 3.0);
            // turning left (yaw up) at 1 rad/s at a full run: -0.045 rad
            Assert.That(r.M.Lean, Is.EqualTo(-0.045).Within(Eps));
            r.TurnRate = -10.0;
            r.Tick(0f, 4.6f, Stance.Stand, true, 2.0);
            Assert.That(r.M.Lean, Is.EqualTo(CharacterGait.LEAN_MAX).Within(Eps));
            r.TurnRate = 1.0;
            r.Tick(0f, 0f, Stance.Stand, true, 3.0);
            Assert.That(r.M.Lean, Is.EqualTo(0.0).Within(Eps));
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
            Assert.That(r.Tree.CarryBlend, Is.EqualTo(0.0));
            Assert.That(r.Tree.ClipWeight(T.Sprint), Is.EqualTo(1f));
            Assert.That(r.M.CarryGun, Is.EqualTo(1.0));
            r.Tick(0f, 5.5f, Stance.Stand, true, 1.0);
            Assert.That(r.M.SprintLean, Is.EqualTo(CharacterGait.SPRINT_LEAN).Within(Eps));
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
