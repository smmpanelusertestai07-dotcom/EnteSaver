// THE WEEKLY BACKUP (README.txt): a copy of the game's money database (binding DB, wolf-arena) in
// wa-backup's own database (binding BACKUP, wolf-arena-backup). The money database is only read:
// every statement sent to DB is a SELECT (test/backup.test.mjs proves it through a proxy).
//
// WHEN. The cron runs every night at 02:53 IST. A run starts when today (IST) is a Sunday, or when no
// good run ('ok' or 'partial') is newer than 7 days, and never twice on one IST day (any run of today,
// even one that failed or was killed while 'started', waits for the next day). The rule and the new
// run row are one statement, so two crons at the same moment cannot both start one.
//
// WHAT. Three lists of the money database's tables (a test reads every CREATE TABLE of
// server/migrations and server/pay/migrations and fails on a table in no list):
//   SKIP    not copied: match_results (anti-cheat evidence, rows up to 256 KB, never pruned), ip_days
//           (keyed IP counts of 2 days), the admin log-ins (made again with admin/tools/make_admin.mjs),
//           and SQLite's, D1's and Cloudflare's own tables (sqlite_, d1_, _cf_; the two migrations
//           tables go into the manifest instead)
//   APPEND  tables whose rows are only ever inserted (a test reads every statement of server/ that
//           writes them): copied as increments, only the rows past the last good run's
//   FULL    every other table, a table no list knows yet too: copied whole every run
// The money tables (MONEY) are copied first.
//
// This module is the run itself: Q0 (BACKUP) the rule and the run row 'started'; Q1 (DB) the schema
// (sqlite_master) and the migrations tables; then the run's end state on BACKUP with its manifest.
// The copy of the rows comes in the next commit: until then a run reads the schema only and ends
// 'failed' (it never counts as a good copy).

const DAY = 86400000;
const IST_OFFSET = 19800000; // UTC+5:30
export const istDay = (ms) => Math.floor((ms + IST_OFFSET) / DAY);
export const dateOf = (day) => new Date(day * DAY).toISOString().slice(0, 10);

export const SKIP = Object.freeze(['match_results', 'ip_days', 'admin_sessions', 'admin_fails', 'admin_locks', 'admin_users']);
export const SKIP_PREFIXES = Object.freeze(['sqlite_', 'd1_', '_cf_']);
export const APPEND = Object.freeze(['ledger', 'admin_log', 'pay_events', 'gifts']);
export const FULL = Object.freeze([
  'accounts', 'challenges', 'entries', 'pay_orders', 'withdrawals', 'restores', 'config', 'match_paid', 'match_seats',
  'downloads', 'match_trust', 'match_actions', 'match_breaker',
]);
export const MONEY = Object.freeze([
  'accounts', 'ledger', 'challenges', 'entries', 'pay_orders', 'withdrawals', 'pay_events', 'gifts', 'restores', 'config',
  'match_paid', 'match_seats',
]);

// skip, append or full (a table no list knows: full).
export function kindOf(name) {
  if (SKIP.includes(name) || SKIP_PREFIXES.some((p) => name.startsWith(p))) return 'skip';
  return APPEND.includes(name) ? 'append' : 'full';
}

// A name in a statement: "..." with " doubled.
export const quoted = (name) => `"${String(name).replaceAll('"', '""')}"`;

// (Q0) today's run, when the rule says so: its number, or null
const START =
  "INSERT INTO backup_runs (day, started, state) SELECT ?1, ?2, 'started' " +
  'WHERE NOT EXISTS (SELECT 1 FROM backup_runs WHERE day = ?1) ' +
  "AND (?3 = 1 OR NOT EXISTS (SELECT 1 FROM backup_runs WHERE state IN ('ok', 'partial') AND day > ?4)) " +
  'RETURNING run';
// (Q1) the money database's tables and indexes, in the order they were made
const SCHEMA = "SELECT type, name, tbl_name AS tbl, sql FROM sqlite_master WHERE type IN ('table', 'index') ORDER BY rowid";
const MIGRATIONS = (table) => `SELECT name FROM ${quoted(table)} ORDER BY id`;
// the run's end
const END =
  'UPDATE backup_runs SET state = ?2, tables = ?3, rows = ?4, bytes = ?5, schema_v = ?6, took_ms = ?7, error = ?8, ' +
  "manifest = ?9 WHERE run = ?1 AND state = 'started'";

// The day's run on BACKUP, if the rule starts one: {run, day} or null.
export async function startRun(db, now) {
  const day = istDay(now);
  const sunday = new Date(day * DAY).getUTCDay() === 0;
  const run = await db.prepare(START).bind(dateOf(day), now, sunday ? 1 : 0, dateOf(day - 7)).first('run');
  return run === null ? null : { run, day: dateOf(day) };
}

// What a run copies, from sqlite_master's rows: the tables to copy (money first, then the rest in
// the order they were made) with their kind and CREATE sql, the tables left out, the schema of the
// copied tables and their indexes, and which migrations tables there are.
export function planOf(master) {
  const tables = master.filter((r) => r.type === 'table');
  const copied = tables.filter((r) => kindOf(r.name) !== 'skip');
  const money = MONEY.map((n) => copied.find((r) => r.name === n)).filter(Boolean);
  const rest = copied.filter((r) => !MONEY.includes(r.name));
  const names = new Set(copied.map((r) => r.name));
  return {
    tables: [...money, ...rest].map((r) => ({ name: r.name, kind: kindOf(r.name), sql: r.sql })),
    skipped: tables.map((r) => r.name).filter((n) => SKIP.includes(n)),
    schema: master.filter((r) => names.has(r.tbl) && r.sql).map((r) => [r.type, r.name, r.sql]),
    migrations: tables.some((r) => r.name === 'd1_migrations'),
    migrationsPay: tables.some((r) => r.name === 'd1_migrations_pay'),
  };
}

// An error as the run keeps it: its message only (never a row of data), at most 300 characters.
const errorOf = (e) => String(e && e.message ? e.message : e).slice(0, 300);

// The backup part of the cron: a run when the rule says so. Answers what happened (for the log).
export async function backup(env, now) {
  if (!env.DB || !env.BACKUP) return { due: false, why: `the D1 binding ${env.DB ? 'BACKUP' : 'DB'} is missing` };
  const t0 = Date.now();
  const started = await startRun(env.BACKUP, now);
  if (!started) return { due: false };
  const { run } = started;
  try {
    const master = (await env.DB.prepare(SCHEMA).all()).results;
    const plan = planOf(master);
    const migTables = [plan.migrations && 'd1_migrations', plan.migrationsPay && 'd1_migrations_pay'];
    const reads = migTables.filter(Boolean).map((t) => env.DB.prepare(MIGRATIONS(t)));
    const got = reads.length ? await env.DB.batch(reads) : [];
    const namesOf = (t) => (plan[t] ? got.shift().results.map((r) => r.name) : []);
    const manifest = {
      tables: Object.fromEntries(plan.tables.map((t) => [t.name, { kind: t.kind }])),
      skipped: plan.skipped,
      migrations: namesOf('migrations'),
      migrations_pay: namesOf('migrationsPay'),
      schema: plan.schema,
    };
    const schemaV = [manifest.migrations.at(-1) ?? '', manifest.migrations_pay.at(-1) ?? ''].join(' ').trim();
    const error = 'the rows are not copied yet: this run read the schema only';
    await env.BACKUP.prepare(END).bind(run, 'failed', 0, 0, 0, schemaV, Date.now() - t0, error, JSON.stringify(manifest)).run();
    return { due: true, run, state: 'failed', error };
  } catch (e) {
    const error = errorOf(e);
    try {
      await env.BACKUP.prepare(END).bind(run, 'failed', 0, 0, 0, '', Date.now() - t0, error, '{}').run();
    } catch {
      // (the run stays 'started': HOME shows the newest run as not finished)
    }
    return { due: true, run, state: 'failed', error };
  }
}
