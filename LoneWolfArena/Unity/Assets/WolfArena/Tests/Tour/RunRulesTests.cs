// The qa lane (STEP 2): the unit tests of the engine-free half of the harness's own runs (scripts/autotest.gd, pin
// f469903): RunRules (_run_screens, _run_sim, _run_death, _run_victory: their lines byte for byte, who won, the sim's
// exit code, the scripted player's walk along a path) and PerfRules (_run_perf: a round's worst frame, its report and
// the PERF lines, JSON.stringify's spelling). Engine-free: dotnet runs them (Dotnet/WolfArena.Tour.Tests, twice: also
// under de-DE, where a decimal comma must never show), Unity too (WolfArena.Tour.Tests). The runs end to end:
// AutoTourRunsTests (PlayMode).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class RunRulesTests
    {
        // ------------------------------------------------------------------ _run_screens

        [Test]
        public void TheWalkthroughEndsWithBothFightersRoundedHp()
        {
            Assert.That(RunRules.ScreensDone(87.6, 0.4), Is.EqualTo("screens done: player_hp=88 bot_hp=0"));
            Assert.That(RunRules.ScreensDone(54.5, 100.0), Is.EqualTo("screens done: player_hp=55 bot_hp=100"), "roundi: half away from zero");
        }

        [Test]
        public void AScreenThisBuildDoesNotHaveYetIsSkippedWithALine()
        {
            Assert.That(RunRules.Skipped("02_bundles", "the lobby's wardrobe"),
                Is.EqualTo("screens: 02_bundles skipped: the lobby's wardrobe is not in this build yet"));
        }

        // ------------------------------------------------------------------ _run_sim

        [Test]
        public void TheSimsResultLineHasThePhaseTheTimeAndTheRoundedHp()
        {
            Assert.That(RunRules.SimResult(2, 93.456, 54.5, 0.0), Is.EqualTo("SIM RESULT phase=2 elapsed=93.5s player_hp=55 bot_hp=0"));
            Assert.That(RunRules.SimResult(1, 240.0, 100.0, 37.2), Is.EqualTo("SIM RESULT phase=1 elapsed=240.0s player_hp=100 bot_hp=37"));
        }

        [Test]
        public void TheSimsShotLineCutsTheDamageToAnInt()
        {
            var player = new ShotCount(120, 45, 9, 1234.75);
            var bot = new ShotCount(98, 30, 2, 876.2);
            Assert.That(RunRules.SimShots(player, bot),
                Is.EqualTo("player shots=120 hits=45 heads=9 dmg=1234 | bot shots=98 hits=30 heads=2 dmg=876"));
        }

        [Test]
        public void TheWinnerIsTheOnlyOneAliveElseTheTimeRanOut()
        {
            Assert.That(RunRules.Winner(true, false), Is.EqualTo("player"));
            Assert.That(RunRules.Winner(false, true), Is.EqualTo("bot"));
            Assert.That(RunRules.Winner(true, true), Is.EqualTo("timeout"));
            Assert.That(RunRules.Winner(false, false), Is.EqualTo("timeout"));
            Assert.That(RunRules.WinnerLine(false, true), Is.EqualTo("winner=bot"));
        }

        [Test]
        public void TheSimsLastLineSaysWhetherTheResultsShowedAndTheMatchesPlayed()
        {
            Assert.That(RunRules.ResultsShown(true, 7), Is.EqualTo("results_shown=true matches=7"));
            Assert.That(RunRules.ResultsShown(false, 0), Is.EqualTo("results_shown=false matches=0"));
        }

        [Test]
        public void TheSimExits0OnlyOnceTheMatchReachedItsEnd()
        {
            Assert.That(RunRules.SimExitCode(RunRules.PHASE_END), Is.EqualTo(0));
            Assert.That(RunRules.SimExitCode(RunRules.PHASE_FIGHT), Is.EqualTo(1), "the time ran out");
            Assert.That(RunRules.SimExitCode(RunRules.PHASE_PREP), Is.EqualTo(1));
            Assert.That(RunRules.SimExitCode(3), Is.EqualTo(1), "BREAK is no end");
        }

        // ------------------------------------------------------------------ _run_death

        [Test]
        public void TheDeathRunsLinesAreHalfASecondApart()
        {
            Assert.That(RunRules.DeathLine(0, 2, 1.5, false, 0.25), Is.EqualTo("t=0.5 phase=2 end_t=1.50 shown=false ts=0.25"));
            Assert.That(RunRules.DeathLine(9, 2, 4.0, true, 1.0), Is.EqualTo("t=5.0 phase=2 end_t=4.00 shown=true ts=1.00"));
            Assert.That(RunRules.DEATH_LINES, Is.EqualTo(10));
        }

        // ------------------------------------------------------------------ _run_victory

        [Test]
        public void TheVictoryRunsLineHasTheRoundedHpAndTheTime()
        {
            Assert.That(RunRules.VictoryLine(61.4, 0.0, 23.5), Is.EqualTo("victory run: player_hp=61 bot_hp=0 t=23.5"));
        }

        // ------------------------------------------------------------------ the scripted player's walk

        [Test]
        public void TheWalkTurnsLevelToTheNextCornerAndRuns()
        {
            var path = new List<GVec3> { new GVec3(10f, 0f, 0f) };
            int idx = 0;
            Assert.That(RunRules.PathStep(path, ref idx, new GVec3(0f, 0f, 0f), out double yaw), Is.True);
            Assert.That(idx, Is.EqualTo(0), "the corner is not reached yet");
            Assert.That(yaw, Is.EqualTo(-Math.PI / 2.0).Within(1e-9), "atan2(-dir.x, -dir.z): +x is a quarter turn right");
        }

        [Test]
        public void ACornerWithinReachLeftOutTheHeightMovesTheWalkOn()
        {
            // The first corner is 5 m up but only 0.5 m across: reached.
            var path = new List<GVec3> { new GVec3(0f, 5f, -0.5f), new GVec3(0f, 0f, -10f) };
            int idx = 0;
            var pos = new GVec3(0f, 0f, 0f);
            Assert.That(RunRules.PathStep(path, ref idx, pos, out _), Is.False);
            Assert.That(idx, Is.EqualTo(1));
            Assert.That(RunRules.PathStep(path, ref idx, pos, out double yaw), Is.True);
            Assert.That(yaw, Is.EqualTo(0.0).Within(1e-9), "straight ahead (-z) is aim_yaw 0");
        }

        [Test]
        public void AWalkedPathOrNoneStopsTheWalk()
        {
            var path = new List<GVec3> { new GVec3(0f, 0f, -10f) };
            int idx = 1;
            Assert.That(RunRules.PathStep(path, ref idx, new GVec3(0f, 0f, 0f), out _), Is.False);
            Assert.That(idx, Is.EqualTo(1));
            idx = 0;
            Assert.That(RunRules.PathStep(null, ref idx, new GVec3(0f, 0f, 0f), out _), Is.False);
            Assert.That(RunRules.PathStep(new List<GVec3>(), ref idx, new GVec3(0f, 0f, 0f), out _), Is.False);
            Assert.That(idx, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ _run_perf

        [Test]
        public void ThePerfViewsAreAnEighthOfATurnApart()
        {
            Assert.That(PerfRules.ViewYaw(0), Is.EqualTo(0.0));
            Assert.That(PerfRules.ViewYaw(2), Is.EqualTo(Math.PI / 2.0).Within(1e-12));
            Assert.That(PerfRules.ViewYaw(7), Is.EqualTo(7.0 * Math.PI / 4.0).Within(1e-12));
        }

        [Test]
        public void ARoundsWorstFrameKeepsEachCountsMaximum()
        {
            GDict worst = PerfRules.Worst();
            PerfRules.TakeView(worst, 90, 150000, 60);
            PerfRules.TakeView(worst, 120, 140000, 80);
            PerfRules.TakeView(worst, 100, 120000, 70);
            Assert.That(worst["draw_calls"], Is.EqualTo(120L));
            Assert.That(worst["primitives"], Is.EqualTo(150000L));
            Assert.That(worst["objects"], Is.EqualTo(80L));
            Assert.That(GV.TypeOf(worst["draw_calls"]), Is.EqualTo(GV.T.Int), "ints, as maxi gives them");
        }

        [Test]
        public void ARoundsLineIsItsReportAsJsonStringifyWritesIt()
        {
            GDict worst = PerfRules.Worst();
            PerfRules.TakeView(worst, 120, 150000, 80);
            // 47500000 bytes = 45.2995... MB, snapped to 45.3.
            GDict report = PerfRules.Round(worst, 1234.0, 56789.0, 0.0, 47500000.0);
            Assert.That(PerfRules.RoundKey(1), Is.EqualTo("round_1"));
            Assert.That(PerfRules.RoundLine(0, report), Is.EqualTo(
                "PERF round 0 {\"nodes\":1234.0,\"objects\":56789.0,\"orphans\":0.0,\"static_mem_mb\":45.3," +
                "\"worst\":{\"draw_calls\":120,\"objects\":80,\"primitives\":150000}}"));
        }

        [Test]
        public void TheLobbysPerfLineCutsItsCountsToInts()
        {
            Assert.That(PerfRules.LobbyLine(812.0, 0.0), Is.EqualTo("PERF lobby nodes=812 orphans=0"));
            Assert.That(PerfRules.LobbyLine(812.9, 3.0), Is.EqualTo("PERF lobby nodes=812 orphans=3"));
        }
    }
}
