// The qa lane (STEP 4): the FLOW SOAK end to end (tests/flow_soak.gd, pin 6882252: FlowSoak.cs), run as a script test
// runs: tools/qa/run_checks.sh's step soak (LW_ROUNDS=4 under run_checks.sh's LW_ROUNDS_TO_WIN=1, headless: exit 0, a
// line for each round with the lobby's counts, no FAIL line, "FLOW SOAK DONE bad=0", and its last scan: no SCRIPT ERROR
// in the log). One round to win matters: the time-out round's fighters cannot be hurt, so its rounds are drawn, and a
// first-to-5 match of drawn 110 s rounds outlasts the soak's 200 s wait for the results. PlayMode (the app's scenes);
// it passes once the lanes the soak needs are in (combat: the kill and the invulnerable fighters,
// Tests/Tour/TourGaps.cs; the lobby to go back to: [Category] Needs.*). The unit side: FlowSoakRulesTests.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace WolfArena.Tour.Tests
{
    public class FlowSoakTests
    {
        const string Soak = "res://tests/flow_soak.gd";
        const int SoakMs = 1800000;                  // (four matches, the time-out's at 4 times the game's speed)

        AutoTour at;
        string shots;
        string roundsWere;
        string roundsToWinWere;

        [SetUp]
        public void Prepare()
        {
            roundsWere = Environment.GetEnvironmentVariable("LW_ROUNDS");
            roundsToWinWere = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN");
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            Environment.SetEnvironmentVariable("LW_ROUNDS", roundsWere);
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", roundsToWinWere);
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        /// <summary>run_checks.sh's step soak.</summary>
        [Category(Needs.Integration), Category(Needs.Arena)]
        [UnityTest, Timeout(SoakMs)]
        public IEnumerator FourMatchesInOneProcessLeakNothing()
        {
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "1");     // (run_checks.sh: every step, one-round matches)
            Environment.SetEnvironmentVariable("LW_ROUNDS", "4");
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + Soak, shots);
            yield return at.Run();
            string log = at.OutputText;
            Assert.That(at.ExitCode, Is.EqualTo(0), Soak + " exited " + at.ExitCode + ":\n" + log);
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
            Assert.That(at.Tour, Is.InstanceOf<FlowSoak>());
            string[] kinds = { "bot killed", "player killed", "time-out", "bot killed" };
            for (int i = 0; i < kinds.Length; i++)
                Assert.That(at.LogLines.Count(l => Regex.IsMatch(l, "^round " + i + " \\(" + kinds[i]
                    + @"\): nodes=[0-9]+ objects=[0-9]+ resources=[0-9]+ orphans=0 static_mem=[0-9]+\.[0-9] MB$")), Is.EqualTo(1), log);
            Assert.That(at.LogLines.Any(l => l.StartsWith("FAIL ", StringComparison.Ordinal)), Is.False, log);
            // the soak's last line, then the harness's own for a script test
            Assert.That(at.LogLines.Count, Is.GreaterThanOrEqualTo(2), log);
            Assert.That(at.LogLines[at.LogLines.Count - 2], Is.EqualTo("FLOW SOAK DONE bad=0"), log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(Soak + ": exit 0 (run() gave 0, no script error)"), log);
            Assert.That(Time.timeScale, Is.EqualTo(1f), "the soak puts the game's speed back");
        }

        /// <summary>Monitors' orphan nodes in Unity: as many more GameObjects outside the scenes on the screen as at the
        /// mark (a lasting one and its child count, one put in the place of another is none more, a scene's own never).</summary>
        [UnityTest]
        public IEnumerator AnObjectAMatchLeavesOutsideTheScenesIsAnOrphan()
        {
            Monitors.MarkOrphans();
            Assert.That(Monitors.OrphanCount(), Is.EqualTo(0), "none more than at the mark");
            var own = new GameObject("FlowSoakTests: the scene's own");
            var kept = new GameObject("FlowSoakTests: kept");
            try
            {
                UnityEngine.Object.DontDestroyOnLoad(kept);
                var child = new GameObject("FlowSoakTests: kept's child");
                child.transform.SetParent(kept.transform, false);
                Assert.That(Monitors.OrphanCount(), Is.EqualTo(2), "a lasting object and its child, not the scene's own");
                UnityEngine.Object.DestroyImmediate(child);
                new GameObject("FlowSoakTests: in its place").transform.SetParent(kept.transform, false);
                Assert.That(Monitors.OrphanCount(), Is.EqualTo(2), "one in the place of another is none more");
                UnityEngine.Object.DestroyImmediate(kept);
                Assert.That(Monitors.OrphanCount(), Is.EqualTo(0), "gone with what it held");
                Monitors.MarkOrphans();
            }
            finally
            {
                if (kept != null)
                    UnityEngine.Object.DestroyImmediate(kept);
                UnityEngine.Object.DestroyImmediate(own);
            }
            yield return null;
        }

        /// <summary>Monitors' static memory holds the managed heap (a C# object kept alive is the likeliest leak).</summary>
        [Test]
        public void TheStaticMemoryHoldsTheManagedHeap()
        {
            const long Held = 64L * 1048576;
            long before = Monitors.StaticMemory();
            var block = new byte[Held];
            block[block.Length - 1] = 1;
            long with = Monitors.StaticMemory();
            GC.KeepAlive(block);
            Assert.That(with - before, Is.GreaterThanOrEqualTo(Held - 4L * 1048576), "a 64 MiB array held");
        }
    }
}
