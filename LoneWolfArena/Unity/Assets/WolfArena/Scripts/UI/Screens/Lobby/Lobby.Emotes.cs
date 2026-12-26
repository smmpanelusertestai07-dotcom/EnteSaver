// The emotes in the lobby (Unity only): while friends stand beside him a small button beside the own man's feet, alone a long touch on
// him (App's LobbyEntry); it opens the wheel beside him (the same eight fields as in a match), a tap on a field plays that one on him,
// a tap beside it or back closes it. The figures
// are the stage's (IEmoteStage, App's LobbyStage.Emotes.cs); without such a stage there is no button. What a friend of the
// group makes is shown on his figure (ShowEmote). Allocates nothing in a frame.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The lobby's stage as its emotes play on it: `id` null is the own man, else a member of the group.</summary>
    public interface IEmoteStage
    {
        /// <summary>The figure makes emote `emote` (false: no such figure, or he cannot now).</summary>
        bool PlayEmote(string id, int emote);
    }

    public sealed partial class Lobby
    {
        public const float EMOTE_BUTTON = 60f;                                            // its side
        static readonly Vector2 EMOTE_ASIDE = new Vector2(-138f, -14f);                   // from his feet
        public const float EMOTE_WHEEL = 168f;                                            // the wheel's radius
        static readonly Vector2 EMOTE_WHEEL_AT = new Vector2(-168f, -196f);               // its middle from the button's
        public const int EMOTE_NAME_FONT = 14;

        /// <summary>The button beside his feet ("EmoteButton"; null before it was needed).</summary>
        public UiButton EmoteButton { get; private set; }

        /// <summary>The open wheel (null: closed); it lies on "EmoteLayer", which takes the taps beside it.</summary>
        public EmoteWheelView EmoteWheelOpen { get; private set; }

        /// <summary>The own man has begun emote `e` from the wheel (the group's carrier tells the friends).</summary>
        public event Action<int> EmoteMade;

        VisualElement emoteLayer;
        // the finger on the button, where it went down, how long it is there (s), whether it opened the wheel by holding or pulling, and
        // whether it was off its start at all
        int emoteFinger = PointerId.invalidPointerId;
        Vector2 emoteFrom;
        double emoteHeld;
        bool emoteSlides, emotePulled;
        Vector2 emoteAt = new Vector2(float.NaN, 0f);

        /// <summary>Each frame, after the plates: the button beside his feet, there in a row with friends, away while he is covered.</summary>
        void LayTheEmotes(double delta)
        {
            if (!(Lineup is IEmoteStage) || MainUi == null || panel == null)
                return;
            Vector2 feet = Vector2.zero;
            bool on = !PlatesCovered() && Lineup.PlatePoints(null, 0f, panel, out _, out feet, out _);
            if (EmoteButton == null)
            {
                if (!on)
                    return;
                EmoteButton = DrawnButton("EmoteButton", DrawEmoteButton);
                EmoteButton.RegisterCallback<PointerDownEvent>(e => EmoteDown(e.pointerId, e.position), TrickleDown.TrickleDown);
                EmoteButton.RegisterCallback<PointerMoveEvent>(e => EmoteMove(e.pointerId, e.position), TrickleDown.TrickleDown);
                EmoteButton.RegisterCallback<PointerUpEvent>(e => EmoteUp(e.pointerId), TrickleDown.TrickleDown);
                EmoteButton.RegisterCallback<PointerCancelEvent>(e => EmoteGone(e.pointerId), TrickleDown.TrickleDown);
                EmoteButton.RegisterCallback<PointerCaptureOutEvent>(e => EmoteGone(e.pointerId));
                EmoteButton.Pressed += () =>
                {
                    if (emoteSlides)
                        return;                                 // (the wheel was open under this finger: it has picked, or not)
                    UiKit.Play("ui_click", -6.0);
                    OpenEmotes();
                };
                EmoteButton.style.position = Position.Absolute;
                EmoteButton.style.width = EmoteButton.style.height = EMOTE_BUTTON;
                MainUi.Add(EmoteButton);
            }
            bool seen = on && lineupOn;
            if (UiLayout.IsVisible(EmoteButton) != seen)
                UiLayout.SetVisible(EmoteButton, seen);
            if (!on)
            {
                EmoteGone(emoteFinger);
                CloseEmotes();
                return;
            }
            if (emoteFinger == PointerId.invalidPointerId)
                emoteSlides = false;
            else if (!emoteSlides && (emoteHeld += delta) >= EmoteWheel.HOLD_S)
                SlideOpen();
            Rect ub = MainUi.worldBound;
            Vector2 at = feet - (float.IsNaN(ub.x) ? Vector2.zero : ub.position) + EMOTE_ASIDE;
            if ((at - emoteAt).sqrMagnitude < 0.25f)
                return;
            emoteAt = at;
            EmoteButton.style.left = at.x - EMOTE_BUTTON * 0.5f;
            EmoteButton.style.top = at.y - EMOTE_BUTTON * 0.5f;
            LayTheWheel();
        }

        // ---- the match's rule (UI.Hud's HudEmotes): held, or pulled off its start, the button opens the wheel; the finger's way from
        // there points at a field, letting go plays it, and back in the middle nothing. (The button has the pointer: the hero does not turn.)

        public void EmoteDown(int finger, Vector2 at)
        {
            if (emoteFinger != PointerId.invalidPointerId && emoteFinger != finger)
                return;
            emoteFinger = finger;
            emoteFrom = at;
            emoteHeld = 0.0;
            emoteSlides = emotePulled = false;
        }

        public void EmoteMove(int finger, Vector2 at)
        {
            if (finger != emoteFinger || finger == PointerId.invalidPointerId)
                return;
            Vector2 way = at - emoteFrom;
            if (way.magnitude > EmoteWheel.PULL)
            {
                emotePulled = true;
                if (!emoteSlides)
                    SlideOpen();
            }
            if (emoteSlides && EmoteWheelOpen != null)
                EmoteWheelOpen.Light(EmoteWheel.FieldAt(way.x, way.y, EMOTE_WHEEL * EmoteWheelDraw.MIDDLE));
        }

        // (where it was last: a release may come with the place of another finger that is down, UiButton's Click)
        public void EmoteUp(int finger)
        {
            if (finger != emoteFinger || finger == PointerId.invalidPointerId)
                return;
            emoteFinger = PointerId.invalidPointerId;
            if (!emoteSlides || EmoteWheelOpen == null)
                return;
            if (EmoteWheelOpen.Lit != Emotes.None)
                PlayFromWheel(EmoteWheelOpen.Lit);
            else if (emotePulled)
                CloseEmotes();                                  // (back in the middle; only held, a slow tap: it stays open)
        }

        // the system took the finger away, or the button goes: nothing is played
        public void EmoteGone(int finger)
        {
            if (finger != emoteFinger || finger == PointerId.invalidPointerId)
                return;
            emoteFinger = PointerId.invalidPointerId;
            if (emoteSlides)
                CloseEmotes();
        }

        void SlideOpen()
        {
            emoteSlides = true;
            if (EmoteWheelOpen != null)
                return;
            UiKit.Play("ui_click", -6.0);
            OpenEmotes();
        }

        static void DrawEmoteButton(ICanvas2D ci, UiButton b)
        {
            Vector2 c = ci.Size * 0.5f;
            float r = ci.Size.x * 0.5f - 2f;
            HudDraw.Disk(ci, c, r, UiColor.WithAlpha(b.IsPressed() ? UiKit.CARD : UiKit.PAGE_BOTTOM, 0.86f));
            HudDraw.Ring(ci, c, r - 1.0, UiColor.WithAlpha(UiKit.ACCENT, 0.9f), 2.0);
            EmoteWheelDraw.Face(ci, c, r, UiKit.TEXT, UiKit.PAGE_BOTTOM);
        }

        /// <summary>The wheel opens beside him.</summary>
        public void OpenEmotes()
        {
            if (EmoteWheelOpen != null || MainUi == null)
                return;
            emoteLayer = new VisualElement { name = "EmoteLayer" };
            UiKit.FullRect(emoteLayer);
            emoteLayer.RegisterCallback<PointerDownEvent>(e =>
            {
                CloseEmotes();
                e.StopPropagation();
            });
            EmoteWheelOpen = new EmoteWheelView(EMOTE_WHEEL, EMOTE_NAME_FONT);
            if (WolfArena.Core.Services.TryGet<GameState>(out var g))
                EmoteWheelOpen.Wheel = g.EmoteWheelNow();
            EmoteWheelOpen.style.position = Position.Absolute;
            EmoteWheelOpen.Picked += PlayFromWheel;
            emoteLayer.Add(EmoteWheelOpen);
            MainUi.Add(emoteLayer);
            LayTheWheel();
        }

        // beside the button, all of it on the screen
        void LayTheWheel()
        {
            if (EmoteWheelOpen == null || float.IsNaN(emoteAt.x))
                return;
            Vector2 vs = layout.size;
            if (!(vs.x > 0f) || !(vs.y > 0f))
                vs = Viewport;
            const float in_ = EMOTE_WHEEL + 8f;
            EmoteWheelOpen.style.left = Mathf.Clamp(emoteAt.x + EMOTE_WHEEL_AT.x, in_, Mathf.Max(in_, vs.x - in_)) - EMOTE_WHEEL;
            EmoteWheelOpen.style.top = Mathf.Clamp(emoteAt.y + EMOTE_WHEEL_AT.y, in_, Mathf.Max(in_, vs.y - in_)) - EMOTE_WHEEL;
        }

        void PlayFromWheel(int field)
        {
            int e = EmoteWheelOpen.Wheel[field];
            CloseEmotes();
            UiKit.Play("ui_select", -6.0);
            if (Lineup is IEmoteStage stage && stage.PlayEmote(null, e))
                EmoteMade?.Invoke(e);
        }

        /// <summary>The wheel closes; false: it was not open.</summary>
        public bool CloseEmotes()
        {
            if (EmoteWheelOpen == null)
                return false;
            EmoteWheelOpen = null;
            emoteLayer.RemoveFromHierarchy();
            emoteLayer = null;
            return true;
        }

        /// <summary>A friend of the group makes emote `e`: his figure does.</summary>
        public void ShowEmote(string id, int e)
        {
            if (!string.IsNullOrEmpty(id) && Emotes.Known(e) && Lineup is IEmoteStage stage)
                stage.PlayEmote(id, e);
        }
    }
}
