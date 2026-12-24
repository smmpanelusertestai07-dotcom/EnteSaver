// scripts/server_api.gd at the pin 19eeff1: what the server part keeps on this phone: the welcome bonus (bonus_row,
// bonus_went_back, bonus_seen, _check_bonus, bonus_shown, _bonus_gone), the recovery code (keep_recovery,
// kept_recovery, drop_recovery; drop_order: the orders themselves are ServerApi.Shop.cs') and DELETE MY DATA
// (forget). Their files go through SaveFiles (PLAN 2.5's carry-over rules; a new recovery code with the integrator's
// D2 of 10 Dec). Not as in Godot: bonus_seen, keep_recovery, kept_recovery and drop_recovery are static there; here
// they are the instance's, as the files are (IFileStore, and what this run keeps of a file it could not read).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        // ------------------------------------------------------------------ the welcome bonus

        /// The newest welcome bonus of a ledger (CleanLedger's rows, newest first): {d, at}; empty for none, and
        /// once it went back (BonusWentBack).
        public static GDict BonusRow(List<object> rows)
        {
            if (BonusWentBack(rows))
                return new GDict();
            foreach (object r in rows)
            {
                if (r is GDict e && Kind(e) == "bonus" && Whole(e.Get("d", 0L)) > 0)
                    return Row("d", Whole(e["d"]), "at", Whole(e.Get("at", 0L)));
            }
            return new GDict();
        }

        /// Whether a ledger (newest first) says the account's welcome bonus went back: ONE WELCOME BONUS PER PLAYER,
        /// RESTORE COINS from an old phone that had its own takes this one back with a "bonus" row of d < 0
        /// ("Welcome bonus taken back (one per player)"). The newest "bonus" row says so (an admin DELETE leaves the
        /// old account's rows under the same id: an older take-back is not a newer account's), and so do "bonus" rows
        /// that add up to 0 or less.
        public static bool BonusWentBack(List<object> rows)
        {
            long newest = 0;
            long sum = 0;
            foreach (object r in rows)
            {
                if (r is GDict e && Kind(e) == "bonus")
                {
                    long d = Whole(e.Get("d", 0L));
                    if (newest == 0)
                        newest = d;
                    sum += d;
                }
            }
            return newest < 0 || (newest != 0 && sum <= 0);
        }

        /// Whether the bonus row at `at` of the account `id` was shown on this phone (kept in `path`). (A kept id
        /// that is not a text, or a time int() cannot take: not seen. Godot stops there with a script error, whose
        /// typed function then gives false.)
        public bool BonusSeen(string id, long at, string path = BONUS_PATH)
        {
            GDict d = saves.Read(path);
            return d.Get("id", "") is string kept && kept == id && IntOk(d.Get("at", -1L)) && GV.Int(d.Get("at", -1L)) == at;
        }

        /// (_check_bonus) The ledger came: a welcome bonus row of this account that this phone has not shown yet, and
        /// not older than BONUS_SHOW_MS (an account of before this version, or this phone installed again later,
        /// says nothing), is due (BonusReady) until the lobby has shown it (BonusShown). A bonus that went back
        /// (BonusWentBack) is never due, and one waiting is dropped (BonusGone).
        void CheckBonus()
        {
            if (BonusWentBack(Ledger))
            {
                BonusGone();
                return;
            }
            ICloudLink cloud = Cloud;
            string id = cloud != null ? cloud.MyId : "";
            GDict row = BonusRow(Ledger);
            if (string.IsNullOrEmpty(id) || row.IsEmpty() || BonusSeen(id, GV.Int(row["at"]), BonusPath))
                return;
            if (clock.UnixMs + ServerOffset - GV.Int(row["at"]) > BONUS_SHOW_MS)
                return;
            if (!BonusDue.IsEmpty() && GV.Int(BonusDue["at"]) == GV.Int(row["at"]))
                return;
            BonusDue = row;
            BonusReady?.Invoke();
        }

        /// The lobby showed the welcome bonus: kept, never shown again for this account.
        public void BonusShown()
        {
            if (BonusDue.IsEmpty())
                return;
            ICloudLink cloud = Cloud;
            if (cloud != null && !string.IsNullOrEmpty(cloud.MyId))
                saves.Write(BonusPath, Row("id", cloud.MyId, "at", GV.Int(BonusDue["at"])));
            BonusDue = new GDict();
        }

        /// (_bonus_gone) This account's welcome bonus went back (RESTORE COINS: one welcome bonus per player): the
        /// WELCOME BONUS waiting (BonusDue) is never shown, and the bonus row known (that one, else the ledger's) is
        /// kept as shown on this phone, as if the lobby had said it.
        void BonusGone()
        {
            GDict row = !BonusDue.IsEmpty() ? BonusDue : BonusRow(Ledger);
            BonusDue = new GDict();
            ICloudLink cloud = Cloud;
            string id = cloud != null ? cloud.MyId : "";
            if (!row.IsEmpty() && !string.IsNullOrEmpty(id) && !BonusSeen(id, GV.Int(row["at"]), BonusPath))
                saves.Write(BonusPath, Row("id", id, "at", GV.Int(row["at"])));
        }

        // ------------------------------------------------------------------ the recovery code

        /// The one-time recovery code is kept on this phone, for this account only, until the player taps I SAVED IT
        /// (DropRecovery); the game never sends it anywhere. Whether it was written. The server shows a code once, so
        /// it must survive a restart (the integrator's D2): over a file this build could not read, it is written in
        /// place once that file has a copy with exactly its bytes (SaveFiles: never the file moved to .bak, the .bak
        /// and the copy left as they were); without one, or over a newer version's file, it is not written and this
        /// run reads it all the same.
        public bool KeepRecovery(string code, string id, string path = RECOVERY_PATH) => saves.Write(path, Row("code", code, "id", id), mustSurvive: true);

        /// The kept recovery code of the account `id`, "" when none (or another account's). (A kept id that is not a
        /// text: "". Godot stops there with a script error, whose typed function then gives "".) Not in Godot: "" too once this
        /// account's coins went to another phone (Closed, not AccountBlocked): that used its codes up. The file stays as it is.
        public string KeptRecovery(string id, string path = RECOVERY_PATH)
        {
            if (Closed && !AccountBlocked)
                return "";
            GDict d = saves.Read(path);
            if (string.IsNullOrEmpty(id) || !(d.Get("id", "") is string kept) || kept != id || !(d.Get("code") is string code))
                return "";
            return code;
        }

        /// The kept recovery code's file goes, with its .bak and .tmp (SaveFiles: not a file this build could not
        /// read, which this run then reads as gone; once a new code went over it (D2), the file is the game's again and
        /// goes as Godot's does: only the copy of what could not be read stays).
        public void DropRecovery(string path = RECOVERY_PATH) => saves.Drop(path);

        /// The BUY COINS orders' file goes (drop_recovery of OrderPath; SaveFiles: not a file this build could not
        /// read, nor one of a newer version, which this run then reads as gone; one a new order went over (D2) goes as
        /// Godot's does).
        public void DropOrder() => saves.Drop(OrderPath, OrdersGate);

        // ------------------------------------------------------------------ DELETE MY DATA

        /// DELETE MY DATA: everything kept here about the account goes (the server is not told: the paid challenge,
        /// if any, refunds itself there). The account's calls still waiting are answered "net" first, never sent
        /// (their callers let go: hello, CHECK LAST PAYMENT and the pages waiting); the settings' (unsigned, no
        /// account's) stay in the queue. Not as in Godot: a recovery code's or orders' file this build could not read
        /// (or a newer one) is not deleted here (SaveFiles: read-only, gone for this run only), unless a new code or
        /// order went over it this run (D2: the file is then the game's again). The port of
        /// settings_account.gd run_delete must run erase_files and CarryOver.EraseCopies after this in the same flow,
        /// as Godot does: they delete it, and from then on the new account's files are written as Godot writes them
        /// (SaveFiles lets a hold go once its file and .bak are gone).
        public void Forget()
        {
            List<Job> waiting = queue;
            queue = new List<Job>();
            foreach (Job job in waiting)
            {
                if (job.Auth)
                    Answer(job, false, new GDict(), "net");
                else
                    queue.Add(job);
            }
            Paid = new GDict();
            off = null;                              // (.. nor for a /cancel still without its answer: DELETE MY DATA waited for it)
            wdOps.Clear();
            ResultOut.Clear();                       // (its key is gone: nothing can be signed for those votes any more)
            Invites = new List<object>();
            Ledger = new List<object>();
            LedgerMs = -1;
            Tx = new List<object>();
            TxMs = -1;
            TxErr = "";
            OpenList = new List<object>();
            OpenMs = -1;
            ActiveTid = "";
            HelloOk = false;
            Closed = false;
            AccountBlocked = false;
            Full = false;
            Crowded = false;
            helloT = Math.Min(helloT, HELLO_RETRY_S);
            Fresh = false;
            Daily = 0;
            since = 0;
            seen.Clear();
            BonusDue = new GDict();
            Restored = new GDict();                  // (a RESTORE COINS answered "net" just above: nothing to settle)
            Unsure = new GDict();
            settleAsk = false;
            InboxUnread = SupportUnread = -1;        // (the INBOX's and SUPPORT's counts: not in Godot)
            SetCoins(-1);                            // (and the wallets "--" until the new account's answer)
            DropRecovery(RecoveryPath);
            DropOrder();
            DropKept();
            PaidCoins = 0;
            Bought = -1;                             // (the new account's own answers say it)
            PaidChanged?.Invoke();
            CoinsChanged?.Invoke(Coins);
            InvitesChanged?.Invoke();
            AccountChanged?.Invoke();
        }

        // ------------------------------------------------------------------ helpers (not in Godot)

        /// A Dictionary literal of two keys, in Godot's order.
        static GDict Row(string k1, object v1, string k2, object v2) => new GDict { [k1] = v1, [k2] = v2 };
    }
}
