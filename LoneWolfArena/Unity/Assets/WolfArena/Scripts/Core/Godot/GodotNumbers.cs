// How Godot 4.7.2 spells and reads numbers, exactly and the same on every runtime: never the .NET runtime's
// own double.ToString / double.Parse, which differ between CoreCLR (dotnet), Mono and IL2CPP (the phone) and
// follow the phone's language (PLAN 2.9). Ported from Godot's core/string/ustring.cpp (String::num,
// num_real, num_int64, to_int, built_in_strtod) and core/io/json.cpp (the JSON number spelling).
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur. built_in_strtod is Tcl's strtod as Godot carries it: Copyright (c) 1988-1993 The
// Regents of the University of California, Copyright (c) 1994 Sun Microsystems, Inc. (BSD-style Tcl licence).
using System;

namespace WolfArena.Core
{
    internal static class GodotNumbers
    {
        /// String::MAX_DECIMALS: String.num never writes more decimals than this.
        internal const int MaxDecimals = 32;

        // --- int64 ----------------------------------------------------------------------------------------

        /// itos() / String::num_int64(v): the decimal digits of an int64.
        internal static string Itos(long v)
        {
            if (v == 0) return "0";
            var buf = new char[20];
            int i = buf.Length;
            ulong u = v < 0 ? unchecked((ulong)(-(v + 1)) + 1UL) : (ulong)v;
            while (u != 0)
            {
                buf[--i] = (char)('0' + (int)(u % 10UL));
                u /= 10UL;
            }
            if (v < 0) buf[--i] = '-';
            return new string(buf, i, buf.Length - i);
        }

        /// C++'s (int64_t)x as Godot's x86-64 build runs it (cvttsd2si): NaN and values outside int64 give
        /// INT64_MIN. C++ leaves those undefined and an ARM64 build saturates instead (NaN gives 0, x >= 2^63
        /// INT64_MAX), so NaN and x >= 2^63 differ between a phone's Godot and the goldens
        /// (Goldens/Core/variant.json "int_x86", math.json "<fn>_x86"); a C# cast differs between runtimes there
        /// too, hence this one function, which gives the goldens' answer everywhere.
        internal static long TruncToInt64(double x)
        {
            if (double.IsNaN(x) || x >= 9223372036854775808.0 || x < -9223372036854775808.0) return long.MinValue;
            return (long)x;
        }

        // --- double -> text ---------------------------------------------------------------------------------

        /// String::num(x, decimals): C's "%.<decimals>lf" (decimals < 0: 14 significant-ish digits, see below;
        /// at most 32 decimals), then the zeros at the end of the decimals removed, keeping one ("1.0", "0.0").
        internal static string Num(double x, int decimals)
        {
            if (double.IsNaN(x)) return "nan";
            if (double.IsInfinity(x)) return x < 0 ? "-inf" : "inf";
            if (decimals < 0)
            {
                decimals = 14;
                double a = Math.Abs(x);
                // We want to align the digits to the above reasonable default, so we only need to subtract
                // log10 for numbers with a positive power of ten (Godot's comment).
                if (a > 10) decimals -= (int)Math.Floor(Math.Log10(a));
            }
            if (decimals > MaxDecimals) decimals = MaxDecimals;
            // A negative count here (numbers of 10^15 and up) is printf's "%lf": 6 decimals.
            string s = FormatFixed(x, decimals < 0 ? 6 : decimals);
            int dot = s.IndexOf('.');
            if (dot < 0) return s;
            int end = s.Length;
            while (end > dot + 2 && s[end - 1] == '0') end--;
            return end == s.Length ? s : s.Substring(0, end);
        }

        /// String::num_real(x, true), what str(x) writes for a float: a whole number as its int64 digits and
        /// ".0" (so -0.0 gives "0.0"), anything else String::num with 14 digits.
        internal static string NumReal(double x)
        {
            long t = TruncToInt64(x);
            if (x == (double)t) return Itos(t) + ".0";
            int decimals = 14;
            double a = Math.Abs(x);
            if (a > 10) decimals -= (int)Math.Floor(Math.Log10(a));
            return Num(x, decimals);
        }

        /// String::num_scientific(x): the shortest digits Grisu2 finds that read back as x, printed like %g with
        /// a fixed / exponent switch at 1e-5 and 1e15 ("0.0001", "1e-05", "123456789012345", "1e+15").
        internal static string NumScientific(double x)
        {
            if (double.IsNaN(x)) return "nan";
            if (double.IsInfinity(x)) return x < 0 ? "-inf" : "inf";
            bool neg = BitConverter.DoubleToInt64Bits(x) < 0;
            if (x == 0) return neg ? "-0" : "0";
            return Grisu2.ToText(Math.Abs(x), neg);
        }

        /// What JSON.stringify writes for a float (core/io/json.cpp _stringify): 0 and -0 as "0.0", the
        /// infinities as +-1e99999, NaN as null (with Godot's warning, once), then either num_scientific with
        /// ".0" added to a whole number (full_precision) or String::num with 14 significant digits.
        internal static string JsonNumber(double x, bool fullPrecision)
        {
            // Only for exactly 0. If we have approximately 0 let the user decide how much precision they want.
            if (x == 0.0) return "0.0";
            if (double.IsNaN(x))
            {
                if (!nanWarned)
                {
                    nanWarned = true;
                    GodotLog.Warn(NanWarning);
                }
                return "null";
            }
            if (double.IsInfinity(x)) return x < 0 ? "-1e99999" : "1e99999";
            if (fullPrecision)
            {
                string sci = NumScientific(x);
                return sci.IndexOf('.') >= 0 || sci.IndexOf('e') >= 0 ? sci : sci + ".0";
            }
            double magnitude = Math.Log10(Math.Abs(x));
            int precision = Math.Max(1, 14 - (int)Math.Floor(magnitude));
            return Num(x, precision);
        }

        internal const string NanWarning = "`NaN` (\"Not a Number\") found in argument passed to JSON.stringify(). `NaN` " +
            "cannot be represented in JSON, so the value has been replaced with `null`. This warning will not be " +
            "printed for any later NaN occurrences.";

        /// Godot prints the NaN warning once per run (WARN_PRINT_ONCE).
        internal static bool nanWarned;

        /// C's printf("%.<decimals>f", x) for decimals >= 0, digit for digit: the double's exact binary value
        /// rounded half to even, as glibc (Godot's goldens) and Android's bionic (the phone) both print it.
        internal static string FormatFixed(double x, int decimals)
        {
            bool neg = BitConverter.DoubleToInt64Bits(x) < 0;
            if (double.IsNaN(x)) return neg ? "-nan" : "nan";
            if (double.IsInfinity(x)) return neg ? "-inf" : "inf";
            char[] d = ExactDigits(Math.Abs(x), out int len, out int point);
            // value = digits * 10^(point - len); keep the digits down to 10^-decimals.
            int keep = point + decimals;
            int outLen;
            char[] r;
            if (keep >= len)
            {
                r = new char[keep];
                Array.Copy(d, r, len);
                for (int i = len; i < keep; i++) r[i] = '0';
                outLen = keep;
            }
            else
            {
                bool up;
                if (keep < 0) up = false;
                else
                {
                    char first = d[keep];
                    bool rest = false;
                    for (int i = keep + 1; i < len; i++)
                    {
                        if (d[i] != '0') { rest = true; break; }
                    }
                    if (first > '5' || (first == '5' && rest)) up = true;
                    else if (first == '5') up = keep > 0 && ((d[keep - 1] - '0') & 1) == 1;   // a tie: to even
                    else up = false;
                }
                int n = Math.Max(keep, 0);
                r = new char[n + 1];
                Array.Copy(d, 0, r, 1, n);
                r[0] = '0';
                if (up)
                {
                    int i = n;
                    while (r[i] == '9') { r[i] = '0'; i--; }
                    // Never r[i]++ on a char[]: IL2CPP writes that one through another type than r[0] is read with below,
                    // and the phone's compiler then reads r[0] before the write (9.97 became "0.0"; check_project.py).
                    r[i] = (char)(r[i] + 1);
                }
                if (r[0] == '0')
                {
                    Array.Copy(r, 1, r, 0, n);
                    outLen = n;
                }
                else outLen = n + 1;
            }
            // r[0..outLen) is round(|x| * 10^decimals); print it with the point before its last `decimals` digits.
            int intDigits = outLen - decimals;
            var sb = new System.Text.StringBuilder(outLen + decimals + 3);
            if (neg) sb.Append('-');
            if (intDigits <= 0) sb.Append('0');
            else sb.Append(r, 0, intDigits);
            if (decimals > 0)
            {
                sb.Append('.');
                for (int i = intDigits; i < 0; i++) sb.Append('0');
                int from = Math.Max(intDigits, 0);
                sb.Append(r, from, outLen - from);
            }
            return sb.ToString();
        }

        /// The exact decimal expansion of a finite double v >= 0: v = digits[0..len) * 10^(point - len), the
        /// digits without leading zeros ("0" for zero). A double is m * 2^e, so for e < 0 it is m * 5^-e / 10^-e:
        /// a whole number of at most 767 digits, worked out here in base 10^9.
        static char[] ExactDigits(double v, out int len, out int point)
        {
            long bits = BitConverter.DoubleToInt64Bits(v) & 0x7FFFFFFFFFFFFFFFL;
            int be = (int)(bits >> 52);
            ulong m = (ulong)bits & 0xFFFFFFFFFFFFFUL;
            int e;
            if (be == 0) e = -1074;
            else
            {
                m |= 1UL << 52;
                e = be - 1075;
            }
            if (m == 0)
            {
                len = 1;
                point = 1;
                return new[] { '0' };
            }
            while ((m & 1UL) == 0 && e < 0)
            {
                m >>= 1;
                e++;
            }
            var limbs = new uint[90];   // 767 digits at most (5^1074 * 2^53), 9 per limb
            int n = 0;
            while (m != 0)
            {
                limbs[n++] = (uint)(m % 1000000000UL);
                m /= 1000000000UL;
            }
            if (e >= 0)
            {
                for (int left = e; left > 0; left -= 31) n = MulSmall(limbs, n, 1U << Math.Min(left, 31));
            }
            else
            {
                int left = -e;
                for (; left >= 13; left -= 13) n = MulSmall(limbs, n, 1220703125U);   // 5^13
                uint f = 1;
                for (; left > 0; left--) f *= 5;
                if (f != 1) n = MulSmall(limbs, n, f);
            }
            var digits = new char[n * 9];
            int at = 0;
            uint top = limbs[n - 1];
            int topDigits = 1;
            for (uint t = top; t >= 10; t /= 10) topDigits++;
            for (int i = topDigits - 1; i >= 0; i--)
            {
                digits[at + i] = (char)('0' + (int)(top % 10));
                top /= 10;
            }
            at += topDigits;
            for (int k = n - 2; k >= 0; k--)
            {
                uint limb = limbs[k];
                for (int i = 8; i >= 0; i--)
                {
                    digits[at + i] = (char)('0' + (int)(limb % 10));
                    limb /= 10;
                }
                at += 9;
            }
            len = at;
            point = e >= 0 ? len : len + e;
            return digits;
        }

        static int MulSmall(uint[] limbs, int n, uint f)
        {
            ulong carry = 0;
            for (int i = 0; i < n; i++)
            {
                ulong p = (ulong)limbs[i] * f + carry;
                limbs[i] = (uint)(p % 1000000000UL);
                carry = p / 1000000000UL;
            }
            while (carry != 0)
            {
                limbs[n++] = (uint)(carry % 1000000000UL);
                carry /= 1000000000UL;
            }
            return n;
        }

        // --- text -> number ---------------------------------------------------------------------------------

        /// String::to_float(): Godot's built_in_strtod from the start of s ("" and texts with no number give 0).
        internal static double ToFloat(string s) => string.IsNullOrEmpty(s) ? 0.0 : Strtod(s, 0, out _);

        /// String::to_int(): every ASCII digit before the first '.' (other characters are skipped; a '-' before
        /// the first non-zero digit flips the sign). How it overflows depends on how many digits there are
        /// (leading zeros count): with at most 19 Godot does not check and the C++ int64 wraps silently
        /// ("9300000000000000000" gives -9146744073709551616, "9223372036854775808" INT64_MIN); with 20 or more it
        /// checks the exact value, takes everything up to INT64_MAX (INT64_MIN when negative) and past that prints
        /// an error and gives INT64_MAX (INT64_MIN when negative). Probed on Godot 4.7.2 over 7250 texts; the
        /// boundary cases are in Goldens/Core/text_number.json ("cases"), seeded texts around them in "to_int_fuzz".
        internal static long ToInt(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int to = s.IndexOf('.');
            if (to < 0) to = s.Length;
            int digits = 0;
            for (int i = 0; i < to; i++)
            {
                if (s[i] >= '0' && s[i] <= '9') digits++;
            }
            bool check = digits > 19;
            ulong integer = 0;   // the magnitude; wraps as Godot's int64 does when it is not checked
            long sign = 1;
            for (int i = 0; i < to; i++)
            {
                char c = s[i];
                if (c >= '0' && c <= '9')
                {
                    uint d = (uint)(c - '0');
                    if (check)
                    {
                        ulong limit = sign == 1 ? (ulong)long.MaxValue : (ulong)long.MaxValue + 1UL;
                        if (integer > (limit - d) / 10UL)
                        {
                            GodotLog.Error("Cannot represent " + s + " as a 64-bit signed integer, since the value is " +
                                           (sign == 1 ? "too large." : "too small."));
                            return sign == 1 ? long.MaxValue : long.MinValue;
                        }
                    }
                    integer = unchecked(integer * 10UL + d);
                }
                else if (integer == 0 && c == '-')
                {
                    sign = -sign;
                }
            }
            return unchecked((long)integer * sign);
        }

        static readonly double[] PowersOf10 = { 10.0, 100.0, 1.0e4, 1.0e8, 1.0e16, 1.0e32, 1.0e64, 1.0e128, 1.0e256 };

        /// Largest possible base 10 exponent: any exponent larger than this already over- or underflows.
        const int MaxExponent = 511;

        /// Godot's built_in_strtod (Tcl's), as String::to_float and the JSON reader use it, from s[start]:
        /// blanks (space, tab, LF), a sign, at most 18 significant digits (the rest only move the point),
        /// "e" and an exponent. end = the index after the number, start when there is none. Not exact like a
        /// correct strtod (Goldens/Core/text_number.json shows where it differs) and with Tcl's own slip kept:
        /// an "e" without exponent digits drops the point's scaling ("1.5e" reads 15.0).
        internal static double Strtod(string s, int start, out int end)
        {
            int p = start;
            while (At(s, p) == ' ' || At(s, p) == '\t' || At(s, p) == '\n') p++;
            bool sign;
            if (At(s, p) == '-')
            {
                sign = true;
                p++;
            }
            else
            {
                if (At(s, p) == '+') p++;
                sign = false;
            }

            // Count the number of digits in the mantissa (including the decimal point), and also locate the
            // decimal point.
            int decPt = -1;
            int mantSize;
            for (mantSize = 0; ; mantSize++)
            {
                char c = At(s, p);
                if (!IsDigit(c))
                {
                    if (c != '.' || decPt >= 0) break;
                    decPt = mantSize;
                }
                p++;
            }

            // Now suck up the digits in the mantissa. Use two integers to collect 9 digits each. If the mantissa
            // has more than 18 digits, ignore the extras, since they can't affect the value anyway.
            int pExp = p;
            p -= mantSize;
            if (decPt < 0) decPt = mantSize;
            else mantSize -= 1;   // One of the digits was the point.
            int fracExp;
            if (mantSize > 18)
            {
                fracExp = decPt - 18;
                mantSize = 18;
            }
            else fracExp = decPt - mantSize;

            double fraction;
            if (mantSize == 0)
            {
                end = start;
                return sign ? -0.0 : 0.0;
            }
            int frac1 = 0;
            for (; mantSize > 9; mantSize--)
            {
                char c = At(s, p++);
                if (c == '.') c = At(s, p++);
                frac1 = 10 * frac1 + (c - '0');
            }
            int frac2 = 0;
            for (; mantSize > 0; mantSize--)
            {
                char c = At(s, p++);
                if (c == '.') c = At(s, p++);
                frac2 = 10 * frac2 + (c - '0');
            }
            fraction = (1.0e9 * frac1) + frac2;

            // Skim off the exponent.
            p = pExp;
            int exp = 0;
            bool expSign = false;
            if (At(s, p) == 'E' || At(s, p) == 'e')
            {
                p++;
                if (At(s, p) == '-')
                {
                    expSign = true;
                    p++;
                }
                else
                {
                    if (At(s, p) == '+') p++;
                    expSign = false;
                }
                if (!IsDigit(At(s, p)))
                {
                    // Tcl's slip, kept by Godot: this skips the point's scaling too.
                    end = pExp;
                    return sign ? -fraction : fraction;
                }
                while (IsDigit(At(s, p)))
                {
                    exp = unchecked(exp * 10 + (At(s, p) - '0'));
                    p++;
                }
            }
            exp = expSign ? fracExp - exp : fracExp + exp;

            // Generate a floating-point number that represents the exponent, one bit at a time to combine many
            // powers of 2 of 10, then combine the exponent with the fraction.
            if (exp < 0)
            {
                expSign = true;
                exp = -exp;
            }
            else expSign = false;
            if (exp > MaxExponent)
            {
                exp = MaxExponent;
                GodotLog.Warn("Exponent too high");
            }
            double dblExp = 1.0;
            for (int d = 0; exp != 0; exp >>= 1, d++)
            {
                if ((exp & 1) != 0) dblExp *= PowersOf10[d];
            }
            if (expSign) fraction /= dblExp;
            else fraction *= dblExp;
            end = p;
            return sign ? -fraction : fraction;
        }

        /// s[i], or the NUL that ends a Godot string past its end.
        internal static char At(string s, int i) => i < s.Length ? s[i] : '\0';

        internal static bool IsDigit(char c) => c >= '0' && c <= '9';
    }
}
