// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the INBOX (Server/NotesRules.cs, ServerApi.Notes.cs,
// new in Unity: OWNER CHANGE 23 Dec): the messages as the page shows them (cleaned, the newest first, their day and time in
// India's clock, where a tap leads), the counts of the lobby's answer (absent: that part of the page is off) and the two
// calls through the game's ServerApi on FakeHttp, with the page's words for every answer.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class NotesRulesTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const long NOW = 1797341700000;         // 15 Dec 2026, 19:05 in India (13:35 UTC)
        const long HOUR = 3600000;
        const long DAY = 24 * HOUR;

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static List<object> List(params object[] items) => new List<object>(items);

        static GDict Note(string id, long at, string title = "Coins added", string body = "10 coins are in your wallet.", string go = "coins", bool read = false) =>
            Dict("id", id, "kind", "paid", "title", title, "body", body, "go", go, "at", at, "read", read);

        static ServerApi Api(FakeHttp http, TestClock clock)
        {
            var api = new ServerApi(http, clock, new MemoryFiles(), null, new TestLog())
            {
                Cloud = new TestCloud(), RecoveryPath = "user://notes_recovery.json", BonusPath = "user://notes_bonus.json",
            };
            api.ShownForTests = () => false;
            api.CfgT = 1.0e9;
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        static NotesAnswer Fetch(ServerApi api)
        {
            NotesAnswer got = null;
            api.FetchNotes(a => got = a);
            Assert.That(got, Is.Not.Null, "answered");
            return got;
        }

        // ------------------------------------------------------------------ the counts

        [Test]
        public void A_Count_Is_Its_Number_Up_To_Nine_And_Nothing_For_None()
        {
            Assert.That(NotesRules.CountText(-1), Is.EqualTo(""), "that part is off");
            Assert.That(NotesRules.CountText(0), Is.EqualTo(""));
            Assert.That(NotesRules.CountText(1), Is.EqualTo("1"));
            Assert.That(NotesRules.CountText(9), Is.EqualTo("9"));
            Assert.That(NotesRules.CountText(10), Is.EqualTo("9+"), "the server counts to 10");
            Assert.That(NotesRules.CountText(20), Is.EqualTo("9+"));
        }

        [Test]
        public void A_Part_The_Lobbys_Answer_Does_Not_Name_Is_Off()
        {
            Assert.That(NotesRules.UnreadOf(null), Is.EqualTo(-1));
            Assert.That(NotesRules.UnreadOf("3"), Is.EqualTo(-1));
            Assert.That(NotesRules.UnreadOf(Dict()), Is.EqualTo(0), "on, nothing counted");
            Assert.That(NotesRules.UnreadOf(Dict("unread", 3L, "n", 12L, "c", 0L)), Is.EqualTo(3));
            Assert.That(NotesRules.UnreadOf(Dict("unread", 3.0)), Is.EqualTo(3), "(a number of JSON's)");
            Assert.That(NotesRules.UnreadOf(Dict("unread", 99L)), Is.EqualTo(10));
            Assert.That(NotesRules.UnreadOf(Dict("unread", -4L)), Is.EqualTo(0));
            Assert.That(NotesRules.UnreadOf(Dict("unread", "x")), Is.EqualTo(0));
        }

        [Test]
        public void The_Lobbys_Poll_Says_The_Version_And_Brings_Both_Counts()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestClock());
            Assert.That((api.InboxUnread, api.SupportUnread), Is.EqualTo((-1, -1)), "not asked yet: both parts off");
            http.Answer(200, Dict("ok", true, "coins", 5L, "now", 1L, "inbox", Dict("unread", 2L, "n", 7L, "c", 0L), "support", Dict("unread", 1L)));
            api.PollLobby();
            Assert.That(FakeHttp.PathOf(http.Sent[0]), Is.EqualTo("/v1/lobby?since=0&v=" + GStr.Format("%d", api.InstalledCode)),
                "the server counts the messages for this version of the game");
            Assert.That((api.InboxUnread, api.SupportUnread), Is.EqualTo((2, 1)));
            api.PollLobby();
            Assert.That((api.InboxUnread, api.SupportUnread), Is.EqualTo((2, 1)), "no answer: as they were");
            http.Answer(200, Dict("ok", true, "coins", 5L, "now", 2L, "support", Dict("unread", 0L)));
            api.PollLobby();
            Assert.That((api.InboxUnread, api.SupportUnread), Is.EqualTo((-1, 0)), "the owner switched the INBOX off");
        }

        [Test]
        public void Delete_My_Data_Forgets_The_Counts_Of_The_Old_Account()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestClock());
            http.Answer(200, Dict("ok", true, "coins", 5L, "now", 1L, "inbox", Dict("unread", 2L), "support", Dict("unread", 1L)));
            api.PollLobby();
            Assert.That((api.InboxUnread, api.SupportUnread), Is.EqualTo((2, 1)));
            api.Forget();
            Assert.That((api.InboxUnread, api.SupportUnread), Is.EqualTo((-1, -1)), "the new account has not been asked for yet");
        }

        // ------------------------------------------------------------------ the messages

        [Test]
        public void The_Messages_Are_Cleaned_And_The_Newest_Comes_First()
        {
            List<NoteRow> rows = NotesRules.RowsOf(List(
                Note("n3", NOW - 3 * HOUR), Note("c9", NOW - HOUR, "  Server work\n", "Tonight\u0007 at 11 PM.  ", "inbox", true), "nothing", null,
                Note("", NOW), Note("n4", 0), Dict("id", "n5", "at", NOW), Dict("id", 6L, "at", NOW, "title", "x"), Note("n8", NOW - HOUR, "Second", "of one time", "tx")));
            var said = new List<string>();
            foreach (NoteRow r in rows)
                said.Add(r.Id + "|" + r.Title + "|" + r.Body + "|" + r.Go + "|" + (r.Read ? "read" : "new"));
            Assert.That(said, Is.EqualTo(new[]
            {
                "c9|Server work|Tonight  at 11 PM.|inbox|read", "n8|Second|of one time|tx|new", "n3|Coins added|10 coins are in your wallet.|coins|new",
            }));
            Assert.That(NotesRules.RowsOf(null), Is.Empty);
            Assert.That(NotesRules.RowsOf("x"), Is.Empty);
        }

        [Test]
        public void A_List_Is_100_Messages_At_Most()
        {
            var many = new List<object>();
            for (int i = 1; i <= 130; i++)
                many.Add(Note("n" + GStr.Format("%d", (long)i), NOW + i));
            List<NoteRow> rows = NotesRules.RowsOf(many);
            Assert.That(rows.Count, Is.EqualTo(100));
            Assert.That(rows[0].Id, Is.EqualTo("n130"));
        }

        [Test]
        public void The_Day_And_Time_Are_Indias()
        {
            Assert.That(NotesRules.WhenText(NOW, NOW), Is.EqualTo("TODAY, 7:05 PM"));
            Assert.That(NotesRules.WhenText(NOW - 19 * HOUR, NOW), Is.EqualTo("TODAY, 12:05 AM"));
            Assert.That(NotesRules.WhenText(NOW - 20 * HOUR, NOW), Is.EqualTo("YESTERDAY, 11:05 PM"), "the day changes at India's midnight");
            Assert.That(NotesRules.WhenText(NOW - DAY - 7 * HOUR, NOW), Is.EqualTo("YESTERDAY, 12:05 PM"));
            Assert.That(NotesRules.WhenText(NOW - 2 * DAY, NOW), Is.EqualTo("13 DEC, 7:05 PM"));
            Assert.That(NotesRules.WhenText(NOW - 400 * DAY, NOW), Is.EqualTo("10 NOV 2025, 7:05 PM"), "another year says so");
            Assert.That(NotesRules.WhenText(NOW + 3 * DAY, NOW), Is.EqualTo("18 DEC, 7:05 PM"), "a phone's clock behind the server's");
            Assert.That(NotesRules.WhenText(0, NOW), Is.EqualTo(""));
        }

        [TestCase("coins", NoteGo.Coins, "")]
        [TestCase("tx", NoteGo.Transactions, "")]
        [TestCase("update", NoteGo.Update, "")]
        [TestCase("room:0123456789abcdef", NoteGo.Room, "0123456789abcdef")]
        [TestCase("cup:0123456789abcdef", NoteGo.Cup, "0123456789abcdef")]
        [TestCase("cup:0123456789abcdeg", NoteGo.None, "")]
        [TestCase("cup:", NoteGo.None, "")]
        [TestCase("cap:0123456789abcdef", NoteGo.None, "")]
        [TestCase("room:0123456789ABCDEF", NoteGo.None, "")]
        [TestCase("room:", NoteGo.None, "")]
        [TestCase("room", NoteGo.None, "")]
        [TestCase("inbox", NoteGo.None, "")]
        [TestCase("", NoteGo.None, "")]
        [TestCase(null, NoteGo.None, "")]
        [TestCase("https://elsewhere.example", NoteGo.None, "")]
        public void A_Tap_Leads_Only_To_A_Page_Of_The_Game(string go, NoteGo page, string room)
        {
            Assert.That(NotesRules.GoOf(go, out string tid), Is.EqualTo(page));
            Assert.That(tid, Is.EqualTo(room));
        }

        // ------------------------------------------------------------------ the two calls

        [Test]
        public void The_Inbox_Is_Asked_For_This_Version_And_Marked_Read_Up_To_What_Was_Shown()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestClock());
            string v = "?v=" + GStr.Format("%d", api.InstalledCode);
            http.Answer(200, Dict("ok", true, "notes", List(Note("n7", NOW), Note("c2", NOW - HOUR, read: true)), "unread", 1L, "n", 7L, "c", NOW - HOUR, "keep_days", 30L));
            NotesAnswer a = Fetch(api);
            Assert.That(http.Sent[0].Method + " " + FakeHttp.PathOf(http.Sent[0]), Is.EqualTo("GET /v1/notes" + v));
            Assert.That((a.Ok, a.Off, a.Text, a.Rows.Count, a.N, a.C, a.KeepDays), Is.EqualTo((true, false, "", 2, 7L, NOW - HOUR, 30)));
            Assert.That(api.InboxUnread, Is.EqualTo(1), "the count follows the list");

            http.Answer(200, Dict("ok", true, "unread", 0L));
            api.ReadNotes(a.N, a.C);
            Assert.That(http.Sent[1].Method + " " + FakeHttp.PathOf(http.Sent[1]), Is.EqualTo("POST /v1/notes/read" + v));
            Assert.That(http.Sent[1].Body, Is.EqualTo(GStr.Format("{\"c\":%d,\"n\":7}", NOW - HOUR)));
            Assert.That(api.InboxUnread, Is.EqualTo(0));
            api.ReadNotes(8, 0);
            Assert.That(api.InboxUnread, Is.EqualTo(0), "no answer: the count stays");
        }

        [Test]
        public void Each_Answer_Says_Its_Words()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestClock());
            http.Answer(200, Dict("ok", true, "unread", 1L, "notes", List()));
            Fetch(api);
            Assert.That(api.InboxUnread, Is.EqualTo(1));
            http.Answer(404, Dict("ok", false, "err", "off"));
            NotesAnswer off = Fetch(api);
            Assert.That((off.Ok, off.Off, off.Rows.Count), Is.EqualTo((false, true, 0)));
            Assert.That(api.InboxUnread, Is.EqualTo(-1), "the tab is not there");
            http.Answer(200, Dict("ok", true, "unread", 1L, "notes", List()));
            Fetch(api);
            http.Answer(404, Dict("ok", false, "err", "route"));
            Assert.That((Fetch(api).Off, api.InboxUnread), Is.EqualTo((true, -1)), "a server from before the INBOX has no such page");
            Assert.That(Fetch(api).Text, Is.EqualTo("NO INTERNET: YOUR MESSAGES COULD NOT BE LOADED."));
            using (new PhoneWithANetwork())
                Assert.That(Fetch(api).Text, Is.EqualTo("SERVER NOT REACHABLE: YOUR MESSAGES COULD NOT BE LOADED."));
            http.Answer(503, "error code: 1027");
            Assert.That(Fetch(api).Text, Is.EqualTo("SERVERS BUSY UNTIL 05:30 IST"));
            http.Answer(500, Dict("ok", false, "err", "server"));
            Assert.That(Fetch(api).Text, Is.EqualTo("YOUR MESSAGES COULD NOT BE LOADED. TRY AGAIN LATER."));
            http.Answer(503, Dict("ok", false, "err", "maintenance"));
            Assert.That(Fetch(api).Text, Is.EqualTo("THE SERVER IS BEING WORKED ON. TRY AGAIN LATER."));
            http.Answer(403, Dict("ok", false, "err", "blocked"));
            Assert.That(Fetch(api).Text, Is.EqualTo("THIS ACCOUNT IS BLOCKED."));
            Assert.That(Fetch(api).Text, Is.EqualTo("THIS ACCOUNT IS BLOCKED."), "(asked nothing: the account is shut)");
        }
    }
}
