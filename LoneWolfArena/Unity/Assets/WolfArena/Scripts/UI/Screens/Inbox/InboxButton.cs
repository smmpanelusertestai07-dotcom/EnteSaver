// The INBOX's envelope in the lobby's top bar, left of FRIENDS, new in Unity (no Godot source: OWNER CHANGE 23 Dec): shown while
// the owner has the INBOX or SUPPORT switched on, with a red count of what the player has not read (his messages and the team's
// answers: the lobby's own poll brings both numbers, nothing more is asked for them). It looks at them FOLLOW_MS apart, not in
// every frame.
// Node names: InboxButton (InboxOpen: the tile; UnreadBadge: the count).
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    public sealed class InboxButton : VisualElement
    {
        public const int FOLLOW_MS = 250;
        /// <summary>Its left edge from the top bar's right end: beside FRIENDS, SETTINGS and the ping chip (Lobby.BuildTopBar's
        /// TopRight: 6 px from the edge, 8 px between them).</summary>
        public const float LEFT = -(6f + 68f + 3f * (8f + UiKit.TOUCH_MIN));

        readonly IInboxLink link;
        int inbox = -2, support = -2;       // what it shows (-2: not looked yet)

        public UiButton Tile { get; }

        /// <summary>One of its two parts is switched on.</summary>
        public bool Shown => inbox >= 0 || support >= 0;

        /// <summary>It has come or gone (the lobby's logo makes room for it).</summary>
        public event Action ShownChanged;

        public InboxButton(Action open, IInboxLink link = null)
        {
            this.link = link ?? InboxHooks.LinkNow();
            name = "InboxButton";
            pickingMode = PickingMode.Ignore;
            UiKit.Anchor(this, 1f, 0f, 1f, 0f, LEFT, 6f, LEFT + UiKit.TOUCH_MIN, 6f + UiKit.TOUCH_MIN);
            Tile = InboxDraw.EnvelopeButton(UiKit.TOUCH_MIN);
            Tile.name = "InboxOpen";
            Tile.Pressed += () => open?.Invoke();
            Add(Tile);
            Follow();
            schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        /// <summary>Where the lobby's logo stands (its left edge and its width) on a top bar `w` wide, `x` and `width` its own
        /// place there. A wide phone has room for both. On a 16:9 one the envelope stands where the logo ends: while it shows, the
        /// logo ends 8 px left of it, and is as much smaller as it must be to stay clear of the top tabs, which end TABS_END and
        /// SEARCH_END from the left there (the room's tab; the search's, which hides a logo it covers: Lobby.PlaceTopTabs).</summary>
        public static Vector2 LogoPlace(float w, float x, float width, bool shown)
        {
            float right = w + LEFT - 8f;
            if (!shown || x + width <= right)
                return new Vector2(x, width);
            float left = x >= SEARCH_END ? SEARCH_END + 8f : TABS_END + 8f;
            float fits = Mathf.Min(width, right - left);
            return new Vector2(right - fits, fits);
        }

        const float TABS_FROM = LobbyRules.BAR_X + LobbyRules.BAR_W + 8f;       // (LobbyRules.TabShift: where they begin on such a screen)
        const float TABS_END = TABS_FROM + RoomTab.TAB_W, SEARCH_END = TABS_FROM + SearchTab.TAB_W;

        /// <summary>Its count and whether it shows, as the last poll says. Allocates nothing while they stay as they are.</summary>
        public void Follow()
        {
            int a = link.InboxUnread, b = link.SupportUnread;
            if (a == inbox && b == support)
                return;
            bool was = Shown;
            inbox = a;
            support = b;
            UiLayout.SetVisible(this, Shown);
            InboxDraw.Count(this, Mathf.Max(a, 0) + Mathf.Max(b, 0), -6f, -4f);
            if (Shown != was)
                ShownChanged?.Invoke();
        }
    }
}
