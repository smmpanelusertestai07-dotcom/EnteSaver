// sp-e2e lane, tests only: Assets/WolfArena/Tests/UI/ResultsServerAgainTests.cs (EditMode, WolfArena.UI.Tests).
// Found by F10's run of a DUO from the lobby on the local match stack (App.Tests LobbyOnlineE2eTests.Team.cs): the lobby
// loads a match the match server seated as an online one (Lobby.LoadMatch(true): game.Online, lobby_friends.gd's
// _on_net_session), and the results' PLAY AGAIN of a phone's own or LAN session goes back to the lobby to be paired there
// (results_screen.gd _play_again). A match on the match server took PLAY AGAIN (ResultsScreen.TakeServerRematch: the old
// room left, then the next match's search on a new ticket), so its PLAY AGAIN must search the next match whatever
// game.Online says; before the fix it went to the lobby.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class ResultsServerAgainTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        GameState game;
        FakeSceneFlow flow;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            var log = new FakeLog();
            var clock = new FakeClock { Ms = 1000 };
            flow = new FakeSceneFlow();
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            GDict profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(flow);
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
        }

        [TearDown]
        public void DropTheServices()
        {
            ResultsScreen.HeroFactory = () => new CapsuleHeroView();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        // a DUO won on the match server (OnlineArenaView.MatchResult's fields the screen reads)
        static GDict DuoWon() => new GDict
        {
            { "won", true }, { "draw", false }, { "invalid", false }, { "kills", 2L }, { "damage", 300L }, { "headshots", 0L },
            { "accuracy", 40.0 }, { "time", 140.0 }, { "xp", 200L }, { "enemy", "ENEMY TEAM" }, { "mode", "LONE WOLF DUO" },
            { "mode_id", "lonewolf" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 4L }, { "score_bot", 0L },
            { "hp_left", 50L }, { "difficulty", "NORMAL" }, { "taken", 150L }, { "deaths", 1L }, { "assists", 0L },
            { "enemy_id", "" }, { "local", false }, { "opponent_left", false },
        };

        // OnlineScreens.ShowResults: Setup, then the server's PLAY AGAIN
        ResultsScreen ServerResults(LeavingRematch server, Action playAgain)
        {
            var s = new ResultsScreen();
            new VisualElement().Add(s);
            s.Setup(DuoWon(), null, VIEW);
            s.TakeServerRematch(server, false, playAgain);
            return s;
        }

        [Test]
        public void AServerMatchTheLobbyLoadedAsOnline_PlayAgainSearchesTheNextOne_NotTheLobby()
        {
            game.Online = true;                 // (Lobby.LoadMatch(true): the search side's seat)
            var server = new LeavingRematch();
            int searches = 0;
            ResultsScreen s = ServerResults(server, () => searches++);
            Assert.That(s.PlayAgainButton, Is.Not.Null);
            Assert.That(s.PlayAgainButton.name, Is.EqualTo("PlayAgain"));
            s.PlayAgainButton.EmitPressed();
            s.PlayAgainButton.EmitPressed();
            Assert.That(server.Leaves, Is.EqualTo(1), "the old room left first, once");
            Assert.That(searches, Is.EqualTo(1), "then the next match's search, once");
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(0), "not back to the lobby");
            Assert.That(s.PlayAgainButton.Disabled, Is.True);
        }

        [Test]
        public void WhileHisCupStartsSoonTheFirstTapOnPlayAgainSaysItAndTheNextOnePlays()
        {
            CupsHooks.Link = new FakeCupsLink { NowMs = FakeCupsLink.START - 9 * FakeCupsLink.MIN };
            try
            {
                var cup = new CupCard { Cid = FakeCupsLink.FREE, Kind = CupsRules.KNOCKOUT, Phase = CupsRules.CHECK, Me = CupsRules.IN, Checked = true, Start = FakeCupsLink.START };
                CupBar.Heard(new List<CupCard> { cup }, CupsHooks.Link.NowMs);
                int searches = 0;
                ResultsScreen s = ServerResults(new LeavingRematch(), () => searches++);
                s.PlayAgainButton.EmitPressed();
                Assert.That((searches, s.PlayAgainButton.Disabled), Is.EqualTo((0, false)));
                Assert.That(s.Q<Label>("RematchStatus").text, Is.EqualTo("YOUR CUP STARTS AT 8:00 PM. PLAY ANYWAY? TAP AGAIN."));
                s.PlayAgainButton.EmitPressed();
                Assert.That(searches, Is.EqualTo(1));
            }
            finally
            {
                CupsHooks.ResetForTests();
            }
        }

        [Test]
        public void AMatchOverASession_StillGoesToTheLobbyToBePaired()
        {
            game.Online = true;
            var s = new ResultsScreen();
            new VisualElement().Add(s);
            s.Setup(DuoWon(), null, VIEW);
            Assert.That(s.PlayAgainButton, Is.Not.Null);
            s.PlayAgainButton.EmitPressed();
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1), "results_screen.gd _play_again: Game.online");
            Assert.That(flow.Count("goto_arena"), Is.EqualTo(0));
        }

        [Test]
        public void AServerMatchNotFromTheLobby_PlayAgainSearchesAsBefore()
        {
            game.Online = false;
            var server = new LeavingRematch();
            int searches = 0;
            ResultsScreen s = ServerResults(server, () => searches++);
            s.PlayAgainButton.EmitPressed();
            Assert.That(server.Leaves, Is.EqualTo(1));
            Assert.That(searches, Is.EqualTo(1));
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(0));
        }

        // a group's DUO (OnlineRematch.Together) whose result `r` says how it ended
        ResultsScreen GroupsResults(GDict r)
        {
            var s = new ResultsScreen();
            new VisualElement().Add(s);
            s.Setup(r, null, VIEW);
            s.TakeServerRematch(new LeavingRematch(), true, () => { });
            return s;
        }

        /// results_screen.gd team_again_offered: PLAY AGAIN TOGETHER never after a forfeit, a player who LEFT, or a match that ended by
        /// itself or was left: LOBBY only.
        [TestCase("", true)]
        [TestCase("opponent_left", false)]
        [TestCase("ended", false)]
        [TestCase("left", false)]
        [TestCase("invalid", false)]
        [TestCase("a row left", false)]
        public void AGroupPlaysAgainTogetherOnlyAfterAMatchEveryoneStayedIn(string how, bool offered)
        {
            GDict r = DuoWon();
            r["team"] = true;
            r["online"] = true;
            r["rows"] = new List<object>
            {
                new GDict { { "slot", 0L }, { "name", "NEO" }, { "me", true }, { "ally", true }, { "status", "" } },
                new GDict { { "slot", 2L }, { "name", "FOE" }, { "me", false }, { "ally", false }, { "status", how == "a row left" ? "left" : "" } },
            };
            if (how.Length != 0 && how != "a row left")
                r[how] = true;
            ResultsScreen s = GroupsResults(r);
            Assert.That(s.PlayAgainButton != null, Is.EqualTo(offered));
            if (offered)
                Assert.That(s.PlayAgainButton.name, Is.EqualTo("PlayAgainTogether"));
            Assert.That(s.LobbyButton, Is.Not.Null);
        }

        /// The match server's side of the results (OnlineRematch's part the screen calls): LeaveSession counted.
        sealed class LeavingRematch : IMatchRematch
        {
            public int Leaves;
            public bool Hosted() => true;
            public bool AskRematch(bool takes) => false;
            public void LeaveSession() => Leaves++;
            public event Action RematchAsked { add { } remove { } }
            public bool RematchWanted => false;
            public bool RematchTheyTake => true;
        }
    }
}
