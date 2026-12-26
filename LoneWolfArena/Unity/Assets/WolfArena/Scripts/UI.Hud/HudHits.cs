// HudHits (hud lane): scripts/hud_hits.gd (main), the hit feedback the HUD draws: the hit marker (four wedges round the
// crosshair that pop in and fade: HudCross.DrawMark, ours; the first game's were ticks), the damage numbers (bold slanted
// digits with a dark edge) and the incoming-damage marks (a tapered red arc round the crosshair with a pointer toward the
// shooter). The HIT FEEDBACK settings page is going away in the Godot game, so the look here is FIXED: the marker cream, a
// headshot's and a kill's vermilion; a body hit's number marigold (HudDraw.DMG_BODY) and a headshot's vermilion
// (HudDraw.DMG_HEAD): ours, the first game's were yellow (Tools/ported_from/look.txt); FLOAT numbers, which rise from over
// the hit (a burst's are one that grows: HUD.Hits.cs); no ring bloom; the marker, the hit sound and the damage direction
// always on. Of those settings only "Damage numbers" (damage_numbers) stays: the HUD reads it. Per frame nothing is
// allocated (a number's digits are made once per value).
using System;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI.Hud
{
    public static class HudHits
    {
        /// HIT MARKER COLOR's list (a body hit's ticks): the first, WHITE, is the fixed look's.
        public static readonly Color[] MARKER_COLORS =
        {
            new Color(1f, 1f, 1f), new Color(1.0f, 0.22f, 0.18f), new Color(1.0f, 0.86f, 0.16f), new Color(0.4f, 1.0f, 0.42f),
            new Color(0.22f, 0.92f, 1.0f),
        };
        /// HEADSHOT COLOR's list (a headshot's ticks and its damage numbers); the fixed look has its own (HEAD_MARK).
        public static readonly Color[] HEAD_COLORS =
        {
            new Color(1.0f, 0.86f, 0.12f), new Color(1.0f, 0.55f, 0.12f), new Color(1.0f, 0.2f, 0.16f), new Color(1.0f, 0.42f, 0.8f),
            new Color(0.22f, 0.92f, 1.0f),
        };
        /// The first marker's headshot ticks (Feel.OldCross): between a hit's white and a kill's red.
        public static readonly Color HEAD_MARK = UiKit.BAD;
        /// DAMAGE COLOR's list (a body hit's damage number): the first, HudDraw.DMG_BODY, is the fixed look's.
        public static readonly Color[] DAMAGE_COLORS =
        {
            HudDraw.DMG_BODY, new Color(1f, 1f, 1f), new Color(1.0f, 0.62f, 0.22f), new Color(0.36f, 0.9f, 1.0f),
            new Color(0.5f, 1.0f, 0.45f),
        };
        /// The first marker's kill: always this red.
        public static readonly Color KILL_COLOR = new Color(1.0f, 0.13f, 0.1f);
        /// DAMAGE NUMBERS STYLE: FLOAT (the fixed look's) and STACK.
        public const int DMG_FLOAT = 0;
        public const int DMG_STACK = 1;

        /// The fixed look: the first entry of the other two colour lists, FLOAT numbers, the X alone (hit_ring off).
        const int MARKER_COLOR = 0;
        const int DAMAGE_COLOR = 0;
        public const int DAMAGE_STYLE = DMG_FLOAT;
        public const bool HIT_RING = false;

        /// The marker's life: a hit, a headshot, a kill; the first marker's hit and headshot. A mark is whole until the last
        /// MARK_FADE of its life.
        public const double BODY_T = 0.28, HEAD_T = 0.34, KILL_T = 0.5;
        public const double MARK_T = 0.24;
        public const double MARK_FADE = 0.35;
        /// The pop: the ticks start this much larger and settle in POP_T s.
        public const double POP_T = 0.09;
        /// Tick length as a share of HudLayout.unit.
        public const double TICK_U = 0.018;
        public const double RING_GROW = 0.18;

        /// FLOAT numbers: where one is born beside the point that was hit (x u, to the right and up; a headshot's, larger and with
        /// longer marks at the crosshair, higher), clear of the crosshair and of that hit's marks; how far it rises then over
        /// FLOAT_LIFE, and the lanes side by side of a quick run's numbers.
        public const double FLOAT_RIGHT_U = 0.027, FLOAT_UP_U = 0.074, FLOAT_UP_HEAD_U = 0.092;
        public const double FLOAT_LIFE = 1.1;
        public const double FLOAT_RISE_U = 0.045;
        public static readonly double[] FLOAT_LANES = { 0.0, 1.0, -1.0, 2.0, -2.0 };
        public const double FLOAT_LANE_U = 0.046;

        static readonly string[] Digits = new string[1000];

        /// POP[kind]
        static double Pop(string kind) => kind == "body" ? 1.22 : kind == "head" ? 1.32 : kind == "kill" ? 1.7 : 1.2;

        /// SCALE[kind]
        static double Scale(string kind) => kind == "head" ? 1.28 : kind == "kill" ? 1.6 : 1.0;

        /// The marker's colour for a "body" hit, a "head" hit or a "kill" (told from a headshot by how long it stays, the sound
        /// and the X on the man).
        public static Color MarkerColor(string kind)
        {
            if (!Feel.OldCross)
                return kind == "body" ? HudCross.REST : HudCross.HOT;
            if (kind == "kill")
                return KILL_COLOR;
            if (kind == "head")
                return HEAD_MARK;
            return MARKER_COLORS[MARKER_COLOR];
        }

        /// A damage number's colour: a body hit's, a headshot's.
        public static Color NumberColor(bool head) => head ? HudDraw.DMG_HEAD : DAMAGE_COLORS[DAMAGE_COLOR];

        /// How long a marker of this kind stays.
        public static double Life(string kind) => kind == "kill" ? KILL_T : Feel.OldCross ? MARK_T : kind == "head" ? HEAD_T : BODY_T;

        /// The pop factor `age` s after the hit (POP[kind] down to 1 in POP_T, eased).
        public static double PopFactor(string kind, double age)
        {
            double e = GMath.Clampf(age / POP_T, 0.0, 1.0);
            return GMath.Lerp(Pop(kind), 1.0, 1.0 - Math.Pow(1.0 - e, 3.0));
        }

        /// The first marker's ticks: (inner radius, outer radius, line width) at `age` s, round a crosshair whose ring is
        /// `gap` px (the ticks start just outside it).
        public static Vector3 TickGeometry(string kind, double age, double u, double gap)
        {
            double k = Scale(kind) * PopFactor(kind, age);
            double rIn = Math.Max(gap, 0.012 * u) + 0.003 * u;
            double w = Math.Max(2.2, 0.0034 * u) * (kind == "kill" ? 1.6 : (kind == "head" ? 1.2 : 1.0));
            return new Vector3((float)rIn, (float)(rIn + TICK_U * u * k), (float)w);
        }

        /// Draws the hit marker of `kind` ("body", "head", "kill") `age` s old at `c` (u: HudLayout.unit; gap: how far the
        /// crosshair's forms stand from the middle, px).
        public static void DrawMarker(ICanvas2D ci, Vector2 c, double u, string kind, double age, double gap)
        {
            if (Feel.OldCross)
                DrawMarkerOld(ci, c, u, kind, age, Math.Max(gap, 10.0));
            else
                HudCross.DrawMark(ci, c, u, kind, age, gap);
        }

        /// The first marker: four diagonal ticks. `ring`: the ring bloom (off in the fixed look).
        static void DrawMarkerOld(ICanvas2D ci, Vector2 c, double u, string kind, double age, double gap, bool ring = HIT_RING)
        {
            double lf = Life(kind);
            if (age < 0.0 || age >= lf)
                return;
            double a = GMath.Clampf((lf - age) / (lf * 0.5), 0.0, 1.0);
            Color col = MarkerColor(kind);
            if (ring && kind != "kill")
            {
                double big = BloomRadius(new Vector2((float)(u * 16.0 / 9.0), (float)u), kind == "head");
                double grow = 1.0 - Math.Pow(1.0 - GMath.Clampf(age / RING_GROW, 0.0, 1.0), 2.0);
                double rr = GMath.Lerp(Math.Max(gap, 10.0) + 4.0, big, grow);
                HudDraw.Ring(ci, c, rr, new Color(0f, 0f, 0f, (float)(0.35 * a)), 5.0);
                HudDraw.Ring(ci, c, rr, A(col, 0.9 * a), 2.4);
            }
            Vector3 g = TickGeometry(kind, age, u, gap);
            for (int i = 0; i < 4; i++)
            {
                Vector2 d = Diagonal(i);
                ci.DrawLine(c + d * (g.x - 1f), c + d * (g.y + 1f), new Color(0f, 0f, 0f, (float)(0.55 * a)), g.z + 2.6f, true);
                ci.DrawLine(c + d * g.x, c + d * g.y, A(col, a), g.z, true);
            }
            if (kind == "kill")
            {
                // A thin bright core along each tick: the kill's X reads hot, not just darker red.
                for (int i = 0; i < 4; i++)
                {
                    Vector2 d = Diagonal(i);
                    ci.DrawLine(c + d * (g.x + 1.5f), c + d * (g.y - 1.5f), new Color(1.0f, 0.75f, 0.6f, (float)(0.8 * a)),
                        Mathf.Max(1f, g.z * 0.3f), true);
                }
            }
        }

        /// Vector2(1, 1).normalized().rotated(i * PI * 0.5)
        static Vector2 Diagonal(int i)
        {
            var d = new GVec2(1f, 1f).Normalized().Rotated((float)(i * Math.PI * 0.5));
            return new Vector2(d.x, d.y);
        }

        /// The ring bloom's full radius on `vs`: 1/16 of the width across (a headshot's 15 % larger).
        public static double BloomRadius(Vector2 vs, bool head) => vs.x * 0.0625 * 0.5 * (head ? 1.15 : 1.0);

        /// Font size of a damage number of `amount` HP: 0.032u .. 0.05u growing a little with the damage, a headshot's
        /// 1.3 times that.
        public static int NumberSize(double amount, bool head, double u) =>
            (int)(GMath.Clampf((0.032 + amount * 0.00015) * u, 0.032 * u, 0.05 * u) * (head ? 1.3 : 1.0));

        /// str(maxi(roundi(amount), 1)): a damage number's digits (made once per value).
        public static string NumberText(double amount)
        {
            long n = Math.Max(GMath.Roundi(amount), 1L);
            if (n < Digits.Length)
                return Digits[n] ??= n.ToString(CultureInfo.InvariantCulture);
            return n.ToString(CultureInfo.InvariantCulture);
        }

        /// Draws a damage number centred on `sp`: bold slanted digits with a dark edge, `a` its opacity, grown `pop`
        /// times by the drawing, never by the font size (HudDraw.TextPopped says why).
        public static void DrawNumber(ICanvas2D ci, Vector2 sp, double amount, bool head, int fs, double a, double pop = 1.0)
        {
            string txt = NumberText(amount);
            double w = ci.StringWidth("number", txt, fs);
            ci.DrawSetTransformMatrix(new Transform2D(0f, new Vector2((float)pop, (float)pop), -0.22f, sp));
            var at = new Vector2((float)(-w * 0.5), (float)(((double)ci.FontAscent("number", fs) - ci.FontDescent("number", fs)) * 0.5));
            ci.DrawStringOutline("number", at, txt, HAlign.Left, -1f, fs, Math.Max(3, fs / 7), new Color(0.05f, 0.02f, 0.0f, (float)(0.85 * a)));
            ci.DrawString("number", at, txt, HAlign.Left, -1f, fs, A(NumberColor(head), a));
            ci.DrawSetTransformMatrix(Transform2D.Identity);
        }

        /// FLOAT numbers: how far one has risen `t` s after its hit (px), eased out over FLOAT_LIFE.
        public static double FloatRise(double t, double u)
        {
            double e = GMath.Clampf(t / FLOAT_LIFE, 0.0, 1.0);
            return FLOAT_RISE_U * u * (1.0 - Math.Pow(1.0 - e, 2.0));
        }

        /// A FLOAT number's opacity `t` s after its hit: full, then fading over its last 0.3 s.
        public static double FloatAlpha(double t) => GMath.Clampf((FLOAT_LIFE - t) / 0.3, 0.0, 1.0);

        /// The lane offset (px) of the n-th number of a quick run on one target.
        public static Vector2 FloatLane(int n, double u)
        {
            double k = FLOAT_LANES[(int)GMath.Posmod(n, FLOAT_LANES.Length)];
            return new Vector2((float)(k * FLOAT_LANE_U * u), (float)(-Math.Abs(k) * 0.016 * u));
        }

        /// Incoming damage: the angle on screen (0 = right, -PI/2 = up, the view's ahead) of `from` seen by a camera
        /// at `at` looking along `fwd` with `right` its right (all flattened to the ground). Any one space (Unity's
        /// here: the HUD flattens the camera's own axes).
        public static double DirAngle(Vector3 at, Vector3 from, Vector3 fwd, Vector3 right)
        {
            Vector3 to = from - at;
            to.y = 0f;
            if (to.magnitude < 0.1f)
                return -Math.PI * 0.5;
            to = to.normalized;
            return Math.Atan2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) - Math.PI * 0.5;
        }

        /// DAMAGE DIRECTION: a tapered red arc round the crosshair at angle `ang` (DirAngle) with a pointer outward toward
        /// the shooter; `a` its opacity, `strength` 0..1 (the damage it stands for) widens it.
        public static void DrawDir(ICanvas2D ci, Vector2 c, double u, double ang, double a, double strength)
        {
            double r = 0.19 * u;
            double span = 0.3 + 0.16 * GMath.Clampf(strength, 0.0, 1.0);
            double w = 0.02 * u;
            ci.DrawArc(c, (float)r, (float)(ang - span * 1.1), (float)(ang + span * 1.1), 24, new Color(0.35f, 0f, 0f, (float)(0.3 * a)),
                (float)(w + 0.014 * u), true);
            ci.DrawArc(c, (float)r, (float)(ang - span), (float)(ang + span), 24, new Color(0.95f, 0.08f, 0.05f, (float)(0.45 * a)), (float)w, true);
            ci.DrawArc(c, (float)r, (float)(ang - span * 0.7), (float)(ang + span * 0.7), 20, new Color(1.0f, 0.14f, 0.08f, (float)(0.75 * a)),
                (float)w, true);
            ci.DrawArc(c, (float)r, (float)(ang - span * 0.4), (float)(ang + span * 0.4), 14, new Color(1.0f, 0.3f, 0.2f, (float)(0.95 * a)),
                (float)w, true);
            GVec2 dg = GVec2.FromAngle((float)ang);
            var d = new Vector2(dg.x, dg.y);
            var s = new Vector2(d.y, -d.x);       // orthogonal()
            Vector2 bas = c + d * (float)(r + w * 0.5 + 0.004 * u);
            Vector2 tip = bas + d * (float)(0.026 * u);
            Tri[0] = tip;
            Tri[1] = bas + s * (float)(0.016 * u);
            Tri[2] = bas - s * (float)(0.016 * u);
            ci.DrawColoredPolygon(Tri, new Color(1.0f, 0.2f, 0.12f, (float)(0.95 * a)));
            TriClosed[0] = Tri[0];
            TriClosed[1] = Tri[1];
            TriClosed[2] = Tri[2];
            TriClosed[3] = tip;
            ci.DrawPolyline(TriClosed, new Color(0.2f, 0f, 0f, (float)(0.6 * a)), 1.5f, true);
        }

        // the pointer's points, reused (the HUD draws on the main thread)
        static readonly Vector2[] Tri = new Vector2[3];
        static readonly Vector2[] TriClosed = new Vector2[4];

        static Color A(Color c, double a) => new Color(c.r, c.g, c.b, (float)a);
    }
}
