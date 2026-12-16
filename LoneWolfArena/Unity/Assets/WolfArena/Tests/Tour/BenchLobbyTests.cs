// The qa lane (STEP 4): the lobby's frame-time bench end to end (tests/bench_lobby.gd, pin d979e41: BenchLobby.cs), run
// as a script test runs: exit 0 (a measure, no check) and its one line, printed as it is: the BENCH line with the options
// it was given (a few frames here), or "BENCH no lobby" while the app does not boot into a lobby (this base boots into
// the arena: the lobby comes with the lobby lane, TourGaps.Lobby). The frame cap and v-sync are as they were after it.
// PlayMode (the app's scenes). The unit side: BenchLobbyRulesTests (in FlowSoakRulesTests.cs).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace WolfArena.Tour.Tests
{
    public class BenchLobbyTests
    {
        const string Bench = "res://tests/bench_lobby.gd";

        static readonly string[] Options = { "LW_BENCH_BUNDLE", "LW_BENCH_GRAPHICS", "LW_BENCH_WARM", "LW_BENCH_FRAMES" };

        readonly Dictionary<string, string> optionsWere = new Dictionary<string, string>();
        AutoTour at;
        string shots;
        int capWas;
        int vSyncWas;

        [SetUp]
        public void Prepare()
        {
            foreach (string key in Options)
            {
                optionsWere[key] = Environment.GetEnvironmentVariable(key);
                Environment.SetEnvironmentVariable(key, null);
            }
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
            capWas = Application.targetFrameRate;
            vSyncWas = QualitySettings.vSyncCount;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            Application.targetFrameRate = capWas;
            QualitySettings.vSyncCount = vSyncWas;
            foreach (KeyValuePair<string, string> kv in optionsWere)
                Environment.SetEnvironmentVariable(kv.Key, kv.Value);
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TheBenchPrintsItsOneLine()
        {
            Environment.SetEnvironmentVariable("LW_BENCH_WARM", "0.5");
            Environment.SetEnvironmentVariable("LW_BENCH_FRAMES", "30");
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + Bench, shots);
            yield return at.Run();
            string log = at.OutputText;
            Assert.That(at.ExitCode, Is.EqualTo(0), Bench + " exited " + at.ExitCode + ":\n" + log);
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
            Assert.That(at.Tour, Is.InstanceOf<BenchLobby>());
            var lines = at.Output.Where(l => l.StartsWith("BENCH ", StringComparison.Ordinal)).ToList();
            Assert.That(lines.Count, Is.EqualTo(1), log);
            if (lines[0] != BenchLobbyRules.NO_LOBBY_LINE)
                Assert.That(lines[0], Does.Match(@"^BENCH lobby graphics=0 bundle=" + BenchLobbyRules.DEFAULT_BUNDLE
                    + @" frames=30 median_ms=[0-9]+\.[0-9]{2} p90_ms=[0-9]+\.[0-9]{2} mean_ms=[0-9]+\.[0-9]{2} cpu_ms=[0-9]+\.[0-9]{2}"
                    + @" draw_calls=[0-9]+ primitives=[0-9]+ objects=[0-9]+$"), log);
            Assert.That(Application.targetFrameRate, Is.EqualTo(capWas), "the frame cap as it was");
            Assert.That(QualitySettings.vSyncCount, Is.EqualTo(vSyncWas), "v-sync as it was");
        }
    }
}
