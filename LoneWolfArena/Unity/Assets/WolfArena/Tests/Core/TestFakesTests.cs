// The shared fakes FakeClock and RecordingLog (MemoryFileStore has MemoryFileStoreTests): what each keeps and how
// its numbers relate, as the lanes' tests rely on them; and Allocations, their measure of garbage: that it finds what is
// allocated, and nothing that is not.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class TestFakesTests
    {
        [Test]
        public void FakeClockTicks()
        {
            var clock = new FakeClock();
            Assert.That(clock.TicksUs, Is.EqualTo(0L));
            Assert.That(clock.TicksMs, Is.EqualTo(0L));
            clock.TicksUs = 1999;
            Assert.That(clock.TicksMs, Is.EqualTo(1L), "get_ticks_msec is get_ticks_usec / 1000");
            clock.TicksMs = 2500;
            Assert.That(clock.TicksUs, Is.EqualTo(2500000L));
            clock.AdvanceMs(16);
            Assert.That(clock.TicksMs, Is.EqualTo(2516L));
            IClock asService = clock;
            Assert.That(asService.TicksUs, Is.EqualTo(2516000L));
        }

        [Test]
        public void FakeClockUnixTime()
        {
            var clock = new FakeClock();
            // 5 Dec 2025, 16:00:00 UTC unless a test sets another
            Assert.That(clock.UnixTime, Is.EqualTo(1764950400.0));
            Assert.That(clock.UnixMs, Is.EqualTo(1764950400000L));
            clock.UnixMs = 1764950400123L;
            Assert.That(clock.UnixMs, Is.EqualTo(1764950400123L), "a millisecond set is the millisecond read");
            Assert.That(clock.UnixTime, Is.EqualTo(1764950400.0 + 123000 / 1000000.0), "Godot's sec + usec / 1e6");
            clock.UnixTime = 1700000000.5;
            Assert.That(clock.UnixMs, Is.EqualTo(1700000000500L));
            Assert.That(clock.UnixTime, Is.EqualTo(1700000000.5));
            clock.UnixTime = 1764950400.123;
            Assert.That(clock.UnixMs, Is.EqualTo(1764950400123L), "kept to the microsecond");
            // 22 Mar 2038, 12:35:28.444 UTC: a real clock's int(unix_time * 1000.0) reads this millisecond as one less
            // (as some of 2004 and 2038-39; none from November 2004 to January 2038); the fake reads the one it was
            // given.
            clock.UnixMs = 2152874128444L;
            Assert.That(clock.UnixMs, Is.EqualTo(2152874128444L));
            Assert.That((long)(clock.UnixTime * 1000.0), Is.EqualTo(2152874128443L));
            // before 1970 the millisecond still counts down: -0.5 ms is in the millisecond -1
            clock.UnixTime = -0.0005;
            Assert.That(clock.UnixMs, Is.EqualTo(-1L));
            Assert.That(clock.UnixTime, Is.EqualTo(-0.0005).Within(1e-12));
        }

        [Test]
        public void FakeClockAdvance()
        {
            var clock = new FakeClock { TicksMs = 1000, UnixMs = 1764950400000L };
            clock.Advance(1.5);
            Assert.That(clock.TicksMs, Is.EqualTo(2500L));
            Assert.That(clock.UnixMs, Is.EqualTo(1764950401500L));
            // the game clock and the wall clock apart (a phone asleep: the wall clock runs on)
            clock.Advance(0.25, 3600.0);
            Assert.That(clock.TicksMs, Is.EqualTo(2750L));
            Assert.That(clock.UnixMs, Is.EqualTo(1764954001500L));
            clock.Advance(-0.001, 0.0);
            Assert.That(clock.TicksUs, Is.EqualTo(2749000L));
        }

        [Test]
        public void RecordingLogKeepsEachKindAndTheOrder()
        {
            var log = new RecordingLog();
            ILog asService = log;
            asService.Print("[LoneWolf] start");
            asService.Warn("slow frame");
            asService.Error("Invalid color code: #.");
            asService.Print("[LoneWolf] start");
            Assert.That(log.Printed, Is.EqualTo(new[] { "[LoneWolf] start", "[LoneWolf] start" }));
            Assert.That(log.Warnings, Is.EqualTo(new[] { "slow frame" }));
            Assert.That(log.Errors, Is.EqualTo(new[] { "Invalid color code: #." }));
            Assert.That(log.Problems, Is.EqualTo(new[] { "slow frame", "Invalid color code: #." }));
            Assert.That(log.Lines, Is.EqualTo(new[]
            {
                "print: [LoneWolf] start", "warn: slow frame", "error: Invalid color code: #.", "print: [LoneWolf] start",
            }));
            Assert.That(log.Starting("[LoneWolf]"), Is.EqualTo(new[] { "print: [LoneWolf] start", "print: [LoneWolf] start" }));
            Assert.That(log.Starting("Invalid"), Is.EqualTo(new[] { "error: Invalid color code: #." }));
            Assert.That(log.Count("print: [LoneWolf] start"), Is.EqualTo(2));
            Assert.That(log.Count("[LoneWolf] start"), Is.EqualTo(0), "Count matches whole lines");
            List<string> taken = log.TakeProblems();
            Assert.That(taken, Is.EqualTo(new[] { "slow frame", "Invalid color code: #." }));
            Assert.That(log.Lines, Is.Empty, "TakeProblems forgets everything");
            Assert.That(log.Printed, Is.Empty);
            asService.Error("again");
            log.Clear();
            Assert.That(log.Problems, Is.Empty);
            Assert.That(log.Errors, Is.Empty);
        }

        static byte[] made;

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void AllocationsFindsWhatIsMadeInEveryRunAndWhatIsMadeOnce()
        {
            int runs = 0;
            Allocations.AssertNone("nothing", () => runs++, 1000);
            // (the Editor may measure more than once)
            if (Allocations.Counts)
                Assert.That(runs, Is.EqualTo(1001), "one run warms it, then those that are measured");
            runs = 0;
            Allocations.AssertNone("nothing, not warmed", () => runs++, warm: false);
            if (Allocations.Counts)
                Assert.That(runs, Is.EqualTo(1));
            int befores = 0;
            Allocations.AssertNone("nothing, after 8 bytes that are not measured", () => runs++, 1000, before: () =>
            {
                made = new byte[8];
                befores++;
                runs = 0;
            });
            Assert.That(runs, Is.EqualTo(1000), "every measurement starts from what `before` puts back");
            Assert.That(befores, Is.InRange(2, Allocations.Counts ? 2 : 11), "ahead of the warming run and of each measurement");

            Fails("8 bytes in every run", () => made = new byte[8], 1000, true, "8 bytes in every run");
            runs = 0;
            Once("8 bytes in one run of a thousand", () => { if (++runs == 700) made = new byte[8]; }, 1000, true);
            made = null;
            Once("a table made when it is first asked for", () => made ??= new byte[8], 1, false);
            made = null;
            Allocations.AssertNone("that table, warmed", () => made ??= new byte[8]);
        }

        /// AssertNone fails for `body`, and its words hold `says`.
        static void Fails(string what, Action body, int times, bool warm, string says)
        {
            var e = Assert.Throws<AssertionException>(() => Allocations.AssertNone(what, body, times, warm), what);
            Assert.That(e.Message, Does.Contain(what));
            Assert.That(e.Message, Does.Contain(says));
        }

        /// What `body` makes only once fails where the runtime counts bytes (dotnet). The Editor measures again and sees
        /// nothing then (Allocations.cs says why).
        static void Once(string what, Action body, int times, bool warm)
        {
            if (Allocations.Counts)
                Fails(what, body, times, warm, "once more: 0");
            else
                Allocations.AssertNone(what, body, times, warm);
        }

#if !UNITY_5_3_OR_NEWER
        [Test]
        public void AllocationsTellsTheBytesOfCodeThatAllocates()
        {
            Assert.That(Allocations.Counts, Is.True, ".NET counts a thread's bytes");
            Assert.That(Allocations.Bytes(() => made = new byte[1000]), Is.EqualTo(1024L), "an array's 1000 bytes and its head's 24");
            Assert.That(Allocations.Bytes(() => made = new byte[1000], 50), Is.EqualTo(50 * 1024L));
            Assert.That(Allocations.Bytes(() => { }), Is.EqualTo(0L));
        }

        sealed class Node
        {
            public Node Half, Before;
        }

        /// A background collection that is running when the thread takes its buffer, and ends while the code is measured: up
        /// to 8 KB too many in the thread's count (see Allocations.cs), and nothing in this measure. Ten rounds: whether
        /// its marking ends just then is the machine's to say (without the small collection a round in five was red on a
        /// busy one). dotnet only: Unity's collector has no such part.
        [Test]
        public void AllocationsCountsNothingOfABackgroundCollection()
        {
            // many small objects that hold one another, so that marking them takes a while
            var heap = new Node[600000];
            for (int i = 0; i < heap.Length; i++)
                heap[i] = new Node { Half = i > 0 ? heap[i / 2] : null, Before = i > 0 ? heap[i - 1] : null };
            for (int round = 1; round <= 10; round++)
                NothingAcrossABackgroundCollection("round " + round.ToString(CultureInfo.InvariantCulture));
            GC.KeepAlive(heap);
        }

        static void NothingAcrossABackgroundCollection(string round)
        {
            long last = GC.GetGCMemoryInfo(GCKind.Background).Index;
            bool over = false;
            var watch = new Thread(() =>
            {
                for (int i = 0; i < 10000 && GC.GetGCMemoryInfo(GCKind.Background).Index == last; i++)
                    Thread.Sleep(1);
                Volatile.Write(ref over, true);
            });
            bool begun = false;
            Allocations.AssertNone("a wait for the end of a background collection, " + round, () =>
            {
                Thread.Sleep(0);
                if (begun)
                {
                    while (!Volatile.Read(ref over))
                        Thread.Sleep(1);
                    return;
                }
                begun = true;           // (the run that warms: the collection starts, then the measure's own arrays take a buffer)
                watch.Start();
                GC.Collect(2, GCCollectionMode.Forced, false);
            });
            watch.Join();
        }
#endif
    }
}
