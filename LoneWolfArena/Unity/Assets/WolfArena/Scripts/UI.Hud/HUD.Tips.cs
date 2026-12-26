// HUD: the hints of a player's first matches (hud.gd _draw_tips, and ours): what a button does, in a few words on a plate beside
// it. They wait while a page lies over the match and while the player is out of the round; one goes once its button was used, all
// of them with the round's end. The match's first round names three controls, a later one two more (Arena: HudTips.Due). The med kit's
// comes in any round of such a match, when it would help him: it has a time of its own.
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
        /// A hint: the control it stands beside, its words on one line or two, the rounds that show it (1: the first; 2: every
        /// later one; ANY_ROUND: whenever its button would help, for its own HudTips.SECONDS), and whether one tap is its button's whole use (the others are held).
        public readonly struct Tip
        {
            public readonly string Id, Line, Line2;
            public readonly int Round;
            public readonly bool Tap;

            public Tip(string id, int round, bool tap, string line, string line2 = "")
            {
                Id = id;
                Round = round;
                Tap = tap;
                Line = line;
                Line2 = line2;
            }
        }

        public static readonly IReadOnlyList<Tip> TIPS = new[]
        {
            new Tip("joystick", 1, false, "MOVE"), new Tip("fire_r", 1, false, "HOLD TO FIRE", "DRAG TO AIM"),
            new Tip("wall", 1, true, "TAP: SHIELD WALL"), new Tip("jump", 2, true, "TAP: JUMP"), new Tip("scope", 2, true, "TAP: SCOPE"),
            new Tip("medkit", ANY_ROUND, true, "TAP: MEDKIT"),
        };
        public const int ANY_ROUND = 0;
        /// A control held this long (s) is known: its hint goes, in TIP_GO_S.
        public const double TIP_USED_S = 0.5, TIP_GO_S = 0.25;
        /// The letters, a line, the plate's room beside and over them, its cut corner and its gap to the button (of u).
        const double TIP_FS = 0.03, TIP_LH = 0.033, TIP_SIDE = 0.013, TIP_TOP = 0.007, TIP_CUT = 0.012, TIP_GAP = 0.014;
        /// The least room between a plate and anything else (of u), and how often a plate looks whether its place is still free (s).
        const double TIP_CLEAR = 0.004, TIP_LOOK_S = 0.5;

        double tipsTime, kitTime = HudTips.SECONDS;       // what is left of the hints' time, and of the med kit's
        bool tipsAsked;                                  // this match shows hints: what the player uses is counted from now on
        readonly double[] tipUsed = new double[TIPS.Count], tipGone = new double[TIPS.Count];
        readonly Rect[] tipPlates = new Rect[TIPS.Count];
        // what the plates were placed for, and when they look again
        Vector2 tipSize;
        GDict tipLayout;
        int tipSet;
        double tipLookAt;
        readonly Vector2[] tipNose = new Vector2[3];

        public float TipsTime
        {
            get => (float)tipsTime;
            set
            {
                tipsTime = value;
                tipsAsked |= value > 0f;
            }
        }

        /// Where the hint of the control `id` stands in the picture made last; an empty one while it is not shown.
        public Rect TipPlate(string id)
        {
            for (int i = 0; i < TIPS.Count; i++)
                if (TIPS[i].Id == id)
                    return tipPlates[i];
            return default;
        }

        // Nobody can read them now: the gun page, the score board, the chat or a menu lies over the match, or the player is out
        // of the round.
        bool TipsWait => Deaf || matchOver || panels.PickOpen || panels.BoardOpen || !player.Alive;

        int TipRound => arena != null && arena.RoundIndex > 1 ? 2 : 1;

        bool TipUsedNow(string id)
        {
            switch (id)
            {
                case "joystick":
                    return joyTouch != NoFinger && joyVec.Length() > 0.12;
                case "fire_r":
                    return heldFireR || heldFireL;
            }
            return IsPressed(id);
        }

        void TickTips(double real)
        {
            if (!tipsAsked || player == null)
                return;
            for (int i = 0; i < tipUsed.Length; i++)
            {
                if (tipUsed[i] < TIP_USED_S && TipUsedNow(TIPS[i].Id))
                    tipUsed[i] = TIPS[i].Tap ? TIP_USED_S : tipUsed[i] + real;
                if (tipUsed[i] >= TIP_USED_S)
                    tipGone[i] = Math.Min(tipGone[i] + real / TIP_GO_S, 1.0);
            }
            if (TipsWait)
                return;
            tipsTime = Math.Max(tipsTime - real, 0.0);
            if (KitInvites())
                kitTime = Math.Max(kitTime - real, 0.0);
        }

        // How long the hint `i` may still stand there (s).
        double TipLeft(int i) => TIPS[i].Round != ANY_ROUND ? tipsTime : tipsAsked && KitInvites() ? kitTime : 0.0;

        // The control is there and the player does not know it yet.
        bool TipDue(int i, int round) => (TIPS[i].Round == round || TIPS[i].Round == ANY_ROUND) && TipLeft(i) > 0.0 && tipGone[i] < 1.0 && layout.Get(TIPS[i].Id) is GDict
            && (HudLayout.Kind(TIPS[i].Id) != "button" || ButtonVisible(TIPS[i].Id));

        void DrawTips(ICanvas2D ci, Vector2 vs, double u)
        {
            DrawLesson(ci, u);                                   // (HUD.Lesson.cs)
            if ((tipsTime <= 0.0 && !(tipsAsked && kitTime > 0.0 && KitInvites())) || TipsWait)
                return;
            double px = u / 960.0;
            int round = TipRound, fs = (int)(TIP_FS * u);
            PlaceTips(ci, u, round, fs);
            for (int i = 0; i < tipPlates.Length; i++)
            {
                Rect r = tipPlates[i];
                if (r.width <= 0f)
                    continue;
                Tip t = TIPS[i];
                double b = GMath.Clampf(TipLeft(i), 0.0, 1.0) * (1.0 - tipGone[i]);
                Said(r);
                HudDraw.CutPlate(ci, r, TIP_CUT * u, A(PLATE_INK, PLATE * b));
                HudDraw.CutEdge(ci, r, TIP_CUT * u, A(UiKit.GOLD, b), 2.0 * px);
                DrawTipNose(ci, r, HudLayout.Center(W(t.Id), Vs), u, A(UiKit.GOLD, b));
                double y = r.y + (TIP_TOP + TIP_LH * 0.5) * u;
                HudDraw.Text(ci, t.Line, P(r.center.x, y), fs, A(UiKit.TEXT, b), 1, 0, "bold");
                if (t.Line2 != "")
                    HudDraw.Text(ci, t.Line2, P(r.center.x, y + TIP_LH * u), fs, A(UiKit.TEXT, b), 1, 0, "bold");
            }
        }

        // The small point at the plate's side that shows which button it speaks of.
        void DrawTipNose(ICanvas2D ci, Rect r, GVec2 c, double u, Color col)
        {
            float half = (float)(0.008 * u), far = (float)(TIP_GAP * 0.7 * u), room = (float)(TIP_CUT * u) + half;
            if (c.y > r.yMax || c.y < r.y)
            {
                float x = Mathf.Clamp(c.x, r.x + room, r.xMax - room), y = c.y > r.yMax ? r.yMax : r.y, to = c.y > r.yMax ? far : -far;
                tipNose[0] = new Vector2(x - half, y);
                tipNose[1] = new Vector2(x + half, y);
                tipNose[2] = new Vector2(x, y + to);
            }
            else
            {
                float y = Mathf.Clamp(c.y, r.y + room, r.yMax - half), x = c.x > r.xMax ? r.xMax : r.x, to = c.x > r.xMax ? far : -far;
                tipNose[0] = new Vector2(x, y - half);
                tipNose[1] = new Vector2(x, y + half);
                tipNose[2] = new Vector2(x + to, y);
            }
            ci.DrawColoredPolygon(tipNose, col);
        }

        // ------------------------------------------------------------------ where a plate stands

        /// Each due hint gets the first free place around its button, and keeps it while it is free. Without one it is left out: a
        /// plate never covers a button, the gun's panel, the map, the health line, the score or the crosshair.
        void PlaceTips(ICanvas2D ci, double u, int round, int fs)
        {
            bool anew = size != tipSize || !ReferenceEquals(layout, tipLayout) || round != tipSet;
            if (!anew && time < tipLookAt && time >= tipLookAt - TIP_LOOK_S)
            {
                for (int i = 0; i < tipPlates.Length; i++)
                    if (tipPlates[i].width > 0f && !TipDue(i, round))
                        tipPlates[i] = default;
                return;
            }
            tipSize = size;
            tipLayout = layout;
            tipSet = round;
            tipLookAt = time + TIP_LOOK_S;
            GVec2 vs = Vs;
            for (int i = 0; i < tipPlates.Length; i++)
            {
                Rect was = anew ? default : tipPlates[i];
                tipPlates[i] = default;
                if (!TipDue(i, round))
                    continue;
                if (was.width > 0f && TipFree(was, i, u))
                {
                    tipPlates[i] = was;
                    continue;
                }
                Tip t = TIPS[i];
                GDict w = W(t.Id);
                GVec2 c = HudLayout.Center(w, vs);
                double wide = Math.Max(HudDraw.TextWidth(ci, t.Line, fs), t.Line2 != "" ? HudDraw.TextWidth(ci, t.Line2, fs) : 0.0) + TIP_SIDE * 2.0 * u;
                double high = (TIP_LH * (t.Line2 != "" ? 2.0 : 1.0) + TIP_TOP * 2.0) * u, r = HudLayout.Radius(w, vs) + TIP_GAP * u;
                for (int k = 0; k < 10; k++)
                {
                    Rect at = TipBeside(k, c, r, wide, high);
                    if (!TipFree(at, i, u))
                        continue;
                    tipPlates[i] = at;
                    break;
                }
            }
        }

        // Under the button, over it, beside it towards the middle of the screen (level with it, then above and below its middle); then
        // under and over it, moved half a plate towards the middle or towards the edge.
        Rect TipBeside(int k, GVec2 c, double r, double wide, double high)
        {
            double inward = c.x > size.x * 0.5 ? -1.0 : 1.0, x = c.x - wide * 0.5, under = c.y + r, over = c.y - r - high;
            double shift = wide * 0.5 - TIP_CUT * 2.0 * HudLayout.Unit(Vs), beside = c.x + inward * (r + wide * 0.5) - wide * 0.5;
            double past = TIP_TOP * HudLayout.Unit(Vs);
            switch (k)
            {
                case 0: return Rc(x, under, wide, high);
                case 1: return Rc(x, over, wide, high);
                case 2: return Rc(beside, c.y - high * 0.5, wide, high);
                case 3: return Rc(beside, c.y - high + past, wide, high);
                case 4: return Rc(beside, c.y - past, wide, high);
                case 5: return Rc(x + inward * shift, over, wide, high);
                case 6: return Rc(x + inward * shift, under, wide, high);
                case 7: return Rc(x - inward * shift, over, wide, high);
                case 8: return Rc(x - inward * shift, under, wide, high);
                default: return Rc(c.x - inward * (r + wide * 0.5) - wide * 0.5, c.y - high * 0.5, wide, high);
            }
        }

        bool TipFree(Rect r, int me, double u)
        {
            GVec2 vs = Vs;
            float gap = (float)(TIP_CLEAR * u), mid = size.x * 0.5f, near = (float)(0.2 * u);
            if (r.x < HudLayout.Inset.x + gap || r.y < gap || r.xMax > size.x - HudLayout.Inset.y - gap || r.yMax > size.y - gap)
                return false;
            r = new Rect(r.x - gap, r.y - gap, r.width + gap * 2f, r.height + gap * 2f);
            if (r.Overlaps(new Rect(mid - near, size.y * 0.5f - near, near * 2f, near * 2f))                // the crosshair
                || r.Overlaps(new Rect(mid - near * 1.8f, size.y * 0.89f, near * 3.6f, size.y * 0.11f))     // the health line
                || r.Overlaps(R(ScoreRectG())))
                return false;
            for (int i = 0; i < HudLayout.ORDER.Count; i++)
            {
                string id = HudLayout.ORDER[i];
                GDict w = W(id);
                switch (HudLayout.Kind(id))
                {
                    case "panel":
                        if (r.Overlaps(R(HudLayout.WeaponMain(w, vs))))
                            return false;
                        for (int k = 0; k < 3; k++)
                            if (r.Overlaps(R(HudLayout.WeaponSlot(w, vs, k))))
                                return false;
                        break;
                    case "square":
                        if (r.Overlaps(R(HudLayout.MinimapRect(w, vs))))
                            return false;
                        break;
                    default:
                        if ((id == "joystick" || ButtonVisible(id)) && Reaches(r, HudLayout.Center(w, vs), HudLayout.Radius(w, vs)))
                            return false;
                        break;
                }
            }
            if (ItemInHand && (Reaches(r, ItemCenter(ITEM_USE, vs), HudLayout.Radius(W("sprint"), vs))
                || Reaches(r, ItemCenter(ITEM_AWAY, vs), HudLayout.Radius(W("sprint"), vs))))
                return false;
            IReadOnlyList<HudNet.NetButton> talk = netLayer?.ButtonCenters();
            for (int i = 0; talk != null && i < talk.Count; i++)
                if (Reaches(r, G(talk[i].C), netLayer.Radius(talk[i].Id)))
                    return false;
            for (int i = 0; i < me; i++)
                if (tipPlates[i].width > 0f && r.Overlaps(tipPlates[i]))
                    return false;
            return true;
        }

        // Whether a circle reaches into a rect.
        static bool Reaches(Rect r, GVec2 c, double radius)
        {
            double x = c.x - GMath.Clampf(c.x, r.x, r.xMax), y = c.y - GMath.Clampf(c.y, r.y, r.yMax);
            return x * x + y * y < radius * radius;
        }
    }
}
