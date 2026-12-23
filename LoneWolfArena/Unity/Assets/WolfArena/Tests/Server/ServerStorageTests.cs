using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// What this phone could not keep shuts what takes coins or money (ServerApi.FollowStorage, Core's StorageGate; not
    /// in Godot: Tools/ported_from/gap_keep.txt): while the player's key is not on the disk, or the first copy of the old
    /// game's files could not be made, BUY, WITHDRAW, the paid rooms and the lobby's line say so in one plain line, no
    /// hello is said for a key that is not kept, and all of it is as the server says again the moment it is kept.
    /// </summary>
    [Category("Golden")]
    public class ServerStorageTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        static readonly string[] MoneyParts = { "buy", "paid", "withdraw", "gift", "" };

        FakeHttp http;
        TestCloud cloud;
        TestClock clock;
        ServerApi api;
        bool shown;

        [SetUp]
        public void Fresh()
        {
            StorageGate.ResetForTests();
            http = new FakeHttp();
            cloud = new TestCloud();
            clock = new TestClock();
            shown = true;
            api = new ServerApi(http, clock, new MemoryFiles(), null, new TestLog()) { Cloud = cloud, InTree = false, OrdersChecked = true };
            api.ShownForTests = () => shown;
            api.CfgT = 1.0e9;                     // (GET /v1/status only when a test asks for it)
        }

        [TearDown]
        public void Forget() => StorageGate.ResetForTests();

        void Shut(string line, string why)
        {
            foreach (string part in MoneyParts)
                Assert.That(api.ClosedWhy(part), Is.EqualTo(line), why + ": " + (part == "" ? "any part" : part));
            Assert.That(api.Maintenance(), Is.EqualTo(line), why + ": the lobby's line and the COINS page's strip");
            Assert.That(CoinsTexts.ClosedWords(api, new[] { "buy", "withdraw" }), Is.EqualTo(line), why + ": said once on the COINS page");
        }

        [Test]
        public void WhileTheKeyIsNotKeptNothingIsSentAndTheMoneyPartsSayWhy()
        {
            using var env = new ServerUrlEnv(TestServer);
            cloud.HasKey = false;                 // (Cloud.Identity: a key that is not on the disk is no identity)
            api.FollowStorage();
            Shut("", "nothing is wrong");
            int told = 0;
            api.ConfigChanged += () => told++;
            StorageGate.SetKey(StorageGate.FULL);
            Shut("STORAGE IS FULL: FREE SOME SPACE", "the key is not on the disk");
            Assert.That(told, Is.EqualTo(1), "the open pages draw themselves again");

            var said = new List<string>();
            api.Hello();
            api.Buy("p100", r => said.Add(r.Err));
            api.CreateChallenge(new GDict { ["code"] = "123456", ["fee"] = 10L, ["size"] = 1L }, r => said.Add(r.Err));
            for (int i = 0; i < 40; i++)
                api.Process(1.0);
            Assert.That(http.Sent, Is.Empty, "no hello, no order, no paid room: nothing leaves the phone");
            Assert.That(said, Is.EqualTo(new[] { "net", "net" }));

            // the key is on the disk: open again, and the hello goes by itself
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 200L, ["fresh"] = false, ["now"] = 1L });
            StorageGate.SetKey("");
            cloud.HasKey = true;
            Shut("", "kept");
            for (int i = 0; i < 3 && http.Sent.Count == 0; i++)
                api.Process(1.0);
            Assert.That(http.Sent.Count, Is.GreaterThan(0));
            Assert.That(FakeHttp.PathOf(http.Sent[0]), Is.EqualTo(ServerApi.HELLO_PATH));
        }

        [Test]
        public void TheServersOwnSettingsStayUnderTheLineAndComeBackAfterIt()
        {
            using var env = new ServerUrlEnv(TestServer);
            StorageGate.SetCopy(StorageGate.NOT_COPIED);
            api.FollowStorage();                  // (the app's start: the copy failed before the client was made)
            Shut(StorageGate.NOT_COPIED, "the first copy could not be made");

            // GET /v1/status while it is so: the server's settings are taken, the line stays
            http.Answer(200, new GDict { ["ok"] = true, ["v"] = 1L, ["cfg"] = new GDict { ["maintenance"] = "BACK AT NINE", ["notice"] = "HELLO", ["features"] = new GDict { ["buy"] = false } } });
            api.FetchConfig();
            Shut(StorageGate.NOT_COPIED, "after the server's settings came");
            Assert.That(api.Notice(), Is.EqualTo("HELLO"), "the rest of them is taken");
            // a call that was out answers "maintenance" too
            api.ClosedNow(true, "BACK AT TEN", "");
            Shut(StorageGate.NOT_COPIED, "after a 503 maintenance");

            StorageGate.SetCopy("");
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo("BACK AT TEN"), "the server's own words, the newest");
            http.Answer(200, new GDict { ["ok"] = true, ["v"] = 1L, ["cfg"] = new GDict { ["features"] = new GDict { ["buy"] = false } } });
            api.FetchConfig();
            Assert.That(api.ClosedWhy("paid"), Is.EqualTo(""));
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo(ServerApi.OFF_TEXT["buy"]), "what the owner switched off stays off");
        }

        [Test]
        public void OneReasonAfterAnotherIsSaidAsItIsNow()
        {
            using var env = new ServerUrlEnv(TestServer);
            api.FollowStorage();
            StorageGate.SetKey("ANOTHER REASON");
            Shut("ANOTHER REASON", "the key's");
            StorageGate.SetCopy(StorageGate.NOT_COPIED);
            Shut(StorageGate.NOT_COPIED, "the copy's first");
            StorageGate.SetCopy("");
            Shut("ANOTHER REASON", "the key's again");
            StorageGate.SetKey("");
            Shut("", "none");
        }

        [Test]
        public void TheNewestClientFollowsAndAnEarlierOneIsLetGo()
        {
            using var env = new ServerUrlEnv(TestServer);
            api.FollowStorage();
            api.FollowStorage();                  // (asked twice: followed once)
            var next = new ServerApi(http, clock, new MemoryFiles(), null, new TestLog()) { Cloud = cloud, InTree = false };
            next.FollowStorage();
            StorageGate.SetKey(StorageGate.FULL);
            Assert.That(next.ClosedWhy("buy"), Is.EqualTo(StorageGate.FULL));
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo(""), "the app started again (tests): the old client hears nothing more");
        }
    }
}
