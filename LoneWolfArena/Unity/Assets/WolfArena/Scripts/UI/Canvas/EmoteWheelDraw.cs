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
            HudDraw.Disk(ci, c, r, UiColor.WithAlpha(UiKit.GLASS, 0.86f));
            if (chosen >= 0)
                Field(ci, c, mid, r, chosen, UiKit.ACCENT);
            Color line = UiColor.WithAlpha(UiKit.LINE, 0.16f);
            for (int f = 0; f < EmoteWheel.FIELDS; f++)
            {
                EmoteWheel.Way(f + 0.5, out double x, out double y);
                var d = new Vector2((float)x, (float)y);
                ci.DrawLine(c + d * mid, c + d * (r - 1f), line, 1.5f, true);
            }
            HudDraw.Ring(ci, c, r - 1.0, UiColor.WithAlpha(UiKit.LINE, 0.42f), 2.0);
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
                Color col = f == chosen ? UiKit.ON_ACCENT : UiKit.TEXT;
                HudDraw.Icon(ci, Picture(wheel[f]), at - new Vector2(0f, name * 0.62f), new Vector2(side, side), col);
                if (name > 0)
                    HudDraw.Text(ci, Emotes.Name(wheel[f]), at + new Vector2(0f, side * 0.5f + name * 0.12f), name, col);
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
