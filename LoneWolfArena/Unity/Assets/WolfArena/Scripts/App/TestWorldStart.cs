// The test-world build: Assets/WolfArena/Scripts/App/TestWorldStart.cs (WolfArena.App). THE TEST-WORLD BUILD's start (its
// rules: WolfArena.Server.TestWorldBuild). In that build alone (ServerConfig.TestWorld, the define only the release mode
// sets for the one APK Tools/build_apk.sh --test-world makes), before the first scene and so before any call: it reads the
// address of the private test world the build carries (BuildInfo.TestWorldResource, which the release mode wrote for that
// build), writes the one line that says what this build is to the log (a warning: it reaches the phone's log in every kind
// of build; never the address), and puts up the banner on every screen (LiveTestBanner's plate with this build's words:
// what it is, and without a good address why nothing is sent). In every other build it does nothing.
// Not in Godot (Tools/ported_from/unity_only.txt). Tests: Tests/App/TestWorldStartTests.cs.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.App
{
    /// <summary>The test-world build's start: see the file's head.</summary>
    public static class TestWorldStart
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void OnLoad()
        {
            bool world = ServerConfig.TestWorld;   // (a variable: the code below is there in every build)
            if (!world)
                return;
            var carried = Resources.Load<TextAsset>(BuildInfo.TestWorldResource);
            Run(carried != null ? carried.text : null, Application.version);
        }

        /// <summary>
        /// The start of a test-world build: its world from `addressText` (null: the build carries none, so nothing at all is
        /// sent), the one log line (returned: the tests read it) and the banner. `versionName`: the APK's.
        /// </summary>
        public static string Run(string addressText, string versionName)
        {
            string line = TestWorldBuild.Begin(addressText, versionName);
            Debug.LogWarning(line);
            LiveTestBanner.ShowWords(TestWorldBuild.BannerText());
            return line;
        }
    }
}
