// Social lane: the lobby's chat panel (scripts/lobby_net.gd on main, net_chat.gd's lobby side): it slides in from the
// left over the live lobby (PANEL_W of the screen, its "Frame"; a tap on the lobby beside it or its X closes it), as the
// reference's chat: the tabs along the top (TEAM or ROOM first while in a group, then FRIENDS), the friends to chat with
// in a column (avatar, name, unread count; a tap switches) or, on the group's channel, its players (the leader / host
// marked), the conversation (each message a row: avatar, name, time, a dark bubble), our own ready sentences
// (NetChat.CHAT_QUICK) behind a square button left of SEND, a text field (NetChat.FRIEND_MAX characters) and SEND.
// It is filled again when a message comes in (Cloud.friend_chat_changed / group_chat_changed), marks them read, and
// listens to the player cards while it is open when the friend's key is not known yet. X and back go back to where it
// was opened. Why a message did not go out is said under the conversation (REASONS).
// Node names: ChatWindow (meta "id": the friend's id or GROUP), Frame, ChatOutside, ChatTab_<team|room|friends>, Close,
// ChatPeople (ChatPerson_<code>, ChatMember_<n>), ChatConv, ChatWith, ChatStatus, ChatScroll, ChatList (ChatMine_<n>,
// ChatTheirs_<n>, ChatEmpty, ChatSaid: SocialChat.Said.cs, ChatTicket: SocialChat.Ticket.cs), ChatNote, ChatQuickButton, ChatQuickList (Quick_<n>),
// ChatField, ChatSend.
// New in Unity (Tools/ported_from/lobby.txt): the ready sentences stand in two columns and a tap puts one into the field
// (Godot's sends it at once); the lines the chat says itself.
// Lane sp-zones (new in Unity, OWNER CHANGE 15 Dec: REPORT A PLAYER): a tap on another player's line (ui.gd on_tap:
// a drag scrolls) and a friend's REPORT beside their name (ChatReport) open the REPORT sheet over the chat, "chat" with
// that player's lines in this conversation up to the line (the newest ReportRules.LINES_MAX go); Android back closes
// the sheet first.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The lobby's chat panel (LobbyNet's chat): a friend's conversation or the group's channel.</summary>
    public sealed partial class SocialChat
    {
        /// <summary>The chat panel's id for the TEAM / ROOM channel (the group this phone is in), not a friend's.</summary>
        public const string GROUP = "#group";
        /// <summary>The chat panel's share of the screen width, and its friends column.</summary>
        public const float PANEL_W = 0.53f;
        public const float PEOPLE_W = 178f;
        const float SLIDE_S = 0.16f;
        const float FADE_S = 0.14f;
        const float SLIDE_PX = 40f;

        public static readonly ReadOnlyDictionary<string, string> REASONS = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["OFFLINE"] = "YOU ARE OFFLINE: TRY AGAIN WHEN CONNECTED",
                ["OFF"] = "FRIENDS CHAT IS OFF (SETTINGS, ONLINE)",
                ["NOT A FRIEND"] = "ONLY FRIENDS CAN CHAT",
                ["EMPTY"] = "TYPE A MESSAGE FIRST",
                ["WAIT"] = "ONE MESSAGE A SECOND",
                ["NO KEY"] = "LOOKING FOR YOUR FRIEND'S PLAYER CARD: TRY AGAIN IN A MOMENT",
                ["NO GROUP"] = "YOU ARE NOT IN A TEAM ANY MORE",
            });

        /// <summary>EMPTY's words when something was typed, but nothing a chat can carry (NetChat.Clean: letters of another script,
        /// an emoji); the match's chat says it too.</summary>
        public const string ONLY_LETTERS = "ONLY A-Z LETTERS WORK HERE. WRITE: KAISE HO";

        readonly SocialLobby s;
        string id = "";
        string who = "";
        string backTo = "";                  // "friends" (the FRIENDS tab), "card:<tab>" (their player card; SocialProfile.CardBack), "" (just close)
        VisualElement window;                // ChatWindow
        VisualElement frame;
        UiBox list;
        UiScroll scroll;
        UiLineEdit field;
        Label note;
        Label status;
        VisualElement quickList;             // the quick phrases' list while it is open (ChatQuickList)
        UiBox people;                        // the friends column (refreshed by RefreshPeople)
        string peopleSig = "";
        string shown = "";
        double t;
        double slideT = -1.0;
        int scrollEndDue;
        bool listening;
        string asked = "";                  // the friend whose player card (its key) this chat asked for ("": nobody)
        readonly StringBuilder sb = new StringBuilder();

        public SocialChat(SocialLobby owner)
        {
            s = owner;
        }

        ISocialLink Link => s.Link;
        GameState Game => s.Game;

        /// <summary>The open conversation's id ("" none; GROUP the group's channel).</summary>
        public string Id => IsOpen ? id : "";

        /// <summary>The chat panel is open now.</summary>
        public bool IsOpen => Alive(window);

        /// <summary>The note under the conversation (tests).</summary>
        public Label Note => IsOpen ? note : null;

        /// <summary>The conversation's rows (tests).</summary>
        public UiBox List => IsOpen ? list : null;

        public bool IsGroup() => id == GROUP;

        bool Alive(VisualElement e)
        {
            var m = s.Dialogs.Modal;
            return e != null && m != null && (m == e || m.Contains(e));
        }

        GDict Friends() => Game.Profile.Get("friends") as GDict ?? new GDict();

        static string FriendName(GDict friends, string f) =>
            friends.Get(f) is GDict d ? GV.Str(d.Get("name", "")) : "";

        /// <summary>The group channel's tab: ROOM in a custom room, else TEAM.</summary>
        public string GroupTitle() => Link.InRoom() ? "ROOM" : "TEAM";

        /// <summary>open_group: the TEAM / ROOM channel, its tab first while in a group.</summary>
        public void OpenGroup(string back = "") => Open(GROUP, GroupTitle(), back);

        /// <summary>open: the chat with a friend (or the group's channel): the panel from the left over the lobby.</summary>
        public void Open(string friendId, string friendName, string back)
        {
            if (friendId == GROUP)
            {
                if (!Link.InGroup())
                    return;
            }
            else if (!Game.IsFriend(friendId) || Game.IsBlocked(friendId))
                return;
            var dlg = s.Dialogs;
            dlg.CloseModal();
            Unlisten();
            id = friendId;
            who = friendName;
            backTo = back ?? "";
            shown = "";
            peopleSig = "";
            t = 0.0;
            var page = new VisualElement { name = "ChatLayer", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(page);
            // the lobby beside the panel: dimmed a little, a tap there closes the chat; it covers the whole screen behind
            // the panel, so no lobby button under the chat can be pressed while it is open
            var outside = new UiButton { name = "ChatOutside", focusable = false };
            UiKit.FullRect(outside);
            var dim = UiKit.Box(new Color(0f, 0f, 0f, 0.72f), 0, 0, Color.clear, 0f);
            foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                outside.AddThemeStyleboxOverride(st, dim);
            outside.Pressed += dlg.Back;
            page.Add(outside);
            var fr = new UiPanel { name = "Frame" };
            UiKit.Anchor(fr, 0f, 0f, PANEL_W, 1f);
            var fs = UiKit.Box(UiKit.CHAT_BG, 0, 0, Color.clear, 0f);
            fs.BorderWidthRight = 1;
            fs.BorderColor = UiColor.WithAlpha(UiKit.LINE, 0.09f);
            fr.AddThemeStyleboxOverride("panel", fs);
            UiLayout.SetMouseFilter(fr, UiLayout.MOUSE_FILTER_STOP);
            page.Add(fr);
            window = new VisualElement { name = "ChatWindow", pickingMode = PickingMode.Ignore };
            UiLayout.SetMeta(window, "id", friendId);
            page.Add(window);
            // the background runs to the screen's edge; the content keeps clear of a camera cutout there
            var safe = new UiPanel { name = "Safe" };
            fr.AddChild(safe);
            UiKit.PadClearOfCutout(safe);
            var v = SocialKit.VBox(0);
            safe.AddChild(v);
            dlg.Host(page, Back);           // [sp-zones] (an open REPORT sheet first)
            Build(v);
            // the slide: from 40 px to the left, fading in
            frame = fr;
            fr.style.translate = new Translate(-SLIDE_PX, 0f);
            page.style.opacity = 0f;
            slideT = 0.0;
        }

        void Build(UiBox v)
        {
            // The tabs along the top (TEAM or ROOM first while in a group, then FRIENDS) and X.
            var tabs = SocialKit.HBox(0);
            UiLayout.SetCustomMinimumSize(tabs, new Vector2(0f, 56f));
            v.AddChild(tabs);
            if (Link.InGroup())
            {
                string title = GroupTitle();
                var gt = SocialKit.TopTab(title, IsGroup(), 21, new Vector2(150f, 56f));
                gt.name = "ChatTab_" + GStr.ToLower(title);
                gt.Pressed += () =>
                {
                    if (!IsGroup())
                        OpenGroup(backTo);
                };
                long gn = Link.GroupUnread(GV.Str(Link.Group.Get("gid", "")));
                UiLayout.SetMeta(gt, "unread", gn);
                if (gn > 0 && !IsGroup())
                    gt.text += GStr.Format("  %d", Math.Min(gn, 9));
                tabs.AddChild(gt);
            }
            var ft = SocialKit.TopTab("FRIENDS", !IsGroup(), 21, new Vector2(190f, 56f));
            ft.name = "ChatTab_friends";
            ft.Pressed += () =>
            {
                if (!IsGroup())
                    return;
                string f = TickerFriend(Game, Link);
                if (f == "")
                    note.text = "NO FRIENDS YET: ADD PLAYERS FROM FRIENDS";
                else
                    Open(f, FriendName(Friends(), f), backTo);
            };
            tabs.AddChild(ft);
            tabs.AddChild(SocialKit.Gap());
            var x = UiKit.CloseButton(56f);
            x.name = "Close";
            x.Pressed += s.Dialogs.Back;
            tabs.AddChild(x);
            var line = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.16f), pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(line, new Vector2(0f, 1f));
            v.AddChild(line);
            var body = SocialKit.HBox(0);
            UiLayout.SetSizeFlagsVertical(body, UiLayout.SIZE_EXPAND_FILL);
            v.AddChild(body);
            // the friends to chat with
            var peopleSc = SocialKit.Scroll("ChatPeople");
            UiLayout.SetCustomMinimumSize(peopleSc, new Vector2(PEOPLE_W, 0f));
            body.AddChild(peopleSc);
            people = SocialKit.VBox(2);
            UiLayout.SetSizeFlagsHorizontal(people, UiLayout.SIZE_EXPAND_FILL);
            peopleSc.Add(people);
            RefreshPeople();
            var sep = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.08f), pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(sep, new Vector2(1f, 0f));
            body.AddChild(sep);
            var convM = new UiPanel { name = "ChatConv" };
            convM.Panel = new StyleBoxEmpty { ContentMarginLeft = 12f, ContentMarginRight = 12f, ContentMarginTop = 8f, ContentMarginBottom = 8f };
            UiLayout.SetSizeFlagsHorizontal(convM, UiLayout.SIZE_EXPAND_FILL);
            convM.style.flexBasis = 0f;         // WrapsInItsShare (LobbyWallets): the room right of the friends
            body.AddChild(convM);
            var conv = SocialKit.VBox(8);
            convM.AddChild(conv);
            var head = SocialKit.HBox(12);
            conv.AddChild(head);
            var nameL = UiKit.Ellipsis(UiKit.Label(IsGroup() ? GStr.Format("%s CHAT", who) : GStr.Format("%s  #%s", who, SocialTexts.FriendCode(id)),
                22, UiKit.TEXT, "heavy"));
            nameL.name = "ChatWith";
            UiLayout.SetSizeFlagsHorizontal(nameL, UiLayout.SIZE_EXPAND_FILL);
            nameL.style.flexBasis = 0f;         // (an ellipsis label's minimum width is 0 in Godot: a wide name is cut, REPORT stays)
            head.AddChild(nameL);
            status = UiKit.Label("", 17, UiKit.TEXT_DIM, "bold");
            status.name = "ChatStatus";
            status.style.unityTextAlign = TextAnchor.MiddleRight;
            head.AddChild(status);
            if (!IsGroup() && ReportHooks.CanReport(id))       // [sp-zones] REPORT the friend, with their last lines
            {
                var report = UiKit.Button(ReportRules.REPORT, 17, "dark", new Vector2(110f, 44f));
                report.name = "ChatReport";
                UiLayout.SetSizeFlagsVertical(report, UiLayout.SIZE_SHRINK_CENTER);
                report.Pressed += () => Report(id, who, null, -1);
                head.AddChild(report);
            }
            scroll = SocialKit.Scroll("ChatScroll");
            conv.AddChild(scroll);
            list = SocialKit.VBox(12);
            list.name = "ChatList";
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            scroll.Add(list);
            note = SocialKit.Wrapped(IsGroup() ? GStr.Format("ENCRYPTED WITH YOUR %s'S OWN KEY.", who)
                : "END-TO-END ENCRYPTED. WHILE YOUR FRIEND IS OFFLINE, YOUR LAST MESSAGE WAITS FOR THEM.", 17, UiKit.TEXT_DIM, "semi");
            note.name = "ChatNote";
            conv.AddChild(note);
            var row = SocialKit.HBox(8);
            conv.AddChild(row);
            // Our own ready sentences behind a square button left of SEND (ChatQuickButton): a tap opens them as a list above
            // it (ChatQuickList, Quick_<n>: a tap puts one into the field), a tap beside the list closes it.
            var qbtn = UiKit.Button("", 17, "dark", new Vector2(56f, 56f));
            qbtn.name = "ChatQuickButton";
            var bubble = new Canvas2D { name = "ChatQuickIcon" };
            bubble.Draw += DrawQuickIcon;
            qbtn.Add(bubble);
            qbtn.Pressed += () => ToggleQuick(qbtn);
            row.AddChild(qbtn);
            field = SocialKit.TextField(GStr.Format("MESSAGE (%d CHARACTERS)", NetChat.FRIEND_MAX), (int)NetChat.FRIEND_MAX);
            field.name = "ChatField";
            UiLayout.SetMeta(field, "kb_keep", true);          // (SEND on the keyboard's bar: the typing goes on)
            field.TextSubmitted += _ => Send();
            row.AddChild(field);
            var sendB = UiKit.Button("SEND", 20, "primary", new Vector2(120f, 56f));
            sendB.name = "ChatSend";
            sendB.Pressed += Send;
            row.AddChild(sendB);
            Listen();
            if (!IsGroup() && Link.FriendKey(id) == "")
            {
                asked = id;
                Link.AskCard(id);                  // their key comes with their player card: that one alone is asked for
            }
            Refresh();
        }

        /// <summary>The quick button's speech bubble: an outlined box, its tail and three dots.</summary>
        static void DrawQuickIcon(ICanvas2D ci)
        {
            Vector2 c = ci.Size * 0.5f;
            var r = new Rect(c + new Vector2(-14f, -11f), new Vector2(28f, 19f));
            ci.DrawRect(r, UiKit.TEXT, false, 2.5f);
            ci.DrawColoredPolygon(new[] { new Vector2(r.x + 5f, r.yMax), new Vector2(r.x + 13f, r.yMax), new Vector2(r.x + 3f, r.yMax + 8f) }, UiKit.TEXT);
            for (int i = 0; i < 3; i++)
                ci.DrawCircle(r.center + new Vector2((i - 1) * 7f, 0f), 2f, UiKit.TEXT);
        }

        void Listen()
        {
            if (listening)
                return;
            listening = true;
            Link.FriendChatChanged += OnMessage;
            Link.PeersChanged += RefreshPeople;
            Link.GroupChatChanged += OnGroupMessage;
            Link.GroupChanged += OnGroupChanged;
        }

        /// <summary>The lobby leaves (its popups go with it): the chat's links to the service go.</summary>
        public void Drop() => Unlisten();

        /// <summary>_exit_tree: the panel went: its links to the service go, the player cards are not wanted any more.</summary>
        void Unlisten()
        {
            DropQuick();
            if (listening)
            {
                listening = false;
                Link.FriendChatChanged -= OnMessage;
                Link.PeersChanged -= RefreshPeople;
                Link.GroupChatChanged -= OnGroupMessage;
                Link.GroupChanged -= OnGroupChanged;
            }
            if (asked != "")
            {
                if (Link.CardAsked(asked) != "")
                    Link.AskCard("");              // (not the FRIENDS page's own search, which may be open again by now)
                asked = "";
            }
            window = null;
            frame = null;
            slideT = -1.0;
        }

        /// <summary>_drop_quick: the chat closed with the quick list open: the list goes too.</summary>
        void DropQuick()
        {
            quickList?.RemoveFromHierarchy();
            quickList = null;
        }

        const float QUICK_W = 214f, QUICK_H = 50f, QUICK_GAP = 6f, QUICK_EDGE = 8f;

        /// <summary>_toggle_quick: the ready sentences' list above the quick button (opened / closed by it; a tap beside it
        /// closes it). Not as Godot's: two columns, and a tap puts the sentence into the field, where it can be read and changed
        /// before SEND.</summary>
        void ToggleQuick(VisualElement qbtn)
        {
            if (quickList != null)
            {
                DropQuick();
                return;
            }
            var root = s.Dialogs.Root;
            var catcher = new UiButton { name = "ChatQuickList", focusable = false };
            foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                catcher.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            UiKit.FullRect(catcher);
            catcher.Pressed += () => ToggleQuick(qbtn);
            root.Add(catcher);
            quickList = catcher;
            var panel = new UiPanel();
            panel.Panel = UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.88f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), QUICK_EDGE);
            UiLayout.SetMouseFilter(panel, UiLayout.MOUSE_FILTER_STOP);
            catcher.Add(panel);
            var v = SocialKit.VBox((int)QUICK_GAP);
            panel.AddChild(v);
            UiBox line = null;
            for (int i = 0; i < NetChat.CHAT_QUICK.Count; i++)
            {
                if (i % 2 == 0)
                {
                    line = SocialKit.HBox((int)QUICK_GAP);
                    v.AddChild(line);
                }
                string q = NetChat.CHAT_QUICK[i];
                var qb = UiKit.Button(q, 17, "dark", new Vector2(QUICK_W, QUICK_H));
                qb.name = "Quick_" + i;
                qb.style.unityTextAlign = TextAnchor.MiddleLeft;
                qb.Pressed += () =>
                {
                    ToggleQuick(qbtn);
                    PutInField(q);
                };
                line.AddChild(qb);
            }
            // above the button, kept on screen
            Rect at = qbtn.worldBound;
            Vector2 p0 = root.WorldToLocal(at.position);
            float h = (NetChat.CHAT_QUICK.Count + 1) / 2 * (QUICK_H + QUICK_GAP) - QUICK_GAP + 2f * QUICK_EDGE;
            const float W = 2f * QUICK_W + QUICK_GAP + 2f * QUICK_EDGE;
            Vector2 vs = root.layout.size;
            if (float.IsNaN(vs.x) || float.IsNaN(p0.x))
            {
                vs = new Vector2(1280f, 720f);
                p0 = Vector2.zero;
            }
            panel.style.position = Position.Absolute;
            panel.style.left = Mathf.Clamp(p0.x, 8f, Mathf.Max(vs.x - W - 8f, 8f));
            if (p0.y - h - 8f >= 8f)
                panel.style.bottom = vs.y - p0.y + 8f;
            else
                panel.style.top = 8f;
        }

        /// <summary>A ready sentence into the field: in the place of one that stands there alone, behind what the player typed
        /// himself (his words are never lost; more than a message holds is not taken).</summary>
        void PutInField(string sentence)
        {
            string typed = field.Text.Trim();
            string text = typed.Length == 0 || NetChat.CHAT_QUICK.Contains(typed) ? sentence : typed + " " + sentence;
            if (GStr.Length(text) <= NetChat.FRIEND_MAX)
                field.Text = text;
        }

        /// <summary>The quick phrases' list is open (tests).</summary>
        public bool QuickOpen => quickList != null && quickList.parent != null;

        /// <summary>_refresh_people: the friends column follows every friend's unread count and online dot (filled again
        /// only when what it shows changed).</summary>
        void RefreshPeople()
        {
            if (people == null || !Alive(people))
                return;
            if (IsGroup())
            {
                string g = "g" + GodotJson.Stringify(Link.GroupMembers());
                if (g == peopleSig)
                    return;
                peopleSig = g;
                people.Clear();
                FillMembers(people);
                return;
            }
            GDict friends = Friends();
            sb.Clear();
            foreach (var kv in friends)
            {
                string f = kv.Key;
                GDict card = Link.Directory.Get(f) as GDict;
                sb.Append(f).Append(':').Append(FriendName(friends, f)).Append(':')
                    .Append(GStr.Num(f != id ? Link.Unread(f) : 0)).Append(':').Append(Link.Peers.Has(f) ? "true" : "false").Append(':')
                    .Append(card != null ? GV.Str(card.Get("avatar", "")) : "").Append(Game.IsBlocked(f) ? "b" : "").Append('|');
            }
            string sig = sb.ToString();
            if (sig == peopleSig)
                return;
            peopleSig = sig;
            people.Clear();
            FillPeople(people);
            UiKit.DragScroll(people.parent as UiScroll ?? people.GetFirstAncestorOfType<UiScroll>(), people);
        }

        /// <summary>_fill_people: every friend (not blocked), the ones with unread messages first, then the ones online;
        /// the open conversation lit with a yellow edge. A tap opens that friend's chat.</summary>
        void FillPeople(UiBox column)
        {
            GDict friends = Friends();
            var ids = new List<string>();
            foreach (var kv in friends)
            {
                if (!Game.IsBlocked(kv.Key))
                    ids.Add(kv.Key);
            }
            ids.Sort((a, b) =>
            {
                bool ua = Link.Unread(a) > 0, ub = Link.Unread(b) > 0;
                if (ua != ub)
                    return ua ? -1 : 1;
                bool oa = Link.Peers.Has(a), ob = Link.Peers.Has(b);
                if (oa != ob)
                    return oa ? -1 : 1;
                return string.CompareOrdinal(FriendName(friends, a), FriendName(friends, b));
            });
            foreach (string f in ids)
            {
                string fname = FriendName(friends, f);
                if (fname == "")
                    fname = "PLAYER";
                bool on = f == id;
                var b = new UiButton { name = "ChatPerson_" + SocialTexts.FriendCode(f), focusable = false };
                b.CustomMinimumSize = new Vector2(0f, 60f);
                foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                    b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
                GDict card = Link.Directory.Get(f) as GDict;
                string avatar = card != null ? GV.Str(card.Get("avatar", GameState.DEFAULT_PROFILE["avatar"])) : GV.Str(GameState.DEFAULT_PROFILE["avatar"]);
                Sprite art = SocialKit.AvatarArt(avatar, Game);
                long unread = f != id ? Link.Unread(f) : 0;     // (the open one is marked read)
                bool online = Link.Peers.Has(f);
                UiLayout.SetMeta(b, "unread", unread);
                UiLayout.SetMeta(b, "online", online);
                var art2 = new Canvas2D();
                art2.Draw += ci =>
                {
                    Vector2 sz = ci.Size;
                    if (on)
                    {
                        ci.DrawRect(new Rect(Vector2.zero, sz), UiColor.WithAlpha(UiKit.LINE, 0.08f));
                        ci.DrawRect(new Rect(0f, 0f, 4f, sz.y), UiKit.ACCENT);
                    }
                    else if (b.IsPressed())
                        ci.DrawRect(new Rect(Vector2.zero, sz), UiColor.WithAlpha(UiKit.LINE, 0.04f));
                    var r = new Rect(12f, 8f, 44f, 44f);
                    if (art != null)
                        ci.DrawTextureRectRegion(art.texture, r, Login.RegionOf(art), Color.white);
                    ci.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.8f), false, 1.5f);
                    if (online)
                        ci.DrawCircle(new Vector2(r.xMax, r.yMax) - new Vector2(3f, 3f), 5f, SocialTexts.ONLINE_GREEN);
                    ci.DrawString("bold", new Vector2(64f, sz.y * 0.5f + 7f), fname, HAlign.Left, sz.x - 64f - (unread > 0 ? 30f : 6f), 17,
                        on ? UiKit.TEXT : UiKit.TEXT);
                    if (unread > 0)
                    {
                        var c = new Vector2(sz.x - 16f, sz.y * 0.5f);
                        ci.DrawCircle(c, 11f, UiKit.DOT);
                        ci.DrawString("bold", c + new Vector2(-11f, 5f), GStr.Num(Math.Min(unread, 9), 0), HAlign.Center, 22f, 14, UiKit.TEXT);
                    }
                };
                b.Add(art2);
                b.RegisterCallback<PointerDownEvent>(_ => art2.QueueRedraw());
                b.RegisterCallback<PointerCaptureOutEvent>(_ => art2.QueueRedraw());     // (it came up, or the list took it)
                string friendId = f, friendName = fname;
                b.Pressed += () =>
                {
                    if (friendId != id)
                    {
                        s.Play("ui_select", -6.0);
                        Open(friendId, friendName, backTo);
                    }
                };
                column.AddChild(b);
            }
        }

        /// <summary>_fill_members: the TEAM / ROOM channel's column: the group's players (the leader / host marked).</summary>
        void FillMembers(UiBox column)
        {
            int n = 0;
            foreach (object o in Link.GroupMembers())
            {
                if (!(o is GDict m))
                    continue;
                var row = SocialKit.HBox(6);
                row.name = "ChatMember_" + n;
                UiLayout.SetCustomMinimumSize(row, new Vector2(0f, 44f));
                var gap = new VisualElement { pickingMode = PickingMode.Ignore };
                UiLayout.SetCustomMinimumSize(gap, new Vector2(6f, 0f));
                row.AddChild(gap);
                var nm = UiKit.Ellipsis(UiKit.Label(GV.Str(m.Get("name", "PLAYER")), 17, GV.Truthy(m.Get("me", false)) ? UiKit.ACCENT : UiKit.TEXT, "bold"));
                UiLayout.SetSizeFlagsHorizontal(nm, UiLayout.SIZE_EXPAND_FILL);
                nm.style.flexBasis = 0f;        // (a wide name is cut, as ChatWith)
                nm.style.unityTextAlign = TextAnchor.MiddleLeft;
                row.AddChild(nm);
                if (GV.Truthy(m.Get("leader", false)))
                {
                    var tag = UiKit.Label(Link.InRoom() ? "HOST" : "LEAD", 17, UiKit.INK, "heavy");
                    SocialKit.LabelBox(tag, UiKit.Chamfer(UiKit.TEXT, 3, 0, Color.clear, 4f, new[] { "br" }));
                    UiLayout.SetSizeFlagsVertical(tag, UiLayout.SIZE_SHRINK_CENTER);
                    row.AddChild(tag);
                }
                column.AddChild(row);
                n++;
            }
        }

        void OnGroupMessage()
        {
            if (IsOpen && IsGroup())
                Refresh();
        }

        /// <summary>_on_group_changed: its members column follows; out of the group its channel closes (to FRIENDS).</summary>
        void OnGroupChanged()
        {
            if (!IsOpen || !IsGroup())
                return;
            if (!Link.InGroup())
            {
                GoBack();
                return;
            }
            peopleSig = "-";
            RefreshPeople();
        }

        void OnMessage(string from)
        {
            if (!IsOpen)
                return;
            if (from == id)
            {
                s.Play("ui_select", -6.0);
                Refresh();
            }
            RefreshPeople();           // another friend's unread count
        }

        /// <summary>refresh: fills the list again when something changed (messages, presence); marks the messages read.</summary>
        public void Refresh()
        {
            if (list == null || !Alive(list))
                return;
            if (IsGroup())
            {
                RefreshGroup();
                return;
            }
            List<object> msgs = Link.Messages(id);
            bool online = Link.Peers.Has(id);
            status.text = online ? "ONLINE NOW" : (Link.Status == "online" ? "OFFLINE" : "YOU ARE OFFLINE");
            status.style.color = online ? SocialTexts.ONLINE_GREEN : UiKit.TEXT_DIM;
            Link.MarkRead(id);
            RefreshPeople();
            string key = GStr.Format("%d|%d|%s", Today(), msgs.Count, msgs.Count > 0 ? GodotJson.Stringify(msgs[msgs.Count - 1]) : "");
            if (key == shown)
            {
                FollowTickets();
                return;
            }
            shown = key;
            Fill(msgs, NO_LINES, "NO MESSAGES YET. SAY HELLO!");
        }

        /// <summary>The conversation's rows, with the lines the chat says itself between them (SocialChat.Said.cs), and `empty`
        /// while nobody said a thing.</summary>
        void Fill(List<object> msgs, List<SaidLine> said, string empty)
        {
            list.Clear();
            tickets.Clear();
            bool group = IsGroup();
            long today = Today();
            bool warned = false;
            int rows = 0, next = 0;
            for (int i = 0; i < msgs.Count; i++)
            {
                if (!(msgs[i] is List<object> m) || m.Count < (group ? 4 : 3))
                    continue;
                if (!warned && Day(GV.Int(m[0])) >= today)
                {
                    warned = true;
                    Say(CAUTION);
                }
                while (next < said.Count && msgs.IndexOf(said[next].After) < i)
                    Say(said[next++].Text);
                list.AddChild(Bubble(rows++, GV.Truthy(m[1]), GV.Str(m[group ? 3 : 2]), GV.Int(m[0]), group ? GV.Str(m[2]) : "", msgs, i));
            }
            if (!warned)
                Say(CAUTION);
            while (next < said.Count)
                Say(said[next++].Text);
            if (msgs.Count == 0)
            {
                var e = SocialKit.Wrapped(empty, 18, UiKit.TEXT_DIM, "semi");
                e.name = "ChatEmpty";
                list.AddChild(e);
            }
            UiKit.DragScroll(scroll, list);
            scrollEndDue = 2;
        }

        void RefreshGroup()
        {
            string gid = GV.Str(Link.Group.Get("gid", ""));
            List<object> msgs = Link.GroupMessages(gid);
            int members = Link.GroupMembers().Count;
            status.text = GStr.Format("%d PLAYER%s", members, members == 1 ? "" : "S");
            status.style.color = SocialTexts.ONLINE_GREEN;
            Link.GroupMarkRead(gid);
            RefreshPeople();
            List<SaidLine> said = SaidIn(gid);
            string key = GStr.Format("g%s|%d|%d|%d|%s", gid, Today(), said.Count == 0 ? 0 : said[said.Count - 1].Number, msgs.Count,
                msgs.Count > 0 ? GodotJson.Stringify(msgs[msgs.Count - 1]) : "");
            if (key == shown)
                return;
            shown = key;
            Fill(msgs, said, GStr.Format("NO MESSAGES YET: SAY HI TO YOUR %s!", who));
        }

        UiBox Bubble(int n, bool mine, string text, long ts, string sender, List<object> msgs, int at)
        {
            var row = SocialKit.HBox(10);
            // numbered: a name repeated among siblings would be replaced by an automatic one
            row.name = (mine ? "ChatMine_" : "ChatTheirs_") + n;
            string code = "", pin = "";
            bool ticket = !IsGroup() && ReadInvite(text, out code, out pin);    // [Unity] an invitation to a room (SocialChat.Ticket.cs)
            string from = mine || ticket ? "" : SenderOf(msgs, at);
            if (from != "" && ReportHooks.CanReport(from))
            {
                // [sp-zones] a tap on their line: REPORT them, with their lines up to this one
                string name = IsGroup() ? sender : who;
                UiLayout.SetMeta(row, "report", from);
                UiKit.OnTap(row, () => Report(from, name, msgs, at));
            }
            GDict card = Link.Directory.Get(id) as GDict;
            string avatar = mine ? GV.Str(Game.Profile.Get("avatar", "")) : (card != null ? GV.Str(card.Get("avatar", GameState.DEFAULT_PROFILE["avatar"]))
                : GV.Str(GameState.DEFAULT_PROFILE["avatar"]));
            Sprite art = SocialKit.AvatarArt(avatar, Game);
            var av = SocialTeam.Drawn("ChatAvatar", new Vector2(48f, 48f), ci =>
            {
                var r = new Rect(Vector2.zero, ci.Size);
                if (art != null)
                    ci.DrawTextureRectRegion(art.texture, r, Login.RegionOf(art), Color.white);
                ci.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.8f), false, 1.5f);
            });
            UiLayout.SetSizeFlagsVertical(av, UiLayout.SIZE_SHRINK_BEGIN);
            row.AddChild(av);
            var col = SocialKit.VBox(4);
            row.AddChild(col);
            var head = SocialKit.HBox(10);
            col.AddChild(head);
            head.AddChild(UiKit.Label(mine ? GV.Str(Game.Profile.Get("name", "")) : (sender != "" ? sender : who), 17, mine ? UiKit.ACCENT : UiKit.TEXT, "bold"));
            head.AddChild(UiKit.Label(TimeText(ts, s.Env.Now(), s.Env.Bias()), 17, UiKit.TEXT_DIM, "semi"));
            if (ticket)
            {
                col.AddChild(TicketFor(code, pin, mine, ts));
                return row;
            }
            var p = new UiPanel();
            UiLayout.SetSizeFlagsHorizontal(p, UiLayout.SIZE_SHRINK_BEGIN);
            p.Panel = UiKit.Box(UiKit.BUBBLE, 0, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 12f);
            var l = UiKit.Label(text, 18, UiKit.TEXT, "semi");
            l.style.whiteSpace = WhiteSpace.Normal;
            const float MOST = 330f;
            UiLayout.SetCustomMinimumSize(l, new Vector2(Mathf.Min(UiKit.StringWidth("semi", text, 18) + 4f, MOST), 0f));
            l.style.maxWidth = MOST;            // (a SHRINK panel is its minimum size in Godot: a long text wraps at 330 px. Never
                                                //  the width measured here: Hindi and emojis count 0 in it until they are drawn)
            p.AddChild(l);
            col.AddChild(p);
            return row;
        }

        /// <summary>[sp-zones] Who said line `at` of `msgs` (another player's: the friend, or the group's line's sender id;
        /// "" for this phone's own line or one that names nobody).</summary>
        string SenderOf(List<object> msgs, int at)
        {
            if (at < 0 || at >= msgs.Count || !(msgs[at] is List<object> m) || m.Count < 3 || GV.Truthy(m[1]))
                return "";
            if (!IsGroup())
                return id;
            return m.Count >= 5 ? GV.Str(m[4]) : "";
        }

        /// <summary>
        /// [sp-zones] REPORT `pid` from this chat (new in Unity, OWNER CHANGE 15 Dec): the REPORT sheet over the chat
        /// (ReportHooks.Open), "chat" with their lines in this conversation up to line `upTo` of `msgs` (the lines the
        /// rows were made of; null: the conversation now, all of it), oldest first, and the time of the last one; the
        /// sheet sends the newest ReportRules.LINES_MAX.
        /// </summary>
        public ReportSheet Report(string pid, string name, List<object> msgs = null, int upTo = -1)
        {
            if (msgs == null)
                msgs = IsGroup() ? Link.GroupMessages(GV.Str(Link.Group.Get("gid", ""))) : Link.Messages(id);
            var t = new ReportTarget { Id = pid ?? "", Name = name ?? "", Ctx = ReportRules.CTX_CHAT };
            int last = upTo >= 0 ? Math.Min(upTo, msgs.Count - 1) : msgs.Count - 1;
            for (int i = 0; i <= last; i++)
            {
                if (SenderOf(msgs, i) != t.Id)
                    continue;
                var m = (List<object>)msgs[i];
                t.Lines.Add(GV.Str(IsGroup() ? m[3] : m[2]));
                t.CtxT = GV.Int(m[0]) * 1000;
            }
            UiKit.Play("ui_click", -4.0);
            return ReportHooks.Open(t, s.Dialogs.Modal);
        }

        /// <summary>[sp-zones] The chat's own back (its X, a tap beside it, Android back): an open REPORT sheet closes
        /// first (ReportHooks.Back), else GoBack.</summary>
        void Back()
        {
            if (!ReportHooks.Back())
                GoBack();
        }

        /// <summary>time_text: a message's time as the chat shows it: "TODAY 17:16", "YESTERDAY 09:05" or "12/11 17:16" (local
        /// time: `tzS` seconds east of UTC). Any number, as Godot's Time.get_datetime_dict_from_unix_time takes it (a
        /// chat.json can hold any ts): the time of day is posmod(v, 86400), the day floor(v / 86400.0), its date the
        /// proleptic Gregorian calendar's (days_from_civil's inverse, H. Hinnant: Godot counts the years one by one).</summary>
        public static string TimeText(long ts, long now, long tzS)
        {
            long v = ts + tzS;
            long clock = (v % 86400 + 86400) % 86400;
            string hm = GStr.Format("%02d:%02d", clock / 3600, clock / 60 % 60);
            long day = (long)Math.Floor(v / 86400.0);
            long today = (long)Math.Floor((now + tzS) / 86400.0);
            if (day == today)
                return "TODAY " + hm;
            if (day == today - 1)
                return "YESTERDAY " + hm;
            long z = day + 719468;                          // the days since 0000-03-01
            long era = (z >= 0 ? z : z - 146096) / 146097;
            long doe = z - era * 146097;                    // [0, 146096]
            long yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
            long doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
            long mp = (5 * doy + 2) / 153;                  // March is 0
            long dayOfMonth = doy - (153 * mp + 2) / 5 + 1;
            long month = mp < 10 ? mp + 3 : mp - 9;
            return GStr.Format("%02d/%02d %s", dayOfMonth, month, hm);
        }

        /// <summary>lobby.chat_ticker_friend: the friend whose chat comes first (unread first, then the latest message; not a
        /// blocked one), "" none.</summary>
        public static string TickerFriend(GameState game, ISocialLink link)
        {
            string best = "";
            long bestTs = -1;
            if (!(game.Profile.Get("friends") is GDict friends))
                return best;
            foreach (var kv in friends)
            {
                string f = kv.Key;
                if (game.IsBlocked(f))
                    continue;
                List<object> msgs = link.Messages(f);
                long ts = msgs.Count > 0 && msgs[msgs.Count - 1] is List<object> last && last.Count > 0 ? GV.Int(last[0]) : -1;
                if (link.Unread(f) > 0)
                    ts += 1L << 40;
                if (ts > bestTs || best == "")
                {
                    best = f;
                    bestTs = ts;
                }
            }
            return best;
        }

        /// <summary>send: SEND through the relay, encrypted to the friend (or the group); why not, if not.</summary>
        public void Send()
        {
            if (!IsOpen)
                return;
            string why = IsGroup() ? Link.SendGroupChat(field.Text) : Link.SendFriendChat(id, field.Text);
            if (why == "")
            {
                field.Text = "";
                note.text = "SENT, ENCRYPTED.";
                note.style.color = UiTheme.DEFAULT_FONT_COLOR;   // (remove_theme_color_override: a Label's own colour)
                Refresh();
            }
            else
            {
                note.text = why == "EMPTY" && !string.IsNullOrWhiteSpace(field.Text) ? ONLY_LETTERS
                    : REASONS.TryGetValue(why, out string r) ? r : why;
                note.style.color = UiKit.TEXT;
            }
        }

        /// <summary>The text field (tests).</summary>
        public UiLineEdit Field => IsOpen ? field : null;

        /// <summary>go_back: X and back: to the FRIENDS tab or the player card it was opened from. [sp-zones] The card as it
        /// was: a HISTORY row's card still names that match (SocialProfile.CardBack carries its time).</summary>
        public void GoBack()
        {
            if (backTo == "friends")
                s.Friends.Open("friends", true);
            else if (SocialProfile.ReadCardBack(backTo, out string tab, out long matchT))
                s.Profile.OpenPlayer(id, tab, matchT);
            else
                s.Dialogs.CloseModal();
        }

        /// <summary>process: the open chat is checked twice a second (refresh), slides in, keeps to the end of the
        /// conversation after a refill; a closed chat lets go of its links.</summary>
        public void Process(double delta)
        {
            if (window == null)
                return;
            if (!Alive(window))
            {
                Unlisten();
                return;
            }
            if (slideT >= 0.0 && frame != null)
            {
                slideT += delta;
                float k = Mathf.Clamp01((float)(slideT / SLIDE_S));
                float eased = 1f - (1f - k) * (1f - k) * (1f - k);
                frame.style.translate = new Translate(-SLIDE_PX * (1f - eased), 0f);
                if (frame.parent != null)
                    frame.parent.style.opacity = Mathf.Clamp01((float)(slideT / FADE_S));
                if (k >= 1f && slideT >= FADE_S)
                    slideT = -1.0;
            }
            if (scrollEndDue > 0 && scroll != null)
            {
                scrollEndDue--;
                if (scrollEndDue == 0)
                    scroll.ScrollVertical = 1e9f;
            }
            t -= delta;
            if (t <= 0.0)
            {
                t = 0.5;
                Refresh();
            }
        }
    }
}
