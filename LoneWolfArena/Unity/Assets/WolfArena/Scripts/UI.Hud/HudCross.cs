// HudCross (hud lane): the match's crosshair and the marks of a hit: the game's own forms, no source in the first game (their
// numbers: Tools/ported_from/cross.txt). Three nails point at the middle from the left, the right and below, and nothing stands
// above it, where a head is; a shotgun has eight short lines of shot; what shows no spread (a sniper's rifle from the hip, the
// fists) has a drop. How far the forms stand from the middle is how far the next shot can go, for every gun. With an enemy in it
// all of it is vermilion and its dot a diamond: a form as well, for eyes that do not see the red. A hit is four wedges that point
// inward; it speaks through them alone, the crosshair keeps its colour. Under every form lies one a little larger in ink: it
// reads before a white wall and in a dark corner. All lengths are units of a screen 720 high (HudLayout.Unit / UNIT).
// Nothing here counts or moves on (a drawing runs twice in a picture that changes): the opening follows the gun in HUD.Process.
// Nothing is allocated per picture. The first crosshair and marker are still there behind Feel.OldCross.
using System;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI.Hud
{
    public static class HudCross
    {
        /// The forms by the crosshair a weapon is aimed with (HudKit.Crosshair: "ring", "wide", "dot").
        public enum Kind { Nails, Shot, Drop }

        public static Kind Of(string crosshair) => crosshair == "wide" ? Kind.Shot : crosshair == "dot" ? Kind.Drop : Kind.Nails;

        public const double UNIT = 720.0;
        /// Cream at rest, vermilion with an enemy in it (and a headshot's and a kill's marks), the ink under every form.
        public static readonly Color REST = UiKit.TEXT;
        public static readonly Color HOT = new Color32(0xFF, 0x52, 0x38, 0xFF);
        public static readonly Color EDGE = UiColor.WithAlpha(UiKit.INK, 0.88f);

        // ------------------------------------------------------------------ the opening, a share of HudLayout.Unit

        /// How far the forms stand from the middle of a gun without any spread, at most, and with the setting FIXED; and
        /// where the marks of a hit stand round a drop.
        public const double OPEN_REST = 0.012, OPEN_MAX = 0.095, OPEN_FIXED = 0.028, OPEN_DROP = 0.0175;
        /// The drawn opening follows the wanted one: nine tenths of the way in 0.07 s.
        public const double FOLLOW_S = 0.03;
        /// Closer than a quarter of a unit it rests: nobody sees the rest of the way, and nothing is painted for it.
        public const double AT_REST = 0.25 / UNIT;

        /// The opening for shots that go up to `spread` beside the middle (a share of the unit as well).
        public static double Opening(double spread) => Math.Min(OPEN_REST + Math.Max(spread, 0.0), OPEN_MAX);

        /// The drawn opening `dt` s later.
        public static double Follow(double drawn, double wanted, double dt) =>
            Math.Abs(wanted - drawn) < AT_REST ? drawn : drawn + (wanted - drawn) * (1.0 - Math.Exp(-Math.Max(dt, 0.0) / FOLLOW_S));

        // ------------------------------------------------------------------ the forms

        /// How far the ink stands out round a form.
        const float E = 0.95f;
        const float DOT = 1.9f, DROP = 3f, DIAMOND = 4.4f;
        /// How far outside the opening a hit's wedges begin, and how far from the middle at most: they stay at the hit.
        public const double MARK_GAP = 4.0, MARK_MOST = 30.0;

        static readonly Look nail = new Look(Nail(0f), Nail(E)), shot = new Look(Bar(5.4f, 1.1f, 0f), Bar(5.4f, 1.1f, E)),
            dot = new Look(Round(DOT), Round(DOT + E)), drop = new Look(Drop(0f), Drop(E)), diamond = new Look(Diamond(DIAMOND), Diamond(DIAMOND + 1.4f * E)),
            wedge = new Look(Wedge(18f, 3.2f, 0f), Wedge(18f, 3.2f, E)), bigWedge = new Look(Wedge(28f, 4.6f, 0f), Wedge(28f, 4.6f, E));
        /// The mark of a scope: the crosshair's diamond, twice as large, and a round bead.
        static readonly Look scopeHot = new Look(Diamond(9f), Diamond(9f + 1.4f * E)), scopeRest = new Look(Round(3f), Round(3f + 1.4f * E));
        /// The middle of a red dot sight, and the bar of a blocked gun's sign, 26 by 6 of 960.
        static readonly Look sightDot = new Look(Round(2.9f), Round(3.9f)), stop = new Look(Bar(19.5f, 2.25f, 0f), Bar(19.5f, 2.25f, 1.5f));
        static readonly Look sightNail = new Look(Nail(0f, 54f, 1.5f, 8f, 3.6f, 11f), Nail(1.3f, 54f, 1.5f, 8f, 3.6f, 11f));
        static readonly Vector2[] Up = { new Vector2(0f, -1f) }, Down = { new Vector2(0f, 1f) };
        /// Which way from the middle each of them stands (x to the right, y down).
        static readonly Vector2[] Middle = { new Vector2(1f, 0f) }, NailWays = { new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f) },
            ShotWays = Ways(8, 22.5), MarkWays = Ways(4, 45.0);

        /// The crosshair of `kind` at `c`, its forms `r` px from the middle (u: HudLayout.Unit); `hot`: an enemy is in it;
        /// `forms` false: its dot alone (the reload's ring stands in their place).
        public static void Draw(ICanvas2D ci, Vector2 c, double u, Kind kind, double r, bool hot, bool forms = true)
        {
            double k = u / UNIT;
            Color col = hot ? HOT : REST;
            if (forms && kind == Kind.Nails)
                nail.Draw(ci, c, NailWays, r, k, EDGE, col);
            else if (forms && kind == Kind.Shot)
                shot.Draw(ci, c, ShotWays, r, k, EDGE, col);
            (hot ? diamond : kind == Kind.Drop ? drop : dot).Draw(ci, c, Middle, 0.0, k, EDGE, col);
        }

        /// The middle of a sniper's scope: a marigold bead, or with an enemy in it (`hot`) the vermilion diamond; both have ink round
        /// them, so that they read on a dark wall and on the sky.
        public static void DrawSight(ICanvas2D ci, Vector2 c, double u, bool hot) =>
            (hot ? scopeHot : scopeRest).Draw(ci, c, Middle, 0.0, u / UNIT, EDGE, hot ? HOT : UiKit.GOLD);

        /// The middle of a red dot sight: marigold on ink, or with an enemy in it (`hot`) the crosshair's vermilion diamond.
        public static void DrawSightDot(ICanvas2D ci, Vector2 c, double k, bool hot) =>
            (hot ? diamond : sightDot).Draw(ci, c, Middle, 0.0, k, EDGE, hot ? HOT : UiKit.GOLD);

        /// The middle of a 2x sight: a marigold nail that stands upright, its point where the shot goes, and with an enemy there (`hot`)
        /// the crosshair's vermilion diamond on it.
        public static void DrawSightNail(ICanvas2D ci, Vector2 c, double u, bool hot)
        {
            sightNail.Draw(ci, c, Down, 0.0, u / UNIT, EDGE, UiKit.GOLD);
            if (hot)
                diamond.Draw(ci, c, Middle, 0.0, 1.4 * u / UNIT, EDGE, HOT);
        }

        /// Cover stops the shot here (MuzzleCover): a short nail with a vermilion bar across it.
        public static void DrawBlocked(ICanvas2D ci, Vector2 at, double u)
        {
            double k = u / UNIT;
            nail.Draw(ci, at, Up, -9.2 * k, 1.6 * k, EDGE, REST);
            stop.Draw(ci, at, Middle, -9.75 * k, k, EDGE, UiKit.DANGER);
        }

        /// The mark of a hit ("body", "head", "kill") `age` s old round a crosshair whose forms stand `r` px from the middle:
        /// it starts a little larger (HudHits.PopFactor) and fades at the end of its life (HudHits.Life, MARK_FADE).
        public static void DrawMark(ICanvas2D ci, Vector2 c, double u, string kind, double age, double r)
        {
            double life = HudHits.Life(kind);
            if (age < 0.0 || age >= life)
                return;
            float a = (float)GMath.Clampf((life - age) / (life * HudHits.MARK_FADE), 0.0, 1.0);
            double k = u / UNIT;
            (kind == "body" ? wedge : bigWedge).Draw(ci, c, MarkWays, Math.Min(r + MARK_GAP * k, MARK_MOST * k), k * HudHits.PopFactor(kind, age),
                UiColor.WithAlpha(EDGE, EDGE.a * a), UiColor.WithAlpha(HudHits.MarkerColor(kind), a));
        }

        // Each outline: x runs outward from where the form begins, y to its sides; `e` is how far the ink stands out.

        /// A nail: 11.5 long, its shaft 2.2 wide, its point 2.7 long, its head 7 by 2.
        static Vector2[] Nail(float e) => Nail(e, 11.5f, 1.1f, 3.5f, 2f, 2.7f);

        // (LONG its length, SHAFT and HEAD half their width, THICK the head's height, POINT how long its point is)
        static Vector2[] Nail(float e, float LONG, float SHAFT, float HEAD, float THICK, float POINT)
        {
            float w = SHAFT + e, h = HEAD + e, neck = LONG - THICK - e, end = LONG + e;
            return new[]
            {
                new Vector2(-1.6f * e, 0f), new Vector2(POINT, w), new Vector2(neck, w), new Vector2(neck, h), new Vector2(end, h),
                new Vector2(end, -h), new Vector2(neck, -h), new Vector2(neck, -w), new Vector2(POINT, -w),
            };
        }

        static Vector2[] Bar(float length, float half, float e) => new[]
            { new Vector2(-e, half + e), new Vector2(length + e, half + e), new Vector2(length + e, -half - e), new Vector2(-e, -half - e) };

        static Vector2[] Wedge(float length, float half, float e) => new[]
            { new Vector2(-2.2f * e, 0f), new Vector2(length + e, half + 1.2f * e), new Vector2(length + e, -half - 1.2f * e) };

        static Vector2[] Diamond(float r) => new[] { new Vector2(r, 0f), new Vector2(0f, r), new Vector2(-r, 0f), new Vector2(0f, -r) };

        static Vector2[] Round(float r) => Ways(16, 0.0, r);

        /// A drop of rain: round below, its tip 6.5 above the middle.
        static Vector2[] Drop(float e)
        {
            const int ARC = 17;
            var at = new Vector2[ARC + 1];
            for (int i = 0; i < ARC; i++)
                at[i] = Way(-38.0 + 16.0 * i) * (DROP + e);
            at[ARC] = new Vector2(0f, -2.15f * DROP - 1.6f * e);
            return at;
        }

        static Vector2 Way(double degrees)
        {
            double a = degrees * Math.PI / 180.0;
            return new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
        }

        /// `n` ways all round, the first at `from` degrees, `r` long.
        static Vector2[] Ways(int n, double from, float r = 1f)
        {
            var at = new Vector2[n];
            for (int i = 0; i < n; i++)
                at[i] = Way(from + 360.0 * i / n) * r;
            return at;
        }

        /// A form and the larger one in ink under it.
        sealed class Look
        {
            readonly Form body, edge;

            public Look(Vector2[] body, Vector2[] edge)
            {
                this.body = new Form(body);
                this.edge = new Form(edge);
            }

            /// Once in each of `ways`, `r` px from `c`, `k` px to a unit: all of the ink first.
            public void Draw(ICanvas2D ci, Vector2 c, Vector2[] ways, double r, double k, Color ink, Color col)
            {
                for (int i = 0; i < ways.Length; i++)
                    edge.Draw(ci, c, ways[i], r, k, ink);
                for (int i = 0; i < ways.Length; i++)
                    body.Draw(ci, c, ways[i], r, k, col);
            }
        }

        /// One outline, filled. A canvas's areas have hard edges, so a thin soft line runs round it. Both lie SOFT inside the
        /// outline: the middle of the line's fade is the outline itself.
        sealed class Form
        {
            const float LINE = 1f, SOFT = (0.25f + 0.25f * GeometryCanvas.FEATHER) * LINE;
            readonly Vector2[] at, area, line;          // (area, line: reused; the HUD draws on the main thread)

            public Form(Vector2[] outline)
            {
                at = Inward(outline, SOFT);
                area = new Vector2[at.Length];
                line = new Vector2[at.Length + 1];
            }

            public void Draw(ICanvas2D ci, Vector2 c, Vector2 way, double r, double k, Color col)
            {
                for (int i = 0; i < at.Length; i++)
                {
                    float x = (float)(r + at[i].x * k), y = (float)(at[i].y * k);
                    area[i] = line[i] = new Vector2(c.x + way.x * x - way.y * y, c.y + way.y * x + way.x * y);
                }
                line[at.Length] = line[0];
                ci.DrawColoredPolygon(area, col);
                ci.DrawPolyline(line, col, (float)(LINE * k), true);
            }

            /// The outline moved in by `by`: each corner to where its two sides, moved in, meet.
            static Vector2[] Inward(Vector2[] outline, float by)
            {
                int n = outline.Length;
                float area = 0f;
                for (int p = n - 1, q = 0; q < n; p = q++)
                    area += outline[p].x * outline[q].y - outline[p].y * outline[q].x;
                float side = area > 0f ? 1f : -1f;
                var to = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = (outline[i] - outline[(i + n - 1) % n]).normalized, b = (outline[(i + 1) % n] - outline[i]).normalized;
                    Vector2 na = new Vector2(-a.y, a.x) * side, nb = new Vector2(-b.y, b.x) * side;
                    to[i] = outline[i] + (na + nb) * (by / (1f + Vector2.Dot(na, nb)));
                }
                return to;
            }
        }
    }
}
