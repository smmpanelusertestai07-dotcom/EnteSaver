// WARDROBE's page EMOTE (this game's own): the emotes' cards, he, and on both sides of him the halves of the wheel a match has. A tap on a
// card shows that emote on him; a tap on a place of the wheel puts the shown one there. The first place is the one after a win, and the
// tick at the page's foot says whether he makes it by himself then.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI
{
    internal sealed class WardrobeEmotes
    {
        public const string AFTER_WIN = "AUTOPLAY EMOTE ON VICTORY";
        public const int COLUMNS = 2;

        /// The list's right end.
        public const float LIST_END = WardrobeRules.COL_LEFT + COLUMNS * 127f + WardrobeRules.GRID_GAP + WardrobeRules.LIST_BAR;

        /// The wheel's halves on a page wide enough for them: their radius, how far each is from him, how high their middle is.
        public const float WHEEL = 196f, APART = 313f, WHEEL_Y = 345f;
        /// The name's strip, at the left half's foot.
        public const float STRIP_TOP = 557f;
        const float TICK = 17f, TICK_H = 48f;
        const int TICK_FONT = 17;
        static readonly Vector2[] tick = new Vector2[3];

        readonly Lobby lobby;
        readonly Func<IWardrobeStage> stage;
        EmoteWheelView wheel;
        UiButton afterWin;

        public WardrobeEmotes(Lobby owner, Func<IWardrobeStage> on)
        {
            lobby = owner;
            stage = on;
        }

        /// The emote shown (the last one tapped).
        public int Shown { get; private set; } = Emotes.Wave;

        /// What the page has besides its list, while it is open (else null).
        public VisualElement Box { get; private set; }

        /// The wheel on it.
        public EmoteWheelView Wheel => wheel;

        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        public static string TileNode(int emote) => "Emote_" + Emotes.Id(emote);

        /// The halves' size on a page `width` units wide, a share of their own: smaller where they would lie on the list.
        public static float Share(float width) => Mathf.Clamp(((width - LIST_END) * 0.5f - 6f) / (APART + WHEEL), 0.5f, 1f);

        /// How far to his sides a finger turns him on a canvas of `vs` (units): up to the halves.
        public static float Beside(Vector2 vs) => APART * Share(WardrobeRules.PAGE_H * vs.x / vs.y) - 6f;

        public VisualElement Make()
        {
            var page = new VisualElement { name = "EmotePlaces", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(page);
            wheel = new EmoteWheelView(WHEEL, 0, APART) { Word = "VICTORY" };
            wheel.style.position = Position.Absolute;
            wheel.Picked += Lay;
            page.Add(wheel);
            Fit(WardrobeRules.PAGE_H * 20f / 9f);
            page.RegisterCallback<GeometryChangedEvent>(e => Fit(e.newRect.width));
            afterWin = lobby.DrawnButton("EmoteAfterWin", (ci, b) => DrawAfterWin(ci, Game?.EmoteAfterWin ?? true));
            afterWin.style.position = Position.Absolute;
            afterWin.style.right = 21f;
            afterWin.style.bottom = 720f - 686f - TICK_H * 0.5f;
            afterWin.style.width = TICK + 10f + UiKit.StringWidth("semi", AFTER_WIN, TICK_FONT);
            afterWin.style.height = TICK_H;
            afterWin.Pressed += TickAfterWin;
            page.Add(afterWin);
            Box = page;
            Follow();
            return page;
        }

        // the halves on both sides of him
        void Fit(float width)
        {
            if (wheel == null || !(width > 0f))
                return;
            float k = Share(width), him = (LIST_END + width) * 0.5f;
            wheel.Size(WHEEL * k, APART * k);
            wheel.style.left = him - (APART + WHEEL) * k;
            wheel.style.top = WHEEL_Y - WHEEL * k;
        }

        public void Forget()
        {
            Box = null;
            wheel = null;
            afterWin = null;
        }

        /// One emote's card: its picture alone.
        public UiButton Tile(int e, UiButtonGroup group, Action changed)
        {
            var t = lobby.DrawnButton(TileNode(e), (ci, b) => Wardrobe.DrawTile(ci, EmoteWheelDraw.Picture(e), WardrobeRules.EMOTE_RARITY, false, b.ButtonPressed));
            t.ToggleMode = true;
            t.ButtonGroup = group;
            t.ButtonPressed = e == Shown;
            t.CustomMinimumSize = WardrobeRules.CARD_SIZE;
            t.Toggled += _ => lobby.RedrawOf(t);
            t.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                Shown = e;
                changed();
                stage()?.PlayEmote(e);
            };
            return t;
        }

        // the tick's box, the words after it
        static void DrawAfterWin(ICanvas2D ci, bool on)
        {
            Vector2 s = ci.Size;
            var box = new Rect(0f, (s.y - TICK) * 0.5f, TICK, TICK);
            if (on)
            {
                ci.DrawRect(box, UiKit.ACCENT);
                tick[0] = box.position + new Vector2(3.5f, 8.5f);
                tick[1] = box.position + new Vector2(7f, 12.5f);
                tick[2] = box.position + new Vector2(13.5f, 4.5f);
                ci.DrawPolyline(tick, UiKit.INK, 2.5f, true);
            }
            else
            {
                ci.DrawRect(box, UiColor.WithAlpha(UiKit.TEXT, 0.6f), false, 2f);
            }
            HudDraw.Text(ci, AFTER_WIN, new Vector2(TICK + 8f, s.y * 0.5f), TICK_FONT, UiKit.TEXT, 0, 0, "semi");
        }

        // he makes the first place's emote by himself after a win, or cheers as ever
        void TickAfterWin()
        {
            var g = Game;
            if (g == null)
                return;
            UiKit.Play("ui_click", -4.0);
            g.SetEmoteAfterWin(!g.EmoteAfterWin);
            lobby.RedrawOf(afterWin);
        }

        /// The shown emote goes into place `field`.
        void Lay(int field)
        {
            var g = Game;
            if (g == null)
                return;
            UiKit.Play("ui_select", -6.0);
            g.LayEmote(field, Shown);
            Follow();
        }

        void Follow()
        {
            var g = Game;
            if (wheel != null && g != null)
                wheel.Wheel = g.EmoteWheelNow();
        }
    }
}
