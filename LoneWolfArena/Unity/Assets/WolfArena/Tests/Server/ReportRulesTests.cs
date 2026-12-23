// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): REPORT A PLAYER's rules (Server/ReportRules.cs, new
// in Unity: OWNER CHANGE 15 Dec): the reasons and places, the limits and the cleaning the game's server holds a report
// to, the request's body byte for byte, the sheet's words for every answer and MY REPORTS' rows.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class ReportRulesTests
    {
        const string THEM = "0123456789abcdef0123456789abcdef";
        const string ME = "fedcba9876543210fedcba9876543210";
        const long NOW = 1797341700000;         // 2026-12-15 13:35 UTC
        const long HOUR = 3600000;

        static ReportTarget Target(string ctx = ReportRules.CTX_MATCH, string ctxId = "", long ctxT = 0, params string[] lines) =>
            new ReportTarget { Id = THEM, Name = "Wolf", Ctx = ctx, CtxId = ctxId, CtxT = ctxT, Lines = new List<string>(lines) };

        static string Repeat(string s, int n)
        {
            var b = new System.Text.StringBuilder();
            for (int i = 0; i < n; i++)
                b.Append(s);
            return b.ToString();
        }

        // ------------------------------------------------------------------ reasons and places

        [Test]
        public void The_Reasons_In_The_Sheets_Order()
        {
            var codes = new List<string>();
            var words = new List<string>();
            foreach (KeyValuePair<string, string> r in ReportRules.REASONS)
            {
                codes.Add(r.Key);
                words.Add(r.Value);
            }
            Assert.That(codes, Is.EqualTo(new[] { "cheat", "abuse_chat", "abuse_voice", "name", "leaving", "other" }));
            Assert.That(words, Is.EqualTo(new[]
            {
                "CHEATING OR HACKS", "ABUSIVE CHAT", "ABUSIVE VOICE CHAT", "OFFENSIVE NAME", "QUITTING MATCHES ON PURPOSE",
                "SOMETHING ELSE",
            }));
            Assert.That(ReportRules.IsReason("cheat"), Is.True);
            Assert.That(ReportRules.IsReason("CHEAT"), Is.False);
            Assert.That(ReportRules.IsReason(null), Is.False);
            Assert.That(ReportRules.LabelOf("speed"), Is.EqualTo(""));
            Assert.That(ReportRules.RowReason("speed"), Is.EqualTo("SOMETHING ELSE"));
            Assert.That(ReportRules.RowReason("name"), Is.EqualTo("OFFENSIVE NAME"));
        }

        [Test]
        public void The_Places_A_Report_Comes_From()
        {
            Assert.That(ReportRules.CONTEXTS, Is.EqualTo(new[] { "match", "room", "history", "card", "chat" }));
            Assert.That(ReportRules.IsContext("chat"), Is.True);
            Assert.That(ReportRules.IsContext("lobby"), Is.False);
            Assert.That(ReportRules.IsContext(null), Is.False);
        }

        [Test]
        public void A_Places_Id_Is_What_The_Server_Takes_Or_Nothing()
        {
            Assert.That(ReportRules.CtxIdOf("room-42-AbC"), Is.EqualTo("room-42-AbC"));
            Assert.That(ReportRules.CtxIdOf("0123456789abcdef"), Is.EqualTo("0123456789abcdef"));
            Assert.That(ReportRules.CtxIdOf(Repeat("a", 64)), Is.EqualTo(Repeat("a", 64)));
            Assert.That(ReportRules.CtxIdOf(Repeat("a", 65)), Is.EqualTo(""));
            Assert.That(ReportRules.CtxIdOf("room_pass"), Is.EqualTo(""), "no _ (a room's pass follows one)");
            Assert.That(ReportRules.CtxIdOf("a b"), Is.EqualTo(""));
            Assert.That(ReportRules.CtxIdOf("é"), Is.EqualTo(""));
            Assert.That(ReportRules.CtxIdOf(""), Is.EqualTo(""));
            Assert.That(ReportRules.CtxIdOf(null), Is.EqualTo(""));
        }

        [Test]
        public void Only_Another_Real_Player_Can_Be_Reported()
        {
            Assert.That(ReportRules.CanReport(THEM, ME), Is.True);
            Assert.That(ReportRules.CanReport(ME, ME), Is.False, "never yourself");
            Assert.That(ReportRules.CanReport(THEM, null), Is.True);
            Assert.That(ReportRules.CanReport("0123456789ABCDEF0123456789ABCDEF", ME), Is.False, "lower case only");
            Assert.That(ReportRules.CanReport(THEM.Substring(1), ME), Is.False);
            Assert.That(ReportRules.CanReport("bot_1", ME), Is.False);
            Assert.That(ReportRules.CanReport(null, ME), Is.False);
            Assert.That(ReportRules.CanSend(Target(), "cheat", ME), Is.True);
            Assert.That(ReportRules.CanSend(Target(), "", ME), Is.False, "a reason first");
            Assert.That(ReportRules.CanSend(Target("lobby"), "cheat", ME), Is.False);
            Assert.That(ReportRules.CanSend(null, "cheat", ME), Is.False);
            Assert.That(ReportRules.CanSend(Target(), "cheat", THEM), Is.False);
        }

        // ------------------------------------------------------------------ cleaning and limits

        [Test]
        public void Cleaning_Keeps_What_The_Server_Keeps()
        {
            Assert.That(ReportRules.CleanWords("  he aims through walls  "), Is.EqualTo("he aims through walls"));
            Assert.That(ReportRules.CleanWords("a\u0000b\u0007c\u007f"), Is.EqualTo("abc"), "controls go");
            Assert.That(ReportRules.CleanWords("one\ntwo\tthree\r\n"), Is.EqualTo("one two three"), "breaks become spaces");
            Assert.That(ReportRules.CleanWords("\u2028x\u2029y"), Is.EqualTo("x y"));
            Assert.That(ReportRules.CleanWords("a\u200Db\u200Bc\uFEFF"), Is.EqualTo("abc"), "format characters go");
            Assert.That(ReportRules.CleanWords("x\U000E0041y"), Is.EqualTo("xy"), "a tag character (a pair) goes");
            Assert.That(ReportRules.CleanWords("\uE000p\U000F0000q"), Is.EqualTo("pq"), "private use goes");
            Assert.That(ReportRules.CleanWords(new string(new[] { 'a', '\uD800', 'b', '\uDC00' })), Is.EqualTo("ab"), "lone halves go");
            Assert.That(ReportRules.CleanWords("gg 😀"), Is.EqualTo("gg 😀"), "an emoji stays");
            Assert.That(ReportRules.CleanWords("नमस्ते भाई"), Is.EqualTo("नमस्ते भाई"), "any script stays, marks too");
            Assert.That(ReportRules.CleanWords(null), Is.EqualTo(""));
            Assert.That(ReportRules.CleanWords(" \u200B "), Is.EqualTo(""));
        }

        [Test]
        public void The_Words_Are_200_Characters_At_Most()
        {
            Assert.That(ReportRules.CleanWords(Repeat("x", 250)), Is.EqualTo(Repeat("x", 200)));
            Assert.That(ReportRules.CleanWords(Repeat("x", 200)), Is.EqualTo(Repeat("x", 200)));
            string emoji = "😀";
            string cut = ReportRules.CleanWords(Repeat("x", 199) + emoji + emoji);
            Assert.That(cut, Is.EqualTo(Repeat("x", 199) + emoji), "code points, as the server counts");
            Assert.That(GStr.Length(cut), Is.EqualTo(200));
            Assert.That(ReportRules.CleanWords("     " + Repeat("x", 200)), Is.EqualTo(Repeat("x", 200)), "leading spaces do not count");
            Assert.That(ReportRules.CleanWords(Repeat("x", 199) + " y"), Is.EqualTo(Repeat("x", 199)), "no space left at the cut");
            Assert.That(ReportRules.CountText(""), Is.EqualTo("0/200"));
            Assert.That(ReportRules.CountText("ab" + emoji), Is.EqualTo("3/200"));
            Assert.That(ReportRules.CountText(Repeat("x", 230)), Is.EqualTo("200/200"));
        }

        [Test]
        public void Chat_Lines_Go_With_A_Chat_Report_Only()
        {
            ReportTarget chat = Target(ReportRules.CTX_CHAT, "", 0, "one", " ", "two", "three", "four", "five", "six\u0000");
            Assert.That(ReportRules.LinesOf(chat), Is.EqualTo(new[] { "two", "three", "four", "five", "six" }), "the newest 5, oldest first");
            Assert.That(ReportRules.LinesOf(Target(ReportRules.CTX_CHAT, "", 0, Repeat("y", 130))), Is.EqualTo(new[] { Repeat("y", 120) }));
            foreach (string ctx in new[] { "match", "room", "history", "card" })
                Assert.That(ReportRules.LinesOf(Target(ctx, "", 0, "one", "two")), Is.Empty, ctx);
            Assert.That(ReportRules.LinesOf(new ReportTarget { Ctx = "chat", Lines = null }), Is.Empty);
            Assert.That(ReportRules.LinesOf(null), Is.Empty);
        }

        [Test]
        public void When_It_Happened_Goes_On_The_Servers_Clock_Or_As_Now()
        {
            long offset = 90000;                // the server is 90 s ahead of this phone
            Assert.That(ReportRules.CtxTime(0, NOW, offset), Is.EqualTo(0));
            Assert.That(ReportRules.CtxTime(NOW - 5 * 60000, NOW, offset), Is.EqualTo(NOW - 5 * 60000 + offset));
            Assert.That(ReportRules.CtxTime(NOW, NOW, offset), Is.EqualTo(NOW + offset));
            Assert.That(ReportRules.CtxTime(NOW + 60000, NOW, offset), Is.EqualTo(0), "ahead of now: a wrong clock, now");
            long oldest = NOW - ReportRules.CTX_T_PAST_MS + ReportRules.CTX_T_MARGIN_MS;
            Assert.That(ReportRules.CtxTime(oldest, NOW, 0), Is.EqualTo(oldest));
            Assert.That(ReportRules.CtxTime(oldest - 1, NOW, 0), Is.EqualTo(0), "too old for the server: now");
            Assert.That(ReportRules.CtxTime(NOW - 40 * ReportRules.DAY_MS, NOW, 0), Is.EqualTo(0));
            Assert.That(ReportRules.CtxTime(-5, NOW, 0), Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ the body, byte for byte

        [Test]
        public void A_Match_Report_Body()
        {
            ReportTarget t = Target(ReportRules.CTX_MATCH, "room-7f3a", NOW - HOUR);
            string json = GodotJson.Stringify(ReportRules.Body(t, "cheat", "  he aims through walls\n", NOW - HOUR));
            Assert.That(json, Is.EqualTo("{\"ctx\":\"match\",\"ctx_id\":\"room-7f3a\",\"ctx_t\":1797338100000,\"reason\":\"cheat\","
                + "\"target\":\"" + THEM + "\",\"words\":\"he aims through walls\"}"));
        }

        [Test]
        public void A_Room_Report_With_A_Bad_Id_And_No_Time()
        {
            ReportTarget t = Target(ReportRules.CTX_ROOM, "room_pass", 0, "a line");
            string json = GodotJson.Stringify(ReportRules.Body(t, "name", "", 0));
            Assert.That(json, Is.EqualTo("{\"ctx\":\"room\",\"ctx_id\":\"\",\"ctx_t\":0,\"reason\":\"name\",\"target\":\"" + THEM
                + "\",\"words\":\"\"}"), "no lines outside a chat report");
        }

        [Test]
        public void A_Chat_Report_Body_Carries_The_Lines()
        {
            ReportTarget t = Target(ReportRules.CTX_CHAT, "", 0, "you are trash", "", "uninstall");
            string json = GodotJson.Stringify(ReportRules.Body(t, "abuse_chat", "every match", 0));
            Assert.That(json, Is.EqualTo("{\"ctx\":\"chat\",\"ctx_id\":\"\",\"ctx_t\":0,\"lines\":[\"you are trash\",\"uninstall\"],"
                + "\"reason\":\"abuse_chat\",\"target\":\"" + THEM + "\",\"words\":\"every match\"}"));
            ReportTarget silent = Target(ReportRules.CTX_CHAT, "", 0, " ", "\u200B");
            Assert.That(ReportRules.Body(silent, "abuse_chat", "", 0).Has("lines"), Is.False, "no lines: no key");
        }

        // ------------------------------------------------------------------ the sheet's words

        [Test]
        public void The_Sheets_Words()
        {
            Assert.That(ReportRules.Title("Wolf"), Is.EqualTo("REPORT WOLF"));
            Assert.That(ReportRules.Title(""), Is.EqualTo("REPORT A PLAYER"));
            Assert.That(ReportRules.Title(null), Is.EqualTo("REPORT A PLAYER"));
            Assert.That(ReportRules.BlockText("Wolf"), Is.EqualTo("ALSO BLOCK WOLF"));
            Assert.That(ReportRules.WORDS_HEAD, Is.EqualTo("TELL US MORE (OPTIONAL)"));
            Assert.That(ReportRules.LINES_HEAD, Is.EqualTo("ADD THEIR LAST MESSAGES (UP TO 5)"));
            Assert.That(ReportRules.SENDING, Is.EqualTo("SENDING..."));
        }

        static ReportAnswer Answer(bool ok, string json, string err, int code) =>
            ReportRules.AnswerOf(ok, (GDict)GodotJson.ParseString(json), err, code);

        [Test]
        public void Each_Answer_Has_Its_Line()
        {
            ReportAnswer sent = Answer(true, "{\"ok\":true,\"again\":false,\"id\":7,\"now\":1}", "", 200);
            Assert.That(sent.Ok && !sent.Again && sent.Id == 7, Is.True);
            Assert.That(sent.Text, Is.EqualTo("THANKS. WE GOT YOUR REPORT. MY REPORTS SHOWS WHAT HAPPENS."));
            ReportAnswer again = Answer(true, "{\"ok\":true,\"again\":true,\"now\":1}", "", 200);
            Assert.That(again.Ok && again.Again && again.Id == 0, Is.True);
            Assert.That(again.Text, Is.EqualTo("YOU ALREADY REPORTED THIS PLAYER FOR THIS."));
            Assert.That(Answer(false, "{\"ok\":false,\"err\":\"reports\"}", "reports", 429).Text,
                Is.EqualTo("YOU SENT TOO MANY REPORTS TODAY. TRY AGAIN TOMORROW."));
            Assert.That(Answer(false, "{\"ok\":false,\"err\":\"player\"}", "player", 404).Text, Is.EqualTo("THIS PLAYER NO LONGER EXISTS."));
            Assert.That(Answer(false, "{\"ok\":false,\"err\":\"busy\"}", "busy", 503).Text, Is.EqualTo("REPORTS ARE PAUSED. TRY AGAIN LATER."));
            Assert.That(Answer(false, "{}", "net", 0).Text, Is.EqualTo("NO INTERNET: YOUR REPORT WAS NOT SENT."));
            Assert.That(Answer(false, "{}", "", 0).Err, Is.EqualTo("net"));
            Assert.That(Answer(false, "{}", "", 0).Text, Is.EqualTo("NO INTERNET: YOUR REPORT WAS NOT SENT."));
            Assert.That(Answer(false, "{}", ServerApi.DAY_CAP_ERR, 429).Text, Is.EqualTo("SERVERS BUSY UNTIL 05:30 IST: YOUR REPORT WAS NOT SENT."),
                "Cloudflare's daily cap page: not the phone's internet");
            foreach ((string err, int code) in new[]
            {
                ("maintenance", 503), ("slow", 429), ("bad", 400), ("self", 409), ("blocked", 403), ("server_full", 0), ("busy", 429),
            })
                Assert.That(Answer(false, "{}", err, code).Text, Is.EqualTo("YOUR REPORT WAS NOT SENT. TRY AGAIN LATER."), err);
        }

        // ------------------------------------------------------------------ MY REPORTS

        static List<ReportRow> Rows(string json) => ReportRules.RowsOf(GodotJson.ParseString(json));

        [Test]
        public void My_Reports_Rows_The_Newest_First()
        {
            List<ReportRow> rows = Rows("[{\"id\":3,\"name\":\"Wolf\",\"reason\":\"cheat\",\"at\":1797000000000,\"state\":\"received\"},"
                + "{\"id\":9,\"name\":\"\",\"reason\":\"name\",\"at\":1797300000000,\"state\":\"action\"},"
                + "{\"id\":5,\"name\":\"Ace\",\"reason\":\"speed\",\"at\":1797000000000,\"state\":\"no_violation\"},"
                + "{\"id\":0,\"name\":\"x\",\"reason\":\"cheat\",\"at\":1,\"state\":\"closed\"},"
                + "{\"name\":\"x\",\"reason\":\"cheat\",\"at\":1797000000000},\"junk\",7]");
            Assert.That(rows.ConvertAll(r => r.Id), Is.EqualTo(new long[] { 9, 5, 3 }));
            Assert.That(ReportRules.RowName(rows[0]), Is.EqualTo("A PLAYER"), "a deleted account");
            Assert.That(ReportRules.RowName(rows[1]), Is.EqualTo("ACE"));
            Assert.That(ReportRules.RowReason(rows[1].Reason), Is.EqualTo("SOMETHING ELSE"));
            Assert.That(ReportRules.RowReason(rows[2].Reason), Is.EqualTo("CHEATING OR HACKS"));
            Assert.That(Rows("{}"), Is.Empty);
            Assert.That(ReportRules.RowsOf(null), Is.Empty);
            Assert.That(Rows("[]"), Is.Empty);
        }

        [Test]
        public void My_Reports_Shows_At_Most_20()
        {
            var b = new System.Text.StringBuilder("[");
            for (int i = 1; i <= 25; i++)
                b.Append(i > 1 ? "," : "").Append("{\"id\":").Append(i).Append(",\"name\":\"p\",\"reason\":\"other\",\"at\":")
                    .Append(1797000000000L + i).Append(",\"state\":\"received\"}");
            List<ReportRow> rows = Rows(b.Append("]").ToString());
            Assert.That(rows.Count, Is.EqualTo(20));
            Assert.That(rows[0].Id, Is.EqualTo(25));
            Assert.That(rows[19].Id, Is.EqualTo(6));
        }

        [Test]
        public void The_Four_States()
        {
            Assert.That(ReportRules.StateWord("received"), Is.EqualTo("RECEIVED"));
            Assert.That(ReportRules.StateWord("action"), Is.EqualTo("ACTION TAKEN"));
            Assert.That(ReportRules.StateWord("no_violation"), Is.EqualTo("NO VIOLATION FOUND"));
            Assert.That(ReportRules.StateWord("closed"), Is.EqualTo("CLOSED"));
            Assert.That(ReportRules.StateWord("later"), Is.EqualTo("RECEIVED"), "an unknown state waits");
            Assert.That(ReportRules.StateTone("received"), Is.EqualTo(ReportTone.Grey));
            Assert.That(ReportRules.StateTone("action"), Is.EqualTo(ReportTone.Green));
            Assert.That(ReportRules.StateTone("no_violation"), Is.EqualTo(ReportTone.White));
            Assert.That(ReportRules.StateTone("closed"), Is.EqualTo(ReportTone.Grey));
            Assert.That(ReportRules.StateTone(null), Is.EqualTo(ReportTone.Grey));
            Assert.That(ReportRules.MY_FOOTER, Is.EqualTo("WE NEVER TELL A PLAYER WHO REPORTED THEM."));
            Assert.That(ReportRules.MY_EMPTY, Is.EqualTo("NO REPORTS IN THE LAST 30 DAYS."));
        }

        [Test]
        public void A_Rows_Day_Is_Indias()
        {
            Assert.That(ReportRules.DayText(1797618540000), Is.EqualTo("18 DEC 2026"), "18:29 UTC: 23:59 IST");
            Assert.That(ReportRules.DayText(1797618660000), Is.EqualTo("19 DEC 2026"), "18:31 UTC: 00:01 IST the next day");
            Assert.That(ReportRules.DayText(1799093100000), Is.EqualTo("5 JAN 2027"));
            Assert.That(ReportRules.DayText(0), Is.EqualTo(""));
        }
    }
}
