// The test-world build, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchNetMeterTests.cs. MatchNetMeter, the
// network's numbers of an online match for the debug overlay and the log: fed by hand, a frame at a time at 60 FPS, with a
// line that is steady, slow, broken and restarted; and read from a real MatchClient against the loopback room
// (MatchLoopbackRoom). What each number counts and what it leaves alone, one line for the log a match, numbers written the
// same in every language, no id, name, address or ticket in a text, and nothing allocated by a frame that writes no text.
using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchNetMeterTests
    {
        const double FrameMs = 1000.0 / 60;

        /// A match fed by hand: each Frame is one of the phone's, the room's tick one further (or as `Ticks` says).
        sealed class Fed
        {
            public readonly MatchNetMeter Meter = new MatchNetMeter();
            public MatchNetReading R = new MatchNetReading { On = true, Welcomes = 1, Socket = 1, SnapEvery = 2, Tick = 1000, RttMs = 40 };
            public double Now = 5000;
            public double Room = 1000;          // the room's tick now, with its fraction
            public double Ticks = 1;            // ... and how many a frame of the phone brings
            public int Texts;

            public void Frames(int count, Action<int> each = null)
            {
                for (int i = 0; i < count; i++)
                {
                    each?.Invoke(i);
                    long before = (long)Room / R.SnapEvery;
                    Room += Ticks;
                    long made = (long)Room / R.SnapEvery - before;      // the snapshots the room made meanwhile, all read now
                    if (made > 0)
                    {
                        R.Snapshots += (int)made;
                        R.Tick = (uint)((long)Room / R.SnapEvery * R.SnapEvery);
                    }
                    Frame();
                }
            }

            public void Frame()
            {
                Now += FrameMs;
                R.Frames++;
                if (Meter.Step(in R, Now)) Texts++;
            }
        }

        [Test]
        public void ASteadyMatchShowsItsPingItsTickAndThirtySnapshotsASecond()
        {
            var f = new Fed();
            f.Frames(30);
            Assert.That(f.Meter.Text, Is.Empty, "half a second in: nothing to show yet");
            f.Frames(40);
            Assert.That(f.Meter.Text, Does.Match("^ping 40 ms  tick 10[56][0-9] 60/s\nsnap 30/s  lost 0  late 0$"));
            int texts = f.Texts;
            f.Frames(600);
            Assert.That(f.Texts - texts, Is.InRange(9, 10), "new once a second");
            Assert.That(f.Meter.Text, Does.Match("^ping 40 ms  tick 16[0-9][0-9] 60/s\nsnap 30/s  lost 0  late 0$"));
            Assert.That(f.Meter.TakeSummary(), Is.Null, "the match is on");
        }

        [Test]
        public void ABigRoomsTwentySnapshotsASecondLoseNothing()
        {
            var f = new Fed();
            f.R.SnapEvery = 3;
            f.Room = f.R.Tick = 999;
            f.Frames(400);
            Assert.That(f.Meter.Text, Does.EndWith(" 60/s\nsnap 20/s  lost 0  late 0"));
        }

        [Test]
        public void AServerThatFallsBehindShowsFewerTicksAndLosesNothing()
        {
            // (its loop stands still and skips the rest: 45 ticks go by in a real second)
            var f = new Fed { Ticks = 0.75 };
            f.Frames(400);
            Assert.That(f.Meter.Text, Does.Match("tick [0-9]+ 4[45]/s\nsnap 2[23]/s  lost 0  late 0$"));
            f.R.Ended = true;
            f.Frame();
            Assert.That(f.Meter.TakeSummary(), Does.Contain(", server tick 45.0/s, snapshots 22.5/s, lost 0,"));
        }

        [Test]
        public void ASnapshotTheTickWentPastIsLostAndOnesReadTogetherAreNot()
        {
            var f = new Fed();
            f.Frames(60);
            // three snapshots of one burst, read in one frame
            f.R.Snapshots += 3;
            f.R.Tick += 6;
            f.Room += 6;
            f.Frame();
            Assert.That(f.Meter.Lost, Is.EqualTo(0));
            // the tick is three intervals on, one snapshot came
            f.R.Snapshots += 1;
            f.R.Tick += 6;
            f.Room += 6;
            f.Frame();
            Assert.That(f.Meter.Lost, Is.EqualTo(2));
            f.Frames(120);
            Assert.That(f.Meter.Text, Does.Contain("lost 2  late 0"));
        }

        [Test]
        public void LateIsCountedOnceForEachTimeTheDrawingRanOutOfSnapshots()
        {
            var f = new Fed();
            f.Frames(60);
            for (int i = 0; i < 5; i++) { f.R.PastNewest++; f.Frame(); }    // five frames without a snapshot to draw to
            Assert.That(f.Meter.Late, Is.EqualTo(1));
            f.Frames(30);
            f.R.PastNewest++;
            f.Frame();
            Assert.That(f.Meter.Late, Is.EqualTo(2));
            f.Frames(1);
            Assert.That(f.Meter.Late, Is.EqualTo(2));
        }

        [Test]
        public void ALineLostAndBackIsCountedApartAndLosesNoSnapshot()
        {
            var f = new Fed();
            f.Frames(300);
            for (int i = 0; i < 240; i++) f.Frame();        // 4 s without a line: no snapshot
            f.R.Socket++;
            f.R.Welcomes++;
            f.Room += 240;                                  // (the room went on)
            f.Frames(300);
            Assert.That(f.Meter.Lost, Is.EqualTo(0), "what was sent to nobody is not lost on the line");
            f.R.Ended = true;
            f.Frame();
            string line = f.Meter.TakeSummary();
            Assert.That(line, Does.Contain(", server tick 60.0/s, snapshots 30.0/s, lost 0, late 0,"), "the time away is in no rate");
            Assert.That(line, Does.Contain(", line lost and back 1x,"));
            Assert.That(line, Does.Contain(", longest wait 33 ms,"), "nor is it a wait for a snapshot");
        }

        [Test]
        public void ARestartedRoomsTickBehindTheNewestStartsAnotherCount()
        {
            var f = new Fed();
            f.Frames(300);
            f.R.Socket++;
            f.R.Welcomes++;
            f.Room = 1100;                                  // (it goes on from its save, a few seconds back)
            f.R.Tick = 1100;
            f.R.Snapshots++;
            f.Frame();
            f.Frames(300);
            Assert.That(f.Meter.Lost, Is.EqualTo(0));
            Assert.That(f.Meter.Text, Does.Contain(" 60/s\nsnap 30/s  lost 0"));
        }

        [Test]
        public void TheLogsLineComesOnceAtTheResultWithTheWholeMatchsNumbers()
        {
            var f = new Fed();
            f.R.BytesDown = 5000;
            f.R.BytesUp = 700;
            f.Frames(6000, i =>
            {
                if (i % 120 == 0)
                {
                    f.R.Pongs++;
                    f.R.RttMs = i == 1200 ? 90 : i == 2400 ? 30 : 40;
                }
                if (i == 3000) f.R.Stalls++;
                f.R.BytesDown += 1024;      // (counted from the frame its WELCOME was read in: 5999 of them)
                f.R.BytesUp += 256;
            });
            f.R.Ended = true;
            f.Frame();
            Assert.That(f.Meter.Text, Is.Empty, "the match is over: the overlay goes back to the server's answer");
            Assert.That(f.Meter.TakeSummary(), Is.EqualTo("WolfArena: online match over: 100 s, ping 41 ms (30 to 90), server tick 60.0/s, "
                + "snapshots 30.0/s, lost 0, late 0, longest wait 33 ms, phone stood still 1x, line lost and back 0x, 5999 KB down, 1499 KB up"));
            Assert.That(f.Meter.TakeSummary(), Is.Null, "once");
            f.Frames(200);                                  // (the results' screen: the client is still there)
            f.R = default;
            f.Frame();
            Assert.That(f.Meter.TakeSummary(), Is.Null, "nothing more when it goes");
            Assert.That(f.Meter.Text, Is.Empty);
        }

        [Test]
        public void AMatchThatGoesWithoutItsResultGetsItsLineThen()
        {
            var f = new Fed();
            f.Frames(90);
            Assert.That(f.Meter.Text, Is.Not.Empty);
            f.R = default;
            int texts = f.Texts;
            f.Frame();
            Assert.That(f.Texts, Is.EqualTo(texts + 1));
            Assert.That(f.Meter.Text, Is.Empty);
            Assert.That(f.Meter.TakeSummary(), Does.StartWith("WolfArena: online match left before its result: 2 s, ping not measured, server tick 60.0/s"));
            f.Frame();
            Assert.That(f.Meter.TakeSummary(), Is.Null);
        }

        [Test]
        public void ANewMatchOnTheSameClientIsCountedAlone()
        {
            var f = new Fed();
            f.Frames(60);
            f.R.PastNewest += 3;
            f.Frame();
            f.R.Ended = true;
            f.Frame();
            Assert.That(f.Meter.TakeSummary(), Does.Contain(", late 1,"));
            // MatchClient.Begin: its frames and the room's numbers from the start, the socket's bytes go on
            f.R = new MatchNetReading { On = true, Welcomes = 1, Socket = 2, SnapEvery = 2, Tick = 10, RttMs = 55, BytesDown = 9000 };
            f.Room = 10;
            f.Frames(130);
            Assert.That(f.Meter.Text, Does.StartWith("ping 55 ms  tick 1"));
            Assert.That(f.Meter.Text, Does.EndWith("lost 0  late 0"));
            f.R.Ended = true;
            f.Frame();
            Assert.That(f.Meter.TakeSummary(), Does.Contain(", late 0,").And.Contain(", 0 KB down,"));

            // and one that begins while the one before had no result yet
            f.R = new MatchNetReading { On = true, Welcomes = 1, Socket = 3, SnapEvery = 2, Tick = 10 };
            f.Room = 10;
            f.Frames(130);
            f.R = new MatchNetReading { On = true, Welcomes = 1, Socket = 4, SnapEvery = 2, Tick = 20 };
            f.Room = 20;
            f.Frame();
            Assert.That(f.Meter.TakeSummary(), Does.StartWith("WolfArena: online match left before its result: 2 s"));
            Assert.That(f.Meter.Text, Is.Empty, "the new one's second has not run");
        }

        [Test]
        public void TheNumbersReadTheSameInEveryLanguage()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                var f = new Fed();
                f.Frames(400);
                f.R.Ended = true;
                f.Frame();
                Assert.That(f.Meter.TakeSummary(), Does.Contain("server tick 60.0/s, snapshots 30.0/s"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void ARealMatchsNumbersComeFromItsClientWithoutAnyIdNameOrAddress()
        {
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net);
            var c = new MatchClient(net) { AllowLocalWs = true };
            var meter = new MatchNetMeter();
            Assert.That(MatchNetReading.Of(null).On, Is.False);
            Assert.That(MatchNetReading.Of(c).On, Is.False, "no match yet");
            Assert.That(c.Begin(LoopbackRoom.Url, LoopbackRoom.Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            string texts = "";
            double now = 0;
            void Run(double until)
            {
                for (; now < until; now += FrameMs)
                {
                    room.Pump(now);
                    c.Frame(now);
                    if (meter.Step(MatchNetReading.Of(c), now)) texts += meter.Text + "\n";
                }
            }
            Run(4000);
            Assert.That(meter.Text, Does.Match("^ping (-|[0-9]+ ms)  tick [0-9]+ (59|60|61)/s\nsnap (29|30|31)/s  lost 0  late 0$"));
            // the line stands still for a third of a second: the others' drawing runs out of snapshots once
            double held = now;
            for (; now < held + 330; now += FrameMs)
            {
                c.Frame(now);
                if (meter.Step(MatchNetReading.Of(c), now)) texts += meter.Text + "\n";
            }
            Run(8000);
            Assert.That(meter.Late, Is.EqualTo(1));
            room.End();
            Run(8100);
            string line = meter.TakeSummary();
            Assert.That(line, Does.StartWith("WolfArena: online match over: 8 s, ping "));
            Assert.That(line, Does.Contain(", late 1, longest wait 3"));
            string said = texts + line.Substring("WolfArena: ".Length);
            Assert.That(c.View.NameOf(0) + c.View.NameOf(1), Is.Not.Empty, "the room has names");
            foreach (string never in new[] { LoopbackRoom.RoomId, LoopbackRoom.Ticket, "ws:", "127.0.0.1", c.View.NameOf(0), c.View.NameOf(1) })
                if (never.Length > 0)
                    Assert.That(said, Does.Not.Contain(never));
            Assert.That(MatchNetReading.Of(c).BytesDown, Is.GreaterThan(1000));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void AFrameThatWritesNoTextAllocatesNothing()
        {
            var f = new Fed();
            f.Frames(70);
            MatchNetMeter meter = f.Meter;
            MatchNetReading r = f.R;
            double now = f.Now;
            meter.Step(in r, now);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 40; i++)
            {
                now += 0.5;
                r.Frames++;
                r.Snapshots++;
                r.Tick += 2;
                r.PastNewest += i % 3;
                r.Pongs++;
                meter.Step(in r, now);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(bytes, Is.EqualTo(0));
        }
    }
}
