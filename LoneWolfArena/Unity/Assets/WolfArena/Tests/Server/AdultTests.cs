// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the server's side of the one question ARE YOU 18 OR OLDER?
// (ServerApi.Adult.cs; Tools/ported_from/gap_doors.txt ARE YOU 18 OR OLDER): when it is due, what YES sends, for whom it is kept, and
// the server's 403 "adult". The question itself and the ways to it: Tests/UI/Coins/AdultCoinsPagesTests.cs, AdultRoomsTests.cs.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public class AdultTests
    {
        const string TestServer = "http://127.0.0.1:47848";
        const string KEPT = ServerApi.KEPT_PATH;

        /// <summary>A phone with its key made: the account `Id`.</summary>
        sealed class Phone : ICloudLink
        {
            public string Id = new string('a', 32);
            public string MyId => Id;
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        ServerUrlEnv env;
        FakeHttp http;
        MemoryFiles files;
        Phone phone;
        ServerApi api;

        [SetUp]
        public void Fresh()
        {
            env = new ServerUrlEnv(TestServer);
            http = new FakeHttp();
            files = new MemoryFiles();
            phone = new Phone();
            Start();
        }

        [TearDown]
        public void End() => env.Dispose();

        /// <summary>A start of the app on this phone, the server's settings in (`only`: adult_only as the server says it).</summary>
        void Start(object only = null)
        {
            api = new ServerApi(http, new TestClock(), files, null, new TestLog()) { Cloud = phone, InTree = false, OrdersChecked = true };
            Settings(only);
        }

        void Settings(object only)
        {
            var cfg = new GDict();
            if (only != null)
                cfg["adult_only"] = only;
            http.Answer(200, new GDict { ["ok"] = true, ["v"] = 2L, ["cfg"] = cfg });
            api.FetchConfig();
        }

        /// <summary>The player taps YES; the server answers `code` and `body` (code 0: no answer).</summary>
        ServerReply Yes(int code, GDict body = null)
        {
            if (code != 0)
                http.Answer(code, body ?? new GDict { ["ok"] = true, ["adult"] = 1766500000000L });
            ServerReply got = null;
            int answers = 0;
            api.SayAdult(r =>
            {
                got = r;
                answers++;
            });
            Assert.That(answers, Is.EqualTo(1), "the page hears of it once");
            return got;
        }

        static GDict No(string err) => new GDict { ["ok"] = false, ["err"] = err };

        int Said() => http.Sent.FindAll(r => FakeHttp.PathOf(r) == "/v1/adult").Count;

        [Test]
        public void OnlyTheSettingSaidTrueAsks()
        {
            foreach (object not in new object[] { null, false, "true", 1L, 1.0, new GDict() })
            {
                Start(not);
                Assert.That(api.AsksAdult(), Is.False, "adult_only " + (not ?? "not said"));
                Assert.That(Golden.Out(api.Cfg), Is.EqualTo(Golden.Out(ServerApi.DefaultCfg())), "and the settings are what they were");
            }
            Start(true);
            Assert.That(api.AsksAdult(), Is.True);
            Settings(false);
            Assert.That(api.AsksAdult(), Is.False, "the owner switched it off again");
        }

        [Test]
        public void BeforeTheFirstAnswerItIsNotAsked()
        {
            var early = new ServerApi(http, new TestClock(), files, null, new TestLog()) { Cloud = phone, InTree = false };
            Assert.That(early.AsksAdult(), Is.False, "no money part shows yet either");
        }

        [Test]
        public void YesGoesToTheServerAndIsKeptForThisAccountAlone()
        {
            Start(true);
            ServerReply r = Yes(200);
            Assert.That(r.Ok, Is.True);
            HttpReq sent = http.Sent[http.Sent.Count - 1];
            Assert.That(sent.Method + " " + FakeHttp.PathOf(sent) + " " + sent.Body, Is.EqualTo("POST /v1/adult {\"adult\":true}"));
            Assert.That(api.AsksAdult(), Is.False, "once");
            Start(true);
            Assert.That(api.AsksAdult(), Is.False, "nor at the next start");
            Assert.That(Said(), Is.EqualTo(1));
            phone.Id = new string('b', 32);
            Assert.That(api.AsksAdult(), Is.True, "another account on this phone is asked");
            Yes(200);
            Assert.That(api.AsksAdult(), Is.False);
            phone.Id = new string('a', 32);
            Assert.That(api.AsksAdult(), Is.True, "the phone keeps one account's");
        }

        [Test]
        public void WithoutAnAnswerNothingIsKeptAndSaidAgainItDoesNoHarm()
        {
            Start(true);
            ServerReply lost = Yes(0);
            Assert.That(lost.Ok, Is.False);
            Assert.That(ServerApi.ErrText(lost.Err, lost.Data), Is.EqualTo(ServerApi.NO_ANSWER));
            Assert.That(api.AsksAdult() && !files.Files.ContainsKey(KEPT), Is.True, "nothing is kept");
            Assert.That(Yes(200).Ok, Is.True, "(the first may have reached the server: it keeps the first day it was said)");
            Assert.That(Said() + " " + api.AsksAdult(), Is.EqualTo("2 False"));
            Assert.That(http.Sent[http.Sent.Count - 1].Body, Is.EqualTo(http.Sent[http.Sent.Count - 2].Body), "the same call");
        }

        [Test]
        public void AServerThatSaysNoToItKeepsNothingEither()
        {
            foreach (var no in new[] { (400, "bad"), (429, "rate"), (500, "server"), (503, "maintenance") })
            {
                Start(true);
                Assert.That(Yes(no.Item1, No(no.Item2)).Err, Is.EqualTo(no.Item2));
                Assert.That(files.Files.ContainsKey(KEPT), Is.False, no.Item2);
                Assert.That(api.AsksAdult(), Is.True, no.Item2);
            }
        }

        [Test]
        public void TheServersOwnNoAsksAgainWhateverThePhoneKeeps()
        {
            foreach (string path in new[] { "/v1/buy", "/v1/withdraw", "/v1/t/create", "/v1/t/0123456789abcdef/join", "/v1/t/0123456789abcdef/start", "/v1/t/0123456789abcdef/invite" })
            {
                Start(true);
                Yes(200);
                Assert.That(api.AsksAdult(), Is.False);
                GDict no = No("adult");
                no["what"] = "buy";
                no["msg"] = "Paid rooms, buying and withdrawing are for players 18 or older.";
                http.Answer(403, no);
                ServerReply got = null;
                api.Request("POST", path, new GDict(), r => got = r);
                Assert.That(got.Err + " " + got.Code, Is.EqualTo("adult 403"), path + ": the page hears it");
                Assert.That(api.AsksAdult(), Is.True, path + ": the server has no YES of this account");
                Start(true);
                Assert.That(api.AsksAdult(), Is.True, path + ": nor has the phone at its next start");
            }
        }

        [Test]
        public void ANoTheSettingsDoNotKnowOfHasThemAskedSoon()
        {
            Assert.That(api.AsksAdult(), Is.False, "the settings on this phone are older than adult_only");
            http.Answer(403, No("adult"));
            api.Request("POST", "/v1/buy", new GDict(), _ => { });
            api.Cloud = null;                    // (nothing else is due)
            api.ShownForTests = () => true;      // (the lobby, or a page over it, is on the screen)
            http.Answer(200, new GDict { ["ok"] = true, ["v"] = 2L, ["cfg"] = new GDict { ["adult_only"] = true } });
            int before = http.Sent.Count;
            api.Process(ServerApi.CFG_NOW_S + 0.1);
            Assert.That(FakeHttp.PathOf(http.Sent[before]), Is.EqualTo("/v1/status"));
            api.Cloud = phone;
            Assert.That(api.AsksAdult(), Is.True, "from now on the question comes before the call");
        }

        [Test]
        public void ItsWordsNameNoPartThatMayBeSwitchedOff()
        {
            var data = new GDict { ["what"] = "paid", ["msg"] = "Paid rooms, buying and withdrawing are for players 18 or older." };
            const string WORDS = "ONLY FOR PLAYERS OF 18 OR OLDER";
            Assert.That(ServerApi.ErrText("adult", data), Is.EqualTo(WORDS));
            Assert.That(ServerApi.BuyErrText("adult", data), Is.EqualTo(WORDS));
            Assert.That(ServerApi.WithdrawErr("adult", data), Is.EqualTo(WORDS));
            Assert.That(api.ErrWhy("adult", "paid", data), Is.EqualTo(WORDS));
            Assert.That(ServerApi.SaysClosed("adult", data), Is.False, "the part itself is open");
        }

        [Test]
        public void WhatThePhoneKeepsOfTheAccountStandsSideBySide()
        {
            Start(true);
            Yes(200);
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 40L, ["win_coins"] = 30L, ["active"] = "", ["ledger"] = new List<object>() });
            api.FetchMe();
            http.Answers.Clear();
            Start(true);
            Assert.That(api.OwnsDiamonds() + " " + api.AsksAdult(), Is.EqualTo("True False"), "his diamonds and his answer");
            http.Answer(403, No("adult"));
            api.Request("POST", "/v1/buy", new GDict(), _ => { });
            Start(true);
            Assert.That(api.OwnsDiamonds() + " " + api.AsksAdult(), Is.EqualTo("True True"), "one gone, the other there");
        }

        [Test]
        public void DeleteMyDataTakesTheAnswerAlong()
        {
            Start(true);
            Yes(200);
            Assert.That(files.Files.ContainsKey(KEPT), Is.True);
            api.Forget();
            Assert.That(files.Files.ContainsKey(KEPT) || files.Files.ContainsKey(KEPT + ".bak"), Is.False);
            Assert.That(api.AsksAdult(), Is.True);
        }

        [Test]
        public void AFullPhoneRemembersItForThisRun()
        {
            files.FailWrite.Add(KEPT + ".tmp");
            Start(true);
            Yes(200);
            Assert.That(api.AsksAdult(), Is.False, "not asked twice in one run");
            Start(true);
            Assert.That(api.AsksAdult(), Is.True, "not on the disk: asked at the next start, which does no harm");
        }
    }
}
