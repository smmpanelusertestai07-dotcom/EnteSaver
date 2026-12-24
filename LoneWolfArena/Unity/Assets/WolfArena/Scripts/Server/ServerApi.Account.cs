// scripts/server_api.gd at the pin 19eeff1: the account: _hello_job, hello, _on_hello, poll_lobby, fetch_me,
// _set_active, in_paid_room, recover, restore_pending, take_restored, _set_restored, restore_row, _settle_restore,
// bonus_back_of, clean_code, _set_coins, _take_coins, _set_win_known, _take_paid, total_coins, clean_ledger,
// ledger_word, reachable. (hello_body is in ServerApi.cs; the welcome bonus, the recovery code's file and forget in
// ServerApi.Saves.cs; wallets_known, wallet_text and coins_text in ServerApi.Texts.cs.)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>
    /// GET A NEW CODE (not in Godot: Tools/ported_from/gap_keep.txt): its two calls, the errors that are this phone's own and
    /// its words. ServerApi.NewRecovery and what follows it do it, the COINS page's ACCOUNT shows it.
    /// </summary>
    public static class NewRecoveryCode
    {
        /// POST {} -> {recovery}: a new code in the old one's place. The old one still restores the account for 24 hours,
        /// or until SAVED: the answer may never come, and then nobody has seen the new one.
        public const string ASK = "/v1/recovery/new";
        /// POST {code} -> {saved: true}: the new code is on this phone's disk and was shown. 404 "code": not the newest.
        public const string SAVED = "/v1/recovery/saved";

        /// NewRecovery's errors that are not the server's: no room for a new code on this phone, seen before the server was
        /// asked (nothing changed there), and after its answer (nobody has seen that code).
        public const string NO_ROOM = "noroom", NOT_KEPT = "notkept";

        /// The marks beside "code" and "id" in the kept code's own file: the code the server has not been told of yet, that
        /// this new code was on the screen, when a new one was asked for whose answer never came, and that the last one shown
        /// is not the account's newest.
        internal const string OWED = "owed", SHOWN = "shown", ASKED = "asked", OLD = "old";
        internal static readonly string[] MARKS = { OWED, SHOWN, ASKED, OLD };

        public const string TITLE = "GET A NEW CODE";
        public const string GO = "GET IT";
        public const string TEXT = "You get a new recovery code for your coins and diamonds: write it down. The code you had before stops working then.";
        public const string ASKING = "ASKING THE SERVER...";
        public const string SHOWN_TITLE = "YOUR NEW CODE";
        /// Under a new code (CoinsTexts.RECOVERY_WHY: the first one's).
        public const string WHY = "Write it down to keep your coins and diamonds on a new phone: RESTORE COINS there takes it. The code you had before stops working. Show your code to nobody. "
            + CoinsTexts.NEVER_ASKED;

        /// ACCOUNT's line while no code is kept: usually, once a new one was made (or may have been) and is not here, once the
        /// last code turned out to be an old one, and on a server that has no such call.
        public const string LINE = "Recovery code lost, or never written down? Get a new one here.";
        public const string LINE_ASKED = "A new code was asked for, but it is not on this phone: get it here. The code you wrote down before may stop working after 24 hours.";
        public const string LINE_OLD = "The last code shown here is not the newest any more: get a new one here.";
        public const string LINE_OFF = "NEW RECOVERY CODES ARE NOT READY YET: TRY AGAIN LATER";

        public const string NO_ROOM_TEXT = StorageGate.FULL + ", THEN TRY AGAIN" + NONE_MADE, NONE_MADE = ". NO NEW CODE WAS MADE.";
        /// (at most: an earlier answer that was lost more than a day ago ended that code already)
        public const string NOT_KEPT_TEXT = StorageGate.FULL + ", THEN TRY AGAIN. THE CODE YOU WROTE DOWN BEFORE WORKS FOR 24 HOURS AT MOST.";
        public const string ASKED_TEXT = ". TRY AGAIN SOON: THE CODE YOU WROTE DOWN BEFORE MAY STOP WORKING AFTER 24 HOURS.";
    }

    public sealed partial class ServerApi
    {
        /// (_orders_checked) The app's start looked at a payment left unfinished (check_orders, once per run; tests
        /// set it: Godot's tests free the client before its deferred check runs).
        internal bool OrdersChecked;
        long since;                                  // (_since) /v1/lobby's invites since the server's last time
        readonly GDict seen = new GDict();           // (_seen) invite tid -> true: an invite shows once (TakeInvites)
        bool ledgerOddSaid;                          // the log said once that /v1/me's ledger had rows it left out

        /// Why the last hello was refused, when the player can put it right himself: his name (400 "name", the server's own
        /// words) or this phone's date (409 "clock", twice); "" else. Not in Godot (gap_money.txt): the COINS page says it in
        /// place of SERVER NOT REACHABLE (CoinsTexts.OfflineNote).
        public string HelloWhy { get; private set; } = "";

        Job HelloJob()
        {
            ICloudLink cloud = Cloud;
            string id = cloud != null ? cloud.MyId : "";
            return new Job { Method = "POST", Path = HELLO_PATH, Body = HelloBody(cloud, game), Auth = true, Done = r => OnHello(r.Ok, r.Data, r.Err, id) };
        }

        /// POST /v1/hello: the account (made on its first one: its welcome coins and its recovery code, kept until
        /// I SAVED IT), the name and version, the coins. Not while the server makes no account on this network (Crowded):
        /// Process asks again at its times.
        public void Hello()
        {
            if (!Crowded)
                SayHello();
        }

        void SayHello()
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
            HelloWhy = !ok && (err == "name" || err == "clock") ? ErrText(err, data) : "";
            if (!ok)
            {
                NoAccountSaid(err);
                return;
            }
            Crowded = false;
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
            ConfirmShownCode();                      // (GET A NEW CODE: a code shown that the server was not told of yet)
            PollT = Math.Min(PollT, 1.0);            // (the invites: soon)
            if (!SettingsKnown)
                CfgT = Math.Min(CfgT, 1.0);          // (the server answers: its settings, asked for in vain so far, soon)
            if (Fresh)
                FetchMe();                           // (a new account: its ledger, with the welcome bonus)
        }

        /// GET /v1/lobby: the coins, the challenge this account is in and the invites since the last poll. No
        /// answer: the coins read "--" until the server answers again. Not in Godot: this game's version, and the two
        /// counts of the INBOX page that come back (TakeLetters).
        public void PollLobby()
        {
            Request("GET", "/v1/lobby?since=" + since.ToString(CultureInfo.InvariantCulture) + "&" + VersionQuery(), null, r =>
            {
                if (!r.Ok)
                {
                    SetCoins(-1);
                    return;
                }
                since = Math.Max(since, GV.Int(r.Data.Get("now", 0L)));
                TakeCoins(r.Data, "coins", true);
                SetActive(r.Data.Get("active"));
                TakeLetters(r.Data);
                TakeInvites(r.Data.Get("invites", new List<object>()));
            });
        }

        /// GET /v1/me: the coins and the newest coin changes (the COINS page); what a restore with no answer did
        /// (SettleRestore), then the welcome bonus (CheckBonus).
        public void FetchMe(Action<ServerReply> done = null)
        {
            long asked = clock.TicksMs;
            Request("GET", "/v1/me", null, r =>
            {
                if (r.Ok)
                {
                    TakeCoins(r.Data, "coins", true);
                    SetActive(r.Data.Get("active"));
                    Ledger = CleanLedger(r.Data.Get("ledger", new List<object>()), out int odd);
                    if (odd > 0 && !ledgerOddSaid)
                    {
                        ledgerOddSaid = true;
                        log?.Print("[LoneWolf] server: /v1/me's ledger had " + odd.ToString(CultureInfo.InvariantCulture)
                            + " row(s) with a value of a type the game does not read: left out (CleanLedger)");
                    }
                    LedgerMs = clock.TicksMs;
                    SettleRestore(asked);
                    CheckBonus();
                    AccountChanged?.Invoke();
                }
                done?.Invoke(r);
            });
        }

        /// (_set_active) The challenge the server says this account is in (an answer's "active": "" none):
        /// paid_changed when it changed (the COINS page greys RESTORE COINS meanwhile: in_paid_room).
        internal void SetActive(object v)
        {
            string tid = v is string s ? s : "";
            StraySaid(tid);
            StillInSaid(tid);
            if (tid != ActiveTid)
            {
                ActiveTid = tid;
                PaidChanged?.Invoke();
            }
        }

        /// Whether this account is in a paid room: one this phone made or joined (Paid: until its match is over), or
        /// the one the server last said it is in (ActiveTid: also a room joined before the app was started again).
        /// RESTORE COINS waits for its end: the server refuses it meanwhile (409 "busy" {mine: true}), as the fee held
        /// there is out of reach of the welcome bonus' take-back.
        public bool InPaidRoom() => ActiveTid != "" || !Paid.IsEmpty();

        /// POST /v1/recover: the coins of the account `code` belongs to move onto this one (RESTORE COINS), both
        /// wallets: its answer says the balance, /v1/me then both. When the server gave this account's own welcome
        /// bonus back (bonus_back: one welcome bonus per player), a WELCOME BONUS still waiting is never shown
        /// (BonusGone). The answer is kept for COINS RESTORED (Restored, RestoredReady), whoever asked: the popup that
        /// sent it may be gone by then. While it is out no WELCOME BONUS shows (RestorePending); no answer at all (err
        /// "net": the server may have done it all the same) keeps that until the ledger says what happened (Unsure,
        /// SettleRestore: /v1/me at once, then with every poll). Any other refusal is the server's word that nothing
        /// moved.
        public void Recover(string code, Action<ServerReply> done = null)
        {
            restoring += 1;
            long from = clock.UnixMs + ServerOffset;     // (the server's clock: a "recover_in" row of this call is at or after it)
            long asked = clock.TicksMs;
            Request("POST", "/v1/recover", new GDict { ["code"] = code }, r =>
            {
                restoring = Math.Max(restoring - 1, 0);
                if (r.Ok)
                {
                    Unsure = new GDict();                // (this answer says what this phone has now)
                    TakeCoins(r.Data);
                    long back = BonusBackOf(r.Data);
                    if (back > 0)
                        BonusGone();
                    LedgerMs = -1;                       // (the ledger is read again)
                    AccountChanged?.Invoke();
                    FetchMe();
                    SetRestored(back);
                }
                else
                {
                    if (r.Err == "net" || r.Err == DAY_CAP_ERR)      // (since the first such restore; the server has until RESTORE_SETTLE_MS after the latest)
                        Unsure = new GDict { ["from"] = GV.Int(Unsure.Get("from", from)), ["ms"] = asked };
                    settleAsk = true;                    // (the ledger soon, when a restore's outcome is not known: Process)
                }
                done?.Invoke(r);
            });
        }

        /// Whether a RESTORE COINS is out, or one got no answer and the ledger has not said yet what the server did:
        /// the lobby shows no WELCOME BONUS meanwhile (that restore may give it back).
        public bool RestorePending() => restoring > 0 || !Unsure.IsEmpty();

        /// COINS RESTORED's numbers, once (empty when there is nothing, or nothing more, to say): the RESTORE popup
        /// takes them when it is still open, else the bare lobby (LobbyCoins.show_restored).
        public GDict TakeRestored()
        {
            GDict r = Restored;
            Restored = new GDict();
            return r;
        }

        /// (_set_restored)
        void SetRestored(long bonusBack)
        {
            Restored = new GDict { ["coins"] = Math.Max(TotalCoins(), 0), ["bonus_back"] = Math.Max(bonusBack, 0) };
            RestoredReady?.Invoke();
        }

        /// The newest restore of a ledger (newest first) at or after `from` (the server's ms): its "recover_in" row,
        /// with the welcome bonus that went back with it (the "bonus" row of d < 0 that the same server batch wrote:
        /// the same old account, the same time): {at, ref, bonus_back}; empty for none. (Rows as CleanLedger leaves
        /// them; in any other a kind or ref that is not a text, or a number int() cannot take, is no match.)
        public static GDict RestoreRow(List<object> rows, long from)
        {
            foreach (object r in rows)
            {
                if (!(r is GDict e))
                    continue;
                if (Kind(e) != "recover_in" || !IntOk(e.Get("at", 0L)) || GV.Int(e.Get("at", 0L)) < from || !(e.Get("ref", "") is string oldId))
                    continue;
                long at = GV.Int(e.Get("at", 0L));
                long back = 0;
                foreach (object b in rows)
                {
                    if (b is GDict t && Kind(t) == "bonus" && Whole(t.Get("d", 0L)) < 0 && t.Get("ref", "") is string tref && tref == oldId
                        && IntOk(t.Get("at", 0L)) && GV.Int(t.Get("at", 0L)) == at)
                        back = -Whole(t.Get("d", 0L));
                }
                return new GDict { ["at"] = at, ["ref"] = oldId, ["bonus_back"] = back };
            }
            return new GDict();
        }

        /// (_settle_restore) A ledger came (FetchMe, `asked`: the ticks it was asked at) while a restore's outcome is
        /// not known (Unsure: its answer never came): its "recover_in" row says the server did it (the bonus it gave
        /// back dropped first, as recover's answer does: BonusGone; then COINS RESTORED: SetRestored); none in a
        /// ledger asked RESTORE_SETTLE_MS after it was sent says it was never done. A ledger asked sooner says
        /// nothing yet: the next one will.
        void SettleRestore(long asked)
        {
            if (Unsure.IsEmpty())
                return;
            GDict row = RestoreRow(Ledger, GV.Int(Unsure["from"]));
            if (!row.IsEmpty())
            {
                Unsure = new GDict();
                if (GV.Int(row["bonus_back"]) > 0)
                    BonusGone();
                SetRestored(GV.Int(row["bonus_back"]));
            }
            else if (asked - GV.Int(Unsure["ms"]) >= RESTORE_SETTLE_MS)
                Unsure = new GDict();
        }

        /// The coins of this account's own welcome bonus that a recovery gave back (recover's answer: "bonus_back");
        /// 0 for none, and for an answer without it (a server from before the rule).
        public static long BonusBackOf(GDict data) => CleanInt(data.Get("bonus_back"), 0, AMOUNT_MAX, 0);

        /// A recovery code as the server writes it ("ABCD-EFGH-JKLM": 12 of CODE_LETTERS, no I or O), from what the
        /// player typed (any case, spaces and dashes anywhere); "" when it is not one.
        public static string CleanCode(string typed)
        {
            var only = new StringBuilder();
            foreach (char ch in GStr.ToUpper(typed ?? ""))
            {
                if (CODE_LETTERS.IndexOf(ch) >= 0)
                    only.Append(ch);
                else if (ch != ' ' && ch != '-')
                    return "";
            }
            if (only.Length != 12)
                return "";
            string code = only.ToString();
            return code.Substring(0, 4) + "-" + code.Substring(4, 4) + "-" + code.Substring(8, 4);
        }

        /// (_set_coins) The whole balance (-1: not known) and, when `win` is given (0 or more), its WINNING part;
        /// the WINNING part is never above the balance (0 while the balance is not known). coins_changed when
        /// either changed. (Internal: ui3_unit.gd's _withdraw sets the wallets with it.)
        internal void SetCoins(long n, long win = -1)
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
        internal void TakeCoins(GDict data, string key = "coins", bool whole = false, bool prize = false)
        {
            TakePaid(data);
            TakeBought(data);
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
                    PollT = Math.Min(PollT, 1.0);
                SetCoins(n, prize && Coins >= 0 && n > Coins ? WinCoins + n - Coins : -1);
            }
            KeepOwner();                             // (not in Godot: whether this account owns diamonds, for the next start)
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

        /// Bought from an answer that carries "bought" (WITHDRAW follows: CoinsChanged). Not in Godot.
        void TakeBought(GDict data)
        {
            long n = CleanInt(data.Get("bought"), 0, BOUGHT_READ_MAX, -1);
            if (n < 0 || n == Bought)
                return;
            Bought = n;
            boughtMs = clock.TicksMs;
            CoinsChanged?.Invoke(Coins);
        }

        const long BOUGHT_READ_MAX = 1000000000;        // (rupees: past any account's; a number above it is not one)

        /// Every coin the player owns: the coins and the bought ones (the coin pill, the COINS page's total); -1 while
        /// not known.
        public long TotalCoins() => Coins < 0 ? -1 : Coins + PaidCoins;

        /// The ledger as the server sent it, kept to well-formed rows: [{d, kind, ref, at, bal}].
        public static List<object> CleanLedger(object rows) => CleanLedger(rows, out _);

        /// CleanLedger, with the count of rows it left out that Godot does not: a row with d, kind and the rest whose
        /// value int() cannot take (null, a list, a dictionary) or a kind or ref that is not a text. Godot stops on
        /// such a row with a script error (its debug build then gives an empty ledger, a release build no ledger at
        /// all); the server never sends one (its ledger's columns are NOT NULL integers and texts).
        internal static List<object> CleanLedger(object rows, out int odd)
        {
            odd = 0;
            var output = new List<object>();
            if (!(rows is List<object> list))
                return output;
            foreach (object r in list)
            {
                if (!(r is GDict e) || !e.Has("d") || !e.Has("kind"))
                    continue;
                object d = e.Get("d", 0L), at = e.Get("at", 0L), bal = e.Get("bal", 0L);
                if (!IntOk(d) || !(e.Get("kind", "") is string kind) || !(e.Get("ref", "") is string rf) || !IntOk(at) || !IntOk(bal))
                {
                    odd++;
                    continue;
                }
                output.Add(new GDict { ["d"] = GV.Int(d), ["kind"] = kind, ["ref"] = rf, ["at"] = GV.Int(at), ["bal"] = GV.Int(bal) });
            }
            return output;
        }

        /// A coin change in words (its kind).
        public static string LedgerWord(string kind) => LEDGER_WORDS.TryGetValue(kind ?? "", out string word) ? word : GStr.ToUpper(kind ?? "");

        // ------------------------------------------------------------------ GET A NEW CODE (not in Godot)

        /// The server has no such calls (one from before them: 404 of the path): not offered again in this run.
        public bool NewCodeOff { get; private set; }
        /// The new code whose word went out in this run (CodeShown: once, however often the page draws it).
        string shownCode = "";

        /// Whether ACCOUNT offers a new recovery code: the server knows this account (this run's hello), it is not closed (its
        /// coins on another phone, or blocked: the server refuses it) and no code is kept here.
        public bool OffersNewCode()
        {
            ICloudLink cloud = Cloud;
            string id = cloud != null ? cloud.MyId ?? "" : "";
            return HelloOk && !Closed && id != "" && KeptRecovery(id, RecoveryPath) == "";
        }

        /// ACCOUNT's line beside GET A NEW CODE (NewRecoveryCode).
        public string NewCodeLine()
        {
            if (NewCodeOff)
                return NewRecoveryCode.LINE_OFF;
            GDict row = RecoveryRow(out _);
            if (row.Has(NewRecoveryCode.OLD))
                return NewRecoveryCode.LINE_OLD;
            return row.Has(NewRecoveryCode.ASKED) ? NewRecoveryCode.LINE_ASKED : NewRecoveryCode.LINE;
        }

        /// What GET A NEW CODE says for NewRecovery's `err`: this phone's own, no such call, else the server's (ErrWhy), with
        /// what an answer that never came means for the code the player has on paper.
        public string NewCodeWhy(string err)
        {
            if (err == NewRecoveryCode.NO_ROOM)            // (a run that writes nothing: a start of the game helps, not another try)
                return StorageGate.Copy == "" ? NewRecoveryCode.NO_ROOM_TEXT : StorageGate.Copy + NewRecoveryCode.NONE_MADE;
            if (err == NewRecoveryCode.NOT_KEPT)
                return NewRecoveryCode.NOT_KEPT_TEXT;
            if (NewCodeOff)
                return NewRecoveryCode.LINE_OFF;
            return ErrWhy(err) + (RecoveryRow(out _).Has(NewRecoveryCode.ASKED) ? NewRecoveryCode.ASKED_TEXT : "");
        }

        /// GET A NEW CODE: a new recovery code for this account, kept on this phone's disk before anybody sees it
        /// (KeptRecovery then gives it; CodeShown once it is on the screen). The last one's word goes first when the server has
        /// not answered it yet: else that code would be the one that stays while the next answer is on its way. Err: the
        /// server's, "net", or NewRecoveryCode's own.
        public void NewRecovery(Action<ServerReply> done = null)
        {
            string owed = OwedCode(RecoveryRow(out _));
            if (owed == "")
            {
                AskNewCode(done);
                return;
            }
            ConfirmCode(owed, r =>
            {
                if (r.Ok || r.Err == "code")
                    AskNewCode(done);
                else
                    done?.Invoke(r);
            });
        }

        void AskNewCode(Action<ServerReply> done)
        {
            GDict before = RecoveryRow(out string id);
            // (the mark first: an answer that never comes is remembered over a restart, and a phone with no room for the mark
            // has none for the code either: then the server is not asked, and the player's code stays as it is)
            if (id == "" || !WriteRecovery("", id, NewRecoveryCode.ASKED, clock.UnixMs))
            {
                done?.Invoke(new ServerReply { Err = id == "" ? "net" : NewRecoveryCode.NO_ROOM });
                return;
            }
            Request("POST", NewRecoveryCode.ASK, new GDict(), r =>
            {
                RecoveryRow(out string now);
                if (now != id)
                {
                    done?.Invoke(new ServerReply { Err = "net" });     // (DELETE MY DATA meanwhile: not this phone's account any more)
                    return;
                }
                string err = r.Err;
                if (r.Ok)
                {
                    string code = r.Data.Get("recovery") is string text ? text : "";
                    err = code == "" ? "net" : WriteRecovery(code, id, NewRecoveryCode.OWED, code) ? "" : NewRecoveryCode.NOT_KEPT;
                }
                else if (err != "net" && (r.Code < 500 || err == "maintenance"))
                {
                    NewCodeOff |= r.Code == 404;
                    if (before.IsEmpty())                              // (refused: nothing was made, and all is as it was)
                        DropRecovery(RecoveryPath);
                    else
                        saves.Write(RecoveryPath, before, replaced: NewRecoveryCode.MARKS, mustSurvive: true);
                }
                AccountChanged?.Invoke();
                done?.Invoke(err == r.Err ? r : new ServerReply { Err = err });
            });
        }

        /// The kept code is on the screen (every page that shows one says so): a new one the server has not been told of is
        /// told now, and the code it replaced stops working. At the next frame: a page is being built.
        public void CodeShown() => CallDeferred(() =>
        {
            GDict row = RecoveryRow(out string id);
            string owed = OwedCode(row);
            if (owed == "" || owed == shownCode || row.Has(NewRecoveryCode.SHOWN))
                return;
            shownCode = owed;
            WriteRecovery(GV.Str(row.Get("code", "")), id, NewRecoveryCode.OWED, owed, NewRecoveryCode.SHOWN, true);
            ConfirmCode(owed, null);
        });

        /// Whether the code on the page is one GET A NEW CODE brought (its words: NewRecoveryCode.WHY).
        public bool KeptCodeIsNew()
        {
            GDict row = RecoveryRow(out _);
            return row.Has(NewRecoveryCode.OWED) || row.Has(NewRecoveryCode.SHOWN);
        }

        /// I SAVED IT: the code leaves this phone (SavedRecovery), but for the word the server has not answered yet. The coins bought by
        /// now are safe with it: its page does not come for them (CodeAnswered).
        public void CodeWrittenDown()
        {
            CodeAnswered(false);
            string owed = OwedCode(RecoveryRow(out string id));
            if (owed != "" && WriteRecovery("", id, NewRecoveryCode.OWED, owed, NewRecoveryCode.SHOWN, true))
                AccountChanged?.Invoke();
            else
                SavedRecovery();
        }

        /// (OnHello) A new code that was shown and whose word the server has not answered: once more, at every start.
        void ConfirmShownCode()
        {
            GDict row = RecoveryRow(out _);
            string owed = OwedCode(row);
            if (owed != "" && row.Has(NewRecoveryCode.SHOWN))
                ConfirmCode(owed, null);
        }

        /// POST SAVED: the server's 200 ends it; its "code" (this one is not the newest: it restores nothing) takes the code
        /// off the page, which then offers a new one and says why; any other answer leaves it owed.
        void ConfirmCode(string code, Action<ServerReply> done)
        {
            Request("POST", NewRecoveryCode.SAVED, new GDict { ["code"] = code }, r =>
            {
                GDict row = RecoveryRow(out string id);
                if (OwedCode(row) == code && (r.Ok || r.Err == "code"))
                {
                    string kept = r.Ok ? GV.Str(row.Get("code", "")) : "";
                    if (r.Ok && kept == "")
                        DropRecovery(RecoveryPath);                    // (I SAVED IT came before the answer: nothing is left to keep)
                    else if (!WriteRecovery(kept, id, r.Ok ? NewRecoveryCode.SHOWN : NewRecoveryCode.OLD, true) && !r.Ok)
                        DropRecovery(RecoveryPath);                    // (a full phone: an old code must not stay on the page)
                    AccountChanged?.Invoke();
                }
                else if (r.Code == 404 && r.Err != "code" && r.Err != "net")       // ("net": a page that is not the server's)
                {
                    NewCodeOff = true;                                 // (no such call any more: owed until a later start)
                    AccountChanged?.Invoke();
                }
                done?.Invoke(r);
            });
        }

        /// This account's part of the kept code's file (empty: none, or another account's), and its id ("" no key yet).
        GDict RecoveryRow(out string id)
        {
            ICloudLink cloud = Cloud;
            id = cloud != null ? cloud.MyId ?? "" : "";
            GDict row = saves.Read(RecoveryPath);
            return id != "" && row.Get("id") is string kept && kept == id ? row : new GDict();
        }

        /// The code the server has not been told of ("" none). A code kept over it since (a new account's first hello) ends it.
        static string OwedCode(GDict row)
        {
            string owed = row.Get(NewRecoveryCode.OWED) is string o ? o : "";
            return row.Get("code") is string code && (code == "" || code == owed) ? owed : "";
        }

        bool WriteRecovery(string code, string id, string mark, object value, string mark2 = null, object value2 = null)
        {
            GDict row = Row("code", code, "id", id);
            row[mark] = value;
            if (mark2 != null)
                row[mark2] = value2;
            return saves.Write(RecoveryPath, row, replaced: NewRecoveryCode.MARKS, mustSurvive: true);
        }

        // ------------------------------------------------------------------ what this phone could not keep (not in Godot)

        /// The client that follows StorageGate (the app's: the newest one asked to).
        static ServerApi storageFollower;
        /// The line that stands in the settings where the server's own words do ("" none), and those words under it.
        string heldLine = "", heldMaintenance = "";

        /// While this phone could not keep what the account hangs on (Core's StorageGate: the player's key, the first copy of
        /// the old game's files), everything that takes coins or money is shut with its line, as the server's maintenance text
        /// shuts it: every gate (ClosedWhy: ADD COINS, BUY, WITHDRAW, paid rooms), the COINS page's strip and the lobby's line
        /// read it there, and none has to know of this. The free game goes on. The server's own text comes back after it.
        /// Asked once by the app before its first page (SceneFlow); a client made later takes the older one's place.
        public void FollowStorage()
        {
            if (storageFollower != null)
            {
                StorageGate.Changed -= storageFollower.HoldForStorage;
                storageFollower.ConfigChanged -= storageFollower.HoldForStorage;
            }
            storageFollower = this;
            StorageGate.Changed += HoldForStorage;
            ConfigChanged += HoldForStorage;           // (each answer of the server brings its own text)
            HoldForStorage();
        }

        void HoldForStorage()
        {
            string said = Maintenance();
            if (said != heldLine)
                heldMaintenance = said;
            string line = StorageGate.Why;
            if (line == "" && heldLine == "")
                return;
            heldLine = line;
            string now = line != "" ? line : heldMaintenance;
            if (said == now)
                return;
            GDict c = Cfg.Duplicate(true);
            c["maintenance"] = now;
            TakeCfg(c);                                // (raises ConfigChanged: this again, with nothing left to do)
        }

        /// Whether the server answered lately (its hello and last poll, not closed): a join then asks it about the
        /// room first (fetch_code); off the server a join goes on without waiting for it.
        public bool Reachable() => HelloOk && !Closed && Coins >= 0;

        // ------------------------------------------------------------------ helpers (not in Godot)

        /// Whether int(v) takes v (a bool, a number or a text; Godot's int() of anything else is a script error).
        static bool IntOk(object v)
        {
            GV.T t = GV.TypeOf(v);
            return t == GV.T.Bool || t == GV.T.Int || t == GV.T.Float || t == GV.T.String;
        }

        /// int(v) of a ledger row's or a CARD's number; 0 for a value int() cannot take (no row of CleanLedger and no
        /// card of CleanCard has one; paid_rooms, time_left and paid_tag also read lists given to them).
        static long Whole(object v) => IntOk(v) ? GV.Int(v) : 0;

        /// A ledger row's kind (String(row.get("kind", ""))); null when it is not a text (no row of CleanLedger).
        static string Kind(GDict row) => row.Get("kind", "") as string;
    }
}
