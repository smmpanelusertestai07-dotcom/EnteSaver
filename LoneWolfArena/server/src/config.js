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
export const INVITE_TTL = 10 * MINUTE;
export const INVITE_GAP = 5 * MINUTE;

export const RATE = 60; // calls per id ...
export const RATE_WINDOW = MINUTE; // ... in this window
// The whole server takes at most this many open accounts (the private test): the default of the
// runtime setting `max_accounts` (the wrangler var MAX_ACCOUNTS, when set, is the default instead).
// A new id past it gets 403 "server_full"; existing ones are unaffected.
export const MAX_ACCOUNTS = 100;
export const NEW_ACCOUNTS_PER_IP = 20; // per IST day (carrier NAT puts many phones behind one IP)
// Only a hash of an IP is ever stored: SHA-256 of "<ip>|<IST date>|<IP_SALT>".
export const IP_SALT = 'wolf-arena/ip-day/v1';
export const IP_KEEP_DAYS = 2; // the sweep deletes counters of days before yesterday

// Owner's decision (private test, at most MAX_ACCOUNTS accounts): bought coins are ordinary coins
// and pay entry fees like any others. There is no payout code: a withdrawal is a request the owner
// pays by hand (src/withdraw.js).
export const ALLOW_PAID_STAKES = true;
export const HOUSE_CUT = 0; // percent of a pot kept back (0: winners share all of it)

export const IST_OFFSET = 330 * MINUTE; // IST = UTC+5:30

export const MAX_BODY = 4096; // bytes (POST /v1/restore/save: RESTORE_BODY)
export const PK_MAX = 600; // characters of a public key's PEM text
export const LEDGER_SHOWN = 20;
export const LOBBY_INVITES = 5;
export const OPEN_LIST = 50;
export const KEY_CACHE = 512; // imported public keys kept per isolate
export const CRON_BATCH = 5; // challenges one sweep settles (free plan: few D1 queries per run)

export function testMode(env) {
  return String(env?.TEST_MODE ?? '').trim().toLowerCase() === 'true';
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

// WITHDRAW (src/withdraw.js): the amounts a request may ask (the default of the runtime setting
// `withdraw_amounts`: the owner's minimum 100 and maximum 100 for now) and how many requests an
// account may make in 24 hours.
export const WITHDRAW_AMOUNTS = Object.freeze([100]);
export const WITHDRAWS_PER_DAY = 3;
// A withdrawal needs coins the account really bought: the rupees of its PAID coin orders (and of
// the accounts restored into it) must reach this many (the owner's rule, 5 Dec 2026: "at least
// Rs 10", so a fake account that never paid can take nothing out). The default of the runtime
// setting `withdraw_min_bought`; 0 = off.
export const WITHDRAW_MIN_BOUGHT = 10;

// WELCOME BONUS (src/accounts.js): DEPOSIT coins a NEW account gets once, in the batch that makes
// it (the default of the runtime setting `signup_bonus`; 0 = off).
export const SIGNUP_BONUS = 10;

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
// often one IP may ask for a blob in an IST day (counted like new accounts: only a salted hash of
// the IP with the day is kept, under a salt of its own).
export const RESTORE_BLOB_MAX = 8192; // characters of base64
export const RESTORE_BODY = RESTORE_BLOB_MAX + 1024; // bytes
export const RESTORE_FINDS_PER_IP = 20; // (as many as NEW_ACCOUNTS_PER_IP: a failed find makes a new account)
export const RESTORE_SALT = 'wolf-arena/restore-find/v1';
