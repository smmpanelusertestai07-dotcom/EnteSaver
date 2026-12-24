// sp-release, tests only: Assets/WolfArena/Tests/Server/LiveTestBuildTests.cs (WolfArena.Server.Tests).
// THE LIVE-TEST BUILD's rules (Scripts/Server/LiveTestBuild.cs; plan S28), in every build: what such a build may send to
// the live server (its calls, a custom room's ticket only, the test accounts it names), its money switched off, and the
// gates of ServerConfig in a build with each switch (MaySendIn, MaySendCallIn). This run's own switches are off:
// ServerConfig.LiveTest is false here (Dotnet/WolfArena.LiveTestBuild.Tests builds the same code with the define).
// Nothing is sent: the tests call the rules alone.
using System;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class LiveTestBuildTests
    {
        const string Live = ServerConfig.BaseUrl;
        const string Mine = "0123456789abcdef0123456789abcdef";
        const string Other = "fedcba9876543210fedcba9876543210";

        [SetUp]
        public void TwoTestAccounts() => Assert.That(LiveTestBuild.SetAccounts(Mine + ", " + Other), Is.EqualTo(""));

        [TearDown]
        public void NoTestAccounts() => LiveTestBuild.SetAccounts("");

        static GDict Ask(params object[] pairs)
        {
            var d = new GDict();
            for (int i = 0; i < pairs.Length; i += 2)
                d[(string)pairs[i]] = pairs[i + 1];
            return d;
        }

        [Test]
        public void ThisRunIsNoLiveTestBuild()
        {
            bool liveTest = ServerConfig.LiveTest, liveWrites = ServerConfig.LiveWrites;
            Assert.That(liveTest, Is.False, "only the define WA_LIVE_TEST turns it on (the release mode, for one build)");
            Assert.That(liveWrites, Is.False);
            Assert.That(BuildInfo.LiveTestDefine, Is.EqualTo("WA_LIVE_TEST"));
            Assert.That(BuildInfo.LiveTestSuffix, Is.EqualTo("-LIVETEST"));
            Assert.That(ServerConfig.MaySend("GET", "/v1/me", Live), Is.False, "this build sends the live server nothing but the status");
            Assert.That(ServerConfig.MaySendCall("POST", "/v1/hello", Live, new GDict(), Mine), Is.False);
        }

        [Test]
        public void SigningInTheLobbysReadsAndACustomRoomsTicketGo()
        {
            Assert.That(LiveTestBuild.Refusal("GET", "/v1/status", null, ""), Is.EqualTo(""), "the status always (no account needed)");
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", Ask("name", "x"), Mine), Is.EqualTo(""));
            Assert.That(LiveTestBuild.Refusal("GET", "/v1/me", null, Other), Is.EqualTo(""));
            Assert.That(LiveTestBuild.Refusal("GET", "/v1/lobby?since=1764950400000", null, Mine), Is.EqualTo(""));
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/match/ticket", Ask("q", "abc", "proto", 1L, "numbers", 2L, "code", "new"), Mine),
                Is.EqualTo(""), "a new custom room");
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/match/ticket", Ask("q", "abc", "proto", 1L, "numbers", 2L, "code", "042917", "team", 1L),
                Mine), Is.EqualTo(""), "a custom room's six digits");
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/match/ticket", Ask("leave", true), Mine), Is.EqualTo(""), "out of the seat");
        }

        [Test]
        public void AQuickMatchAndAPaidChallengesRoomNeverGo()
        {
            foreach (GDict ask in new[]
            {
                Ask("q", "abc", "mode", 1L, "proto", 1L, "numbers", 2L),                       // the public queue
                Ask("q", "abc", "mode", 2L, "proto", 1L, "numbers", 2L, "group", new System.Collections.Generic.List<object>()),
                Ask("q", "abc", "proto", 1L, "numbers", 2L, "tid", "0123456789abcdef"),         // a paid challenge's room
                Ask("q", "abc", "proto", 1L, "numbers", 2L, "tid", "0123456789abcdef", "code", "new"),   // (wa-api reads the tid first)
                Ask("q", "abc", "proto", 1L, "numbers", 2L, "code", "12345"),                   // no room code: a quick match's ask
                Ask("q", "abc", "proto", 1L, "numbers", 2L, "code", "1234567"),
                Ask("q", "abc", "proto", 1L, "numbers", 2L, "code", 123456L),
                Ask("q", "abc", "proto", 1L, "numbers", 2L, "code", null),
                Ask("leave", false, "mode", 1L),
                Ask("leave", "true", "mode", 1L),
                new GDict(),
                null,
            })
            {
                string why = LiveTestBuild.Refusal("POST", "/v1/match/ticket", ask, Mine);
                Assert.That(why, Is.Not.Empty, ask == null ? "null" : GodotJson.Stringify(ask));
            }
            StringAssert.Contains("public queue is off", LiveTestBuild.TicketRefusal(Ask("q", "abc", "mode", 1L)));
            StringAssert.Contains("paid challenge", LiveTestBuild.TicketRefusal(Ask("tid", "0123456789abcdef")));
        }

        [TestCase("POST", "/v1/adult")]
        [TestCase("POST", "/v1/buy")]
        [TestCase("GET", "/v1/buy/WA0123456789ABCDEF01234567")]
        [TestCase("GET", "/v1/pay/done")]
        [TestCase("GET", "/v1/tx")]
        [TestCase("POST", "/v1/withdraw")]
        [TestCase("POST", "/v1/withdraw/cancel")]
        [TestCase("POST", "/v1/gift")]
        [TestCase("GET", "/v1/gift/limits")]
        [TestCase("POST", "/v1/recover")]
        [TestCase("POST", "/v1/recovery/new")]
        [TestCase("POST", "/v1/recovery/saved")]
        [TestCase("GET", "/v1/t/open")]
        [TestCase("POST", "/v1/t/create")]
        [TestCase("GET", "/v1/t/0123456789abcdef")]
        [TestCase("POST", "/v1/t/0123456789abcdef/join")]
        [TestCase("POST", "/v1/t/0123456789abcdef/leave")]
        [TestCase("POST", "/v1/t/0123456789abcdef/kick")]
        [TestCase("POST", "/v1/t/0123456789abcdef/result")]
        [TestCase("POST", "/v1/restore/save")]
        [TestCase("POST", "/v1/restore/find")]
        [TestCase("POST", "/v1/restore/forget")]
        [TestCase("POST", "/v1/reports/send")]
        [TestCase("GET", "/v1/reports")]
        [TestCase("POST", "/v1/match/report")]
        [TestCase("GET", "/v1/hello")]
        [TestCase("POST", "/v1/me")]
        [TestCase("GET", "/v1/match/ticket")]
        [TestCase("GET", "/v1/me/../buy")]
        [TestCase("GET", "/v1/me/")]
        [TestCase("GET", "/v1/ME")]
        [TestCase("get", "/v1/me")]
        [TestCase("GET", "")]
        public void NoMoneyNoPaidRoomNoRestoreNoReportAndNothingElse(string method, string path)
        {
            Assert.That(LiveTestBuild.PathAllowed(method, path), Is.False);
            StringAssert.Contains("not a call of the live-test build", LiveTestBuild.Refusal(method, path, new GDict(), Mine));
            Assert.That(ServerConfig.MaySendIn(false, true, method, path, Live), Is.False);
            Assert.That(ServerConfig.MaySendCallIn(false, true, method, path, Live, new GDict(), Mine), Is.False);
        }

        [Test]
        public void OnlyTheTestAccountsTheBuildNamesSendAnything()
        {
            const string Stranger = "00000000000000000000000000000000";
            Assert.That(LiveTestBuild.Accounts, Is.EqualTo(new[] { Mine, Other }));
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", new GDict(), Stranger), Does.Contain("this phone's account " + Stranger
                + " is not one of them"));
            Assert.That(LiveTestBuild.Refusal("GET", "/v1/me", null, ""), Does.Contain("this phone has no account yet"));
            Assert.That(LiveTestBuild.Refusal("GET", "/v1/status", null, Stranger), Is.EqualTo(""), "the status needs no account");
            Assert.That(LiveTestBuild.AccountProblem(Mine), Is.EqualTo(""));
            Assert.That(ServerConfig.MaySendCallIn(false, true, "POST", "/v1/hello", Live, new GDict(), Stranger), Is.False);
            Assert.That(ServerConfig.MaySendCallIn(false, true, "POST", "/v1/hello", Live, new GDict(), Mine), Is.True);

            // a list the build carries that is not one: no account at all
            foreach (string text in new[] { "", " , ", Mine + ",NOTANID", "0123456789ABCDEF0123456789ABCDEF", Mine + "0",
                         string.Join(",", Mine, Other, "11111111111111111111111111111111", "22222222222222222222222222222222",
                             "33333333333333333333333333333333") })
            {
                Assert.That(LiveTestBuild.SetAccounts(text), Is.Not.Empty, text);
                Assert.That(LiveTestBuild.Accounts, Is.Empty, text);
                Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", new GDict(), Mine), Is.Not.Empty, text);
            }
            Assert.That(LiveTestBuild.SetAccounts(Mine + "\n" + Mine + "\r\n"), Is.EqualTo(""), "the same id twice is one");
            Assert.That(LiveTestBuild.Accounts, Is.EqualTo(new[] { Mine }));
        }

        [Test]
        public void TheGatesOfEachBuild()
        {
            // a test build (both off): the live server gets the status alone; a test server everything
            Assert.That(ServerConfig.MaySendIn(false, false, "GET", "/v1/status", Live), Is.True);
            Assert.That(ServerConfig.MaySendIn(false, false, "POST", "/v1/hello", Live), Is.False);
            Assert.That(ServerConfig.MaySendCallIn(false, false, "POST", "/v1/hello", Live, new GDict(), Mine), Is.False);
            Assert.That(ServerConfig.MaySendCallIn(false, false, "POST", "/v1/buy", "http://127.0.0.1:47891", new GDict(), ""), Is.True);
            // the live-test build: its list, its accounts, a custom room's ticket; a test server still everything
            Assert.That(ServerConfig.MaySendIn(false, true, "POST", "/v1/hello", Live), Is.True);
            Assert.That(ServerConfig.MaySendIn(false, true, "POST", "/v1/t/create", Live), Is.False, "paid rooms stay hidden: RoomTexts.PaidCallsOn");
            Assert.That(ServerConfig.MaySendIn(false, true, "POST", "/v1/restore/find", Live), Is.False, "the restore stays off: DeviceRestore");
            Assert.That(ServerConfig.MaySendCallIn(false, true, "POST", "/v1/match/ticket", Live, Ask("q", "a", "code", "new"), Mine), Is.True);
            Assert.That(ServerConfig.MaySendCallIn(false, true, "POST", "/v1/match/ticket", Live, Ask("q", "a", "mode", 1L), Mine), Is.False);
            Assert.That(ServerConfig.MaySendCallIn(false, true, "POST", "/v1/buy", "http://127.0.0.1:47891", new GDict(), ""), Is.True);
            // the release (live writes): everything, as before
            Assert.That(ServerConfig.MaySendIn(true, false, "POST", "/v1/buy", Live), Is.True);
            Assert.That(ServerConfig.MaySendCallIn(true, false, "POST", "/v1/match/ticket", Live, Ask("q", "a", "mode", 1L), ""), Is.True);
            // crash reports: live writes alone (never the live-test build: MayDiag reads LiveWrites)
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagUrl), Is.False);
        }

        [Test]
        public void TheMoneyPartsAreOffAndTheMarkerIsPlain()
        {
            foreach (string part in new[] { "buy", "paid", "withdraw", "gift" })
                Assert.That(LiveTestBuild.MoneyOff(part), Is.True, part);
            Assert.That(LiveTestBuild.MoneyOff("direct_strangers"), Is.False);
            var api = new ServerApi(null, new TestClock(), null, null, new TestLog());
            api.SetCfg(ServerApi.DefaultCfg());
            Assert.That(api.Feature("buy"), Is.True, "this build reads the server's switch (its settings came: on)");
            Assert.That(LiveTestBuild.Banner, Is.EqualTo("TEST BUILD - NOT FOR PLAYERS"));
            Assert.That(LiveTestBuild.StartLine("1.14.1-unity.3-LIVETEST"), Is.EqualTo("WolfArena: TEST BUILD - NOT FOR PLAYERS "
                + "(1.14.1-unity.3-LIVETEST): talks to the live server for 2 test account(s) only: custom rooms, no quick match, no money"));
        }

        [Test]
        public void TheStartSetsTheAccountsTheBuildCarriesAndSaysSoOnce()
        {
            Assert.That(LiveTestBuild.Begin(Other + "\n", "1.14.1-unity.2-LIVETEST"), Is.EqualTo("WolfArena: TEST BUILD - NOT FOR PLAYERS "
                + "(1.14.1-unity.2-LIVETEST): talks to the live server for 1 test account(s) only: custom rooms, no quick match, no money"));
            Assert.That(LiveTestBuild.Accounts, Is.EqualTo(new[] { Other }));
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", new GDict(), Mine), Does.Contain("is not one of them"), "Mine is not named now");

            // a build that carries no accounts, or a list that is not one: nothing but the status goes, and the line says why
            string none = LiveTestBuild.Begin(null, "1.14.1-unity.2-LIVETEST");
            Assert.That(none, Does.StartWith("WolfArena: TEST BUILD - NOT FOR PLAYERS (1.14.1-unity.2-LIVETEST): talks to the live server for 0 "));
            Assert.That(none, Does.EndWith(": the build carries no test accounts (LiveTestAccounts), so nothing goes to the server"));
            Assert.That(LiveTestBuild.Accounts, Is.Empty);
            Assert.That(LiveTestBuild.Begin(Mine + ",bad", null), Does.EndWith(": not an account id (32 lower-case hex digits): bad, so nothing goes "
                + "to the server"));
            Assert.That(LiveTestBuild.Accounts, Is.Empty);
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", new GDict(), Mine), Is.Not.Empty);
            Assert.That(LiveTestBuild.Refusal("GET", "/v1/status", null, Mine), Is.EqualTo(""));
        }

        [Test]
        public void TheBannerSaysWhatTheBuildIsAndWhyAnOtherAccountSendsNothing()
        {
            Assert.That(LiveTestBuild.BannerText(Mine), Is.EqualTo("TEST BUILD - NOT FOR PLAYERS"), "a test account: the banner alone");
            Assert.That(LiveTestBuild.BannerText(Other), Is.EqualTo("TEST BUILD - NOT FOR PLAYERS"));
            Assert.That(LiveTestBuild.BannerText("00000000000000000000000000000000"), Is.EqualTo("TEST BUILD - NOT FOR PLAYERS\nthis test build "
                + "signs in only its own test accounts: this phone's account 00000000000000000000000000000000 is not one of them, so nothing "
                + "goes to the server"));
            Assert.That(LiveTestBuild.BannerText(""), Is.EqualTo("TEST BUILD - NOT FOR PLAYERS\nthis test build signs in only its own test "
                + "accounts: this phone has no account yet, so nothing goes to the server"));
            Assert.That(LiveTestBuild.BannerText(null), Is.EqualTo(LiveTestBuild.BannerText("")));
        }

        [Test]
        public void TheVersionLabelCarriesTheMarkerInTheLiveTestBuildAlone()
        {
            Assert.That(LiveTestBuild.Label(BuildInfo.Version), Is.EqualTo("1.14.1"), "this run is no live-test build: the label as it was");
            Assert.That(LiveTestBuild.LabelIn(false, "1.14.1"), Is.EqualTo("1.14.1"));
            Assert.That(LiveTestBuild.LabelIn(true, "1.14.1"), Is.EqualTo("1.14.1-LIVETEST"));
            Assert.That(LiveTestBuild.LabelIn(true, null), Is.EqualTo("-LIVETEST"));
            Assert.That(LiveTestBuild.LabelIn(false, null), Is.EqualTo(""));
            Assert.That(LiveTestBuild.MaxAccounts, Is.EqualTo(BuildInfo.LiveTestMaxAccounts));
            Assert.That(LiveTestBuild.IsAccountId(Mine), Is.True);
            Assert.That(LiveTestBuild.IsAccountId("0123456789ABCDEF0123456789ABCDEF"), Is.False);
        }
    }
}
