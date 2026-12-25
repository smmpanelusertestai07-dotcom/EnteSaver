// wa-backup test helpers: the money database as wa-api and wa-pay migrate it (every file of
// server/migrations and server/pay/migrations, in name order, and the two migrations tables wrangler
// keeps), behind a proxy that refuses and records anything but a SELECT; wa-backup's own database;
// wa-diag's database; and the cron, run through the Worker's own scheduled handler.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { D1Shim } from '../../test/helpers.mjs';
import { diagDb } from '../../diag/test/helpers.mjs';
import worker from '../src/index.js';
import { kindOf } from '../src/snapshot.js';

const SERVER = new URL('../../', import.meta.url);
const filesOf = (dir) => readdirSync(new URL(dir, SERVER)).filter((f) => /^\d{4}_.*\.sql$/.test(f)).sort();
export const MONEY_MIGRATIONS = filesOf('migrations/');
export const PAY_MIGRATIONS = filesOf('pay/migrations/');
export const BACKUP_MIGRATIONS = filesOf('backup/migrations/');
const sqlOf = (dir, f) => readFileSync(new URL(`${dir}${f}`, SERVER), 'utf8');
export const README = readFileSync(new URL('backup/README.txt', SERVER), 'utf8');

// What `wrangler d1 migrations apply` makes besides the migrations: its own table of applied files
// (d1_migrations for wa-api's, d1_migrations_pay for wa-pay's: pay/wrangler.toml)
const MIGRATIONS_TABLE = (t) =>
  `CREATE TABLE ${t} (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE, applied_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP NOT NULL)`;

// Every statement prepared on a database made here is kept in its `asked` ({sql, at}: at counts
// across every database made here, so a test sees which one was asked first); one that `rule` does
// not allow is refused at once.
let order = 0;
function recording(db, rule) {
  db.asked = [];
  const prepare = db.prepare.bind(db);
  db.prepare = (sql) => {
    db.asked.push({ sql, at: ++order });
    if (rule && !rule.test(sql)) throw new Error(`refused by the test's proxy: ${sql.slice(0, 80)}`);
    return prepare(sql);
  };
  return db;
}

// What the Worker may send each database.
export const READ_ONLY = /^\s*(SELECT\b|PRAGMA table_info\()/i;
export const DELETE_ONLY = /^\s*DELETE\s+FROM\b/i;

// The money database (o.migrations false: without the two migrations tables). Every statement
// that is not a SELECT is refused (and kept).
export function moneyDb(o = {}) {
  const db = new D1Shim();
  for (const f of MONEY_MIGRATIONS) db.db.exec(sqlOf('migrations/', f));
  for (const f of PAY_MIGRATIONS) db.db.exec(sqlOf('pay/migrations/', f));
  if (o.migrations !== false) {
    for (const [t, files] of [['d1_migrations', MONEY_MIGRATIONS], ['d1_migrations_pay', PAY_MIGRATIONS]]) {
      db.db.exec(MIGRATIONS_TABLE(t));
      for (const f of files) db.db.prepare(`INSERT INTO ${t} (name) VALUES (?)`).run(f);
    }
  }
  return recording(db, READ_ONLY);
}

// wa-backup's own database. Like D1, every result of a batch says the database's size after it
// (meta.size_after).
export function backupDb() {
  const db = new D1Shim();
  for (const f of BACKUP_MIGRATIONS) db.db.exec(sqlOf('backup/migrations/', f));
  const batch = db.batch.bind(db);
  db.batch = async (list) => {
    const out = await batch(list);
    const { size } = db.db.prepare('SELECT page_count * page_size AS size FROM pragma_page_count(), pragma_page_size()').get();
    for (const r of out) r.meta = { ...r.meta, size_after: Number(size) };
    return out;
  };
  return recording(db);
}

// wa-diag's database (../../diag/test/helpers.mjs); only DELETEs pass.
export const crashDb = () => recording(diagDb(), DELETE_ONLY);

export function backupEnv(o = {}) {
  return { DB: moneyDb(o), BACKUP: backupDb(), DIAG: crashDb(), ...(o.env || {}) };
}

// The rows of a table of a database made here (plain objects).
export const rowsOf = (db, sql, ...a) => db.db.prepare(sql).all(...a).map((r) => ({ ...r }));

// The cron at the moment ms, as Cloudflare calls it; what it logged.
export async function cronAt(env, ms) {
  const lines = [];
  const real = { log: console.log, warn: console.warn, error: console.error };
  for (const k of Object.keys(real)) console[k] = (...a) => lines.push(`${k}: ${a.map(String).join(' ')}`);
  try {
    await worker.scheduled({ cron: '23 21 * * *', scheduledTime: ms }, env, { waitUntil() {} });
  } finally {
    Object.assign(console, real);
  }
  return lines;
}

// 21:23 UTC of a day (the cron's time): 02:53 IST of the next day.
export const cronTime = (y, m, d) => Date.UTC(y, m - 1, d, 21, 23, 0);

// ---- rows for the money database -----------------------------------------------------------------
// seed(db, from, n): rows i = from .. from + n - 1 in every table of the money database (but
// SQLite's, D1's and the migrations tables), each value made from its column and i within the
// table's CHECKs: texts with quotes, a backslash, Devanagari, an emoji, line breaks, U+2028 and
// U+2029, '' and NULL where a column takes it; 0, negative numbers and REALs. An INTEGER PRIMARY KEY
// is left to SQLite (the next rowid), like the Workers do.
const TEXTS = ['plain', 'it\'s "quoted"', 'back\\slash', '\u0928\u092e\u0938\u094d\u0924\u0947', '\u{1F600} emoji', 'line\nbreak\ttab', '\u2028\u2029', '', '%_ like'];
const pick = (list, i) => list[i % list.length];
const REPORT_REASONS = ['cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other'];
const LEDGER_KINDS = ['start', 'daily', 'fee', 'refund', 'prize', 'recover_out', 'recover_in', 'admin', 'buy', 'test', 'withdraw', 'bonus', 'gift', 'admin_bonus', 'withdraw_back', 'writeoff'];
const CHECKED = {
  accounts: (i) => ({ closed: i % 2, blocked: (i >> 1) % 2, gift_block: i % 4 }),
  challenges: (i) => {
    const size = pick([1, 2, 4], i);
    return { size, total: 2 * size, public: i % 2, pw: (i >> 1) % 2, state: pick(['open', 'started', 'done', 'refunded'], i), app: pick(['godot', 'unity'], i) };
  },
  entries: (i) => ({ st: pick(['paid', 'left', 'in', 'won', 'lost', 'refunded'], i), team: (i % 3) - 1, vote: i % 4 === 0 ? null : (i % 3) - 1, cheat: i % 2, held: (i >> 1) % 2 }),
  withdrawals: (i) => ({ state: pick(['requested', 'paid', 'rejected'], i), auto_return: i % 2 }),
  ledger: (i) => ({ kind: pick(LEDGER_KINDS, i), d: i % 2 ? -5 * i : 7 * i, w: -i }),
  admin_users: (i) => ({ iter: 10000 + i }),
  match_results: (i) => ({ host: pick(['cf', 'node'], i) }),
  match_trust: (i) => ({ t: i + 0.25, k: i / 8, low: i % 2 }),
  match_actions: (i) => ({ reason: pick(['BAD_MESSAGE', 'TOO_BIG', 'FLOOD', 'IMPOSSIBLE', 'AIM'], i), lifted: i % 2 }),
  match_paid: (i) => ({ host: pick(['cf', 'node'], i), verdict: i % 4 === 0 ? null : (i % 3) - 1 }),
  pay_orders: (i) => ({ state: pick(['pending', 'paid', 'failed', 'orphan', 'upi_refunded'], i), return_credit: i % 2, settled: (i >> 1) % 2 }),
  reports: (i) => ({
    reason: pick(REPORT_REASONS, i), ctx: pick(['match', 'room', 'history', 'card', 'chat'], i), weight: i % 2,
    state: pick(['open', 'owner', 'action', 'clear', 'closed'], i),
  }),
  report_checks: (i) => ({ verdict: pick(['ban', 'clear', 'unsure', 'nodata'], i) }),
  player_bans: (i) => ({ reason: pick(REPORT_REASONS, i), lifted: i % 2 }),
  notes: (i) => ({ push: i % 5 }),
  push_devices: (i) => ({ app: pick(['g', 'u'], i) }),
  note_prefs: (i) => ({ news: i % 2 }),
  note_casts: (i) => ({ kind: pick(['news', 'service'], i), go: pick(['inbox', 'update'], i), state: pick(['sending', 'done', 'stopped', 'removed'], i) }),
  phones: (i) => ({ phone: i.toString(16).padStart(64, '0') }),
  net_stats: (i) => ({ kind: i % 3 }),
  support_tickets: (i) => ({ topic: pick(['payment', 'withdraw', 'room', 'account', 'bug', 'privacy', 'idea', 'other'], i), state: pick(['open', 'answered', 'closed'], i) }),
  support_msgs: (i) => ({ who: pick(['me', 'team'], i) }),
  cups: (i) => ({ kind: pick(['league', 'knockout'], i), award: pick(['', 'plate'], i), team: pick([1, 4], i), state: pick(['open', 'set', 'run', 'done', 'paid', 'off'], i), entry: pick([0, 10, 20, 50], i), house: i % 31, least: 2 + (i % 3), most: 8 }),
  cup_players: (i) => ({ st: pick(['in', 'wait', 'left', 'out'], i), held: i % 2, hold: (i >> 1) % 2 }),
  cup_games: (i) => ({ host: pick(['cf', 'node'], i), state: pick(['call', 'play', 'done', 'void'], i), win: i % 4 === 0 ? null : (i % 3) - 1 }),
  cup_book: (i) => ({ kind: pick(['in', 'back', 'house', 'prize'], i) }),
};

export function rowOf(db, table, i) {
  const row = {};
  for (const c of db.db.prepare(`PRAGMA table_info("${table}")`).all()) {
    if (c.pk && /^INTEGER$/i.test(c.type) && db.db.prepare(`SELECT count(*) AS n FROM pragma_table_info('${table}') WHERE pk > 0`).get().n === 1) continue;
    if (!c.notnull && !c.pk && i % 5 === 0) row[c.name] = null;
    else if (/INT/i.test(c.type)) row[c.name] = c.name === 'at' ? 1800000000000 + i : i + 1;
    else if (/REAL/i.test(c.type)) row[c.name] = i + 0.5;
    else row[c.name] = `${pick(TEXTS, i)} ${table} ${c.name} ${i}`;
  }
  return { ...row, ...(CHECKED[table] ? CHECKED[table](i) : {}) };
}

export function insertRow(db, table, row) {
  const cols = Object.keys(row);
  db.db.prepare(`INSERT INTO "${table}" (${cols.map((c) => `"${c}"`).join(', ')}) VALUES (${cols.map(() => '?').join(', ')})`).run(...Object.values(row));
}

export function seed(db, from, n, tables = null) {
  const all = db.db.prepare("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY rowid").all().map((r) => r.name);
  const names = tables || all.filter((t) => !/^(sqlite_|d1_|_cf_)/.test(t));
  for (const t of names) for (let i = from; i < from + n; i++) insertRow(db, t, rowOf(db, t, i));
}

// A table's rows as JSON arrays of its columns, in rowid order (what a backup part holds).
export function tableRows(db, table) {
  const cols = db.db.prepare(`PRAGMA table_info("${table}")`).all().map((c) => `"${c.name}"`);
  return db.db.prepare(`SELECT json_array(${cols.join(', ')}) AS j FROM "${table}" ORDER BY rowid`).all().map((r) => JSON.parse(r.j));
}

// The parts of a run, in order: [{part, tbl, kind, lo, rows, data (parsed)}].
export const partsOf = (env, run) =>
  rowsOf(env.BACKUP, 'SELECT part, tbl, kind, lo, rows, data FROM backup_parts WHERE run = ? ORDER BY part', run).map((p) => ({ ...p, data: JSON.parse(p.data) }));

// ---- a copy, and the databases to hold beside it ---------------------------------------------------
// The cron's time on the k-th Sunday (IST), from 20 Dec 2026 on.
export const sunday = (k) => cronTime(2026, 12, 19) + k * 7 * 86400000;
export const plain = (rows) => rows.map((r) => ({ ...r }));

// A new database as step 2 of the drill makes it.
export function newDb() {
  const db = new DatabaseSync(':memory:');
  for (const f of MONEY_MIGRATIONS) db.exec(sqlOf('migrations/', f));
  for (const f of PAY_MIGRATIONS) db.exec(sqlOf('pay/migrations/', f));
  return db;
}
export const masterOf = (db) => plain(db.prepare('SELECT type, name, tbl_name, sql FROM sqlite_master').all());

// Every copied table's rows as SQLite's JSON text, in rowid order (no number goes through a double).
export function textOf(db, t) {
  const cols = db.prepare(`PRAGMA table_info("${t}")`).all().map((c) => `"${c.name}"`);
  return db.prepare(`SELECT json_array(${cols.join(', ')}) AS j FROM "${t}" ORDER BY rowid`).all().map((r) => r.j);
}
export function snapshot(sqlite) {
  const names = sqlite.prepare("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY rowid").all().map((r) => r.name);
  return Object.fromEntries(names.filter((t) => kindOf(t) !== 'skip').map((t) => [t, textOf(sqlite, t)]));
}

// Three Sundays: 30 rows everywhere; 10 more, updates and deletes in FULL tables; 600 ledger rows,
// a config row of 240 KB (over one statement), a NUL in a text, an integer past 2^53.
export async function threeRuns() {
  const env = backupEnv();
  const at = {};
  seed(env.DB, 0, 30);
  await cronAt(env, sunday(0));
  at[1] = snapshot(env.DB.db);
  seed(env.DB, 30, 10);
  env.DB.db.exec('UPDATE accounts SET coins = coins + 5 WHERE rowid % 2 = 1');
  env.DB.db.exec('DELETE FROM match_seats WHERE rowid <= 3');
  env.DB.db.exec('DELETE FROM pay_orders WHERE rowid = 2');
  await cronAt(env, sunday(1));
  at[2] = snapshot(env.DB.db);
  seed(env.DB, 40, 600, ['ledger']);
  insertRow(env.DB, 'config', { ...rowOf(env.DB, 'config', 900), v: `${'x'.repeat(120000)}'${'\u{1F600}'.repeat(30000)}` });
  insertRow(env.DB, 'accounts', { ...rowOf(env.DB, 'accounts', 901), name: 'nul\u0000inside' });
  env.DB.db.exec('UPDATE accounts SET last_ts = 1152921504606846977 WHERE rowid = 1');
  await cronAt(env, sunday(2));
  at[3] = snapshot(env.DB.db);
  const states = env.BACKUP.db.prepare('SELECT state FROM backup_runs ORDER BY run').all().map((r) => r.state);
  assert.deepEqual(states, ['ok', 'ok', 'ok']);
  return { env, at };
}

// The drill's SELECT of run.json (README step 3), as wa-backup's database answers it.
const DRILL = README.match(/wolf-arena-backup --remote --json --command "([^"]+)" > run\.json/)[1];
export function drillInput(env, n) {
  const [runs, parts] = DRILL.replaceAll('<N>', String(n)).split('; ').map((sql) => plain(env.BACKUP.db.prepare(sql).all()));
  return { runs, parts };
}
