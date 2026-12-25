// The CUSTOM ROOM screens (the lobby's "rooms" and "room" pages), ported from scripts/lobby_friends.gd's room pages, room_list.gd,
// room_create.gd, room_details.gd and room_page.gd: this file is the shell (the page open, the status line, the popups: ROOM
// PASSWORD, LEAVE YOUR GROUP?, notices), RoomsScreen.List.cs the free and PAID lists, RoomsScreen.Create.cs the create form,
// RoomsScreen.Details.cs VIEW DETAILS, RoomsScreen.Room.cs the room's page, RoomsScreen.Chat.cs its chat box, RoomsScreen.Voice.cs its
// voice and RoomsScreen.Invite.cs its INVITE. The page stands as lobby_dialogs.gd open_page makes one: the dark ramp over the whole
// screen, the rest clear of the camera's cutout, the X box and the title at the top right, the side tabs' column and the page's own.
// Every decision and every money text is RoomsFlow's / Server/RoomTexts.cs's; this builds the elements. The lobby hosts it (RoomsEnv:
// Close is its X; the ENTRY FEE question, NOT ENOUGH COINS and NOT AVAILABLE RIGHT NOW are the coins lane's, in the lobby's frame) and
// builds the real IRoomsLink / IRoomsServer (RoomsAdapters.cs).
// Node names: RoomsScreen, PageBg, PageInner, RoomsBody, RoomsTitle, RoomsClose, RoomsNote, PageHead (PageMe), PageTabs, PageBody, and
// the pages' own (see each file).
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
        VisualElement body;         // what the page open shows
        VisualElement popup;
        Action popupBack;
        bool popupOfPage;           // VIEW DETAILS: a sheet of the page itself (room_details.gd), not a popup in its place
        string page = "";
        string pageNote = "";       // lobby_friends.gd _net_note
        bool noteOffline;           // (the page's note is what this phone waits for: only as long as it is offline)
        static readonly PolyCanvas pageCanvas = new PolyCanvas();   // the scratch of what the pages draw themselves (their ramp, an option's mark)
        string signature = "";

        /// <summary>The page open: "rooms" (the list), "room" (the create form, or the room this phone is in).</summary>
        public string Page => page;
        public string NoteText => noteLabel != null ? noteLabel.text : "";
        public bool PopupOpen => popup != null;
        public bool Asking => popup != null && !popupOfPage;

        public RoomsScreen(IRoomsLink link, IRoomsServer server, RoomsEnv env)
        {
            this.link = link;
            this.server = server;
            this.env = env ?? new RoomsEnv();
            Flow = new RoomsFlow(link, server, this.env, this);
            name = "RoomsScreen";
            UiKit.FullRect(this);
            var bg = new VisualElement { name = "PageBg", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(bg);
            bg.generateVisualContent += mgc =>
            {
                pageCanvas.Clear();
                UiKit.DrawPageBg(pageCanvas, bg.layout.size);
                pageCanvas.Paint(mgc);
            };
            Add(bg);
            var inner = new VisualElement { name = "PageInner", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(inner);
            Add(inner);
            UiKit.KeepClearOfCutout(inner);
            body = new VisualElement { name = "RoomsBody", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(body);
            inner.Add(body);
            UiButton close;
            (close, title) = SocialDialogs.PageCorner(inner, "CUSTOM ROOM", OnClose);     // (over the body: the X is hit first)
            close.name = "RoomsClose";
            title.name = "RoomsTitle";
            UiKit.Ellipsis(title);
            noteLabel = UiKit.Label("", 20, UiKit.ACCENT, "bold");
            noteLabel.name = "RoomsNote";
            noteLabel.style.whiteSpace = WhiteSpace.Normal;         // (a room option's help is a sentence)
            Hear();
            RegisterCallback<AttachToPanelEvent>(_ => Hear());       // (the lobby hosts the same screen again: RoomsHost)
            RegisterCallback<DetachFromPanelEvent>(_ => Detach());
        }

        bool hearing;           // the page listens to the room, the list, the open list, the fees and the wallets
        bool asked;             // the relay's lobby was asked for since the page came up (Open)

        void Hear()
        {
            if (hearing)
                return;
            hearing = true;
            link.RoomsChanged += OnRoomsChanged;
            link.RoomChanged += OnRoomChanged;
            server.OpenChanged += OnRoomsChanged;
            server.ConfigChanged += OnConfigChanged;
            server.CoinsChanged += OnRoomsChanged;
        }

        void Detach()
        {
            asked = false;
            if (!hearing)
                return;
            hearing = false;
            link.RoomsChanged -= OnRoomsChanged;
            link.RoomChanged -= OnRoomChanged;
            server.OpenChanged -= OnRoomsChanged;
            server.ConfigChanged -= OnConfigChanged;
            server.CoinsChanged -= OnRoomsChanged;
            HearChat(null);
            CloseVoicePopup();
        }

        /// <summary>The screen is let go (its lobby left, or another link or server came): it stops listening.</summary>
        public void Drop() => Detach();

        /// <summary>Whether the page listens to the room and the list now (tests).</summary>
        public bool Hearing => hearing;

        /// <summary>The page's X: a room page asks first (CLOSE THIS ROOM? / LEAVE THIS ROOM?); a popup closes first; the create
        /// form's goes to the list; else the lobby (the list, a join that ended), or SELECT MODE when it was opened there.</summary>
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
            if (page == "room" && !joinEnded)
            {
                Flow.Page = "rooms";
                Show("rooms");
                return;
            }
            (env.GoBack ?? env.Close)();        // (the list's X, and a join that ended's: its page sets no on_back, X closes it)
        }

        /// <summary>Android back and X: an open REPORT sheet closes, the voice's modes do; the open popup's own back, else the page's X.</summary>
        public void Back()
        {
            if (ReportHooks.Back() || CloseVoicePopup())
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
            pageNote = "";
            noteOffline = false;
            signature = "";
            body.Clear();
            ForgetRoomPage();
            if (which == "room")
            {
                bool inRoom = link.RoomCode != "" || link.JoinState == "asking" || link.JoinState == "in" || link.InRoom();
                // (lobby_friends.gd open: the create form only with no room and no join; a join that ended has its own page)
                bool ended = !inRoom && !string.IsNullOrEmpty(link.JoinState);
                PlaceTitle(inRoom ? 600f : 420f);
                title.text = inRoom ? GStr.ToUpper(RoomTexts.PageTitle(link.RoomCode != "" ? link.RoomRules : link.JoinedRules))
                    : ended ? "CUSTOM ROOM" : RoomTexts.CreateTitle(Flow.Draft.Paid);
                if (inRoom)
                    BuildRoomPage();
                else if (ended)
                    BuildJoinEnded();
                else
                    BuildCreate();
            }
            else
            {
                PlaceTitle(420f);
                title.text = "CUSTOM ROOM";
                BuildList();
            }
            ShowStatusLine();
        }

        /// <summary>ui.gd page_corner's title, at the left of the X: `w` px from the page's right end (a room's own name has more room:
        /// room_page.gd build).</summary>
        void PlaceTitle(float w) => UiKit.Anchor(title, 1f, 0f, 1f, 0f, -w, 4f, -84f, 64f);

        /// <summary>lobby_dialogs.gd open_page's columns: the page's own (PageBody) and, for a page with side tabs, theirs at its left
        /// (PageTabs: `side`, null without); this phone's banner strip over them in the top bar (lobby_friends.gd open).</summary>
        UiBox PageColumn(bool sideTabs, out UiBox side)
        {
            OwnStrip(body, "PageHead", "PageMe");
            side = null;
            if (sideTabs)
            {
                side = VBox(6);
                side.name = "PageTabs";
                UiKit.Anchor(side, 0f, 0f, LobbyDialogs.PAGE_TAB_W, 0f, 8f, 92f, -6f, 92f);
                side.style.bottom = StyleKeyword.Auto;              // (as tall as its tabs)
                side.style.marginBottom = StyleKeyword.Null;
                body.Add(side);
            }
            UiBox col = VBox(10);
            col.name = "PageBody";
            UiKit.Anchor(col, sideTabs ? LobbyDialogs.PAGE_TAB_W : 0f, 0f, 1f, 1f, sideTabs ? 18f : 22f, 76f, -22f, -14f);
            body.Add(col);
            return col;
        }

        /// <summary>The page's status line (lobby_friends.gd _net_status) in the column `col`, `size` px.</summary>
        void PlaceNote(UiBox col, int size)
        {
            noteLabel.style.fontSize = size;
            col.AddChild(noteLabel);
        }

        /// <summary>lobby_friends.gd open(kind) from a step of the flow: the page built again where it is or, when a popup of the
        /// lobby took its place (the ENTRY FEE question, NOT ENOUGH COINS: RoomsEnv.Shown false), shown as the lobby's page again
        /// (RoomsEnv.Reopen: Godot's open builds the page in lobby.dialogs).</summary>
        public void OpenPage(string which)
        {
            if (!env.Shown())
            {
                env.Reopen(which);
                return;
            }
            Show(which);
        }

        /// <summary>lobby_friends.gd open(kind), its page, for the lobby (RoomsHost.Open): the flow is on that page now (a join's
        /// answer for the page left is dropped: _look_holds), then the page is built. The relay's lobby is asked for once, as the
        /// pages come up, whichever of them is the first: a tab opens the list again, but does not begin to look for rooms anew
        /// (cloud.gd start_rooms: they are heard already).</summary>
        public void Open(string which)
        {
            if (!asked)
                link.StartLobby();
            asked = true;
            Flow.Page = which;
            Flow.PageId++;
            Show(which);
        }

        /// <summary>lobby_friends.gd process's refresh of the open page (every RoomsHost.REFRESH_S): the list follows the live
        /// rooms (_refresh_friends: RoomList.fill, its LOOKING FOR ROOMS ends on its own) and the room's page what changes with no
        /// signal (room_page.gd follow_status, its RoomLive timer: the relay lost or back, a match starting or not); REFRESH
        /// counts on (room_list.gd count_down).</summary>
        public void Tick() => OnRoomsChanged();

        void OnRoomsChanged()
        {
            if (page == "rooms")
            {
                CountDown();
                FillList();
            }
            else if (page == "room")
            {
                FollowCreate();
                RefreshRoomPage();
            }
            ShowStatusLine();
            Flow.Follow();                      // (a paid room's host looked for: last, it may open another page)
        }

        /// <summary>lobby_friends.gd _on_room_changed, the page's part (the notice of a room gone is the lobby's: RoomsHost): the
        /// room's page follows this phone's room or join (built again when what it is changed: RefreshRoomPage), the list
        /// follows too (_refresh_friends).</summary>
        void OnRoomChanged() => OnRoomsChanged();

        /// <summary>LobbyFriends.note: a line on the status line, kept until the next one or until the page opens again (Show, and
        /// ClosePopup: Godot opens the page again after a popup over it; not after VIEW DETAILS, a sheet of the page).</summary>
        public void Note(string text)
        {
            pageNote = text ?? "";
            noteOffline = pageNote != "" && !link.Online && pageNote == link.OfflineLine;    // (RoomsFlow.AwaitHost, Follow)
            ShowStatusLine();
        }

        /// <summary>_refresh_friends' _net_status, one line at a time (SocialTexts.NetStatus, the ONLINE window's): while the phone is
        /// offline what it waits for (cloud.gd offline_line), else whose answer its challenge waits for, else the page's note, else
        /// what the room itself says (the room's page: its RoomNote, RefreshRoomPage); hidden while it says nothing. Two pages say
        /// the offline line in their own place: the free list (its EmptyState) and the room's page (its RoomNote).</summary>
        void ShowStatusLine()
        {
            if (noteOffline)
            {
                noteOffline = !link.Online;
                pageNote = noteOffline ? link.OfflineLine : "";
            }
            bool ownPlace = (page == "rooms" && !Flow.RoomsPaid) || rNote != null;
            noteLabel.text = SocialTexts.NetStatus(link.Online ? "online" : "", ownPlace ? pageNote : link.OfflineLine, link.WaitingFor(), pageNote, "friends", 0,
                link.ChallengeAccepted());
            bool shown = noteLabel.text != "" && (rNote == null || link.Online);
            UiLayout.SetVisible(noteLabel, shown);
            if (rNote != null)
                UiLayout.SetVisible(rNote, rNote.text != "" && !shown);
        }

        // ---------------------------------------------------------------- popups

        /// <summary>A popup in the normal frame, `w` wide, over the page, the page dimmed behind it; `back` runs when it is closed with X or back.
        /// In the middle of the screen or, for one that is typed in, at its `top`: over the phone's keyboard (lobby_dialogs.gd open_modal). Over the
        /// room's page the room is dimmed behind it, not gone (room_page.gd over).</summary>
        UiBox OpenPopup(string head, float w, Action back, bool top = false)
        {
            bool overRoom = rNote != null;
            ClosePopup();
            popupBack = back;
            popupOfPage = false;
            Flow.PageId++;
            popup = new VisualElement { name = "Modal" };
            UiKit.FullRect(popup);
            UiLayout.SetMouseFilter(popup, UiLayout.MOUSE_FILTER_STOP);
            Add(popup);
            popup.Add(UiKit.FullRect(UiKit.BlurShade(overRoom ? 0.6f : 0.72f)));
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            float a = top ? 0f : 0.5f, y = top ? 18f : 0f;
            UiKit.Anchor(frame, 0.5f, a, 0.5f, a, -w * 0.5f, y, w * 0.5f, y);
            frame.style.bottom = StyleKeyword.Auto;
            frame.style.marginBottom = StyleKeyword.Null;
            if (!top)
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
            UiKit.FadeIn(popup, overRoom ? 0.12f : LobbyDialogs.MODAL_FADE_S);
            return v;
        }

        void ClosePopup()
        {
            if (popup == null)
                return;
            popup.RemoveFromHierarchy();
            popup = null;
            popupBack = null;
            if (popupOfPage)
                return;
            Flow.PageId++;
            Note("");               // (else a LOOKING AT ROOM... would stay for ever: its answer is dropped, LookHolds)
        }

        static Label Wrapped(string text, int size, Color color, string kind, float w, string nodeName)
        {
            Label t = UiKit.Label(text, size, color, kind);
            t.name = nodeName;
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(w, 0f));
            return t;
        }

        /// <summary>room_page.gd ask: a question over the page: CANCEL (it closes, then `back`) or `okText` (a red one when `danger`): closed,
        /// then `ok`.</summary>
        void Ask(string head, string text, string okText, Action ok, bool danger = false, Action back = null)
        {
            UiBox v = OpenPopup(head, 680f, back);
            v.AddChild(Wrapped(text, 20, UiKit.TEXT, "semi", 600f, "ConfirmText"));
            v.AddChild(UiKit.Spacer(4f));
            v.AddChild(ButtonRow("CANCEL", Back, okText, "ConfirmOk", ok, 210f, danger ? "danger" : "primary"));
        }

        /// <summary>A CANCEL / OK row (CANCEL light).</summary>
        UiBox ButtonRow(string cancelText, Action cancel, string okText, string okName, Action ok, float okW, string okStyle)
        {
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            var c = UiKit.Button(cancelText, 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            c.name = "ConfirmCancel";
            c.Pressed += () => cancel?.Invoke();
            row.AddChild(c);
            if (okText != null)
            {
                var b = UiKit.Button(okText, 22, okStyle, new Vector2(okW, UiKit.TOUCH_MIN));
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

        /// <summary>A notice with one OK (RoomPage.tell / lobby.dialogs.notice): over the page, or over the lobby when the page is
        /// not the lobby's page now (closed while the server answered: RoomsEnv.Shown, RoomsEnv.Notice).</summary>
        public void Notice(string head, string text)
        {
            if (!env.Shown())
            {
                env.Notice(head, text);
                return;
            }
            UiBox v = OpenPopup(head, 680f, null);
            popup.name = "Notice";
            v.AddChild(Wrapped(text, 21, UiKit.TEXT, "semi", 600f, "NoticeText"));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            ok.name = "NoticeOk";
            ok.Pressed += ClosePopup;
            row.AddChild(ok);
            v.AddChild(row);
        }

        /// <summary>Not in Godot: the host of the paid room that JOIN was tapped on is not there (RoomsFlow.Follow): the popup that waits for
        /// him, for as long as it is open. CANCEL, X and back: the wait is over.</summary>
        public void WaitForHost()
        {
            UiBox v = OpenPopup(RoomTexts.HOST_WAIT_TITLE, 720f, null);
            popup.name = "HostWait";
            v.AddChild(Wrapped(RoomTexts.HOST_WAIT_TEXT, 20, UiKit.TEXT, "semi", 640f, "HostWaitText"));
            v.AddChild(UiKit.Spacer(4f));
            v.AddChild(ButtonRow("CANCEL", Back, null, null, null, 0f, null));
        }

        public void HostWaitOver()
        {
            if (popup != null && popup.name == "HostWait")
                ClosePopup();
        }

        /// <summary>ROOM PASSWORD: JOIN goes with 4 or more digits (`maybe`: an empty one too). `left`: LEAVE YOUR GROUP? was asked for this
        /// room already (its ID was typed, and the room or its card said later that it has a password), so not a second time.</summary>
        public void AskPin(string code, string roomName, bool maybe, GDict card, GDict pc, bool left = false)
        {
            UiBox v = OpenPopup("ROOM PASSWORD", 620f, () => Open("rooms"), true);
            v.AddChild(UiKit.Label(RoomTexts.PinHead(roomName, code), 20, UiKit.TEXT, "heavy"));
            if (maybe)
                v.AddChild(Wrapped(RoomTexts.PIN_MAYBE, 17, UiKit.TEXT_DIM, "semi", 560f, "PinMaybe"));
            UiLineEdit pin = SocialKit.TextField("PASSWORD", 6, digitsOnly: true);
            pin.name = "RoomPinAsk";
            v.AddChild(pin);
            var go = UiKit.Button("JOIN", 22, "primary", new Vector2(200f, 56f));
            go.name = "RoomPinJoin";
            go.Pressed += () =>
            {
                if (!RoomTexts.PinOk(pin.Text, maybe))
                    return;
                string typed = pin.Text;
                ClosePopup();
                Flow.JoinPublic(code, typed, card, pc, false, left);
            };
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.AddChild(go);
            v.AddChild(row);
        }

        /// <summary>lobby_friends.gd _pay_entry's LobbyCoins.confirm_fee(lobby, pc, ok, back): the ENTRY FEE question of the coins
        /// lane (one copy: it follows the wallets) in the lobby's own frame, in the page's place (RoomsEnv.ConfirmFee). JOIN FOR n:
        /// `ok` once it closed; CANCEL, X and back: `cancel` (both open a page again: OpenPage).</summary>
        public void ConfirmFee(GDict pc, Action ok, Action cancel) => env.ConfirmFee(pc, ok, cancel);

        /// <summary>LobbyCoins.not_enough(lobby, need, back): the coins lane's NOT ENOUGH COINS (ADD COINS: the COINS page) in the
        /// lobby's frame (RoomsEnv.NotEnough).</summary>
        public void NotEnough(long need, Action back) => env.NotEnough(need, back);

        /// <summary>LobbyCoins.closed_notice(lobby, "paid", back): the coins lane's NOT AVAILABLE RIGHT NOW and why in the lobby's
        /// frame (RoomsEnv.ClosedNotice).</summary>
        public void ClosedNotice(Action back) => env.ClosedNotice(back);

        /// <summary>ARE YOU 18 OR OLDER? before a paid step (the coins lane's, in the lobby's frame: RoomsEnv.AskAdult; not in Godot).</summary>
        public void AskAdult(Action yes, Action no) => env.AskAdult(yes, no);

        /// <summary>_ask_leave_group: LEAVE YOUR GROUP? before a room is joined or created from a group.</summary>
        public void AskLeaveGroup(bool leads, Action then, Action back) =>
            Ask(RoomTexts.LEAVE_GROUP_TITLE, RoomTexts.LeaveGroupText(leads), "LEAVE TEAM", then, back: back);

        /// <summary>RoomPage.ask_leave: the host CLOSE THIS ROOM?, a player LEAVE THIS ROOM?; leaving closes or leaves the room and goes back to the list.
        /// Not in Godot: before the START of a paid room it says what becomes of the entry fees.</summary>
        void AskLeave()
        {
            bool host = link.RoomCode != "";
            bool fees = !server.RoomPaid().IsEmpty() && !server.PaidStartKnown();
            Ask(host ? RoomTexts.LEAVE_HOST_TITLE : RoomTexts.LEAVE_PLAYER_TITLE, RoomTexts.LeaveText(host, fees), "OK", () =>
            {
                if (host)
                    link.CloseRoom();
                else
                    link.LeaveJoin();
                Flow.Page = "rooms";
                Show("rooms");
            });
        }

        // ---------------------------------------------------------------- small builders

        static Label Dim(string text, int size = 17) => UiKit.Label(text, size, UiKit.TEXT_DIM, "semi");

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
