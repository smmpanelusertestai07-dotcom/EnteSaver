// A player build's server and relay (the owner's rule: local tests never touch the live servers, and an APK always
// talks to them), checked with the code built as a player's: this project compiles Scripts/Server and
// Scripts/Net.Protocol with UNITY_5_3_OR_NEWER and without UNITY_EDITOR (the csproj says why). The asserts hold no #if
// of their own: built without those defines, they fail; they never vanish. Not a golden suite (Tools/AGENTS.txt
// GOLDEN SUITES: these values are the code's own, no file the Godot game wrote), so the goldens APK does not run it;
// it lives here, beside its project, as the Unity Editor can never run a player's branch.
using System;
using NUnit.Framework;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.PlayerBuild.Tests
{
    /// <summary>
    /// ServerApi.BaseUrl() as a phone runs it: ServerConfig.PlayerBuild is true (the #else of its #if), EnvUrl() reads
    /// nothing, and the base URL is BASE_URL (server_api.gd BASE_URL, the live server) whatever LW_SERVER_URL says: none,
    /// a test server on this machine, the dead port, a reserved test name. ServerQueueTests'
    /// APlayerBuildTalksToBaseUrlWhateverTheEnvironmentSays checks the seam BaseUrlFrom(env, true) alone, in a run that
    /// is no player build; this checks the defines and the call a phone makes, so that no change can ship an APK that
    /// talks to 127.0.0.1:9 while every other test stays green. Nothing is sent.
    /// </summary>
    public class PlayerBuildServerTests
    {
        [Test]
        public void APlayerBuildTalksToBaseUrlAndReadsNoLwServerUrl()
        {
            Assert.That(ServerConfig.PlayerBuild, Is.True, "a player build (UNITY_5_3_OR_NEWER, no UNITY_EDITOR)");
            Assert.That(ServerApi.BASE_URL.StartsWith("https://", StringComparison.Ordinal) && ServerApi.BASE_URL != ServerConfig.DeadUrl,
                Is.True, "BASE_URL is the live server, never this machine: " + ServerApi.BASE_URL);
            string was = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            try
            {
                foreach (string env in new[] { null, "http://127.0.0.1:47841", ServerConfig.DeadUrl, "https://x.test/api/" })
                {
                    Environment.SetEnvironmentVariable("LW_SERVER_URL", env);
                    string what = "LW_SERVER_URL=" + (env ?? "(none)");
                    Assert.That(ServerConfig.EnvUrl(), Is.EqualTo(""), "a player build never reads it: " + what);
                    Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerApi.BASE_URL), "the live server: " + what);
                    Assert.That(ServerApi.BasePath(), Is.EqualTo(""), "its signed paths start at /v1: " + what);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_SERVER_URL", was);
            }
        }
    }

    /// <summary>
    /// ServerConfig.LiveWrites in a player build that is no release: the APK's server is the live one (above), so its
    /// gate is what keeps a test build's accounts, matches and coins off it (PLAN 2.6). Without the release mode's define
    /// (BuildInfo.LiveWritesDefine: this project's player defines do not have it, as no test APK's do) the live server
    /// gets GET /v1/status alone and the live wa-diag nothing. Dotnet/WolfArena.ReleaseBuild.Tests holds the other side:
    /// the same code with the define writes. Nothing is sent. [sp-release]
    /// </summary>
    public class PlayerBuildLiveWritesTests
    {
        [Test]
        public void ATestApkNeverWritesToTheLiveServer()
        {
            Assert.That(ServerConfig.PlayerBuild, Is.True, "a player build (UNITY_5_3_OR_NEWER, no UNITY_EDITOR)");
            Assert.That(ServerConfig.LiveWrites, Is.False, "no release define: no live writes");
            Assert.That(ServerConfig.MaySend("GET", ServerConfig.StatusPath, ServerApi.BASE_URL), Is.True, "the status, always");
            foreach (string path in new[] { "/v1/hello", "/v1/result", "/v1/order" })
                Assert.That(ServerConfig.MaySend("POST", path, ServerApi.BASE_URL), Is.False, "POST " + path + " to the live server");
            Assert.That(ServerConfig.MaySend("GET", "/v1/reports", ServerApi.BASE_URL), Is.False, "a signed GET to the live server");
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagTarget()), Is.False, "a crash report to the live wa-diag");
            Assert.That(ServerConfig.DiagTarget(), Is.EqualTo(ServerConfig.DiagUrl), "a player build's crash server is the live one");
        }
    }

    /// <summary>
    /// Cloud.RelayUrl() as a phone runs it: RelayConfig.PlayerBuild is true (the #else of its #if), and the relay is
    /// RELAY_URL (cloud.gd RELAY_URL, the live relay) whatever LW_MQTT_URL says: none, the checks' relay on this
    /// machine, the dead port, a reserved test name (a player build never reads the variable). CloudConnectionEnvTests'
    /// APlayerBuildTalksToRelayUrlWhateverTheEnvironmentSays checks the seam RelayUrlFrom(env, true) alone, in a run that
    /// is no player build; this checks the defines and the call a phone makes, so that no change can ship an APK that
    /// dials ws://127.0.0.1:9 while every other test stays green. No socket is opened.
    /// </summary>
    public class PlayerBuildRelayTests
    {
        [Test]
        public void APlayerBuildTalksToRelayUrlAndReadsNoLwMqttUrl()
        {
            Assert.That(RelayConfig.PlayerBuild, Is.True, "a player build (UNITY_5_3_OR_NEWER, no UNITY_EDITOR)");
            Assert.That(Cloud.RELAY_URL.StartsWith("wss://", StringComparison.Ordinal) && Cloud.RELAY_URL != RelayConfig.DeadUrl,
                Is.True, "RELAY_URL is the live relay, never this machine: " + Cloud.RELAY_URL);
            string was = Environment.GetEnvironmentVariable("LW_MQTT_URL");
            try
            {
                foreach (string env in new[] { null, "ws://127.0.0.1:47821/mqtt", RelayConfig.DeadUrl, "wss://relay.test/mqtt" })
                {
                    Environment.SetEnvironmentVariable("LW_MQTT_URL", env);
                    Assert.That(Cloud.RelayUrl(), Is.EqualTo(Cloud.RELAY_URL), "the live relay: LW_MQTT_URL=" + (env ?? "(none)"));
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_MQTT_URL", was);
            }
        }

        /// <summary>
        /// A test APK's relay is the live one and its gate (LiveRelayGate with ServerConfig.LiveWrites, as NetHost.MakeCloud
        /// makes it) never opens it, so the lobby and the room list say that this build has no online play, not NO INTERNET
        /// and not CONNECTING... for ever. Dotnet/WolfArena.ReleaseBuild.Tests holds the other side: a release never says it.
        /// </summary>
        [Test]
        public void ATestApkSaysThatOnlineIsOffInIt()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "no release define");
            var cloud = new Cloud(new LiveRelayGate(null, ServerConfig.LiveWrites, null), null, null, null, null, null);
            foreach (string status in new[] { "", "preparing", "connecting", "offline" })
            {
                cloud.Status = status;
                Assert.That(cloud.OfflineLine(), Is.EqualTo("ONLINE IS OFF IN THIS TEST BUILD: TRAINING STILL WORKS."), status);
            }
        }
    }
}
