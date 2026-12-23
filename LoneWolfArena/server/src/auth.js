// Who is calling. An account is the phone's Cloud identity: an RSA-2048 key, its id the first 32
// hex characters of SHA-256 of the public key's PEM text. Every call but GET /v1/status is signed:
//   X-WA-Id: <id>   X-WA-Ts: <unix ms, newer than the last one taken>   X-WA-Sig: <base64>
// (the ts at most TS_AHEAD ahead: THE TIME AHEAD below)
// over "WA1\n<METHOD>\n<PATH with query>\n<TS>\n<SHA-256 hex of the body>" (RSASSA-PKCS1-v1_5,
// SHA-256: what Godot's Crypto.sign(HASH_SHA256, text.sha256_buffer(), key) makes).
import { KEY_CACHE, PK_MAX, SEEN_STEP, TS_AHEAD } from './config.js';
import { API_DEFAULTS, apiLimits } from './limits.js';
import { HttpError } from './http.js';
import { cfgOf, verAtLeast } from './settings.js';
import { ID_RE, b64decode, b64encode, toHex, utf8 } from './util.js';

const HEAD = '-----BEGIN PUBLIC KEY-----\n';
const TAIL = '-----END PUBLIC KEY-----\n';
const ALG = { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' };

// The DER of a public key text written exactly as the game writes it (and as Node / OpenSSL do):
// the PEM armour, base64 in lines of 64 with LF, a final LF. Any other spelling of the same key
// would hash to another id, so only this one is taken: one key, one account.
export function pemDer(pem) {
  if (typeof pem !== 'string' || pem.length > PK_MAX || !pem.startsWith(HEAD) || !pem.endsWith(TAIL)) return null;
  const body = pem.slice(HEAD.length, pem.length - TAIL.length);
  const der = b64decode(body.replaceAll('\n', ''));
  if (!der || der.length === 0) return null;
  const b64 = b64encode(der);
  let wrapped = '';
  for (let i = 0; i < b64.length; i += 64) wrapped += b64.slice(i, i + 64) + '\n';
  return wrapped === body ? der : null;
}

// A verify key for an RSA-2048 (exponent 65537) public key text, or null.
export async function importPk(pem) {
  const der = pemDer(pem);
  if (!der) return null;
  let key;
  try {
    key = await crypto.subtle.importKey('spki', der, ALG, false, ['verify']);
  } catch {
    return null;
  }
  const alg = key.algorithm;
  if (alg.modulusLength !== 2048 || toHex(alg.publicExponent).replace(/^0+/, '') !== '10001') return null;
  return key;
}

// Imported keys per isolate (an id's key never changes: the id is the key's hash). Callers only
// pass a pem that hashes to the id (hello checks it; stored keys were checked at hello).
const keys = new Map();

export async function keyFor(id, pem) {
  const hit = keys.get(id);
  if (hit) {
    keys.delete(id); // least recently used goes first
    keys.set(id, hit);
    return hit;
  }
  const key = await importPk(pem);
  if (!key) return null;
  keys.set(id, key);
  if (keys.size > KEY_CACHE) keys.delete(keys.keys().next().value);
  return key;
}

export const keyCacheSize = () => keys.size;

const TS_RE = /^[1-9][0-9]{0,15}$/;

// The three auth headers, checked for form only (401 "sig" when one is missing or malformed).
export function authHeaders(req) {
  const id = req.headers.get('x-wa-id');
  const ts = req.headers.get('x-wa-ts');
  const sig = req.headers.get('x-wa-sig');
  if (!id || !ID_RE.test(id) || !ts || !TS_RE.test(ts) || !sig || sig.length > 700) throw new HttpError(401, 'sig');
  const t = Number(ts);
  if (!Number.isSafeInteger(t)) throw new HttpError(401, 'sig');
  return { id, ts: t, tsText: ts, sig };
}

export const signedText = (cx, tsText) => `WA1\n${cx.method}\n${cx.pathq}\n${tsText}\n${cx.bodyHash}`;

export async function verifySig(key, text, sigB64) {
  const sig = b64decode(sigB64);
  if (!sig || sig.length !== 256) return false;
  try {
    return await crypto.subtle.verify(ALG.name, key, sig, utf8(text));
  } catch {
    return false;
  }
}

// Whether the challenge `c` (an SQL name: the table or its alias) has a roster player who has not
// entered its match: no beat since START (START sets each one's beat to the START time) and no
// report. While one has not, nothing decides the match before NOSTART after START; from then on it
// is void when nobody of one side entered it, else the votes of those who entered decide and a
// missing player has no vote (src/settle.js decide, whose isMissing is this rule in JS:
// design/MONEY_AUTO.txt R8, R9).
export const missingSql = (c) =>
  `(${c}.started > 0 AND EXISTS (SELECT 1 FROM entries x WHERE x.tid = ${c}.tid AND x.st = 'in' AND x.vote IS NULL AND x.beat <= ${c}.started))`;

// The account, its live entry (active challenge) and that challenge's clock, in one read
// (a_missing: a roster player has not entered the match, for the NOSTART rule of src/settle.js isDue).
export const ACCOUNT_SQL = `SELECT a.id, a.pk, a.name, a.coins, a.win_coins, a.paid_coins, a.bought_paise, a.last_ts, a.closed,
  a.seen, a.rate_n, a.rate_win,
  e.tid AS active, c.state AS a_state, c.deadline AS a_deadline, c.first_report AS a_first, c.started AS a_started,
  ${missingSql('c')} AS a_missing
FROM accounts a
LEFT JOIN entries e ON e.pid = a.id AND e.st IN ('paid', 'in')
LEFT JOIN challenges c ON c.tid = e.tid
WHERE a.id = ?1`;

export const readAccount = (env, id) => env.DB.prepare(ACCOUNT_SQL).bind(id).first();

// Takes a verified call's ts (it must be newer than the last one: no replay) and counts it
// against the rate limit, in one conditional write: two calls with the same ts cannot both pass,
// and a call past RATE in the window writes nothing (?5 = RATE). RATE and RATE_WINDOW: config.js's, or
// the secret API_LIMITS' (src/limits.js THE HIDDEN NUMBERS): L below.
const TAKE_SQL = `UPDATE accounts SET last_ts = ?2, seen = ?3,
  rate_n = CASE WHEN ?3 >= rate_win + ?4 OR ?3 < rate_win THEN 1 ELSE rate_n + 1 END,
  rate_win = CASE WHEN ?3 >= rate_win + ?4 OR ?3 < rate_win THEN ?3 ELSE rate_win END
WHERE id = ?1 AND last_ts < ?2 AND closed = 0 AND NOT (?3 >= rate_win AND ?3 < rate_win + ?4 AND rate_n >= ?5)
RETURNING rate_n`;

// The calls the database counted in an account's rate window ({rate_n, rate_win}) at `now`: 0 when
// that window is over.
const counted = (a, now, L) => (now >= a.rate_win && now < a.rate_win + L.RATE_WINDOW ? a.rate_n : 0);

// THE GETS THAT WRITE NOTHING. A signed GET writes its account row at most once every SEEN_STEP;
// in between it is answered on the read alone (its ts must still be newer than the last one
// written). Those GETs are counted here, in this isolate only: per database binding (an isolate
// has one; the tests make many), id -> {win, n}, n = the calls of the id in the window that starts
// at win, the database's own count of it included. Past RATE such a GET is refused before any
// database call. Ids whose window is over are dropped once a minute, and at most GETS_MAX ids are
// kept (the oldest goes first). Two things follow, both accepted: the count is per isolate, so an
// account whose calls reach several isolates can read up to RATE a minute in each (its one write a
// minute still reaches the database); and a call refused with 429 "slow" does not spend its ts, so
// that ts stays valid until a newer one is taken (a GET only reads; every change keeps its own
// guard).
export const GETS_MAX = 5000;
const gets = new WeakMap();
const live = (g, now, L) => (g && now >= g.win && now < g.win + L.RATE_WINDOW ? g : null);

function getsOf(db, now, L) {
  let c = gets.get(db);
  if (!c) gets.set(db, (c = { swept: now, ids: new Map() }));
  if (now - c.swept >= L.RATE_WINDOW || now < c.swept) {
    for (const [id, g] of c.ids) if (!live(g, now, L)) c.ids.delete(id);
    c.swept = now;
  }
  return c.ids;
}

// One more GET of the id that wrote nothing (n: what the database counted in its window now).
function countGet(ids, id, acct, n, now, L) {
  let g = live(ids.get(id), now, L);
  if (!g) {
    ids.delete(id);
    if (ids.size >= GETS_MAX) ids.delete(ids.keys().next().value);
    g = { win: n > 0 ? acct.rate_win : now, n: 0 };
    ids.set(id, g);
  }
  g.n = Math.max(g.n, n) + 1;
}

// Whether the GETs this isolate counted for the id are past RATE now (no database call).
export const getsFull = (db, id, now, L = API_DEFAULTS) => (live(getsOf(db, now, L).get(id), now, L)?.n ?? 0) >= L.RATE;

// THE TIME AHEAD. A call's ts is at most TS_AHEAD (config.js) past the later of the server's clock
// and the account's last ts (0 for a new id); a call signed for a time further ahead is refused,
// 409 "clock", before anything is written, so its ts is never taken. So the ts taken stay near the
// time: a phone whose clock runs far ahead cannot put last_ts that far ahead (with its clock right
// again, the game's first call of each run would be 409 "ts" and need the retry), and a call signed
// for a later time is not taken long before that time. The later of the two, not the clock alone:
// an account whose last ts is ahead already (taken before this rule, or by a phone whose clock runs
// a little ahead) still gets in with the games' one retry of a 409 "ts", max(now, last + 1); a call
// moves last_ts at most TS_AHEAD past where it was. The games sign with the phone's own clock and
// never go back from it, so a phone more than TS_AHEAD ahead cannot get in (1.12 and 1.13 show
// SERVER NOT REACHABLE, as for any code they do not know); a code of its own, not "ts": no game
// repeats it, and DELETE MY DATA keeps the forget it refused for later instead of dropping it.
export function checkAhead(ts, now, last = 0) {
  if (ts > Math.max(now, last) + TS_AHEAD) throw new HttpError(409, 'clock');
}

// The checks come first, from the account row read already (403, 409, 429): a refused call writes
// nothing. The write's own WHERE repeats them for calls that race (but the time ahead: a racing call
// can only raise last_ts, which only widens it).
export async function take(cx, h, acct) {
  const now = cx.now;
  if (acct.closed) throw await closedError(cx.env, h.id);
  if (h.ts <= acct.last_ts) throw new HttpError(409, 'ts', { last: acct.last_ts });
  checkAhead(h.ts, now, acct.last_ts);
  const L = apiLimits(cx.env);
  const ids = getsOf(cx.env.DB, now, L);
  const g = live(ids.get(h.id), now, L);
  const n = counted(acct, now, L);
  if (n >= L.RATE || (g && g.n >= L.RATE)) throw new HttpError(429, 'slow');
  if (cx.method === 'GET' && acct.seen > now - SEEN_STEP) {
    countGet(ids, h.id, acct, n, now, L);
    return;
  }
  const r = await cx.env.DB.prepare(TAKE_SQL).bind(h.id, h.ts, now, L.RATE_WINDOW, L.RATE).first();
  if (!r) {
    // another call of this id took this ts (or a newer one) or the window's last call first, or a
    // recovery or a block closed it
    const a = await cx.env.DB.prepare('SELECT last_ts, closed, rate_n, rate_win FROM accounts WHERE id = ?1').bind(h.id).first();
    if (a?.closed) throw await closedError(cx.env, h.id);
    if (a && h.ts > a.last_ts && counted(a, now, L) >= L.RATE) throw new HttpError(429, 'slow');
    throw new HttpError(409, 'ts', { last: a ? a.last_ts : h.ts });
  }
  if (g) g.n = Math.max(g.n + 1, r.rate_n);
}

// A closed account's answer: 403 "blocked" when the admin panel blocked it (accounts.blocked,
// migration 0007; UNBLOCK opens it again), else 403 "closed": a recovery moved its coins to another
// phone for good (the game then stops calling). Read only for a closed account; a database without
// the column (0007 not applied yet) has no blocks.
export async function closedError(env, id) {
  let blocked = 0;
  try {
    blocked = await env.DB.prepare('SELECT blocked FROM accounts WHERE id = ?1').bind(id).first('blocked');
  } catch {
    blocked = 0;
  }
  return new HttpError(403, blocked === 1 ? 'blocked' : 'closed');
}

// The caller's account for any signed call but hello: 401 "hello" (unknown id), 401 "sig",
// 403 "closed" / "blocked", 409 "ts", 409 "clock", 429 "slow" (a GET past RATE in this isolate: at
// once, before the account is read).
export async function authenticate(cx) {
  const h = authHeaders(cx.req);
  if (cx.method === 'GET' && getsFull(cx.env.DB, h.id, cx.now, apiLimits(cx.env))) throw new HttpError(429, 'slow');
  const acct = await readAccount(cx.env, h.id);
  if (!acct) throw new HttpError(401, 'hello');
  const key = await keyFor(h.id, acct.pk);
  if (!key || !(await verifySig(key, signedText(cx, h.tsText), h.sig))) throw new HttpError(401, 'sig');
  await take(cx, h, acct);
  if (cx.gate) await accountGate(cx, acct);
  return acct;
}

// The caller's row as a call's own batch reads it. The account may go between authenticate and that
// batch (the admin panel's DELETE): 401 "hello" then, as for an id the server does not know.
export function present(row) {
  if (!row) throw new HttpError(401, 'hello');
  return row;
}

// The gates that ask for the 18+ statement while the runtime setting adult_only is on.
export const ADULT_GATES = Object.freeze(['paid', 'buy', 'withdraw']);

// The owner's rules for the caller of a gated call (index.js ROUTES: cx.gate), money v3 B15 and B16,
// both off by default: a paid room's create, join, invite and start refuse a game older than the
// runtime setting paid_min_version (403 "update" {what, msg, update_url}: the version its last hello
// gave, accounts.ver); paid rooms, BUY and WITHDRAW refuse a player who never said in the game that
// he is 18 or older (POST /v1/adult) while adult_only is on (403 "adult" {what, msg}). Checked after
// the signature, so only the account itself learns it. With both off nothing more is read (and the
// column adult, migration 0016, is read only while adult_only is on).
async function accountGate(cx, acct) {
  const cfg = await cfgOf(cx);
  const oldGame = cx.gate === 'paid' && cfg.paid_min_version !== '';
  const ask18 = cfg.adult_only && ADULT_GATES.includes(cx.gate);
  if (!oldGame && !ask18) return;
  const a = await cx.env.DB.prepare(`SELECT ver${ask18 ? ', adult' : ''} FROM accounts WHERE id = ?1`).bind(acct.id).first();
  if (oldGame && !verAtLeast(a?.ver, cfg.paid_min_version)) {
    throw new HttpError(403, 'update', { what: 'paid', msg: 'Update the game to play paid rooms.', update_url: cfg.update_url });
  }
  if (ask18 && !(Number(a?.adult) > 0)) {
    throw new HttpError(403, 'adult', { what: cx.gate, msg: 'Paid rooms, buying and withdrawing are for players 18 or older.' });
  }
}
