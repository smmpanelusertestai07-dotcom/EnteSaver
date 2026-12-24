// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/SearchesTests.cs (EditMode, WolfArena.UI.Tests).
// Game/Online/Searches.cs over a fake ticket desk (TicketDesk): QUICK MATCH (net_match.gd's start, cancel, stop,
// _process, status_line), the DUO / SQUAD search of a player in no group (cloud.gd group_start's refusals, PLAYERS n/N
// from the match server's count), net_team_match.gd's bot fill (LW_FILL_S=3 as tools/qa/run_checks.sh runs it), the
// texts of a search that ended, the seat handed to the match scene once, the team match of a seat and of a fill.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class SearchesTests
    {
        TicketDesk desk;

        [SetUp]
        public void SetUp()
        {
            desk = new TicketDesk();
            Searches.ResetForTests();
        }

        [TearDown]
        public void TearDown() => Searches.ResetForTests();

        [Test]
        public void QuickMatchAsksForASoloSeatWithTheSharedOutfitAndLeavesOnCancel()
        {
            var game = SearchGame.Make("wolf_red");
            var q = new QuickSearch(desk.NewSearch());
            Assert.That(q.Start(game), Is.EqualTo(""));
            Assert.That(q.Searching, Is.True);
            Assert.That(desk.Searches, Is.EqualTo(1));
            GDict ask = desk.Last;
            Assert.That(ask.Get("q"), Is.EqualTo("q1"));
            Assert.That(ask.Get("mode"), Is.EqualTo((long)MatchMode.Solo));
            Assert.That(ask.Get("proto"), Is.EqualTo((long)MatchProtocol.Proto));
            Assert.That(ask.Get("numbers"), Is.EqualTo((long)MatchProtocol.Numbers));
            Assert.That(ask.Get("outfit"), Is.EqualTo("wolf_red"));
            Assert.That(ask.Get("group"), Is.Null, "a solo asks with no group");
            Assert.That(q.StatusLine(), Is.EqualTo("CONNECTING..."), "no answer yet");
            desk.Wait(1);
            Assert.That(q.StatusLine(), Is.EqualTo(""), "the tab's own estimate once the match server answered");
            Assert.That(q.Start(game), Is.EqualTo(""), "START again: the search goes on");
            Assert.That(desk.Searches, Is.EqualTo(1));
            q.Process(0.25);
            Assert.That(q.Elapsed, Is.EqualTo(0.25).Within(1e-9));
            Assert.That(desk.Searches, Is.EqualTo(1), "retry_ms 500: not yet");
            q.Process(0.25);
            Assert.That(desk.Searches, Is.EqualTo(2), "the next ask after retry_ms");
            q.Cancel();
            Assert.That(q.Searching, Is.False);
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the queue ({leave: true})");
            q.Process(5.0);
            Assert.That(desk.Searches, Is.EqualTo(2), "nothing asked after CANCEL");
        }

        [Test]
        public void QuickMatchWaitsWhileAnInviteWaitsForTheAnswer()
        {
            // net_match.gd _on_seeker: "if not searching or ... or cloud.answer_waiting(): return" (nobody is paired with
            // this phone while a popup waits for its player)
            var q = new QuickSearch(desk.NewSearch());
            q.AnswerWaiting(true);
            Assert.That(desk.Asks, Is.Empty, "no search: nothing to hold");
            Assert.That(q.Held, Is.False);
            q.Start(SearchGame.Make());
            desk.Wait(1);
            q.Process(0.25);
            q.AnswerWaiting(false);
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            q.AnswerWaiting(true);
            q.AnswerWaiting(true);
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the match server's queue, said once");
            for (int i = 0; i < 40; i++)
                q.Process(0.25);
            Assert.That(desk.Asks.Count, Is.EqualTo(2), "nothing is asked meanwhile");
            Assert.That(q.Searching, Is.True, "the search tab stays");
            Assert.That(q.Elapsed, Is.EqualTo(10.25), "and its time goes on");
            Assert.That(q.StatusLine(), Is.EqualTo(""));
            q.AnswerWaiting(false);
            Assert.That(desk.Searches, Is.EqualTo(2), "answered: it searches again at once");
            Assert.That(desk.Last["mode"], Is.EqualTo((long)MatchMode.Solo));
            Assert.That(desk.Last["q"], Is.Not.EqualTo(desk.Asks[0]["q"]), "a new place in the queue");
            QuickSearch found = null;
            q.Found += s => found = s;
            desk.Seat((int)MatchMode.Solo);
            Assert.That(found, Is.SameAs(q));

            // CANCEL while it waits: over, nothing more to leave
            q = new QuickSearch(desk.NewSearch());
            q.Start(SearchGame.Make());
            q.AnswerWaiting(true);
            int asks = desk.Asks.Count;
            q.Cancel();
            q.AnswerWaiting(false);
            Assert.That(q.Searching || q.Held, Is.False);
            Assert.That(desk.Asks.Count, Is.EqualTo(asks));
        }

        [Test]
        public void QuickMatchWithChallengesFromNobodyDoesNotSearch()
        {
            var game = SearchGame.Make();
            game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            var q = new QuickSearch(desk.NewSearch());
            Assert.That(q.Start(game), Is.EqualTo(QuickSearch.NOBODY_TEXT));
            Assert.That(QuickSearch.NOBODY_TEXT, Is.EqualTo("DUEL CHALLENGES FROM IS NOBODY (SETTINGS, ONLINE): NOBODY CAN BE MATCHED WITH YOU."));
            Assert.That(q.Searching, Is.False);
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void AnOutfitTooLongForATicketIsNotSent()
        {
            var game = SearchGame.Make(new string('a', Searches.OUTFIT_MAX + 1));
            var q = new QuickSearch(desk.NewSearch());
            q.Start(game);
            Assert.That(desk.Last.Get("outfit"), Is.Null);
            Assert.That(Searches.Outfit(SearchGame.Make(new string('b', Searches.OUTFIT_MAX))).Length, Is.EqualTo(Searches.OUTFIT_MAX));
            Assert.That(Searches.Outfit(null), Is.EqualTo(""));
        }

        [Test]
        public void ASeatEndsTheSearchWithoutLeavingAndIsHandedOverOnce()
        {
            var q = new QuickSearch(desk.NewSearch());
            QuickSearch found = null;
            q.Found += s => found = s;
            q.Start(SearchGame.Make());
            desk.Seat((int)MatchMode.Solo);
            Assert.That(found, Is.SameAs(q));
            Assert.That(q.Searching, Is.False);
            Assert.That(desk.Leaves, Is.EqualTo(0), "the seat is kept");
            Assert.That(Searches.TakeSeated(), Is.Null, "nothing handed yet");
            Searches.Hand(q.Search);
            MatchSearch taken = Searches.TakeSeated();
            Assert.That(taken, Is.SameAs(q.Search));
            Assert.That(taken.Seat.Url, Is.EqualTo(TicketDesk.SEAT_URL));
            Assert.That(Searches.TakeSeated(), Is.Null, "once");
            Searches.Hand(q.Search);
            q.Search.Stop();
            Assert.That(Searches.TakeSeated(), Is.Null, "a search no longer seated is not played");
        }

        [Test]
        public void AHardErrorEndsTheSearchAndAPassingOneRetries()
        {
            var q = new QuickSearch(desk.NewSearch());
            int failed = 0;
            q.Failed += _ => failed++;
            q.Start(SearchGame.Make());
            desk.Fail("net");
            Assert.That(q.Searching, Is.True, "no answer: asked again");
            Assert.That(q.StatusLine(), Is.EqualTo("CONNECTING..."));
            q.Process(MatchSearch.RETRY_S);
            Assert.That(desk.Searches, Is.EqualTo(2));
            desk.Fail("bad");
            Assert.That(failed, Is.EqualTo(1));
            Assert.That(q.Searching, Is.False);
            Assert.That(q.Search.Err, Is.EqualTo("bad"));
        }

        [Test]
        public void ASoloDuoSearchCountsThePlayersTheMatchServerHasWaiting()
        {
            var t = new TeamSearch(desk.NewSearch());
            var game = SearchGame.Make();
            Assert.That(t.Start(game, 2, false), Is.EqualTo(""));
            Assert.That(t.Searching, Is.True);
            Assert.That(t.Needed, Is.EqualTo(4), "2 x size: real players only");
            Assert.That(t.Found, Is.EqualTo(1), "this one");
            Assert.That(desk.Last.Get("mode"), Is.EqualTo((long)MatchMode.Duo));
            desk.Wait(3);
            t.Process(0.1);
            Assert.That(t.Found, Is.EqualTo(3));
            t.Process(0.4);
            desk.Wait(9);
            t.Process(0.0);
            Assert.That(t.Found, Is.EqualTo(4), "never above what the match needs");
            t.Stop();
            Assert.That(t.Searching, Is.False);
            Assert.That(t.Needed, Is.EqualTo(0));
            Assert.That(t.Found, Is.EqualTo(0));
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void TheSearchCountsAJsonNumberOfEitherForm()
        {
            var t = new TeamSearch(desk.NewSearch());
            t.Start(SearchGame.Make(), 4, false);
            Assert.That(t.Needed, Is.EqualTo(8));
            Assert.That(desk.Last.Get("mode"), Is.EqualTo((long)MatchMode.Squad));
            var d = new GDict();
            d["wait"] = true;
            d["waiting"] = 5.0;
            desk.Answer(new ServerReply { Ok = true, Data = d });
            t.Process(0.0);
            Assert.That(t.Found, Is.EqualTo(5));
        }

        [Test]
        public void GroupStartsRefusalsForAPlayerInNoGroup()
        {
            var t = new TeamSearch(desk.NewSearch());
            var game = SearchGame.Make();
            Assert.That(t.Start(game, 1, false), Is.EqualTo(""), "a solo's 1 VS 1 is QUICK MATCH: nothing here");
            Assert.That(t.Start(game, 3, false), Is.EqualTo("PICK DUO OR SQUAD"));
            Assert.That(t.Start(game, 2, true), Is.EqualTo("A MATCH IS ALREADY STARTING"));
            Assert.That(t.Searching, Is.False);
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void TheBotFillComesAfterFillSecondsWithNoSeat()
        {
            using (new FillSeconds("3"))
            {
                var b = new BotFill(desk.NewSearch());
                int fills = 0;
                b.Fill += _ => fills++;
                Assert.That(b.Start(SearchGame.Make(), 2), Is.EqualTo(""));
                Assert.That(b.FillS, Is.EqualTo(3.0));
                Assert.That(desk.Last.Get("mode"), Is.EqualTo((long)MatchMode.Duo));
                Assert.That(b.StatusText(), Is.EqualTo("CONNECTING..."));
                desk.Wait(1, 10000);
                Assert.That(b.StatusText(), Is.EqualTo("SEARCHING..."));
                for (int i = 0; i < 5; i++)
                    b.Process(0.5);
                Assert.That(fills, Is.EqualTo(0), "2.5 s of 3");
                Assert.That(BotFill.FillText(b.Left), Is.EqualTo("BOTS IN 0:01"));
                b.Process(0.5);
                Assert.That(fills, Is.EqualTo(1));
                Assert.That(b.Searching, Is.False);
                Assert.That(desk.Leaves, Is.EqualTo(1), "out of the queue before the bots");
            }
        }

        [Test]
        public void TheBotFillLetsAnAskUnderWayFinish()
        {
            using (new FillSeconds("3"))
            {
                var b = new BotFill(desk.NewSearch());
                int fills = 0, found = 0;
                b.Fill += _ => fills++;
                b.Found += _ => found++;
                b.Start(SearchGame.Make(), 4);
                b.Process(4.0);
                Assert.That(fills, Is.EqualTo(0), "the first ask has no answer yet");
                desk.Seat((int)MatchMode.Squad);
                Assert.That(found, Is.EqualTo(1));
                Assert.That(fills, Is.EqualTo(0));
                Assert.That(desk.Leaves, Is.EqualTo(0));
            }
        }

        [Test]
        public void TheBotFillsTexts()
        {
            Assert.That(BotFill.FillText(NetTeamMatch.FILL_S), Is.EqualTo("BOTS IN 0:25"));
            Assert.That(BotFill.FillText(2.2), Is.EqualTo("BOTS IN 0:03"));
            Assert.That(BotFill.FillText(-1.0), Is.EqualTo("BOTS IN 0:00"));
            Assert.That(BotFill.Word(2), Is.EqualTo("DUO"));
            Assert.That(BotFill.Word(4), Is.EqualTo("SQUAD"));
            Assert.That(BotFill.NobodyText(4), Is.EqualTo(
                "DUEL CHALLENGES FROM IS NOBODY (SETTINGS, ONLINE): NOBODY CAN BE MATCHED WITH YOU. TRAINING GROUND PLAYS SQUAD AGAINST BOTS."));
            Assert.That(Searches.ClockText(0.0), Is.EqualTo("0:00"));
            Assert.That(Searches.ClockText(65.9), Is.EqualTo("1:05"));
            Assert.That(Searches.ClockText(-3.0), Is.EqualTo("0:00"));
        }

        [Test]
        public void TheBotFillWithChallengesFromNobodySaysWhyAndDoesNotSearch()
        {
            var game = SearchGame.Make();
            game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            var b = new BotFill(desk.NewSearch());
            Assert.That(b.Start(game, 2), Is.EqualTo(BotFill.NobodyText(2)));
            Assert.That(b.Searching, Is.False);
            Assert.That(desk.Asks, Is.Empty);
        }

        [Test]
        public void TheTextsOfASearchThatEnded()
        {
            Assert.That(Searches.FailText("net"), Is.EqualTo(ServerApi.NO_ANSWER));
            Assert.That(Searches.FailText("match_off"), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(Searches.FailText("full"), Is.EqualTo(ServerApi.ERR_TEXT["server_full"]));
            Assert.That(Searches.FailText("nobody"), Is.EqualTo(QuickSearch.NOBODY_TEXT));
            Assert.That(Searches.FailText("bad"), Is.EqualTo(ServerApi.ErrText("bad")));
            Assert.That(Searches.BannedText(0), Is.EqualTo("YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES ANY MORE."));
            const long until = 1796000000L;
            Assert.That(Searches.BannedText(until), Is.EqualTo(
                GStr.Format("YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES UNTIL %s.", ServerApi.IstText(until * 1000))));
            // (a paid room refused for the same ban says the same)
            Assert.That(ServerApi.ErrText("banned", new GDict { ["until"] = until }), Is.EqualTo(Searches.BannedText(until)));
            Assert.That(ServerApi.ErrText("banned", new GDict { ["until"] = 0L }), Is.EqualTo(Searches.BannedText(0)));
        }

        [Test]
        public void ASeatsTeamMatchIsOnlineOfItsSize()
        {
            GDict squad = Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Squad });
            Assert.That(squad.Get("size"), Is.EqualTo(4L));
            Assert.That(squad.Get("online"), Is.EqualTo(true));
            Assert.That(squad.Get("mode_id"), Is.EqualTo("squad"));
            GDict duo = Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Duo });
            Assert.That(duo.Get("size"), Is.EqualTo(2L));
            Assert.That(duo.Get("mode_id"), Is.EqualTo("duo"));
            GDict solo = Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Solo });
            Assert.That(solo.Get("size"), Is.EqualTo(1L));
            Assert.That(solo.Get("mode_id"), Is.EqualTo("solo"));
            Assert.That(GameScenes.ArenaScene(solo), Is.EqualTo(SceneNames.TeamArenaNet), "the match server's room plays it");
            Assert.That(solo.Has("vs"), Is.False);
            Assert.That(Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Solo }, "RIVAL").Get("vs"), Is.EqualTo("RIVAL"), "the match card's VS <NAME>");
            Assert.That(Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Duo }, "RIVAL").Has("vs"), Is.False, "a team's names are the match's");
            Assert.That(Searches.ModeOf(1), Is.EqualTo((int)MatchMode.Solo));
            Assert.That(Searches.ModeOf(2), Is.EqualTo((int)MatchMode.Duo));
            Assert.That(Searches.ModeOf(4), Is.EqualTo((int)MatchMode.Squad));
        }

        [Test]
        public void WithoutASeatTheSceneSearchesTheLastMatchsMode()
        {
            // (TeamArenaNet with no seat handed: the team match of the last online match; a 1 vs 1 never DUO)
            GDict solo = Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Solo });
            Assert.That(Searches.ModeFor(solo), Is.EqualTo((int)MatchMode.Solo), "the 1 vs 1 seat's {size 1}");
            Assert.That(OnlineMatch.ModeFor(solo), Is.EqualTo((int)MatchMode.Duo), "(teams only: why not that one)");
            var wire = new GDict();
            wire["size"] = 1.0;
            Assert.That(Searches.ModeFor(wire), Is.EqualTo((int)MatchMode.Solo), "a JSON number of either form");
            Assert.That(Searches.ModeFor(Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Duo })), Is.EqualTo((int)MatchMode.Duo));
            Assert.That(Searches.ModeFor(Searches.SeatMatch(new MatchSeat { Mode = (int)MatchMode.Squad })), Is.EqualTo((int)MatchMode.Squad));
            Assert.That(Searches.ModeFor(new GDict()), Is.EqualTo((int)MatchMode.Duo), "OnlineMatch.ModeFor's default");
            Assert.That(Searches.ModeFor(null), Is.EqualTo((int)MatchMode.Duo));
        }

        [Test]
        public void AFillsTeamMatchIsThePlayerAndBotsOnThisPhone()
        {
            GDict tm = Searches.OfflineMatch(2, "duo", 1, "TESTER", "wolf_red");
            Assert.That(tm.Get("size"), Is.EqualTo(2L));
            Assert.That(tm.Get("online"), Is.EqualTo(false));
            Assert.That(tm.Get("coop"), Is.EqualTo(false));
            Assert.That(tm.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(tm.Get("my_slot"), Is.EqualTo(0L));
            Assert.That(tm.Get("host"), Is.EqualTo(true));
            var roster = (List<object>)tm.Get("roster");
            Assert.That(roster.Count, Is.EqualTo(4));
            var me = (GDict)roster[0];
            Assert.That(me.Get("name"), Is.EqualTo("TESTER"));
            Assert.That(me.Get("bundle"), Is.EqualTo("wolf_red"));
            Assert.That(me.Get("bot"), Is.EqualTo(false));
            Assert.That(me.Get("team"), Is.EqualTo(0L));
            for (int i = 1; i < 4; i++)
            {
                var e = (GDict)roster[i];
                Assert.That(e.Get("slot"), Is.EqualTo((long)i));
                Assert.That(e.Get("bot"), Is.EqualTo(true));
                Assert.That(e.Get("name"), Is.EqualTo(""));
                Assert.That(e.Get("diff"), Is.EqualTo(1L));
                Assert.That(e.Get("team"), Is.EqualTo(i < 2 ? 0L : 1L));
            }
            Assert.That(GameScenes.ArenaScene(tm), Is.EqualTo(SceneNames.TeamArena));
        }

        // ------------------------------------------------------------------------------------- new to people

        static GDict Played(string mode, string result)
        {
            var r = new GDict { ["mode_id"] = mode, ["won"] = result == "won", ["left"] = result == "left", ["enemy"] = "RAVEN" };
            return r;
        }

        [Test]
        public void APlayerIsNewToPeopleUntilAMatchAgainstThemIsFinished()
        {
            GameState game = SearchGame.Make();
            Assert.That(Searches.NeverMetPeople(game), Is.True, "a new install");
            Assert.That(Searches.NeverMetPeople(null), Is.False);
            for (int i = 0; i < 3; i++)
            {
                game.CountMatch("training");
                game.RecordMatch(Played("training", "won"));
            }
            Assert.That(Searches.NeverMetPeople(game), Is.True, "matches against bots are none against people");
            game.CountMatch("lonewolf");
            game.RecordMatch(Played("lonewolf", "left"));
            Assert.That(Searches.NeverMetPeople(game), Is.True, "a match left before its end is not a finished one");
            game.CountMatch("lonewolf");
            game.RecordMatch(Played("lonewolf", "lost"));
            Assert.That(Searches.NeverMetPeople(game), Is.False, "a lost match is a finished one");
        }

        [TestCase("lonewolf")]
        [TestCase("duo")]
        [TestCase("squad")]
        public void EveryModeAgainstPeopleCounts(string mode)
        {
            GameState game = SearchGame.Make();
            game.CountMatch(mode);
            game.RecordMatch(Played(mode, "won"));
            Assert.That(Searches.NeverMetPeople(game), Is.False);
        }
    }
}
