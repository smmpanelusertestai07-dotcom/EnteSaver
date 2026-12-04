// Test helpers: a D1 stand-in on node:sqlite, players with keys that sign like the game, a fake
// clock, and the money audit every test can run.
import assert from 'node:assert/strict';
import { createHash, generateKeyPair, generateKeyPairSync, sign } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { promisify } from 'node:util';
import worker from '../src/index.js';

const MIGRATIONS = ['0001_init.sql', '0002_buy.sql', '0003_team_withdraw.sql', '0004_host_fee_at_start.sql', '0005_win_wallet.sql'].map((f) => readFileSync(new URL(`../migrations/${f}`, import.meta.url), 'utf8'));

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

export function makeEnv(vars = {}) {
  const DB = new D1Shim();
  for (const sql of MIGRATIONS) DB.db.exec(sql);
  return { DB, TEST_MODE: 'true', ...vars };
}

// direct SQL for checks (not through the Worker)
export const q = (env, sql, ...a) => env.DB.db.prepare(sql).all(...a).map((r) => ({ ...r }));
export const q1 = (env, sql, ...a) => {
  const r = env.DB.db.prepare(sql).get(...a);
  return r ? { ...r } : null;
};

// ---- clock --------------------------------------------------------------------------------------
const realNow = Date.now;
// 2026-12-03 06:00 UTC = 11:30 IST
export const T0 = Date.UTC(2026, 11, 3, 6, 0, 0);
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

export async function hello(env, p, o = {}) {
  return post(env, p, '/v1/hello', { pk: p.pk, name: o.name ?? p.name, ver: '1.11.1' }, o);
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

// A challenge: host creates it (fee, size), the others join; returns the tid.
export async function challenge(env, host, others = [], o = {}) {
  const r = await post(env, host, '/v1/t/create', {
    code: o.code ?? '123456',
    name: o.name ?? 'TEST ROOM',
    size: o.size ?? 1,
    fee: o.fee ?? 10,
    rules: '',
    public: o.public ?? true,
    pw: false,
  });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  for (const p of others) {
    const j = await post(env, p, `/v1/t/${r.body.tid}/join`);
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
// Coins are only made by start / daily / admin ledger rows; everything else moves them:
//   SUM(balances) + escrow (fees held by open or started challenges) = coins ever made.
// Plus: every balance is the sum of its ledger rows (and the last row's bal); each paid fee comes
// back (refund) or out (prize) at most once; each challenge's escrow matches its state.
export function audit(env) {
  const made = q1(env, "SELECT COALESCE(SUM(d), 0) AS s FROM ledger WHERE kind IN ('start', 'daily', 'admin', 'buy', 'test', 'withdraw')").s;
  const balances = q1(env, 'SELECT COALESCE(SUM(coins), 0) AS s FROM accounts').s;
  const escrow = q1(env, "SELECT COALESCE(SUM(amt * held), 0) AS s FROM entries WHERE st IN ('paid', 'in')").s;
  assert.equal(balances + escrow, made, 'balances + escrow = coins ever given');

  const drift = q(
    env,
    `SELECT a.id, a.coins, a.paid_coins,
       (SELECT COALESCE(SUM(d), 0) FROM ledger l WHERE l.pid = a.id) AS s,
       (SELECT COALESCE(SUM(pd), 0) FROM ledger l WHERE l.pid = a.id) AS ps,
       (SELECT bal FROM ledger l WHERE l.pid = a.id ORDER BY n DESC LIMIT 1) AS last
     FROM accounts a`,
  ).filter((r) => r.s !== r.coins || r.ps !== r.paid_coins || (r.last !== null && r.last !== r.coins));
  assert.deepEqual(drift, [], 'every balance = the sum of its ledger rows');

  const entries = q(
    env,
    `SELECT e.tid, e.pid, e.st, e.held,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind = 'fee') AS fees,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind = 'refund') AS refunds,
       (SELECT COUNT(*) FROM ledger l WHERE l.pid = e.pid AND l.ref = e.tid AND l.kind = 'prize') AS prizes
     FROM entries e`,
  ).filter(
    (r) =>
      r.prizes > 1 ||
      (r.held === 0 && r.fees + r.refunds + r.prizes > 0) || // a host's fee not taken yet: no money moved
      r.fees - r.refunds - r.prizes !== (r.held && ['paid', 'in', 'lost'].includes(r.st) ? 1 : 0),
  );
  assert.deepEqual(entries, [], 'each fee refunded or paid out at most once');

  const challenges = q(
    env,
    `SELECT c.tid, c.state, c.pot, c.total,
       (SELECT COUNT(*) FROM entries e WHERE e.tid = c.tid AND e.st = 'paid') AS paid,
       (SELECT COUNT(*) FROM entries e WHERE e.tid = c.tid AND e.st IN ('paid', 'in')) AS live,
       (SELECT COALESCE(SUM(amt), 0) FROM entries e WHERE e.tid = c.tid AND e.st = 'in') AS held,
       (SELECT COALESCE(SUM(prize), 0) FROM entries e WHERE e.tid = c.tid) AS prizes,
       (SELECT COALESCE(SUM(amt), 0) FROM entries e WHERE e.tid = c.tid AND e.st IN ('won', 'lost')) AS played
     FROM challenges c`,
  ).filter(
    (r) =>
      r.paid > r.total ||
      (r.state === 'open' && r.live !== r.paid) ||
      (r.state === 'started' && (r.held !== r.pot || r.paid !== 0)) ||
      (r.state === 'done' && (r.live !== 0 || r.prizes !== r.pot || r.played !== r.pot)) ||
      (r.state === 'refunded' && (r.live !== 0 || r.prizes !== 0)),
  );
  assert.deepEqual(challenges, [], 'challenge escrow matches its state');

  const twice = q(env, "SELECT pid, COUNT(*) AS n FROM entries WHERE st IN ('paid', 'in') GROUP BY pid HAVING n > 1");
  assert.deepEqual(twice, [], 'one active challenge per player');
  const negative = q(env, 'SELECT id FROM accounts WHERE coins < 0 OR paid_coins < 0');
  assert.deepEqual(negative, [], 'no negative balance');
  return { made, balances, escrow };
}
