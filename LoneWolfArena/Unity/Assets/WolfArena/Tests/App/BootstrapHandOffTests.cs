using System;
using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: after its first frames the bootstrap hands over (PLAN 2.3): to the Loading scene (loading.gd)
    /// when a scene flow is registered and Loading has its entry, else straight to the Arena (today's build).
    /// The lanes' own entries for Arena and Loading are put back after each test; the live server call is off.
    /// </summary>
    public class BootstrapHandOffTests
    {
        Type arenaEntry;     // the entries lanes registered (restored after each test)
        Type loadingEntry;
        bool fakeFlowRegistered;

        public sealed class ArenaProbe : MonoBehaviour
        {
        }

        public sealed class LoadingProbe : MonoBehaviour
        {
        }

        /// <summary>The scene flow for a test while no lane has registered one (the ui lane's SceneFlow).</summary>
        sealed class FakeSceneFlow : ISceneFlow
        {
            public int Calls;
            public void GotoLogin() => Calls++;
            public void GotoLobby() => Calls++;
            public void GotoArena() => Calls++;
            public void GotoHudEditor() => Calls++;
            public string Current => SceneNames.Bootstrap;
        }

        [SetUp]
        public void Prepare()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
            Bootstrap.HandOff = true;
            AppRoot.Start();   // what the bootstrap's Awake does first: the lanes' services are in before a test looks
            arenaEntry = SceneEntry.EntryFor(SceneNames.Arena);
            loadingEntry = SceneEntry.EntryFor(SceneNames.Loading);
            SceneEntry.Unregister(SceneNames.Arena);
            SceneEntry.Unregister(SceneNames.Loading);
            fakeFlowRegistered = false;
        }

        [TearDown]
        public void Restore()
        {
            SceneEntry.Unregister(SceneNames.Arena);
            SceneEntry.Unregister(SceneNames.Loading);
            if (arenaEntry != null)
                SceneEntry.Register(SceneNames.Arena, arenaEntry);
            if (loadingEntry != null)
                SceneEntry.Register(SceneNames.Loading, loadingEntry);
            if (fakeFlowRegistered)
            {
                // Services has no single Unregister: the tests' reset (PLAN 2.2); the next AppRoot.Start registers again.
                Services.Reset();
                AppRoot.ResetForTests();
                Pump.ResetForTests();
                CrashLog.Stop();
            }
            // The overlay outlives every scene: it goes before the server call is allowed again, so no later test
            // makes a live GET /v1/status.
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
        }

        static IEnumerator LoadBootstrapAndWaitForTheHandOff()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Bootstrap, LoadSceneMode.Single);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Bootstrap));
            float until = Time.realtimeSinceStartup + 10f;
            while (SceneManager.GetActiveScene().name == SceneNames.Bootstrap && Time.realtimeSinceStartup < until)
                yield return null;
        }

        [UnityTest]
        public IEnumerator TheBootstrapHandsOverToTheArena()
        {
            SceneEntry.Register<ArenaProbe>(SceneNames.Arena);
            // With or without the ui lane's scene flow: here the Loading scene has no entry.
            LogAssert.Expect(LogType.Log, new Regex(@"^WolfArena: bootstrap hands over to Arena \("));
            yield return LoadBootstrapAndWaitForTheHandOff();
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Arena), "the bootstrap handed over");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<ArenaProbe>(), Is.Not.Null, "the Arena's entry built it");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<Bootstrap>(), Is.Null, "the bootstrap scene is gone");
            var overlay = GameObject.Find("WolfArena.DebugOverlay");
            Assert.That(overlay, Is.Not.Null, "the debug overlay outlives the bootstrap");
            Assert.That(overlay.scene.name, Is.EqualTo("DontDestroyOnLoad"));
            Assert.That(DebugOverlay.Instance, Is.Not.Null);
            Assert.That(DebugOverlay.Instance.gameObject, Is.SameAs(overlay), "one overlay");
        }

        [UnityTest]
        public IEnumerator WithASceneFlowTheBootstrapHandsOverToLoading()
        {
            if (!Services.TryGet<ISceneFlow>(out _))
            {
                Services.Register<ISceneFlow>(new FakeSceneFlow());
                fakeFlowRegistered = true;
            }
            SceneEntry.Register<LoadingProbe>(SceneNames.Loading);
            SceneEntry.Register<ArenaProbe>(SceneNames.Arena);
            LogAssert.Expect(LogType.Log, "WolfArena: bootstrap hands over to Loading (the scene flow goes on from there)");
            yield return LoadBootstrapAndWaitForTheHandOff();
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Loading), "loading.gd's scene, the Godot game's main scene");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<LoadingProbe>(), Is.Not.Null, "the Loading entry built it");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<ArenaProbe>(), Is.Null, "not the Arena");
            if (Services.Get<ISceneFlow>() is FakeSceneFlow fake)
                Assert.That(fake.Calls, Is.EqualTo(0), "the bootstrap only starts Loading; where to go next is loading.gd's");
            Assert.That(DebugOverlay.Instance, Is.Not.Null, "the overlay stays on");
        }

        [Test]
        public void TheNextSceneIsLoadingOnlyWithASceneFlowAndALoadingEntry()
        {
            Assert.That(Bootstrap.NextScene(false, false), Is.EqualTo(SceneNames.Arena), "today's build: no scene flow yet");
            Assert.That(Bootstrap.NextScene(false, true), Is.EqualTo(SceneNames.Arena), "a Loading screen without the flow it needs");
            Assert.That(Bootstrap.NextScene(true, false), Is.EqualTo(SceneNames.Arena), "never an empty Loading scene");
            Assert.That(Bootstrap.NextScene(true, true), Is.EqualTo(SceneNames.Loading));
        }

        [Test]
        public void TheHandOffLineSaysWhereAndWhy()
        {
            Assert.That(Bootstrap.HandOffLine(false, false),
                Is.EqualTo("WolfArena: bootstrap hands over to Arena (no scene flow registered yet)"));
            Assert.That(Bootstrap.HandOffLine(false, true),
                Is.EqualTo("WolfArena: bootstrap hands over to Arena (no scene flow registered yet)"));
            Assert.That(Bootstrap.HandOffLine(true, false),
                Is.EqualTo("WolfArena: bootstrap hands over to Arena (a scene flow is registered, but the Loading scene has no entry)"));
            Assert.That(Bootstrap.HandOffLine(true, true),
                Is.EqualTo("WolfArena: bootstrap hands over to Loading (the scene flow goes on from there)"));
        }
    }
}
