// The qa lane (STEP 2): the harness's own runs end to end (scripts/autotest.gd, pin f469903: --autotest=screens,
// sim, death, pose, victory, perf, aim), each as Godot's starts it (the app started as an automated run, its boot,
// then the run): tools/qa/run_checks.sh's steps "sim" and "aim" (under run_checks.sh's LW_ROUNDS_TO_WIN=1: one-round
// matches; exit 0, and its last scan: no SCRIPT ERROR in the log), and the runs tools/qa/capture.sh plays for their
// pictures (the game's first-to-5 matches: capture.sh sets no LW_ROUNDS_TO_WIN; exit 0, their lines; the PNGs only
// with a renderer: uwrun test runs the Editor without graphics, where Shot() takes none, as Godot's headless runs take
// none). A screen this build does not have yet is skipped with its line instead of its PNG. PlayMode (the app's
// scenes); a run that needs other lanes' parts (Tests/Tour/TourGaps.cs) passes once they are in: [Category] Needs.*
// names them. The unit side: RunRulesTests, AimRulesTests, TourTicksTests.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Tour.Tests
{
    public class AutoTourRunsTests
    {
        AutoTour at;
        string shots;
        string roundsToWinWere;

        [SetUp]
        public void Prepare()
        {
            roundsToWinWere = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN");
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            Feel.All(false);                // (the aim run's old ways, should it have been cut short)
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", roundsToWinWere);
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        IEnumerator RunMode(string mode)
        {
            at = new AutoTour(mode, shots);
            yield return at.Run();
        }

        /// <summary>A step of tools/qa/run_checks.sh: it exports LW_ROUNDS_TO_WIN=1 for every step ("Matches are first
        /// to 5 rounds; the checks play one-round matches unless they test the rounds").</summary>
        IEnumerator RunCheck(string mode)
        {
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "1");
            yield return RunMode(mode);
        }

        bool Logged(string pattern) => at.LogLines.Any(l => Regex.IsMatch(l, pattern));

        static bool Graphics => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// <summary>The run exited `code` with no SCRIPT ERROR in its log (run_checks.sh's last scan).</summary>
        void AssertExit(int code)
        {
            Assert.That(at.ExitCode, Is.EqualTo(code), "autotest " + at.Mode + " exited " + at.ExitCode + ":\n" + at.OutputText);
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
        }

        /// <summary>Each picture is in the shots folder (with a renderer; a screen not in this build yet: its line
        /// instead); without a renderer there is none.</summary>
        void AssertShots(params string[] names)
        {
            foreach (string name in names)
            {
                bool png = File.Exists(Path.Combine(shots, name + ".png"));
                if (!Graphics)
                    Assert.That(png, Is.False, name + ": no picture without a renderer");
                else
                    Assert.That(png || Logged("^screens: " + Regex.Escape(name) + " skipped: "), Is.True, name + ".png\n" + at.OutputText);
            }
        }

        // The sim's match against the bot to its result (Needs.Arena: the Arena scene plays the counted match since
        // unity/sp-start, ArenaEntry.PracticeToPlay; the mark stays until a run shows the match reaches its end).
        [Category(Needs.Arena)]
        [UnityTest, Timeout(400000)]
        public IEnumerator TheSimPlaysAFullMatchToItsEnd()
        {
            yield return RunCheck("sim");
            AssertExit(0);
            string log = at.OutputText;
            Assert.That(Logged(@"^SIM RESULT phase=2 elapsed=[0-9]+\.[0-9]s player_hp=-?[0-9]+ bot_hp=-?[0-9]+$"), Is.True, log);
            Assert.That(Logged(@"^player shots=[0-9]+ hits=[0-9]+ heads=[0-9]+ dmg=[0-9]+ \| bot shots=[0-9]+ hits=[0-9]+ heads=[0-9]+ dmg=[0-9]+$"), Is.True, log);
            Assert.That(Logged("^winner=(player|bot|timeout)$"), Is.True, log);
            Assert.That(at.LogLines.Last(), Does.Match("^results_shown=(true|false) matches=[0-9]+$"), log);
            Assert.That(Time.timeScale, Is.EqualTo(1f), "the run's time scale is put back");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TheAimChecksAllPass()
        {
            yield return RunCheck("aim");
            AssertExit(0);
            string log = at.OutputText;
            string[] checks =
            {
                "AIM setup: bot at ", "AIM pull: ", "AIM drag sweep: ", "AIM thumbs: ", "AIM slow thumbs: ",
                "AIM first bullet: ", "AIM tracking: ", "AIM red crosshair: ", "AIM red beside the body: ", "AIM look response: ",
            };
            int at0 = -1;
            foreach (string c in checks)
            {
                int i = at.LogLines.FindIndex(l => l.StartsWith(c, StringComparison.Ordinal));
                Assert.That(i, Is.GreaterThan(at0), c + " (in order)\n" + log);
                at0 = i;
            }
            Assert.That(Logged(@"^AIM setup: bot at [0-9]+\.[0-9] m in clear view=true$"), Is.True, log);
            Assert.That(at.LogLines.Last(), Is.EqualTo("AIM RESULT fails=0"), log);
        }

        // The player's death ending the round (Needs.Arena: the counted match, whose kill ends the round, plays since
        // unity/sp-start, ArenaEntry.PracticeToPlay; the mark stays until a run shows the round ending).
        [Category(Needs.Arena)]
        [UnityTest, Timeout(120000)]
        public IEnumerator TheDeathRunLogsTheEndsSequence()
        {
            yield return RunMode("death");
            AssertExit(0);
            string[] lines = at.LogLines.Where(l => l.StartsWith("t=", StringComparison.Ordinal)).ToArray();
            Assert.That(lines.Length, Is.EqualTo(RunRules.DEATH_LINES), at.OutputText);
            foreach (string l in lines)
                Assert.That(l, Does.Match(@"^t=[0-9]+\.[0-9] phase=[0-3] end_t=-?[0-9]+\.[0-9]{2} shown=(true|false) ts=[0-9]+\.[0-9]{2}$"));
            Assert.That(lines[0], Does.StartWith("t=0.5 "));
            Assert.That(lines[RunRules.DEATH_LINES - 1], Does.Match("^t=5\\.0 phase=[23] "), "the round is over (END or BREAK): " + at.OutputText);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator TheWalkthroughReachesTheResults()
        {
            yield return RunMode("screens");
            AssertExit(0);
            Assert.That(at.LogLines.Last(), Does.Match("^screens done: player_hp=-?[0-9]+ bot_hp=-?[0-9]+$"), at.OutputText);
            AssertShots("01_lobby", "02_bundles", "03_settings", "04_settings_controls", "05_hud_editor", "06_countdown",
                "07_running", "08_firing", "09_end", "10_results");
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator ThePoseRunTakesTheCharactersPictures()
        {
            yield return RunMode("pose");
            AssertExit(0);
            AssertShots("pose_side", "pose_front", "pose_back", "pose_crouch", "pose_aim_up", "pose_bot");
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator TheVictoryRunPlaysAFightToItsEnd()
        {
            yield return RunMode("victory");
            AssertExit(0);
            Assert.That(Logged(@"^victory run: player_hp=-?[0-9]+ bot_hp=-?[0-9]+ t=[0-9]+\.[0-9]$"), Is.True, at.OutputText);
            AssertShots("v1_fight", "v2_end", "v3_results");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ThePerfRunReportsTwoRoundsAndTheLobby()
        {
            yield return RunMode("perf");
            AssertExit(0);
            string log = at.OutputText;
            foreach (int r in new[] { 0, 1 })
                Assert.That(Logged("^PERF round " + r + @" \{""nodes"":[0-9.]+,""objects"":[0-9.]+,""orphans"":[0-9.]+,""static_mem_mb"":[0-9.]+,"
                    + @"""worst"":\{""draw_calls"":[0-9]+,""objects"":[0-9]+,""primitives"":[0-9]+\}\}$"), Is.True, log);
            Assert.That(at.LogLines.Last(), Does.Match("^PERF lobby nodes=[0-9]+ orphans=[0-9]+$"), log);
        }
    }
}
