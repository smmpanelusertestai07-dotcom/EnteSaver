// The qa lane (STEP 4): the frame costs of the outfits end to end (tests/perf_bodies.gd, pin f706aaf: PerfBodies.cs), as
// tools/qa/capture.sh plays it (a renderer's run: without one, uwrun test's Editor under -nographics, there is no frame to
// count and the test says so): a SQUAD training match, every set of outfits on LOW, MEDIUM and HIGH, each outfit alone,
// "PERF done: 0 failed" (NEW no dearer than TODAY on LOW and MEDIUM), a picture of each set on each level. PlayMode (the
// app's scenes); it passes once the lanes it needs are in (chars, squad, combat: [Category] Needs.*,
// Tests/Tour/MatchGaps.cs, TourGaps.cs). The bench of the lobby's frame time: BenchLobbyTests. The unit side:
// PerfBodiesRulesTests (in FlowSoakRulesTests.cs).
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace WolfArena.Tour.Tests
{
    public class PerfBodiesTests
    {
        const string Perf = "res://tests/perf_bodies.gd";

        AutoTour at;
        string shots;

        [SetUp]
        public void Prepare()
        {
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        [Category(Needs.Chars), Category(Needs.Squad), Category(Needs.Combat)]
        [UnityTest, Timeout(900000)]
        public IEnumerator TheNewOutfitsCostASquadFrameNoMoreThanTodays()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("perf_bodies counts the frames a renderer draws: run it with one (uwrun shot, as capture.sh)");
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + Perf, shots);
            yield return at.Run();
            string log = at.OutputText;
            Assert.That(at.ExitCode, Is.EqualTo(0), Perf + " exited " + at.ExitCode + ":\n" + log);
            Assert.That(at.Errors.Count(), Is.EqualTo(0), "SCRIPT ERRORs in the run's log:\n" + string.Join("\n", at.Errors.Lines()));
            Assert.That(at.LogLines, Has.Some.EqualTo("ok    a SQUAD training match: 8 fighters (8)"), log);
            foreach (string set in PerfBodiesRules.SET_NAMES)
            {
                Assert.That(at.LogLines, Has.Some.EqualTo("ok    set " + set + ": every fighter wears its outfit"), log);
                for (int g = 0; g < PerfBodiesRules.LEVELS.Count; g++)
                {
                    string tag = PerfBodiesRules.SquadTag(set, g);
                    Assert.That(at.LogLines.Count(l => Regex.IsMatch(l, "^PERF " + tag
                        + @" draw_calls=[0-9]+ primitives=[0-9]+ objects=[0-9]+ texture_mem=[0-9]+\.[0-9] MiB$")), Is.EqualTo(1), log);
                    Assert.That(File.Exists(Path.Combine(shots, PerfBodiesRules.ShotName(set, g) + ".png")), Is.True, tag);
                }
            }
            Assert.That(at.LogLines.Count(l => l.StartsWith("PERF character ", StringComparison.Ordinal)),
                Is.EqualTo(2 * PerfBodiesRules.ALONE.Count), "each outfit alone on LOW and MEDIUM:\n" + log);
            // the run's last line, then the harness's own for a script test
            Assert.That(at.LogLines.Count, Is.GreaterThanOrEqualTo(2), log);
            Assert.That(at.LogLines[at.LogLines.Count - 2], Is.EqualTo("PERF done: 0 failed"), log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(Perf + ": exit 0 (run() gave 0, no script error)"), log);
        }
    }
}
