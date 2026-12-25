// Guns lane: where everything stands on the page GUNS, for a canvas of any width. Numbers only.
using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>
    /// The page's places in canvas units (720 high), from its width inside the cutouts: the classes and their guns at the left,
    /// the gun with its name over it and its bars under it in the middle, the facts at the right and under them MAKE IT MY GUN and
    /// TRY IT. On a narrower screen the facts give way first, then the gun; its bars go into one column.
    /// </summary>
    public readonly struct GunsLayout
    {
        public const float MARGIN = 26f, TOP = 74f, TAB_W = 150f, TAB_H = 58f, TAB_STEP = 66f, CARD_W = 168f, CARD_H = 111f, CARD_STEP = 120f,
            FACTS_W = 433f, FACTS_LEAST = 350f, MINE_W = 225f, MINE_LEAST = 200f, TRY_LEAST = 138f, TRY_H = 66f, WINDOW_W = 750f, WINDOW_H = 315f, BAR_ROW = 34f, TWO_COLUMNS = 640f;
        const float CARDS_X = MARGIN + TAB_W + 12f, MIDDLE_X = CARDS_X + CARD_W + 19f, GAP = 23f, BETWEEN = 12f;

        public readonly Rect Name, Advice, Window, Bars, Facts, Mine, Try;
        public readonly int Columns;

        GunsLayout(float w, float h)
        {
            float room = w - MIDDLE_X - GAP - MARGIN;
            float facts = Mathf.Clamp(room - WINDOW_W, FACTS_LEAST, FACTS_W);
            float gun = room - facts;
            Name = new Rect(MIDDLE_X, TOP, gun, 46f);
            Advice = new Rect(MIDDLE_X, TOP + 46f, gun, 30f);
            float top = TOP + 87f;
            Columns = gun >= TWO_COLUMNS ? 2 : 1;
            float bars = GunBars.Height(Columns, BAR_ROW);
            // (a taller canvas gives the gun the room, a lower one takes it from there)
            float high = Mathf.Min(WINDOW_H + Mathf.Max(0f, h - 720f), h - MARGIN - bars - 14f - top);
            Window = new Rect(MIDDLE_X, top, gun, high);
            Bars = new Rect(MIDDLE_X, Window.yMax + 14f, gun, bars);
            // (the two buttons share the facts' width)
            Mine = new Rect(w - MARGIN - facts, h - MARGIN - TRY_H, Mathf.Clamp(facts * 0.53f, MINE_LEAST, MINE_W), TRY_H);
            Try = new Rect(Mine.xMax + BETWEEN, Mine.y, facts - Mine.width - BETWEEN, TRY_H);
            Facts = new Rect(w - MARGIN - facts, TOP, facts, Try.y - 16f - TOP);
        }

        public static GunsLayout For(float width, float height) => new GunsLayout(width, height);

        public static Rect Tab(int k) => new Rect(MARGIN, TOP + k * TAB_STEP, TAB_W, TAB_H);

        public static Rect Card(int k) => new Rect(CARDS_X, TOP + k * CARD_STEP, CARD_W, CARD_H);
    }
}
