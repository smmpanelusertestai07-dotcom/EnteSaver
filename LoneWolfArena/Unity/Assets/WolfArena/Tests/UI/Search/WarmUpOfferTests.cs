// search lane, tests only: Assets/WolfArena/Tests/UI/Search/WarmUpOfferTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/WarmUpOffer.cs on the real Lobby with the app's search side (LobbyOnline as LobbyHooks.Online) and a fake
// ticket desk: LONE WOLF SOLO's START searches, and after 8 s without an opponent (at once for a player who never finished a match
// against people) the search tab gets the plate WARM UP WITH A BOT / THE SEARCH GOES ON under it. It covers nothing of the lobby, not the
// wolf on his podium either, and loses no letter on 16:9, 20:9 and 21:9, also in letters a third larger than drawn; a window over the
// lobby hides it, the name box of a first start too; the X and a seat take it away. Its tap: the practice match's card
// over the lobby, which says what a warm-up is and names the bot's level; a seat that comes under that card loads the real match with
// one card on the screen. The cards' own frames are played (LobbyStartOnlineTests); nothing here talks to a network.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class WarmUpOfferTests
    {
        UiFonts fonts;
        FakeAudio audio;
        FakeSceneFlow flow;
        GameState game;
        TicketDesk desk;
        LobbyOnline online;
        GodotWindow window;
        Lobby view;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            var log = new FakeLog();
            var clock = new FakeClock { Ms = 1000 };
            flow = new FakeSceneFlow();
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
            desk = new TicketDesk();
            online = new LobbyOnline(desk.NewSearch, () => null);
            LobbyHooks.Online = online;
            CoinsPage.PaidCustomShown = null;
            CoinsPopups.ForgetPaidSwitch();
            window = null;
            view = null;
        }

        [TearDown]
        public void DropTheServices()
        {
            window?.Dispose();
            CoinsPopups.ForgetPaidSwitch();
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// The lobby on a phone of w x h, LONE WOLF SOLO on its mode card, served by the search side.
        void Open(int w = 1280, int h = 720)
        {
            window = new GodotWindow(fonts, w, h);
            view = new Lobby();
            view.Ready(new Vector2(w, h));
            window.Show(view);
            game.Mode = "lonewolf";
            view.RefreshMode();
        }

        void MetPeople()
        {
            game.CountMatch("lonewolf");
            game.RecordMatch(new GDict { ["mode_id"] = "lonewolf", ["won"] = true, ["enemy"] = "RAVEN" });
        }

        /// `seconds` of the app's frames: the search side, then the lobby; each ask answered "wait".
        void Run(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                online.Process(0.1);
                view.Process(0.1);
                if (desk.Open > 0)
                    desk.Wait(1, 2000);
            }
        }

        void Search()
        {
            view.PressStart();
            Assert.That(desk.Open, Is.EqualTo(1), "START went");
            desk.Wait(1, 2000);
        }

        WarmUpOffer Offer() => view.Search.Q<WarmUpOffer>();

        bool Offered() => Offer() != null && UiLayout.IsVisible(Offer());

        [Test]
        public void ItComesUnderTheSearchTabAfterEightSeconds()
        {
            MetPeople();
            Open();
            Assert.That(Offered(), Is.False);
            Search();
            Run(7.8);
            Assert.That(view.Search.IsShown, Is.True, "MATCHING... with its clock");
            Assert.That(Offered(), Is.False, "the first seconds are the search's as ever");
            Run(0.4);
            Assert.That(Offered(), Is.True);
            Assert.That(Offer().Button.Disabled, Is.False);
            Assert.That(Offer().Button.HeroStyle, Is.EqualTo("light"), "the search's plate is the one bright teal one");
            Assert.That(((Label)UiKit.Child(Offer().Button, "Caption")).text, Is.EqualTo("WARM UP WITH A BOT"));
            Assert.That(Offer().GoesOn.text, Is.EqualTo("THE SEARCH GOES ON"));
            EveryPage.Settle(view);
            Run(0.5);
            Assert.That(Offer().style.opacity.value, Is.EqualTo(1f), "it has come in");
            Assert.That(view.Match, Is.Null, "nothing starts by itself");
            Run(20.0);
            Assert.That(view.Match, Is.Null);
            Assert.That(Offered(), Is.True, "it stays while the search runs");
            view.Search.Cancel.EmitPressed();
            Run(0.1);
            Assert.That(Offered(), Is.False, "the X ends the search and the offer with it");
            Search();
            Run(1.0);
            Assert.That(Offered(), Is.False, "a new search counts anew");
        }

        [Test]
        public void ANewPlayerGetsItAtOnceButHisNameComesFirst()
        {
            game.Profile["name_set"] = false;
            Open();
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "the first start asks for a name");
            Search();
            Run(9.0);
            Assert.That(Offered(), Is.False, "not over the name box, nor under it");
            view.Dialogs.CloseModal();
            Run(0.1);
            Assert.That(Offered(), Is.True, "then at once");
        }

        [Test]
        public void AWindowOverTheLobbyHidesIt()
        {
            Open();
            Search();
            Run(0.1);
            Assert.That(Offered(), Is.True, "a new player's: at once");
            view.Dialogs.Notice("INBOX", "A message.");
            Run(0.1);
            Assert.That(Offered(), Is.False);
            view.Dialogs.CloseModal();
            Run(0.1);
            Assert.That(Offered(), Is.True);
        }

        [Test]
        public void ItCoversNothingAndLosesNoLetterOnAnyPhone([Values(1280, 1600, 1680)] int w, [Values(1f, 1.3f)] float letters)
        {
            Open(w);
            Search();
            Run(1.0);
            WarmUpOffer offer = Offer();
            Assert.That(Offered(), Is.True);
            Assert.That(offer.style.opacity.value, Is.EqualTo(0f), "a tab that has no place yet: nothing to see at a wrong one");
            EveryPage.Settle(view);
            Run(0.3);
            Assert.That(offer.style.opacity.value, Is.EqualTo(1f));
            offer.Query<Label>().ForEach(l => l.style.fontSize = l.resolvedStyle.fontSize * letters);
            EveryPage.Settle(view);
            Rect at = offer.worldBound, tab = view.Search.worldBound, button = offer.Button.worldBound;
            Assert.That(at.y, Is.EqualTo(tab.yMax + WarmUpOffer.GAP).Within(1f), "right under the tab");
            Assert.That(at.width, Is.EqualTo(tab.width).Within(1f));
            Assert.That(at.x, Is.EqualTo(w * Lobby.HERO_X + 720f * WarmUpOffer.BESIDE).Within(1f), "beside the wolf: his face stays in sight");
            Assert.That(at.x, Is.LessThan(tab.xMax), "and still under the tab");
            Assert.That(button.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), "a big button");
            Assert.That(at.x >= 0f && at.xMax <= w && at.yMax <= 720f, Is.True, "on the screen: " + at);
            var over = new List<string>();
            view.Query<UiButton>().ForEach(b =>
            {
                if (b == offer.Button || !Seen(b))
                    return;
                Rect r = b.worldBound;
                if (r.Overlaps(at))
                    over.Add(b.name + " " + r);
            });
            Assert.That(over, Is.Empty, "no button of the lobby under it");
            Assert.That(new PageTexts(view).Faults(), Is.Empty, "every word whole and on nothing else");
            // a finger on the button's middle and on the plate beside it finds the plate, not what is behind
            VisualElement hit = window.Root.panel.Pick(button.center);
            Assert.That(hit == offer.Button || offer.Button.Contains(hit), Is.True, "the tap is the button's: " + hit);
            hit = window.Root.panel.Pick(new Vector2(at.x + 4f, button.center.y));
            Assert.That(hit == offer || offer.Contains(hit), Is.True, "beside it the plate's: " + hit);
        }

        static bool Seen(VisualElement e)
        {
            for (VisualElement at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None || at.resolvedStyle.visibility == Visibility.Hidden)
                    return false;
            return e.worldBound.width > 0f && e.worldBound.height > 0f;
        }

        [Test]
        public void ItsTapLoadsTheWarmUpWhichSaysWhatItIs([Values(0, 1, 2)] int difficulty)
        {
            game.PickBotLevel(difficulty);
            Open();
            Search();
            Run(3.0);
            Offer().Button.EmitPressed();
            Assert.That(view.Match, Is.Not.Null, "the practice match's card over the lobby");
            Assert.That(game.Online, Is.False);
            Assert.That(game.TeamMatch.IsEmpty(), Is.True);
            Assert.That(online.Behind.Searching, Is.True, "and the search goes on");
            string[] said = Texts(view.Match);
            Assert.That(said, Has.Member(Loading.WARM_UP_DESC));
            string level = GameState.DIFFICULTY_NAMES[System.Math.Min(difficulty, 1)].ToString().ToUpperInvariant();
            Assert.That(said.Any(t => t.Contains("BOT") && t.Contains(level)), Is.True, "the bot's level as it plays: " + string.Join(" | ", said));
            Run(0.2);
            Assert.That(Offered(), Is.False);
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(audio.Played.Exists(p => p.name == "match_found"), Is.False);
        }

        static string[] Texts(VisualElement under)
        {
            var out_ = new List<string>();
            under.Query<TextElement>().ForEach(l => out_.Add(l.text));
            return out_.ToArray();
        }

        [Test]
        public void ASeatUnderTheWarmUpsCardLoadsTheRealMatchWithOneCard()
        {
            Open();
            Search();
            Run(2.0);
            Offer().Button.EmitPressed();
            Loading first = view.Match;
            for (int i = 0; i < 60 && desk.Open == 0; i++)
            {
                online.Process(0.1);
            }
            Assert.That(desk.Open, Is.EqualTo(1), "it asks on under the card");
            desk.Seat((int)MatchMode.Solo);
            online.Process(0.1);
            Assert.That(view.Match, Is.Not.SameAs(first));
            Assert.That(view.Query<Loading>().ToList(), Is.EqualTo(new[] { view.Match }), "one card over the lobby");
            Assert.That(game.Online, Is.True);
            Assert.That(Texts(view.Match), Has.No.Member(Loading.WARM_UP_DESC));
            Assert.That(audio.Played.Exists(p => p.name == "match_found"), Is.True);
            Assert.That(online.Behind.On, Is.False);
            Assert.That(flow.Calls, Is.Empty, "the first card asked for nothing");
        }
    }
}
