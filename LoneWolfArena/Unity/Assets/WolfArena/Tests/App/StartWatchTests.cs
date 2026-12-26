// The start between the boot screen's files and the next page's first picture (StartWatch): the shader warm-up waits for that picture
// (what it does to the lobby's yard: LobbySceneTests); the log's line with the three times; and how far the scene is that was asked
// for (SceneFlow.Coming), which the boot screen's percent goes on with (UI LoadingWayTests).
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class StartWatchTests
    {
        sealed class Lines : ILog
        {
            public readonly List<string> All = new List<string>();
            public void Print(string line) => All.Add(line);
            public void Warn(string line) => All.Add("WARNING: " + line);
            public void Error(string line) => All.Add("ERROR: " + line);
        }

        string folder;
        GameState game;
        Lines log;
        int warmUps;
        double now;
        Func<double> nowWas;
        Action<Action> warmWas;
        Action built;
        Func<bool> gpuWas;
        readonly List<Scene> made = new List<Scene>();
        Scene was;

        [SetUp]
        public void AStart()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            UiServices.Register();
            Services.Register<ILog>(log = new Lines());
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            Services.Register(game);
            GameMarks.ResetForTests();
            nowWas = StartWatch.Now;
            warmWas = StartWatch.WarmUp;
            gpuWas = ShaderWarmup.HasAGpu;
            StartWatch.Now = () => now;
            StartWatch.WarmUp = whenBuilt =>
            {
                warmUps++;
                built = whenBuilt;
            };
            built = null;
            ShaderWarmup.HasAGpu = () => true;                          // as on a phone
            ShaderWarmup.NothingIsMade();
            warmUps = 0;
            was = SceneManager.GetActiveScene();
            made.Clear();
            Show(SceneNames.Loading);
        }

        [UnityTearDown]
        public IEnumerator NothingLeft()
        {
            StartWatch.Now = nowWas;
            StartWatch.WarmUp = warmWas;
            ShaderWarmup.HasAGpu = gpuWas;
            ShaderWarmup.NothingIsMade();
            GameMarks.ResetForTests();
            foreach (StartWatch left in Object.FindObjectsByType<StartWatch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.Destroy(left.gameObject);
            if (was.IsValid() && was.isLoaded)
                SceneManager.SetActiveScene(was);
            else
                SceneManager.SetActiveScene(SceneManager.CreateScene("StartWatchTests.Empty"));
            foreach (Scene scene in made)
                if (scene.IsValid() && scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
            Scene login = SceneManager.GetSceneByName(SceneNames.Login);
            if (login.IsValid() && login.isLoaded)
                yield return SceneManager.UnloadSceneAsync(login);
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            PlatformTestKit.RemoveFolder(folder);
        }

        /// <summary>An empty scene of this name is the one on the screen.</summary>
        void Show(string name)
        {
            Scene scene = SceneManager.CreateScene(name);
            made.Add(scene);
            SceneManager.SetActiveScene(scene);
        }

        static bool Watching => Object.FindAnyObjectByType<StartWatch>() != null;

        List<string> Starts() => log.All.FindAll(line => line.StartsWith("[LoneWolf] start: ", StringComparison.Ordinal));

        [UnityTest]
        public IEnumerator BeforeTheLoginTheWarmUpWaitsForItsFirstPicture()
        {
            Assert.That(SceneFlow.AfterTheBoot, Is.EqualTo(SceneNames.Login), "a new player");
            now = 3.0;
            StartWatch.Begin();
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(warmUps, Is.Zero, "the login is still on its way: nothing holds it up");
            Show(SceneNames.Login);
            now = 4.52;
            yield return null;                                          // (its first frame: the page is built in it, then drawn)
            Assert.That(warmUps, Is.Zero, "not before its first picture");
            now = 4.6;
            yield return null;
            Assert.That(warmUps, Is.Zero);
            Assert.That(Starts(), Is.EqualTo(new[] { "[LoneWolf] start: files in at 3.0 s, login built at 4.5 s, seen at 4.6 s" }));
            yield return null;
            Assert.That(warmUps, Is.EqualTo(1), "now: the page is there");
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That((warmUps, Watching), Is.EqualTo((1, false)), "once, and the watch is over");
            Assert.That(Starts().Count, Is.EqualTo(1));
            Assert.That(built, Is.Null, "the login has no look of its own");
        }

        [UnityTest]
        public IEnumerator BeforeTheLobbyItWaitsToo()
        {
            game.Profile["guest_ok"] = true;
            Assert.That(SceneFlow.AfterTheBoot, Is.EqualTo(SceneNames.Lobby), "a player who has passed the login");
            now = 2.0;
            StartWatch.Begin();
            yield return null;
            Assert.That(warmUps, Is.Zero, "nothing holds the lobby up");
            Show(SceneNames.Lobby);
            now = 3.3;
            yield return null;
            yield return null;
            Assert.That(warmUps, Is.Zero, "not before its first picture");
            for (int i = 0; i < 4; i++)
                yield return null;
            Assert.That((warmUps, Watching), Is.EqualTo((1, false)));
            Assert.That(Starts(), Is.EqualTo(new[] { "[LoneWolf] start: files in at 2.0 s, lobby built at 3.3 s, seen at 3.3 s" }));
        }

        [UnityTest]
        public IEnumerator WhoHasMadeThemMeanwhileIsEnough()
        {
            StartWatch.Begin();
            Show(SceneNames.Login);
            ShaderWarmup.Made(ShaderWarmup.LevelNow());                 // (a match's card, say)
            for (int i = 0; i < 6; i++)
                yield return null;
            Assert.That((warmUps, Watching), Is.EqualTo((0, false)));
        }

        /// <summary>The login's scene without the login: nothing is built in it.</summary>
        sealed class NoPage : MonoBehaviour { }

        /// <summary>The app's own scene flow on its way to the login: how far it is, never back, and all of it once it is there.</summary>
        [UnityTest]
        public IEnumerator TheSceneFlowKnowsHowFarThePageIs()
        {
            Type page = SceneEntry.EntryFor(SceneNames.Login);
            SceneEntry.Unregister(SceneNames.Login);
            SceneEntry.Register(SceneNames.Login, typeof(NoPage));
            try
            {
                yield return TheWayToTheLogin();
            }
            finally
            {
                SceneEntry.Unregister(SceneNames.Login);
                if (page != null)
                    SceneEntry.Register(SceneNames.Login, page);
            }
        }

        static IEnumerator TheWayToTheLogin()
        {
            var flow = new SceneFlow();
            Services.Register<ISceneFlow>(flow);
            Assert.That(flow.Coming, Is.EqualTo(1.0), "nothing is on its way");
            flow.GotoLogin();
            double far = flow.Coming;
            Assert.That(far, Is.InRange(0.0, 1.0));
            float until = Time.realtimeSinceStartup + 20f;
            while (flow.OnItsWay)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the login opens");
                yield return null;
                Assert.That(flow.Coming, Is.InRange(far, 1.0), "never back");
                far = flow.Coming;
            }
            Assert.That(flow.Current, Is.EqualTo(SceneNames.Login));
            Assert.That(flow.Coming, Is.EqualTo(1.0));
        }
    }
}
