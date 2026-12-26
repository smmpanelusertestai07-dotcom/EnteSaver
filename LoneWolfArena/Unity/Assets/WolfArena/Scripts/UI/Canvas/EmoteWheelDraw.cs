// The wheel of the emotes as a match, the lobby and the page EMOTES draw it (Core.Rules' EmoteWheel says which field is
// where): a dark disc with eight fields, the first at the top, in each the picture of its emote and its name, the chosen
// one teal; the middle picks nothing. And the button's sign, a laughing face. Allocates nothing.
using System;
using UnityEngine;
using WolfArena.Core.Rules.Character;

namespace WolfArena.UI
{
    public static class EmoteWheelDraw
    {
        /// Parts of the wheel's radius: the middle that picks nothing, a field's own middle, a picture's side.
        public const float MIDDLE = 0.27f, FIELD = 0.655f, PICTURE = 0.35f;
        const int ARC = 7;                                   // points of a field's outer edge, and of its inner one

        static readonly Vector2[] field = new Vector2[ARC * 2];
        static readonly Vector2[] mouth = new Vector2[9];
        static readonly string[] pictures = Pictures();

        static string[] Pictures()
        {
            var n = new string[Emotes.Count];
            for (int e = 0; e < n.Length; e++)
                n[e] = "emote_" + Emotes.Id(e);
            return n;
        }

        /// The picture's name in Resources/Art/Hud ("" for none).
        public static string PictureName(int emote) => Emotes.Known(emote) ? pictures[emote] : "";

        /// The small white picture of an emote (tools/character/emotes_look.py made it from the move itself).
        public static Texture2D Picture(int emote) => HudDraw.Tex(PictureName(emote));

        /// Those of a wheel, loaded before it opens in a match: no other's.
        public static void Preload(int[] wheel)
        {
            var on = new string[wheel.Length];
            for (int i = 0; i < on.Length; i++)
                on[i] = PictureName(wheel[i]);
            HudDraw.PreloadIcons(on);
        }

        /// Where a field's own middle is on a wheel round `c`.
        public static Vector2 At(Vector2 c, float r, int f)
        {
            EmoteWheel.Way(f, out double x, out double y);
            return c + new Vector2((float)x, (float)y) * (r * FIELD);
        }

        /// The wheel round `c`, `r` its radius, `wheel` the emote of each field, `chosen` the field under the thumb (None:
        /// the middle), `name` a name's font size.
        public static void Wheel(ICanvas2D ci, Vector2 c, float r, int[] wheel, int chosen, int name)
        {
            float mid = r * MIDDLE;
            HudDraw.Disk(ci, c, r, UiColor.WithAlpha(UiKit.INK, 0.86f));
            if (chosen >= 0)
                Field(ci, c, mid, r, chosen, UiKit.ACCENT);
            Color line = UiColor.WithAlpha(UiKit.TEXT, 0.16f);
            for (int f = 0; f < EmoteWheel.FIELDS; f++)
            {
                EmoteWheel.Way(f + 0.5, out double x, out double y);
                var d = new Vector2((float)x, (float)y);
                ci.DrawLine(c + d * mid, c + d * (r - 1f), line, 1.5f, true);
            }
            HudDraw.Ring(ci, c, r - 1.0, UiColor.WithAlpha(UiKit.TEXT, 0.42f), 2.0);
            HudDraw.Disk(ci, c, mid, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.95f));
            HudDraw.Ring(ci, c, mid - 0.75, UiColor.WithAlpha(chosen >= 0 ? UiKit.ACCENT : UiKit.TEXT, chosen >= 0 ? 1f : 0.42f), 1.5);
            float k = mid * 0.26f;                           // let go here: nothing
            Color cross = UiColor.WithAlpha(UiKit.TEXT, chosen >= 0 ? 0.35f : 0.9f);
            ci.DrawLine(c + new Vector2(-k, -k), c + new Vector2(k, k), cross, 2.5f, true);
            ci.DrawLine(c + new Vector2(-k, k), c + new Vector2(k, -k), cross, 2.5f, true);
            float side = r * PICTURE;
            for (int f = 0; f < EmoteWheel.FIELDS && f < wheel.Length; f++)
            {
                Vector2 at = At(c, r, f);
                Color col = f == chosen ? UiKit.INK : UiKit.TEXT;
                HudDraw.Icon(ci, Picture(wheel[f]), at - new Vector2(0f, name * 0.62f), new Vector2(side, side), col);
                if (name > 0)
                    HudDraw.Text(ci, Emotes.Name(wheel[f]), at + new Vector2(0f, side * 0.5f + name * 0.12f), name, col);
            }
        }

        /// The halves of a wheel cut down its middle (the vault: he stands between them): where a field's ring begins, its own middle and a
        /// picture's side, parts of the radius.
        public const float HALF_MIDDLE = 0.54f, HALF_FIELD = 0.77f, HALF_PICTURE = 0.34f;
        const int HALF = 17;
        static readonly Vector2[] half = new Vector2[HALF];
        static readonly Vector2[] edge = new Vector2[ARC * 2 + 1];

        /// The middle of the half that field `f` lies in: `apart` right of `c` for the first four, left of it for the others.
        public static Vector2 HalfOf(Vector2 c, float apart, int f) => c + new Vector2(f < EmoteWheel.FIELDS / 2 ? apart : -apart, 0f);

        /// Where a field's own middle is on the halves.
        public static Vector2 HalfAt(Vector2 c, float r, float apart, int f)
        {
            EmoteWheel.Way(f, out double x, out double y);
            return HalfOf(c, apart, f) + new Vector2((float)x, (float)y) * (r * HALF_FIELD);
        }

        /// The two halves; `chosen` the field under the finger, `word` stands in the first one, which is framed.
        public static void Halves(ICanvas2D ci, Vector2 c, float r, float apart, int[] wheel, int chosen, string word, int font)
        {
            float inner = r * HALF_MIDDLE;
            Color line = UiColor.WithAlpha(UiKit.TEXT, 0.16f);
            for (int h = 0; h < EmoteWheel.FIELDS; h += EmoteWheel.FIELDS / 2)
            {
                Vector2 m = HalfOf(c, apart, h);
                HalfDisk(ci, m, r, h, UiColor.WithAlpha(UiKit.INK, 0.86f));
                if (chosen >= h && chosen < h + EmoteWheel.FIELDS / 2)
                    Field(ci, m, inner, r, chosen, UiKit.ACCENT);
                HalfDisk(ci, m, inner, h, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.6f));
                for (int i = 0; i < EmoteWheel.FIELDS / 2 - 1; i++)
                {
                    EmoteWheel.Way(h + i + 0.5, out double x, out double y);
                    var d = new Vector2((float)x, (float)y);
                    ci.DrawLine(m + d * inner, m + d * (r - 1f), line, 1.5f, true);
                }
            }
            for (int f = 0; f < EmoteWheel.FIELDS && f < wheel.Length; f++)
            {
                bool named = f == 0 && !string.IsNullOrEmpty(word);
                Vector2 at = HalfAt(c, r, apart, f);
                Color col = f == chosen ? UiKit.INK : UiKit.TEXT;
                float side = r * HALF_PICTURE * (named ? 0.8f : 1f);
                HudDraw.Icon(ci, Picture(wheel[f]), at - new Vector2(0f, named ? font * 0.6f : 0f), new Vector2(side, side), col);
                if (named)
                    HudDraw.Text(ci, word, at + new Vector2(0f, side * 0.5f + font * 0.1f), font, f == chosen ? UiKit.INK : UiKit.ACCENT);
            }
            if (string.IsNullOrEmpty(word))
                return;
            Edge(HalfOf(c, apart, 0), inner, r - 1f, 0, edge);
            edge[ARC * 2] = edge[0];
            ci.DrawPolyline(edge, UiKit.ACCENT, 2.2f, true);
        }

        // half a disk round `m`: the half whose first field is `first`
        static void HalfDisk(ICanvas2D ci, Vector2 m, float r, int first, Color col)
        {
            for (int i = 0; i < HALF; i++)
            {
                EmoteWheel.Way(first - 0.5 + (double)i / (HALF - 1) * (EmoteWheel.FIELDS / 2), out double x, out double y);
                half[i] = m + new Vector2((float)x, (float)y) * r;
            }
            ci.DrawColoredPolygon(half, col);
        }

        // one field's outline into `into`
        static void Edge(Vector2 c, float inner, float outer, int f, Vector2[] into)
        {
            for (int i = 0; i < ARC; i++)
            {
                EmoteWheel.Way(f - 0.5 + (double)i / (ARC - 1), out double x, out double y);
                var d = new Vector2((float)x, (float)y);
                into[i] = c + d * outer;
                into[ARC * 2 - 1 - i] = c + d * inner;
            }
        }

        /// One field's ring part from `inner` to `outer`.
        static void Field(ICanvas2D ci, Vector2 c, float inner, float outer, int f, Color col)
        {
            for (int i = 0; i < ARC; i++)
            {
                EmoteWheel.Way(f - 0.5 + (double)i / (ARC - 1), out double x, out double y);
                var d = new Vector2((float)x, (float)y);
                field[i] = c + d * outer;
                field[ARC * 2 - 1 - i] = c + d * inner;
            }
            ci.DrawColoredPolygon(field, col);
        }

        /// The button's sign in a disc of radius `r`: a face that laughs, `hole` its eyes and its mouth.
        public static void Face(ICanvas2D ci, Vector2 c, float r, Color ink, Color hole)
        {
            float k = r * 0.56f;
            ci.DrawCircle(c, k, ink, true, -1f, true);
            ci.DrawCircle(c + new Vector2(-k * 0.36f, -k * 0.24f), k * 0.14f, hole, true, -1f, true);
            ci.DrawCircle(c + new Vector2(k * 0.36f, -k * 0.24f), k * 0.14f, hole, true, -1f, true);
            for (int i = 0; i < mouth.Length; i++)
            {
                double a = Math.PI * i / (mouth.Length - 1);
                mouth[i] = c + new Vector2((float)Math.Cos(a) * k * 0.56f, k * 0.12f + (float)Math.Sin(a) * k * 0.5f);
            }
            ci.DrawColoredPolygon(mouth, hole);
        }
    }
}
