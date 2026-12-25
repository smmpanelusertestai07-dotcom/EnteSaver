// search lane (24 Dec): Assets/WolfArena/Scripts/UI/Screens/Search/WarmUpLine.cs, assembly WolfArena.UI.
// The small line of a warm-up, SEARCHING 0:42 (new in Unity: Tools/ported_from/unity_only.txt), and where it stands: right
// under the score strip in the middle of the top edge, and where the player's own button layout has something there, at the
// nearest free place: clear of the score strip, of every button's touch area at its size, of the map, of the weapon panel and
// of the crosshair. While a page covers the match (the pause page, the results) it stands on the top edge itself. It takes no
// touch.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed class WarmUpLine : VisualElement
    {
        /// The box the line's words stand in, in canvas pixels (720 high): SEARCHING 120:00 in letters a third larger than
        /// drawn fits it.
        public const float BOX_W = 216f, BOX_H = 22f;
        /// Between the box and what it stands beside.
        public const float GAP = 2f, MARGIN = 4f;
        /// While a page is over the match: the box's top.
        public const float PAGE_TOP = 4f;
        public const int FONT = 17;
        /// The words stand on a small dark plate of their own, this much wider than they are on each side: the hall behind them is light.
        public const float PLATE = 9f;

        // the HUD's score strip (UI.Hud's HUD.ScoreStrip: a test keeps them the same): its width of the canvas's within a
        // least and a most of the HUD's unit, its top and its height
        const double STRIP_W = 0.236, STRIP_MIN = 0.42, STRIP_MAX = 0.58, STRIP_TOP = 0.004, STRIP_H = 0.066;
        // round the screen's middle nothing stands but the crosshair (of the HUD's unit, to each side)
        const double MIDDLE = 0.13;
        // the HP line and its numbers at the foot of the screen
        const double FOOT = 0.9;

        public Label Words { get; }

        Vector2 canvas;                  // what the place was made for
        GVec2 inset;
        GDict saved;
        bool page;
        bool placed;

        public WarmUpLine()
        {
            name = "WarmUpLine";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.height = BOX_H;
            style.alignItems = Align.Center;
            style.justifyContent = Justify.Center;
            Words = UiKit.Label("", FONT, UiKit.ACCENT_LINE, "heavy");
            Words.name = "WarmUpWords";
            Words.style.height = Length.Percent(100f);              // (its plate is as high as the box, also under larger letters)
            Words.style.backgroundColor = UiColor.WithAlpha(UiKit.INK, 0.68f);
            Words.style.paddingLeft = PLATE;
            Words.style.paddingRight = PLATE;
            Words.style.unityTextAlign = TextAnchor.MiddleCenter;
            Words.style.whiteSpace = WhiteSpace.NoWrap;
            Add(Words);
            UiLayout.SetVisible(this, false);
        }

        /// The line says `text` ("": nothing, it is not there). Allocates nothing.
        public void Say(string text)
        {
            bool on = text.Length != 0;
            if (on && !ReferenceEquals(Words.text, text) && !string.Equals(Words.text, text, System.StringComparison.Ordinal))
                Words.text = text;
            UiLayout.SetVisible(this, on);
        }

        /// Its place on a canvas of `vs` with the player's saved layout (GameState.HudLayout); `onPage`: a page covers
        /// the match. Every frame: it only looks whether something changed (another screen, the cutout on the other side, a
        /// layout saved in the HUD editor); then the place is made again.
        public void Place(Vector2 vs, GDict savedLayout, bool onPage)
        {
            GVec2 i = HudLayout.Inset;
            if (placed && vs == canvas && onPage == page && ReferenceEquals(savedLayout, saved) && i.x == inset.x && i.y == inset.y)
                return;
            placed = true;
            canvas = vs;
            page = onPage;
            saved = savedLayout;
            inset = i;
            Rect r = onPage ? new Rect(vs.x * 0.5f - BOX_W, PAGE_TOP, BOX_W * 2f, BOX_H) : PlaceFor(vs, HudLayout.Current(saved));
            style.left = r.x;
            style.top = r.y;
            style.width = r.width;
        }

        /// The score strip's plate on a canvas of `vs`.
        public static Rect Strip(Vector2 vs)
        {
            double u = HudLayout.Unit(new GVec2(vs.x, vs.y));
            double w = System.Math.Min(System.Math.Max(vs.x * STRIP_W, STRIP_MIN * u), STRIP_MAX * u);
            return new Rect((float)(vs.x * 0.5 - w * 0.5), (float)(STRIP_TOP * u), (float)w, (float)(STRIP_H * u));
        }

        /// The box's place on a canvas of `vs` with the layout `lay` (HudLayout.Current): the row under the score strip, from the
        /// middle outwards; then the strip's own row beside it; then the rows below, each from the middle outwards. With no free
        /// place at all (a layout that covers the whole screen) under the strip.
        public static Rect PlaceFor(Vector2 vs, GDict lay)
        {
            Rect strip = Strip(vs);
            float under = strip.yMax + GAP;
            var home = new Rect(vs.x * 0.5f - BOX_W * 0.5f, under, BOX_W, BOX_H);
            if (RowFree(vs, lay, strip, under, out Rect r) || RowFree(vs, lay, strip, strip.y, out r))
                return r;
            for (float y = under + BOX_H; y + BOX_H <= vs.y * FOOT; y += BOX_H)
                if (RowFree(vs, lay, strip, y, out r))
                    return r;
            return home;
        }

        // the free place of the row at `y` that is nearest to the middle
        static bool RowFree(Vector2 vs, GDict lay, Rect strip, float y, out Rect r)
        {
            const float STEP = 12f;
            float lo = HudLayout.Inset.x + MARGIN, hi = vs.x - HudLayout.Inset.y - MARGIN - BOX_W;
            float mid = vs.x * 0.5f - BOX_W * 0.5f;
            r = default;
            for (float d = 0f; mid - d >= lo || mid + d <= hi; d += STEP)
            {
                for (int side = 0; side < 2; side++)
                {
                    float x = side == 0 ? mid - d : mid + d;
                    if (x < lo || x > hi)
                        continue;
                    r = new Rect(x, y, BOX_W, BOX_H);
                    if (Free(r, vs, lay, strip))
                        return true;
                }
            }
            return false;
        }

        // whether nothing of the match's screen stands in `r`
        static bool Free(Rect r, Vector2 vs, GDict lay, Rect strip)
        {
            var g = new GVec2(vs.x, vs.y);
            double u = HudLayout.Unit(g);
            if (r.Overlaps(strip))
                return false;
            var middle = new Rect((float)(vs.x * 0.5 - MIDDLE * u), (float)(vs.y * 0.5 - MIDDLE * u), (float)(2.0 * MIDDLE * u), (float)(2.0 * MIDDLE * u));
            if (r.Overlaps(middle))
                return false;
            foreach (string id in HudLayout.ORDER)
                if (r.Overlaps(Area(id, (GDict)lay[id], g)))
                    return false;
            return true;
        }

        /// The room the widget `id` takes on a canvas of `vs` (its touch area; the map with its line of text and the frames a second
        /// under it), and MARGIN round it.
        public static Rect Area(string id, GDict w, GVec2 vs)
        {
            GVec2 c = HudLayout.Center(w, vs), he = HudLayout.HalfExtent(w, vs);
            double below = 0.0;
            string kind = HudLayout.Kind(id);
            if (kind == "square")
                below = he.x * 2.0 * HudLayout.STRIP_H + 0.05 * HudLayout.Unit(vs);
            else if (kind != "panel")
            {
                double t = System.Math.Max(HudLayout.TouchRadius(w, vs), he.x);
                he = new GVec2((float)t, (float)t);
            }
            return new Rect((float)(c.x - he.x) - MARGIN, (float)(c.y - he.y) - MARGIN, (float)(he.x * 2.0) + MARGIN * 2f,
                (float)(he.y * 2.0 + below) + MARGIN * 2f);
        }
    }
}
