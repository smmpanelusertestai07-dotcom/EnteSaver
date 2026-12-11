// The coins lane's: what the COINS page and the PAY WITH UPI page say and decide that needs no screen
// (scripts/lobby_coins.gd and scripts/lobby_buy.gd on main): their words, the wallets' and the total's texts, the
// payments' check notes, why the server closed a part (closed_words), the pack cards' piles (pile_of), the
// PAY page's clock and price line, its end states and the DOWNLOAD QR file's name. The pages
// (WolfArena.UI: Screens/Coins) build from these.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public static class CoinsTexts
    {
        // ------------------------------------------------------------------ lobby_buy.gd

        /// RED_S: the PAY page's clock turns red under this many seconds.
        public const int RED_S = 30;
        /// SAVE_DIR: DOWNLOAD QR's folder in the phone's Pictures folder.
        public const string SAVE_DIR = "WolfArena";
        /// LEAVE_TEXT: what BACK and CANCEL ask on the PAY page.
        public const string LEAVE_TEXT = "If you already paid, your coins will still be added automatically.";
        public const string BUY_TITLE = "BUY COINS";
        public const string CREATING = "CREATING ORDER...";
        public const string PAY_TITLE = "PAY WITH UPI";
        public const string NO_QR = "NO QR: TRY AGAIN";
        public const string HOW = "Scan with any UPI app (GPay, PhonePe, Paytm...)";
        public const string ORDER_FMT = "ORDER %s";
        public const string VALID_FOR = "QR VALID FOR";
        public const string DOWNLOAD = "DOWNLOAD QR";
        public const string WAITING = "WAITING FOR YOUR PAYMENT...";
        public const string SAVED = "QR SAVED TO GALLERY - open your UPI app > Scan > upload from gallery";
        public const string SCREENSHOT = "TAKE A SCREENSHOT INSTEAD";
        public const string RECEIVED_FMT = "PAYMENT RECEIVED  +%d COINS";
        public const string FAILED = "PAYMENT FAILED";
        public const string EXPIRED = "QR EXPIRED";
        public const string HAVE_FMT = "YOU HAVE %s COINS";
        public const string DONE = "DONE";
        public const string TRY_AGAIN = "TRY AGAIN";
        public const string STAY = "STAY";

        /// clock: "mm:ss" of a number of seconds (never below 0).
        public static string Clock(long s)
        {
            s = Math.Max(s, 0);
            return GStr.Format("%02d:%02d", s / 60, s % 60);
        }

        /// price_line: "₹100.00 · 100 COINS".
        public static string PriceLine(GDict order) =>
            GStr.Format("₹%s · %d COINS", GV.Str(order.Get("inr", "")), GV.Int(order.Get("coins", 0L)));

        /// ask_leave's question: BACK's (LEAVE PAYMENT?, LEAVE) or CANCEL's (CANCEL PAYMENT?, CANCEL PAYMENT).
        public static string LeaveTitle(bool cancel) => cancel ? "CANCEL PAYMENT?" : "LEAVE PAYMENT?";

        public static string LeaveOk(bool cancel) => cancel ? "CANCEL PAYMENT" : "LEAVE";

        /// show_end's words for an order's end: PAYMENT RECEIVED  +N COINS, PAYMENT FAILED, else QR EXPIRED.
        public static string EndText(string state, GDict order)
        {
            if (state == "paid")
                return GStr.Format(RECEIVED_FMT, GV.Int(order.Get("coins", 0L)));
            return state == "failed" ? FAILED : EXPIRED;
        }

        /// save_qr's file: "WolfArena-<oid>.png" ("WolfArena-QR.png" for an order with no oid).
        public static string QrFileName(GDict order) => GStr.Format("WolfArena-%s.png", GV.Str(order.Get("oid", "QR")));

        /// save_qr's part of the screen (the white square's rectangle, clipped to the shot, Rect2i's truncation): false
        /// when less than 32 px of it either way is on the screen.
        public static bool QrCrop(double x, double y, double w, double h, int shotW, int shotH, out int cx, out int cy, out int cw, out int ch)
        {
            double x0 = Math.Max(x, 0.0), y0 = Math.Max(y, 0.0);
            double x1 = Math.Min(x + w, shotW), y1 = Math.Min(y + h, shotH);
            if (x1 <= x0 || y1 <= y0)
            {
                cx = cy = cw = ch = 0;                   // (no intersection: Rect2())
                return false;
            }
            cx = (int)x0;
            cy = (int)y0;
            cw = (int)(x1 - x0);
            ch = (int)(y1 - y0);
            return cw >= 32 && ch >= 32;
        }

        // ------------------------------------------------------------------ lobby_coins.gd

        /// OFF_BOTH: adding coins and withdrawals both switched off, in one sentence.
        public const string OFF_BOTH = "ADDING COINS AND WITHDRAWALS ARE SWITCHED OFF FOR NOW. YOUR COINS AND DIAMONDS ARE SAFE.";
        public const string PAGE_TITLE = "COINS";
        /// What the packs' note says when no payment is being checked.
        public const string PAY_NOTE = "PAY WITH ANY UPI APP. COINS ARE FOR ENTRY FEES: ONLY DIAMONDS CAN BE WITHDRAWN.";
        public const string FOUND = "PAYMENT FOUND: COINS ADDED";
        public const string NOT_FOUND = "NO NEW PAYMENT YET: IF YOU PAID, YOUR COINS COME AUTOMATICALLY";
        public const string TOTAL_HOW = "COINS + DIAMONDS. ENTRY FEES USE YOUR COINS FIRST, THEN YOUR DIAMONDS.";
        public const string TX_TITLE = "TRANSACTIONS";
        public const string TX_SUB = "COINS AND DIAMONDS, IN AND OUT";
        public const string WIN_HINT = "WIN DIAMONDS IN PAID CUSTOM ROOMS";
        public const string WIN_HINT_SUB = "The winners of a paid match share its prize pool as diamonds. Diamonds can be withdrawn to your UPI ID.";
        public const string ADD_HEAD = "ADD COINS";

        /// open_page's note while the orders not finished are asked about: "CHECKING 2 UNFINISHED PAYMENTS...".
        public static string CheckingNote(long n) => GStr.Format("CHECKING %d UNFINISHED PAYMENT%s...", n, n == 1 ? "" : "S");

        /// .. and once check_orders answered: how many of them it found paid.
        public static string CheckedNote(long paidN) => paidN > 0 ? FOUND : NOT_FOUND;

        /// deposit_text / win_text: what a wallet holds as the pages write it ("--" until the server said both).
        public static string DepositText(ServerApi api) => api.WalletText(api.DepositCoins);

        public static string WinText(ServerApi api) => api.WalletText(api.WinCoins);

        /// The total under the wallets: "TOTAL  250".
        public static string TotalText(ServerApi api) => "TOTAL  " + api.WalletText(api.TotalCoins());

        /// Why the server cannot be used from this page (CoinsOffline; "" when it can).
        public static string OfflineNote(ServerApi api)
        {
            if (api.Full)
                return api.FullText();
            if (api.AccountBlocked)
                return GStr.Format("%s: ITS COINS AND ONLINE PLAY ARE OFF UNTIL IT IS UNBLOCKED", ServerApi.ErrText("blocked"));
            if (api.Closed)
                return GStr.Format("%s: THIS PHONE'S RECOVERY CODE WAS USED ON ANOTHER PHONE, SO ITS COINS ARE THERE NOW", ServerApi.ErrText("closed"));
            if (api.Coins < 0)
                return GStr.Format("%s: YOUR COINS AND DIAMONDS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS", ServerApi.NO_ANSWER);
            return "";
        }

        /// closed_words: why the parts `whats` are closed, in one text: the maintenance's (once), else each part's own
        /// sentence when it is switched off (adding coins and withdrawals both off: OFF_BOTH); "" when all are open.
        public static string ClosedWords(ServerApi api, IReadOnlyList<string> whats)
        {
            string maintenance = api.Maintenance();
            if (maintenance != "")
                return maintenance;
            var outList = new List<string>();
            foreach (string w in whats)
            {
                string why = api.ClosedWhy(w);
                if (why != "" && !outList.Contains(why))
                    outList.Add(why);
            }
            string buy = ServerApi.OFF_TEXT["buy"], withdraw = ServerApi.OFF_TEXT["withdraw"];
            if (outList.Contains(buy) && outList.Contains(withdraw))
            {
                outList.RemoveAt(outList.IndexOf(withdraw));
                outList[outList.IndexOf(buy)] = OFF_BOTH;
            }
            return string.Join(" ", outList);
        }

        /// pile_of: the pile pack `i` of `n` shows, from the smallest (0) to the biggest (3), whatever their number.
        public static int PileOf(int i, int n) => n > 1 ? (int)GMath.Clampi(i * 4 / Math.Max(n, 1), 0, 3) : 1;

        /// A pack card's coins: "100 COINS".
        public static string PackCoins(GDict pack) => GStr.Format("%d COINS", GV.Int(pack.Get("coins", 0L)));

        /// The packs' grid: 4 in a row, more on a second row.
        public static int PackColumns(int n) => (int)GMath.Clampi(n, 1, 4);
    }
}
