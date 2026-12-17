// The qa lane (STEP 1): tools/qa/run_checks.sh's step "harness" (scripts/autotest.gd on tests/autotest_fixture.gd,
// pin f469903): the harness every script test trusts, run end to end as a script test runs (the app started as an
// automated run, its boot, then the fixture under the harness's verdict). A run that a SCRIPT ERROR stops before its
// end exits 101, one whose helper stops exits 1, each with its FAIL lines; a push_error() alone fails nothing. And
// _run_script's refusals: a script outside res://tests/ and one with no port exit 2, as a mode with no run does.
// The port's own: a run that stops with the outfits' bodies off puts them back (BodiesOffTour; Godot's switch ends
// with the process each script test has to itself).
// PlayMode (the app's scenes). The harness's own runs: AutoTourRunsTests.
// The unit side: AutoTourUnitTests.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine.TestTools;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public class AutoTourHarnessTests
    {
        const string Fixture = "res://tests/autotest_fixture.gd";
        const string FixtureFile = "Assets/WolfArena/Tests/Tour/AutotestFixture.cs";
        const int RunMs = 120000;                    // run_checks.sh: timeout 120 for each

        AutoTour at;
        string fixtureWas;
        string shots;

        [SetUp]
        public void Prepare()
        {
            fixtureWas = Environment.GetEnvironmentVariable("LW_FIXTURE");
            shots = Path.Combine(Path.GetTempPath(), "wolfarena-autotour-shots-" + Guid.NewGuid().ToString("N"));
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (at != null)
                yield return at.Close();
            at = null;
            CharacterModel.BodiesEnabled = true;     // (a failed TheBodiesAreBackAfterARunThatStoppedWithThemOff)
            Environment.SetEnvironmentVariable("LW_FIXTURE", fixtureWas);
            if (Directory.Exists(shots))
                Directory.Delete(shots, true);
        }

        IEnumerator RunScript(string path, string fixture = null)
        {
            Environment.SetEnvironmentVariable("LW_FIXTURE", fixture);
            at = new AutoTour(AutoTour.SCRIPT_PREFIX + path, shots);
            yield return at.Run();
        }

        bool Printed(string pattern) => at.Output.Any(l => Regex.IsMatch(l, pattern));

        [UnityTest, Timeout(RunMs)]
        public IEnumerator ARunThatAScriptErrorStopsBeforeItsEndExits101()
        {
            yield return RunScript(Fixture, "stop");
            string log = at.OutputText;
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.EXIT_STOPPED), log);
            Assert.That(Printed("^FAIL  " + Regex.Escape(Fixture) + @" ran to its end \(a SCRIPT ERROR stopped its run\(\) at line [0-9]+\)$"), Is.True, log);
            Assert.That(Printed("^FAIL  SCRIPT ERROR at " + Regex.Escape(FixtureFile) + ":[0-9]+ in Run: NullReferenceException: "), Is.True, log);
            Assert.That(Printed("^fixture: run\\(\\) stops on purpose on the next line$"), Is.True, log);
            Assert.That(Printed("went on"), Is.False, log);
            Assert.That(at.Tour, Is.InstanceOf<AutotestFixture>());
            Assert.That(at.LogLines.Last(), Does.Match("^" + Regex.Escape(Fixture)
                + @": exit 101 \(run\(\) gave 0 when a script error stopped it at line [0-9]+, [0-9]+ script errors?\)$"), log);
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator ARunWhoseHelperStopsExits1()
        {
            yield return RunScript(Fixture, "helper");
            string log = at.OutputText;
            Assert.That(at.ExitCode, Is.EqualTo(1), log);
            Assert.That(Printed("^FAIL  SCRIPT ERROR at " + Regex.Escape(FixtureFile) + ":[0-9]+ in StopsHalfWay: NullReferenceException: "), Is.True, log);
            Assert.That(Printed("reached its end"), Is.True, log);
            Assert.That(Printed("^FAIL  " + Regex.Escape(Fixture) + " ran to its end"), Is.False, log);
            Assert.That(Printed("went on"), Is.False, log);
            Assert.That(at.LogLines.Last(), Does.Match("^" + Regex.Escape(Fixture) + @": exit 1 \(run\(\) gave 0, [0-9]+ script errors?\)$"), log);
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator APushErrorAloneFailsNothing()
        {
            yield return RunScript(Fixture, "pass");
            string log = at.OutputText;
            Assert.That(at.ExitCode, Is.EqualTo(0), log);
            Assert.That(Printed("^FAIL"), Is.False, log);
            Assert.That(at.LogLines.Last(), Is.EqualTo(Fixture + ": exit 0 (run() gave 0, no script error)"), log);
            Assert.That(at.LogLines.First(), Is.EqualTo("autotest mode=script:" + Fixture + " shots=" + shots), log);
            Assert.That(Directory.Exists(shots), Is.True, "the shots folder is made");
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator AScriptOutsideTheTestsIsRefused()
        {
            yield return RunScript("res://tests/../scripts/game.gd");
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.EXIT_CANNOT_RUN), at.OutputText);
            Assert.That(at.LogLines.Last(), Is.EqualTo("refusing script outside res://tests/: res://tests/../scripts/game.gd"));
            Assert.That(at.Tour, Is.Null);
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator AScriptWithNoPortCannotLoad()
        {
            yield return RunScript("res://tests/no_such_test.gd");
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.EXIT_CANNOT_RUN), at.OutputText);
            Assert.That(at.LogLines.Last(), Is.EqualTo("cannot load res://tests/no_such_test.gd"));
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator AModeWithNoRunSaysSoAndExits2()
        {
            // (the port's own line: Godot's harness waits for ever on a mode it has no run for)
            Environment.SetEnvironmentVariable("LW_FIXTURE", null);
            at = new AutoTour("no_such_mode", shots);
            yield return at.Run();
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.EXIT_CANNOT_RUN), at.OutputText);
            Assert.That(at.LogLines.Last(), Is.EqualTo(
                "autotest mode=no_such_mode: no such run (screens, sim, death, pose, victory, perf, aim or script:res://tests/<name>.gd)"));
        }

        [UnityTest, Timeout(RunMs)]
        public IEnumerator TheBodiesAreBackAfterARunThatStoppedWithThemOff()
        {
            Assert.That(CharacterModel.BodiesEnabled, Is.True, "the bodies on before the run");
            yield return RunScript(BodiesOffTour.Script);
            Assert.That(at.ExitCode, Is.EqualTo(AutoTour.EXIT_STOPPED), at.OutputText);
            Assert.That(at.Tour, Is.InstanceOf<BodiesOffTour>());
            Assert.That(CharacterModel.BodiesEnabled, Is.True, "the run's end puts the bodies back");
            Assert.That(CharacterModel.BodyOf(CharacterBundles.LEGENDARY_ID), Is.EqualTo("hero_75"), "NIGHT ALPHA's body");
        }
    }

    /// <summary>A tour for the harness's test (the port's own): the outfits' bodies off, as PerfBodies turns them off
    /// for TODAY's outfits, then a SCRIPT ERROR stops it, as a missing lane stops PerfBodies before it turns them on.</summary>
    [GodotScript(Script)]
    public sealed class BodiesOffTour : ScriptTour
    {
        public const string Script = "res://tests/autotour_bodies_off.gd";

        public override IEnumerator Run(AutoTour at)
        {
            yield return at.Wait(0.1);
            MatchGaps.SetBodiesEnabled(false);
            object nothing = null;
            at.Print(nothing.ToString());            // a SCRIPT ERROR: Run() stops here, the bodies off
            MatchGaps.SetBodiesEnabled(true);
            yield return Gave(0);
        }
    }
}
