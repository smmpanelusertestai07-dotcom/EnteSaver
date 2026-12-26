// EditMode tests of the way into the led first round and out of it (Lobby.StartLesson, LobbyRules.IsLessonRoute, HowToPlay.AddLesson,
// LessonScene): a new player's first PLAY is the lesson on every way that would begin a match, who has played or left it never gets
// it again by itself, PLAY A REAL PLAYER and 4 VS 4 WITH BOTS at its end press PLAY in the lobby, HOW TO PLAY has its button, and SKIP and the last page
// stand where a thumb finds them.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyLessonTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeSceneFlow flow;
        GameState game;
        Online online;

        /// The online lane's side of the lobby: what PLAY asked of it.
        sealed class Online : ILobbyOnline
        {
            public readonly List<string> Starts = new List<string>();
            public string Searching = "";
            public int Players;
            public bool Member;

            public string Start(Lobby lobby, string route, int size)
            {
                Starts.Add(route + " " + size.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return "";
            }

            public string SearchKind() => Searching;
            public void CancelSearch() => Searching = "";
            public double SearchElapsed() => -1.0;
            public string SearchStatus() => "";

            public void SearchPlayers(out int found, out int needed)
            {
                found = 0;
                needed = 0;
            }

            public GDict Group() => new GDict();
            public void SetGroupMode(string mode, int size, bool duel) { }
            public int GroupPlayers() => Players;
            public bool IsMember() => Member;
            public string LeaderName() => "";
            public bool InRoom() => false;
            public bool DuelWaiting() => false;
            public bool CodeOpen() => false;
            public void SetCodeJoin(bool on) { }
            public VisualElement CodeRow(Lobby lobby, bool member) => null;
        }

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            LessonStart.Take();
            LessonStart.TakeNext();
            fonts = new UiFonts();
            var log = new FakeLog();
            var clock = new FakeClock { Ms = 1000 };
            flow = new FakeSceneFlow();
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "Asha";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
            online = new Online();
            LobbyHooks.Online = online;
            LobbyHooks.FirstLesson = true;                      // (the app's)
        }

        [TearDown]
        public void DropTheServices()
        {
            LessonStart.Take();
            LessonStart.TakeNext();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        void Choose(string mode, int size, bool duel = false)
        {
            game.Mode = mode;
            game.TeamSize = size;
            game.Duel = duel;
        }

        // ------------------------------------------------------------------ the first PLAY

        [Test]
        public void ANewPlayersFirstPlayIsTheLesson([Values("lonewolf", "training")] string mode, [Values(1, 2, 4)] int size)
        {
            Choose(mode, size);
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(LessonStart.Asked, Is.True);
            Assert.That(LessonStart.ByPlay, Is.True);
            Assert.That(online.Starts, Is.Empty, "no search runs behind it: nobody waits for who learns");
            Assert.That(game.Online, Is.False);
            Assert.That(game.TeamMatch.IsEmpty(), Is.True, "alone in the hall");
            Assert.That(view.Match, Is.Not.Null, "the match card");
            Assert.That(view.Match.Q<Label>("MatchMode").text, Is.EqualTo("YOUR FIRST ROUND"));
            for (int f = 0; f < 73; f++)
                view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
            Assert.That(LessonStart.Take(), Is.True, "for the scene that opens");
        }

        [Test]
        public void WhoHasPlayedNeverGetsItByItself([Values("matches", "left")] string how)
        {
            if (how == "matches")
                game.Profile["matches"] = 1L;
            else
                game.FinishLesson();
            Choose("lonewolf", 1);
            Make().StartButton.EmitPressed();
            Assert.That(LessonStart.Asked, Is.False);
            Assert.That(online.Starts, Is.EqualTo(new[] { "quick 1" }));
        }

        [Test]
        public void AFriendBesideHimComesFirst()
        {
            online.Players = 2;
            Choose("lonewolf", 2);
            Make().StartButton.EmitPressed();
            Assert.That(LessonStart.Asked, Is.False, "his friend waits: they play");
            Assert.That(online.Starts, Has.Count.EqualTo(1));
        }

        [Test]
        public void WhatOnlyOpensAPageStaysWhatItIs()
        {
            Choose("lonewolf", 1, true);                        // DUEL without a friend: the friends to invite
            Make().StartButton.EmitPressed();
            Assert.That(LessonStart.Asked, Is.False);
            Assert.That(LobbyRules.IsLessonRoute("duel_invite"), Is.False);
            foreach (string route in new[] { "duel", "duel_group", "solo_group", "team_later", "", null })
                Assert.That(LobbyRules.IsLessonRoute(route), Is.False, route);
        }

        [Test]
        public void WithoutTheAppPlayIsAsEver()
        {
            LobbyHooks.FirstLesson = false;
            Choose("lonewolf", 1);
            Make().StartButton.EmitPressed();
            Assert.That(LessonStart.Asked, Is.False);
            Assert.That(online.Starts, Is.EqualTo(new[] { "quick 1" }));
        }

        [Test]
        public void ALessonNobodyTookIsForgottenInTheNextLobby()
        {
            LessonStart.Ask(true);
            Make();
            Assert.That(LessonStart.Asked, Is.False);
        }

        // ------------------------------------------------------------------ PLAY A REAL PLAYER

        [Test]
        public void PlayARealPlayerSearchesAsSoonAsTheLobbyStands([Values("lonewolf", "training")] string mode)
        {
            game.FinishLesson();
            Choose(mode, 1);
            LessonStart.Next(LessonAfter.RealPlayer);
            var view = Make();
            Assert.That(online.Starts, Is.Empty);
            for (int f = 0; f < 60 && online.Starts.Count == 0; f++)
                view.Process(1.0 / 60.0);
            Assert.That(online.Starts, Is.EqualTo(new[] { "quick 1" }), "against a player, also where the card said TRAINING GROUND");
            Assert.That(game.Mode, Is.EqualTo("lonewolf"));
            for (int f = 0; f < 60; f++)
                view.Process(1.0 / 60.0);
            Assert.That(online.Starts, Has.Count.EqualTo(1), "once");
        }

        [Test]
        public void AfterSkipPlayGoesOnAsTheModeCardStands([Values("lonewolf", "training")] string mode)
        {
            game.FinishLesson();
            Choose(mode, 1);
            LessonStart.Next(LessonAfter.Play);
            var view = Make();
            for (int f = 0; f < 60 && online.Starts.Count == 0 && view.Match == null; f++)
                view.Process(1.0 / 60.0);
            Assert.That(game.Mode, Is.EqualTo(mode));
            Assert.That(online.Starts, Is.EqualTo(mode == "lonewolf" ? new[] { "quick 1" } : new string[0]), "the match he had asked for");
            Assert.That(view.Match != null, Is.EqualTo(mode == "training"), "the bot's match loads");
            Assert.That(LessonStart.Asked, Is.False, "and not the lesson again");
        }

        /// 4 VS 4 WITH BOTS: the team's match on this phone, its bots on EASY this once; the BOT LEVEL he chose stays his.
        [Test]
        public void FourAgainstFourWithBotsStartsByItself_OnEasyThisOnce([Values("lonewolf", "training")] string mode, [Values(0L, 1L, 2L)] long level)
        {
            game.FinishLesson();
            Choose(mode, 1, true);
            game.Settings["difficulty"] = level;
            long was = game.BotLevel();
            LessonStart.Next(LessonAfter.Squad);
            var view = Make();
            for (int f = 0; f < 60 && view.Match == null; f++)
                view.Process(1.0 / 60.0);
            Assert.That(view.Match, Is.Not.Null, "it loads");
            Assert.That(online.Starts, Is.Empty, "nobody is searched for");
            Assert.That((game.Mode, game.TeamSize, game.Duel), Is.EqualTo(("training", 4, false)));
            var roster = (List<object>)game.TeamMatch["roster"];
            Assert.That(roster, Has.Count.EqualTo(8));
            foreach (GDict who in roster)
                Assert.That(who["diff"], Is.EqualTo(0L), "EASY");
            Assert.That((game.Settings["difficulty"], game.BotLevel()), Is.EqualTo(((object)level, was)), "his BOT LEVEL");
            Assert.That(LessonStart.Asked, Is.False, "and not the lesson again");

            // the next one he starts himself has the level he chose
            view = Make();
            view.StartButton.EmitPressed();
            Assert.That(((GDict)((List<object>)game.TeamMatch["roster"])[7])["diff"], Is.EqualTo((long)LobbyRules.Difficulty(game)));
        }

        [Test]
        public void ADuoSearchHeHadChosenStaysOne()
        {
            game.FinishLesson();
            Choose("lonewolf", 2);
            LessonStart.Next(LessonAfter.RealPlayer);
            var view = Make();
            for (int f = 0; f < 60 && online.Starts.Count == 0 && !view.ModalOpen(); f++)
                view.Process(1.0 / 60.0);
            Assert.That(game.TeamSize, Is.EqualTo(2));
            Assert.That(game.Mode, Is.EqualTo("lonewolf"));
        }

        [Test]
        public void ItWaitsWhileAPageIsOpen()
        {
            game.FinishLesson();
            Choose("lonewolf", 1);
            LessonStart.Next(LessonAfter.RealPlayer);
            var view = Make();
            view.Dialogs.Notice("A NEW THING", "SAID AT THE START");
            for (int f = 0; f < 60; f++)
                view.Process(1.0 / 60.0);
            Assert.That(online.Starts, Is.Empty);
            view.Dialogs.CloseModal();
            for (int f = 0; f < 60 && online.Starts.Count == 0; f++)
                view.Process(1.0 / 60.0);
            Assert.That(online.Starts, Is.EqualTo(new[] { "quick 1" }));
        }

        // ------------------------------------------------------------------ PLAY THE LESSON

        [Test]
        public void HowToPlayHasItsButtonInTheLobbyAndNowhereElse()
        {
            game.Profile["matches"] = 40L;                      // (also who has played long may look at it again)
            LobbyHooks.HelpContent = mode => HowToPlay.Page();
            using var window = new GodotWindow(fonts, 1280, 720);
            var alone = window.Show(HowToPlay.Page());
            window.LayOut();
            Assert.That(alone.Q("PlayLesson"), Is.Null, "over a match there is none");
            alone.RemoveFromHierarchy();
            var view = window.Show(Make());
            view.Dialogs.HowToPlay();
            window.LayOut();
            var play = view.Q<UiButton>("PlayLesson");
            Assert.That(play, Is.Not.Null);
            Assert.That(play.text, Is.EqualTo("PLAY THE LESSON"));
            play.EmitPressed();
            Assert.That(LessonStart.Asked, Is.True);
            Assert.That(LessonStart.ByPlay, Is.False, "SKIP then only leads back");
            Assert.That(view.Dialogs.Modal, Is.Null, "the page closes, the match card stands");
            Assert.That(view.Match, Is.Not.Null);
        }

        [Test]
        public void ItAsksForTheSameQuietAsTraining()
        {
            online.Searching = "quick";
            var view = Make();
            view.StartLesson();
            Assert.That(LessonStart.Asked, Is.False);
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "a search runs: a notice says what to do first");
            view.Dialogs.CloseModal();
            online.Searching = "";
            online.Member = true;
            view.StartLesson();
            Assert.That(LessonStart.Asked, Is.False, "a leader picks what his group plays");
        }

        // ------------------------------------------------------------------ over the match

        [Test]
        public void SkipStandsBesideTheGunsPanelWithoutCoveringIt([Values(960f, 1280f, 1600f, 1607f)] float wide)
        {
            var vs = new Vector2(wide, 720f);
            HudLayout.Inset = GVec2.ZERO;
            Rect skip = LessonScene.SkipRect(vs, HudLayout.Current(new GDict()));
            GRect2 gun = HudLayout.WeaponMain((GDict)HudLayout.Current(new GDict())["weapons"], new GVec2(vs.x, vs.y));
            var panel = new Rect(gun.position.x, gun.position.y, gun.size.x, gun.size.y);
            Assert.That(skip.Overlaps(panel), Is.False);
            Assert.That(skip.xMin, Is.GreaterThan(wide * 0.5f + 100f), "right of the score");
            Assert.That(skip.xMax, Is.LessThanOrEqualTo(wide));
            Assert.That(skip.yMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(skip.width, Is.GreaterThanOrEqualTo(113f), "170 x 72 on a screen of 1080 lines");
            Assert.That(skip.height, Is.GreaterThanOrEqualTo(48f));
        }

        [Test]
        public void TheLastPageHasThreeWaysOn([Values(1280f, 1600f, 1680f)] float wide)
        {
            int played = 0, team = 0, later = 0;
            var page = LessonScene.WonPage(() => played++, () => team++, () => later++);
            Assert.That(page.Q<Label>("LessonWonTitle").text, Is.EqualTo("VICTORY"));
            var play = page.Q<UiButton>("LessonPlay");
            var four = page.Q<UiButton>("LessonSquad");
            var wait = page.Q<UiButton>("LessonLater");
            Assert.That(four.text, Is.EqualTo("4 VS 4 WITH BOTS"));
            play.EmitPressed();
            four.EmitPressed();
            wait.EmitPressed();
            Assert.That((played, team, later), Is.EqualTo((1, 1, 1)));
            using var window = new GodotWindow(fonts, (int)wide, 720);
            window.Show(page);
            window.LayOut();
            Rect a = play.worldBound, b = four.worldBound, c = wait.worldBound;
            Assert.That(b.size, Is.EqualTo(new Vector2(440f, 72f)));
            Assert.That((b.yMin - a.yMax, c.yMin - b.yMax), Is.EqualTo((8f, 8f)), "one under the other, a gap between them");
            Assert.That(a.height, Is.GreaterThan(b.height), "one is the way ...");
            Assert.That(b.height, Is.GreaterThan(c.height), "... and LATER is small");
            Assert.That(a.width, Is.GreaterThan(2f * c.width));
            Assert.That(page.Q<Label>("LessonWonTitle").worldBound.yMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(window.Root.worldBound.Contains(a.max) && window.Root.worldBound.Contains(c.max), Is.True);
        }
    }
}
