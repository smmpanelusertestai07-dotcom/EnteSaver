// The coins lane's: CoinsTexts and PayWatch (scripts/lobby_coins.gd and scripts/lobby_buy.gd on main): the words
// exactly as Godot writes them (tests/server_unit.gd _buy's clock and price_line among them), the wallets' texts,
// closed_words, pile_of, and the PAY page's clock, polling and ends.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public class CoinsTextsTests
    {
        const string OID = "WA0123456789ABCDEF01234567";

        static ServerApi Api() => new ServerApi(null, new TestClock(), new MemoryFiles(), null, new TestLog()) { InTree = false };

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

        // ------------------------------------------------------------------ PayWatch

        sealed class Asked
        {
            public readonly List<string> Oids = new List<string>();
            public readonly List<Action<bool, string, string>> Answers = new List<Action<bool, string, string>>();

            public void Ask(string oid, Action<bool, string, string> done)
            {
                Oids.Add(oid);
                Answers.Add(done);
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
            late.Step(until + 60_001, 10.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(2));
            late.Step(until + 59_999, 10.0, out _);
            Assert.That(asked.Oids.Count, Is.EqualTo(3), "within BUY_LATE_S: asked");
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
    }
}
