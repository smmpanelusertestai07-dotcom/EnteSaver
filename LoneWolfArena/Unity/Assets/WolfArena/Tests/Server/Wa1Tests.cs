using System;
using NUnit.Framework;
using WolfArena.Server;

namespace WolfArena.Server.Tests
{
    /// <summary>Ported from tests/server_unit.gd (_signing, _base_path). Against Godot's own outputs:
    /// Wa1GoldenTests.</summary>
    [Category("Golden")]
    public class Wa1Tests
    {
        const string EmptySha = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

        [Test]
        public void SignedTextIsWa1MethodPathTimeAndBodyHash()
        {
            // "server: the signed text is WA1, method, path with its query, time, SHA-256 of the body
            // (of "" for a GET), no LF at the end"
            string text = Wa1.SignedText("GET", "/v1/lobby?since=5", 1700000000123L, "");
            Assert.That(text, Is.EqualTo("WA1\nGET\n/v1/lobby?since=5\n1700000000123\n" + EmptySha));
            Assert.That(text.EndsWith("\n", StringComparison.Ordinal), Is.False);
        }

        [Test]
        public void BodyHashIsTheSha256OfItsUtf8Bytes()
        {
            // "server: the body's hash is the SHA-256 of its UTF-8 bytes as sent". A JSON text with a letter past
            // ASCII, its keys in the order written (Godot's JSON.stringify sorts them: it sends {"a":1,"name":"JOSÉ"},
            // which Wa1GoldenTests checks against Godot's own hash); this hash was computed apart (python3 hashlib).
            string body = "{\"name\":\"JOSÉ\",\"a\":1}";
            Assert.That(Wa1.SignedText("POST", "/v1/x", 1, body),
                Does.EndWith("\n9b8140e0cd6054adf41b152f5ec3e63af888c3901b938618de965ddd324b72da"));
            Assert.That(Wa1.Sha256Hex(""), Is.EqualTo(EmptySha));
        }

        [Test]
        public void TimeIsTheClockAndAlwaysAboveTheLastOneSent()
        {
            // "server: a request's time is the clock, always above the last one sent"
            Assert.That(Wa1.NextTs(1000, 999), Is.EqualTo(1000));
            Assert.That(Wa1.NextTs(1000, 1000), Is.EqualTo(1001));
            Assert.That(Wa1.NextTs(5, 1000), Is.EqualTo(1001));
        }

        [Test]
        public void BasePathStartsEverySignedPath()
        {
            // "server: LW_SERVER_URL sets the base URL; its own path starts the signed path": base_path() reads
            // base_url(), which has dropped one trailing "/" already (Goldens/Server/signing.json "base" has more).
            Assert.That(ServerConfig.BaseUrlFrom("https://x.test/api/", false), Is.EqualTo("https://x.test/api"));
            Assert.That(ServerConfig.BasePath(ServerConfig.BaseUrlFrom("https://x.test/api/", false)), Is.EqualTo("/api"));
            Assert.That(ServerConfig.BaseUrlFrom("", true), Is.EqualTo(ServerConfig.BaseUrl), "a player build");
            Assert.That(ServerConfig.BaseUrlFrom("", false), Is.EqualTo(ServerConfig.DeadUrl), "the Editor, dotnet: never the live server by accident");
            Assert.That(ServerConfig.BasePath(ServerConfig.BaseUrl), Is.EqualTo(""));
            Assert.That(ServerConfig.BasePath(ServerConfig.DeadUrl), Is.EqualTo(""));
            Assert.That(ServerConfig.BasePath("https://x.test"), Is.EqualTo(""));
            Assert.That(ServerConfig.BasePath("not a url"), Is.EqualTo(""));
        }

        [Test]
        public void TheGodotGamesServer()
        {
            // scripts/server_api.gd BASE_URL, STATUS_PATH and HTTP_TIMEOUT_S.
            Assert.That(ServerConfig.BaseUrl, Is.EqualTo("https://wa-api.wolfarena.workers.dev"));
            Assert.That(ServerConfig.StatusPath, Is.EqualTo("/v1/status"));
            Assert.That(ServerConfig.HttpTimeoutS, Is.EqualTo(8.0));
        }
    }
}
