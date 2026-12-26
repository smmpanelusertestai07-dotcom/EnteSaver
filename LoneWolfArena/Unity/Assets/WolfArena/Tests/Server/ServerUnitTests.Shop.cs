using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/server_unit.gd's functions of the shop and the payouts (STEP 2b): _fees and _buy, on ServerUnitTests.Queue.cs's
    /// fixture (_wallets' withdrawals and payment, _forget_queue's kept order, _cfg_closed's withdraw() and _cfg_bad's
    /// pick_fee and pack_of are in their own tests); their UI checks (RoomCreate's ENTRY FEE row, LobbyBuy's QR, clock
    /// and price line, LobbyCoins.check_text) come with STEP 4. Then what Godot's tests do not reach: check_orders in
    /// the app (CHECK_GAP_S apart; hello's once-a-run check; none on a closed account), buy_state keeping a finished
    /// order so by itself, and an answer Godot would stop on.
    /// </summary>
    public partial class ServerUnitTests
    {
        const string QR_B64 = "PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIyOSIgaGVpZ2h0PSIyOSIgdmlld0JveD0iMCAwIDI5IDI5Ij48cmVjdCB3aWR0aD0iMjkiIGhlaWdodD0iMjkiIGZpbGw9IiNmZmYiLz48cmVjdCB4PSIyIiB5PSIyIiB3aWR0aD0iNyIgaGVpZ2h0PSI3IiBmaWxsPSIjMDAwIi8+PHJlY3QgeD0iMjAiIHk9IjIiIHdpZHRoPSI3IiBoZWlnaHQ9IjciIGZpbGw9IiMwMDAiLz48cmVjdCB4PSIyIiB5PSIyMCIgd2lkdGg9IjciIGhlaWdodD0iNyIgZmlsbD0iIzAwMCIvPjwvc3ZnPg==";

        /// done(ok, state, err) of BuyState as "ok state" ("no ..." when not ok).
        static System.Action<bool, string, string> States(List<string> got) => (ok, st, _) => got.Add((ok ? "ok " : "no ") + st);

        static List<object> Longs(IReadOnlyList<long> values)
        {
            var list = new List<object>();
            foreach (long v in values)
                list.Add(v);
            return list;
        }

        /// _fees: the entry fees offered (the defaults, then the owner's), the create page's draft fee kept or picked
        /// again. (The paid create page's ENTRY FEE row: STEP 4.)
        [Test]
        public void Fees()
        {
            ServerApi api = Api();
            Assert.That(Same(api.FeeChoices(), List(0L, 5L, 10L, 20L, 30L, 40L, 50L)) && Same(Longs(ServerApi.FEES), List(5L, 10L, 20L, 30L, 40L, 50L))
                && Same(api.Fees(), Longs(ServerApi.FEES)), Is.True, "server: the fees are 5, 10, 20, 30, 40 and 50 (the defaults, until the server says others)");
            Assert.That(Same(api.CreateFees(true), List(5L, 10L, 20L, 30L, 40L, 50L)) && api.CreateFees(false).Count == 0, Is.True,
                "server: CREATE on PAID CUSTOM offers 5 .. 50 (no FREE), on CUSTOM ROOM no fee");
            Assert.That(api.PickFee(20) == 20 && api.PickFee(0) == 10 && api.PickFee(7) == 10, Is.True, "server: the draft's fee kept while offered, else 10");
            Golden.NeedMath();                       // (the owner's fees: clean_cfg)
            api.SetCfg(ServerApi.CleanCfg(Dict("fees", List(25L, 15L, 100L))));
            Assert.That(Same(api.CreateFees(true), List(15L, 25L, 100L)) && Same(api.FeeChoices(), List(0L, 15L, 25L, 100L)) && api.PickFee(20) == 25
                && api.PickFee(100) == 100, Is.True, "server: the owner's fees (cfg.fees, in rising order) are the ones offered; a fee no longer offered: the second one");
            api.SetCfg(ServerApi.CleanCfg(Dict("fees", List(40L))));
            Assert.That(api.PickFee(5), Is.EqualTo(40L), "server: one fee offered: that one");
        }

        /// _buy: BUY COINS on the fake transport: an order, pending, paid (both balances), a broken answer, an expired
        /// order, the last order kept for CHECK LAST PAYMENT and forgotten by DELETE MY DATA. (LobbyBuy's QR texture,
        /// clock and price line, LobbyCoins.check_text: STEP 4.)
        [Test]
        public void Buy()
        {
            Golden.NeedMath();                       // (clean_order: clampi)
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            api.DropOrder();
            Assert.That(api.LastOrder().IsEmpty(), Is.True, "buy: no last order at first");
            Assert.That(ServerApi.BuyErrText("slow") == "TOO MANY ORDERS TODAY" && ServerApi.BuyErrText("pay") == "PAYMENT SERVICE BUSY, TRY AGAIN"
                && ServerApi.BuyErrText("soon") == "PAYMENT COMING SOON" && ServerApi.BuyErrText("net") == ServerApi.NO_ANSWER, Is.True, "buy: its errors in words");
            var got = new List<ServerReply>();
            GDict answer = Dict("ok", true, "oid", OID, "pack", "p100", "coins", 100L, "inr", "100.00", "qr_svg", QR_B64, "ttl", 180L,
                "pay_url", "https://tranzupi.com/pay/x");
            http.Answer(200, answer);
            api.Buy("p100", got.Add);
            var body = http.Sent.Count > 0 ? GodotJson.ParseString(http.Sent[0].Body) as GDict : null;
            Assert.That(http.Sent.Count > 0 && PathOf(http.Sent[0]) == "/v1/buy" && body != null && GV.Str(body.Get("pack", "")) == "p100", Is.True,
                "buy: POST /v1/buy {pack}");
            GDict order = got.Count > 0 ? got[0].Data : new GDict();
            Assert.That(got.Count > 0 && got[0].Ok && GV.Str(order["oid"]) == OID && GV.Int(order["coins"]) == 100 && GV.Str(order["inr"]) == "100.00"
                && GV.Int(order["until_ms"]) > clock.TicksMs + 170000, Is.True, "buy: the order, its QR's end on this phone's clock");
            Assert.That(GV.Str(api.LastOrder().Get("oid", "")), Is.EqualTo(OID), "buy: the order is kept as today's last (CHECK LAST PAYMENT)");
            var states = new List<string>();
            http.Answer(200, Dict("ok", true, "oid", OID, "state", "pending", "coins", 100L, "paid_coins", 0L));
            http.Answer(200, Dict("ok", true, "oid", OID, "state", "paid", "coins", 100L, "paid_coins", 100L, "balance", 250L));
            api.BuyState(OID, States(states));
            Assert.That(string.Join(", ", states) == "ok pending" && api.PaidCoins == 0 && PathOf(http.Sent[1]) == "/v1/buy/" + OID && http.Sent[1].Method == "GET", Is.True,
                "buy: GET /v1/buy/<oid>: pending");
            api.BuyState(OID, States(states));
            Assert.That(states.Count == 2 && states[1] == "ok paid" && api.PaidCoins == 100 && api.Coins == 250, Is.True, "buy: paid: BOUGHT COINS and the coins (balance) follow");
            Assert.That(http.Sent.Count == 4 && PathOf(http.Sent[3]) == "/v1/me", Is.True, "buy: paid: the COINS page's rows read again");
            got.Clear();
            http.Answer(200, Dict("ok", true, "oid", "nope"));
            api.Buy("p10", got.Add);
            Assert.That(got.Count == 1 && !got[0].Ok && got[0].Data.IsEmpty() && got[0].Err == "pay" && GV.Str(api.LastOrder().Get("oid", "")) == OID, Is.True,
                "buy: a broken answer is PAYMENT SERVICE BUSY (the last order stays)");
            got.Clear();
            http.Answer(429, Dict("ok", false, "err", "slow"));
            api.Buy("p10", got.Add);
            Assert.That(got.Count == 1 && !got[0].Ok && got[0].Data.IsEmpty() && got[0].Err == "slow", Is.True, "buy: 429 slow: TOO MANY ORDERS TODAY");
            states.Clear();
            http.Answer(200, Dict("ok", true, "oid", OID, "state", "expired", "coins", 100L, "paid_coins", 100L));
            api.BuyState(OID, States(states));
            Assert.That(string.Join(", ", states), Is.EqualTo("ok expired"), "buy: expired");
            Assert.That(GV.Int(ServerApi.CleanOrder(Dict("oid", OID, "ttl", 99999L), 0)["ttl"]) == 900 && ServerApi.CleanOrder(Dict("oid", "WA1"), 0).IsEmpty(), Is.True,
                "buy: an order cleaned");
            api.Forget();
            Assert.That(api.LastOrder().IsEmpty() && api.PaidCoins == 0, Is.True, "buy: DELETE MY DATA forgets the last order");
        }

        // ------------------------------------------------------------------ not in Godot's tests

        /// In the app (Godot: is_inside_tree) check_orders asks its orders CHECK_GAP_S apart: the next GET waits for a
        /// SceneTreeTimer, whose time Godot counts at the end of each frame, from the frame the answer came in (all of
        /// that frame's time), and which fires once it is down to 0. Here a frame is Process, then the answers that
        /// came (UnityHttp's Process after it): the next Process counts the frame before, first thing. One run at a
        /// time.
        [Test]
        public void CheckOrdersAsksCheckGapApartInTheApp()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.InTree = true;
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID_A, "coins", 100L, "inr", "100.00", "pack", "p100"));
            clock.UnixMs += 5;
            api.KeepOrder(Dict("oid", OID_B, "coins", 500L, "inr", "500.00", "pack", "p500"));
            http.Answer(200, Dict("ok", true, "state", "pending"));
            http.Answer(200, Dict("ok", true, "state", "expired"));
            http.Hold = true;
            var done = new List<long>();
            api.CheckOrders(done.Add);
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]) == "/v1/buy/" + OID_B && api.Checking && done.Count == 0, Is.True,
                "orders: the newest one asked at once");
            api.CheckOrders(n => done.Add(-1));
            Assert.That(http.Sent.Count == 1 && done.Count == 0, Is.True, "orders: one run at a time (a second check asks nothing, and hears the end of the one that runs)");
            api.Process(ServerApi.CHECK_GAP_S / 2.0);    // frame 1, a long one ..
            http.Release();                              // .. its answer came: CHECK_GAP_S from frame 1's end on
            const double frame = ServerApi.CHECK_GAP_S / 4.0;
            api.Process(frame);                          // frame 2: frame 1's end counted, CHECK_GAP_S / 2 left
            api.Process(frame);                          // frame 3: frame 2's end, CHECK_GAP_S / 4 left
            Assert.That(http.Sent.Count, Is.EqualTo(1), "orders: not before CHECK_GAP_S (frames 1 and 2 counted)");
            api.Process(frame);                          // frame 4: frame 3's end, down to 0: the next GET
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[1]) == "/v1/buy/" + OID_A, Is.True,
                "orders: CHECK_GAP_S from the answer's frame on (all of its time counted), the next one");
            http.Release();
            // (an expired order stays open for its day: the bank may still confirm its payment; and a page opened meanwhile, whose
            // words wait for the answer, is told as well)
            Assert.That(string.Join(",", done) == "0,-1" && !api.Checking && api.OpenOrders().Count == 2, Is.True,
                "orders: after the last one done(0), each caller's; the expired one and the pending one still open");
            for (int i = 0; i < 12; i++)
                api.Process(frame);
            Assert.That(http.Sent.Count, Is.EqualTo(2), "orders: nothing more asked");
        }

        /// buy_state keeps a finished order so itself (CHECK LAST PAYMENT on the COINS page asks one order, not through
        /// check_orders): failed, it is not asked again; expired, pending, or a state the game does not know, leaves
        /// it open.
        [Test]
        public void BuyStateKeepsAFinishedOrderSo()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID_A, "coins", 100L, "inr", "100.00", "pack", "p100"));
            clock.UnixMs += 5;
            api.KeepOrder(Dict("oid", OID_B, "coins", 500L, "inr", "500.00", "pack", "p500"));
            var states = new List<string>();
            http.Answer(200, Dict("ok", true, "state", "pending"));
            http.Answer(200, Dict("ok", true, "state", "refunded"));
            api.BuyState(OID_B, States(states));
            api.BuyState(OID_B, States(states));
            Assert.That(string.Join(", ", states) == "ok pending, ok refunded" && api.OpenOrders().Count == 2, Is.True,
                "buy state: pending, or a state the game does not know: the order stays open");
            http.Answer(200, Dict("ok", true, "state", "failed"));
            api.BuyState(OID_B, States(states));
            Assert.That(api.OpenOrders().Count == 1 && GV.Str(((GDict)api.OpenOrders()[0])["oid"]) == OID_A
                && GV.Str(api.LastOrder()["state"]) == "failed", Is.True, "buy state: failed: kept so, not asked again");
            http.Answer(200, Dict("ok", true, "state", "expired"));
            api.BuyState(OID_A, States(states));
            Assert.That(api.OpenOrders().Count == 1 && api.KeptOrders().Count == 2, Is.True,
                "buy state: expired: still open for its day (a late payment is added within a day)");
            api.DropOrder();
        }

        /// An order whose QR ran out is asked about again; paid late, its coins are announced once.
        [Test]
        public void ALatePaymentOfAnExpiredOrderIsAnnounced()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID_A, "coins", 100L, "inr", "100.00", "pack", "p100"));
            var added = new List<long>();
            api.CoinsAdded += added.Add;
            http.Answer(200, Dict("ok", true, "state", "expired"));
            api.BuyState(OID_A, States(new List<string>()));
            http.Answer(200, Dict("ok", true, "state", "expired"));
            api.CheckOrders();
            Assert.That(added, Is.Empty);
            http.Answer(200, Dict("ok", true, "state", "paid", "coins", 100L, "balance", 100L));
            http.Answer(200, Dict("ok", true, "coins", 100L, "ledger", List()));
            api.CheckOrders();
            Assert.That(added, Is.EqualTo(new[] { 100L }), "+100 COINS ADDED");
            Assert.That(api.OpenOrders(), Is.Empty);
            clock.UnixMs += 5;
            api.KeepOrder(Dict("oid", OID_B, "coins", 100L, "inr", "100.00", "pack", "p100"));
            clock.UnixMs += ServerApi.ORDERS_AGE_MS + 1;
            Assert.That(api.OpenOrders(), Is.Empty, "a day later nobody asks any more");
            api.DropOrder();
        }

        /// Not in Godot: the orders the server said nothing about are counted (the COINS page then says that nothing could be checked),
        /// and a payment is told once, whoever hears of it first (its PAY page, left meanwhile, or this check).
        [Test]
        public void AnOrderNobodyAnsweredForIsCountedAndAPaymentIsToldOnce()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID_A, "coins", 1L, "inr", "1.00", "pack", "p1"));
            clock.UnixMs += 5;
            api.KeepOrder(Dict("oid", OID_B, "coins", 10L, "inr", "10.00", "pack", "p10"));
            var added = new List<long>();
            api.CoinsAdded += added.Add;
            long unheard = -1;
            foreach ((int code, string err, long n) in new[] { (500, "server", 2L), (429, "slow", 2L), (404, "none", 0L) })
            {
                http.Answer(code, Dict("ok", false, "err", err));
                http.Answer(code, Dict("ok", false, "err", err));
                api.CheckOrders(_ => unheard = api.OrdersUnheard);
                Assert.That(unheard, Is.EqualTo(n), err);
            }
            http.Answer(200, Dict("ok", true, "state", "pending"));
            http.Answer(200, Dict("ok", true, "state", "paid", "coins", 1L, "balance", 201L));
            http.Answer(200, Dict("ok", true, "coins", 201L, "ledger", List()));
            api.TellAdded(OID_A, 1);
            Assert.That(added, Is.EqualTo(new[] { 1L }), "the PAY page he left heard it first");
            long paid = -1;
            api.CheckOrders(n => paid = n);
            Assert.That((paid, api.OrdersUnheard), Is.EqualTo((1L, 0L)));
            Assert.That(added, Is.EqualTo(new[] { 1L }), "told once");
            api.DropOrder();
        }

        /// check_orders on a closed account (403 "closed" or "blocked"): nothing asked and done never said (the COINS
        /// page says the account is closed instead); the order stays open.
        [Test]
        public void CheckOrdersAsksNothingOnAClosedAccount()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID_A, "coins", 100L, "inr", "100.00", "pack", "p100"));
            http.Answer(403, Dict("ok", false, "err", "closed"));
            api.FetchMe();
            int n = http.Sent.Count;
            var done = new List<long>();
            api.CheckOrders(done.Add);
            api.Process(ServerApi.CHECK_GAP_S);
            Assert.That(api.Closed && http.Sent.Count == n && done.Count == 0 && !api.Checking && api.OpenOrders().Count == 1, Is.True,
                "orders: a closed account's check asks nothing and never says done; the order stays open");
            api.DropOrder();
        }

        /// The app's start: the first hello answered looks at the orders left unfinished once (check_orders deferred to
        /// the frame's end: hello's caller goes on first), never again in that run.
        [Test]
        public void HelloChecksTheKeptOrdersOnceARun()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrdersChecked = false;
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID, "coins", 100L, "inr", "100.00", "pack", "p100"));
            http.Answer(200, Dict("ok", true, "coins", 120L, "fresh", false, "recovery", "", "daily", 0L));
            api.Hello();
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]) == ServerApi.HELLO_PATH, Is.True, "hello: the kept order not asked yet (deferred)");
            http.Answer(200, Dict("ok", true, "state", "paid", "balance", 220L));
            api.Process(0.016);
            Assert.That(http.Sent.Count >= 2 && PathOf(http.Sent[1]) == "/v1/buy/" + OID && api.OpenOrders().Count == 0, Is.True,
                "hello: at the frame's end its kept order asked (paid: finished)");
            int n = http.Sent.Count;
            http.Answer(200, Dict("ok", true, "coins", 220L, "fresh", false, "recovery", "", "daily", 0L));
            api.Hello();
            api.KeepOrder(Dict("oid", "WA0123456789ABCDEF0123456X", "coins", 10L, "inr", "10.00", "pack", "p10"));
            api.Process(0.016);
            Assert.That(http.Sent.Count == n + 1 && PathOf(http.Sent[n]) == ServerApi.HELLO_PATH, Is.True, "hello again: no second check in this run");
        }

        /// /v1/buy's answer with a value Godot stops on (a coins int() cannot take: Godot's script error, no order at
        /// all): no order here either, PAYMENT SERVICE BUSY, nothing kept; the log says it once.
        [Test]
        public void ABuyAnswerGodotStopsOnIsNoOrder()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            var got = new List<ServerReply>();
            http.Answer(200, Dict("ok", true, "oid", OID, "pack", "p100", "coins", List(100L), "inr", "100.00", "ttl", 180L));
            http.Answer(200, Dict("ok", true, "oid", OID, "pack", "p100", "coins", 100L, "inr", 100L, "ttl", 180L));
            http.Answer(200, Dict("ok", true, "oid", OID, "pack", null, "coins", 100L, "inr", "100.00", "ttl", null));
            for (int i = 0; i < 3; i++)
                api.Buy("p100", got.Add);
            Assert.That(got.Count == 3 && got.TrueForAll(r => !r.Ok && r.Err == "pay" && r.Data.IsEmpty()), Is.True, "buy: no order: PAYMENT SERVICE BUSY");
            Assert.That(api.KeptOrders().Count == 0 && !files.Exists(ORDER_TEST), Is.True, "buy: nothing kept");
            Assert.That(log.Lines.FindAll(l => l.StartsWith("[LoneWolf] server: /v1/buy's order had a value of a type the game does not read", System.StringComparison.Ordinal)).Count,
                Is.EqualTo(1), "said once: " + string.Join(" | ", log.Lines));
        }
    }
}
