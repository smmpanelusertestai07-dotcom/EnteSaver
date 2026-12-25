// Server constants (SERVER.txt, CONSTANTS). Every time is in milliseconds.

export const API_VERSION = 1;

// (the default of the runtime setting `fees`: src/settings.js)
export const FEES = Object.freeze([5, 10, 20, 30, 40, 50]);
export const SIZES = Object.freeze([1, 2, 4]); // players a side

export const START_COINS = 200; // test mode only (0 otherwise)
export const DAILY_COINS = 50; // test mode only (0 otherwise)

export const SECOND = 1000;
export const MINUTE = 60 * SECOND;
export const DAY = 24 * 60 * MINUTE;

export const OPEN_MAX = 20 * MINUTE;
export const MATCH_MAX = 30 * MINUTE;
export const BEAT_EVERY = 30 * SECOND; // the client's beat interval (the server only needs BEAT_GAP)
export const BEAT_GAP = 75 * SECOND;
export const REPORT_WAIT = 120 * SECOND;
// A player who has not reported and whose last beat is at most this old may still come back and
// report: the votes of the other side alone pay it only once every player of his side is gone for
// longer (src/settle.js byVotes, design/MONEY_AUTO.txt R11). Longer than BEAT_GAP on purpose: a
// phone (or this server) without a connection for a few minutes takes nobody's vote.
export const QUIT_WAIT = 5 * MINUTE;
// Every roster player of a started challenge should enter its match (beat since START, or report)
// within this long after START: until then a report waits. Past it, a match that nobody of one side
// (or nobody at all) entered is void and everybody refunded, the host fee too, why 'nostart'
// (design/MONEY_AUTO.txt R8, R9); in one that players of both sides entered, the votes of those who
// entered decide: a player who has not entered has no vote (src/settle.js decide). Every game since
// 1.12.0 beats BEAT_EVERY after its match is on screen, so 5 minutes leaves a slow phone time to
// load.
export const NOSTART = 5 * MINUTE;
// From NOSTART after START, a match with a roster player still missing is due (the cron reads it,
// an account read settles it) for this long: the moment NOSTART decides (R8, R9). When it decides
// nothing (R9: both sides came, and the players who entered play on, or have not reported yet), the
// next moment time alone can decide is the first report's REPORT_WAIT or the deadline, as in any
// match: the room takes no place in the cron's batch meanwhile. Two runs of the cron (every 5
// minutes): one late run is covered.
export const NOSTART_DUE = 10 * MINUTE;
export const INVITE_TTL = 10 * MINUTE;
export const INVITE_GAP = 5 * MINUTE;
// The most paid rooms one account may make in 24 hours, and twice as many it may join (the default of
// the runtime setting `paid_rooms_day_max`; src/challenges.js create, join). A room played to its end
// takes several minutes, so nobody comes near it by playing; every room and every fee is a row that is
// kept for good.
export const PAID_ROOMS_DAY = 100;

export const RATE = 60; // calls per id ...
export const RATE_WINDOW = MINUTE; // ... in this window
export const SEEN_STEP = MINUTE; // a signed GET writes its account row at most once in this (src/auth.js take)
// A signed call's ts is at most this far past the later of the server's clock and the account's
// last ts (src/auth.js THE TIME AHEAD; more: 409 "clock"). Wide on purpose, as the relay's
// CLOCK_SLACK: the games sign with the phone's own clock, so a phone whose clock runs further ahead
// cannot get in at all, and DELETE MY DATA signs its forgets 2 minutes past the phone's newest call.
export const TS_AHEAD = 12 * 60 * MINUTE;
// The whole server takes at most this many open accounts (the private test): the default of the
// runtime setting `max_accounts` (the wrangler var MAX_ACCOUNTS, when set, is the default instead).
// A new id past it gets 403 "server_full"; existing ones are unaffected.
export const MAX_ACCOUNTS = 100;
export const NEW_ACCOUNTS_PER_IP = 20; // per IST day (carrier NAT puts many phones behind one IP)
// An IP is never stored, only a hash keyed with the Worker secret IP_KEY (src/iphash.js).
export const IP_KEEP_DAYS = 2; // the sweep deletes counters of days before yesterday

// Owner's decision (private test, at most MAX_ACCOUNTS accounts): bought coins are ordinary coins
// and pay entry fees like any others. There is no payout code: a withdrawal is a request the owner
// pays by hand (src/withdraw.js).
export const ALLOW_PAID_STAKES = true;
export const HOUSE_CUT = 0; // percent of a pot kept back (0: winners share all of it)

export const IST_OFFSET = 330 * MINUTE; // IST = UTC+5:30

export const MAX_BODY = 4096; // bytes (POST /v1/restore/save: RESTORE_BODY; POST /v1/match/ticket: match.js TICKET_MAX)
export const PK_MAX = 600; // characters of a public key's PEM text
export const LEDGER_SHOWN = 20;
export const LOBBY_INVITES = 5;
export const OPEN_LIST = 50;
export const KEY_CACHE = 512; // imported public keys kept per isolate
export const CRON_BATCH = 5; // challenges one sweep settles (free plan: few D1 queries per run)

export function testMode(env) {
  return String(env?.TEST_MODE ?? '').trim().toLowerCase() === 'true';
}

// The Worker variable WITHDRAW_AUTO_RETURN (wrangler.toml [vars]): "true" turns on the automatic
// return of withdrawals (MONEY_AUTO W2, W3; src/withdraw.js): a request made while it is on comes
// back by itself when nobody paid it in time, and its player may cancel it until it is claimed. Off
// when missing or anything else: a request then waits for the owner's answer, as before. It goes on
// only together with an admin panel that has CLAIM, where the owner claims a request before paying
// it; with a panel without CLAIM he could pay a request whose diamonds went back.
export function autoReturn(env) {
  return String(env?.WITHDRAW_AUTO_RETURN ?? '').trim().toLowerCase() === 'true';
}

// The Worker variable CREDIT_ON_RETURN (wrangler.toml [vars]): "true" turns on THE CREDIT ON RETURN
// (MONEY_AUTO D13; src/pay.js creditOnReturn): an order paid after its account was deleted while it
// is on (an 'orphan' with return_credit 1) is credited when the same phone makes that account again
// while it is on. Off when missing or anything else: no orphan is credited, each waits for the
// owner's refund by UPI, as before (turning it off stops the credits at once). It goes on only
// together with an admin panel that has REFUNDED BY UPI, which the owner presses before he sends the
// money back (an order marked so is never credited); with a panel without it he could refund an
// orphan by UPI that the player's return then credits too.
export function returnCredit(env) {
  return String(env?.CREDIT_ON_RETURN ?? '').trim().toLowerCase() === 'true';
}

if (HOUSE_CUT !== 0) {
  throw new Error('config: a house cut is not implemented');
}

// BUY COINS (src/pay.js, TranzUPI UPI QR). Bought coins go to coins (ALLOW_PAID_STAKES). One coin
// costs Rs 1, as one diamond pays Rs 1 (the owner's rule, 5 Dec 2026). The ids are new on purpose:
// the 10-coins-per-rupee packs of 1.12.0 / 1.13.0 (OLD_GAME_PACK_IDS, fixed in those games) are no
// longer sold, so an old game can never be charged a price it does not show (its BUY gets 400
// "bad"). (The default of the runtime setting `packs`.)
export const PACKS = Object.freeze([
  Object.freeze({ id: 'p10', coins: 10, inr: '10.00' }),
  Object.freeze({ id: 'p50', coins: 50, inr: '50.00' }),
  Object.freeze({ id: 'p100', coins: 100, inr: '100.00' }),
  Object.freeze({ id: 'p500', coins: 500, inr: '500.00' }),
]);
// The pack ids of 1.12.0 / 1.13.0 (their buttons say 10, 100, 500 and 1000 coins for Rs 1, 10, 50
// and 100): the runtime setting `packs` never takes them (src/settings.js), so neither the admin
// panel nor a row stored before can sell one at a price those buttons do not show.
export const OLD_GAME_PACK_IDS = Object.freeze(['c10', 'c100', 'c500', 'c1000']);
export const ORDERS_PER_DAY = 10; // per account
export const ORDER_TTL_S = 180; // the QR's life when the payment page does not say
export const PAY_BASE = 'https://tranzupi.com';
export const SELF_URL = 'https://wa-api.wolfarena.workers.dev';

// THE ORDER CHECKS (src/pay.js sweepOrders; design/MONEY_AUTO.txt D4-D6): every order that is not
// finished (made from ORDERS_WATCHED_FROM on) is asked about by the cron on its own schedule, the
// one due first first, until a check TranzUPI answered ends it. ORDER_CHECKS: after the order was
// made (its QR lives about 3 minutes; the check a day after closes an order nobody paid).
// FAILED_CHECKS: after TranzUPI said FAILURE (a bank debit that completes later is still credited;
// the last check ends the watch).
export const ORDER_CHECKS = Object.freeze([1, 3, 10, 30, 60, 180, 360, 720, 1440].map((m) => m * MINUTE));
export const FAILED_CHECKS = Object.freeze([10, 60, 360, 1440, 4320].map((m) => m * MINUTE));
// When the automatic checks start (unix ms, as pay_orders.created): an order made before it that is
// not finished is settled by the owner by hand (his decision of 11 Dec 2026 about the open orders
// the live database had then; design/MONEY_AUTO.txt E1). No automatic check asks TranzUPI about
// one: the cron never selects it (src/pay.js DUE_SQL) and the PAY page's poll does not ask (isOpen);
// it holds no DELETE in the admin panel, and its reason promises no coins (byHand, orderReason).
// TranzUPI's own webhook still decides it, as it decides a closed order: a payment TranzUPI pushes
// to us is credited, also after the owner ADDed its coins by hand (an ADD does not close the order,
// so the coins would come twice: check its state in the admin panel's ORDERS before and after).
// Nothing in the database is changed for it.
export const ORDERS_WATCHED_FROM = Date.UTC(2026, 11, 10, 18, 30); // 11 Dec 2026, 00:00 IST
// A check TranzUPI did not answer does not count: the order is asked again after MISS_WAIT, twice
// that after a second miss in a row, and so on up to MISS_WAIT_MAX (an outage delays the checks,
// it never skips one). A reply that is no usable word about the order (TranzUPI is up, but says
// nothing about it: an error, an order it does not know any more, a SUCCESS without a usable
// amount) does not count either, but its wait doubles on up to ODD_WAIT_MAX: such an order is
// not asked every half hour for good. Neither is waited for without end: ORDER_GIVE_UP after its
// last check (the last of ORDER_CHECKS, or of FAILED_CHECKS for a failed one), a check that still
// gets no usable answer closes the order, with words that say so (src/pay.js sweepOrders); its
// webhook still credits a payment TranzUPI confirms after that, as for every closed order.
export const MISS_WAIT = 5 * MINUTE;
export const MISS_WAIT_MAX = 30 * MINUTE;
export const ODD_WAIT_MAX = 6 * 60 * MINUTE;
export const ORDER_GIVE_UP = 7 * DAY;
// One cron run asks about at most ORDER_SWEEP_N orders, for at most ORDER_SWEEP_MS, and stops
// asking after SWEEP_MISSES calls in a row that got no reply at all (TranzUPI is down: the next run
// tries again).
export const ORDER_SWEEP_N = 40;
export const ORDER_SWEEP_MS = 20 * SECOND;
export const SWEEP_MISSES = 2;
// A call to TranzUPI that has not answered by then has failed: the cron and the webhook (PAY_WAIT);
// GET /v1/buy/<oid> (POLL_WAIT: the PAY page asks every 3 s, the game waits 8 s for any answer);
// POST /v1/buy's two calls, create-order and then its payment page, together (BUY_WAIT: under the
// game's 8 s with the rest of the call).
export const PAY_WAIT = 5 * SECOND;
export const POLL_WAIT = 3 * SECOND;
export const BUY_WAIT = 6 * SECOND;
// How often a player's polls ask TranzUPI about an open order: once in POLL_GAP (a little under the 3 s
// between two polls of the PAY page, so that each of those asks), and at most POLLS_A_MINUTE times a
// minute for all his orders together (one PAY page, and the games' look at each unfinished order when
// they start). Every other poll answers from the order's row (src/pay.js buyState).
export const POLL_GAP = 2500;
export const POLLS_A_MINUTE = 30;
// One bank reference on two orders is looked for among the orders of this long (src/pay.js credit).
export const SAME_UTR_WITHIN = 90 * DAY;

// WITHDRAW (src/withdraw.js): the amounts a request may ask (the default of the runtime setting
// `withdraw_amounts`: the owner's minimum 100 and maximum 100 for now) and how many requests an
// account may make in 24 hours.
export const WITHDRAW_AMOUNTS = Object.freeze([100]);
export const WITHDRAWS_PER_DAY = 3;
// A withdrawal needs coins the account really bought: the rupees of its PAID coin orders (and of
// the accounts restored into it) must reach this many (the owner's rule, 5 Dec 2026: "at least
// Rs 10"). The default of the runtime setting `withdraw_min_bought`; 0 = off.
export const WITHDRAW_MIN_BOUGHT = 10;
// NO REQUEST WAITS FOR GOOD (src/withdraw.js; design/MONEY_AUTO.txt W2, W3): the cron returns a
// request nobody answered WITHDRAW_WAIT after it was made (state 'rejected', its diamonds back to
// WINNING). One the admin panel's CLAIM marked (the owner is paying it now) cannot be cancelled by
// the player, and the cron returns it no sooner than CLAIM_WAIT after the claim (a claim near the
// end of WITHDRAW_WAIT leaves the owner that long to pay and answer). One cron run returns at most
// WITHDRAW_SWEEP_N (free plan: one small batch each).
export const WITHDRAW_WAIT = 72 * 60 * MINUTE;
export const CLAIM_WAIT = 24 * 60 * MINUTE;
export const WITHDRAW_SWEEP_N = 5;

// WELCOME BONUS (src/accounts.js): DEPOSIT coins a NEW account gets once, in the batch that makes
// it (the default of the runtime setting `signup_bonus`; 0 = off).
export const SIGNUP_BONUS = 10;

// A NEW RECOVERY CODE (src/accounts.js recoveryNew): the code it replaced still restores the account
// this long, or until the phone says that it kept the new one: an answer that got lost takes no
// player's only code.
export const RECOVERY_KEEP = DAY;

// GIFTS (src/gift.js, the spectator's SEND COINS): the amounts one gift may be (the default of
// `gift_amounts`) and the most DEPOSIT coins one account may give away in an IST day (the default
// of `gift_daily_max`).
export const GIFT_AMOUNTS = Object.freeze([1, 5, 10]);
export const GIFT_DAILY_MAX = 50;

// RUNTIME SETTINGS (src/settings.js): how long an isolate keeps what it read from the table
// `config`, and how soon it asks again after a read that failed.
export const SETTINGS_TTL = 30 * SECOND;
export const SETTINGS_RETRY = 5 * SECOND;
// The relay keeps a friend's unread chat line this many hours (the default of `chat_keep_h`).
export const CHAT_KEEP_H = 24;

// RESTORE AFTER A REINSTALL (src/restore.js): the blob's size, the body that carries it, and how
// often one IP may ask for a blob in an IST day (only a keyed hash of the IP with the day is kept,
// under a counter of its own: src/iphash.js). A mobile company puts thousands of phones behind one
// address and every fresh install asks, so this is far more than the new accounts of one address.
export const RESTORE_BLOB_MAX = 8192; // characters of base64
export const RESTORE_BODY = RESTORE_BLOB_MAX + 1024; // bytes
export const RESTORE_FINDS_PER_IP = 3000;
// Which accounts a phone has had (table phones): so many phones are kept for one account, its first ones.
export const PHONES_MAX = 5;

// A ban that came along with RESTORE COINS (src/accounts.js recover) is a copy of the old account's row:
// its match_actions.report and player_bans.op begin with this word. It is no new ban, so whoever
// counts the bans of a short time leaves it out (src/match.js checkBreaker, watch checks/matchouts.js).
export const MOVED_BAN = 'moved:';
