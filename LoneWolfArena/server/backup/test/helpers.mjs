// wa-backup test helpers: the money database as wa-api and wa-pay migrate it (every file of
// server/migrations and server/pay/migrations, in name order, and the two migrations tables wrangler
// keeps), behind a proxy that refuses and records anything but a SELECT; wa-backup's own database;
// wa-diag's database; and the cron, run through the Worker's own scheduled handler.
import { readFileSync, readdirSync } from 'node:fs';
import { D1Shim } from '../../test/helpers.mjs';
import { diagDb } from '../../diag/test/helpers.mjs';
import worker from '../src/index.js';

const SERVER = new URL('../../', import.meta.url);
const filesOf = (dir) => readdirSync(new URL(dir, SERVER)).filter((f) => /^\d{4}_.*\.sql$/.test(f)).sort();
export const MONEY_MIGRATIONS = filesOf('migrations/');
export const PAY_MIGRATIONS = filesOf('pay/migrations/');
export const BACKUP_MIGRATIONS = filesOf('backup/migrations/');
const sqlOf = (dir, f) => readFileSync(new URL(`${dir}${f}`, SERVER), 'utf8');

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

export function backupDb() {
  const db = new D1Shim();
  for (const f of BACKUP_MIGRATIONS) db.db.exec(sqlOf('backup/migrations/', f));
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
