// Godot 4.7.2's Color in plain C#: four 32-bit float channels and Godot's own formulas, bit for bit: checked
// against Goldens/Core/color.json (made by Godot itself with Goldens/Core/make_core.gd). Ported from Godot's
// core/math/color.h and color.cpp.
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur.
//
// FLOAT32: see GodotReal.cs (each operation one float32 rounding, cast back to float at every step). A GDScript
// float (a double) narrows to float32 where Godot narrows it (a channel, a weight, an amount); the caller casts it,
// and casts its own float arithmetic too, or Unity's Mono may pass the unrounded double in.
//
// HTML CODES. Color.html(code) reads "rgb", "rgba", "rrggbb" or "rrggbbaa", with or without a leading "#"; any
// other length is Godot's error "Invalid color code: <code>." and (0, 0, 0, 1). Its digits are read as Godot
// reads them: each character narrowed to its low 8 bits (so "İıŦ" reads as "01f", a valid colour),
// a non-digit as -1, so a pair whose first digit is good and second bad gives 16 * d - 1 ("1g0000": red 15/255)
// without an error; only a channel below 0 is the error. html_is_valid(code) is stricter: every character a hex
// digit, by its whole code point. Lengths count code points as Godot's String does (an emoji is one).
//
// to_html() writes round(c * 255) of each channel, clamped to 0..255, as two lowercase hex digits; a channel whose
// round(c * 255) no int holds (NaN, INF, past 2^31) gives "00", as Godot's x86-64 build writes it (see
// GodotReal.ToInt32).
//
// == is Godot's (each channel exactly); Equals and GetHashCode are C#'s (a NaN equals a NaN).
using System;
using System.Text;

namespace WolfArena.Core
{
    /// Godot's Color (r, g, b, a: 0..1 for the colours a screen shows; 32-bit floats) with Color.html and the
    /// helpers the game's code uses.
    public struct GColor : IEquatable<GColor>
    {
        public float r, g, b, a;

        public GColor(float r, float g, float b, float a = 1f)
        {
            this.r = r;
            this.g = g;
            this.b = b;
            this.a = a;
        }

        public static readonly GColor WHITE = new GColor(1f, 1f, 1f, 1f);
        public static readonly GColor BLACK = new GColor(0f, 0f, 0f, 1f);
        /// Godot's TRANSPARENT is white with alpha 0.
        public static readonly GColor TRANSPARENT = new GColor(1f, 1f, 1f, 0f);

        public static bool operator ==(GColor p, GColor q) => p.r == q.r && p.g == q.g && p.b == q.b && p.a == q.a;
        public static bool operator !=(GColor p, GColor q) => !(p == q);

        public bool Equals(GColor other) => r.Equals(other.r) && g.Equals(other.g) && b.Equals(other.b) && a.Equals(other.a);
        public override bool Equals(object obj) => obj is GColor other && Equals(other);
        public override int GetHashCode() =>
            unchecked(((r.GetHashCode() * 397 ^ g.GetHashCode()) * 397 ^ b.GetHashCode()) * 397 ^ a.GetHashCode());

        // --- html codes ----------------------------------------------------------------------------------------

        /// Color.html(code) (and Color(code) for a valid code): see HTML CODES above. A null code is "".
        public static GColor Html(string rgba)
        {
            string code = rgba ?? "";
            int[] cps = CodePoints(code);
            if (cps.Length == 0) return new GColor(0f, 0f, 0f, 1f);
            int from = cps[0] == '#' ? 1 : 0;
            int len = cps.Length - from;
            bool alpha;
            if (len == 8 || len == 4) alpha = true;
            else if (len == 6 || len == 3) alpha = false;
            else return Invalid(code);
            float cr, cg, cb, ca = 1f;
            if (len < 5)
            {
                cr = (float)(Digit(cps, from) / 15f);
                cg = (float)(Digit(cps, from + 1) / 15f);
                cb = (float)(Digit(cps, from + 2) / 15f);
                if (alpha) ca = (float)(Digit(cps, from + 3) / 15f);
            }
            else
            {
                cr = (float)(Pair(cps, from) / 255f);
                cg = (float)(Pair(cps, from + 2) / 255f);
                cb = (float)(Pair(cps, from + 4) / 255f);
                if (alpha) ca = (float)(Pair(cps, from + 6) / 255f);
            }
            if (cr < 0f || cg < 0f || cb < 0f || ca < 0f) return Invalid(code);
            return new GColor(cr, cg, cb, ca);
        }

        /// Color.html_is_valid(code): 3, 4, 6 or 8 hex digits after an optional "#".
        public static bool HtmlIsValid(string code)
        {
            int[] cps = CodePoints(code ?? "");
            if (cps.Length == 0) return false;
            int from = cps[0] == '#' ? 1 : 0;
            int len = cps.Length - from;
            if (!(len == 3 || len == 4 || len == 6 || len == 8)) return false;
            for (int i = from; i < cps.Length; i++)
            {
                int c = cps[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        static GColor Invalid(string code)
        {
            GodotLog.Error("Invalid color code: " + code + ".");
            return new GColor(0f, 0f, 0f, 1f);
        }

        // Godot's _parse_col4: the character narrowed to a C char (its low 8 bits), then a hex digit's value or -1.
        static int Digit(int[] cps, int i)
        {
            int c = cps[i] & 0xFF;
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        // Godot's _parse_col8: two digits, 16 * first + second (a bad digit counts -1).
        static int Pair(int[] cps, int i) => Digit(cps, i) * 16 + Digit(cps, i + 1);

        // The code points of s, as Godot's String holds them (a lone surrogate as U+FFFD, as GStr reads it).
        static int[] CodePoints(string s)
        {
            var cps = new int[s.Length];
            int n = 0;
            int i = 0;
            while (i < s.Length)
            {
                cps[n++] = GStr.CodePointAt(s, i, out int units);
                i += units;
            }
            Array.Resize(ref cps, n);
            return cps;
        }

        /// to_html(with_alpha): "rrggbbaa" (or "rrggbb"), lowercase: see to_html() above.
        public string ToHtml(bool withAlpha = true)
        {
            var sb = new StringBuilder(8);
            Hex(sb, r);
            Hex(sb, g);
            Hex(sb, b);
            if (withAlpha) Hex(sb, a);
            return sb.ToString();
        }

        // Godot's _to_hex: round(v * 255) as an int, clamped to 0..255, two lowercase hex digits.
        static void Hex(StringBuilder sb, float v)
        {
            int n = GodotReal.ToInt32(GodotReal.Round((float)(v * 255f)));
            if (n < 0) n = 0;
            else if (n > 255) n = 255;
            const string digits = "0123456789abcdef";
            sb.Append(digits[n >> 4]).Append(digits[n & 0xF]);
        }

        // --- helpers -------------------------------------------------------------------------------------------

        /// lerp(to, t): each channel (alpha too) from + (to - from) * t.
        public GColor Lerp(GColor to, float t) => new GColor(
            GodotReal.Lerp(r, to.r, t), GodotReal.Lerp(g, to.g, t), GodotReal.Lerp(b, to.b, t), GodotReal.Lerp(a, to.a, t));

        /// darkened(amount): r, g and b times (1 - amount); alpha kept.
        public GColor Darkened(float amount)
        {
            float keep = (float)(1f - amount);
            return new GColor((float)(r * keep), (float)(g * keep), (float)(b * keep), a);
        }

        /// lightened(amount): r, g and b moved amount of the way to 1; alpha kept.
        public GColor Lightened(float amount) => new GColor(
            (float)(r + (float)((float)(1f - r) * amount)),
            (float)(g + (float)((float)(1f - g) * amount)),
            (float)(b + (float)((float)(1f - b) * amount)),
            a);

        /// Color(c, alpha): the same colour with another alpha.
        public GColor WithAlpha(float alpha) => new GColor(r, g, b, alpha);

        /// is_equal_approx(o): each channel is_equal_approx (a tolerance relative to this one's channel).
        public bool IsEqualApprox(GColor o) =>
            GodotReal.IsEqualApprox(r, o.r) && GodotReal.IsEqualApprox(g, o.g) && GodotReal.IsEqualApprox(b, o.b) &&
            GodotReal.IsEqualApprox(a, o.a);
    }
}
