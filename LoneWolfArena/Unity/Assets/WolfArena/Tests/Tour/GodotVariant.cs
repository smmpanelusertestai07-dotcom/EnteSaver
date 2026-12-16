// The qa lane (STEP 3): what tests/thumb.gd and tests/aim_lab.gd (pin 0f78631) read from Godot's Variant, for the
// values those scripts make: var_to_str() of a press's plan (its fingerprint: var_to_str(press).hash()), hash() of the
// arrays the lab seeds its numbers with, and str() of a Vector3 (the practice line). Godot 4.7.2's VariantWriter and
// Variant::recursive_hash, for null, bool, int, float, String, Vector2, Array (untyped, or Array[Vector2]: a
// List<GVec2>) and Dictionary (GDict). Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into
// Dotnet/WolfArena.Tour.Tests (GodotVariantTests; ThumbGoldenTests checks it against Godot itself).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class GodotVariant
    {
        // ------------------------------------------------------------------ var_to_str()

        /// <summary>
        /// var_to_str(v): null, true / false, an int's digits, a float as rtos_fix writes it (the shortest digits that
        /// read back as the float32 when the double is one, else as the double; ".0" added to a whole number, "0.0" for
        /// 0 and -0), a String quoted with only \ and " escaped, Vector2(x, y) (each part's shortest float32 digits, "0"
        /// for 0 and -0), [a, b] (Array[Vector2]([...]) for a typed array) and a Dictionary as "{\n" + its entries sorted
        /// by key, one a line ("key": value), + "\n}" ("{}" when empty).
        /// </summary>
        public static string VarToStr(object v)
        {
            var sb = new StringBuilder();
            Write(sb, v);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null:
                    sb.Append("null");
                    return;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    return;
                case int i:
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                    return;
                case long l:
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                    return;
                case float f:
                    sb.Append(FloatText(f));
                    return;
                case double d:
                    sb.Append(FloatText(d));
                    return;
                case string s:
                    sb.Append('"');
                    foreach (char c in s)
                    {
                        if (c == '\\' || c == '"')
                            sb.Append('\\');
                        sb.Append(c);
                    }
                    sb.Append('"');
                    return;
                case GVec2 p:
                    sb.Append("Vector2(").Append(RealText(p.x)).Append(", ").Append(RealText(p.y)).Append(')');
                    return;
                case GDict dict:
                {
                    if (dict.Count == 0)
                    {
                        sb.Append("{}");
                        return;
                    }
                    List<string> keys = dict.Keys();
                    keys.Sort(string.CompareOrdinal);       // (Variant's sort: String < by code point; the keys are ASCII)
                    sb.Append("{\n");
                    for (int i = 0; i < keys.Count; i++)
                    {
                        Write(sb, keys[i]);
                        sb.Append(": ");
                        Write(sb, dict[keys[i]]);
                        sb.Append(i + 1 < keys.Count ? ",\n" : "\n");
                    }
                    sb.Append('}');
                    return;
                }
                case List<GVec2> typed:
                    sb.Append("Array[Vector2](");
                    WriteList(sb, typed);
                    sb.Append(')');
                    return;
                case IList list:
                    WriteList(sb, list);
                    return;
                default:
                    throw new ArgumentException("var_to_str: no " + v.GetType().Name + " in the lab's values");
            }
        }

        static void WriteList(StringBuilder sb, IList list)
        {
            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                Write(sb, list[i]);
            }
            sb.Append(']');
        }

        /// <summary>
        /// var_to_str of a float: 0 and -0 as "0.0"; a double that is a float32 exactly as that float32's shortest
        /// digits, any other as the double's (String::num_scientific); ".0" added when the text has no '.' and no 'e'.
        /// </summary>
        public static string FloatText(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d))
                throw new ArgumentOutOfRangeException(nameof(d), "var_to_str: no NaN or infinity in the lab's values");
            if (d == 0.0)
                return "0.0";
            string s = (double)(float)d == d ? Float32Text((float)d) : GodotJson.Stringify(d, "", true, true);
            return s.IndexOf('.') >= 0 || s.IndexOf('e') >= 0 ? s : s + ".0";
        }

        /// <summary>rtos_fix of a Vector2's part: "0" for 0 and -0, else its shortest float32 digits.</summary>
        public static string RealText(float x) => x == 0f ? "0" : Float32Text(x);

        /// <summary>
        /// The shortest digits that read back as the float32 x (finite, not 0), as Godot's grisu2 for a float finds them
        /// (the float's own rounding interval, the lower half narrower at a power of two; the closest such number, the
        /// higher of two as close), written as num_scientific writes them: plain between 1e-5 and 1e15 ("0.0001",
        /// "123456.7"), else with an exponent of at least two digits ("1e-05", "1.1529215e+18").
        /// </summary>
        public static string Float32Text(float x)
        {
            if (float.IsNaN(x) || float.IsInfinity(x) || x == 0f)
                throw new ArgumentOutOfRangeException(nameof(x));
            bool neg = x < 0f;
            int bits = BitConverter.SingleToInt32Bits(Math.Abs(x));
            int biased = (bits >> 23) & 0xFF;
            int frac = bits & 0x7FFFFF;
            long m = biased == 0 ? frac : frac | 0x800000;
            int e = (biased == 0 ? 1 : biased) - 150;             // x = m * 2^e
            bool lowerCloser = frac == 0 && biased > 1;
            // The value and its boundaries over 2^(e - 2): V = 4m, H = 4m + 2, L = 4m - 2 (4m - 1 at a power of two).
            int q = e - 2;
            BigInteger vn = 4 * m;
            BigInteger hn = 4 * m + 2;
            BigInteger ln = lowerCloser ? 4 * m - 1 : 4 * m - 2;
            // The upper boundary's first digit: 10^k <= H < 10^(k + 1).
            int k = (int)Math.Floor(Math.Log10((double)(4 * m + 2)) + q * Math.Log10(2.0));
            while (Compare(hn, q, k) < 0)
                k--;
            while (Compare(hn, q, k + 1) >= 0)
                k++;
            for (int p = 1; p <= 17; p++)
            {
                int t = k - p + 1;                               // the last digit's power of ten
                BigInteger scale = BigInteger.Pow(2, Math.Max(q, 0)) * BigInteger.Pow(10, Math.Max(-t, 0));
                BigInteger unit = BigInteger.Pow(2, Math.Max(-q, 0)) * BigInteger.Pow(10, Math.Max(t, 0));
                BigInteger h = hn * scale, l = ln * scale, v = vn * scale;
                BigInteger n = (h - 1) / unit;                   // the largest n * 10^t under H
                if (n * unit <= l)
                    continue;
                while (n * unit > v && (n - 1) * unit > l && ((n - 1) * unit > v || n * unit - v > v - (n - 1) * unit))
                    n -= 1;
                return Format(n.ToString(CultureInfo.InvariantCulture), t, neg);
            }
            throw new InvalidOperationException("Float32Text: no digits");
        }

        /// <summary>The sign of x * 2^q - 10^t.</summary>
        static int Compare(BigInteger x, int q, int t)
        {
            BigInteger left = x * BigInteger.Pow(2, Math.Max(q, 0)) * BigInteger.Pow(10, Math.Max(-t, 0));
            BigInteger right = BigInteger.Pow(2, Math.Max(-q, 0)) * BigInteger.Pow(10, Math.Max(t, 0));
            return left.CompareTo(right);
        }

        /// <summary>digits * 10^decimalExponent as grisu2's format_buffer writes it (min exponent -4, max 15).</summary>
        static string Format(string digits, int decimalExponent, bool neg)
        {
            const int minExp = -4;
            const int maxExp = 15;
            int k = digits.Length;
            int n = k + decimalExponent;
            var sb = new StringBuilder(32);
            if (neg)
                sb.Append('-');
            if (k <= n && n <= maxExp)
                return sb.Append(digits).Append('0', n - k).ToString();
            if (0 < n && n <= maxExp)
                return sb.Append(digits, 0, n).Append('.').Append(digits, n, k - n).ToString();
            if (minExp < n && n <= 0)
                return sb.Append("0.").Append('0', -n).Append(digits).ToString();
            sb.Append(digits[0]);
            if (k > 1)
                sb.Append('.').Append(digits, 1, k - 1);
            sb.Append('e');
            int x = n - 1;
            sb.Append(x < 0 ? '-' : '+');
            x = Math.Abs(x);
            if (x < 10)
                sb.Append('0');
            return sb.Append(x.ToString(CultureInfo.InvariantCulture)).ToString();
        }

        // ------------------------------------------------------------------ hash()

        /// <summary>
        /// hash(v) as GDScript gives it (the uint32 as a non-negative int): an int's hash_one_uint64, a String's djb2
        /// (String::hash), an Array's murmur3 of Variant::ARRAY and each item's hash, then fmix32.
        /// </summary>
        public static long Hash(object v) => HashOf(v);

        const uint MURMUR3_SEED = 0x7F07C65;
        const uint VARIANT_ARRAY = 28;

        static uint HashOf(object v)
        {
            switch (v)
            {
                case int i:
                    return HashInt(i);
                case long l:
                    return HashInt(l);
                case string s:
                    return GStr.Hash(s);
                case IList list:
                {
                    uint h = Murmur3(VARIANT_ARRAY, MURMUR3_SEED);
                    for (int i = 0; i < list.Count; i++)
                        h = Murmur3(HashOf(list[i]), h);
                    return Fmix32(h);
                }
                default:
                    throw new ArgumentException("hash: no " + (v == null ? "null" : v.GetType().Name) + " in the lab's seeds");
            }
        }

        /// <summary>hash_one_uint64 (Thomas Wang's 64 bit to 32 bit).</summary>
        static uint HashInt(long value)
        {
            unchecked
            {
                ulong v = (ulong)value;
                v = ~v + (v << 18);
                v ^= v >> 31;
                v *= 21;
                v ^= v >> 11;
                v += v << 6;
                v ^= v >> 22;
                return (uint)v;
            }
        }

        static uint Murmur3(uint input, uint seed)
        {
            unchecked
            {
                input *= 0xcc9e2d51;
                input = (input << 15) | (input >> 17);
                input *= 0x1b873593;
                seed ^= input;
                seed = (seed << 13) | (seed >> 19);
                return seed * 5 + 0xe6546b64;
            }
        }

        static uint Fmix32(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x85ebca6b;
                h ^= h >> 13;
                h *= 0xc2b2ae35;
                h ^= h >> 16;
                return h;
            }
        }

        // ------------------------------------------------------------------ str() of a Vector3

        /// <summary>str(Vector3): "(x, y, z)", each part String::num_real of a float32 (a whole number with ".0", else
        /// String::num with 6 decimals less the digits before the point over the first).</summary>
        public static string Vector3Str(GVec3 v) => "(" + NumReal(v.x) + ", " + NumReal(v.y) + ", " + NumReal(v.z) + ")";

        static string NumReal(float x)
        {
            long whole = (long)x;
            if (x == (float)whole)
                return whole.ToString(CultureInfo.InvariantCulture) + ".0";
            int decimals = 6;
            float a = Math.Abs(x);
            if (a > 10f)
                decimals -= (int)Math.Floor((float)Math.Log10(a));
            return GStr.Num(x, decimals);
        }

        /// <summary>Vector3.snapped(Vector3(step, step, step)): Math::snapped in float32 on each part.</summary>
        public static GVec3 Snapped(GVec3 v, float step) => new GVec3(Snapped(v.x, step), Snapped(v.y, step), Snapped(v.z, step));

        static float Snapped(float x, float step)
        {
            if (step == 0f)
                return x;
            float k = (float)(x / step);
            k = (float)(k + 0.5f);
            return (float)((float)Math.Floor(k) * step);
        }
    }
}
