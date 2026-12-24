using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the scene flow's way to a scene (SceneFlow.Load): a second tap on LOBBY while the lobby is on its way does
    /// not build it a second time, and once it is there LOBBY builds it again. The lobby here is a stand-in that only counts
    /// how often it was built (the real one: LobbySceneTests).
    /// </summary>
    public class SceneFlowTests
    {
        sealed class CountedLobby : MonoBehaviour
        {
            public static int Built;

            void Awake() => Built++;
        }

        Type entryWas;
        float timeScaleWas;

        [SetUp]
        public void PutTheStandInInTheLobbysPlace()
        {
            Services.Reset();
            GameScenes.PendingNotice = null;
            timeScaleWas = Time.timeScale;
            entryWas = SceneEntry.EntryFor(SceneNames.Lobby);
            SceneEntry.Unregister(SceneNames.Lobby);
            SceneEntry.Register<CountedLobby>(SceneNames.Lobby);
            CountedLobby.Built = 0;
        }

        [UnityTearDown]
        public IEnumerator PutTheLobbyBack()
        {
            SceneEntry.Unregister(SceneNames.Lobby);
            if (entryWas != null)
                SceneEntry.Register(SceneNames.Lobby, entryWas);
            Scene lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("SceneFlowTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            Time.timeScale = timeScaleWas;
            GameScenes.SceneIn = null;
            Services.Reset();
        }

        // `more` frames after the lobby was built `times` times (or half a minute)
        static IEnumerator Until(int times, int more)
        {
            float end = Time.realtimeSinceStartup + 30f;
            while (CountedLobby.Built < times && Time.realtimeSinceStartup < end)
                yield return null;
            for (int i = 0; i < more; i++)
                yield return null;
        }

        [UnityTest]
        public IEnumerator ASecondTapOnLobbyDoesNotBuildItTwice()
        {
            var flow = new SceneFlow();
            flow.GotoLobby();
            flow.GotoLobby();                       // (the second tap, in the same frame)
            yield return null;
            if (CountedLobby.Built == 0)
                flow.GotoLobby();                   // (and one a frame later, the lobby still on its way)
            yield return Until(1, 30);
            Assert.That(CountedLobby.Built, Is.EqualTo(1), "built once");
            Assert.That(flow.Current, Is.EqualTo(SceneNames.Lobby));
            flow.GotoLobby();                       // (the next match's end)
            yield return Until(2, 30);
            Assert.That(CountedLobby.Built, Is.EqualTo(2), "once it is there, LOBBY builds it again");
        }

        [UnityTest]
        public IEnumerator ItSaysWhetherASceneIsOnItsWay()
        {
            var flow = new SceneFlow();
            Assert.That(flow.OnItsWay, Is.False, "nothing asked for");
            flow.GotoLobby();
            Assert.That(flow.OnItsWay, Is.True, "from the tap on");
            float end = Time.realtimeSinceStartup + 30f;
            while (CountedLobby.Built == 0 && Time.realtimeSinceStartup < end)
            {
                Assert.That(flow.OnItsWay, Is.True, "until the scene is there");
                yield return null;
            }
            Assert.That(CountedLobby.Built, Is.EqualTo(1));
            yield return null;
            yield return null;
            Assert.That(flow.OnItsWay, Is.False, "there");
        }
    }
}
