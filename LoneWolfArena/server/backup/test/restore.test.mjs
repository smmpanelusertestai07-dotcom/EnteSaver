// THE RESTORE (src/restore.js, tools/restore.mjs, README.txt RESTORE DRILL), proved locally: three
// weekly runs, each restored into a new database made by server/migrations and server/pay/migrations
// (as the drill does), equal to the copied tables as they were at that run; the schema check; an
// input that lacks rows refused; the count check as D1 takes it; the tool on wrangler's --json output.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { fileURLToPath } from 'node:url';
import { describe, test } from 'node:test';
import { STATEMENT_MAX, checkSql, literal, restoreSql, rowsOf, schemaDiff, wranglerRows } from '../src/restore.js';
import { backup, kindOf } from '../src/snapshot.js';
import { MONEY_MIGRATIONS, PAY_MIGRATIONS, backupEnv, cronAt, cronTime, insertRow, rowOf, seed } from './helpers.mjs';

const SERVER = new URL('../../', import.meta.url);
const README = readFileSync(new URL('backup/README.txt', SERVER), 'utf8');
const TOOL = fileURLToPath(new URL('backup/tools/restore.mjs', SERVER));
const DAY = 86400000;
const sunday = (k) => cronTime(2026, 12, 19) + k * 7 * DAY;
const bytes = (s) => new TextEncoder().encode(s).length;
const plain = (rows) => rows.map((r) => ({ ...r }));

// A new database as step 2 of the drill makes it.
function newDb() {
  const db = new DatabaseSync(':memory:');
  for (const f of MONEY_MIGRATIONS) db.exec(readFileSync(new URL(`migrations/${f}`, SERVER), 'utf8'));
  for (const f of PAY_MIGRATIONS) db.exec(readFileSync(new URL(`pay/migrations/${f}`, SERVER), 'utf8'));
  return db;
}
const masterOf = (db) => plain(db.prepare('SELECT type, name, tbl_name, sql FROM sqlite_master').all());

// The count check (restore.check.sql) run as the drill's step 5 runs it: each statement on its own
// (wrangler prints a result for each; node:sqlite's prepare would run only the first), every row of
// every result.
function checkRows(db, sql) {
  const statements = sql.split('\n').filter((s) => s.trim() !== '');
  return statements.flatMap((s) => plain(db.prepare(s).all()));
}

// The terms of a compound SELECT in a statement: 1 + its UNION, UNION ALL, INTERSECT and EXCEPT
// (quoted names and texts left out). D1 refuses a statement with more than 5.
const termsOf = (s) => 1 + (s.replace(/'(?:[^']|'')*'|"(?:[^"]|"")*"/g, '').match(/\b(UNION|INTERSECT|EXCEPT)\b/gi) ?? []).length;

// Every copied table's rows as SQLite's JSON text, in rowid order (no number goes through a double).
function textOf(db, t) {
  const cols = db.prepare(`PRAGMA table_info("${t}")`).all().map((c) => `"${c.name}"`);
  return db.prepare(`SELECT json_array(${cols.join(', ')}) AS j FROM "${t}" ORDER BY rowid`).all().map((r) => r.j);
}
function snapshot(sqlite) {
  const names = sqlite.prepare("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY rowid").all().map((r) => r.name);
  return Object.fromEntries(names.filter((t) => kindOf(t) !== 'skip').map((t) => [t, textOf(sqlite, t)]));
}

// The drill's SELECT of run.json (README step 3), as wa-backup's database answers it.
const DRILL = README.match(/wolf-arena-backup --remote --json --command "([^"]+)" > run\.json/)[1];
function drillInput(env, n) {
  const [runs, parts] = DRILL.replaceAll('<N>', String(n)).split('; ').map((sql) => plain(env.BACKUP.db.prepare(sql).all()));
  return { runs, parts };
}

// Three Sundays: 30 rows everywhere; 10 more, updates and deletes in FULL tables; 600 ledger rows,
// a config row of 240 KB (over one statement), a NUL in a text, an integer past 2^53.
async function threeRuns() {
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

describe('restore, the local proof', () => {
  test('each of three weekly runs restores to every copied table as it was at that run (APPEND tables from their chain of runs)', async () => {
    const { env, at } = await threeRuns();
    for (const n of [1, 2, 3]) {
      const { runs, parts } = drillInput(env, n);
      const got = restoreSql(runs, parts, n);
      const db = newDb();
      assert.deepEqual(schemaDiff(got.manifest.schema, masterOf(db)), [], `run ${n}`);
      for (const s of got.statements) {
        assert.ok(bytes(s) <= STATEMENT_MAX, `run ${n}: a statement of ${bytes(s)} bytes`);
        assert.match(s, /^(INSERT INTO "\w+" \(|UPDATE "config" SET "v" = "v" \|\| ')/, s.slice(0, 60));
        db.exec(s);
      }
      assert.deepEqual(Object.keys(at[n]).sort(), Object.keys(got.counts).sort(), `run ${n}`);
      for (const [t, rows] of Object.entries(at[n])) {
        assert.deepEqual(textOf(db, t), rows, `run ${n}: ${t}`);
        assert.equal(got.counts[t], rows.length, `run ${n}: ${t}`);
      }
      assert.deepEqual(checkRows(db, checkSql(got.counts)), [], `run ${n}`);
      assert.deepEqual(got.chains.ledger, Array.from({ length: n }, (_, i) => i + 1));
      assert.deepEqual(got.chains.accounts, [n]);
      if (n === 3) {
        assert.ok(got.statements.filter((s) => s.startsWith('INSERT INTO "ledger"')).length >= 2, 'ledger in several INSERTs');
        assert.ok(got.statements.filter((s) => s.startsWith('UPDATE "config"')).length >= 7, 'the long config row in pieces');
        assert.equal(db.prepare('SELECT CAST(last_ts AS TEXT) AS v FROM accounts WHERE rowid = 1').get().v, '1152921504606846977');
      }
    }
  });

  test('the schema check names every difference: a column missing, an index missing, one index more', () => {
    const run = newDb();
    const schema = masterOf(run).filter((r) => r.sql && kindOf(r.tbl_name) !== 'skip').map((r) => [r.type, r.name, r.sql]);
    assert.deepEqual(schemaDiff(schema, masterOf(newDb())), []);
    const db = newDb();
    db.exec('ALTER TABLE accounts DROP COLUMN bought_paise');
    db.exec('DROP INDEX ledger_pid');
    db.exec('CREATE INDEX ledger_at_extra ON ledger (at)');
    db.exec('CREATE TABLE not_in_the_run (x)');
    assert.deepEqual(schemaDiff(schema, masterOf(db)).sort(), [
      'index ledger_at_extra: not in the run', 'index ledger_pid: missing', 'table accounts: another CREATE sql',
    ]);
  });

  test('an input without every row of the run is refused, never restored with a gap', async () => {
    const { env } = await threeRuns();
    const { runs, parts } = drillInput(env, 3);
    const noPart = parts.filter((p) => !(p.run === 2 && p.tbl === 'ledger'));
    assert.throws(() => restoreSql(runs, noPart, 3), /^Error: ledger: run 2 has 0 of its 10 rows in the input$/);
    assert.throws(() => restoreSql(runs.filter((r) => r.run !== 2), parts, 3), /ledger: run 1 ends at rowid 30, run 3 starts after 40: a good run is missing/);
    assert.throws(() => restoreSql(runs.filter((r) => r.run !== 1), parts, 3), /ledger: no base \(a copy from its first row\) at or before run 3/);
    assert.throws(() => restoreSql(runs.map((r) => (r.run === 3 ? { ...r, state: 'failed' } : r)), parts, 3), /run 3 is not in the input as a good run/);
    // run 1's FULL parts pruned (a run older than 8 weeks)
    env.BACKUP.db.exec("DELETE FROM backup_parts WHERE run = 1 AND kind = 'full'");
    const one = drillInput(env, 1);
    assert.throws(() => restoreSql(one.runs, one.parts, 1), /accounts: run 1 has 0 of its 30 rows in the input \(a run keeps its FULL parts for 8 weeks\)/);
  });

  test('the count check runs on D1: one statement a table, none with more than 5 SELECT terms; every table once, with its count', async () => {
    const { env, at } = await threeRuns();
    const { runs, parts } = drillInput(env, 3);
    const got = restoreSql(runs, parts, 3);
    const sql = checkSql(got.counts);
    const statements = sql.split('\n');
    assert.ok(statements.length > 5, `${statements.length} tables: more than one compound SELECT of D1 could hold`);
    for (const s of statements) {
      assert.ok(termsOf(s) <= 5, `${termsOf(s)} terms: ${s}`);
      assert.equal(termsOf(s), 1, s);
      assert.match(s, /^SELECT [^;]*;$/, 'one statement, one line');
    }
    // every table of the run once, with its count
    const ONE = /^SELECT t, n, want FROM \(SELECT '((?:[^']|'')*)' AS t, \(SELECT count\(\*\) FROM "((?:[^"]|"")*)"\) AS n, (\d+) AS want\) WHERE n <> want;$/;
    const named = statements.map((s) => {
      const m = ONE.exec(s);
      assert.ok(m, s);
      assert.equal(m[1].replaceAll("''", "'"), m[2].replaceAll('""', '"'), s);
      return [m[1].replaceAll("''", "'"), Number(m[3])];
    });
    assert.equal(new Set(named.map(([t]) => t)).size, named.length, 'no table twice');
    assert.deepEqual(Object.fromEntries(named), got.counts);
    assert.deepEqual(Object.keys(got.counts).sort(), Object.keys(at[3]).sort());
    // run on a restored database: no rows when the counts match, one row for each table that is short
    const db = newDb();
    for (const s of got.statements) db.exec(s);
    assert.deepEqual(checkRows(db, sql), []);
    db.exec('DELETE FROM ledger WHERE rowid IN (1, 2)');
    db.exec('DELETE FROM accounts WHERE rowid = 3');
    assert.deepEqual(checkRows(db, sql), [{ t: 'accounts', n: 40, want: 41 }, { t: 'ledger', n: 638, want: 640 }].sort((a, b) => statements.findIndex((s) => s.includes(`'${a.t}'`)) - statements.findIndex((s) => s.includes(`'${b.t}'`))));
    // names with quotes are quoted as everywhere else; a table with too many rows shows as well
    const odd = new DatabaseSync(':memory:');
    odd.exec(`CREATE TABLE "it's" (x); CREATE TABLE "a""b" (x); INSERT INTO "it's" VALUES (1), (2); INSERT INTO "a""b" VALUES (1)`);
    const oddSql = checkSql({ "it's": 2, 'a"b': 1 });
    assert.equal(oddSql.split('\n').length, 2);
    assert.deepEqual(checkRows(odd, oddSql), []);
    odd.exec(`INSERT INTO "a""b" VALUES (2)`);
    assert.deepEqual(checkRows(odd, oddSql), [{ t: 'a"b', n: 2, want: 1 }]);
  });

  test('values: NULL, quotes, NUL, numbers as SQLite wrote them', () => {
    assert.deepEqual(rowsOf('[[null, "it\'s", 1152921504606846977, 2.0, -0.5, 1.0e+300]]'), [[null, "it's", { num: '1152921504606846977' }, { num: '2.0' }, { num: '-0.5' }, { num: '1.0e+300' }]]);
    assert.equal(literal(null), 'NULL');
    assert.equal(literal("it's ''"), "'it''s '''''");
    assert.equal(literal('a\u0000b'), "'a' || char(0) || 'b'");
    assert.equal(literal({ num: '2.0' }), '2.0');
    for (const bad of [{ num: '1; DROP TABLE x' }, true, [1], { x: 1 }]) assert.throws(() => literal(bad), /not a value a backup holds/);
    assert.deepEqual(wranglerRows([{ results: [{ a: 1 }], success: true }, { results: [{ b: 2 }] }]), [{ a: 1 }, { b: 2 }]);
  });
});

describe('a run that does not hold everything', () => {
  test('what is not in it is named, with the newest run that has that table whole; a table it left out is not in the SQL', () => {
    const cols = ['tid'];
    const full = (only) => ({ kind: 'full', cols, rows: 1, bytes: 9, ...(only ? { only: 'under way' } : {}) });
    const runs = [
      { run: 1, state: 'ok', manifest: { tables: { accounts: full(), challenges: full(), entries: full() }, skipped_size: [], behind: {} } },
      { run: 2, state: 'ok', manifest: { tables: { accounts: full(), challenges: full(), entries: full() } } }, // (a run of the first version: no `behind`)
      { run: 3, state: 'failed', manifest: { tables: {} } },
      { run: 4, state: 'partial', manifest: { tables: { accounts: full(), challenges: full(true), entries: full(true) }, skipped_size: ['challenges', 'entries'], behind: {} } },
      { run: 5, state: 'partial', manifest: { tables: { challenges: full(true) }, skipped_size: ['accounts', 'challenges', 'entries', 'downloads'], behind: { ledger: 1234 } } },
      { run: 6, state: 'ok', manifest: { tables: { accounts: full(), restores: full() } } }, // (the first version's too: it copied `restores`)
    ];
    const part = (run, n, tbl) => ({ run, part: n, tbl, kind: 'full', lo: 1, rows: 1, data: '[["a"]]' });
    const parts = [part(1, 1, 'accounts'), part(1, 2, 'challenges'), part(1, 3, 'entries'), part(4, 1, 'accounts'), part(4, 2, 'challenges'), part(4, 3, 'entries'), part(5, 1, 'challenges')];
    assert.deepEqual(restoreSql(runs, parts, 1).missing, []);
    assert.deepEqual(restoreSql(runs, parts, 4).missing, [{ table: 'challenges', only: true, whole: 2 }, { table: 'entries', only: true, whole: 2 }]);
    const got = restoreSql(runs, parts, 5);
    assert.deepEqual(got.missing, [
      { table: 'accounts', only: false, whole: 4 }, { table: 'challenges', only: true, whole: 2 }, { table: 'entries', only: false, whole: 2 },
      { table: 'downloads', only: false, whole: null }, { table: 'ledger', rows: 1234 },
    ]);
    assert.deepEqual(got.counts, { challenges: 1 });
    assert.deepEqual(got.statements, [`INSERT INTO "challenges" ("tid") VALUES ('a');`]);
    // a table no copy may keep any more: never restored, its parts in the input or not (left says so)
    assert.deepEqual(got.left, []);
    for (const more of [[], [part(6, 2, 'restores')]]) {
      const six = restoreSql(runs, [...parts, part(6, 1, 'accounts'), ...more], 6);
      assert.deepEqual([six.left, six.counts, six.missing], [['restores'], { accounts: 1 }, []]);
      assert.deepEqual(six.statements, [`INSERT INTO "accounts" ("tid") VALUES ('a');`]);
    }
  });

  test('the tool says it', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 10);
    await cronAt(env, sunday(0));
    seed(env.DB, 10, 400, ['ledger']);
    for (let i = 10; i < 300; i++) insertRow(env.DB, 'challenges', { ...rowOf(env.DB, 'challenges', i), state: 'done' });
    const cut = await backup(env, sunday(1), 45000);
    assert.deepEqual([cut.state, cut.skipped_size, Object.keys(cut.behind)], ['partial', ['challenges', 'entries', 'match_paid', 'match_seats'], ['ledger']]);
    const dir = mkdtempSync(join(tmpdir(), 'wa-restore-'));
    try {
      const { runs, parts } = drillInput(env, 2);
      writeFileSync(join(dir, 'run.json'), JSON.stringify([{ results: runs }, { results: parts }]));
      writeFileSync(join(dir, 'schema.json'), JSON.stringify([{ results: masterOf(newDb()) }]));
      const out = execFileSync(process.execPath, [TOOL, join(dir, 'run.json'), join(dir, 'schema.json'), join(dir, 'restore.sql')], { encoding: 'utf8' });
      assert.match(out, /\n {2}NOT IN RUN 2: the finished rooms of challenges \(whole in run 1\)\n/);
      assert.match(out, new RegExp(`\\n {2}NOT IN RUN 2: the newest ${cut.behind.ledger} rows of ledger \\(it was too long for one night\\)\\n`));
      const db = newDb();
      db.exec(readFileSync(join(dir, 'restore.sql'), 'utf8'));
      assert.deepEqual(textOf(db, 'accounts'), textOf(env.DB.db, 'accounts'));
      assert.equal(db.prepare("SELECT count(*) AS n FROM challenges WHERE state NOT IN ('open', 'started')").get().n, 0);
      assert.deepEqual(checkRows(db, readFileSync(join(dir, 'restore.check.sql'), 'utf8')), []);
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  });
});

describe('tools/restore.mjs', () => {
  test("wrangler's --json output in, restore.sql and restore.check.sql out; counts printed, never a value; a wrong schema writes nothing", async () => {
    const { env, at } = await threeRuns();
    const dir = mkdtempSync(join(tmpdir(), 'wa-restore-'));
    try {
      const { runs, parts } = drillInput(env, 3);
      const wrap = (rows) => ({ results: rows, success: true, meta: {} });
      writeFileSync(join(dir, 'run.json'), JSON.stringify([wrap(runs), wrap(parts)]));
      writeFileSync(join(dir, 'schema.json'), JSON.stringify([wrap(masterOf(newDb()))]));
      const out = execFileSync(process.execPath, [TOOL, join(dir, 'run.json'), join(dir, 'schema.json'), join(dir, 'restore.sql')], { encoding: 'utf8' });
      assert.match(out, /^run 3: \d+ statements in /);
      // (when it was made: what happened after it has to be entered by hand)
      assert.match(out, /\n {2}THE COPY'S TIME: 2027-01-03 02:53 IST\. The payouts and payments after it are NOT in it: README\.txt RESTORE DRILL step 6/);
      assert.match(out, /\n {2}ledger +640 rows {2}runs 1-3\n/);
      assert.match(out, /\n {2}accounts +41 rows {2}run 3\n/);
      assert.doesNotMatch(out, /quoted|plain|emoji/);
      const db = newDb();
      db.exec(readFileSync(join(dir, 'restore.sql'), 'utf8'));
      for (const [t, rows] of Object.entries(at[3])) assert.deepEqual(textOf(db, t), rows, t);
      const checkFile = readFileSync(join(dir, 'restore.check.sql'), 'utf8');
      assert.equal(checkFile, `${checkSql(restoreSql(runs, parts, 3).counts)}\n`, 'one count a table, a line each');
      assert.equal(checkFile.split('\n').filter(Boolean).length, Object.keys(at[3]).length);
      assert.deepEqual(checkRows(db, checkFile), []);
      // a count check that finds a table short
      db.exec('DELETE FROM gifts WHERE rowid = 1');
      assert.deepEqual(checkRows(db, checkFile), [{ t: 'gifts', n: 39, want: 40 }]);

      // the new database without an index: nothing written, exit 1
      const bad = newDb();
      bad.exec('DROP INDEX ledger_pid');
      writeFileSync(join(dir, 'schema.json'), JSON.stringify([wrap(masterOf(bad))]));
      rmSync(join(dir, 'restore.sql'));
      const r = (() => {
        try {
          execFileSync(process.execPath, [TOOL, join(dir, 'run.json'), join(dir, 'schema.json'), join(dir, 'restore.sql'), '3'], { encoding: 'utf8', stdio: 'pipe' });
          return { status: 0, stderr: '' };
        } catch (e) {
          return { status: e.status, stderr: String(e.stderr) };
        }
      })();
      assert.equal(r.status, 1);
      assert.match(r.stderr, /index ledger_pid: missing/);
      assert.equal(existsSync(join(dir, 'restore.sql')), false);
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  });

  test('README.txt RESTORE DRILL names the tool as it is called and keeps wolf-arena out of it', () => {
    const drill = README.slice(README.indexOf('RESTORE DRILL ('), README.indexOf('DEPLOY ('));
    assert.match(drill, /^ {7}node tools\/restore\.mjs run\.json schema\.json restore\.sql <N>$/m);
    assert.match(drill, /--file=restore\.sql$/m);
    for (const line of drill.split('\n').filter((l) => /npx wrangler d1 (execute|migrations apply)/.test(l))) {
      assert.doesNotMatch(line, /d1 (execute|migrations apply) wolf-arena /, line);
    }
  });
});
