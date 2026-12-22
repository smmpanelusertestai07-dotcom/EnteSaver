// The shared fakes FakeClock and RecordingLog (MemoryFileStore has MemoryFileStoreTests): what each keeps and how
// its numbers relate, as the lanes' tests rely on them.
using System.Collections.Generic;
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
    }
}
