// The data lane's IClock (Core's contract): Godot's Time singleton as the game reads it.
using System;
using System.Diagnostics;
using WolfArena.Core;

namespace WolfArena.App
{
    public sealed class Clock : IClock
    {
        /// The first moment the game's clock was read (the app's start: RegisterPlatform makes the clock first of
        /// all), as Godot's ticks count from the engine's start.
        static readonly long Start = Stopwatch.GetTimestamp();
        static readonly long UnixEpochTicks = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;

        /// Time.get_ticks_usec(): microseconds since the start, on a clock that only goes forward (the phone's
        /// CLOCK_MONOTONIC, as Godot's: it stands still while the phone sleeps and never jumps with the wall clock).
        public long TicksUs => ElapsedUs(Stopwatch.GetTimestamp() - Start, Stopwatch.Frequency);

        /// Time.get_ticks_msec(): get_ticks_usec() / 1000.
        public long TicksMs => TicksUs / 1000;

        /// Time.get_unix_time_from_system(): seconds since 1970 (UTC) with the microseconds after the point, made as
        /// Godot makes it from gettimeofday (whole seconds + microseconds / 1e6).
        public double UnixTime
        {
            get
            {
                long us = (DateTime.UtcNow.Ticks - UnixEpochTicks) / 10;
                return (double)(us / 1000000) + (double)(us % 1000000) / 1000000.0;
            }
        }

        /// cloud.gd unix_ms(): int(Time.get_unix_time_from_system() * 1000.0).
        public long UnixMs => (long)(UnixTime * 1000.0);

        /// Ticks of a clock of this frequency as microseconds, without overflow for any run's length.
        public static long ElapsedUs(long ticks, long frequency) =>
            ticks / frequency * 1000000L + ticks % frequency * 1000000L / frequency;
    }
}
