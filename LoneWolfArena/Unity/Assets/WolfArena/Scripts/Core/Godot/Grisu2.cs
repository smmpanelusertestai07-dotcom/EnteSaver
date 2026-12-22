// Grisu2 (Florian Loitsch, "Printing Floating-Point Numbers Quickly and Accurately with Integers", PLDI 2010):
// the digits Godot 4.7.2's String::num_scientific prints (JSON.stringify's full_precision uses it). A port of
// the Grisu2 implementation in nlohmann/json (include/nlohmann/detail/conversions/to_chars.hpp; MIT licence,
// Copyright (c) 2009 Florian Loitsch, Copyright (c) 2013-2022 Niels Lohmann), which Godot's output matches.
// Godot's own Grisu2 (thirdparty/grisu2) is credited by Godot as Expat and Apache-2.0, Copyright (c) 2009
// Florian Loitsch, Copyright (c) 2018-2023 The simdjson authors: Licences.txt and GodotNotices.cs credit both.
// What it prints: %g-like text with the exponent form below 1e-4 and from 1e15 up, at least two exponent
// digits ("1e-05", "1e+15"). Godot leaves out nlohmann's ".0" after a whole number ("1", "100000000000000").
// Grisu2 gives digits that always read back as the same double, not always the very shortest ones: for 1e23
// (exactly halfway between two doubles) it gives 9.999999999999999e+22, as Godot does.
using System;

namespace WolfArena.Core
{
    internal static class Grisu2
    {
        /// The text of a finite v > 0, with a leading '-' when neg.
        internal static string ToText(double v, bool neg)
        {
            var buf = new char[32];
            int len = 0;
            Compute(v, buf, ref len, out int decimalExponent);
            return Format(buf, len, decimalExponent, neg);
        }

        // A "do-it-yourself floating point" number f * 2^e with a 64-bit significand.
        struct DiyFp
        {
            public ulong F;
            public int E;
            public DiyFp(ulong f, int e) { F = f; E = e; }

            public static DiyFp Sub(DiyFp x, DiyFp y) => new DiyFp(x.F - y.F, x.E);

            /// x * y rounded to the upper 64 bits (ties up).
            public static DiyFp Mul(DiyFp x, DiyFp y)
            {
                ulong uLo = x.F & 0xFFFFFFFFUL, uHi = x.F >> 32;
                ulong vLo = y.F & 0xFFFFFFFFUL, vHi = y.F >> 32;
                ulong p0 = uLo * vLo, p1 = uLo * vHi, p2 = uHi * vLo, p3 = uHi * vHi;
                ulong p0Hi = p0 >> 32;
                ulong p1Lo = p1 & 0xFFFFFFFFUL, p1Hi = p1 >> 32;
                ulong p2Lo = p2 & 0xFFFFFFFFUL, p2Hi = p2 >> 32;
                ulong q = p0Hi + p1Lo + p2Lo;
                q += 1UL << 31;   // round, ties up
                ulong h = p3 + p2Hi + p1Hi + (q >> 32);
                return new DiyFp(h, x.E + y.E + 64);
            }

            public static DiyFp Normalize(DiyFp x)
            {
                while ((x.F >> 63) == 0)
                {
                    x.F <<= 1;
                    x.E--;
                }
                return x;
            }

            public static DiyFp NormalizeTo(DiyFp x, int targetExponent)
            {
                int delta = x.E - targetExponent;
                return new DiyFp(x.F << delta, targetExponent);
            }
        }

        struct CachedPower
        {
            public readonly ulong F;
            public readonly int E;
            public readonly int K;
            public CachedPower(ulong f, int e, int k) { F = f; E = e; K = k; }
        }

        const int Alpha = -60;
        const int Gamma = -32;
        const int CachedPowersMinDecExp = -300;
        const int CachedPowersDecStep = 8;

        // c = f * 2^e ~= 10^k for k = -300, -292, ..., 324: 10^k rounded to 64 bits (made with exact integer
        // arithmetic; the same table as nlohmann's).
        static readonly CachedPower[] CachedPowers =
        {
            new CachedPower(0xAB70FE17C79AC6CAUL, -1060, -300),
            new CachedPower(0xFF77B1FCBEBCDC4FUL, -1034, -292),
            new CachedPower(0xBE5691EF416BD60CUL, -1007, -284),
            new CachedPower(0x8DD01FAD907FFC3CUL, -980, -276),
            new CachedPower(0xD3515C2831559A83UL, -954, -268),
            new CachedPower(0x9D71AC8FADA6C9B5UL, -927, -260),
            new CachedPower(0xEA9C227723EE8BCBUL, -901, -252),
            new CachedPower(0xAECC49914078536DUL, -874, -244),
            new CachedPower(0x823C12795DB6CE57UL, -847, -236),
            new CachedPower(0xC21094364DFB5637UL, -821, -228),
            new CachedPower(0x9096EA6F3848984FUL, -794, -220),
            new CachedPower(0xD77485CB25823AC7UL, -768, -212),
            new CachedPower(0xA086CFCD97BF97F4UL, -741, -204),
            new CachedPower(0xEF340A98172AACE5UL, -715, -196),
            new CachedPower(0xB23867FB2A35B28EUL, -688, -188),
            new CachedPower(0x84C8D4DFD2C63F3BUL, -661, -180),
            new CachedPower(0xC5DD44271AD3CDBAUL, -635, -172),
            new CachedPower(0x936B9FCEBB25C996UL, -608, -164),
            new CachedPower(0xDBAC6C247D62A584UL, -582, -156),
            new CachedPower(0xA3AB66580D5FDAF6UL, -555, -148),
            new CachedPower(0xF3E2F893DEC3F126UL, -529, -140),
            new CachedPower(0xB5B5ADA8AAFF80B8UL, -502, -132),
            new CachedPower(0x87625F056C7C4A8BUL, -475, -124),
            new CachedPower(0xC9BCFF6034C13053UL, -449, -116),
            new CachedPower(0x964E858C91BA2655UL, -422, -108),
            new CachedPower(0xDFF9772470297EBDUL, -396, -100),
            new CachedPower(0xA6DFBD9FB8E5B88FUL, -369, -92),
            new CachedPower(0xF8A95FCF88747D94UL, -343, -84),
            new CachedPower(0xB94470938FA89BCFUL, -316, -76),
            new CachedPower(0x8A08F0F8BF0F156BUL, -289, -68),
            new CachedPower(0xCDB02555653131B6UL, -263, -60),
            new CachedPower(0x993FE2C6D07B7FACUL, -236, -52),
            new CachedPower(0xE45C10C42A2B3B06UL, -210, -44),
            new CachedPower(0xAA242499697392D3UL, -183, -36),
            new CachedPower(0xFD87B5F28300CA0EUL, -157, -28),
            new CachedPower(0xBCE5086492111AEBUL, -130, -20),
            new CachedPower(0x8CBCCC096F5088CCUL, -103, -12),
            new CachedPower(0xD1B71758E219652CUL, -77, -4),
            new CachedPower(0x9C40000000000000UL, -50, 4),
            new CachedPower(0xE8D4A51000000000UL, -24, 12),
            new CachedPower(0xAD78EBC5AC620000UL, 3, 20),
            new CachedPower(0x813F3978F8940984UL, 30, 28),
            new CachedPower(0xC097CE7BC90715B3UL, 56, 36),
            new CachedPower(0x8F7E32CE7BEA5C70UL, 83, 44),
            new CachedPower(0xD5D238A4ABE98068UL, 109, 52),
            new CachedPower(0x9F4F2726179A2245UL, 136, 60),
            new CachedPower(0xED63A231D4C4FB27UL, 162, 68),
            new CachedPower(0xB0DE65388CC8ADA8UL, 189, 76),
            new CachedPower(0x83C7088E1AAB65DBUL, 216, 84),
            new CachedPower(0xC45D1DF942711D9AUL, 242, 92),
            new CachedPower(0x924D692CA61BE758UL, 269, 100),
            new CachedPower(0xDA01EE641A708DEAUL, 295, 108),
            new CachedPower(0xA26DA3999AEF774AUL, 322, 116),
            new CachedPower(0xF209787BB47D6B85UL, 348, 124),
            new CachedPower(0xB454E4A179DD1877UL, 375, 132),
            new CachedPower(0x865B86925B9BC5C2UL, 402, 140),
            new CachedPower(0xC83553C5C8965D3DUL, 428, 148),
            new CachedPower(0x952AB45CFA97A0B3UL, 455, 156),
            new CachedPower(0xDE469FBD99A05FE3UL, 481, 164),
            new CachedPower(0xA59BC234DB398C25UL, 508, 172),
            new CachedPower(0xF6C69A72A3989F5CUL, 534, 180),
            new CachedPower(0xB7DCBF5354E9BECEUL, 561, 188),
            new CachedPower(0x88FCF317F22241E2UL, 588, 196),
            new CachedPower(0xCC20CE9BD35C78A5UL, 614, 204),
            new CachedPower(0x98165AF37B2153DFUL, 641, 212),
            new CachedPower(0xE2A0B5DC971F303AUL, 667, 220),
            new CachedPower(0xA8D9D1535CE3B396UL, 694, 228),
            new CachedPower(0xFB9B7CD9A4A7443CUL, 720, 236),
            new CachedPower(0xBB764C4CA7A44410UL, 747, 244),
            new CachedPower(0x8BAB8EEFB6409C1AUL, 774, 252),
            new CachedPower(0xD01FEF10A657842CUL, 800, 260),
            new CachedPower(0x9B10A4E5E9913129UL, 827, 268),
            new CachedPower(0xE7109BFBA19C0C9DUL, 853, 276),
            new CachedPower(0xAC2820D9623BF429UL, 880, 284),
            new CachedPower(0x80444B5E7AA7CF85UL, 907, 292),
            new CachedPower(0xBF21E44003ACDD2DUL, 933, 300),
            new CachedPower(0x8E679C2F5E44FF8FUL, 960, 308),
            new CachedPower(0xD433179D9C8CB841UL, 986, 316),
            new CachedPower(0x9E19DB92B4E31BA9UL, 1013, 324)
        };

        static CachedPower CachedPowerFor(int e)
        {
            // k = ceil((Alpha - e - 1) * log10(2)) without floating point: log10(2) ~= 78913 / 2^18.
            int f = Alpha - e - 1;
            int k = (f * 78913) / (1 << 18) + (f > 0 ? 1 : 0);
            int index = (-CachedPowersMinDecExp + k + (CachedPowersDecStep - 1)) / CachedPowersDecStep;
            return CachedPowers[index];
        }

        /// For n != 0: k such that 10^(k-1) <= n < 10^k, pow10 = 10^(k-1).
        static int FindLargestPow10(uint n, out uint pow10)
        {
            if (n >= 1000000000) { pow10 = 1000000000; return 10; }
            if (n >= 100000000) { pow10 = 100000000; return 9; }
            if (n >= 10000000) { pow10 = 10000000; return 8; }
            if (n >= 1000000) { pow10 = 1000000; return 7; }
            if (n >= 100000) { pow10 = 100000; return 6; }
            if (n >= 10000) { pow10 = 10000; return 5; }
            if (n >= 1000) { pow10 = 1000; return 4; }
            if (n >= 100) { pow10 = 100; return 3; }
            if (n >= 10) { pow10 = 10; return 2; }
            pow10 = 1;
            return 1;
        }

        /// Decrement the last digit while that brings the decimal V = buf * 10^k closer to w.
        static void Round(char[] buf, int len, ulong dist, ulong delta, ulong rest, ulong tenK)
        {
            while (rest < dist && delta - rest >= tenK && (rest + tenK < dist || dist - rest > rest + tenK - dist))
            {
                buf[len - 1] = (char)(buf[len - 1] - 1);     // (never buf[..]--: GodotNumbers.FormatFixed tells why)
                rest += tenK;
            }
        }

        /// Digits of V = buffer * 10^decimalExponent with M- <= V <= M+ (M-, w and M+ share an exponent in
        /// [Alpha, Gamma]): the digits of M+ from the left, stopping as soon as V is inside the interval.
        static void DigitGen(char[] buffer, ref int length, ref int decimalExponent, DiyFp mMinus, DiyFp w, DiyFp mPlus)
        {
            ulong delta = DiyFp.Sub(mPlus, mMinus).F;
            ulong dist = DiyFp.Sub(mPlus, w).F;
            var one = new DiyFp(1UL << -mPlus.E, mPlus.E);
            uint p1 = (uint)(mPlus.F >> -one.E);
            ulong p2 = mPlus.F & (one.F - 1);

            // The integral part p1.
            int k = FindLargestPow10(p1, out uint pow10);
            int n = k;
            while (n > 0)
            {
                uint d = p1 / pow10;
                uint r = p1 % pow10;
                buffer[length++] = (char)('0' + d);
                p1 = r;
                n--;
                ulong rest = ((ulong)p1 << -one.E) + p2;
                if (rest <= delta)
                {
                    decimalExponent += n;
                    ulong tenN = (ulong)pow10 << -one.E;
                    Round(buffer, length, dist, delta, rest, tenN);
                    return;
                }
                pow10 /= 10;
            }

            // The fractional part p2 * 2^e.
            int m = 0;
            for (;;)
            {
                p2 *= 10;
                ulong d = p2 >> -one.E;
                ulong r = p2 & (one.F - 1);
                buffer[length++] = (char)('0' + (int)d);
                p2 = r;
                m++;
                delta *= 10;
                dist *= 10;
                if (p2 <= delta) break;
            }
            decimalExponent -= m;
            Round(buffer, length, dist, delta, p2, one.F);
        }

        static void Compute(double value, char[] buf, ref int len, out int decimalExponent)
        {
            // The boundaries m- and m+ of v: all real numbers strictly between them round to v.
            long bits = BitConverter.DoubleToInt64Bits(value);
            ulong e = (ulong)bits >> 52;
            ulong f = (ulong)bits & 0xFFFFFFFFFFFFFUL;
            const ulong hiddenBit = 1UL << 52;
            const int bias = 1075;
            DiyFp v = e == 0 ? new DiyFp(f, 1 - bias) : new DiyFp(f + hiddenBit, (int)e - bias);
            bool lowerBoundaryIsCloser = f == 0 && e > 1;
            var mPlus = new DiyFp(2 * v.F + 1, v.E - 1);
            DiyFp mMinus = lowerBoundaryIsCloser ? new DiyFp(4 * v.F - 1, v.E - 2) : new DiyFp(2 * v.F - 1, v.E - 1);
            DiyFp wPlus = DiyFp.Normalize(mPlus);
            DiyFp wMinus = DiyFp.NormalizeTo(mMinus, wPlus.E);
            DiyFp w = DiyFp.Normalize(v);

            // Scale by a cached power of ten so the exponent lands in [Alpha, Gamma].
            CachedPower cached = CachedPowerFor(wPlus.E);
            var cMinusK = new DiyFp(cached.F, cached.E);
            DiyFp ww = DiyFp.Mul(w, cMinusK);
            DiyFp wwMinus = DiyFp.Mul(wMinus, cMinusK);
            DiyFp wwPlus = DiyFp.Mul(wPlus, cMinusK);
            // The products are off by up to one unit: shrink the interval by one unit on each side, so any
            // number in [M-, M+] reads back as w whatever way the reader breaks ties.
            var bigMMinus = new DiyFp(wwMinus.F + 1, wwMinus.E);
            var bigMPlus = new DiyFp(wwPlus.F - 1, wwPlus.E);
            decimalExponent = -cached.K;
            DigitGen(buf, ref len, ref decimalExponent, bigMMinus, ww, bigMPlus);
        }

        /// buf[0..len) * 10^decimalExponent as text: "digits000", "dig.its", "0.000digits" between 1e-4 and
        /// 1e15, else "d.igitse+XX".
        static string Format(char[] buf, int len, int decimalExponent, bool neg)
        {
            const int minExp = -4;
            const int maxExp = 15;   // std::numeric_limits<double>::digits10
            int k = len;
            int n = len + decimalExponent;
            var sb = new System.Text.StringBuilder(32);
            if (neg) sb.Append('-');
            if (k <= n && n <= maxExp)
            {
                sb.Append(buf, 0, k);
                sb.Append('0', n - k);
                return sb.ToString();
            }
            if (0 < n && n <= maxExp)
            {
                sb.Append(buf, 0, n);
                sb.Append('.');
                sb.Append(buf, n, k - n);
                return sb.ToString();
            }
            if (minExp < n && n <= 0)
            {
                sb.Append("0.");
                sb.Append('0', -n);
                sb.Append(buf, 0, k);
                return sb.ToString();
            }
            sb.Append(buf[0]);
            if (k > 1)
            {
                sb.Append('.');
                sb.Append(buf, 1, k - 1);
            }
            sb.Append('e');
            int x = n - 1;
            if (x < 0)
            {
                sb.Append('-');
                x = -x;
            }
            else sb.Append('+');
            if (x < 10)
            {
                sb.Append('0');
                sb.Append((char)('0' + x));
            }
            else if (x < 100)
            {
                sb.Append((char)('0' + x / 10));
                sb.Append((char)('0' + x % 10));
            }
            else
            {
                sb.Append((char)('0' + x / 100));
                sb.Append((char)('0' + x / 10 % 10));
                sb.Append((char)('0' + x % 10));
            }
            return sb.ToString();
        }
    }
}
