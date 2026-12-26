using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// DeleteMoneyNote, what DELETE MY DATA says about the coins and diamonds: run_tests.gd _test_delete_money's checks
    /// of the words (money_note) and of when they are said (money_now over the game's server's wallets: no player ID, no
    /// account on the server, coins moved to another phone, a blocked account, WITHDRAW switched off, empty wallets,
    /// wallets not known), from the Godot game's change of 15 Dec 2026. The question itself and SAVE RECOVERY CODE:
    /// Tests/UI/SettingsAccountTests.cs.
    /// </summary>
    [Category("Golden")]
    public class DeleteMoneyNoteTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string ME = "0123456789abcdef0123456789abcdef";
        const string CODE = "ABCD-EFGH-JKLM";

        static string Have(string what) => GStr.Format(DeleteMoneyNote.MONEY_HAVE, what);

        [Test]
        public void TheWordsSayWhereTheMoneyStaysAndWhatToDoFirst()
        {
            Assert.That(DeleteMoneyNote.Note(true, 0, 0, true, true), Is.EqualTo(""), "empty wallets: no word on the money");
            Assert.That(DeleteMoneyNote.Note(true, 120, 35, true, true), Is.EqualTo(Have("120 coins and 35 diamonds") + " "
                + DeleteMoneyNote.MONEY_SAVE + " " + DeleteMoneyNote.MONEY_WITHDRAW),
                "coins and diamonds: where they stay, the code first, the diamonds can be withdrawn first");
            Assert.That(DeleteMoneyNote.Note(true, 1, 0, false, true), Is.EqualTo(Have("1 coin") + " " + DeleteMoneyNote.MONEY_NO_CODE),
                "1 coin with no code kept here: have it written down (no diamonds: no WITHDRAW)");
            Assert.That(DeleteMoneyNote.Note(true, 0, 1, true, false), Is.EqualTo(Have("1 diamond") + " " + DeleteMoneyNote.MONEY_SAVE),
                "1 diamond while WITHDRAW is closed: no WITHDRAW");
            Assert.That(DeleteMoneyNote.Note(true, 0, 2, true), Is.EqualTo(Have("2 diamonds") + " " + DeleteMoneyNote.MONEY_SAVE),
                "WITHDRAW only when said to be open");
            Assert.That(DeleteMoneyNote.Note(false, 0, 0, false, true), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_NO_CODE),
                "wallets not known: coins and diamonds in general, no numbers");
            Assert.That(DeleteMoneyNote.Note(false, 5, 9, true, true), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_SAVE));
        }

        [Test]
        public void TheWordsAreTheGodotGamesDrafts()
        {
            // The same words as the Godot game's settings_account.gd, so both games say the same (the owner may reword
            // them: then in both).
            Assert.That(DeleteMoneyNote.Note(true, 110, 40, true, true), Is.EqualTo("Coins and diamonds stay on the game's server "
                + "(you have 110 coins and 40 diamonds). Only your recovery code brings them back (RESTORE COINS). Save the code "
                + "first. You can also withdraw your diamonds first (COINS, WITHDRAW)."));
            Assert.That(DeleteMoneyNote.Note(false, 0, 0, false), Is.EqualTo("Coins and diamonds stay on the game's server. Only "
                + "your recovery code brings them back (RESTORE COINS). Make sure you have it written down."));
        }

        [Test]
        public void TheCodesOwnLinesSayToKeepItSecret()
        {
            // Not as Godot, whose two lines end in "It is never sent anywhere.": RESTORE COINS sends the code to the game's
            // server, and any player who types it there gets the coins (/v1/recover asks for nothing else). The first one names no
            // diamonds: it also shows while no money part does (gap_doors.txt).
            Assert.That(DeleteMoneyNote.CODE_TEXT, Is.EqualTo("Write this code down. RESTORE COINS on a new phone or after a "
                + "reinstall takes it and brings back what you have on the game's server. Show it to nobody: whoever has it can take it all. "
                + "Nobody from the game ever asks for your code."));
            Assert.That(CoinsTexts.RECOVERY_WHY, Is.EqualTo("Write it down to keep your coins and diamonds on a new phone: "
                + "RESTORE COINS there takes it. Show it to nobody: whoever has it can take them. Nobody from the game ever asks for your code."));
            Assert.That(NewRecoveryCode.WHY, Does.EndWith("Show your code to nobody. Nobody from the game ever asks for your code."));
        }

        [Test]
        public void TheWordFollowsTheServersWallets()
        {
            Assert.That(DeleteMoneyNote.Now(null, ME, true), Is.EqualTo(""), "no server: no account, no word");
            var api = new ServerApi(null, new TestClock(), new MemoryFiles(), null, new TestLog());
            Assert.That(DeleteMoneyNote.Now(api, ME, false), Is.EqualTo("Coins stay on the game's server. Only your recovery code brings them back (RESTORE COINS). "
                + DeleteMoneyNote.MONEY_NO_CODE), "the server's settings not known: no money part shows, the word is about the coins alone");
            api.SetCfg(ServerApi.DefaultCfg());
            Assert.That(DeleteMoneyNote.Now(api, "", true), Is.EqualTo(""), "no player ID: no word on the money");
            Assert.That(DeleteMoneyNote.Now(api, null, true), Is.EqualTo(""));
            Assert.That(api.WalletsKnown(), Is.False);
            Assert.That(DeleteMoneyNote.Now(api, ME, false), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_NO_CODE),
                "wallets not known (no answer yet): the word in general");

            api.SetCoins(150, 40);
            api.WinKnown = true;
            Assert.That(api.ClosedWhy("withdraw"), Is.EqualTo(""), "WITHDRAW open");
            Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(Have("110 coins and 40 diamonds") + " " + DeleteMoneyNote.MONEY_SAVE
                + " " + DeleteMoneyNote.MONEY_WITHDRAW), "the DEPOSIT wallet's coins and the WINNING wallet's diamonds");
            Assert.That(DeleteMoneyNote.Now(api, ME, false), Is.EqualTo(Have("110 coins and 40 diamonds") + " " + DeleteMoneyNote.MONEY_NO_CODE
                + " " + DeleteMoneyNote.MONEY_WITHDRAW));

            GDict cfg = api.Cfg.Duplicate(true);
            ((GDict)cfg["features"])["withdraw"] = false;
            api.SetCfg(cfg);
            Assert.That(api.ClosedWhy("withdraw"), Is.Not.EqualTo(""));
            Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(Have("110 coins and 40 diamonds") + " " + DeleteMoneyNote.MONEY_SAVE),
                "WITHDRAW switched off: no word on it");

            api.SetCoins(0, 0);
            Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(""), "empty wallets: the question as before");
            api.SetCoins(-1);
            Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_SAVE),
                "the server out of reach again: the word in general");
        }

        /// Empty wallets, but money may still come: coins were bought once (diamonds of a withdrawal that is not paid come back), or
        /// an order is not finished yet.
        [TestCase("bought")]
        [TestCase("order")]
        public void EmptyWalletsWithMoneyOnItsWay(string way)
        {
            using (new ServerUrlEnv(TestServer))
            {
                var http = new FakeHttp();
                ServerApi api = Api(http);
                if (way == "bought")
                {
                    http.Answer(200, Dict("ok", true, "coins", 0L, "win_coins", 0L, "bought", 100L, "ledger", new List<object>()));
                    api.FetchMe();
                    Assert.That(api.Bought, Is.EqualTo(100));
                }
                else
                {
                    api.SetCoins(0, 0);
                    api.WinKnown = true;
                    Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(""), "nothing bought, no order: no word");
                    api.KeepOrder(Dict("oid", "WA0123456789ABCDEF01234567", "coins", 100L, "inr", "100.00", "pack", "p100"));
                }
                Assert.That(api.WalletsKnown() && api.DepositCoins == 0 && api.WinCoins == 0, Is.True);
                Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_SAVE));
                Assert.That(DeleteMoneyNote.Now(api, ME, false), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_NO_CODE));
            }
        }

        [Test]
        public void NoWordWithoutAnAccountAndWhereTheCoinsAreOnceTheyWentToAnotherPhone()
        {
            using (new ServerUrlEnv(TestServer))
            {
                // 403 "server_full": no account made for this phone.
                var http = new FakeHttp();
                ServerApi api = Api(http);
                http.Answer(403, Dict("ok", false, "err", "server_full"));
                api.Hello();
                Assert.That(api.Full, Is.True);
                Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(""), "no account on the server for this phone: no word on the money");

                // 403 "closed": a restore moved this account's coins to another phone.
                http = new FakeHttp();
                api = Api(http);
                api.HelloOk = true;
                http.Answer(403, Dict("ok", false, "err", "closed"));
                api.Request("GET", "/v1/me", null, null);
                Assert.That(api.Closed && !api.AccountBlocked, Is.True);
                api.SetCoins(150, 40);
                api.WinKnown = true;
                Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo("The coins of this player are on another phone. Not you? Do not delete: write to us first "
                    + "(the address on our website)."), "coins moved to another phone (closed): this phone's player ID and key are what is left of the account");
                Assert.That(DeleteMoneyNote.Now(api, "", true), Is.EqualTo(""), "(no player ID)");

                // 403 "blocked": the account's coins still stay on the server (no WITHDRAW).
                http = new FakeHttp();
                api = Api(http);
                api.HelloOk = true;
                http.Answer(403, Dict("ok", false, "err", "blocked"));
                api.Request("GET", "/v1/me", null, null);
                Assert.That(api.Closed && api.AccountBlocked, Is.True);
                Assert.That(DeleteMoneyNote.Now(api, ME, false), Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_NO_CODE),
                    "blocked: the wallets not known any more, the word in general");
                api.SetCoins(150, 40);
                api.WinKnown = true;
                Assert.That(DeleteMoneyNote.Now(api, ME, true), Is.EqualTo(Have("110 coins and 40 diamonds") + " " + DeleteMoneyNote.MONEY_SAVE),
                    "a blocked account's coins still stay on the server (no WITHDRAW)");
            }
        }

        [Test]
        public void TheCodeKeptIsThisAccountsOnly()
        {
            // What the question asks about (SettingsAccount.AskDelete: ServerApi.KeptRecovery of the player ID).
            var api = new ServerApi(null, new TestClock(), new MemoryFiles(), null, new TestLog());
            Assert.That(api.KeptRecovery(ME, api.RecoveryPath), Is.EqualTo(""));
            Assert.That(api.KeepRecovery(CODE, ME, api.RecoveryPath), Is.True);
            Assert.That(api.KeptRecovery(ME, api.RecoveryPath), Is.EqualTo(CODE));
            Assert.That(api.KeptRecovery("", api.RecoveryPath), Is.EqualTo(""), "no player ID: no code");
            Assert.That(api.KeptRecovery("fedcba9876543210fedcba9876543210", api.RecoveryPath), Is.EqualTo(""), "another account's: none");
        }

        static ServerApi Api(FakeHttp http)
        {
            var api = new ServerApi(http, new TestClock(), new MemoryFiles(), null, new TestLog()) { Cloud = new TestCloud() };
            api.SetCfg(ServerApi.DefaultCfg());
            return api;
        }

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }
    }
}
