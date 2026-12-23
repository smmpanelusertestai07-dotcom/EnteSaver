// THE LIVE-TEST BUILD's server switch (the sp-release lane; plan S28), checked with the code built as that build's player
// scripts: this project compiles Scripts/Server and Scripts/Net.Protocol with UNITY_5_3_OR_NEWER, without UNITY_EDITOR and
// with the define BuildInfo.LiveTestDefine (WA_LIVE_TEST; the csproj says why). The asserts hold no #if of their own:
// built without the define, they fail; they never vanish. Nothing is sent: only the gates are asked.
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.LiveTestBuild.Tests
{
    /// <summary>
    /// ServerConfig.LiveTest in the live-test build: the live server gets its sign-in, the lobby's reads and a custom
    /// room's ticket, from the test accounts the build names only; never money, a paid room, a quick match, a restore
    /// copy or a report; its live writes and crash reports stay off; its money parts read as switched off.
    /// </summary>
    public class LiveTestBuildGateTests
    {
        const string Mine = "0123456789abcdef0123456789abcdef";
        const string Stranger = "00000000000000000000000000000000";

        [SetUp]
        public void OneTestAccount() => Assert.That(WolfArena.Server.LiveTestBuild.SetAccounts(Mine), Is.EqualTo(""));

        [TearDown]
        public void NoTestAccount() => WolfArena.Server.LiveTestBuild.SetAccounts("");

        static GDict Ask(string key, object value)
        {
            var d = new GDict();
            d["q"] = "abc";
            d["proto"] = 1L;
            d["numbers"] = 2L;
            d[key] = value;
            return d;
        }

        [Test]
        public void TheBuildTalksToTheLiveServerWithinItsRules()
        {
            string live = ServerApi.BASE_URL;
            Assert.That(BuildInfo.LiveTestDefine, Is.EqualTo("WA_LIVE_TEST"), "the define this project's csproj sets");
            Assert.That(ServerConfig.PlayerBuild, Is.True, "a player build (UNITY_5_3_OR_NEWER, no UNITY_EDITOR)");
            Assert.That(ServerConfig.LiveTest, Is.True, "the define: the live-test build");
            Assert.That(ServerConfig.LiveWrites, Is.False, "its live writes stay off");
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(live), "the live server");

            Assert.That(ServerConfig.MaySendCall("POST", "/v1/hello", live, new GDict(), Mine), Is.True, "signing in");
            Assert.That(ServerConfig.MaySendCall("GET", "/v1/me", live, null, Mine), Is.True);
            Assert.That(ServerConfig.MaySendCall("GET", "/v1/lobby?since=1", live, null, Mine), Is.True);
            Assert.That(ServerConfig.MaySendCall("POST", "/v1/match/ticket", live, Ask("code", "new"), Mine), Is.True, "a custom room");
            Assert.That(ServerConfig.MaySendCall("POST", "/v1/match/ticket", live, Ask("code", "042917"), Mine), Is.True);

            Assert.That(ServerConfig.MaySendCall("POST", "/v1/match/ticket", live, Ask("mode", 1L), Mine), Is.False, "never the public queue");
            Assert.That(ServerConfig.MaySendCall("POST", "/v1/match/ticket", live, Ask("tid", "0123456789abcdef"), Mine), Is.False,
                "never a paid challenge's room");
            foreach (string path in new[] { "/v1/buy", "/v1/withdraw", "/v1/gift", "/v1/recover", "/v1/recovery/new",
                         "/v1/recovery/saved", "/v1/t/create", "/v1/t/0123456789abcdef/join", "/v1/restore/save", "/v1/reports/send" })
            {
                Assert.That(ServerConfig.MaySend("POST", path, live), Is.False, "POST " + path);
                Assert.That(ServerConfig.MaySendCall("POST", path, live, new GDict(), Mine), Is.False, "POST " + path);
            }
            Assert.That(ServerConfig.MaySendCall("GET", "/v1/tx", live, null, Mine), Is.False, "the ledger");
            Assert.That(ServerConfig.MaySendCall("POST", "/v1/hello", live, new GDict(), Stranger), Is.False, "another account");
            Assert.That(ServerConfig.MaySendCall("GET", ServerConfig.StatusPath, live, null, Stranger), Is.True, "the status, as every build");
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagTarget()), Is.False, "no crash report from it");
        }

        [Test]
        public void ItsMoneyIsOffWhateverTheServerSays()
        {
            var api = new ServerApi(null, null, null, null, null);
            foreach (string part in new[] { "buy", "paid", "withdraw", "gift" })
            {
                Assert.That(api.Feature(part), Is.False, part + " (the built-in settings say on)");
                Assert.That(api.ClosedWhy(part), Is.Not.Empty, part);
            }
            Assert.That(api.Feature("direct_strangers"), Is.True, "not a money part: the server's");
            Assert.That(RoomTexts.PaidCallsOn(ServerApi.BASE_URL), Is.False, "the paid rooms stay hidden");
        }

        [Test]
        public void ItsVersionLabelCarriesTheMarker()
        {
            // (the login's label: "v" + LiveTestBuild.Label(BuildInfo.Version); the APK's version name gets the same end from
            // the release mode, and wa-dl's pack step refuses a version name with it)
            Assert.That(WolfArena.Server.LiveTestBuild.Label(BuildInfo.Version), Is.EqualTo("1.14.1-LIVETEST"));
            Assert.That(WolfArena.Server.LiveTestBuild.Label(BuildInfo.Version), Does.EndWith(BuildInfo.LiveTestSuffix));
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.1"), "what the game reports to the server does not change");
        }
    }
}
