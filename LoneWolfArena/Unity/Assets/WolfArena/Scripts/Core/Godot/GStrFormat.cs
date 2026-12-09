// GDScript's  "format" % arguments  (Godot 4.7.2's String::sprintf and the % operator around it), checked against
// Goldens/Core/format.json and float_text.json's format columns. Ported from Godot's core/string/ustring.cpp
// (sprintf, num_uint64, lpad / rpad, pad_decimals) and core/variant/variant_op.h (OperatorEvaluatorStringFormat).
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// Godot's quirks are kept (port the behaviour, PLAN 2.4): the "u" flag stays on for the rest of the format
// ("%ux %x" % [-1, -1] is "ffffffff ffffffff"), "%0-5d" pads with zeros on the RIGHT ("42000"), the infinities
// are padded with spaces and the sign put in front of them ("%05.1f" % -INF is "- inf"), "%c" % 0 is U+FFFD,
// and "%x" / "%d" turn a float into an int64 the way Godot's x86-64 build does (NaN and floats past int64 give
// INT64_MIN), "%c" and "*" into an int32 the same way.
using System;
using System.Text;

namespace WolfArena.Core
{
    public static partial class GStr
    {
        /// GDScript's  fmt % [args]  (String.sprintf): %s (str()), %d %o %x %X (int64; "u" for unsigned), %f,
        /// %c (a code point or a one-character string), %v (GVec2 / GVec3), %%, and the flags "-" "+" "0",
        /// widths, ".N" decimals, "*" (the width or decimals from the next argument) and "N$" (argument N, from
        /// 1). args are the GDScript array's items; Format(fmt, null) is  fmt % null.
        /// This is the typed % (a String format and an Array, as the game's "text %d" % [x] always is, or a value
        /// of a known type): Godot's validated operator, the same in the editor, a debug and a release build. At
        /// an error ("not enough arguments for format string", "a number is required", ...) it logs
        /// "String formatting error: <error>." and gives the format unchanged, and the caller goes on
        /// (format.json's typed_out / typed_log). FormatOrThrow is the % with an untyped operand.
        public static string Format(string fmt, params object[] args)
        {
            string f = fmt ?? "";
            string error = Sprintf(f, args ?? new object[] { null }, out string text);
            if (error == null) return text;
            GodotLog.Error("String formatting error: " + error + ".");
            return f;
        }

        /// The % with an untyped (Variant) operand as the editor (PLAN 3.5's reference build) and a debug build run
        /// it: at an error Godot stops the GDScript function ("SCRIPT ERROR: <error> in operator '%'."); here that
        /// is an InvalidOperationException with Godot's text, "<error> in operator '%'." (format.json's out / log).
        /// A release build does not stop there, and what it gives depends on the types that % saw first, so for a
        /// port of the shipped game Format is the one to use; this one is for code that ports such a stop.
        public static string FormatOrThrow(string fmt, params object[] args)
        {
            string error = Sprintf(fmt ?? "", args ?? new object[] { null }, out string text);
            if (error != null) throw new InvalidOperationException(error + " in operator '%'.");
            return text;
        }

        internal const string ZeroFlagIgnored = "'0' flag ignored with '-' flag in string format";

        // String::sprintf: null and the text, or the error text.
        static string Sprintf(string fmt, object[] values, out string text)
        {
            text = null;
            var formatted = new StringBuilder(fmt.Length + 16);
            var used = new bool[values.Length];
            bool inFormat = false;
            int valueIndex = 0;
            int minChars = 0, minDecimals = 0, position = 0;
            bool inDecimals = false, padWithZeros = false, leftJustified = false, showSign = false, asUnsigned = false;

            foreach (char c in fmt)
            {
                if (c == '\0') break;   // Godot's loop ends at a NUL
                if (!inFormat)
                {
                    if (c == '%')
                    {
                        // Start of format, reset all (but "u": Godot never resets it).
                        inFormat = true;
                        minChars = 0;
                        minDecimals = 6;
                        padWithZeros = false;
                        leftJustified = false;
                        showSign = false;
                        inDecimals = false;
                        position = 0;
                    }
                    else formatted.Append(c);
                    continue;
                }

                // The argument this conversion takes: argument N of "N$", else the next one in order.
                int at = position > 0 ? position - 1 : valueIndex;
                switch (c)
                {
                    case '%':   // %% is %
                        formatted.Append('%');
                        inFormat = false;
                        break;

                    case 'd':   // integer (signed)
                    case 'o':   // octal
                    case 'x':   // hexadecimal (lowercase)
                    case 'X':   // hexadecimal (uppercase)
                    {
                        if (at >= values.Length) return NotEnoughArguments;
                        object v = values[at];
                        if (!GV.IsNum(v)) return "a number is required";
                        long value = GV.Int(v);
                        int radix = c == 'd' ? 10 : c == 'o' ? 8 : 16;
                        string str;
                        if (!asUnsigned)
                        {
                            // The magnitude: INT64_MIN's is 2^63.
                            ulong magnitude = value < 0 ? unchecked(0UL - (ulong)value) : (ulong)value;
                            str = NumUInt64(magnitude, radix, c == 'X');
                        }
                        else
                        {
                            ulong u = unchecked((ulong)value);
                            // In unsigned hex, if the value fits in 32 bits, trim it down to that.
                            if (radix == 16 && value < 0 && value >= int.MinValue) u &= 0xFFFFFFFFUL;
                            str = NumUInt64(u, radix, c == 'X');
                        }
                        int numberLength = str.Length;
                        bool negative = value < 0 && !asUnsigned;
                        int padCount = negative || showSign ? minChars - 1 : minChars;
                        string padChar = padWithZeros ? "0" : " ";
                        str = leftJustified ? Rpad(str, padCount, padChar) : Lpad(str, padCount, padChar);
                        if (showSign || negative)
                        {
                            string signChar = negative ? "-" : "+";
                            str = leftJustified ? signChar + str : str.Insert(padWithZeros ? 0 : str.Length - numberLength, signChar);
                        }
                        formatted.Append(str);
                        Took(used, at, position, ref valueIndex);
                        inFormat = false;
                        break;
                    }

                    case 'f':   // float
                    {
                        if (at >= values.Length) return NotEnoughArguments;
                        object v = values[at];
                        if (!GV.IsNum(v)) return "a number is required";
                        double value = GV.Float(v);
                        bool negative = BitConverter.DoubleToInt64Bits(value) < 0;   // signbit: -0.0 too
                        formatted.Append(FloatText(Math.Abs(value), negative, showSign, minChars, minDecimals, padWithZeros, leftJustified));
                        Took(used, at, position, ref valueIndex);
                        inFormat = false;
                        break;
                    }

                    case 'v':   // Vector2 / Vector3
                    {
                        if (at >= values.Length) return NotEnoughArguments;
                        double[] components = VectorComponents(values[at]);
                        if (components == null) return "%v requires a vector type (Vector2/3/4/2i/3i/4i)";
                        formatted.Append('(');
                        for (int i = 0; i < components.Length; i++)
                        {
                            double value = components[i];
                            // Godot's %v shows no "+" and signs only values below 0 (not -0.0).
                            formatted.Append(FloatText(Math.Abs(value), value < 0, false, minChars, minDecimals, padWithZeros, leftJustified));
                            if (i < components.Length - 1) formatted.Append(", ");
                        }
                        formatted.Append(')');
                        Took(used, at, position, ref valueIndex);
                        inFormat = false;
                        break;
                    }

                    case 's':   // str()
                    {
                        if (at >= values.Length) return NotEnoughArguments;
                        string str = GV.Str(values[at]);
                        formatted.Append(leftJustified ? Rpad(str, minChars) : Lpad(str, minChars));
                        Took(used, at, position, ref valueIndex);
                        inFormat = false;
                        break;
                    }

                    case 'c':   // a character
                    {
                        if (at >= values.Length) return NotEnoughArguments;
                        object v = values[at];
                        string str;
                        if (GV.IsNum(v))
                        {
                            int value = ToInt32(v);
                            if (value < 0) return "unsigned integer is lower than minimum";
                            if (value >= 0xD800 && value <= 0xDFFF) return "unsigned integer is invalid Unicode character";
                            if (value > 0x10FFFF) return "unsigned integer is greater than maximum";
                            str = Chr(value);
                        }
                        else if (v is string one && Length(one) == 1) str = one;
                        else return "%c requires number or single-character string";
                        formatted.Append(leftJustified ? Rpad(str, minChars) : Lpad(str, minChars));
                        Took(used, at, position, ref valueIndex);
                        inFormat = false;
                        break;
                    }

                    case '-':   // left justify
                        leftJustified = true;
                        break;

                    case '+':   // show + if positive
                        showSign = true;
                        break;

                    case 'u':   // treat as unsigned (for int / hex)
                        asUnsigned = true;
                        break;

                    case '0':
                    case '1':
                    case '2':
                    case '3':
                    case '4':
                    case '5':
                    case '6':
                    case '7':
                    case '8':
                    case '9':
                    {
                        int n = c - '0';
                        if (inDecimals) minDecimals = unchecked(minDecimals * 10 + n);
                        else if (c == '0' && minChars == 0)
                        {
                            if (leftJustified) GodotLog.Warn(ZeroFlagIgnored);
                            else padWithZeros = true;
                        }
                        else minChars = unchecked(minChars * 10 + n);
                        break;
                    }

                    case '.':   // float / vector separator
                        if (inDecimals) return "too many decimal points in format";
                        inDecimals = true;
                        minDecimals = 0;   // we want to add the value manually
                        break;

                    case '$':   // "N$": the digits so far name the argument (0 or none: the next one)
                        position = minChars;
                        minChars = 0;
                        break;

                    case '*':   // dynamic width or decimals, from an argument
                    {
                        if (at >= values.Length) return NotEnoughArguments;
                        object v = values[at];
                        bool vector = v is GVec2 || v is GVec3;
                        if (!GV.IsNum(v) && !vector) return "* wants number or vector";
                        int size = vector ? 0 : ToInt32(v);   // Godot's int of a vector is 0
                        if (inDecimals) minDecimals = size;
                        else minChars = size;
                        Took(used, at, position, ref valueIndex);
                        break;
                    }

                    default:
                        return "unsupported format character";
                }
            }

            if (inFormat) return "incomplete format";
            foreach (bool u in used)
            {
                if (!u) return "not all arguments converted during string formatting";
            }
            text = formatted.ToString();
            return null;
        }

        const string NotEnoughArguments = "not enough arguments for format string";

        // An argument was taken: mark it, and move to the next one unless it was named with "N$".
        static void Took(bool[] used, int at, int position, ref int valueIndex)
        {
            used[at] = true;
            if (position <= 0) valueIndex++;
        }

        // %f and each %v component: String::num(|x|, decimals), the decimals padded out (not for NaN and the
        // infinities, which are never padded with zeros either), then the width, then the sign.
        static string FloatText(double magnitude, bool negative, bool showSign, int minChars, int minDecimals,
                                bool padWithZeros, bool leftJustified)
        {
            string str = GodotNumbers.Num(magnitude, minDecimals);
            bool finite = !double.IsNaN(magnitude) && !double.IsInfinity(magnitude);
            if (finite) str = PadDecimals(str, minDecimals);
            int initialLength = str.Length;
            int padCount = negative || showSign ? minChars - 1 : minChars;
            string padChar = padWithZeros && finite ? "0" : " ";
            str = leftJustified ? Rpad(str, padCount, padChar) : Lpad(str, padCount, padChar);
            if (showSign || negative)
            {
                string signChar = negative ? "-" : "+";
                str = leftJustified ? signChar + str : str.Insert(padWithZeros ? 0 : str.Length - initialLength, signChar);
            }
            return str;
        }

        // A Vector2's / Vector3's float32 components as doubles, null for anything else.
        static double[] VectorComponents(object v)
        {
            switch (v)
            {
                case GVec2 a: return new double[] { a.x, a.y };
                case GVec3 b: return new double[] { b.x, b.y, b.z };
                default: return null;
            }
        }

        // Variant's int (32-bit) of a number: an int64's low 32 bits, a float as C++'s (int) on x86-64
        // (cvttsd2si: NaN and floats outside int32 give INT32_MIN).
        static int ToInt32(object v)
        {
            if (GV.TypeOf(v) == GV.T.Float)
            {
                double d = GV.Float(v);
                if (double.IsNaN(d) || d <= -2147483649.0 || d >= 2147483648.0) return int.MinValue;
                return (int)d;
            }
            return unchecked((int)GV.Int(v));
        }

        // String::num_uint64(v, radix, capitalize_hex).
        static string NumUInt64(ulong v, int radix, bool upper)
        {
            if (v == 0) return "0";
            string digits = upper ? "0123456789ABCDEF" : "0123456789abcdef";
            var buf = new char[64];
            int i = buf.Length;
            while (v != 0)
            {
                buf[--i] = digits[(int)(v % (ulong)radix)];
                v /= (ulong)radix;
            }
            return new string(buf, i, buf.Length - i);
        }
    }
}
