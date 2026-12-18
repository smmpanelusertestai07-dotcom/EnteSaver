// sp-release: Assets/WolfArena/Scripts/App/LiveTestStart.cs (WolfArena.App). THE LIVE-TEST BUILD's start (plan S28; its
// rules: WolfArena.Server.LiveTestBuild). In that build alone (ServerConfig.LiveTest, the define only the release mode
// sets for the one APK Tools/build_apk.sh --live-test makes), before the first scene and so before any server call: it
// reads the test accounts the build carries (BuildInfo.LiveTestAccountsResource, which the release mode wrote for that
// build), writes the one line that says what this build is to the log (a warning: it reaches the phone's log in every
// kind of build), and puts up the banner on every screen (LiveTestBanner). In every other build it does nothing.
// Not in Godot (Tools/ported_from/unity_only.txt). Tests: Tests/App/LiveTestBannerTests.cs.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.App
{
    /// <summary>The live-test build's start: see the file's head.</summary>
    public static class LiveTestStart
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void OnLoad()
        {
            bool liveTest = ServerConfig.LiveTest;   // (a variable: the code below is there in every build)
            if (!liveTest)
                return;
            var carried = Resources.Load<TextAsset>(BuildInfo.LiveTestAccountsResource);
            Run(carried != null ? carried.text : null, Application.version);
        }

        /// <summary>
        /// The start of a live-test build: Accounts from `accountsText` (null: the build carries none, so nothing but GET
        /// /v1/status goes), the one log line (returned: the tests read it) and the banner. `versionName`: the APK's.
        /// </summary>
        public static string Run(string accountsText, string versionName)
        {
            string line = LiveTestBuild.Begin(accountsText, versionName);
            Debug.LogWarning(line);
            LiveTestBanner.Show(PhoneAccount);
            return line;
        }

        /// <summary>The phone's account id (cloud.gd's id of its key, the one ServerApi's queue gives the rules), or "".</summary>
        public static string PhoneAccount()
        {
            return Services.TryGet(out ServerApi api) && api != null && api.Cloud != null ? api.Cloud.MyId ?? "" : "";
        }
    }
}
