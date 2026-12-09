// Godot 4.7.2's maths functions (@GlobalScope: roundf, snappedf, fposmod, wrapf, clampf, maxf, lerp_angle,
// smoothstep, ease...) in plain C#, bit for bit: checked against Goldens/Core/math.json (made by Godot itself with
// Goldens/Core/make_core.gd). Ported from Godot's core/math/math_funcs.h / math_funcs.cpp and
// core/variant/variant_utility.cpp.
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// DOUBLES. GDScript's float is a double and these work in double as Godot's do (Vector and Color maths is
// float32: GVec2, GVec3, GColor). Every result here is exact IEEE arithmetic, the same on every runtime, except
// Ease, LinearToDb and DbToLinear: they call the C library's pow / log / exp, as Godot does, and .NET's Math.Pow,
// Math.Log and Math.Exp call the same C library (glibc under dotnet on Linux, the phone's on Android), so they
// give what Godot gives on the same machine. Math.Sin, Math.Cos, Math.Sqrt, Math.Atan2... are Godot's sin(),
// cos(), sqrt(), atan2() for the same reason; MAX / MIN / CLAMP / SIGN / round are not (NaN, -0.0, halfway
// cases): use these. Nor are acos / asin: Godot's clamp what is outside [-1, 1] (acos(2) is 0, asin(2) is PI / 2)
// where Math.Acos / Math.Asin give NaN; the game always clamps first (asin(clampf(y, -1.0, 1.0))), so port that.
//
// NaN. GDScript's NAN is the positive quiet NaN (bits 7ff8000000000000): use GMath.NAN, never double.NaN, whose
// bits are fff8000000000000 (C's printf, and so "%f" % x, writes that one "-nan"). A NaN going into these
// functions comes out as it went in, as in Godot (dotnet's % does not do that, it gives its own fff8 for a NaN:
// Fmod sees to it). A NaN made by an invalid operation (0.0 / 0.0, INF - INF, fmod(1, 0)) is the processor's
// own: fff8 on x86-64, where the goldens' Godot and dotnet agree (math.json "nan_bits"); an ARM processor's is
// 7ff8, which a phone's Godot and IL2CPP build should then both give (not yet seen on a phone). Godot's
// linear_to_db of a negative number is 7ff8 (C's log), and so is LinearToDb's.
//
// INTS. GDScript's int is a long, and its + - * / % are C#'s unchecked ones (wrapping; / truncates toward zero;
// % keeps the dividend's sign: math.json "int_ops"), except that GDScript stops the script on a division by
// zero where C# throws. A float -> int conversion (roundi, floori, int(x)) of NaN or a float past int64 gives
// INT64_MIN, as Godot's x86-64 build does (math.json "<fn>_x86"): C++ leaves it undefined, and an ARM phone's
// Godot gives other values (0 for NaN; INT64_MAX past the top), so the port keeps one answer everywhere.
using System;

namespace WolfArena.Core
{
    /// Godot's maths functions with Godot's exact rules (round half away from zero, fposmod, lerp_angle...).
    public static class GMath
    {
        public const double PI = Math.PI;
        public const double TAU = Math.PI * 2.0;
        public const double INF = double.PositiveInfinity;
        /// GDScript's NAN: the positive quiet NaN (7ff8000000000000). double.NaN is the negative one.
        public static readonly double NAN = BitConverter.Int64BitsToDouble(0x7FF8000000000000L);
        /// CMP_EPSILON: the tolerance of is_equal_approx and is_zero_approx.
        public const double CMP_EPSILON = 0.00001;

        // --- rounding --------------------------------------------------------------------------------------

        /// roundf(x): C's round(), halfway cases away from zero, exact for every double (never floor(x + 0.5),
        /// which rounds 0.49999999999999994 up). -0.0 and the negatives that round to zero give -0.0, as C does.
        public static double Roundf(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            if (x >= 0.0)
            {
                // (t - x is exact: the fraction of x)
                double t = Math.Floor(x);
                if (t - x <= -0.5) t += 1.0;
                return t;
            }
            else
            {
                double t = Math.Floor(-x);
                if (t + x <= -0.5) t += 1.0;
                return -t;
            }
        }

        /// roundi(x): roundf(x) as an int (INT64_MIN for NaN and past int64, see the header).
        public static long Roundi(double x) => GodotNumbers.TruncToInt64(Roundf(x));

        public static double Floorf(double x) => Math.Floor(x);

        public static long Floori(double x) => GodotNumbers.TruncToInt64(Math.Floor(x));

        public static double Ceilf(double x) => Math.Ceiling(x);

        public static long Ceili(double x) => GodotNumbers.TruncToInt64(Math.Ceiling(x));

        /// snappedf(x, step) (GDScript's snapped() of floats): floor(x / step + 0.5) * step; a step of 0 gives x.
        public static double Snapped(double x, double step)
        {
            if (step != 0) x = Math.Floor(x / step + 0.5) * step;
            return x;
        }

        /// snappedi(x, step): Snapped(x, step) truncated to an int (snappedi(7.5, 0) is 7).
        public static long Snappedi(double x, long step) => GodotNumbers.TruncToInt64(Snapped(x, step));

        // --- signs and sizes ----------------------------------------------------------------------------------

        /// absf(x): -0.0 gives 0.0.
        public static double Absf(double x) => Math.Abs(x);

        /// absi(x): INT64_MIN stays INT64_MIN (Math.Abs would throw).
        public static long Absi(long x) => x < 0 ? unchecked(-x) : x;

        /// signf(x): 1.0, -1.0 or 0.0; 0.0 for NaN and for -0.0 (Math.Sign throws on NaN).
        public static double Signf(double x) => x > 0 ? 1.0 : (x < 0 ? -1.0 : 0.0);

        public static long Signi(long x) => x > 0 ? 1 : (x < 0 ? -1 : 0);

        /// maxf(a, b): a when a > b, else b. So maxf(NaN, 1) is 1 and maxf(1, NaN) is NaN, maxf(0.0, -0.0) is
        /// -0.0 (Math.Max gives NaN and 0.0).
        public static double Maxf(double a, double b) => a > b ? a : b;

        /// minf(a, b): a when a < b, else b (minf(NaN, 1) is 1, minf(1, NaN) is NaN).
        public static double Minf(double a, double b) => a < b ? a : b;

        public static long Maxi(long a, long b) => a > b ? a : b;

        public static long Mini(long a, long b) => a < b ? a : b;

        /// clampf(v, lo, hi): lo when v < lo, else hi when v > hi, else v. NaN stays NaN; with lo > hi, v < lo
        /// gives lo and anything else hi (clampf(1, 1, 0) is 0).
        public static double Clampf(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);

        public static long Clampi(long v, long lo, long hi) => v < lo ? lo : (v > hi ? hi : v);

        // --- modulo and wrapping ------------------------------------------------------------------------------

        /// fmod(a, b): C's fmod, the sign of a. C#'s % of doubles is the same exact operation except for a NaN
        /// operand, which C's fmod returns as it is and .NET's % replaces with its own NaN (fff8).
        public static double Fmod(double a, double b)
        {
            if (double.IsNaN(a)) return a;
            if (double.IsNaN(b)) return b;
            return a % b;
        }

        /// fposmod(a, b): the remainder with the sign of b, and +0.0 rather than -0.0.
        public static double Fposmod(double a, double b)
        {
            double value = Fmod(a, b);
            if ((value < 0 && b > 0) || (value > 0 && b < 0)) value += b;
            value += 0.0;
            return value;
        }

        /// posmod(a, b): the remainder with the sign of b. b == 0 logs Godot's error and gives 0.
        public static long Posmod(long a, long b)
        {
            if (b == 0)
            {
                GodotLog.Error("Division by zero in posmod is undefined. Returning 0 as fallback.");
                return 0;
            }
            long value = Rem(a, b);
            if ((value < 0 && b > 0) || (value > 0 && b < 0)) value += b;
            return value;
        }

        /// wrapf(v, min, max): v moved by whole ranges into [min, max); a range within CMP_EPSILON of zero gives
        /// min, and so does a result within CMP_EPSILON of max.
        public static double Wrapf(double v, double min, double max)
        {
            double range = max - min;
            if (IsZeroApprox(range)) return min;
            double result = v - (range * Math.Floor((v - min) / range));
            if (IsEqualApprox(result, max)) return min;
            return result;
        }

        /// wrapi(v, min, max): v moved by whole ranges into [min, max) (into (max, min] when max < min); an empty
        /// range gives min. The arithmetic wraps as Godot's does.
        public static long Wrapi(long v, long min, long max)
        {
            long range = unchecked(max - min);
            if (range == 0) return min;
            return unchecked(min + Rem(Rem(v - min, range) + range, range));
        }

        // a % b as C++ computes it, without C#'s exception for long.MinValue % -1 (that remainder is 0; Godot's
        // C++ would stop the program there on x86).
        static long Rem(long a, long b) => b == -1 ? 0 : a % b;

        // --- interpolation ---------------------------------------------------------------------------------------

        /// lerpf(a, b, t): a + (b - a) * t.
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// angle_difference(from, to): the shortest turn from `from` to `to`, in (-PI, PI] (radians).
        public static double AngleDifference(double from, double to)
        {
            double difference = Fmod(to - from, TAU);
            return Fmod(2.0 * difference, TAU) - difference;
        }

        /// lerp_angle(from, to, t): from + angle_difference(from, to) * t.
        public static double LerpAngle(double from, double to, double t) => from + AngleDifference(from, to) * t;

        /// inverse_lerp(a, b, v): (v - a) / (b - a).
        public static double InverseLerp(double a, double b, double v) => (v - a) / (b - a);

        /// remap(v, istart, istop, ostart, ostop): lerp(ostart, ostop, inverse_lerp(istart, istop, v)).
        public static double Remap(double v, double istart, double istop, double ostart, double ostop) =>
            Lerp(ostart, ostop, InverseLerp(istart, istop, v));

        /// move_toward(from, to, delta): to when it is within delta, else from + sign(to - from) * delta.
        public static double MoveToward(double from, double to, double delta) =>
            Math.Abs(to - from) <= delta ? to : from + Signf(to - from) * delta;

        /// smoothstep(from, to, x): 0 to 1 along 3s^2 - 2s^3 with s = (x - from) / (to - from) clamped to [0, 1].
        /// When from and to are approximately equal it is a step: 0 up to from and 1 after (from <= to), or
        /// 1 up to to and 0 after (from > to).
        public static double Smoothstep(double from, double to, double x)
        {
            if (IsEqualApprox(from, to))
            {
                if (from <= to) return x <= from ? 0.0 : 1.0;
                return x <= to ? 1.0 : 0.0;
            }
            double s = Clampf((x - from) / (to - from), 0.0, 1.0);
            return s * s * (3.0 - 2.0 * s);
        }

        /// ease(x, curve): x clamped to [0, 1], then curve > 1 ease in (x^curve), 0 < curve < 1 ease out,
        /// curve < 0 in-out (-2 the common one), 0 gives 0.
        public static double Ease(double x, double curve)
        {
            if (x < 0) x = 0;
            else if (x > 1.0) x = 1.0;
            if (curve > 0)
            {
                if (curve < 1.0) return 1.0 - Math.Pow(1.0 - x, 1.0 / curve);
                return Math.Pow(x, curve);
            }
            if (curve < 0)
            {
                if (x < 0.5) return Math.Pow(x * 2.0, -curve) * 0.5;
                return (1.0 - Math.Pow(1.0 - (x - 0.5) * 2.0, -curve)) * 0.5 + 0.5;
            }
            return 0;
        }

        // --- conversions -------------------------------------------------------------------------------------

        public static double DegToRad(double d) => d * (PI / 180.0);

        public static double RadToDeg(double r) => r * (180.0 / PI);

        /// linear_to_db(x): log(x) * 20 / ln(10) (x = 0 gives -inf). C's log of a negative number is GDScript's
        /// NAN in Godot (Math.Log gives fff8 under dotnet); a NaN comes out as it went in.
        public static double LinearToDb(double x)
        {
            if (double.IsNaN(x)) return x;
            if (x < 0) return NAN;
            return Math.Log(x) * 8.6858896380650365530225783783321;
        }

        /// db_to_linear(db): exp(db * ln(10) / 20); a NaN comes out as it went in.
        public static double DbToLinear(double db) =>
            double.IsNaN(db) ? db : Math.Exp(db * 0.11512925464970228420089957273422);

        // --- comparisons -------------------------------------------------------------------------------------

        /// is_equal_approx(a, b): equal, or closer than CMP_EPSILON scaled by |a| (and never less than
        /// CMP_EPSILON). Infinities equal only themselves; NaN equals nothing.
        public static bool IsEqualApprox(double a, double b)
        {
            // Exact equality first: it handles the infinities (Godot's comment).
            if (a == b) return true;
            double tolerance = CMP_EPSILON * Math.Abs(a);
            if (tolerance < CMP_EPSILON) tolerance = CMP_EPSILON;
            return Math.Abs(a - b) < tolerance;
        }

        public static bool IsZeroApprox(double a) => Math.Abs(a) < CMP_EPSILON;
    }
}
