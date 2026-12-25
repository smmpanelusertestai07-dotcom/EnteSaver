// Assembly WolfArena.Server (engine-free). REPORT A PLAYER, new in Unity (no Godot source: OWNER CHANGE 15 Dec): the
// reasons a player picks and their words, the places a report is sent from, the limits and the cleaning the game's
// server holds a report to (POST /v1/reports/send answers 400 "bad" to a text it would not keep), the request's body,
// what the REPORT sheet says for each answer and MY REPORTS' rows and state words (GET /v1/reports). The sheet and the
// list (UI/Screens/Report) only draw these; ServerApi.Report.cs sends them.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Server
{
    /// <summary>
    /// Who is reported and where: what ReportHooks.Open is given (the results of an online match, a room's seat, and
    /// later a player card, a chat line or a HISTORY row) and what ServerApi.SendReport sends.
    /// </summary>
    public sealed class ReportTarget
    {
        /// The reported player's account id (32 lowercase hex characters, GameState.IsPlayerId).
        public string Id = "";
        /// His name as the game shows it ("REPORT <NAME>"; "" when not known: A PLAYER).
        public string Name = "";
        /// Where it happened: one of ReportRules.CONTEXTS.
        public string Ctx = "";
        /// The match's referee room id (ctx "match") or the room's paid challenge tid (ctx "room"); "" when not known
        /// (the server then takes the day).
        public string CtxId = "";
        /// When it happened (a match's end), unix ms of this phone's clock; 0: now.
        public long CtxT;
        /// ctx "chat" only: that player's last chat lines, the oldest first (the newest LINES_MAX are sent).
        public List<string> Lines = new List<string>();
    }

    /// <summary>What became of a report sent (ServerApi.SendReport) and what the sheet says about it.</summary>
    public sealed class ReportAnswer
    {
        /// The server has the report (a new one, or Again).
        public bool Ok;
        /// The server had this report already (the same player, place and day): nothing new was stored.
        public bool Again;
        /// The new report's number on the server (0 for Again or a refusal).
        public long Id;
        /// The server's error code ("net": no answer, or not sent); "" when Ok.
        public string Err = "";
        /// The HTTP code (0: no answer).
        public int Code;
        /// The sheet's line (ReportRules.AnswerText).
        public string Text = "";
    }

    /// <summary>One row of MY REPORTS (GET /v1/reports), cleaned.</summary>
    public sealed class ReportRow
    {
        public long Id;
        /// The reported player's name now ("" when his account is gone: RowName says A PLAYER).
        public string Name = "";
        /// One of ReportRules.REASONS' codes (an unknown one reads as "other").
        public string Reason = "";
        /// When the server took the report, unix ms.
        public long At;
        /// received | action | no_violation | closed (an unknown one reads as received).
        public string State = "";
    }

    /// <summary>A state word's colour on MY REPORTS (the page picks the palette's colour).</summary>
    public enum ReportTone
    {
        Grey,
        Green,
        White,
    }

    /// <summary>REPORT A PLAYER's rules and words (see the file's head).</summary>
    public static class ReportRules
    {
        /// The reasons, in the sheet's order: [code the server takes, the row's words].
        public static readonly IReadOnlyList<KeyValuePair<string, string>> REASONS = new[]
        {
            new KeyValuePair<string, string>("cheat", "CHEATING OR HACKS"),
            new KeyValuePair<string, string>("abuse_chat", "ABUSIVE CHAT"),
            new KeyValuePair<string, string>("abuse_voice", "ABUSIVE VOICE CHAT"),
            new KeyValuePair<string, string>("name", "OFFENSIVE NAME"),
            new KeyValuePair<string, string>("leaving", "QUITTING MATCHES ON PURPOSE"),
            new KeyValuePair<string, string>("other", "SOMETHING ELSE"),
        };

        public const string CTX_MATCH = "match";        // the results of an online match
        public const string CTX_ROOM = "room";          // a room's seats
        public const string CTX_HISTORY = "history";    // a HISTORY row
        public const string CTX_CARD = "card";          // a player card
        public const string CTX_CHAT = "chat";          // a chat line (the only place that sends lines)
        /// The places a report comes from (the server's REPORT_CTXS).
        public static readonly IReadOnlyList<string> CONTEXTS = new[] { CTX_MATCH, CTX_ROOM, CTX_HISTORY, CTX_CARD, CTX_CHAT };

        public const int WORDS_MAX = 200;               // the player's own words, in characters (code points)
        public const int LINES_MAX = 5;                 // chat lines sent with a chat report...
        public const int LINE_MAX = 120;                // ... each at most this many characters
        public const int CTX_ID_MAX = 64;               // a place's id: 1 to 64 of 0-9 A-Z a-z and "-"
        public const long DAY_MS = 86400000;
        public const long CTX_T_PAST_MS = 30 * DAY_MS;  // the server takes a time of the last 30 days...
        public const long CTX_T_AHEAD_MS = DAY_MS / 24; // ... or of the next hour
        /// Kept clear of both ends of that window: the phone's guess of the server's clock (ServerApi.ServerOffset)
        /// and the wait in the queue move a time near an end across it; a time outside goes as 0 (now).
        public const long CTX_T_MARGIN_MS = DAY_MS / 24;

        public const string TITLE_FMT = "REPORT %s";
        public const string A_PLAYER = "A PLAYER";
        public const string WORDS_HEAD = "TELL US MORE (OPTIONAL)";
        public const string LINES_HEAD = "ADD THEIR LAST MESSAGES (UP TO 5)";
        public const string BLOCK_FMT = "ALSO BLOCK %s";
        public const string SEND = "SEND";
        public const string SENDING = "SENDING...";
        public const string CANCEL = "CANCEL";
        public const string CLOSE = "CLOSE";
        public const string REPORT = "REPORT";

        public const string SENT_TEXT = "THANKS. WE GOT YOUR REPORT. MY REPORTS SHOWS WHAT HAPPENS.";
        public const string AGAIN_TEXT = "YOU ALREADY REPORTED THIS PLAYER FOR THIS.";
        public const string TOO_MANY_TEXT = "YOU SENT TOO MANY REPORTS TODAY. TRY AGAIN TOMORROW.";
        public const string GONE_TEXT = "THIS PLAYER NO LONGER EXISTS.";
        public const string PAUSED_TEXT = "REPORTS ARE PAUSED. TRY AGAIN LATER.";
        public const string NO_INTERNET_TEXT = "NO INTERNET: YOUR REPORT WAS NOT SENT.";
        /// Cloudflare's daily cap page (ServerApi.DAY_CAP_ERR: until 05:30 IST).
        public const string BUSY_TEXT = ServerApi.DAY_CAP_TEXT + ": YOUR REPORT WAS NOT SENT.";
        /// Any other refusal (the server being worked on, too many requests, a closed account ...).
        public const string NOT_SENT_TEXT = "YOUR REPORT WAS NOT SENT. TRY AGAIN LATER.";

        public const string MY_REPORTS = "MY REPORTS";
        public const string MY_FOOTER = "WE NEVER TELL A PLAYER WHO REPORTED THEM.";
        public const string MY_EMPTY = "NO REPORTS IN THE LAST 30 DAYS.";
        public const string MY_LOADING = "LOADING...";
        public const string MY_FAILED = "YOUR REPORTS COULD NOT BE LOADED. TRY AGAIN LATER.";
        public const int MY_ROWS_MAX = 20;              // the server sends 20 at most; more are not shown

        public const string STATE_RECEIVED = "received";
        public const string STATE_ACTION = "action";
        public const string STATE_NO_VIOLATION = "no_violation";
        public const string STATE_CLOSED = "closed";

        // ------------------------------------------------------------------ reasons and places

        /// Whether `code` is one of REASONS.
        public static bool IsReason(string code) => LabelOf(code) != "";

        /// A reason's words on the sheet and on MY REPORTS ("" for an unknown code).
        public static string LabelOf(string code)
        {
            foreach (KeyValuePair<string, string> r in REASONS)
            {
                if (r.Key == code)
                    return r.Value;
            }
            return "";
        }

        /// MY REPORTS' reason words: an unknown code (a newer server's) reads as SOMETHING ELSE.
        public static string RowReason(string code)
        {
            string label = LabelOf(code);
            return label != "" ? label : LabelOf("other");
        }

        public static bool IsContext(string ctx)
        {
            foreach (string c in CONTEXTS)
            {
                if (c == ctx)
                    return true;
            }
            return false;
        }

        /// A place's id as the server takes it: 1 to CTX_ID_MAX of 0-9 A-Z a-z and "-" (no "_"); anything else is ""
        /// (the server then files the report under the day).
        public static string CtxIdOf(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > CTX_ID_MAX)
                return "";
            foreach (char c in id)
            {
                bool ok = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '-';
                if (!ok)
                    return "";
            }
            return id;
        }

        /// Whether a REPORT button is shown for `id`: another real player (an account id, never this phone's own).
        public static bool CanReport(string id, string myId) =>
            id != null && SaveTables.IsIdText(id) && id != (myId ?? "");

        /// Whether a report may be sent: a player CanReport, a reason and a place the server knows.
        public static bool CanSend(ReportTarget t, string reason, string myId) =>
            t != null && CanReport(t.Id, myId) && IsReason(reason) && IsContext(t.Ctx);

        // ------------------------------------------------------------------ the texts sent

        /// A text as the server keeps it (its cleanText): nothing it refuses (controls, format and private-use
        /// characters, lone surrogate halves, line and paragraph separators; a line break or tab becomes a space;
        /// a code point this phone's tables do not know is left out too, as a newer server may call it a format
        /// character), trimmed, at most `max` code points.
        public static string CleanText(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || max <= 0)
                return "";
            var kept = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    if (Printable(CharUnicodeInfo.GetUnicodeCategory(s, i)))
                        kept.Append(c).Append(s[i + 1]);
                    i++;
                    continue;
                }
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (Printable(cat))
                    kept.Append(c);
                else if (char.IsWhiteSpace(c))
                    kept.Append(' ');
            }
            return GStr.Left(kept.ToString().Trim(), max).Trim();
        }

        static bool Printable(UnicodeCategory cat) =>
            cat != UnicodeCategory.Control && cat != UnicodeCategory.Format && cat != UnicodeCategory.Surrogate
            && cat != UnicodeCategory.PrivateUse && cat != UnicodeCategory.LineSeparator
            && cat != UnicodeCategory.ParagraphSeparator && cat != UnicodeCategory.OtherNotAssigned;

        /// The player's own words as sent (WORDS_MAX).
        public static string CleanWords(string words) => CleanText(words, WORDS_MAX);

        /// The chat lines a report sends: ctx "chat" only, each cleaned (LINE_MAX; an empty one left out), the newest
        /// LINES_MAX, the oldest first. Any other place sends none.
        public static List<string> LinesOf(ReportTarget t)
        {
            var lines = new List<string>();
            if (t == null || t.Ctx != CTX_CHAT || t.Lines == null)
                return lines;
            foreach (string line in t.Lines)
            {
                string clean = CleanText(line, LINE_MAX);
                if (clean != "")
                    lines.Add(clean);
            }
            if (lines.Count > LINES_MAX)
                lines.RemoveRange(0, lines.Count - LINES_MAX);
            return lines;
        }

        /// When it happened on the server's clock (ctx_t): `phoneMs` (this phone's clock) moved by `offsetMs`
        /// (ServerApi.ServerOffset); 0 (now) for none, and for a time the server would refuse (older than its 30
        /// days, ahead of its next hour) or that comes within CTX_T_MARGIN_MS of either end.
        public static long CtxTime(long phoneMs, long phoneNowMs, long offsetMs)
        {
            if (phoneMs <= 0)
                return 0;
            long t = phoneMs + offsetMs;
            long now = phoneNowMs + offsetMs;
            if (t > now + CTX_T_AHEAD_MS - CTX_T_MARGIN_MS || t < now - CTX_T_PAST_MS + CTX_T_MARGIN_MS || t <= 0)
                return 0;
            return t;
        }

        /// POST /v1/reports/send's body: target, reason, ctx, ctx_id, ctx_t (CtxTime's), words (cleaned) and, for a
        /// chat report with lines, lines.
        public static GDict Body(ReportTarget t, string reason, string words, long ctxT)
        {
            var body = new GDict
            {
                ["target"] = t.Id, ["reason"] = reason, ["ctx"] = t.Ctx, ["ctx_id"] = CtxIdOf(t.CtxId),
                ["ctx_t"] = Math.Max(ctxT, 0L), ["words"] = CleanWords(words),
            };
            List<string> lines = LinesOf(t);
            if (lines.Count > 0)
                body["lines"] = new List<object>(lines);
            return body;
        }

        // ------------------------------------------------------------------ the sheet's words

        /// The sheet's title: "REPORT <NAME>".
        public static string Title(string name) => GStr.Format(TITLE_FMT, ShownName(name));

        /// The block tick's words: "ALSO BLOCK <NAME>".
        public static string BlockText(string name) => GStr.Format(BLOCK_FMT, ShownName(name));

        /// A name as the sheet and MY REPORTS write it: upper case, A PLAYER when there is none.
        public static string ShownName(string name)
        {
            string clean = ServerApi.CleanText(name, ServerApi.NAME_MAX);
            return clean == "" ? A_PLAYER : GStr.ToUpper(clean);
        }

        /// The words field's counter: "12/200" (code points, as the server counts).
        public static string CountText(string words) =>
            GStr.Format("%d/%d", Math.Min(GStr.Length(words ?? ""), WORDS_MAX), WORDS_MAX);

        /// A send's answer (the queue's reply): Ok with {again, id}, else the server's error ("net": none).
        public static ReportAnswer AnswerOf(bool ok, GDict data, string err, int code)
        {
            var a = new ReportAnswer { Ok = ok, Err = ok ? "" : (string.IsNullOrEmpty(err) ? "net" : err), Code = code };
            if (ok)
            {
                a.Again = data != null && data.Get("again") is bool again && again;
                a.Id = a.Again ? 0 : Num(data?.Get("id"));
            }
            a.Text = AnswerText(a);
            return a;
        }

        /// What the sheet says for an answer.
        public static string AnswerText(ReportAnswer a)
        {
            if (a == null)
                return NOT_SENT_TEXT;
            if (a.Ok)
                return a.Again ? AGAIN_TEXT : SENT_TEXT;
            if (a.Code == 429 && a.Err == "reports")
                return TOO_MANY_TEXT;
            if (a.Code == 404 && a.Err == "player")
                return GONE_TEXT;
            if (a.Code == 503 && a.Err == "busy")
                return PAUSED_TEXT;
            if (a.Code == 0 && a.Err == "net")
                return NoAnswer.Line(NO_INTERNET_TEXT);
            if (a.Err == ServerApi.DAY_CAP_ERR)
                return BUSY_TEXT;
            return NOT_SENT_TEXT;
        }

        // ------------------------------------------------------------------ MY REPORTS

        /// GET /v1/reports' "reports", cleaned: rows with a number and a time, the newest first (by time, then by
        /// number), MY_ROWS_MAX at most. Anything but a list: none.
        public static List<ReportRow> RowsOf(object reports)
        {
            var rows = new List<ReportRow>();
            if (!(reports is IList list))
                return rows;
            foreach (object e in list)
            {
                if (!(e is GDict d))
                    continue;
                var row = new ReportRow
                {
                    Id = Num(d.Get("id")), Name = ServerApi.CleanText(d.Get("name"), ServerApi.NAME_MAX),
                    Reason = d.Get("reason") is string r ? r : "", At = Num(d.Get("at")),
                    State = d.Get("state") is string s ? s : "",
                };
                if (row.Id > 0 && row.At > 0)
                    rows.Add(row);
            }
            var sorted = new List<ReportRow>(rows.Count);
            foreach (ReportRow row in rows)
            {
                int at = 0;
                while (at < sorted.Count && Newer(sorted[at], row))
                    at++;
                sorted.Insert(at, row);
            }
            if (sorted.Count > MY_ROWS_MAX)
                sorted.RemoveRange(MY_ROWS_MAX, sorted.Count - MY_ROWS_MAX);
            return sorted;
        }

        static bool Newer(ReportRow a, ReportRow b) => a.At > b.At || (a.At == b.At && a.Id >= b.Id);

        /// A row's name: A PLAYER when the reported account is gone (its name is "").
        public static string RowName(ReportRow row) => ShownName(row?.Name);

        /// A state's words: RECEIVED, ACTION TAKEN, NO VIOLATION FOUND, CLOSED (an unknown state: RECEIVED).
        public static string StateWord(string state)
        {
            switch (state)
            {
                case STATE_ACTION: return "ACTION TAKEN";
                case STATE_NO_VIOLATION: return "NO VIOLATION FOUND";
                case STATE_CLOSED: return "CLOSED";
                default: return "RECEIVED";
            }
        }

        /// A state word's colour: ACTION TAKEN green, NO VIOLATION FOUND white, RECEIVED and CLOSED grey.
        public static ReportTone StateTone(string state)
        {
            switch (state)
            {
                case STATE_ACTION: return ReportTone.Green;
                case STATE_NO_VIOLATION: return ReportTone.White;
                default: return ReportTone.Grey;
            }
        }

        /// A day in India's clock (unix ms): "15 DEC 2026" ("" for none).
        public static string DayText(long ms)
        {
            if (ms <= 0)
                return "";
            ServerApi.DateParts d = ServerApi.DatetimeFromUnixTime(ms / 1000 + ServerApi.IST_S);
            return GStr.Format("%d %s %d", d.Day, ServerApi.MONTHS[(int)GMath.Clampi(d.Month - 1, 0, 11)], d.Year);
        }

        static long Num(object v)
        {
            if (v is long l)
                return l;
            if (v is double d && !double.IsNaN(d) && !double.IsInfinity(d) && Math.Abs(d) < 9.0e18)
                return (long)d;
            return 0;
        }
    }
}
