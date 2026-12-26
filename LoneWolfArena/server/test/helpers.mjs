// Test helpers: a D1 stand-in on node:sqlite, players with keys that sign like the game, a fake
// clock, and the money audit every test can run.
import assert from 'node:assert/strict';
import { createHash, createHmac, generateKeyPair, generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { promisify } from 'node:util';
import worker from '../src/index.js';
import { forgetSettings } from '../src/settings.js';
import { istDate } from '../src/util.js';
import { NOTES_TABLES } from '../src/notify.js';

// Every migration of migrations/, in order (as `wrangler d1 migrations apply` runs them).
const MIGRATION_DIR = new URL('../migrations/', import.meta.url);
export const MIGRATION_FILES = readdirSync(MIGRATION_DIR).filter((f) => /^\d{4}_.*\.sql$/.test(f)).sort();
export const migrationSql = (f) => readFileSync(new URL(f, MIGRATION_DIR), 'utf8');
const MIGRATIONS = MIGRATION_FILES.map(migrationSql);

// ---- D1 stand-in --------------------------------------------------------------------------------
// prepare(sql).bind(...).first(col?) / all() / run() / raw(), batch([...]) as ONE transaction that
// rolls back on any error, exec(). Like D1: only ?NNN / ? parameters, the bound count must match,
// only null / number / string values. Every call first yields to the event loop (a network round
// trip), so concurrent requests interleave between their queries as they do against D1; a batch
// itself runs at once (D1 runs one batch at a time).
export class D1Shim {
  constructor() {
    this.db = new DatabaseSync(':memory:');
    this.calls = 0; // round trips (each query or batch)
    this.interleave = true;
  }

  prepare(sql) {
    return new ShimStatement(this, sql, []);
  }

  async batch(list) {
    await this.yieldTurn();
    this.calls++;
    this.db.exec('BEGIN');
    try {
      const out = list.map((s) => s.execute());
      this.db.exec('COMMIT');
      return out;
    } catch (e) {
      this.db.exec('ROLLBACK');
      throw e;
    }
  }

  async exec(sql) {
    this.db.exec(sql);
    return { count: 1, duration: 0 };
  }

  async yieldTurn() {
    if (this.interleave) await new Promise((r) => setImmediate(r));
  }
}

function parameterCount(sql) {
  let max = 0;
  let anon = 0;
  for (const m of sql.matchAll(/\?(\d*)/g)) {
    if (m[1]) max = Math.max(max, Number(m[1]));
    else anon++;
  }
  if (max && anon) throw new Error('shim: mixed ? and ?NNN parameters');
  return max || anon;
}

class ShimStatement {
  constructor(shim, sql, params) {
    this.shim = shim;
    this.sql = sql;
    this.params = params;
  }

  bind(...params) {
    for (const p of params) {
      const t = typeof p;
      if (!(p === null || t === 'string' || (t === 'number' && Number.isFinite(p)))) {
        throw new Error(`D1_TYPE_ERROR: Type '${t}' not supported for value '${p}'`);
      }
    }
    return new ShimStatement(this.shim, this.sql, params);
  }

  execute() {
    const want = parameterCount(this.sql);
    if (want !== this.params.length) {
      throw new Error(`D1_ERROR: Wrong number of parameter bindings for SQL query (${want} wanted, ${this.params.length} given)`);
    }
    const st = this.shim.db.prepare(this.sql);
    if (st.columns().length > 0) {
      const rows = st.all(...this.params).map((r) => ({ ...r }));
      const writes = /^\s*(INSERT|UPDATE|DELETE)\b/i.test(this.sql);
      const changes = writes ? Number(this.shim.db.prepare('SELECT changes() AS c').get().c) : 0;
      return { success: true, results: rows, meta: { changes, rows_read: rows.length } };
    }
    const r = st.run(...this.params);
    return { success: true, results: [], meta: { changes: Number(r.changes), last_row_id: Number(r.lastInsertRowid) } };
  }

  async first(col) {
    await this.shim.yieldTurn();
    this.shim.calls++;
    const row = this.execute().results[0] ?? null;
    if (col === undefined) return row;
    return row ? (row[col] ?? null) : null;
  }

  async all() {
    await this.shim.yieldTurn();
    this.shim.calls++;
    return this.execute();
  }

  async run() {
    await this.shim.yieldTurn();
    this.shim.calls++;
    return this.execute();
  }

  async raw() {
    const r = await this.all();
    return r.results.map((row) => Object.values(row));
  }
}

// The Worker secret IP_KEY (src/iphash.js): a new random one for every run, set through the env
// object (the real one is a secret, in no file).
export const IP_KEY = randomBytes(32).toString('base64');

// What ip_days.h is for ip, the counter `use` ("accounts", "restore") and the IST day of ms, worked
// out here with node:crypto rather than the server's code: HMAC-SHA256 under the key's 32 bytes.
export const ipDayOf = (use, ip, ms, key = IP_KEY) =>
  createHmac('sha256', Buffer.from(key, 'base64')).update(`wolf-arena/ip-day/v2|${use}|${istDate(ms)}|${ip}`).digest('hex');

// A fresh database with every migration, in test mode, with IP_KEY set (vars may change or drop
// it). cfg: runtime settings stored in the table `config` (as the admin panel stores them). The
// default turns the welcome bonus off so the money tests count only what they move, and the
// withdraw rule's purchase (withdraw_min_bought) off so the withdraw tests need no coin order
// first; each has its own tests (pass {} for the real defaults: a cfg given replaces this one).
//
// THE INBOX's runs of the money tests (test/notes_modes.test.mjs): with WA_NOTES=on every env made
// here has the setting notes on (unless the test sets it), with WA_NOTES=gone notes is off and
// migration 0018's tables are dropped. Unset (npm test): notes off, its default.
const NOTES_MODE = process.env.WA_NOTES ?? '';
// (a test that turns notes on itself needs the tables: skipped in the WA_NOTES=gone run)
export const NOTES_GONE = NOTES_MODE === 'gone' ? 'the INBOX tables are dropped in this run (WA_NOTES=gone)' : false;
export function makeEnv(vars = {}, cfg = { signup_bonus: 0, withdraw_min_bought: 0 }) {
  const DB = new D1Shim();
  for (const sql of MIGRATIONS) DB.db.exec(sql);
  if (NOTES_MODE === 'gone') for (const t of NOTES_TABLES) DB.db.exec(`DROP TABLE ${t}`);
  const env = { DB, TEST_MODE: 'true', IP_KEY, ...vars };
  for (const [k, v] of Object.entries(cfg)) setCfg(env, k, v);
  if (NOTES_MODE === 'on' && !Object.hasOwn(cfg, 'notes')) setCfg(env, 'notes', true);
  return env;
}

// Stores one runtime setting (any JSON, checked or not: the loader must cope) and makes the
// server read the settings again at once.
export function setCfg(env, k, v) {
  env.DB.db
    .prepare("INSERT INTO config (k, v, at, by) VALUES (?, ?, 0, 'test') ON CONFLICT (k) DO UPDATE SET v = excluded.v")
    .run(k, typeof v === 'string' && v.startsWith('RAW:') ? v.slice(4) : JSON.stringify(v));
  forgetSettings(env);
}

export function dropCfg(env, k) {
  env.DB.db.prepare('DELETE FROM config WHERE k = ?').run(k);
  forgetSettings(env);
}

// direct SQL for checks (not through the Worker)
export const q = (env, sql, ...a) => env.DB.db.prepare(sql).all(...a).map((r) => ({ ...r }));
export const q1 = (env, sql, ...a) => {
  const r = env.DB.db.prepare(sql).get(...a);
  return r ? { ...r } : null;
};

// ---- clock --------------------------------------------------------------------------------------
const realNow = Date.now;
// 2026-12-17 06:00 UTC = 11:30 IST: after config ORDERS_WATCHED_FROM, so the orders the tests make
// (some a few days before T0) are the ones the automatic checks ask about
export const T0 = Date.UTC(2026, 11, 17, 6, 0, 0);
export const clock = {
  t: T0,
  set(ms = T0) {
    this.t = ms;
    Date.now = () => this.t;
  },
  add(ms) {
    this.t += ms;
  },
  restore() {
    Date.now = realNow;
  },
};
export const SEC = 1000;
export const MIN = 60 * SEC;

// ---- players ------------------------------------------------------------------------------------
const KEY_OPTS = {
  modulusLength: 2048,
  publicKeyEncoding: { type: 'spki', format: 'pem' },
  privateKeyEncoding: { type: 'pkcs8', format: 'pem' },
};
const keyPool = [];

// RSA-2048 keys made ahead in the thread pool (each takes a while).
export async function makeKeys(n) {
  const gen = promisify(generateKeyPair);
  const made = await Promise.all(Array.from({ length: n }, () => gen('rsa', KEY_OPTS)));
  for (const k of made) keyPool.push({ pk: k.publicKey, sk: k.privateKey });
}

export function newKey() {
  if (keyPool.length) return keyPool.pop();
  const k = generateKeyPairSync('rsa', KEY_OPTS);
  return { pk: k.publicKey, sk: k.privateKey };
}

export const idOf = (pk) => createHash('sha256').update(pk).digest('hex').slice(0, 32);
export const sha256 = (s) => createHash('sha256').update(s).digest('hex');

export class Player {
  constructor(name, o = {}) {
    const k = o.key || newKey();
    this.name = name;
    this.pk = k.pk; // SPKI PEM: 451 characters, lines of 64, a final LF (like the game's)
    this.sk = k.sk;
    this.id = idOf(k.pk);
    this.ts = 0;
    this.ip = o.ip || '198.51.100.7';
  }

  nextTs() {
    this.ts = Math.max(Date.now(), this.ts + 1); // like the client: max(now, last + 1)
    return this.ts;
  }
}

// A request signed as the game signs (Crypto.sign(HASH_SHA256, text.sha256_buffer(), key):
// RSASSA-PKCS1-v1_5 over SHA-256 of the text = node's sign('sha256', text, key)).
// o: ts, ip, id, sig, signKey, signPath, signMethod, signBody (override what is signed or sent).
export function signedRequest(p, method, path, body, o = {}) {
  const text = body === undefined ? '' : typeof body === 'string' ? body : JSON.stringify(body);
  const ts = o.ts ?? p.nextTs();
  if (typeof ts === 'number') p.ts = Math.max(p.ts, ts);
  const signedBody = o.signBody ?? (method === 'GET' ? '' : text);
  const signed = `WA1\n${o.signMethod ?? method}\n${o.signPath ?? path}\n${ts}\n${sha256(signedBody)}`;
  const sig = o.sig ?? sign('sha256', Buffer.from(signed, 'utf8'), o.signKey ?? p.sk).toString('base64');
  const headers = { 'x-wa-id': o.id ?? p.id, 'x-wa-ts': String(ts), 'x-wa-sig': sig, 'cf-connecting-ip': o.ip ?? p.ip };
  if (method !== 'GET') headers['content-type'] = 'application/json';
  return new Request(`http://wa.test${path}`, { method, headers, body: method === 'GET' ? undefined : text });
}

export async function send(env, req) {
  const res = await worker.fetch(req, env);
  const body = await res.json();
  assert.equal(typeof body.now, 'number', 'every answer carries now');
  return { status: res.status, body };
}

// Like the game's ServerApi: a 409 "ts" (another call of this player took a newer ts first) is
// repeated once with ts = max(now, last + 1). Calls given an explicit ts are sent as they are.
export async function call(env, p, method, path, body, o = {}) {
  const r = await send(env, signedRequest(p, method, path, body, o));
  if (o.ts !== undefined || r.status !== 409 || r.body.err !== 'ts') return r;
  const ts = Math.max(Date.now(), r.body.last + 1, p.ts + 1);
  return send(env, signedRequest(p, method, path, body, { ...o, ts }));
}
export const get = (env, p, path, o) => call(env, p, 'GET', path, undefined, o);
export const post = (env, p, path, body = {}, o) => call(env, p, 'POST', path, body, o);

// Many POSTs of one player at the same moment: each is sent again for as long as another of them took
// a newer ts first, so every one gets its own answer, in whatever order their signatures were checked.
export async function postOfMany(env, p, path, body = {}) {
  for (let i = 1; ; i++) {
    const r = await post(env, p, path, body);
    if (r.status !== 409 || r.body.err !== 'ts' || i === 100) return r;
  }
}

export async function hello(env, p, o = {}) {
  return post(env, p, '/v1/hello', { pk: p.pk, name: o.name ?? p.name, ver: o.ver ?? '1.11.1' }, o);
}

// Players that said hello (each from its own IP unless given).
export async function players(env, n, prefix = 'P') {
  const out = [];
  for (let i = 0; i < n; i++) {
    const p = new Player(`${prefix}${i + 1}`, { ip: `198.51.100.${(i % 200) + 1}` });
    const r = await hello(env, p);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    out.push(p);
  }
  return out;
}

export async function sweep(env) {
  await worker.scheduled({ cron: '*/5 * * * *', scheduledTime: Date.now() }, env, { waitUntil() {} });
}

export const coins = (env, p) => q1(env, 'SELECT coins FROM accounts WHERE id = ?', p.id).coins;
// {coins, win_coins, deposit} of a player as the database has them
export function wallet(env, p) {
  const a = q1(env, 'SELECT coins, win_coins FROM accounts WHERE id = ?', p.id);
  return { coins: a.coins, win_coins: a.win_coins, deposit: a.coins - a.win_coins };
}

// Adds DEPOSIT and WINNING coins the way an admin does: the balance change with its 'admin'
// ledger row (d = both, w = the winning part).
export function give(env, p, deposit = 0, win = 0) {
  env.DB.db.prepare('UPDATE accounts SET coins = coins + ?, win_coins = win_coins + ? WHERE id = ?').run(deposit + win, win, p.id);
  env.DB.db
    .prepare("INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note) SELECT id, ?, ?, 'admin', '', ?, coins, 'test' FROM accounts WHERE id = ?")
    .run(deposit + win, win, Date.now(), p.id);
}

// Coins p bought, as a paid coin order leaves them for the gift rules (src/giftrules.js): the
// balance and a 'buy' ledger row at `at` (ref: an order id no order has; a negative amount writes a
// purchase taken back). bought_paise is left alone (the BOUGHT audit works it out from the paid
// orders): for tests whose point is not the purchase (buyCoins makes a real one).
let fakeOrders = 0;
export function bought(env, p, coins, at = Date.now()) {
  const ref = `WA${(++fakeOrders).toString(16).toUpperCase().padStart(24, 'F')}`;
  env.DB.db.prepare('UPDATE accounts SET coins = coins + ? WHERE id = ?').run(coins, p.id);
  env.DB.db
    .prepare("INSERT INTO ledger (pid, d, w, kind, ref, at, bal) SELECT id, ?, 0, 'buy', ?, ?, coins FROM accounts WHERE id = ?")
    .run(coins, ref, at, p.id);
}

// A gift as the server wrote it before only bought coins could be sent: both ledger rows and the
// gift's row, from the sender's DEPOSIT (the test makes sure it has the coins).
export function legacyGift(env, from, to, amount, op, at = Date.now()) {
  const db = env.DB.db;
  db.prepare('UPDATE accounts SET coins = coins - ? WHERE id = ?').run(amount, from.id);
  db.prepare('UPDATE accounts SET coins = coins + ? WHERE id = ?').run(amount, to.id);
  const both = 'FROM accounts s JOIN accounts r ON r.id = ? WHERE s.id = ?';
  db.prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note) SELECT s.id, ?, 0, 'gift', r.id, ?, s.coins, r.name ${both}`).run(-amount, at, to.id, from.id);
  db.prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note) SELECT r.id, ?, 0, 'gift', s.id, ?, r.coins, s.name ${both}`).run(amount, at, to.id, from.id);
  db.prepare(`INSERT INTO gifts (pid, op, rid, amount, name, at, coins, win_coins) SELECT s.id, ?, r.id, ?, r.name, ?, s.coins, s.win_coins ${both}`).run(op, amount, at, to.id, from.id);
}

// The gift rule over the whole database: no account sent more coins as gifts in this life (since
// its row's created) than its 'buy' rows of this life bought (a purchase taken back left out) plus
// its gifts of this life given back. Not part of audit(): gifts made before the rule need not keep
// it.
export function giftsWithinBought(env) {
  const over = q(
    env,
    `SELECT a.id,
       (SELECT COALESCE(SUM(-l.d), 0) FROM ledger l WHERE l.pid = a.id AND l.kind = 'gift' AND l.d < 0 AND l.at >= a.created) AS sent,
       (SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE l.pid = a.id AND l.kind = 'buy' AND l.d > 0 AND l.at >= a.created) AS bought,
       (SELECT COALESCE(SUM(b.amount), 0) FROM gift_backs b WHERE b.pid = a.id AND b.gat >= a.created) AS back
     FROM accounts a`,
  ).filter((r) => r.sent > r.bought + r.back);
  assert.deepEqual(over, [], 'no account sent more coins as gifts than it bought, plus its gifts given back');
}

// ---- coin orders -------------------------------------------------------------------------------
// TranzUPI's hosted payment page as far as the server reads it: the QR (POST /v1/buy answers 502
// "pay" for a page without one: MONEY_AUTO D9).
export const QR_PAGE = '<img id="qr-image" src="data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=" alt="">';

// A stand-in for TranzUPI in place of fetch until restore(): create-order, the payment page and
// check-order-status, which says gw.status[oid] ('PENDING' until a test sets 'SUCCESS' or
// 'FAILURE') for the amount the order was made with. gw.asked: every order check-order-status was
// asked about, in order (whoever asked: the cron, a read, a webhook).
export function fakePay() {
  const gw = { status: {}, amounts: {}, vkey: {}, asked: [], real: globalThis.fetch };
  globalThis.fetch = async (url, init = {}) => {
    const u = String(url);
    const f = new URLSearchParams(String(init.body ?? ''));
    if (u.endsWith('/api/create-order')) {
      gw.amounts[f.get('order_id')] = f.get('amount');
      gw.vkey[f.get('order_id')] = f.get('verify_key');
      return Response.json({ status: true, result: { orderId: f.get('order_id'), payment_url: 'https://tranzupi.com/pay/TOKEN7' } });
    }
    if (u === 'https://tranzupi.com/pay/TOKEN7') return new Response(QR_PAGE);
    if (u.endsWith('/api/check-order-status')) {
      const oid = f.get('order_id');
      gw.asked.push(oid);
      return Response.json({ status: 'COMPLETED', result: { orderId: oid, status: gw.status[oid] ?? 'PENDING', amount: gw.amounts[oid], utr: `UTR${oid.slice(-6)}` } });
    }
    throw new Error(`unexpected fetch ${u}`);
  };
  gw.restore = () => {
    globalThis.fetch = gw.real;
  };
  return gw;
}

// A coin order of p for pack (an id of the runtime setting `packs`), made with POST /v1/buy. With
// gw (fakePay()) the order is left to the test; without, it is paid at once the way the game sees
// it (TranzUPI says SUCCESS, GET /v1/buy/<oid> credits it). Returns the order's answer.
export async function buyCoins(env, p, pack = 'p10', gw = null) {
  env.TRANZUPI_KEY ||= 'k-test';
  const own = gw ?? fakePay();
  try {
    const o = await post(env, p, '/v1/buy', { pack });
    assert.equal(o.status, 200, JSON.stringify(o.body));
    if (gw) return o.body;
    own.status[o.body.oid] = 'SUCCESS';
    const s = await get(env, p, `/v1/buy/${o.body.oid}`);
    assert.equal(s.body.state, 'paid', JSON.stringify(s.body));
    return s.body;
  } finally {
    if (!gw) own.restore();
  }
}

// A challenge: host creates it (fee, size), the others join; returns the tid. o.app: 'unity' as the
// Unity game sends it (its results come from the online referee), none as the Godot game does.
export async function challenge(env, host, others = [], o = {}) {
  const r = await post(env, host, '/v1/t/create', {
    code: o.code ?? '123456',
    name: o.name ?? 'TEST ROOM',
    size: o.size ?? 1,
    fee: o.fee ?? 10,
    rules: '',
    public: o.public ?? true,
    pw: false,
    app: o.app,
  });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  for (const p of others) {
    const j = await post(env, p, `/v1/t/${r.body.tid}/join`, { app: o.app });
    assert.equal(j.status, 200, JSON.stringify(j.body));
  }
  return r.body.tid;
}

// Starts tid with the roster [[player, team], ...].
export async function startWith(env, host, tid, roster) {
  const r = await post(env, host, `/v1/t/${tid}/start`, { roster: roster.map(([p, team]) => ({ id: p.id, team })) });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body;
}

// ---- the money audit ----------------------------------------------------------------------------
// Coins are made (or taken out of the game) only by the kinds in MADE; everything else moves them:
//   SUM(balances) + escrow (fees held by open or started challenges) = SUM(d) of the MADE rows.
// Per account: coins = SUM(d), win_coins = SUM(w), paid_coins = SUM(pd) of its ledger rows, the
// last row's bal = coins, 0 <= win_coins <= coins. Per entry: its fee comes back (refund) or out
// (prize) at most once, each part to its wallet. Per challenge: its escrow matches its state and a
// settled one created or lost nothing. Gifts: two rows each (sender -, receiver +), DEPOSIT only;
// a gift given back (gift_backs) at most in full, its coins moved by two DEPOSIT rows.
// Withdrawals: the diamonds taken once, given back at most once, and only for a rejected request.
// BOUGHT (migration 0009 on): each account's bought_paise, which the server keeps in step batch by
// batch, = what tools/fill_bought.sql works out from nothing (the paid orders, the recover_in rows,
// the admin log's deletes).
export const MADE = ['start', 'daily', 'bonus', 'admin', 'admin_bonus', 'buy', 'test', 'withdraw', 'withdraw_back', 'writeoff'];

export function audit(env) {
  const made = q1(env, `SELECT COALESCE(SUM(d), 0) AS s FROM ledger WHERE kind IN (${MADE.map((k) => `'${k}'`).join(', ')})`).s;
  const balances = q1(env, 'SELECT COALESCE(SUM(coins), 0) AS s FROM accounts').s;
  const escrow = q1(env, "SELECT COALESCE(SUM(amt * held), 0) AS s FROM entries WHERE st IN ('paid', 'in')").s;
  // what the cups hold or the game kept of them (migration 0026: their book; tools/check_cups.sql)
  const inCups = q(env, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'cup_book'").length
    ? q1(env, "SELECT COALESCE(SUM(CASE WHEN kind = 'in' THEN amount WHEN kind = 'house' THEN 0 ELSE -amount END), 0) AS s FROM cup_book").s
    : 0;
  assert.equal(balances + escrow + inCups, made, 'balances + escrow = coins ever given');
  const kinds = q(env, `SELECT DISTINCT kind FROM ledger WHERE kind NOT IN (${MADE.map((k) => `'${k}'`).join(', ')})`).map((r) => r.kind);
  for (const k of kinds) assert.ok(['fee', 'refund', 'prize', 'recover_in', 'recover_out', 'gift'].includes(k), `a kind the audit knows: ${k}`);

  const drift = q(
    env,
    `SELECT a.id, a.coins, a.win_coins, a.paid_coins,
       (SELECT COALESCE(SUM(d), 0) FROM ledger l WHERE l.pid = a.id) AS s,
       (SELECT COALESCE(SUM(w), 0) FROM ledger l WHERE l.pid = a.id) AS ws,
       (SELECT COALESCE(SUM(pd), 0) FROM ledger l WHERE l.pid = a.id) AS ps,
       (SELECT bal FROM ledger l WHERE l.pid = a.id ORDER BY n DESC LIMIT 1) AS last
     FROM accounts a`,
  ).filter(
    (r) =>
      r.s !== r.coins ||
      r.ws !== r.win_coins ||
      r.ps !== r.paid_coins ||
      (r.last !== null && r.last !== r.coins) ||
      r.win_coins < 0 ||
      r.win_coins > r.coins,
  );
  assert.deepEqual(drift, [], 'every balance and its winning part = the sums of its ledger rows; 0 <= win_coins <= coins');

  const entries = q(
    env,
    `SELECT e.tid, e.pid, e.st, e.held, e.amt, e.win_amt,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind = 'fee') AS fees,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind = 'refund') AS refunds,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind = 'prize') AS prizes,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind IN ('fee', 'refund')
          AND NOT ((l.kind = 'fee' AND l.d = -e.amt AND l.w = -e.win_amt) OR (l.kind = 'refund' AND l.d = e.amt AND l.w = e.win_amt))) AS odd
     FROM entries e`,
  ).filter(
    (r) =>
      r.prizes > 1 ||
      r.win_amt < 0 ||
      r.win_amt > r.amt ||
      (r.held === 0 && r.fees + r.refunds + r.prizes > 0) || // a host's fee not taken yet: no money moved
      r.fees - r.refunds - r.prizes !== (r.held && ['paid', 'in', 'lost'].includes(r.st) ? 1 : 0) ||
      // (a player who left and joined again pays again with the parts of that time: only the
      // last fee row must match the entry; earlier pairs cancel out)
      (r.fees <= 1 && r.odd > 0),
  );
  assert.deepEqual(entries, [], 'each fee refunded or paid out at most once, each part to its wallet');

  const challenges = q(
    env,
    `SELECT c.tid, c.state, c.pot, c.total,
       (SELECT COUNT(*) FROM entries e WHERE e.tid = c.tid AND e.st = 'paid') AS paid,
       (SELECT COUNT(*) FROM entries e WHERE e.tid = c.tid AND e.st IN ('paid', 'in')) AS live,
       (SELECT COALESCE(SUM(amt), 0) FROM entries e WHERE e.tid = c.tid AND e.st = 'in') AS held,
       (SELECT COALESCE(SUM(prize), 0) FROM entries e WHERE e.tid = c.tid) AS prizes,
       (SELECT COALESCE(SUM(amt), 0) FROM entries e WHERE e.tid = c.tid AND e.st IN ('won', 'lost')) AS played,
       (SELECT COALESCE(SUM(amt * held), 0) FROM entries e WHERE e.tid = c.tid AND e.st IN ('paid', 'in')) AS escrow,
       (SELECT COALESCE(SUM(d), 0) FROM ledger l WHERE l.ref = c.tid AND l.kind IN ('fee', 'refund', 'prize')) AS net,
       (SELECT COALESCE(SUM(d), 0) FROM ledger l WHERE l.ref = c.tid AND l.kind = 'prize') AS paidout,
       (SELECT COALESCE(SUM(w), 0) FROM ledger l WHERE l.ref = c.tid AND l.kind = 'prize') AS wonw
     FROM challenges c`,
  ).filter(
    (r) =>
      r.paid > r.total ||
      r.net !== -r.escrow || // what the players paid in and got back = what the challenge holds now
      r.paidout !== r.wonw || // a prize goes to WINNING, all of it
      (r.state === 'open' && r.live !== r.paid) ||
      (r.state === 'started' && (r.held !== r.pot || r.paid !== 0)) ||
      (r.state === 'done' && (r.live !== 0 || r.prizes !== r.pot || r.played !== r.pot || r.paidout !== r.pot)) ||
      (r.state === 'refunded' && (r.live !== 0 || r.prizes !== 0 || r.paidout !== 0)),
  );
  assert.deepEqual(challenges, [], 'challenge escrow matches its state; a settled challenge made or lost nothing');

  const gifts = q1(
    env,
    `SELECT (SELECT COUNT(*) FROM gifts) AS g, (SELECT COALESCE(SUM(amount), 0) FROM gifts) AS amt,
       (SELECT COUNT(*) FROM ledger WHERE kind = 'gift') AS rows, (SELECT COALESCE(SUM(d), 0) FROM ledger WHERE kind = 'gift') AS net,
       (SELECT COALESCE(SUM(-d), 0) FROM ledger WHERE kind = 'gift' AND d < 0) AS sent,
       (SELECT COUNT(*) FROM ledger WHERE kind = 'gift' AND (w != 0 OR d = 0)) AS odd`,
  );
  assert.deepEqual([gifts.rows, gifts.net, gifts.sent, gifts.odd], [2 * gifts.g, 0, gifts.amt, 0], 'gifts: two DEPOSIT rows each, nothing made or lost');
  // Gifts given back (gift_backs, migration 0015 on): a gift there is, never more than its amount in
  // all; each row's coins moved by exactly two 'admin' rows of its admin action (ref 'L' || log):
  // one of -amount and one of +amount, DEPOSIT only.
  if (q(env, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'gift_backs'").length > 0) {
    const over = q(
      env,
      `SELECT b.pid, b.op, SUM(b.amount) AS back, g.amount FROM gift_backs b LEFT JOIN gifts g ON g.pid = b.pid AND g.op = b.op
       GROUP BY b.pid, b.op HAVING g.amount IS NULL OR SUM(b.amount) > g.amount`,
    );
    assert.deepEqual(over, [], 'gifts given back: a gift there is, at most its amount');
    const moved = q(
      env,
      `SELECT b.n, b.amount,
         (SELECT COUNT(*) FROM ledger l WHERE l.kind = 'admin' AND l.ref = 'L' || b.log) AS rows,
         (SELECT COUNT(*) FROM ledger l WHERE l.kind = 'admin' AND l.ref = 'L' || b.log AND l.d = -b.amount AND l.w = 0) AS outs,
         (SELECT COUNT(*) FROM ledger l WHERE l.kind = 'admin' AND l.ref = 'L' || b.log AND l.d = b.amount AND l.w = 0) AS ins
       FROM gift_backs b`,
    ).filter((r) => r.rows !== 2 || r.outs !== 1 || r.ins !== 1);
    assert.deepEqual(moved, [], 'each gift given back moved its coins with two DEPOSIT rows of its admin action');
  }

  // Withdrawals: each request took its diamonds once (one withdraw row of -amount, from WINNING); a
  // waiting or paid one has no coins-back row, a rejected one (REJECT, returned, cancelled, bounced)
  // at most one (none: its account was gone), of exactly its amount, to WINNING.
  const wd = q(
    env,
    `SELECT w.wid, w.state, w.amount,
       (SELECT COUNT(*) FROM ledger l WHERE l.ref = w.wid AND l.kind = 'withdraw') AS outs,
       (SELECT COUNT(*) FROM ledger l WHERE l.ref = w.wid AND l.kind = 'withdraw' AND (l.d != -w.amount OR l.w != -w.amount)) AS oddout,
       (SELECT COUNT(*) FROM ledger l WHERE l.ref = w.wid AND l.kind = 'withdraw_back') AS backs,
       (SELECT COUNT(*) FROM ledger l WHERE l.ref = w.wid AND l.kind = 'withdraw_back' AND (l.d != w.amount OR l.w != w.amount)) AS oddback
     FROM withdrawals w`,
  ).filter((r) => r.outs !== 1 || r.oddout > 0 || r.oddback > 0 || r.backs > (r.state === 'rejected' ? 1 : 0));
  assert.deepEqual(wd, [], 'withdrawals: the diamonds taken once, given back at most once and only for a rejected request');

  const twice = q(env, "SELECT pid, COUNT(*) AS n FROM entries WHERE st IN ('paid', 'in') GROUP BY pid HAVING n > 1");
  assert.deepEqual(twice, [], 'one active challenge per player');
  const negative = q(env, 'SELECT id FROM accounts WHERE coins < 0 OR paid_coins < 0 OR win_coins < 0');
  assert.deepEqual(negative, [], 'no negative balance');

  if (q(env, "SELECT 1 FROM pragma_table_info('accounts') WHERE name = 'bought_paise'").length > 0) {
    const off = q(env, BOUGHT_SQL).filter((r) => r.have !== r.want);
    assert.deepEqual(off, [], 'BOUGHT: every bought_paise = its paid orders and those of the accounts restored into it');
  }
  const wrong = moneyOff(env) ?? {};
  if (inCups && wrong.coins_off === -inCups) delete wrong.coins_off; // (tools/check_cups.sql counts them)
  delete wrong.orders_off; // (tests write paid orders in by hand; test/check_money.test.mjs holds this one)
  assert.deepEqual(wrong, {}, 'tools/check_money.sql finds nothing wrong either');
  return { made, balances, escrow };
}

// tools/fill_bought.sql as a read: its WITH part, then each account's column and what it works out.
// tools/check_bought.sql: README DEPLOY's check after the fill ({accounts, off}).
export const FILL_BOUGHT = readFileSync(new URL('../tools/fill_bought.sql', import.meta.url), 'utf8');
export const CHECK_BOUGHT = readFileSync(new URL('../tools/check_bought.sql', import.meta.url), 'utf8');

// tools/check_money.sql: the rules of audit() above as one statement for the live database (DEPLOY_MONEY_V3.txt
// steps 0, 5 and 9): what it finds wrong, {name_off: how much}; {} when every coin has its place. A database from
// before it (a test of an early migration) has not every column yet: null.
export const CHECK_MONEY = readFileSync(new URL('../tools/check_money.sql', import.meta.url), 'utf8');
export function moneyOff(env) {
  let row;
  try {
    row = q1(env, CHECK_MONEY);
  } catch (e) {
    if (/no such (table|column)/.test(e.message)) return null;
    throw e;
  }
  return Object.fromEntries(Object.entries(row).filter(([k, n]) => k.endsWith('_off') && n !== 0));
}
const FILL_WITH = FILL_BOUGHT.replace(/^--.*\n/gm, '').split('UPDATE accounts SET bought_paise')[0];
export const BOUGHT_SQL = `${FILL_WITH} SELECT a.id, a.bought_paise AS have, COALESCE((SELECT paise FROM paid WHERE paid.root = a.id), 0) AS want FROM accounts a`;
