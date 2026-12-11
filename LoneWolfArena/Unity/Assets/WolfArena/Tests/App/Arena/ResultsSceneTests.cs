using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/flow STEP 2): the results screen over the real Arena scene. The match's end hands its result to the
    /// scene's MatchScreens, whose ResultsScreen runs its frames with the capsule hero filming into its RenderTexture;
    /// CONTINUE opens page 2, LOBBY and PLAY AGAIN call the app's routing.
    /// </summary>
    public class ResultsSceneTests
    {
        ArenaEntry entry;

        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            if (!Services.TryGet<IUiFonts>(out _)) UiServices.Register();          // (the scene alone, without the Bootstrap's services)
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null && entry.Screens != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the arena and its screens");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator TheMatchesResultsRunOverTheArenaAndRouteBack()
        {
            var screens = entry.Screens;
            entry.Arena.EndRound(entry.Arena.Player);                // the match's end: the arena's own round flow, up to the results
            float until = Time.realtimeSinceStartup + (float)entry.Arena.ResultsDelay() + 6f;
            while (screens.ResultsView == null && Time.realtimeSinceStartup < until)
                yield return null;
            var results = screens.ResultsView;
            Assert.That(results, Is.Not.Null);
            string went = "";
            results.GoLobby = () => went += "lobby;";
            results.StartMatch = () => went += "match;";
            for (int i = 0; i < 6; i++)
                yield return null;                                   // (the entry calls Process each frame)
            Assert.That(results.Q<Label>("Title").text, Is.EqualTo("VICTORY"));
            Assert.That(results.Q<VisualElement>("HeroView"), Is.Not.Null);
            results.ContinueButton.EmitPressed();
            yield return null;
            Assert.That(results.Page, Is.EqualTo(2));
            Assert.That(results.Q<VisualElement>("YourRow"), Is.Not.Null);
            results.GoBack();                                        // (page 2: back to page 1)
            Assert.That(results.Page, Is.EqualTo(1));
            results.PlayAgainButton.EmitPressed();
            results.ShowPage(2);
            results.LobbyButton.EmitPressed();
            Assert.That(went, Is.EqualTo("match;lobby;"));
        }
    }
}
