// The qa lane (STEP 1): tests/autotest_fixture.gd (pin 5263ab4). A test that fails on purpose, for the harness's own
// check (tools/qa/run_checks.sh step "harness"; here AutoTourHarnessTests): the harness must never pass a run that a
// SCRIPT ERROR stopped. LW_FIXTURE picks how:
//   stop    a SCRIPT ERROR in Run() itself after its first wait (as a tour's): Run() stops there; the harness exits
//           EXIT_STOPPED with a FAIL line for each;
//   helper  a helper of Run() stops on a SCRIPT ERROR, Run() goes on to its end with no failed check: the harness
//           exits 1 with a FAIL line for the error;
//   pass    no SCRIPT ERROR, only a push_error() and a push_warning() (engine messages): exit 0.
// No real check; the unit side: AutoTourUnitTests. (A SCRIPT ERROR here is a C# exception out of the tour's code:
// a null has no ToString(), as GDScript's Nil has no call().)
using System;
using System.Collections;

namespace WolfArena.Tour.Tests
{
    [GodotScript("res://tests/autotest_fixture.gd")]
    public sealed class AutotestFixture : ScriptTour
    {
        public override IEnumerator Run(AutoTour at)
        {
            string how = Environment.GetEnvironmentVariable("LW_FIXTURE") ?? "";
            yield return at.Wait(0.1);
            if (how == "stop")
            {
                at.Print("fixture: run() stops on purpose on the next line");
                object nothing = null;
                at.Print(nothing.ToString());        // a SCRIPT ERROR: Run() stops here
                at.Print("fixture: run() went on (never printed)");
                yield return Gave(0);
            }
            else if (how == "helper")
            {
                yield return StopsHalfWay(at);
                at.Print("fixture: run() reached its end after its helper stopped");
                yield return Gave(0);
            }
            else
            {
                at.PushError("autotest fixture: a push_error() does not fail a run");
                at.PushWarning("autotest fixture: nor does a push_warning()");
                yield return Gave(0);
            }
        }

        IEnumerator StopsHalfWay(AutoTour at)
        {
            yield return at.Wait(0.1);
            at.Print("fixture: the helper stops on purpose on the next line");
            object nothing = null;
            at.Print(nothing.ToString());            // a SCRIPT ERROR: this helper stops here, Run() goes on
            at.Print("fixture: the helper went on (never printed)");
        }
    }
}
