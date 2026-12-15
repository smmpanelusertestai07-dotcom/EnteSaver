// The qa lane (STEP 1): the automated runs' entry, Godot's `godot --path . -- --autotest=MODE --shots=DIR`
// (game.gd reads both; tools/qa/capture.sh and run_checks.sh start the runs so). Here the same MODE and DIR come in
// LW_AUTOTEST and LW_SHOTS, and uwrun runs the test, e.g.
//   LW_AUTOTEST=script:res://tests/autotest_fixture.gd LW_FIXTURE=pass \
//     uwrun test <worktree> playmode WolfArena.Tour.Tests.AutoTourEntry
// (a script's own variables, as LW_FIXTURE, pass through as they do to Godot; Godot's --fixed-fps N is LW_FIXED_FPS=N:
// AutoTour.FixedFps, e.g. LW_FIXED_FPS=60 for tests/aim_lab.gd, as run_checks.sh and tools/qa/aim_lab.sh run it; the
// lab gun by gun, aim_lab.sh's way: AimLabTests.EveryGunInItsOwnRun). The exit code is the test's verdict:
// it passes when the run exits 0 (get_tree().quit(0)) and, for the harness's own runs, when no SCRIPT ERROR came
// (run_checks.sh's last scan; a script test's verdict counts them itself). Without LW_AUTOTEST it is skipped with a
// line. uwrun test runs the Editor without graphics: Shot() takes no picture there (Godot's headless runs neither).
using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class AutoTourEntry
    {
        /// <summary>A long run's limit (a tour, a soak): the uwrun test's own time limit is the real one.</summary>
        const int RunMs = 40 * 60 * 1000;

        /// <summary>LW_FIXED_FPS: Godot's --fixed-fps (a whole number of frames a second; 0, none or not a number: the
        /// wall clock's frames, as a Godot run without the option).</summary>
        static int FixedFps()
        {
            string fps = Environment.GetEnvironmentVariable("LW_FIXED_FPS");
            if (string.IsNullOrEmpty(fps) || !GStr.IsValidInt(fps))
                return 0;
            long n = GStr.ToInt(fps);
            return n > 0 && n <= 1000 ? (int)n : 0;
        }

        AutoTour at;

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator Autotest()
        {
            string mode = Environment.GetEnvironmentVariable("LW_AUTOTEST");
            if (string.IsNullOrEmpty(mode))
                Assert.Ignore("no automated run asked: LW_AUTOTEST=<mode> (and LW_SHOTS=<dir>), as Godot's --autotest= and --shots=");
            at = new AutoTour(mode, Environment.GetEnvironmentVariable("LW_SHOTS")) { FixedFps = FixedFps() };
            yield return at.Run();
            Assert.That(at.ExitCode, Is.EqualTo(0), "autotest " + mode + " exited " + at.ExitCode + ":\n" + at.OutputText);
            if (!mode.StartsWith(AutoTour.SCRIPT_PREFIX, StringComparison.Ordinal))
                Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
        }
    }
}
