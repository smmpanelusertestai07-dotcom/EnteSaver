// HudNet, the calls to the team in DUO and SQUAD. MARKER on an enemy marks him: a staff where he was, and ENEMY HERE with it (FoeMarks:
// both messages exist, no new one). QUICK CHAT pushed to one side says one of four phrases at once, without a panel; a short tap opens
// the panel as before. Unity's own: the Godot game marked places only and opened the panel with the press.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HudNet
    {
        /// The phrase that goes with the mark of an enemy (NetChat.TEAM_QUICK's ids).
        public const long ENEMY_HERE = 101;
        /// What QUICK CHAT says when it is pushed up, right, down, left.
        public static readonly long[] CALLS = { ENEMY_HERE, 107, 103, 100 };
        /// How far the finger is pushed for it, how near the crosshair an enemy is marked, and how far off the button the four
        /// words stand (pixels of 960 a screen's height).
        const double CALL_PUSH = 40.0, FOE_NEAR = 60.0, CALL_AWAY = 80.0;
        /// The words come after this long (a short tap does not show them), and stay so long once one is said (s).
        const double CALL_AFTER = 0.12, CALL_STAYS = 0.4;
        /// Half the width of a man (m), the staff's height, and how much higher every second mark is put: who has not moved since the
        /// last one is marked anew all the same (the message has no time, and a place to the centimetre).
        const float MAN_HALF = 0.3f, STAFF_M = 1.8f, AGAIN_UP = 0.02f;

        readonly FoeMarks foes = new FoeMarks();
        static readonly string EnemyHere = HudNetRules.QuickText(ENEMY_HERE);

        bool again;                            // the next mark of an enemy is a second one (AGAIN_UP)
        bool calling, called;                  // a finger is on QUICK CHAT; its call is out
        Vector2 callFrom;
        int callWay = -1;
        double callT = double.NegativeInfinity, saidT = double.NegativeInfinity;

        double Px => HudLayout.Unit(G(Size)) / 960.0;

        // ------------------------------------------------------------------ the mark of an enemy

        /// The live marks, and which of them are an enemy's (every frame).
        void ReadMarks()
        {
            if (link == null)
            {
                markers.Clear();
                return;
            }
            link.LiveMarkers(markers);
            for (int i = 0; i < markers.Count; i++)
                foes.Stands(markers[i].Key, markers[i].Value.x, markers[i].Value.y, markers[i].Value.z, time);
        }

        /// The enemy the crosshair is on, or who is at most FOE_NEAR beside it, in plain sight and not too far to be marked; null: none.
        public IFighterView FoeInSight()
        {
            HudPlayer pl = hud.Player;
            Camera cam = pl?.Camera;
            IReadOnlyList<IFighterView> all = hud.Fighters;
            if (cam == null || all == null)
                return null;
            IFighterView me = pl.Fighter, best = null;
            Vector2 vs = Size, mid = vs * 0.5f;
            float near = (float)(FOE_NEAR * Px);
            for (int i = 0; i < all.Count; i++)
            {
                IFighterView f = all[i];
                if (f == null || f == me || !f.Alive || (me != null && f.Team >= 0 && f.Team == me.Team) || !hud.Seen(f))
                    continue;
                Vector3 feet = f.Position, head = HudFighters.Head(f);
                if (Vector3.Distance(feet, pl.Position) > HudNetRules.MARKER_MAX_M || HUD.Behind(cam, feet) || HUD.Behind(cam, head))
                    continue;
                Vector2 a = HUD.Project(cam, head, vs.y), b = HUD.Project(cam, feet, vs.y), along = b - a;
                float k = Mathf.Clamp01(Vector2.Dot(mid - a, along) / Mathf.Max(along.sqrMagnitude, 1e-4f));
                float half = Mathf.Abs(along.y) / Mathf.Max(head.y - feet.y, 0.3f) * MAN_HALF;
                float d = Vector2.Distance(mid, a + along * k) - half;
                if (d < near)
                {
                    near = d;
                    best = f;
                }
            }
            return best;
        }

        // The mark at his feet and the phrase, to the team; whoever gets only one of them has a place's mark or a line of the chat
        void MarkFoe(IFighterView foe)
        {
            string why = link != null ? link.SendMarker(foe.Position + new Vector3(0f, again ? AGAIN_UP : 0f, 0f)) : "OFF";
            if (why == "WAIT")
                Say(MarkerWaitNote);
            if (why != "")
                return;
            again = !again;
            if (link.SendQuick(ENEMY_HERE, TeamTabs()) == "")
            {
                AddLine("YOU", EnemyHere, true);
                saidT = time;
            }
            foes.Said(link.MyId, time);
            Say("ENEMY MARKED");
        }

        // ------------------------------------------------------------------ the call of one who is down

        static readonly string DownHere = HudNetRules.QuickText(HudNetRules.DOWN_HERE);

        /// A mate's sign beats so often for his call, and so long (s).
        const double CALLED_S = 2.0, CALLED_BEATS = 3.0;

        /// When each member of the side last called, by the number the team's list gives him.
        readonly double[] calledT = { -100.0, -100.0, -100.0, -100.0, -100.0, -100.0, -100.0, -100.0, -100.0 };

        /// Somebody is there to hear a call.
        public bool SomebodyHears => TeamTabs();

        /// CALL: DOWN HERE to the side; with the chat off the mark at his feet, which that switch does not hold. False: not now (a line
        /// went out a moment ago).
        public bool CallDown(Vector3 at)
        {
            if (!SomebodyHears)
                return false;
            string why = link.SendQuick(HudNetRules.DOWN_HERE, true);
            if (why == "")
            {
                AddLine("YOU", DownHere, true);
                saidT = time;
            }
            return why == "" || (why != "WAIT" && link.SendMarker(at) == "");
        }

        void Called(int n)
        {
            if (n > 0 && n < calledT.Length)
                calledT[n] = time;
        }

        /// How far the beat of member `n`'s sign is, 0 to 1; -1: he has not called.
        public double CallBeat(int n)
        {
            double t = n > 0 && n < calledT.Length ? time - calledT[n] : CALLED_S;
            return t < CALLED_S ? t * CALLED_BEATS / CALLED_S % 1.0 : -1.0;
        }

        // ------------------------------------------------------------------ the marks

        /// The marks for the small map: how many, and of each its place, its colour (an enemy's vermilion, else its player's) and how
        /// solid it is.
        public int Marks => markers.Count;

        public double Mark(int i, out Vector3 at, out Color col)
        {
            at = markers[i].Value;
            double solid = foes.Solid(markers[i].Key, time);
            col = solid >= 0.0 ? UiKit.HIT : HudTeam.SlotColor(Math.Max(MemberNumber(markers[i].Key), 1));
            return solid >= 0.0 ? solid : 1.0;
        }

        // An enemy's mark: a vermilion staff with two cream bands where he was, a drop on top, over it how far it is and who says so.
        // Out of sight the drop stands at the screen's edge in his direction.
        void DrawFoeMark(ICanvas2D ci, Camera cam, Vector2 vs, Vector3 foot, Vector3 me, int n, float a)
        {
            float px = (float)Px;
            Vector3 top = foot + Vector3.up * STAFF_M;
            bool behind = HUD.Behind(cam, top) || HUD.Behind(cam, foot);
            Vector2 head = HudTeam.EdgePoint(HUD.Project(cam, top, vs.y), behind, vs, 48.0, out bool edge);
            if (!edge && !behind)
            {
                Vector2 low = HUD.Project(cam, foot, vs.y);
                float wide = Mathf.Clamp((low - head).magnitude * 0.03f, 3f * px, 8f * px);
                ci.DrawLine(low, head, A(UiKit.GLASS, 0.8f * a), wide + 3f * px, true);
                ci.DrawLine(low, head, A(UiKit.HIT, a), wide, true);
                for (int i = 1; i <= 2; i++)
                {
                    Vector2 at = Vector2.Lerp(low, head, i * 0.3f), up = (head - low) * 0.05f;
                    ci.DrawLine(at - up, at + up, A(UiKit.TEXT, a), wide, true);
                }
            }
            Drop(ci, head - new Vector2(0f, 9f * px), 13f * px, A(UiKit.HIT, a), A(UiKit.GLASS, 0.85f * a));
            int fs = (int)(22f * px);
            string far = MetresText(Math.Round(Vector3.Distance(me, foot), MidpointRounding.AwayFromZero));
            float w = (float)TextW(far, fs, "bold") + 14f * px, h = 28f * px, box = 20f * px;
            var plate = new Rect(head.x - (w + box) * 0.5f, head.y - 58f * px, w + box, h);
            ci.DrawRect(plate, A(HUD.PLATE_INK, HUD.PLATE * a));
            HudTeam.NumberBox(ci, n, new Vector2(plate.x + box * 0.5f + 3f * px, plate.center.y), box * 0.9f, a);
            HudDraw.Text(ci, far, new Vector2(plate.x + box + w * 0.5f, plate.center.y), fs, A(UiKit.TEXT, a), 1, 2, "bold");
        }

        static readonly Vector2[] DropShape = MakeDrop(), dropAt = new Vector2[DropShape.Length];

        // a drop of water around the origin, 1 from its middle to its tip (up)
        static Vector2[] MakeDrop()
        {
            var p = new Vector2[14];
            p[0] = new Vector2(0f, -1f);
            for (int i = 1; i < p.Length; i++)
            {
                float a = Mathf.Lerp(-25f, 205f, (i - 1) / (p.Length - 2f)) * Mathf.Deg2Rad;
                p[i] = new Vector2(Mathf.Cos(a) * 0.66f, Mathf.Sin(a) * 0.66f + 0.3f);
            }
            return p;
        }

        /// A drop at `c`, `r` from its middle to its tip, in `col` with an edge.
        internal static void Drop(ICanvas2D ci, Vector2 c, float r, Color col, Color edge)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                float k = pass == 0 ? r * 1.3f : r;
                for (int i = 0; i < dropAt.Length; i++)
                    dropAt[i] = c + DropShape[i] * k;
                ci.DrawColoredPolygon(dropAt, pass == 0 ? edge : col);
            }
        }

        // ------------------------------------------------------------------ QUICK CHAT pushed to one side

        void CallBegins(Vector2 at)
        {
            HUD.Play("ui_click", -8.0);
            calling = true;
            called = false;
            callWay = -1;
            callFrom = at;
            callT = time;
        }

        void CallMoves(Vector2 at)
        {
            Vector2 by = at - callFrom;
            if (!calling || called || !TeamTabs() || by.magnitude <= CALL_PUSH * Px)
                return;
            callWay = Mathf.Abs(by.x) > Mathf.Abs(by.y) ? (by.x > 0f ? 1 : 3) : by.y > 0f ? 2 : 0;
            called = true;
            callT = time;
            Quick(CALLS[callWay], true);
        }

        // (the finger lifts without a call: a tap, which opens the panel or closes it)
        void CallEnds(bool canceled)
        {
            bool tap = calling && !called && !canceled;
            calling = false;
            if (tap)
                ToggleBubble();
        }

        /// The four words stand round QUICK CHAT now (MARKER beside it is away for them).
        bool CallsShow => (called ? time - callT < CALL_STAYS : calling && time - callT >= CALL_AFTER) && TeamTabs();

        // The four words round the button while a finger is on it, the one that is said in teal, and the wait for the next as a ring.
        void DrawCalls(ICanvas2D ci)
        {
            if (!CenterOf("quickchat", out Vector2 c))
                return;
            float px = (float)Px;
            double wait = time - saidT;
            if (wait < HudNetRules.RATE_S)
                HudDraw.Ring(ci, c, Radius("quickchat") - 1.5f * px, A(UiKit.TEXT, 0.9f), 3.0 * px, 1.0 - wait / HudNetRules.RATE_S);
            if (!CallsShow)
                return;
            Vector2 vs = Size;
            int fs = (int)(22f * px);
            for (int i = 0; i < CALLS.Length; i++)
            {
                string text = HudNetRules.QuickText(CALLS[i]);
                float w = (float)TextW(text, fs, "bold") + 24f * px, h = 38f * px, away = (float)CALL_AWAY * px;
                Vector2 at = c + (i == 0 ? new Vector2(0f, -away) : i == 1 ? new Vector2(away * 0.7f + w * 0.5f, 0f)
                    : i == 2 ? new Vector2(0f, away) : new Vector2(-away * 0.7f - w * 0.5f, 0f));
                at.x = Mathf.Clamp(at.x, w * 0.5f + 6f, vs.x - w * 0.5f - 6f);
                at.y = Mathf.Clamp(at.y, h * 0.5f + 6f, vs.y - h * 0.5f - 6f);
                ci.DrawRect(new Rect(at.x - w * 0.5f, at.y - h * 0.5f, w, h), called && i == callWay ? UiKit.ACCENT_FILL : A(HUD.PLATE_INK, 0.82f));
                HudDraw.Text(ci, text, at, fs, UiKit.TEXT, 1, 2, "bold");
            }
        }
    }
}
