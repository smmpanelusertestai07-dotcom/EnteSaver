// THE TEST-WORLD BUILD (Scripts/Server/TestWorldBuild.cs), checked with the code built as that build's player scripts: this
// project compiles Scripts/Server and Scripts/Net.Protocol with UNITY_5_3_OR_NEWER, without UNITY_EDITOR and with the define
// BuildInfo.TestWorldDefine (WA_TEST_WORLD; the csproj says why). The asserts hold no #if of their own: built without the
// define, they fail; they never vanish. Nothing is sent: the server's and the relay's fakes stand where the network is. The
// world here is made up (*.example is never on the internet).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Server;
using WolfArena.Server.Tests;

namespace WolfArena.TestWorldBuild.Tests
{
    using Build = WolfArena.Server.TestWorldBuild;

    /// <summary>
    /// The test-world build's two clients: the accounts' server's and the relay's go to the world the build names and to
    /// nothing else, whatever they are asked; the signature is without the gate; money is off; without a world nothing goes.
    /// </summary>
    public class TestWorldBuildGateTests
    {
        const string Gate = "0123456789abcdefghijklmn";
        const string World = "https://world.example/" + Gate;
        const string Relay = "wss://world.example/" + Gate + "/mqtt";

        [SetUp]
        public void AWorld() => Assert.That(Build.Begin(World + "\n", "x"), Does.Contain("https://<host hidden>"));

        [TearDown]
        public void NoWorld() => TestWorldUrl.Take(null);

        static string[] LiveUrls => new[]
        {
            ServerConfig.BaseUrl, ServerConfig.BaseUrl + "/v1/status", ServerConfig.BaseUrl + "/v1/hello", Cloud.RELAY_URL,
            ServerConfig.DiagUrl + ServerConfig.DiagPath, "https://" + ServerApi.UPDATE_HOSTS[0] + "/", "wss://wa-match.wolfarena.workers.dev/v1/match/x",
        };

        [Test]
        public void TheDefineTurnsBothSwitchesOnAndNoOther()
        {
            Assert.That(BuildInfo.TestWorldDefine, Is.EqualTo("WA_TEST_WORLD"), "the define this project's csproj sets");
            Assert.That(ServerConfig.PlayerBuild && RelayConfig.PlayerBuild, Is.True, "a player build (UNITY_5_3_OR_NEWER, no UNITY_EDITOR)");
            Assert.That(ServerConfig.TestWorld, Is.True, "the define: the test-world build");
            Assert.That(RelayConfig.TestWorld, Is.EqualTo(ServerConfig.TestWorld), "the relay's switch is the same one");
            Assert.That(ServerConfig.LiveWrites, Is.False);
            Assert.That(ServerConfig.LiveTest, Is.False);
            Assert.That(ServerConfig.TestWorldMoney || Build.MoneyOn || CoinsTexts.TestMoney, Is.False,
                "without money (its kind with money: Dotnet/WolfArena.TestWorldMoneyBuild.Tests)");
            Assert.That(CoinsTexts.RealMoneyLine() + CoinsTexts.NothingPaidLine(), Is.EqualTo(""));
        }

        [Test]
        public void EveryAddressIsTheWorldsAndNoLiveOneIsOpened()
        {
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(World));
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(Relay));
            Assert.That(ServerConfig.BaseUrlFrom("http://127.0.0.1:47891", false), Is.EqualTo(World), "whatever the environment says");
            Assert.That(RelayConfig.RelayUrlFrom("ws://127.0.0.1:47821", false), Is.EqualTo(Relay));
            Assert.That(ServerConfig.DiagTarget(), Is.EqualTo(""), "crash reports stay on the phone");
            foreach (string url in LiveUrls)
                Assert.That(ServerConfig.MayOpen(url), Is.False, url);
            foreach (string url in new[] { "", null, "https://anywhere.example/x", "http://127.0.0.1:9/v1/status", World, World + "/v2/x" })
                Assert.That(ServerConfig.MayOpen(url), Is.False, url ?? "null");
            foreach (string url in new[] { World + "/v1/status", World + "/v1/hello", Relay, "wss://world.example/v1/match/q1-0123" })
                Assert.That(ServerConfig.MayOpen(url), Is.True, url);
            Assert.That(ServerConfig.MayRedirect, Is.False);
            Assert.That(ServerConfig.MayLookUp, Is.False);
            Assert.That(ServerConfig.MayOpenPage, Is.False);
            foreach (string target in new[] { ServerConfig.DiagUrl, "http://127.0.0.1:47895", "https://a.invalid", World, "", null })
                Assert.That(ServerConfig.MayDiag(target), Is.False, "no crash report: " + (target ?? "null"));
        }

        /// The rule refuses each live server by name, and the list of them is what the game's own consts say.
        [Test]
        public void TheRuleKnowsEveryLiveServerOfTheGame()
        {
            var hosts = new List<string> { new Uri(ServerConfig.BaseUrl).Host, new Uri(Cloud.RELAY_URL).Host, new Uri(ServerConfig.DiagUrl).Host };
            hosts.AddRange(ServerApi.UPDATE_HOSTS);
            Assert.That(TestWorldUrl.LIVE_HOSTS, Is.EquivalentTo(hosts));
            foreach (string host in hosts)
            {
                Assert.That(TestWorldUrl.IsLiveHost(host), Is.True, host);
                Assert.That(Build.Begin("https://" + host + "/" + Gate, "x"), Does.Contain("a live server's"), host);
                Assert.That(TestWorldUrl.Has, Is.False);
            }
        }

        static ServerApi Api(FakeHttp http, TestLog log) => new ServerApi(http, new TestClock(), null, null, log) { Cloud = new TestCloud() };

        /// The queue as the game runs it: the calls that go, each to the world's address with the gate, each signed over the
        /// path from /v1 on (the world's front takes the gate off before the server sees the call).
        [Test]
        public void TheCallsGoToTheWorldSignedWithoutTheGate()
        {
            Assert.That(ServerApi.BasePath(), Is.EqualTo(""), "no gate in what is signed");
            var http = new FakeHttp { Hold = true };
            var log = new TestLog();
            ServerApi api = Api(http, log);
            var cloud = (TestCloud)api.Cloud;
            foreach (var (method, path, body) in new (string, string, GDict)[]
            {
                ("POST", "/v1/hello", new GDict { ["name"] = "x" }), ("GET", "/v1/me", null), ("GET", "/v1/lobby?since=0", null),
                ("POST", "/v1/match/ticket", new GDict { ["q"] = "abc", ["mode"] = 1L }), ("POST", "/v1/reports/send", new GDict()),
            })
            {
                http.Clear();
                http.Answer(200, new GDict { ["ok"] = true, ["now"] = 5L });
                api.Request(method, path, body, null);
                Assert.That(http.Sent.Count, Is.EqualTo(1), method + " " + path);
                HttpReq req = http.Sent[0];
                Assert.That(req.Method, Is.EqualTo(method));
                Assert.That(req.Url, Is.EqualTo(World + path), "the gate is in the address");
                Dictionary<string, string> h = FakeHttp.Headers(req);
                string signed = ServerApi.SignedText(method, path, FakeHttp.LongHeader(req, "X-WA-Ts"), req.Body);
                Assert.That(cloud.Verify(signed, h["X-WA-Sig"]), Is.True, "signed over " + path);
                Assert.That(cloud.Verify(ServerApi.SignedText(method, "/" + Gate + path, FakeHttp.LongHeader(req, "X-WA-Ts"), req.Body), h["X-WA-Sig"]), Is.False,
                    "never with the gate");
            }
            Assert.That(log.Lines.Where(l => l.Contains("not sent")), Is.Empty);
        }

        [Test]
        public void MoneyAndCallsOnNoListAreAnsweredNetAndNeverSent()
        {
            var http = new FakeHttp { Hold = true };
            var log = new TestLog();
            ServerApi api = Api(http, log);
            var got = new List<ServerReply>();
            foreach (string path in new[] { "/v1/buy", "/v1/withdraw", "/v1/gift", "/v1/recover", "/v1/recovery/new", "/v1/recovery/saved",
                "/v1/t/create", "/v1/t/0123456789abcdef/join", "/v1/none" })
                api.Request("POST", path, new GDict(), got.Add);
            foreach (string path in new[] { "/v1/tx", "/v1/buy/WA0123456789ABCDEF01234567", "/v1/t/open" })
                api.Request("GET", path, null, got.Add);
            api.Request("POST", "/v1/match/ticket", new GDict { ["q"] = "abc", ["tid"] = "0123456789abcdef" }, got.Add);
            api.Request("POST", "/v1/buy", new GDict(), got.Add);
            Assert.That(http.Sent, Is.Empty);
            Assert.That(got.Count, Is.EqualTo(14));
            Assert.That(got.All(r => !r.Ok && r.Err == "net"), Is.True, "answered as with no network");
            Assert.That(log.Lines.Count, Is.EqualTo(13), "each refused call once in the log: " + string.Join(" | ", log.Lines));
            foreach (string line in log.Lines)
            {
                Assert.That(line, Does.StartWith("[LoneWolf] server: TEST WORLD - NOT FOR PLAYERS: not sent, answered \"net\": "));
                Assert.That(line, Does.Not.Contain("world.example").And.Not.Contain(Gate));
            }
            foreach (string part in new[] { "buy", "paid", "withdraw", "gift" })
            {
                Assert.That(api.Feature(part), Is.False, part + " (the built-in settings say on)");
                Assert.That(api.ClosedWhy(part), Is.Not.Empty, part);
            }
            Assert.That(api.Feature("direct_strangers"), Is.True, "not a money part: the server's");
            Assert.That(RoomTexts.PaidCallsOn(ServerApi.BaseUrl()), Is.False, "the paid rooms stay hidden");
        }

        /// A build without a good address: not one call leaves, not even the status, and no link is asked for.
        [Test]
        public void WithoutAWorldNothingIsSentAtAll()
        {
            foreach (string text in new[] { null, "", "https://world.example/short", World + "\n" + World, ServerConfig.BaseUrl + "/" + Gate })
            {
                Assert.That(Build.Begin(text, "x"), Does.EndWith(", so nothing is sent"), text ?? "null");
                Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerConfig.DeadUrl));
                Assert.That(Cloud.RelayUrl(), Is.EqualTo(RelayConfig.DeadUrl));
                var http = new FakeHttp { Hold = true };
                ServerApi api = Api(http, new TestLog());
                foreach (string path in new[] { "/v1/status", "/v1/me", "/v1/lobby?since=0" })
                    api.Request("GET", path, null, null);
                foreach (string path in new[] { "/v1/hello", "/v1/match/ticket", "/v1/reports/send", "/v1/restore/find" })
                    api.Request("POST", path, new GDict(), null);
                Assert.That(http.Sent, Is.Empty, text ?? "null");
                Assert.That(api.DiagReady, Is.False);
                foreach (string url in LiveUrls.Concat(new[] { World + "/v1/status", Relay, ServerConfig.DeadUrl + "/v1/status", "", null }))
                    Assert.That(ServerConfig.MayOpen(url), Is.False, url ?? "null");
                Assert.That(Build.BannerText(), Does.Contain("\nno online play: "));
            }
        }

        [Test]
        public void TheUpdateLinkIsNoneWhateverTheServerSays()
        {
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestLog());
            http.Answer(200, new GDict { ["ok"] = true, ["now"] = 5L, ["update_url"] = "https://" + ServerApi.UPDATE_HOSTS[0] + "/", ["min_version_code"] = 999999L });
            api.Request("GET", ServerApi.STATUS_PATH, null, null);
            Assert.That(http.Sent.Count, Is.EqualTo(1));
            Assert.That(api.UpdateUrl(), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ the relay

        static Cloud Online(FakeNetFactory net, FakeServerLink server, FakeClock clock, RecordingLog log, bool liveWrites)
        {
            var c = new Cloud(new LiveRelayGate(net, liveWrites, log), clock, new MemoryFileStore(), null, server, log);
            c.randf = () => 0.5;
            c.UseKey(GoldenCloud.TestKey());
            return c;
        }

        [Test]
        public void TheRelayIsTheWorldsAndTheGateOpensNoOther()
        {
            foreach (bool liveWrites in new[] { false, true })
            {
                var gate = new LiveRelayGate(new FakeNetFactory(), liveWrites, null);
                Assert.That(gate.MayOpen(Relay), Is.True);
                foreach (string url in new[] { Cloud.RELAY_URL, "ws://127.0.0.1:47821", "wss://a.invalid/mqtt", RelayConfig.DeadUrl, Relay + "/", "", null })
                    Assert.That(gate.MayOpen(url), Is.False, url ?? "null");
            }
            var net = new FakeNetFactory();
            var log = new RecordingLog();
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            Cloud c = Online(net, new FakeServerLink { HelloOk = true }, clock, log, false);
            c.StartLobby();
            Assert.That(net.Last, Is.Not.Null, "the link opens");
            Assert.That(net.Last.Url, Is.EqualTo(Relay));
            Assert.That(log.Lines, Is.Empty, "nothing is refused, so nothing is said");
        }

        /// The world's relay is a real one: it takes only accounts its server made, so the phone waits for the hello's answer
        /// as with the live relay (a check's own relay is logged in to at once).
        [Test]
        public void TheRelayWaitsForTheServersHello()
        {
            var net = new FakeNetFactory();
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            var server = new FakeServerLink { HelloOk = false };
            Cloud c = Online(net, server, clock, new RecordingLog(), false);
            c.StartLobby();
            Assert.That(net.Made, Is.Empty, "no answer to the hello yet: the relay waits");
            server.HelloOk = true;
            for (int i = 0; i < 4; i++)
            {
                clock.TicksUs += 250000;
                c.Process(0.25);
            }
            Assert.That(net.Made.Count, Is.EqualTo(1), "then the link opens");
            Assert.That(net.Last.Url, Is.EqualTo(Relay));
        }

        [Test]
        public void WithoutAWorldTheRelayStaysOffAndSaysSoOnceWithoutAnAddress()
        {
            Build.Begin(null, "x");
            var net = new FakeNetFactory();
            var log = new RecordingLog();
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            Cloud c = Online(net, new FakeServerLink { HelloOk = true }, clock, log, true);
            c.StartLobby();
            for (int i = 0; i < 200; i++)
            {
                clock.TicksUs += 500000;
                c.Process(0.5);
            }
            Assert.That(net.Made.All(ws => string.IsNullOrEmpty(ws.Url)), Is.True, "no socket was asked to connect");
            Assert.That(c.OfflineLine(), Is.EqualTo(LiveRelayGate.TEST_BUILD_LINE));
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: [LoneWolf] relay: TEST WORLD - NOT FOR PLAYERS: only this build's own test world is opened, so online play stays off" }));
        }

        // ------------------------------------------------------------------ the match and the marker

        [Test]
        public void ASeatsUrlIsTheWorldsMatchServerAndNoOtherIsOpened()
        {
            string seat = TestWorldUrl.MatchUrls + "q1-0123456789abcdef";
            Assert.That(seat, Is.EqualTo("wss://world.example/v1/match/q1-0123456789abcdef"));
            Assert.That(MatchSocket.IsMatchUrl(seat, false), Is.True, "the match's own rule takes it");
            Assert.That(ServerConfig.MayOpen(seat), Is.True);
            foreach (string other in new[] { "wss://other.example/v1/match/q1", "ws://127.0.0.1:8790/v1/match/q1", "wss://wa-match.wolfarena.workers.dev/v1/match/q1" })
                Assert.That(ServerConfig.MayOpen(other), Is.False, other);
        }

        [Test]
        public void ItsVersionLabelCarriesTheMarker()
        {
            Assert.That(Build.Label(BuildInfo.Version), Is.EqualTo(BuildInfo.Version + "-TESTWORLD"));
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.1"), "what the game reports to the server does not change");
        }
    }
}
