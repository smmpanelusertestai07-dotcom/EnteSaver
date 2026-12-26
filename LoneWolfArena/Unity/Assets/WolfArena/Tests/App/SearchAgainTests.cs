// search lane, tests only: Assets/WolfArena/Tests/App/SearchAgainTests.cs (PlayMode, WolfArena.App.Tests).
// A QUICK MATCH that nobody played is searched again by itself (App/NetarenaHooks.cs: SearchesAgain, NobodyComes): its opponent left in
// the first PREP, or while the room still waited for its players (then at once, not when the room calls it off a minute later), or the
// room called it off uncounted. The lobby after it presses its own START once (NetarenaAgain) and its notice ends with "Searching
// again.". A match that was played, any other end, and a match of another search (a room, a challenge, a group's) end as ever. The
// lobby's search side gives the seat (MatchmakeHooks with a ticket desk and a lobby of the test's), the match's socket is the test's
// (NetarenaEndTests.ScriptedNet, QuickRoom), the frames are run by hand. The whole way through the scenes: WarmUpTests.
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class SearchAgainTests
    {
        const string Url = "ws://127.0.0.1:47861/v1/match/q-again-test";
        const string Ticket = "TEST-TICKET-ONLY.eyJyIjoiYWdhaW4ifQ.c2ln";
        const double StepMs = 100;

        bool installed;
        GameObject entryGo, matchGo;
        GameState game;
        OnlineMatch match;
        OnlineArenaView arena;
        OnlineEnd end;
        NetarenaHooksTests.MatchHud hud;
        NetarenaEndTests.ScriptedNet net;
        QuickRoom room;
        double now, pingAt;
        readonly List<Action<ServerReply>> replies = new List<Action<ServerReply>>();

        [SetUp]
        public void TheAppsSearchSide()
        {
            installed = LobbyHooks.Online != null && ReferenceEquals(LobbyHooks.Online, MatchmakeHooks.Online);
            Services.Reset();
            NetarenaAgain.Forget();
            Searches.ResetForTests();
            OnlineEnd.MatchNotice = new List<object>();
            game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            Services.Register<GameState>(game);
            replies.Clear();
            now = 0;
            pingAt = 0;
            room = null;
            net = new NetarenaEndTests.ScriptedNet();
            hud = new NetarenaHooksTests.MatchHud();
            NetarenaHooks.NewHud = _ => hud;
            entryGo = new GameObject("Team arena net entry (test)");
            MatchmakeHooks.Install(NewSearch);
        }

        [TearDown]
        public void NothingLeft()
        {
            NetarenaHooks.NewHud = null;
            OnlineEnd.MatchNotice = new List<object>();
            if (matchGo != null)
                UnityEngine.Object.DestroyImmediate(matchGo);
            UnityEngine.Object.DestroyImmediate(entryGo);
            NetarenaAgain.Forget();
            Searches.ResetForTests();
            MatchmakeHooks.ResetForTests();
            if (installed)
                MatchmakeHooks.Install();       // (the app's hooks as the run had them)
            Services.Reset();
        }

        MatchSearch NewSearch() => new MatchSearch((body, reply) =>
        {
            if (!GV.Truthy(body.Get("leave", false)))
                replies.Add(reply);
        }, () => "q1");

        static ServerReply SeatOf(MatchMode mode) => new ServerReply
        {
            Ok = true,
            Data = new GDict { { "room", "q-again-test" }, { "slot", 0L }, { "team", 0L }, { "mode", (long)mode }, { "url", Url }, { "ticket", Ticket }, { "vs", "RIVAL" } },
        };

        // the lobby's QUICK MATCH, its seat, and the match on it in the room's lobby
        void TheQuickMatch()
        {
            var lobby = new MatchmakeHooksTests.StubLobby();
            MatchmakeHooks.Online.Attach(lobby);
            Assert.That(MatchmakeHooks.Online.Start(lobby, "quick", 1), Is.EqualTo(""));
            Assert.That(replies.Count, Is.EqualTo(1));
            replies[0](SeatOf(MatchMode.Solo));
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the seat loads the match");
            MatchSearch s = Searches.TakeSeated();
            Assert.That(MatchmakeHooks.Online.QuickSeat, Is.SameAs(s));
            TheMatchOn(s);
        }

        void TheMatchOn(MatchSearch s)
        {
            matchGo = new GameObject("Online match (test)");
            match = matchGo.AddComponent<OnlineMatch>();
            Assert.That(match.BeginSeated(s, net, true), Is.True);
            match.Session.Clock = () => now;
            arena = NetarenaHooks.Attach(entryGo.transform, match, null, null, null);
            end = matchGo.GetComponent<OnlineEnd>();
            Frame();
            Assert.That(net.Peers.Count, Is.EqualTo(1));
            room = new QuickRoom(net.Last);
            room.Peer.Open();
            Frame();
            room.Welcome();
            room.Roster();
            room.Round(MatchPhase.Lobby, 0);
            Frame();
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None));
        }

        // one frame of StepMs, the room's PING each second: the session, the match, the end, the view (NetarenaEndTests.Frame)
        void Frame()
        {
            now += StepMs;
            if (room != null && room.Peer.State == WsState.Open && now >= pingAt)
            {
                pingAt = now + 1000;
                room.Ping(now);
            }
            arena.Bind();
            match.Session.Step(now);
            match.Step(StepMs / 1000.0);
            end.Step(StepMs / 1000.0);
            arena.Step((float)(StepMs / 1000.0));
        }

        void Run(double ms)
        {
            for (int i = 0; i < (int)Math.Round(ms / StepMs); i++)
                Frame();
        }

        static string Notice() => OnlineEnd.MatchNotice.Count == 2 ? OnlineEnd.MatchNotice[0] + " / " + OnlineEnd.MatchNotice[1] : "";

        void ItWentBack(bool searchesAgain, string notice)
        {
            Assert.That(NetarenaHooks.SearchesAgain(end), Is.EqualTo(searchesAgain));
            Assert.That(NetarenaAgain.Size, Is.EqualTo(0), "not before the lobby is on its way");
            Run(2700);
            Assert.That(end.WentBack, Is.True, "back to the lobby after the words");
            Assert.That(match.Left || match.State == OnlineMatchState.Over, Is.True, "out of the room");      // (Over: the room closed the line itself)
            Assert.That(NetarenaAgain.Size, Is.EqualTo(searchesAgain ? 1 : 0));
            Assert.That(Notice(), Is.EqualTo(notice));
            Assert.That(((IList)game.Profile.Get("history")).Count, Is.EqualTo(0));
        }

        [Test]
        public void AnOpponentWhoLeavesInTheFirstPrepIsSearchedForAgain()
        {
            TheQuickMatch();
            room.Round(MatchPhase.Prep, 1, 0, 600);
            Frame();
            room.Result(ResultReason.OtherSideLeft);
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.OtherLeft));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|THE MATCH DID NOT START"));
            ItWentBack(true, "OPPONENT LEFT / RIVAL left before the match began. Nothing was counted. Searching again.");
        }

        [Test]
        public void OneWhoLeavesWhileTheRoomStillWaitsIsNotWaitedFor()
        {
            TheQuickMatch();
            Run(1500);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "both there: it begins soon");
            room.Roster(0);
            Run(1500);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "his line is lost: he may come back");
            room.Roster(RosterFlags.Left);
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.OtherLeft), "he left for good: at once");
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|THE MATCH DID NOT START"));
            ItWentBack(true, "OPPONENT LEFT / RIVAL left before the match began. Nothing was counted. Searching again.");
        }

        [Test]
        public void AMatchTheRoomCalledOffBeforeItBeganIsSearchedAgain()
        {
            TheQuickMatch();
            room.Result(ResultReason.Void);
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.CalledOff));
            ItWentBack(true, "MATCH CALLED OFF / The match could not start. Nothing was counted. Searching again.");
        }

        [Test]
        public void ARoomThatIsFullEndsAsEver()
        {
            TheQuickMatch();
            room.Peer.Gone(4000 + (int)MatchKick.RoomFull);
            Frame();
            Frame();
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.RoomFull));
            ItWentBack(false, "ROOM FULL / " + OnlineEnd.NOT_STARTED_NOTICE);
        }

        [Test]
        public void AMatchThatWasPlayedEndsAsEver([Values(false, true)] bool calledOff)
        {
            TheQuickMatch();
            room.Round(MatchPhase.Prep, 1, 0, 600);
            Frame();
            room.Round(MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Frame();
            Assert.That(arena.Counted, Is.True);
            if (calledOff)
                room.Result(ResultReason.Void);
            else
                room.Result(ResultReason.OtherSideLeft);
            Frame();
            Assert.That(end.Kind, Is.EqualTo(calledOff ? OnlineEndKind.CalledOff : OnlineEndKind.Result));
            Assert.That(NetarenaHooks.SearchesAgain(end), Is.False);
            Run(2700);
            Assert.That(NetarenaAgain.Size, Is.EqualTo(0));
            Assert.That(Notice(), Has.No.Contains("Searching again"));
        }

        [Test]
        public void AMatchOfAnotherSearchEndsAsEver()
        {
            // (a room's, a challenge's: its seat is not the lobby's QUICK MATCH)
            MatchSearch other = NewSearch();
            other.Start(new GDict { { "code", "444444" } });
            replies[0](SeatOf(MatchMode.Solo));
            TheMatchOn(other);
            room.Roster(RosterFlags.Left);
            Run(1500);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "its room says when it is over");
            room.Result(ResultReason.Void);
            Frame();
            ItWentBack(false, "MATCH CALLED OFF / " + OnlineEnd.NOT_STARTED_NOTICE);
        }

        [Test]
        public void LookingWhetherAnybodyComesAllocatesNothing()
        {
            TheQuickMatch();
            NetarenaHooks.NobodyComes(match);
            Assert.That(() =>
            {
                for (int i = 0; i < 100; i++)
                    NetarenaHooks.NobodyComes(match);
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
