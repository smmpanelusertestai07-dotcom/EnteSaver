// duelnet lane, tests only: net_smoother.gd (NetSmoother) by hand: the delay, the offset from the quickest packet and
// its relaxing, the carry-on and its caps, an older build's states, a clock that goes back, the ring's size, and no
// allocation per state or frame. The Godot game's own numbers: RemoteGoldenTests.
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class NetSmootherTests
    {
        static GVec3 X(float x) => new GVec3(x, 0f, 0f);

        [Test]
        public void NothingIsDrawnBeforeTheFirstState()
        {
            var sm = new NetSmoother();
            Assert.That(sm.Sample(1000.0, out _), Is.False);
            Assert.That(sm.Offset(), Is.EqualTo(0.0));
            Assert.That(sm.Size, Is.EqualTo(0));
        }

        [Test]
        public void OneStateIsDrawnWhereItIs()
        {
            var sm = new NetSmoother();
            sm.Push(new GVec3(1f, 2f, 3f), 0.5, -0.25, 9000.0, 100.0, 0.75);
            Assert.That(sm.Sample(5000.0, out NetPose p), Is.True);
            Assert.That(p.Pos, Is.EqualTo(new GVec3(1f, 2f, 3f)));
            Assert.That(new[] { p.Yaw, p.Pitch, p.Turn }, Is.EqualTo(new[] { 0.5, -0.25, 0.75 }));
            Assert.That(sm.Offset(), Is.EqualTo(100.0 - 9000.0), "this phone's clock minus the sender's");
        }

        [Test]
        public void TheFighterIsDrawnDelayMsInThePastBetweenTwoStates()
        {
            var sm = new NetSmoother();
            sm.Push(X(0f), 0.0, 0.0, 1000.0, 5030.0);       // offset 4030
            sm.Push(X(1f), 1.0, 0.5, 1050.0, 5080.0);
            // now 5155: render time 5155 - 4030 - 100 = 1025, halfway
            Assert.That(sm.Sample(5155.0, out NetPose p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(0.5f));
            Assert.That(p.Yaw, Is.EqualTo(0.5).Within(1e-12));
            Assert.That(p.Pitch, Is.EqualTo(0.25).Within(1e-12));
            Assert.That(sm.Sample(5100.0, out p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(0f), "before the first state: the first state");
        }

        [Test]
        public void TheOffsetIsTheQuickestPacketsAndGrowsOnlyByRelax()
        {
            var sm = new NetSmoother();
            sm.Push(X(0f), 0, 0, 1000.0, 1080.0);           // 80 on the way
            sm.Push(X(0f), 0, 0, 1050.0, 1090.0);           // 40: quicker, taken
            Assert.That(sm.Offset(), Is.EqualTo(40.0));
            sm.Push(X(0f), 0, 0, 1100.0, 1290.0);           // 190: slower, followed at RELAX ms a ms (200 ms since: +1)
            Assert.That(sm.Offset(), Is.EqualTo(41.0).Within(1e-9));
        }

        [Test]
        public void AGapCarriesTheLastMovementOnForAtMostExtrapMs()
        {
            var sm = new NetSmoother();
            sm.Push(X(0f), 0, 0, 0.0, 0.0);
            sm.Push(X(0.2f), 0, 0, 50.0, 50.0);             // 4 m/s, offset 0
            Assert.That(sm.Sample(50.0 + 100.0 + 25.0, out NetPose p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(0.3f).Within(1e-6), "25 ms on at 4 m/s");
            Assert.That(sm.Sample(50.0 + 100.0 + 1000.0, out p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(0.2f + 0.004f * 150f).Within(1e-6), "then it holds");
        }

        [Test]
        public void TheCarryOnIsCappedAtMaxSpeedAndNeverDrawnIntoTheFloor()
        {
            var sm = new NetSmoother();
            sm.Push(new GVec3(0f, 5f, 0f), 0, 0, 0.0, 0.0);
            sm.Push(new GVec3(4f, 3f, 0f), 0, 0, 50.0, 50.0);       // 80 m/s across, falling
            Assert.That(sm.Sample(50.0 + 100.0 + 100.0, out NetPose p), Is.True);
            GVec3 moved = p.Pos - new GVec3(4f, 3f, 0f);
            Assert.That(moved.x, Is.GreaterThan(1.3f).And.LessThanOrEqualTo(1.5f + 1e-5f), "at most 15 m/s for 100 ms");
            Assert.That(p.Pos.y, Is.EqualTo(3f), "never below the lower of the last two heights");
        }

        [Test]
        public void AnOlderBuildsStatesCountAtTheirArrivalOneMsApartAtLeast()
        {
            var sm = new NetSmoother();
            sm.Push(X(0f), 0, 0, -1.0, 500.0);
            sm.Push(X(1f), 0, 0, -1.0, 500.0);              // the same ms: counted 1 ms later
            Assert.That(sm.Offset(), Is.EqualTo(0.0));
            Assert.That(sm.Sample(500.0 + 100.0 + 0.5, out NetPose p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(0.5f).Within(1e-6));
        }

        [Test]
        public void ASenderClockThatGoesBackStartsOver()
        {
            var sm = new NetSmoother();
            for (int i = 0; i < 5; i++)
                sm.Push(X(i), 0, 0, 10000.0 + 50.0 * i, 100.0 + 50.0 * i);
            sm.Push(X(9f), 0, 0, 2000.0, 400.0);
            Assert.That(sm.Size, Is.EqualTo(1));
            Assert.That(sm.Offset(), Is.EqualTo(400.0 - 2000.0));
            Assert.That(sm.Sample(10000.0, out NetPose p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(9f));
        }

        [Test]
        public void AtMostMaxSamplesAreKeptAndClearKeepsTheOffset()
        {
            var sm = new NetSmoother();
            for (int i = 0; i < 40; i++)
                sm.Push(X(i), 0, 0, 50.0 * i, 7.0 + 50.0 * i);
            Assert.That(sm.Size, Is.EqualTo(NetSmoother.MAX_SAMPLES));
            Assert.That(sm.Sample(-1e9, out NetPose p), Is.True);
            Assert.That(p.Pos.x, Is.EqualTo(16f), "the oldest kept is the 17th");
            sm.Clear();
            Assert.That(sm.Size, Is.EqualTo(0));
            Assert.That(sm.Offset(), Is.EqualTo(7.0));
            Assert.That(sm.Sample(0.0, out _), Is.False);
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void StatesAndFramesAllocateNothing()
        {
            var sm = new NetSmoother();
            double t = 0.0;
            Allocations.AssertNone("NetSmoother.Push and Sample", () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    t += 50.0;
                    sm.Push(new GVec3((float)(t * 0.004), 0f, 1f), 0.1, 0.0, t, t + 30.0, 0.2);
                    sm.Sample(t + 30.0 + 8.0, out NetPose p);
                    sm.Sample(t + 30.0 + 25.0, out p);
                }
            });
        }
    }
}
