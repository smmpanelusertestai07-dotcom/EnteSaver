using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/server_unit.gd's functions of the account's own data (STEP 2a: fetch_me, the ledger, the welcome bonus,
    /// the recovery code, RESTORE COINS, forget): _recovery, _wallets, _forget_queue, _bonus, _bonus_back,
    /// _restore_unknown, _paid_room, on ServerUnitTests.Queue.cs's fixture, with their checks of STEP 2b's functions
    /// (_wallets' withdrawals and payment, _forget_queue's kept order) and STEP 2d's (_wallets' entry fee, START,
    /// prize and fee back; _paid_room's join and /leave). Their checks of a later step's functions come with that
    /// step (Tools/ported_from/server.txt names each): _bonus_back's LobbyCoins texts (STEP 4).
    /// </summary>
    public partial class ServerUnitTests
    {
        /// `d` with `key` set to `v` (Godot's d.merged({key: v}, true)).
        static GDict With(GDict d, string key, object v)
        {
            GDict copy = d.Duplicate(true);
            copy[key] = v;
            return copy;
        }

        static string Reply(string what, ServerReply r) => what + " " + (r.Ok ? "ok " : "no ") + r.Err;

        /// _recovery: the recovery code kept for its own account only, dropped by I SAVED IT and by DELETE MY DATA,
        /// never sent; RESTORE COINS sends only the code typed, then both wallets are read; a typed code cleaned.
        [Test]
        public void Recovery()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            string path = RECOVERY_TEST;
            api.DropRecovery(path);
            Assert.That(api.KeptRecovery("id1", path), Is.EqualTo(""), "server: no recovery code kept at first");
            Assert.That(api.KeepRecovery(CODE, "id1", path) && api.KeptRecovery("id1", path) == CODE
                && api.KeptRecovery("id2", path) == "" && api.KeptRecovery("", path) == "", Is.True,
                "server: the recovery code is kept for its own account only");
            api.DropRecovery(path);
            Assert.That(api.KeptRecovery("id1", path) == "" && !files.Exists(path) && !files.Exists(path + ".bak"), Is.True,
                "server: I SAVED IT drops it from this phone");
            // hello keeps it; no request ever carries it; forget drops it
            http.Answer(200, Dict("ok", true, "coins", 200L, "fresh", true, "recovery", CODE, "daily", 0L, "now", 1L));
            http.Answer(200, Dict("ok", true, "coins", 200L, "ledger", List()));
            http.Answer(200, Dict("ok", true, "coins", 200L));
            http.Answer(200, Dict("ok", true, "coins", 200L, "ledger", List()));
            http.Answer(200, Dict("ok", true, "coins", 200L));
            http.Answer(200, Dict("ok", true, "coins", 200L, "win_coins", 0L, "ledger", List()));
            api.Hello();
            api.PollLobby();
            api.FetchMe();
            api.Recover("WXYZ-WXYZ-WXYZ");
            bool leaked = false;
            foreach (HttpReq r in http.Sent)
            {
                if ((r.Url ?? "").Contains("ABCD") || (r.Body ?? "").Contains(CODE) || string.Join(" ", r.Headers ?? new string[0]).Contains(CODE))
                    leaked = true;
            }
            var paths = http.Sent.ConvertAll(PathOf);
            Assert.That(api.KeptRecovery(cloud.MyId, path) == CODE && http.Sent.Count == 6 && !leaked, Is.True,
                "server: the kept recovery code is never sent (" + string.Join(", ", paths) + ")");
            Assert.That(paths.Count == 6 && paths[4] == "/v1/recover" && http.Sent[4].Body.Contains("WXYZ-WXYZ-WXYZ") && paths[5] == "/v1/me", Is.True,
                "server: RESTORE COINS sends only the code typed; both wallets read after it");
            api.Forget();
            Assert.That(api.KeptRecovery(cloud.MyId, path) == "" && api.Coins == -1 && api.Paid.IsEmpty() && api.Invites.Count == 0, Is.True,
                "server: DELETE MY DATA forgets the coins shown and the recovery code");
            Assert.That(ServerApi.CleanCode("abcd efgh-jklm") == CODE && ServerApi.CleanCode("ABCD-EFGH-JKL") == "" && ServerApi.CleanCode("") == "", Is.True,
                "server: a typed recovery code is taken in any case, with any spaces and dashes");
            Assert.That(ServerApi.CleanCode("ABCD-EFGH-JKL1") == "" && ServerApi.CleanCode("ABCD-EFGH-JKLO") == "" && ServerApi.CleanCode("ABCD_EFGH_JKLM") == "", Is.True,
                "server: a recovery code has the server's letters only (no digits, no I or O)");
        }

        /// The rupees of coins this account bought ("bought": /v1/me, /v1/lobby, /v1/hello, /v1/recover, /v1/withdraw and a paid
        /// order's answer), -1 until an answer says it; an answer without it changes nothing. Not in Godot (gap_money.txt THE
        /// MINIMUM BEFORE A WITHDRAWAL).
        [Test]
        public void TheRupeesBoughtFollowTheServer()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            Assert.That(api.Bought, Is.EqualTo(-1), "not known yet");
            int told = 0;
            api.CoinsChanged += _ => told++;
            http.Answer(200, Dict("ok", true, "coins", 50L, "win_coins", 0L, "bought", 0L, "ledger", List()));
            api.FetchMe();
            Assert.That(api.Bought, Is.EqualTo(0));
            told = 0;
            http.Answer(200, Dict("ok", true, "coins", 50L, "win_coins", 0L, "bought", 10L, "ledger", List()));
            api.FetchMe();
            Assert.That(api.Bought, Is.EqualTo(10));
            Assert.That(told, Is.EqualTo(1), "the pages hear of it, the coins the same");
            foreach (object odd in new object[] { null, "20", -5L })
            {
                http.Answer(200, Dict("ok", true, "coins", 50L, "win_coins", 0L, "bought", odd, "ledger", List()));
                api.FetchMe();
                Assert.That(api.Bought, Is.EqualTo(10), "not a number of rupees: as it was (" + odd + ")");
            }
            api.Forget();
            Assert.That(api.Bought, Is.EqualTo(-1), "DELETE MY DATA: the next account's total is not known yet");
        }

        /// _wallets: THE TWO WALLETS: what each answer says of the balance and its WINNING part (the diamonds): hello,
        /// the lobby's poll, /v1/me, an old server's answers, an entry fee (a join, then START), a prize, a fee back, a
        /// withdrawal refused and made, a payment, DELETE MY DATA.
        [Test]
        public void Wallets()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.OrderPath = ORDER_TEST;
            int changes = 0;
            api.CoinsChanged += _ => changes++;
            Assert.That(api.Coins == -1 && !api.WalletsKnown() && api.WalletText(api.WinCoins) == "--" && api.WalletText(api.DepositCoins) == "--", Is.True,
                "wallets: nothing known at first: both read \"--\"");
            http.Answer(200, Dict("ok", true, "coins", 120L, "fresh", false, "recovery", "", "daily", 0L));
            api.Hello();
            Assert.That(api.Coins == 120 && !api.WalletsKnown() && api.WalletText(api.DepositCoins) == "--", Is.True,
                "wallets: hello says the balance only: the wallets wait for the lobby's poll (never a wrong split)");
            http.Answer(200, Dict("ok", true, "coins", 120L, "win_coins", 45L, "active", "", "invites", List(), "now", 5L));
            api.PollLobby();
            Assert.That(api.WalletsKnown() && api.WinCoins == 45 && api.DepositCoins == 75 && api.WalletText(api.WinCoins) == "45"
                && api.WalletText(api.DepositCoins) == "75" && api.TotalCoins() == 120, Is.True, "wallets: /v1/lobby: 45 diamonds (WINNING) and 75 coins (DEPOSIT) of 120");
            int n = changes;
            http.Answer(200, Dict("ok", true, "coins", 120L, "win_coins", 60L, "ledger", List()));
            api.FetchMe();
            Assert.That(changes == n + 1 && api.WinCoins == 60 && api.DepositCoins == 60, Is.True, "wallets: /v1/me: only the split moved: coins_changed all the same");
            http.Answer(200, Dict("ok", true, "coins", 50L, "win_coins", 80L, "ledger", List()));
            api.FetchMe();
            Assert.That(api.Coins == 50 && api.WinCoins == 50 && api.DepositCoins == 0, Is.True, "wallets: WINNING never above the balance, DEPOSIT never negative");
            http.Answer(200, Dict("ok", true, "coins", 90L, "active", "", "invites", List(), "now", 6L));
            api.PollLobby();
            Assert.That(api.Coins == 90 && api.WinCoins == 0 && api.DepositCoins == 90 && api.WalletsKnown() && api.WalletText(api.WinCoins) == "0", Is.True,
                "wallets: an old server's answer (no win_coins): winning 0, no \"--\"");
            // an entry fee takes the deposit first: the WINNING part only drops down to the balance
            http.Answer(200, Dict("ok", true, "coins", 100L, "win_coins", 30L, "ledger", List()));
            http.Answer(200, Dict("ok", true, "coins", 50L));
            api.FetchMe();
            api.JoinChallenge(Dict("tid", "j1", "fee", 50L, "code", "121212", "host", "h", "size", 1L));
            Assert.That(api.Coins == 50 && api.WinCoins == 30 && api.DepositCoins == 20 && api.WalletsKnown(), Is.True,
                "wallets: a fee of 50 from 70 coins and 30 diamonds: the coins pay it");
            api.Paid = Dict("tid", "j1", "role", "host", "fee", 40L, "code", "1", "size", 1L, "started", false);
            http.Answer(200, Dict("ok", true, "coins", 10L));
            api.StartChallenge(List(Dict("id", "a", "team", 0L), Dict("id", "b", "team", 1L)));
            Assert.That(api.Coins == 10 && api.WinCoins == 10 && api.DepositCoins == 0, Is.True, "wallets: a fee of 40 from 20 coins and 30 diamonds: 20 coins, then 20 diamonds");
            http.Answer(200, Dict("ok", true, "settled", true, "outcome", Dict("win_team", 0L, "prize_each", 80L, "winners", List(cloud.MyId, "q")), "coins", 90L));
            ItsRoomsMatch(api);
            api.ReportResult(0, false, _ => { });
            Assert.That(api.Coins == 90 && api.WinCoins == 90 && api.DepositCoins == 0, Is.True, "wallets: a prize goes to the diamonds (WINNING)");
            api.Paid = Dict("tid", "j2", "role", "player", "fee", 20L, "code", "2", "size", 1L, "started", false);
            api.PollT = 50.0;
            http.Answer(200, Dict("ok", true, "coins", 110L));
            api.DropPaid();
            Assert.That(api.Coins == 110 && api.WinCoins == 90 && api.DepositCoins == 20 && api.PollT <= 1.0, Is.True,
                "wallets: a fee back: counted as coins at once, the lobby's poll soon says both exactly");
            http.Answer(402, Dict("ok", false, "err", "win"));
            var wd = new List<string>();
            api.Withdraw("name@bank", 100, r => wd.Add((r.Ok ? "ok " : "no ") + r.Err));
            Assert.That(string.Join(", ", wd) == "no win" && api.Coins == 110 && ServerApi.WithdrawErr("win").Contains("ONLY DIAMONDS CAN BE WITHDRAWN")
                && ServerApi.WithdrawErr("coins").StartsWith("NOT ENOUGH DIAMONDS", System.StringComparison.Ordinal), Is.True,
                "wallets: 402 win: only diamonds are withdrawn, never coins");
            http.Answer(402, Dict("ok", false, "err", "buy", "need", 10L, "bought", 0L));
            var wb = new List<string>();
            api.Withdraw("name@bank", 100, r => wb.Add((r.Ok ? "ok " : "no ") + r.Err + " " + ServerApi.WithdrawErr(r.Err, r.Data)));
            Assert.That(string.Join(", ", wb) == "no buy BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW" && api.Coins == 110 && api.WinCoins == 90, Is.True,
                "wallets: 402 buy {need, bought} (no coins bought yet): both wallets stay; WITHDRAW says what to buy first");
            http.Answer(200, Dict("ok", true, "coins", 120L, "win_coins", 100L, "ledger", List()));
            http.Answer(200, Dict("ok", true, "wid", "W9", "amount", 100L, "state", "requested", "note", "", "coins", 20L, "win_coins", 0L));
            api.FetchMe();
            api.TxMs = 5;
            api.Withdraw("name@bank", 100, r => wd.Add((r.Ok ? "ok " : "no ") + GV.Str(r.Data.Get("wid", "")) + " " + r.Err));
            Assert.That(wd.Count == 2 && wd[1] == "ok W9 " && api.Coins == 20 && api.WinCoins == 0 && api.DepositCoins == 20 && api.TxMs == -1, Is.True,
                "wallets: a withdrawal takes 100 diamonds; TRANSACTIONS reads again");
            http.Answer(200, Dict("ok", true, "oid", OID, "state", "paid", "coins", 100L, "paid_coins", 0L, "balance", 120L, "win_coins", 0L));
            http.Answer(200, Dict("ok", true, "coins", 120L, "win_coins", 0L, "ledger", List()));
            api.BuyState(OID, (ok, s, e) => { });
            Assert.That(api.Coins == 120 && api.DepositCoins == 120 && api.WinCoins == 0, Is.True, "wallets: a payment: the coins it brought are DEPOSIT");
            api.Forget();
            Assert.That(!api.WalletsKnown() && api.WalletText(api.DepositCoins) == "--", Is.True, "wallets: DELETE MY DATA: \"--\" until the new account's answer");
            api.DropOrder();
        }

        /// _forget_queue: DELETE MY DATA with calls waiting behind one in flight: the account's are answered "net" and
        /// never sent, so what waits on them lets go (hello asked again, CHECK LAST PAYMENT again); the settings' call
        /// (unsigned: no account's) stays queued and is sent, so the settings keep coming.
        [Test]
        public void ForgetQueue()
        {
            Golden.NeedMath();                       // (the settings' answer: clean_cfg)
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(false, true);
            api.OrderPath = ORDER_TEST;
            api.KeepOrder(Dict("oid", OID, "coins", 100L, "inr", "100.00", "pack", "p100"));
            var got = new List<string>();
            api.Busy = true;                         // (one call in flight: these wait behind it)
            api.FetchConfig(r => got.Add("cfg " + (r.Ok ? "ok" : "no")));
            api.Hello();
            api.CheckOrders(n => got.Add("orders " + n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            api.Request("GET", "/v1/me", null, r => got.Add(Reply("me", r)));
            int waiting = api.Queued;
            api.Forget();
            Assert.That(waiting == 4 && got.Count == 2 && got[0] == "orders 0" && got[1] == "me no net" && !api.HelloWait && !api.Checking
                && api.CfgWait && api.Queued == 1 && http.Sent.Count == 0, Is.True,
                "server: DELETE MY DATA with calls waiting: the account's answered \"net\", never sent; hello and CHECK LAST PAYMENT let go ("
                + string.Join(", ", got) + ")");
            http.Answer(200, Dict("ok", true, "v", 2L, "cfg", Dict("fees", List(25L, 50L))));
            api.Busy = false;
            api.Pump();
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]) == ServerApi.STATUS_PATH && !api.CfgWait && got[got.Count - 1] == "cfg ok"
                && Same(api.Fees(), List(25L, 50L)), Is.True, "server: ... the settings' call kept and sent: the settings keep coming");
            http.Answer(200, Dict("ok", true, "coins", 0L, "fresh", false, "recovery", "", "daily", 0L));
            api.Hello();
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[1]) == ServerApi.HELLO_PATH && api.HelloOk, Is.True, "server: ... and hello is asked again");
        }

        /// _bonus: THE WELCOME BONUS: a new account's "bonus" row, shown once.
        [Test]
        public void Bonus()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            string path = BONUS_TEST;
            api.DropRecovery(path);
            long now = clock.UnixMs;
            List<object> ledger = List(Dict("d", 5L, "kind", "daily", "ref", "", "at", now - 1000, "bal", 15L),
                Dict("d", 10L, "kind", "bonus", "ref", "", "at", now - 5000, "bal", 10L));
            Assert.That(Same(ServerApi.BonusRow(ServerApi.CleanLedger(ledger)), Dict("d", 10L, "at", now - 5000)) && ServerApi.BonusRow(List()).IsEmpty()
                && ServerApi.BonusRow(List(Dict("d", 0L, "kind", "bonus", "at", 1L))).IsEmpty(), Is.True, "bonus: the ledger's welcome bonus row");
            int ready = 0;
            api.BonusReady += () => ready++;
            GDict me = Dict("ok", true, "coins", 15L, "win_coins", 0L, "ledger", ledger, "now", now);
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 1 && GV.Int(api.BonusDue.Get("d", 0L)) == 10, Is.True, "bonus: a welcome bonus not shown yet: due (bonus_ready)");
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready, Is.EqualTo(1), "bonus: said once while due");
            api.BonusShown();
            Assert.That(api.BonusDue.IsEmpty() && api.BonusSeen(cloud.MyId, now - 5000, path), Is.True, "bonus: shown: kept on this phone");
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 1 && api.BonusDue.IsEmpty(), Is.True, "bonus: never again for this account");
            Assert.That(api.BonusSeen(new string('z', 32), now - 5000, path), Is.False, "bonus: another account's is not seen");
            api.DropRecovery(path);
            http.Answer(200, With(me, "ledger", List(Dict("d", 10L, "kind", "bonus", "ref", "", "at", now - ServerApi.BONUS_SHOW_MS - 60000, "bal", 10L))));
            api.FetchMe();
            Assert.That(ready == 1 && api.BonusDue.IsEmpty(), Is.True, "bonus: an old one (an account of before, the game installed again later): not shown");
            http.Answer(200, Dict("ok", true, "coins", 10L, "fresh", true, "recovery", "", "daily", 0L, "now", now));
            http.Answer(200, me);
            api.Hello();
            Assert.That(ready == 2 && GV.Int(api.BonusDue.Get("d", 0L)) == 10, Is.True, "bonus: a new account's first hello: its ledger read, the bonus due");
            api.Forget();
            Assert.That(api.BonusDue.IsEmpty(), Is.True, "bonus: DELETE MY DATA forgets it");
            api.DropRecovery(path);
        }

        /// _bonus_back: ONE WELCOME BONUS PER PLAYER: RESTORE COINS from an old phone that had its own welcome bonus
        /// gives this account's back (recover's bonus_back; a "bonus" row with d < 0 in the ledger): the lobby never
        /// says WELCOME BONUS for coins that went back. (Its COINS RESTORED and WELCOME BONUS texts: LobbyCoins, STEP 4.)
        [Test]
        public void BonusBack()
        {
            Golden.NeedMath();                       // (recover's answer: bonus_back_of -> clean_int)
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            string path = BONUS_TEST;
            api.DropRecovery(path);
            long now = clock.UnixMs;
            string oldId = new string('0', 32);
            GDict given = Dict("d", 10L, "kind", "bonus", "ref", "", "at", now - 60000, "bal", 10L);
            GDict moved = Dict("d", 10L, "kind", "recover_in", "ref", oldId, "at", now - 1000, "bal", 20L);
            GDict back = Dict("d", -10L, "kind", "bonus", "ref", oldId, "at", now - 1000, "bal", 10L);
            // the ledger's word on it: the newest "bonus" row, or "bonus" rows that add up to 0 or less
            Assert.That(ServerApi.BonusWentBack(List(back, moved, given)) && ServerApi.BonusRow(List(back, moved, given)).IsEmpty()
                && !ServerApi.BonusWentBack(List(given)) && Same(ServerApi.BonusRow(List(given)), Dict("d", 10L, "at", now - 60000))
                && !ServerApi.BonusWentBack(List()) && !ServerApi.BonusWentBack(List(moved)), Is.True,
                "bonus back: a take-back row (d < 0) after the welcome bonus: it went back, no bonus row to show");
            GDict half = Dict("d", -5L, "kind", "bonus", "ref", oldId, "at", now - 1000, "bal", 30L);
            GDict gift = Dict("d", -5L, "kind", "gift", "ref", oldId, "at", now - 30000, "bal", 5L);
            Assert.That(ServerApi.BonusWentBack(List(half, moved, gift, given)) && ServerApi.BonusRow(List(half, moved, gift, given)).IsEmpty(), Is.True,
                "bonus back: part of it taken back (the rest was spent): it went back all the same");
            Assert.That(ServerApi.BonusWentBack(List(With(given, "d", 10L), Dict("d", -20L, "kind", "bonus", "at", 1L)))
                && ServerApi.BonusWentBack(List(Dict("d", -10L, "kind", "bonus", "at", 5L))), Is.True,
                "bonus back: bonus rows that add up to 0 or less (or a take-back alone, its bonus past the newest 20 rows)");
            GDict renewed = Dict("d", 10L, "kind", "bonus", "ref", "", "at", now - 500, "bal", 10L);
            Assert.That(!ServerApi.BonusWentBack(List(renewed, back, moved, given)) && Same(ServerApi.BonusRow(List(renewed, back, moved, given)), Dict("d", 10L, "at", now - 500)), Is.True,
                "bonus back: a newer bonus after an older take-back (an admin DELETE's new account, same id): that one is shown");
            Assert.That(ServerApi.BonusBackOf(Dict("bonus_back", 10L)) == 10 && ServerApi.BonusBackOf(Dict("bonus_back", 5.0)) == 5 && ServerApi.BonusBackOf(Dict()) == 0
                && ServerApi.BonusBackOf(Dict("bonus_back", "10")) == 0 && ServerApi.BonusBackOf(Dict("bonus_back", -10L)) == 0 && ServerApi.BonusBackOf(Dict("bonus_back", 2.5)) == 0, Is.True,
                "bonus back: recover's bonus_back read (none, or not a whole number: 0)");
            // the reviewer's case: a bonus due, not said yet (the COINS page over the lobby), then RESTORE COINS gives
            // it back: never shown, and kept as shown even before the ledger is read again
            int ready = 0;
            api.BonusReady += () => ready++;
            GDict me = Dict("ok", true, "coins", 10L, "win_coins", 0L, "ledger", List(given), "now", now);
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 1 && GV.Int(api.BonusDue.Get("d", 0L)) == 10, Is.True, "bonus back: a new account's bonus due (not said yet)");
            http.Answer(200, Dict("ok", true, "coins", 10L, "win_coins", 0L, "bonus_back", 10L, "now", now));    // (/v1/me after it: no answer)
            api.Recover("WXYZ-WXYZ-WXYZ");
            Assert.That(api.BonusDue.IsEmpty() && api.BonusSeen(cloud.MyId, now - 60000, path) && api.Coins == 10, Is.True,
                "bonus back: RESTORE COINS gave it back: the waiting WELCOME BONUS dropped and kept as shown");
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 1 && api.BonusDue.IsEmpty(), Is.True, "bonus back: ... never due again, even from a ledger of before the restore");
            api.DropRecovery(path);
            // the same bonus waiting when the ledger brings the take-back (the restore's own answer missed)
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(ready == 2 && !api.BonusDue.IsEmpty(), Is.True, "bonus back: (due again on a phone that never kept it)");
            http.Answer(200, With(me, "ledger", List(back, moved, given)));
            api.FetchMe();
            Assert.That(ready == 2 && api.BonusDue.IsEmpty() && api.BonusSeen(cloud.MyId, now - 60000, path), Is.True,
                "bonus back: the ledger's take-back drops the waiting WELCOME BONUS, kept as shown");
            api.DropRecovery(path);
            http.Answer(200, With(me, "ledger", List(back, moved, given)));
            api.FetchMe();
            Assert.That(ready == 2 && api.BonusDue.IsEmpty(), Is.True, "bonus back: a ledger with the take-back never makes it due (nothing kept here)");
            // a restore that gave nothing back (the old phone never had a bonus): the bonus stays, and is said
            http.Answer(200, me);
            api.FetchMe();
            http.Answer(200, Dict("ok", true, "coins", 30L, "win_coins", 5L, "bonus_back", 0L, "now", now));
            api.Recover("WXYZ-WXYZ-WXYZ");
            Assert.That(ready == 3 && GV.Int(api.BonusDue.Get("d", 0L)) == 10 && !api.BonusSeen(cloud.MyId, now - 60000, path), Is.True,
                "bonus back: a restore with nothing given back keeps the WELCOME BONUS due");
            api.DropRecovery(path);
        }

        /// _restore_unknown: RESTORE COINS whose answer is slow or never comes: no WELCOME BONUS while its outcome is
        /// not known (restore_pending), COINS RESTORED kept for whoever says it (restored, take_restored), the ledger
        /// read after a lost answer says what the server did (restore_row); none there RESTORE_SETTLE_MS after it was
        /// sent: not done; a refusal holds nothing; DELETE MY DATA with one waiting leaves nothing behind.
        [Test]
        public void RestoreUnknown()
        {
            Golden.NeedMath();                       // (recover's answer: bonus_back_of -> clean_int)
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true);
            string path = BONUS_TEST;
            api.DropRecovery(path);
            long now = clock.UnixMs;
            string oldId = new string('0', 32);
            GDict given = Dict("d", 10L, "kind", "bonus", "ref", "", "at", now - 60000, "bal", 10L);
            GDict me = Dict("ok", true, "coins", 10L, "win_coins", 0L, "ledger", List(given), "now", now);
            // the ledger's word on a restore since a time: its "recover_in" row, the take-back the same batch wrote
            GDict moved = Dict("d", 10L, "kind", "recover_in", "ref", oldId, "at", now + 5, "bal", 20L);
            GDict back = Dict("d", -10L, "kind", "bonus", "ref", oldId, "at", now + 5, "bal", 10L);
            GDict other = Dict("d", -10L, "kind", "bonus", "ref", new string('1', 32), "at", now + 5, "bal", 10L);
            Assert.That(Same(ServerApi.RestoreRow(List(back, moved, given), now), Dict("at", now + 5, "ref", oldId, "bonus_back", 10L))
                && Same(ServerApi.RestoreRow(List(moved, given), now), Dict("at", now + 5, "ref", oldId, "bonus_back", 0L))
                && GV.Int(ServerApi.RestoreRow(List(other, moved), now).Get("bonus_back", -1L)) == 0
                && ServerApi.RestoreRow(List(back, moved, given), now + 6).IsEmpty() && ServerApi.RestoreRow(List(given), 0).IsEmpty()
                && ServerApi.RestoreRow(List(), 0).IsEmpty(), Is.True,
                "restore unknown: the ledger's restore since a time (recover_in), with the bonus it gave back (same old account, same time)");
            shown = false;                           // (Process: no hello, no poll, until the poll's own case)
            int ready = 0;                           // (how often COINS RESTORED was to say ..
            bool neverWithBonus = true;              // .. and never with a WELCOME BONUS still due)
            api.RestoredReady += () =>
            {
                ready++;
                neverWithBonus = neverWithBonus && api.BonusDue.IsEmpty();
            };
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(!api.BonusDue.IsEmpty() && !api.RestorePending() && api.Restored.IsEmpty(), Is.True, "restore unknown: (a WELCOME BONUS due, no restore out)");
            // a slow answer: RESTORING... for a while (the player may back out meanwhile)
            http.Hold = true;
            api.Recover("WXYZ-WXYZ-WXYZ");
            Assert.That(api.RestorePending() && !api.BonusDue.IsEmpty() && api.Restored.IsEmpty() && ready == 0, Is.True,
                "restore unknown: RESTORE sent, its answer slow: not known yet, no WELCOME BONUS meanwhile (restore_pending)");
            http.Answer(200, Dict("ok", true, "coins", 10L, "win_coins", 0L, "bonus_back", 10L, "now", now));
            http.Answer(200, With(me, "ledger", List(back, moved, given)));
            http.Release();
            Assert.That(!api.RestorePending() && api.BonusDue.IsEmpty() && Same(api.Restored, Dict("coins", 10L, "bonus_back", 10L)) && ready == 1 && neverWithBonus, Is.True,
                "restore unknown: the slow answer (bonus_back 10): the WELCOME BONUS dropped, COINS RESTORED kept for whoever says it (restored_ready)");
            Assert.That(Same(api.TakeRestored(), Dict("coins", 10L, "bonus_back", 10L)) && api.TakeRestored().IsEmpty() && api.Restored.IsEmpty(), Is.True,
                "restore unknown: COINS RESTORED handed over once (take_restored)");
            // no answer at all (the time out), the server did it: the ledger read at once says so
            api.DropRecovery(path);
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(!api.BonusDue.IsEmpty(), Is.True, "restore unknown: (the WELCOME BONUS due again, on a phone that never kept it)");
            http.Answers.Clear();
            api.Recover("WXYZ-WXYZ-WXYZ");
            Assert.That(api.RestorePending() && !api.BonusDue.IsEmpty() && api.Restored.IsEmpty(), Is.True,
                "restore unknown: no answer at all: still not known, no WELCOME BONUS (the server may have taken it back)");
            long later = clock.UnixMs + 1000;        // (the server's rows: after the phone sent it)
            int n = http.Sent.Count;
            http.Answer(200, With(me, "ledger", List(With(back, "at", later), With(moved, "at", later), given)));
            api.Process(0.0);
            Assert.That(http.Sent.Count == n + 1 && PathOf(http.Sent[http.Sent.Count - 1]) == "/v1/me" && !api.RestorePending() && api.BonusDue.IsEmpty()
                && Same(api.Restored, Dict("coins", 10L, "bonus_back", 10L)) && ready == 2 && neverWithBonus, Is.True,
                "restore unknown: the ledger read after it shows the restore: COINS RESTORED with the bonus that went back, no WELCOME BONUS (dropped first)");
            api.TakeRestored();
            // no answer, and the server never did it: too soon to tell at once; RESTORE_SETTLE_MS later, not done
            api.DropRecovery(path);
            http.Answer(200, me);
            api.FetchMe();
            http.Answers.Clear();
            api.Recover("WXYZ-WXYZ-WXYZ");
            http.Answer(200, me);
            api.Process(0.0);
            Assert.That(api.RestorePending() && !api.BonusDue.IsEmpty() && api.Restored.IsEmpty(), Is.True,
                "restore unknown: a ledger asked at once without it: too soon to tell (the server may do it yet), still no WELCOME BONUS");
            api.Unsure["ms"] = GV.Int(api.Unsure["ms"]) - ServerApi.RESTORE_SETTLE_MS;     // (that long after it was sent)
            api.HelloOk = true;
            shown = true;
            n = http.Sent.Count;
            http.Answer(200, Dict("ok", true, "coins", 10L, "win_coins", 0L, "active", "", "invites", List(), "now", now));
            http.Answer(200, me);
            api.Process(ServerApi.POLL_S + 1.0);
            shown = false;
            Assert.That(http.Sent.Count == n + 2 && PathOf(http.Sent[http.Sent.Count - 1]) == "/v1/me" && !api.RestorePending() && !api.BonusDue.IsEmpty()
                && api.Restored.IsEmpty() && ready == 2, Is.True,
                "restore unknown: the poll's ledger, still without it, that long after: never done; the WELCOME BONUS is the player's again");
            // a refusal: the server's word that nothing moved
            http.Answer(404, Dict("ok", false, "err", "code"));
            n = http.Sent.Count;
            api.Recover("WXYZ-WXYZ-WXYZ");
            api.Process(0.0);
            Assert.That(!api.RestorePending() && !api.BonusDue.IsEmpty() && api.Restored.IsEmpty() && http.Sent.Count == n + 1, Is.True,
                "restore unknown: refused (CODE NOT FOUND): nothing held, no ledger asked for it");
            // no answer, then again with the same code: CODE NOT FOUND, as the first one used it: COINS RESTORED
            http.Answers.Clear();
            api.Recover("WXYZ-WXYZ-WXYZ");
            later = clock.UnixMs + 1000;
            http.Answer(404, Dict("ok", false, "err", "code"));
            http.Answer(200, With(me, "ledger", List(With(back, "at", later), With(moved, "at", later), given)));
            api.Recover("WXYZ-WXYZ-WXYZ");
            api.Process(0.0);
            Assert.That(!api.RestorePending() && api.BonusDue.IsEmpty() && Same(api.Restored, Dict("coins", 10L, "bonus_back", 10L)), Is.True,
                "restore unknown: no answer, then CODE NOT FOUND again (the first one used it): the ledger says the first was done, COINS RESTORED");
            api.TakeRestored();
            // two with no answer in a row: the server has until RESTORE_SETTLE_MS after the latest, not the first
            api.DropRecovery(path);
            http.Answer(200, me);
            api.FetchMe();
            http.Answers.Clear();
            api.Recover("WXYZ-WXYZ-WXYZ");
            api.Unsure["ms"] = GV.Int(api.Unsure["ms"]) - ServerApi.RESTORE_SETTLE_MS;     // (the first sent that long ago)
            api.Recover("WXYZ-WXYZ-WXYZ");
            http.Answer(200, me);
            api.Process(0.0);
            Assert.That(api.RestorePending() && !api.BonusDue.IsEmpty() && api.Restored.IsEmpty(), Is.True,
                "restore unknown: a second one with no answer: a ledger asked at once is too soon for it (the first one's time does not count)");
            api.Unsure["ms"] = GV.Int(api.Unsure["ms"]) - ServerApi.RESTORE_SETTLE_MS;     // (the second sent that long ago too)
            http.Answer(200, me);
            api.FetchMe();
            Assert.That(!api.RestorePending() && !api.BonusDue.IsEmpty() && api.Restored.IsEmpty(), Is.True,
                "restore unknown: ... and a ledger that long after the second, without either: neither was done, the WELCOME BONUS is the player's");
            // DELETE MY DATA with a RESTORE waiting behind a call out: never sent, nothing left behind
            http.Hold = true;
            api.FetchMe();
            api.Recover("WXYZ-WXYZ-WXYZ");
            n = http.Sent.Count;
            api.Forget();
            api.Process(0.0);
            Assert.That(!api.RestorePending() && api.Restored.IsEmpty() && http.Sent.Count == n, Is.True,
                "restore unknown: DELETE MY DATA with a RESTORE waiting: never sent, nothing held, no ledger asked");
            http.Answer(200, me);
            http.Release();
            api.DropRecovery(path);
        }

        /// _paid_room: RESTORE COINS waits while this account is in a paid room: one the server says it is in (active:
        /// also after the app was started again; paid_changed when that changes, not for the same answer again) or one
        /// this phone joined (in it at once; out of it once its /leave is answered, while an unanswered /leave or
        /// another room's leaves the server's word standing); DELETE MY DATA forgets it.
        [Test]
        public void PaidRoom()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            int changed = 0;
            api.PaidChanged += () => changed++;
            Assert.That(!api.InPaidRoom() && api.ActiveTid == "", Is.True, "paid room: none at first");
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L, "active", "t5", "invites", List(), "now", 1L));
            api.PollLobby();
            Assert.That(api.InPaidRoom() && api.ActiveTid == "t5" && changed == 1, Is.True,
                "paid room: the server says this account is in one (/v1/lobby's active): in it, paid_changed");
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L, "active", "t5", "ledger", List()));
            api.FetchMe();
            Assert.That(api.InPaidRoom() && changed == 1, Is.True, "paid room: the same answer again: no paid_changed (the COINS page not built again)");
            http.Answer(200, Dict("ok", true, "coins", 200L, "win_coins", 0L, "active", "", "ledger", List()));
            api.FetchMe();
            Assert.That(!api.InPaidRoom() && changed == 2, Is.True, "paid room: its match over (/v1/me's active \"\"): out of it, paid_changed");
            http.Answer(200, Dict("ok", true, "coins", 200L, "win_coins", 0L, "active", 5L, "invites", List()));
            api.PollLobby();
            Assert.That(!api.InPaidRoom() && changed == 2, Is.True, "paid room: an active that is not a text: none");
            // one this phone joins: in it at once; its /leave answered: out of it at once (not a poll later)
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L));
            api.JoinChallenge(Dict("tid", "t6", "fee", 20L, "code", "777777", "host", new string('h', 32), "size", 1L, "name", "DUEL"));
            Assert.That(api.InPaidRoom() && api.ActiveTid == "", Is.True, "paid room: joined here: in it before any poll");
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L, "active", "t6", "invites", List()));
            api.PollLobby();
            http.Answer(200, Dict("ok", true, "coins", 200L, "win_coins", 0L));
            api.DropPaid();
            Assert.That(!api.InPaidRoom() && api.Paid.IsEmpty() && api.ActiveTid == "" && PathOf(http.Sent[http.Sent.Count - 1]).EndsWith("/v1/t/t6/leave", System.StringComparison.Ordinal),
                Is.True, "paid room: left (/leave answered): out of it at once");
            // a /leave nobody answered: the server's word stands until it says otherwise
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L));
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L, "active", "t7", "invites", List()));
            api.JoinChallenge(Dict("tid", "t7", "fee", 20L, "code", "888888", "host", new string('h', 32), "size", 1L, "name", "DUEL"));
            api.PollLobby();
            api.DropPaid();
            Assert.That(api.Paid.IsEmpty() && api.InPaidRoom() && api.ActiveTid == "t7", Is.True, "paid room: a /leave not answered: still in it as the server last said");
            http.Answer(200, Dict("ok", true, "coins", 180L, "win_coins", 0L, "active", "t8", "invites", List()));
            api.PollLobby();
            http.Answer(200, Dict("ok", true, "coins", 200L, "win_coins", 0L));
            api.Paid = Dict("tid", "t9", "role", "player", "code", "999999", "fee", 20L, "size", 1L, "started", false);
            api.DropPaid();
            Assert.That(api.InPaidRoom() && api.ActiveTid == "t8", Is.True, "paid room: another room's /leave answered: the server's room still stands");
            api.Forget();
            Assert.That(!api.InPaidRoom() && api.ActiveTid == "", Is.True, "paid room: DELETE MY DATA forgets it");
        }
    }
}
