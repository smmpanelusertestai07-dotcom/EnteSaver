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
    }
}
