using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/ui3_unit.gd (pin 19eeff1)'s functions of the server part's shop and payouts (STEP 2b), one [Test] each,
    /// the same name, each check with its Godot message, on ServerUnitTests.Queue.cs's fixture (ui3_unit.gd's _api:
    /// the same fake transport; its orders in a file of their own, UI3_ORDERS): TRANSACTIONS (_tx_items, which runs
    /// _tx_words, _tx_withdrawals and _tx_added: a [Test] each here; _tx_fetch), the orders kept here (_orders), a buy
    /// that turns paid (_buy_raises_pill) and WITHDRAW (_withdraw). Its pages' functions (_wallet_ui, _notice_follow,
    /// _restore_wait, _paid_list, _paid_details, _view_details, _chat_keep, _keyboard) are other steps' and lanes'
    /// (Tools/ported_from/server.txt).
    /// </summary>
    public partial class ServerUnitTests
    {
        const string UI3_ORDERS = "user://ui3_unit_orders.json";
        const string OID_A = "WA00000000000000000000000A";
        const string OID_B = "WA00000000000000000000000B";

        /// ui3_unit.gd's _api: the fixture's client with its orders in UI3_ORDERS, none kept.
        ServerApi Ui3Api()
        {
            ServerApi api = Api();
            api.RecoveryPath = "user://ui3_unit_recovery.json";
            api.OrderPath = UI3_ORDERS;
            api.DropOrder();
            return api;
        }

        static GDict First(List<object> items, System.Predicate<GDict> match)
        {
            foreach (object e in items)
            {
                if (e is GDict d && match(d))
                    return d;
            }
            return null;
        }

        static GDict Sub(GDict e, string key) => (GDict)e[key];

        /// _tx_items: TRANSACTIONS' list from the ledger's rows, the orders and the orders made here: merged (an order
        /// with a ledger row once), newest first, the filter chips, the status pills, IST times, rupees, the kinds'
        /// words. (Its calls of _tx_words, _tx_withdrawals and _tx_added: their own tests.)
        [Test]
        public void TxItems()
        {
            Golden.NeedMath();                       // (tx_items: inr_text, clampi; ist_text)
            long now = 1764800000000;
            List<object> rows = List(
                Dict("at", now - 1000, "kind", "fee", "d", -20L, "pd", 0L, "ref", "t1", "reason", "Entry fee: Friday Brawl", "order", null),
                Dict("at", now - 500, "kind", "prize", "d", 40L, "pd", 0L, "w", 40L, "ref", "t1", "reason", "Prize won: Friday Brawl", "order", null, "withdrawal", null),
                Dict("at", now - 3000, "kind", "buy", "d", 0L, "pd", 100L, "ref", OID_A, "reason", "Coins bought (UPI ₹100.00)",
                    "order", Dict("oid", OID_A, "inr", "100.00", "utr", "412345678901", "state", "paid", "pack", "p100")),
                Dict("at", now - 200, "kind", "withdraw", "d", -100L, "pd", 0L, "w", -100L, "ref", "w1", "reason", "Withdrawal to x@y (requested)", "order", null,
                    "withdrawal", Dict("upi", "x@y", "state", "requested", "note", "")),
                Dict("at", now - 100, "kind", "test", "d", 1000L, "pd", 0L, "ref", "", "reason", "Test coins (team code)", "order", null),
                Dict("kind", "fee"), "junk");
            List<object> orders = List(
                Dict("oid", OID_A, "inr", "100.00", "coins", 100L, "state", "paid", "utr", "412345678901", "created", now - 3100),
                Dict("oid", OID_B, "inr", 500L, "coins", 500L, "state", "pending", "utr", "", "created", now - 50),
                Dict("oid", "WA0000000000000000000000EX", "inr", "10.00", "coins", 10L, "state", "expired", "utr", "", "created", now - 9000));
            List<object> local = List(Dict("oid", "WA00000000000000000000LOCL", "coins", 10L, "inr", "10.00", "pack", "p10", "at", now - 8000, "state", "pending"),
                Dict("oid", OID_B, "coins", 500L, "inr", "500.00", "pack", "p500", "at", now - 60, "state", "pending"));
            List<object> items = ServerApi.TxItems(rows, orders, local);
            Assert.That(items.Count, Is.EqualTo(8), "tx: 5 ledger rows, 2 orders without one, 1 order made here (" + items.Count + ")");
            var ats = items.ConvertAll(e => GV.Int(((GDict)e)["at"]));
            var sorted = new List<long>(ats);
            sorted.Sort();
            sorted.Reverse();
            Assert.That(ats, Is.EqualTo(sorted), "tx: newest first");
            GDict buy = First(items, e => GV.Str(e["ref"]) == OID_A);
            Assert.That(GV.Int(buy["d"]) == 100 && GV.Str(buy["state"]) == "paid" && GV.Str(Sub(buy, "order")["utr"]) == "412345678901"
                && GV.Str(Sub(buy, "order")["inr"]) == "₹100", Is.True, "tx: a buy's row: +100 (its bought coins), PAID, its UTR and ₹100");
            GDict pend = First(items, e => GV.Str(e["ref"]) == OID_B);
            Assert.That(ServerApi.TxStatus(GV.Str(pend["state"])) == "PENDING" && GV.Str(Sub(pend, "order")["inr"]) == "₹500", Is.True, "tx: a pending order from `orders` (once)");
            Assert.That(ServerApi.TxStatus("expired") == "EXPIRED" && ServerApi.TxStatus("failed") == "FAILED" && ServerApi.TxStatus("paid") == "PAID", Is.True,
                "tx: the status pills");
            Assert.That(ServerApi.TxFilter(items, "added").Count == 5 && ServerApi.TxFilter(items, "matches").Count == 2
                && ServerApi.TxFilter(items, "withdrawals").Count == 1 && ServerApi.TxFilter(items, "all").Count == 8, Is.True,
                "tx: ADDED (buys, team code), MATCHES (fee, prize), WITHDRAWALS");
            var wd = (GDict)ServerApi.TxFilter(items, "withdrawals")[0];
            Assert.That(GV.Int(wd["d"]) == -100 && GV.Int(wd["w"]) == -100 && ServerApi.TxReason(wd) == "WITHDRAWAL TO X@Y" && Sub(wd, "order").IsEmpty()
                && GV.Str(Sub(wd, "withdrawal")["state"]) == "requested" && ServerApi.WdStateText(GV.Str(Sub(wd, "withdrawal")["state"])) == "REQUESTED", Is.True,
                "tx: a withdrawal: 100 diamonds, its state on a chip (not in the words), no rupees");
            GDict prize = First(items, e => GV.Str(e["kind"]) == "prize");
            GDict fee = First(items, e => GV.Str(e["kind"]) == "fee");
            Assert.That(Same(ServerApi.TxParts(prize), List(0L, 40L)) && Same(ServerApi.TxParts(fee), List(-20L, 0L)) && Same(ServerApi.TxParts(buy), List(100L, 0L))
                && Sub(fee, "withdrawal").IsEmpty(), Is.True, "tx: which wallet moved: a prize's diamonds, a fee's coins (a row of before the wallets: coins)");
            Assert.That(ServerApi.IstText(1764800000000), Is.EqualTo("04 DEC 2025  ·  03:43 IST"), "tx: IST time (" + ServerApi.IstText(1764800000000) + ")");
            Assert.That(GStr.Length(ServerApi.CleanReason("Prize:\n<b>x</b>" + new string('y', 100))) == ServerApi.TX_REASON_MAX
                && !ServerApi.CleanReason("a\nb").Contains("\n"), Is.True, "tx: a short server text (an ID, a UPI ID) kept to one line, TX_REASON_MAX long");
            Assert.That(ServerApi.InrText("10.00") == "₹10" && ServerApi.InrText(10.5) == "₹10.50" && ServerApi.InrText(null) == "", Is.True, "tx: rupees");
            Assert.That(ServerApi.TxReason(Dict("kind", "daily", "reason", "")) == "DAILY COINS" && ServerApi.TxReason(Dict("kind", "bonus", "reason", "")) == "WELCOME BONUS"
                && ServerApi.TxReason(Dict("kind", "withdraw_back", "reason", "")) == "WITHDRAWAL RETURNED", Is.True, "tx: no reason: the kind's words");
        }

        /// _tx_words: a row's words: whole up to TX_WORDS_MAX (a withdrawal to a long UPI ID loses its "(state)" before
        /// anything is cut, never half of it), past it cut after a whole word with "…"; cut_words itself.
        [Test]
        public void TxWords()
        {
            Assert.That(ServerApi.CutWords("abc def ghi", 8) == "abc def…" && ServerApi.CutWords("abc defghi", 8) == "abc…"
                && ServerApi.CutWords("abcdefghijk", 8) == "abcdefg…" && ServerApi.CutWords("abc def", 8) == "abc def"
                && GStr.Length(ServerApi.CutWords("abc def ghi", 8)) <= 8 && ServerApi.CutWords("abc de, fghij", 9) == "abc de…"
                && ServerApi.CutWords("abc de: fghij", 9) == "abc de…", Is.True,
                "tx: cut_words: after a whole word, with … (no comma or colon before it); inside a word only when no word ends late");
            Golden.NeedMath();                       // (tx_items: clampi)
            string upi = "wolf.player.with.a.long.name.for.payouts.2026@okbank";      // (53: WITHDRAW takes up to 60)
            string longWhy = "Refund: " + string.Concat(System.Linq.Enumerable.Repeat("Friday night brawl ", 12));
            List<object> rows = List(
                Dict("at", 3L, "kind", "withdraw", "d", -100L, "w", -100L, "ref", "w9", "reason", "Withdrawal to " + upi + " (requested)",
                    "withdrawal", Dict("upi", upi, "state", "requested", "note", "")),
                Dict("at", 2L, "kind", "withdraw", "d", -100L, "w", -100L, "ref", "w8", "reason", "Withdrawal to " + upi + " (PAID)",
                    "withdrawal", Dict("upi", upi, "state", "paid", "note", "")),
                Dict("at", 1L, "kind", "refund", "d", 20L, "w", 0L, "ref", "t9", "reason", longWhy, "order", null),
                Dict("at", 0L, "kind", "refund", "d", 20L, "w", 0L, "ref", "t8", "reason", "Refund: Night Duel (paid)", "order", null));
            List<object> items = ServerApi.TxItems(rows, List(), List());
            string w1 = ServerApi.TxReason((GDict)items[0]);
            string w2 = ServerApi.TxReason((GDict)items[1]);
            Assert.That(w1 == "WITHDRAWAL TO " + GStr.ToUpper(upi) && w2 == w1 && !w1.Contains("(") && !w1.Contains("…"), Is.True,
                "tx: a withdrawal to a long UPI ID: the whole ID, no half of its state (" + w1 + ")");
            string why = GV.Str(((GDict)items[2])["reason"]);
            string stem = why.EndsWith("…", System.StringComparison.Ordinal) ? why.Substring(0, why.Length - 1) : why;
            Assert.That(GStr.Length(why) <= ServerApi.TX_WORDS_MAX && why.EndsWith("…", System.StringComparison.Ordinal) && longWhy.StartsWith(stem, System.StringComparison.Ordinal)
                && GStr.UnicodeAt(longWhy, GStr.Length(stem)) == ' ' && GStr.Length(stem) > ServerApi.TX_WORDS_MAX - 20, Is.True,
                "tx: a long reason: cut after a whole word, with … (" + GStr.Length(why) + ")");
            Assert.That(ServerApi.TxReason((GDict)items[3]), Is.EqualTo("REFUND: NIGHT DUEL (PAID)"), "tx: only a withdrawal's words lose a (state) at the end");
        }

        /// _tx_withdrawals: the three states of a withdrawal (REQUESTED, PAID, REJECTED with its note, the diamonds back),
        /// the WITHDRAWALS chip, a broken withdrawal kept to what may show, a welcome bonus under ADDED.
        [Test]
        public void TxWithdrawals()
        {
            Golden.NeedMath();                       // (tx_items: clampi)
            List<object> rows = List(
                Dict("at", 50L, "kind", "withdraw", "d", -100L, "w", -100L, "ref", "w1", "reason", "Withdrawal to a@okbank (paid)",
                    "withdrawal", Dict("upi", "a@okbank", "state", "paid", "note", "UTR 412345678901")),
                Dict("at", 40L, "kind", "withdraw_back", "d", 100L, "w", 100L, "ref", "w2", "reason", "Withdrawal rejected: Name does not match",
                    "withdrawal", Dict("upi", "a@okbank", "state", "rejected", "note", "Name does not match")),
                Dict("at", 30L, "kind", "withdraw", "d", -100L, "w", -100L, "ref", "w2", "reason", "Withdrawal to a@okbank (rejected)",
                    "withdrawal", Dict("upi", "a@okbank", "state", "REJECTED", "note", "Name does not match\nthe UPI ID" + new string('x', 300))),
                Dict("at", 20L, "kind", "withdraw", "d", -100L, "w", -100L, "ref", "w3", "reason", "Withdrawal to a@okbank (requested)",
                    "withdrawal", Dict("upi", "a@okbank", "state", "requested", "note", "")),
                Dict("at", 15L, "kind", "withdraw", "d", -100L, "w", -500L, "ref", "w4", "reason", "", "withdrawal", Dict("upi", 5L, "state", "odd", "note", 7L)),
                Dict("at", 10L, "kind", "bonus", "d", 10L, "w", 0L, "ref", "", "reason", "Welcome bonus", "withdrawal", null, "order", null),
                Dict("at", 5L, "kind", "fee", "d", -20L, "w", -5L, "ref", "t1", "reason", "Entry fee: X", "withdrawal", "junk"));
            List<object> items = ServerApi.TxItems(rows, List(), List());
            List<object> wds = ServerApi.TxFilter(items, "withdrawals");
            List<object> added = ServerApi.TxFilter(items, "added");
            Assert.That(wds.Count == 5 && added.Count == 1 && GV.Str(((GDict)added[0])["kind"]) == "bonus" && ServerApi.TxFilter(items, "matches").Count == 1, Is.True,
                "tx: WITHDRAWALS lists every row of a withdrawal (the diamonds back too); a welcome bonus is ADDED");
            var states = wds.ConvertAll(e => ServerApi.WdStateText(GV.Str(Sub((GDict)e, "withdrawal")["state"])));
            Assert.That(states, Is.EqualTo(new[] { "PAID", "REJECTED", "REJECTED", "REQUESTED", "REQUESTED" }),
                "tx: the chips: PAID, REJECTED, REQUESTED (an unknown state: REQUESTED) " + string.Join(", ", states));
            var w0 = (GDict)wds[0];
            var w1 = (GDict)wds[1];
            Assert.That(GV.Str(Sub(w0, "withdrawal")["note"]) == "UTR 412345678901" && ServerApi.TxReason(w0) == "WITHDRAWAL TO A@OKBANK"
                && ServerApi.TxReason(w1) == "WITHDRAWAL REJECTED: NAME DOES NOT MATCH" && Same(ServerApi.TxParts(w1), List(0L, 100L)), Is.True,
                "tx: a paid one's note; a rejected one gives the diamonds back with the reason");
            string longNote = GV.Str(Sub((GDict)wds[2], "withdrawal")["note"]);
            Assert.That(GStr.Length(longNote) == ServerApi.TX_NOTE_MAX && !longNote.Contains("\n") && longNote.StartsWith("Name does not match the UPI ID", System.StringComparison.Ordinal), Is.True,
                "tx: a note kept to one line, TX_NOTE_MAX long");
            var w4 = (GDict)wds[4];
            Assert.That(GV.Int(w4["w"]) == -100 && GV.Str(Sub(w4, "withdrawal")["upi"]) == "" && GV.Str(Sub(w4, "withdrawal")["note"]) == "" && ServerApi.TxReason(w4) == "WITHDRAWAL", Is.True,
                "tx: a broken row: the diamonds' part never above the change, no UPI or note shown, the kind's words");
            GDict fee = First(items, e => GV.Str(e["kind"]) == "fee");
            Assert.That(Sub(fee, "withdrawal").IsEmpty() && Same(ServerApi.TxParts(fee), List(-15L, -5L)), Is.True, "tx: a fee paid partly with diamonds: both parts");
        }

        /// _tx_added: ADDED lists what added coins: buys, test coins and the bonuses that added some (d > 0). A welcome
        /// bonus taken back (RESTORE COINS: one welcome bonus per player) is under ALL with the server's words, never
        /// under ADDED; nor is an admin's bonus that took coins.
        [Test]
        public void TxAdded()
        {
            Golden.NeedMath();                       // (tx_items: inr_text, clampi)
            string oldId = new string('0', 32);
            List<object> rows = List(
                Dict("at", 50L, "kind", "bonus", "d", -10L, "w", 0L, "ref", oldId, "reason", "Welcome bonus taken back (one per player)", "withdrawal", null, "order", null),
                Dict("at", 40L, "kind", "recover_in", "d", 10L, "w", 0L, "ref", oldId, "reason", "Coins moved from your old phone", "withdrawal", null, "order", null),
                Dict("at", 30L, "kind", "admin_bonus", "d", -5L, "w", 0L, "ref", "", "reason", "Bonus: correction", "withdrawal", null, "order", null),
                Dict("at", 20L, "kind", "admin_bonus", "d", 5L, "w", 0L, "ref", "", "reason", "Bonus: festival", "withdrawal", null, "order", null),
                Dict("at", 10L, "kind", "bonus", "d", 10L, "w", 0L, "ref", "", "reason", "Welcome bonus", "withdrawal", null, "order", null),
                Dict("at", 5L, "kind", "buy", "d", 100L, "w", 0L, "ref", OID_A, "reason", "Coins bought (UPI ₹100.00)",
                    "order", Dict("oid", OID_A, "inr", "100.00", "utr", "412345678901", "state", "paid", "pack", "p100")));
            List<object> items = ServerApi.TxItems(rows, List(), List());
            var added = ServerApi.TxFilter(items, "added").ConvertAll(e => GV.Str(((GDict)e)["kind"]) + " " + GV.Int(((GDict)e)["d"]).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.That(added, Is.EqualTo(new[] { "admin_bonus 5", "bonus 10", "buy 100" }),
                "tx: ADDED lists the bonuses that added coins and the buy, never a bonus taken back (" + string.Join(", ", added) + ")");
            List<object> all = ServerApi.TxFilter(items, "all");
            GDict first = all.Count > 0 ? (GDict)all[0] : new GDict();
            Assert.That(all.Count == 6 && GV.Str(first.Get("kind", "")) == "bonus" && Same(ServerApi.TxParts(first), List(-10L, 0L))
                && ServerApi.TxReason(first) == "WELCOME BONUS TAKEN BACK (ONE PER PLAYER)", Is.True, "tx: ALL lists the take-back first: -10 coins, in the server's words");
            Assert.That(ServerApi.TxFilter(items, "matches").Count == 0 && ServerApi.TxFilter(items, "withdrawals").Count == 0, Is.True,
                "tx: a take-back is no match and no withdrawal");
        }

        /// _tx_fetch: GET /v1/tx, signed; its rows taken; 404 "route" says SERVER NOT REACHABLE.
        [Test]
        public void TxFetch()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Ui3Api();
            http.Answer(200, Dict("ok", true, "rows", List(Dict("at", 5L, "kind", "fee", "d", -10L, "ref", "t", "reason", "Entry fee: X", "order", null)), "orders", List()));
            var got = new List<string>();
            api.FetchTx((ok, err) => got.Add((ok ? "true " : "false ") + err));
            Assert.That(http.Sent.Count > 0 && http.Sent[0].Method == "GET" && PathOf(http.Sent[0]) == "/v1/tx" && http.Sent[0].Headers.Length >= 3, Is.True,
                "tx: GET /v1/tx, signed");
            Assert.That(string.Join(", ", got) == "true " && api.Tx.Count == 1 && api.TxErr == "" && api.TxMs >= 0, Is.True, "tx: the rows taken");
            http.Answer(404, Dict("ok", false, "err", "route"));
            got.Clear();
            api.FetchTx((ok, err) => got.Add((ok ? "true " : "false ") + err));
            Assert.That(string.Join(", ", got) == "false route" && ServerApi.ErrText(api.TxErr) == ServerApi.NO_ANSWER, Is.True, "tx: 404 route says SERVER NOT REACHABLE");
        }

        /// _orders: the orders kept here: a list (ORDERS_MAX, a day at most); check_orders asks each one not finished
        /// once, keeps the end, says coins_added for a paid one.
        [Test]
        public void Orders()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Ui3Api();
            long now = clock.UnixMs;
            for (long i = 0; i < 12; i++)
                api.KeepOrder(Dict("oid", GStr.Format("WA%024d", i), "coins", 10L, "inr", "10.00", "pack", "p10"));
            Assert.That(api.KeptOrders().Count == ServerApi.ORDERS_MAX && GV.Str(api.LastOrder()["oid"]) == GStr.Format("WA%024d", 11L), Is.True, "orders: the newest 10 kept");
            Assert.That(ServerApi.CleanOrders(List(Dict("oid", "WA1", "at", now - ServerApi.ORDERS_AGE_MS - 1), Dict("oid", "WA2", "at", now)), now).Count, Is.EqualTo(1),
                "orders: none older than a day");
            api.DropOrder();
            api.KeepOrder(Dict("oid", OID_A, "coins", 100L, "inr", "100.00", "pack", "p100"));
            api.KeepOrder(Dict("oid", OID_B, "coins", 500L, "inr", "500.00", "pack", "p500"));
            var added = new List<long>();
            api.CoinsAdded += added.Add;
            http.Answer(200, Dict("ok", true, "state", "paid", "coins", 500L, "paid_coins", 500L, "balance", 0L));
            http.Answer(200, Dict("ok", true, "coins", 0L, "paid_coins", 500L, "ledger", List()));     // (/v1/me after a paid one)
            http.Answer(200, Dict("ok", true, "state", "pending", "coins", 100L));
            var done = new List<long>();
            api.CheckOrders(done.Add);
            Assert.That(http.Sent.Count == 3 && PathOf(http.Sent[0]) == "/v1/buy/" + OID_B && PathOf(http.Sent[2]) == "/v1/buy/" + OID_A
                && string.Join(",", done) == "1" && string.Join(",", added) == "500", Is.True, "orders: each one not finished asked once; a paid one says +500");
            Assert.That(api.OpenOrders().Count == 1 && GV.Str(((GDict)api.OpenOrders()[0])["oid"]) == OID_A, Is.True, "orders: the paid one is finished, the pending one asked again later");
            http.Sent.Clear();
            http.Answer(200, Dict("ok", true, "state", "expired"));
            api.CheckOrders();
            // (it was finished here: a payment the bank confirms late was never announced)
            Assert.That(http.Sent.Count == 1 && api.OpenOrders().Count == 1, Is.True, "orders: an expired one stays open for its day");
            http.Sent.Clear();
            http.Answer(200, Dict("ok", true, "state", "failed"));
            api.CheckOrders();
            Assert.That(http.Sent.Count == 1 && api.OpenOrders().Count == 0, Is.True, "orders: a failed one is finished");
            http.Sent.Clear();
            api.CheckOrders();
            Assert.That(http.Sent.Count, Is.EqualTo(0), "orders: nothing left to ask");
            api.DropOrder();
        }

        /// _buy_raises_pill: a buy pending then paid: the pill's count (coins + bought coins) rises by the pack's coins,
        /// in both of the server's ways (a test account's coins, or the bought coins).
        [Test]
        public void BuyRaisesPill()
        {
            using var env = new ServerUrlEnv(TestServer);
            foreach (string way in new[] { "coins", "paid_coins" })
            {
                ServerApi api = Ui3Api();
                http.Answer(200, Dict("ok", true, "coins", 40L, "paid_coins", 10L, "active", "", "ledger", List()));
                api.FetchMe();
                long before = api.TotalCoins();
                var seen = new List<long>();
                api.CoinsChanged += _ => seen.Add(api.TotalCoins());
                http.Answer(200, Dict("ok", true, "state", "pending", "paid_coins", 10L, "balance", 40L));
                api.BuyState(OID_A, (ok, s, e) => { });
                Assert.That(api.TotalCoins(), Is.EqualTo(before), "buy (" + way + "): pending changes nothing");
                GDict paid = way == "paid_coins" ? Dict("ok", true, "state", "paid", "paid_coins", 110L, "balance", 40L)
                    : Dict("ok", true, "state", "paid", "paid_coins", 10L, "balance", 140L);
                http.Answer(200, paid);
                http.Answer(200, Dict("ok", true, "coins", GV.Int(paid["balance"]), "paid_coins", GV.Int(paid["paid_coins"]), "ledger", List()));
                api.BuyState(OID_A, (ok, s, e) => { });
                Assert.That(before == 50 && api.TotalCoins() == 150 && seen.Count > 0 && seen[seen.Count - 1] == 150, Is.True,
                    "buy (" + way + "): paid raises the pill from 50 to 150 (" + api.TotalCoins() + ")");
            }
        }

        /// _withdraw: WITHDRAW (/v1/withdraw): its body, both wallets, error texts, UPI IDs, the amounts (100 only by
        /// default; the server's otherwise); no team code call is left.
        [Test]
        public void Withdraw()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Ui3Api();
            api.SetCoins(1010, 200);
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            Assert.That(typeof(ServerApi).GetMethod("TestCoins", any) == null && typeof(ServerApi).GetMethod("test_coins", any) == null, Is.True,
                "no TEAM CODE call left (/v1/testcoins is gone)");
            Assert.That(ServerApi.CleanUpi(" Name.1@okBank ") == "name.1@okbank" && ServerApi.CleanUpi("name") == "" && ServerApi.CleanUpi("a@b@c") == ""
                && ServerApi.CleanUpi("x@bank") == "" && ServerApi.CleanUpi("ab@b1") == "" && ServerApi.CleanUpi("a b@bank") == "", Is.True,
                "withdraw: a UPI ID like name@bank");
            http.Answer(200, Dict("ok", true, "wid", "W1", "amount", 100L, "state", "requested", "note", "", "coins", 910L, "win_coins", 100L));
            var wd = new List<string>();
            api.Withdraw("name@bank", 100, r => wd.Add((r.Ok ? "true " : "false ") + GV.Str(r.Data.Get("wid", "")) + " " + r.Err));
            HttpReq last = http.Sent[http.Sent.Count - 1];
            var sent = GodotJson.ParseString(last.Body) as GDict;
            Assert.That(sent != null && sent.Has("op"), Is.True, "withdraw: its own ID too (not in Godot: ServerUnitTests.Once.cs)");
            sent.Erase("op");
            Assert.That(PathOf(last) == "/v1/withdraw" && Same(sent, Dict("upi", "name@bank", "amount", 100.0))
                && string.Join(", ", wd) == "true W1 " && api.Coins == 910 && api.WinCoins == 100 && api.DepositCoins == 810, Is.True,
                "withdraw: POST /v1/withdraw {upi, amount}; both wallets follow (100 diamonds out)");
            Assert.That(ServerApi.WithdrawErr("win") == "NOT ENOUGH DIAMONDS: ONLY DIAMONDS CAN BE WITHDRAWN, NOT COINS"
                && ServerApi.WithdrawErr("coins") == "NOT ENOUGH DIAMONDS FOR THIS AMOUNT" && ServerApi.WithdrawErr("bad").Contains("CHECK THE UPI ID")
                && ServerApi.WithdrawErr("slow").StartsWith("MAX 3 REQUESTS A DAY", System.StringComparison.Ordinal) && ServerApi.WithdrawErr("amount").Contains("PICK ONE SHOWN HERE")
                && ServerApi.WithdrawErr("net") == ServerApi.NO_ANSWER && ServerApi.UPI_ERR_TEXT == "CHECK UPI ID", Is.True, "withdraw: its error texts, in plain words");
            Assert.That(ServerApi.WithdrawErr("buy", Dict("ok", false, "err", "buy", "need", 10.0, "bought", 0.0)) == "BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW"
                && ServerApi.WithdrawErr("buy", Dict("need", 50.0, "bought", 10.0)) == "BUY COINS FOR ₹40 MORE FIRST, THEN WITHDRAW"
                && ServerApi.WithdrawErr("buy", Dict("need", 50.0, "bought", 49.0)) == "BUY COINS FOR ₹1 MORE FIRST, THEN WITHDRAW"
                && ServerApi.WithdrawErr("buy") == "BUY COINS FIRST, THEN WITHDRAW"
                && ServerApi.WithdrawErr("buy", Dict("need", "10", "bought", null)) == "BUY COINS FIRST, THEN WITHDRAW"
                && ServerApi.WithdrawErr("win", Dict("need", 10.0, "bought", 0.0)) == ServerApi.WithdrawErr("win"), Is.True,
                "withdraw: 402 buy {need, bought} (the server's rule): how many rupees of coins to buy first, never SERVER NOT REACHABLE");
            Assert.That(Same(Longs(ServerApi.WITHDRAW_AMOUNTS), List(100L)) && Same(api.WithdrawAmounts(), List(100L)), Is.True,
                "withdraw: 100 diamonds only (the default: minimum and maximum 100)");
            Golden.NeedMath();                       // (the server's amounts: clean_cfg)
            api.SetCfg(ServerApi.CleanCfg(Dict("withdraw_amounts", List(500L, 100L, 200L))));
            Assert.That(Same(api.WithdrawAmounts(), List(100L, 200L, 500L)), Is.True, "withdraw: the server's amounts (cfg.withdraw_amounts)");
        }
    }
}
