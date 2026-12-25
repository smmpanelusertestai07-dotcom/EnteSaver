// The emotes' button in a match and its wheel (Unity only): a small round button beside QUICK CHAT's place, in every match.
// Held (or swiped), the wheel opens round the thumb: eight fields, the thumb's direction picks one, letting go plays it, in
// the middle nothing. A tap plays the last one again (the wheel's first before there was one). He stands for it: when the
// player cannot (he runs, reloads, heals, lies or is in the air) a short word says so. It stands where QUICK CHAT stands
// in the layout, two buttons to the right of it, with its size and opacity, whether that button shows or not, so the thumb
// finds it at one place. Asked about a finger before the network layer and the HUD; what is open over it (the chat, the
// weapon pick) keeps its taps, and a HUD button that is nearer to the finger takes it. Allocates nothing in a frame.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class HudEmotes : ITouchHandler
    {
        /// The kind of the finger it takes (the router's claim).
        public const string KIND = "emote";
        /// Held this long (s), or moved this far (canvas units), the wheel opens.
        public const double HOLD_S = EmoteWheel.HOLD_S;
        public const float SWIPE = (float)EmoteWheel.PULL;
        /// The wheel's radius and how far right of QUICK CHAT the button is, parts of the HUD's unit (the screen's height).
        public const double WHEEL = 0.235, ASIDE = 0.196;
        /// How long the word under the button stays (s).
        public const double NOTE_S = 1.4;
        public const string NOT_NOW = "STAND STILL FIRST";

        readonly HUD hud;
        readonly IPlayerControls player;              // null: the HUD editor's preview
        Canvas2D canvas;
        int[] wheel = EmoteWheel.Read("");
        int last = Emotes.None, finger = -1, field = Emotes.None;
        bool down, open;
        Vector2 start, middle;
        double held, noteT;

        public HudEmotes(HUD h, IPlayerControls p)
        {
            hud = h ?? throw new ArgumentNullException(nameof(h));
            player = p;
            ReadWheel();
            EmoteWheelDraw.Preload(wheel);
        }

        /// Its canvas over the network layer's buttons, under the panels.
        public VisualElement MakeElement(IUiFonts fonts) => canvas = Canvas2D.ForMatch(fonts, "HudEmotes", DrawOn);

        /// Its element (null until MakeElement).
        public VisualElement Element => canvas;

        /// The wheel is open, and the field under the thumb (Emotes.None: the middle).
        public bool Open => open;
        /// A finger is on its button.
        internal bool Down => down;
        public int Field => field;
        /// The middle of the open wheel, its radius.
        public Vector2 Middle => middle;
        public float WheelRadius => (float)(WHEEL * HudLayout.Unit(Vs));
        /// The word under the button ("": none).
        public string Note => noteT > 0.0 ? NOT_NOW : "";
        /// What a tap plays.
        public int Again => last != Emotes.None ? last : wheel[0];

        GVec2 Vs => new GVec2(hud.Size.x, hud.Size.y);

        void ReadWheel()
        {
            if (hud.Game != null)
                wheel = hud.Game.EmoteWheelNow();
        }

        // ------------------------------------------------------------------ the button

        /// Whether the button shows: this player can make them, he is in the fight and nothing lies over the match.
        public bool Shown => player == null || (player.EmotesOn && player.Alive && !hud.Panels.Visible);

        /// Its centre: right of QUICK CHAT's place, left of it where the screen ends.
        public Vector2 Center()
        {
            GVec2 vs = Vs;
            GDict w = hud.Widget("quickchat");
            GVec2 at = HudLayout.Center(w, vs);
            double u = HudLayout.Unit(vs), x = at.x + ASIDE * u;
            if (x + HudLayout.Radius(w, vs) + 8.0 > vs.x - HudLayout.Inset.y)
                x = at.x - ASIDE * u;
            return new Vector2((float)x, at.y);
        }

        float Radius => (float)HudLayout.Radius(hud.Widget("quickchat"), Vs);

        /// How far from its centre a tap is still the button's (as HudNet's buttons).
        public float Reach => (float)HudLayout.TouchRadius(hud.Widget("quickchat"), Vs) * 1.15f;

        // ------------------------------------------------------------------ the thumb

        public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
        {
            if (down || player == null || hud.EditorMode || !hud.Visible || !Shown || !hud.IsProcessingInput()
                || hud.Net != null && hud.Net.Covered(position))
                return false;
            float far = Vector2.Distance(position, Center());
            if (far > Reach || hud.ButtonDistance(position) < far / Mathf.Max(Reach / 1.15f, 1f))
                return false;
            claim.Kind = KIND;
            claim.Id = KIND;
            down = true;
            hud.ShowPress(KIND);
            finger = index;
            start = position;
            held = 0.0;
            field = Emotes.None;
            return true;
        }

        public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
        {
            if (!down || index != finger)
                return;
            if (!open && Vector2.Distance(position, start) >= SWIPE)
                OpenWheel();
            if (open)
                Point(position);
        }

        public void TouchUp(int index, bool canceled, TouchClaim claim)
        {
            if (!down || index != finger)
                return;
            int e = open ? (field != Emotes.None ? wheel[field] : Emotes.None) : Again;
            Close();
            if (!canceled && e != Emotes.None)
                Play(e);
        }

        void OpenWheel()
        {
            open = true;
            ReadWheel();
            float r = WheelRadius + 6f;
            Vector2 s = hud.Size;
            middle = new Vector2(Mathf.Clamp(start.x, r, Mathf.Max(r, s.x - r)), Mathf.Clamp(start.y, r, Mathf.Max(r, s.y - r)));
            HUD.Play("ui_click", -8.0);
        }

        /// The thumb's direction from the wheel's middle picks the field.
        void Point(Vector2 at)
        {
            Vector2 d = at - middle;
            field = EmoteWheel.FieldAt(d.x, d.y, WheelRadius * EmoteWheelDraw.MIDDLE);
        }

        void Close()
        {
            down = open = false;
            finger = -1;
            field = Emotes.None;
        }

        void Play(int e)
        {
            last = e;
            if (player.PlayEmote(e))
                noteT = 0.0;
            else
            {
                noteT = NOTE_S;
                hud.ShowPress(KIND, true);
            }
            HUD.Play("ui_click", -8.0);
        }

        // ------------------------------------------------------------------ the frame

        public void Tick(double real)
        {
            noteT = Math.Max(noteT - real, 0.0);
            if (!down)
                return;
            if (!Shown || !hud.Visible)
            {
                Close();                              // he fell, or something came over the match
                return;
            }
            held += real;
            if (!open && held >= HOLD_S)
                OpenWheel();
        }

        public void QueueRedraw() => canvas?.QueueRedraw();

        /// What its canvas shows (a test's RecordingCanvas too).
        public void DrawOn(ICanvas2D ci)
        {
            if (!Shown)
                return;
            Vector2 c = Center();
            float r = Radius;
            float o = (float)HUD.Opacity(hud.Widget("quickchat"));
            double press = hud.PressLevel(KIND);
            HudDraw.SmallDisc(ci, c, r, o, press);
            EmoteWheelDraw.Face(ci, c, r, HudDraw.Under(new Color(1f, 1f, 1f, 0.95f * o), press), HudNet.Hole(press, o));
            if (open)
                EmoteWheelDraw.Wheel(ci, middle, WheelRadius, wheel, field, (int)(0.0185 * HudLayout.Unit(Vs)));
            else if (noteT > 0.0)
                HudDraw.Text(ci, NOT_NOW, c + new Vector2(0f, r + 14f), HudNet.NOTE_FONT, UiColor.WithAlpha(UiKit.TEXT, (float)Math.Min(noteT * 4.0, 1.0)), 1, 4);
        }
    }
}
