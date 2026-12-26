// HUD, the player knocked down in DUO and SQUAD. He crawls and looks round, and that is all he can do: the stick, the eye, the gear, the
// chat and the voice stay; what belongs to the fight goes out, the gun's panel too, and comes back when he is helped up. Where FIRE was
// he gets CALL, one big button with the sign his side sees over him. Unity's own: the Godot game greyed the buttons and left them all
// standing (Tools/ported_from/cross.txt).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        /// CALL's id among the buttons, its size (of FIRE's), and how long after the knock it is there: a finger that was shooting a
        /// moment ago wants no call. Between two calls lie CALL_PAUSE_S, which its ring shows in CALL_STEPS steps; one that the chat
        /// does not take yet (a line a moment ago) is tried again CALL_TRIES times.
        public const string CALL = "call";
        const double CALL_SIZE = 0.92, CALL_FROM_S = 0.3, CALL_PAUSE_S = 5.0, CALL_AGAIN_S = 0.25;
        const int CALL_STEPS = 20, CALL_TRIES = 12;

        /// The first call goes by itself, and one more so long (s) after the knock when nobody is with him and he has not called himself
        /// (SETTINGS > INFORMATION > AUTO CALLS; the others that do: HudNet.Auto.cs).
        public const double CALL_ONCE_MORE_S = 8.0;

        /// The fight's buttons go out in DOWN_FADE_S, in so many steps: each is painted anew that often, not in every picture.
        const double DOWN_FADE_S = 0.15;
        const int DOWN_STEPS = 3;

        /// Up again: the words over the health line, the teal edge with them, how long each stays; the edge's strength and depth, the
        /// words' place (of the height) and letters. A help that had come UP_HELPED far when he stood up is what he stands up from.
        public const string BACK_UP = "BACK UP";
        const double UP_SAY_S = 1.2, UP_EDGE_S = 0.5, UP_EDGE = 0.25, UP_DEEP = 0.10, UP_Y = 0.872, UP_FS = 0.03, UP_HELPED = 0.5;

        /// The buzz of the knock and of getting up (ms).
        const int DOWN_BUZZ = 80, UP_BUZZ = 40;

        double downK, helped, upT, callPause, callAgain;
        int callTries;
        bool onceMore;

        bool Down() => HudTeam.Knocked(player.Fighter);

        /// ... of the player of this match, if there is one.
        bool Lies => !editorMode && player != null && player.Alive && Down();

        /// How long he has been down (0: he is not).
        internal double DownFor { get; private set; }

        static bool AwayWhileDown(string id) => id != "freelook" && id != "settings";

        /// How much of a button (null: the gun's panel) is left while he is down, or gets up again.
        double DownFade(string id = null) =>
            id != null && !AwayWhileDown(id) ? 1.0 : 1.0 - Math.Ceiling(downK * DOWN_STEPS - 1e-6) / DOWN_STEPS;

        /// Somebody hears a call, and the round still goes on (against bots alone nobody does: they come by themselves).
        bool Heard => netLayer != null && netLayer.SomebodyHears && arena != null && arena.Phase == 1;

        bool CallThere => DownFor >= CALL_FROM_S && Lies && Heard;

        void TickDown(double real)
        {
            bool lies = Lies;
            if (lies && DownFor <= 0.0)
            {
                Vibrate(DOWN_BUZZ, "damage");
                callPause = 0.0;
                onceMore = true;
                CallByItself();
            }
            else if (!lies && DownFor > 0.0)
            {
                callTries = 0;
                if (helped >= UP_HELPED && player != null && player.Alive && !matchOver && arena != null && arena.Phase == 1)
                {
                    upT = UP_SAY_S;
                    Vibrate(UP_BUZZ, "damage");
                }
            }
            DownFor = lies ? DownFor + Math.Max(real, 1e-6) : 0.0;
            helped = lies && team != null ? team.ReviveProgress(player.Fighter) : -1.0;
            if (lies && onceMore && helped < 0.0 && DownFor >= CALL_ONCE_MORE_S)
            {
                onceMore = false;
                CallByItself();
            }
            downK = GMath.MoveToward(downK, lies ? 1.0 : 0.0, real / DOWN_FADE_S);
            upT = lies ? 0.0 : Math.Max(upT - real, 0.0);
            callPause = Math.Max(callPause - real, 0.0);
            if (callTries <= 0 || (callAgain -= real) > 0.0)
                return;
            callAgain = CALL_AGAIN_S;
            callTries--;
            if (Heard && netLayer.CallDown(player.Position))
            {
                callTries = 0;
                callPause = CALL_PAUSE_S;
            }
        }

        void CallByItself()
        {
            if (netLayer != null && netLayer.AutoCalls)
                CallOut();
        }

        void CallOut()
        {
            callTries = CALL_TRIES;
            callAgain = 0.0;
        }

        /// CALL was pressed: at once, unless he has just called.
        void PressCall()
        {
            if (callPause > 0.0 || callTries > 0)
            {
                ShowPress(CALL, true);
                return;
            }
            Play("ui_click", -8.0);
            onceMore = false;
            CallOut();
        }

        /// How near `pos` is to CALL's middle, in FIRE's touch radii; infinity while it is not there.
        double CallDistance(GVec2 pos, GVec2 vs)
        {
            if (!CallThere)
                return double.PositiveInfinity;
            GDict fire = W("fire_r");
            return pos.DistanceTo(HudLayout.Center(fire, vs)) / Math.Max(HudLayout.TouchRadius(fire, vs), 1.0);
        }

        /// CALL, on FIRE's canvas: the raised hand and its word in teal and cream on ink; its rim runs round until the next call.
        void DrawCall(ICanvas2D ci)
        {
            GDict fire = W("fire_r");
            Vector2 c = V(HudLayout.Center(fire, Vs));
            double u = HudLayout.Unit(Vs), px = u / 960.0, r = HudLayout.Radius(fire, Vs) * CALL_SIZE, o = Opacity(fire);
            double wait = Math.Ceiling(callPause / CALL_PAUSE_S * CALL_STEPS) / CALL_STEPS;
            Color teal = A(UiKit.ACCENT, o), pale = A(UiKit.ACCENT, 0.4 * o);
            double press = PressLevel(CALL);
            HudDraw.Ground(ci, c, r, HudDraw.FIRE_BG, o, press, Refused(CALL));
            HudDraw.Ring(ci, c, r - 2.0 * px, wait > 0.0 ? pale : teal, 4.0 * px);
            if (wait > 0.0)
                HudDraw.Ring(ci, c, r - 2.0 * px, teal, 4.0 * px, 1.0 - wait);
            team.Hand(ci, c - P(0.0, r * 0.14), r * 0.86, HudDraw.Under(wait > 0.0 ? A(UiKit.ACCENT, 0.7 * o) : teal, press),
                HudDraw.Under(wait > 0.0 ? pale : teal, press));
            HudDraw.Text(ci, "CALL", c + P(0.0, r * 0.64), (int)(0.025 * u), HudDraw.Under(A(UiKit.TEXT, (wait > 0.0 ? 0.7 : 1.0) * o), press), 1,
                press < 0.5 ? 2 : 0, "bold");
        }

        /// Up again: a teal edge that goes out at once ...
        void DrawUpEdge(ICanvas2D ci, Vector2 vs)
        {
            double left = 1.0 - (UP_SAY_S - upT) / UP_EDGE_S;
            if (upT > 0.0 && left > 0.0)
                EdgeGlow(ci, vs, A(UiKit.ACCENT, UP_EDGE * left), vs.y * UP_DEEP);
        }

        /// ... and BACK UP over the health line, which stands there again.
        void DrawBackUp(ICanvas2D ci, Vector2 vs, double u)
        {
            if (upT <= 0.0)
                return;
            int fs = (int)(UP_FS * u);
            double a = GMath.Clampf(upT / PLATE_OUT_S, 0.0, 1.0), h = fs * 1.25;
            WordPlate(ci, vs.x * 0.5, HudDraw.TextWidth(ci, BACK_UP, fs, "bold") * 0.5 + 0.004 * u, vs.y * UP_Y - h * 0.5, h, 0.02 * u, PLATE * a);
            HudDraw.Text(ci, BACK_UP, P(vs.x * 0.5, vs.y * UP_Y), fs, A(UiKit.TEXT, a), 1, 2, "bold");
        }
    }
}
