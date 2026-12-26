// The lobby's chat panel: an invitation to a custom room is a ticket (new in Unity: Tools/ported_from/lobby.txt). INVITE in a room
// sends a friend an ordinary line of text (RoomTexts.ShareRoom: the room's ID, the host's password with it); a friend's chat shows
// that line as a torn ticket on old cream: what it is for, the hall and how many are in when the list of rooms says it, and JOIN, which
// goes to that room as its ID typed under CUSTOM ROOM does. TOO LATE when the room is full or plays already, when it is not on the
// list and turned this phone away, and after TICKET_S. Only that very line is one: with a word more it stays the text it is. An older
// version shows the words. Where the lobby shows a message in one line (its chat line, its toast) an invitation is TICKET_LINE there.
// Node names: ChatTicket, TicketJoin.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class SocialChat
    {
        public const string TICKET_KIND = "CUSTOM ROOM", TICKET_JOIN = "JOIN", TICKET_LATE = "TOO LATE", TICKET_SENT = "SENT", TICKET_IN = "YOU ARE IN";

        /// <summary>An invitation in one line: its first sentence (the ID and the password stay in the chat).</summary>
        public const string TICKET_LINE = "JOIN MY CUSTOM ROOM!";

        /// <summary>How long an invitation holds (s): half an hour later nobody waits in that room any more.</summary>
        public const long TICKET_S = 30 * 60;

        const float TICKET_W = 372f, TICKET_H = 96f, TICKET_STUB = 132f, TICKET_NOTCH = 7f;
        static readonly float[] TORN = { 5f, 1f, 6f, 2f, 7f, 3f, 0f, 5f, 2f, 6f, 1f, 4f, 0f };     // its left edge, torn off a block
        static readonly Color TICKET_GREY = UiColor.WithAlpha(UiKit.GLASS, 0.84f);

        /// <summary>One ticket on the screen: its room, and what it says now.</summary>
        sealed class Ticket
        {
            public string Code, Pin, Says = "", In = "";
            public string Hall = "";              // "" until the list of rooms has said it
            public long Ts;
            public bool Mine;
            public Canvas2D Paper;
            public UiButton Join;
        }

        readonly List<Ticket> tickets = new List<Ticket>();
        static readonly HashSet<string> turnedAway = new HashSet<string>(StringComparer.Ordinal);      // rooms that were full or gone, by ID

        /// <summary>Whether `text` is an invitation to a custom room, word for word as INVITE writes it, and to which: the room's ID
        /// and the password that came with it ("" none).</summary>
        public static bool ReadInvite(string text, out string code, out string pin)
        {
            if (RoomTexts.ReadShare(text, out code, out pin) && text == RoomTexts.ShareRoom(code, true, pin))
                return true;
            code = pin = "";
            return false;
        }

        /// <summary>Whether an invitation into the room `code` is worth a card in the lobby: this phone is not in it or on its way, and it
        /// is not known to be full, playing or gone.</summary>
        internal static bool RoomOpen(string code)
        {
            IRoomsLink rooms = RoomsHooks.Link;
            if (rooms == null)
                return true;
            if (rooms.RoomCode == code || rooms.JoiningCode() == code)
                return false;
            GDict card = rooms.ByCode(code);
            return card != null && !card.IsEmpty() ? RoomTexts.Joinable(card) : !turnedAway.Contains(code);
        }

        /// <summary>Whether `id`'s last message is an invitation while QUIET FOR 5 MINUTES holds: no card, no notice, no sound; it waits in
        /// the chat.</summary>
        internal bool Hushed(string id)
        {
            if (!InviteCard.Quiet(s.Env.Now()))
                return false;
            List<object> said = Link.Messages(id);
            return said.Count > 0 && said[said.Count - 1] is List<object> last && last.Count > 2 && !GV.Truthy(last[1])
                && ReadInvite(GV.Str(last[2]), out _, out _);
        }

        /// <summary>A friend's message as the lobby shows it in one line: an invitation as TICKET_LINE.</summary>
        public static string InOneLine(string text) => ReadInvite(text, out _, out _) ? TICKET_LINE : text;

        VisualElement TicketFor(string code, string pin, bool mine, long ts)
        {
            var t = new Ticket { Code = code, Pin = pin, Mine = mine, Ts = ts };
            var box = SocialTeam.Drawn("ChatTicket", new Vector2(TICKET_W, TICKET_H), ci => DrawTicket(ci, t));
            box.pickingMode = PickingMode.Position;         // (a tap on the paper is none on the line behind it)
            t.Paper = box.Q<Canvas2D>();
            t.Join = UiKit.Button(TICKET_JOIN, 20, "primary", new Vector2(104f, 56f));
            t.Join.name = "TicketJoin";
            t.Join.style.position = Position.Absolute;
            t.Join.style.left = TICKET_W - TICKET_STUB + 14f;
            t.Join.style.top = (TICKET_H - 56f) * 0.5f;
            t.Join.Pressed += () => s.Env.JoinRoom?.Invoke(t.Code, t.Pin);
            box.Add(t.Join);
            tickets.Add(t);
            FollowTicket(t);
            return box;
        }

        /// <summary>What the tickets say follows the rooms (twice a second with the chat's refresh). While one can be used the live
        /// list of rooms is wanted (the window's meta "rooms_live": SocialLobby.RoomsLive).</summary>
        void FollowTickets()
        {
            foreach (Ticket t in tickets)
                FollowTicket(t);
        }

        void FollowTicket(Ticket t)
        {
            IRoomsLink rooms = RoomsHooks.Link;
            GDict card = rooms?.ByCode(t.Code);
            bool listed = card != null && !card.IsEmpty();
            string join = rooms != null && rooms.JoiningCode() == t.Code ? rooms.JoinState ?? "" : "";
            if (join == "full" || join == "none" || join == "closed")
                turnedAway.Add(t.Code);
            bool inside = rooms != null && (rooms.RoomCode == t.Code || join == "in");
            bool late = s.Env.Now() - t.Ts >= TICKET_S || (listed ? !RoomTexts.Joinable(card) : turnedAway.Contains(t.Code));
            string says = inside ? TICKET_IN : late ? TICKET_LATE : t.Mine ? TICKET_SENT : TICKET_JOIN;
            string players = listed ? GStr.Format("%d OF %d", GV.Int(card.Get("filled", 1L)), GV.Int(card.Get("total", 2L))) : "";
            if (says == TICKET_JOIN && s.Dialogs.Modal is VisualElement window && !UiLayout.HasMeta(window, "rooms_live"))
                UiLayout.SetMeta(window, "rooms_live", true);
            string hall = listed ? Halls.Name(Maps.OfRoom(RoomTexts.RulesOf(card, false))) : t.Hall;
            if (says == t.Says && players == t.In && hall == t.Hall)
                return;
            t.Says = says;
            t.In = players;
            t.Hall = hall;
            UiLayout.SetVisible(t.Join, says == TICKET_JOIN);
            t.Paper.QueueRedraw();
        }

        static void DrawTicket(ICanvas2D ci, Ticket t)
        {
            bool late = t.Says == TICKET_LATE;
            float w = ci.Size.x, h = ci.Size.y, fold = w - TICKET_STUB;
            var paper = new List<Vector2>();
            for (int i = 0; i < TORN.Length; i++)
                paper.Add(new Vector2(TORN[i], h * i / (TORN.Length - 1)));
            paper.Add(new Vector2(w, h));
            paper.Add(new Vector2(w, 0f));
            ci.DrawColoredPolygon(paper, late ? TICKET_GREY : UiColor.WithAlpha(UiKit.CARD, 0.92f));
            // where the stub is torn off: a notch above and below, a row of holes between
            ci.DrawCircle(new Vector2(fold, 0f), TICKET_NOTCH, UiKit.CHAT_BG);
            ci.DrawCircle(new Vector2(fold, h), TICKET_NOTCH, UiKit.CHAT_BG);
            Color hole = UiKit.TEXT, small = UiKit.TEXT;
            hole.a = 0.4f;
            small.a = 0.8f;
            for (float y = TICKET_NOTCH + 6f; y < h - TICKET_NOTCH - 2f; y += 8f)
                ci.DrawCircle(new Vector2(fold, y), 1.5f, hole);
            HudDraw.Text(ci, TICKET_KIND, new Vector2(20f, 26f), 22, UiKit.TEXT, 0, 0, "heavy");
            bool named = t.Hall.Length != 0;
            if (named)
                HudDraw.Text(ci, t.Hall, new Vector2(20f, 50f), 17, small, 0, 0, "bold");
            HudDraw.Text(ci, "ROOM " + t.Code + (t.In.Length == 0 ? "" : "  ·  " + t.In), new Vector2(20f, named ? 72f : 61f), 17, small, 0, 0, "bold");
            if (t.Says != TICKET_JOIN)
                HudDraw.Text(ci, t.Says, new Vector2(fold + TICKET_STUB * 0.5f, h * 0.5f), 18, small, 1, 0, "heavy");
        }
    }
}
