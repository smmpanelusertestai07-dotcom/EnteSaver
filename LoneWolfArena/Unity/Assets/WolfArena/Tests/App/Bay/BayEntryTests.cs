// The way into MONSOON BAY: the Arena scene becomes the walk when the mode page asked for it, once, and the hall else.
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.UI.Hud;

namespace WolfArena.App.Tests
{
    public class BayEntryTests
    {
        [UnityTearDown]
        public IEnumerator Away()
        {
            BayStart.Wanted = false;
            Scene empty = SceneManager.CreateScene("After the bay " + Time.frameCount);
            Scene was = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(was);
        }

        [UnityTest]
        public IEnumerator TheArenaSceneIsTheWalkWhenTheBayWasAskedForAndItsMapOpens()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            yield return null;
            yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            Assert.IsNotNull(entry, "no walk in the Arena scene");
            Assert.IsNotNull(entry.Match.You);
            Assert.IsNull(Object.FindFirstObjectByType<Arena>(), "the hall was built as well");
            Assert.IsFalse(BayStart.Wanted, "the next match would be the walk again");
            var hud = Object.FindFirstObjectByType<HUD>();
            if (hud != null && hud.Minimap != null)              // (a run without the app's fonts has a HUD without a canvas)
            {
                Assert.IsNotNull(entry.Map, "no large map");
                entry.Map.Show(true);
                yield return null;
                Assert.IsTrue(entry.Map.Open);
                entry.Map.Show(false);
                Assert.IsFalse(entry.Map.Open);
            }
        }
    }
}
