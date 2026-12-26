// pmatch lane: Assets/WolfArena/Tests/UI/ResultsReportTests.cs (EditMode, WolfArena.UI.Tests).
// REPORT on the rows of an online team match's tables. New in Unity: REPORT A PLAYER has no Godot source (OWNER CHANGE 15 Dec).
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// After a DUO or SQUAD on the match server every other player of the match can be reported from his own row of the two tables:
    /// a teammate as well as one of the other team. The sheet is for exactly that player and that match (the result's "match_room":
    /// the room's id). The own row, a bot's and one that says no account have no REPORT. With it the numbers stay under their
    /// headings, no text is cut, and the button is large enough for a finger. (A 1 vs 1 has one other player: his REPORT is on the
    /// head of his table, ReportEntryTests.)
    /// </summary>
    public sealed class ResultsReportTests
    {
        const string ROOM = "q-0123456789abcdef01234567";
        /// By seat: the player and his team first, as the match's view hands the rows over (the widest names a player can have among them).
        static readonly string[] NAMES = { "NEO WOLF 7", "MATE", "WWWWWWWWWWWWWW", "wwwwwwwwwwwwww", "FOE1", "WMWMWMWMWMWMWM", "Rival", "iiiiiiiiiiiiii" };

        SmalluiServices services;

        [SetUp]
        public void AMatchJustOver()
        {
            services = new SmalluiServices();
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            ResultsScreen.HeroFactory = () => null;
            ReportHooks.ResetForTests();
            ReportHooks.Link = new FakeReportLink();
        }

        [TearDown]
        public void NothingLeft()
        {
            ReportHooks.ResetForTests();
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            services.Dispose();
        }

        static string Id(int seat) => new string((char)('0' + seat), 32);

        static List<object> Rows(int size)
        {
            var rows = new List<object>();
            for (int i = 0; i < 2 * size; i++)
                rows.Add(new GDict
                {
                    { "name", NAMES[i] }, { "me", i == 0 }, { "ally", i < size }, { "bot", false }, { "slot", (long)i }, { "id", i == 0 ? "" : Id(i) },
                    { "status", i == 2 * size - 1 ? "left" : "up" }, { "kills", 28L }, { "deaths", 12L }, { "damage", 99999L }, { "headshots", 99L },
                    { "accuracy", 100L }, { "knocks", 99L }, { "revives", 99L },
                });
            return rows;
        }

        // (the match's enemy as OnlineArenaView names him: the other team's last player whose account is known)
        static GDict Result(int size, List<object> rows) => new GDict
        {
            { "won", true }, { "draw", false }, { "invalid", false }, { "kills", 3L }, { "damage", 412L }, { "headshots", 1L }, { "accuracy", 41.6 },
            { "time", 187.0 }, { "xp", 250L }, { "enemy", NAMES[2 * size - 1] }, { "enemy_id", Id(2 * size - 1) }, { "mode", "LONE WOLF" },
            { "mode_id", size == 2 ? "duo" : "squad" }, { "map", "CARGO CAGE" }, { "weapon", "M4A1" }, { "score_player", 3L }, { "score_bot", 1L },
            { "hp_left", 120L }, { "difficulty", "ONLINE" }, { "taken", 140L }, { "deaths", 1L }, { "local", false }, { "opponent_left", false },
            { "team", true }, { "team_size", (long)size }, { "online", true }, { "rows", rows }, { ResultsScreen.MATCH_ROOM_KEY, ROOM },
        };

        static ResultsScreen Open(GDict r)
        {
            var s = new ResultsScreen();
            new VisualElement().Add(s);
            s.Setup(r, null, new Vector2(1280f, 720f));
            s.ShowPage(2);
            return s;
        }

        static UiButton ReportOn(ResultsScreen s, int row) => s.Q("TeamRow_" + row).Q<UiButton>("Report");

        [Test]
        public void EveryOtherPlayerOfATeamMatchIsReportedFromHisOwnRow([Values(2, 4)] int size)
        {
            services.Clock.Ms = 5000;
            ResultsScreen s = Open(Result(size, Rows(size)));
            services.Clock.Ms = 99000;
            Assert.That(ReportOn(s, 0), Is.Null, "nobody reports himself");
            for (int i = 1; i < 2 * size; i++)
            {
                string who = "seat " + i + (i < size ? ", a teammate" : ", the other team");
                UiButton report = ReportOn(s, i);
                Assert.That(report, Is.Not.Null, who);
                Assert.That((report.text, report.Q("ReportDraw") != null), Is.EqualTo(("", true)), "a flag, no word");
                report.EmitPressed();
                ReportSheet sheet = ReportHooks.Current;
                Assert.That(sheet, Is.Not.Null, who);
                Assert.That(sheet.parent, Is.SameAs(s), "over the results");
                ReportTarget t = sheet.Target;
                Assert.That((t.Id, t.Name, t.Ctx, t.CtxId, t.CtxT), Is.EqualTo((Id(i), NAMES[i], "match", ROOM, 1700000005000L)),
                    who + ": his account and name, the match's room and the time the results came up");
                s.GoBack();
                Assert.That(sheet.IsClosed, Is.True, "Android back closes the sheet...");
                Assert.That(s.Page, Is.EqualTo(2), "... only");
            }
            Assert.That(s.ReportButton, Is.Null, "no second REPORT for one of them on the head of a table");
            Assert.That(s.FriendButton, Is.Not.Null, "ADD FRIEND as before");
        }

        [Test]
        public void ABotOneWithNoAccountAndThisPhonesOwnAccountHaveNone()
        {
            List<object> rows = Rows(4);
            ((GDict)rows[1])["bot"] = true;
            ((GDict)rows[2])["id"] = "";
            ((GDict)rows[3])["id"] = ReportSheetTests.ME;
            ((GDict)rows[4])["id"] = "seat-4";
            ((GDict)rows[5]).Erase("id");
            ResultsScreen s = Open(Result(4, rows));
            for (int i = 0; i < 8; i++)
                Assert.That(ReportOn(s, i) != null, Is.EqualTo(i >= 6), "seat " + i);
        }

        /// A team match whose rows say no account (one between two phones): REPORT for the one other player it names, on the head of
        /// the other team's table as before, and the tables as before.
        [Test]
        public void RowsThatSayNoAccountLeaveTheOneReportOnTheHead()
        {
            List<object> rows = Rows(2);
            foreach (object row in rows)
                ((GDict)row).Erase("id");
            ResultsScreen s = Open(Result(2, rows));
            for (int i = 0; i < 4; i++)
                Assert.That(ReportOn(s, i), Is.Null, "seat " + i);
            Assert.That(s.ReportButton, Is.Not.Null);
            Assert.That(s.Q("SideHead_1").Contains(s.ReportButton), Is.True);
            Assert.That(s.Q("TeamRow_1").style.minHeight.value.value, Is.EqualTo(50f), "the height of a row without a REPORT");
            s.ReportButton.EmitPressed();
            ReportTarget t = ReportHooks.Current.Target;
            Assert.That((t.Id, t.Name, t.CtxId), Is.EqualTo((Id(3), NAMES[3], ROOM)));
        }

        static readonly string[] SCREENS = { "1280x720", "1280x960", "1600x720", "1760x720" };

        [Test]
        public void ItHasItsOwnPlaceAtTheRowsEndForAFinger([ValueSource(nameof(SCREENS))] string screen, [Values(2, 4)] int size)
        {
            string[] wh = screen.Split('x');
            int w = int.Parse(wh[0], CultureInfo.InvariantCulture), h = int.Parse(wh[1], CultureInfo.InvariantCulture);
            using var window = new GodotWindow(services.Fonts, w, h);
            var s = new ResultsScreen();
            window.Root.Add(s);
            s.Setup(Result(size, Rows(size)), null, new Vector2(w, h));
            window.Show(s);
            s.ShowPage(2);
            for (int i = 0; i < 3; i++)
                window.LayOut();
            Assert.That(new PageTexts(s).Faults(), Is.Empty, "every name, number and button is read whole");
            Rect tables = s.Q("TeamTables").worldBound;
            Assert.That(tables.width, Is.EqualTo(Mathf.Min(w - 24f, 1120f + 4f * ResultsScreen.REPORT_W)), "the room it takes comes from beside the tables, where there is some");
            Assert.That(tables.center.x, Is.EqualTo(w * 0.5f).Within(1f), "in the middle");
            float above = 0f;
            for (int i = 0; i < 2 * size; i++)
            {
                VisualElement row = s.Q("TeamRow_" + i), head = s.Q("TeamHeader_" + (i < size ? 0 : 1));
                string who = "seat " + i;
                int last = ResultsRules.TEAM_COLUMNS.Length - 1;
                for (int k = 0; k <= last; k++)
                    Assert.That(row.Q("Value_" + k).worldBound.center.x, Is.EqualTo(head.Q("Value_" + k).worldBound.center.x).Within(1.01f),
                        who + ": number " + k + " under its heading");
                UiButton report = ReportOn(s, i);
                if (report == null)
                    continue;
                Rect b = report.worldBound, r = row.worldBound;
                Assert.That(b.width >= 64f && b.height >= 44f, Is.True, who + ": " + b.size + " for a finger");
                UiButton plus = row.Q<UiButton>("AddRow");
                Assert.That(plus, Is.Not.Null, who + ": the plus stands before it");
                Assert.That(plus.worldBound.size, Is.EqualTo(b.size), who + ": both signs are as large");
                Assert.That(plus.worldBound.xMin >= row.Q("Value_" + last).worldBound.xMax && plus.worldBound.xMax < b.xMin, Is.True, who);
                Assert.That(b.xMin >= row.Q("Value_" + last).worldBound.xMax && b.xMax <= r.xMax && b.yMin >= r.yMin && b.yMax <= r.yMax, Is.True,
                    who + ": after the last number, in its row: " + b + " in " + r);
                if (i != size)
                    Assert.That(b.yMin - above, Is.GreaterThanOrEqualTo(8f), who + ": clear of the one above");
                above = b.yMax;
                Assert.That(b.yMax, Is.LessThan(s.Q("Lobby").worldBound.yMin), who + ": over the buttons at the bottom");
            }
        }
    }
}
