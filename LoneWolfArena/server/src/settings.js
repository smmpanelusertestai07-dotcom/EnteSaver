// RUNTIME SETTINGS (SERVER.txt): what the owner changes in the admin panel, for every phone, with
// no game update. One row per key in the D1 table `config` (v: JSON text). A key that has no row,
// or whose stored value does not pass its check, has its default: a bad row can never break the
// game, and nothing here ever throws.
//
//   settings(env, now)   the checked values, read at most once every SETTINGS_TTL per isolate
//   checkSetting(k, v)   the one check of a value (the loader and the admin panel both use it)
//   GET /v1/status       shows them as `cfg` (publicCfg): every setting but HIDDEN, which the server
//                        applies without listing them (a phone learns what applies to it from its
//                        answers and GET /v1/gift/limits)
//
// The server obeys them itself (index.js `closed`, accounts.js, challenges.js, pay.js, withdraw.js,
// gift.js; the relay reads chat_keep_h); the game reads them from /v1/status.
import {
  CHAT_KEEP_H,
  FEES,
  GIFT_AMOUNTS,
  GIFT_DAILY_MAX,
  MAX_ACCOUNTS,
  OLD_GAME_PACK_IDS,
  PACKS,
  PAID_ROOMS_DAY,
  SETTINGS_RETRY,
  SETTINGS_TTL,
  SIGNUP_BONUS,
  SIZES,
  WITHDRAW_AMOUNTS,
  WITHDRAW_MIN_BOUGHT,
} from './config.js';
import { HOUSE, HOUSE_MAX } from './prize.js';
import { cleanText } from './util.js';

export const LIST_MAX = 8; // fees, packs, withdrawal and gift amounts: at most this many of each
export const AMOUNT_MAX = 100000; // coins of one fee, one withdrawal, one gift, a day's gifts
export const PACK_COINS_MAX = 1000000;
export const INR_MAX = 100000; // rupees of one pack, and of the purchases a withdrawal needs
export const TEXT_MAX = 120; // characters of the notice and of the maintenance text
export const URL_MAX = 200;
export const ACCOUNTS_MAX = 1000000;
export const VERSION_MAX = 1000000;
export const CHAT_KEEP_MAX = 168; // hours: nothing the relay keeps lives longer than a week
export const BONUS_MAX = 10000; // coins of the welcome bonus
export const GIFT_WAIT_MAX_H = 720; // hours of a gift wait (gift_hold_h, gift_restore_wait_h)
export const GIFT_AGE_MAX_D = 365; // days an account waits before it can send gifts
export const RESTORE_WAIT_MAX_H = 720; // hours withdrawals can wait after RESTORE COINS
export const PAID_ROOMS_DAY_MAX = 1000; // rooms: the highest paid_rooms_day_max
export const RTT_CAP_MAX_MS = 1000; // the paid rooms' cap on a join's round trip (wa-match: core/netcheck.js CAP_MAX_MS)

const yes = (value) => ({ ok: true, value });
const no = (err) => ({ ok: false, err });
const whole = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
const flag = (v) => (typeof v === 'boolean' ? yes(v) : no('true or false'));
// '' (none) or a version name of the game: 2 to 4 numbers of 1 to 4 digits, "1.14.1"
const VER_NAME_RE = /^\d{1,4}(\.\d{1,4}){1,3}$/;
const verName = (v) => (v === '' || (typeof v === 'string' && VER_NAME_RE.test(v)) ? yes(v) : no('a version name such as 1.14.1, or nothing'));

// '' (none) or up to DATES_MAX dates with commas or spaces between them: kept rising, each once, "2026-12-31, 2027-01-01"
const DATES_MAX = 31;
const isDate = (d) => /^20\d\d-\d\d-\d\d$/.test(d) && !Number.isNaN(Date.parse(d)) && new Date(d).toISOString().startsWith(d);
const dates = (v) => {
  const list = typeof v === 'string' ? [...new Set(v.split(/[\s,]+/).filter(Boolean))].sort() : null;
  return list && list.length <= DATES_MAX && list.every(isDate) ? yes(list.join(', ')) : no(`up to ${DATES_MAX} dates such as 2026-12-31, or nothing`);
};

// Whether the version a game gave at hello (accounts.ver: "1.14.1", or a version code, or "") is
// `min` or newer, number by number ("1.14" = "1.14.0"). min '' : any game. Anything that is not a
// version name (a code, nothing) is older than every min.
export function verAtLeast(ver, min) {
  if (min === '') return true;
  if (typeof ver !== 'string' || !VER_NAME_RE.test(ver)) return false;
  const a = ver.split('.').map(Number);
  const b = min.split('.').map(Number);
  for (let i = 0; i < 4; i++) {
    const x = a[i] ?? 0;
    const y = b[i] ?? 0;
    if (x !== y) return x > y;
  }
  return true;
}

// 1..LIST_MAX different whole numbers from 1 to hi, kept in rising order.
function amounts(v, hi) {
  if (!Array.isArray(v) || v.length < 1 || v.length > LIST_MAX || !v.every((x) => whole(x, 1, hi)) || new Set(v).size !== v.length) {
    return no(`1 to ${LIST_MAX} different whole numbers from 1 to ${hi}`);
  }
  return yes(Object.freeze([...v].sort((a, b) => a - b)));
}

// One or more of the server's sizes (config.js SIZES: players a side), each once, kept in rising order.
function sizes(v) {
  if (!Array.isArray(v) || v.length < 1 || !v.every((x) => SIZES.includes(x)) || new Set(v).size !== v.length) {
    return no(`one or more of ${SIZES.join(', ')} (players a side), each once`);
  }
  return yes(Object.freeze([...v].sort((a, b) => a - b)));
}

// A price in rupees as the payment gateway takes it: "10.00". 10, "10" and "10.5" are taken too.
export function rupees(v) {
  const s = typeof v === 'number' ? String(v) : v;
  if (typeof s !== 'string' || !/^[0-9]{1,6}(\.[0-9]{1,2})?$/.test(s)) return null;
  const [units, part = ''] = s.split('.');
  const paise = Number(units) * 100 + Number(part.padEnd(2, '0'));
  if (paise < 100 || paise > INR_MAX * 100) return null;
  return `${Math.floor(paise / 100)}.${String(paise % 100).padStart(2, '0')}`;
}

const PACK_ID_RE = /^[a-z0-9]{1,12}$/;
const PACKS_ERR = `1 to ${LIST_MAX} packs {id, coins, inr}: id 1 to 12 of a-z 0-9 (each id once), coins 1 to ${PACK_COINS_MAX}, inr 1.00 to ${INR_MAX}.00`;
const OLD_IDS_ERR = `${OLD_GAME_PACK_IDS.slice(0, -1).join(', ')} and ${OLD_GAME_PACK_IDS.at(-1)} are the packs of 1.12.0 and 1.13.0 (shown there at 10 coins a rupee): use another id`;

// (never one of OLD_GAME_PACK_IDS, whatever its coins and price: a stored row that has one is bad,
// so the default packs are in force)
function packs(v) {
  if (!Array.isArray(v) || v.length < 1 || v.length > LIST_MAX) return no(PACKS_ERR);
  const out = [];
  const ids = new Set();
  for (const p of v) {
    if (p === null || typeof p !== 'object' || Array.isArray(p)) return no(PACKS_ERR);
    if (OLD_GAME_PACK_IDS.includes(p.id)) return no(OLD_IDS_ERR);
    const inr = rupees(p.inr);
    if (typeof p.id !== 'string' || !PACK_ID_RE.test(p.id) || ids.has(p.id) || !whole(p.coins, 1, PACK_COINS_MAX) || inr === null) return no(PACKS_ERR);
    ids.add(p.id);
    out.push(Object.freeze({ id: p.id, coins: p.coins, inr }));
  }
  return yes(Object.freeze(out));
}

// direct_strangers: a free match's direct path (phone to phone) also with players who are not
// friends; the game obeys it (it is no gate of a call: index.js ROUTES never names it).
export const FEATURES = Object.freeze(['buy', 'paid', 'withdraw', 'gift', 'direct_strangers']);

// The switches: each one given must be true or false; one left out is on. Other names are ignored
// (a row written by a newer server never turns a switch of this one back on).
function features(v) {
  if (v === null || typeof v !== 'object' || Array.isArray(v)) return no(`an object of true / false: ${FEATURES.join(', ')}`);
  const out = {};
  for (const k of FEATURES) {
    if (v[k] !== undefined && typeof v[k] !== 'boolean') return no(`${k}: true or false`);
    out[k] = v[k] !== false;
  }
  return yes(Object.freeze(out));
}

function text(v) {
  const t = cleanText(v, 0, TEXT_MAX);
  return t === null ? no(`one line of at most ${TEXT_MAX} characters`) : yes(t);
}

// The download site's host: the one place an update link may point to (the game keeps the same
// list and opens no other link).
export const UPDATE_HOSTS = Object.freeze(['wa-dl.wolfarena.workers.dev']);

// "" (no link) or an https address on the download site: the game opens it in the phone's browser,
// so nothing else (no other host or scheme, no user name in it, no port, no spaces) is ever handed
// out. fromRows runs the same check, so a stored link on another host reads as "".
function link(v) {
  const err = no(`an https:// address of at most ${URL_MAX} characters, or nothing`);
  if (v === '') return yes('');
  if (typeof v !== 'string' || v.length > URL_MAX || !/^https:\/\/[\x21-\x7e]+$/.test(v) || /["'<>\\^`{|}]/.test(v)) return err;
  let u;
  try {
    u = new URL(v);
  } catch {
    return err;
  }
  if (u.protocol !== 'https:' || u.username || u.password || !u.hostname.includes('.') || u.href.length > URL_MAX) return err;
  if (!UPDATE_HOSTS.includes(u.hostname) || u.port !== '') return no('The update link must be on the download site.');
  return yes(u.href);
}

const range = (lo, hi) => (v) => (whole(v, lo, hi) ? yes(v) : no(`a whole number from ${lo} to ${hi}`));
const pct = range(0, 100);

// The Worker variable MAX_ACCOUNTS (wrangler.toml), when it is a sane number, is the default of
// max_accounts; else MAX_ACCOUNTS.
function envAccounts(env) {
  const v = Number(env?.MAX_ACCOUNTS);
  return Number.isSafeInteger(v) && v > 0 && v <= ACCOUNTS_MAX ? v : MAX_ACCOUNTS;
}

// key -> [the default (given the Worker's env), the check]. The order is the order of `cfg`.
const SPEC = {
  fees: [() => FEES, (v) => amounts(v, AMOUNT_MAX)],
  packs: [() => PACKS, packs],
  withdraw_amounts: [() => WITHDRAW_AMOUNTS, (v) => amounts(v, AMOUNT_MAX)],
  features: [() => Object.freeze({ buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true }), features],
  notice: [() => '', text],
  maintenance: [() => '', text],
  min_version_code: [() => 0, range(0, VERSION_MAX)],
  update_url: [() => '', link],
  chat_keep_h: [() => CHAT_KEEP_H, range(1, CHAT_KEEP_MAX)],
  max_accounts: [envAccounts, range(0, ACCOUNTS_MAX)],
  signup_bonus: [() => SIGNUP_BONUS, range(0, BONUS_MAX)],
  gift_amounts: [() => GIFT_AMOUNTS, (v) => amounts(v, AMOUNT_MAX)],
  gift_daily_max: [() => GIFT_DAILY_MAX, range(1, AMOUNT_MAX)],
  withdraw_min_bought: [() => WITHDRAW_MIN_BOUGHT, range(0, INR_MAX)],
  // the gift rules (gift.js, giftrules.js); 0: that rule is off
  gift_hold_h: [() => 0, range(0, GIFT_WAIT_MAX_H)],
  gift_min_age_d: [() => 0, range(0, GIFT_AGE_MAX_D)],
  gift_restore_wait_h: [() => 0, range(0, GIFT_WAIT_MAX_H)],
  gift_receive_max: [() => 0, range(0, AMOUNT_MAX)],
  // withdrawals after RESTORE COINS (withdraw.js), how recovery codes are stored (accounts.js), the
  // room pass in seat urls (match.js): off by default
  withdraw_restore_wait_h: [() => 0, range(0, RESTORE_WAIT_MAX_H)],
  // .. and before such an account pays into a paid room (challenges.js AFTER RESTORE COINS); 0: no wait
  paid_restore_wait_h: [() => 0, range(0, RESTORE_WAIT_MAX_H)],
  recovery_keyed: [() => false, flag],
  room_pass: [() => false, flag],
  // the match server: whether new matches are begun, free or paid (match.js ONLINE MATCHES CLOSED: a
  // ticket, and the paid challenges of the Unity game); a match under way goes on either way. On by
  // default, and in cfg: a game can say it before its player searches
  match_open: [() => true, flag],
  // MONSOON BAY against real players, off by default and in cfg: on, the game's MONSOON BAY looks for real players
  // (mode 4, the map of its own: match/src/core/bay) and offers the match against bots after a while; off, it is the
  // match against bots at once. The Node host must have the map open too (its MATCH_MAPS names 3)
  bay_open: [() => false, flag],
  // the match server's matchmaking (match.js meetingOf): DUEL CHALLENGES FROM counts in quick
  // matches (FRIENDS: friends only; NOBODY: no search); off by default
  match_friends_only: [() => false, flag],
  // paid challenges (challenges.js join, THE SAME APP): a join from the Godot game into a challenge of
  // the Unity game is refused too, 409 "other_app", as one the other way always is; off by default
  paid_same_app: [() => false, flag],
  // the match ticket (match.js THE INTEGRITY REPORT): a ticket whose game says sig=mismatch (an APK
  // not signed with the game's key) is refused, 403 "integrity", and so are its paid challenges'
  // create and join, before any coin moves (challenges.js; a paid room's seat never); off by default
  match_integrity_refuse: [() => false, flag],
  // the relay (relay/src/hub.js): a filter with a wildcard the games never use is refused
  // (relay_exact_subs), and so is a login whose signed time was used before (relay_replay_check);
  // a line whose request brings no sign-in is not opened (relay_signed_door, relay/src/door.js: the
  // games before the Unity one send none); all three off by default
  relay_exact_subs: [() => false, flag],
  relay_replay_check: [() => false, flag],
  relay_signed_door: [() => false, flag],
  // money v3's owner rules, all off by default (auth.js accountGate, accounts.js hello): paid rooms
  // only for games of at least this version name ('' every game); paid rooms, BUY and WITHDRAW only
  // for players who said in the game that they are 18 or older (POST /v1/adult); the team's names
  // (names.js) refused at hello
  paid_min_version: [() => '', verName],
  adult_only: [() => false, flag],
  reserved_names: [() => false, flag],
  // money v3 B19, off by default (pay.js SPEND_OK): the most rupees one player's coin orders of the
  // last 24 hours may come to (those paid and those still open), this one included; 0: no limit
  buy_day_max_inr: [() => 0, range(0, INR_MAX)],
  // NOTES N1a, off by default (notify.js): on, each coin move also writes a message to the INBOX of
  // the player it reached, in the same batch; off, every batch is exactly as without the INBOX,
  // GET /v1/lobby has no `inbox`, and the INBOX's endpoints answer 404 "off". Needs migration 0018
  // (wa-admin refuses to turn it on while the notes table is missing).
  notes: [() => false, flag],
  // SUPPORT, off by default (support.js): on, a player writes to the team from the game and reads its
  // answers there, and GET /v1/lobby has `support`; off, its three calls answer 404 "off". Needs
  // migration 0022 (wa-admin refuses to turn it on while a table of it is missing).
  support: [() => false, flag],
  // CUPS (cups.js), off by default: on, the game shows the cups the owner made and players sign up to them; off, the list
  // answers 404 "off" and a cup under way goes on to its end. Needs migrations 0026 to 0028 (wa-admin refuses to turn it on while
  // a table of it is missing). cups_paid: also cups with an entry. cups_teams: the panel can make
  // cups of 4 against 4 (an app from before them shows one as a cup of single players). cup_house: the % a new cup keeps (0 to 30).
  cups: [() => false, flag],
  cups_paid: [() => false, flag],
  cups_teams: [() => false, flag],
  cup_house: [() => HOUSE, range(0, HOUSE_MAX)],
  // the free cup of every evening, which the cron makes by itself (calendar.js), off by default; it needs `cups` too.
  // calendar_skip: the dates in India without one
  calendar: [() => false, flag],
  calendar_skip: [() => '', dates],
  // the match server's round trips, read by wa-match itself (design/MATCH_SERVER.txt ROUND TRIPS):
  // counted by data centre, and the paid rooms' cap on a join's round trip (ms); off by default
  net_stats: [() => false, flag],
  paid_rtt_cap_ms: [() => 0, range(0, RTT_CAP_MAX_MS)],
  // which match server makes the new rooms of up to 8 players (match.js hostFor): the one at Cloudflare
  // ('cf') or the machine ('node'); with only one set up, that one
  match_host: [() => 'cf', (v) => (v === 'cf' || v === 'node' ? yes(v) : no('cf or node'))],
  // paid challenges (challenges.js create): the sizes (players a side) a room can be made with, every
  // size by default; a room that is open already goes on. The games' create pages show these.
  paid_sizes: [() => SIZES, sizes],
  // paid challenges (challenges.js create and join): the most rooms one account may make in 24 hours,
  // and twice as many it may join; 0: no limit
  paid_rooms_day_max: [() => PAID_ROOMS_DAY, range(0, PAID_ROOMS_DAY_MAX)],
};

export const SETTING_KEYS = Object.freeze(Object.keys(SPEC));

// The settings GET /v1/status does not list (the server applies them all the same).
export const HIDDEN = Object.freeze([
  'gift_hold_h', 'gift_min_age_d', 'gift_restore_wait_h', 'gift_receive_max',
  'withdraw_restore_wait_h', 'recovery_keyed', 'room_pass', 'match_friends_only',
  'paid_same_app', 'match_integrity_refuse', 'relay_exact_subs', 'relay_replay_check',
  'relay_signed_door', 'reserved_names', 'net_stats', 'paid_rtt_cap_ms', 'match_host', 'paid_rooms_day_max',
  'paid_restore_wait_h', 'cups_paid', 'cups_teams', 'cup_house', 'calendar', 'calendar_skip',
]);

// cfg without the HIDDEN keys: what GET /v1/status shows.
export function publicCfg(cfg) {
  const out = {};
  for (const [k, v] of Object.entries(cfg)) if (!HIDDEN.includes(k)) out[k] = v;
  return Object.freeze(out);
}

// Checks one setting's value (as parsed JSON): {ok: true, value} with the value as it is used and
// stored (lists in rising order, prices as "10.00", texts trimmed), or {ok: false, err} with what
// is allowed, in words.
export function checkSetting(key, value) {
  if (typeof key !== 'string' || !Object.hasOwn(SPEC, key)) return no('no such setting');
  const r = SPEC[key][1](value);
  return r.ok ? r : no(`${key}: ${r.err}`);
}

export function defaults(env) {
  const out = {};
  for (const k of SETTING_KEYS) out[k] = SPEC[k][0](env);
  return Object.freeze(out);
}

// The settings from the table's rows [{k, v}]: every key, checked, a default where a row is missing or bad.
export function fromRows(env, rows) {
  const out = {};
  const stored = new Map();
  for (const r of rows || []) if (r && typeof r.k === 'string' && typeof r.v === 'string') stored.set(r.k, r.v);
  for (const k of SETTING_KEYS) {
    out[k] = SPEC[k][0](env);
    if (!stored.has(k)) continue;
    try {
      const r = SPEC[k][1](JSON.parse(stored.get(k)));
      if (r.ok) out[k] = r.value;
    } catch {
      // not JSON: the default stays
    }
  }
  return Object.freeze(out);
}

// One entry per database binding (an isolate has one; the tests make many): {at, s}.
const cache = new WeakMap();

// The defaults settings() gave because no stored settings could be read (isFallback).
const fallbacks = new WeakSet();
const fallback = (env) => {
  const s = defaults(env);
  fallbacks.add(s);
  return s;
};

// True when s is the defaults settings() gave because the config table could not be read at all
// (no database, or the read failed with no earlier copy): every call a setting can close, which must
// not act on a default nobody can confirm, answers 503 "maintenance" instead (index.js closed()).
export const isFallback = (s) => s !== null && typeof s === 'object' && fallbacks.has(s);

// The settings now. Read from D1 at most once every SETTINGS_TTL per isolate; when the read fails
// (D1 does not answer, the table is not there yet) the last ones known stay, else the defaults
// (marked: isFallback), and the next read comes SETTINGS_RETRY later.
export async function settings(env, now = Date.now()) {
  const db = env?.DB;
  if (db === null || typeof db !== 'object') return fallback(env);
  const hit = cache.get(db);
  if (hit && now >= hit.at && now - hit.at < SETTINGS_TTL) return hit.s;
  let s;
  let at = now;
  try {
    s = fromRows(env, (await db.prepare('SELECT k, v FROM config').all()).results);
  } catch {
    s = hit ? hit.s : fallback(env);
    at = now - SETTINGS_TTL + SETTINGS_RETRY;
  }
  cache.set(db, { at, s });
  return s;
}

// Drops what this isolate remembers (the admin panel after it wrote a setting; the tests).
export function forgetSettings(env) {
  if (env?.DB !== null && typeof env?.DB === 'object') cache.delete(env.DB);
}

// A request's settings, read once per request (cx: index.js).
export const cfgOf = (cx) => (cx.cfg ??= settings(cx.env, cx.now));
