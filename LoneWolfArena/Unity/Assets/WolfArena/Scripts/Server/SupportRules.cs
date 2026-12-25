// Assembly WolfArena.Server (engine-free). SUPPORT, new in Unity (no Godot source: OWNER CHANGE 23 Dec): there is no support
// e-mail and no phone number; a player writes to the team in the game and reads its answer there. Here are the eight topics with
// the lines that help at once (what the game and its server really do), the words cleaned and counted as the game's server cleans
// and counts them (server/src/support.js cleanWords: it answers 400 "bad" to fewer than WORDS_MIN and more than WORDS_MAX
// characters), the player's own orders, withdrawals and rooms to pick from, the tickets as the page shows them, a message's body
// and the page's words for every answer. The page (UI/Screens/Inbox) only draws these; ServerApi.Support.cs sends them.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>One message of a question: the player's (Mine) or the team's answer.</summary>
    public sealed class SupportMsg
    {
        public bool Mine;
        public long At;
        public string Words = "";
    }

    /// <summary>One question of the player with its talk (GET /v1/support), cleaned.</summary>
    public sealed class SupportTicket
    {
        public long Id;
        /// One of SupportRules.TOPICS' codes (TopicWord says an unknown one).
        public string Topic = "";
        /// The order, withdrawal or room it is about ("" none).
        public string Ref = "";
        /// open (the player wrote last) | answered (the team did) | closed.
        public string State = SupportRules.OPEN;
        public long At;
        /// Its newest change, unix ms.
        public long Upd;
        /// An answer he has not read.
        public bool Unread;
        /// The oldest first.
        public List<SupportMsg> Msgs = new List<SupportMsg>();

        /// When the newest answer here was written (0 none): what ReadSupport says was read.
        public long LastAnswer
        {
            get
            {
                long at = 0;
                foreach (SupportMsg m in Msgs)
                {
                    if (!m.Mine)
                        at = Math.Max(at, m.At);
                }
                return at;
            }
        }
    }

    /// <summary>The player's questions as the server answered, or why they cannot be shown.</summary>
    public sealed class SupportList
    {
        public bool Ok;
        /// The owner has SUPPORT switched off (OFF_TEXT).
        public bool Off;
        /// This account cannot write: the team blocked it, or its coins moved to another phone (its Text says which).
        public bool Shut;
        /// Why there is no list, in the page's words ("" when Ok).
        public string Text = "";
        /// How many of his questions may wait for the team at once, and the messages he has left today (India's day).
        public int OpenMax = SupportRules.OPEN_MAX;
        public int LeftToday = SupportRules.DAY_MAX;
        /// How many days the server keeps a closed question.
        public int KeepDays = SupportRules.KEEP_DAYS;
        /// The newest change first.
        public List<SupportTicket> Tickets = new List<SupportTicket>();

        /// How many of them wait for the team.
        public int Waiting
        {
            get
            {
                int n = 0;
                foreach (SupportTicket t in Tickets)
                    n += t.State == SupportRules.OPEN ? 1 : 0;
                return n;
            }
        }
    }

    /// <summary>What became of a message (ServerApi.SendSupport) and what the page says about it.</summary>
    public sealed class SupportSent
    {
        public bool Ok;
        /// The owner has SUPPORT switched off.
        public bool Off;
        /// The question it is in.
        public long Id;
        public int LeftToday;
        /// The server's error code ("net": no answer, or not sent; "" when Ok), and the HTTP code (0: no answer).
        public string Err = "";
        public int Code;
        /// The page's line (SupportRules.SentText).
        public string Text = "";
    }

    /// <summary>Something of the player's own a question can be about: an order, a withdrawal or a room.</summary>
    public sealed class SupportPick
    {
        public string Ref = "";
        /// "₹50 FOR 50 COINS", "100 DIAMONDS", the room's name.
        public string Title = "";
        /// What became of it, in a word or two.
        public string State = "";
        /// When he ordered it, asked for it or paid its fee.
        public long At;
    }

    /// <summary>SUPPORT's rules and words (see the file's head).</summary>
    public static class SupportRules
    {
        public const string PATH = "/v1/support";
        public const string SEND_PATH = "/v1/support/send";
        public const string READ_PATH = "/v1/support/read";

        /// The topics, in the page's order: [the code the server takes, the tile's words].
        public static readonly IReadOnlyList<KeyValuePair<string, string>> TOPICS = new[]
        {
            new KeyValuePair<string, string>("payment", "PAYMENT"),
            new KeyValuePair<string, string>("withdraw", "WITHDRAWAL"),
            new KeyValuePair<string, string>("room", "PAID ROOM"),
            new KeyValuePair<string, string>("account", "ACCOUNT"),
            new KeyValuePair<string, string>("bug", "BUG"),
            new KeyValuePair<string, string>("privacy", "MY DATA & PRIVACY"),
            new KeyValuePair<string, string>("idea", "IDEA"),
            new KeyValuePair<string, string>("other", "SOMETHING ELSE"),
        };

        // What helps at once, by topic. Each line says what the game and its server do: server/src/pay.js (the order checks),
        // withdraw.js, settle.js and config.js (OPEN_MAX, MATCH_MAX), the COINS page, SETTINGS and the REPORT sheet.
        static readonly Dictionary<string, string[]> HELP = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["payment"] = new[]
            {
                "Coins come by themselves, mostly within a minute after you pay. You can close the game meanwhile.",
                "Paid, but no coins yet? The server keeps asking the payment service. Look again in 10 minutes: COINS, TRANSACTIONS.",
                "Your bank says paid, but the order says EXPIRED or FAILED? Write to us, with the bank's UTR number.",
            },
            ["withdraw"] = new[]
            {
                "The team checks every request and pays it by hand to your UPI ID within 7 days.",
                "COINS, TRANSACTIONS shows REQUESTED, then PAID. If it is not paid, your diamonds come back, with the reason.",
                "Only diamonds can be withdrawn, not coins.",
            },
            ["room"] = new[]
            {
                "A room that does not start within 20 minutes closes, and every entry fee comes back by itself.",
                "Did you leave before the start, or did the host remove you? Your fee is back at once.",
                "After a match the prize comes by itself. With no clear result every fee comes back, within about half an hour.",
            },
            ["account"] = new[]
            {
                "A new phone, or a new install? Your recovery code brings your coins back: COINS, RESTORE COINS.",
                "No code written down? While you still have the old phone: COINS, GET A NEW CODE.",
                "Never give your recovery code to anybody, not even to us. Type it only into RESTORE COINS.",
            },
            ["bug"] = new[]
            {
                "Close the game and open it again: that often helps.",
                "Tell us what you did, what happened and when. One fault in a message is best.",
            },
            ["privacy"] = new[]
            {
                "SETTINGS, ACCOUNT, DELETE MY DATA deletes what the game keeps on this phone, and your restore copy on our server.",
                "Your account stays. To have it deleted too, withdraw your diamonds, then write to us. Records of payments, matches, bans and reports stay.",
                "Write first, then delete: after DELETE MY DATA this phone has a new player ID.",
            },
            ["idea"] = new[]
            {
                "We read every idea, big or small.",
                "One idea in a message, and why it makes the game better.",
            },
            ["other"] = new[]
            {
                "Tell us what happened, when, and what you expected.",
                "To report a player, use REPORT on his player card, in a room or in the results. MY REPORTS is in SETTINGS, ONLINE.",
            },
        };

        // The same in the test-world build with money (CoinsTexts.TestMoney): its world pays nothing out, and has no team.
        static readonly Dictionary<string, string[]> TEST_HELP = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["payment"] = new[]
            {
                HELP["payment"][0],
                HELP["payment"][1],
                "Still no coins? Test app: tell the person who gave you the app. Keep the UTR number.",
            },
            ["withdraw"] = new[]
            {
                "Test app: no money is sent. Soon after your request it is REJECTED and your diamonds come back.",
                "COINS, TRANSACTIONS shows REQUESTED, then REJECTED.",
                HELP["withdraw"][2],
            },
        };

        public const int WORDS_MIN = 10;                // characters (code points) of a message as cleaned...
        public const int WORDS_MAX = 500;               // (src/support.js WORDS_MIN, WORDS_MAX)
        public const int DEVICE_MAX = 60;               // (its DEVICE_MAX)
        public const int OPEN_MAX = 2;                  // his questions that may wait at once (the answer's "open_max" says it)
        public const int DAY_MAX = 5;                   // his messages a day in India (the answer's "left_today")
        public const int KEEP_DAYS = 90;                // a closed question is kept so long ("keep_days")
        public const int TICKETS_MAX = 10;              // the server sends 10 questions at most, 20 messages of each
        public const int MSGS_MAX = 20;
        public const int PICKS_MAX = 6;                 // orders, withdrawals or rooms shown to pick from

        public const string OPEN = "open";
        public const string ANSWERED = "answered";
        public const string CLOSED = "closed";

        public const string TITLE = "SUPPORT";
        public const string LOADING = NotesRules.LOADING;
        public const string OFF_TEXT = "SUPPORT OPENS SOON.";
        public const string OFF_SUB = "Then you can write to us here and read our answer.";
        /// .. and in the test-world build with money (CoinsTexts.TestMoney), where nobody answers here: whom he tells.
        public static string OffText() => CoinsTexts.TestMoney ? CoinsTexts.TEST_TELL : OFF_TEXT;
        public static string OffSub() => CoinsTexts.TestMoney ? CoinsTexts.TEST_UTR : OFF_SUB;
        public const string NO_INTERNET = "NO INTERNET: YOUR QUESTIONS COULD NOT BE LOADED.";
        public const string FAILED = "YOUR QUESTIONS COULD NOT BE LOADED. TRY AGAIN LATER.";
        /// An account whose coins moved to another phone (RESTORE COINS there): this phone's is closed, and nobody can write from
        /// here. What the COINS page says then: where to write, and what to do when it was somebody else.
        public static string MOVED => CoinsTexts.MovedText();

        /// The foot of SUPPORT's first page: who answers complaints about the game (`officer`: the PRIVACY POLICY's grievance officer)
        /// and the mail address for them, once there is one (`contact`: CoinsTexts.CONTACT).
        public static string Complaints(string officer, string contact) =>
            "COMPLAINTS: " + officer + ", GRIEVANCE OFFICER" + (contact != "" ? ", " + contact : "");

        /// A question's own number (the server gives it), to name it by; "" for one that is not sent yet.
        public static string NumberText(long id) => id > 0 ? GStr.Format("QUESTION %d", id) : "";

        public const string MINE = "MY QUESTIONS";
        public const string ALL_FMT = "SHOW ALL %d";
        public const string TOPICS_HEAD = "HOW CAN WE HELP?";
        public const string PICK_HEAD = "WHICH ONE IS IT ABOUT? (OPTIONAL)";
        public const string PICKS_FAILED = "The list could not be loaded. You can write to us without it.";
        public const string PICKS_PART = "The rest of the list could not be loaded.";
        public const string WORDS_HEAD = "TELL US WHAT HAPPENED";
        public const string WORDS_HEAD_PRIVACY = "TELL US WHAT YOU NEED";
        public const string WORDS_HEAD_IDEA = "TELL US YOUR IDEA";
        public const string WORDS_HINT = "10 to 500 characters, in any language";
        public const string REPLY_HINT = "Write to us";
        /// What goes to the team with the words.
        public const string ALONG = "We also get your player ID, the game's version and your phone's model. An AI assistant helps us answer.";
        public const string SEND = "SEND";
        public const string SENDING = "SENDING...";
        public const string ME = "YOU";
        public const string TEAM = "THE TEAM";
        public const string CLOSED_LINE = "THIS QUESTION IS CLOSED.";
        public const string ASK_NEW = "ASK A NEW ONE";
        public const string KEEP_FMT = "A closed question is deleted after %d days.";

        public const string SENT_TEXT = "WE GOT IT. THE ANSWER COMES HERE WITHIN 7 DAYS.";
        public const string OFF_SENT = OFF_TEXT + " TRY AGAIN ANOTHER DAY.";
        public const string BAD_TEXT = "THIS MESSAGE COULD NOT BE SENT. CHANGE THE WORDS AND TRY AGAIN.";
        public const string DAY_TEXT = "NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW.";
        public const string OPEN_TEXT = "YOUR OTHER QUESTIONS STILL WAIT FOR US. ADD TO ONE OF THEM, OR WAIT FOR THE ANSWER.";
        public const string CLOSED_TEXT = "THIS QUESTION IS CLOSED. ASK A NEW ONE.";
        public const string FULL_TEXT = "TOO MANY PLAYERS WROTE TO US TODAY. TRY AGAIN TOMORROW.";
        public const string NOT_SENT_NET = "NO INTERNET: NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN.";
        public const string NOT_SENT_BUSY = ServerApi.DAY_CAP_TEXT + ": NOT SENT. YOUR WORDS ARE STILL HERE.";
        public const string NOT_SENT = "NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN LATER.";
        /// The same over the lobby, when he has left the page by then: a tap opens it at his words.
        public const string NOT_SENT_NOTE = "YOUR MESSAGE TO THE TEAM WAS NOT SENT";
        public const string NOT_SENT_TAP = "TAP TO SEE IT";

        // ------------------------------------------------------------------ the topics

        public static bool IsTopic(string code) => Label(code) != "";

        /// A topic's words; an unknown one (a newer server's) reads as SOMETHING ELSE.
        public static string TopicWord(string code)
        {
            string label = Label(code);
            return label != "" ? label : Label("other");
        }

        static string Label(string code)
        {
            foreach (KeyValuePair<string, string> t in TOPICS)
            {
                if (t.Key == code)
                    return t.Value;
            }
            return "";
        }

        /// The heading over the text box of a new question.
        public static string WordsHeadOf(string topic) => topic == "privacy" ? WORDS_HEAD_PRIVACY : topic == "idea" ? WORDS_HEAD_IDEA : WORDS_HEAD;

        /// The lines that solve most cases of a topic at once (none for an unknown one).
        public static IReadOnlyList<string> HelpOf(string topic)
        {
            if (topic == null)
                return Array.Empty<string>();
            if (CoinsTexts.TestMoney && TEST_HELP.TryGetValue(topic, out string[] test))
                return test;
            return HELP.TryGetValue(topic, out string[] lines) ? lines : Array.Empty<string>();
        }

        // ------------------------------------------------------------------ the words

        /// A message as the server keeps it (its cleanWords): plain text of any script, its line breaks as "\n" with one empty
        /// line in a row at most, single spaces, and nothing that cannot be seen but the joiners U+200C and U+200D (Indian
        /// scripts and emoji are written with them) and the two emoji marks U+FE0E and U+FE0F, where they join something: not
        /// at the start, not after a space or a line break, and two of them in a row at most.
        public static string CleanWords(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            var kept = new StringBuilder(s.Length);
            int breaks = 0;         // the line breaks since the last word, written once a word follows
            bool space = false;     // .. a space since it
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool pair = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);
                if (c == '\n' || c == '\r' || c == '\v' || c == '\f' || c == '\u0085' || c == '\u2028' || c == '\u2029')
                {
                    if (c == '\r' && i + 1 < s.Length && s[i + 1] == '\n')
                        i++;
                    breaks++;
                }
                else if (c != '\t' && Unseen(s, i, pair))
                    i += pair ? 1 : 0;
                else if (char.IsWhiteSpace(c) || c == '\u2800')     // (the blank of Braille too)
                    space = true;
                else if (Joins(c) && (kept.Length == 0 || breaks > 0 || space || (kept.Length > 1 && Joins(kept[kept.Length - 1]) && Joins(kept[kept.Length - 2]))))
                    continue;           // (it joins nothing)
                else
                {
                    if (kept.Length > 0)
                    {
                        if (breaks > 0)
                            kept.Append('\n', Math.Min(breaks, 2));
                        else if (space)
                            kept.Append(' ');
                    }
                    breaks = 0;
                    space = false;
                    kept.Append(c);
                    if (pair)
                        kept.Append(s[++i]);
                }
            }
            return kept.ToString();
        }

        /// What cannot be seen, as the server's list has it: control and direction characters, zero-width marks, fillers, private
        /// use, a half of a character.
        static bool Unseen(string s, int i, bool pair)
        {
            char c = s[i];
            if (Joins(c))
                return false;
            switch (pair ? CharUnicodeInfo.GetUnicodeCategory(s, i) : CharUnicodeInfo.GetUnicodeCategory(c))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.PrivateUse:
                    return true;
                case UnicodeCategory.Surrogate:
                    return !pair;
            }
            int u = pair ? char.ConvertToUtf32(c, s[i + 1]) : c;
            // (Unicode's Default_Ignorable_Code_Point beyond those: marks and fillers with no picture of their own)
            return u == 0x034F || (u >= 0x115F && u <= 0x1160) || (u >= 0x17B4 && u <= 0x17B5) || (u >= 0x180B && u <= 0x180F) || (u >= 0x2060 && u <= 0x206F)
                || u == 0x3164 || (u >= 0xFE00 && u <= 0xFE0F) || u == 0xFFA0 || (u >= 0xFFF0 && u <= 0xFFF8) || (u >= 0xE0000 && u <= 0xE0FFF);
        }

        /// The joiners and the emoji marks: not seen themselves, they change the letters beside them.
        static bool Joins(char c) => c == '\u200C' || c == '\u200D' || c == '\uFE0E' || c == '\uFE0F';

        /// The characters of a message as the server counts them (code points, cleaned).
        public static int CountOf(string words) => GStr.Length(CleanWords(words));

        /// The box's counter: "12/500".
        public static string CountText(string words) => GStr.Format("%d/%d", (long)CountOf(words), (long)WORDS_MAX);

        /// Whether the server takes this many characters.
        public static bool Fits(string words)
        {
            int n = CountOf(words);
            return n >= WORDS_MIN && n <= WORDS_MAX;
        }

        /// The phone as it goes along: one line, DEVICE_MAX characters at most.
        public static string DeviceText(string model) => GStr.StripEdges(GStr.Left(CleanWords(model).Replace('\n', ' '), DEVICE_MAX));

        // ------------------------------------------------------------------ what a question is about

        /// Whether a topic has a list of the player's own to pick one from.
        public static bool HasPicks(string topic) => topic == "payment" || topic == "withdraw" || topic == "room";

        /// What the list to pick from says under its `n` rows: that there is nothing of the topic, or that it could not be read
        /// (`read`; then it has only the orders this phone itself keeps). "" for nothing to say.
        public static string PickLine(string topic, int n, bool read)
        {
            if (!read)
                return n == 0 ? PICKS_FAILED : PICKS_PART;
            if (n > 0)
                return "";
            return topic == "payment" ? "No orders on this account." : topic == "withdraw" ? "No withdrawals on this account." : "No paid rooms on this account.";
        }

        /// The player's newest orders, withdrawals or paid rooms, from TRANSACTIONS' list (ServerApi.Tx: newest first), each one
        /// once, PICKS_MAX at most. Another topic: none.
        public static List<SupportPick> PicksOf(string topic, List<object> tx)
        {
            var picks = new List<SupportPick>();
            if (tx == null || !HasPicks(topic))
                return picks;
            foreach (object v in tx)
            {
                SupportPick p = v is GDict e ? PickOf(topic, e) : null;
                if (p == null)
                    continue;
                SupportPick seen = picks.Find(x => x.Ref == p.Ref);
                if (seen != null)
                    seen.At = Math.Min(seen.At, p.At);      // (an older row of the same one: when it began)
                else if (picks.Count < PICKS_MAX)
                    picks.Add(p);
            }
            return picks;
        }

        static SupportPick PickOf(string topic, GDict e)
        {
            string kind = e.Get("kind") as string ?? "", id = RefOf(e.Get("ref") as string);
            long at = NotesRules.Num(e.Get("at")), d = GMath.Absi(NotesRules.Num(e.Get("d")));
            switch (topic)
            {
                case "payment" when kind == "buy" && id.StartsWith("WA", StringComparison.Ordinal):
                    string inr = e.Get("order") is GDict o ? o.Get("inr") as string ?? "" : "";
                    string coins = CoinsTexts.Coins(d);
                    return new SupportPick { Ref = id, Title = inr != "" ? inr + " FOR " + coins : coins, State = ServerApi.TxStatus(e.Get("state") as string), At = at };
                case "withdraw" when (kind == "withdraw" || kind == "withdraw_back") && id.StartsWith("WD", StringComparison.Ordinal):
                    string state = e.Get("withdrawal") is GDict w ? w.Get("state") as string ?? "" : "";
                    return new SupportPick { Ref = id, Title = GStr.Format("%d DIAMONDS", d), State = GStr.ToUpper(state), At = at };
                case "room" when (kind == "fee" || kind == "refund" || kind == "prize") && NotesRules.IsRoomId(id):
                    return new SupportPick
                    {
                        Ref = id, Title = RoomName(kind, e.Get("reason") as string ?? ""), At = at,
                        State = kind == "prize" ? "PRIZE WON" : kind == "refund" ? "FEE BACK" : "FEE PAID",
                    };
            }
            return null;
        }

        /// A room's name out of its row's words (src/pay.js REASONS: "Entry fee: NAME", "Prize won: NAME", "Refund: NAME (why)").
        static string RoomName(string kind, string reason)
        {
            int at = reason.IndexOf(": ", StringComparison.Ordinal);
            string name = at >= 0 ? reason.Substring(at + 2) : "";
            int why = kind == "refund" && name.EndsWith(")", StringComparison.Ordinal) ? name.LastIndexOf(" (", StringComparison.Ordinal) : -1;
            if (why >= 0)
                name = name.Substring(0, why);
            return name != "" ? GStr.ToUpper(name) : Label("room");
        }

        /// What a question may be about, as it is sent: an order ("WA" and 24 hex digits), a withdrawal ("WD" and 16) or a paid
        /// room (16 lower-case ones); anything else goes as "" (the server keeps only what is this player's own).
        public static string RefOf(string id)
        {
            if (id == null || !(NotesRules.IsRoomId(id) || (id.StartsWith("WA", StringComparison.Ordinal) && UpperHex(id, 26)) || (id.StartsWith("WD", StringComparison.Ordinal) && UpperHex(id, 18))))
                return "";
            return id;
        }

        static bool UpperHex(string s, int length)
        {
            if (s.Length != length)
                return false;
            for (int i = 2; i < s.Length; i++)
            {
                if (!((s[i] >= '0' && s[i] <= '9') || (s[i] >= 'A' && s[i] <= 'F')))
                    return false;
            }
            return true;
        }

        /// What a question is about, as its talk says it: "ORDER WA01...4567" ("" for none).
        public static string RefText(string id)
        {
            string r = RefOf(id);
            if (r == "")
                return "";
            string what = r.StartsWith("WA", StringComparison.Ordinal) ? "ORDER " : r.StartsWith("WD", StringComparison.Ordinal) ? "WITHDRAWAL " : "PAID ROOM ";
            return what + GStr.ToUpper(r.Substring(0, 4) + "..." + r.Substring(r.Length - 4));
        }

        // ------------------------------------------------------------------ the questions

        /// GET /v1/support's answer, or the page's words for why there is no list.
        public static SupportList ListOf(bool ok, GDict data, string err, int code)
        {
            var a = new SupportList { Ok = ok };
            if (!ok)
            {
                a.Off = NotesRules.IsOff(err, code);
                a.Shut = err == "blocked" || err == "closed";
                a.Text = a.Off ? OffText() : NotesRules.FailedText(err, code, NoAnswer.Line(NO_INTERNET), FAILED);
                return a;
            }
            a.OpenMax = Said(data, "open_max", OPEN_MAX);
            a.LeftToday = Said(data, "left_today", DAY_MAX);
            a.KeepDays = Said(data, "keep_days", KEEP_DAYS);
            a.Tickets = TicketsOf(data?.Get("tickets"));
            return a;
        }

        static int Said(GDict data, string key, int else_) =>
            data != null && GV.IsNum(data.Get(key)) ? (int)GMath.Clampi(NotesRules.Num(data.Get(key)), 0, 1000) : else_;

        static List<SupportTicket> TicketsOf(object tickets)
        {
            var output = new List<SupportTicket>();
            if (!(tickets is IList list))
                return output;
            foreach (object v in list)
            {
                if (!(v is GDict d))
                    continue;
                string state = d.Get("state") as string;
                var t = new SupportTicket
                {
                    Id = NotesRules.Num(d.Get("id")), Topic = d.Get("topic") as string ?? "", Ref = RefOf(d.Get("ref") as string),
                    State = state == ANSWERED || state == CLOSED ? state : OPEN, At = NotesRules.Num(d.Get("at")), Upd = NotesRules.Num(d.Get("upd")),
                    Unread = d.Get("unread") is bool unread && unread, Msgs = MsgsOf(d.Get("msgs")),
                };
                if (t.Id <= 0)
                    continue;
                int at = output.Count;
                while (at > 0 && output[at - 1].Upd < t.Upd)
                    at--;
                output.Insert(at, t);
            }
            if (output.Count > TICKETS_MAX)
                output.RemoveRange(TICKETS_MAX, output.Count - TICKETS_MAX);
            return output;
        }

        static List<SupportMsg> MsgsOf(object msgs)
        {
            var output = new List<SupportMsg>();
            if (!(msgs is IList list))
                return output;
            foreach (object v in list)
            {
                if (!(v is GDict d) || !(d.Get("who") is string who) || (who != "me" && who != "team"))
                    continue;
                string words = CleanWords(d.Get("words") as string);
                if (words != "")
                    output.Add(new SupportMsg { Mine = who == "me", At = NotesRules.Num(d.Get("at")), Words = words });
            }
            if (output.Count > MSGS_MAX)
                output.RemoveRange(0, output.Count - MSGS_MAX);
            return output;
        }

        /// A question's state in words.
        public static string StateWord(string state) =>
            state == ANSWERED ? "ANSWERED" : state == CLOSED ? "CLOSED" : "WAITING FOR US";

        /// Whether the player can still write in it.
        public static bool CanReply(SupportTicket t) => t != null && t.State != CLOSED;

        /// Why he cannot ask a new question now ("" he can): the day's messages are gone, or too many of his wait already.
        public static string AskRefusal(SupportList a)
        {
            string day = ReplyRefusal(a);
            return day != "" ? day : a != null && a.Ok && a.Waiting >= a.OpenMax ? OPEN_TEXT : "";
        }

        /// Why he cannot write one more message now ("" he can).
        public static string ReplyRefusal(SupportList a) => a != null && a.Ok && a.LeftToday <= 0 ? DAY_TEXT : "";

        // ------------------------------------------------------------------ a message

        /// Whether a message may be sent: in one of his questions (`id`) or a new one of a topic the server knows, with words it
        /// takes.
        public static bool CanSend(long id, string topic, string words) => id >= 0 && IsTopic(topic) && Fits(words);

        /// POST /v1/support/send's body: the words (cleaned), the topic, the version code and the phone; the question's id, or for
        /// a new one what it is about (RefOf; none is left out).
        public static GDict Body(long id, string topic, string refId, string words, long ver, string device)
        {
            var body = new GDict { ["topic"] = topic, ["words"] = CleanWords(words), ["ver"] = ver, ["device"] = DeviceText(device) };
            if (id > 0)
                body["id"] = id;
            else if (RefOf(refId) != "")
                body["ref"] = refId;
            return body;
        }

        /// A message's answer (the queue's reply) with the page's line for it.
        public static SupportSent SentOf(bool ok, GDict data, string err, int code)
        {
            var a = new SupportSent { Ok = ok, Err = ok ? "" : string.IsNullOrEmpty(err) ? "net" : err, Code = code };
            if (ok)
            {
                a.Id = NotesRules.Num(data?.Get("id"));
                a.LeftToday = Said(data, "left_today", DAY_MAX);
            }
            a.Off = !ok && NotesRules.IsOff(err, code);
            a.Text = SentText(a);
            return a;
        }

        /// What the page says for an answer.
        public static string SentText(SupportSent a)
        {
            if (a.Ok)
                return SENT_TEXT;
            if (a.Off)
                return OFF_SENT;
            switch (a.Err)
            {
                case "bad": return BAD_TEXT;
                case "support_day": return DAY_TEXT;
                case "support_open": return OPEN_TEXT;
                case "support_closed": return CLOSED_TEXT;
                case "support_full": return FULL_TEXT;
                case "maintenance": return NotesRules.MAINTENANCE;
                case "blocked": return NotesRules.BLOCKED;
                case "closed": return MOVED;
                case ServerApi.DAY_CAP_ERR: return NOT_SENT_BUSY;
                case "net" when a.Code == 0: return NoAnswer.Line(NOT_SENT_NET);
                default: return NOT_SENT;
            }
        }
    }
}
