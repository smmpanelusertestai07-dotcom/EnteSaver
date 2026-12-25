// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): SUPPORT (Server/SupportRules.cs, ServerApi.Support.cs, new
// in Unity: OWNER CHANGE 23 Dec): the eight topics with the lines that help at once, the words cleaned and counted as the
// game's server cleans and counts them (src/support.js cleanWords), the player's own orders, withdrawals and rooms to pick
// from, the tickets as the page shows them, and the three calls through the game's ServerApi on FakeHttp, with the page's
// words for every answer.
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class SupportRulesTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const long NOW = 1797341700000;         // 15 Dec 2026, 19:05 in India
        const long HOUR = 3600000;
        const string ORDER = "WA0123456789ABCDEF01234567", ORDER2 = "WAFEDCBA9876543210FEDCBA98";
        const string WITHDRAWAL = "WD0123456789ABCDEF";
        const string ROOM = "0123456789abcdef", ROOM2 = "fedcba9876543210";

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static List<object> List(params object[] items) => new List<object>(items);

        static string Repeat(string s, int n)
        {
            var b = new StringBuilder();
            for (int i = 0; i < n; i++)
                b.Append(s);
            return b.ToString();
        }

        static ServerApi Api(FakeHttp http, TestClock clock = null)
        {
            var api = new ServerApi(http, clock ?? new TestClock(), new MemoryFiles(), null, new TestLog())
            {
                Cloud = new TestCloud(), RecoveryPath = "user://support_recovery.json", BonusPath = "user://support_bonus.json",
            };
            api.ShownForTests = () => false;
            api.CfgT = 1.0e9;
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        static GDict Msg(string who, long at, string words) => Dict("who", who, "at", at, "words", words);

        static GDict Ticket(long id, string state, long upd, bool unread = false, string topic = "payment", string refId = "", params object[] msgs) =>
            Dict("id", id, "topic", topic, "ref", refId, "state", state, "at", upd - HOUR, "upd", upd, "unread", unread,
                "msgs", msgs.Length > 0 ? List(msgs) : List(Msg("me", upd - HOUR, "Where are my coins?")));

        // ------------------------------------------------------------------ the topics

        [Test]
        public void The_Eight_Topics_In_The_Pages_Order_And_Each_Helps_At_Once()
        {
            var codes = new List<string>();
            var words = new List<string>();
            foreach (KeyValuePair<string, string> t in SupportRules.TOPICS)
            {
                codes.Add(t.Key);
                words.Add(t.Value);
                Assert.That(SupportRules.HelpOf(t.Key).Count, Is.InRange(2, 3), t.Key);
                foreach (string line in SupportRules.HelpOf(t.Key))
                    Assert.That(GStr.Length(line), Is.InRange(20, 140), line);
            }
            Assert.That(codes, Is.EqualTo(new[] { "payment", "withdraw", "room", "account", "bug", "privacy", "idea", "other" }), "(src/support.js TOPICS)");
            Assert.That(words, Is.EqualTo(new[]
            {
                "PAYMENT", "WITHDRAWAL", "PAID ROOM", "ACCOUNT", "BUG", "MY DATA & PRIVACY", "IDEA", "SOMETHING ELSE",
            }));
            Assert.That(SupportRules.TopicWord("a new server's"), Is.EqualTo("SOMETHING ELSE"));
            Assert.That(SupportRules.IsTopic("Payment"), Is.False);
            Assert.That(SupportRules.IsTopic(null), Is.False);
            Assert.That(SupportRules.HelpOf("x"), Is.Empty);
        }

        [TestCase("payment", "TELL US WHAT HAPPENED")]
        [TestCase("bug", "TELL US WHAT HAPPENED")]
        [TestCase("privacy", "TELL US WHAT YOU NEED")]
        [TestCase("idea", "TELL US YOUR IDEA")]
        [TestCase("other", "TELL US WHAT HAPPENED")]
        [TestCase("a new server's", "TELL US WHAT HAPPENED")]
        public void The_Box_Asks_For_What_The_Topic_Is_About(string topic, string head) => Assert.That(SupportRules.WordsHeadOf(topic), Is.EqualTo(head));

        // ------------------------------------------------------------------ the words

        [Test]
        public void The_Words_Are_Cleaned_As_The_Server_Cleans_Them()
        {
            Assert.That(SupportRules.CleanWords("  I paid   50 rupees \t twice "), Is.EqualTo("I paid 50 rupees twice"), "single spaces");
            Assert.That(SupportRules.CleanWords("one\r\ntwo\rthree \n four\u2028five"), Is.EqualTo("one\ntwo\nthree\nfour\nfive"), "its line breaks stay");
            Assert.That(SupportRules.CleanWords("one\n\n\n\n two\n"), Is.EqualTo("one\n\ntwo"), "one empty line in a row");
            Assert.That(SupportRules.CleanWords("a\u0000b\u0007c\u007f\u202Ed\uFEFF\u200Be\u00ADf"), Is.EqualTo("abcdef"), "what cannot be seen goes");
            Assert.That(SupportRules.CleanWords("\u3164\u115F\u034Fx\u180By\uFFA0"), Is.EqualTo("xy"), "fillers too");
            Assert.That(SupportRules.CleanWords("\uE000p\U000F0000q\U000E0041r"), Is.EqualTo("pqr"), "private use and tags");
            Assert.That(SupportRules.CleanWords(new string(new[] { 'a', '\uD800', 'b', '\uDC00' })), Is.EqualTo("ab"), "lone halves go");
            Assert.That(SupportRules.CleanWords("मेरे सिक्के नहीं आए"), Is.EqualTo("मेरे सिक्के नहीं आए"), "any script stays, marks too");
            Assert.That(SupportRules.CleanWords("क्\u200Dष ന്\u200D ক্\u200Cষ"), Is.EqualTo("क्\u200Dष ന്\u200D ক্\u200Cষ"), "with the joiners it is written with");
            Assert.That(SupportRules.CleanWords("\u2764\uFE0F \U0001F468\u200D\U0001F469\u200D\U0001F467"), Is.EqualTo("\u2764\uFE0F \U0001F468\u200D\U0001F469\u200D\U0001F467"), "emoji in one piece");
            Assert.That(SupportRules.CleanWords(null), Is.EqualTo(""));
            Assert.That(SupportRules.CleanWords(" \u200B \n "), Is.EqualTo(""));
        }

        /// A joiner or an emoji's mark stands only where it joins something: ten of them alone are no message.
        [Test]
        public void A_Joiner_That_Joins_Nothing_Goes()
        {
            Assert.That(SupportRules.CleanWords("\u200D\uFE0Fone \u200Ctwo\n\uFE0E three"), Is.EqualTo("one two\nthree"), "at the start, after a space, after a line break");
            Assert.That(SupportRules.CleanWords("a\u200D\uFE0F\u200D\u200C\uFE0Eb"), Is.EqualTo("a\u200D\uFE0Fb"), "two in a row at most");
            Assert.That(SupportRules.CleanWords("a \u200B\u200D\u200B\u200Db\n\u200D\nc"), Is.EqualTo("a b\n\nc"), "also between others that cannot be seen");
            Assert.That(SupportRules.CleanWords("\u2800a\u2800\u2800b \u2800"), Is.EqualTo("a b"), "Braille's blank is a space");
            foreach (string blank in new[] { "\u200C", "\u200D", "\uFE0F", "\u2800", "\u200D ", "\u2800\n" })
                Assert.That((SupportRules.CleanWords(Repeat(blank, 12)), SupportRules.Fits(Repeat(blank, 12)), SupportRules.CountText(Repeat(blank, 12))), Is.EqualTo(("", false, "0/500")));
        }

        [Test]
        public void Ten_To_500_Characters_As_The_Server_Counts_Them()
        {
            Assert.That((SupportRules.WORDS_MIN, SupportRules.WORDS_MAX), Is.EqualTo((10, 500)), "(src/support.js)");
            Assert.That(SupportRules.Fits("123456789"), Is.False);
            Assert.That(SupportRules.Fits("1234567890"), Is.True);
            Assert.That(SupportRules.Fits("  12345678  "), Is.False, "counted as cleaned");
            Assert.That(SupportRules.Fits(Repeat("x", 500) + "   "), Is.True);
            Assert.That(SupportRules.Fits(Repeat("x", 501)), Is.False);
            Assert.That(SupportRules.Fits(Repeat("\U0001F600", 500)), Is.True, "an emoji is one character");
            Assert.That(SupportRules.Fits(null), Is.False);
            Assert.That(SupportRules.CountText(""), Is.EqualTo("0/500"));
            Assert.That(SupportRules.CountText(" नमस्ते "), Is.EqualTo("6/500"));
            Assert.That(SupportRules.CountText(Repeat("\U0001F600", 501)), Is.EqualTo("501/500"));
        }

        [Test]
        public void The_Phone_Is_One_Line_Of_60_Characters()
        {
            Assert.That(SupportRules.DeviceText("  Maker\nModel 5 "), Is.EqualTo("Maker Model 5"));
            Assert.That(SupportRules.DeviceText(Repeat("m", 80)), Is.EqualTo(Repeat("m", 60)));
            Assert.That(SupportRules.DeviceText(null), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ what it is about

        static GDict Order(string oid, string state, string inr = "50.00", long coins = 50) =>
            Dict("oid", oid, "inr", inr, "coins", coins, "state", state, "utr", null, "pack", "p50", "created", NOW - 5 * HOUR);

        [Test]
        public void A_Payment_Picks_One_Of_The_Players_Orders()
        {
            List<object> tx = ServerApi.TxItems(
                List(Dict("at", NOW - HOUR, "kind", "buy", "d", 50L, "w", 0L, "ref", ORDER, "reason", "Coins bought (UPI ₹50.00)", "order", Order(ORDER, "paid")),
                    Dict("at", NOW - 2 * HOUR, "kind", "bonus", "d", 10L, "w", 0L, "ref", "", "reason", "Welcome bonus")),
                List(Order(ORDER2, "pending", "10.00", 10)));
            List<SupportPick> picks = SupportRules.PicksOf("payment", tx);
            var said = new List<string>();
            foreach (SupportPick p in picks)
                said.Add(p.Ref + "|" + p.Title + "|" + p.State + "|" + NotesRules.WhenText(p.At, NOW));
            Assert.That(said, Is.EqualTo(new[] { ORDER + "|₹50 FOR 50 COINS|PAID|TODAY, 6:05 PM", ORDER2 + "|₹10 FOR 10 COINS|PENDING|TODAY, 2:05 PM" }));
        }

        [Test]
        public void A_Withdrawal_Picks_One_Of_The_Players_Requests_Once()
        {
            GDict wd = Dict("upi", "name@bank", "state", "rejected", "note", "wrong UPI ID");
            List<object> tx = ServerApi.TxItems(List(
                Dict("at", NOW - HOUR, "kind", "withdraw_back", "d", 100L, "w", 100L, "ref", WITHDRAWAL, "reason", "Withdrawal rejected: wrong UPI ID", "withdrawal", wd),
                Dict("at", NOW - 3 * HOUR, "kind", "withdraw", "d", -100L, "w", -100L, "ref", WITHDRAWAL, "reason", "Withdrawal to name@bank (rejected)", "withdrawal", wd)), null);
            List<SupportPick> picks = SupportRules.PicksOf("withdraw", tx);
            Assert.That(picks.Count, Is.EqualTo(1), "the request and what came back are one withdrawal");
            Assert.That((picks[0].Ref, picks[0].Title, picks[0].State), Is.EqualTo((WITHDRAWAL, "100 DIAMONDS", "REJECTED")));
            Assert.That(picks[0].At, Is.EqualTo(NOW - 3 * HOUR), "when he asked for it");
        }

        [Test]
        public void A_Room_Picks_One_Of_The_Rooms_He_Paid_For()
        {
            List<object> tx = ServerApi.TxItems(List(
                Dict("at", NOW - HOUR, "kind", "refund", "d", 10L, "w", 0L, "ref", ROOM, "reason", "Refund: NIGHT ROOM (host closed the room)"),
                Dict("at", NOW - 2 * HOUR, "kind", "fee", "d", -10L, "w", 0L, "ref", ROOM, "reason", "Entry fee: NIGHT ROOM"),
                Dict("at", NOW - 3 * HOUR, "kind", "prize", "d", 18L, "w", 18L, "ref", ROOM2, "reason", "Prize won: DUEL: BEST (1)"),
                Dict("at", NOW - 4 * HOUR, "kind", "fee", "d", -10L, "w", 0L, "ref", ROOM2, "reason", "Entry fee: DUEL: BEST (1)"),
                Dict("at", NOW - 5 * HOUR, "kind", "fee", "d", -5L, "w", 0L, "ref", "aaaaaaaaaaaaaaaa", "reason", "Entry fee"),
                Dict("at", NOW - 6 * HOUR, "kind", "fee", "d", -5L, "w", 0L, "ref", "not a room's", "reason", "Entry fee")), null);
            List<SupportPick> picks = SupportRules.PicksOf("room", tx);
            var said = new List<string>();
            foreach (SupportPick p in picks)
                said.Add(p.Ref + "|" + p.Title + "|" + p.State + "|" + p.At);
            Assert.That(said, Is.EqualTo(new[]
            {
                ROOM + "|NIGHT ROOM|FEE BACK|" + (NOW - 2 * HOUR), ROOM2 + "|DUEL: BEST (1)|PRIZE WON|" + (NOW - 4 * HOUR),
                "aaaaaaaaaaaaaaaa|PAID ROOM|FEE PAID|" + (NOW - 5 * HOUR),
            }));
        }

        [Test]
        public void The_Newest_Six_And_None_For_The_Other_Topics()
        {
            var orders = new List<object>();
            for (int i = 0; i < 9; i++)
            {
                GDict o = Order("WA0123456789ABCDEF0123456" + GStr.Format("%d", (long)i), "expired");
                o["created"] = NOW - i * HOUR;
                orders.Add(o);
            }
            List<object> tx = ServerApi.TxItems(null, orders);
            Assert.That(SupportRules.PicksOf("payment", tx).Count, Is.EqualTo(6));
            Assert.That(SupportRules.PicksOf("payment", tx)[0].Ref, Does.EndWith("0"));
            foreach (string topic in new[] { "account", "bug", "privacy", "idea", "other", "", null })
            {
                Assert.That(SupportRules.HasPicks(topic), Is.False);
                Assert.That(SupportRules.PicksOf(topic, tx), Is.Empty);
            }
            Assert.That(SupportRules.PicksOf("payment", null), Is.Empty);
            Assert.That(new[] { SupportRules.PickLine("payment", 0, true), SupportRules.PickLine("withdraw", 0, true), SupportRules.PickLine("room", 0, true), SupportRules.PickLine("room", 1, true) }, Is.EqualTo(new[]
            {
                "No orders on this account.", "No withdrawals on this account.", "No paid rooms on this account.", "",
            }));
            Assert.That(new[] { SupportRules.PickLine("room", 0, false), SupportRules.PickLine("payment", 1, false) }, Is.EqualTo(new[]
            {
                "The list could not be loaded. You can write to us without it.", "The rest of the list could not be loaded.",
            }));
        }

        [TestCase(ORDER, ORDER, "ORDER WA01...4567")]
        [TestCase(WITHDRAWAL, WITHDRAWAL, "WITHDRAWAL WD01...CDEF")]
        [TestCase(ROOM, ROOM, "PAID ROOM 0123...CDEF")]
        [TestCase("WA0123", "", "")]
        [TestCase("wd0123456789abcdef", "", "")]
        [TestCase("0123456789ABCDEF", "", "")]
        [TestCase("", "", "")]
        [TestCase(null, "", "")]
        public void Only_An_Order_A_Withdrawal_Or_A_Room_Goes_Along(string id, string sent, string shown)
        {
            Assert.That(SupportRules.RefOf(id), Is.EqualTo(sent));
            Assert.That(SupportRules.RefText(id), Is.EqualTo(shown));
        }

        // ------------------------------------------------------------------ my questions

        [Test]
        public void The_Tickets_Are_Cleaned_And_The_Newest_Change_Comes_First()
        {
            SupportList a = SupportRules.ListOf(true, Dict("open_max", 2L, "left_today", 3L, "keep_days", 90L, "tickets", List(
                Ticket(4, "open", NOW - 5 * HOUR), Ticket(9, "answered", NOW - HOUR, true, "bug", ORDER, Msg("me", NOW - 3 * HOUR, "The game\nstops"), Msg("team", NOW - HOUR, "Thank you.\u0007"),
                    Msg("someone", NOW, "x"), Msg("team", NOW, "")), "x", null, Ticket(0, "open", NOW), Ticket(5, "a new one", NOW - 2 * HOUR, topic: "later")))
                , "", 200);
            Assert.That((a.Ok, a.Off, a.Text, a.OpenMax, a.LeftToday, a.KeepDays), Is.EqualTo((true, false, "", 2, 3, 90)));
            var said = new List<string>();
            foreach (SupportTicket t in a.Tickets)
                said.Add(t.Id + "|" + t.Topic + "|" + t.Ref + "|" + t.State + "|" + (t.Unread ? "new" : "") + "|" + t.Msgs.Count);
            Assert.That(said, Is.EqualTo(new[] { "9|bug|" + ORDER + "|answered|new|2", "5|later||open||1", "4|payment||open||1" }));
            Assert.That((a.Tickets[0].Msgs[0].Mine, a.Tickets[0].Msgs[0].Words), Is.EqualTo((true, "The game\nstops")));
            Assert.That((a.Tickets[0].Msgs[1].Mine, a.Tickets[0].Msgs[1].Words), Is.EqualTo((false, "Thank you.")));
            Assert.That(a.Tickets[0].LastAnswer, Is.EqualTo(NOW - HOUR), "what is marked read: up to the newest answer shown");
            Assert.That(a.Waiting, Is.EqualTo(2));
        }

        [TestCase("open", "WAITING FOR US", true)]
        [TestCase("answered", "ANSWERED", true)]
        [TestCase("closed", "CLOSED", false)]
        [TestCase("something new", "WAITING FOR US", true)]
        public void A_State_In_Words_And_Whether_He_Can_Still_Write(string state, string word, bool open)
        {
            Assert.That(SupportRules.StateWord(state), Is.EqualTo(word));
            Assert.That(SupportRules.CanReply(new SupportTicket { State = state }), Is.EqualTo(open));
            Assert.That(SupportRules.CanReply(null), Is.False);
        }

        [Test]
        public void A_New_Question_Waits_While_Two_Of_His_Do_And_After_The_Days_Last_One()
        {
            var a = new SupportList { Ok = true, OpenMax = 2, LeftToday = 3 };
            Assert.That(SupportRules.AskRefusal(a), Is.EqualTo(""));
            a.Tickets.Add(new SupportTicket { State = "open" });
            a.Tickets.Add(new SupportTicket { State = "answered" });
            Assert.That(SupportRules.AskRefusal(a), Is.EqualTo(""), "an answered one waits for nobody");
            a.Tickets.Add(new SupportTicket { State = "open" });
            Assert.That(SupportRules.AskRefusal(a), Is.EqualTo("YOUR OTHER QUESTIONS STILL WAIT FOR US. ADD TO ONE OF THEM, OR WAIT FOR THE ANSWER."));
            a.LeftToday = 0;
            Assert.That(SupportRules.AskRefusal(a), Is.EqualTo("NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW."));
            Assert.That(SupportRules.ReplyRefusal(a), Is.EqualTo("NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW."));
            Assert.That(SupportRules.ReplyRefusal(null), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ the calls

        static SupportSent Send(ServerApi api, long id = 0, string topic = "payment", string refId = "", string words = "Where are my coins?", string device = "Maker Model 5")
        {
            SupportSent got = null;
            api.SendSupport(id, topic, refId, words, device, a => got = a);
            Assert.That(got, Is.Not.Null, "answered");
            return got;
        }

        [Test]
        public void A_New_Question_Is_A_Signed_Post_Of_Exactly_Its_Body()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http);
            string ver = GStr.Format("%d", api.InstalledCode);
            http.Answer(200, Dict("ok", true, "id", 12L, "left_today", 4L));
            SupportSent a = Send(api, 0, "payment", ORDER, " I paid,\nno coins came \u0007");
            HttpReq r = http.Sent[0];
            Assert.That(r.Method + " " + FakeHttp.PathOf(r), Is.EqualTo("POST /v1/support/send"));
            Assert.That(r.Body, Is.EqualTo("{\"device\":\"Maker Model 5\",\"ref\":\"" + ORDER + "\",\"topic\":\"payment\",\"ver\":" + ver + ",\"words\":\"I paid,\\nno coins came\"}"));
            string signed = Wa1.SignedText("POST", SupportRules.SEND_PATH, FakeHttp.LongHeader(r, "X-WA-Ts"), r.Body);
            Assert.That(((TestCloud)api.Cloud).Verify(signed, FakeHttp.Headers(r)["X-WA-Sig"]), Is.True, "WA1: the phone's key signed this very request");
            Assert.That((a.Ok, a.Id, a.LeftToday, a.Text), Is.EqualTo((true, 12L, 4, "WE GOT IT. THE ANSWER COMES HERE WITHIN 7 DAYS.")));
        }

        [Test]
        public void One_More_Message_Names_Its_Question_And_No_Ref()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http);
            http.Answer(200, Dict("ok", true, "id", 12L, "left_today", 3L));
            Send(api, 12, "payment", ORDER, "They came now, thank you", "");
            Assert.That(http.Sent[0].Body, Is.EqualTo("{\"device\":\"\",\"id\":12,\"topic\":\"payment\",\"ver\":" + GStr.Format("%d", api.InstalledCode)
                + ",\"words\":\"They came now, thank you\"}"));
        }

        [Test]
        public void What_Cannot_Be_Sent_Never_Goes_Out()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http);
            foreach (SupportSent a in new[] { Send(api, words: "too short"), Send(api, topic: "nothing"), Send(api, words: Repeat("x", 501)), Send(api, id: -1) })
                Assert.That((a.Ok, a.Text), Is.EqualTo((false, "THIS MESSAGE COULD NOT BE SENT. CHANGE THE WORDS AND TRY AGAIN.")));
            Assert.That(http.Sent, Is.Empty);
        }

        [Test]
        public void Each_Answer_To_A_Message_Says_Its_Words()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http);
            var cases = new List<(int code, object body, string words)>
            {
                (404, Dict("ok", false, "err", "off"), "SUPPORT OPENS SOON. TRY AGAIN ANOTHER DAY."),
                (404, Dict("ok", false, "err", "route"), "SUPPORT OPENS SOON. TRY AGAIN ANOTHER DAY."),     // (a server from before SUPPORT)
                (400, Dict("ok", false, "err", "bad"), "THIS MESSAGE COULD NOT BE SENT. CHANGE THE WORDS AND TRY AGAIN."),
                (429, Dict("ok", false, "err", "support_day"), "NO MORE MESSAGES TODAY. WRITE AGAIN TOMORROW."),
                (409, Dict("ok", false, "err", "support_open"), "YOUR OTHER QUESTIONS STILL WAIT FOR US. ADD TO ONE OF THEM, OR WAIT FOR THE ANSWER."),
                (409, Dict("ok", false, "err", "support_closed"), "THIS QUESTION IS CLOSED. ASK A NEW ONE."),
                (503, Dict("ok", false, "err", "support_full"), "TOO MANY PLAYERS WROTE TO US TODAY. TRY AGAIN TOMORROW."),
                (503, "error code: 1027", "SERVERS BUSY UNTIL 05:30 IST: NOT SENT. YOUR WORDS ARE STILL HERE."),
                (429, Dict("ok", false, "err", "slow"), "NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN LATER."),
                (500, "<html>", "NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN LATER."),
            };
            foreach ((int code, object body, string words) in cases)
            {
                http.Answer(code, body);
                SupportSent a = Send(api);
                Assert.That((a.Ok, a.Text), Is.EqualTo((false, words)));
            }
            Assert.That(Send(api).Text, Is.EqualTo("NO INTERNET: NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN."), "(FakeHttp has no answer left)");
            using (new PhoneWithANetwork())
                Assert.That(Send(api).Text, Is.EqualTo("SERVER NOT REACHABLE: NOT SENT. YOUR WORDS ARE STILL HERE: TRY AGAIN."));
            http.Answer(403, Dict("ok", false, "err", "closed"));
            Assert.That(Send(api).Text, Is.EqualTo(CoinsTexts.MOVED_TEXT));
        }

        /// The foot of SUPPORT: the officer for complaints, and the mail address only once there is one (no hole, no "write to" nobody).
        [Test]
        public void A_Question_Has_The_Number_The_Server_Gave_It()
        {
            Assert.That(SupportRules.NumberText(12), Is.EqualTo("QUESTION 12"));
            Assert.That(SupportRules.NumberText(0), Is.EqualTo(""), "not sent yet: none");
        }

        [Test]
        public void The_Foot_Names_Who_Answers_Complaints()
        {
            Assert.That(SupportRules.Complaints("Asha Example", ""), Is.EqualTo("COMPLAINTS: Asha Example, GRIEVANCE OFFICER"));
            Assert.That(SupportRules.Complaints("Asha Example", "help@example.org"), Is.EqualTo("COMPLAINTS: Asha Example, GRIEVANCE OFFICER, help@example.org"));
        }

        [Test]
        public void The_Questions_Are_Read_And_The_Counts_Follow()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http);
            SupportList a = null;
            http.Answer(200, Dict("ok", true, "open_max", 2L, "left_today", 5L, "keep_days", 90L, "tickets", List(Ticket(9, "answered", NOW, true), Ticket(8, "closed", NOW - HOUR))));
            api.FetchSupport(x => a = x);
            Assert.That(http.Sent[0].Method + " " + FakeHttp.PathOf(http.Sent[0]), Is.EqualTo("GET /v1/support"));
            Assert.That((a.Ok, a.Tickets.Count, api.SupportUnread), Is.EqualTo((true, 2, 1)));

            http.Answer(200, Dict("ok", true, "unread", 0L));
            api.ReadSupport(9, NOW);
            Assert.That(http.Sent[1].Method + " " + FakeHttp.PathOf(http.Sent[1]), Is.EqualTo("POST /v1/support/read"));
            Assert.That(http.Sent[1].Body, Is.EqualTo(GStr.Format("{\"at\":%d,\"id\":9}", NOW)), "an answer that came since stays unread");
            Assert.That(api.SupportUnread, Is.EqualTo(0));

            http.Answer(404, Dict("ok", false, "err", "off"));
            api.FetchSupport(x => a = x);
            Assert.That((a.Ok, a.Off, a.Text, api.SupportUnread), Is.EqualTo((false, true, "SUPPORT OPENS SOON.", -1)));
            http.Answer(404, Dict("ok", false, "err", "route"));
            api.FetchSupport(x => a = x);
            Assert.That((a.Off, a.Text), Is.EqualTo((true, "SUPPORT OPENS SOON.")), "a server from before SUPPORT");
            var said = new List<string>();
            void Ask(ServerApi of = null) => (of ?? api).FetchSupport(x => said.Add((x.Shut ? "shut: " : "") + x.Text));
            Ask();
            http.Answer(503, "error code: 1027");
            Ask();
            http.Answer(500, Dict("ok", false, "err", "server"));
            Ask();
            http.Answer(403, Dict("ok", false, "err", "blocked"));
            Ask();
            http.Answer(403, Dict("ok", false, "err", "closed"));
            Ask(Api(http));                                                 // (another phone: a blocked account asks no more)
            Assert.That(said, Is.EqualTo(new[]
            {
                "NO INTERNET: YOUR QUESTIONS COULD NOT BE LOADED.", "SERVERS BUSY UNTIL 05:30 IST", "YOUR QUESTIONS COULD NOT BE LOADED. TRY AGAIN LATER.",
                "shut: THIS ACCOUNT IS BLOCKED.", "shut: " + CoinsTexts.MOVED_TEXT,
            }));
        }
    }
}
