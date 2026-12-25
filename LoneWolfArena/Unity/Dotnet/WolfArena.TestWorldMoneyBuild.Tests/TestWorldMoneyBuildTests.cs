// THE TEST-WORLD BUILD WITH MONEY (Scripts/Server/TestWorldBuild.cs, MoneyOn), checked with the code built as that build's
// player scripts: UNITY_5_3_OR_NEWER, without UNITY_EDITOR, with BuildInfo.TestWorldDefine and BuildInfo.TestWorldMoneyDefine.
// The asserts hold no #if of their own: built without the defines, they fail; they never vanish. Nothing is sent: the server's
// fakes stand where the network is, and the world here is made up (*.example is never on the internet).
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;
using WolfArena.Server.Tests;

namespace WolfArena.TestWorldMoneyBuild.Tests
{
    using Build = WolfArena.Server.TestWorldBuild;

    public class TestWorldMoneyBuildTests
    {
        const string Gate = "0123456789abcdefghijklmn";
        const string World = "https://world.example/" + Gate;
        const string Order = "/v1/buy/WA0123456789ABCDEF01234567", Challenge = "/v1/t/0123456789abcdef", Cup = "/v1/cup/0123456789abcdef";

        [SetUp]
        public void AWorld() => Assert.That(Build.Begin(World + "\n", "x"), Does.EndWith("; with money: test coins, nothing is paid out, buying takes real rupees"));

        [TearDown]
        public void NoWorld() => TestWorldUrl.Take(null);

        static ServerApi Api(FakeHttp http, TestLog log) => new ServerApi(http, new TestClock(), null, null, log) { Cloud = new TestCloud() };

        [Test]
        public void BothSwitchesAreOnAndNoOther()
        {
            Assert.That(ServerConfig.TestWorld && RelayConfig.TestWorld, Is.True, "BuildInfo.TestWorldDefine");
            Assert.That(ServerConfig.TestWorldMoney && Build.MoneyOn, Is.True, "BuildInfo.TestWorldMoneyDefine");
            Assert.That(ServerConfig.PlayerBuild && RelayConfig.PlayerBuild, Is.True);
            Assert.That(ServerConfig.LiveWrites || ServerConfig.LiveTest, Is.False);
            Assert.That(Build.Banner, Is.EqualTo("TEST WORLD: TEST COINS"));
            Assert.That(Build.BannerText(), Is.EqualTo("TEST WORLD: TEST COINS"));
            Assert.That(Build.Label(BuildInfo.Version), Is.EqualTo(BuildInfo.Version + "-TESTWORLD"));
        }

        /// What stays shut in the kind with money: another server, a web page, a redirect, a name's look-up, a crash report.
        [Test]
        public void TheRestStaysAsInTheKindWithoutMoney()
        {
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(World));
            Assert.That(ServerConfig.BaseUrlFrom("http://127.0.0.1:47891", false), Is.EqualTo(World), "whatever the environment says");
            Assert.That(ServerConfig.MayOpenPage || ServerConfig.MayRedirect || ServerConfig.MayLookUp, Is.False);
            Assert.That(ServerConfig.DiagTarget(), Is.EqualTo(""));
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagUrl), Is.False);
            foreach (string url in new[] { ServerConfig.BaseUrl + "/v1/buy", ServerConfig.BaseUrl + "/v1/status", Cloud.RELAY_URL, "https://anywhere.example/x", "", null })
                Assert.That(ServerConfig.MayOpen(url), Is.False, url ?? "null");
            Assert.That(ServerConfig.MayOpen(World + "/v1/buy"), Is.True);
        }

        /// The queue as the game runs it: each of the money's calls goes to the world, signed over the path without the gate.
        [Test]
        public void TheMoneysCallsGoToTheWorldSignedWithoutTheGate()
        {
            var http = new FakeHttp { Hold = true };
            var log = new TestLog();
            ServerApi api = Api(http, log);
            var cloud = (TestCloud)api.Cloud;
            foreach (var (method, path, body) in new (string, string, GDict)[]
            {
                ("POST", "/v1/buy", new GDict { ["pack"] = "t1" }), ("GET", Order, null), ("GET", "/v1/tx", null),
                ("POST", "/v1/withdraw", new GDict { ["amount"] = 1L }), ("POST", "/v1/gift", new GDict()), ("GET", "/v1/gift/limits", null),
                ("POST", "/v1/recover", new GDict()), ("POST", "/v1/recovery/new", new GDict()), ("POST", "/v1/recovery/saved", new GDict()),
                ("POST", "/v1/adult", new GDict()), ("GET", "/v1/t/open?code=042917", null), ("POST", "/v1/t/create", new GDict()),
                ("GET", Challenge, null), ("POST", Challenge + "/join", new GDict()), ("POST", Challenge + "/start", new GDict()),
                ("POST", "/v1/match/ticket", new GDict { ["q"] = "abc", ["tid"] = "0123456789abcdef" }),
                ("POST", Cup + "/join", new GDict { ["entry"] = 10L }), ("GET", "/v1/me", null),
            })
            {
                http.Clear();
                http.Answer(200, new GDict { ["ok"] = true, ["now"] = 5L });
                api.Request(method, path, body, null);
                Assert.That(http.Sent.Count, Is.EqualTo(1), method + " " + path + ": " + string.Join(" | ", log.Lines));
                HttpReq req = http.Sent[0];
                Assert.That(req.Method + " " + req.Url, Is.EqualTo(method + " " + World + path));
                Assert.That(cloud.Verify(ServerApi.SignedText(method, path, FakeHttp.LongHeader(req, "X-WA-Ts"), req.Body), FakeHttp.Headers(req)["X-WA-Sig"]), Is.True, path);
            }
            Assert.That(log.Lines.Where(l => l.Contains("not sent")), Is.Empty);
        }

        [Test]
        public void ACallOnNoListAndAWorldThatIsNoneAreAnsweredNet()
        {
            var http = new FakeHttp { Hold = true };
            var log = new TestLog();
            ServerApi api = Api(http, log);
            var got = new List<ServerReply>();
            foreach (string path in new[] { "/v1/withdraw/cancel", "/v1/pay/done", Challenge + "/prize", "/v1/none" })
                api.Request("POST", path, new GDict(), got.Add);
            Assert.That(log.Lines.Count, Is.EqualTo(4));
            foreach (string line in log.Lines)
            {
                Assert.That(line, Does.StartWith("[LoneWolf] server: TEST WORLD: TEST COINS: not sent, answered \"net\": "));
                Assert.That(line, Does.Not.Contain("world.example").And.Not.Contain(Gate));
            }
            Build.Begin(ServerConfig.BaseUrl + "/" + Gate, "x");      // (a live server is no world)
            foreach (string path in new[] { "/v1/buy", "/v1/withdraw", "/v1/t/create" })
                api.Request("POST", path, new GDict(), got.Add);
            Assert.That(http.Sent, Is.Empty);
            Assert.That(got.Count, Is.EqualTo(7));
            Assert.That(got.All(r => !r.Ok && r.Err == "net"), Is.True);
        }

        /// The gates the pages ask (COINS, CUSTOM ROOM with an entry, the cups): on, and each part's switch is its world's word.
        [Test]
        public void ThePartsShowAndTheWorldsSwitchesRule()
        {
            ServerApi api = Api(new FakeHttp { Hold = true }, new TestLog());
            Assert.That(RoomTexts.PaidCallsOn(ServerApi.BaseUrl()), Is.True);
            Assert.That(ServerConfig.MaySend("POST", "/v1/buy", ServerApi.BaseUrl()), Is.True);
            Assert.That(ServerConfig.MaySend("POST", "/v1/withdraw", ServerApi.BaseUrl()), Is.True);
            GDict cfg = ServerApi.DefaultCfg();
            api.SetCfg(cfg);
            foreach (string part in new[] { "buy", "paid", "withdraw", "gift" })
                Assert.That(api.Feature(part), Is.True, part + ": the settings say on");
        }

        [Test]
        public void ThePagesSayWhatIsRealAndWhatIsNot()
        {
            Assert.That(CoinsTexts.TestMoney, Is.True);
            Assert.That(CoinsTexts.RealMoneyLine(), Is.EqualTo("THIS IS A TEST APP, BUT BUYING TAKES REAL MONEY. 1 RUPEE IS ENOUGH TO TRY."));
            Assert.That(CoinsTexts.NothingPaidLine(), Is.EqualTo("TEST APP: NOTHING IS PAID OUT."));
        }
    }
}
