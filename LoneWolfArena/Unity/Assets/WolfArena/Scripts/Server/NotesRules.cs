// Assembly WolfArena.Server (engine-free). THE INBOX, new in Unity (no Godot source: OWNER CHANGE 23 Dec): the messages the
// game's server keeps for this player (server/src/notify.js: what became of his coins, withdrawals and rooms, and the owner's
// messages to everybody) as the INBOX page shows them: cleaned, the newest first, each with its day and time in India's clock
// and the page of the game a tap on it opens. And the counts of the lobby's answer (GET /v1/lobby: "inbox" and "support", each
// there only while the owner has that part switched on). The page (UI/Screens/Inbox) only draws these; ServerApi.Notes.cs asks
// for them.
using System;
using System.Collections;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>Where a tap on a message leads: a page of the game, never anything else (NotesRules.GoOf).</summary>
    public enum NoteGo
    {
        None,
        /// The COINS page.
        Coins,
        /// Its TRANSACTIONS.
        Transactions,
        /// A paid room (its tid).
        Room,
        /// The game's download page (ServerApi.UpdateUrl).
        Update,
        /// A cup's page (its id).
        Cup,
    }

    /// <summary>One message of the INBOX, cleaned.</summary>
    public sealed class NoteRow
    {
        /// "n12": a message of this player's own; "c3": one to everybody.
        public string Id = "";
        public string Title = "";
        public string Body = "";
        /// Where the server says a tap leads (NotesRules.GoOf).
        public string Go = "";
        /// When it was written, unix ms.
        public long At;
        public bool Read;
    }

    /// <summary>The INBOX as the server answered (GET /v1/notes), or why it cannot be shown.</summary>
    public sealed class NotesAnswer
    {
        public bool Ok;
        /// The owner has the INBOX switched off: the page has no such tab.
        public bool Off;
        /// Why there is no list, in the page's words ("" when Ok).
        public string Text = "";
        /// The newest first.
        public List<NoteRow> Rows = new List<NoteRow>();
        /// How far the list goes: what ReadNotes says once it was shown (the newest message of his own, the newest to all).
        public long N, C;
        /// How many days the server keeps a message.
        public int KeepDays;
    }

    /// <summary>The INBOX's rules and words (see the file's head).</summary>
    public static class NotesRules
    {
        public const string PATH = "/v1/notes";
        public const string READ_PATH = "/v1/notes/read";

        public const int ROWS_MAX = 100;                // the server sends 50 of his own and 50 to everybody at most
        public const int TITLE_MAX = 40;                // (server/src/notify.js TITLE_MAX, BODY_MAX)
        public const int BODY_MAX = 160;
        public const int UNREAD_MAX = 10;               // the server counts no further
        public const int KEEP_DAYS = 30;                // (its NOTE_KEEP_D: what the page says when the answer does not)

        public const string TITLE = "INBOX";
        public const string EMPTY = "NO MESSAGES YET.";
        public const string EMPTY_SUB = "When something happens with your coins, withdrawals or paid rooms, or the team has news, it comes here.";
        /// The same while the game's money parts are switched off (then nothing of the game speaks of them).
        public const string EMPTY_SUB_FREE = "When the team has news for you, it comes here.";
        public const string LOADING = "LOADING...";
        public const string NO_INTERNET = "NO INTERNET: YOUR MESSAGES COULD NOT BE LOADED.";
        public const string FAILED = "YOUR MESSAGES COULD NOT BE LOADED. TRY AGAIN LATER.";
        public const string KEEP_FMT = "Messages stay here for %d days.";
        /// The two refusals every page of this kind can get (SupportRules says them too).
        public const string MAINTENANCE = "THE SERVER IS BEING WORKED ON. TRY AGAIN LATER.";
        public const string BLOCKED = "THIS ACCOUNT IS BLOCKED.";

        // ------------------------------------------------------------------ the counts

        /// A part's count in the lobby's answer ("inbox" or "support"): 0 to UNREAD_MAX, or -1 when the answer does not have
        /// that part (it is switched off).
        public static int UnreadOf(object part) =>
            part is GDict d ? (int)GMath.Clampi(Num(d.Get("unread")), 0, UNREAD_MAX) : -1;

        /// A count as its red circle says it: "" for none (and for a part that is off), "1" to "9", then "9+".
        public static string CountText(int n) => n <= 0 ? "" : n > 9 ? "9+" : GStr.Format("%d", (long)n);

        // ------------------------------------------------------------------ the messages

        /// GET /v1/notes' answer, or the page's words for why there is none.
        public static NotesAnswer AnswerOf(bool ok, GDict data, string err, int code)
        {
            var a = new NotesAnswer { Ok = ok };
            if (!ok)
            {
                a.Off = IsOff(err, code);
                a.Text = a.Off ? "" : FailedText(err, code, NoAnswer.Line(NO_INTERNET), FAILED);
                return a;
            }
            a.Rows = RowsOf(data?.Get("notes"));
            a.N = Math.Max(Num(data?.Get("n")), 0);
            a.C = Math.Max(Num(data?.Get("c")), 0);
            long days = Num(data?.Get("keep_days"));
            a.KeepDays = days > 0 && days < 1000 ? (int)days : KEEP_DAYS;
            return a;
        }

        /// The messages of an answer, cleaned (one with an id, a time and something to say), the newest first (in the server's
        /// order at the same moment), ROWS_MAX at most. Anything but a list: none.
        public static List<NoteRow> RowsOf(object notes)
        {
            var rows = new List<NoteRow>();
            if (!(notes is IList list))
                return rows;
            foreach (object e in list)
            {
                if (!(e is GDict d))
                    continue;
                var row = new NoteRow
                {
                    Id = d.Get("id") is string id ? id : "", Title = ServerApi.CleanText(d.Get("title"), TITLE_MAX),
                    Body = ServerApi.CleanText(d.Get("body"), BODY_MAX), Go = d.Get("go") is string go ? go : "",
                    At = Num(d.Get("at")), Read = d.Get("read") is bool read && read,
                };
                if (row.Id == "" || row.At <= 0 || (row.Title == "" && row.Body == ""))
                    continue;
                int at = rows.Count;
                while (at > 0 && rows[at - 1].At < row.At)
                    at--;
                rows.Insert(at, row);
            }
            if (rows.Count > ROWS_MAX)
                rows.RemoveRange(ROWS_MAX, rows.Count - ROWS_MAX);
            return rows;
        }

        /// The page a message leads to, and which one: the paid room's or the cup's id (`id`, else ""). What this game does not know,
        /// the owner's messages' "inbox" too, leads nowhere: no address ever opens from here.
        public static NoteGo GoOf(string go, out string id)
        {
            id = "";
            switch (go)
            {
                case "coins": return NoteGo.Coins;
                case "tx": return NoteGo.Transactions;
                case "update": return NoteGo.Update;
            }
            // "room:" or "cup:", and an id of the same kind behind it
            int at = go == null ? -1 : go.IndexOf(':');
            if (at < 0 || !IsRoomId(go.Substring(at + 1)))
                return NoteGo.None;
            NoteGo page = go.StartsWith("room:", StringComparison.Ordinal) ? NoteGo.Room : go.StartsWith("cup:", StringComparison.Ordinal) ? NoteGo.Cup : NoteGo.None;
            if (page != NoteGo.None)
                id = go.Substring(at + 1);
            return page;
        }

        /// A paid room's id: 16 lower-case hex digits (server/src/util.js TID_RE).
        internal static bool IsRoomId(string s)
        {
            if (s == null || s.Length != 16)
                return false;
            foreach (char c in s)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            }
            return true;
        }

        /// A moment (unix ms) in India's clock, seen from `nowMs` (the server's clock): "TODAY, 7:05 PM", "YESTERDAY, 7:05 PM",
        /// "13 DEC, 7:05 PM", and with its year when that is another one ("" for no time).
        public static string WhenText(long ms, long nowMs)
        {
            if (ms <= 0)
                return "";
            long at = ms / 1000 + ServerApi.IST_S, now = nowMs / 1000 + ServerApi.IST_S;
            ServerApi.DateParts d = ServerApi.DatetimeFromUnixTime(at), today = ServerApi.DatetimeFromUnixTime(now);
            long hour = d.Hour % 12 == 0 ? 12 : d.Hour % 12;
            string time = GStr.Format("%d:%02d %s", hour, d.Minute, d.Hour < 12 ? "AM" : "PM");
            long days = now / DAY_S - at / DAY_S;
            if (days == 0)
                return "TODAY, " + time;
            if (days == 1)
                return "YESTERDAY, " + time;
            string month = ServerApi.MONTHS[(int)GMath.Clampi(d.Month - 1, 0, 11)];
            return (d.Year == today.Year ? GStr.Format("%d %s, ", d.Day, month) : GStr.Format("%d %s %d, ", d.Day, month, d.Year)) + time;
        }

        const long DAY_S = 86400;

        // ------------------------------------------------------------------ what the two parts share

        /// A part the owner switched off (404 "off"), or that this server does not have yet (404 "route": it is older).
        internal static bool IsOff(string err, int code) => code == 404 && (err == "off" || err == "route");

        /// Why a list could not be loaded, in the page's words: no answer at all (`noInternet`), the free plan's day cap, the
        /// server being worked on, a blocked account, or anything else (`failed`).
        internal static string FailedText(string err, int code, string noInternet, string failed)
        {
            switch (err)
            {
                case "net" when code == 0: return noInternet;
                case ServerApi.DAY_CAP_ERR: return ServerApi.DAY_CAP_TEXT;
                case "maintenance": return MAINTENANCE;
                case "blocked": return BLOCKED;
                case "closed": return SupportRules.MOVED;
                default: return failed;
            }
        }

        /// A whole number of an answer (0 for anything else).
        internal static long Num(object v)
        {
            if (v is long l)
                return l;
            if (v is double d && !double.IsNaN(d) && !double.IsInfinity(d) && Math.Abs(d) < 9.0e18)
                return (long)d;
            return 0;
        }
    }
}
