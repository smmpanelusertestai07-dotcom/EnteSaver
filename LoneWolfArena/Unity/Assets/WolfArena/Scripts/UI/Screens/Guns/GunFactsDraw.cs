// Guns lane: the page GUNS' panel at the right: what one gun does through a vest near and far, and its damage over the distance.
using System;
using UnityEngine;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI
{
    /// <summary>
    /// GunFacts as a table (damage, hits and seconds at three distances, marigold where the gun is weak), two single facts and the
    /// line of its damage from 0 to GunFacts.LINE_TO metres. Drawn once a gun.
    /// </summary>
    public static class GunFactsDraw
    {
        public const string TITLE = "THROUGH THE VEST", PELLETS = "ALL PELLETS HIT", LINE = "DAMAGE OVER THE DISTANCE";
        public static readonly string[] ROWS = { "DAMAGE", "HITS", "SECONDS" };
        /// <summary>The panel's own height without the line's picture, and that picture's least.</summary>
        public const float TABLE_H = 268f, LINE_LEAST = 96f;

        const float PAD = 18f;
        static readonly Color RULE = UiColor.WithAlpha(UiKit.TEXT, 0.14f), DIM = UiColor.WithAlpha(UiKit.TEXT, 0.72f);
        static readonly Vector2[] line = new Vector2[61], under = new Vector2[4];

        static string Metres(double m) => UiKit.IntText(Math.Round(m)) + " M";

        public static void Draw(ICanvas2D ci, Rect r, GunFacts f)
        {
            HudDraw.CutPlate(ci, r, 12.0, UiColor.WithAlpha(UiKit.TAB_DARK, 0.72f));
            float x = r.x + PAD, right = r.xMax - PAD, w = right - x, y = r.y + 26f;
            HudDraw.Text(ci, TITLE, new Vector2(x, y), 19, UiKit.TEXT, 0, 0, "heavy");
            if (f.Scatters)
                HudDraw.Text(ci, PELLETS, new Vector2(right, y), 17, UiKit.AMBER, 2);
            y += 34f;
            for (int i = 0; i < GunFacts.DISTANCES.Count; i++)
                HudDraw.Text(ci, Metres(GunFacts.DISTANCES[i]), new Vector2(Column(x, w, i), y), 17, DIM, 2);
            for (int k = 0; k < ROWS.Length; k++)
            {
                y += 34f;
                ci.DrawRect(new Rect(x, y - 17f, w, 1f), RULE);
                HudDraw.Text(ci, ROWS[k], new Vector2(x, y), 18, DIM, 0);
                for (int i = 0; i < GunFacts.DISTANCES.Count; i++)
                    HudDraw.Text(ci, k == 0 ? UiKit.IntText(Math.Round(f.Damage[i])) : k == 1 ? UiKit.IntText(f.Hits[i]) : GunFacts.Fixed(f.Seconds[i], 2),
                        new Vector2(Column(x, w, i), y), 24, f.WeakAt(i) ? UiKit.GOLD : UiKit.TEXT, 2, 0, "heavy");
            }
            y += 34f;
            Fact(ci, x, right, y, "HEAD AT " + Metres(GunFacts.DISTANCES[0]), UiKit.IntText(f.HeadHits) + (f.HeadHits == 1 ? " HIT" : " HITS"));
            y += 34f;
            Fact(ci, x, right, y, f.LastFact, f.LastFactValue);
            y += 17f;
            ci.DrawRect(new Rect(x, y, w, 1f), RULE);
            if (r.yMax - y >= LINE_LEAST)
                Line(ci, new Rect(x, y + 14f, w, r.yMax - y - 26f), f.Def);
        }

        static float Column(float x, float w, int i) => x + w * (0.56f + 0.22f * i);

        static void Fact(ICanvas2D ci, float x, float right, float y, string what, string value)
        {
            ci.DrawRect(new Rect(x, y - 17f, right - x, 1f), RULE);
            HudDraw.Text(ci, what, new Vector2(x, y), 18, DIM, 0);
            HudDraw.Text(ci, value, new Vector2(right, y), 22, UiKit.TEXT, 2, 0, "heavy");
        }

        // The damage of one pull at the body, metre by metre: teal, and marigold from where a fight takes 1.5 times the hits.
        static void Line(ICanvas2D ci, Rect r, WeaponDef gun)
        {
            HudDraw.Text(ci, LINE, new Vector2(r.x, r.y + 8f), 17, DIM, 0);
            float top = r.y + 26f, foot = r.yMax - 20f, most = 1f;
            for (int m = 0; m < line.Length; m++)
                most = Mathf.Max(most, (float)GunFacts.DamageAt(gun, "body", m));
            int near = GunFacts.HitsToDown(gun, "body", GunFacts.DISTANCES[0]), weak = line.Length;
            for (int m = 0; m < line.Length; m++)
            {
                line[m] = new Vector2(r.x + r.width * m / (line.Length - 1), foot - (foot - top) * (float)GunFacts.DamageAt(gun, "body", m) / most);
                if (weak == line.Length && m > GunFacts.DISTANCES[0] && GunFacts.HitsToDown(gun, "body", m) >= GunFacts.WEAK * near)
                    weak = m;
            }
            for (int m = 1; m < line.Length; m++)
            {
                Color c = m > weak ? UiKit.GOLD : UiKit.ACCENT_TOP;
                (under[0], under[1]) = (line[m - 1], line[m]);
                (under[2], under[3]) = (new Vector2(line[m].x, foot), new Vector2(line[m - 1].x, foot));
                ci.DrawColoredPolygon(under, UiColor.WithAlpha(c, 0.16f));
                ci.DrawLine(line[m - 1], line[m], c, 2.5f);
            }
            ci.DrawRect(new Rect(r.x, foot, r.width, 1f), UiColor.WithAlpha(UiKit.TEXT, 0.3f));
            for (int m = 0; m <= GunFacts.LINE_TO; m += 20)
                HudDraw.Text(ci, m == 0 ? "0" : Metres(m), new Vector2(r.x + r.width * m / (float)GunFacts.LINE_TO, foot + 12f), 17, DIM,
                    m == 0 ? 0 : m >= GunFacts.LINE_TO ? 2 : 1);
        }
    }
}
