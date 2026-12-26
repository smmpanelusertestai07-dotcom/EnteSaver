// The chat box on a CUSTOM ROOM's page, ported from scripts/room_page.gd (_chat_box, fill_chat, ChatFeed.refill, _draw_bubble): under the
// INFO panel the room chat's last lines ("[HOST]" in orange before the host's, told by the sender's id and never by the name; the name in
// yellow, the text in white) and TAP TO REPLY, which opens the ROOM chat in the page's place (SocialChat; its X leads back to the page).
// The chat's lines and how many of them were not read yet are the lobby's social screens' (RoomsEnv.Social; without a lobby the box is
// empty). What a player wrote, and their name, is shown letter by letter: nothing in it is markup.
// New in Unity (Tools/ported_from/gap_pages.txt): the count of the lines not read yet (UnreadBadge); no lines of a player this phone
// muted or blocked; and a box someone reads back in keeps its place: new lines come below, the old ones stay until it is at its end
// again, and no line comes or goes under a finger.
// Node names: RoomChatBox, RoomChatScroll, RoomChatLines, RoomChatLine, RoomChatNone, RoomChat (UnreadBadge).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        const int CHAT_LINES = 6;
        static readonly Color HOST_ORANGE = UiKit.TEXT;

        UiScroll cScroll;               // the box's parts (null: no room page is built)
        UiBox cLines;
        Label cNone;
        UiButton cReply;
        readonly List<object> cShown = new List<object>();      // the chat's entries that have a line in the box, oldest first
        ISocialLink cHeard;             // whose room chat the box listens to
        bool cFollow = true;            // the box stays at its last line
        double cEnd;                    // the scroll value its last line was put at

        /// <summary>room_page.gd _chat_box: the room chat's last lines and TAP TO REPLY.</summary>
        void ChatBox(VisualElement root)
        {
            VisualElement p = PagePanel("RoomChatBox", PANEL_BG);
            UiKit.Anchor(p, 0f, 0f, INFO_W, 0f, 8f, INFO_BOTTOM + 8f, -6f, PAGE_BOTTOM);
            root.Add(p);
            cScroll = new UiScroll { name = "RoomChatScroll" };
            UiKit.Anchor(cScroll, 0f, 0f, 1f, 1f, 12f, 8f, -8f, -60f);
            UiKit.StyleScroll(cScroll);
            cScroll.ScrollEnded += FillChat;            // (what came while a finger held the box)
            p.Add(cScroll);
            cLines = VBox(2);
            cLines.name = "RoomChatLines";
            UiLayout.SetSizeFlagsHorizontal(cLines, UiLayout.SIZE_EXPAND_FILL);
            cLines.RegisterCallback<GeometryChangedEvent>(_ => ChatLaidOut());
            cScroll.Add(cLines);
            UiKit.DragScroll(cScroll, cLines);
            cNone = UiKit.Label("NO MESSAGES YET", 17, UiKit.TEXT_DIM, "bold");
            cNone.name = "RoomChatNone";
            cLines.AddChild(cNone);
            cReply = DrawnButton("RoomChat", new Vector2(0f, UiKit.TOUCH_MIN), DrawReply, -4.0);
            UiKit.Anchor(cReply, 0f, 1f, 1f, 1f, 0f, -UiKit.TOUCH_MIN, 0f, 0f);
            cReply.Pressed += OpenRoomChat;
            p.Add(cReply);
            Label unread = SocialKit.SetBadge(cReply, 0);
            unread.style.left = StyleKeyword.Auto;
            unread.style.right = 14f;
            unread.style.top = 16f;
        }

        /// <summary>The page goes: its box with it.</summary>
        void ForgetChat()
        {
            cScroll = null;
            cLines = null;
            cNone = null;
            cReply = null;
            cShown.Clear();
            cFollow = true;
            cEnd = 0.0;
            HearChat(null);
        }

        /// <summary>Cloud.group_chat_changed: the box follows the chat of `chat` (null: of none).</summary>
        void HearChat(ISocialLink chat)
        {
            if (ReferenceEquals(cHeard, chat))
                return;
            if (cHeard != null)
                cHeard.GroupChatChanged -= FillChat;
            cHeard = chat;
            if (cHeard != null)
                cHeard.GroupChatChanged += FillChat;
        }

        /// <summary>room_page.gd fill_chat: the last CHAT_LINES lines (more while someone reads back: those on the box stay), the count
        /// of the ones not read yet. A line that stays is left alone; a player muted or blocked just now loses theirs.</summary>
        void FillChat()
        {
            if (cLines == null)
                return;
            ISocialLink chat = env.Social?.Invoke()?.Link;
            HearChat(hearing ? chat : null);
            if (cScroll.Dragging)
                return;
            string gid = chat != null && link.InRoom() ? GV.Str(chat.Group.Get("gid", "")) : "";
            List<object> all = gid != "" ? chat.GroupMessages(gid) : new List<object>();
            long unread = gid != "" ? chat.GroupUnread(gid) : 0, fresh = 0;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var e = all[i] as List<object>;
                bool theirs = e != null && !GV.Truthy(e[1]);
                bool away = e == null || e.Count < 4 || (theirs && e.Count > 4 && VoiceButtons.Voice.IsMuted(GV.Str(e[4])));
                if (theirs && unread-- > 0 && !away)
                    fresh++;
                if (away)
                    all.RemoveAt(i);
            }
            int first = Math.Max(all.Count - CHAT_LINES, 0);
            cFollow = !ReadingChat();
            for (int i = 0; !cFollow && i < cShown.Count; i++)
            {
                int at = all.IndexOf(cShown[i]);
                if (at < 0)
                    continue;
                first = Math.Min(first, at);
                break;
            }
            all.RemoveRange(0, first);
            for (int i = cShown.Count - 1; i >= 0; i--)
            {
                if (all.Contains(cShown[i]))
                    continue;
                cShown.RemoveAt(i);
                cLines.RemoveAt(i);
            }
            for (int i = 0; i < all.Count; i++)
            {
                if (i < cShown.Count && ReferenceEquals(cShown[i], all[i]))
                    continue;
                cShown.Insert(i, all[i]);
                cLines.Insert(i, ChatLine((List<object>)all[i]));
            }
            UiLayout.SetVisible(cNone, all.Count == 0);
            cLines.Sort();
            cReply.Disabled = gid == "";
            SocialKit.SetBadge(cReply, fresh);
        }

        /// <summary>Someone reads back in the box: it is neither at its end nor where its last line was put.</summary>
        bool ReadingChat()
        {
            UiScrollBar bar = cScroll.GetVScrollBar();
            return Math.Abs(bar.Value - cEnd) > 1.0 && bar.MaxValue - bar.Page - bar.Value > 4.0;
        }

        /// <summary>The lines have their heights: the last one in sight, unless someone reads back.</summary>
        void ChatLaidOut()
        {
            if (cScroll == null || !cFollow || cScroll.Dragging)
                return;
            cScroll.ScrollVertical = float.MaxValue;
            cEnd = cScroll.GetVScrollBar().Value;
        }

        /// <summary>One line: "[HOST]" when its sender is the room's host, the name, the text.</summary>
        Label ChatLine(List<object> e)
        {
            string host = link.GroupLeader();
            var l = UiKit.Label("", 17, UiKit.TEXT, "bold");
            l.name = "RoomChatLine";
            l.style.whiteSpace = WhiteSpace.Normal;
            l.enableRichText = true;
            l.text = (host != "" && e.Count > 4 && GV.Str(e[4]) == host ? Tinted("[HOST]", HOST_ORANGE) : "")
                + Tinted(GV.Str(e[2]) + ":", UiKit.ACCENT) + " " + Tinted(GV.Str(e[3]), UiKit.TEXT);
            return l;
        }

        /// <summary>`t` in the colour `c`, letter by letter (room_page.gd _bb): no tag in it counts, and no character that would start a
        /// line of its own, hide a part or turn the order around.</summary>
        static string Tinted(string t, Color c)
        {
            var b = new StringBuilder(t.Length);
            foreach (char ch in t)
            {
                UnicodeCategory k = char.GetUnicodeCategory(ch);
                b.Append(k == UnicodeCategory.Control || k == UnicodeCategory.Format || k == UnicodeCategory.LineSeparator
                    || k == UnicodeCategory.ParagraphSeparator ? ' ' : ch);
            }
            return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + Canvas2D.Escape(b.ToString()) + "</color>";
        }

        /// <summary>TAP TO REPLY: the ROOM chat in the page's place (LobbyNet.open_group); its X, a tap beside it and back lead here.</summary>
        void OpenRoomChat()
        {
            SocialLobby social = env.Social?.Invoke();
            if (social == null || !social.Link.InGroup())
                return;
            social.Chat.OpenGroup();
            social.Dialogs.OnBack = () =>
            {
                if (!ReportHooks.Back())
                    OpenPage("room");
            };
        }

        /// <summary>The reply bar: a thin line over it, a speech bubble, a yellow bar and its words.</summary>
        static void DrawReply(ICanvas2D ci, bool pressed)
        {
            Vector2 s = ci.Size;
            ci.DrawRect(new Rect(0f, 0f, s.x, 1f), UiColor.WithAlpha(UiKit.LINE, 0.13f));
            if (pressed)
                ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(UiKit.LINE, 0.08f));
            DrawBubble(ci, new Vector2(30f, s.y * 0.5f), UiKit.TEXT);
            ci.DrawRect(new Rect(56f, s.y * 0.5f - 12f, 3f, 24f), UiColor.WithAlpha(UiKit.LINE, 0.34f));
            HudDraw.Text(ci, "TAP TO REPLY", new Vector2((s.x + 60f) * 0.5f, s.y * 0.5f), 17, UiKit.TEXT_DIM, 1, 0, "bold");
        }

        static readonly Vector2[] bubbleTail = new Vector2[3];

        /// <summary>room_page.gd _draw_bubble: a small speech bubble, ours.</summary>
        static void DrawBubble(ICanvas2D ci, Vector2 c, Color col)
        {
            ci.DrawRect(new Rect(c.x - 13f, c.y - 10f, 26f, 17f), col, false, 2f);
            bubbleTail[0] = c + new Vector2(-6f, 7f);
            bubbleTail[1] = c + new Vector2(2f, 7f);
            bubbleTail[2] = c + new Vector2(-8f, 13f);
            ci.DrawColoredPolygon(bubbleTail, col);
            for (int i = 0; i < 3; i++)
                ci.DrawRect(new Rect(c.x - 7f + i * 6f, c.y - 3f, 3f, 3f), col);
        }
    }
}
