// Guns lane: what a gun does in a fight, as five bars. One drawing for the page GUNS and for the gun pick before a match.
using System;
using UnityEngine;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI
{
    /// <summary>
    /// GunFacts' five bars: the question on the left, the bar, the real number at the right end. A longer bar is always the better
    /// gun. In one column or two, as high as `rowHeight` says.
    /// </summary>
    public static class GunBars
    {
        public const float BAR_H = 8f, COLUMN_GAP = 30f;
        /// <summary>The share of a column's width that the words and the number take.</summary>
        public const float WORDS = 0.40f, NUMBER = 0.17f;

        static readonly Color GROOVE = UiColor.WithAlpha(UiKit.TEXT, 0.13f);

        /// <summary>How high the five bars are in `columns` columns.</summary>
        public static float Height(int columns, float rowHeight) => rowHeight * ((GunFacts.BARS.Count + columns - 1) / columns);

        /// <summary>The place of bar `k`'s row in `r`: down the first column, then the second.</summary>
        public static Rect Row(Rect r, int k, int columns, float rowHeight)
        {
            int rows = (GunFacts.BARS.Count + columns - 1) / columns;
            float w = (r.width - COLUMN_GAP * (columns - 1)) / columns;
            return new Rect(r.x + k / rows * (w + COLUMN_GAP), r.y + k % rows * rowHeight, w, rowHeight);
        }

        /// <summary>The words at the left of a row: a bar's question, or what a plain number is.</summary>
        public static void Plain(ICanvas2D ci, Rect row, string words, int size, float alpha) =>
            HudDraw.Text(ci, words, new Vector2(row.x, row.center.y), size, UiColor.WithAlpha(UiKit.TEXT, 0.82f * alpha), 0);

        /// <summary>The bars of `f` in `r`, letters of `size`; `alpha` for a panel that fades in.</summary>
        public static void Draw(ICanvas2D ci, Rect r, GunFacts f, int columns, float rowHeight, int size, float alpha = 1f)
        {
            for (int k = 0; k < GunFacts.BARS.Count; k++)
            {
                Rect row = Row(r, k, columns, rowHeight);
                float y = row.center.y;
                Plain(ci, row, GunFacts.BARS[k], size, alpha);
                var groove = new Rect(row.x + row.width * WORDS, y - BAR_H * 0.5f, row.width * (1f - WORDS - NUMBER), BAR_H);
                ci.DrawRect(groove, UiColor.WithAlpha(GROOVE, GROOVE.a * alpha));
                ci.DrawRect(new Rect(groove.x, groove.y, groove.width * f.Fill(k), BAR_H), UiColor.WithAlpha(UiKit.ACCENT_TOP, alpha));
                HudDraw.Text(ci, f.Value(k), new Vector2(row.xMax, y), size + 2, UiColor.WithAlpha(UiKit.TEXT, alpha), 2, 0, "heavy");
            }
        }
    }
}
