// HUD: the led first round (Game/Arena/Arena.Lesson.cs; this game's own). One line under the score says what to do now, a marigold
// ring stands round the control that does it, and when nothing has come of it for a while the line flares up again and a hand shows
// the move. No other match draws any of it.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        /// What each step says (LessonStep's order), and what the player reads who went down.
        public static readonly IReadOnlyList<string> LESSON_LINES = new[]
        {
            "", "MOVE TO THE MARK", "DRAG TO LOOK", "HOLD TO FIRE", "TAP: SHIELD WALL", "BEAT THE BOT", "",
        };
        public const string LESSON_AGAIN = "TRY AGAIN";
        /// Without progress for this long (s) the hand comes, once round in LESSON_ROUND_S, until something happens.
        public const double LESSON_SLOW_S = 8.0, LESSON_ROUND_S = 2.4;
        /// The fight's line goes after this long: he has other things to look at.
        public const double LESSON_FIGHT_S = 5.0;
        /// The line's letters, its plate's height and room at the sides, its gap to the score, and the ring's width and gap to the
        /// button (of u).
        const double LESSON_FS = 0.04, LESSON_H = 0.066, LESSON_SIDE = 0.026, LESSON_UNDER = 0.02, LESSON_RING = 0.0056, LESSON_OUT = 0.013;
        /// Where one drags to look: this far right of the middle and over it, a ring as large as a button (of u).
        const double LOOK_X = 0.43, LOOK_Y = 0.07, LOOK_R = 0.055;
        static readonly Color LESSON_HAND = new Color32(0xF3, 0xEB, 0xD8, 0xFF);

        readonly Vector2[] lessonNose = new Vector2[3], lessonFinger = new Vector2[4];

        LessonStep StepNow => !Deaf && arena is ILessonView l ? l.LessonStep : LessonStep.None;

        /// Where the led round's line stands on the glass now; empty while there is none.
        public Rect LessonPlate { get; private set; }

        void DrawLesson(ICanvas2D ci, double u)
        {
            LessonPlate = default;
            LessonStep step = StepNow;
            if (step == LessonStep.None || step == LessonStep.Won)
                return;
            var l = (ILessonView)arena;
            bool again = l.LessonAgain;
            double late = again || step == LessonStep.Fight ? -1.0 : l.LessonWait - LESSON_SLOW_S;
            if (again || step != LessonStep.Fight || l.LessonWait < LESSON_FIGHT_S)
                DrawLessonLine(ci, again ? LESSON_AGAIN : LESSON_LINES[(int)step], late, u);
            if (again || !LessonRing(step, u, out GVec2 c, out double r))
                return;
            double beat = 0.5 - 0.5 * Math.Cos(time * 2.0 * Math.PI);
            ci.DrawArc(V(c), (float)(r + (LESSON_OUT + 0.008 * beat) * u), 0f, Mathf.PI * 2f, 56, A(UiKit.GOLD, 1.0 - 0.35 * beat), (float)(LESSON_RING * u), true);
            if (step == LessonStep.Look)
                DrawLessonSide(ci, c, r, l.LessonSide, u);
            if (late >= 0.0)
                DrawLessonHand(ci, step, c, r, l.LessonSide, late, u);
        }

        // The control the step speaks of (false: none).
        bool LessonRing(LessonStep step, double u, out GVec2 c, out double r)
        {
            GVec2 vs = Vs;
            c = default;
            r = 0.0;
            if (step == LessonStep.Fight)
                return false;
            if (step == LessonStep.Look)
            {
                c = new GVec2((float)(size.x * 0.5 + LOOK_X * u), (float)(size.y * 0.5 - LOOK_Y * u));
                r = LOOK_R * u;
                return true;
            }
            GDict w = W(step == LessonStep.Move ? "joystick" : step == LessonStep.Fire ? "fire_r" : "wall");
            c = HudLayout.Center(w, vs);
            r = HudLayout.Radius(w, vs);
            return true;
        }

        void DrawLessonLine(ICanvas2D ci, string line, double late, double u)
        {
            int fs = (int)(LESSON_FS * u);
            double wide = HudDraw.TextWidth(ci, line, fs, "heavy") + LESSON_SIDE * 2.0 * u;
            Rect r = Rc(size.x * 0.5 - wide * 0.5, R(ScoreRectG()).yMax + LESSON_UNDER * u, wide, LESSON_H * u);
            LessonPlate = r;
            // (each time the hand begins again the plate's edge flares)
            double flare = late < 0.0 ? 0.0 : Math.Max(0.0, 1.0 - late % LESSON_ROUND_S / 0.5);
            HudDraw.CutPlate(ci, r, TIP_CUT * u, A(PLATE_INK, PLATE));
            HudDraw.CutEdge(ci, r, TIP_CUT * u, A(UiKit.GOLD, 1.0), (2.0 + 4.0 * flare) * u / 960.0);
            HudDraw.Text(ci, line, P(r.center.x, r.center.y), fs, UiKit.TEXT, 1, 0, "heavy");
        }

        // The way the view has to turn: an arrowhead at that side of the ring.
        void DrawLessonSide(ICanvas2D ci, GVec2 c, double r, int side, double u)
        {
            float x = (float)(c.x + side * (r + 0.034 * u)), far = (float)(side * 0.026 * u), half = (float)(0.02 * u);
            lessonNose[0] = new Vector2(x, c.y - half);
            lessonNose[1] = new Vector2(x + far, c.y);
            lessonNose[2] = new Vector2(x, c.y + half);
            ci.DrawColoredPolygon(lessonNose, UiKit.GOLD);
        }

        // A finger that shows the move, slowly: the stick pushed up, the view dragged to its side, FIRE held, WALL tapped.
        void DrawLessonHand(ICanvas2D ci, LessonStep step, GVec2 c, double r, int side, double late, double u)
        {
            double t = late % LESSON_ROUND_S / LESSON_ROUND_S;
            double a = Math.Min(1.0, Math.Min(t, 1.0 - t) / 0.12);                          // it comes and goes
            double way = GMath.Clampf((t - 0.2) / 0.5, 0.0, 1.0);
            way = way * way * (3.0 - 2.0 * way);
            double x = c.x, y = c.y, down = 1.0;
            switch (step)
            {
                case LessonStep.Move:
                    y -= way * r * 0.95;
                    break;
                case LessonStep.Look:
                    x += side * (way - 0.35) * r * 2.6;
                    break;
                case LessonStep.Fire:
                    down = t > 0.2 && t < 0.85 ? 1.0 : 0.0;
                    break;
                default:
                    down = t > 0.3 && t < 0.45 || t > 0.6 && t < 0.75 ? 1.0 : 0.0;
                    break;
            }
            float tip = (float)(0.021 * u), lift = (float)((1.0 - down) * 0.012 * u);
            var p = new Vector2((float)x + lift, (float)y + lift);
            if (down > 0.0)
                ci.DrawArc(p, tip * 1.7f, 0f, Mathf.PI * 2f, 32, A(LESSON_HAND, 0.55 * a), (float)(0.004 * u), true);
            DrawFinger(ci, p, tip + (float)(0.004 * u), A(UiKit.INK, 0.85 * a), u);
            DrawFinger(ci, p, tip, A(LESSON_HAND, a), u);
        }

        // The tip at `p`, the finger down to the right of it.
        void DrawFinger(ICanvas2D ci, Vector2 p, float half, Color col, double u)
        {
            var along = new Vector2(0.5f, 0.866f);
            var side = new Vector2(-along.y, along.x) * half;
            Vector2 end = p + along * (float)(0.085 * u);
            lessonFinger[0] = p + side;
            lessonFinger[1] = p - side;
            lessonFinger[2] = end - side;
            lessonFinger[3] = end + side;
            ci.DrawColoredPolygon(lessonFinger, col);
            ci.DrawCircle(p, half, col, true, -1f, true);
        }
    }
}
