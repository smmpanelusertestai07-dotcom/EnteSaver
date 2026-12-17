// The CUSTOM ROOM screens (the lobby's "rooms" and "room" pages), ported from scripts/lobby_friends.gd's room pages, room_list.gd,
// room_create.gd, room_details.gd and room_page.gd: this file is the shell (the page open, the status line, the popups: ROOM
// PASSWORD, the ENTRY FEE question, NOT ENOUGH COINS, LEAVE YOUR GROUP?, notices), RoomsScreen.List.cs the free and PAID lists,
// RoomsScreen.Create.cs the create form, RoomsScreen.Details.cs VIEW DETAILS and RoomsScreen.Room.cs the room's page. Every
// decision and every money text is RoomsFlow's / Server/RoomTexts.cs's; this builds the elements. The lobby hosts it (RoomsEnv:
// Close is its X, OpenCoins its ADD COINS) and builds the real IRoomsLink / IRoomsServer (RoomsAdapters.cs).
// Node names: RoomsScreen, RoomsHead, RoomsTitle, RoomsClose, RoomsNote, RoomsBody, and the pages' own (see each file).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen : VisualElement, IRoomsView
    {
        public readonly RoomsFlow Flow;
        readonly IRoomsLink link;
        readonly IRoomsServer server;
        readonly RoomsEnv env;

        Label title;
        Label noteLabel;
        VisualElement body;
        VisualElement popup;
        Action popupBack;
        string page = "";
        string signature = "";

        /// <summary>The page open: "rooms" (the list), "room" (the create form, or the room this phone is in).</summary>
        public string Page => page;
        public string NoteText => noteLabel != null ? noteLabel.text : "";
        public bool PopupOpen => popup != null;

        public RoomsScreen(IRoomsLink link, IRoomsServer server, RoomsEnv env)
        {
            this.link = link;
            this.server = server;
            this.env = env ?? new RoomsEnv();
            Flow = new RoomsFlow(link, server, this.env, this);
            name = "RoomsScreen";
            UiKit.FullRect(this);
            style.backgroundColor = new Color(0.05f, 0.04f, 0.06f, 1f);
            var head = new UiBox(false) { name = "RoomsHead" };
            head.Separation = 12;
            UiKit.Anchor(head, 0f, 0f, 1f, 0f, 18f, 8f, -18f, 66f);
            title = UiKit.Label("CUSTOM ROOM", 30, UiKit.TEXT, "heavy");
            title.name = "RoomsTitle";
            UiLayout.SetSizeFlagsHorizontal(title, UiLayout.SIZE_EXPAND_FILL);
            head.AddChild(title);
            var close = UiKit.CloseButton(52f);
            close.name = "RoomsClose";
            close.Pressed += OnClose;
            head.AddChild(close);
            Add(head);
            body = new VisualElement { name = "RoomsBody" };
            UiKit.Anchor(body, 0f, 0f, 1f, 1f, 18f, 72f, -18f, -40f);
            Add(body);
            noteLabel = UiKit.Label("", 16, UiKit.ACCENT, "bold");
            noteLabel.name = "RoomsNote";
            UiKit.Anchor(noteLabel, 0f, 1f, 1f, 1f, 18f, -36f, -18f, -6f);
            noteLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            Add(noteLabel);
            Hear();
            RegisterCallback<AttachToPanelEvent>(_ => Hear());       // (the lobby hosts the same screen again: RoomsHost)
            RegisterCallback<DetachFromPanelEvent>(_ => Detach());
        }

        bool hearing;           // the page listens to the room, the list, the open list, the fees and the wallets

        void Hear()
        {
            if (hearing)
                return;
            hearing = true;
            link.RoomsChanged += OnRoomsChanged;
            link.RoomChanged += OnRoomChanged;
            server.OpenChanged += OnRoomsChanged;
            server.ConfigChanged += OnRoomsChanged;
            server.CoinsChanged += OnRoomsChanged;
        }

        void Detach()
        {
            if (!hearing)
                return;
            hearing = false;
            link.RoomsChanged -= OnRoomsChanged;
            link.RoomChanged -= OnRoomChanged;
            server.OpenChanged -= OnRoomsChanged;
            server.ConfigChanged -= OnRoomsChanged;
            server.CoinsChanged -= OnRoomsChanged;
        }

        /// <summary>The screen is let go (its lobby left, or another link or server came): it stops listening.</summary>
        public void Drop() => Detach();

        /// <summary>Whether the page listens to the room and the list now (tests).</summary>
        public bool Hearing => hearing;

        /// <summary>The page's X: a room page asks first (CLOSE THIS ROOM? / LEAVE THIS ROOM?); a popup closes first; else the lobby.</summary>
        void OnClose()
        {
            if (popup != null)
            {
                Back();
                return;
            }
            if (page == "room" && (link.RoomCode != "" || link.InRoom() || link.JoinState == "asking" || link.JoinState == "in"))
            {
                AskLeave();
                return;
            }
            if (page == "room")
            {
                Flow.Page = "rooms";
                Show("rooms");
                return;
            }
            env.Close();
        }

        /// <summary>Android back and X: an open REPORT sheet closes; the open popup's own back, else the page's X.</summary>
        public void Back()
        {
            if (ReportHooks.Back())
                return;
            if (popup == null)
            {
                OnClose();
                return;
            }
            Action back = popupBack;
            ClosePopup();
            back?.Invoke();
        }

        // ---------------------------------------------------------------- pages

        /// <summary>LobbyFriends.open: the page, built again (the draft and the filters kept; the parts of a room page built
        /// before are let go: ForgetRoomPage).</summary>
        public void Show(string which)
        {
            ClosePopup();
            page = which;
            signature = "";
            body.Clear();
            ForgetRoomPage();
            if (which == "room")
            {
                bool inRoom = link.RoomCode != "" || link.JoinState == "asking" || link.JoinState == "in" || link.InRoom();
                title.text = inRoom ? GStr.ToUpper(RoomTexts.PageTitle(link.RoomCode != "" ? link.RoomRules : link.JoinedRules)) : RoomTexts.CreateTitle(Flow.Draft.Paid);
                if (inRoom)
                    BuildRoomPage();
                else
                    BuildCreate();
            }
            else
            {
                title.text = "CUSTOM ROOM";
                BuildList();
            }
        }

        public void OpenPage(string which) => Show(which);

        /// <summary>lobby_friends.gd open(kind), its page, for the lobby (RoomsHost.Open): the flow is on that page now (a join's
        /// answer for the page left is dropped: _look_holds), then the page is built.</summary>
        public void Open(string which)
        {
            Flow.Page = which;
            Flow.PageId++;
            Show(which);
        }

        /// <summary>lobby_friends.gd process's refresh of the open page (every RoomsHost.REFRESH_S): the list follows the live
        /// rooms (_refresh_friends: RoomList.fill, its LOOKING FOR ROOMS ends on its own) and the room's page what changes with no
        /// signal (room_page.gd follow_status, its RoomLive timer: the relay lost or back, a match starting or not).</summary>
        public void Tick() => OnRoomsChanged();

        void OnRoomsChanged()
        {
            if (page == "rooms")
                FillList();
            else if (page == "room")
                RefreshRoomPage();
        }

        /// <summary>lobby_friends.gd _on_room_changed, the page's part (the notice of a room gone is the lobby's: RoomsHost): the
        /// room's page follows this phone's room or join (built again when what it is changed: RefreshRoomPage), the list
        /// follows too (_refresh_friends).</summary>
        void OnRoomChanged() => OnRoomsChanged();

        /// <summary>LobbyFriends.note: a line on the status line (kept until the next one or the page changes).</summary>
        public void Note(string text) => noteLabel.text = text ?? "";

        // ---------------------------------------------------------------- popups

        /// <summary>A popup in the normal frame, `w` wide, over the page, the page dimmed behind it; `back` runs when it is closed with X or back.</summary>
        UiBox OpenPopup(string head, float w, Action back)
        {
            ClosePopup();
            popupBack = back;
            Flow.PageId++;
            popup = new VisualElement { name = "Modal" };
            UiKit.FullRect(popup);
            UiLayout.SetMouseFilter(popup, UiLayout.MOUSE_FILTER_STOP);
            Add(popup);
            popup.Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            UiKit.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f, -w * 0.5f, 0f, w * 0.5f, 0f);
            frame.style.bottom = StyleKeyword.Auto;
            frame.style.marginBottom = StyleKeyword.Null;
            frame.style.translate = new Translate(0f, Length.Percent(-50f));
            popup.Add(frame);
            var header = UiKit.PopupHeader(head, 26, 56f);
            ((UiButton)UiKit.Child(header, "Close")).Pressed += Back;
            frame.AddChild(header);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true);
            v.Separation = 12;
            panel.AddChild(v);
            return v;
        }

        void ClosePopup()
        {
            if (popup == null)
                return;
            popup.RemoveFromHierarchy();
            popup = null;
            popupBack = null;
            Flow.PageId++;
        }

        static Label Wrapped(string text, int size, Color color, string kind, float w, string nodeName)
        {
            Label t = UiKit.Label(text, size, color, kind);
            t.name = nodeName;
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(w, 0f));
            return t;
        }

        /// <summary>A CANCEL / OK row (CANCEL light, OK primary).</summary>
        UiBox ButtonRow(string cancelText, Action cancel, string okText, string okName, Action ok, float okW = 230f)
        {
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            var c = UiKit.Button(cancelText, 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            c.name = "ConfirmCancel";
            c.Pressed += () => cancel?.Invoke();
            row.AddChild(c);
            if (okText != null)
            {
                var b = UiKit.Button(okText, 22, "primary", new Vector2(okW, UiKit.TOUCH_MIN));
                b.name = okName;
                b.Pressed += () =>
                {
                    ClosePopup();
                    ok?.Invoke();
                };
                row.AddChild(b);
            }
            return row;
        }

        /// <summary>A notice with one OK (RoomPage.tell / lobby.dialogs.notice).</summary>
        public void Notice(string head, string text)
        {
            UiBox v = OpenPopup(head, 680f, null);
            popup.name = "Notice";
            v.AddChild(Wrapped(text, 20, UiKit.TEXT, "semi", 620f, "NoticeText"));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            ok.name = "NoticeOk";
            ok.Pressed += ClosePopup;
            row.AddChild(ok);
            v.AddChild(row);
        }

        /// <summary>ROOM PASSWORD: JOIN goes with 4 or more digits (an empty one when the room is not listed).</summary>
        public void AskPin(string code, string roomName, bool maybe, GDict card, GDict pc)
        {
            UiBox v = OpenPopup("ROOM PASSWORD", 620f, () => Show("rooms"));
            v.AddChild(UiKit.Label(RoomTexts.PinHead(roomName, code), 20, UiKit.TEXT, "heavy"));
            if (maybe)
                v.AddChild(Wrapped(RoomTexts.PIN_MAYBE, 16, UiKit.TEXT_DIM, "semi", 560f, "PinMaybe"));
            var pin = new UiLineEdit { name = "RoomPinAsk" };
            pin.PlaceholderText = "PASSWORD";
            pin.MaxLength = 6;
            UiLayout.SetCustomMinimumSize(pin, new Vector2(0f, UiKit.TOUCH_MIN));
            StyleField(pin, 22);
            pin.TextChanged += s =>
            {
                string d = RoomTexts.Digits(s);
                if (d != s)
                    pin.Text = d;
            };
            v.AddChild(pin);
            var go = UiKit.Button("JOIN", 22, "primary", new Vector2(200f, 56f));
            go.name = "RoomPinJoin";
            go.Pressed += () =>
            {
                if (!RoomTexts.PinOk(pin.Text, maybe))
                    return;
                string typed = pin.Text;
                ClosePopup();
                Flow.JoinPublic(code, typed, card, pc);
            };
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.AddChild(go);
            v.AddChild(row);
        }

        /// <summary>LobbyCoins.confirm_fee: ENTRY FEE n COINS, the prize pool, what happens to the fee and the wallets; JOIN FOR n pays.</summary>
        public void ConfirmFee(GDict pc, Action ok, Action cancel)
        {
            long fee = GV.Int(pc.Get("fee", 0L));
            if (Flow.Short(fee))
            {
                NotEnough(fee, cancel);
                return;
            }
            UiBox v = OpenPopup("PAID CHALLENGE", 720f, cancel);
            popup.name = "Modal";
            var top = new UiBox(false);
            top.Separation = 30;
            top.AddChild(UiKit.Label(GStr.Format("ENTRY FEE %d COINS", fee), 26, UiKit.ACCENT, "heavy"));
            Label pool = UiKit.Label(GStr.Format("PRIZE POOL UP TO %d DIAMONDS", ServerApi.Pool(fee, GV.Int(pc.Get("size", 1L)))), 22, PaidArt.GEM_BLUE, "heavy");
            pool.name = "FeePool";
            top.AddChild(pool);
            v.AddChild(top);
            string split = RoomTexts.FeeSplitText(fee, server.Coins, server.DepositCoins);
            v.AddChild(Wrapped(RoomTexts.FeeQuestionText(split), 19, UiKit.TEXT, "semi", 640f, "FeeText"));
            v.AddChild(Wrapped(RoomTexts.FeeLine2(pc, server.DepositText(), server.WinText()), 16, UiKit.TEXT_DIM, "bold", 640f, "FeeLine"));
            v.AddChild(UiKit.Spacer(2f));
            v.AddChild(ButtonRow("CANCEL", Back, GStr.Format("JOIN FOR %d", fee), "ConfirmOk", ok));
        }

        /// <summary>LobbyCoins.not_enough: NOT ENOUGH COINS, what the player has, ADD COINS.</summary>
        public void NotEnough(long need, Action back)
        {
            UiBox v = OpenPopup("NOT ENOUGH COINS", 660f, back);
            popup.name = "NoCoins";
            var have = new UiBox(false) { name = "NoCoinsHave" };
            have.Separation = 26;
            have.AddChild(UiKit.Label("YOU HAVE", 20, UiKit.TEXT_DIM, "heavy"));
            have.AddChild(UiKit.Label(server.DepositText() + " COINS", 24, UiKit.TEXT, "heavy"));
            have.AddChild(UiKit.Label(server.WinText() + " DIAMONDS", 24, PaidArt.GEM_BLUE, "heavy"));
            v.AddChild(have);
            v.AddChild(Wrapped(RoomTexts.NotEnoughText(need), 19, UiKit.TEXT, "semi", 580f, "NoCoinsText"));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            var cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            cancel.name = "ConfirmCancel";
            cancel.Pressed += Back;
            row.AddChild(cancel);
            var add = UiKit.Button("ADD COINS", 22, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
            add.name = "NoCoinsAdd";
            add.Pressed += () =>
            {
                ClosePopup();
                env.OpenCoins();
            };
            row.AddChild(add);
            v.AddChild(row);
        }

        /// <summary>LobbyCoins.closed_notice: NOT AVAILABLE RIGHT NOW and why (the server's own words).</summary>
        public void ClosedNotice(Action back)
        {
            string why = server.ClosedWhy("paid");
            UiBox v = OpenPopup(ServerApi.CLOSED_TEXT, 680f, back);
            popup.name = "Notice";
            v.AddChild(Wrapped(why != "" ? why : ServerApi.CLOSED_TEXT, 20, UiKit.TEXT, "semi", 620f, "NoticeText"));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            ok.name = "NoticeOk";
            ok.Pressed += Back;
            row.AddChild(ok);
            v.AddChild(row);
        }

        /// <summary>_ask_leave_group: LEAVE YOUR GROUP? before a room is joined or created from a group.</summary>
        public void AskLeaveGroup(bool leads, Action then, Action back)
        {
            UiBox v = OpenPopup(RoomTexts.LEAVE_GROUP_TITLE, 680f, back);
            v.AddChild(Wrapped(RoomTexts.LeaveGroupText(leads), 20, UiKit.TEXT, "semi", 620f, "ConfirmText"));
            v.AddChild(ButtonRow("CANCEL", Back, "LEAVE GROUP", "ConfirmOk", then));
        }

        /// <summary>RoomPage.ask_leave: the host CLOSE THIS ROOM?, a player LEAVE THIS ROOM?; leaving closes or leaves the room and goes back to the list.</summary>
        void AskLeave()
        {
            bool host = link.RoomCode != "";
            UiBox v = OpenPopup(host ? RoomTexts.LEAVE_HOST_TITLE : RoomTexts.LEAVE_PLAYER_TITLE, 680f, null);
            v.AddChild(Wrapped(host ? RoomTexts.LEAVE_HOST_TEXT : RoomTexts.LEAVE_PLAYER_TEXT, 20, UiKit.TEXT, "semi", 620f, "ConfirmText"));
            v.AddChild(ButtonRow("STAY", Back, host ? "CLOSE ROOM" : "LEAVE", "ConfirmOk", () =>
            {
                if (host)
                    link.CloseRoom();
                else
                    link.LeaveJoin();
                Flow.Page = "rooms";
                Show("rooms");
            }));
        }

        // ---------------------------------------------------------------- small builders

        static void StyleField(UiLineEdit le, int size)
        {
            var br = new[] { "br" };
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(size);
            le.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.5f), 8, 1, new Color(1f, 1f, 1f, 0.25f), 14f, br));
            le.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.5f), 8, 2, UiKit.ACCENT, 14f, br));
            le.AddThemeColorOverride("font_color", UiKit.TEXT);
            le.AddThemeColorOverride("font_placeholder_color", new Color(1f, 1f, 1f, 0.35f));
            le.AddThemeColorOverride("caret_color", UiKit.ACCENT);
        }

        static Label Dim(string text, int size = 15) => UiKit.Label(text, size, UiKit.TEXT_DIM, "semi");

        static UiBox HBox(int sep = 10)
        {
            var b = new UiBox(false);
            b.Separation = sep;
            return b;
        }

        static UiBox VBox(int sep = 8)
        {
            var b = new UiBox(true);
            b.Separation = sep;
            return b;
        }

        static VisualElement Gap()
        {
            var g = new VisualElement { pickingMode = PickingMode.Ignore };
            UiLayout.SetSizeFlagsHorizontal(g, UiLayout.SIZE_EXPAND_FILL);
            return g;
        }
    }
}
