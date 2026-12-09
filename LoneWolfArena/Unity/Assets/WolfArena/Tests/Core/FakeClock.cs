// The shared IClock fake for every lane's tests: Godot's Time.get_ticks_usec / get_ticks_msec (the game clock, from
// the app's start) and Time.get_unix_time_from_system (the wall clock), as the test sets and moves them.
//
// Both are kept in whole microseconds, as the real ones are: TicksMs is TicksUs / 1000 (Godot's get_ticks_msec is
// get_ticks_usec / 1000); UnixTime is the seconds as Godot's OS_Unix::get_unix_time makes them (sec + usec / 1e6, a
// double); UnixMs is the exact millisecond. (Cloud.unix_ms() of a real clock is int(unix_time * 1000.0), which reads
// some whole milliseconds as one less: some of 2004 and of 2038-39, none from November 2004 to January 2038. Here
// a millisecond set is the millisecond read, and one before 1970 counts down.) A new clock reads 0 ticks and
// 5 Dec 2025, 16:00:00 UTC (1764950400 s): any fixed time will do, and 0 would look like "never" to the game's code.
using System;

namespace WolfArena.Core.Tests
{
    public sealed class FakeClock : IClock
    {
        public const long DefaultUnixMs = 1764950400000L;

        long ticksUs;
        long unixUs = DefaultUnixMs * 1000L;

        /// get_ticks_usec(): set it, or move it with Advance / AdvanceMs.
        public long TicksUs
        {
            get => ticksUs;
            set => ticksUs = value;
        }

        /// get_ticks_msec(): TicksUs / 1000; setting it sets TicksUs to the whole millisecond.
        public long TicksMs
        {
            get => ticksUs / 1000L;
            set => ticksUs = checked(value * 1000L);
        }

        /// get_unix_time_from_system(): seconds since 1970 as Godot makes them (whole seconds + microseconds / 1e6).
        /// Setting it keeps it to the nearest microsecond.
        public double UnixTime
        {
            get
            {
                long sec = FloorDiv(unixUs, 1000000L);
                long usec = unixUs - sec * 1000000L;
                return sec + usec / 1000000.0;
            }
            set => unixUs = checked((long)GMath.Roundf(value * 1e6));
        }

        /// Cloud.unix_ms(): the wall clock's millisecond.
        public long UnixMs
        {
            get => FloorDiv(unixUs, 1000L);
            set => unixUs = checked(value * 1000L);
        }

        /// Both clocks move by `seconds` (to the nearest microsecond).
        public void Advance(double seconds) => Advance(seconds, seconds);

        /// The game clock moves by gameS seconds and the wall clock by wallS (a phone asleep: the wall clock runs
        /// on while the game's does not), each to the nearest microsecond.
        public void Advance(double gameS, double wallS)
        {
            ticksUs = checked(ticksUs + (long)GMath.Roundf(gameS * 1e6));
            unixUs = checked(unixUs + (long)GMath.Roundf(wallS * 1e6));
        }

        /// Both clocks move by ms milliseconds.
        public void AdvanceMs(long ms)
        {
            ticksUs = checked(ticksUs + ms * 1000L);
            unixUs = checked(unixUs + ms * 1000L);
        }

        static long FloorDiv(long a, long b)
        {
            long q = a / b;
            return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q;
        }
    }
}
