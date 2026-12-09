// Data lane: the Clock (Time.get_ticks_usec / get_ticks_msec / get_unix_time_from_system, cloud.gd unix_ms) and the
// Log (print / push_warning / push_error) the game's services use.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;

namespace WolfArena.App.Tests
{
    public class ClockAndLogTests
    {
        [Test]
        public void TicksCountFromTheStartAndOnlyGoForward()
        {
            IClock clock = new Clock();
            long us = clock.TicksUs;
            Assert.That(us, Is.GreaterThanOrEqualTo(0));
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 30)
            {
            }
            long later = clock.TicksUs;
            Assert.That(later - us, Is.GreaterThanOrEqualTo(29000).And.LessThan(5000000), "microseconds");
            long ms = clock.TicksMs;
            Assert.That(ms, Is.GreaterThanOrEqualTo(later / 1000).And.LessThanOrEqualTo(clock.TicksUs / 1000), "get_ticks_usec() / 1000");
            Assert.That(new Clock().TicksUs, Is.GreaterThanOrEqualTo(later), "one start for every clock of the app");
        }

        [Test]
        public void TicksAreMicrosecondsForAnyRunsLength()
        {
            // A nanosecond clock (Android's, Linux's) over 30 days: ticks * 1e6 would pass long's range.
            long thirtyDaysNs = 30L * 24 * 3600 * 1000000000L;
            Assert.That(Clock.ElapsedUs(thirtyDaysNs + 999, 1000000000L), Is.EqualTo(30L * 24 * 3600 * 1000000L));
            Assert.That(Clock.ElapsedUs(12345678, 10000000L), Is.EqualTo(1234567));     // 100 ns ticks (Windows)
            Assert.That(Clock.ElapsedUs(0, 1000000000L), Is.Zero);
        }

        [Test]
        public void UnixTimeIsTheWallClockAsGodotReadsIt()
        {
            IClock clock = new Clock();
            double before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            double unix = clock.UnixTime;
            double after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            Assert.That(unix, Is.GreaterThanOrEqualTo(before - 0.001).And.LessThanOrEqualTo(after + 0.001));
            Assert.That(unix * 1e6, Is.EqualTo(Math.Floor(unix * 1e6)).Within(0.5), "whole microseconds (gettimeofday)");
            long ms = clock.UnixMs;
            Assert.That(ms, Is.GreaterThanOrEqualTo((long)(unix * 1000.0)).And.LessThan((long)(unix * 1000.0) + 1000));
        }

        [Test]
        public void PrintIsTheLineAsGivenWithoutAStackTrace()
        {
            var seen = new List<string>();
            Application.LogCallback keep = (condition, stackTrace, type) =>
            {
                if (condition.StartsWith("[LoneWolf] unreadable", StringComparison.Ordinal))
                    seen.Add(type + "|" + condition + "|" + stackTrace);
            };
            Application.logMessageReceived += keep;
            try
            {
                const string line = "[LoneWolf] unreadable settings.json is not JSON (line 2: {0} %s \"x\")";
                new Log().Print(line);
                LogAssert.Expect(LogType.Log, line);
            }
            finally
            {
                Application.logMessageReceived -= keep;
            }
            Assert.That(seen, Is.EqualTo(new[] { "Log|[LoneWolf] unreadable settings.json is not JSON (line 2: {0} %s \"x\")|" }));
        }

        [Test]
        public void WarningsAndErrorsAreUnitysWarningsAndErrors()
        {
            ILog log = new Log();
            log.Warn("[CarryOver] settings.json is kept as it was");
            LogAssert.Expect(LogType.Warning, "[CarryOver] settings.json is kept as it was");
            log.Error("[FileStore] refused: write godot_snapshot_1001/x.json");
            LogAssert.Expect(LogType.Error, "[FileStore] refused: write godot_snapshot_1001/x.json");
        }
    }
}
