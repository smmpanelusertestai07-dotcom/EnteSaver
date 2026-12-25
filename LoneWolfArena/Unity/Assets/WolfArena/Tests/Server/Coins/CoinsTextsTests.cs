// The coins lane's: CoinsTexts and PayWatch (scripts/lobby_coins.gd and scripts/lobby_buy.gd on main): the words
// exactly as Godot writes them (tests/server_unit.gd _buy's clock and price_line among them), the wallets' texts,
// closed_words, pile_of, and the PAY page's clock, polling and ends.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class CoinsTextsTests
    {
        const string OID = "WA0123456789ABCDEF01234567";

        /// <summary>A phone whose server said its settings: every part on (before that no money part shows: MoneyDoorsTests).</summary>
        static ServerApi Api()
        {
            var api = new ServerApi(null, new TestClock(), new MemoryFiles(), null, new TestLog()) { InTree = false };
            api.SetCfg(ServerApi.DefaultCfg());
            return api;
        }

        [Test]
        public void ThePayPagesWords()
        {
            // tests/server_unit.gd _buy
            Assert.That(CoinsTexts.Clock(180), Is.EqualTo("03:00"));
            Assert.That(CoinsTexts.Clock(29), Is.EqualTo("00:29"));
            Assert.That(CoinsTexts.Clock(-4), Is.EqualTo("00:00"));
            Assert.That(CoinsTexts.Clock(6000), Is.EqualTo("100:00"));
            var order = new GDict { ["oid"] = OID, ["inr"] = "100.00", ["coins"] = 100L };
            Assert.That(CoinsTexts.PriceLine(order), Is.EqualTo("₹100.00 · 100 COINS"));
            Assert.That(CoinsTexts.PriceLine(new GDict()), Is.EqualTo("₹ · 0 COINS"));
            Assert.That(CoinsTexts.EndText("paid", order), Is.EqualTo("PAYMENT RECEIVED  +100 COINS"));
            Assert.That(CoinsTexts.EndText("failed", order), Is.EqualTo("PAYMENT FAILED"));
            Assert.That(CoinsTexts.EndText("expired", order), Is.EqualTo("QR EXPIRED"));
            Assert.That(CoinsTexts.EndText("odd", order), Is.EqualTo("QR EXPIRED"));
            Assert.That(CoinsTexts.QrFileName(order), Is.EqualTo("WolfArena-" + OID + ".png"));
            Assert.That(CoinsTexts.QrFileName(new GDict()), Is.EqualTo("WolfArena-QR.png"));
            Assert.That(CoinsTexts.LeaveTitle(false) + "|" + CoinsTexts.LeaveOk(false), Is.EqualTo("LEAVE PAYMENT?|LEAVE"));
            Assert.That(CoinsTexts.LeaveTitle(true) + "|" + CoinsTexts.LeaveOk(true), Is.EqualTo("CANCEL PAYMENT?|CANCEL PAYMENT"));
            Assert.That(CoinsTexts.LEAVE_TEXT, Is.EqualTo("If you already paid, your coins will still be added automatically."));
            Assert.That(CoinsTexts.SAVED, Is.EqualTo("QR SAVED TO GALLERY - open your UPI app > Scan > upload from gallery"));
            Assert.That(CoinsTexts.RED_S, Is.EqualTo(30));
            Assert.That(CoinsTexts.SAVE_DIR, Is.EqualTo("WolfArena"));
        }

        [Test]
        public void TheQrsPartOfTheScreen()
        {
            Assert.That(CoinsTexts.QrCrop(10.7, 20.2, 336.0, 380.9, 1280, 720, out int x, out int y, out int w, out int h), Is.True);
            Assert.That(new[] { x, y, w, h }, Is.EqualTo(new[] { 10, 20, 336, 380 }));
            Assert.That(CoinsTexts.QrCrop(-5.5, 600.0, 100.0, 200.0, 1280, 720, out x, out y, out w, out h), Is.True);
            Assert.That(new[] { x, y, w, h }, Is.EqualTo(new[] { 0, 600, 94, 120 }));
            Assert.That(CoinsTexts.QrCrop(1260.0, 0.0, 100.0, 100.0, 1280, 720, out _, out _, out w, out _), Is.False, "20 px on the screen");
            Assert.That(w, Is.EqualTo(20));
            Assert.That(CoinsTexts.QrCrop(2000.0, 0.0, 100.0, 100.0, 1280, 720, out _, out _, out w, out h), Is.False, "off the screen");
            Assert.That(w + h, Is.EqualTo(0));
        }

        [Test]
        public void TheCoinsPagesWords()
        {
            Assert.That(CoinsTexts.CheckingNote(1), Is.EqualTo("CHECKING 1 UNFINISHED PAYMENT..."));
            Assert.That(CoinsTexts.CheckingNote(3), Is.EqualTo("CHECKING 3 UNFINISHED PAYMENTS..."));
            Assert.That(CoinsTexts.CheckedNote(1), Is.EqualTo("PAYMENT FOUND: COINS ADDED"));
            Assert.That(CoinsTexts.CheckedNote(0), Is.EqualTo("NO NEW PAYMENT YET: IF YOU PAID, YOUR COINS COME AUTOMATICALLY"));
            Assert.That(CoinsTexts.PAY_NOTE, Is.EqualTo("PAY WITH ANY UPI APP. COINS ARE FOR ENTRY FEES: ONLY DIAMONDS CAN BE WITHDRAWN."));
            Assert.That(CoinsTexts.PackCoins(new GDict { ["id"] = "p100", ["coins"] = 100L, ["inr"] = 100L }), Is.EqualTo("100 COINS"));
            Assert.That(ServerApi.InrText(100L), Is.EqualTo("₹100"));
            Assert.That(ServerApi.InrText(10.5), Is.EqualTo("₹10.50"));
            // pile_of: the smallest to the biggest pile whatever the number of packs; one pack: pile 1
            var piles = new List<int>();
            for (int i = 0; i < 4; i++)
                piles.Add(CoinsTexts.PileOf(i, 4));
            Assert.That(piles, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(CoinsTexts.PileOf(0, 1), Is.EqualTo(1));
            Assert.That(CoinsTexts.PileOf(1, 2), Is.EqualTo(2));
            Assert.That(CoinsTexts.PileOf(7, 8), Is.EqualTo(3));
            Assert.That(CoinsTexts.PileOf(2, 8), Is.EqualTo(1));
            Assert.That(CoinsTexts.PackColumns(0) + "," + CoinsTexts.PackColumns(3) + "," + CoinsTexts.PackColumns(6), Is.EqualTo("1,3,4"));
        }

        [Test]
        public void TheWalletsTexts()
        {
            ServerApi api = Api();
            Assert.That(CoinsTexts.DepositText(api) + "|" + CoinsTexts.WinText(api) + "|" + CoinsTexts.TotalText(api), Is.EqualTo("--|--|TOTAL  --"));
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo("SERVER NOT REACHABLE: YOUR COINS AND DIAMONDS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS"));
            api.TakeCoins(new GDict { ["coins"] = 250L });
            Assert.That(CoinsTexts.TotalText(api), Is.EqualTo("TOTAL  --"), "the WINNING part not said yet");
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(""));
            api.TakeCoins(new GDict { ["coins"] = 250L, ["win_coins"] = 70L });
            Assert.That(CoinsTexts.DepositText(api) + "|" + CoinsTexts.WinText(api) + "|" + CoinsTexts.TotalText(api), Is.EqualTo("180|70|TOTAL  250"));
        }

        /// <summary>The phone its coins went away from (RESTORE COINS on another one: 403 "closed") says where they are, what to do when it was
        /// not this player, and how this phone starts new when it was; its own recovery code is used up and shows no more. The line at RESTORE
        /// COINS also speaks to a player who installed the game again on the same phone.</summary>
        [Test]
        public void TheOldPhoneAndAPhoneInstalledAgainAreSpokenTo()
        {
            using var env = new ServerUrlEnv("http://127.0.0.1:47844");
            var http = new FakeHttp();
            var api = new ServerApi(http, new TestClock(), new MemoryFiles(), null, new TestLog()) { InTree = false, Cloud = new TestCloud() };
            Assert.That(api.KeepRecovery("ABCD-EFGH-JKLM", api.Cloud.MyId), Is.True);
            http.Answer(403, new GDict { ["ok"] = false, ["err"] = "closed" });
            api.FetchMe();
            Assert.That(api.Closed && !api.AccountBlocked, Is.True);
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo("THIS PHONE'S RECOVERY CODE WAS USED ON ANOTHER PHONE: ITS COINS ARE THERE NOW.\n"
                + "NOT YOU? DELETE NOTHING HERE. WRITE TO THE ADDRESS ON OUR WEBSITE TODAY, WITH YOUR PLAYER ID (SETTINGS, ACCOUNT).\n"
                + "WAS IT YOU? DELETE MY DATA, ON THE SAME PAGE, STARTS NEW HERE."));
            Assert.That(CoinsTexts.OfflineNote(api), Does.Contain("WRITE TO " + CoinsTexts.WRITE_TO + " TODAY"), "the address stands in one place");
            Assert.That(api.KeptRecovery(api.Cloud.MyId), Is.EqualTo(""), "nothing to write down: that code works no more");
            Assert.That(CoinsTexts.WaitingCode(api), Is.False, "nor a dot on the coin pill");
            http.Answer(403, new GDict { ["ok"] = false, ["err"] = "blocked" });
            var other = new ServerApi(http, new TestClock(), new MemoryFiles(), null, new TestLog()) { InTree = false, Cloud = new TestCloud() };
            other.KeepRecovery("ABCD-EFGH-JKLM", other.Cloud.MyId);
            other.FetchMe();
            Assert.That(other.AccountBlocked && other.KeptRecovery(other.Cloud.MyId) == "ABCD-EFGH-JKLM", Is.True, "a blocked account's code is still its own");
            Assert.That(CoinsTexts.RESTORE_LINE, Is.EqualTo("Had coins before, on another phone or before a reinstall? Type that recovery code here."));
        }

        /// <summary>RESTORE COINS says before the code is sent what waits three days after it: the parts that are switched on, by name.</summary>
        [Test]
        public void RestoreCoinsSaysWhatWaitsThreeDays()
        {
            const string first = "Type the recovery code of your old phone: its coins and diamonds move onto this phone, and the old account closes.";
            ServerApi api = Api();
            Assert.That(CoinsTexts.RestoreText(api), Is.EqualTo(first + " Withdrawals, gifts and paid rooms open 3 days later."));
            var features = (GDict)api.Cfg["features"];
            features["gift"] = false;
            Assert.That(CoinsTexts.RestoreText(api), Is.EqualTo(first + " Withdrawals and paid rooms open 3 days later."));
            features["withdraw"] = false;
            Assert.That(CoinsTexts.RestoreText(api), Is.EqualTo(first + " Paid rooms open 3 days later."));
            features["paid"] = false;
            Assert.That(CoinsTexts.RestoreText(api), Is.EqualTo(first), "adding coins alone is on: nothing waits");
            features["buy"] = false;
            Assert.That(CoinsTexts.RestoreText(api), Is.EqualTo("Type the recovery code of your old phone: its coins move onto this phone, and the old account closes."));
            features["withdraw"] = features["gift"] = true;
            Assert.That(CoinsTexts.RestoreText(api), Does.Not.Contain("days").And.Not.Contain("ithdraw"), "no money part shows: none is named");
        }

        [Test]
        public void WhatTheServerClosed()
        {
            ServerApi api = Api();
            string[] both = { "buy", "withdraw" };
            Assert.That(CoinsTexts.ClosedWords(api, both), Is.EqualTo(""));
            var features = (GDict)api.Cfg["features"];
            features["withdraw"] = false;
            Assert.That(CoinsTexts.ClosedWords(api, both), Is.EqualTo("WITHDRAWALS ARE SWITCHED OFF FOR NOW. YOUR DIAMONDS ARE SAFE."));
            features["buy"] = false;
            Assert.That(CoinsTexts.ClosedWords(api, both), Is.EqualTo(CoinsTexts.OFF_BOTH));
            Assert.That(CoinsTexts.ClosedWords(api, new[] { "buy" }), Is.EqualTo("ADDING COINS IS SWITCHED OFF FOR NOW. THE COINS YOU HAVE ARE SAFE."));
            features["withdraw"] = true;
            features["gift"] = false;
            Assert.That(CoinsTexts.ClosedWords(api, new[] { "gift", "buy" }), Is.EqualTo("SENDING COINS IS SWITCHED OFF FOR NOW. ADDING COINS IS SWITCHED OFF FOR NOW. THE COINS YOU HAVE ARE SAFE."));
            api.Cfg["maintenance"] = "BACK AT 6 PM";
            Assert.That(CoinsTexts.ClosedWords(api, both), Is.EqualTo("BACK AT 6 PM"), "the maintenance's text, once");
        }

        // ------------------------------------------------------------------ TRANSACTIONS

        [Test]
        public void TheTransactionsWords()
        {
            var keys = new List<string>();
            var words = new List<string>();
            foreach (string[] c in CoinsTexts.TX_CHIPS)
            {
                keys.Add(c[0]);
                words.Add(c[1]);
            }
            Assert.That(keys, Is.EqualTo(new[] { "all", "added", "matches", "withdrawals" }));
            Assert.That(words, Is.EqualTo(new[] { "ALL", "ADDED", "MATCHES", "WITHDRAWALS" }));
            Assert.That(CoinsTexts.TX_REASON_LINES, Is.EqualTo(2));
            Assert.That(CoinsTexts.TxEmptyText(-1), Is.EqualTo("LOADING..."));
            Assert.That(CoinsTexts.TxEmptyText(0), Is.EqualTo("NO TRANSACTIONS YET"));
            Assert.That(CoinsTexts.TxAmount(80) + "|" + CoinsTexts.TxAmount(-20) + "|" + CoinsTexts.TxAmount(0), Is.EqualTo("+80|-20|0"));
            Assert.That(CoinsTexts.TxCredited(new GDict()), Is.True, "a ledger row");
            Assert.That(CoinsTexts.TxCredited(new GDict { ["state"] = "paid" }), Is.True);
            Assert.That(CoinsTexts.TxCredited(new GDict { ["state"] = "pending" }), Is.False, "an order not paid: grey");
            var order = new GDict { ["kind"] = "buy", ["state"] = "", ["order"] = new GDict { ["oid"] = "WA1", ["utr"] = "4321", ["inr"] = "₹100" } };
            Assert.That(CoinsTexts.TxOrderLine(order), Is.EqualTo("ORDER ID WA1  ·  UTR 4321  ·  ₹100"));
            Assert.That(CoinsTexts.TxOrderLine(new GDict { ["order"] = new GDict { ["oid"] = "WA1", ["utr"] = "", ["inr"] = "" } }), Is.EqualTo("ORDER ID WA1"));
            Assert.That(CoinsTexts.TxOrderLine(new GDict { ["order"] = new GDict() }), Is.EqualTo(""));
            Assert.That(CoinsTexts.TxOrderLine(new GDict { ["order"] = "WA1" }), Is.EqualTo(""), "not a dictionary: none");
            Assert.That(CoinsTexts.TxPill(order, out string node) + "|" + node, Is.EqualTo("PAID|TxStatus"), "a buy without a state: PAID");
            order["state"] = "pending";
            Assert.That(CoinsTexts.TxPill(order, out node) + "|" + node, Is.EqualTo("PENDING|TxStatus"));
            order["state"] = "expired";
            Assert.That(CoinsTexts.TxPill(order, out _), Is.EqualTo("EXPIRED"));
            var wd = new GDict { ["kind"] = "withdraw", ["withdrawal"] = new GDict { ["state"] = "rejected", ["note"] = "wrong UPI ID" } };
            Assert.That(CoinsTexts.TxPill(wd, out node) + "|" + node, Is.EqualTo("REJECTED|TxState"));
            Assert.That(CoinsTexts.TxNote(wd), Is.EqualTo("NOTE: wrong UPI ID"));
            Assert.That(CoinsTexts.TxRejected(wd), Is.True);
            ((GDict)wd["withdrawal"])["state"] = "requested";
            Assert.That(CoinsTexts.TxPill(wd, out _), Is.EqualTo("REQUESTED"));
            Assert.That(CoinsTexts.TxRejected(wd), Is.False);
            ((GDict)wd["withdrawal"])["note"] = "";
            Assert.That(CoinsTexts.TxNote(wd), Is.EqualTo(""));
            Assert.That(CoinsTexts.TxPill(new GDict { ["kind"] = "fee", ["withdrawal"] = new GDict() }, out node) + "|" + node, Is.EqualTo("|"));
            Assert.That(CoinsTexts.PillTone("PAID") + CoinsTexts.PillTone("PENDING") + CoinsTexts.PillTone("REQUESTED") + CoinsTexts.PillTone("FAILED")
                + CoinsTexts.PillTone("EXPIRED") + CoinsTexts.PillTone("REJECTED"), Is.EqualTo("greenaccentaccentbadbadbad"));
        }

        // ------------------------------------------------------------------ WITHDRAW (tests/ui3_unit.gd _wallet_ui)

        static List<object> Amounts(params long[] n)
        {
            var list = new List<object>();
            foreach (long x in n)
                list.Add(x);
            return list;
        }

        /// The test-world build with money (TestMoney): the words of a withdrawal there promise no payment, and the two plain lines
        /// are there; in every other build they are "" and the texts are Godot's.
        [Test]
        public void ATestAppsMoneyTextsSayWhatIsRealAndWhatIsNot()
        {
            Assert.That(CoinsTexts.TestMoney, Is.False);
            Assert.That(CoinsTexts.RealMoneyLine() + CoinsTexts.NothingPaidLine(), Is.EqualTo(""));
            try
            {
                CoinsTexts.TestMoney = true;
                Assert.That(CoinsTexts.RealMoneyLine(), Is.EqualTo("THIS IS A TEST APP, BUT BUYING TAKES REAL MONEY. 1 RUPEE IS ENOUGH TO TRY."));
                Assert.That(CoinsTexts.NothingPaidLine(), Is.EqualTo("TEST APP: NOTHING IS PAID OUT."));
                foreach (string text in new[] { CoinsTexts.WithdrawHow(0), CoinsTexts.WithdrawHow(10), CoinsTexts.WithdrawHow(-1), CoinsTexts.WithdrawAskText(100, "a@b"),
                    CoinsTexts.WithdrawNext(new GDict { ["state"] = "requested" }) })
                {
                    Assert.That(text, Does.Contain("no money is sent").And.Contain("diamonds come back").And.Not.Contain("%"), text);
                    Assert.That(text, Does.Not.Contain("7 days").And.Not.Contain("by hand"), text);
                }
                Assert.That(CoinsTexts.WithdrawHow(10), Does.StartWith("Only diamonds (prizes of paid matches) can be withdrawn, not coins. To withdraw, you must have bought coins for at least ₹10 in all. "));
            }
            finally
            {
                CoinsTexts.TestMoney = false;
            }
        }

        [Test]
        public void WithdrawsAmounts()
        {
            Assert.That(CoinsTexts.PickAmount(Amounts(100), 0, 250), Is.EqualTo(100));
            Assert.That(CoinsTexts.PickAmount(Amounts(100, 200, 500), 200, 250), Is.EqualTo(200), "the amount picked kept when covered");
            Assert.That(CoinsTexts.PickAmount(Amounts(100, 200, 500), 500, 250), Is.EqualTo(100), "else the first one covered");
            Assert.That(CoinsTexts.PickAmount(Amounts(100, 200), 300, -1), Is.EqualTo(100), "one not offered now");
            Assert.That(CoinsTexts.PickAmount(Amounts(100, 200), 0, 40), Is.EqualTo(100), "else the smallest");
            Assert.That(CoinsTexts.PickAmount(Amounts(), 100, 500), Is.EqualTo(0));
            Assert.That(CoinsTexts.PickAmount(Amounts(100, 200), 200, -1), Is.EqualTo(200), "not known: kept");
            Assert.That(CoinsTexts.AmountLine(100, 250), Is.EqualTo("= ₹100"));
            Assert.That(CoinsTexts.AmountLine(100, 60), Is.EqualTo("NEED 40 MORE"));
            Assert.That(CoinsTexts.AmountLine(100, -1), Is.EqualTo("= ₹100"));
            Assert.That(CoinsTexts.AmountLine(100, 250, false), Is.EqualTo(""), "no rupees while a coin sells for less");
            Assert.That(CoinsTexts.AmountLine(100, 60, false), Is.EqualTo("NEED 40 MORE"));
            Assert.That(CoinsTexts.AmountCols(1) + "," + CoinsTexts.AmountCols(3) + "," + CoinsTexts.AmountCols(4) + "," + CoinsTexts.AmountCols((int)ServerApi.AMOUNTS_MAX),
                Is.EqualTo("1,3,4,4"));
            Assert.That(CoinsTexts.AmountCols(0), Is.EqualTo(1));
            Assert.That((ServerApi.AMOUNTS_MAX + 3) / 4, Is.EqualTo(2), "8 amounts in two rows");
            Assert.That(3 * 200f + 2 * 12f, Is.LessThanOrEqualTo(CoinsTexts.WITHDRAW_FORM_W), "3 chips of 200 px in a row");
            Assert.That(CoinsTexts.NeedLine(Amounts(100), 60), Is.EqualTo("YOU NEED 100 DIAMONDS TO WITHDRAW"));
            Assert.That(CoinsTexts.NeedLine(Amounts(100), 100), Is.EqualTo(""));
            Assert.That(CoinsTexts.NeedLine(Amounts(100), -1), Is.EqualTo(""));
            Assert.That(CoinsTexts.NeedLine(Amounts(200, 500), 150), Is.EqualTo("YOU NEED 200 DIAMONDS TO WITHDRAW"));
            Assert.That(CoinsTexts.NeedLine(Amounts(), 0), Is.EqualTo(""));
            // what must be bought first (not in Godot): the page's line, and its sentence in how it works
            Assert.That(CoinsTexts.BuyFirstLine(10, 0), Is.EqualTo("BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW"), "as the server's refusal says it");
            Assert.That(CoinsTexts.BuyFirstLine(25, 10), Is.EqualTo("BUY COINS FOR ₹15 MORE FIRST, THEN WITHDRAW"));
            Assert.That(CoinsTexts.BuyFirstLine(10, 10) + CoinsTexts.BuyFirstLine(10, 500) + CoinsTexts.BuyFirstLine(0, 0), Is.EqualTo(""), "enough bought, or no such rule");
            Assert.That(CoinsTexts.BuyFirstLine(-1, 0) + CoinsTexts.BuyFirstLine(10, -1), Is.EqualTo(""), "not known yet: the server says then");
            Assert.That(CoinsTexts.WithdrawHow(0), Is.EqualTo(CoinsTexts.WITHDRAW_HOW), "no such rule: as Godot's");
            Assert.That(CoinsTexts.WithdrawHow(10), Does.StartWith("Only diamonds (prizes of paid matches) can be withdrawn, not coins. "
                + "To withdraw, you must have bought coins for at least ₹10 in all. We check each request"));
            Assert.That(CoinsTexts.WithdrawHow(-1), Does.StartWith("Only diamonds (prizes of paid matches) can be withdrawn, not coins. "
                + "To withdraw, you must have bought coins before. We check each request"), "a server that has not said how much");
            Assert.That(CoinsTexts.WithdrawHow(10).Replace(" To withdraw, you must have bought coins for at least ₹10 in all.", ""), Is.EqualTo(CoinsTexts.WITHDRAW_HOW), "the rest as it was");
            Assert.That(CoinsTexts.WithdrawAsk(100), Is.EqualTo("WITHDRAW 100 DIAMONDS?"));
            Assert.That(CoinsTexts.WithdrawAskText(100, "name@bank"),
                Is.EqualTo("₹100 to name@bank. We check your request and pay it by hand within 7 days; its state shows in TRANSACTIONS."));
            Assert.That(CoinsTexts.WithdrawRate(100), Is.EqualTo("100 DIAMONDS = ₹100"));
            Assert.That(CoinsTexts.WithdrawAmountText(200), Is.EqualTo("200 DIAMONDS  =  ₹200"));
            Assert.That(ServerApi.UPI_ERR_TEXT, Is.EqualTo("CHECK UPI ID"));
        }

        // ------------------------------------------------------------------ ACCOUNT, RESTORE COINS (server_unit.gd, ui3_unit.gd _restore_wait)

        [Test]
        public void RestoreCoinsWords()
        {
            ServerApi api = Api();
            Assert.That(CoinsTexts.RestoreError(api, "code"), Is.EqualTo("CODE NOT FOUND"));
            Assert.That(CoinsTexts.RestoreError(api, "self"), Is.EqualTo("THIS IS YOUR OWN CODE"));
            Assert.That(CoinsTexts.RestoreError(api, "busy"), Does.StartWith("THAT PHONE IS IN A PAID CHALLENGE"));
            Assert.That(CoinsTexts.RestoreError(api, "bad"), Is.EqualTo("THAT CODE DID NOT WORK"));
            Assert.That(CoinsTexts.RestoreError(api, "net"), Is.EqualTo(ServerApi.NO_ANSWER));
            Assert.That(CoinsTexts.RestoreError(api, ServerApi.DAY_CAP_ERR), Is.EqualTo("SERVERS BUSY UNTIL 05:30 IST"));
            Assert.That(CoinsTexts.RestoreError(api, "maintenance"), Is.EqualTo("NOT AVAILABLE RIGHT NOW: " + ServerApi.MAINTENANCE_TEXT));
            api.Cfg["maintenance"] = "Back at 6 PM";
            Assert.That(CoinsTexts.RestoreError(api, "maintenance"), Is.EqualTo("NOT AVAILABLE RIGHT NOW: Back at 6 PM"));
            // 409 busy {mine: true}: this account's fee held in a paid room this phone shows, or one only the server knows
            api.Paid = new GDict { ["tid"] = "t6", ["role"] = "player", ["code"] = "777777", ["fee"] = 20L, ["size"] = 1L, ["started"] = false };
            Assert.That(CoinsTexts.RestoreError(api, "busy", new GDict { ["ok"] = false, ["err"] = "busy", ["mine"] = true }), Is.EqualTo(CoinsTexts.RESTORE_MINE));
            Assert.That(CoinsTexts.RESTORE_MINE, Is.EqualTo("YOU ARE IN A PAID ROOM: LEAVE IT, OR WAIT FOR ITS MATCH TO END, THEN RESTORE"));
            api.Paid = new GDict();
            Assert.That(CoinsTexts.RestoreError(api, "busy", new GDict { ["ok"] = false, ["err"] = "busy", ["mine"] = true }),
                Is.EqualTo("A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (30 MINUTES AT MOST), THEN RESTORE"));
            Assert.That(CoinsTexts.RestoreError(api, "busy", new GDict { ["ok"] = false, ["err"] = "busy" }), Does.StartWith("THAT PHONE IS IN A PAID CHALLENGE"));
            Assert.That(CoinsTexts.RestoreError(api, "busy", new GDict { ["mine"] = "true" }), Does.StartWith("THAT PHONE IS IN A PAID CHALLENGE"), "a text: not mine");
            Assert.That(CoinsTexts.RestoreError(api, "code", new GDict { ["mine"] = true }), Is.EqualTo("CODE NOT FOUND"));
            Assert.That(CoinsTexts.RestoredText(210, 0), Is.EqualTo("Your coins and diamonds are on this phone now: 210 in all."));
            Assert.That(CoinsTexts.RestoredText(400, 10), Is.EqualTo("Your coins and diamonds are on this phone now: 400 in all.\n"
                + "This phone's welcome bonus (10 coins) went back: one welcome bonus per player."));
            Assert.That(CoinsTexts.RestoredText(209, 1), Does.EndWith("\nThis phone's welcome bonus (1 coin) went back: one welcome bonus per player."));
            Assert.That(ServerApi.CleanCode(" abcd-efgh-jkmn "), Is.Not.EqualTo(""), "a code as typed");
            Assert.That(ServerApi.CleanCode("ABCD"), Is.EqualTo(""), "too short: CODE_SHORT");
        }

        [Test]
        public void TheRecoveryCodeWaitsForTheSavedTap()
        {
            ServerApi api = Api();
            Assert.That(CoinsTexts.WaitingCode(api), Is.False, "no phone key yet");
            var cloud = new TestCloud();
            api.Cloud = cloud;
            Assert.That(CoinsTexts.WaitingCode(api), Is.False);
            api.KeepRecovery("ABCD-EFGH-JKMN", "someone else");
            Assert.That(CoinsTexts.WaitingCode(api), Is.False, "another account's code");
            api.KeepRecovery("ABCD-EFGH-JKMN", cloud.MyId);
            Assert.That(CoinsTexts.WaitingCode(api), Is.True);
            int told = 0;
            api.AccountChanged += () => told++;
            api.SavedRecovery();
            Assert.That(CoinsTexts.WaitingCode(api), Is.False, "I SAVED IT");
            Assert.That(told, Is.EqualTo(1), "account_changed: the pages and the coin pill's dot");
            api.TellAccountChanged();
            Assert.That(told, Is.EqualTo(2));
            cloud.HasKey = false;
            Assert.That(CoinsTexts.WaitingCode(api), Is.False);
        }

        [Test]
        public void ServerFullSaysWhenItAsksAgain()
        {
            ServerApi api = Api();
            string note = CoinsTexts.FullNote(api);
            Assert.That(note, Is.EqualTo("The server has room for 100 players, and every spot is taken. The game asks again the next time it starts.\n\n"
                + "TRAINING still works."), "OWNER CHANGE 15 Dec: Godot's last sentence is \"PRACTICE and PLAY WITHOUT INTERNET still work.\"");
            foreach (string said in new[] { note, api.FullText(), ServerApi.SERVER_FULL_TEXT })
                Assert.That(GStr.ToUpper(said), Does.Not.Contain("PRIVATE").And.Not.Contain("TEST"), "the game is open to everybody");
            Assert.That(note, Does.Not.Contain("WITHOUT INTERNET"));
            Assert.That(GStr.ToUpper(note), Does.Not.Contain("OWNER"));
            Assert.That(note, Does.Contain("asks again"));
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["max_accounts"] = 300L }));
            Assert.That(CoinsTexts.FullNote(api), Does.Contain("room for 300 players"));
            Assert.That(CoinsTexts.FULL_TITLE, Is.EqualTo("SERVER IS FULL"));
            // PillFx._on_added's toast
            Assert.That(CoinsTexts.AddedText(250), Is.EqualTo("+250 COINS ADDED"));
            Assert.That(CoinsTexts.AddedText(1), Is.EqualTo("+1 COINS ADDED"));
            Assert.That(CoinsTexts.ADDED_CAPTION, Is.EqualTo("YOUR PAYMENT CAME THROUGH"));
        }

        // ------------------------------------------------------------------ NOT ENOUGH COINS, the ENTRY FEE question

        [Test]
        public void TheFeeQuestionsWords()
        {
            ServerApi api = Api();
            Assert.That(CoinsTexts.FeeText(10), Does.StartWith("ENTRY FEE 10 COINS"));
            Assert.That(CoinsTexts.FeeText(10), Does.Contain("diamonds"));
            Assert.That(CoinsTexts.FeeText(10), Is.EqualTo("ENTRY FEE 10 COINS. " + CoinsTexts.FEE_RULES));
            var splits = new List<string>();
            foreach (long[] cw in new[] { new[] { 30L, 25L }, new[] { 40L, 40L }, new[] { 300L, 25L }, new[] { 20L, 0L }, new[] { -1L, 0L } })
            {
                api.SetCoins(cw[0], cw[1]);
                splits.Add(CoinsTexts.FeeSplitText(api, 20));
            }
            Assert.That(splits, Is.EqualTo(new[] { "The fee takes your 5 coins and 15 diamonds.", "You have no coins: the fee comes from your diamonds.", "", "", "" }));
            api.TakeCoins(new GDict { ["coins"] = 30L, ["win_coins"] = 25L });      // (both wallets known)
            Assert.That(CoinsTexts.FeeQuestion(api, 20), Is.EqualTo(CoinsTexts.FEE_RULES + " The fee takes your 5 coins and 15 diamonds."));
            Assert.That(CoinsTexts.FeeQuestion(api, 5), Is.EqualTo(CoinsTexts.FEE_RULES));
            Assert.That(CoinsTexts.FeeLine(api, new GDict { ["name"] = "Friday brawl", ["fee"] = 20L }), Is.EqualTo("FRIDAY BRAWL  ·  YOU HAVE 5 COINS AND 25 DIAMONDS"));
            Assert.That(CoinsTexts.FeeLine(api, new GDict { ["fee"] = 20L }), Is.EqualTo("PAID ROOM  ·  YOU HAVE 5 COINS AND 25 DIAMONDS"));
            Assert.That(CoinsTexts.FeeHead(20) + "|" + CoinsTexts.FeePool(20, 2) + "|" + CoinsTexts.JoinFor(20),
                Is.EqualTo("ENTRY FEE 20 COINS|PRIZE POOL UP TO 80 DIAMONDS|JOIN FOR 20"));
            // short_of: both wallets; an unknown count never stops it
            Assert.That(CoinsTexts.ShortOf(api, 30), Is.False);
            Assert.That(CoinsTexts.ShortOf(api, 31), Is.True);
            api.SetCoins(-1);
            Assert.That(CoinsTexts.ShortOf(api, 1000), Is.False);
            Assert.That(CoinsTexts.NotEnoughText(20), Is.EqualTo("This room's entry fee is 20 coins. Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then join."));
            Assert.That(CoinsTexts.NotEnoughText(0), Is.EqualTo("Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then try again."));
            Assert.That(CoinsTexts.CheckText(true, "paid", "", 100), Is.EqualTo("PAYMENT RECEIVED: +100 COINS"));
            Assert.That(CoinsTexts.CheckText(true, "pending", "", 100), Is.EqualTo("NOT PAID YET"));
            Assert.That(CoinsTexts.CheckText(true, "expired", "", 5), Does.StartWith("QR EXPIRED"));
            Assert.That(CoinsTexts.CheckText(true, "failed", "", 5), Is.EqualTo("PAYMENT FAILED"));
            Assert.That(CoinsTexts.CheckText(false, "", "", 5), Is.EqualTo(ServerApi.NO_ANSWER));
        }

        [Test]
        public void TheWelcomeBonusesWords()
        {
            // server_unit.gd: one per player, and what RESTORE COINS does to it
            Assert.That(CoinsTexts.BONUS_RULE, Does.StartWith("One welcome bonus per player"));
            Assert.That(CoinsTexts.BONUS_RULE, Does.Contain("RESTORE COINS"));
            Assert.That(CoinsTexts.BONUS_RULE, Does.Contain("this one goes back"));
            Assert.That(CoinsTexts.BonusAmount(10), Is.EqualTo("+10 COINS"));
            Assert.That(CoinsTexts.BONUS_TITLE, Is.EqualTo("WELCOME BONUS"));
        }

        // ------------------------------------------------------------------ PayWatch

        sealed class Asked
        {
            public readonly List<string> Oids = new List<string>();
            public readonly List<Action<bool, string, string>> Answers = new List<Action<bool, string, string>>();
            public long Coins = -1;                  // (the answers' coins; -1: they say none)

            public void Ask(string oid, Action<bool, string, string, long> done)
            {
                Oids.Add(oid);
                Answers.Add((ok, state, err) => done(ok, state, err, Coins));
            }
        }

        [Test]
        public void ThePayPagesClockAndPolls()
        {
            var asked = new Asked();
            var order = new GDict { ["oid"] = OID, ["coins"] = 100L, ["until_ms"] = 10_000L + 180_000L };
            var watch = new PayWatch(order, asked.Ask);
            var ends = new List<string>();
            watch.Ends += ends.Add;
            Assert.That(watch.Step(10_000, 1.0, out bool red), Is.EqualTo("03:00"));
            Assert.That(red, Is.False);
            Assert.That(watch.Step(10_001, 1.0, out _), Is.EqualTo("03:00"), "ceil: a second started is a second");
            Assert.That(asked.Oids, Is.Empty, "BUY_POLL_S (3 s) not gone yet");
            watch.Step(12_000, 1.0, out _);
            Assert.That(asked.Oids, Is.EqualTo(new[] { OID }));
            watch.Step(15_000, 3.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(1), "one question at a time");
            asked.Answers[0](true, "pending", "");
            watch.Step(16_000, 0.5, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(2), "its time ran out while it waited: asked at once");
            asked.Answers[1](false, "", "net");
            watch.Step(18_000, 2.9, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(2), "BUY_POLL_S from the question");
            watch.Step(18_200, 0.2, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(3));
            Assert.That(ends, Is.Empty);
            Assert.That(watch.Step(10_000 + 180_000 - 29_500, 0.0, out red), Is.EqualTo("00:30"));
            Assert.That(red, Is.False);
            Assert.That(watch.Step(10_000 + 180_000 - 29_000, 0.0, out red), Is.EqualTo("00:29"));
            Assert.That(red, Is.True, "under RED_S");
        }

        [Test]
        public void TheQrExpiresAndALatePaymentStillShows()
        {
            var asked = new Asked();
            long until = 1_000_000;
            var watch = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = until }, asked.Ask);
            var ends = new List<string>();
            watch.Ends += ends.Add;
            Assert.That(watch.Step(until, 0.0, out bool red), Is.EqualTo("00:00"));
            Assert.That(red, Is.True);
            Assert.That(ends, Is.EqualTo(new[] { "expired" }));
            Assert.That(watch.Ended, Is.EqualTo("expired"));
            // still asked BUY_LATE_S after: a payment that comes late counts
            watch.Step(until + 3_000, 3.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(1));
            asked.Answers[0](true, "expired", "");
            Assert.That(ends.Count, Is.EqualTo(1), "expired shown once");
            watch.Step(until + 6_000, 3.0, out _);
            asked.Answers[1](true, "paid", "");
            Assert.That(ends, Is.EqualTo(new[] { "expired", "paid" }));
            watch.Step(until + 9_000, 3.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(2), "paid: no more questions");
            // after BUY_LATE_S: no more questions
            var late = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = until }, asked.Ask);
            late.Step(until, 0.0, out _);
            late.Step(until + 1_000, 10.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(3), "within BUY_LATE_S: asked");
            asked.Answers[2](true, "expired", "");
            for (long t = 2_000; t <= 60_000; t += 1_000)
                late.Step(until + t, 0.0, out _);
            late.Step(until + 60_001, 10.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(3), "a page left open: nothing after BUY_LATE_S");
        }

        /// Back from the UPI app long after the QR's end (a page opened then as well): one question first, and its answer is the
        /// end. (The case above held until now that such a return asks nothing.)
        [TestCase("paid", "paid")]
        [TestCase("failed", "failed")]
        [TestCase("expired", "expired")]
        [TestCase("pending", "expired")]
        public void BackAfterTheQrsEndTheServerIsAskedFirst(string answer, string end)
        {
            foreach (bool open in new[] { true, false })
            {
                var asked = new Asked();
                const long until = 1_000_000;
                var watch = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = until }, asked.Ask);
                var ends = new List<string>();
                watch.Ends += ends.Add;
                if (open)
                    watch.Step(until - 100_000, 0.01, out _);
                Assert.That(watch.Checking, Is.False);
                watch.Step(until + 90_000, 0.01, out _);
                Assert.That((asked.Oids.Count, watch.Checking, ends.Count), Is.EqualTo((1, true, 0)), "asked at once, no end told yet");
                watch.Step(until + 90_016, 0.016, out _);
                asked.Answers[0](false, "", "net");
                Assert.That((watch.Checking, ends.Count), Is.EqualTo((true, 0)), "no network is no answer");
                watch.Step(until + 90_032, ServerApi.BUY_POLL_S, out _);
                Assert.That(asked.Oids.Count, Is.EqualTo(2), "asked again");
                asked.Answers[1](true, answer, "");
                Assert.That(ends, Is.EqualTo(new[] { end }));
                Assert.That(watch.Checking, Is.False);
                watch.Step(until + 90_048, 10.0, out _);
                Assert.That(asked.Oids.Count, Is.EqualTo(2), "answered: BUY_LATE_S is over");
            }
        }

        /// A question on its way as the game went to the back does not count: its answer may be from before the payment.
        [Test]
        public void AQuestionFromBeforeTheQrsEndIsNotTheAnswer()
        {
            var asked = new Asked();
            const long until = 1_000_000;
            var watch = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = until }, asked.Ask);
            var ends = new List<string>();
            watch.Ends += ends.Add;
            watch.Step(until - 100_000, ServerApi.BUY_POLL_S, out _);
            watch.Step(until + 90_000, 0.01, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(1), "one question at a time");
            asked.Answers[0](true, "pending", "");
            Assert.That((watch.Checking, ends.Count), Is.EqualTo((true, 0)));
            watch.Step(until + 90_016, 0.016, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(2));
            asked.Answers[1](true, "paid", "");
            Assert.That(ends, Is.EqualTo(new[] { "paid" }));
        }

        /// PAYMENT RECEIVED says the coins the payment brought (the answer's), not the pack's of the order; an answer that does not
        /// say them: the order's.
        [Test]
        public void ThePaymentsOwnCoinsAreSaid()
        {
            foreach ((long coins, string text) in new[] { (120L, "PAYMENT RECEIVED  +120 COINS"), (-1L, "PAYMENT RECEIVED  +100 COINS") })
            {
                var asked = new Asked { Coins = coins };
                var order = new GDict { ["oid"] = OID, ["coins"] = 100L, ["until_ms"] = 100_000L };
                var watch = new PayWatch(order, asked.Ask);
                string said = null;
                watch.Ends += state => said = CoinsTexts.EndText(state, order);
                watch.Step(0, 3.0, out _);
                asked.Answers[0](true, "paid", "");
                Assert.That(said, Is.EqualTo(text));
            }
        }

        [Test]
        public void FailedEndsItAndAGonePageShowsNothing()
        {
            var asked = new Asked();
            var watch = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = 100_000L }, asked.Ask);
            var ends = new List<string>();
            watch.Ends += ends.Add;
            watch.Step(0, 3.0, out _);
            asked.Answers[0](true, "failed", "");
            Assert.That(ends, Is.EqualTo(new[] { "failed" }));
            watch.Step(3_000, 3.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(1), "failed: no more questions");
            var gone = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = 100_000L }, asked.Ask);
            var goneEnds = new List<string>();
            gone.Ends += goneEnds.Add;
            gone.Step(0, 3.0, out _);
            gone.InTree = false;
            asked.Answers[1](true, "paid", "");
            Assert.That(goneEnds, Is.Empty);
            Assert.That(gone.Ended, Is.EqualTo(""));
        }

        [Test]
        public void TheClocksTextIsMadeOnceASecond()
        {
            var watch = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = 1_000_000L }, new Asked().Ask);
            string a = watch.Step(900_001, 0.0, out _);
            Assert.That(a, Is.EqualTo("01:40"));
            Assert.That(watch.Step(900_500, 0.0, out _), Is.SameAs(a), "the same second: the same text (the page sets nothing)");
            Assert.That(watch.Step(900_999, 0.0, out _), Is.SameAs(a));
            string b = watch.Step(901_000, 0.0, out _);
            Assert.That(b, Is.EqualTo("01:39"));
            Assert.That(b, Is.Not.SameAs(a));
        }

        static object sink;

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void APayPageFrameAllocatesNothing()
        {
            // 900 frames of 1 ms, all within one second of the clock and between two polls (BUY_POLL_S)
            var asked = new Asked();
            var watch = new PayWatch(new GDict { ["oid"] = OID, ["until_ms"] = 1_000_000L }, asked.Ask);
            long now = 900_001;
            watch.Step(now, 0.0, out _);
            Action one = () => watch.Step(++now, 0.001, out _);
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(one, 900), Is.EqualTo(0), "bytes allocated by 900 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does.
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                one();
                Assert.That(() => { for (int i = 0; i < 900; i++) one(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "900 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + probe.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of 4096 bytes on this runtime");
#endif
            }
            Assert.That(now, Is.EqualTo(900_902L), "(all within the clock's one second)");
            Assert.That(asked.Oids, Is.Empty, "(no poll among them)");
            Assert.That(watch.Step(now, 0.0, out _), Is.EqualTo("01:40"));
        }
    }
}
