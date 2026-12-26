// Brain lane: WolfArena.Core.Rules.Motion.FighterSteps (fighter.gd _footsteps' sums) under dotnet: the count, the pace
// at each stance and speed tick by tick at the physics rate (doubles, as GDScript's floats, over the float32 speed the
// fighters have), the quiet rule's edges, the volumes and reaches, and the four sounds.
using System;
using NUnit.Framework;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class FighterStepsTests
    {
        const double Dt = FighterMotion.Dt;

        // the ticks from one step to the next at `speed` (on the floor, in `stance`), and the step's quiet
        static int TicksPerStep(double speed, Stance stance, out bool quiet)
        {
            double timer = 0.0;
            quiet = false;
            for (int tick = 1; tick <= 1000; tick++)
                if (FighterSteps.Step(ref timer, Dt, true, speed, stance, out quiet))
                    return tick;
            return -1;
        }

        [Test]
        public void OffTheFloorTheCountStaysAndNoStepFalls()
        {
            double timer = 0.29;
            Assert.That(FighterSteps.Step(ref timer, Dt, false, FighterMotion.SPRINT_SPEED, Stance.Stand, out bool quiet), Is.False);
            Assert.That(timer, Is.EqualTo(0.29));
            Assert.That(quiet, Is.False);
        }

        [Test]
        public void SlowerThanMinSpeedTheCountStartsAgain()
        {
            double timer = 0.29;
            Assert.That(FighterSteps.Step(ref timer, Dt, true, 1.3999999, Stance.Stand, out _), Is.False);
            Assert.That(timer, Is.EqualTo(0.0));
            timer = 0.0;
            Assert.That(FighterSteps.Step(ref timer, 0.1, true, 1.4, Stance.Stand, out _), Is.False, "1.4 m/s counts");
            Assert.That(timer, Is.EqualTo(0.1 * (1.4 / 4.05)));
            Assert.That(timer, Is.EqualTo(0.0345679012345679));
        }

        [Test]
        public void TheCountGoesAtThePaceOfTheSpeedAndAStepPutsItBackToZero()
        {
            double timer = 0.0;
            bool quiet;
            Assert.That(FighterSteps.Step(ref timer, 0.1, true, 4.05, Stance.Stand, out quiet), Is.False);
            Assert.That(timer, Is.EqualTo(0.1));
            Assert.That(FighterSteps.Step(ref timer, 0.1, true, 4.05, Stance.Stand, out quiet), Is.False);
            Assert.That(timer, Is.EqualTo(0.2));
            // 0.1 + 0.1 + 0.1 is 0.30000000000000004: the third tick reaches STAND_INTERVAL
            Assert.That(FighterSteps.Step(ref timer, 0.1, true, 4.05, Stance.Stand, out quiet), Is.True);
            Assert.That(timer, Is.EqualTo(0.0), "the count starts again from 0, not from what was over");
            Assert.That(quiet, Is.False, "a run: loud");
        }

        [Test]
        public void StandingTheStepsComeAtHalfARunCycle()
        {
            // RUN_SPEED as a double: 18 ticks sum to exactly 0.3
            Assert.That(TicksPerStep(4.05, Stance.Stand, out bool quiet), Is.EqualTo(18));
            Assert.That(quiet, Is.False);
            // the fighters' speed is a float32 length: 4.05f is 4.050000190734863, a hair fast, and the 18th tick reaches
            // 0.3 all the same (Godot's horizontal_speed() is the same float32 widened)
            Assert.That(TicksPerStep((float)4.05, Stance.Stand, out quiet), Is.EqualTo(18));
            Assert.That(TicksPerStep(FighterMotion.SPRINT_SPEED, Stance.Stand, out quiet), Is.EqualTo(13));
            Assert.That(quiet, Is.False, "a sprint: loud");
            Assert.That(TicksPerStep(2.025, Stance.Stand, out quiet), Is.EqualTo(36), "half the run's pace: half as often");
            Assert.That(quiet, Is.True, "and under the walk's edge");
        }

        [Test]
        public void AWalkACrouchAndAProneCrawlAreQuiet()
        {
            Assert.That(TicksPerStep(FighterMotion.WALK_SPEED, Stance.Stand, out bool quiet), Is.EqualTo(40));
            Assert.That(quiet, Is.True, "a walk");
            Assert.That(TicksPerStep(FighterMotion.CROUCH_SPEED, Stance.Crouch, out quiet), Is.EqualTo(52), "LOW_INTERVAL 0.5");
            Assert.That(quiet, Is.True, "crouched");
            // (30 sixtieths of a second sum to a hair under 0.5: the 31st tick steps)
            Assert.That(TicksPerStep(FighterMotion.RUN_SPEED, Stance.Crouch, out quiet), Is.EqualTo(31));
            Assert.That(quiet, Is.True, "crouched, however fast");
            Assert.That(TicksPerStep(2.0, Stance.Prone, out quiet), Is.EqualTo(61));
            Assert.That(quiet, Is.True, "prone");
            Assert.That(TicksPerStep(FighterMotion.PRONE_SPEED, Stance.Prone, out _), Is.EqualTo(-1), "a crawl is under MIN_SPEED: no step");
        }

        [Test]
        public void TheWalksEdgeIsWalkSpeedPlusAThird()
        {
            Assert.That(FighterMotion.WALK_SPEED + FighterSteps.WALK_MARGIN, Is.EqualTo(2.15), "1.85 + 0.3 is 2.15 in doubles");
            double timer = 0.3;
            FighterSteps.Step(ref timer, Dt, true, 2.15, Stance.Stand, out bool quiet);
            Assert.That(quiet, Is.False, "2.15 is not under the edge: loud");
            timer = 0.3;
            FighterSteps.Step(ref timer, Dt, true, 2.1499999, Stance.Stand, out quiet);
            Assert.That(quiet, Is.True);
            timer = 0.3;
            FighterSteps.Step(ref timer, Dt, true, (float)2.15, Stance.Stand, out quiet);
            Assert.That(quiet, Is.False, "2.15f is 2.1500000953674316");
            timer = 0.3;
            FighterSteps.Step(ref timer, Dt, true, (float)2.1499999, Stance.Stand, out quiet);
            Assert.That(quiet, Is.True);
        }

        // ------------------------------------------------------------------ what is heard

        // the steps heard in the `seconds` at `speed` after he stood, counted `rate` times a second
        static int HeardIn(double seconds, double speed, Stance stance, bool sprints, double rate = 60.0)
        {
            double timer = 0.0;
            FighterSteps.Heard(ref timer, 1.0 / rate, true, 0.0, stance, false, out _);
            int heard = 0;
            for (int i = (int)Math.Round(seconds * rate); i > 0; i--)
                if (FighterSteps.Heard(ref timer, 1.0 / rate, true, speed, stance, sprints, out _))
                    heard++;
            return heard;
        }

        [Test]
        public void HisStepsAreHeardAsOftenAsHisFeetLand()
        {
            // half a cycle of the legs as they are drawn: the clip's length at the speed its gait plays it
            double Half(int clip, double scale) => CharacterAnimTree.DefaultLengths[clip] * 0.5 / scale;
            double Runs(double speed) => Half(CharacterAnimTree.RunFwd, CharacterGait.GaitScale(speed, Stance.Stand, CharacterGait.RUNX_AUTHORED));
            foreach ((string how, double speed, bool sprints, double half, double about) in new[]
            {
                ("a run", FighterMotion.RUN_SPEED, false, Runs(FighterMotion.RUN_SPEED), 0.37),
                ("a run in the sight", FighterMotion.RUN_SPEED * 0.7, false, Runs(FighterMotion.RUN_SPEED * 0.7), 0.529),
                ("a sprint", FighterMotion.SPRINT_SPEED, true, Half(CharacterAnimTree.Sprint, FighterMotion.SPRINT_SPEED / CharacterGait.SPRINT_AUTHORED), 0.308),
                ("a walk", FighterMotion.WALK_SPEED, false, Runs(FighterMotion.WALK_SPEED), 0.617),
            })
            {
                Assert.That(half, Is.EqualTo(about).Within(0.001), how + ": s from one foot to the other");
                foreach (double rate in new[] { 20.0, 30.0, 60.0, 90.0 })
                    Assert.That(HeardIn(60.0, speed, Stance.Stand, sprints, rate), Is.EqualTo(60.0 / half).Within(1.0), how + ": in a minute, at " + rate + " pictures a second");
            }
            Assert.That(HeardIn(3.0, FighterMotion.RUN_SPEED, Stance.Stand, false), Is.EqualTo(8), "3 s of a run (the first game's count has 10)");
            Assert.That(HeardIn(3.0, FighterMotion.SPRINT_SPEED, Stance.Stand, true), Is.InRange(9, 10), "3 s of a sprint (13)");
        }

        [Test]
        public void WhatIsHeardWaitsInTheAirStartsAgainWhenHeStopsAndIsAsQuiet()
        {
            double timer = 0.36;
            Assert.That(FighterSteps.Heard(ref timer, Dt, false, FighterMotion.SPRINT_SPEED, Stance.Stand, true, out bool quiet), Is.False);
            Assert.That(timer, Is.EqualTo(0.36), "off the floor it waits");
            Assert.That(FighterSteps.Heard(ref timer, Dt, true, FighterMotion.RUN_SPEED, Stance.Stand, false, out quiet), Is.True);
            Assert.That(quiet, Is.False, "a run is loud");
            Assert.That(timer, Is.EqualTo(0.36 + Dt - FighterSteps.HEARD_RUN).Within(1e-12), "what is over goes on to the next step");
            timer = 0.36;
            Assert.That(FighterSteps.Heard(ref timer, Dt, true, 1.3999999, Stance.Stand, false, out _), Is.False);
            Assert.That(timer, Is.EqualTo(FighterSteps.HEARD_FIRST), "slower than MIN_SPEED it starts again");
            // a picture that took a second is one step, not a row of them in the pictures after it
            Assert.That(FighterSteps.Heard(ref timer, 1.0, true, FighterMotion.RUN_SPEED, Stance.Stand, false, out _), Is.True);
            Assert.That(timer, Is.EqualTo(0.0));
            Assert.That(HeardIn(60.0, FighterMotion.CROUCH_SPEED, Stance.Crouch, false), Is.EqualTo(60.0 * FighterMotion.CROUCH_SPEED / FighterMotion.RUN_SPEED / FighterSteps.LOW_INTERVAL).Within(1.0),
                "crouched as seldom as ever");
            foreach ((double speed, Stance stance) in new[] { (FighterMotion.WALK_SPEED, Stance.Stand), (FighterMotion.CROUCH_SPEED, Stance.Crouch), (2.0, Stance.Prone) })
            {
                timer = 0.6;
                Assert.That(FighterSteps.Heard(ref timer, Dt, true, speed, stance, false, out quiet), Is.True);
                Assert.That(quiet, Is.True, speed + " m/s, " + stance);
            }
        }

        [Test]
        public void HisFirstStepIsHeardAsHisLeftFootLands()
        {
            // his legs begin at STEP_OFF of their cycle (CharacterLocomotion), and the left foot lands at its end
            double cycle = CharacterAnimTree.DefaultLengths[CharacterAnimTree.RunFwd] / CharacterGait.GaitScale(FighterMotion.RUN_SPEED, Stance.Stand, CharacterGait.RUNX_AUTHORED);
            double timer = 0.0, at = 0.0;
            FighterSteps.Heard(ref timer, 0.001, true, 0.0, Stance.Stand, false, out _);
            do
                at += 0.001;
            while (!FighterSteps.Heard(ref timer, 0.001, true, FighterMotion.RUN_SPEED, Stance.Stand, false, out _));
            Assert.That(at, Is.EqualTo((1.0 - CharacterGait.STEP_OFF) * cycle).Within(0.002), "s after he starts to run");
            FighterSteps.Heard(ref timer, 0.001, true, 0.0, Stance.Crouch, false, out _);
            Assert.That(timer, Is.EqualTo(0.0), "crouched as ever");
        }

        [Test]
        public void ThePlayersOwnStepsAreSoftAnothersRunLoudAndFar()
        {
            Assert.That(FighterSteps.Volume(true, false), Is.EqualTo(-12.0));
            Assert.That(FighterSteps.Volume(true, true), Is.EqualTo(-12.0));
            Assert.That(FighterSteps.Volume(false, false), Is.EqualTo(1.0));
            Assert.That(FighterSteps.Volume(false, true), Is.EqualTo(-11.0));
            Assert.That(FighterSteps.Reach(true, false), Is.EqualTo(40.0));
            Assert.That(FighterSteps.Reach(true, true), Is.EqualTo(40.0));
            Assert.That(FighterSteps.Reach(false, false), Is.EqualTo(48.0));
            Assert.That(FighterSteps.Reach(false, true), Is.EqualTo(16.0));
        }

        [Test]
        public void TheSoundIsFootstepOneToFourByTheDraw()
        {
            Assert.That(FighterSteps.Sound(0u), Is.EqualTo("footstep_1"));
            Assert.That(FighterSteps.Sound(1u), Is.EqualTo("footstep_2"));
            Assert.That(FighterSteps.Sound(6u), Is.EqualTo("footstep_3"));
            Assert.That(FighterSteps.Sound(5u), Is.EqualTo("footstep_2"));
            Assert.That(FighterSteps.Sound(uint.MaxValue), Is.EqualTo("footstep_4"));
        }

        [Test]
        public void TheStepsPitchIsDrawnAfterItsSoundFromTheFightersGenerator()
        {
            // fighter.gd draws "footstep_%d" % (rng.randi() % 4 + 1) first, then rng.randf_range(0.9, 1.1) (float32)
            var rng = new Pcg32(12345UL);
            var twin = new Pcg32(12345UL);
            string sound = FighterSteps.Sound(rng.Randi());
            double pitch = rng.RandfRange(FighterSteps.PITCH_MIN, FighterSteps.PITCH_MAX);
            Assert.That(sound, Is.EqualTo(FighterSteps.Sound(twin.Randi())));
            Assert.That(pitch, Is.EqualTo(twin.RandfRange(0.9, 1.1)));
            Assert.That(pitch, Is.InRange(0.9f, 1.1f));
            Assert.That((double)(float)pitch, Is.EqualTo(pitch), "a float32");
        }
    }
}
