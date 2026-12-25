// The test-world build, tests only: Assets/WolfArena/Tests/Server/TestWorldBuildTests.cs (WolfArena.Server.Tests). THE
// TEST-WORLD BUILD's rules (Scripts/Server/TestWorldBuild.cs), in every build: which calls such a build sends its private
// test world, that money, another server and a call on no list never go, that it sends nothing without a world, and that no
// line or message of it holds the world's address. This run's own switch is off (ServerConfig.TestWorld), so nothing of an
// ordinary build changes; Dotnet/WolfArena.TestWorldBuild.Tests builds the same code with the define on. Nothing is sent:
// the tests call the rules alone.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class TestWorldBuildTests
    {
        const string Gate = "0123456789abcdefghijklmn";
        const string World = "https://world.example/" + Gate;       // (no *.invalid: that is a test server for every build)

        [SetUp]
        public void AWorld() => TestWorldBuild.Begin(World, "x");

        [TearDown]
        public void NoWorld()
        {
            TestWorldBuild.Begin(World, "x");      // (no problem left for the next test's banner ..
            TestWorldUrl.Take(null);               // .. and no world)
        }

        static GDict Ask(params object[] pairs)
        {
            var d = new GDict();
            for (int i = 0; i < pairs.Length; i += 2)
                d[(string)pairs[i]] = pairs[i + 1];
            return d;
        }

        [Test]
        public void ThisRunIsNoTestWorldBuildAndNothingOfItChanges()
        {
            bool world = ServerConfig.TestWorld;
            Assert.That(world, Is.False, "only the define WA_TEST_WORLD turns it on (the release mode, for one build)");
            Assert.That(BuildInfo.TestWorldDefine, Is.EqualTo("WA_TEST_WORLD"));
            Assert.That(ServerConfig.MayOpen("https://anywhere.example/x"), Is.True, "every other build is left to its own gates");
            Assert.That(ServerConfig.MayOpen(null), Is.True);
            Assert.That(ServerConfig.MayRedirect && ServerConfig.MayLookUp && ServerConfig.MayOpenPage, Is.True);
            // a world that is there (this fixture's) is nobody's in this build
            Assert.That(ServerConfig.BaseUrlFrom("", true), Is.EqualTo(ServerConfig.BaseUrl));
            Assert.That(ServerConfig.BaseUrlFrom("", false), Is.EqualTo(ServerConfig.DeadUrl));
            Assert.That(ServerConfig.BaseUrlFrom("http://127.0.0.1:47891/", false), Is.EqualTo("http://127.0.0.1:47891"));
            Assert.That(ServerConfig.MaySend("POST", "/v1/hello", World), Is.False, "another server gets the status alone");
            Assert.That(ServerConfig.MaySend("GET", "/v1/status", World), Is.True);
            Assert.That(ServerConfig.MaySendCall("POST", "/v1/buy", "http://127.0.0.1:47891", new GDict(), ""), Is.True, "a test server everything");
            Assert.That(ServerApi.BasePath(), Is.EqualTo(ServerConfig.BasePath(ServerApi.BaseUrl())));
            var api = new ServerApi(null, new TestClock(), null, null, new TestLog());
            api.SetCfg(ServerApi.DefaultCfg());
            Assert.That(api.Feature("buy"), Is.True, "this build reads the server's switch (its settings came: on)");
            Assert.That(TestWorldBuild.Label("1.14.1"), Is.EqualTo("1.14.1"));
        }

        [Test]
        public void EveryCallOfTheGameButTheMoneysGoesToTheWorld()
        {
            foreach (var (method, path, body) in new (string, string, GDict)[]
            {
                ("GET", "/v1/status", null),
                ("POST", "/v1/hello", Ask("name", "x")),
                ("GET", "/v1/me", null),
                ("GET", "/v1/lobby?since=1764950400000", null),
                ("POST", "/v1/match/ticket", Ask("q", "abc", "mode", 1L, "proto", 1L, "numbers", 2L)),                    // a quick match
                ("POST", "/v1/match/ticket", Ask("q", "abc", "mode", 2L, "group", new List<object>())),                  // a group's
                ("POST", "/v1/match/ticket", Ask("q", "abc", "code", "new")),                                           // a custom room
                ("POST", "/v1/match/ticket", Ask("q", "abc", "code", "042917", "team", 1L)),
                ("POST", "/v1/match/ticket", Ask("leave", true)),
                ("POST", "/v1/match/ticket", Ask("leave", true, "tid", "0123456789abcdef")),                             // (wa-api reads the leave first)
                ("POST", "/v1/reports/send", new GDict()),
                ("GET", "/v1/reports", null),
                ("GET", "/v1/notes?v=32", null),                                                                         // the INBOX
                ("POST", "/v1/notes/read?v=32", new GDict()),
                ("GET", "/v1/support", null),
                ("POST", "/v1/support/send", new GDict()),
                ("POST", "/v1/support/read", new GDict()),
                ("POST", "/v1/restore/find", new GDict()),
                ("POST", "/v1/restore/save", new GDict()),
                ("POST", "/v1/restore/forget", new GDict()),
            })
            {
                Assert.That(TestWorldBuild.Refusal(method, path, World, body), Is.EqualTo(""), method + " " + path);
                Assert.That(TestWorldBuild.PathRefusal(method, path, World), Is.EqualTo(""), method + " " + path);
            }
        }

        [TestCase("POST", "/v1/adult")]
        [TestCase("POST", "/v1/buy")]
        [TestCase("GET", "/v1/buy/WA0123456789ABCDEF01234567")]
        [TestCase("GET", "/v1/pay/done")]
        [TestCase("GET", "/v1/tx")]
        [TestCase("GET", "/v1/tx?since=1")]
        [TestCase("POST", "/v1/withdraw")]
        [TestCase("POST", "/v1/withdraw/cancel")]
        [TestCase("POST", "/v1/gift")]
        [TestCase("GET", "/v1/gift/limits")]
        [TestCase("POST", "/v1/recover")]
        [TestCase("POST", "/v1/recovery/new")]
        [TestCase("POST", "/v1/recovery/saved")]
        [TestCase("GET", "/v1/t/open")]
        [TestCase("GET", "/v1/t/open?code=042917")]
        [TestCase("POST", "/v1/t/create")]
        [TestCase("GET", "/v1/t/0123456789abcdef")]
        [TestCase("POST", "/v1/t/0123456789abcdef/join")]
        [TestCase("POST", "/v1/t/0123456789abcdef/kick")]
        [TestCase("POST", "/v1/t/0123456789abcdef/result")]
        public void MoneyNeverGoes(string method, string path)
        {
            Assert.That(TestWorldBuild.IsMoneyPath(path), Is.True);
            Assert.That(TestWorldBuild.Refusal(method, path, World, new GDict()), Does.EndWith(": money is off in the test-world build"));
            Assert.That(TestWorldBuild.PathAllowed(method, path), Is.False);
        }

        /// <summary>The cups go there (new in Unity, design/CUPS.txt): the list, a cup's page and its steps, its match's ticket;
        /// signing up only for one without an entry, as the page says it with the call.</summary>
        [Test]
        public void CupsGo_ButNoneWithAnEntryIsJoined()
        {
            const string cup = "/v1/cup/0123456789abcdef";
            foreach ((string method, string path, GDict body) in new (string, string, GDict)[]
            {
                ("GET", "/v1/cups", null), ("GET", cup, null), ("POST", cup + "/join", Ask("entry", 0L)), ("POST", cup + "/leave", new GDict()),
                ("POST", cup + "/check", new GDict()), ("POST", cup + "/ready", new GDict()), ("POST", cup + "/stop", new GDict()),
                ("POST", "/v1/match/ticket", Ask("q", "abc", "tid", "0123456789abcdef", "cup", true)),
            })
            {
                Assert.That(TestWorldBuild.PathAllowed(method, path), Is.True, path);
                Assert.That(TestWorldBuild.Refusal(method, path, World, body), Is.Empty, path);
            }
            foreach (GDict body in new[] { Ask("entry", 10L), Ask("entry", false), new GDict(), null })
                Assert.That(TestWorldBuild.Refusal("POST", cup + "/join", World, body), Is.EqualTo("a cup with an entry: money is off in the test-world build"));
            Assert.That(TestWorldBuild.TicketRefusal(Ask("q", "abc", "tid", "0123456789abcdef", "cup", "yes")), Is.Not.Empty);
            foreach ((string method, string path) in new[] { ("POST", "/v1/cups"), ("POST", cup), ("GET", cup + "/join"), ("POST", cup + "/prize"), ("GET", "/v1/cup/"), ("GET", "/v1/cup/x"), ("GET", cup + "0"), ("POST", cup + "/join/") })
                Assert.That(TestWorldBuild.PathAllowed(method, path), Is.False, method + " " + path);
        }

        [Test]
        public void APaidChallengesRoomNeverGoes()
        {
            Assert.That(TestWorldBuild.Refusal("POST", "/v1/match/ticket", World, Ask("q", "abc", "tid", "0123456789abcdef")),
                Is.EqualTo("a paid challenge's room: money is off in the test-world build"));
            Assert.That(TestWorldBuild.TicketRefusal(Ask("q", "abc", "tid", "0123456789abcdef", "code", "new")), Is.Not.Empty, "(wa-api reads the tid first)");
            Assert.That(TestWorldBuild.TicketRefusal(Ask("leave", false, "tid", "0123456789abcdef")), Is.Not.Empty);
            Assert.That(TestWorldBuild.TicketRefusal(null), Is.EqualTo("a match ticket's ask with no body"));
        }

        [TestCase("POST", "/v1/match/report")]
        [TestCase("POST", "/v1/diag")]
        [TestCase("GET", "/v1/hello")]
        [TestCase("POST", "/v1/me")]
        [TestCase("GET", "/v1/match/ticket")]
        [TestCase("GET", "/v1/me/../buy")]
        [TestCase("GET", "/v1/me/")]
        [TestCase("GET", "/v1/ME")]
        [TestCase("get", "/v1/me")]
        [TestCase("GET", "/v2/me")]
        [TestCase("GET", "/v1/toy")]
        [TestCase("GET", "")]
        [TestCase("GET", null)]
        [TestCase(null, "/v1/me")]
        public void ACallOnNoListNeverGoes(string method, string path)
        {
            Assert.That(TestWorldBuild.IsMoneyPath(path), Is.False);
            Assert.That(TestWorldBuild.PathAllowed(method, path), Is.False);
            Assert.That(TestWorldBuild.Refusal(method, path, World, new GDict()), Does.EndWith(": not on the test-world build's list of calls"));
        }

        [Test]
        public void AnotherServerGetsNothingAtAll()
        {
            foreach (string other in new[]
            {
                ServerConfig.BaseUrl, ServerConfig.DiagUrl, ServerConfig.DeadUrl, "https://world.example", World + "/", World + "x",
                "http://world.example/" + Gate, "https://world.example:443/" + Gate, "http://127.0.0.1:47891", "https://a.invalid", "", null,
            })
            {
                Assert.That(TestWorldBuild.Refusal("POST", "/v1/hello", other, new GDict()), Is.EqualTo("another server than this build's test world"), other ?? "null");
                Assert.That(TestWorldBuild.PathRefusal("GET", "/v1/status", other), Is.Not.Empty, "not even the status: " + (other ?? "null"));
            }
        }

        [Test]
        public void WithoutAWorldNothingGoesAndTheBannerSaysWhy()
        {
            foreach (string text in new[] { null, "", "not an address", World + "\n" + World, ServerConfig.BaseUrl + "/" + Gate })
            {
                string line = TestWorldBuild.Begin(text, "1.14.1-unity.2-TESTWORLD");
                Assert.That(line, Does.StartWith("WolfArena: TEST WORLD - NOT FOR PLAYERS (1.14.1-unity.2-TESTWORLD): "), text ?? "null");
                Assert.That(line, Does.EndWith(", so nothing is sent"));
                Assert.That(TestWorldUrl.Has, Is.False);
                foreach (string baseUrl in new[] { World, ServerConfig.BaseUrl, ServerConfig.DeadUrl, "" })
                {
                    Assert.That(TestWorldBuild.Refusal("GET", "/v1/status", baseUrl, null), Is.EqualTo("no test world: nothing is sent"));
                    Assert.That(TestWorldBuild.Refusal("POST", "/v1/hello", baseUrl, new GDict()), Is.EqualTo("no test world: nothing is sent"));
                }
                Assert.That(TestWorldBuild.BannerText(), Does.StartWith("TEST WORLD - NOT FOR PLAYERS\nno online play: "));
                Assert.That(TestWorldBuild.BannerText(), Does.EndWith(". Build it again with its address"));
            }
            Assert.That(TestWorldBuild.Begin(null, null), Is.EqualTo("WolfArena: TEST WORLD - NOT FOR PLAYERS (): the build carries no address "
                + "(TestWorldAddress), so nothing is sent"));
        }

        [Test]
        public void NoLineAndNoMessageHoldsTheAddress()
        {
            string line = TestWorldBuild.Begin(World + "\n", "1.14.1-unity.2-TESTWORLD");
            Assert.That(line, Is.EqualTo("WolfArena: TEST WORLD - NOT FOR PLAYERS (1.14.1-unity.2-TESTWORLD): talks to the private test world "
                + "https://<host hidden> only, never to a live server; no money"));
            Assert.That(TestWorldBuild.BannerText(), Is.EqualTo("TEST WORLD - NOT FOR PLAYERS"));
            var said = new List<string>
            {
                line, TestWorldBuild.BannerText(),
                TestWorldBuild.Refusal("POST", "/v1/buy", World, null), TestWorldBuild.Refusal("POST", "/v1/hello", ServerConfig.BaseUrl, null),
                TestWorldBuild.Refusal("GET", "/v1/none", World, null), TestWorldBuild.Refusal("POST", "/v1/match/ticket", World, null),
                TestWorldBuild.Begin(World + "/", "v"), TestWorldBuild.BannerText(), TestWorldBuild.Begin(World + "\n" + World, "v"), TestWorldBuild.BannerText(),
            };
            foreach (string s in said)
            {
                Assert.That(s, Does.Not.Contain("world.example"));
                Assert.That(s, Does.Not.Contain(Gate.Substring(0, 8)));
            }
        }

        [Test]
        public void TheMoneyPartsAreOffAndTheMarkerIsPlain()
        {
            foreach (string part in new[] { "buy", "paid", "withdraw", "gift" })
                Assert.That(TestWorldBuild.MoneyOff(part), Is.True, part);
            Assert.That(TestWorldBuild.MoneyOff("direct_strangers"), Is.False);
            Assert.That(TestWorldBuild.Banner, Is.EqualTo("TEST WORLD - NOT FOR PLAYERS"));
            Assert.That(TestWorldBuild.LabelIn(true, "1.14.1"), Is.EqualTo("1.14.1-TESTWORLD"));
            Assert.That(TestWorldBuild.LabelIn(true, null), Is.EqualTo("-TESTWORLD"));
            Assert.That(TestWorldBuild.LabelIn(false, "1.14.1"), Is.EqualTo("1.14.1"));
            Assert.That(TestWorldBuild.LabelIn(false, null), Is.EqualTo(""));
        }

        /// A new path of the game must be decided in TestWorldBuild: every "/v1/..." string of the scripts is a call it sends,
        /// one of the money's, or one of the few that are no call of wa-api's.
        [Test, Category("NotOnThePhone")]   // (it reads the game's own scripts)
        public void EveryPathTheScriptsNameIsDecided()
        {
            var other = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["/v1/match/"] = "the match server's rooms (MatchSocket.MatchPath, TestWorldUrl.MatchUrls)",
                ["/v1/diag"] = "crash reports: off (ServerConfig.DiagTarget)",
                ["/v1/"] = "what the world's calls start with (TestWorldUrl)",
                ["/v1/cup/"] = "what a cup's calls start with, its id after it (IsCupCall)",
            };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> file in ScriptSources.All)
            {
                foreach (Match m in Regex.Matches(file.Value, "\"(/v1/[^\"]*)\""))
                {
                    string path = m.Groups[1].Value;
                    seen.Add(path);
                    bool sent = TestWorldBuild.PathAllowed("GET", path) || TestWorldBuild.PathAllowed("POST", path);
                    Assert.That(sent || TestWorldBuild.IsMoneyPath(path) || other.ContainsKey(path), Is.True,
                        file.Key + " names " + path + ": say in TestWorldBuild whether a test-world build sends it (Calls, Money)");
                    Assert.That(sent && TestWorldBuild.IsMoneyPath(path), Is.False, path);
                }
            }
            foreach (string path in new[] { "/v1/status", "/v1/hello", "/v1/me", "/v1/match/ticket", "/v1/buy", "/v1/t/create", "/v1/reports", "/v1/restore/save" })
                Assert.That(seen, Does.Contain(path), "the scan reads the scripts");
            foreach (string path in other.Keys)
                Assert.That(seen, Does.Contain(path));
        }
    }
}
