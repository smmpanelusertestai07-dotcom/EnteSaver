// The qa lane (STEP 2): the unit tests of AimRules, the engine-free half of the harness's aim-assist checks
// (scripts/autotest.gd _run_aim, pin f469903): where the bot is tried, what each check reads from what it saw, when it
// fails, and its AIM lines byte for byte. Engine-free: dotnet runs them (Dotnet/WolfArena.Tour.Tests, twice: also
// under de-DE), Unity too (WolfArena.Tour.Tests). The run end to end: AutoTourRunsTests (PlayMode, run_checks.sh's
// step "aim").
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class AimRulesTests
    {
        static List<string> Zones(params (string zone, int ticks)[] runs)
        {
            var zones = new List<string>();
            foreach ((string zone, int ticks) in runs)
                for (int i = 0; i < ticks; i++)
                    zones.Add(zone);
            return zones;
        }

        // ------------------------------------------------------------------ the setup

        [Test]
        public void TheBotIsTriedAroundThePlayersAim()
        {
            GVec3 ahead = AimRules.PlaceDir(0.0, 0.0);
            Assert.That(ahead.z, Is.EqualTo(-1f).Within(1e-6f), "aim_yaw 0 looks down -z");
            GVec3 left = AimRules.PlaceDir(0.0, 90.0);
            Assert.That(left.x, Is.EqualTo(-1f).Within(1e-6f), "a positive angle turns left");
            Assert.That(left.z, Is.EqualTo(0f).Within(1e-6f));
            GVec3 turned = AimRules.PlaceDir(Math.PI / 2.0, 0.0);
            Assert.That(turned.x, Is.EqualTo(left.x).Within(1e-6f), "the angle adds to the aim's yaw");
            Assert.That(AimRules.PlaceDir(0.0, 180.0).z, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(AimRules.PLACE_DISTS.First(), Is.EqualTo(14.0));
            Assert.That(AimRules.PLACE_ANGLES.Count, Is.EqualTo(12));
        }

        [Test]
        public void APlaceCountsWithinThreeMetresOfTheDistanceTried()
        {
            Assert.That(AimRules.AtDistance(16.9, 14.0), Is.True);
            Assert.That(AimRules.AtDistance(11.1, 14.0), Is.True);
            Assert.That(AimRules.AtDistance(17.0, 14.0), Is.False);
            Assert.That(AimRules.SetupLine(13.97, true), Is.EqualTo("AIM setup: bot at 14.0 m in clear view=true"));
            Assert.That(AimRules.SetupLine(4.04, false), Is.EqualTo("AIM setup: bot at 4.0 m in clear view=false"));
        }

        // ------------------------------------------------------------------ 1. the pull

        [Test]
        public void ThePullCountsFromTheSecondTickOn()
        {
            double acquired = -1.0;
            acquired = AimRules.Acquire(acquired, 0, true);
            Assert.That(acquired, Is.EqualTo(-1.0), "tick 0 still shows the aim before the offset");
            acquired = AimRules.Acquire(acquired, 11, false);
            Assert.That(acquired, Is.EqualTo(-1.0));
            acquired = AimRules.Acquire(acquired, 12, true);
            Assert.That(acquired, Is.EqualTo(0.2).Within(1e-12));
            acquired = AimRules.Acquire(acquired, 30, true);
            Assert.That(acquired, Is.EqualTo(0.2).Within(1e-12), "the first time stays");
            Assert.That(AimRules.PullLine(acquired), Is.EqualTo("AIM pull: on target after 0.20s (want < 0.6s)"));
            Assert.That(AimRules.PullLine(-1.0), Is.EqualTo("AIM pull: on target after -1.00s (want < 0.6s)"));
        }

        [Test]
        public void ThePullFailsWhenNeverOnOrLate()
        {
            Assert.That(AimRules.PullFails(-1.0), Is.True);
            Assert.That(AimRules.PullFails(0.2), Is.False);
            Assert.That(AimRules.PullFails(0.6), Is.False);
            Assert.That(AimRules.PullFails(0.61), Is.True);
        }

        // ------------------------------------------------------------------ 2. the drag sweep

        [Test]
        public void TheSweepStepsAThreeHundredTwentiethOfTheViewTwoPixelsAtLeast()
        {
            Assert.That(AimRules.StepPx(720.0), Is.EqualTo(2.25));
            Assert.That(AimRules.StepPx(480.0), Is.EqualTo(2.0));
            Assert.That(AimRules.StepPx(1080.0), Is.EqualTo(3.375));
            Assert.That(AimRules.Zone(""), Is.EqualTo("-"));
            Assert.That(AimRules.Zone(null), Is.EqualTo("-"));
            Assert.That(AimRules.Zone("head"), Is.EqualTo("head"));
        }

        [Test]
        public void TheSweepEndsEightTicksOverTheHead()
        {
            Assert.That(AimRules.SweepDone(Zones(("body", 3), ("-", 8))), Is.False, "no head yet");
            Assert.That(AimRules.SweepDone(Zones(("head", 1), ("-", 7))), Is.False, "8 ticks are not past 8");
            Assert.That(AimRules.SweepDone(Zones(("body", 1), ("head", 1), ("-", 8))), Is.True);
            Assert.That(AimRules.SweepDone(Zones(("body", 1), ("head", 1), ("-", 7), ("body", 1))), Is.False);
        }

        [Test]
        public void ACleanSweepIsTheBodyThenTheHeadThenOver()
        {
            // 21 ticks on the body (6.6 % of 720 px at 2.25 px), 62 on the head (19.4 %), then 8 over.
            List<string> zones = Zones(("body", 21), ("head", 62), ("-", 8));
            AimRules.Sweep s = AimRules.Analyse(zones, 2.25, 720.0);
            Assert.That(s.FirstHead, Is.EqualTo(21));
            Assert.That(s.LastHead, Is.EqualTo(82));
            Assert.That(s.HeadRun, Is.EqualTo(62));
            Assert.That(s.Over, Is.True);
            Assert.That(s.Clean, Is.True);
            Assert.That(AimRules.SweepFails(s), Is.False);
            Assert.That(AimRules.SweepLine(s), Is.EqualTo(
                "AIM drag sweep: body for 6.6% of the screen, head for 19.4%, then over the head=true (want >=5, 15-20, true)"));
        }

        [Test]
        public void ASweepFailsOnAHeadBandTooWideOrABrokenOne()
        {
            // 72 ticks on the head: 22.5 % of the screen, a lock rather than a stop.
            Assert.That(AimRules.SweepFails(AimRules.Analyse(Zones(("body", 21), ("head", 72), ("-", 8)), 2.25, 720.0)), Is.True);
            // Too little body first: 10 ticks, 3.1 %.
            Assert.That(AimRules.SweepFails(AimRules.Analyse(Zones(("body", 10), ("head", 62), ("-", 8)), 2.25, 720.0)), Is.True);
            // Nothing between two body stretches.
            AimRules.Sweep gap = AimRules.Analyse(Zones(("body", 10), ("-", 1), ("body", 10), ("head", 62), ("-", 8)), 2.25, 720.0);
            Assert.That(gap.Clean, Is.False);
            // The head band broken by nothing.
            AimRules.Sweep broken = AimRules.Analyse(Zones(("body", 21), ("head", 30), ("-", 1), ("head", 31), ("-", 8)), 2.25, 720.0);
            Assert.That(broken.HeadRun, Is.EqualTo(62));
            Assert.That(broken.Clean, Is.False);
            // The head from the first tick: no body first.
            Assert.That(AimRules.Analyse(Zones(("head", 62), ("-", 8)), 2.25, 720.0).Clean, Is.False);
            // Never the head.
            AimRules.Sweep never = AimRules.Analyse(Zones(("body", 400)), 2.25, 720.0);
            Assert.That(never.FirstHead, Is.EqualTo(-1));
            Assert.That(never.HeadRun, Is.EqualTo(0));
            Assert.That(never.Over, Is.False);
            Assert.That(never.BodyShare, Is.EqualTo(0.0));
            Assert.That(AimRules.SweepFails(never), Is.True);
        }

        // ------------------------------------------------------------------ 2b. thumbs while firing

        [Test]
        public void TheThumbsAreGodotsSevenStrokes()
        {
            Assert.That(AimRules.THUMBS.Select(c => c.Name),
                Is.EqualTo(new[] { "jitter", "tiny", "short", "normal", "slanted", "long", "huge" }));
            Assert.That(AimRules.Jitter(0), Is.EqualTo((1.5, -2.0)));
            Assert.That(AimRules.Jitter(1), Is.EqualTo((-1.5, 2.0)));
            (double x, double y) = AimRules.Flick(AimRules.THUMBS[4], 720.0);
            Assert.That(x, Is.EqualTo(12.0).Within(1e-9), "slanted: a tenth of the height sideways, over 6 moves");
            Assert.That(y, Is.EqualTo(-24.0).Within(1e-9), "up is a negative drag");
        }

        [Test]
        public void AThumbsResultNamesItsZoneAndItsDragHeadshots()
        {
            Assert.That(AimRules.ThumbResult("normal", "body", true), Is.EqualTo("normal=body after drag headshots"));
            Assert.That(AimRules.ThumbResult("long", "", false), Is.EqualTo("long=over"));
            Assert.That(AimRules.ThumbResult("jitter", "body", false), Is.EqualTo("jitter=body"));
            Assert.That(AimRules.ThumbsLine(new[] { "jitter=body", "long=over" }), Is.EqualTo(
                "AIM thumbs: jitter=body, long=over (want jitter, tiny, short = body; normal, slanted = body after drag headshots; long, huge = over)"));
        }

        [Test]
        public void AThumbFailsOnTheWrongZoneOrTheWrongDragHeadshots()
        {
            AimRules.ThumbCase normal = AimRules.THUMBS[3];
            Assert.That(AimRules.ThumbFails(normal, "body", true), Is.False);
            Assert.That(AimRules.ThumbFails(normal, "body", false), Is.True, "the right length takes a drag headshot");
            Assert.That(AimRules.ThumbFails(normal, "head", true), Is.True, "no lasting head lock");
            AimRules.ThumbCase longOne = AimRules.THUMBS[5];
            Assert.That(AimRules.ThumbFails(longOne, "", false), Is.False);
            Assert.That(AimRules.ThumbFails(longOne, null, false), Is.False);
            Assert.That(AimRules.ThumbFails(longOne, "", true), Is.True);
            var either = new AimRules.ThumbCase("either", 0.1, 0.0, "body", null);
            Assert.That(AimRules.ThumbFails(either, "body", true), Is.False);
            Assert.That(AimRules.ThumbFails(either, "body", false), Is.False);
        }

        // ------------------------------------------------------------------ 2b2. slow and uneven thumbs

        [Test]
        public void ASteppedDragIsFivePixelsEveryFiveTicks()
        {
            List<AimRules.SlowStep> steps = AimRules.SlowSteps(AimRules.SLOW[1], 720.0);
            // 6 % of 720 px = 43.2 px: 9 steps of 5 px.
            Assert.That(steps.Count, Is.EqualTo(9));
            Assert.That(steps.All(s => s.Px == -5.0 && s.Ticks == 5), Is.True, "up is a negative drag");
        }

        [Test]
        public void ASlowDragMovesWholePixelsAsTheyAddUp()
        {
            List<AimRules.SlowStep> up = AimRules.SlowSteps(AimRules.SLOW[0], 720.0);
            Assert.That(up.Count, Is.EqualTo(120), "a step each tick");
            Assert.That(up.All(s => s.Ticks == 1 && (s.Px == 0.0 || s.Px == -1.0)), Is.True);
            Assert.That(up.Sum(s => s.Px), Is.EqualTo(-43.0), "43.2 px: the whole ones");
            List<AimRules.SlowStep> down = AimRules.SlowSteps(AimRules.SLOW[2], 720.0);
            Assert.That(down.Count, Is.EqualTo(60));
            Assert.That(down.Sum(s => s.Px), Is.EqualTo(21.0), "down: 21.6 px");
        }

        [Test]
        public void ASlowThumbsResultHasTheHoldsHeightAndTheCrosshairs()
        {
            Assert.That(AimRules.SlowResult("slow 2 s", "body", 0.34, 0.51), Is.EqualTo("slow 2 s=body at 0.3 (the crosshair 0.5)"));
            Assert.That(AimRules.SlowResult("down", "", -0.26, -0.3), Is.EqualTo("down=over at -0.3 (the crosshair -0.3)"));
            Assert.That(AimRules.SlowLine(new[] { "a", "b" }), Is.EqualTo(
                "AIM slow thumbs: a, b (want slow 2 s, stepped = body at 0.2 or over; down = body, below 0: 0 the chest, 1 the head)"));
        }

        [Test]
        public void ASlowThumbFailsBelowTheTopOfTheBodyAndADragDownAboveTheChest()
        {
            Assert.That(AimRules.SlowFails(AimRules.SLOW[0], "body", 0.25), Is.False);
            Assert.That(AimRules.SlowFails(AimRules.SLOW[0], "body", 0.19), Is.True);
            Assert.That(AimRules.SlowFails(AimRules.SLOW[0], "head", 0.5), Is.True);
            Assert.That(AimRules.SlowFails(AimRules.SLOW[1], "body", 0.2), Is.False);
            Assert.That(AimRules.SlowFails(AimRules.SLOW[2], "body", -0.1), Is.False);
            Assert.That(AimRules.SlowFails(AimRules.SLOW[2], "body", 0.05), Is.True);
        }

        // ------------------------------------------------------------------ 2c. the first bullet

        [Test]
        public void TheFirstBulletIsAHeadABodyAMissOrNoShot()
        {
            var before = new ShotCount(10, 5, 1, 300.0);
            Assert.That(AimRules.FirstOutcome(before, new ShotCount(11, 6, 2, 340.0)), Is.EqualTo("head"));
            Assert.That(AimRules.FirstOutcome(before, new ShotCount(11, 6, 1, 320.0)), Is.EqualTo("body"));
            Assert.That(AimRules.FirstOutcome(before, new ShotCount(11, 5, 1, 300.0)), Is.EqualTo("miss"));
            Assert.That(AimRules.FirstOutcome(before, before), Is.EqualTo("no shot"));
        }

        [Test]
        public void WhereTheFirstHitLandedIsSignedOffTheHeadsCentre()
        {
            Assert.That(AimRules.Landed(true, -0.034), Is.EqualTo("head -0.03 m from the head centre"));
            Assert.That(AimRules.Landed(true, 0.05), Is.EqualTo("head +0.05 m from the head centre"));
            Assert.That(AimRules.Landed(false, -0.41), Is.EqualTo("body -0.41 m from the head centre"));
            Assert.That(AimRules.LandedLine("drag", "head +0.01 m from the head centre"),
                Is.EqualTo("AIM first bullet (drag) landed: head +0.01 m from the head centre"));
        }

        [Test]
        public void TheSideOffsetIsTheRaysMissAcrossNotUpOrDown()
        {
            // A ray straight down -z from the shoulder; the head's centre 5 cm to the right and 20 cm above it, 14 m on.
            double off = AimRules.SideOff(new GVec3(0f, 1.5f, 0f), new GVec3(0f, 0f, -1f), new GVec3(0.05f, 1.7f, -14f));
            Assert.That(off, Is.EqualTo(0.05).Within(1e-6));
            Assert.That(AimRules.FirstLine("head", "body", 0.0412), Is.EqualTo(
                "AIM first bullet: with a drag=head, no drag=body (want head, body); the drag's shot passes 0.041 m beside the head centre (want < 0.07)"));
        }

        [Test]
        public void TheFirstBulletFailsUnlessTheDragTakesTheHeadThroughItsMiddle()
        {
            Assert.That(AimRules.FirstFails("head", "body", 0.069), Is.False);
            Assert.That(AimRules.FirstFails("head", "body", 0.07), Is.True);
            Assert.That(AimRules.FirstFails("head", "body", AimRules.SIDE_OFF_NONE), Is.True, "never measured");
            Assert.That(AimRules.FirstFails("body", "body", 0.01), Is.True);
            Assert.That(AimRules.FirstFails("head", "miss", 0.01), Is.True);
        }

        // ------------------------------------------------------------------ 3, 4, 5

        [Test]
        public void TrackingFailsUnlessTheAssistKeepsTheCrosshairOnMore()
        {
            Assert.That(AimRules.Strafe(0), Is.EqualTo(0.0));
            Assert.That(AimRules.Strafe(30), Is.EqualTo(Math.Sin(2.5)).Within(1e-12));
            Assert.That(AimRules.TrackingLine(0.7, 0.4555), Is.EqualTo("AIM tracking: on-target 70% with assist vs 46% without (want more with)"));
            Assert.That(AimRules.TrackingFails(0.5, 0.5), Is.True);
            Assert.That(AimRules.TrackingFails(0.6, 0.5), Is.False);
        }

        [Test]
        public void TheRedCrosshairMustBeOnOnTheBodyAndOffEightDegreesAway()
        {
            Assert.That(AimRules.RedLine(true, false), Is.EqualTo("AIM red crosshair: on body=true, 8 deg away=false"));
            Assert.That(AimRules.RedFails(true, false), Is.False);
            Assert.That(AimRules.RedFails(true, true), Is.True);
            Assert.That(AimRules.RedFails(false, false), Is.True);
        }

        [Test]
        public void RedBesideTheBodyMustEndInABodyHit()
        {
            Assert.That(AimRules.BesideResult(2.5, true), Is.EqualTo("2.5 deg off: body hit"));
            Assert.That(AimRules.BesideResult(1.5, false), Is.EqualTo("1.5 deg off: missed"));
            Assert.That(AimRules.BesideLine(AimRules.BESIDE_NONE), Is.EqualTo("AIM red beside the body: not found (want a body hit)"));
            Assert.That(AimRules.BesideFails(AimRules.BESIDE_NONE), Is.True);
            Assert.That(AimRules.BesideFails("2.5 deg off: body hit"), Is.False);
            Assert.That(AimRules.BesideFails("1.5 deg off: missed"), Is.True);
            Assert.That(AimRules.BesideFails(null), Is.True);
        }

        // ------------------------------------------------------------------ 6. the look response

        [Test]
        public void AStrokeIsAFingersWorthOfSmallMoves()
        {
            Assert.That(AimRules.LookMoves(30.0, 720.0), Is.EqualTo(new[] { 7.0, 7.0, 7.0, 7.0, 2.0 }));
            List<double> big = AimRules.LookMoves(600.0, 1080.0);
            Assert.That(big.Count, Is.EqualTo(86), "900 px in moves of 10.5 px at most");
            Assert.That(big.Sum(), Is.EqualTo(900.0).Within(1e-9));
            Assert.That(big.All(m => m > 0.0 && m <= 10.5), Is.True);
            Assert.That(AimRules.LOOK_WANTS.Count, Is.EqualTo(7));
            Assert.That(AimRules.LOOK_WANTS[0], Is.EqualTo((30.0, 2.0)));
        }

        [Test]
        public void TheTurnIsWrappedToHalfATurn()
        {
            Assert.That(AimRules.TurnDeg(0.0, 0.1), Is.EqualTo(0.1 * 180.0 / Math.PI).Within(1e-9));
            Assert.That(AimRules.TurnDeg(3.1, -3.1), Is.EqualTo((2.0 * Math.PI - 6.2) * 180.0 / Math.PI).Within(1e-9), "across the back");
            Assert.That(AimRules.SignedTurnDeg(0.1, 0.0), Is.EqualTo(-0.1 * 180.0 / Math.PI).Within(1e-9));
        }

        [Test]
        public void AStrokeMissesByMoreThanThreePercentOrAThirdOfADegree()
        {
            Assert.That(AimRules.LookMiss(2.0, 2.0), Is.False);
            Assert.That(AimRules.LookMiss(2.29, 2.0), Is.False);
            Assert.That(AimRules.LookMiss(2.31, 2.0), Is.True);
            Assert.That(AimRules.LookMiss(135.3, 131.4), Is.False);
            Assert.That(AimRules.LookMiss(135.4, 131.4), Is.True);
            Assert.That(AimRules.LookItem(30.0, 2.04), Is.EqualTo("30 px=2.0"));
            Assert.That(AimRules.LookItem(450.0, 131.37), Is.EqualTo("450 px=131.4"));
        }

        [Test]
        public void TheLookLineAndItsVerdict()
        {
            Assert.That(AimRules.LookLine(new[] { "30 px=2.0", "60 px=3.9" }, -0.012, 18.04), Is.EqualTo(
                "AIM look response: 30 px=2.0, 60 px=3.9 deg; out and back 100 px ends 0.01 deg off; 100 px up at the full rate = 18.0 deg " +
                "(want 2.0, 3.9, 13.9, 38.9, 66.0, 131.4, 216.1 within 3%; 0; about 18)"));
            Assert.That(AimRules.LookFails(true, 0.0, 18.0), Is.False);
            Assert.That(AimRules.LookFails(false, 0.0, 18.0), Is.True);
            Assert.That(AimRules.LookFails(true, 0.051, 18.0), Is.True);
            Assert.That(AimRules.LookFails(true, -0.05, 18.0), Is.False);
            Assert.That(AimRules.LookFails(true, 0.0, 19.01), Is.True);
            Assert.That(AimRules.LookFails(true, 0.0, 17.0), Is.False);
        }

        [Test]
        public void TheAimRunExits1OnAFailedCheck()
        {
            Assert.That(AimRules.ResultLine(0), Is.EqualTo("AIM RESULT fails=0"));
            Assert.That(AimRules.ResultLine(3), Is.EqualTo("AIM RESULT fails=3"));
            Assert.That(AimRules.ExitCode(0), Is.EqualTo(0));
            Assert.That(AimRules.ExitCode(3), Is.EqualTo(1));
        }
    }
}
