// The test-world build, tests only: Assets/WolfArena/Tests/Core/TestWorldUrlTests.cs (WolfArena.Core.Tests). THE ADDRESS
// OF THE PRIVATE TEST WORLD (Scripts/Core/TestWorldUrl.cs): what is one and what is not, that no message ever holds the
// address, what the world serves, and that a build without a good one has no world at all. The addresses here are made up
// (*.invalid and *.example are never on the internet).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Tests
{
    [Category("Golden")]
    public class TestWorldUrlTests
    {
        const string Gate = "0123456789abcdefghijklmn";                        // 24 characters
        const string Good = "https://world.invalid/" + Gate;

        [SetUp]
        [TearDown]
        public void NoWorld() => TestWorldUrl.Take(null);

        [Test]
        public void TheTestWorldBuildIsOneDefineAPackageAndAMarker()
        {
            Assert.That(BuildInfo.TestWorldDefine, Is.EqualTo("WA_TEST_WORLD"));
            Assert.That(BuildInfo.TestWorldDefine, Is.Not.EqualTo(BuildInfo.LiveTestDefine).And.Not.EqualTo(BuildInfo.LiveWritesDefine));
            Assert.That(BuildInfo.TestWorldSuffix, Is.EqualTo("-TESTWORLD"), "Tools/build_apk.sh looks for it");
            Assert.That(BuildInfo.TestWorldBanner, Is.EqualTo("TEST WORLD - NOT FOR PLAYERS"));
            Assert.That(BuildInfo.TestWorldLabel, Is.EqualTo("WOLF WORLD TEST"));
            Assert.That(BuildInfo.TestWorldResource, Is.EqualTo("TestWorldAddress"), "Tools/check_project.py's TEST_WORLD_ADDRESS");
            Assert.That(BuildInfo.TestWorldPackage, Is.EqualTo("com.lonewolf.arena.world"), "its own app: neither the game's nor the test app's");
            Assert.That(BuildInfo.IsReleasePackage(BuildInfo.TestWorldPackage), Is.False);
        }

        [TestCase("world.invalid", Gate)]
        [TestCase("srv1.world.example", Gate)]
        [TestCase("a-b.c2.example", "abcdefghijklmnopqrstuvwxyz0123456789abcd")]    // 40 characters
        [TestCase("x.y", "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
        [TestCase("1.2.3.example", "000000000000000000000000")]
        [TestCase("workers.dev.example", Gate)]                                       // (another domain, whatever it starts with)
        [TestCase("notworkers.dev", Gate)]
        [TestCase("wolf-world-front.wolfarena.workers.dev", Gate)]                    // (the world beside the live servers: its front)
        [TestCase("wolf-world-front.another-name.workers.dev", Gate)]
        public void AnAddressIsHttpsAHostAndAGate(string host, string gate)
        {
            string text = "https://" + host + "/" + gate;
            foreach (string end in new[] { "", "\n", "\r\n" })
            {
                Assert.That(TestWorldUrl.Problem(text + end, out string h, out string g), Is.Null, text);
                Assert.That(h, Is.EqualTo(host));
                Assert.That(g, Is.EqualTo(gate));
            }
        }

        static IEnumerable<TestCaseData> Bad()
        {
            string g23 = Gate.Substring(1), g41 = "abcdefghijklmnopqrstuvwxyz0123456789abcde";
            string longName = new string('a', 64) + ".example";
            string longHost = string.Join(".", new string('a', 60), new string('b', 60), new string('c', 60), new string('d', 60), "abcdefghijk.example");
            foreach (var (text, why) in new (string, string)[]
            {
                (null, "no address"), ("", "no address"), ("\n", "no address"), ("\r\n", "no address"),
                // not https
                ("http://world.invalid/" + Gate, "does not start with https://"),
                ("wss://world.invalid/" + Gate, "does not start with https://"),
                ("HTTPS://world.invalid/" + Gate, "does not start with https://"),
                ("Https://world.invalid/" + Gate, "does not start with https://"),
                ("https:/world.invalid/" + Gate, "does not start with https://"),
                ("//world.invalid/" + Gate, "does not start with https://"),
                ("world.invalid/" + Gate, "does not start with https://"),
                (" " + Good, "does not start with https://"),
                ("\uFEFF" + Good, "does not start with https://"),
                ("https:// world.invalid/" + Gate, "a space"),
                (Good + " ", "a space"), (Good + "\t", "a space"),
                // no user name, port, query, fragment, % or backslash
                ("https://user@world.invalid/" + Gate, "a user name"),
                ("https://user:word@world.invalid/" + Gate, "a port"),
                ("https://world.invalid@evil.example/" + Gate, "a user name"),
                ("https://world.invalid:443/" + Gate, "a port"),
                ("https://world.invalid:8443/" + Gate, "a port"),
                ("https://[::1]/" + Gate, "a character that is not"),
                (Good + "?a=1", "a query"), (Good + "?", "a query"),
                (Good + "#x", "a fragment"), (Good + "#", "a fragment"),
                ("https://world.invalid/%30" + Gate, "\"%\""),
                ("https://world%2einvalid/" + Gate, "\"%\""),
                ("https://world.invalid\\" + Gate, "a backslash"),
                ("https:\\\\world.invalid\\" + Gate, "does not start with https://"),
                // the host
                ("https:///" + Gate, "no host"),
                ("https://world/" + Gate, "not a full name"),
                ("https://localhost/" + Gate, "not a full name"),
                ("https://World.invalid/" + Gate, "a capital letter"),
                ("https://world_1.invalid/" + Gate, "a character that is not"),
                ("https://w\u00F6rld.invalid/" + Gate, "a character that is not"),
                ("https://world\u3002invalid/" + Gate, "a character that is not"),
                ("https://\u0661.invalid/" + Gate, "a character that is not"),
                ("https://.world.invalid/" + Gate, "not a name"),
                ("https://world..invalid/" + Gate, "not a name"),
                ("https://world.invalid./" + Gate, "not a name"),
                ("https://-world.invalid/" + Gate, "not a name"),
                ("https://world-.invalid/" + Gate, "not a name"),
                ("https://" + longName + "/" + Gate, "not a name"),
                ("https://" + longHost + "/" + Gate, "longer than 253"),
                ("https://203.0.113.7/" + Gate, "a number address"),
                ("https://127.0.0.1/" + Gate, "a number address"),
                ("https://world.7/" + Gate, "a number address"),
                // the gate
                ("https://world.invalid", "no gate"),
                ("https://world.invalid/", "the gate has 0 characters"),
                ("https://world.invalid/" + g23, "the gate has 23 characters, not 24 to 40"),
                ("https://world.invalid/" + g41, "the gate has 41 characters, not 24 to 40"),
                (Good + "/", "more than one part"),
                (Good + "/v1", "more than one part"),
                ("https://world.invalid//" + Gate, "more than one part"),
                ("https://world.invalid/a/" + Gate, "more than one part"),
                ("https://world.invalid/../" + Gate, "more than one part"),
                ("https://world.invalid/ABCDEFGHIJKLMNOPQRSTUVWX", "a capital letter"),
                ("https://world.invalid/0123456789abcdefghijklm-", "the gate holds a character"),
                ("https://world.invalid/0123456789abcdefghijklm.", "the gate holds a character"),
                ("https://world.invalid/0123456789abcdefghijklm_", "a character that is not"),
                // more than one
                (Good + "\n" + Good, "more than one line"),
                (Good + "\nhttps://other.invalid/" + Gate, "more than one line"),
                (Good + "\r\n\r\n", "more than one line"),
                ("\n" + Good, "more than one line"),
                (Good + " " + Good, "more than one address"),
                (Good + "," + Good, "more than one address"),
                (Good + Good, "more than one address"),
                // our live servers, and anything beside them
                ("https://wa-api.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://wa-relay.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://wa-diag.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://wa-dl.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://workers.dev/" + Gate, "a live server's"),
                ("https://anything.workers.dev/" + Gate, "a live server's"),
                ("https://a.b.c.workers.dev/" + Gate, "a live server's"),
                // the test world beside them has one name; nothing that only looks like it
                ("https://wolf-world-front.workers.dev/" + Gate, "a live server's"),
                ("https://wolf-world-front.a.b.workers.dev/" + Gate, "a live server's"),
                ("https://x.wolf-world-front.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://wolf-world-fronts.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://my-wolf-world-front.wolfarena.workers.dev/" + Gate, "a live server's"),
                ("https://wolf-world-api.wolfarena.workers.dev/" + Gate, "a live server's"),
            })
                yield return new TestCaseData(text, why);
        }

        [TestCaseSource(nameof(Bad))]
        public void AnythingElseIsNoneAndTheMessageNeverHoldsIt(string text, string why)
        {
            string problem = TestWorldUrl.Problem(text, out string host, out string gate);
            Assert.That(problem, Does.Contain(why));
            Assert.That(host, Is.EqualTo(""));
            Assert.That(gate, Is.EqualTo(""));
            foreach (string part in new[] { "world.", "invalid", Gate.Substring(0, 8), "wolfarena", "example", "203.0", "evil", "other" })
                Assert.That(problem.IndexOf(part, StringComparison.OrdinalIgnoreCase), Is.LessThan(0), "the message holds a part of the address: " + part);
            Assert.That(TestWorldUrl.Take(text), text == null ? Does.Contain("carries no address") : Is.EqualTo(problem));
            Assert.That(TestWorldUrl.Has, Is.False, "no world");
        }

        [Test]
        public void ALiveHostIsOneHoweverItIsWritten()
        {
            foreach (string live in TestWorldUrl.LIVE_HOSTS)
            {
                Assert.That(TestWorldUrl.IsLiveHost(live), Is.True, live);
                Assert.That(TestWorldUrl.IsLiveHost(live.ToUpperInvariant()), Is.True, live);
                Assert.That(TestWorldUrl.IsLiveHost(live + "."), Is.True, live);
                Assert.That(TestWorldUrl.IsLiveHost("x." + live), Is.True, live);
            }
            Assert.That(TestWorldUrl.IsLiveHost("workers.dev"), Is.True);
            foreach (string other in new[] { null, "", "world.invalid", "xworkers.dev", "workers.dev.example", "workers-dev.example" })
                Assert.That(TestWorldUrl.IsLiveHost(other), Is.False, other ?? "null");
            Assert.That(TestWorldUrl.IsLiveHost(TestWorldUrl.WORLD_FRONT + ".wolfarena.workers.dev"), Is.False, "the test world's front is no live server");
            Assert.That(TestWorldUrl.LIVE_HOSTS, Has.None.StartsWith(TestWorldUrl.WORLD_FRONT), "and no live server has its name");
        }

        [Test]
        public void TheWorldServesItsCallsItsRelayAndItsMatchesAndNothingElseIsItsOwn()
        {
            Assert.That(TestWorldUrl.Has, Is.False);
            Assert.That(TestWorldUrl.BaseUrl + TestWorldUrl.RelayUrl + TestWorldUrl.MatchUrls, Is.EqualTo(""), "no world: no address");
            Assert.That(TestWorldUrl.IsMine(Good + "/v1/status"), Is.False);
            Assert.That(TestWorldUrl.IsMine("/v1/status"), Is.False);
            Assert.That(TestWorldUrl.IsMine(""), Is.False);

            Assert.That(TestWorldUrl.Take(Good + "\n"), Is.EqualTo(""));
            Assert.That(TestWorldUrl.Has, Is.True);
            Assert.That(TestWorldUrl.BaseUrl, Is.EqualTo(Good));
            Assert.That(TestWorldUrl.RelayUrl, Is.EqualTo("wss://world.invalid/" + Gate + "/mqtt"), "the gate before the relay's path");
            Assert.That(TestWorldUrl.MatchUrls, Is.EqualTo("wss://world.invalid/v1/match/"), "the match server without the gate");
            foreach (string mine in new[]
            {
                Good + "/v1/status", Good + "/v1/hello", Good + "/v1/lobby?since=12",
                "wss://world.invalid/" + Gate + "/mqtt", "wss://world.invalid/v1/match/q1-0123456789abcdef",
            })
                Assert.That(TestWorldUrl.IsMine(mine), Is.True, mine);
            foreach (string other in new[]
            {
                null, "", Good, Good + "/", Good + "/v1", Good + "/v1/", Good + "/v2/x", Good + "x/v1/status", Good.ToUpperInvariant() + "/v1/status",
                "http://world.invalid/" + Gate + "/v1/status", "https://world.invalid/v1/status", "https://world.invalid:443/" + Gate + "/v1/status",
                "https://user@world.invalid/" + Gate + "/v1/status", "https://world.invalid.evil.example/" + Gate + "/v1/status",
                "https://world.invalid/another6789abcdefghijklmn/v1/status", " " + Good + "/v1/status",
                "ws://world.invalid/" + Gate + "/mqtt", "wss://world.invalid/mqtt", "wss://world.invalid/" + Gate + "/mqtt/", "wss://world.invalid/" + Gate + "/mqtt?x=1",
                "wss://world.invalid/v1/match/", "wss://world.invalid/v1/match", "wss://world.invalid/v1/other/x", "wss://world.invalid/" + Gate + "/v1/match/x",
                "ws://127.0.0.1:8790/v1/match/x", "world.invalid/" + Gate + "/mqtt",
                "https://wa-api.wolfarena.workers.dev/v1/status", "wss://wa-relay.wolfarena.workers.dev/mqtt",
                "https://wa-diag.wolfarena.workers.dev/v1/diag", "https://wa-dl.wolfarena.workers.dev/", "wss://wa-match.wolfarena.workers.dev/v1/match/x",
            })
                Assert.That(TestWorldUrl.IsMine(other), Is.False, other ?? "null");
        }

        [Test]
        public void ABadAddressAfterAGoodOneLeavesNoWorld()
        {
            Assert.That(TestWorldUrl.Take(Good), Is.EqualTo(""));
            Assert.That(TestWorldUrl.Take(Good + "\n" + Good), Does.Contain("more than one line"), "a second address: none");
            Assert.That(TestWorldUrl.Has, Is.False);
            Assert.That(TestWorldUrl.BaseUrl, Is.EqualTo(""));
            Assert.That(TestWorldUrl.IsMine(Good + "/v1/status"), Is.False);
            Assert.That(TestWorldUrl.Take(Good), Is.EqualTo(""));
            Assert.That(TestWorldUrl.Take(null), Is.EqualTo("the build carries no address (TestWorldAddress)"));
            Assert.That(TestWorldUrl.Has, Is.False);
        }
    }
}
