// PlayMode tests of the loading page over a match on this phone (App/Scenes/MatchCover.cs): the page is there before the match, the
// match stands still under it until it can be seen, and it is gone within its time, in both halls and on the big map.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App.Tests
{
    public class MatchCoverTests
    {
        sealed class Flow : ISceneFlow
        {
            public int Arenas;
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() => Arenas++;
            public void GotoHudEditor() { }
            public string Current => "";
        }

        GameState before;

        [OneTimeSetUp]
        public void Fonts()
        {
            if (!Services.TryGet<IUiFonts>(out _))
                UiServices.Register();
            Services.TryGet(out before);
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            Services.Register<GameState>(game);
        }

        [OneTimeTearDown]
        public void Back()
        {
            if (before != null)
                Services.Register<GameState>(before);
            else
                Services.Reset();
        }

        [SetUp]
        public void AsTheApp()
        {
            Loading.ForgetTheCardForTests();
            Loading.CoverAll = true;
        }

        [UnityTearDown]
        public IEnumerator Away()
        {
            Loading.CoverAll = false;
            Loading.ForgetTheCardForTests();
            BayStart.Wanted = false;
            Time.timeScale = 1f;
            Scene empty = SceneManager.CreateScene("After the page " + Time.frameCount);
            Scene was = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(was);
        }

        static int Percent(Loading page) => int.Parse(page.Pct.text.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture);

        /// The match's own clock: what is left of its prep in a hall, the bay's from its start.
        static double? Clock()
        {
            var hall = Object.FindFirstObjectByType<Arena>();
            if (hall != null)
                return hall.PrepLeft;
            var bay = Object.FindFirstObjectByType<BayMatch>();
            return bay != null ? bay.Clock : (double?)null;
        }

        /// Opens `scene` and looks at every frame until the page is gone; what it says goes to `words`.
        static IEnumerator Watch(string scene, double limit, List<string> words)
        {
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            MatchCover cover = null;
            for (int i = 0; i < 5 && (cover = Object.FindFirstObjectByType<MatchCover>()) == null; i++)
                yield return null;
            Assert.IsNotNull(cover, "no page over the scene");
            Loading page = cover.Page;
            Assert.IsNotNull(page);
            page.Query<Label>().ForEach(l => words.Add(l.text));
            Assert.IsNull(Clock(), "the page comes before the match is built");
            Assert.AreEqual(PickingMode.Position, page.pickingMode, "it takes the taps");
            double? stood = null;
            double builtAt = 0.0;
            int under = 0, percent = Percent(page);
            bool faded = false;
            for (int i = 0; i < 900 && cover != null; i++)
            {
                Assert.AreEqual(0f, Time.timeScale, "the match runs under the page");
                double? now = Clock();
                if (now.HasValue)
                {
                    if (!stood.HasValue)
                        builtAt = Time.realtimeSinceStartupAsDouble;
                    stood ??= now;
                    Assert.AreEqual(stood.Value, now.Value, 1e-9, "its clock runs");
                    under++;
                }
                if (page.parent != null)
                {
                    Assert.GreaterOrEqual(Percent(page), percent, "the percent goes back");
                    percent = Percent(page);
                    faded |= page.style.opacity.keyword == StyleKeyword.Undefined && page.style.opacity.value > 0f && page.style.opacity.value < 1f;
                    var screen = Object.FindFirstObjectByType<HUD>();
                    if (faded)
                        Assert.AreEqual((PickingMode.Ignore, true), (page.pickingMode, screen.IsProcessingInput()), "touches go through it as it fades");
                    else if (under > 1 && page.pickingMode == PickingMode.Position)
                        Assert.IsFalse(screen.IsProcessingInput(), "a tap on the page presses a button of the match");
                }
                yield return null;
            }
            Assert.IsTrue(cover == null, "the page stays");
            Assert.IsTrue(faded, "it is cut away");
            Assert.GreaterOrEqual(under, MatchCover.DRAWN, "nobody saw to it that the match is drawn");
            Assert.Less(Time.realtimeSinceStartupAsDouble - builtAt, limit + CoverFade.SECONDS + 1.0, "(a slow machine's frames in it)");
            Assert.IsNull(page.parent);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.That(percent, Is.InRange(61, 95));
            for (int i = 0; i < 200 && Clock() == stood; i++)
                yield return null;
            Assert.AreNotEqual(stood, Clock(), "the match has begun");
            var hud = Object.FindFirstObjectByType<HUD>();
            Assert.IsNotNull(hud);
            Assert.IsTrue(hud.Visible);
        }

        [UnityTest]
        public IEnumerator AHallIsBuiltUnderThePageAndStandsStillUntilItIsSeen([ValueSource(nameof(Halls))] string scene)
        {
            var words = new List<string>();
            yield return Watch(scene, MatchCover.HALL_S, words);
            Assert.Contains("LOADING", words);
            Assert.Contains("TRAINING GROUND", words);
        }

        static readonly string[] Halls = { SceneNames.Arena, SceneNames.TeamArena };

        [UnityTest]
        public IEnumerator TheBigMapHasItsOwnPageAndAnotherMatchThereAgain()
        {
            BayStart.Wanted = true;
            var words = new List<string>();
            yield return Watch(SceneNames.Arena, MatchCover.BAY_S, words);
            Assert.Contains("MONSOON BAY", words);
            Assert.Contains(Loading.BAY_LINE, words);
            Assert.Contains(Loading.BAY_TIPS[0], words);
            bool had = Services.TryGet(out ISceneFlow was);
            var flow = new Flow();
            Services.Register<ISceneFlow>(flow);
            try
            {
                Object.FindFirstObjectByType<BayMatch>().Again();
                Assert.AreEqual((1, true), (flow.Arenas, BayStart.Wanted), "PLAY AGAIN goes on to the bay's scene");
            }
            finally
            {
                if (had)
                    Services.Register<ISceneFlow>(was);
            }
            words.Clear();
            yield return Watch(SceneNames.Arena, MatchCover.BAY_S, words);
            Assert.Contains("MONSOON BAY", words);
            Assert.Contains(Loading.BAY_TIPS[1], words, "the next tip");
        }

        [UnityTest]
        public IEnumerator BackTakesThePageAwayAtOnce()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            MatchCover cover = null;
            for (int i = 0; i < 5 && (cover = Object.FindFirstObjectByType<MatchCover>()) == null; i++)
                yield return null;
            Loading page = cover.Page;
            cover.Step(0.016, true);
            for (int i = 0; i < 5 && Object.FindFirstObjectByType<Arena>() == null; i++)
            {
                Assert.IsNotNull(page.parent, "there is no match yet to go back to");
                yield return null;
            }
            if (cover != null && page.parent != null)
                cover.Step(0.016, true);
            Assert.IsNull(page.parent);
            Assert.AreEqual(1f, Time.timeScale);
        }

        /// Without the app's word for it (every other test's scene) the match is there at once, and nothing lies over it.
        [UnityTest]
        public IEnumerator WithoutTheAppTheSceneIsBuiltAtOnce()
        {
            Loading.CoverAll = false;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            yield return null;
            Assert.IsNull(Object.FindFirstObjectByType<MatchCover>());
            Assert.IsNotNull(Object.FindFirstObjectByType<Arena>());
            Assert.AreEqual(1f, Time.timeScale);
        }

        [Test]
        public void AFadingPageLetsTheTouchesThroughAndGoes()
        {
            var host = new VisualElement();
            var page = new VisualElement();
            var inside = new VisualElement();
            page.Add(inside);
            host.Add(page);
            var fade = new CoverFade();
            fade.Step(1.0);
            Assert.IsFalse(fade.On);
            fade.Begin(page);
            Assert.IsTrue(fade.On);
            Assert.AreEqual((PickingMode.Ignore, PickingMode.Ignore), (page.pickingMode, inside.pickingMode));
            float was = 1f;
            for (double t = 0.05; t < CoverFade.SECONDS - 1e-6; t += 0.05)
            {
                fade.Step(0.05);
                Assert.Less(page.style.opacity.value, was);
                was = page.style.opacity.value;
                Assert.AreSame(host, page.parent);
            }
            fade.Step(0.05);
            Assert.IsNull(page.parent);
            Assert.IsFalse(fade.On);
            fade.Begin(page);
            Assert.IsFalse(fade.On, "a page that lies nowhere has nothing to fade");
        }
    }
}
