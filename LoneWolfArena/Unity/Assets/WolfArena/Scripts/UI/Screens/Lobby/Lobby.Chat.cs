// sp-lineup lane: lobby.gd's chat strip and ADD on the lobby (_build_chat_strip, chat_ticker_friend, chat_strip_width,
// _refresh_chat_strip, _group_unread, _build_add_button, _on_add, add_route, add_invites, add_shown and _process's
// parts). The chats and the group are the social screens' (SocialHooks.Current: its link's NetChat and Cloud.group, the
// pages a tap opens: the TEAM / ROOM chat, a friend's chat, the social panel, the TEAM panel); FRIENDS is the lobby's
// _open_friends. Offline the strip shows the messages the phone keeps and a tap opens the same pages, as Godot's; nothing
// here sends anything. The sizes, lines and choices are LobbyChatRules' (Core.Rules).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed partial class Lobby
    {
        /// <summary>The chat strip's one-line ticker ("ChatTicker": the newest message; "" while there is none).</summary>
        public Label ChatTicker { get; private set; }

        /// <summary>_add_btn: ADD on the right edge ("AddFriendButton").</summary>
        public UiButton AddButton { get; private set; }

        /// <summary>The strip's width now (chat_strip_width when last refreshed).</summary>
        public float ChatStripW => chatW;

        UiButton chatButton;                    // ChatStrip as the button it is
        float chatW = LobbyChatRules.CHAT_W;
        double chatT;                           // _chat_t: 0, so the first frame refreshes it
        string chatShown;                       // _chat_shown: the ticker's text (null: nothing yet) ...
        long chatBadge = -1;                    // ... and the badge's count it was drawn with
        readonly Vector2[] chatTail = new Vector2[3];

        // ---------------------------------------------------------------- the chat strip (lobby.gd _build_chat_strip)

        /// <summary>
        /// _build_chat_strip: "The chat strip above the bottom bar (the reference's chat icons and one-line ticker): a
        /// speech bubble button (ChatButton) and the newest friend message [...] (ChatTicker [...]); a tap opens the chat panel
        /// with that friend [...]." ChatStrip: bottom left, a full TOUCH_MIN high, LobbyChatRules.FOOT over the screen's foot, CHAT_W wide
        /// (chat_strip_width); the ticker semi 17 in TEXT, cut with "..." at its end, from TICKER_X on. Not as Godot's, whose line asked
        /// for a friend while there was none: then only the sign stands there.
        /// </summary>
        void BuildChatStrip(VisualElement root)
        {
            chatButton = DrawnButton("ChatStrip", DrawChatStrip);
            UiKit.Anchor(chatButton, 0f, 1f, 0f, 1f, LobbyChatRules.LEFT, -LobbyChatRules.FOOT - UiKit.TOUCH_MIN,
                LobbyChatRules.LEFT + LobbyChatRules.CHAT_W, -LobbyChatRules.FOOT);
            ChatTicker = UiKit.Ellipsis(UiKit.Label("", 17, UiKit.TEXT, "semi"));
            ChatTicker.name = "ChatTicker";
            ChatTicker.style.unityTextAlign = TextAnchor.MiddleLeft;
            ChatTicker.pickingMode = PickingMode.Ignore;
            Place(ChatTicker, LobbyChatRules.TICKER_X, 0f, LobbyChatRules.CHAT_W - LobbyChatRules.TICKER_TRIM, UiKit.TOUCH_MIN);
            chatButton.Add(ChatTicker);
            chatButton.Pressed += OnChatStrip;
            root.Add(chatButton);
            ChatStrip = chatButton;
            chatW = LobbyChatRules.CHAT_W;
            RefreshChatStrip();
        }

        /// <summary>The strip's draw: a thin dark ground that fades out to the right, our speech bubble (a box with a tail and three dots; the
        /// accent while held), a yellow line before the ticker while there is one, and the unread badge (NetChat.unread_total() +
        /// _group_unread(): a red dot with the count, 9 at most).</summary>
        void DrawChatStrip(ICanvas2D ci, UiButton b)
        {
            Vector2 size = ci.Size;
            bool line = !string.IsNullOrEmpty(chatShown);
            var r = new Rect(0f, (size.y - LobbyChatRules.ICON_H) * 0.5f, line ? size.x : LobbyChatRules.TICKER_X, LobbyChatRules.ICON_H);
            signPts[0] = r.position;
            signPts[1] = new Vector2(r.xMax, r.y);
            signPts[2] = new Vector2(r.xMax, r.yMax);
            signPts[3] = new Vector2(r.x, r.yMax);
            signCols[0] = signCols[3] = new Color(0f, 0f, 0f, 0.55f);
            signCols[1] = signCols[2] = new Color(0f, 0f, 0f, 0f);
            ci.DrawPolygon(signPts, signCols);
            // our speech bubble: a box with a tail and three dots
            Color sign = b.IsPressed() ? UiKit.ACCENT : UiKit.TEXT;
            var bubble = new Rect(r.position + new Vector2(10f, 6f), new Vector2(29f, 19f));
            ci.DrawRect(bubble, sign);
            chatTail[0] = bubble.position + new Vector2(6f, bubble.height);
            chatTail[1] = bubble.position + new Vector2(15f, bubble.height);
            chatTail[2] = bubble.position + new Vector2(5f, bubble.height + 7f);
            ci.DrawColoredPolygon(chatTail, sign);
            for (int i = 0; i < 3; i++)
                ci.DrawCircle(bubble.position + new Vector2(7.5f + i * 7f, bubble.height * 0.5f), 2f, UiKit.INK);
            if (line)
                ci.DrawRect(new Rect(LobbyChatRules.TICKER_X - 11f, size.y * 0.5f - 12f, 2.5f, 24f), UiKit.GOLD);
            long n = ChatUnread();
            if (n > 0)
            {
                Vector2 at = bubble.position + new Vector2(bubble.width + 3f, 0f);
                ci.DrawCircle(at, 9f, UiKit.DANGER_FILL);
                // str(mini(n, 9)): an int's text ("3"; GStr.Num would write a float's "3.0")
                ci.DrawString("bold", at + new Vector2(-9f, 5f), GStr.Format("%d", LobbyChatRules.Badge(n)),
                    HAlign.Center, 18f, 13, Color.white);
            }
        }

        /// <summary>The strip's drawing on `ci` (what its canvas draws; tests read it from a recording canvas).</summary>
        public void PaintChatStrip(ICanvas2D ci)
        {
            if (chatButton != null)
                DrawChatStrip(ci, chatButton);
        }

        /// <summary>The strip's tap: ui_click, then "in a team (or a room): its chat first, as the reference's"
        /// (LobbyNet.open_group), else, with nobody to chat with yet, what ADD does (not as Godot's: its FRIENDS page is empty
        /// then), else the chat with chat_ticker_friend().</summary>
        void OnChatStrip()
        {
            UiKit.Play("ui_click", -4.0);
            string who = SocialHooks.ChatTickerFriend();
            ISocialLink link = SocialHooks.Current?.Link;
            if (link != null && link.InGroup())
                SocialHooks.OpenGroupChat();
            else if (who.Length == 0)
                BringAFriend();
            else
                SocialHooks.OpenChat(who, FriendName(SocialHooks.Current?.Game ?? Game, who), "");
        }

        static string FriendName(GameState game, string id) =>
            game != null && game.Profile.Get("friends") is GDict friends && friends.Get(id) is GDict f ? GV.Str(f.Get("name", "")) : "";

        /// <summary>
        /// chat_strip_width: CHAT_W alone; in the line-up the strip ends short of the hero's plate and the voice pill under
        /// his feet (LobbyChatRules.StripWidth: the plate as wide as its name in the row, the pill, the canvas, a left
        /// camera cutout).
        /// </summary>
        public float ChatStripWidth()
        {
            bool members = Lineup != null && Lineup.MemberCount > 0;
            if (!members)
                return LobbyChatRules.CHAT_W;
            float plateW = HeroPlate != null ? HeroPlate.FitSize(true).x : LineupRules.ROW_HERO.x;
            Vector2 vs = layout.size;
            if (float.IsNaN(vs.x) || vs.x <= 0f)
                vs = Viewport;                  // (not laid out yet: the canvas the lobby was built for)
            return LobbyChatRules.StripWidth(true, plateW, VoiceButtons.PILL.x, vs.x, UiKit.SafeMargins(this).x);
        }

        /// <summary>
        /// _refresh_chat_strip: "The ticker follows the newest friend message (checked twice a second from _process), the
        /// strip's width follows chat_strip_width()." The newest message of chat_ticker_friend() ("[FRIEND] NAME: text", "YOU" in
        /// one this player sent); in a team or a custom room its newest line; nothing while nobody has said anything; the strip redrawn
        /// when the line came or went or the unread count changed.
        /// </summary>
        public void RefreshChatStrip()
        {
            if (chatButton == null || ChatTicker == null)
                return;
            float w = ChatStripWidth();
            if (!Mathf.Approximately(chatW, w))
            {
                chatW = w;
                chatButton.style.width = w;
                ChatTicker.style.width = w - LobbyChatRules.TICKER_TRIM;
            }
            SocialLobby s = SocialHooks.Current;
            ISocialLink link = s?.Link;
            GameState game = s?.Game ?? Game;
            string text = "";
            string who = SocialHooks.ChatTickerFriend();
            if (link != null && link.InGroup())
            {
                List<object> gm = link.GroupMessages(GV.Str(link.Group.Get("gid", "")));
                if (gm.Count > 0 && gm[gm.Count - 1] is List<object> g && g.Count > 3)
                    text = LobbyChatRules.GroupLine(s.Chat.GroupTitle(), GV.Str(g[2]), NetChat.FirstWords(GV.Str(g[3]), LobbyChatRules.FIRST_WORDS));
            }
            else if (who.Length != 0 && link != null && game != null)
            {
                List<object> msgs = link.Messages(who);
                if (msgs.Count > 0 && msgs[msgs.Count - 1] is List<object> m && m.Count > 2)
                    text = LobbyChatRules.FriendLine(GV.Truthy(m[1]), FriendName(game, who),
                        NetChat.FirstWords(SocialChat.InOneLine(GV.Str(m[2])), LobbyChatRules.FIRST_WORDS));
            }
            long n = ChatUnread();
            bool same = string.Equals(text, chatShown, StringComparison.Ordinal);
            if (same && n == chatBadge)
                return;
            chatBadge = n;
            RedrawOf(chatButton);
            if (same)
                return;
            chatShown = text;
            ChatTicker.text = text;
        }

        /// <summary>NetChat.unread_total() + _group_unread(): "The TEAM / ROOM chat's unread lines (0 out of a group)" (0
        /// without the social screens).</summary>
        long ChatUnread()
        {
            ISocialLink link = SocialHooks.Current?.Link;
            if (link == null)
                return 0;
            long n = link.UnreadTotal();
            if (link.InGroup())
                n += link.GroupUnread(GV.Str(link.Group.Get("gid", "")));
            return n;
        }

        // ---------------------------------------------------------------- ADD (lobby.gd _build_add_button)

        /// <summary>
        /// _build_add_button: "ADD (right side, as the reference's add button): a person with a plus over its caption.
        /// Alone it opens FRIENDS on PLAYERS, where every player can be added; in a group it fills the line-up's free place
        /// (add_route: the leader's invite list, a member's TEAM panel with the code to share), and it shows only while a
        /// place is free (add_shown)." Over the social panel's arrow, on one ground with it (LobbyPlaces).
        /// </summary>
        void BuildAddButton(VisualElement root)
        {
            dock = new Canvas2D { name = "FriendDock", pickingMode = PickingMode.Ignore };
            dock.Draw += DrawDock;
            UiKit.Anchor(dock, 1f, 0.5f, 1f, 0.5f, -LobbyPlaces.R_DOCK - LobbyPlaces.DOCK_W, LobbyPlaces.M_DOCK, -LobbyPlaces.R_DOCK,
                LobbyPlaces.M_DOCK + LobbyPlaces.ADD_H + LobbyPlaces.ARROW_H);
            root.Add(dock);
            FitDock(true, false);
            AddButton = DrawnButton("AddFriendButton", DrawAddButton);
            UiKit.Anchor(AddButton, 1f, 0.5f, 1f, 0.5f, -LobbyPlaces.R_DOCK - LobbyPlaces.DOCK_W, LobbyPlaces.M_DOCK, -LobbyPlaces.R_DOCK,
                LobbyPlaces.M_DOCK + LobbyPlaces.ADD_H);
            AddButton.Pressed += OnAdd;
            root.Add(AddButton);
        }

        // the ground behind ADD and the social panel's arrow: each its own part, there while its button is
        Canvas2D dock;
        int dockParts = -1;

        void FitDock(bool add, bool arrow)
        {
            int now = (add ? 1 : 0) + (arrow ? 2 : 0);
            if (now == dockParts)
                return;
            dockParts = now;
            UiLayout.SetVisible(dock, now != 0);
            dock.QueueRedraw();
        }

        void DrawDock(ICanvas2D ci)
        {
            float w = ci.Size.x, y = LobbyPlaces.ADD_H, h = ci.Size.y;
            if ((dockParts & 1) != 0)
                ci.DrawRect(new Rect(0f, 0f, w, y), new Color(0f, 0f, 0f, 0.4f));
            if ((dockParts & 2) == 0)
                return;
            signPts[0] = new Vector2(LobbyPlaces.ARROW_SLANT, y);
            signPts[1] = new Vector2(w, y);
            signPts[2] = new Vector2(w, h);
            signPts[3] = new Vector2(0f, h);
            ci.DrawColoredPolygon(signPts, new Color(0f, 0f, 0f, 0.75f));
        }

        /// <summary>ADD's draw: the v_friend_add glyph over "ADD", white, the accent while held.</summary>
        void DrawAddButton(ICanvas2D ci, UiButton b)
        {
            Color col = b.IsPressed() ? UiKit.ACCENT : UiKit.TEXT;
            float x = ci.Size.x * 0.5f;
            HudDraw.Icon(ci, HudDraw.Tex("v_friend_add"), new Vector2(x, LobbyChatRules.ADD_ICON_Y),
                new Vector2(LobbyChatRules.ADD_ICON, LobbyChatRules.ADD_ICON), col);
            HudDraw.Text(ci, LobbyChatRules.ADD_CAPTION, new Vector2(x, LobbyChatRules.ADD_CAPTION_Y), LobbyChatRules.ADD_CAPTION_SIZE, col, 1, 0, "bold");
        }

        /// <summary>ADD's drawing on `ci` (what its canvas draws; tests read it from a recording canvas).</summary>
        public void PaintAddButton(ICanvas2D ci)
        {
            if (AddButton != null)
                DrawAddButton(ci, AddButton);
        }

        /// <summary>_on_add: "ADD's tap: where add_route leads": the social panel's FRIENDS (social.open("friends")), the TEAM
        /// panel (team.open_panel()), or FRIENDS on PLAYERS (_open_friends("online")).</summary>
        void OnAdd()
        {
            UiKit.Play("ui_click", -4.0);
            BringAFriend();
        }

        void BringAFriend()
        {
            switch (AddRoute())
            {
                case LobbyChatRules.ROUTE_INVITE:
                    SocialHooks.OpenPanel("friends");
                    break;
                case LobbyChatRules.ROUTE_TEAM:
                    SocialHooks.OpenTeam();
                    break;
                default:
                    OpenFriends("online");
                    break;
            }
        }

        /// <summary>add_route(): "players", "invite" or "team" (LobbyChatRules.AddRoute) for the group as the social screens
        /// have it now (Cloud's in_group, in_room, is_group_leader; the social panel's arrow shown).</summary>
        public string AddRoute()
        {
            SocialLobby s = SocialHooks.Current;
            ISocialLink link = s?.Link;
            if (link == null)
                return LobbyChatRules.ROUTE_PLAYERS;
            UiButton arrow = s.Panel.Arrow;
            return LobbyChatRules.AddRoute(link.InGroup(), link.InRoom(), arrow != null && UiLayout.IsVisible(arrow), link.IsGroupLeader());
        }

        /// <summary>add_invites(): "Whether ADD invites into the group (add_route "invite": this player leads it)."</summary>
        public bool AddInvites() => string.Equals(AddRoute(), LobbyChatRules.ROUTE_INVITE, StringComparison.Ordinal);

        // ---------------------------------------------------------------- every frame

        /// <summary>
        /// _process's parts: the strip refreshed twice a second (_chat_t), ADD shown as add_shown has it: no TEAM box open
        /// over its place, and in a group (not a room) only while a place is free (LobbyTeam.players() under
        /// Cloud.GROUP_MAX). Allocates nothing but the ticker's line twice a second. (Process calls it; public for the tests'
        /// frame.)
        /// </summary>
        public void ProcessChat(double delta)
        {
            chatT -= delta;
            if (chatT <= 0.0)
            {
                chatT = LobbyChatRules.REFRESH_S;
                RefreshChatStrip();
            }
            if (AddButton == null)
                return;
            SocialLobby s = SocialHooks.Current;
            ISocialLink link = s?.Link;
            bool grouped = link != null && link.InGroup();
            bool room = link != null && link.InRoom();
            int players = s != null ? s.Team.Players() : 0;
            bool shown = LobbyChatRules.AddShown(Dialogs.SizeBox != null, grouped, room, players, link != null ? link.GroupMax : 0);
            if (UiLayout.IsVisible(AddButton) != shown)
                UiLayout.SetVisible(AddButton, shown);
            if (s != null)
                s.Panel.Covered = Dialogs.SizeBox != null;
            FitDock(shown, s?.Panel.Arrow != null && UiLayout.IsVisible(s.Panel.Arrow));
        }
    }
}
