// tests only: Assets/WolfArena/Tests/App/Arena/OwnScene.cs (WolfArena.App.Tests).
using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    static class OwnScene
    {
        /// <summary>The Test Framework's PlayMode runner (PlaymodeTestsController.kPlaymodeTestControllerName, a name it keeps
        /// for other tools).</summary>
        const string TEST_RUNNER = "Code-based tests runner";

        /// <summary>
        /// A new empty scene, active and the only one loaded, as a single load leaves the game: nothing else in play. What a
        /// single load keeps of a scene (its HideFlags.DontSave roots, and the test runner, whose coroutine runs the test) goes
        /// to DontDestroyOnLoad before the scene is unloaded: a PlayMode run starts in the runner's own scene, an unload
        /// destroys what is in it, and a class that came first in its run (one asked for alone) stopped in its set-up and never
        /// ended. Tests/Tour/AutoTour.cs (KeepRunner) does the same for the tours; the two assemblies do not see each other.
        /// </summary>
        public static IEnumerator Only(string name)
        {
            Scene scene = SceneManager.CreateScene(name + " " + Time.frameCount.ToString(CultureInfo.InvariantCulture));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (other == scene || !other.isLoaded)
                    continue;
                foreach (GameObject root in other.GetRootGameObjects())
                {
                    if ((root.hideFlags & HideFlags.DontSave) == HideFlags.DontSave
                        || string.Equals(root.name, TEST_RUNNER, StringComparison.Ordinal))
                        Object.DontDestroyOnLoad(root);
                }
                yield return SceneManager.UnloadSceneAsync(other);
            }
        }
    }
}
