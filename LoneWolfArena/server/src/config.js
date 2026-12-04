// Server constants (SERVER.txt, CONSTANTS). Every time is in milliseconds.

export const API_VERSION = 1;

export const FEES = Object.freeze([5, 10, 20, 30, 40, 50]);
export const SIZES = Object.freeze([1, 2, 4]); // players a side

export const START_COINS = 200; // test mode only (0 otherwise)
export const DAILY_COINS = 50; // test mode only (0 otherwise)

const SECOND = 1000;
const MINUTE = 60 * SECOND;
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
// The whole server takes at most this many accounts (the private test); the wrangler var
// MAX_ACCOUNTS overrides it. A new id past it gets 403 "server_full"; existing ones are unaffected.
export const MAX_ACCOUNTS = 100;
export const NEW_ACCOUNTS_PER_IP = 20; // per IST day (carrier NAT puts many phones behind one IP)
// Only a hash of an IP is ever stored: SHA-256 of "<ip>|<IST date>|<IP_SALT>".
export const IP_SALT = 'wolf-arena/ip-day/v1';
export const IP_KEEP_DAYS = 2; // the sweep deletes counters of days before yesterday

// LEGAL GUARD (SERVER.txt): bought coins (paid_coins) never pay an entry fee. v1 has no code path
// that stakes paid coins at all; turning this on needs legal advice AND new code, so the Worker
// refuses to start if somebody flips it.
export const ALLOW_PAID_STAKES = false;
export const HOUSE_CUT = 0; // percent of a pot kept back (0: winners share all of it)

export const IST_OFFSET = 330 * MINUTE; // IST = UTC+5:30

export const MAX_BODY = 4096; // bytes
export const PK_MAX = 600; // characters of a public key's PEM text
export const LEDGER_SHOWN = 20;
export const LOBBY_INVITES = 5;
export const OPEN_LIST = 50;
export const KEY_CACHE = 512; // imported public keys kept per isolate
export const CRON_BATCH = 5; // challenges one sweep settles (free plan: few D1 queries per run)

export function testMode(env) {
  return String(env?.TEST_MODE ?? '').trim().toLowerCase() === 'true';
}

if (ALLOW_PAID_STAKES || HOUSE_CUT !== 0) {
  throw new Error('config: paid stakes and a house cut are not implemented (SERVER.txt LEGAL GUARD)');
}

// BUY COINS (src/pay.js, TranzUPI UPI QR). Bought coins go to paid_coins: never an entry fee
// (ALLOW_PAID_STAKES) and never cashed out. "c10" is the Rs 1 test pack.
export const PACKS = Object.freeze([
  Object.freeze({ id: 'c10', coins: 10, inr: '1.00' }),
  Object.freeze({ id: 'c100', coins: 100, inr: '10.00' }),
  Object.freeze({ id: 'c500', coins: 500, inr: '50.00' }),
  Object.freeze({ id: 'c1000', coins: 1000, inr: '100.00' }),
]);
export const ORDERS_PER_DAY = 10; // per account
export const ORDER_TTL_S = 180; // the QR's life when the payment page does not say
export const PAY_BASE = 'https://tranzupi.com';
export const SELF_URL = 'https://wa-api.wolfarena.workers.dev';
