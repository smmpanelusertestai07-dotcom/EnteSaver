// search lane, tests only: Assets/WolfArena/Tests/UI/Search/SearchBehindTests.cs (EditMode, WolfArena.UI.Tests).
// Game/Online/SearchBehind.cs, the QUICK MATCH search that goes on behind a warm-up, with no lobby and no scene, on the fake
// ticket desk (TicketDesk): one ask about every 4 s with the q the lobby searched with, the clock that goes on, the seat
// taken once, the app away for 10 s and for 60 s, a server that stays away, an update needed, a ban, STOP SEARCHING, which
// matches are warm-ups, and a frame that allocates nothing. And QuickSearch.Process over a frame the app did not run in.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class SearchBehindTests
    {
        const double FRAME = 1.0 / 60.0;

        TicketDesk desk;
        GameState game;
        QuickSearch quick;
        SearchBehind behind;
        double now;                                          // the test's clock
        readonly List<double> askedAt = new List<double>();  // when each ask went

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            quick = new QuickSearch(desk.NewSearch());
            behind = new SearchBehind();
            now = 0.0;
            askedAt.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Searches.ResetForTests();
            Services.Reset();
        }

        /// The lobby's START, then `s` seconds of the lobby's search (its asks answered "wait" at once, every 2 s).
        void SearchInTheLobby(double s)
        {
            Assert.That(quick.Start(game), Is.EqualTo(""));
            desk.Wait(1, 2000);
            for (double t = 0.0; t < s - 1e-9; t += 0.25)
            {
                quick.Process(0.25);
                if (desk.Open > 0)
                    desk.Wait(1, 2000);
            }
        }

        /// One frame behind the match; an ask that goes in it is noted, then answered after `answer` (null: left open).
        void Frame(double delta, Action answer)
        {
            now += delta;
            int before = desk.Searches;
            behind.Process(delta);
            if (desk.Searches == before)
                return;
            askedAt.Add(now);
            answer?.Invoke();
        }

        void Run(double seconds, Action answer)
        {
            int n = (int)Math.Round(seconds / FRAME);
            for (int i = 0; i < n; i++)
                Frame(FRAME, answer);
        }

        void Wait() => desk.Wait(1, 2000);

        [Test]
        public void TheSearchGoesOnWithItsClockAndItsPlaceInTheQueue()
        {
            SearchInTheLobby(12.0);
            string q = quick.Search.Q;
            behind.Take(quick);
            Assert.That(behind.Searching, Is.True);
            Assert.That(behind.On, Is.True);
            Assert.That(behind.Line, Is.EqualTo("SEARCHING 0:12"), "the plate's clock goes on in the match");
            Run(30.0 + FRAME, Wait);                                 // (a frame more: the frames' lengths add up to a hair less)
            Assert.That(behind.Elapsed, Is.EqualTo(42.0).Within(0.05));
            Assert.That(behind.Line, Is.EqualTo("SEARCHING 0:42"));
            foreach (GDict ask in desk.Asks)
                Assert.That(ask.Get("q"), Is.EqualTo(q), "one search: every ask has the lobby's q");
            Assert.That(desk.Leaves, Is.EqualTo(0), "it never left the queue");
            Run(100.0, Wait);
            Assert.That(behind.Line, Is.EqualTo("SEARCHING 2:22"));
        }

        [Test]
        public void ItAsksAboutEveryFourSeconds()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Run(60.0, Wait);
            Assert.That(askedAt.Count, Is.InRange(14, 16));
            for (int i = 1; i < askedAt.Count; i++)
                Assert.That(askedAt[i] - askedAt[i - 1], Is.EqualTo(SearchBehind.ASK_S).Within(0.05));
            Assert.That(askedAt[0], Is.LessThanOrEqualTo(SearchBehind.ASK_S + 0.05), "the first one behind the match does not wait longer");
        }

        [Test]
        public void ASlowAnswerDoesNotStretchTheTimeBetweenTheAsks()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            int n = (int)(40.0 / FRAME);
            double due = -1.0;
            for (int i = 0; i < n; i++)
            {
                int before = askedAt.Count;
                Frame(FRAME, null);
                if (askedAt.Count > before)
                    due = now + 1.5;                     // (each answer takes 1.5 s)
                if (due > 0.0 && now >= due)
                {
                    Wait();
                    due = -1.0;
                }
            }
            for (int i = 1; i < askedAt.Count; i++)
                Assert.That(askedAt[i] - askedAt[i - 1], Is.EqualTo(SearchBehind.ASK_S).Within(0.05));
        }

        [Test]
        public void TheServersOwnLongerWaitIsKept()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Run(60.0, () => desk.Wait(1, 6000));
            for (int i = 2; i < askedAt.Count; i++)
                Assert.That(askedAt[i] - askedAt[i - 1], Is.EqualTo(6.0).Within(0.05));
        }

        [Test]
        public void AnAskThatFindsNoNetworkGoesAgainSooner()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            bool failed = false;
            Run(20.0, () =>
            {
                if (!failed)
                    desk.Fail("net");
                else
                    Wait();
                failed = true;
            });
            Assert.That(askedAt[1] - askedAt[0], Is.EqualTo(MatchSearch.RETRY_S).Within(0.05), "2 s after the one that failed");
            Assert.That(behind.Searching, Is.True);
            Assert.That(behind.Line, Does.StartWith("SEARCHING"));
        }

        [Test]
        public void ItsSeatIsTakenOnce()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Run(3.0, null);
            while (desk.Open == 0)
                Frame(FRAME, null);
            desk.Seat((int)MatchMode.Solo);
            Assert.That(behind.State, Is.EqualTo(BehindState.Found));
            Assert.That(behind.Seat, Is.Not.Null);
            Assert.That(behind.Line, Is.EqualTo(""), "OPPONENT FOUND stands there now");
            int asks = desk.Asks.Count;
            Run(10.0, null);
            Assert.That(desk.Asks.Count, Is.EqualTo(asks), "nothing more is asked, the seat is kept");
            Assert.That(behind.GiveBack(), Is.Null, "no search runs any more");
            MatchSearch s = behind.TakeSeat();
            Assert.That(s, Is.SameAs(quick.Search));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            Assert.That(behind.On, Is.False, "the warm-up is over");
            Assert.That(behind.TakeSeat(), Is.Null);
            Assert.That(desk.Leaves, Is.EqualTo(0));
        }

        [Test]
        public void TheLobbyGetsTheRunningSearchBack()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Run(10.0, Wait);
            QuickSearch back = behind.GiveBack();
            Assert.That(back, Is.SameAs(quick));
            Assert.That(back.Searching, Is.True);
            Assert.That(back.Elapsed, Is.EqualTo(18.0).Within(0.05));
            Assert.That(behind.On, Is.False);
            int asks = desk.Asks.Count;
            behind.Process(60.0);
            Assert.That(desk.Asks.Count, Is.EqualTo(asks), "one owner at any moment: this one asks no more");
            back.Cancel();
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        [TestCase(10.0)]
        [TestCase(60.0)]
        [TestCase(600.0)]
        public void BackFromTheBackgroundItAsksAtOnceAndGoesOn(double away)
        {
            SearchInTheLobby(8.0);
            string q = quick.Search.Q;
            behind.Take(quick);
            Run(5.0, Wait);
            int before = desk.Searches;
            Frame(away, null);                                       // (the first frame after a call)
            Assert.That(desk.Searches, Is.EqualTo(before + 1), "the server is asked at once");
            Assert.That(desk.Last.Get("q"), Is.EqualTo(q), "with the same q: a seat given meanwhile is this one's");
            desk.Fail("net");                                        // (the phone's network is not back yet)
            Assert.That(behind.Searching, Is.True, "the time away is not the server's silence");
            Run(3.0 + FRAME, Wait);
            Assert.That(behind.Searching, Is.True);
            Assert.That(desk.Searches, Is.EqualTo(before + 2), "asked again 2 s later, and answered");
            Assert.That(behind.Line, Is.EqualTo("SEARCHING " + Searches.ClockText(16.0 + away)), "the line's clock runs on");
        }

        [Test]
        public void AnAskThatWasOutAsTheAppWentAwayIsAskedAgain()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            while (desk.Open == 0)
                Frame(FRAME, null);
            Frame(60.0, null);
            desk.Fail("net");                                        // (its connection was cut meanwhile)
            Assert.That(behind.Searching, Is.True);
            Run(3.0, Wait);
            Assert.That(behind.Searching, Is.True);
            Assert.That(quick.Search.Err, Is.EqualTo(""));
        }

        [Test]
        public void BackFromTheBackgroundWithoutANetworkItSaysThatItStopped()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Run(5.0, Wait);
            Frame(60.0, () => desk.Fail("net"));
            double s = 0.0;
            while (behind.Searching && s < 60.0)
            {
                Frame(FRAME, () => desk.Fail("net"));
                s += FRAME;
            }
            Assert.That(behind.State, Is.EqualTo(BehindState.Stopped));
            Assert.That(s, Is.InRange(MatchSearch.GIVE_UP_S - 8.0, MatchSearch.GIVE_UP_S + 16.0), "never a line that is silently dead");
            Assert.That(behind.Line, Is.EqualTo("SEARCH STOPPED"));
        }

        [Test]
        public void SearchStoppedIsSaidOnceAndNothingIsAskedAnyMore()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            while (desk.Open == 0)
                Frame(FRAME, null);
            desk.Fail("maintenance");                                // (the server is being worked on: not a passing error)
            Assert.That(behind.State, Is.EqualTo(BehindState.Stopped));
            Assert.That(behind.On, Is.True, "the warm-up itself goes on");
            int asks = desk.Asks.Count;
            Run(20.0, null);
            Assert.That(desk.Asks.Count, Is.EqualTo(asks));
            Assert.That(behind.Line, Is.EqualTo("SEARCH STOPPED"), "until it was in sight long enough");
            behind.LineSeen(60.0);
            Assert.That(behind.Line, Is.EqualTo("SEARCH STOPPED"), "a frame the app was away for is not seen");
            for (double t = 0.0; t < SearchBehind.STOPPED_S; t += 0.1)
                behind.LineSeen(0.1);
            Assert.That(behind.Line, Is.EqualTo(""), "then it goes, and does not come back");
        }

        [TestCase("version")]
        [TestCase("banned")]
        [TestCase("maintenance")]
        [TestCase("closed")]
        public void TheNextLobbyLearnsWhyOnce(string err)
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            while (desk.Open == 0)
                Frame(FRAME, null);
            desk.Fail(err);
            Assert.That(behind.Line, Is.EqualTo("SEARCH STOPPED"));
            MatchSearch s = behind.TakeEnded();
            Assert.That(s, Is.Not.Null);
            Assert.That(s.Err, Is.EqualTo(err));
            Assert.That(behind.TakeEnded(), Is.Null);
        }

        [Test]
        public void StopSearchingLeavesTheQueueAndTheWarmUpGoesOn()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Run(5.0, Wait);
            behind.Stop();
            Assert.That(desk.Leaves, Is.EqualTo(1));
            Assert.That(behind.State, Is.EqualTo(BehindState.Stopped));
            Assert.That(behind.On, Is.True);
            Assert.That(behind.Line, Is.EqualTo("SEARCH STOPPED"));
            Assert.That(behind.TakeEnded(), Is.Null, "the player's own wish: the lobby says nothing about it");
            Assert.That(behind.GiveBack(), Is.Null);
            behind.Stop();
            Assert.That(desk.Leaves, Is.EqualTo(1), "once");
        }

        [Test]
        public void AWarmUpThatIsOverLeavesNothingBehindOnTheServer()
        {
            SearchInTheLobby(8.0);
            behind.Take(quick);
            behind.End();
            Assert.That(desk.Leaves, Is.EqualTo(1), "a search nobody took is given up");
            Assert.That(behind.On, Is.False);
            behind.End();
            Assert.That(desk.Leaves, Is.EqualTo(1));

            quick = new QuickSearch(desk.NewSearch());
            SearchInTheLobby(8.0);
            behind.Take(quick);
            while (desk.Open == 0)
                Frame(FRAME, null);
            desk.Seat((int)MatchMode.Solo);
            behind.End();
            Assert.That(desk.Leaves, Is.EqualTo(2), "and so is a seat nobody took");
        }

        [Test]
        public void ASearchThatWaitedForAnAnswerInTheLobbyGoesOn()
        {
            SearchInTheLobby(8.0);
            quick.AnswerWaiting(true);                               // (a friend's challenge was up)
            Assert.That(desk.Leaves, Is.EqualTo(1));
            behind.Take(quick);
            int before = desk.Searches;
            behind.Process(FRAME);
            Assert.That(quick.Held, Is.False);
            Assert.That(desk.Searches, Is.EqualTo(before + 1), "asked again at once");
        }

        [Test]
        public void OnlyASearchThatRunsIsTaken()
        {
            behind.Take(null);
            Assert.That(behind.On, Is.False);
            behind.Take(quick);
            Assert.That(behind.On, Is.False, "it does not search");
            Assert.That(behind.Line, Is.EqualTo(""));
            Assert.That(behind.Elapsed, Is.EqualTo(0.0));
        }

        [Test]
        public void MatchesAreWarmUpsWhileTheSearchGoesOn()
        {
            Assert.That(behind.BeginMatch(), Is.False, "no warm-up: a practice match like any other");
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Assert.That(behind.BeginMatch(), Is.True);
            Assert.That(behind.BeginMatch(), Is.True, "PLAY AGAIN while the search goes on: a warm-up again");
            behind.Stop();
            Assert.That(behind.BeginMatch(), Is.False, "after SEARCH STOPPED it is a practice match like any other");

            quick = new QuickSearch(desk.NewSearch());
            SearchInTheLobby(8.0);
            behind.Take(quick);
            behind.Stop();                                           // (stopped while the match loaded)
            Assert.That(behind.BeginMatch(), Is.True, "what WARM UP WITH A BOT loads is a warm-up");
            Assert.That(behind.BeginMatch(), Is.False);
        }

        [Test]
        public void WhatAMatchCardSaidStaysSoForItsMatch()
        {
            Assert.That(behind.CardUp(), Is.False, "no warm-up");
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Assert.That(behind.CardUp(), Is.True);
            behind.Stop();                                           // (the search ends under the card)
            Assert.That(behind.BeginMatch(), Is.True);
            Assert.That(behind.CardUp(), Is.False, "PLAY AGAIN after SEARCH STOPPED: a practice match");
            Assert.That(behind.BeginMatch(), Is.False);

            quick = new QuickSearch(desk.NewSearch());
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Assert.That(behind.BeginMatch(), Is.True);
            Assert.That(behind.CardUp(), Is.True, "PLAY AGAIN while the search goes on");
            behind.Stop();
            Assert.That(behind.BeginMatch(), Is.True, "its card said that nothing counts");
            Assert.That(behind.BeginMatch(), Is.False, "that match alone");

            quick = new QuickSearch(desk.NewSearch());
            SearchInTheLobby(8.0);
            behind.Take(quick);
            Assert.That(behind.CardUp(), Is.True);
            Assert.That(behind.GiveBack(), Is.SameAs(quick));        // (a lobby came instead)
            Assert.That(behind.BeginMatch(), Is.False, "the lobby's next match is its own");
        }

        [Test]
        public void TheWarmUpsBotIsNeverHard()
        {
            Assert.That(SearchBehind.BotLevel(0L), Is.EqualTo(0L));
            Assert.That(SearchBehind.BotLevel(1L), Is.EqualTo(1L));
            Assert.That(SearchBehind.BotLevel(2L), Is.EqualTo(1L));
            Assert.That(GameState.DEFAULT_SETTINGS["difficulty"], Is.EqualTo(SearchBehind.BOT_LEVEL_MAX), "what a practice match has by default");
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            Assert.That(quick.Start(game), Is.EqualTo(""));
            desk.Wait(1, 30000);
            behind.Take(quick);
            behind.Process(0.1);
            QuietFrame.AllocatesNothing(() =>
            {
                behind.Process(0.001);
                _ = behind.Line;
                _ = behind.Elapsed;
                behind.LineSeen(0.001);
            }, "a frame of the search behind a warm-up");
        }

        [Test]
        public void ALobbysSearchTooAsksAtOnceAfterALongFrame()
        {
            SearchInTheLobby(4.0);
            string q = quick.Search.Q;
            int before = desk.Searches;
            quick.Process(60.0);
            Assert.That(desk.Searches, Is.EqualTo(before + 1));
            Assert.That(desk.Last.Get("q"), Is.EqualTo(q));
            desk.Fail("net");
            Assert.That(quick.Searching, Is.True, "a call in the middle of a search does not end it");
            Assert.That(quick.Elapsed, Is.EqualTo(64.0).Within(1e-6));
        }
    }
}
