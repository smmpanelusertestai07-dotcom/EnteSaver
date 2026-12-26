// search lane (24 Dec): Assets/WolfArena/Scripts/UI/Screens/Search/WarmUpOffer.cs, assembly WolfArena.UI.
// WARM UP WITH A BOT on the search plate (new in Unity: Tools/ported_from/unity_only.txt): a second, dark plate that hangs
// from the lobby's SearchTab while LobbyOnline offers the warm-up (OffersWarmUp): one big button (cream: the search's plate is the
// one bright teal one on the screen) and under it, small, what goes on meanwhile. It is the tab's child, under its foot: so it drops
// and goes with it; but beside the wolf on his podium, whose face stays in sight. Nothing starts by itself. MONSOON BAY's search
// offers its match against bots on the same plate (Say).
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    public sealed class WarmUpOffer : UiPanel
    {
        public const string BUTTON_TEXT = "WARM UP WITH A BOT";
        public const string GOES_ON_TEXT = "THE SEARCH GOES ON";
        /// The plate comes in over this long (the lobby is looked at when it does: no jump).
        public const double FADE_S = 0.18;
        /// Between the tab's foot and this plate.
        public const float GAP = 4f;
        /// The plate begins this far right of the wolf (Lobby.HERO_X), of the lobby's height: past his shoulder.
        public const float BESIDE = 0.15f;

        public UiButton Button { get; }
        public Label GoesOn { get; }

        readonly VisualElement lobby;
        string said = BUTTON_TEXT;
        double fadeT;
        float left;

        WarmUpOffer(VisualElement lobby, Action tap)
        {
            this.lobby = lobby;
            name = "WarmUpOffer";
            UiLayout.SetVisible(this, false);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);      // (a finger beside the button turns no wolf)
            style.position = Position.Absolute;
            style.left = 0f;
            style.width = SearchTab.TAB_W;
            style.top = Length.Percent(100f);
            style.marginTop = GAP;
            AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.PANEL, 14, 2, UiColor.WithAlpha(UiKit.ACCENT, 0.7f), 10f, new[] { "bl", "br" }));
            var col = new UiBox(true) { name = "WarmUpColumn", pickingMode = PickingMode.Ignore };
            col.Separation = 4;
            AddChild(col);
            Button = UiKit.HeroButton(BUTTON_TEXT, 26, new Vector2(SearchTab.TAB_W - 20f, 64f), "light");
            Button.name = "WarmUpWithABot";
            Button.Pressed += () => tap?.Invoke();
            col.AddChild(Button);
            GoesOn = UiKit.Label(GOES_ON_TEXT, 15, UiKit.ACCENT_LINE, "heavy");
            GoesOn.name = "TheSearchGoesOn";
            GoesOn.style.unityTextAlign = TextAnchor.MiddleCenter;
            col.AddChild(GoesOn);
        }

        /// The plate under the search tab of the lobby `root` (null: a lobby without one), hidden. `tap`: the button's action.
        public static WarmUpOffer Under(VisualElement root, Action tap)
        {
            var tab = root?.Q<SearchTab>();
            if (tab == null)
                return null;
            tab.Q<WarmUpOffer>()?.RemoveFromHierarchy();
            var offer = new WarmUpOffer(root, tap);
            tab.Add(offer);
            return offer;
        }

        // its place on the tab, which itself stands further right on a narrow screen (Lobby.PlaceTopTabs). False while the tab has
        // no place of its own yet: it shows since this very frame (a new player's search offers the warm-up at once)
        bool Hang()
        {
            Rect on = lobby.worldBound, tab = parent.worldBound;
            float x = on.x + on.width * Lobby.HERO_X + on.height * BESIDE - tab.x;
            if (float.IsNaN(x) || !(on.width > 0f) || !(tab.width > 0f))
                return false;
            if (Mathf.Abs(x - left) >= 0.5f)
            {
                left = x;
                style.left = x;
            }
            return true;
        }

        /// What it offers: the button's words and the small ones under it, before it shows.
        public void Say(string button, string under)
        {
            if (string.Equals(said, button, StringComparison.Ordinal))
                return;
            said = button;
            UiKit.SetCaption(Button, button);
            GoesOn.text = under;
        }

        /// Shown or not, every frame; the button's water moves while it is shown. Allocates nothing.
        public void Follow(bool shown, double delta)
        {
            if (shown != UiLayout.IsVisible(this))
            {
                UiLayout.SetVisible(this, shown);
                fadeT = 0.0;
                style.opacity = shown ? 0f : 1f;
            }
            if (!shown || !Hang())
                return;
            if (fadeT < FADE_S)
            {
                fadeT += delta;
                style.opacity = (float)Math.Min(fadeT / FADE_S, 1.0);
            }
            Button.MarkDirtyRepaint();
        }
    }
}
