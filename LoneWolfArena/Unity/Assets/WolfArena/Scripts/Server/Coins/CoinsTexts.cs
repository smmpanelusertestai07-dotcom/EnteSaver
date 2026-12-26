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
        /// PayNote's words back in the game after the QR's end, until the server answered (PayWatch.Checking).
        public const string CHECKING = "CHECKING YOUR PAYMENT...";
        public const string SAVED = "QR SAVED TO GALLERY - open your UPI app > Scan > upload from gallery";
        public const string SCREENSHOT = "TAKE A SCREENSHOT INSTEAD";
        public const string RECEIVED_FMT = "PAYMENT RECEIVED  +%s";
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

        /// A number of coins: "1 COIN", "100 COINS" (not in Godot, whose smallest pack has many).
        public static string Coins(long n) => GStr.Format(n == 1 ? "%d COIN" : "%d COINS", n);

        /// price_line: "₹100.00 · 100 COINS".
        public static string PriceLine(GDict order) =>
            GStr.Format("₹%s · %s", GV.Str(order.Get("inr", "")), Coins(GV.Int(order.Get("coins", 0L))));

        /// PayEndSub, under PAYMENT RECEIVED: "YOU HAVE 210 COINS".
        public static string HaveText(ServerApi api)
        {
            string n = DepositText(api);
            return n == "1" ? "YOU HAVE 1 COIN" : GStr.Format(HAVE_FMT, n);
        }

        /// ask_leave's question: BACK's (LEAVE PAYMENT?, LEAVE) or CANCEL's (CANCEL PAYMENT?, CANCEL PAYMENT).
        public static string LeaveTitle(bool cancel) => cancel ? "CANCEL PAYMENT?" : "LEAVE PAYMENT?";

        public static string LeaveOk(bool cancel) => cancel ? "CANCEL PAYMENT" : "LEAVE";

        /// show_end's words for an order's end: PAYMENT RECEIVED  +N COINS, PAYMENT FAILED, else QR EXPIRED.
        public static string EndText(string state, GDict order)
        {
            if (state == "paid")
                return GStr.Format(RECEIVED_FMT, Coins(GV.Int(order.Get("coins", 0L))));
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

        // ------------------------------------------------------------------ the test-world build with money (not in Godot)

        /// This is the test app whose coins are test coins (TestWorldBuild.MoneyOn; a test may set it): its shop takes real rupees all
        /// the same, for the payment service has no test payments, and its world pays nothing out. The pages say both.
        public static bool TestMoney = TestWorldBuild.MoneyOn;

        /// On the COINS page over the packs and on the PAY page beside the QR ("" in every other build).
        public static string RealMoneyLine() => TestMoney ? REAL_MONEY : "";

        public const string REAL_MONEY = "THIS IS A TEST APP, BUT BUYING TAKES REAL MONEY. 1 RUPEE IS ENOUGH TO TRY.";

        /// On top of WITHDRAW ("" in every other build).
        public static string NothingPaidLine() => TestMoney ? NOTHING_PAID : "";

        public const string NOTHING_PAID = "TEST APP: NOTHING IS PAID OUT.";

        /// What the pages of a withdrawal say there in the place of WITHDRAW_HOW, WITHDRAW_NEXT and the question's words, which
        /// promise a payment.
        public const string TEST_HOW = "Only diamonds (prizes of paid matches) can be withdrawn, not coins. In this test app no money is sent: soon after your request it is REJECTED and your diamonds come back. TRANSACTIONS shows it.";
        public const string TEST_NEXT = "Test app: no money is sent. Soon this request is REJECTED and your diamonds come back. TRANSACTIONS shows it.";
        public const string TEST_ASK_FMT = "₹%d to %s. Test app: no money is sent, and your diamonds come back soon.";

        /// The DIAMONDS card's line, the packs' note and the hint about diamonds, which promise a payment in every other build.
        public static string WinSub() => TestMoney ? "TEST APP: NOTHING IS PAID OUT" : "YOU CAN WITHDRAW THESE";

        public static string PayNote() => TestMoney ? TEST_PAY_NOTE : PAY_NOTE;

        public const string TEST_PAY_NOTE = "PAY WITH ANY UPI APP. COINS ARE FOR ENTRY FEES. IN THIS TEST APP NOTHING IS PAID OUT.";

        public static string WinHintSub() => TestMoney ? TEST_WIN_HINT_SUB : WIN_HINT_SUB;

        public const string TEST_WIN_HINT_SUB = "The winners of a paid match share its prize pool as diamonds. In this test app nothing is paid out.";

        /// TRANSACTIONS' note of a request that waits (the server's says that it waits to be paid).
        public const string TEST_WAITS = "Test app: no money is sent. Your diamonds come back soon.";

        /// Whom a player tells when his coins do not come: nobody answers SUPPORT in the test world, and it has no address to write to.
        public const string TEST_TELL = "TEST APP: TELL THE PERSON WHO GAVE YOU THE APP.";
        public const string TEST_UTR = "Did you pay? Keep the UTR number.";

        /// PayEndSure, under PAYMENT FAILED and QR EXPIRED: LEAVE_TEXT, and there also whom he tells.
        public static string SureText() => TestMoney ? LEAVE_TEXT + "\n" + TEST_SURE : LEAVE_TEXT;

        public const string TEST_SURE = "Paid, but no coins after 10 minutes? Tell the person who gave you the app. Keep the UTR number.";

        // ------------------------------------------------------------------ while no money part shows (not in Godot)

        /// `text` as it stands while some money part shows (ServerApi.MoneyShown); while none does, the same sentence about the coins
        /// alone: what is switched off is not named either (the owner's rule W03; gap_doors.txt).
        public static string Said(ServerApi api, string text) => api != null && !api.MoneyShown() ? CoinsAlone(text) : text;

        /// "Your coins and diamonds are ..." -> "Your coins are ...".
        public static string CoinsAlone(string text) => text.Replace(" AND DIAMONDS", "").Replace(" and diamonds", "");

        /// The COINS card's line while no money part shows: what the coins are for (FOR ENTRY FEES) names one.
        public const string COINS_SAFE = "SAFE ON THE GAME'S SERVER";

        // ------------------------------------------------------------------ ARE YOU 18 OR OLDER? (not in Godot: gap_doors.txt)

        public const string ADULT_ASK = "ARE YOU 18 OR OLDER?";
        public const string ADULT_YES = "YES";
        public const string ADULT_NO = "NO";

        /// Why it is asked, by what the player is about to do (`what`: the server's "buy", "withdraw" or "paid"); nothing in it speaks
        /// for either answer.
        public static string AdultWhy(string what) =>
            (what == "buy" ? "Adding coins is" : what == "withdraw" ? "Withdrawing is" : "Rooms with an entry fee are")
            + " only for players of 18 or older. The rest of the game is open to you either way.";

        /// YES could not be told to the server: why, and that nothing is kept.
        public static string AdultNoAnswer(string err, GDict data) => string.IsNullOrEmpty(err) || err == "net" ? ADULT_NOT_SENT : ServerApi.ErrText(err, data);

        public const string ADULT_NOT_SENT = "SERVER NOT REACHABLE: YOUR ANSWER IS NOT KEPT. TRY AGAIN, OR LATER.";

        // ------------------------------------------------------------------ lobby_coins.gd

        /// OFF_BOTH: adding coins and withdrawals both switched off, in one sentence.
        public const string OFF_BOTH = "ADDING COINS AND WITHDRAWALS ARE SWITCHED OFF FOR NOW. YOUR COINS AND DIAMONDS ARE SAFE.";
        public const string PAGE_TITLE = "COINS";
        /// What the packs' note says when no payment is being checked.
        public const string PAY_NOTE = "PAY WITH ANY UPI APP. COINS ARE FOR ENTRY FEES: ONLY DIAMONDS CAN BE WITHDRAWN.";
        public const string FOUND = "PAYMENT FOUND: COINS ADDED";
        public const string NOT_FOUND = "NO NEW PAYMENT YET: IF YOU PAID, YOUR COINS COME AUTOMATICALLY";
        public const string NOT_CHECKED = "COULD NOT CHECK YOUR PAYMENT: SERVER NOT REACHABLE";
        public const string TOTAL_HOW = "COINS + DIAMONDS. ENTRY FEES USE YOUR COINS FIRST, THEN YOUR DIAMONDS.";
        public const string TX_TITLE = "TRANSACTIONS";
        public const string TX_SUB = "COINS AND DIAMONDS, IN AND OUT";
        public const string WIN_HINT = "WIN DIAMONDS IN PAID CUSTOM ROOMS";
        public const string WIN_HINT_SUB = "The winners of a paid match share its prize pool as diamonds. Diamonds can be withdrawn to your UPI ID.";
        public const string ADD_HEAD = "ADD COINS";

        /// open_page's note while the orders not finished are asked about: "CHECKING 2 UNFINISHED PAYMENTS...".
        public static string CheckingNote(long n) => GStr.Format("CHECKING %d UNFINISHED PAYMENT%s...", n, n == 1 ? "" : "S");

        /// .. and once check_orders answered: how many of them it found paid (`unheard`, not in Godot: how many the server said nothing
        /// about, ServerApi.OrdersUnheard: nobody knows then whether a payment came).
        public static string CheckedNote(long paidN, long unheard = 0) => paidN > 0 ? FOUND : unheard > 0 ? NOT_CHECKED : NOT_FOUND;

        /// deposit_text / win_text: what a wallet holds as the pages write it ("--" until the server said both).
        public static string DepositText(ServerApi api) => api.WalletText(api.DepositCoins);

        public static string WinText(ServerApi api) => api.WalletText(api.WinCoins);

        /// The total under the wallets: "TOTAL  250".
        public static string TotalText(ServerApi api) => "TOTAL  " + api.WalletText(api.TotalCoins());

        /// Our mail address, the one line of the game that has it ("" while there is none yet; no release is made without one). Made by
        /// server/tools/legal.mjs from server/site/brand.json, as the PRIVACY POLICY's: never by hand.
        public const string CONTACT = "";
        /// Where a player writes to when the game itself cannot help him (an account that moved), as a sentence says it: the address, or
        /// where he finds it while this build has none.
        public const string WRITE_TO = CONTACT == "" ? "THE ADDRESS ON OUR WEBSITE" : CONTACT;

        /// The old phone's line once its coins went to another one: where they are and (not in Godot: gap_doors.txt) what to do when
        /// this player did not do it, and how this phone starts new when he did.
        public const string MOVED_TEXT = "THIS PHONE'S RECOVERY CODE WAS USED ON ANOTHER PHONE: ITS COINS ARE THERE NOW.\n"
            + "NOT YOU? DELETE NOTHING HERE. WRITE TO " + WRITE_TO + " TODAY, WITH YOUR PLAYER ID (SETTINGS, ACCOUNT).\n"
            + "WAS IT YOU? DELETE MY DATA, ON THE SAME PAGE, STARTS NEW HERE.";

        /// .. and in the test-world build with money, which has no address: whom he tells (TEST_TELL).
        public static string MovedText() => TestMoney ? MOVED_TEXT.Replace("WRITE TO " + WRITE_TO, "TELL THE PERSON WHO GAVE YOU THE APP") : MOVED_TEXT;

        /// Why the server cannot be used from this page (CoinsOffline; "" when it can).
        public static string OfflineNote(ServerApi api)
        {
            if (api.NoAccount)
                return api.NoAccountText();
            if (api.AccountBlocked)
                return GStr.Format("%s: ITS COINS AND ONLINE PLAY ARE OFF UNTIL IT IS UNBLOCKED", ServerApi.ErrText("blocked"));
            if (api.Closed)
                return MovedText();
            if (api.Coins < 0 && api.HelloWhy != "")
                return api.HelloWhy;                     // (not in Godot: a name or a date the player puts right)
            if (api.Coins < 0)
                return GStr.Format("%s: %s", api.NoAnswerText(), Said(api, "YOUR COINS AND DIAMONDS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS"));
            return "";
        }

        /// The money parts, each on its own switch (the owner's rule W03, not in Godot, which shows all of them always: a money part
        /// that is switched off is hidden, not greyed). All of them show while the paid rooms do (`paidShown`: RoomTexts.PaidShown),
        /// a closed one then says why, as in Godot. Without the paid rooms ADD COINS and the packs with their BUY show while the
        /// server sells coins (`buyOn`: ServerApi.Feature("buy")) ..
        public static bool AddShown(bool paidShown, bool buyOn, bool callsOn) => paidShown || (callsOn && buyOn);

        /// .. and the DIAMONDS with their WITHDRAW for a player who owns some (`owns`: ServerApi.OwnsDiamonds), also while
        /// withdrawals are switched off: he sees that they are there, and WITHDRAW says why it waits. `callsOn`
        /// (RoomTexts.PaidCallsOn): this build may make the money calls to its server; a player build shows no money before that.
        public static bool DiamondsShown(bool paidShown, bool owns, bool callsOn) => paidShown || (callsOn && owns);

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
        public static string PackCoins(GDict pack) => Coins(GV.Int(pack.Get("coins", 0L)));

        /// The packs' grid: 4 in a row, more on a second row.
        public static int PackColumns(int n) => (int)GMath.Clampi(n, 1, 4);

        /// waiting_code: whether a recovery code waits on this phone to be written down (the coin pill's dot, the
        /// COINS page's RECOVERY CODE box).
        public static bool WaitingCode(ServerApi api)
        {
            ICloudLink cloud = api.Cloud;
            return cloud != null && cloud.MyId != "" && api.KeptRecovery(cloud.MyId) != "";
        }

        /// PillFx._on_added's toast (a payment found paid: ServerApi.CoinsAdded): "+N COINS ADDED" ..
        public static string AddedText(long n) => "+" + Coins(n) + " ADDED";

        /// .. over this line (the toast's tap opens the COINS page). The toast itself is the lobby lane's (LobbyNet.toast).
        public const string ADDED_CAPTION = "YOUR PAYMENT CAME THROUGH";

        /// The SERVER IS FULL notice's title (PillFx._on_full: said once a run over the bare lobby).
        public const string FULL_TITLE = "SERVER IS FULL";

        /// The same notice when it is not full but makes no account on this phone's network today (ServerApi.Crowded; not in Godot:
        /// gap_doors.txt).
        public const string CROWDED_TITLE = "MANY NEW PLAYERS TODAY";
        public const string CROWDED_NOTE = "Many new players joined on this network today, so this phone cannot play online yet. "
            + "Try again tomorrow, or with another network: mobile data, or another Wi-Fi. The game also asks again by itself.\n\nTRAINING still works.";

        public static string NoAccountTitle(ServerApi api) => api.Crowded ? CROWDED_TITLE : FULL_TITLE;

        public static string NoAccountNote(ServerApi api) => api.Crowded ? CROWDED_NOTE : FullNote(api);

        /// full_note: the SERVER IS FULL notice's text, with the server's own limit. Not as Godot: its first sentence no longer
        /// calls the game a private test (gap_money.txt SERVER IS FULL), and (OWNER CHANGE 15 Dec: PLAY WITHOUT INTERNET is
        /// hidden) its last one, Godot's "PRACTICE and PLAY WITHOUT INTERNET still work.", says TRAINING, the lobby's own word.
        public static string FullNote(ServerApi api) =>
            GStr.Format("The server has room for %d players, and every spot is taken. The game asks again the next time it starts.\n\nTRAINING still works.",
                GV.Int(api.Cfg.Get("max_accounts", ServerApi.MAX_ACCOUNTS)));

        // ------------------------------------------------------------------ TRANSACTIONS (open_tx, TxFollow, tx_row)

        /// TX_CHIPS: the filter chips, [key, words]: ALL, ADDED (coins bought, bonuses), MATCHES (entry fees, prizes,
        /// refunds), WITHDRAWALS.
        public static readonly IReadOnlyList<string[]> TX_CHIPS = new[]
        {
            new[] { "all", "ALL" }, new[] { "added", "ADDED" }, new[] { "matches", "MATCHES" }, new[] { "withdrawals", "WITHDRAWALS" },
        };
        /// TX_REASON_LINES: a row's words wrap on this many lines, then end at a word with "…".
        public const int TX_REASON_LINES = 2;

        /// TxFollow.fill's empty list: LOADING... until GET /v1/tx answered (tx_ms), then NO TRANSACTIONS YET.
        public static string TxEmptyText(long txMs) => txMs < 0 ? "LOADING..." : "NO TRANSACTIONS YET";

        /// tx_row's `credited`: the row's coins came (no state: a ledger row; a buy's "paid"); else its amounts are grey.
        public static bool TxCredited(GDict e)
        {
            string state = GV.Str(e.Get("state", ""));
            return state == "" || state == "paid";
        }

        /// _tx_amount's number: "+80", "-20", "0".
        public static string TxAmount(long n) => n != 0 ? GStr.Format("%+d", n) : "0";

        /// tx_row's order line (TxOrder): "ORDER ID WA..  ·  UTR 4321..  ·  ₹100" ("" for a row with no order).
        public static string TxOrderLine(GDict e)
        {
            if (!(e.Get("order") is GDict o) || o.IsEmpty())
                return "";
            var bits = new List<string> { GStr.Format("ORDER ID %s", GV.Str(o.Get("oid", ""))) };
            if (GV.Str(o.Get("utr", "")) != "")
                bits.Add(GStr.Format("UTR %s", GV.Str(o["utr"])));
            if (GV.Str(o.Get("inr", "")) != "")
                bits.Add(GV.Str(o["inr"]));
            return string.Join("  ·  ", bits);
        }

        /// tx_row's withdrawal note (TxNote): "NOTE: <the operator's note>" ("" none; a request that waits in the test-world build
        /// with money: TEST_WAITS).
        public static string TxNote(GDict e)
        {
            if (!(e.Get("withdrawal") is GDict wd) || wd.IsEmpty() || GV.Str(wd.Get("note", "")) == "")
                return "";
            return GStr.Format("NOTE: %s", TestMoney && GV.Str(wd.Get("state", "")) == "requested" ? TEST_WAITS : GV.Str(wd["note"]));
        }

        /// Whether a row is a rejected withdrawal (its note is red).
        public static bool TxRejected(GDict e) => e.Get("withdrawal") is GDict wd && !wd.IsEmpty() && GV.Str(wd.Get("state", "")) == "rejected";

        /// tx_row's pill: a buy's status (node TxStatus: PAID, PENDING, FAILED, EXPIRED; a ledger row's is PAID), else a
        /// withdrawal's state (node TxState: REQUESTED, PAID, REJECTED); "" for none.
        public static string TxPill(GDict e, out string node)
        {
            string state = GV.Str(e.Get("state", ""));
            if (GV.Str(e.Get("kind", "")) == "buy")
            {
                node = "TxStatus";
                return ServerApi.TxStatus(state != "" ? state : "paid");
            }
            if (e.Get("withdrawal") is GDict wd && !wd.IsEmpty())
            {
                node = "TxState";
                return ServerApi.WdStateText(GV.Str(wd.Get("state", "")));
            }
            node = "";
            return "";
        }

        /// status_pill's colour: "green" (PAID), "accent" (PENDING, REQUESTED), else "bad" (FAILED, EXPIRED, REJECTED).
        public static string PillTone(string text) => text == "PAID" ? "green" : (text == "PENDING" || text == "REQUESTED" ? "accent" : "bad");

        // ------------------------------------------------------------------ WITHDRAW (open_withdraw, withdraw_fill, withdraw_done)

        /// WITHDRAW_FORM_W: the form's width whatever the server offers.
        public const float WITHDRAW_FORM_W = 640f;
        /// AMOUNT_ROW: amounts that still fit one row of 200 px chips ..
        public const int AMOUNT_ROW = 3;
        /// AMOUNT_COLS: .. more: rows of this many chips, as wide as the form allows.
        public const int AMOUNT_COLS = 4;
        public const string WITHDRAW_TITLE = "WITHDRAW";
        public const string UPI_HINT = "NAME@BANK";
        public const int UPI_MAX = 60;
        public const string SENDING = "SENDING...";

        // SEND COINS on a friend's card (not in Godot): ServerApi.GiftLimits and Gift.
        public const string GIFT_TITLE = "SEND COINS";
        public const string GIFT_ADDED = "ONLY COINS YOU ADDED CAN BE SENT.";
        public const string GIFT_AGAIN = "NO ANSWER FROM THE SERVER. SEND THE SAME AGAIN: THE COINS GO ONLY ONCE.";

        /// <summary>How many coins can go now (`limits`: GET /v1/gift/limits' answer): what may be sent, up to what is left of the day.</summary>
        public static long GiftCan(GDict limits) =>
            GiftWhy(limits) != "" ? 0 : Math.Max(0, Math.Min(GiftNum(limits, "sendable"), GiftNum(limits, "left")));

        /// <summary>SEND COINS' line under the friend's name: how many coins can go now, or why none can.</summary>
        public static string GiftNote(GDict limits)
        {
            string why = GiftWhy(limits);
            return why != "" ? GiftErrText(why, limits) : "YOU CAN SEND " + Coins(GiftCan(limits)) + " NOW. " + GIFT_ADDED;
        }

        public static string GiftQuestion(long n, string who) => "SEND " + Coins(n) + " TO " + who + "? SENT COINS DO NOT COME BACK.";

        public static string GiftSent(long n, string who) => Coins(n) + " SENT TO " + who + ".";

        /// <summary>Why a gift was not made (the server's codes: server/src/gift.js), in plain words; `data`: the answer ("until": unix ms).</summary>
        public static string GiftErrText(string err, GDict data)
        {
            long until = GiftNum(data, "until");
            string from = until > 0 ? " YOU CAN SEND FROM " + ServerApi.IstText(until) + "." : "";
            switch (err)
            {
                case "new": return "A NEW ACCOUNT CANNOT SEND COINS YET." + from;
                case "held": return "COINS YOU ADDED WAIT A WHILE BEFORE THEY CAN BE SENT." + from;
                case "restored": return "YOUR COINS CAME TO THIS PHONE A SHORT TIME AGO." + from;
                case "bought":
                case "deposit": return "NOT ENOUGH COINS TO SEND. " + GIFT_ADDED;
                case "cap": return "THAT IS MORE THAN YOU CAN STILL SEND TODAY.";
                case "to_full": return "THIS PLAYER CANNOT GET MORE COINS TODAY.";
                case "to": return "THIS PLAYER CANNOT GET COINS.";
                case "nosend": return "SENDING COINS IS SWITCHED OFF FOR YOUR ACCOUNT.";
                case "off": return ServerApi.OFF_TEXT["gift"];
                case "amount":
                case "op":
                case "state": return "NOTHING WAS SENT. TRY AGAIN.";
                case "maintenance": return ServerApi.ErrText(err, data);
                default: return ServerApi.NoWord(err) ? GIFT_AGAIN : ServerApi.ErrText(err, data);
            }
        }

        static string GiftWhy(GDict limits) => limits == null ? "server" : limits.Get("why") as string ?? "";

        static long GiftNum(GDict d, string key) => d != null && GV.IsNum(d.Get(key)) ? GV.Int(d.Get(key)) : 0;
        public const string WITHDRAW_HOW = "Only diamonds (prizes of paid matches) can be withdrawn, not coins. We check each request and pay it by hand to your UPI ID within 7 days. TRANSACTIONS shows its state: REQUESTED, then PAID, or REJECTED with the reason (the diamonds come back).";
        public const string WITHDRAW_NEXT = "We check it and pay it by hand to this UPI ID within 7 days. TRANSACTIONS shows when it is PAID.";

        /// withdraw_done's last line: what happens now to the request (`wd`: ServerApi.CleanWithdrawal's); one that was answered before
        /// this phone read of it has the operator's note there (not in Godot: gap_money.txt ASKED TWICE).
        public static string WithdrawNext(GDict wd) =>
            GV.Str(wd.Get("state", "")) == "requested" ? (TestMoney ? TEST_NEXT : WITHDRAW_NEXT) : TxNote(new GDict { ["withdrawal"] = wd });

        /// pick_amount: the amount WITHDRAW starts on: the one picked before when the server still offers it and the
        /// diamonds cover it, else the first one they cover, else the smallest (have: the diamonds, -1 not known); 0
        /// when none is offered.
        public static long PickAmount(IReadOnlyList<object> amounts, long picked, long have)
        {
            if (amounts.Count == 0)
                return 0;
            bool offered = false;
            foreach (object n in amounts)
                offered |= GV.Int(n) == picked;
            if (offered && (have < 0 || picked <= have))
                return picked;
            foreach (object n in amounts)
            {
                if (have < 0 || GV.Int(n) <= have)
                    return GV.Int(n);
            }
            return GV.Int(amounts[0]);
        }

        /// amount_line: what an amount's chip says under it: its rupees (DIAMOND_INR a diamond; nothing while a coin
        /// sells for less: `priced` false), or how many diamonds it still needs.
        public static string AmountLine(long n, long have, bool priced = true)
        {
            if (have >= 0 && have < n)
                return GStr.Format("NEED %d MORE", n - have);
            return priced ? GStr.Format("= ₹%d", n * ServerApi.DIAMOND_INR) : "";
        }

        /// need_line: the line under the amounts when the diamonds cover none of them ("" when they cover one, or while
        /// they are not known: the server says then).
        public static string NeedLine(IReadOnlyList<object> amounts, long have)
        {
            if (have < 0 || amounts.Count == 0 || have >= GV.Int(amounts[0]))
                return "";
            return NeedText(GV.Int(amounts[0]));
        }

        /// The line under the amounts when this account has not bought enough coins yet to withdraw, in the words of the server's
        /// refusal (ServerApi.WithdrawErr of 402 "buy"): `min` the rupees it needs (ServerApi.WithdrawMinBought), `bought` those it
        /// has (ServerApi.Bought); "" when it has them, for 0 (no such rule) and while either is not known (-1: the server says
        /// then). Not in Godot (gap_money.txt THE MINIMUM BEFORE A WITHDRAWAL).
        public static string BuyFirstLine(long min, long bought)
        {
            if (min <= 0 || bought < 0 || bought >= min)
                return "";
            return bought > 0 ? GStr.Format(ServerApi.WITHDRAW_BUY_MORE_FMT, min - bought) : GStr.Format(ServerApi.WITHDRAW_BUY_FMT, min);
        }

        /// WITHDRAW_HOW with what must be bought first after its first sentence (`min` as BuyFirstLine's: 0 none, -1 without the
        /// number). Not in Godot.
        public static string WithdrawHow(long min)
        {
            string how = TestMoney ? TEST_HOW : WITHDRAW_HOW;
            if (min == 0)
                return how;
            int first = how.IndexOf(". ", StringComparison.Ordinal) + 1;
            return how.Substring(0, first)
                + (min > 0 ? GStr.Format(WITHDRAW_BOUGHT_FMT, min) : WITHDRAW_BOUGHT) + how.Substring(first);
        }

        const string WITHDRAW_BOUGHT_FMT = " To withdraw, you must have bought coins for at least ₹%d in all.";
        const string WITHDRAW_BOUGHT = " To withdraw, you must have bought coins before.";

        /// "YOU NEED 100 DIAMONDS TO WITHDRAW".
        public static string NeedText(long amount) => GStr.Format("YOU NEED %d DIAMONDS TO WITHDRAW", amount);

        /// amount_cols: the columns of WITHDRAW's amounts: one row up to AMOUNT_ROW, else AMOUNT_COLS.
        public static int AmountCols(int n) => n <= AMOUNT_ROW ? (int)GMath.Clampi(n, 1, AMOUNT_ROW) : AMOUNT_COLS;

        /// WITHDRAW's question: "WITHDRAW 100 DIAMONDS?" ..
        public static string WithdrawAsk(long amount) => GStr.Format("WITHDRAW %d DIAMONDS?", amount);

        /// .. and its text.
        public static string WithdrawAskText(long amount, string upi) =>
            GStr.Format(TestMoney ? TEST_ASK_FMT : "₹%d to %s. We check your request and pay it by hand within 7 days; its state shows in TRANSACTIONS.",
                amount * ServerApi.DIAMOND_INR, upi);

        /// WithdrawRate: "100 DIAMONDS = ₹100" (the smallest amount offered).
        public static string WithdrawRate(long low) => GStr.Format("%d DIAMONDS = ₹%d", low, low * ServerApi.DIAMOND_INR);

        /// withdraw_done's amount (WithdrawCoins): "100 DIAMONDS  =  ₹100".
        public static string WithdrawAmountText(long amount) => GStr.Format("%d DIAMONDS  =  ₹%d", amount, amount * ServerApi.DIAMOND_INR);

        // ------------------------------------------------------------------ ACCOUNT and RESTORE COINS (_account, restore_popup)

        /// RESTORE_MINE: RESTORE COINS waits for a paid room this phone shows (made or joined here: it can be left) ..
        public const string RESTORE_MINE = "YOU ARE IN A PAID ROOM: LEAVE IT, OR WAIT FOR ITS MATCH TO END, THEN RESTORE";
        /// .. RESTORE_HELD_FMT: for one only the server knows (nothing to leave here), with the longest a room holds a fee.
        public const string RESTORE_HELD_FMT = "A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (%d MINUTES AT MOST), THEN RESTORE";
        /// BONUS_BACK_FMT: COINS RESTORED's line when this phone's own welcome bonus went back.
        public const string BONUS_BACK_FMT = "This phone's welcome bonus (%d %s) went back: one welcome bonus per player.";
        public const string ACCOUNT_HEAD = "ACCOUNT";
        /// The player ID before this phone has one.
        public const string NO_ID = "--------";
        public const string SAVED_TITLE = "SAVED YOUR CODE?";
        public const string SAVED_TEXT = "The code is shown only here, once. Without it, coins and diamonds cannot move to a new phone.";
        public const string SAVED_OK = "I SAVED IT";
        /// Beside every recovery code the game shows (not in Godot).
        public const string NEVER_ASKED = "Nobody from the game ever asks for your code.";
        /// Godot's ends in "It is never sent anywhere.": RESTORE COINS sends it to the game's server, which gives the coins
        /// to whoever sends it.
        public const string RECOVERY_WHY = "Write it down to keep your coins and diamonds on a new phone: RESTORE COINS there takes it. Show it to nobody: whoever has it can take them. "
            + NEVER_ASKED;
        /// The code's page that opens by itself (UI's CoinsCode; not in Godot: gap_doors.txt THE RECOVERY CODE COMES BY ITSELF): its title,
        /// its one line and what puts it off, and those of a player with no code on this phone, whom it offers a new one.
        public const string CODE_TITLE = "YOUR RECOVERY CODE";
        public const string CODE_SAFE = "COINS ARE SAFE ONLY WITH THIS CODE. WRITE IT DOWN.";
        public const string CODE_LATER = "LATER";
        public const string CODE_SAFE_YOURS = "COINS ARE SAFE ONLY WITH YOUR RECOVERY CODE.";
        public const string CODE_HAVE = "I HAVE IT";
        /// Not Godot's words (gap_doors.txt), which speak of an old phone alone: the game installed again on the same phone starts a
        /// new account too.
        public const string RESTORE_LINE = "Had coins before, on another phone or before a reinstall? Type that recovery code here.";
        public const string RESTORE_TITLE = "RESTORE COINS";
        public const string RESTORE_TEXT = "Type the recovery code of your old phone: its coins and diamonds move onto this phone, and the old account closes.";
        /// .. and what waits after it (RestoreText).
        public const string RESTORE_WAIT_FMT = "%s open 3 days later.";
        public const string CODE_HINT = "ABCD-EFGH-JKLM";
        public const int CODE_MAX = 18;
        public const string CODE_SHORT = "THE CODE HAS 12 LETTERS, LIKE ABCD-EFGH-JKLM";
        public const string RESTORING = "RESTORING...";
        public const string RESTORED_TITLE = "COINS RESTORED";

        /// What RESTORE COINS says before the code is typed: RESTORE_TEXT and (not in Godot) which of the parts that are switched on wait
        /// three days after it. While no money part shows it names none (Said); in the test-world build with money nothing waits.
        public static string RestoreText(ServerApi api)
        {
            string text = Said(api, RESTORE_TEXT);
            if (!api.MoneyShown() || TestMoney)
                return text;
            var waits = new List<string>();
            if (api.Feature("withdraw"))
                waits.Add("withdrawals");
            if (api.Feature("gift"))
                waits.Add("gifts");
            if (api.Feature("paid"))
                waits.Add("paid rooms");
            if (waits.Count == 0)
                return text;
            string last = waits[waits.Count - 1];
            waits.RemoveAt(waits.Count - 1);
            string all = waits.Count == 0 ? last : string.Join(", ", waits) + " and " + last;
            return text + " " + GStr.Format(RESTORE_WAIT_FMT, GStr.ToUpper(GStr.Left(all, 1)) + all.Substring(1));
        }

        /// restore_wait_text: RESTORE_MINE for a paid room this phone shows (Server.paid), else RESTORE_HELD_FMT with
        /// the longest a room holds a fee (an open one OPEN_MAX_MS, a started one MATCH_MAX_MS): 30 minutes.
        public static string RestoreWaitText(ServerApi api)
        {
            if (!api.Paid.IsEmpty())
                return RESTORE_MINE;
            return GStr.Format(RESTORE_HELD_FMT, Math.Max(ServerApi.OPEN_MAX_MS, ServerApi.MATCH_MAX_MS) / 60000);
        }

        /// restored_text: what COINS RESTORED says: the coins and diamonds on this phone now (`coins`, in all) and, when
        /// the server gave this phone's own welcome bonus back (`bonusBack`), a line that says so.
        public static string RestoredText(long coins, long bonusBack)
        {
            string t = GStr.Format("Your coins and diamonds are on this phone now: %d in all.", coins);
            if (bonusBack > 0)
                t += "\n" + GStr.Format(BONUS_BACK_FMT, bonusBack, bonusBack == 1 ? "coin" : "coins");
            return t;
        }

        /// restore_error: what RESTORE COINS says when the server did not move the coins: the old account in a live
        /// challenge ("busy"), this account in one ("busy" with mine in the answer `data`: restore_wait_text), a
        /// maintenance (NOT AVAILABLE RIGHT NOW and the server's text), the server's own words (CODE NOT FOUND, THIS IS
        /// YOUR OWN CODE ...; this phone's wrong date, which is not the code's fault), or no answer; any other answer:
        /// the code did not work.
        public static string RestoreError(ServerApi api, string err, GDict data = null)
        {
            if (err == "busy")
            {
                bool mine = data != null && data.Get("mine") is bool b && b;
                return mine ? RestoreWaitText(api) : "THAT PHONE IS IN A PAID CHALLENGE: TRY AGAIN WHEN ITS MATCH IS OVER";
            }
            if (err == "maintenance" || err == "off")
                return api.ErrWhy(err);
            string text = ServerApi.ErrText(err, data);
            return ServerApi.KnowsErr(err) || text != ServerApi.NO_ANSWER ? text : "THAT CODE DID NOT WORK";
        }

        // ------------------------------------------------------------------ NOT ENOUGH COINS, the ENTRY FEE question

        public const string NO_COINS_TITLE = "NOT ENOUGH COINS";
        public const string FEE_TITLE = "PAID CHALLENGE";
        /// FEE_RULES: what happens to a paid room's fees (Godot's: "... or no result is agreed.", its players' votes).
        public const string FEE_RULES = "The winners share the prize pool as diamonds. Every fee comes back if the match does not start or has no winner. "
            + "A side that leaves or stays offline for 30 seconds loses.";

        /// NOT ENOUGH COINS's text: with the room's fee when it is known (`need` > 0).
        public static string NotEnoughText(long need) => need > 0
            ? GStr.Format("This room's entry fee is %d coins. Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then join.", need)
            : "Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then try again.";

        /// short_of: whether this player is known to have fewer coins than `fee` (both wallets: an entry fee takes the
        /// coins first, then the diamonds; an unknown count never stops it: the server says so then).
        public static bool ShortOf(ServerApi api, long fee) => api.Coins >= 0 && api.TotalCoins() < fee;

        /// fee_text: a paid room's fee and what happens to it (the room page's PAID chip).
        public static string FeeText(long fee) => GStr.Format("ENTRY FEE %d COINS. %s", fee, FEE_RULES);

        /// fee_split_text: what the diamonds pay of a fee the coins do not cover (the server takes the coins first);
        /// "" when the coins cover it, or when the wallets are not known.
        public static string FeeSplitText(ServerApi api, long fee)
        {
            long dep = api.DepositCoins;
            if (api.Coins < 0 || fee <= 0 || dep >= fee)
                return "";
            if (dep == 0)
                return "You have no coins: the fee comes from your diamonds.";
            return GStr.Format("The fee takes your %d coins and %d diamonds.", dep, fee - dep);
        }

        /// fee_fill's FeeText: what happens to the fees and what the diamonds pay of it.
        public static string FeeQuestion(ServerApi api, long fee)
        {
            string split = FeeSplitText(api, fee);
            return FEE_RULES + (split != "" ? " " + split : "");
        }

        /// fee_fill's FeeLine: "FRIDAY BRAWL  ·  YOU HAVE 30 COINS AND 25 DIAMONDS".
        public static string FeeLine(ServerApi api, GDict card) =>
            GStr.Format("%s  ·  YOU HAVE %s COINS AND %s DIAMONDS", GStr.ToUpper(GV.Str(card.Get("name", "PAID ROOM"))), DepositText(api), WinText(api));

        /// The question's head (FeeHead): "ENTRY FEE 20 COINS".
        public static string FeeHead(long fee) => GStr.Format("ENTRY FEE %d COINS", fee);

        /// FeePool: "PRIZE POOL UP TO 80 DIAMONDS" (every place's fee at most: ServerApi.Pool).
        public static string FeePool(long fee, long size) => GStr.Format("PRIZE POOL UP TO %d DIAMONDS", ServerApi.Pool(fee, size));

        /// The question's OK: "JOIN FOR 20".
        public static string JoinFor(long fee) => GStr.Format("JOIN FOR %d", fee);

        // ------------------------------------------------------------------ the WELCOME BONUS (show_bonus)

        public const string BONUS_TITLE = "WELCOME BONUS";
        public const string BONUS_TEXT = "A welcome gift for your account: coins for the entry fees of PAID CUSTOM rooms, where the winners get diamonds.";
        /// .. and what it says while the paid rooms do not show (not in Godot: gap_doors.txt).
        public const string BONUS_PLAIN = "A welcome gift for your account. Your coins are safe on the game's server.";

        public static string BonusText(bool paidShown) => paidShown ? BONUS_TEXT : BONUS_PLAIN;

        /// BONUS_RULE: RESTORE COINS from an old phone that had its own gives this account's back (one per player).
        public const string BONUS_RULE = "One welcome bonus per player: if you RESTORE COINS from an old phone that had one, you keep that phone's bonus and this one goes back.";

        /// The WELCOME BONUS's amount (BonusAmount): "+10 COINS".
        public static string BonusAmount(long n) => "+" + Coins(n);

        /// check_text: what CHECK LAST PAYMENT says of the last order's state.
        public static string CheckText(bool ok, string state, string err, long n)
        {
            if (!ok)
                return ServerApi.BuyErrText(!string.IsNullOrEmpty(err) ? err : "net");
            switch (state)
            {
                case "paid":
                    return "PAYMENT RECEIVED: +" + Coins(n);
                case "failed":
                    return "PAYMENT FAILED";
                case "expired":
                    return "QR EXPIRED: NO PAYMENT CAME";
            }
            return "NOT PAID YET";
        }
    }
}
