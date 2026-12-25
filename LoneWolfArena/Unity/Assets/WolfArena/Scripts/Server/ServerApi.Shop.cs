// scripts/server_api.gd at the pin 19eeff1: the shop and the payouts: BUY COINS (pack_of, buy, clean_order,
// buy_state), the orders kept on this phone (keep_order, kept_orders, clean_orders, _write_orders, last_order,
// open_orders, mark_order, check_orders, _check_next; drop_order is in ServerApi.Saves.cs), the entry fees (pick_fee,
// fee_choices, create_fees), WITHDRAW (clean_upi, withdraw) and TRANSACTIONS (fetch_tx, clean_reason, tx_words,
// no_wd_state, cut_words, clean_tx_order, clean_withdrawal, tx_items, tx_filter, tx_parts, tx_status, tx_reason).
// (pack_text, buy_err_text, withdraw_err, inr_text, wd_state_text and ist_text are in ServerApi.Texts.cs;
// withdraw_priced and priced_right in ServerApi.Config.cs.) The orders' file goes through SaveFiles: PLAN 2.5's
// carry-over rules and its version gate ("v": a later version's file is read-only here), a new order with the
// integrator's D2 of 10 Dec (it must survive a restart), 1.12's single order with D3. Not as in Godot: a value
// Godot stops on with a script error (String() of an order's text that is not one, int() of a number that is null,
// a list or a dictionary) makes that order unreadable here: it is left out, and the log says so once
// (Tools/ported_from/server.txt: "Godot bug, not ported").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// (_write_orders' "v") The orders' file layout this build writes: {"v": 2, "orders": [...]}. A file of a
        /// newer one is read-only (SaveFiles' version gate).
        internal const long OrdersFileVersion = 2;
        static readonly VersionGate OrdersGate = new VersionGate("v", OrdersFileVersion);
        /// 1.12's single-order file ({oid, coins, inr, pack, day}): what kept_orders still reads of today's, and what
        /// the first list written over it replaces (none of it carried over: the integrator's D3, as Godot's
        /// write_json writes the whole file; another key, a later version's, is kept).
        static readonly string[] OldOrderKeys = { "oid", "coins", "inr", "pack", "day" };

        /// (_checking) check_orders is asking (one run at a time).
        internal bool Checking;
        /// (is_inside_tree) App pumps Process every frame, so check_orders waits CHECK_GAP_S between its calls,
        /// _read_outcome reads a result again RESULT_GAP_S later and _mark_started keeps the scene on screen; false:
        /// Godot's tests' client (never in the tree), which asks its orders one right after the other, says LATER_LINE
        /// at once and keeps no scene (0).
        internal bool InTree = true;
        /// Tests: today's date as Time.get_date_string_from_system() says it ("YYYY-MM-DD", this phone's own clock).
        internal Func<string> TodayForTests;
        bool ordersOddSaid;                          // the log said once that the orders' file had orders it left out
        bool buyOddSaid;                             // .. and that /v1/buy answered an order it could not read

        // ------------------------------------------------------------------ BUY COINS

        /// The pack `id` the server sells now (Packs(); empty for none).
        public GDict PackOf(string id)
        {
            foreach (object p in Packs())
            {
                if (p is GDict d && d.Get("id") is string pid && pid == id)
                    return d;
            }
            return new GDict();
        }

        /// POST /v1/buy {pack}: a UPI order. done(reply): its Data the order {oid, pack, coins, inr, qr_svg, pay_url,
        /// ttl, until_ms: when its QR expires on this phone's clock (ticks)}, empty when not ok but for what a refusal says
        /// besides its code (why, msg ...: BuyErrText; not in Godot); an answer without a well-formed order is not ok (err
        /// "pay"). The order is kept (KeepOrder: CHECK LAST PAYMENT, CheckOrders).
        public void Buy(string packId, Action<ServerReply> done)
        {
            Request("POST", "/v1/buy", new GDict { ["pack"] = packId }, r =>
            {
                bool ok = r.Ok;
                string err = r.Err;
                var order = new GDict();
                if (ok)
                {
                    order = CleanOrder(r.Data, clock.TicksMs, out bool odd);
                    if (odd && !buyOddSaid)
                    {
                        buyOddSaid = true;
                        log?.Print("[LoneWolf] server: /v1/buy's order had a value of a type the game does not read: not taken (CleanOrder)");
                    }
                }
                if (ok && order.IsEmpty())
                {
                    ok = false;
                    err = "pay";
                }
                if (ok)
                    KeepOrder(order);
                done?.Invoke(new ServerReply { Ok = ok, Data = r.Ok ? order : Besides(r.Data), Err = err, Code = r.Code });
            });
        }

        /// An answer's own fields: all but ok, err and now.
        static GDict Besides(GDict data)
        {
            GDict own = data != null ? data.Duplicate() : new GDict();
            own.Erase("ok");
            own.Erase("err");
            own.Erase("now");
            return own;
        }

        /// An order as /v1/buy answers it, kept to well-formed fields (empty when it is not one).
        public static GDict CleanOrder(GDict d, long nowTicks) => CleanOrder(d, nowTicks, out _);

        /// CleanOrder, and whether the order was left out for a value Godot stops on (a pack or inr that is not a
        /// text, a coins or ttl int() cannot take: Godot's String() and int() script errors, its debug build then
        /// gives no order at all). The server always sends texts and numbers there.
        internal static GDict CleanOrder(GDict d, long nowTicks, out bool odd)
        {
            odd = false;
            if (d == null || !(d.Get("oid") is string oid) || !oid.StartsWith("WA", StringComparison.Ordinal) || GStr.Length(oid) != 26)
                return new GDict();
            object ttlV = d.Get("ttl", 180L), coinsV = d.Get("coins", 0L);
            if (!IntOk(ttlV) || !IntOk(coinsV) || !(d.Get("pack", "") is string pack) || !(d.Get("inr", "") is string inr))
            {
                odd = true;
                return new GDict();
            }
            long ttl = GMath.Clampi(GV.Int(ttlV), 0, 900);
            return new GDict
            {
                ["oid"] = oid, ["pack"] = pack, ["coins"] = GV.Int(coinsV), ["inr"] = inr,
                ["qr_svg"] = d.Get("qr_svg") is string qr ? qr : "",
                ["pay_url"] = d.Get("pay_url") is string url ? url : "",
                ["ttl"] = ttl, ["until_ms"] = unchecked(nowTicks + ttl * 1000),
            };
        }

        /// GET /v1/buy/<oid>: done(ok, state, err), state "pending" | "paid" | "failed" | "expired" ("" with ok false
        /// when the answer said none). The coins follow its answer ("balance"; paid_coins too, which stays 0). A
        /// finished order is kept so (MarkOrder: CheckOrders asks it no more), but for an expired one: a payment the bank confirms
        /// late is still added within a day, so it stays open for its day (ORDERS_AGE_MS). A paid one has the COINS page read its
        /// rows again (FetchMe).
        public void BuyState(string oid, Action<bool, string, string> done) =>
            BuyState(oid, (ok, state, err, _) => done?.Invoke(ok, state, err));

        /// BuyState with the coins the answer says of a paid order (what the payment brought; -1: it says none). Godot shows the
        /// order's own number: Tools/ported_from/gap_money.txt ASKED TWICE.
        public void BuyState(string oid, Action<bool, string, string, long> done)
        {
            Request("GET", "/v1/buy/" + GStr.UriEncode(oid ?? ""), null, r =>
            {
                string state = r.Ok && r.Data.Get("state") is string s ? s : "";
                if (r.Ok)
                {
                    long before = PaidCoins;
                    TakeCoins(r.Data, "balance");    // (the balance and, from a server with the two wallets, win_coins)
                    if (Has(ORDER_DONE, state) && state != "expired")
                        MarkOrder(oid, state);       // (finished: not asked again by CheckOrders)
                    if (state == "paid")
                    {
                        LedgerMs = -1;               // (the COINS page reads its rows again)
                        FetchMe();
                    }
                    if (before != PaidCoins || state == "paid")
                        AccountChanged?.Invoke();
                }
                object coins = r.Data.Get("coins");
                done?.Invoke(r.Ok && state != "", state, r.Err, state == "paid" && IsNum(coins) ? Math.Max(GV.Int(coins), -1) : -1);
            });
        }

        // ------------------------------------------------------------------ the orders kept on this phone

        /// Every UPI order made on this phone is kept (OrderPath, a list: the newest ORDERS_MAX, none older than
        /// ORDERS_AGE_MS) until it is finished: paid, failed or expired. The COINS page and the app's start ask the
        /// server about each one not finished (CheckOrders), so a payment made and then left (BACK, CANCEL, the app
        /// closed) still shows: the server credits it by itself either way. `order`: CleanOrder's. A new order must
        /// survive a restart (the integrator's D2): over a file this build could not read, the list is written in place
        /// once that file has a copy with exactly its bytes (SaveFiles); without one, or over a newer version's file,
        /// this run keeps it in memory.
        public void KeepOrder(GDict order)
        {
            string oid = GV.Str(order.Get("oid", ""));
            var list = new List<object>();
            foreach (object o in KeptOrders())
            {
                if ((string)((GDict)o)["oid"] != oid)
                    list.Add(o);
            }
            object coins = order.Get("coins", 0L);
            list.Insert(0, new GDict
            {
                ["oid"] = oid, ["coins"] = IntOk(coins) ? GV.Int(coins) : 0L, ["inr"] = GV.Str(order.Get("inr", "")),
                ["pack"] = GV.Str(order.Get("pack", "")), ["at"] = clock.UnixMs, ["state"] = "pending",
            });
            WriteOrders(list, newOrder: true);
        }

        /// The orders kept here, newest first: [{oid, coins, inr, pack, at (unix ms), state}] (an old single-order
        /// file of 1.12 counts when it is today's).
        public List<object> KeptOrders() => KeptOrders(clock.UnixMs);

        /// KeptOrders at the clock `nowMs` (unix ms).
        public List<object> KeptOrders(long nowMs)
        {
            GDict d = saves.Read(OrderPath, OrdersGate);
            object raw = new List<object>();
            int odd = 0;
            if (d.Get("orders") is List<object> list)
                raw = list;
            else if (d.Get("oid") is string oid)
            {
                object day = d.Get("day", "");
                if (!(day is string text))
                    odd++;                           // (Godot's String() of it stops there: no order)
                else if (text == Today())
                {
                    raw = new List<object>
                    {
                        new GDict
                        {
                            ["oid"] = oid, ["coins"] = d.Get("coins", 0L), ["inr"] = d.Get("inr", ""), ["pack"] = d.Get("pack", ""),
                            ["at"] = nowMs, ["state"] = "pending",
                        },
                    };
                }
            }
            List<object> output = CleanOrders(raw, nowMs, out int bad);
            odd += bad;
            if (odd > 0 && !ordersOddSaid)
            {
                ordersOddSaid = true;
                log?.Print("[LoneWolf] server: " + SaveFiles.Name(OrderPath) + " had " + odd.ToString(CultureInfo.InvariantCulture)
                    + " order(s) with a value of a type the game does not read: left out (CleanOrders)");
            }
            return output;
        }

        /// Kept orders as they may be: well-formed, not older than ORDERS_AGE_MS (nor more than 10 minutes ahead of
        /// the clock), the newest ORDERS_MAX.
        public static List<object> CleanOrders(object raw, long nowMs) => CleanOrders(raw, nowMs, out _);

        /// CleanOrders, with the count of orders it left out that Godot does not: one whose coins int() cannot take
        /// (null, a list, a dictionary: Godot stops there with a script error). This build writes whole numbers.
        internal static List<object> CleanOrders(object raw, long nowMs, out int odd)
        {
            odd = 0;
            var output = new List<object>();
            if (!(raw is List<object> list))
                return output;
            foreach (object v in list)
            {
                if (!(v is GDict o) || !(o.Get("oid") is string oid))
                    continue;
                object atV = o.Get("at");
                long at = GV.IsNum(atV) ? GV.Int(atV) : 0;
                if (unchecked(nowMs - at) > ORDERS_AGE_MS || at > unchecked(nowMs + 600000))
                    continue;
                object coins = o.Get("coins", 0L);
                if (!IntOk(coins))
                {
                    odd++;
                    continue;
                }
                output.Add(new GDict
                {
                    ["oid"] = oid, ["coins"] = GV.Int(coins), ["inr"] = GV.Str(o.Get("inr", "")), ["pack"] = GV.Str(o.Get("pack", "")),
                    ["at"] = at, ["state"] = o.Get("state") is string state ? state : "pending",
                });
            }
            NewestFirst(output);
            return output.Count > ORDERS_MAX ? output.GetRange(0, (int)ORDERS_MAX) : output;
        }

        /// (_write_orders) The list written as the orders' file: {"v": 2, "orders": the newest ORDERS_MAX}; a 1.12
        /// single order's keys replaced, any other key of the file (a later version's) kept. newOrder: KeepOrder's, a
        /// write that must survive a restart (SaveFiles' mustSurvive, D2); MarkOrder's state is not one.
        void WriteOrders(List<object> list, bool newOrder = false)
        {
            List<object> newest = list.Count > ORDERS_MAX ? list.GetRange(0, (int)ORDERS_MAX) : list;
            saves.Write(OrderPath, new GDict { ["v"] = OrdersFileVersion, ["orders"] = newest }, OrdersGate, OldOrderKeys, newOrder);
        }

        /// The newest order kept (empty: none): {oid, coins, inr, pack, at, state}.
        public GDict LastOrder()
        {
            List<object> list = KeptOrders();
            return list.Count > 0 ? (GDict)list[0] : new GDict();
        }

        /// The kept orders not finished yet (no paid / failed / expired from the server).
        public List<object> OpenOrders()
        {
            var output = new List<object>();
            foreach (object o in KeptOrders())
            {
                if (!Has(ORDER_DONE, (string)((GDict)o)["state"]))
                    output.Add(o);
            }
            return output;
        }

        /// An order's state as the server said it, kept.
        public void MarkOrder(string oid, string state)
        {
            List<object> list = KeptOrders();
            foreach (object v in list)
            {
                var o = (GDict)v;
                if ((string)o["oid"] == oid && (string)o["state"] != state)
                {
                    o["state"] = state;
                    WriteOrders(list);
                    return;
                }
            }
        }

        /// Asks the server about every kept order not finished (one GET /v1/buy/<oid> each, CHECK_GAP_S apart; one
        /// run at a time; none on a closed account): a finished one is kept so (MarkOrder); a paid one raises
        /// CoinsAdded(the coins it brought) (the coin burst and "+N COINS ADDED"). done(paid_n) after the last (while a run is
        /// already asking: at that run's end, the newest caller's alone; never when the account is closed); OrdersUnheard then says how
        /// many of them the server said nothing about.
        public void CheckOrders(Action<long> done = null)
        {
            if (Checking)
                checkWaits = done ?? checkWaits;
            if (Checking || Closed)
                return;
            List<object> todo = OpenOrders();
            OrdersUnheard = 0;
            if (todo.Count == 0)
            {
                done?.Invoke(0);
                return;
            }
            Checking = true;
            CheckNext(todo, 0, done);
        }

        Action<long> checkWaits;                     // CheckOrders' done of a caller that came while a run was asking

        /// The last CheckOrders: how many orders the server said nothing about (NoWord).
        public long OrdersUnheard { get; private set; }

        /// An answer that says nothing about what was asked: no network, or a server that is busy, at work or has a fault (not in
        /// Godot). What was asked is still open then, and asked again.
        public static bool NoWord(string err) =>
            string.IsNullOrEmpty(err) || err == "net" || err == "server" || err == "slow" || err == "maintenance" || err == DAY_CAP_ERR;

        readonly HashSet<string> addedTold = new HashSet<string>(StringComparer.Ordinal);   // the orders CoinsAdded told

        /// A payment came through and no page says it (CheckOrders found it, or its PAY page was left while the question was on its way:
        /// PayWatch.PaidLater): CoinsAdded(`coins`), once an order.
        public void TellAdded(string oid, long coins)
        {
            if (!addedTold.Add(oid ?? ""))
                return;
            boughtMs = clock.TicksMs;                // (its words stand over the lobby from now on: CodeWaits)
            CoinsAdded?.Invoke(coins);
        }

        /// (_check_next)
        void CheckNext(List<object> todo, long paidN, Action<long> done)
        {
            if (todo.Count == 0)
            {
                Checking = false;
                Action<long> waits = checkWaits;
                checkWaits = null;
                done?.Invoke(paidN);
                waits?.Invoke(paidN);
                return;
            }
            var o = (GDict)todo[0];
            todo.RemoveAt(0);
            string oid = (string)o["oid"];
            BuyState(oid, (ok, state, err, coins) =>
            {
                long n = paidN;
                if (!ok && NoWord(err))
                    OrdersUnheard += 1;
                if (ok && Has(ORDER_DONE, state) && state != "expired")
                {
                    MarkOrder(oid, state);
                    if (state == "paid")
                    {
                        n += 1;
                        TellAdded(oid, coins >= 0 ? coins : GV.Int(o["coins"]));
                    }
                }
                if (todo.Count == 0 || !InTree)
                    CheckNext(todo, n, done);        // (the last one; Godot's tests: no tree, no wait)
                else
                    CreateTimer(CHECK_GAP_S, () => CheckNext(todo, n, done));   // (get_tree().create_timer(CHECK_GAP_S))
            });
        }

        /// Time.get_date_string_from_system(): today on this phone's own clock and time zone, "YYYY-MM-DD".
        string Today()
        {
            if (TodayForTests != null)
                return TodayForTests();
            DateTimeOffset local = DateTimeOffset.FromUnixTimeMilliseconds(clock.UnixMs).ToLocalTime();
            return GStr.Format("%04d-%02d-%02d", (long)local.Year, (long)local.Month, (long)local.Day);
        }

        // ------------------------------------------------------------------ the entry fees

        /// The fees the create page offers: 0 (FREE), then the server's (Fees()).
        public List<object> FeeChoices()
        {
            var output = new List<object> { 0L };
            output.AddRange(Fees());
            return output;
        }

        /// The fees a CREATE in each CUSTOM ROOM tab offers: PAID CUSTOM's (Fees(), no FREE), the free tab's none (its
        /// rooms never ask a fee).
        public List<object> CreateFees(bool paidTab) => paidTab ? new List<object>(Fees()) : new List<object>();

        /// The create page's draft fee kept when the server still takes it, else the middle-low one offered (10 with
        /// the defaults); 0 when none is offered.
        public long PickFee(long fee)
        {
            List<object> f = Fees();
            foreach (object x in f)
            {
                if (GV.TypeOf(x) == GV.T.Int && GV.Int(x) == fee)     // (`fee in f`: Array.has, an int only)
                    return fee;
            }
            return f.Count > 0 ? GV.Int(f[Math.Min(1, f.Count - 1)]) : 0;
        }

        // ------------------------------------------------------------------ WITHDRAW

        /// A UPI ID as WITHDRAW takes it ("name@bank": letters, digits, . - _ before the @, letters after it), lower
        /// case and trimmed; "" when it is not one.
        public static string CleanUpi(string typed)
        {
            string t = GStr.ToLower(GStr.StripEdges(typed ?? ""));
            int at = CodePointIndex(t, t.IndexOf('@'));
            if (at < 2 || at != CodePointIndex(t, t.LastIndexOf('@')) || GStr.Length(t) > 60)
                return "";
            string user = GStr.Substr(t, 0, at);
            string bank = GStr.Substr(t, at + 1);
            if (GStr.Length(bank) < 2)
                return "";
            foreach (char ch in user)
            {
                if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '.' || ch == '-' || ch == '_'))
                    return "";
            }
            foreach (char ch in bank)
            {
                if (!(ch >= 'a' && ch <= 'z'))
                    return "";
            }
            return t;
        }

        /// POST /v1/withdraw {upi, amount}: a request for `amount` diamonds (WINNING coins) to the UPI ID, which the
        /// game's operator checks and pays by hand (state "requested", then "paid" or "rejected" with a note:
        /// TRANSACTIONS). done(reply): its Data {wid, amount, state, note, coins, win_coins}; both wallets follow the
        /// answer. 402 "win": not enough diamonds (the coins would cover it, but coins are never withdrawn); 402
        /// "coins": not enough at all; 402 "buy" {need, bought}: no coins bought yet, or not for `need` rupees in all
        /// (the server's rule; WithdrawErr(err, data)). Not in Godot (Tools/ported_from/gap_money.txt ASKED TWICE): each request
        /// the player confirmed has its own ID ("op"), and the same one (this UPI ID, this amount) confirmed again carries the same
        /// ID until the server says that it made it (one ID makes one request at most): it answers with the request it made, however
        /// many refusals (a maintenance) or other amounts came in between. Without an answer nothing here sends it again by itself;
        /// both wallets are read, which show whether it went.
        public void Withdraw(string upi, long amount, Action<ServerReply> done = null)
        {
            string what = upi + "|" + GStr.Format("%d", amount);
            if (!wdOps.TryGetValue(what, out string op))
                wdOps[what] = op = MatchSearch.NewQ();
            Request("POST", "/v1/withdraw", new GDict { ["upi"] = upi, ["amount"] = amount, ["op"] = op }, r =>
            {
                if ((r.Ok || r.Err == "op") && wdOps.TryGetValue(what, out string now) && now == op)
                    wdOps.Remove(what);              // (made: the next one confirmed is another request)
                if (r.Ok)
                {
                    TakeCoins(r.Data);
                    TxMs = -1;
                    AccountChanged?.Invoke();
                }
                done?.Invoke(r);
                if (!r.Ok && Unheard(r) && !SaysClosed(r.Err, r.Data))
                    FetchMe();
            });
        }

        /// The withdrawals confirmed and not said to be made yet: the UPI ID and the amount, each with its request's ID.
        readonly Dictionary<string, string> wdOps = new Dictionary<string, string>(StringComparer.Ordinal);

        // ------------------------------------------------------------------ SEND COINS (not in Godot)

        /// Whether SEND COINS shows on a friend's card: the server has gifts on, with them coins or rooms with an entry fee (only coins
        /// a player added can be sent: with the money off nothing speaks of it), and this build may ask it for one.
        public bool GiftShown() => Feature("gift") && (Feature("buy") || Feature("paid")) && ServerConfig.MaySend("POST", "/v1/gift", BaseUrl());

        /// How many coins one gift can have (the server's settings: "gift_amounts").
        public List<long> GiftAmounts()
        {
            var amounts = new List<long>();
            if (Cfg.Get("gift_amounts") is List<object> all)
            {
                foreach (object n in all)
                {
                    if (IsNum(n))
                        amounts.Add(GV.Int(n));
                }
            }
            return amounts;
        }

        /// GET /v1/gift/limits: how many coins may be sent ("sendable"), what is left of the day ("left"), and why none can go now
        /// ("why", "until").
        public void GiftLimits(Action<ServerReply> done) => Request("GET", "/v1/gift/limits", null, r => done?.Invoke(r));

        /// POST /v1/gift: `amount` coins to the player `to`. As a withdrawal (Withdraw): the gift the player confirmed has its own ID
        /// ("op"), and the same one (this player, this amount) confirmed again carries the same ID until the server says that it made it:
        /// one ID makes one gift at most.
        public void Gift(string to, long amount, Action<ServerReply> done = null)
        {
            string what = to + "|" + GStr.Format("%d", amount);
            if (!giftOps.TryGetValue(what, out string op))
                giftOps[what] = op = MatchSearch.NewQ();
            Request("POST", "/v1/gift", new GDict { ["to"] = to, ["amount"] = amount, ["op"] = op }, r =>
            {
                if ((r.Ok || r.Err == "op") && giftOps.TryGetValue(what, out string now) && now == op)
                    giftOps.Remove(what);            // (made: the next one confirmed is another gift)
                if (r.Ok)
                {
                    TakeCoins(r.Data);
                    TxMs = -1;
                    AccountChanged?.Invoke();
                }
                done?.Invoke(r);
                if (!r.Ok && Unheard(r) && !SaysClosed(r.Err, r.Data))
                    FetchMe();
            });
        }

        /// The gifts confirmed and not said to be made yet: the player and the amount, each with its request's ID.
        readonly Dictionary<string, string> giftOps = new Dictionary<string, string>(StringComparer.Ordinal);

        // ------------------------------------------------------------------ TRANSACTIONS

        /// GET /v1/tx: every coin change of the account with the server's short reason, and the newest UPI orders in
        /// any state (TRANSACTIONS page). done(ok, err) once it is in; Tx (TxItems) follows, with this phone's own
        /// orders also when the server did not answer.
        public void FetchTx(Action<bool, string> done = null)
        {
            Request("GET", "/v1/tx", null, r =>
            {
                TxErr = r.Ok ? "" : (r.Err != "" ? r.Err : "net");
                if (r.Ok)
                {
                    Tx = TxItems(r.Data.Get("rows", new List<object>()), r.Data.Get("orders", new List<object>()), KeptOrders());
                    TxMs = clock.TicksMs;
                }
                else
                {
                    // (this phone's own orders still show)
                    Tx = TxItems(new List<object>(), new List<object>(), KeptOrders());
                }
                AccountChanged?.Invoke();
                done?.Invoke(r.Ok, TxErr);
            });
        }

        /// A short server text (a row's kind or ref, an order's ID, state or UTR, a UPI ID) kept to what the page
        /// shows: printable, one line, at most TX_REASON_MAX. (A row's words: TxWords.)
        public static string CleanReason(object v)
        {
            if (!(v is string text))
                return "";
            string trimmed = GStr.StripEdges(text);
            var output = new StringBuilder(trimmed.Length);
            foreach (char ch in trimmed)
                output.Append(ch < 32 || ch == 127 ? ' ' : ch);     // (a UTF-16 unit; a pair's halves are kept)
            return GStr.Left(GStr.StripEdges(output.ToString()), (int)TX_REASON_MAX);
        }

        /// A row's words (its reason) as TRANSACTIONS keeps them: CleanText's, a withdrawal's "(state)" taken off
        /// first (its chip says it; a long UPI ID must not leave "(REQUE" behind), then at most TX_WORDS_MAX, cut at a
        /// word with "…" (CutWords).
        public static string TxWords(object v, bool withdrawal)
        {
            string r = CleanText(v, TX_WORDS_MAX * 2);
            return CutWords(withdrawal ? NoWdState(r) : r, TX_WORDS_MAX);
        }

        /// A withdrawal's reason without the "(requested)", "(paid)" or "(rejected)" the server ends it with; `r` as it
        /// is when it has none.
        public static string NoWdState(string r)
        {
            r = r ?? "";
            string low = GStr.ToLower(r);
            foreach (string st in WD_STATES.Keys)
            {
                if (low.EndsWith(" (" + st + ")", StringComparison.Ordinal))
                    return GStr.StripEdges(GStr.Left(r, GStr.Length(r) - GStr.Length(st) - 3));
            }
            return r;
        }

        /// `t` in at most `most` characters: whole when it fits, else cut after the last whole word that fits, with
        /// "…" (inside a word only when no word ends in the second half; no comma or colon left before the "…").
        public static string CutWords(string t, long most)
        {
            t = t ?? "";
            if (GStr.Length(t) <= most)
                return t;
            string cut = GStr.Left(t, (int)Math.Max(most - 1, 0));
            int cutLength = GStr.Length(cut);
            if (GStr.UnicodeAt(t, cutLength) != ' ')
            {
                int sp = CodePointIndex(cut, cut.LastIndexOf(' '));
                if (sp >= cutLength / 2)
                    cut = GStr.Left(cut, sp);
            }
            return cut.TrimEnd(CUT_TRIM.ToCharArray()) + "…";
        }

        /// An order as /v1/tx sends it (a row's "order", or one of "orders"), kept to well-formed fields: {oid, inr
        /// (text), coins, state, utr, pack, created, rules}; empty when it is not one.
        public static GDict CleanTxOrder(object v)
        {
            if (!(v is GDict d))
                return new GDict();
            string oid = CleanReason(d.Get("oid"));
            if (oid == "")
                return new GDict();
            object inr = d.Get("inr");
            string st = GStr.ToLower(CleanReason(d.Get("state")));
            object coins = d.Get("coins"), created = d.Get("created");
            return new GDict
            {
                ["oid"] = oid, ["inr"] = InrText(inr), ["coins"] = GV.IsNum(coins) ? GV.Int(coins) : 0L,
                ["state"] = st != "" ? st : "pending", ["utr"] = CleanReason(d.Get("utr")), ["pack"] = CleanReason(d.Get("pack")),
                ["created"] = GV.IsNum(created) ? GV.Int(created) : 0L,
                ["rules"] = d.Get("rules") is string rules ? GStr.Left(rules, (int)RULES_MAX) : "",
            };
        }

        /// A withdrawal as /v1/tx sends it (a row's "withdrawal"): {upi, state (requested | paid | rejected), note (the
        /// operator's note, the reason of a rejection; "" none)}; empty when it is not one.
        public static GDict CleanWithdrawal(object v)
        {
            if (!(v is GDict d))
                return new GDict();
            string st = GStr.ToLower(CleanReason(d.Get("state")));
            return new GDict
            {
                ["upi"] = CleanReason(d.Get("upi")), ["state"] = WD_STATES.ContainsKey(st) ? st : "requested",
                ["note"] = CleanText(d.Get("note"), TX_NOTE_MAX),
            };
        }

        /// What TRANSACTIONS lists, newest first: each ledger row {at, d, w, kind, reason, ref, order, state,
        /// withdrawal} (d: the change of the whole balance, w: of its WINNING part, the diamonds, so d - w is the
        /// coins'; state "" for a coin change that is no order, a buy's order state; withdrawal empty or
        /// CleanWithdrawal's), then the orders with no ledger row (a payment PENDING or FAILED: no coins came; d = the
        /// pack's coins, not added), then this phone's own orders the server did not list (`local`: KeptOrders').
        public static List<object> TxItems(object rows, object orders, List<object> local = null)
        {
            var output = new List<object>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (rows is List<object> rowList)
            {
                foreach (object r in rowList)
                {
                    if (!(r is GDict e) || !(GV.IsNum(e.Get("d")) || GV.IsNum(e.Get("pd"))))
                        continue;
                    string kind = GStr.ToLower(CleanReason(e.Get("kind")));
                    GDict o = CleanTxOrder(e.Get("order"));
                    long d = GV.IsNum(e.Get("d")) ? GV.Int(e.Get("d")) : 0;
                    if (d == 0 && GV.IsNum(e.Get("pd")))
                        d = GV.Int(e.Get("pd"));      // (an older row of bought coins kept apart)
                    if (!o.IsEmpty())
                        seen.Add((string)o["oid"]);
                    string rf = CleanReason(e.Get("ref"));
                    if (kind == "buy" && rf != "")
                        seen.Add(rf);
                    // (a row of before the wallets: none)
                    long w = GV.IsNum(e.Get("w")) ? GMath.Clampi(GV.Int(e.Get("w")), unchecked(-GMath.Absi(d)), GMath.Absi(d)) : 0;
                    GDict wd = CleanWithdrawal(e.Get("withdrawal"));
                    object at = e.Get("at");
                    output.Add(new GDict
                    {
                        ["at"] = GV.IsNum(at) ? GV.Int(at) : 0L, ["d"] = d, ["w"] = w, ["kind"] = kind,
                        ["reason"] = TxWords(e.Get("reason"), !wd.IsEmpty()), ["ref"] = rf, ["order"] = o,
                        ["state"] = kind == "buy" ? "paid" : "",     // (a ledger row: the coins came)
                        ["withdrawal"] = wd,
                    });
                }
            }
            if (orders is List<object> orderList)
            {
                foreach (object v in orderList)
                {
                    GDict o = CleanTxOrder(v);
                    if (o.IsEmpty() || seen.Contains((string)o["oid"]))
                        continue;
                    seen.Add((string)o["oid"]);
                    output.Add(new GDict
                    {
                        ["at"] = o["created"], ["d"] = o["coins"], ["w"] = 0L, ["kind"] = "buy", ["reason"] = "", ["ref"] = o["oid"],
                        ["order"] = o, ["state"] = o["state"], ["pending"] = true, ["withdrawal"] = new GDict(),
                    });
                }
            }
            // (orders made here the server did not list: KeptOrders)
            foreach (object v in local ?? new List<object>())
            {
                // (KeptOrders' rows; one of other types, which Godot stops on with a script error: left out)
                if (!(v is GDict o) || !(o.Get("oid", "") is string oid) || !(o.Get("state", "pending") is string state)
                    || !(o.Get("pack", "") is string pack) || !IntOk(o.Get("at", 0L)) || !IntOk(o.Get("coins", 0L)))
                    continue;
                if (seen.Contains(oid))
                    continue;
                seen.Add(oid);
                long at = GV.Int(o.Get("at", 0L)), coins = GV.Int(o.Get("coins", 0L));
                output.Add(new GDict
                {
                    ["at"] = at, ["d"] = coins, ["w"] = 0L, ["kind"] = "buy", ["reason"] = "", ["ref"] = oid,
                    ["order"] = new GDict
                    {
                        ["oid"] = oid, ["inr"] = InrText(o.Get("inr", "")), ["coins"] = coins, ["state"] = state, ["utr"] = "",
                        ["pack"] = pack, ["created"] = at,
                    },
                    ["state"] = state, ["pending"] = state != "paid", ["withdrawal"] = new GDict(),
                });
            }
            NewestFirst(output);
            return output;
        }

        /// The items a filter chip shows ("all", "added": buys and the bonuses that added coins, "matches": fees,
        /// prizes and refunds, "withdrawals": every row of a withdrawal); an unknown filter: all of them.
        public static List<object> TxFilter(List<object> items, string filter)
        {
            IReadOnlyList<string> kinds = TX_FILTERS.TryGetValue(filter ?? "", out IReadOnlyList<string> k) ? k : new string[0];
            if (kinds.Count == 0)
                return new List<object>(items);
            bool allWd = filter == "withdrawals";
            bool added = filter == "added";
            var output = new List<object>();
            foreach (object v in items)
            {
                if (!(v is GDict e))
                    continue;
                string kind = e.Get("kind", "") as string ?? "";
                if (added && Has(TX_ADDED_ONLY, kind) && Whole(e.Get("d", 0L)) <= 0)
                    continue;                        // (a bonus taken back: under ALL only)
                if (Has(kinds, kind) || (allWd && e.Get("withdrawal") is GDict w && !w.IsEmpty()))
                    output.Add(e);
            }
            return output;
        }

        /// A row's two parts: [coins (the DEPOSIT wallet's change), diamonds (the WINNING wallet's)].
        public static List<object> TxParts(GDict e)
        {
            long d = Whole(e.Get("d", 0L));
            long w = Whole(e.Get("w", 0L));
            return new List<object> { unchecked(d - w), w };
        }

        /// A buy's status pill: PAID, PENDING, FAILED (a payment refused) or EXPIRED (its QR ran out unpaid).
        public static string TxStatus(string state)
        {
            switch (state)
            {
                case "paid":
                    return "PAID";
                case "expired":
                    return "EXPIRED";
                case "failed":
                case "cancelled":
                case "refused":
                    return "FAILED";
            }
            return "PENDING";
        }

        /// A row's words: the server's reason in caps (a withdrawal's without its "(state)": the row's chip says it),
        /// else the kind's (LEDGER_WORDS).
        public static string TxReason(GDict e)
        {
            string r = e.Get("reason", "") as string ?? "";
            if (e.Get("withdrawal") is GDict w && !w.IsEmpty())
                r = NoWdState(r);
            if (r != "")
                return GStr.ToUpper(r);
            string kind = e.Get("kind", "") as string ?? "";
            if (kind == "buy")
                return "ADD COINS (UPI)";
            return LedgerWord(kind);
        }

        // ------------------------------------------------------------------ helpers (not in Godot)

        /// The code point index of a UTF-16 index (-1 stays -1): find() and rfind() count code points.
        static int CodePointIndex(string s, int utf16Index) => utf16Index < 0 ? -1 : GStr.Length(s.Substring(0, utf16Index));

        /// sort_custom(func(a, b): return int(a.at) > int(b.at)): newest first, by Godot's own sort (GV.SortCustom: an
        /// insertion sort up to 16 items, an introsort past them, which leaves items of one time in an order of its
        /// own: /v1/tx's "bonus" and "start" rows of the account's creation share one time, and its unpaid orders
        /// make a page long; shop.json's tx_items pins Godot's order).
        static void NewestFirst(List<object> items) => GV.SortCustom(items, NewerFirst);

        static readonly Func<object, object, bool> NewerFirst = (a, b) => GV.Int(((GDict)a)["at"]) > GV.Int(((GDict)b)["at"]);
    }
}
