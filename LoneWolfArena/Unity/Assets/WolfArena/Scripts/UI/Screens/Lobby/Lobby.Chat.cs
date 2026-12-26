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
        /// <summary>The chat strip's one-line ticker ("ChatTicker": the newest message, or how to start a chat).</summary>
        public Label ChatTicker { get; private set; }

        /// <summary>The small coloured word before it ("ChatTag": whose chat it is; hidden with no friend).</summary>
        public Label ChatTag { get; private set; }

        VisualElement chatClip, chatRow;        // the strip's room for the two, and the row of them that slides in it
        double chatSlide = -1.0;                // how long ago a new line came (s; -1: it stands)

        /// <summary>_add_btn: ADD on the right edge ("AddFriendButton").</summary>
        public UiButton AddButton { get; private set; }

        /// <summary>The strip's width now (chat_strip_width when last refreshed).</summary>
        public float ChatStripW => chatW;

        UiButton chatButton;                    // ChatStrip as the button it is
        float chatW = LobbyChatRules.CHAT_W;
        double chatT;                           // _chat_t: 0, so the first frame refreshes it
        string chatShown;                       // _chat_shown: the ticker's text (null: nothing yet) ...
        string chatTagged = "";                 // ... the word before it ...
        long chatBadge = -1;                    // ... and the badge's count it was drawn with
        readonly Vector2[] chatTail = new Vector2[3];

        // ---------------------------------------------------------------- the chat strip (lobby.gd _build_chat_strip)

        /// <summary>
        /// _build_chat_strip: "The chat strip above the bottom bar (the reference's chat icons and one-line ticker): a
        /// speech bubble button (ChatButton) and the newest friend message [...] (ChatTicker [...]); a tap opens the chat panel
        /// with that friend [...]." ChatStrip: bottom left, 12 px in, a full TOUCH_MIN touch target
        /// 8 px over the bottom bar, CHAT_W wide (chat_strip_width); the ticker semi 17 in TEXT with a 3 px outline,
        /// cut with "..." at its end, from x 62 to 4 px short of the strip's end, centred down it. Not as Godot's, whose line is
        /// "[FRIEND] NAME: text": whose chat it is stands before it as a small word in teal (ROOM in marigold: ChatTag), and a
        /// new line comes in from the right (SlideTheLine; not with the phone's animations off).
        /// </summary>
        void BuildChatStrip(VisualElement root)
        {
            chatButton = DrawnButton("ChatStrip", DrawChatStrip);
            float bottom = -LobbyChatRules.LEFT - UiKit.TOUCH_MIN - LobbyChatRules.BAR_GAP;
            UiKit.Anchor(chatButton, 0f, 1f, 0f, 1f, LobbyChatRules.LEFT, bottom - UiKit.TOUCH_MIN,
                LobbyChatRules.LEFT + LobbyChatRules.CHAT_W, bottom);
            chatClip = new VisualElement { name = "ChatLine", pickingMode = PickingMode.Ignore };
            Place(chatClip, LobbyChatRules.TICKER_X, 0f, LobbyChatRules.CHAT_W - LobbyChatRules.TICKER_TRIM, UiKit.TOUCH_MIN);
            chatClip.style.overflow = Overflow.Hidden;
            chatRow = new VisualElement { name = "ChatRow", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(chatRow);
            chatRow.style.flexDirection = FlexDirection.Row;
            chatRow.style.paddingLeft = 2f;         // (the outline's left edge)
            chatClip.Add(chatRow);
            ChatTag = UiKit.Ellipsis(UiKit.Label("", LobbyChatRules.TAG_SIZE, UiKit.TEXT, "heavy"));
            ChatTag.name = "ChatTag";
            ChatTag.style.flexShrink = 0f;
            ChatTag.style.maxWidth = LobbyChatRules.TAG_MAX;
            ChatTag.style.marginRight = LobbyChatRules.TAG_GAP;
            var ticker = UiKit.Ellipsis(UiKit.Label("", 17, UiKit.TEXT, "semi"));
            ticker.name = "ChatTicker";
            ticker.style.flexGrow = 1f;
            ticker.style.flexBasis = 0f;
            foreach (Label l in new[] { ChatTag, ticker })
            {
                UiKit.Outlined(l, 3, new Color(0f, 0f, 0f, 0.6f));
                l.style.unityTextAlign = TextAnchor.MiddleLeft;
                l.style.height = UiKit.TOUCH_MIN;
                l.pickingMode = PickingMode.Ignore;
                chatRow.Add(l);
            }
            chatButton.Add(chatClip);
            chatButton.Pressed += OnChatStrip;
            root.Add(chatButton);
            ChatStrip = chatButton;
            ChatTicker = ticker;
            chatW = LobbyChatRules.CHAT_W;
            RefreshChatStrip();
        }

        /// <summary>The strip's draw: the icon square (dark, the accent while held) with its thin frame, our speech bubble
        /// (a box with a tail and three dots), the divider before the ticker and the unread badge (NetChat.unread_total()
        /// + _group_unread(): a red dot with the count, 9 at most).</summary>
        void DrawChatStrip(ICanvas2D ci, UiButton b)
        {
            bool hot = b.IsPressed();
            Vector2 size = ci.Size;
            var r = new Rect(0f, (size.y - LobbyChatRules.ICON_H) * 0.5f, LobbyChatRules.ICON_W, LobbyChatRules.ICON_H);
            Color a = UiKit.ACCENT;
            ci.DrawRect(r, hot ? new Color(a.r, a.g, a.b, 0.35f) : UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            ci.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.22f), false, 1f);
            // our speech bubble: a rounded box with a tail and three dots
            var bubble = new Rect(r.position + new Vector2(11f, 9f), new Vector2(30f, 21f));
            ci.DrawRect(bubble, UiKit.TEXT);
            chatTail[0] = bubble.position + new Vector2(6f, bubble.height);
            chatTail[1] = bubble.position + new Vector2(15f, bubble.height);
            chatTail[2] = bubble.position + new Vector2(5f, bubble.height + 8f);
            ci.DrawColoredPolygon(chatTail, UiKit.TEXT);
            for (int i = 0; i < 3; i++)
                ci.DrawCircle(bubble.position + new Vector2(8f + i * 7f, bubble.height * 0.5f), 2.2f, UiKit.INK);
            ci.DrawRect(new Rect(58f, size.y * 0.5f - 12f, 2f, 24f), UiColor.WithAlpha(UiKit.LINE, 0.5f));
            long n = ChatUnread();
            if (n > 0)
            {
                ci.DrawCircle(r.position + new Vector2(48f, 4f), 9f, UiKit.DOT);
                // str(mini(n, 9)): an int's text ("3"; GStr.Num would write a float's "3.0")
                ci.DrawString("bold", r.position + new Vector2(39f, 9f), GStr.Format("%d", LobbyChatRules.Badge(n)),
                    HAlign.Center, 18f, 13, UiKit.TEXT);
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
        /// strip's width follows chat_strip_width()." The newest message of chat_ticker_friend() (his name before it, "YOU:" in
        /// one this player sent); in a team or a custom room its newest line or how to start one; BRING A FRIEND with no friend
        /// yet; the strip redrawn when the unread count changed.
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
                chatClip.style.width = w - LobbyChatRules.TICKER_TRIM;
            }
            SocialLobby s = SocialHooks.Current;
            ISocialLink link = s?.Link;
            GameState game = s?.Game ?? Game;
            string text = LobbyChatRules.NO_FRIEND, tag = "";
            string who = SocialHooks.ChatTickerFriend();
            if (who.Length != 0 && link != null && game != null)
            {
                tag = LobbyChatRules.FRIENDS;
                text = LobbyChatRules.FIRST_LINE;
                List<object> msgs = link.Messages(who);
                if (msgs.Count > 0 && msgs[msgs.Count - 1] is List<object> m && m.Count > 2)
                {
                    tag = FriendName(game, who);
                    text = LobbyChatRules.FriendLine(GV.Truthy(m[1]), NetChat.FirstWords(SocialChat.InOneLine(GV.Str(m[2])), LobbyChatRules.FIRST_WORDS));
                }
            }
            if (link != null && link.InGroup())
            {
                // In a team (or a custom room): its newest line, or how to start one.
                List<object> gm = link.GroupMessages(GV.Str(link.Group.Get("gid", "")));
                tag = s.Chat.GroupTitle();
                text = LobbyChatRules.GroupInvite(tag);
                if (gm.Count > 0 && gm[gm.Count - 1] is List<object> g && g.Count > 3)
                    text = LobbyChatRules.GroupLine(GV.Str(g[2]), NetChat.FirstWords(GV.Str(g[3]), LobbyChatRules.FIRST_WORDS));
            }
            long n = ChatUnread();
            bool same = string.Equals(text, chatShown, StringComparison.Ordinal) && string.Equals(tag, chatTagged, StringComparison.Ordinal);
            if (same && n == chatBadge)
                return;
            chatBadge = n;
            RedrawOf(chatButton);
            if (same)
                return;
            if (chatShown != null && !CalmMotion.Calm)
            {
                chatSlide = 0.0;                    // (not the first one: the lobby comes with it)
                SlideTheLine();
            }
            chatShown = text;
            chatTagged = tag;
            ChatTicker.text = text;
            ChatTag.text = tag;
            ChatTag.style.color = string.Equals(tag, "ROOM", StringComparison.Ordinal) ? UiKit.TEXT : UiKit.TEXT;
            UiLayout.SetVisible(ChatTag, tag.Length != 0);
        }

        void SlideTheLine() =>
            chatRow.style.translate = new Translate(LobbyChatRules.SlideX(chatSlide, chatW - LobbyChatRules.TICKER_TRIM), 0f);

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
        /// place is free (add_shown)." 70 x 70 from the right edge's middle.
        /// </summary>
        void BuildAddButton(VisualElement root)
        {
            dock = new UiPanel { name = "FriendDock", pickingMode = PickingMode.Ignore };
            dock.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.78f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.22f), 0f,
                new[] { "tl", "bl" }));
            root.Add(dock);
            dockLine = new UiColorRect { name = "FriendDockLine", Color = UiColor.WithAlpha(UiKit.LINE, 0.14f), pickingMode = PickingMode.Ignore };
            root.Add(dockLine);
            UiKit.Anchor(dockLine, 1f, 0.5f, 1f, 0.5f, 10f - LobbyChatRules.DOCK_W, LobbyChatRules.ADD_BOTTOM - 0.5f, -10f, LobbyChatRules.ADD_BOTTOM + 0.5f);
            FitDock(true, false);
            AddButton = DrawnButton("AddFriendButton", DrawAddButton);
            UiKit.Anchor(AddButton, 1f, 0.5f, 1f, 0.5f, LobbyChatRules.ADD_LEFT, LobbyChatRules.ADD_TOP, LobbyChatRules.ADD_RIGHT,
                LobbyChatRules.ADD_BOTTOM);
            AddButton.Pressed += OnAdd;
            root.Add(AddButton);
        }

        // the plate behind ADD and the social panel's arrow (not in Godot): as high as what stands on it, and on to the screen's edge
        // beside a camera cutout
        const float DOCK_ON = 120f;
        UiPanel dock;
        UiColorRect dockLine;
        int dockHalves = -1;

        void FitDock(bool add, bool arrow)
        {
            int now = (add ? 1 : 0) + (arrow ? 2 : 0);
            if (now == dockHalves)
                return;
            dockHalves = now;
            UiLayout.SetVisible(dock, now != 0);
            UiLayout.SetVisible(dockLine, now == 3);
            UiKit.Anchor(dock, 1f, 0.5f, 1f, 0.5f, -LobbyChatRules.DOCK_W, add ? LobbyChatRules.DOCK_TOP : LobbyChatRules.ADD_BOTTOM, DOCK_ON,
                LobbyChatRules.ADD_BOTTOM + (arrow ? LobbyChatRules.DOCK_HALF : 0f));
        }

        /// <summary>ADD's draw: the v_friend_add glyph over "ADD", white, the accent while held.</summary>
        void DrawAddButton(ICanvas2D ci, UiButton b)
        {
            Color col = b.IsPressed() ? UiKit.ACCENT : UiKit.TEXT;
            Vector2 size = ci.Size;
            HudDraw.Icon(ci, HudDraw.Tex("v_friend_add"), new Vector2(size.x * 0.5f, LobbyChatRules.ADD_ICON_Y),
                new Vector2(LobbyChatRules.ADD_ICON, LobbyChatRules.ADD_ICON), col);
            var at = new Vector2(0f, LobbyChatRules.ADD_CAPTION_Y);
            ci.DrawStringOutline("heavy", at, LobbyChatRules.ADD_CAPTION, HAlign.Center, size.x, LobbyChatRules.ADD_CAPTION_SIZE,
                LobbyChatRules.ADD_CAPTION_OUTLINE, UiColor.WithAlpha(UiKit.GLASS, 0.6f));
            ci.DrawString("heavy", at, LobbyChatRules.ADD_CAPTION, HAlign.Center, size.x, LobbyChatRules.ADD_CAPTION_SIZE, col);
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
            if (chatSlide >= 0.0)
            {
                chatSlide += Math.Min(delta, 0.05);         // (a long frame is not the whole way)
                SlideTheLine();
                if (chatSlide >= LobbyChatRules.SLIDE_S)
                    chatSlide = -1.0;
            }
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
