// search lane, tests only: Assets/WolfArena/Tests/UI/Search/WarmUpPagesTests.cs (EditMode, WolfArena.UI.Tests).
// What a warm-up shows, laid out on 16:9, 20:9 and 21:9 in the letters it is drawn in and in letters a third larger (this game has no
// letter size of its own to set: a phone's font may be wider than ours): OPPONENT FOUND in the middle with the longest name, the row STOP
// SEARCHING on the pause page over QUIT MATCH, the line in the head of the pause page and of the results, and the match card, which says that a warm-up
// counts for nothing. Every word whole, nothing on anything else, every row a finger's height.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class WarmUpPagesTests
    {
        SmalluiServices services;
        TicketDesk desk;
        LobbyOnline online;
        GodotWindow window;

        [SetUp]
        public void SetUp()
        {
            services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            Loading.TopicForTest = "rounds";
            ResultsScreen.HeroFactory = () => null;
            desk = new TicketDesk();
            online = new LobbyOnline(desk.NewSearch, () => null);
            LobbyHooks.Online = online;
        }

        [TearDown]
        public void TearDown()
        {
            window?.Dispose();
            window = null;
            Loading.TopicForTest = "";
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            services.Dispose();
        }

        void Window(int w) => window = new GodotWindow(services.Fonts, w, 720);

        static void Letters(VisualElement under, float k)
        {
            if (k != 1f)
                under.Query<TextElement>().ForEach(l => l.style.fontSize = l.resolvedStyle.fontSize * k);
            EveryPage.Settle(under);
        }

        static bool Shown(VisualElement e)
        {
            for (VisualElement at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None)
                    return false;
            return e.worldBound.width > 0f && e.worldBound.height > 0f;
        }

        void WarmUpRuns()
        {
            Assert.That(online.Start(new FakeLobby(), "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 2000);
            online.WarmUp();
            Assert.That(online.Behind.Searching, Is.True);
        }

        [Test]
        public void OpponentFoundStandsInTheMiddle([Values(1280, 1600, 1680)] int w, [Values(1f, 1.3f)] float letters, [Values("", "WOLFWOLFWOLF_7")] string vs)
        {
            Window(w);
            Assert.That(vs.Length, Is.EqualTo(0).Or.EqualTo(GameState.NAME_MAX), "the longest name");
            VisualElement page = window.Show(WarmUpScene.FoundPage(vs, out Label number));
            Letters(page, letters);
            Assert.That(new PageTexts(page).Faults(), Is.Empty);
            var title = page.Q<Label>("FoundTitle");
            Assert.That(title.worldBound.center.x, Is.EqualTo(w * 0.5f).Within(1f));
            Assert.That(number.worldBound.center.x, Is.EqualTo(w * 0.5f).Within(1f));
            Assert.That(title.worldBound.y, Is.GreaterThan(100f));
            Assert.That(number.worldBound.yMax, Is.LessThan(620f), "all of it in the screen's middle");
            Assert.That((title.worldBound.y + number.worldBound.yMax) * 0.5f, Is.EqualTo(360f).Within(2f));
            Assert.That(page.Q("FoundVs") != null, Is.EqualTo(vs.Length != 0), "no VS without a name");
            Assert.That(window.Root.panel.Pick(new Vector2(20f, 700f)), Is.SameAs(page), "no finger reaches the match under it");
        }

        [Test]
        public void StopSearchingStandsOverQuitMatchOnThePausePage([Values(1280, 1600, 1680)] int w, [Values(1f, 1.3f)] float letters)
        {
            Window(w);
            var menu = new PauseMenu();
            window.Root.Add(menu);
            menu.Ready(new Vector2(w, 720f), () => new PauseMenu.QuitState("training", false, true, false), () => { }, () => { });
            int taps = 0;
            UiButton stop = WarmUpScene.AddStopRow(menu.Settings, () => taps++);
            window.LayOut();
            Letters(stop, letters);
            Letters(menu.Quit, letters);
            EveryPage.Settle(menu);
            Rect at = stop.worldBound;
            Assert.That(at.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN));
            Assert.That(at.yMax, Is.LessThan(menu.Quit.worldBound.y), "over QUIT MATCH");
            var under = new List<string>();
            menu.Query<UiButton>().ForEach(b =>
            {
                if (b != stop && Shown(b) && b.worldBound.Overlaps(at))
                    under.Add(b.name + " " + b.worldBound);
            });
            Assert.That(under, Is.Empty, "nothing under it");
            List<string> faults = new PageTexts(menu).Faults().Where(f => f.Contains("SEARCHING") || f.Contains("QUIT")).ToList();
            Assert.That(faults, Is.Empty);
            VisualElement hit = window.Root.panel.Pick(at.center);
            Assert.That(hit == stop || stop.Contains(hit), Is.True);
            stop.EmitPressed();
            Assert.That(taps, Is.EqualTo(1));
        }

        [Test]
        public void TheLineIsReadInTheHeadOfThePausePage([Values(1280, 1600, 1680)] int w, [Values(1f, 1.3f)] float letters)
        {
            Window(w);
            var menu = new PauseMenu();
            window.Root.Add(menu);
            menu.Ready(new Vector2(w, 720f), () => new PauseMenu.QuitState("training", false, true, false), () => { }, () => { });
            AssertTheLineIsClear(menu, w, letters, "SEARCHING 12:42");
        }

        [Test]
        public void TheLineIsReadInTheHeadOfTheResults([Values(1280, 1600, 1680)] int w, [Values(1f, 1.3f)] float letters, [Values(1, 2)] int page)
        {
            Window(w);
            var results = new ResultsScreen();
            window.Root.Add(results);
            results.Setup(new GDict
            {
                { "won", true }, { "draw", false }, { "invalid", false }, { "kills", 3L }, { "damage", 412L }, { "headshots", 1L },
                { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 0L }, { "enemy", "BOT VIPER" }, { "mode", "TRAINING GROUND" },
                { "mode_id", "training" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 3L }, { "score_bot", 1L },
                { "hp_left", 120L }, { "difficulty", "NORMAL" }, { "taken", 140L }, { "deaths", 1L }, { "assists", 0L },
                { "enemy_id", "" }, { "local", false }, { "opponent_left", false },
            }, null, new Vector2(w, 720f));
            results.ShowPage(page);
            for (int i = 0; i < 100; i++)
                results.Process(0.05);
            AssertTheLineIsClear(results, w, letters, "SEARCHING 12:42   NEXT WARM-UP IN 8");
        }

        void AssertTheLineIsClear(VisualElement page, int w, float letters, string text)
        {
            var line = new WarmUpLine();
            line.Say(text);
            line.Place(new Vector2(w, 720f), null, true);
            line.Words.style.fontSize = WarmUpLine.FONT * letters;
            window.Root.Add(line);
            window.LayOut();
            EveryPage.Settle(page);
            Rect at = line.Words.worldBound;
            Assert.That(at.width, Is.GreaterThan(80f));
            Assert.That(at.center.x, Is.EqualTo(w * 0.5f).Within(1f));
            Assert.That(at.y, Is.GreaterThanOrEqualTo(0f));
            var over = new List<string>();
            foreach (PageTexts.Shown t in new PageTexts(page).All)
                if (t.Seen.width > 0f && t.Seen.height > 0f && t.Seen.Overlaps(at))
                    over.Add(t.ToString());
            page.Query<UiButton>().ForEach(b =>
            {
                if (Shown(b) && b.worldBound.Overlaps(at))
                    over.Add("button " + b.name + " " + b.worldBound);
            });
            Assert.That(over, Is.Empty, "the line at " + at + " stands on nothing of the page");
        }

        [Test]
        public void TheMatchCardSaysThatAWarmUpCountsForNothing([Values(1280, 1600, 1680)] int w, [Values(1f, 1.3f)] float letters)
        {
            Window(w);
            WarmUpRuns();
            Loading card = Loading.StartMatch(window.Root, new Vector2(w, 720f));
            window.LayOut();
            var desc = card.Q<Label>("MatchDesc");
            Assert.That(desc.text, Is.EqualTo("A warm-up: nothing counts, and the search goes on."));
            Letters(desc, letters);
            EveryPage.Settle(card);
            Assert.That(new PageTexts(card).Faults().Where(f => f.Contains("warm-up")).ToList(), Is.Empty);
        }

        [Test]
        public void AnyOtherMatchCardIsAsItWas()
        {
            Window(1280);
            Loading card = Loading.StartMatch(window.Root, new Vector2(1280f, 720f));
            Assert.That(card.Q<Label>("MatchDesc").text, Is.Not.EqualTo(Loading.WARM_UP_DESC).And.Not.Empty);
        }
    }
}
