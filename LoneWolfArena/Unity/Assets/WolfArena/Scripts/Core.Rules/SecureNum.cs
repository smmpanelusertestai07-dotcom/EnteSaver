// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/SecureNum.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game's scripts/secure_num.gd at 4469e3c, its last commit: the pin 19eeff1 with the Godot
// game's two fixes after it (db1e007: RAW_MAX and value()'s range test; 4469e3c: set_value keeps a NaN as 0), which
// the integrator had ported before the pin moves (autoload/guard.gd is the same file at all three).
// Goldens/Rules/secure_num.json (Goldens/Rules/make_rules.gd: the game's own SecureNum at 4469e3c and Guard autoload
// run by Godot 4.7.2 from set mask states and salts) holds every word the number keeps and every value it reads back;
// SecureNumGoldenTests replays it, SecureNumTests holds tests/run_tests.gd _test_guard's SecureNum checks.
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// secure_num.gd: "A number that never sits in memory as itself: it is stored as fixed-point (1/1000) XORed with
    /// a mask that changes on every write, plus a checksum. Memory scanners can't search for "200" HP or "30" ammo,
    /// and a frozen or edited value fails the checksum (Guard.flag), which ends the match; the value then reads as 0."
    ///
    /// The masks, the checksum and the flag are the Guard autoload's (autoload/guard.gd), through IGuardLink: the one
    /// Services holds (the App registers the game's Guard) unless the constructor is given one. A number keeps
    /// thousandths between -1,000,000 and 1,000,000 (set_value clamps and rounds halves away from zero), so the word
    /// it stores is never past RAW_MAX either way: value() reads any other word as an edit, as it reads one whose
    /// checksum does not match. A NaN is kept as 0 (an infinity, as the range's end) and is never flagged, on every
    /// CPU, as in Godot since 4469e3c. The checksum is Guard's, kept exactly as guard.gd has it (parity; the
    /// integrator holds the note on it). Reading and writing allocate nothing (fighters read their HP every frame).
    public sealed class SecureNum
    {
        /// The largest stored number set_value can make (1e6 in thousandths): any other reads as an edit.
        public const long RAW_MAX = 1000000000;

        // The three words in memory (internal: the tests write them as a memory editor would, as run_tests.gd does).
        internal long Enc;      // _enc: the value in thousandths, XORed with the mask
        internal long Mask;     // _mask
        internal long Chk;      // _chk: Guard.checksum(raw, mask)

        readonly IGuardLink guard;

        /// SecureNum.new(v), with the Guard autoload: Services' IGuardLink (none registered: Services.Get's
        /// InvalidOperationException; Godot always has its Guard, so a number made before the App registered one is
        /// a port bug).
        public SecureNum(double v = 0.0) : this(Services.Get<IGuardLink>(), v)
        {
        }

        /// SecureNum.new(v) with this Guard.
        public SecureNum(IGuardLink guard, double v = 0.0)
        {
            this.guard = guard ?? throw new ArgumentNullException(nameof(guard));
            SetValue(v);
        }

        public void SetValue(double v)
        {
            // A NaN (a bad sum somewhere) is kept as 0 on every CPU, as an ARM phone's int() keeps it: an x86 CPU's
            // int() would give the lowest int, which value() reads as an edit. (is_nan before the clamp: clampf lets
            // a NaN through.)
            if (double.IsNaN(v))
                v = 0.0;
            // int(roundf(clampf(v, -1.0e6, 1.0e6) * 1000.0)): roundi is int(roundf(x)), with Godot's rounding; the
            // clamp keeps an infinity at the range's end.
            long raw = GMath.Roundi(GMath.Clampf(v, -1.0e6, 1.0e6) * 1000.0);
            Mask = guard.NextMask();
            Enc = raw ^ Mask;
            Chk = guard.Checksum(raw, Mask);
        }

        public double Value()
        {
            long raw = Enc ^ Mask;
            // In secure_num.gd's order: the range first, then the checksum (a word out of range is not checksummed).
            if (raw < -RAW_MAX || raw > RAW_MAX || guard.Checksum(raw, Mask) != Chk)
            {
                // flag() first: Guard.tampered's listeners (arena.gd ends the match) run before the reset to 0.
                guard.Flag("memory");
                SetValue(0.0);
                return 0.0;
            }
            return raw / 1000.0;
        }
    }
}
