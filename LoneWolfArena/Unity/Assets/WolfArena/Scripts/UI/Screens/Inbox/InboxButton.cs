// The INBOX's envelope in the lobby's top bar, between FRIENDS and the gear, new in Unity (no Godot source: OWNER CHANGE 23 Dec): shown while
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
        readonly IInboxLink link;
        int inbox = -2, support = -2;       // what it shows (-2: not looked yet)

        public UiButton Tile { get; }

        /// <summary>One of its two parts is switched on.</summary>
        public bool Shown => inbox >= 0 || support >= 0;

        public InboxButton(Action open, IInboxLink link = null)
        {
            this.link = link ?? InboxHooks.LinkNow();
            name = "InboxButton";
            pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(this, new Vector2(LobbyPlaces.SIGN_STEP, UiKit.TOUCH_MIN));
            Tile = InboxDraw.EnvelopeButton(new Vector2(LobbyPlaces.SIGN_STEP, UiKit.TOUCH_MIN), new Vector2(LobbyPlaces.SIGN_STEP * 0.5f, LobbyPlaces.SIGN_Y),
                LobbyPlaces.SIGN + 5f);
            Tile.name = "InboxOpen";
            Tile.Pressed += () => open?.Invoke();
            Add(Tile);
            Follow();
            schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        /// <summary>Its count and whether it shows, as the last poll says. Allocates nothing while they stay as they are.</summary>
        public void Follow()
        {
            int a = link.InboxUnread, b = link.SupportUnread;
            if (a == inbox && b == support)
                return;
            inbox = a;
            support = b;
            UiLayout.SetVisible(this, Shown);
            InboxDraw.Count(this, Mathf.Max(a, 0) + Mathf.Max(b, 0), -2f, -4f);
        }
    }
}
