// matchmake lane: Assets/WolfArena/Scripts/UI/Screens/Search/PaidInvitePopup.cs, assembly WolfArena.UI.
// lobby_coins.gd's paid invites, which the coins lane's CoinsPopups.BareLobby leaves out: process(lf)'s invite part (over
// a bare lobby, this phone free, one invite at a time from ServerApi.NextInvite: never before COINS RESTORED or the
// WELCOME BONUS, none while paid rooms are closed or the game needs an update) and show_invite: "A host's INVITE ALL
// ONLINE (PaidInvite): who invites, the room, its team size, ENTRY (coins) and the PRIZE POOL (diamonds); JOIN (the fee
// asked first: LobbyFriends.join_invite), LATER (also X and back: it is not shown again) or MUTE (PAID CHALLENGE INVITES
// off: none shows any more; Settings > ONLINE turns them on again)." LobbyOnline.Process calls Process every frame for
// the lobby it serves.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// lobby_coins.gd show_invite and process(lf)'s invites.
    public static class PaidInvitePopup
    {
        public const string TITLE = "PAID CHALLENGE INVITE";
        public const float WIDTH = 700f;
        public const string HOST_FMT = "%s invites every player online to a paid custom room";
        public const string ANY_HOST = "A PLAYER";
        public const string ANY_ROOM = "CUSTOM ROOM";
        public const string SIZE_FMT = "%s (%d VS %d)";
        public const string ENTRY_FMT = "%d COINS";
        public const string POOL_FMT = "UP TO %d DIAMONDS";
        /// MUTE's toast.
        public const string MUTED = "PAID CHALLENGE INVITES OFF";
        public const string MUTED_CAPTION = "SETTINGS, ONLINE TURNS THEM ON";
        /// Game.vibrate(120, "lobby").
        public const int BUZZ_MS = 120;

        /// process(lf)'s invites: over a bare lobby (`lobby`: its popups, lobby_bare) the next invite that may show
        /// (`busy`: busy_for_invites), unless COINS RESTORED or the WELCOME BONUS comes first (CoinsPopups.BareLobby says
        /// them) or paid rooms are closed or the game needs an update. Whether an invite was shown. Allocates nothing
        /// while there is nothing to show.
        public static bool Process(ISearchLobby lobby, ServerApi api, bool busy)
        {
            if (lobby == null || api == null || api.Invites.Count == 0)
                return false;
            IPopupFrame frame = lobby.Dialogs;
            if (frame == null || frame.Modal != null || !lobby.Bare)
                return false;
            if (!api.Restored.IsEmpty())
                return false;
            if (!api.BonusDue.IsEmpty() && !api.RestorePending())
                return false;
            if (api.UpdateNeeded() || api.ClosedWhy("paid").Length != 0)
                return false;
            GDict card = api.NextInvite(busy);
            if (card.IsEmpty())
                return false;
            Show(frame, card, lobby.JoinInvite, lobby.Toast);
            return true;
        }

        /// show_invite: the popup (node "PaidInvite") in `frame`; JOIN calls `join` with the card after closing, MUTE
        /// turns PAID CHALLENGE INVITES off and says so with `toast` (text, caption). Returns the popup's column.
        public static UiBox Show(IPopupFrame frame, GDict card, Action<GDict> join, Action<string, string> toast)
        {
            UiKit.Play("ui_select", 0.0);
            Buzz();
            UiBox v = frame.OpenModal(TITLE, WIDTH);
            v.name = "PaidInvite";
            string hostName = card.Get("host_name") as string ?? "";
            Label who = UiKit.Label(GStr.Format(HOST_FMT, GStr.ToUpper(hostName.Length != 0 ? hostName : ANY_HOST)), 21, UiKit.TEXT, "bold");
            who.name = "InviteHost";
            who.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(who, new Vector2(620f, 0f));
            v.AddChild(who);
            var grid = new UiGrid { Columns = 2, HSeparation = 24, VSeparation = 6 };
            v.AddChild(grid);
            long size = Whole(card.Get("size"), 1);
            long fee = Whole(card.Get("fee"), 0);
            string roomName = card.Get("name") as string ?? "";
            Row(grid, "ROOM", GStr.ToUpper(roomName.Length != 0 ? roomName : ANY_ROOM), "InviteRoom");
            string word = RoomTexts.SizeWord(size);
            Row(grid, "TEAM SIZE", GStr.Format(SIZE_FMT, word.Length != 0 ? word : "SOLO", size, size), "InviteSize");
            grid.AddChild(UiKit.Label("ENTRY", 17, UiKit.TEXT_DIM, "bold"));
            grid.AddChild(CoinsDraw.CoinLine(GStr.Format(ENTRY_FMT, fee), 19, UiKit.ACCENT, "InviteEntry"));
            grid.AddChild(UiKit.Label("PRIZE POOL", 17, UiKit.TEXT_DIM, "bold"));
            grid.AddChild(CoinsDraw.GemLine(GStr.Format(POOL_FMT, ServerApi.Pool(fee, size)), 19, CoinsDraw.GEM_BLUE, "InvitePool"));   // (an open room: every place's fee at most)
            v.AddChild(UiKit.Spacer(2f));
            var row = new UiBox(false) { Separation = 12 };
            v.AddChild(row);
            UiButton mute = UiKit.Button("MUTE", 19, "dark", new Vector2(150f, UiKit.TOUCH_MIN));
            mute.name = "InviteMute";
            mute.Pressed += () =>
            {
                if (Services.TryGet(out GameState game))
                {
                    game.Settings["paid_invites"] = false;
                    game.SaveSettings();
                }
                frame.CloseModal();
                toast?.Invoke(MUTED, MUTED_CAPTION);
            };
            row.AddChild(mute);
            var gap = new VisualElement { name = "InviteGap" };
            UiLayout.SetSizeFlagsHorizontal(gap, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetMouseFilter(gap, UiLayout.MOUSE_FILTER_IGNORE);
            row.AddChild(gap);
            UiButton later = UiKit.Button("LATER", 20, "light", new Vector2(170f, UiKit.TOUCH_MIN));
            later.name = "InviteLater";
            later.Pressed += frame.CloseModal;
            row.AddChild(later);
            UiButton joinBtn = UiKit.Button("JOIN", 22, "primary", new Vector2(200f, UiKit.TOUCH_MIN));
            joinBtn.name = "InviteJoin";
            joinBtn.Pressed += () =>
            {
                frame.CloseModal();
                join?.Invoke(card);
            };
            row.AddChild(joinBtn);
            return v;
        }

        // a ROOM / TEAM SIZE row: its name, then the value (heavy, cut with an ellipsis at 420 px)
        static void Row(UiGrid grid, string key, string value, string nodeName)
        {
            grid.AddChild(UiKit.Label(key, 17, UiKit.TEXT_DIM, "bold"));
            Label val = UiKit.Ellipsis(UiKit.Label(value, 19, UiKit.TEXT, "heavy"));
            val.name = nodeName;
            UiLayout.SetCustomMinimumSize(val, new Vector2(420f, 0f));
            grid.AddChild(val);
        }

        // int(card.get(key, def)) for a card's number (CleanCard keeps numbers only)
        static long Whole(object v, long def) => v is long n ? n : v is double d && !double.IsNaN(d) ? (long)d : def;

        /// game.gd vibrate(BUZZ_MS, "lobby"): on a phone, its lobby switch on. (The search tab's too, when somebody is found.)
        internal static void Buzz()
        {
            if (!Services.TryGet(out GameState game) || !game.VibrationOn("lobby"))
                return;
            if (Services.TryGet(out IPlatform platform) && platform.HasFeature("mobile"))
                platform.Vibrate(BUZZ_MS);
        }
    }
}
