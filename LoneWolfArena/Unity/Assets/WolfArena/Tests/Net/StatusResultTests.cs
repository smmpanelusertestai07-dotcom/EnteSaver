using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.Net.Tests
{
    public class StatusResultTests
    {
        [Test]
        public void OkIsHttp200WithOkTrue()
        {
            var result = StatusResult.From(200, "{\"ok\":true,\"v\":1,\"test_mode\":false}", null, 123);
            Assert.That(result.Ok, Is.True);
            Assert.That(result.Line, Is.EqualTo("server OK 123 ms"));
        }

        [Test]
        public void ServerErrorShowsTheCodeAndItsErr()
        {
            var result = StatusResult.From(503, "{\"ok\":false,\"err\":\"maintenance\"}", "HTTP/1.1 503 Service Unavailable", 80);
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Line, Is.EqualTo("server error: HTTP 503 maintenance"));
        }

        [Test]
        public void NoAnswerIsNotReachable()
        {
            var result = StatusResult.From(0, "", "Cannot resolve destination host", 8000);
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Line, Is.EqualTo("server not reachable: Cannot resolve destination host"));
        }

        [Test]
        public void AnAnswerThatIsNotJsonIsNotOk()
        {
            var result = StatusResult.From(200, "<html>captive portal</html>", null, 40);
            Assert.That(result.Ok, Is.False);
            Assert.That(result.Line, Is.EqualTo("server error: HTTP 200 (answer not understood)"));
        }

        [Test]
        public void OkFalseIsNotOk()
        {
            Assert.That(StatusResult.From(200, "{\"ok\":false}", null, 5).Ok, Is.False);
        }
    }

    /// <summary>
    /// What the debug overlay's probe asks in the Editor (the owner's rule: local tests never touch the live servers):
    /// the server ServerApi talks to. Without LW_SERVER_URL that is ServerConfig.DeadUrl, the discard port of this
    /// machine; with it, that server; never BASE_URL by accident. The engine-free assemblies' player-build seam
    /// (ServerConfig.PlayerBuild, RelayConfig.PlayerBuild: the defines) agrees with UnityEngine's
    /// Application.isEditor. Only the URL is read: nothing is sent.
    /// </summary>
    public class StatusProbeUrlTests
    {
        string was;

        [SetUp]
        public void Keep() => was = Environment.GetEnvironmentVariable("LW_SERVER_URL");

        [TearDown]
        public void PutBack() => Environment.SetEnvironmentVariable("LW_SERVER_URL", was);

        [Test]
        public void TheEditorIsNoPlayerBuildForTheEngineFreeSeam()
        {
            Assert.That(Application.isEditor, Is.True, "an EditMode test runs in the Editor");
            Assert.That(ServerConfig.PlayerBuild, Is.EqualTo(!Application.isEditor), "ServerConfig's seam agrees with Application.isEditor");
            Assert.That(RelayConfig.PlayerBuild, Is.EqualTo(!Application.isEditor), "RelayConfig's seam agrees with Application.isEditor");
        }

        [Test]
        public void WithoutLwServerUrlTheProbeAsksTheDeadPort()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", null);
            Assert.That(StatusProbe.Url(), Is.EqualTo(ServerConfig.DeadUrl + ServerConfig.StatusPath));
            Assert.That(StatusProbe.Url(), Does.Not.StartWith(ServerConfig.BaseUrl), "never the live server by accident");
        }

        [Test]
        public void AnLwServerUrlWinsForTheProbe()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:47841/");
            Assert.That(StatusProbe.Url(), Is.EqualTo("http://127.0.0.1:47841" + ServerConfig.StatusPath), "its server, one trailing \"/\" dropped");
        }
    }
}
