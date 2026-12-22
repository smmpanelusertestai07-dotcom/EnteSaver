// A release build's server switch (the sp-release lane), checked with the code built as the release's player scripts:
// this project compiles Scripts/Server and Scripts/Net.Protocol with UNITY_5_3_OR_NEWER, without UNITY_EDITOR and with
// the release mode's define (BuildInfo.LiveWritesDefine, WA_LIVE_WRITES; the csproj says why). The asserts hold no #if
// of their own: built without the define, they fail; they never vanish. Not a golden suite (no file the Godot game
// wrote), so the goldens APK does not run it. Nothing is sent: only the gates are asked.
using System;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.ReleaseBuild.Tests
{
    /// <summary>
    /// ServerConfig.LiveWrites in the release: the one build where the live server gets the game's writes (hello, results,
    /// coins) and the live wa-diag its crash reports (PLAN 2.6; the owner's go for the switch-over). WolfArena.PlayerBuild
    /// .Tests builds the same files without the define, and there the gate stays shut: the define is the whole switch.
    /// </summary>
    public class ReleaseBuildLiveWritesTests
    {
        [Test]
        public void TheReleaseWritesToTheLiveServer()
        {
            Assert.That(BuildInfo.LiveWritesDefine, Is.EqualTo("WA_LIVE_WRITES"), "the define this project's csproj sets");
            Assert.That(ServerConfig.PlayerBuild, Is.True, "a player build (UNITY_5_3_OR_NEWER, no UNITY_EDITOR)");
            Assert.That(ServerConfig.LiveWrites, Is.True, "the release mode's define: live writes");
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerApi.BASE_URL), "the live server");
            foreach (string path in new[] { "/v1/hello", "/v1/result", "/v1/order" })
                Assert.That(ServerConfig.MaySend("POST", path, ServerApi.BASE_URL), Is.True, "POST " + path);
            Assert.That(ServerConfig.MaySend("GET", "/v1/reports", ServerApi.BASE_URL), Is.True, "a signed GET");
            Assert.That(ServerConfig.MaySend("GET", ServerConfig.StatusPath, ServerApi.BASE_URL), Is.True, "the status");
            Assert.That(ServerConfig.DiagTarget(), Is.EqualTo(ServerConfig.DiagUrl), "the live wa-diag");
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagTarget()), Is.True, "crash reports reach it");
            Assert.That(ServerConfig.MayDiag(""), Is.False, "never to no address");
        }

        [Test]
        public void TheReleaseStillTalksOnlyToTheLiveServers()
        {
            // (a release reads no LW_SERVER_URL: a phone's environment never points it at another server)
            string was = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            try
            {
                Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:47891");
                Assert.That(ServerConfig.EnvUrl(), Is.EqualTo(""));
                Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerApi.BASE_URL));
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_SERVER_URL", was);
            }
        }

        /// <summary>
        /// The words of a build that its gate keeps off the live relay (LiveRelayGate.TEST_BUILD_LINE) never show in the
        /// release, whatever the phone is doing and whatever the relay answered: the same gate, made as NetHost.MakeCloud
        /// makes it, opens the live relay here. WolfArena.PlayerBuild.Tests holds the other side: a test APK says it.
        /// </summary>
        [Test]
        public void TheReleaseNeverSaysThatOnlineIsOffInATestBuild()
        {
            var gate = new LiveRelayGate(null, ServerConfig.LiveWrites, null);
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(Cloud.RELAY_URL), "the live relay");
            Assert.That(gate.MayOpen(Cloud.RelayUrl()), Is.True, "open to the release");
            var cloud = new Cloud(gate, null, null, null, null, null);
            foreach (string status in new[] { "", "preparing", "connecting", "online", "offline" })
                foreach (string refused in new[] { "", "full", "closed", "blocked", "hello", "refused" })
                {
                    cloud.Status = status;
                    cloud.RelayRefused = refused;
                    Assert.That(cloud.OfflineLine(), Does.Not.Contain("TEST BUILD"), status + "|" + refused);
                }
            cloud.RelayRefused = "";
            Assert.That(cloud.OfflineLine(), Is.EqualTo("NO INTERNET: RETRYING... TRAINING STILL WORKS"), "offline: the network");
        }
    }
}
