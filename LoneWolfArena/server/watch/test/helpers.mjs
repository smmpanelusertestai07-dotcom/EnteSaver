// wa-watch test helpers: a made-up world for one watch. The databases have the real migrations; the game's, the crash
// reports' and the copies' answer SELECTs only (anything else throws, and is kept in `asked`). The accounts server, the
// relay and the pay page that answer are the real ones, on the same database; the match server, the machine, the website
// and everything outside are made up here. Nothing leaves this process, and the clock comes from outside in every test.
import { readFileSync, readdirSync } from 'node:fs';
import api from '../../src/index.js';
import pay from '../../pay/src/index.js';
import { front } from '../../relay/src/front.js';
import { insertRow, moneyDb, backupDb } from '../../backup/test/helpers.mjs';
import { diagDb } from '../../diag/test/helpers.mjs';
import { D1Shim, IP_KEY } from '../../test/helpers.mjs';
import { CHECKS } from '../src/checks/all.js';
import { lookAt, lookout } from '../src/look.js';
import { run } from '../src/run.js';

export { insertRow };
export const MIN = 60000;
export const HOUR = 60 * MIN;
export const DAY = 24 * HOUR;
const IST = 330 * MIN;
/** A moment by the clock in India: at(27, '14:05') is 27 December 2026. */
export const at = (day, time = '12:00', month = 12, year = 2026) => Date.UTC(year, month - 1, day, ...time.split(':').map(Number)) - IST;
/** The number of its day. */
export const dayOf = (ms) => Math.floor((ms + IST) / DAY);

const HERE = new URL('../', import.meta.url);
export const WATCH_MIGRATIONS = readdirSync(new URL('migrations/', HERE)).filter((f) => /^\d{4}_.*\.sql$/.test(f)).sort();

/** The watch's own database. */
export function ownDb() {
  const db = new D1Shim();
  for (const f of WATCH_MIGRATIONS) db.db.exec(readFileSync(new URL(`migrations/${f}`, HERE), 'utf8'));
  return db;
}

/** db as the watch gets it: SELECTs only; every statement asked is in `asked`. The tests write past it, into db.db. */
export function readOnly(db) {
  const asked = [];
  return {
    db: db.db,
    asked,
    broken: null,                                   // set to an Error: the database does not answer
    prepare(sql) {
      asked.push(sql);
      if (this.broken) throw this.broken;
      if (!/^\s*SELECT\b/i.test(sql)) throw new Error(`the test's database only reads: ${sql.slice(0, 80)}`);
      return db.prepare(sql);
    },
    async batch(list) {
      if (this.broken) throw this.broken;
      return db.batch(list);
    },
  };
}

export const SITE = 'https://play.example';
export const MACHINE = 'https://match.example';
export const APK = '/dl/game-1.0.0.apk';
export const json = (status, body) => new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json; charset=utf-8' } });
const PK = new Uint8Array([0x50, 0x4b, 3, 4, 20, 0, 8, 8]);

/** The made-up outside: "HOST PATH" -> what it answers. */
const outside = () => ({
  [`${SITE}/`]: () => new Response('<!doctype html><title>Play</title>', { headers: { 'content-type': 'text/html; charset=utf-8' } }),
  [`${SITE}/get`]: () => new Response('', { status: 302, headers: { location: `${APK}?s=direct` } }),
  [`${SITE}${APK}?s=direct`]: (init) => {
    const part = /^bytes=(\d+)-\1$/.exec(init.headers?.range ?? '');
    const size = 150 * 1024 * 1024;
    return part
      ? new Response(PK.slice(0, 1), { status: 206, headers: { 'content-range': `bytes ${part[1]}-${part[1]}/${size}`, 'content-length': '1' } })
      : new Response(PK, { headers: { 'content-type': 'application/vnd.android.package-archive', 'content-length': String(size) } });
  },
  [`${MACHINE}/v1/mm`]: () => new Response(null, { status: 401 }),
  [`${MACHINE}/house/well`]: () => new Response('well\n', { headers: { 'content-type': 'text/plain' } }),
  'https://rdap.org/domain/play.example': () => new Response(JSON.stringify({ events: [
    { eventAction: 'registration', eventDate: '2026-12-01T00:00:00Z' }, { eventAction: 'expiration', eventDate: '2027-12-01T00:00:00Z' }] }), { headers: { 'content-type': 'application/rdap+json' } }),
});

/**
 * A world: { env, db, diag, copies, own, answers, asked, o, run(now), look(id, now, o) }.
 *   answers   what answers instead: answers.API = (req) => Response, answers['https://play.example/'] = (init) => Response
 *   asked     every request that was sent, as "NAME METHOD PATH"
 *   set       settings and secrets of the watch, and bindings left out (undefined)
 */
export function world(set = {}) {
  const db = readOnly(moneyDb({ migrations: false }));
  const diag = readOnly(diagDb());
  const copies = readOnly(backupDb());
  const own = ownDb();
  const answers = {};
  const asked = [];
  const real = {
    API: (req) => api.fetch(req, { DB: db, TEST_MODE: 'false', MAX_ACCOUNTS: '100', IP_KEY }),
    RELAY: (req) => front(req, {}),
    PAY: (req) => pay.fetch(req, { DB: db }),
    MATCH: () => json(401, { ok: false, err: 'sig' }),
  };
  const bound = (name) => ({
    async fetch(req) {
      const url = new URL(req.url);
      asked.push(`${name} ${req.method} ${url.pathname}${url.search}`);
      return (answers[name] ?? real[name])(req);
    },
  });
  const w = {
    db, diag, copies, own, answers, asked,
    time: 0,                                        // what the clock of the times (ms) says; an answer may move it on
    env: {
      DB: db, DIAG: diag, BACKUP: copies, WATCH: own,
      API: bound('API'), RELAY: bound('RELAY'), PAY: bound('PAY'), MATCH: bound('MATCH'), SITE_URL: SITE, ...set,
    },
    sent: [],                                       // the requests to the outside whole: { url, init }
  };
  const there = outside();
  w.o = {
    clock: () => w.time, askMs: 20000, pauseMs: 0, dbPauseMs: 0, lookMs: 60000,
    async fetch(url, init = {}) {
      asked.push(`${url.startsWith(SITE) ? 'SITE' : url.startsWith(MACHINE) ? 'MACHINE' : 'OUTSIDE'} ${init.method ?? 'GET'} ${url.replace(SITE, '').replace(MACHINE, '')}`);
      w.sent.push({ url, init });
      const f = answers[url] ?? there[url];
      if (!f) throw new TypeError(`nothing answers at ${url}`);
      return f(init);
    },
  };
  /** One run; ids: with these checks only. */
  w.run = (now, ...ids) => run(w.env, now, ids.length ? { ...w.o, checks: CHECKS.filter((c) => ids.includes(c.id)) } : w.o);
  /** One check's look by itself, with what the watch remembers. */
  w.look = async (id, now, o = {}) => {
    const before = o.before ?? new Map(rowsOf(own, 'SELECT * FROM checks').map((r) => [r.id, r]));
    return lookAt(CHECKS.find((c) => c.id === id), lookout(w.env, now, before, { ...w.o, ...o }));
  };
  /** What the watch remembers of a check; says: its state and kind as one text. */
  w.row = (id) => rowsOf(own, 'SELECT * FROM checks WHERE id = ?', id)[0];
  w.says = (id) => { const r = w.row(id); return r.kind ? `${r.state} ${r.kind}` : r.state; };
  w.set = (k, v) => db.db.prepare('INSERT INTO config (k, v) VALUES (?, ?) ON CONFLICT (k) DO UPDATE SET v = excluded.v').run(k, JSON.stringify(v));
  return w;
}

/** fn(log) with what the console is told kept in log ("error: ..."), not printed. */
export async function quiet(fn) {
  const log = [];
  const real = { log: console.log, warn: console.warn, error: console.error };
  for (const k of Object.keys(real)) console[k] = (...a) => log.push(`${k}: ${a.map(String).join(' ')}`);
  try {
    return await fn(log);
  } finally {
    Object.assign(console, real);
  }
}

export const rowsOf = (db, sql, ...a) => db.db.prepare(sql).all(...a).map((r) => ({ ...r }));

/** Everything a database holds, as one text: the same before and after when nobody wrote. */
export function dumpOf(db) {
  const tables = rowsOf(db, "SELECT name, sql FROM sqlite_master ORDER BY name");
  return JSON.stringify(tables.map((t) => [t, /^CREATE TABLE/i.test(t.sql ?? '') ? rowsOf(db, `SELECT * FROM "${t.name}"`) : null]));
}

// ---- rows for the game's database ----------------------------------------------------------------------------------

const id32 = (i) => i.toString(16).padStart(32, '0');
let made = 0;

/** n accounts made at `created`, last here at `seen`, each with `coins` and the row of the book that gave them. */
export function accounts(w, n, { created, seen = created, coins = 0, ...more } = {}) {
  const ids = [];
  for (let i = 0; i < n; i++) {
    const id = id32(++made + 0xa0000);
    insertRow(w.db, 'accounts', { id, pk: `key ${id}`, name: `Player ${made}`, ver: '1.0.0', coins, created, seen, ...more });
    if (coins) insertRow(w.db, 'ledger', { pid: id, d: coins, kind: 'bonus', ref: '', at: created, bal: coins });
    ids.push(id);
  }
  return ids;
}

/** A match that ended at `at`. */
export function match(w, when, { mode = 1, reason = 0, host = 'cf', players = 2, seconds = 240, late = 0, left = 0 } = {}) {
  const n = ++made;
  const row = { room: `q-${n}`, mode, winner: 0, reason, endTick: seconds * 60, lateTicks: late, players: Array.from({ length: players }, (_, i) => ({ slot: i, team: i % 2, left: i < left ? 60 : 0 })) };
  insertRow(w.db, 'match_results', { room: `q-${n}`, report: `r-${n}`, host, mode, reason, winner: 0, players, row: JSON.stringify(row), op: '', at: when });
}

/** A room with an entry, whole: its row and nothing else. */
export function room(w, o) {
  const tid = (++made + 0xb0000).toString(16).padStart(16, '0');
  insertRow(w.db, 'challenges', { tid, host: id32(1), host_name: 'H', name: 'N', code: '123456', fee: 10, size: 1, total: 2, created: o.deadline - 30 * MIN, ...o });
  return tid;
}

// ---- tables that other work brings (each only while its migration is not in this folder's databases yet) -----------

const has = (db, name) => rowsOf(db, "SELECT 1 AS yes FROM sqlite_master WHERE type = 'table' AND name = ?", name).length > 0;

/** The tickets of players who wrote to us. */
export function tickets(w) {
  if (!has(w.db, 'support_tickets')) {
    w.db.db.exec(`CREATE TABLE support_tickets (id INTEGER PRIMARY KEY AUTOINCREMENT, pid TEXT NOT NULL,
      topic TEXT NOT NULL CHECK (topic IN ('payment', 'withdraw', 'room', 'account', 'bug', 'privacy', 'idea', 'other')),
      state TEXT NOT NULL DEFAULT 'open' CHECK (state IN ('open', 'answered', 'closed')), at INTEGER NOT NULL, upd INTEGER NOT NULL, since INTEGER NOT NULL);
      CREATE INDEX support_tickets_state ON support_tickets (state, since);
      CREATE TABLE support_days (day INTEGER PRIMARY KEY, n INTEGER NOT NULL DEFAULT 0 CHECK (n >= 0));`);
  }
  let n = 0;
  return (o) => insertRow(w.db, 'support_tickets', { pid: `player ${++n}`, topic: 'other', state: 'open', at: o.since, upd: o.since, ...o });
}

/** The website's numbers of a day, by source. */
export function visits(w) {
  if (!has(w.db, 'site_days')) {
    w.db.db.exec(`CREATE TABLE site_days (day INTEGER NOT NULL, source TEXT NOT NULL, ver TEXT NOT NULL DEFAULT '', visits INTEGER NOT NULL DEFAULT 0,
      started INTEGER NOT NULL DEFAULT 0, done INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (day, source, ver));`);
  }
  return (o) => insertRow(w.db, 'site_days', o);
}

/** The searches for a match, for ten minutes, a host and a mode (README.txt, WHAT IT CANNOT SEE). */
export function searches(w) {
  if (!has(w.db, 'search_slots')) {
    w.db.db.exec(`CREATE TABLE search_slots (slot INTEGER NOT NULL, host TEXT NOT NULL, mode INTEGER NOT NULL, begun INTEGER NOT NULL DEFAULT 0,
      seated INTEGER NOT NULL DEFAULT 0, gone INTEGER NOT NULL DEFAULT 0, wait_s INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (slot, host, mode)) WITHOUT ROWID;`);
  }
  return (when, o) => insertRow(w.db, 'search_slots', { slot: Math.floor(when / (10 * MIN)), host: 'cf', mode: 1, ...o });
}

/** A kind of crash with n reports on the day of `when`. */
export function crash(w, when, n, { first = when, state = 'new' } = {}) {
  const hash = (++made).toString(16).padStart(16, '0');
  insertRow(w.diag, 'crash_groups', { hash, kind: 'exception', first_at: first, last_at: when, total: n, state });
  insertRow(w.diag, 'crash_hits', { hash, day: new Date(when + IST).toISOString().slice(0, 10), code: 100, n });
}
