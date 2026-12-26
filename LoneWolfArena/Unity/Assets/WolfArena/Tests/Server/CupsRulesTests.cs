// The cups (Scripts/Server/CupsData.cs, CupsRules.cs, CupsApi.cs), new in Unity (design/CUPS.txt). What the game's server says is
// read from the one file its own test writes (Goldens/Server/cups_said.json, server/test/cups_said.test.mjs), so the two sides
// can not drift apart: for each moment of a cup what the page's foot says and what its button does. Then the answers that are
// broken, the clock, the words and the calls.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Server.Tests
{
    public sealed class CupsRulesTests
    {
        /// Sunday 27 December 2026, 8:00 PM in India: the cups' start in the file.
        const long START = 1798381800000, MIN = 60000, DAY = 86400000;
        const string CID = "0123456789abcdef";

        static GDict said;

        static GDict Said(string name)
        {
            said = said ?? (GDict)GodotJson.ParseString(Golden.Text("cups_said.json"));
            return (GDict)said[name];
        }

        static CupView View(string name) => CupsData.ViewOf(Said(name), null);

        static ServerApi Api(FakeHttp http)
        {
            var game = new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());
            var api = new ServerApi(http, new TestClock(), new MemoryFiles(), game, new TestLog())
            {
                Cloud = new TestCloud(), RecoveryPath = "user://cups_recovery.json", BonusPath = "user://cups_bonus.json",
            };
            api.ShownForTests = () => false;
            api.CfgT = 1.0e9;
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        // ------------------------------------------------------------------ a cup from the sign-up to its end

        [TestCase("late", 0, "YOU DID NOT CHECK IN", "")]
        [TestCase("late", 10, "YOU DID NOT CHECK IN", "YOUR ENTRY CAME BACK.")]
        [TestCase("full", 10, "NO PLACE CAME FREE", "YOUR ENTRY CAME BACK.")]
        public void WhoGotNoPlaceReadsItAlsoOnceTheCupHasBegun(string why, int entry, string head, string sub)
        {
            CupView v = View("free_late");
            v.MeWhy = why;
            v.Card.Entry = entry;
            foreach (string phase in new[] { CupsRules.RUN, CupsRules.DONE, CupsRules.PAID })
            {
                v.Card.Phase = phase;
                CupLine line = CupsRules.StateOf(v, false, false);
                Assert.That((line.Head, line.Sub), Is.EqualTo((head, sub)), phase);
            }
            v.MeWhy = "self";
            Assert.That(CupsRules.StateOf(v, false, false).Head, Is.EqualTo("THIS CUP IS OVER"), "who left by himself knows it");
        }

        [TestCase("free_open", CupAct.Join, "2 PLACES LEFT", "CHECK IN FROM 7:45 PM", false)]
        [TestCase("free_in", CupAct.Stand, "YOU ARE IN", "CHECK IN FROM 7:45 PM", true)]
        [TestCase("free_full", CupAct.Queue, "FULL", "", false)]
        [TestCase("free_queue", CupAct.Stand, "ON THE WAITING LIST", "CHECK IN FROM 7:45 PM", true)]
        [TestCase("free_check", CupAct.Check, "CHECK IN NOW", "UNTIL 7:55 PM", true)]
        [TestCase("free_checked", CupAct.Stand, "CHECKED IN", "STAY IN THE APP", true)]
        [TestCase("free_late", CupAct.Join, "YOU DID NOT CHECK IN", "", false)]
        [TestCase("free_run", CupAct.Ready, "3 MATCHES LEFT", "UNTIL 9:45 PM", false)]
        [TestCase("free_next", CupAct.Play, "YOUR MATCH", "BE THERE BY 8:21 PM", false)]
        [TestCase("free_table", CupAct.Ready, "2 MATCHES LEFT", "UNTIL 9:45 PM", false)]
        [TestCase("free_over", CupAct.See, "YOU WON THE CUP", "", false)]
        [TestCase("paid_in", CupAct.Stand, "YOU ARE IN", "CHECK IN FROM 7:45 PM", true)]
        [TestCase("paid_run", CupAct.Stand, "WAIT FOR YOUR NEXT MATCH", "NEXT: P4 OR P5", false)]
        [TestCase("paid_won", CupAct.Play, "YOUR MATCH", "BE THERE BY 8:09 PM", false)]
        [TestCase("paid_lost", CupAct.See, "YOU ARE OUT", "", false)]
        [TestCase("paid_third", CupAct.Play, "YOUR MATCH", "BE THERE BY 8:15 PM", false)]
        [TestCase("paid_over", CupAct.See, "YOU WON THE CUP", "82 DIAMONDS ARE IN YOUR WALLET", false)]
        [TestCase("few_off", CupAct.None, "CALLED OFF: NOT ENOUGH PLAYERS", "YOUR ENTRY CAME BACK", false)]
        [TestCase("team_open", CupAct.Join, "3 TEAM PLACES LEFT", "CHECK IN FROM 7:45 PM", false)]
        [TestCase("team_one", CupAct.Send, "YOUR TEAM: 1 OF 4", "", true)]
        [TestCase("team_in", CupAct.Stand, "YOUR TEAM IS IN", "CHECK IN FROM 7:45 PM", true)]
        [TestCase("team_check", CupAct.Check, "CHECK IN NOW", "UNTIL 7:55 PM", true)]
        [TestCase("team_checked", CupAct.Stand, "CHECKED IN", "2 OF 4 CHECKED IN", true)]
        [TestCase("team_all", CupAct.Stand, "CHECKED IN", "ALL FOUR CHECKED IN", true)]
        [TestCase("team_two", CupAct.Send, "YOUR TEAM: 2 OF 4", "", true)]
        [TestCase("team_short", CupAct.None, "YOUR TEAM WAS NOT COMPLETE", "YOUR ENTRY CAME BACK", false)]
        [TestCase("team_late", CupAct.None, "YOU DID NOT CHECK IN", "YOUR ENTRY CAME BACK", false)]
        [TestCase("team_next", CupAct.Play, "YOUR MATCH", "BE THERE BY 8:03 PM", false)]
        [TestCase("team_play", CupAct.Play, "YOUR MATCH IS ON", "", false)]
        [TestCase("team_without", CupAct.See, "YOUR TEAM PLAYS WITHOUT YOU", "", false)]
        [TestCase("team_over", CupAct.See, "YOU WON THE CUP", "36 DIAMONDS ARE IN YOUR WALLET", false)]
        public void EachMomentOfACupHasItsWordsAndItsOneButton(string moment, CupAct act, string head, string sub, bool leave)
        {
            CupView v = View(moment);
            Assert.That(v, Is.Not.Null, moment);
            CupLine line = CupsRules.StateOf(v, false, false);
            Assert.That(line.Head, Is.EqualTo(head));
            Assert.That(line.Sub, Is.EqualTo(sub));
            Assert.That(CupsRules.ActOf(v, false, false), Is.EqualTo(act));
            Assert.That(CupsRules.CanLeave(v), Is.EqualTo(leave));
            Assert.That(CupsRules.ActText(act, v).Length > 0, Is.EqualTo(act != CupAct.None && act != CupAct.Stand), "where he stands is no button");
            Assert.That(line.Head.Length + line.Sub.Length, Is.LessThanOrEqualTo(60));
        }

        [Test]
        public void AFreeCupHasNoWordAboutMoney()
        {
            foreach (string moment in new[] { "free_open", "free_in", "free_full", "free_queue", "free_check", "free_checked", "free_late", "free_run", "free_next", "free_table", "free_over" })
            {
                CupView v = View(moment);
                var words = new List<string>(CupsRules.HowLines(v));
                words.AddRange(CupsRules.Rules(v.Card));
                foreach (bool door in new[] { false, true })
                    foreach (bool looking in new[] { false, true })
                    {
                        CupLine line = CupsRules.StateOf(v, door, looking);
                        words.Add(line.Head);
                        words.Add(line.Sub);
                        words.Add(CupsRules.ActText(CupsRules.ActOf(v, door, looking), v));
                    }
                Assert.That(v.PayNow, Is.Null);
                foreach (string w in words)
                    foreach (string money in new[] { "ENTRY", "ENTRIES", "PRIZE", "COIN", "DIAMOND", "UPI", "PAY", "WALLET" })
                        Assert.That(w, Does.Not.Contain(money), moment);
            }
            Assert.That(View("free_over").Card.Free && View("free_over").Place == 1, "the winner of a free cup too");
        }

        [Test]
        public void WhileAPlayerWaitsThereIsNothingToPress_TheLineSaysSo()
        {
            CupView called = View("free_next"), table = View("free_table");
            Assert.That(CupsRules.ActOf(called, true, true), Is.EqualTo(CupAct.Waiting));
            Assert.That(CupsRules.ActText(CupAct.Waiting, called), Is.Empty);
            Assert.That((CupsRules.StateOf(called, true, true).Head, CupsRules.StateOf(called, true, true).Sub), Is.EqualTo(("WAITING FOR P2", "UNTIL 8:21 PM")));
            Assert.That(CupsRules.ActOf(table, false, true), Is.EqualTo(CupAct.Waiting));
            Assert.That((CupsRules.StateOf(table, false, true).Head, CupsRules.StateOf(table, false, true).Sub), Is.EqualTo(("LOOKING FOR YOUR MATCH", "STAY ON THIS PAGE")));
            called.Next.Playing = true;
            Assert.That(CupsRules.ActOf(called, false, false), Is.EqualTo(CupAct.Play), "dropped out: back into it");
            Assert.That(CupsRules.StateOf(called, false, false).Head, Is.EqualTo("YOUR MATCH IS ON"));
            table.GamesLeft = 0;
            Assert.That(CupsRules.ActOf(table, false, false), Is.EqualTo(CupAct.See));
            Assert.That(CupsRules.StateOf(table, false, false).Head, Is.EqualTo("NO MATCH LEFT"), "one played, and everybody met");
            while (table.Results.Count < table.Card.GamesMax)
                table.Results.Add(new CupResult { Why = "played" });
            Assert.That(CupsRules.StateOf(table, false, false).Head, Is.EqualTo("ALL 4 MATCHES PLAYED"));
        }

        [Test]
        public void WhoWonTheFinalIsNotOutWhileTheMatchForPlaceThreeGoesOn()
        {
            CupView v = View("paid_run");
            v.Still = false;
            v.Results.Add(new CupResult { Why = "played", Won = true, Mine = 5, His = 2 });
            Assert.That(CupsRules.StateOf(v, false, false).Head, Is.EqualTo("YOU WON YOUR LAST MATCH"));
            Assert.That(CupsRules.ActOf(v, false, false), Is.EqualTo(CupAct.See));
            v.Results.Add(new CupResult { Why = "played", Mine = 2, His = 5 });
            Assert.That(CupsRules.StateOf(v, false, false).Head, Is.EqualTo("YOU ARE OUT"));
        }

        [TestCase(0, "")]
        [TestCase(10, "YOUR ENTRY CAME BACK")]
        public void WhoLeftReadsThatHeDid_AndThatHisEntryCameBack_TheButtonLetsHimComeAgain(int entry, string sub)
        {
            CupView v = View("free_open");
            v.Card.Me = CupsRules.LEFT;
            v.MeWhy = "self";
            v.Card.Entry = entry;
            CupLine line = CupsRules.StateOf(v, false, false);
            Assert.That((line.Head, line.Sub), Is.EqualTo(("YOU LEFT THIS CUP", sub)));
            Assert.That(CupsRules.ActOf(v, false, false), Is.EqualTo(CupAct.Join));
            v.Card.Phase = CupsRules.SET;
            v.Card.Players = v.Card.Most;
            line = CupsRules.StateOf(v, false, false);
            Assert.That((line.Head, line.Sub), Is.EqualTo(("YOU LEFT THIS CUP", sub)), "no place is left");
        }

        [Test]
        public void WhoIsOutWasTakenOutOrHasNoPlaceIsTold()
        {
            CupView v = View("paid_in");
            v.Card.Me = CupsRules.OUT;
            v.MeWhy = "ban";
            Assert.That(CupsRules.StateOf(v, false, false).Head, Is.EqualTo("YOU ARE BANNED FROM MATCHES"));
            Assert.That(CupsRules.ActOf(v, false, false), Is.EqualTo(CupAct.None));
            v.MeWhy = "admin";
            Assert.That(CupsRules.StateOf(v, false, false).Head, Is.EqualTo("YOU WERE TAKEN OUT OF THIS CUP"));
            v.Card.Me = CupsRules.LEFT;
            v.MeWhy = "full";
            v.Card.Phase = CupsRules.SET;
            Assert.That(CupsRules.StateOf(v, false, false).Sub, Is.EqualTo("YOUR ENTRY CAME BACK"));
            v.Card.Me = "";
            v.Card.Players = v.Card.Most;
            v.Card.Waiting = 3;
            Assert.That((CupsRules.StateOf(v, false, false).Head, CupsRules.StateOf(v, false, false).Sub), Is.EqualTo(("FULL", "")));
            Assert.That(CupsRules.ActOf(v, false, false), Is.EqualTo(CupAct.None), "the waiting list is closed too");
            v.Card.Phase = CupsRules.SIGN;
            Assert.That(CupsRules.StateOf(v, false, false).Sub, Is.EqualTo("3 WAITING"));
            v.Card.Waiting = CupsRules.WAITING_MAX;
            Assert.That(CupsRules.ActOf(v, false, false), Is.EqualTo(CupAct.None));
            CupView done = View("paid_over");
            done.Card.Phase = CupsRules.DONE;
            Assert.That(CupsRules.StateOf(done, false, false).Sub, Is.EqualTo("THE PRIZES ARE BEING CHECKED"));
            done.Held = true;
            done.Place = 2;
            Assert.That(CupsRules.StateOf(done, false, false).Head, Is.EqualTo("YOUR PLACE: 2"));
            Assert.That(CupsRules.StateOf(done, false, false).Sub, Is.EqualTo("YOUR MATCHES ARE CHECKED FIRST"));
            foreach (string why in new[] { "few", "nobody", "broken", "admin" })
                Assert.That(CupsRules.OffText(why), Does.StartWith("CALLED OFF"));
        }

        // ------------------------------------------------------------------ four against four

        [Test]
        public void InACupOfTeamsATeamGoesByItsFirstPlayer_AndHisOwnFourAreReadWithTheirCode()
        {
            CupView v = View("team_checked");
            Assert.That((v.Card.Side, v.Card.Teams, v.Code), Is.EqualTo((4, true, "100001")));
            Assert.That(v.Mates.Select(m => m.Name + (m.Checked ? "+" : "") + (m.Me ? "!" : "")), Is.EqualTo(new[] { "P1+!", "P2+", "P3", "P4" }));
            Assert.That(v.Players.Select(p => (p.Name, p.Heads, p.St)), Is.EqualTo(new[] { ("TEAM P5", 4, "in"), ("TEAM P9", 2, "wait"), ("TEAM P1", 4, "in") }));
            Assert.That(CupsRules.FactsText(v.Card), Is.EqualTo("4 VS 4   KNOCK-OUT"));
            Assert.That(CupsRules.Facts(v, START).Select(f => f.Label + ": " + f.Value), Is.EqualTo(new[] { "ENTRY: 20", "PLACE 1, EACH NOW: 36", "TEAMS: 2 / 4", "STARTS TODAY: 8:00 PM" }));
            Assert.That((View("team_open").Code, View("team_open").Mates.Count, View("free_in").Code), Is.EqualTo(("", 0, "")), "nobody else is told a code");
            CupView over = View("team_over");
            Assert.That((over.Rounds[0][0].A, over.Rounds[0][0].B, over.Rounds[0][0].Me, over.Results[0].Vs, over.Results[0].Won), Is.EqualTo(("TEAM P5", "TEAM P1", 1, "TEAM P5", true)));
            CupCard card = CupsData.ListOf(Said("list_team"))[0];
            Assert.That((card.Side, CupsRules.PlacesText(card), CupsRules.MineText(card)), Is.EqualTo((4, "3 TEAM PLACES LEFT", "NO PLACE YET")));
            Assert.That(CupsRules.TagText(card), Is.EqualTo("NO PLACE YET"));
            // a size this game can not play is no cup of its list
            GDict odd = Said("list_team").Duplicate(true);
            foreach (object team in new object[] { 2L, 0L, 400L, "4" })
            {
                ((GDict)((List<object>)odd["list"])[0])["team"] = team;
                Assert.That(CupsData.ListOf(odd), Is.Empty);
            }
            Assert.That(new[] { "100001", "10001", "1000011", "10000a", null }.Select(CupsData.IsCode), Is.EqualTo(new[] { true, false, false, false, false }));
            Assert.That(CupsData.ViewOf(Said("team_checked"), s => s == "P1" ? "***" : s).Mates[0].Name, Is.EqualTo("***"), "names go through the game's own list");
        }

        [Test]
        public void AFriendComesWithTheCode_WhileThereIsTimeAndHeIsInNoOtherTeam()
        {
            foreach (string moment in new[] { "team_one", "team_in", "team_short", "team_next", "free_open", "few_off" })
                Assert.That(CupsRules.CanCode(View(moment)), Is.False, moment);
            CupView v = View("team_open");
            Assert.That((CupsRules.CanCode(v), CupsRules.ActText(CupAct.Join, v)), Is.EqualTo((true, "MAKE A TEAM")));
            v.Card.Phase = CupsRules.CHECK;
            Assert.That(CupsRules.CanCode(v), Is.True);
            v.Card.Players = v.Card.Most;
            v.Card.Waiting = CupsRules.WAITING_MAX;
            Assert.That((CupsRules.CanCode(v), CupsRules.ActOf(v, false, false)), Is.EqualTo((true, CupAct.None)), "no new team, but a team that has a place for him");
            v.Card.Phase = CupsRules.SET;
            v.Card.Players = 1;
            Assert.That((CupsRules.CanCode(v), CupsRules.ActOf(v, false, false), CupsRules.StateOf(v, false, false).Head), Is.EqualTo((false, CupAct.None, "SIGN-UP IS CLOSED")));
            string invite = CupsRules.InviteText(View("team_one"), "https://example.org/get");
            Assert.That(invite, Is.EqualTo("PLAY THE TEAM CUP IN MY TEAM! CODE: 100001. IN THE GAME OPEN MODES, CUPS, THIS CUP, THEN I HAVE A CODE. GET THE GAME: https://example.org/get"));
            CupView out4 = View("team_next");
            out4.Card.Me = CupsRules.OUT;
            out4.MeWhy = "team";
            Assert.That((CupsRules.StateOf(out4, false, false).Head, CupsRules.StateOf(out4, false, false).Sub), Is.EqualTo(("YOUR TEAM IS OUT OF THIS CUP", "")));
            CupLine door = CupsRules.StateOf(View("team_next"), true, false);
            Assert.That((door.Head, door.Sub), Is.EqualTo(("WAITING FOR ALL EIGHT", "UNTIL 8:03 PM")));
        }

        [Test]
        public void TheRulesOfACupOfTeamsAreTwelveShortLinesToo()
        {
            foreach (bool free in new[] { false, true })
                foreach (string kind in new[] { CupsRules.LEAGUE, CupsRules.KNOCKOUT })
                {
                    CupView v = View("team_in");
                    v.Card.Kind = kind;
                    v.Card.Entry = free ? 0 : 20;
                    IReadOnlyList<string> rules = CupsRules.Rules(v.Card);
                    Assert.That(rules.Count, Is.EqualTo(12));
                    Assert.That(rules.Concat(CupsRules.HowLines(v)).Select(s => s.Length), Is.All.LessThanOrEqualTo(126));
                    string all = string.Join(" ", rules);
                    foreach (string said in new[] { "18 YEARS", "YOUR ENTRY COMES BACK", "YOUR ENTRY STAYS IN", "ALL ENTRIES COME BACK", "INTO YOUR WALLET", "FOUR EQUAL PARTS" })
                        Assert.That(all.Contains(said), Is.EqualTo(!free), said);
                    Assert.That(CupsRules.HowLines(v)[0].Contains("EACH PAYS HIS OWN ENTRY"), Is.EqualTo(!free));
                    Assert.That(CupsRules.HowLines(v).Concat(rules).Any(s => s.Contains("TEAMING UP") || s.Contains("WAITING LIST")), Is.False);
                }
        }

        // ------------------------------------------------------------------ the list, the table, the tree, what it pays

        [Test]
        public void TheListIsReadInItsOrderWithWhatIsLeft()
        {
            List<CupCard> list = CupsData.ListOf(Said("list"));
            Assert.That(list.Select(c => c.Name), Is.EqualTo(new[] { "EVENING CUP", "NIGHT CUP", "LATE CUP" }));
            Assert.That(list.Select(CupsRules.PlacesText), Is.EqualTo(new[] { "FULL", "1 PLACE LEFT", "15 PLACES LEFT" }));
            Assert.That(list.Select(CupsRules.TagText), Is.All.EqualTo("YOU ARE IN"));
            Assert.That(list.Select(c => c.Free), Is.EqualTo(new[] { true, false, false }));
            Assert.That(CupsRules.FactsText(list[0]), Is.EqualTo("1 VS 1   LEAGUE UNTIL 9:45 PM"));
            Assert.That(CupsRules.FactsText(list[1]), Is.EqualTo("1 VS 1   KNOCK-OUT"));
            List<CupCard> over = CupsData.ListOf(Said("list_over"));
            Assert.That(over.Select(c => c.Over), Is.All.True);
            Assert.That(over.Select(CupsRules.TagText), Is.EqualTo(new[] { "CALLED OFF", "YOUR PLACE: 1", "YOUR PLACE: 1" }), "the newest first");
        }

        [Test]
        public void ACardHasOneTag_WhereTheCupStands_OrWhatHeIsInIt()
        {
            CupCard c = View("free_open").Card;
            var said = new List<string>();
            foreach (string phase in new[] { CupsRules.SIGN, CupsRules.CHECK, CupsRules.SET, CupsRules.RUN, CupsRules.DONE, CupsRules.PAID, CupsRules.OFF })
            {
                c.Phase = phase;
                said.Add(CupsRules.TagText(c));
            }
            Assert.That(said, Is.EqualTo(new[] { "2 PLACES LEFT", "2 PLACES LEFT", "STARTS SOON", "LIVE", "OVER", "OVER", "CALLED OFF" }));
            c.Me = CupsRules.IN;
            Assert.That(CupsRules.TagText(c), Is.EqualTo("CALLED OFF"), "that comes before his place");
            c.Phase = CupsRules.CHECK;
            Assert.That(CupsRules.TagText(c), Is.EqualTo("CHECK IN NOW"));
        }

        [Test]
        public void TheFactsAreAWordAndANumberEach()
        {
            string[] Of(CupView v, long now) => CupsRules.Facts(v, now).Select(f => f.Label + ": " + f.Value).ToArray();
            Assert.That(Of(View("paid_in"), START - DAY), Is.EqualTo(new[] { "ENTRY: 20", "PLACE 1 WINS NOW: 82", "SEATS: 7 / 8", "STARTS TOMORROW: 8:00 PM" }));
            CupView full = View("paid_in");
            full.Card.Players = full.Card.Most;
            Assert.That(CupsRules.Facts(full, START)[1].Label, Is.EqualTo("PLACE 1 WINS"), "it is full: that is the prize");
            CupView free = View("free_in");
            Assert.That(CupsRules.Facts(free, START).Select(f => f.Label), Is.EqualTo(new[] { "ENTRY", "SEATS", "STARTS TODAY" }), "a free cup promises nothing it does not give");
            free.Card.Award = "plate";
            Assert.That(CupsRules.Facts(free, START)[1].Value, Is.EqualTo("THE PLATE"));
        }

        [Test]
        public void TheListSaysHisCheckInHisMatchAndHisPlace()
        {
            List<CupCard> list = CupsData.ListOf(Said("list_check"));
            Assert.That(list.Select(c => c.Phase + " " + c.Checked), Is.EqualTo(new[] { "check False", "check False", "sign False" }));
            Assert.That(list.Select(c => c.Next), Is.All.Null);
            Assert.That((list[0].CheckAt, list[0].CloseAt), Is.EqualTo((START - 15 * MIN, START - 5 * MIN)));
            CupCard run = CupsData.ListOf(Said("list_run")).Single(c => c.Next != null);
            Assert.That((run.Name, run.Phase, run.Checked), Is.EqualTo(("NIGHT CUP", "run", true)));
            Assert.That((run.Next.Vs, run.Next.Playing, run.Next.Late - run.Next.At), Is.EqualTo(("P7", false, 3 * MIN)));
            Assert.That(CupsData.ListOf(Said("list_run"), s => s + "!").Single(c => c.Next != null).Next.Vs, Is.EqualTo("P7!"), "a name goes through the word list");
            Assert.That(CupsData.ListOf(Said("list_over")).Select(c => c.Place), Is.EqualTo(new[] { 0, 1, 1 }));
        }

        [Test]
        public void TheRulesNumbersAndThePrizeOfAFreeCupAreTheServers()
        {
            CupCard c = View("free_open").Card;
            Assert.That((c.CheckMin, c.CloseMin, c.LateMin, c.GamesMax, c.Award), Is.EqualTo((15, 5, 3, 4, "")));
            GDict d = Said("free_open").Duplicate(true);
            var cup = (GDict)d["cup"];
            cup["award"] = "plate";
            cup["rules"] = new GDict { ["check"] = 20L, ["close"] = 10L, ["late"] = 0L };
            c = CupsData.ViewOf(d, null).Card;
            Assert.That((c.CheckMin, c.CloseMin, c.LateMin, c.GamesMax, c.Award), Is.EqualTo((20, 10, 3, 4, "plate")), "a number that is none leaves the usual one");
        }

        [Test]
        public void HisBoxInTheTreeIsMarked_AnOpenSideSaysWhoCanCome()
        {
            CupView v = View("paid_third");
            Assert.That(v.Rounds.SelectMany(r => r).Concat(new[] { v.Third }).Count(n => n.Me >= 0), Is.EqualTo(3), "the quarter-final, the semi-final and the match for place 3");
            Assert.That((v.Third.Me == 0 ? v.Third.A : v.Third.B), Does.StartWith("P"));
            v = View("paid_run");
            CupNode mine = v.Rounds[0].Single(n => n.Me >= 0);
            Assert.That(mine.Me == 0 ? mine.A : mine.B, Is.EqualTo("P1"));
            Assert.That(CupsRules.OpenText(v, 1, 1, 1), Is.EqualTo(v.Rounds[0][3].A + " OR " + v.Rounds[0][3].B));
            Assert.That((CupsRules.OpenText(v, 0, 0, 0), CupsRules.OpenText(v, 2, 0, 0)), Is.EqualTo(("...", "...")), "not known yet");
        }

        [Test]
        public void TheTableTheTreeAndThePrizesAreRead()
        {
            CupView table = View("free_table");
            Assert.That(table.Players.Select(p => p.Name + " " + p.Place + " " + CupsRules.PointsText(p.Points)), Is.EqualTo(new[] { "P1 1 3.5", "P2 2 0.2", "P3 3 0.0", "P4 3 0.0" }));
            Assert.That(table.Results.Select(CupsRules.ResultText), Is.EqualTo(new[] { "WON 5 : 2" }));
            CupView tree = View("paid_third");
            Assert.That(tree.Rounds.Select(r => r.Count), Is.EqualTo(new[] { 4, 2, 1 }));
            Assert.That(tree.Rounds[0].Count(n => n.B.Length == 0 || n.A.Length == 0), Is.EqualTo(1), "seven players: one of the four is through at once");
            Assert.That(tree.Third.Over, Is.False);
            Assert.That(tree.Third.A + tree.Third.B, Does.Contain("P3"));
            CupView over = View("paid_over");
            Assert.That(over.Third.Over && over.Rounds[2][0].Over);
            Assert.That(over.Players.Take(3).Select(p => p.Name + " " + p.Place + " " + p.Prize), Is.EqualTo(new[] { "P1 1 82", "P2 2 44", "P3 3 0" }));
            Assert.That(over.PayNow.Players, Is.EqualTo(7));
            Assert.That(over.PayNow.In, Is.EqualTo(over.PayNow.House + over.PayNow.Places.Sum()), "nothing is made or lost");
            Assert.That(over.PayFull.Players, Is.EqualTo(8));
        }

        [Test]
        public void ABrokenAnswerIsNone_ABrokenRowIsLeftOut()
        {
            foreach (string gone in new[] { "cid", "name", "kind", "phase", "start", "most" })
            {
                GDict d = Said("free_in").Duplicate(true);
                ((GDict)d["cup"])[gone] = "x!";
                if (gone == "name")
                    ((GDict)d["cup"])[gone] = 5L;
                Assert.That(CupsData.ViewOf(d, null), Is.Null, gone);
                GDict l = Said("list").Duplicate(true);
                ((GDict)((List<object>)l["list"])[1])[gone] = 5.5;
                Assert.That(CupsData.ListOf(l).Count, Is.EqualTo(2), gone);
            }
            Assert.That(CupsData.ViewOf(null, null), Is.Null);
            Assert.That(CupsData.ViewOf(new GDict(), null), Is.Null);
            Assert.That(CupsData.ListOf(new GDict { ["list"] = "no" }), Is.Empty);
            GDict odd = Said("free_table").Duplicate(true);
            odd["players"] = new List<object> { 1L, new GDict(), new GDict { ["id"] = "a", ["name"] = "BAD\nNAME", ["pts"] = -5L } };
            odd["next"] = new GDict { ["gid"] = "../" };
            odd["games"] = "x";
            CupView v = CupsData.ViewOf(odd, s => "*" + s);
            Assert.That(v.Players.Select(p => p.Name + p.Points), Is.EqualTo(new[] { "*BAD NAME0" }), "names go through the game's own list");
            Assert.That(v.Next, Is.Null);
        }

        // ------------------------------------------------------------------ the clock and the words

        [Test]
        public void DaysAndHoursAreIndias()
        {
            Assert.That(CupsRules.WhenText(START, START - 60 * MIN), Is.EqualTo("TODAY 8:00 PM"));
            Assert.That(CupsRules.WhenText(START, START + 5 * 60 * MIN), Is.EqualTo("YESTERDAY 8:00 PM"));
            Assert.That(CupsRules.WhenText(START, START - 21 * 60 * MIN), Is.EqualTo("TOMORROW 8:00 PM"));
            Assert.That(CupsRules.WhenText(START, START - 3 * DAY), Is.EqualTo("SUN 27 DEC 8:00 PM"));
            Assert.That(CupsRules.WhenText(START + 6 * DAY + 4 * 60 * MIN, START), Is.EqualTo("SUN 3 JAN 12:00 AM"));
            Assert.That(CupsRules.TimeText(START + 16 * 60 * MIN), Is.EqualTo("12:00 PM"));
        }

        [Test]
        public void TheRulesAreTwelveShortLines_NoLineOfThePageCountsDown()
        {
            foreach (string moment in new[] { "free_in", "paid_in" })
                foreach (string kind in new[] { CupsRules.LEAGUE, CupsRules.KNOCKOUT })
                {
                    CupView v = View(moment);
                    v.Card.Kind = kind;
                    Assert.That(CupsRules.Rules(v.Card).Count, Is.EqualTo(12));
                    Assert.That(CupsRules.Rules(v.Card).Concat(CupsRules.HowLines(v)).Select(s => s.Length), Is.All.LessThanOrEqualTo(126));
                    Assert.That(CupsRules.Rules(v.Card)[8].StartsWith("TIES", StringComparison.Ordinal), Is.EqualTo(kind == CupsRules.LEAGUE));
                    string all = string.Join(" ", CupsRules.Rules(v.Card));
                    foreach (string said in new[] { "18 YEARS", "YOUR ENTRY COMES BACK", "YOUR ENTRY STAYS IN", "ALL ENTRIES COME BACK", "INTO YOUR WALLET" })
                        Assert.That(all.Contains(said), Is.EqualTo(!v.Card.Free), said);
                }
            Assert.That(CupsRules.HowLines(View("paid_in")).Skip(4), Is.EqualTo(new[] { "AT LEAST 4 PLAYERS, OR THE CUP IS CALLED OFF AND EVERY ENTRY COMES BACK.", "7 ENTRIES OF 20 COINS: 140. THE GAME KEEPS 14, THE REST IS PAID OUT." }));
            Assert.That(new[] { 1, 2, 3, 4 }.Select(r => CupsRules.RoundText(r, 4)), Is.EqualTo(new[] { "ROUND 1", "QUARTER-FINALS", "SEMI-FINALS", "FINAL" }));
            Assert.That(CupsRules.ResultText(new CupResult { Why = "late", Won = true }), Is.EqualTo("WON: THE OTHER ONE DID NOT COME"));
            Assert.That(CupsRules.ResultText(new CupResult { Why = "late" }), Is.EqualTo("LOST: TOO LATE"));
            Assert.That(CupsRules.ResultText(new CupResult { Why = "nobody" }), Is.EqualTo("NOBODY CAME"));
            Assert.That(CupsRules.ResultText(new CupResult { Why = "out", Won = true }), Does.StartWith("WON"));
            Assert.That(CupsRules.ResultText(new CupResult { Why = "played", Mine = 3, His = 5 }), Is.EqualTo("LOST 3 : 5"));
        }

        [Test]
        public void WhyAStepDidNotGoIsSaidInPlainWords()
        {
            CupView v = View("paid_in");
            Assert.That(CupsRules.ErrorText(CupsRules.JOIN, "coins", new GDict(), v), Is.EqualTo("YOU NEED 20 COINS TO SIGN UP."));
            Assert.That(CupsRules.ErrorText(CupsRules.CHECK_IN, "early", new GDict(), v), Is.EqualTo("CHECK IN FROM 7:45 PM."));
            Assert.That(CupsRules.ErrorText(CupsRules.JOIN, "off", new GDict { ["what"] = "paid" }, v), Is.EqualTo("CUPS WITH AN ENTRY ARE CLOSED NOW."));
            Assert.That(CupsRules.ErrorText(CupsRules.JOIN, "off", new GDict(), v), Is.EqualTo("THIS CUP IS NOT THERE ANY MORE."));
            Assert.That(CupsRules.ErrorText(CupsRules.JOIN, "moved_wait", new GDict { ["msg"] = "Open again\nlater." }, v), Is.EqualTo("Open again later."));
            foreach (string err in new[] { "net", "full", "early", "state", "coins", "slow", "banned", "kicked", "none", "match_off", "what_is_this", "code", "team", "other" })
                foreach (string what in new[] { CupsRules.JOIN, CupsRules.LEAVE, CupsRules.CHECK_IN, CupsRules.READY })
                    Assert.That(CupsRules.ErrorText(what, err, null, null), Is.Not.Empty, err);
        }

        [Test]
        public void ThePageAsksAgainAsOftenAsTheMomentNeeds()
        {
            Assert.That(CupsRules.AgainS(View("free_in"), false, START - 60 * MIN), Is.EqualTo(CupsRules.FAR_S));
            Assert.That(CupsRules.AgainS(View("free_in"), false, START - 15 * MIN - 5000), Is.EqualTo(6.0), "just after the check-in opens");
            Assert.That(CupsRules.AgainS(View("free_check"), false, START), Is.EqualTo(CupsRules.NEAR_S));
            Assert.That(CupsRules.AgainS(View("free_next"), false, START), Is.EqualTo(CupsRules.RUN_S));
            Assert.That(CupsRules.AgainS(View("free_table"), true, START), Is.EqualTo(CupsRules.READY_S));
            Assert.That(CupsRules.AgainS(View("free_over"), false, START), Is.GreaterThan(CupsRules.FAR_S));
        }

        // ------------------------------------------------------------------ the calls

        [Test]
        public void TheCupsAreOffUntilTheServerSaysTheyAreOn()
        {
            var api = Api(new FakeHttp());
            Assert.That(api.CupsOn(), Is.False);
            foreach (object not in new object[] { null, false, 1L, "true" })
            {
                api.SetCfg(ServerApi.CleanCfg(new GDict { ["cups"] = not }));
                Assert.That(api.CupsOn(), Is.False);
            }
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["cups"] = true }));
            Assert.That(api.CupsOn(), Is.True);
        }

        [Test]
        public void TheCallsAreTheServers()
        {
            var http = new FakeHttp();
            ServerApi api = Api(http);
            CupsAnswer got = null;
            http.Answer(200, Said("list"));
            api.FetchCups(a => got = a);
            Assert.That(got.Ok && got.List.Count == 3);
            http.Answer(200, Said("free_open"));
            api.FetchCup(CID, a => got = a);
            Assert.That(got.Ok && got.View.Card.Name == "EVENING CUP");
            foreach (string step in new[] { CupsRules.JOIN, CupsRules.LEAVE, CupsRules.CHECK_IN, CupsRules.READY, CupsRules.STOP })
            {
                http.Answer(200, Said("free_in"));
                api.CupStep(CID, step, 0, "", a => got = a);
                Assert.That(got.Ok && got.View.Card.Mine, step);
            }
            Assert.That(http.Sent.Select(r => r.Method + " " + FakeHttp.PathOf(r)), Is.EqualTo(new[]
            {
                "GET /v1/cups", "GET /v1/cup/" + CID, "POST /v1/cup/" + CID + "/join", "POST /v1/cup/" + CID + "/leave",
                "POST /v1/cup/" + CID + "/check", "POST /v1/cup/" + CID + "/ready", "POST /v1/cup/" + CID + "/stop",
            }));
            http.Answer(404, new GDict { ["ok"] = false, ["err"] = "off" });
            api.FetchCups(a => got = a);
            Assert.That(!got.Ok && got.Off && got.List == null);
            http.Answer(409, new GDict { ["ok"] = false, ["err"] = "full" });
            api.CupStep(CID, CupsRules.JOIN, 0, "", a => got = a);
            Assert.That(!got.Ok && !got.Off && got.Err == "full");
            http.Answer(200, Said("team_in"));
            api.CupStep(CID, CupsRules.JOIN, 20, "100001", a => got = a);
            Assert.That(got.Ok && got.View.Code == "100001");
            Assert.That(http.Sent.Last().Body, Does.Contain("100001"));
            Assert.That(http.Sent.Count(r => (r.Body ?? "").Contains("\"team\"")), Is.EqualTo(1), "without a code he makes a team");
            http.Answer(200, new GDict { ["ok"] = true });
            api.FetchCup(CID, a => got = a);
            Assert.That(!got.Ok && got.Err == "answer", "an answer with no cup in it is none");
            int sent = http.Sent.Count;
            api.FetchCup("../hello", a => got = a);
            Assert.That(!got.Ok && got.Err == "none" && http.Sent.Count == sent, "nothing is sent for what is no cup's id");
        }
    }
}
