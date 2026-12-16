using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// MY REPORTS (new in Unity, OWNER CHANGE 15 Dec): the reports this account sent in the last 30 days, newest first,
    /// each the player's name (A PLAYER for an account that is gone), the reason's words, the day in India's clock and
    /// the server's answer in its colour (RECEIVED grey, ACTION TAKEN green, NO VIOLATION FOUND white, CLOSED grey);
    /// LOADING... until it is read, a line for none and one for a read that failed; the footer that nobody is told who
    /// reported them. Reached from Settings > ONLINE (REPORTS, My reports: OPEN, after Godot's rows) and from the
    /// REPORT sheet's thank-you line. How the server's rows are cleaned and cut is ReportRulesTests' (RowsOf).
    /// </summary>
    public sealed class MyReportsTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        // days in India's clock (+05:30), unix ms
        const long DEC15_1000 = 1797309000000;      // 15 Dec 2026, 10:00 IST (04:30 UTC)
        const long DEC14_2115 = 1797263100000;      // 14 Dec 2026, 21:15 IST
        const long DEC13_0845 = 1797131700000;      // 13 Dec 2026, 08:45 IST
        const long DEC15_0001 = 1797273060000;      // 15 Dec 2026, 00:01 IST: 18:31 UTC on the 14th
        const long DEC14_2359 = 1797272940000;      // 14 Dec 2026, 23:59 IST: 18:29 UTC on the 14th

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        GameState game;
        FakeReportLink link;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ReportHooks.ResetForTests();
            link = new FakeReportLink();
            ReportHooks.Link = link;
        }

        [TearDown]
        public void DropTheServices()
        {
            ReportHooks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// <summary>GET /v1/reports' rows as the server sends them (JSON numbers), in no order, cleaned as
        /// ServerApi.MyReports cleans them.</summary>
        static List<ReportRow> ServerRows(params (long id, string name, string reason, long at, string state)[] rows)
        {
            var list = new List<object>();
            foreach (var r in rows)
                list.Add(new GDict { ["id"] = (double)r.id, ["name"] = r.name, ["reason"] = r.reason, ["at"] = (double)r.at, ["state"] = r.state });
            return ReportRules.RowsOf(list);
        }

        /// <summary>The list over the fake server, read at once (the server answers at once with `rows`).</summary>
        MyReports Opened(List<ReportRow> rows)
        {
            link.Rows = rows;
            var list = new MyReports(link, 0f);
            list.Load();
            return list;
        }

        static List<string> Texts(VisualElement under, string name)
        {
            var seen = new List<string>();
            under.Query<Label>(name).ForEach(l => seen.Add(l.text));
            return seen;
        }

        // ------------------------------------------------------------------ the list

        [Test]
        public void TheRowsComeNewestFirstWithTheNameTheReasonAndTheDay()
        {
            var list = Opened(ServerRows(
                (11, "Ravi_07", "cheat", DEC13_0845, "received"),
                (14, "Sona", "abuse_chat", DEC15_1000, "action"),
                (12, "Kabir", "leaving", DEC14_2115, "no_violation")));
            Assert.That(list.Loading, Is.False);
            Assert.That(link.MineCalls, Is.EqualTo(1), "one read");
            Assert.That(Texts(list, "ReportName"), Is.EqualTo(new[] { "SONA", "KABIR", "RAVI_07" }), "newest first");
            Assert.That(Texts(list, "ReportWhat"), Is.EqualTo(new[]
            {
                "ABUSIVE CHAT  ·  15 DEC 2026", "QUITTING MATCHES ON PURPOSE  ·  14 DEC 2026", "CHEATING OR HACKS  ·  13 DEC 2026",
            }));
            Assert.That(Texts(list, "ReportState"), Is.EqualTo(new[] { "ACTION TAKEN", "NO VIOLATION FOUND", "RECEIVED" }));
            for (int i = 0; i < 3; i++)
                Assert.That(list.RowsBox.Q("MyReport_" + i), Is.Not.Null, "row " + i);
            Assert.That(list.Shown.Count, Is.EqualTo(3));
            Assert.That(UiLayout.IsVisible(list.Line), Is.False, "no line over the rows");
            Assert.That(list.Footer.text, Is.EqualTo("WE NEVER TELL A PLAYER WHO REPORTED THEM."));
            Assert.That(UiLayout.IsVisible(list.Footer), Is.True);
        }

        [Test]
        public void TheFourStatesHaveTheirWordsAndColours()
        {
            var list = Opened(ServerRows(
                (5, "A", "cheat", DEC15_1000, "received"),
                (4, "B", "cheat", DEC15_1000 - 60000, "action"),
                (3, "C", "cheat", DEC15_1000 - 120000, "no_violation"),
                (2, "D", "cheat", DEC15_1000 - 180000, "closed"),
                (1, "E", "cheat", DEC15_1000 - 240000, "owner")));
            var states = new List<Label>();
            list.Query<Label>("ReportState").ForEach(states.Add);
            Assert.That(states.ConvertAll(l => l.text), Is.EqualTo(new[] { "RECEIVED", "ACTION TAKEN", "NO VIOLATION FOUND", "CLOSED", "RECEIVED" }));
            UiKitTests.AssertColor(states[0].style.color.value, UiKit.TEXT_DIM, "RECEIVED: grey");
            UiKitTests.AssertColor(states[1].style.color.value, CoinsDraw.GREEN, "ACTION TAKEN: green");
            UiKitTests.AssertColor(states[2].style.color.value, UiKit.TEXT, "NO VIOLATION FOUND: white");
            UiKitTests.AssertColor(states[3].style.color.value, UiKit.TEXT_DIM, "CLOSED: grey");
            UiKitTests.AssertColor(states[4].style.color.value, UiKit.TEXT_DIM, "a state the game does not know: RECEIVED, grey");
            UiKitTests.AssertColor(MyReports.ToneColor(ReportTone.Grey), UiKit.TEXT_DIM, "grey");
            UiKitTests.AssertColor(MyReports.ToneColor(ReportTone.Green), CoinsDraw.GREEN, "green");
            UiKitTests.AssertColor(MyReports.ToneColor(ReportTone.White), UiKit.TEXT, "white");
            Assert.That(CoinsDraw.GREEN.g, Is.GreaterThan(CoinsDraw.GREEN.r + 0.3f), "a green");
        }

        /// <summary>C16: the reported account was deleted (its name comes as ""): the row says A PLAYER.</summary>
        [Test]
        public void ARowWithoutANameShowsAPlayer()
        {
            var list = Opened(ServerRows((9, "", "name", DEC15_1000, "action"), (8, "Sona", "spam", DEC14_2115, "closed")));
            Assert.That(Texts(list, "ReportName"), Is.EqualTo(new[] { "A PLAYER", "SONA" }));
            Assert.That(Texts(list, "ReportWhat"), Is.EqualTo(new[]
            {
                "OFFENSIVE NAME  ·  15 DEC 2026", "SOMETHING ELSE  ·  14 DEC 2026",
            }), "a reason the game does not know reads as SOMETHING ELSE");
        }

        [Test]
        public void TheDayIsIndiasNotThePhones()
        {
            var list = Opened(ServerRows((2, "Sona", "cheat", DEC15_0001, "received"), (1, "Kabir", "cheat", DEC14_2359, "received")));
            Assert.That(Texts(list, "ReportWhat"), Is.EqualTo(new[]
            {
                "CHEATING OR HACKS  ·  15 DEC 2026", "CHEATING OR HACKS  ·  14 DEC 2026",
            }), "18:31 and 18:29 UTC on the 14th fall on two days in India");
        }

        [Test]
        public void AtMostTwentyRowsShow()
        {
            var rows = new (long, string, string, long, string)[25];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = (i + 1, "P" + i, "cheat", DEC13_0845 + i * 60000L, "received");
            var list = Opened(ServerRows(rows));
            Assert.That(list.Shown.Count, Is.EqualTo(ReportRules.MY_ROWS_MAX));
            Assert.That(list.RowsBox.Q("MyReport_19"), Is.Not.Null);
            Assert.That(list.RowsBox.Q("MyReport_20"), Is.Null);
            Assert.That(Texts(list, "ReportName")[0], Is.EqualTo("P24"), "the newest first");
        }

        [Test]
        public void NoReportsSaySo()
        {
            var list = Opened(new List<ReportRow>());
            Assert.That(list.Line.text, Is.EqualTo("NO REPORTS IN THE LAST 30 DAYS."));
            Assert.That(UiLayout.IsVisible(list.Line), Is.True);
            UiKitTests.AssertColor(list.Line.style.color.value, UiKit.TEXT_DIM, "the empty line");
            Assert.That(list.Shown, Is.Empty);
            Assert.That(list.Q("MyReport_0"), Is.Null);
            Assert.That(list.Footer.text, Is.EqualTo(ReportRules.MY_FOOTER), "the footer all the same");
        }

        [Test]
        public void AReadThatFailedSaysSo()
        {
            var list = Opened(null);
            Assert.That(list.Line.text, Is.EqualTo(ReportRules.MY_FAILED));
            Assert.That(UiLayout.IsVisible(list.Line), Is.True);
            UiKitTests.AssertColor(list.Line.style.color.value, UiKit.BAD, "in red");
            Assert.That(list.Shown, Is.Null);
            Assert.That(list.Q("MyReport_0"), Is.Null);
        }

        [Test]
        public void ItSaysLoadingUntilTheServerAnswersAndReadsAgain()
        {
            link.HoldMine = true;
            var list = new MyReports(link, 0f);
            Assert.That(link.MineCalls, Is.EqualTo(0), "nothing is read before Load");
            list.Load();
            Assert.That(list.Loading, Is.True);
            Assert.That(list.Line.text, Is.EqualTo("LOADING..."));
            Assert.That(UiLayout.IsVisible(list.Line), Is.True);
            link.MinePending(ServerRows((1, "Sona", "cheat", DEC15_1000, "closed")));
            Assert.That(list.Loading, Is.False);
            Assert.That(Texts(list, "ReportState"), Is.EqualTo(new[] { "CLOSED" }));
            Assert.That(UiLayout.IsVisible(list.Line), Is.False);
            list.Load();
            Assert.That(link.MineCalls, Is.EqualTo(2));
            Assert.That(list.Q("MyReport_0"), Is.Null, "the old rows go while it reads again");
            Assert.That(list.Line.text, Is.EqualTo("LOADING..."));
            Assert.That(UiLayout.IsVisible(list.Line), Is.True);
            link.MinePending(null);
            Assert.That(list.Line.text, Is.EqualTo(ReportRules.MY_FAILED));
        }

        [Test]
        public void TheListInTheSheetIsAsTallAsAskedAndTheSettingsPageFillsItsPage()
        {
            var inSheet = new MyReports(link, MyReports.SHEET_LIST_H);
            Assert.That(inSheet.Scroll.style.minHeight.value.value, Is.EqualTo(MyReports.SHEET_LIST_H));
            Assert.That(UiLayout.GetSizeFlagsVertical(inSheet.Scroll) & UiLayout.SIZE_EXPAND, Is.EqualTo(0), "as tall as asked");
            var onPage = new MyReports(link, 0f);
            Assert.That(UiLayout.GetSizeFlagsVertical(onPage.Scroll), Is.EqualTo(UiLayout.SIZE_EXPAND_FILL), "it fills its page");
            // the sheet with the list: its header, the body's margins, the list, the footer's two lines, the buttons
            float sheetH = 56f + 18f + 22f + MyReports.SHEET_LIST_H + 10f + 2f * 20f + 8f + UiKit.TOUCH_MIN;
            Assert.That(sheetH, Is.LessThan(VIEW.y - 40f), "the sheet with the list fits the 720 px screen");
        }

        // ------------------------------------------------------------------ Settings > ONLINE

        SettingsPanel OpenPanel()
        {
            var root = new VisualElement { name = "Lobby" };
            var p = new SettingsPanel();
            p.Ready(VIEW, false);
            root.Add(p);
            return p;
        }

        [Test]
        public void SettingsOnlineEndsWithReportsAndMyReports()
        {
            var p = OpenPanel();
            p.ShowTab(SettingsPanel.TABS.IndexOf("ONLINE"));
            int n = p.Body.childCount;
            var section = p.Body[n - 2];
            var row = p.Body[n - 1];
            Assert.That(section.Q<Label>().text, Is.EqualTo("REPORTS"), "the last section");
            var labels = row.Query<Label>().ToList();
            Assert.That(labels[0].text, Is.EqualTo("My reports"));
            Assert.That(labels[1].text, Is.EqualTo(MyReports.ROW_NOTE));
            var open = (UiButton)row.Q("MyReportsOpen");
            Assert.That(open.text, Is.EqualTo("OPEN"));
            Assert.That(UiLayout.GetSizeFlagsHorizontal(open), Is.EqualTo(UiLayout.SIZE_SHRINK_END), "at the row's end");
            Assert.That(UiLayout.HasMeta(section, MyReports.NEW_IN_UNITY) && UiLayout.HasMeta(row, MyReports.NEW_IN_UNITY), Is.True,
                "both marked new in Unity (the Godot page's tests leave them out)");
            for (int i = 0; i < n - 2; i++)
                Assert.That(UiLayout.HasMeta(p.Body[i], MyReports.NEW_IN_UNITY), Is.False, "Godot's row " + i);
            Assert.That(p.Hint.text, Is.EqualTo(SettingsOnline.HINT), "the page's hint stays");
            Assert.That(link.MineCalls, Is.EqualTo(0), "nothing is read until OPEN");
        }

        [Test]
        public void OpenShowsMyReportsOverThePanelAndBackClosesIt()
        {
            link.Rows = ServerRows((3, "Ravi_07", "abuse_voice", DEC15_1000, "action"));
            var p = OpenPanel();
            p.ShowTab(SettingsPanel.TABS.IndexOf("ONLINE"));
            ((UiButton)p.Q("MyReportsOpen")).EmitPressed();
            Assert.That(p.Sheet, Is.Not.Null, "a page over the panel");
            Assert.That(p.Sheet.Q<Label>("Title").text, Is.EqualTo("MY REPORTS"));
            var list = p.Sheet.Q<MyReports>("MyReports");
            Assert.That(list, Is.Not.Null);
            Assert.That(UiLayout.GetSizeFlagsVertical(list), Is.EqualTo(UiLayout.SIZE_EXPAND_FILL), "it fills the page");
            Assert.That(link.MineCalls, Is.EqualTo(1), "read at once");
            Assert.That(Texts(list, "ReportName"), Is.EqualTo(new[] { "RAVI_07" }));
            Assert.That(Texts(list, "ReportState"), Is.EqualTo(new[] { "ACTION TAKEN" }));
            p.GoBack();
            Assert.That(p.Sheet, Is.Null, "back closes the page");
            Assert.That(p.parent, Is.Not.Null, "the panel stays");
            ((UiButton)p.Q("MyReportsOpen")).EmitPressed();
            Assert.That(link.MineCalls, Is.EqualTo(2), "read again each time it opens");
            ((UiButton)p.Sheet.Q("Close")).EmitPressed();
            Assert.That(p.Sheet, Is.Null, "its X closes it");
        }

        // ------------------------------------------------------------------ the REPORT sheet's thank-you line

        ReportSheet SentSheet()
        {
            var sheet = ReportHooks.Open(new ReportTarget
            {
                Id = ReportSheetTests.THEM, Name = "Ravi_07", Ctx = ReportRules.CTX_MATCH, CtxId = "room-7f3a", CtxT = DEC15_1000,
            }, new VisualElement());
            Assert.That(sheet, Is.Not.Null);
            Assert.That(UiLayout.IsVisible(sheet.MineButton), Is.False, "no MY REPORTS before a report went");
            sheet.Reasons["cheat"].EmitPressed();
            sheet.SendButton.EmitPressed();
            Assert.That(link.Sent.Count, Is.EqualTo(1));
            Assert.That(UiLayout.IsVisible(sheet.MineButton), Is.False, "nor while it goes");
            return sheet;
        }

        [Test]
        public void TheThankYouLineOpensMyReportsInTheSheet()
        {
            link.Rows = ServerRows((3, "Ravi_07", "cheat", DEC15_1000, "received"));
            var sheet = SentSheet();
            link.Answer(true, new GDict { ["ok"] = true, ["again"] = false, ["id"] = 3.0 }, "", 200);
            Assert.That(sheet.AnswerLine.text, Is.EqualTo(ReportRules.SENT_TEXT));
            Assert.That(UiLayout.IsVisible(sheet.MineButton), Is.True, "MY REPORTS under the thank-you line");
            Assert.That(sheet.MineButton.text, Is.EqualTo("MY REPORTS"));
            Assert.That(link.MineCalls, Is.EqualTo(0), "not read before it is asked for");
            sheet.MineButton.EmitPressed();
            Assert.That(sheet.TitleLabel.text, Is.EqualTo("MY REPORTS"));
            Assert.That(sheet.Mine, Is.Not.Null);
            Assert.That(sheet.Q<MyReports>("MyReports"), Is.SameAs(sheet.Mine));
            Assert.That(link.MineCalls, Is.EqualTo(1));
            Assert.That(Texts(sheet.Mine, "ReportName"), Is.EqualTo(new[] { "RAVI_07" }));
            Assert.That(UiLayout.IsVisible(sheet.AnswerLine) || UiLayout.IsVisible(sheet.MineButton), Is.False, "the list in the line's place");
            var column = sheet.Mine.parent;
            Assert.That(column.IndexOf(sheet.Mine), Is.LessThan(column.IndexOf(sheet.CancelButton.parent)), "above the buttons");
            Assert.That(sheet.CancelButton.text, Is.EqualTo("CLOSE"));
            sheet.ShowMine();
            Assert.That(link.MineCalls, Is.EqualTo(1), "once");
            sheet.CancelButton.EmitPressed();
            Assert.That(sheet.IsClosed, Is.True);
            Assert.That(ReportHooks.Current, Is.Null);
        }

        [Test]
        public void AReportSentBeforeAlsoOffersMyReports()
        {
            var sheet = SentSheet();
            link.Answer(true, new GDict { ["ok"] = true, ["again"] = true }, "", 200);
            Assert.That(sheet.AnswerLine.text, Is.EqualTo(ReportRules.AGAIN_TEXT));
            Assert.That(UiLayout.IsVisible(sheet.MineButton), Is.True);
        }

        [TestCase("reports", 429)]
        [TestCase("player", 404)]
        [TestCase("busy", 503)]
        [TestCase("net", 0)]
        public void NoMyReportsWhenTheReportDidNotGo(string err, int code)
        {
            var sheet = SentSheet();
            link.Answer(false, new GDict(), err, code);
            Assert.That(UiLayout.IsVisible(sheet.MineButton), Is.False);
            sheet.ShowMine();
            Assert.That(sheet.Mine, Is.Null);
            Assert.That(link.MineCalls, Is.EqualTo(0));
            Assert.That(sheet.TitleLabel.text, Is.EqualTo("REPORT RAVI_07"));
        }
    }
}
