// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the server's four money switches (cfg.features buy, paid, withdraw,
// gift) before and after its first answer (ServerApi.Config.cs Feature, SetCfg; Tools/ported_from/gap_doors.txt THE MONEY PARTS UNTIL THE
// SERVER HAS SPOKEN): off until this run has a good answer of GET /v1/status, then exactly what the server says, and no later question
// without an answer changes them. Every other setting is Godot's built-in one until then, as before. And what the phone keeps for the
// next start: whether the account owns diamonds (ServerApi.Kept.cs). The pages: Tests/UI/Coins/MoneyDoorsPageTests.cs.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public class MoneyDoorsTests
    {
        const string TestServer = "http://127.0.0.1:47843";

        static readonly string[] MONEY = { "buy", "paid", "withdraw", "gift" };

        ServerUrlEnv env;
        FakeHttp http;
        ServerApi api;
        int told;

        [SetUp]
        public void Fresh()
        {
            env = new ServerUrlEnv(TestServer);
            StorageGate.ResetForTests();
            http = new FakeHttp();
            api = Run();
            told = 0;
            api.ConfigChanged += () => told++;
        }

        [TearDown]
        public void End()
        {
            StorageGate.ResetForTests();
            env.Dispose();
        }

        /// <summary>A new run of the app: its own client of the server, with the lobby on the screen.</summary>
        ServerApi Run()
        {
            var a = new ServerApi(http, new TestClock(), new MemoryFiles(), null, new TestLog()) { Cloud = new TestCloud { HasKey = false }, InTree = false, OrdersChecked = true };
            a.ShownForTests = () => true;
            return a;
        }

        /// <summary>The money parts that show now, one after the other ("" none).</summary>
        string Open()
        {
            var on = new List<string>();
            foreach (string part in MONEY)
                if (api.Feature(part))
                    on.Add(part);
            return string.Join(" ", on);
        }

        static GDict Status(params string[] off)
        {
            var features = new GDict();
            foreach (string part in MONEY)
                features[part] = true;
            foreach (string part in off)
                features[part] = false;
            return new GDict { ["ok"] = true, ["v"] = 2L, ["cfg"] = new GDict { ["features"] = features } };
        }

        [Test]
        public void BeforeTheFirstAnswerNoMoneyPartShowsAndTheRestIsAsBuiltIn()
        {
            Assert.That(Open(), Is.EqualTo(""), "nobody knows yet whether the owner has them on");
            Assert.That(api.Feature("direct_strangers") && api.DirectStrangers() && api.Feature("chat"), Is.True, "every other switch as built in");
            Assert.That(Golden.Out(api.Cfg), Is.EqualTo(Golden.Out(ServerApi.DefaultCfg())), "the settings themselves are the built-in ones");
            foreach (string part in MONEY)
                Assert.That(api.ClosedWhy(part), Is.EqualTo(""), part + ": nothing says that it is switched off");
        }

        [Test]
        public void WithoutANetTheyStayOffAndTheQuestionIsAskedAgainSoon()
        {
            api.Process(0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(1), "GET /v1/status at once");
            Assert.That(Open(), Is.EqualTo(""), "no answer: off");
            Assert.That(told, Is.EqualTo(0));
            api.Process(ServerApi.HELLO_RETRY_S + 0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(2), "no answer yet this run: asked again as soon as a first hello is");
            Assert.That(Open(), Is.EqualTo(""));
            http.Answer(200, Status());
            api.Process(ServerApi.HELLO_RETRY_S + 0.1);
            Assert.That(Open(), Is.EqualTo("buy paid withdraw gift"), "the net is back");
        }

        [Test]
        public void ASlowAnswerOpensThemWhenItIsInAndSaysSoOnce()
        {
            http.Hold = true;
            http.Answer(200, Status());
            api.FetchConfig();
            for (int i = 0; i < 50; i++)
                api.Process(0.1);
            Assert.That(Open(), Is.EqualTo(""), "still waiting");
            http.Hold = false;
            http.Release();
            Assert.That(Open(), Is.EqualTo("buy paid withdraw gift"));
            Assert.That(told, Is.EqualTo(1), "the open pages are told, although the settings are the built-in ones");
            http.Answer(200, Status());
            api.FetchConfig();
            Assert.That(told, Is.EqualTo(1), "the same settings again: nothing to tell");
        }

        [Test]
        public void FromTheFirstAnswerOnEachIsExactlyWhatTheServerSays()
        {
            foreach (string part in MONEY)
            {
                http.Answer(200, Status(part));
                api.FetchConfig();
                foreach (string other in MONEY)
                    Assert.That(api.Feature(other), Is.EqualTo(other != part), part + " switched off: " + other);
                Assert.That(api.ClosedWhy(part), Is.EqualTo(ServerApi.OFF_TEXT[part]));
            }
            http.Answer(200, Status(MONEY));
            api.FetchConfig();
            Assert.That(Open(), Is.EqualTo(""), "all off");
            http.Answer(200, new GDict { ["ok"] = true, ["v"] = 1L });
            api.FetchConfig();
            Assert.That(Open(), Is.EqualTo("buy paid withdraw gift"), "a server that does not say them has them on");
        }

        [Test]
        public void ALaterQuestionWithoutAnAnswerChangesNothing()
        {
            http.Answer(200, Status("buy"));
            api.FetchConfig();
            Assert.That(Open() + "|" + told, Is.EqualTo("paid withdraw gift|1"));
            http.Answers.Clear();
            api.FetchConfig();
            http.Answer(500, new GDict { ["ok"] = false, ["err"] = "server" });
            api.FetchConfig();
            Assert.That(http.Sent.Count, Is.EqualTo(3));
            Assert.That(Open() + "|" + told, Is.EqualTo("paid withdraw gift|1"), "the last good answer stays");
        }

        [Test]
        public void WhatAnotherAnswerClosesBeforeTheFirstSettingsOpensNothing()
        {
            api.ClosedNow(true, "BACK AT SIX", "");
            Assert.That(Open() + "|" + api.ClosedWhy("paid"), Is.EqualTo("|BACK AT SIX"), "a maintenance said by another call");
            api.ClosedNow(false, "", "withdraw");
            Assert.That(Open(), Is.EqualTo(""), "one part switched off, said by another call");
            http.Answer(200, Status("paid"));
            api.FetchConfig();
            Assert.That(Open() + "|" + api.ClosedWhy("withdraw"), Is.EqualTo("buy withdraw gift|"));

            api = Run();
            StorageGate.SetKey(StorageGate.FULL);
            api.FollowStorage();
            Assert.That(Open() + "|" + api.ClosedWhy("buy"), Is.EqualTo("|" + StorageGate.FULL), "a full phone shuts them with its line");
            StorageGate.SetKey("");
            Assert.That(Open() + "|" + api.ClosedWhy("buy"), Is.EqualTo("|"), "room again: still no word of the server");
        }

        [Test]
        public void AServerThatCannotSayItsSettingsNowOpensNothing()
        {
            var shut = new GDict { ["ok"] = false, ["err"] = "maintenance", ["msg"] = "Please try again in a minute." };
            http.Answer(503, shut);
            api.Process(0.1);
            Assert.That(http.Sent.Count + "|" + Open() + "|" + api.SettingsKnown, Is.EqualTo("1||False"), "GET /v1/status itself refused: no word on the four");
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo("Please try again in a minute."), "the pages say the server's own line");
            http.Answer(200, Status("buy"));
            api.Process(ServerApi.HELLO_RETRY_S + 0.1);
            Assert.That(http.Sent.Count + "|" + Open() + "|" + api.Maintenance(), Is.EqualTo("2|paid withdraw gift|"), "asked again soon: now exactly what it says");
            http.Answer(503, shut);
            api.FetchConfig();
            Assert.That(Open() + "|" + api.ClosedWhy("buy"), Is.EqualTo("paid withdraw gift|Please try again in a minute."), "later: the last word on the four stays under its line");
        }

        [Test]
        public void APartSwitchedOffIsSaidEvenBeforeTheFirstSettings()
        {
            api.ClosedNow(false, "", "withdraw");
            Assert.That(api.ClosedWhy("withdraw"), Is.EqualTo(ServerApi.OFF_TEXT["withdraw"]), "the server said it (403 \"off\")");
            Assert.That(api.ClosedWhy("buy"), Is.EqualTo(""));
        }

        [Test]
        public void TheNextRunStartsWithThemOffAgain()
        {
            http.Answer(200, Status());
            api.FetchConfig();
            Assert.That(Open(), Is.EqualTo("buy paid withdraw gift"));
            api = Run();
            Assert.That(Open(), Is.EqualTo(""), "the owner may have switched them off since: nothing of the last run is kept");
        }

        [Test]
        public void AHellosAnswerAsksForTheSettingsStillMissing()
        {
            api.Process(0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(1), "GET /v1/status: no answer");
            api.Cloud = new TestCloud();
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 5L, ["win_coins"] = 0L });
            api.Hello();
            Assert.That(api.HelloOk, Is.True, "the net is back");
            GDict both = Status("gift");         // (the lobby's own poll is due as well: one answer that does for either)
            both["coins"] = 5L;
            both["win_coins"] = 0L;
            http.Answer(200, both);
            http.Answer(200, both);
            api.Process(0.6);
            api.Process(0.6);
            Assert.That(Open(), Is.EqualTo("buy paid withdraw"), "within a second, not at the next turn");
        }

        // ------------------------------------------------------------------ who owns diamonds, known at the next start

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

        /// <summary>A start of the app on the phone whose files `files` are.</summary>
        ServerApi Start(MemoryFiles files, ICloudLink phone) =>
            new ServerApi(http, new TestClock(), files, null, new TestLog()) { Cloud = phone, InTree = false, OrdersChecked = true };

        /// <summary>GET /v1/me answered with these wallets.</summary>
        void Owns(long coins, long diamonds)
        {
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = coins + diamonds, ["win_coins"] = diamonds, ["active"] = "", ["ledger"] = new List<object>() });
            api.FetchMe();
            Assert.That(api.WalletsKnown() && api.WinCoins == diamonds, Is.True, "(the wallets as the test sets them)");
        }

        void NoNet()
        {
            http.Answers.Clear();
            api.PollLobby();
            Assert.That(api.WalletsKnown(), Is.False, "(the server is out of reach)");
        }

        [Test]
        public void WhoOwnedDiamondsWhenTheServerLastSaidItIsKnownBeforeItsNextAnswer()
        {
            var files = new MemoryFiles();
            var phone = new Phone();
            api = Start(files, phone);
            Assert.That(api.OwnsDiamonds(), Is.False, "nothing was ever said");
            Owns(50, 0);
            Assert.That(api.OwnsDiamonds(), Is.False);
            Assert.That(files.Files.ContainsKey(KEPT), Is.False, "none: nothing to keep");
            Owns(50, 130);
            Assert.That(api.OwnsDiamonds(), Is.True);
            int ops = files.Ops.Count;
            Owns(20, 160);
            Assert.That(files.Ops.Count, Is.EqualTo(ops), "still some: the disk is left alone");
            NoNet();
            Assert.That(api.OwnsDiamonds(), Is.True, "the server is out of reach: they are there");

            api = Start(files, phone);
            Assert.That(api.WalletsKnown(), Is.False);
            Assert.That(api.OwnsDiamonds(), Is.True, "the next start, before the first answer");
            NoNet();
            Assert.That(api.OwnsDiamonds(), Is.True, "a start without the net");
            Owns(180, 0);
            Assert.That(api.OwnsDiamonds(), Is.False, "the server's own word goes first: none left");
            api = Start(files, phone);
            Assert.That(api.OwnsDiamonds(), Is.False, "and it is known at the start after that");
        }

        [Test]
        public void AnotherAccountOnThePhoneStartsFromNothing()
        {
            var files = new MemoryFiles();
            var phone = new Phone();
            api = Start(files, phone);
            Owns(0, 30);
            phone.Id = new string('b', 32);
            NoNet();
            Assert.That(api.OwnsDiamonds(), Is.False, "the first account's are not this one's");
            Owns(0, 5);
            NoNet();
            Assert.That(api.OwnsDiamonds(), Is.True);
            api = Start(files, new Phone());
            Assert.That(api.OwnsDiamonds(), Is.False, "the file is the second account's now");
        }

        [Test]
        public void DeleteMyDataTakesItAlong()
        {
            var files = new MemoryFiles();
            var phone = new Phone();
            api = Start(files, phone);
            Owns(0, 30);
            Assert.That(files.Files.ContainsKey(KEPT), Is.True);
            api.Forget();
            Assert.That(files.Files.ContainsKey(KEPT) || files.Files.ContainsKey(KEPT + ".bak"), Is.False);
            Assert.That(api.OwnsDiamonds() || Start(files, phone).OwnsDiamonds(), Is.False);
        }

        [Test]
        public void AnAccountThatMovedToAnotherPhoneOwnsNoneHereAndABlockedOneStillDoes()
        {
            foreach (bool moved in new[] { true, false })
            {
                var files = new MemoryFiles();
                var phone = new Phone();
                api = Start(files, phone);
                Owns(50, 30);
                http.Answer(403, new GDict { ["ok"] = false, ["err"] = moved ? "closed" : "blocked" });
                api.FetchMe();
                Assert.That(api.Closed && api.AccountBlocked != moved, Is.True);
                Assert.That(api.OwnsDiamonds(), Is.EqualTo(!moved), moved ? "they are on the other phone now" : "they stay on the server");
                Assert.That(Start(files, phone).OwnsDiamonds(), Is.EqualTo(!moved), "at the next start too");
            }
        }

        [Test]
        public void AFullPhoneAndAFileThatCannotBeReadStopNothing()
        {
            var files = new MemoryFiles();
            files.FailWrite.Add(KEPT + ".tmp");
            api = Start(files, new Phone());
            Owns(50, 30);
            NoNet();
            Assert.That(api.OwnsDiamonds(), Is.True, "not kept on the disk: known for this run");
            files = new MemoryFiles();
            files.Put(KEPT, "{\"id\":");
            api = Start(files, new Phone());
            Assert.That(api.OwnsDiamonds(), Is.False);
            Owns(50, 30);
            NoNet();
            Assert.That(api.OwnsDiamonds(), Is.True);
        }

        // ------------------------------------------------------------------ the words while no money part shows

        [Test]
        public void WhileNoMoneyPartShowsTheWordsAreAboutTheCoinsAlone()
        {
            string[] texts =
            {
                CoinsTexts.TX_SUB, CoinsTexts.SAVED_TEXT, CoinsTexts.RECOVERY_WHY, CoinsTexts.RESTORE_TEXT, CoinsTexts.RestoredText(210, 10),
                NewRecoveryCode.TEXT, NewRecoveryCode.WHY, DeleteMoneyNote.MONEY_TEXT, GStr.Format(DeleteMoneyNote.MONEY_HAVE, "5 coins"),
            };
            Assert.That(api.MoneyShown(), Is.False, "before the first answer");
            foreach (string text in texts)
            {
                string said = CoinsTexts.Said(api, text);
                Assert.That(said, Does.Not.Contain("diamond").IgnoreCase);
                Assert.That(said.Replace("  ", " "), Is.EqualTo(said), "whole sentences: " + said);
            }
            Assert.That(CoinsTexts.Said(api, CoinsTexts.TX_SUB), Is.EqualTo("COINS, IN AND OUT"));
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo("SERVER NOT REACHABLE: YOUR COINS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS"));
            Assert.That(CoinsTexts.BonusText(false), Is.EqualTo(CoinsTexts.BONUS_PLAIN));
            foreach (string always in new[] { ServerApi.UPDATE_TEXT, ServerApi.UPDATE_OFFLINE, DeleteMoneyNote.CODE_TEXT, CoinsTexts.BONUS_PLAIN, CoinsTexts.BONUS_RULE, CoinsTexts.COINS_SAFE })
                Assert.That(always, Does.Not.Contain("diamond").IgnoreCase, "said in every state");

            http.Answer(200, Status("paid", "withdraw", "gift"));
            api.FetchConfig();
            Assert.That(api.MoneyShown(), Is.True, "adding coins alone is on");
            foreach (string text in texts)
                Assert.That(CoinsTexts.Said(api, text), Is.EqualTo(text));
            http.Answer(200, Status(MONEY));
            api.FetchConfig();
            Assert.That(api.MoneyShown(), Is.False, "all off");
            api.Cloud = new Phone();
            Owns(0, 30);
            Assert.That(api.MoneyShown(), Is.True, "but for who owns diamonds");
        }
    }
}
