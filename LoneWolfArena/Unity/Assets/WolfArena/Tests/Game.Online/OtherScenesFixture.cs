// Tests only: Assets/WolfArena/Tests/Game.Online/OtherScenesFixture.cs, assembly WolfArena.Game.Online.Tests (PlayMode).
// One Editor runs the PlayMode assemblies one after another, and the app's tests before these ones leave the last scene
// they loaded: a hall with its fighters, its camera and its own frames. OtherColliders puts the walls of it aside for a
// test, but what lives there goes on (it puts a collider back on, takes the thumb's words, moves the eye). So before the
// first test of this assembly the scenes of the app go.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;

namespace WolfArena.Game.Online.Tests
{
    [SetUpFixture]
    public sealed class OtherScenesFixture
    {
        [OneTimeSetUp]
        public void TheScenesOfOtherTestsGo()
        {
            Scene empty = default;
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (!other.isLoaded || Array.IndexOf(SceneNames.All, other.name) < 0)   // (not the runner's own scene)
                    continue;
                if (!empty.IsValid())
                    empty = SceneManager.CreateScene("OtherScenesFixture.Empty");
                if (SceneManager.GetActiveScene() == other)
                    SceneManager.SetActiveScene(empty);
                // at once: a scene that is only asked to unload still stands in the first test's first frame
                foreach (GameObject root in other.GetRootGameObjects())
                    UnityEngine.Object.DestroyImmediate(root);
                TestContext.WriteLine("the scene " + other.name + " of an earlier test went");
                SceneManager.UnloadSceneAsync(other);
            }
        }
    }
}
