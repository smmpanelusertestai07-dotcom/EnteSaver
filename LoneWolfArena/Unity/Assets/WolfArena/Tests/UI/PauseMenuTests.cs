using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// scripts/pause_menu.gd: the in-match menu (the settings with QUIT MATCH under their tabs), what QUIT MATCH asks first
    /// (quit_question, asks_before_quit, host_of_team: the texts as the Godot game writes them), the question's answer,
    /// the record of a left match, back and closing.
    /// </summary>
    public sealed class PauseMenuTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakePlatform platform;
        GameState game;
        AutoGraphics auto;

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
            platform = new FakePlatform { RefreshRate = 60f };
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            auto = new AutoGraphics(game, null, () => 1) { Autotest = "unit" };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(platform);
            Services.Register<AutoGraphics>(auto);
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        [TearDown]
        public void DropTheServices()
        {
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        sealed class Match
        {
            public PauseMenu.QuitState State = new PauseMenu.QuitState("training", false, true, false);
            public int Recorded, Left, Closed;
            public PauseMenu Menu;
            public VisualElement Root;
        }

        static Match Open(PauseMenu.QuitState state)
        {
            var m = new Match { State = state, Root = new VisualElement { name = "Match" } };
            m.Menu = new PauseMenu();
            m.Menu.Closed += () => m.Closed++;
            m.Root.Add(m.Menu);
            m.Menu.Ready(VIEW, () => m.State, () => m.Recorded++, () => m.Left++);
            return m;
        }

        [Test]
        public void TheQuestionsAreTheGodotGamesTexts()
        {
            Assert.That(PauseMenu.QuitQuestion(false, true), Is.Null, "the target dummy quits at one tap");
            var counted = PauseMenu.QuitQuestion(true, true).Value;
            Assert.That(counted.text, Is.EqualTo("Quit this match? It counts as a defeat and shows as LEFT in HISTORY."));
            Assert.That(counted.warning, Is.EqualTo(""));
            Assert.That(PauseMenu.QuitQuestion(true, false).Value.text, Is.EqualTo("Quit this match? It has not begun yet: nothing is counted."));
            Assert.That(PauseMenu.QuitQuestion(true, true, PauseMenu.HOST_WARNING).Value.warning,
                Is.EqualTo("YOU ARE THE HOST: QUITTING ENDS THE MATCH FOR YOUR TEAMMATE"));
            Assert.That(PauseMenu.HOST_WARNING_ALL, Is.EqualTo("YOU ARE THE HOST: QUITTING ENDS THE MATCH FOR EVERYONE"));
        }

        [Test]
        public void EveryMatchButTheDummyAsksBeforeQuitting()
        {
            Assert.That(PauseMenu.AsksBeforeQuit("training", false, true), Is.False, "the target dummy");
            Assert.That(PauseMenu.AsksBeforeQuit("training", false, false), Is.True, "the TRAINING GROUND against the bot");
            Assert.That(PauseMenu.AsksBeforeQuit("lonewolf", false, false), Is.True);
            Assert.That(PauseMenu.AsksBeforeQuit("training", true, true), Is.True, "online");
            Assert.That(PauseMenu.AsksBeforeQuit("duo", false, true), Is.True);
        }

        [Test]
        public void OnlyTheHostOfAnOnlineTeamMatchWarns()
        {
            Assert.That(PauseMenu.HostOfTeam(null), Is.False);
            Assert.That(PauseMenu.HostOfTeam(new GDict()), Is.False);
            Assert.That(PauseMenu.HostOfTeam(new GDict { { "online", true }, { "coop", true }, { "host", true } }), Is.True);
            Assert.That(PauseMenu.HostOfTeam(new GDict { { "online", true }, { "multi", true }, { "host", true } }), Is.True);
            Assert.That(PauseMenu.HostOfTeam(new GDict { { "online", true }, { "coop", true }, { "host", false } }), Is.False);
            Assert.That(PauseMenu.HostOfTeam(new GDict { { "online", false }, { "coop", true }, { "host", true } }), Is.False);
            Assert.That(PauseMenu.HostOfTeam(new GDict { { "online", true }, { "host", true } }), Is.False, "neither coop nor multi");
        }

        [Test]
        public void TheMenuIsTheSettingsInAMatchWithQuitMatchUnderTheirTabs()
        {
            var m = Open(new PauseMenu.QuitState("training", false, true, false));
            Assert.That(m.Menu.Settings, Is.Not.Null);
            Assert.That(m.Menu.Settings.InMatch, Is.True);
            Assert.That(m.Menu.Quit.text, Is.EqualTo("QUIT MATCH"));
            Assert.That(m.Menu.Quit.name, Is.EqualTo("Quit"));
            Assert.That(m.Menu.Quit.parent, Is.SameAs(m.Menu.Settings), "a child of the panel");
            Assert.That(m.Menu.Settings.MenuButtons.Count, Is.GreaterThan(0));
        }

        [Test]
        public void TheDummyQuitsAtOneTapAndRecordsNothingItself()
        {
            var m = Open(new PauseMenu.QuitState("training", false, true, false));
            m.Menu.Quit.EmitPressed();
            Assert.That(m.Menu.Settings.Question, Is.Null, "no question");
            Assert.That(m.Recorded, Is.EqualTo(1), "record_left runs (it has nothing to record)");
            Assert.That(m.Left, Is.EqualTo(1));
        }

        [Test]
        public void ACountedMatchAsksFirstAndLeavesOnQuit()
        {
            var m = Open(new PauseMenu.QuitState("training", false, false, true));
            m.Menu.Quit.EmitPressed();
            Assert.That(m.Left, Is.Zero, "asks first");
            var q = m.Menu.Settings.Question;
            Assert.That(q, Is.Not.Null);
            var ok = (UiButton)q.Q("ConfirmOk");
            Assert.That(ok.text, Is.EqualTo("QUIT"));
            var texts = q.Query<Label>().ToList();
            Assert.That(texts.Exists(l => l.text == "Quit this match? It counts as a defeat and shows as LEFT in HISTORY."), Is.True);
            ((UiButton)q.Q("ConfirmCancel")).EmitPressed();
            Assert.That(m.Left, Is.Zero, "CANCEL only closes the question");
            Assert.That(m.Menu.Settings.Question, Is.Null);
            m.Menu.Quit.EmitPressed();
            ((UiButton)m.Menu.Settings.Question.Q("ConfirmOk")).EmitPressed();
            Assert.That(m.Recorded, Is.EqualTo(1));
            Assert.That(m.Left, Is.EqualTo(1));
        }

        [Test]
        public void ACupsMatchAndAPaidRoomsSayWhatQuittingLoses_AlsoBeforeTheFirstFight()
        {
            const string cup = "Quit this match? You lose it, and it counts in your cup.";
            const string entry = "Quit this match? The other side wins and your entry is lost.";
            foreach (bool counted in new[] { false, true })
            {
                Assert.That(PauseMenu.QuitQuestion(true, counted, "", MatchStake.Cup).Value.text, Is.EqualTo(cup));
                Assert.That(PauseMenu.QuitQuestion(true, counted, "", MatchStake.Entry).Value.text, Is.EqualTo(entry));
                Assert.That(PauseMenu.QuitQuestion(true, counted, "", MatchStake.Cup, true).Value.text,
                    Is.EqualTo("Quit this match? Your team plays on without you, and it counts in your cup."));
                Assert.That(PauseMenu.QuitQuestion(true, counted, "", MatchStake.Entry, true).Value.text,
                    Is.EqualTo("Quit this match? Your team plays on without you, and your entry stays in."));
            }
            Assert.That(PauseMenu.StakeOf(MatchStake.Entry, false), Is.EqualTo(MatchStake.None), "the room waits for its players: every entry comes back");
            Assert.That(PauseMenu.StakeOf(MatchStake.Entry, true), Is.EqualTo(MatchStake.Entry));
            Assert.That(PauseMenu.StakeOf(MatchStake.Cup, false), Is.EqualTo(MatchStake.Cup), "who waits in the lobby has won a cup's match");
            Assert.That(PauseMenu.StakeOf(MatchStake.None, true), Is.EqualTo(MatchStake.None));
            var m = Open(new PauseMenu.QuitState("lonewolf", true, false, false, MatchStake.Cup));
            m.Menu.Quit.EmitPressed();
            var words = m.Menu.Settings.Question.Query<Label>().ToList().ConvertAll(l => l.text);
            Assert.That(words, Does.Contain(cup));
            Assert.That((m.Recorded, m.Left), Is.EqualTo((0, 0)), "it asks first");
        }

        [Test]
        public void TheHostOfATeamMatchIsWarned()
        {
            game.TeamMatch = new GDict { { "online", true }, { "coop", true }, { "host", true } };
            var m = Open(new PauseMenu.QuitState("duo", true, false, true));
            m.Menu.Quit.EmitPressed();
            var warning = m.Menu.Settings.Question.Q<Label>("QuitWarning");
            Assert.That(warning, Is.Not.Null);
            Assert.That(warning.text, Is.EqualTo(PauseMenu.HOST_WARNING));
        }

        [Test]
        public void TheSettingsCloseAndBackCloseTheMenu()
        {
            var m = Open(new PauseMenu.QuitState("training", false, true, false));
            m.Menu.GoBack();
            Assert.That(m.Closed, Is.EqualTo(1), "back goes to the settings, whose closing closes the menu");
            Assert.That(m.Menu.parent, Is.Null);
            Assert.That(m.Menu.IsClosing, Is.True);
            m.Menu.Close();
            Assert.That(m.Closed, Is.EqualTo(1), "once");
        }

        [Test]
        public void ClosingFromOutsideSavesAndGoesAway()
        {
            var m = Open(new PauseMenu.QuitState("training", false, false, true));
            m.Menu.Close();
            Assert.That(m.Closed, Is.EqualTo(1));
            Assert.That(m.Menu.parent, Is.Null);
        }
    }
}
