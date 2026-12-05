// scripts/server_api.gd at the pin 19eeff1: the account as STEP 1c needs it: _hello_job, hello, _on_hello,
// poll_lobby, _set_active, _set_coins, _take_coins, _set_win_known, _take_paid, reachable. (hello_body is in
// ServerApi.cs; fetch_me, the ledger, the welcome bonus and the restore: STEP 2a.)
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// (_orders_checked) The app's start looked at a payment left unfinished (check_orders, once per run; tests
        /// set it: Godot's tests free the client before its deferred check runs).
        internal bool OrdersChecked;
        long since;                                  // (_since) /v1/lobby's invites since the server's last time

        Job HelloJob()
        {
            ICloudLink cloud = Cloud;
            string id = cloud != null ? cloud.MyId : "";
            return new Job { Method = "POST", Path = HELLO_PATH, Body = HelloBody(cloud, game), Auth = true, Done = r => OnHello(r.Ok, r.Data, r.Err, id) };
        }

        /// POST /v1/hello: the account (made on its first one: its welcome coins and its recovery code, kept until
        /// I SAVED IT), the name and version, the coins.
        public void Hello()
        {
            ICloudLink cloud = Cloud;
            if (HelloWait || Closed || Full || cloud == null || !cloud.HasIdentity())
                return;
            HelloWait = true;
            queue.Add(HelloJob());
            Pump();
        }

        void OnHello(bool ok, GDict data, string err, string id)
        {
            HelloWait = false;
            if (!ok)
            {
                if (err == "server_full" && !Full)
                {
                    Full = true;                     // (no retry this run: the next start asks once more)
                    SetCoins(-1);
                    FullChanged?.Invoke();
                }
                return;
            }
            if (Closed)
            {
                Closed = false;                      // (a blocked account's hello answered: UNBLOCK opened it again)
                AccountBlocked = false;
            }
            HelloOk = true;
            Fresh = GV.Truthy(data.Get("fresh", false));
            if (!OrdersChecked)
            {
                OrdersChecked = true;                // (the app's start: a payment left unfinished is looked at once)
                CallDeferred(() => CheckOrders());
            }
            Daily = Math.Max(GV.Int(data.Get("daily", 0L)), 0);
            TakeCoins(data);
            string code = data.Get("recovery") is string recovery ? recovery : "";
            if (code != "" && id != "")
            {
                KeepRecovery(code, id, RecoveryPath);
                AccountChanged?.Invoke();
            }
            pollT = Math.Min(pollT, 1.0);            // (the invites: soon)
            if (Fresh)
                FetchMe();                           // (a new account: its ledger, with the welcome bonus)
        }

        /// GET /v1/lobby: the coins, the challenge this account is in and the invites since the last poll. No
        /// answer: the coins read "--" until the server answers again.
        public void PollLobby()
        {
            Request("GET", "/v1/lobby?since=" + since.ToString(CultureInfo.InvariantCulture), null, r =>
            {
                if (!r.Ok)
                {
                    SetCoins(-1);
                    return;
                }
                since = Math.Max(since, GV.Int(r.Data.Get("now", 0L)));
                TakeCoins(r.Data, "coins", true);
                SetActive(r.Data.Get("active"));
                TakeInvites(r.Data.Get("invites", new List<object>()));
            });
        }

        /// (_set_active) The challenge the server says this account is in (an answer's "active": "" none):
        /// paid_changed when it changed (the COINS page greys RESTORE COINS meanwhile: in_paid_room).
        void SetActive(object v)
        {
            string tid = v is string s ? s : "";
            if (tid != ActiveTid)
            {
                ActiveTid = tid;
                PaidChanged?.Invoke();
            }
        }

        /// (_set_coins) The whole balance (-1: not known) and, when `win` is given (0 or more), its WINNING part;
        /// the WINNING part is never above the balance (0 while the balance is not known). coins_changed when
        /// either changed.
        void SetCoins(long n, long win = -1)
        {
            n = Math.Max(n, -1);
            long hi = Math.Max(n, 0);
            long w = win < 0 ? WinCoins : win;
            w = w < 0 ? 0 : (w > hi ? hi : w);
            if (n < 0)
                WinKnown = false;                    // (off the server: both wallets read "--" until it answers again)
            if (n == Coins && w == WinCoins)
                return;
            Coins = n;
            WinCoins = w;
            CoinsChanged?.Invoke(n);
        }

        /// (_take_coins) The coins of an answer: the whole balance (`key`: "coins"; /v1/buy/<oid>'s "balance") and
        /// its WINNING part ("win_coins"), an older server's "paid_coins" too. whole: the account's own answer
        /// (/v1/me, /v1/lobby), where no win_coins means a server from before the two wallets: winning 0. Any other
        /// answer without it (a paid challenge's carries the balance only) keeps the WINNING part as the contract
        /// moves it: coins that went (an entry fee) took the deposit first, so the WINNING part only drops to the
        /// balance; coins that came are diamonds for a prize (`prize`) and else deposit coins (a refund: mostly so;
        /// the lobby's poll then comes soon and says both exactly). An answer without the balance changes nothing.
        void TakeCoins(GDict data, string key = "coins", bool whole = false, bool prize = false)
        {
            TakePaid(data);
            if (!IsNum(data.Get(key)))
                return;
            long n = Math.Max(GV.Int(data[key]), 0);
            if (IsNum(data.Get("win_coins")))
            {
                SetCoins(n, Math.Max(GV.Int(data["win_coins"]), 0));
                SetWinKnown();
            }
            else if (whole)
            {
                SetCoins(n, 0);
                SetWinKnown();
            }
            else
            {
                if (n != Coins)
                    pollT = Math.Min(pollT, 1.0);
                SetCoins(n, prize && Coins >= 0 && n > Coins ? WinCoins + n - Coins : -1);
            }
        }

        /// (_set_win_known)
        void SetWinKnown()
        {
            if (!WinKnown)
            {
                WinKnown = true;
                CoinsChanged?.Invoke(Coins);         // (the wallets' "--" turn into their counts)
            }
        }

        /// (_take_paid) BOUGHT COINS from an answer that carries "paid_coins" (the coin pill follows: coins_changed).
        void TakePaid(GDict data)
        {
            if (!IsNum(data.Get("paid_coins")))
                return;
            long n = Math.Max(GV.Int(data["paid_coins"]), 0);
            if (n != PaidCoins)
            {
                PaidCoins = n;
                CoinsChanged?.Invoke(Coins);
            }
        }

        /// Whether the server answered lately (its hello and last poll, not closed): a join then asks it about the
        /// room first (fetch_code); off the server a join goes on without waiting for it.
        public bool Reachable() => HelloOk && !Closed && Coins >= 0;
    }
}
