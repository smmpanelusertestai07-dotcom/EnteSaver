// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchOwnFighterTests.cs. MatchOwnFighter call by call
// (design/MATCH_SERVER.txt PREDICTION AND RECONCILIATION, lane/matchsrv at 82a7b5c: "a small difference is smoothed out on
// screen over 100 ms; a large one (over 2 m, or 'moved by the room') is a cut"): nothing before the first YOUR STATE and
// that one a cut; a small difference smoothed out evenly over 100 ms from where the screen was; a correction in the
// middle of one starting from what the screen shows; the same truth in the middle of one no correction (it runs on to
// its end); over 2 m a cut (2 m itself smoothed); moved by the room a cut however small; a new socket's first YOUR STATE
// a cut; Reset; nothing allocated.
using System;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchOwnFighterTests
    {
        const double Eps = 1e-12;

        static object sink;

        static MatchSelf At(double x, double y, double z, uint tick = 0, bool moved = false) => new MatchSelf
        {
            Tick = tick,
            X = x,
            Y = y,
            Z = z,
            Flags = MeFlags.Alive | MeFlags.OnFloor,
            Hp = 200,
            Extra = moved ? MeFlags.ExtraMovedByRoom : (byte)0,
        };

        static void Shown(MatchOwnFighter f, double x, double y, double z, string what)
        {
            Assert.That(f.X, Is.EqualTo(x).Within(Eps), what + ": x");
            Assert.That(f.Y, Is.EqualTo(y).Within(Eps), what + ": y");
            Assert.That(f.Z, Is.EqualTo(z).Within(Eps), what + ": z");
        }

        [Test]
        public void NothingIsShownBeforeTheFirstYourStateAndThatOneIsACut()
        {
            var f = new MatchOwnFighter();
            f.Advance(0);
            Assert.That(f.Has, Is.False);
            Shown(f, 0, 0, 0, "nothing yet");
            Assert.That(f.OffsetNow, Is.EqualTo(0));
            f.OnSnapshot(At(5, 1, -3, 40), 100);
            Assert.That(f.Has, Is.True);
            Assert.That(f.Me.Tick, Is.EqualTo(40u), "the room's YOUR STATE kept as it came");
            Assert.That(f.Me.Hp, Is.EqualTo(200));
            Shown(f, 5, 1, -3, "the first YOUR STATE: at once");
            Assert.That(f.TruthX, Is.EqualTo(5));
            Assert.That(f.TruthY, Is.EqualTo(1));
            Assert.That(f.TruthZ, Is.EqualTo(-3));
            Assert.That(f.Cuts, Is.EqualTo(1));
            Assert.That(f.Corrections, Is.EqualTo(0));
            Assert.That(f.OffsetNow, Is.EqualTo(0));
        }

        [Test]
        public void ASmallDifferenceIsSmoothedOutEvenlyOver100MsFromWhereTheScreenWas()
        {
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnSnapshot(At(1, 0.5, 0), 1000);
            Shown(f, 0, 0, 0, "the screen does not jump");
            Assert.That(f.TruthX, Is.EqualTo(1));
            Assert.That(f.OffsetNow, Is.EqualTo(Math.Sqrt(1.25)).Within(Eps));
            f.Advance(1025);
            Shown(f, 0.25, 0.125, 0, "a quarter of the way after 25 ms");
            f.Advance(1050);
            Shown(f, 0.5, 0.25, 0, "half way after 50 ms");
            f.Advance(1090);
            Shown(f, 0.9, 0.45, 0, "after 90 ms");
            f.Advance(1100);
            Shown(f, 1, 0.5, 0, "there after 100 ms");
            Assert.That(f.OffsetNow, Is.EqualTo(0));
            f.Advance(5000);
            Shown(f, 1, 0.5, 0, "and it stays");
            Assert.That(f.Corrections, Is.EqualTo(1));
            Assert.That(f.Cuts, Is.EqualTo(1));
            Assert.That(f.LargestSmoothed, Is.EqualTo(Math.Sqrt(1.25)).Within(Eps));
            // the same YOUR STATE again: no difference, nothing to smooth
            f.OnSnapshot(At(1, 0.5, 0), 5100);
            Shown(f, 1, 0.5, 0, "no difference");
            Assert.That(f.Corrections, Is.EqualTo(1));
        }

        [Test]
        public void ACorrectionInTheMiddleOfOneStartsFromWhatTheScreenShows()
        {
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnSnapshot(At(1, 0, 0), 1000);
            f.Advance(1050);
            Shown(f, 0.5, 0, 0, "half way");
            f.OnSnapshot(At(1.2, 0, 0), 1050);
            Shown(f, 0.5, 0, 0, "the new truth moves nothing on the screen at once");
            Assert.That(f.OffsetNow, Is.EqualTo(0.7).Within(Eps));
            f.Advance(1100);
            Shown(f, 0.85, 0, 0, "half of the new difference after 50 ms");
            f.Advance(1150);
            Shown(f, 1.2, 0, 0, "there 100 ms after the last correction");
            Assert.That(f.Corrections, Is.EqualTo(2));
        }

        [Test]
        public void TheSameTruthInTheMiddleOfASmoothingIsNoCorrectionTheSmoothingRunsOnToItsEnd()
        {
            // (a fighter that stopped: every snapshot after it says the same YOUR STATE; were each a new 100 ms from what
            // the screen shows, the drawing would only creep up on the truth, a third less behind on each snapshot)
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnSnapshot(At(1, 0, 0), 1000);
            f.OnSnapshot(At(1, 0, 0), 1033);
            f.OnSnapshot(At(1, 0, 0), 1067);
            Shown(f, 0.67, 0, 0, "on its way as if no snapshot had come");
            Assert.That(f.Corrections, Is.EqualTo(1), "the same truth: nothing new to smooth");
            f.Advance(1100);
            Shown(f, 1, 0, 0, "there 100 ms after the correction");
            Assert.That(f.X, Is.EqualTo(1.0), "exactly");
            Assert.That(f.OffsetNow, Is.EqualTo(0.0));
            f.OnSnapshot(At(1, 0, 0), 1133);
            Assert.That(f.X, Is.EqualTo(1.0));
            Assert.That(f.Corrections, Is.EqualTo(1));
            Assert.That(f.Cuts, Is.EqualTo(1));
        }

        [Test]
        public void OverTwoMetresIsACutTwoMetresIsSmoothed()
        {
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnSnapshot(At(2, 0, 0), 100);
            Shown(f, 0, 0, 0, "2 m: smoothed");
            Assert.That(f.Corrections, Is.EqualTo(1));
            f.Advance(300);
            Shown(f, 2, 0, 0, "settled");
            f.OnSnapshot(At(2, 0, 2.000001), 400);
            Shown(f, 2, 0, 2.000001, "just over 2 m: a cut, at once");
            Assert.That(f.Cuts, Is.EqualTo(2));
            f.OnSnapshot(At(2, -2.5, 2.000001), 500);
            Shown(f, 2, -2.5, 2.000001, "a fall of 2.5 m: a cut");
            Assert.That(f.Cuts, Is.EqualTo(3));
            Assert.That(f.Corrections, Is.EqualTo(1));
            Assert.That(f.MovedByRoom, Is.EqualTo(0));
            // a cut in the middle of a smoothing ends it
            f.OnSnapshot(At(2.5, -2.5, 2.000001), 600);
            f.OnSnapshot(At(10, -2.5, 2.000001), 620);
            Shown(f, 10, -2.5, 2.000001, "cut");
            f.Advance(650);
            Shown(f, 10, -2.5, 2.000001, "nothing left of the smoothing before");
            Assert.That(f.OffsetNow, Is.EqualTo(0));
            // a YOUR STATE the room could not have sent (no number) is a cut, never a smoothing toward nothing
            f.OnSnapshot(At(double.NaN, 0, 0), 700);
            Assert.That(f.Cuts, Is.EqualTo(5));
        }

        [Test]
        public void MovedByTheRoomIsACutHoweverSmall()
        {
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnSnapshot(At(0.1, 0, 0, moved: true), 100);
            Shown(f, 0.1, 0, 0, "a new round's spawn 10 cm away: at once");
            Assert.That(f.MovedByRoom, Is.EqualTo(1));
            Assert.That(f.Cuts, Is.EqualTo(2));
            Assert.That(f.Corrections, Is.EqualTo(0));
            Assert.That(f.Me.MovedByRoom, Is.True);
            f.OnSnapshot(At(0.2, 0, 0), 133);
            Shown(f, 0.1, 0, 0, "the next one smoothed again");
            Assert.That(f.Corrections, Is.EqualTo(1));
        }

        [Test]
        public void ANewSocketsFirstYourStateIsACut()
        {
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnWelcome();
            Assert.That(f.Has, Is.False, "nothing of the socket before counts as where the screen goes from");
            f.OnSnapshot(At(0.5, 0, 0, 900), 3000);
            Shown(f, 0.5, 0, 0, "the reconnect's first YOUR STATE: at once");
            Assert.That(f.Cuts, Is.EqualTo(2));
            Assert.That(f.Corrections, Is.EqualTo(0));
            Assert.That(f.Me.Tick, Is.EqualTo(900u));
        }

        [Test]
        public void ResetForgetsTheMatch()
        {
            var f = new MatchOwnFighter();
            f.OnSnapshot(At(0, 0, 0), 0);
            f.OnSnapshot(At(1, 0, 0), 100);
            f.OnSnapshot(At(9, 0, 0, moved: true), 200);
            f.Reset();
            Assert.That(f.Has, Is.False);
            Shown(f, 0, 0, 0, "reset");
            Assert.That(f.TruthX, Is.EqualTo(0));
            Assert.That(f.OffsetNow, Is.EqualTo(0));
            Assert.That(f.Corrections + f.Cuts + f.MovedByRoom, Is.EqualTo(0));
            Assert.That(f.LargestSmoothed, Is.EqualTo(0));
            Assert.That(f.Me.Tick, Is.EqualTo(0u));
            f.OnSnapshot(At(3, 0, 0), 300);
            Shown(f, 3, 0, 0, "the next match's first YOUR STATE: a cut");
        }

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocated()
        {
            var f = new MatchOwnFighter();
            double now = 0;
            int frame = 0;
            Action one = () =>
            {
                frame++;
                now += 1000.0 / 60;
                if (frame % 2 == 0) f.OnSnapshot(At(frame * 0.07, 0, (frame % 300 == 0) ? 5 : 0, (uint)frame, frame % 600 == 0), now);
                f.Advance(now);
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(one, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOthersTests).
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture)
                    + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                one();
                Assert.That(() => { for (int i = 0; i < 10000; i++) one(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(CultureInfo.InvariantCulture) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(f.Corrections, Is.GreaterThan(1000));
            Assert.That(f.Cuts, Is.GreaterThan(10));
        }
    }
}
