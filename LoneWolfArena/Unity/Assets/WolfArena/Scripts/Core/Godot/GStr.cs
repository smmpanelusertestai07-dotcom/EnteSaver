// Godot 4.7.2's String and PackedByteArray behaviour in plain C#, checked against Goldens/Core/string.json,
// case_table.json, text_number.json and float_text.json (made by Godot itself with Goldens/Core/make_core.gd).
// Ported from Godot's core/string/ustring.cpp (length, substr, left, right, split, strip_edges, pad_zeros,
// pad_decimals, lpad, rpad, hash, utf8, parse_utf8, hex_encode, hex_decode, to_upper, to_lower, uri_encode,
// c_escape, json_escape, chr, unicode_at, is_valid_int / float / hex_number, hex_to_int), core/core_bind.cpp
// (Marshalls.raw_to_base64 / base64_to_raw) and the mbedtls base64 decoder Godot calls. GDScript's % operator
// (String::sprintf) is in GStrFormat.cs; the case tables in GodotCaseTable.cs (generated from the golden).
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur. mbedtls (base64.c): Apache-2.0, Copyright The Mbed TLS Contributors.
//
// CODE POINTS. A Godot String is UTF-32: length(), substr() and every index count code points, where a C#
// string counts UTF-16 units (an emoji is 2). Here a surrogate pair is one code point. A lone surrogate, which a
// Godot String cannot hold (Godot puts U+FFFD there), counts as one code point and is U+FFFD wherever its value
// matters (Hash, Utf8 and the hashes of it, Split, HexDecode, UnicodeAt). A null string acts as Godot's "".
// Godot's ERR_* / WARN_* lines go to GodotLog as Godot prints them (the goldens' "log"); its print_error lines
// about bad Unicode do not reach a Godot Logger's _log_error and are not ported.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace WolfArena.Core
{
    /// Godot's String and PackedByteArray behaviour. Godot strings count Unicode code points (a C# string
    /// counts UTF-16 units): use Length / Substr / Left / Right where text can hold emoji (names, chat).
    public static partial class GStr
    {
        // --- code points ------------------------------------------------------------------------------------------

        /// length(): the number of code points.
        public static int Length(string s)
        {
            if (s == null) return 0;
            int n = s.Length;
            for (int i = 0; i + 1 < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && char.IsLowSurrogate(s[i + 1]))
                {
                    n--;
                    i++;
                }
            }
            return n;
        }

        /// substr(from, len): len code points from code point `from` (len -1: to the end). "" when from is
        /// outside the text or len <= 0 (any other negative len too: substr(2, -2) is "").
        public static string Substr(string s, int from, int len = -1)
        {
            if (s == null) return "";
            int length = Length(s);
            long chars = len == -1 ? (long)length - from : len;
            if (length == 0 || from < 0 || from >= length || chars <= 0) return "";
            if (from + chars > length) chars = length - from;
            if (from == 0 && chars >= length) return s;
            int start = Utf16Index(s, 0, from);
            int end = Utf16Index(s, start, (int)chars);
            return s.Substring(start, end - start);
        }

        /// left(n): the first n code points; n < 0 leaves out the last -n.
        public static string Left(string s, int n)
        {
            if (s == null) return "";
            int length = Length(s);
            if (n < 0) n = length + n;
            if (n <= 0) return "";
            if (n >= length) return s;
            return s.Substring(0, Utf16Index(s, 0, n));
        }

        /// right(n): the last n code points; n < 0 leaves out the first -n.
        public static string Right(string s, int n)
        {
            if (s == null) return "";
            int length = Length(s);
            if (n < 0) n = length + n;
            if (n <= 0) return "";
            if (n >= length) return s;
            return s.Substring(Utf16Index(s, 0, length - n));
        }

        /// unicode_at(i): the code point at code point index i; outside the text Godot prints "Index p_idx = i
        /// is out of bounds (length() = n)." and gives 0.
        public static int UnicodeAt(string s, int index)
        {
            int length = Length(s);
            if (index < 0 || index >= length)
            {
                GodotLog.Error("Index p_idx = " + GodotNumbers.Itos(index) + " is out of bounds (length() = " +
                               GodotNumbers.Itos(length) + ").");
                return 0;
            }
            return CodePointAt(s, Utf16Index(s, 0, index), out _);
        }

        /// String.chr(code): the one-character text of a code point; 0, surrogates and values past U+10FFFF give
        /// U+FFFD (Godot's own rule: chr(0) is not ""). GDScript passes an int64 that becomes a char32_t, so only
        /// its low 32 bits count.
        public static string Chr(long code)
        {
            uint c = unchecked((uint)code);
            if (c == 0 || c > 0x10FFFF || (c >= 0xD800 && c <= 0xDFFF)) return "\uFFFD";
            return c < 0x10000 ? ((char)c).ToString() : char.ConvertFromUtf32((int)c);
        }

        // The code point at UTF-16 index i and its UTF-16 units (a lone surrogate: U+FFFD, one unit).
        internal static int CodePointAt(string s, int i, out int units)
        {
            char c = s[i];
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                units = 2;
                return char.ConvertToUtf32(c, s[i + 1]);
            }
            units = 1;
            return char.IsSurrogate(c) ? 0xFFFD : c;
        }

        // The UTF-16 index `count` code points after UTF-16 index `start` (the end of s at most).
        static int Utf16Index(string s, int start, int count)
        {
            int i = start;
            for (int k = 0; k < count && i < s.Length; k++)
            {
                i += char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? 2 : 1;
            }
            return i;
        }

        // The code points of s (a lone surrogate as U+FFFD).
        static int[] CodePoints(string s)
        {
            if (string.IsNullOrEmpty(s)) return new int[0];
            var cps = new int[Length(s)];
            int n = 0, i = 0;
            while (i < s.Length)
            {
                cps[n++] = CodePointAt(s, i, out int units);
                i += units;
            }
            return cps;
        }

        static void AppendCodePoint(StringBuilder sb, int cp)
        {
            if (cp < 0x10000) sb.Append((char)cp);
            else
            {
                cp -= 0x10000;
                sb.Append((char)(0xD800 + (cp >> 10)));
                sb.Append((char)(0xDC00 + (cp & 0x3FF)));
            }
        }

        static string FromCodePoints(int[] cps, int start, int count)
        {
            var sb = new StringBuilder(count);
            for (int i = start; i < start + count; i++) AppendCodePoint(sb, cps[i]);
            return sb.ToString();
        }

        // --- hashes and bytes ---------------------------------------------------------------------------------------

        /// String.hash(): djb2 over the code points (hash * 33 + c, uint32), 5381 for "". Like Godot's loop it
        /// stops at a NUL character.
        public static uint Hash(string s)
        {
            uint h = 5381;
            if (s == null) return h;
            int i = 0;
            while (i < s.Length)
            {
                int c = CodePointAt(s, i, out int units);
                if (c == 0) break;
                h = unchecked((h << 5) + h + (uint)c);
                i += units;
            }
            return h;
        }

        /// to_utf8_buffer(): the UTF-8 bytes (a lone surrogate as U+FFFD's EF BF BD).
        public static byte[] Utf8(string s)
        {
            if (string.IsNullOrEmpty(s)) return new byte[0];
            var bytes = new List<byte>(s.Length + 8);
            int i = 0;
            while (i < s.Length)
            {
                int c = CodePointAt(s, i, out int units);
                i += units;
                if (c < 0x80) bytes.Add((byte)c);
                else if (c < 0x800)
                {
                    bytes.Add((byte)(0xC0 | (c >> 6)));
                    bytes.Add((byte)(0x80 | (c & 0x3F)));
                }
                else if (c < 0x10000)
                {
                    bytes.Add((byte)(0xE0 | (c >> 12)));
                    bytes.Add((byte)(0x80 | ((c >> 6) & 0x3F)));
                    bytes.Add((byte)(0x80 | (c & 0x3F)));
                }
                else
                {
                    bytes.Add((byte)(0xF0 | (c >> 18)));
                    bytes.Add((byte)(0x80 | ((c >> 12) & 0x3F)));
                    bytes.Add((byte)(0x80 | ((c >> 6) & 0x3F)));
                    bytes.Add((byte)(0x80 | (c & 0x3F)));
                }
            }
            return bytes.ToArray();
        }

        /// get_string_from_utf8(): Godot 4.7.2's decoder. A BOM at the start is skipped and a NUL byte ends the
        /// text. Each ill-formed part becomes U+FFFD the way Unicode recommends ("maximal subparts": a lead byte
        /// and the continuation bytes that could still complete it give one U+FFFD; C0, C1, F8-FF and a stray
        /// continuation byte one each), with two Godot rules the goldens show: F5-F7 read like 4-byte leads (all
        /// four bytes there, past U+10FFFF: one U+FFFD per byte), and a sequence the bytes (or a NUL) end in the
        /// middle of gives one U+FFFD per byte. Godot prints nothing for it.
        public static string FromUtf8(byte[] b)
        {
            if (b == null || b.Length == 0) return "";
            var sb = new StringBuilder(b.Length);
            int n = b.Length;
            int i = n >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            while (i < n && b[i] != 0)
            {
                int c = b[i];
                if (c < 0x80)
                {
                    sb.Append((char)c);
                    i++;
                    continue;
                }
                int len, lo = 0x80, hi = 0xBF, v;
                if (c >= 0xC2 && c <= 0xDF)
                {
                    len = 2;
                    v = c & 0x1F;
                }
                else if (c >= 0xE0 && c <= 0xEF)
                {
                    len = 3;
                    v = c & 0x0F;
                    if (c == 0xE0) lo = 0xA0;        // no overlong 3-byte forms
                    else if (c == 0xED) hi = 0x9F;   // no surrogates
                }
                else if (c >= 0xF0 && c <= 0xF7)
                {
                    len = 4;
                    v = c & 0x07;
                    if (c == 0xF0) lo = 0x90;        // no overlong 4-byte forms
                    else if (c == 0xF4) hi = 0x8F;   // nothing past U+10FFFF
                }
                else
                {
                    sb.Append('\uFFFD');
                    i++;
                    continue;
                }
                int j = i + 1;
                if (j >= n || b[j] < lo || b[j] > hi)
                {
                    sb.Append('\uFFFD');
                    i++;
                    continue;
                }
                while (j < i + len && j < n && b[j] >= 0x80 && b[j] <= 0xBF)
                {
                    v = (v << 6) | (b[j] & 0x3F);
                    j++;
                }
                if (j == i + len)
                {
                    if (v <= 0x10FFFF)
                    {
                        AppendCodePoint(sb, v);
                        i = j;
                    }
                    else
                    {
                        sb.Append('\uFFFD');   // F5-F7 xx xx xx
                        i++;
                    }
                }
                else if (j < n && b[j] != 0)
                {
                    sb.Append('\uFFFD');       // cut short by another byte: one U+FFFD for the part
                    i = j;
                }
                else
                {
                    sb.Append('\uFFFD');       // the bytes (or a NUL) end inside it: one U+FFFD per byte
                    i++;
                }
            }
            return sb.ToString();
        }

        /// sha256_text(): SHA-256 of the UTF-8 bytes, as lowercase hex.
        public static string Sha256Text(string s) => HexEncode(Sha256Buffer(s));

        /// sha256_buffer(): SHA-256 of the UTF-8 bytes.
        public static byte[] Sha256Buffer(string s)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(Utf8(s));
        }

        /// md5_text(): MD5 of the UTF-8 bytes, as lowercase hex.
        public static string Md5Text(string s)
        {
            using (var md5 = MD5.Create()) return HexEncode(md5.ComputeHash(Utf8(s)));
        }

        /// PackedByteArray.hex_encode(): two lowercase hex digits per byte.
        public static string HexEncode(byte[] b)
        {
            if (b == null || b.Length == 0) return "";
            const string digits = "0123456789abcdef";
            var chars = new char[b.Length * 2];
            for (int i = 0; i < b.Length; i++)
            {
                chars[2 * i] = digits[b[i] >> 4];
                chars[2 * i + 1] = digits[b[i] & 15];
            }
            return new string(chars);
        }

        /// String.hex_decode(): two hex digits (either case) per byte; [] and Godot's error for an odd number of
        /// code points ("Hexadecimal string of uneven length.") or a character that is not a hex digit. Godot's
        /// message for the latter adds the index as a CHARACTER (a Godot bug, kept: String + int appends the
        /// code point), so index 2 is U+0002 there, an odd index is index - 1 and U+0001, and 0 shows as U+FFFD.
        public static byte[] HexDecode(string hex)
        {
            int[] cps = CodePoints(hex);
            if (cps.Length % 2 != 0)
            {
                GodotLog.Error("Hexadecimal string of uneven length.");
                return new byte[0];
            }
            var outBytes = new byte[cps.Length / 2];
            for (int i = 0; i < outBytes.Length; i++)
            {
                int first = HexValue(cps[2 * i]), second = HexValue(cps[2 * i + 1]);
                if (first < 0)
                {
                    GodotLog.Error("Invalid hexadecimal character \"" + Chr(cps[2 * i]) + "\" at index " + Chr(2 * i) + ".");
                    return new byte[0];
                }
                if (second < 0)
                {
                    GodotLog.Error("Invalid hexadecimal character \"" + Chr(cps[2 * i + 1]) + "\" at index " + Chr(2 * i) +
                                   Chr(1) + ".");
                    return new byte[0];
                }
                outBytes[i] = (byte)(first * 16 + second);
            }
            return outBytes;
        }

        static int HexValue(int c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        /// Marshalls.raw_to_base64(): standard base64 with "=" padding, no line breaks. An empty array gives ""
        /// and Godot's error (its ERR_FAIL_COND_V on the empty result; Marshalls.utf8_to_base64("") gives "" quietly).
        public static string Base64(byte[] b)
        {
            if (b == null || b.Length == 0)
            {
                GodotLog.Error(Base64EmptyError);
                return "";
            }
            return Convert.ToBase64String(b);
        }

        internal const string Base64EmptyError = "Condition \"ret.is_empty()\" is true. Returning: ret";

        const string Base64Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

        internal const string Base64Error = "Condition \"CryptoCore::b64_decode(&w[0], buf.size(), &arr_len, (unsigned " +
            "char *)cstr.get_data(), strlen) != OK\" is true. Returning: Vector<uint8_t>()";

        /// Marshalls.base64_to_raw(): mbedtls's decoder as Godot calls it. Godot first makes the text ASCII
        /// (each other code point a space), then mbedtls allows spaces only at the end of a line or of the text,
        /// line ends ("\n" or "\r\n") anywhere, at most two "=" and only at the end, and needs whole blocks of
        /// four. Anything else: [] and Godot's error. A NUL character counts as a bad character.
        public static byte[] FromBase64(string s)
        {
            int[] cps = CodePoints(s);
            int slen = cps.Length;
            var src = new byte[slen];
            for (int k = 0; k < slen; k++) src[k] = cps[k] <= 0x7F ? (byte)cps[k] : (byte)0x20;
            long dlen = (long)slen / 4 * 3 + 1;   // Godot's buffer: length() / 4 * 3 + 1

            // mbedtls_base64_decode's first pass: check the text and count the digits and "=".
            int i, n = 0, equals = 0;
            for (i = 0; i < slen; i++)
            {
                bool spaces = false;
                while (i < slen && src[i] == ' ')
                {
                    i++;
                    spaces = true;
                }
                if (i == slen) break;   // spaces at the end are fine
                if (slen - i >= 2 && src[i] == '\r' && src[i + 1] == '\n') continue;
                if (src[i] == '\n') continue;
                if (spaces) return Base64Failed();   // a space inside a line
                if (src[i] == '=')
                {
                    if (++equals > 2) return Base64Failed();
                }
                else
                {
                    if (equals != 0 || Base64Digits.IndexOf((char)src[i]) < 0) return Base64Failed();
                }
                n++;
            }
            if (n % 4 != 0 || (n - equals) % 4 == 1) return Base64Failed();
            if (n == 0) return new byte[0];
            int outLen = n / 4 * 3 - equals;
            if (dlen < outLen) return Base64Failed();

            // The second pass: decode every block of four over the same characters.
            var result = new byte[outLen];
            int at = 0, digits = 0, eq = 0;
            uint x = 0;
            for (int k = 0; k < i; k++)
            {
                byte c = src[k];
                if (c == '\r' || c == '\n' || c == ' ') continue;
                x <<= 6;
                if (c == '=') eq++;
                else x |= (uint)Base64Digits.IndexOf((char)c);
                if (++digits == 4)
                {
                    digits = 0;
                    result[at++] = (byte)(x >> 16);
                    if (eq <= 1) result[at++] = (byte)(x >> 8);
                    if (eq <= 0) result[at++] = (byte)x;
                }
            }
            return result;
        }

        static byte[] Base64Failed()
        {
            GodotLog.Error(Base64Error);
            return new byte[0];
        }

        /// uri_encode(): every UTF-8 byte but A-Z a-z 0-9 _ . - ~ as %XX (uppercase hex).
        public static string UriEncode(string s)
        {
            byte[] bytes = Utf8(s);
            var sb = new StringBuilder(bytes.Length);
            const string digits = "0123456789ABCDEF";
            foreach (byte b in bytes)
            {
                if (b == '.' || b == '-' || b == '~' || b == '_' || (b >= '0' && b <= '9') || (b >= 'a' && b <= 'z') ||
                    (b >= 'A' && b <= 'Z'))
                {
                    sb.Append((char)b);
                }
                else sb.Append('%').Append(digits[b >> 4]).Append(digits[b & 15]);
            }
            return sb.ToString();
        }

        /// c_escape(): \\ \a \b \f \n \r \t \v \' \" (not ?, and nothing else).
        public static string CEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            GV.CEscape(sb, s);
            return sb.ToString();
        }

        /// json_escape(): \\ \b \f \n \r \t \v \" (what JSON.stringify writes inside quotes; \a stays as it is).
        public static string JsonEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            GodotJson.JsonEscape(sb, s);
            return sb.ToString();
        }

        // --- numbers ------------------------------------------------------------------------------------------------

        /// String.num(v, decimals): see GodotNumbers.Num (decimals < 0: about 14 significant digits).
        public static string Num(double v, int decimals = -1) => GodotNumbers.Num(v, decimals);

        /// to_int(): every ASCII digit before the first "." (other characters skipped; a "-" before the first
        /// non-zero digit flips the sign). Past int64: with up to 19 digits it wraps without a word, with 20 or
        /// more (leading zeros count) Godot prints an error and gives INT64_MAX / INT64_MIN (GodotNumbers.ToInt).
        public static long ToInt(string s) => GodotNumbers.ToInt(s);

        /// to_float(): Godot's own strtod from the start of the text ("" and texts with no number give 0).
        public static double ToFloat(string s) => GodotNumbers.ToFloat(s);

        /// pad_zeros(digits): zeros before the first digit until the digits before the "." (or the end) are
        /// `digits` code points long. Godot counts every code point from the first digit to the "." ("1e5"
        /// counts 3) and pads texts without digits at their end ("abc" -> "abc00").
        public static string PadZeros(string s, int digits)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int[] cps = CodePoints(s);
            int end = Array.IndexOf(cps, (int)'.');
            if (end == -1) end = cps.Length;
            if (end == 0) return s;
            int begin = 0;
            while (begin < end && !(cps[begin] >= '0' && cps[begin] <= '9')) begin++;
            int zeros = digits - (end - begin);
            if (zeros <= 0) return s;
            int at = Utf16Index(s, 0, begin);
            return s.Substring(0, at) + new string('0', zeros) + s.Substring(at);
        }

        /// pad_decimals(digits): exactly `digits` code points after the first "." (cut or zero-padded; a "."
        /// added when there is none); digits <= 0 cuts at the "." (a text without one stays as it is).
        public static string PadDecimals(string s, int digits)
        {
            s = s ?? "";
            int length = Length(s);
            int c = IndexOfCodePoint(s, '.');
            if (c == -1)
            {
                if (digits <= 0) return s;
                s += ".";
                length++;
                c = length - 1;
            }
            else if (digits <= 0)
            {
                return Substr(s, 0, c);
            }
            if (length - (c + 1) > digits) return Substr(s, 0, c + digits + 1);
            return s + new string('0', digits - length + (c + 1));
        }

        // The code point index of the first ch (a BMP character), -1 when there is none.
        static int IndexOfCodePoint(string s, char ch)
        {
            int at = s.IndexOf(ch);
            return at < 0 ? -1 : Length(s.Substring(0, at));
        }

        /// is_valid_int(): digits only, after one optional "+" or "-" (not alone); no size limit.
        public static bool IsValidInt(string s)
        {
            if (string.IsNullOrEmpty(s) || !IsAscii(s)) return false;
            int from = s.Length != 1 && (s[0] == '+' || s[0] == '-') ? 1 : 0;
            for (int i = from; i < s.Length; i++)
            {
                if (!GodotNumbers.IsDigit(s[i])) return false;
            }
            return true;
        }

        /// is_valid_float(): an optional sign, digits with at most one ".", then "e" or "E" with an optional
        /// sign and digits; at least one digit before the exponent. Godot accepts "1.", ".5", "1e" and "1e+",
        /// and not "inf" or "nan".
        public static bool IsValidFloat(string s)
        {
            if (string.IsNullOrEmpty(s) || !IsAscii(s)) return false;
            int from = s[0] == '+' || s[0] == '-' ? 1 : 0;
            bool exponentFound = false, periodFound = false, signFound = false, exponentValuesFound = false, numbersFound = false;
            for (int i = from; i < s.Length; i++)
            {
                char c = s[i];
                if (GodotNumbers.IsDigit(c))
                {
                    if (exponentFound) exponentValuesFound = true;
                    else numbersFound = true;
                }
                else if (numbersFound && !exponentFound && (c == 'e' || c == 'E')) exponentFound = true;
                else if (!periodFound && !exponentFound && c == '.') periodFound = true;
                else if ((c == '-' || c == '+') && exponentFound && !exponentValuesFound && !signFound) signFound = true;
                else return false;
            }
            return numbersFound;
        }

        /// is_valid_hex_number(with_prefix): hex digits (either case) after one optional "+" or "-" (not alone);
        /// with_prefix also needs "0x" (lowercase x) and at least one digit after it.
        public static bool IsValidHexNumber(string s, bool withPrefix = false)
        {
            if (string.IsNullOrEmpty(s) || !IsAscii(s)) return false;
            int len = s.Length;
            int from = len != 1 && (s[0] == '+' || s[0] == '-') ? 1 : 0;
            if (withPrefix)
            {
                if (len < 3 || s[from] != '0' || s[from + 1] != 'x') return false;
                from += 2;
                if (from >= len) return false;
            }
            for (int i = from; i < len; i++)
            {
                if (HexValue(s[i]) < 0) return false;
            }
            return true;
        }

        /// hex_to_int(): an optional "-" (not "+"), an optional "0x" / "0X" (when the whole text is longer than
        /// 2), then hex digits; a NUL ends it. Another character: Godot's error and 0. Past int64: Godot's
        /// error and INT64_MAX / INT64_MIN (exactly -0x8000000000000000 is fine).
        public static long HexToInt(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int[] cps = CodePoints(s);
            int p = 0;
            long sign = cps[0] == '-' ? -1 : 1;
            if (sign < 0) p++;
            if (cps.Length > 2 && At(cps, p) == '0' && (At(cps, p + 1) == 'x' || At(cps, p + 1) == 'X')) p += 2;
            long hex = 0;
            const long limit = long.MaxValue / 16, minHigh = (long.MaxValue >> 4) + 1;
            for (; p < cps.Length && cps[p] != 0; p++)
            {
                int ch = cps[p];
                int value = HexValue(ch);
                if (value < 0)
                {
                    GodotLog.Error("Invalid hexadecimal notation character \"" + Chr(ch) + "\" (U+" + Hex4(ch) +
                                   ") in string \"" + s + "\".");
                    return 0;
                }
                // Godot's overflow check, with its special case so INT64_MIN is not an error.
                bool overflow = (hex > limit && (sign == 1 || (sign == -1 && hex != minHigh))) ||
                                (sign == -1 && hex == minHigh && ch != '0');
                if (overflow)
                {
                    GodotLog.Error("Cannot represent " + s + " as a 64-bit signed integer, since the value is " +
                                   (sign == 1 ? "too large." : "too small."));
                    return sign == 1 ? long.MaxValue : long.MinValue;
                }
                hex = unchecked(hex * 16 + value);
            }
            return unchecked(hex * sign);
        }

        static int At(int[] cps, int i) => i < cps.Length ? cps[i] : 0;

        // "%04X": uppercase hex, at least 4 digits.
        static string Hex4(int v)
        {
            const string digits = "0123456789ABCDEF";
            var sb = new StringBuilder(8);
            for (int shift = 28; shift >= 0; shift -= 4)
            {
                int d = (v >> shift) & 15;
                if (d != 0 || sb.Length > 0 || shift < 16) sb.Append(digits[d]);
            }
            return sb.ToString();
        }

        static bool IsAscii(string s)
        {
            foreach (char c in s)
            {
                if (c > 0x7F) return false;
            }
            return true;
        }

        // --- text ---------------------------------------------------------------------------------------------------

        /// to_upper(): Unicode's simple uppercase of each code point (one to one: U+00DF sharp s stays, U+0131
        /// dotless i becomes "I").
        public static string ToUpper(string s) => MapCase(s, GodotCaseTable.Upper, true);

        /// to_lower(): Unicode's simple lowercase of each code point (U+0130 dotted capital I becomes "i").
        public static string ToLower(string s) => MapCase(s, GodotCaseTable.Lower, false);

        static string MapCase(string s, int[] table, bool upper)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = null;
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                int units = 1, cp, mapped;
                if (c < 0x80)
                {
                    cp = c;
                    mapped = upper ? (c >= 'a' && c <= 'z' ? c - 32 : c) : (c >= 'A' && c <= 'Z' ? c + 32 : c);
                }
                else if (char.IsSurrogate(c))
                {
                    cp = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? char.ConvertToUtf32(c, s[i + 1]) : -1;
                    if (cp >= 0) units = 2;
                    mapped = cp >= 0 ? CaseOf(table, cp) : -1;   // a lone surrogate stays as it is
                }
                else
                {
                    cp = c;
                    mapped = CaseOf(table, cp);
                }
                if (mapped != cp && sb == null)
                {
                    sb = new StringBuilder(s.Length);
                    sb.Append(s, 0, i);
                }
                if (sb != null)
                {
                    if (mapped == cp || cp < 0) sb.Append(s, i, units);
                    else AppendCodePoint(sb, mapped);
                }
                i += units;
            }
            return sb == null ? s : sb.ToString();
        }

        // What a GodotCaseTable table does to a code point: the run with the last first <= cp, if cp is in it.
        internal static int CaseOf(int[] table, int cp)
        {
            int lo = 0, hi = table.Length / 4 - 1, found = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (table[mid * 4] <= cp)
                {
                    found = mid;
                    lo = mid + 1;
                }
                else hi = mid - 1;
            }
            if (found < 0) return cp;
            int at = found * 4;
            if (cp > table[at + 1] || (cp - table[at]) % table[at + 2] != 0) return cp;
            return cp + table[at + 3];
        }

        /// strip_edges(left, right): removes the characters <= U+0020 (spaces, tabs, line ends and the other
        /// control characters; not U+00A0 or U+3000) from the chosen ends.
        public static string StripEdges(string s, bool left = true, bool right = true)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int beg = 0, end = s.Length;
            if (left)
            {
                while (beg < s.Length && s[beg] <= ' ') beg++;
            }
            if (right)
            {
                while (end > 0 && s[end - 1] <= ' ') end--;
            }
            if (beg == 0 && end == s.Length) return s;
            return end > beg ? s.Substring(beg, end - beg) : "";
        }

        /// split(delimiter, allow_empty, maxsplit): "" gives [""] (or [] without allow_empty); an empty
        /// delimiter splits every code point; maxsplit > 0 stops after that many parts and puts the rest of the
        /// text in the last one.
        public static List<string> Split(string s, string delimiter, bool allowEmpty = true, int maxsplit = 0)
        {
            var ret = new List<string>();
            if (string.IsNullOrEmpty(s))
            {
                if (allowEmpty) ret.Add("");
                return ret;
            }
            int[] cps = CodePoints(s);
            int[] splitter = CodePoints(delimiter);
            int len = cps.Length;
            int from = 0;
            while (true)
            {
                int end;
                if (splitter.Length == 0) end = from + 1;
                else
                {
                    end = Find(cps, splitter, from);
                    if (end < 0) end = len;
                }
                if (allowEmpty || end > from)
                {
                    if (maxsplit <= 0) ret.Add(FromCodePoints(cps, from, end - from));
                    else
                    {
                        // Put the rest of the string and leave the loop.
                        if (maxsplit == ret.Count)
                        {
                            ret.Add(FromCodePoints(cps, from, len - from));
                            break;
                        }
                        // Otherwise push items until the positive limit is reached.
                        ret.Add(FromCodePoints(cps, from, end - from));
                    }
                }
                if (end == len) break;
                from = end + splitter.Length;
            }
            return ret;
        }

        // String::find on code points: the first index >= from where what starts, -1 when there is none.
        static int Find(int[] cps, int[] what, int from)
        {
            for (int i = from; i + what.Length <= cps.Length; i++)
            {
                int k = 0;
                while (k < what.Length && cps[i + k] == what[k]) k++;
                if (k == what.Length) return i;
            }
            return -1;
        }

        /// lpad(min_length, character): `character` repeated in front until the text is min_length code points
        /// long (the whole pad text each time, so "x".lpad(4, "ab") is "abababx").
        public static string Lpad(string s, int minLength, string character = " ") => Pad(s ?? "", minLength, character, true);

        /// rpad(min_length, character): as Lpad, at the end.
        public static string Rpad(string s, int minLength, string character = " ") => Pad(s ?? "", minLength, character, false);

        static string Pad(string s, int minLength, string character, bool before)
        {
            int padding = minLength - Length(s);
            if (padding <= 0 || string.IsNullOrEmpty(character)) return s;
            var sb = new StringBuilder(s.Length + padding * character.Length);
            if (!before) sb.Append(s);
            for (int i = 0; i < padding; i++) sb.Append(character);
            if (before) sb.Append(s);
            return sb.ToString();
        }
    }
}
