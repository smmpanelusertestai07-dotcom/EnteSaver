// The LAN duel's opponent, tests only: where the other phone has its fighter now (NetSmoother.Ahead: net_smoother.gd
// ahead) and the trip its states are taken to take (NetSmoother.AheadTripFor: arena.gd ahead_trip_for) against
// Goldens/Duel/ahead.json (Goldens/Duel/make_opponent.gd runs both), bit for bit, and by hand.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using static WolfArena.Core.Rules.Tests.DuelGolden;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class AheadGoldenTests
    {
        static GDict Ahead => OpponentGolden.Load("ahead.json");

        static bool Same(double a, double b) =>
            System.BitConverter.DoubleToInt64Bits(a) == System.BitConverter.DoubleToInt64Bits(b);

        [Test]
        public void TheConstantsAreTheGames()
        {
            GDict c = Obj(Ahead["constants"]);
            Assert.That(D(c["AHEAD_MARGIN_MS"]), Is.EqualTo(NetSmoother.AHEAD_MARGIN_MS));
            Assert.That(D(c["AHEAD_MAX_MS"]), Is.EqualTo(NetSmoother.AHEAD_MAX_MS));
            Assert.That(D(c["AHEAD_SPEED"]), Is.EqualTo(NetSmoother.AHEAD_SPEED));
            Assert.That(D(c["AHEAD_TRIP_S"]), Is.EqualTo(NetSmoother.AHEAD_TRIP_S));
            Assert.That(D(c["AHEAD_TRIP_MAX_S"]), Is.EqualTo(NetSmoother.AHEAD_TRIP_MAX_S));
        }

        [Test]
        public void TheTripIsTheGames()
        {
            var bad = new List<string>();
            List<object> rows = List(Ahead["ahead_trip_for"]);
            foreach (object r in rows)
            {
                List<object> row = List(r);
                double got = NetSmoother.AheadTripFor(L(row[0]), L(row[1])), want = D(row[2]);
                if (!Same(got, want))
                    bad.Add("ahead_trip_for(" + GStr.Num(L(row[0])) + ", " + GStr.Num(L(row[1])) + ") = " + Bits(got) + ", Godot " + Bits(want));
            }
            Assert.That(rows.Count, Is.GreaterThan(150));
            Assert.That(bad, Is.Empty, string.Join("\n", bad));
        }

        [TestCase("steady")]
        [TestCase("late")]
        [TestCase("bunched")]
        [TestCase("lost")]
        [TestCase("doubled")]
        [TestCase("fast")]
        [TestCase("old")]
        [TestCase("back")]
        [TestCase("one")]
        public void WhereItsPhoneHasItNowIsTheGames(string program)
        {
            var bad = new List<string>();
            var sm = new NetSmoother();
            int op = 0, asked = 0, still = 0, moving = 0;
            foreach (object o in List(Obj(Ahead["programs"])[program]))
            {
                List<object> row = List(o);
                if ((string)row[0] == "push")
                {
                    if (program == "one" && op > 0 && D(row[5]) == 200.0 && asked > 20)
                        sm = new NetSmoother();         // (its second part: the state alone in a new smoother)
                    sm.Push(new GVec3(F(row[1]), F(row[2]), F(row[3])), 0.0, 0.0, D(row[4]), D(row[5]));
                    op++;
                    continue;
                }
                double now = D(row[1]);
                bool drawn = sm.Sample(now, out NetPose pose);
                bool got = sm.Ahead(now, D(row[2]), out NetAhead ahead);
                string at = program + " op " + GStr.Num(op) + " (at " + GStr.Num(now) + "): ";
                if (sm.Size != (int)L(row[3]))
                    bad.Add(at + "size " + GStr.Num(sm.Size) + ", Godot " + GStr.Num(L(row[3])));
                if (drawn != (row[4] != null) || got != (row[5] != null))
                    bad.Add(at + "drawn " + drawn + ", ahead " + got + ", Godot " + (row[4] != null) + ", " + (row[5] != null));
                if (drawn && row[4] != null)
                {
                    List<object> want = List(row[4]);
                    Compare(bad, at + "drawn", new double[] { pose.Pos.x, pose.Pos.y, pose.Pos.z }, want);
                }
                if (got && row[5] != null)
                {
                    List<object> want = List(row[5]);
                    Compare(bad, at + "ahead", new double[] { ahead.Pos.x, ahead.Pos.y, ahead.Pos.z, ahead.Vel.x, ahead.Vel.y, ahead.Vel.z,
                        ahead.Age }, want);
                    if (ahead.Vel == GVec3.ZERO)
                        still++;
                    else
                        moving++;
                }
                asked++;
                op++;
            }
            Assert.That(asked, Is.GreaterThan(20));
            if (program != "bunched")                       // (its first three states come at once)
                Assert.That(still, Is.GreaterThan(0), "a first state alone has no movement");
            if (program != "one")
                Assert.That(moving, Is.GreaterThan(10));
            Assert.That(bad, Is.Empty, string.Join("\n", bad.Count > 40 ? bad.GetRange(0, 40) : bad));
        }

        static void Compare(List<string> bad, string what, double[] mine, List<object> want)
        {
            Assert.That(want.Count, Is.EqualTo(mine.Length), what);
            for (int k = 0; k < mine.Length; k++)
                if (!Same(mine[k], D(want[k])))
                    bad.Add(what + "[" + GStr.Num(k) + "] " + Bits(mine[k]) + ", Godot " + Bits(D(want[k])));
        }
    }

    public sealed class AheadTests
    {
        [Test]
        public void ItIsTheNewestStateCarriedOnForItsAgeTheTripAndTheMargin()
        {
            var sm = new NetSmoother();
            Assert.That(sm.Ahead(100.0, 50.0, out _), Is.False, "nothing before the first state");
            sm.Push(new GVec3(1f, 0f, 0f), 0, 0, 1000.0, 5000.0);
            Assert.That(sm.Ahead(5000.0, 0.0, out NetAhead a), Is.True);
            Assert.That(a.Pos, Is.EqualTo(new GVec3(1f, 0f, 0f)));
            Assert.That(a.Vel, Is.EqualTo(GVec3.ZERO), "one state: no movement known");
            Assert.That(a.Age, Is.EqualTo(0.25).Within(1e-12), "the margin alone: asked as it came, no trip");
            sm.Push(new GVec3(1.2f, 0.5f, 0f), 0, 0, 1050.0, 5050.0);
            sm.Ahead(5070.0, 30.0, out a);
            Assert.That(a.Pos, Is.EqualTo(new GVec3(1.2f, 0.5f, 0f)), "the newest state's own place");
            Assert.That(a.Vel.x, Is.EqualTo(4.0).Within(1e-4));
            Assert.That(a.Vel.y, Is.EqualTo(0f), "flat: a jump is not carried up");
            Assert.That(a.Age, Is.EqualTo(0.3).Within(1e-12), "20 ms old, 30 ms on the way, 250 ms to be safe");
            sm.Ahead(9000.0, 1000.0, out a);
            Assert.That(a.Age, Is.EqualTo(NetSmoother.AHEAD_MAX_MS / 1000.0), "a silent phone's fighter is not carried on for ever");
        }

        [Test]
        public void TheTripIsHalfTheRoundTripAndErrsLongUntilItIsMeasured()
        {
            Assert.That(NetSmoother.AheadTripFor(40, -1), Is.EqualTo(0.02));
            Assert.That(NetSmoother.AheadTripFor(9000, -1), Is.EqualTo(1.0), "at most a second");
            Assert.That(NetSmoother.AheadTripFor(-1, -1), Is.EqualTo(0.3), "not measured yet (the LAN has no relay)");
            Assert.That(NetSmoother.AheadTripFor(0, 700), Is.EqualTo(0.7), "this phone's own to the relay when it is longer");
        }

        [Test]
        public void AskingAllocatesNothing()
        {
            var sm = new NetSmoother();
            double now = 0.0;
            Allocations.AssertNone("NetSmoother.Ahead", () =>
            {
                now += 50.0;
                sm.Push(new GVec3((float)now * 0.001f, 0f, 0f), 0, 0, now, now + 20.0);
                sm.Sample(now + 25.0, out _);
                sm.Ahead(now + 25.0, NetSmoother.AheadTripFor(40, -1) * 1000.0, out _);
            });
        }
    }
}
