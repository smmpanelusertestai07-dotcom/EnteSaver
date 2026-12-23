// The lan lane, STEP 3: Assets/WolfArena/Scripts/UI/Screens/Lan/LanPage.cs, the ONLINE window's page PLAY WITHOUT INTERNET
// as scripts/lobby_friends.gd (the social lane's file, on main) builds and runs it for kind "local": open("local") (the
// page with no side tabs, the section and its "?" with LobbyLan.GUIDE, the status line, the tab's head, the list in its
// scroll), _refresh_friends's local branch (the status line, the list built again when its signature changed), process's
// two local parts (HOST / JOIN stop once the page is gone; the page refreshed every 0.4 s), redraw_local and
// on_lobby_exit's lan.on_lobby_exit(). It opens in the lobby's popup stack (IPopupFrame: main's LobbyDialogs, through
// CoinsFrame.For). SocialEnv.OpenOther("local") opens it (LobbyHooks.OpenLocal: App's LanHooks.OpenPage).
// TODO(social): open()'s cloud.start_lobby() and start_directory("window") for this page are the social lane's link
// (StartOnline).
// [lan21, Unity only] HOST or JOIN runs the voice's mic check before any pairing (Net.Protocol's LanMicCheck), and the
// status line says its note.
// [Unity only: Tools/ported_from/gap_lan_page.txt, WHAT STANDS IN THE WAY] The head's warnings (NOT ON WI-FI, a VPN or
// mobile data in the way) follow the phone while the page is open (WARN_S).
using System;
using UnityEngine.UIElements;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    /// <summary>
    /// The page PLAY WITHOUT INTERNET (lobby_friends.gd's "local"): the tab (LobbyLan) under its section and status
    /// line, JOIN's list in a scroll (NetScroll, NetList). Process runs every frame while the lobby is up.
    /// </summary>
    public sealed class LanPage : ILanWindow
    {
        /// <summary>_net_refresh_t: the open page is refreshed this often (s).</summary>
        public const double REFRESH_S = 0.4;

        /// <summary>[Unity only] The head's warnings are looked at this often (s).</summary>
        public const double WARN_S = 1.0;

        readonly IPopupFrame frame;
        Label status;
        UiScroll scroll;
        UiBox list;
        string sig = "-";
        double refreshT, warnT;
        readonly LanMicCheck micCheck = new LanMicCheck();   // [lan21, Unity only] the mic check on HOST / JOIN

        /// <summary>open()'s cloud.start_lobby() and start_directory("window") (the social lane's: TODO(social)); null:
        /// none.</summary>
        public Action StartOnline;

        public LanPage(IPopupFrame frame, LanTab tab)
        {
            this.frame = frame ?? throw new ArgumentNullException(nameof(frame));
            Lan = new LobbyLan(tab);
            tab.Window = this;
        }

        /// <summary>lobby_friends.gd's `lan`: the tab.</summary>
        public LobbyLan Lan { get; }

        /// <summary>The frame the page opens in.</summary>
        public IPopupFrame Frame => frame;

        /// <summary>_net_status: the status line (null before the page opened).</summary>
        public Label Status => status;

        /// <summary>_net_list: JOIN's list (null before the page opened).</summary>
        public UiBox List => list;

        /// <summary>The page is open: its list is in the frame's open page (_net_list is_instance_valid).</summary>
        public bool Alive
        {
            get
            {
                VisualElement m = frame.Modal;
                return list != null && m != null && (m == list || m.Contains(list));
            }
        }

        /// <summary>open("local"): the page, built again from what the tab knows now.</summary>
        public void Open()
        {
            StartOnline?.Invoke();
            UiBox v = frame.OpenPage(LanTexts.TITLE, false);
            // the section title and its "?" (the guide behind it, no paragraph on the page)
            var head = UiKit.Section(LanTexts.TITLE, 21);
            head.AddChild(UiKit.HelpButton(LobbyLan.GUIDE));
            UiLayout.SetMouseFilter(head, UiLayout.MOUSE_FILTER_PASS);
            v.AddChild(head);
            status = UiKit.Label("", 20, UiKit.ACCENT, "bold");
            status.name = "NetStatus";
            status.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(status);
            Lan.Build(v);
            warnT = WARN_S;
            scroll = new UiScroll { name = "NetScroll" };
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(scroll);
            v.AddChild(scroll);
            list = new UiBox(true) { name = "NetList" };
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            list.Separation = 6;
            scroll.Add(list);
            sig = "-";
            Refresh();
        }

        /// <summary>_refresh_friends for "local": the status line, and the list built again when what it shows changed.</summary>
        public void Refresh()
        {
            if (!Alive)
                return;
            status.text = LanMicCheck.Status(Lan.StatusText(), NetVoice.Hub);   // [lan21] (+ the mic check's note)
            string s = Lan.Signature();
            if (s == sig)
                return;
            sig = s;
            list.Clear();
            Lan.Fill(list);
            UiKit.DragScroll(scroll, list);
        }

        /// <summary>
        /// process(delta)'s local parts, every frame: HOST / JOIN stop once this page is gone (another page, the window
        /// closed: on_tab_closed); the open page is refreshed every REFRESH_S.
        /// </summary>
        public void Process(double delta)
        {
            Lan lan = Lan.Tab.Game.Lan;
            bool alive = Alive;
            if (lan != null && (lan.Role != "" || lan.GettingReady()) && !alive)
                Lan.Tab.OnTabClosed();
            if (!alive)
                return;
            micCheck.Step(lan, NetVoice.Hub);     // [lan21] HOST or JOIN: the mic check, before any pairing
            refreshT -= delta;
            if (refreshT <= 0.0)
            {
                refreshT = REFRESH_S;
                Refresh();
            }
            FollowWarnings(delta);
        }

        /// <summary>[Unity only] The page built again once the head's warnings changed (Wi-Fi or hotspot on or off, a VPN or
        /// mobile data off): never while a code is typed (a new page would take the keyboard away).</summary>
        void FollowWarnings(double delta)
        {
            warnT -= delta;
            if (warnT > 0.0)
                return;
            warnT = WARN_S;
            if (Lan.Warnings() != Lan.Warned && !Lan.Tab.CodeFieldShown(Lan.Tab.Service()))
                RedrawLocal();
        }

        /// <summary>redraw_local(): the tab changed what it shows: built again while it is open.</summary>
        public void RedrawLocal()
        {
            if (Alive)
                Open();
        }

        /// <summary>on_lobby_exit's lan part: discovery stops, the Lan's signals are no longer heard.</summary>
        public void OnLobbyExit() => Lan.Tab.OnLobbyExit();
    }
}
