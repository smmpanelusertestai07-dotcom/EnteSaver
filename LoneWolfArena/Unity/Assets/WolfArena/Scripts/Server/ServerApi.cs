// CONTRACT (server lane fills it): Assets/WolfArena/Scripts/Server/ServerApi.cs, assembly WolfArena.Server
// (engine-free; references Core, Core.Crypto, Core.Rules, Save). scripts/server_api.gd one to one: every func becomes a
// PascalCase method with the same parameters (Callable done -> Action<ServerReply>), every static func a
// static method, every signal a C# event, every const the same UPPER_SNAKE name. Listed here: what other lanes
// call first; the server lane adds the rest by the same rule. The HTTP itself is IHttp (WolfArena.Net.UnityHttp
// in the game, a fake in tests).
// Ported from scripts/server_api.gd at the pin 19eeff1, with its 1.14.1 changes at 2e3ed58
// (Tools/ported_from/server.txt). This file: the consts, the
// state, the base (the URL, WA1 signing, the error texts, should_poll, hello_body); ServerApi.Queue.cs: the frame
// (_process, _notification) and the request machine; ServerApi.Account.cs: hello, the lobby's poll, GET /v1/me,
// RESTORE COINS and the coins; ServerApi.Saves.cs: the welcome bonus, the recovery code and DELETE MY DATA (the
// files kept on this phone: SaveFiles.cs, PLAN 2.5's carry-over rules); ServerApi.Config.cs: the runtime settings
// (cfg, GET /v1/status) and their *_why texts; ServerApi.Texts.cs: the coin, rupee and time texts;
// ServerApi.Shop.cs: BUY COINS, the orders kept here, the fees, WITHDRAW, TRANSACTIONS; ServerApi.Rooms.cs: PAID
// CUSTOM's open challenges, a challenge's page (VIEW DETAILS) and the CARDs; ServerApi.Paid.cs: the paid challenge this
// phone is in (CREATE, JOIN, its room followed, START, the beats) and the invites; PaidResult.cs: its result (who
// decides it: IPaidResult; Godot's way, the phones' votes: PhoneVotes).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// One answer of the server as server_api.gd hands it to `done`: ok, the parsed JSON body, the error word ("" when
    /// ok; "net" for no answer); and the HTTP status (0: not sent, or nothing answered).
    public sealed class ServerReply
    {
        public bool Ok;
        public GDict Data = new GDict();
        public string Err = "";
        public int Code;
    }

    /// <summary>
    /// The game's own server (design/SERVER.txt), Godot's autoload "Server": guest accounts by the phone's own key
    /// (Cloud's identity: the account's id is Cloud.my_id, every request is signed with Cloud.sign_text), the COINS
    /// and the PAID CUSTOM challenges. Matches stay phone to phone; the server only keeps what must not live on a
    /// phone (the coin balance, the entry fees it holds, the prize). Off the server (down, over its limit, no
    /// internet) the game plays as before: the coins read "--" (coins == -1), a paid room says SERVER NOT
    /// REACHABLE, free rooms never ask it anything.
    /// ONE QUEUE (request): one call at a time, HTTP_TIMEOUT_S each, JSON in and out. Every call but GET /v1/status
    /// carries X-WA-Id, X-WA-Ts and X-WA-Sig, the RSA signature of signed_text: "WA1", the method, the path with its
    /// query exactly as sent, the time and the SHA-256 (hex) of the body's bytes, one per line. The time is next_ts:
    /// the clock in ms, always above the last one sent.
    /// RUNTIME SETTINGS (Cfg): what the owner changes on the server with no game update, from GET /v1/status's
    /// "cfg", cleaned (clean_cfg: a wrong type, a number out of range or a list too long never reaches a page;
    /// anything missing is the built-in default). Kept in memory only: a new run starts from the built-in defaults
    /// (FEES, PACKS, WITHDRAW_AMOUNTS, ...) until the server answers.
    /// </summary>
    public sealed partial class ServerApi : IServerLink, INoAccountWhy
    {
        // ------------------------------------------------------------------ the consts (server_api.gd, in its order)

        public const string BASE_URL = ServerConfig.BaseUrl;
        /// The server of any other run whose LW_SERVER_URL names none (server_api.gd DEAD_BASE_URL, 1.14.1): a closed
        /// local port, so every call fails at once (ServerConfig.DeadUrl, which BaseUrl() gives such a run).
        public const string DEAD_BASE_URL = ServerConfig.DeadUrl;
        public const double HTTP_TIMEOUT_S = ServerConfig.HttpTimeoutS;
        public const double POLL_S = 20.0;
        public const double HELLO_RETRY_S = 20.0;
        public const double BLOCKED_RETRY_S = 600.0;    // a blocked account (403 "blocked"): one hello this often, while the lobby shows
        public const double BEAT_S = 30.0;
        public const long MATCH_MAX_MS = 30 * 60 * 1000;    // a started challenge's deadline (no beat after it)
        public const long OPEN_MAX_MS = 20 * 60 * 1000;     // an open challenge closes (refunded) this long after it was made
        public const long OPEN_FRESH_MS = 10000;            // /v1/t/open again on a page shown this soon: not asked
        public const long INVITE_TTL_MS = 10 * 60 * 1000;
        public const long RESULT_TRIES = 6;                 // GET /v1/t/<tid> after /result, while it is not decided ..
        public const double RESULT_GAP_S = 5.0;             // .. this far apart
        public const double QUIT_WAIT_S = 1.5;              // the lobby's QUIT waits this long for /cancel or /leave
        /// The entry fees of a paid room: the built-in default (Fees() is what the server says now).
        public static readonly IReadOnlyList<long> FEES = new long[] { 5, 10, 20, 30, 40, 50 };
        /// BUY COINS' packs (POST /v1/buy {pack}): id, coins, the price in rupees: the built-in default (Packs() is
        /// what the server sells now), the server's own default (server/src/config.js PACKS: tests keep the two the
        /// same). Bought coins are the DEPOSIT wallet: they pay entry fees. A coin costs what a diamond pays out
        /// (DIAMOND_INR: 1 coin = 1 diamond = Rs 1, the owner's rule of 5 Dec 2026): a prize turns fees into
        /// diamonds one for one, so a cheaper coin would pay out more than it brought in (WithdrawPriced). The ids
        /// are new with that rule: the server never sells 1.12.0 and 1.13.0's c10, c100, c500 and c1000 again.
        /// (A Godot Array of Dictionaries; as a Godot value: PacksValue().)
        public static readonly IReadOnlyList<(string id, long coins, long inr)> PACKS = new[]
        {
            ("p10", 10L, 10L), ("p50", 50L, 50L), ("p100", 100L, 100L), ("p500", 500L, 500L),
        };
        public const double BUY_POLL_S = 3.0;               // GET /v1/buy/<oid> this often while the PAY page is open ..
        public const double BUY_LATE_S = 60.0;              // .. and this long after its QR expired (a late payment counts)
        public const string ORDER_PATH = "user://server_last_order.json";
        public const long ORDERS_MAX = 10;                  // orders kept here (check_orders) ..
        public const long ORDERS_AGE_MS = 24 * 3600 * 1000; // .. none older than a day
        public static readonly IReadOnlyList<string> ORDER_DONE = new[] { "paid", "failed", "expired" };
        public const double CHECK_GAP_S = 1.0;              // check_orders: one GET this far apart
        /// What BUY COINS says for the server's codes (else err_text). 400 "bad": a pack the server does not sell
        /// (any more: the settings are asked again soon, and the COINS page follows them).
        public static readonly IReadOnlyDictionary<string, string> BUY_ERR_TEXT = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["slow"] = "TOO MANY ORDERS TODAY", ["pay"] = "PAYMENT SERVICE BUSY, TRY AGAIN", ["soon"] = "PAYMENT COMING SOON",
            ["bad"] = "THIS PACK IS NOT SOLD RIGHT NOW: PICK ANOTHER ONE",
        };
        /// What CREATE PAID ROOM says when the server does not take the room's entry fee (400 "bad" from
        /// /v1/t/create: the owner changed the fees; the create page then shows the new ones).
        public const string FEE_GONE_TEXT = "THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN";
        public const string STATUS_PATH = ServerConfig.StatusPath;
        /// RUNTIME SETTINGS (Cfg): asked again this often while the lobby shows (CFG_MAINT_S while the server says it
        /// is in maintenance, so the paid parts open again soon after it ends), this soon after a call that got no
        /// answer, and soon after an answer that says they changed: a 503 "maintenance", a 403 "off", or a 400 "bad"
        /// from a call that sends a fee, a pack or an amount the settings offer (CFG_BAD_PATHS: the owner may have
        /// taken it away). Such a refresh comes CFG_NOW_S later, at most once every CFG_SOON_S.
        public const double CFG_REFRESH_S = 300.0;
        public const double CFG_MAINT_S = 60.0;
        public const double CFG_RETRY_S = 60.0;
        public const double CFG_SOON_S = 30.0;
        public const double CFG_NOW_S = 2.0;
        public static readonly IReadOnlyList<string> CFG_BAD_PATHS = new[] { "/v1/t/create", "/v1/buy", "/v1/withdraw" };
        /// server_api.gd VERSION_CODE at the pin (BuildInfo.VersionCode): the last Godot game's. Godot compares the server's
        /// min_version_code with it; here the installed app's own code is compared (InstalledCode), which a release of this
        /// game has above it. (hello's "ver" is the version NAME, BuildInfo.Reported: HelloBody.)
        public const long VERSION_CODE = 32;
        /// What a setting may be (clean_cfg; at least what the server lets the owner set, server/src/settings.js):
        /// anything else is dropped, and a list left empty is the default.
        public const long FEE_MAX = 100000;                 // an entry fee, in coins (also a CARD's: clean_card)
        public const long FEES_MAX = 8;                     // entry fees offered (the create page's row)
        public const long PACKS_MAX = 8;                    // packs sold (the COINS page's cards)
        public const long PACK_COINS_MAX = 1000000;
        public const double PACK_INR_MAX = 100000.0;
        public const long PACK_ID_MAX = 16;
        public const long AMOUNTS_MAX = 8;                  // amounts WITHDRAW offers (and the gift amounts)
        public const long AMOUNT_MAX = 100000;
        public const long CFG_TEXT_MAX = 160;               // the notice's and the maintenance text's length
        public const long URL_MAX = 300;
        /// The hosts the update link may point at (CleanUrl): the game's own download site only, so a setting changed
        /// on the server can never send players to another site for "the new version".
        public static readonly IReadOnlyList<string> UPDATE_HOSTS = new[] { "wa-dl.wolfarena.workers.dev" };
        public const long VERSION_MAX = 1000000;
        /// The switches of cfg.features (each true or false; one not said is on): the parts of the server ("buy",
        /// "paid", "withdraw", "gift") and the game's own "direct_strangers" (a free match's direct path with players
        /// who are not friends: DirectStrangers).
        public static readonly IReadOnlyList<string> FEATURES = new[] { "buy", "paid", "withdraw", "gift", "direct_strangers" };
        public const long CHAT_KEEP_H = 24;                 // cfg.chat_keep_h's default (1 .. CHAT_KEEP_H_MAX)
        public const long CHAT_KEEP_H_MAX = 720;
        public const long MAX_ACCOUNTS = 100;               // cfg.max_accounts' default (the server's limit of accounts)
        public const long ACCOUNTS_MAX = 1000000;
        public const long SIGNUP_BONUS = 10;                // cfg.signup_bonus' default: DEPOSIT coins a new account gets once
        public static readonly IReadOnlyList<long> GIFT_AMOUNTS = new long[] { 1, 5, 10 };   // cfg.gift_amounts' default (a spectator's SEND COINS)
        public const long GIFT_DAILY_MAX = 50;              // cfg.gift_daily_max's default (coins one player may send a day)
        public const long GIFT_MAX = 100000;
        /// A paid part of the server that is closed (maintenance, or switched off): the words every page says, and
        /// each part's own sentence when it is switched off (maintenance has the server's text).
        public const string CLOSED_TEXT = "NOT AVAILABLE RIGHT NOW";
        public static readonly IReadOnlyDictionary<string, string> OFF_TEXT = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["buy"] = "ADDING COINS IS SWITCHED OFF FOR NOW. THE COINS YOU HAVE ARE SAFE.",
            ["paid"] = "PAID ROOMS ARE SWITCHED OFF FOR NOW. FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB.",
            ["withdraw"] = "WITHDRAWALS ARE SWITCHED OFF FOR NOW. YOUR DIAMONDS ARE SAFE.",
            ["gift"] = "SENDING COINS IS SWITCHED OFF FOR NOW.",
        };
        public const string MAINTENANCE_TEXT = "THE GAME'S SERVER IS BEING WORKED ON. TRY AGAIN IN A WHILE.";
        /// A version too old for the server (UpdateNeeded): what the online parts say instead.
        public const string UPDATE_TITLE = "UPDATE NEEDED";
        /// Not as Godot, whose "USE YOUR COINS AND DIAMONDS: THEY ARE SAFE ON THE SERVER." also shows where no money part does
        /// (gap_doors.txt).
        public const string UPDATE_TEXT = "A NEW VERSION OF THE GAME IS OUT. UPDATE IT TO PLAY ONLINE AND USE YOUR COINS: EVERYTHING YOU HAVE IS SAFE ON THE SERVER.";
        /// Not as Godot (OWNER CHANGE 15 Dec: PLAY WITHOUT INTERNET is hidden): Godot's "PRACTICE AND PLAY WITHOUT
        /// INTERNET STILL WORK." says TRAINING, the lobby's own word (ServerConstsTests holds both).
        public const string UPDATE_OFFLINE = "TRAINING STILL WORKS.";
        /// The welcome bonus once shown (the account and its row), and how old a row may be to be shown.
        public const string BONUS_PATH = "user://server_bonus.json";
        public const long BONUS_SHOW_MS = 3L * 24 * 3600 * 1000;
        /// A RESTORE COINS whose /v1/recover got no answer (code 0: no network, the time out) may have been done on
        /// the server all the same: the server has done it, or never will, this long after it was sent (the call's
        /// HTTP_TIMEOUT_S and the server's own work, with room to spare). A ledger read after that without its
        /// "recover_in" row says it was not done (settle_restore).
        public const long RESTORE_SETTLE_MS = 20000;
        public const string HELLO_PATH = "/v1/hello";
        public const string RECOVERY_PATH = "user://server_recovery.json";
        public const string CODE_LETTERS = "ABCDEFGHJKLMNPQRSTUVWXYZ";     // a recovery code's letters (the server's)
        public const long NAME_MAX = 16;
        public const long VER_MAX = 24;
        public const long RULES_MAX = 300;
        /// A challenge page's states (GET /v1/t/<tid>: t.state) and the entry states that hold a place in it (the
        /// server's PAID: a player who paid and was not refunded): VIEW DETAILS lists those players.
        public static readonly IReadOnlyList<string> PAGE_STATES = new[] { "open", "started", "done", "refunded" };
        public static readonly IReadOnlyList<string> PLACE_STATES = new[] { "paid", "in", "won", "lost" };
        public const long MAX_PLACES = 8;                   // a SQUAD room's places (2 x 4)
        public const long POT_MAX = FEE_MAX * MAX_PLACES;   // a prize pool (details_page's pot: a fee from every place at most)
        /// The server's error codes as the game says them; anything else, and no answer: NO_ANSWER.
        public static readonly IReadOnlyDictionary<string, string> ERR_TEXT = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["coins"] = "NOT ENOUGH COINS", ["busy"] = "YOU ARE ALREADY IN A PAID CHALLENGE", ["full"] = "ROOM FULL",
            ["unpaid"] = "SOME PLAYERS HAVE NOT PAID", ["state"] = "THIS CHALLENGE IS CLOSED", ["slow"] = "TOO MANY REQUESTS, TRY LATER",
            ["accounts"] = "TOO MANY REQUESTS, TRY LATER", ["invited"] = "ALREADY INVITED", ["soon"] = "PAYMENT COMING SOON",
            ["code"] = "CODE NOT FOUND", ["self"] = "THIS IS YOUR OWN CODE", ["closed"] = "COINS MOVED TO ANOTHER PHONE",
            ["server_full"] = "SERVER IS FULL", ["maintenance"] = CLOSED_TEXT, ["off"] = CLOSED_TEXT, ["blocked"] = "ACCOUNT BLOCKED",
        };
        /// [sp-coins] 409 "other_app" (OTHER_APP): the paid room is played on the other version of the game (Unity's or
        /// Godot's app), which a paid room does not mix; ErrText says it (ERR_TEXT stays Godot's), RoomsFlow.PaidError in
        /// a popup.
        public const string OTHER_APP_TEXT = "THIS PAID ROOM IS PLAYED ON ANOTHER VERSION OF THE GAME. A PAID ROOM ONLY TAKES PLAYERS ON THE SAME VERSION: PICK ANOTHER ROOM OR CREATE YOUR OWN.";
        /// A new account refused (403 "server_full"): what the lobby, the COINS page and PAID CUSTOM say (FullText:
        /// with the server's own limit, cfg.max_accounts; SERVER_FULL_TEXT is it at the default). Not as Godot, whose words
        /// call the game a private test (gap_money.txt SERVER IS FULL).
        public const string SERVER_FULL_FMT = "SERVER IS FULL (%d PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS.";
        public const string SERVER_FULL_TEXT = "SERVER IS FULL (100 PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS.";
        public const string NO_ANSWER = "SERVER NOT REACHABLE";
        /// The Unity game's own (sp-fixnow, S18 W04): Cloudflare's answer once the free plan's daily request cap is
        /// reached (100,000 a day for every Worker together) is its Error 1027 page, not the server's JSON, until the
        /// next 00:00 UTC (05:30 IST). Godot reads that page as no answer ("net"), so players blame their own network;
        /// this game answers the call DAY_CAP_ERR (never a code of the server's) and says DAY_CAP_TEXT.
        public const string DAY_CAP_ERR = "daycap";
        public const string DAY_CAP_TEXT = "SERVERS BUSY UNTIL 05:30 IST";
        /// The results screen's outcome line while the server has not decided, and after the last read.
        public const string WAITING_LINE = "WAITING FOR THE RESULT...";
        public const string LATER_LINE = "THE RESULT WILL SHOW ON THE COINS PAGE";
        /// The outcome line's words: a prize (it goes to the WINNING wallet: diamonds), an entry fee back (each
        /// part to the wallet it came from).
        public const string WON_FMT = "+%d DIAMONDS WON";
        public const string REFUND_FMT = "ENTRY FEE %d REFUNDED";
        /// A coin change's kind (the ledger) in words.
        public static readonly IReadOnlyDictionary<string, string> LEDGER_WORDS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["start"] = "WELCOME COINS", ["daily"] = "DAILY COINS", ["fee"] = "ENTRY FEE", ["refund"] = "REFUND",
            ["prize"] = "PRIZE", ["recover_out"] = "MOVED TO A NEW PHONE", ["recover_in"] = "RESTORED WITH A CODE", ["admin"] = "CORRECTION",
            ["buy"] = "BOUGHT COINS", ["withdraw"] = "WITHDRAWAL", ["withdraw_back"] = "WITHDRAWAL RETURNED", ["test"] = "TEST COINS",
            ["bonus"] = "WELCOME BONUS", ["admin_bonus"] = "BONUS", ["gift"] = "GIFT", ["writeoff"] = "REMOVED",
        };
        /// TRANSACTIONS (GET /v1/tx): the kinds each filter chip shows ("all": every row; "withdrawals" also every
        /// row that carries a withdrawal, whatever its kind: tx_filter). ADDED has the server's start and daily coins too (Godot
        /// lists those under ALL alone). ADDED lists a bonus row only when it added
        /// coins (TX_ADDED_ONLY, d > 0): a welcome bonus taken back (one per player) shows under ALL with the
        /// server's words, never under ADDED.
        public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> TX_FILTERS = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["all"] = new string[0], ["added"] = new[] { "buy", "test", "bonus", "admin_bonus", "start", "daily" },
            ["matches"] = new[] { "fee", "prize", "refund" }, ["withdrawals"] = new[] { "withdraw", "withdraw_back" },
        };
        public static readonly IReadOnlyList<string> TX_ADDED_ONLY = new[] { "bonus", "admin_bonus", "start", "daily" };
        /// WITHDRAW: the amounts a request may ask, in diamonds (the WINNING wallet: only these are withdrawn,
        /// 1 diamond = Rs 1): the built-in default (WithdrawAmounts() is what the server takes now).
        public static readonly IReadOnlyList<long> WITHDRAW_AMOUNTS = new long[] { 100 };
        /// What a diamond is paid out at, in rupees (and what a coin must cost at least: WithdrawPriced).
        public const long DIAMOND_INR = 1;
        /// What WITHDRAW says for the server's codes: "win" (the coins are there, but too few of them are diamonds),
        /// "coins" (too few at all), "amount" (an amount the server does not take now), "bad" (the UPI ID or the
        /// amount was not taken), "slow", "buy" (the server's rule: only an account that bought coins, for at least
        /// the answer's `need` rupees in all, can withdraw; WithdrawErr says how much with WITHDRAW_BUY_FMT /
        /// WITHDRAW_BUY_MORE_FMT).
        public static readonly IReadOnlyDictionary<string, string> WITHDRAW_ERR_TEXT = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["win"] = "NOT ENOUGH DIAMONDS: ONLY DIAMONDS CAN BE WITHDRAWN, NOT COINS",
            ["coins"] = "NOT ENOUGH DIAMONDS FOR THIS AMOUNT", ["amount"] = "THIS AMOUNT IS NOT TAKEN RIGHT NOW: PICK ONE SHOWN HERE",
            ["bad"] = "REQUEST NOT TAKEN: CHECK THE UPI ID AND THE AMOUNT", ["slow"] = "MAX 3 REQUESTS A DAY: TRY AGAIN TOMORROW",
            ["buy"] = "BUY COINS FIRST, THEN WITHDRAW",
        };
        public const string WITHDRAW_BUY_FMT = "BUY COINS FOR AT LEAST ₹%d FIRST, THEN WITHDRAW";      // (nothing bought yet)
        public const string WITHDRAW_BUY_MORE_FMT = "BUY COINS FOR ₹%d MORE FIRST, THEN WITHDRAW";     // (some bought, not enough)
        public const string UPI_ERR_TEXT = "CHECK UPI ID";  // (a UPI ID that is not one: said before anything is sent)
        /// A withdrawal's states (GET /v1/tx: a row's withdrawal.state) as TRANSACTIONS' chip says them.
        public static readonly IReadOnlyDictionary<string, string> WD_STATES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["requested"] = "REQUESTED", ["paid"] = "PAID", ["rejected"] = "REJECTED",
        };
        public const long TX_REASON_MAX = 64;               // a short server text: a row's kind or ref, an order's ID, a UPI ID
        public const long TX_WORDS_MAX = 160;               // a row's words (its reason): cut at a word, with "…", past this
        public const string CUT_TRIM = " ,;:·-";            // what a cut text does not end with before its "…"
        public const long TX_NOTE_MAX = 160;                // a withdrawal's note (the reason of a rejection)
        public const long IST_S = 19800;                    // India's clock: UTC + 5:30 (the server's day too)
        public static readonly IReadOnlyList<string> MONTHS = new[] { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };

        // ------------------------------------------------------------------ the signals

        public event Action<long> CoinsChanged;              // coins_changed(coins): the whole balance or its WINNING part changed
        public event Action InvitesChanged;
        public event Action OpenChanged;                     // /v1/t/open came: the room list marks its PAID rows
        public event Action AccountChanged;                  // /v1/me came (the ledger), or the recovery code changed
        public event Action PaidChanged;                     // the paid challenge this phone is in came, started or went
        public event Action FullChanged;                     // a first hello was refused: the server holds all the accounts it takes
        public event Action<long> CoinsAdded;                // a kept UPI order turned out paid (check_orders): the coin burst
        public event Action ConfigChanged;                   // the runtime settings changed (Cfg: GET /v1/status, a 503 / 403 "off" answer)
        public event Action BonusReady;                      // a welcome bonus not shown yet came in the ledger (bonus_due)
        public event Action RestoredReady;                   // a RESTORE COINS went through: COINS RESTORED to say (restored)

        // ------------------------------------------------------------------ the state

        readonly IHttp http;
        readonly IClock clock;
        readonly GameState game;
        readonly ILog log;
        /// The files kept on this phone (GameCode.read_json / write_json), under the carry-over rules.
        readonly SaveFiles saves;

        /// The account's coins, the whole balance: -1 while not known (no answer yet, or the server cannot be reached).
        public long Coins { get; internal set; } = -1;
        /// The WINNING wallet: the part of Coins won as paid match prizes (0 until the server says it; a server from
        /// before the two wallets never does: 0). Only these can be withdrawn.
        public long WinCoins { get; private set; }
        /// An older server's apart-kept bought coins (now always 0; counted in total_coins).
        public long PaidCoins { get; private set; }
        /// The whole rupees this account bought coins for so far (the server's "bought"), which a withdrawal is held to
        /// (WithdrawMinBought); -1 while no answer said it. Not in Godot (gap_money.txt THE MINIMUM BEFORE A WITHDRAWAL).
        public long Bought { get; private set; } = -1;
        /// The server's test mode (GET /v1/status), and the daily coins this run's hello brought (0: none today, or
        /// not asked yet).
        public bool TestMode { get; private set; }
        public long Daily { get; private set; }
        /// The RUNTIME SETTINGS as the pages use them (clean_cfg's GDict: every key always there): {fees, packs,
        /// withdraw_amounts, features {buy, paid, withdraw, gift}, notice, maintenance, min_version_code, update_url,
        /// chat_keep_h, max_accounts, signup_bonus, gift_amounts, gift_daily_max}. The built-in defaults until
        /// GET /v1/status answers (made on first use). Changed only by SetCfg (config_changed).
        public GDict Cfg { get => cfg ?? (cfg = DefaultCfg()); private set => cfg = value; }
        /// When GET /v1/status last answered (ticks ms; -1 never this run).
        public long CfgMs { get; internal set; } = -1;
        /// The challenge the server says this account is in ("" none: /v1/lobby, /v1/me; SetActive).
        public string ActiveTid { get; private set; } = "";
        /// Invite CARDs not shown yet, newest INVITE ALL first (TakeInvites; the lobby shows one at a time: NextInvite).
        public List<object> Invites { get; private set; } = new List<object>();
        /// The paid challenge this phone is in (empty: none): {tid, fee, code, host, role, size, name, public, team,
        /// players, started, started_ms, lobby, invited, reported, beat_over} (CreateChallenge or JoinChallenge make it,
        /// FollowPaid follows it, MatchStarting or StartChallenge start it; set: tests only). Not at the pin (G1, the
        /// paid guard: ServerApi.Paid.cs): a new one, or none, has no match bound to it (PaidBound) and no seat asked for
        /// (SeatLeft). One the server gave back (TakeBack) has its `rules` too.
        public GDict Paid
        {
            get => paid;
            internal set
            {
                paid = value;
                paidBound = false;
                seatMs = NO_SEAT;
                stray = "";                          // (the server's word of before is old now)
                PaidMates = 0;
            }
        }
        GDict paid = new GDict();
        /// The players on this phone's side of Paid, this one too: those who share its pot when that side wins (the prize banner's
        /// PrizeBannerRules.Numbers). As its room seats them until its START (FollowPaid), then as the server has them
        /// (StartChallenge, TakeBack); 0 while not known. Not in Godot (gap_money.txt THE PRIZE OF UNEVEN SIDES).
        public long PaidMates { get; private set; }
        /// The DEPOSIT wallet: the coins that were not won (bought coins: they pay entry fees first). Never negative;
        /// 0 while the coins are not known.
        public long DepositCoins => Math.Max(TotalCoins() - WinCoins, 0);
        /// A welcome bonus to show once (empty: none): {d: its coins, at: its time (unix ms)} (BonusReady). The lobby
        /// shows it, then BonusShown.
        public GDict BonusDue { get; internal set; } = new GDict();
        /// Where the shown welcome bonus is kept (tests: a file of their own).
        public string BonusPath { get; set; } = BONUS_PATH;
        /// COINS RESTORED not said yet (empty: none): {coins: the coins and diamonds in all now, bonus_back: this
        /// phone's welcome bonus that went back with it (0: none)}; TakeRestored hands it over once.
        public GDict Restored { get; private set; } = new GDict();
        /// The newest coin changes (/v1/me), newest first: [{d, kind, ref, at, bal}]; LedgerMs when they came (ticks,
        /// -1 never).
        public List<object> Ledger { get; private set; } = new List<object>();
        public long LedgerMs { get; private set; } = -1;
        /// TRANSACTIONS (GET /v1/tx: FetchTx, TxItems): the rows to show, newest first; TxMs when they came (ticks,
        /// -1 never), TxErr the last answer's error ("" ok; "route" while the server has no /v1/tx yet).
        public List<object> Tx { get; internal set; } = new List<object>();
        public long TxMs { get; internal set; } = -1;
        public string TxErr { get; internal set; } = "";
        /// The open public challenges (/v1/t/open: FetchOpen, FetchCode; CleanCard's cards, a new list at each answer)
        /// and when they came (ticks, -1 never; FetchOpen sets it when it asks too).
        public List<object> OpenList { get; internal set; } = new List<object>();
        public long OpenMs { get; internal set; } = -1;
        public bool HelloOk { get; internal set; }
        public bool Closed { get; private set; }             // 403 "closed": this account's coins went to another phone (no more calls)
        public bool AccountBlocked { get; private set; }     // 403 "blocked": the admin panel blocked it (closed too; asked again now and then)
        public bool Full { get; private set; }               // 403 "server_full": no account made for this phone (nothing signed sent this run)
        public bool DayCapped { get; private set; }          // the latest answer was Cloudflare's daily cap page (DAY_CAP_ERR)
        public bool Fresh { get; private set; }              // this run's hello made the account (its welcome coins)
        /// The server's clock minus this phone's (ms), from the "now" of every answer.
        public long ServerOffset { get; private set; }
        /// The Cloud whose key signs (server_api.gd identity, else Game.cloud): set by App once Cloud exists.
        public ICloudLink Cloud { get; set; }
        /// Where hello keeps the recovery code (tests: a file of their own).
        public string RecoveryPath { get; set; } = RECOVERY_PATH;
        /// The BUY COINS orders kept on this phone (KeepOrder; tests: a file of their own).
        public string OrderPath { get; set; } = ORDER_PATH;

        GDict cfg;
        long lastSentTs;                                     // (_last_ts) the time of the newest call signed here
        bool serverTime;                                     // this phone's date is wrong (409 "clock"): this run signs with the server's
        /// (_win_known) an answer said the WINNING part (or the whole account without one: 0).
        internal bool WinKnown;
        /// (_cfg_t) the next GET /v1/status, s (counts down while the lobby shows; tests hold it still).
        internal double CfgT;
        /// (_cfg_soon_ms) the last refresh an answer asked for (ticks ms; -1 none).
        internal long CfgSoonMs = -1;

        public ServerApi(IHttp http, IClock clock, IFileStore files, GameState game, ILog log)
        {
            this.http = http;
            this.clock = clock;
            this.game = game;
            this.log = log;
            saves = new SaveFiles(files, clock, log);
        }

        // ------------------------------------------------------------------ the queue's base

        /// Whether the lobby's poll runs: the lobby (or a page over it) on screen, the app in the foreground with the
        /// focus, and this phone's key made (nothing to sign with before).
        public static bool ShouldPoll(bool lobbyShown, bool focused, bool hasIdentity) => lobbyShown && focused && hasIdentity;

        /// The server's base URL: BASE_URL in a player build; elsewhere (the Editor, dotnet) the environment's
        /// LW_SERVER_URL (tests, a local server), and without one ServerConfig.DeadUrl, a port of this machine where
        /// nothing listens (never the live server by accident); without a trailing "/".
        public static string BaseUrl() => ServerConfig.BaseUrlFrom(ServerConfig.EnvUrl(), ServerConfig.PlayerBuild);

        /// (base_url_for, 1.14.1) The base URL of a run: an exported build's (a player build here) is BASE_URL whatever
        /// `env` says; any other run's is `env` (its LW_SERVER_URL), else DEAD_BASE_URL; without one trailing "/".
        public static string BaseUrlFor(bool exported, string env) => ServerConfig.BaseUrlFrom(env, exported);

        /// The path part of the base URL ("" for a bare host): it starts every signed path. In a test-world build "": its
        /// world's front takes the gate off the path before the server sees the call (TestWorldBuild), so the phone signs
        /// the path from /v1 on.
        public static string BasePath()
        {
            bool world = ServerConfig.TestWorld;
            return world ? "" : ServerConfig.BasePath(BaseUrl());
        }

        /// The text a request's signature covers (LF line ends, no LF at the end).
        public static string SignedText(string method, string path, long ts, string body) => Wa1.SignedText(method, path, ts, body);

        /// A request's time: the clock in ms, and always above the last one sent.
        public static long NextTs(long nowMs, long last) => Wa1.NextTs(nowMs, last);

        /// What the game says for an error code of the server ("" for none). data: its whole answer, whose fields may say
        /// more than the code (AnswerText), and whose own words a code this build does not know is said with; without
        /// them NO_ANSWER, as in Godot.
        public static string ErrText(string err, GDict data = null)
        {
            if (string.IsNullOrEmpty(err))
                return "";
            if (err == OTHER_APP)
                return OTHER_APP_TEXT;              // [sp-coins] the paid rooms across apps (not in Godot's ERR_TEXT)
            if (err == DAY_CAP_ERR)
                return DAY_CAP_TEXT;
            if (err == "accounts")
                return CROWDED_TEXT;                // (not Godot's TOO MANY REQUESTS: ServerApi.NoAccount.cs)
            string said = data == null ? "" : KnowsErr(err) ? AnswerText(err, data) : ServersWords(data);
            if (said != "")
                return said;
            return ERR_TEXT.TryGetValue(err, out string text) || MORE_ERR_TEXT.TryGetValue(err, out text) ? text : NO_ANSWER;
        }

        /// NO_ANSWER, or DAY_CAP_TEXT while the latest answer was Cloudflare's daily cap page (DayCapped).
        public string NoAnswerText() => DayCapped ? DAY_CAP_TEXT : NO_ANSWER;

        // Cloudflare's Error 1027 as a client gets it: "error code: 1027" (text) or its HTML page ("Error 1027", the
        // cf-error-code span)
        static readonly Regex dayCapPage = new Regex(@"\berror(\s+code)?\s*:?\s*1027\b|cf-error-code[^>]*>\s*1027\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// Whether a reply's text is Cloudflare's daily cap page (Error 1027) and not an answer of the server.
        public static bool IsDayCapPage(string text) => !string.IsNullOrEmpty(text) && dayCapPage.IsMatch(text);

        /// The signed headers of a request (X-WA-Id, X-WA-Ts, X-WA-Sig; a POST's Content-Type), its time taken now
        /// (NextTs over Cloud.unix_ms(): the clock's UnixMs; once the server refused this phone's date, 409 "clock",
        /// the server's own time: serverTime).
        public string[] HeadersFor(ICloudLink cloud, string method, string path, string body)
        {
            long ts = NextTs(clock.UnixMs + (serverTime ? ServerOffset : 0), lastSentTs);
            lastSentTs = ts;
            return SignedHeaders(cloud, method, path, body, ts);
        }

        /// The signed headers of a request for the time `ts` (a call signed now to be sent later: DeviceRestore's
        /// forget). The signature covers the base URL's own path and the path (BasePath() + path).
        public static string[] SignedHeaders(ICloudLink cloud, string method, string path, string body, long ts)
        {
            string id = "X-WA-Id: " + cloud.MyId;
            string time = "X-WA-Ts: " + ts.ToString(CultureInfo.InvariantCulture);
            string sig = "X-WA-Sig: " + cloud.SignText(SignedText(method, BasePath() + path, ts, body));
            return method == "POST" ? new[] { id, time, sig, "Content-Type: application/json" } : new[] { id, time, sig };
        }

        /// The time of the newest call signed here (ms): one signed later for a time above it is newer than any of
        /// them, for the server.
        public long LastTs() => lastSentTs;

        // ------------------------------------------------------------------ the account

        /// hello's body: the public key exactly as Cloud keeps it (the PEM text whose SHA-256 makes the id: the
        /// server checks both), the name (1 to NAME_MAX printable characters) and the version NAME the app is installed
        /// with (BuildInfo.Reported: a release's own, which the server's paid_min_version is compared with; a test build's
        /// with its mark; Godot's application/config/version until the app is known). server_api.gd's is static and reads
        /// the Game autoload's profile; here the GameState is given (none, in tests: "PLAYER").
        public static GDict HelloBody(ICloudLink cloud, GameState game)
        {
            return HelloBodyFor(cloud, game != null ? game.CleanName(GV.Str(game.Profile.Get("name", ""))) : "");
        }

        /// HelloBody once the profile's name went through Game.clean_name (GameState.CleanName).
        public static GDict HelloBodyFor(ICloudLink cloud, string cleanName)
        {
            string who = GStr.Left(cleanName ?? "", (int)NAME_MAX);
            var body = new GDict();
            body["pk"] = cloud != null ? cloud.PublicKeyPem() : "";
            body["name"] = who != "" ? who : "PLAYER";
            body["ver"] = GStr.Left(BuildInfo.Reported, (int)VER_MAX);
            return body;
        }
    }
}
