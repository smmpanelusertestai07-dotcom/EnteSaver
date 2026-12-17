// THE WEEKLY BACKUP's copy (src/snapshot.js, README.txt): every row of every copied table in the
// run's parts, money first; APPEND tables as increments past their marks; 'too_big' and 'partial';
// the part size from the longest row; the FULL parts of the newest 8 good runs kept; bad runs
// pruned after 30 days; rows added during a run; what the run row keeps.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { describe, test } from 'node:test';
import {
  APPEND, BACKUP_MAX_BYTES, KEEP_BAD_DAYS, KEEP_GOOD, MONEY, PART_BYTES, PARTS_MAX, ROW_MAX, SKIP, STEP_MAX, backup, fitOf, kindOf, rangesOf,
  stepOf,
} from '../src/snapshot.js';
import { D1Shim } from '../../test/helpers.mjs';
import { backupEnv, cronAt, cronTime, insertRow, partsOf, rowOf, rowsOf, seed, tableRows } from './helpers.mjs';

const DAY = 86400000;
const runRow = (env, run) => rowsOf(env.BACKUP, 'SELECT * FROM backup_runs WHERE run = ?', run)[0];
const manifestOf = (env, run) => JSON.parse(runRow(env, run).manifest);
const copiedOf = (env, run, t) => partsOf(env, run).filter((p) => p.tbl === t).flatMap((p) => p.data);
const marksOf = (env) => Object.fromEntries(rowsOf(env.BACKUP, 'SELECT tbl, hi FROM backup_marks').map((m) => [m.tbl, m.hi]));
// the cron of the Saturday (UTC) before the k-th Sunday (IST) from 20 Dec 2026
const sunday = (k) => cronTime(2026, 12, 19) + k * 7 * DAY;
// what fitOf counts for the given tables of the money database: their JSON's bytes and commas
const needOf = (db, tables) =>
  tables.reduce((a, t) => {
    const cols = db.db.prepare(`PRAGMA table_info("${t}")`).all().map((c) => `"${c.name}"`);
    const r = db.db.prepare(`SELECT count(*) AS n, coalesce(sum(length(CAST(json_array(${cols.join(', ')}) AS BLOB))), 0) AS b FROM "${t}"`).get();
    return a + r.b + r.n + 2;
  }, 0);

describe('the parts', () => {
  test('every row of every copied table is in the run\'s parts in rowid order, the money tables first; the tables left out are never read', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 40);
    const lines = await cronAt(env, sunday(0));
    assert.ok(lines.includes('log: wa-backup: run 1 ok'), lines.join('\n'));
    const r = runRow(env, 1);
    const m = manifestOf(env, 1);
    const names = Object.keys(m.tables);
    assert.equal(r.state, 'ok');
    assert.equal(r.tables, names.length);
    // (the 17 copied tables of migrations 0001..0013 and pay/, 0014's player_bans (its reports,
    // report_checks and report_days are left out) and 0015's gift_backs)
    assert.equal(names.length, 19);
    for (const t of names) {
      assert.deepEqual(copiedOf(env, 1, t), tableRows(env.DB, t), t);
      assert.equal(m.tables[t].rows, 40, t);
      assert.equal(m.tables[t].kind, kindOf(t), t);
      assert.deepEqual(m.tables[t].cols, env.DB.db.prepare(`PRAGMA table_info("${t}")`).all().map((c) => c.name), t);
    }
    assert.equal(r.rows, 40 * names.length);
    assert.equal(r.bytes, rowsOf(env.BACKUP, 'SELECT data FROM backup_parts WHERE run = 1').reduce((a, p) => a + p.data.length, 0));
    const order = [...new Set(partsOf(env, 1).map((p) => p.tbl))];
    assert.deepEqual(order.slice(0, MONEY.length), [...MONEY]);
    for (const p of partsOf(env, 1)) assert.equal(p.kind, kindOf(p.tbl) === 'append' ? 'append' : 'full');
    for (const t of SKIP) assert.ok(!env.DB.asked.some((a) => a.sql.includes(`"${t}"`)), `${t} was read`);
    // DB: the schema, the columns, the sizes, the bounds, the parts; BACKUP: start, parts and end, size
    assert.deepEqual([env.DB.calls, env.BACKUP.calls], [5, 3]);
  });

  test('APPEND tables are copied as increments past their marks, FULL tables whole every run; the runs together hold every APPEND row once', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 20);
    await cronAt(env, sunday(0));
    assert.deepEqual(marksOf(env), { ledger: 20, pay_events: 20, gifts: 20, gift_backs: 20, admin_log: 20 });
    for (const t of APPEND) assert.deepEqual([manifestOf(env, 1).tables[t].from, manifestOf(env, 1).tables[t].to], [0, 20], t);

    seed(env.DB, 20, 5);
    env.DB.db.exec("UPDATE accounts SET coins = coins + 1000 WHERE rowid = 3");
    await cronAt(env, sunday(1));
    const m2 = manifestOf(env, 2);
    for (const t of APPEND) {
      assert.deepEqual([m2.tables[t].from, m2.tables[t].to, m2.tables[t].rows], [20, 25, 5], t);
      assert.deepEqual(copiedOf(env, 2, t), tableRows(env.DB, t).slice(20), t);
    }
    assert.deepEqual(copiedOf(env, 2, 'accounts'), tableRows(env.DB, 'accounts'));
    assert.equal(copiedOf(env, 2, 'accounts')[2][4], 1003);
    assert.deepEqual(marksOf(env), { ledger: 25, pay_events: 25, gifts: 25, gift_backs: 25, admin_log: 25 });

    // nothing new: no APPEND part, the marks stay
    await cronAt(env, sunday(2));
    for (const t of APPEND) {
      assert.deepEqual(copiedOf(env, 3, t), [], t);
      assert.deepEqual([manifestOf(env, 3).tables[t].from, manifestOf(env, 3).tables[t].to, manifestOf(env, 3).tables[t].rows], [25, 25, 0], t);
    }
    for (const t of APPEND) assert.deepEqual([1, 2, 3].flatMap((run) => copiedOf(env, run, t)), tableRows(env.DB, t), t);
  });

  test('a mark whose row is gone or not the same any more (another or a restored database behind DB, a column added) starts that table over: a new base', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 20);
    await cronAt(env, sunday(0));
    seed(env.DB, 20, 5);
    await cronAt(env, sunday(1));
    const lastOf = (t) => rowsOf(env.BACKUP, 'SELECT last FROM backup_marks WHERE tbl = ?', t)[0].last;
    assert.deepEqual(JSON.parse(lastOf('ledger')), tableRows(env.DB, 'ledger').at(-1));
    // ledger: the database of an older run (rows 21..25 gone) with 3 new rows since: the mark's row is gone
    env.DB.db.exec('DELETE FROM ledger WHERE n > 20');
    seed(env.DB, 100, 3, ['ledger']);
    // pay_events: rows 21..25 gone and 5 others in their place: the mark's row is another
    env.DB.db.exec('DELETE FROM pay_events WHERE id > 20');
    env.DB.db.exec("DELETE FROM sqlite_sequence WHERE name = 'pay_events'");
    seed(env.DB, 200, 5, ['pay_events']);
    // gifts: a column added
    env.DB.db.exec("ALTER TABLE gifts ADD COLUMN note TEXT NOT NULL DEFAULT ''");
    // admin_log: nothing changed
    await cronAt(env, sunday(2));
    const m = manifestOf(env, 3);
    for (const t of ['ledger', 'pay_events', 'gifts']) {
      assert.equal(m.tables[t].from, 0, t);
      assert.deepEqual(copiedOf(env, 3, t), tableRows(env.DB, t), t);
    }
    assert.deepEqual([m.tables.ledger.to, m.tables.ledger.rows], [23, 23]);
    assert.deepEqual([m.tables.pay_events.to, m.tables.pay_events.rows], [25, 25]);
    assert.equal(m.tables.gifts.cols.at(-1), 'note');
    assert.deepEqual([m.tables.admin_log.from, m.tables.admin_log.rows], [25, 0]);
    assert.deepEqual(JSON.parse(lastOf('gifts')), tableRows(env.DB, 'gifts').at(-1));
  });
});

describe('too big, partial, the part size', () => {
  test('"too_big": the money tables alone over the bytes a run may copy: no part kept, the marks unchanged, the reason in the run row', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 20);
    await cronAt(env, sunday(0));
    const marks = marksOf(env);
    seed(env.DB, 20, 20);
    const got = await backup(env, sunday(1), 1000);
    assert.equal(got.state, 'too_big');
    const r = runRow(env, 2);
    assert.equal(r.state, 'too_big');
    assert.match(r.error, /^the money tables are [\d,]+ bytes, over BACKUP_MAX_BYTES \(1,000\)$/);
    assert.deepEqual([r.tables, r.rows, r.bytes], [0, 0, 0]);
    assert.deepEqual(partsOf(env, 2), []);
    assert.deepEqual(marksOf(env), marks);
    assert.deepEqual(manifestOf(env, 2).migrations.length > 0, true, 'the manifest still says what was found');
  });

  test('"partial": the money tables fit and the rest does not: the money tables kept whole, the others named in skipped_size, their marks not moved', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 30);
    const money = needOf(env.DB, MONEY);
    const got = await backup(env, sunday(0), money + 40);
    assert.equal(got.state, 'partial');
    const m = manifestOf(env, 1);
    assert.equal(runRow(env, 1).state, 'partial');
    for (const t of MONEY) assert.deepEqual(copiedOf(env, 1, t), tableRows(env.DB, t), t);
    assert.ok(m.skipped_size.length > 0);
    assert.deepEqual(m.skipped_size.filter((t) => MONEY.includes(t)), []);
    assert.ok(m.skipped_size.includes('admin_log'));
    for (const t of m.skipped_size) {
      assert.equal(m.tables[t], undefined, t);
      assert.deepEqual(copiedOf(env, 1, t), [], t);
    }
    assert.equal(marksOf(env).admin_log, undefined);
    assert.equal(marksOf(env).ledger, 30);
    // the next run copies admin_log from its first row
    await cronAt(env, sunday(1));
    assert.deepEqual(copiedOf(env, 2, 'admin_log'), tableRows(env.DB, 'admin_log'));
    assert.equal(manifestOf(env, 2).tables.admin_log.from, 0);
  });

  test('one long row sets the step of its table: every part holds at most `step` rows and at most PART_BYTES of rows, however sparse the rowids', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 3, ['accounts']);
    // 40 rows of restores 1000 rowids apart, one of them 300,000 characters long
    for (let k = 0; k < 40; k++) {
      const row = { rowid: 5000 + 1000 * k, ...rowOf(env.DB, 'restores', 100 + k) };
      if (k === 17) row.blob = 'A'.repeat(300000);
      insertRow(env.DB, 'restores', row);
    }
    const got = await backup(env, sunday(0));
    assert.equal(got.state, 'ok');
    const longest = env.DB.db.prepare('SELECT max(length(CAST(json_array("dev", "pid", "blob", "at") AS BLOB))) AS l FROM restores').get().l;
    const step = stepOf(longest);
    assert.equal(step, 2);
    const parts = partsOf(env, 1).filter((p) => p.tbl === 'restores');
    assert.equal(parts.length, 20);
    for (const p of parts) {
      assert.ok(p.rows <= step, `part ${p.part}: ${p.rows} rows`);
      assert.ok(JSON.stringify(p.data).length <= PART_BYTES + step + 2, `part ${p.part}`);
    }
    assert.deepEqual(parts.flatMap((p) => p.data), tableRows(env.DB, 'restores'));
    // its statements: one per part and the last one
    assert.equal(env.DB.asked.filter((a) => a.sql.includes('json_group_array') && a.sql.includes('FROM "restores"')).length, 21);
  });

  test('stepOf, rangesOf', () => {
    assert.equal(stepOf(0), STEP_MAX);
    assert.equal(stepOf(100), STEP_MAX);
    assert.equal(stepOf(PART_BYTES / 2), 2);
    assert.equal(stepOf(PART_BYTES), 1);
    assert.equal(stepOf(ROW_MAX), 1);
    // bounds are the rowids of the 1st, (step+1)th ... row; the first range starts right after `after`
    assert.deepEqual(rangesOf([5, 105, 1005], { n: 250, hi: 2000 }, 0), [[1, 104], [105, 1004], [1005, 2000], [2000, null]]);
    assert.deepEqual(rangesOf([30], { n: 4, hi: 33 }, 29), [[30, 33], [33, null]]);
    assert.deepEqual(rangesOf([], { n: 0, hi: null }, 7), [[7, null]]);
    // rows gone between Q3 and Q3b: one range over what Q3 saw
    assert.deepEqual(rangesOf([], { n: 3, hi: 9 }, -10), [[-9, 9], [9, null]]);
  });

  test('fitOf: money first; a row over ROW_MAX or too many parts: "too_big" for a money table, skipped for another; a later small table still fits', () => {
    const t = (name) => ({ name, kind: kindOf(name) });
    const s = (n, bytes, longest) => ({ n, bytes, longest, step: stepOf(longest) });
    const tables = [t('accounts'), t('ledger'), t('downloads'), t('match_trust')];
    const ok = { accounts: s(10, 1000, 100), ledger: s(10, 1000, 100), downloads: s(10, 1000, 100), match_trust: s(1, 10, 10) };
    assert.deepEqual(fitOf(tables, ok), { copy: tables, skippedSize: [] });
    assert.deepEqual(fitOf(tables, ok, 1000 + 12 + 1000 + 12 + 10 + 3).skippedSize, ['downloads']);
    assert.match(fitOf(tables, ok, 1500).tooBig, /^the money tables are 2,024 bytes, over BACKUP_MAX_BYTES \(1,500\)$/);
    assert.match(fitOf(tables, { ...ok, ledger: s(1, ROW_MAX + 1, ROW_MAX + 1) }).tooBig, /^a row of ledger is [\d,]+ bytes as JSON, over ROW_MAX/);
    assert.deepEqual(fitOf(tables, { ...ok, downloads: s(1, ROW_MAX + 1, ROW_MAX + 1) }).skippedSize, ['downloads']);
    // parts: a step of 1 and more rows than PARTS_MAX
    const many = s(PARTS_MAX, PARTS_MAX * 100, PART_BYTES);
    assert.match(fitOf(tables, { ...ok, accounts: many }).tooBig, /^the money tables need [\d,]+ parts, over PARTS_MAX \(250\)$/);
    assert.deepEqual(fitOf(tables, { ...ok, downloads: many }), { copy: [tables[0], tables[1], tables[3]], skippedSize: ['downloads'] });
    assert.equal(BACKUP_MAX_BYTES, 1000000);
  });
});

test('README.txt SIZE lists the constants as they are', () => {
  const readme = readFileSync(new URL('../README.txt', import.meta.url), 'utf8');
  const sizes = { BACKUP_MAX_BYTES, PART_BYTES, ROW_MAX, STEP_MAX, PARTS_MAX, KEEP_GOOD, KEEP_BAD_DAYS };
  for (const [k, v] of Object.entries(sizes)) assert.match(readme, new RegExp(`^ {4}${k} +${v} {2}`, 'm'), k);
});

describe('what is kept', () => {
  test(`the FULL parts of the newest ${KEEP_GOOD} good runs are kept; the ${KEEP_GOOD + 1}th removes the oldest's FULL parts only (its APPEND parts and every run row stay)`, async () => {
    const env = backupEnv();
    seed(env.DB, 0, 5);
    const fullParts = (run) => rowsOf(env.BACKUP, "SELECT count(*) AS n FROM backup_parts WHERE run = ? AND kind = 'full'", run)[0].n;
    for (let k = 0; k < KEEP_GOOD + 1; k++) {
      seed(env.DB, 5 + k, 1, ['ledger']);
      await cronAt(env, sunday(k));
      if (k === KEEP_GOOD - 1) assert.ok(fullParts(1) > 0, 'run 1 after 8 runs');
    }
    assert.deepEqual(rowsOf(env.BACKUP, 'SELECT run, state FROM backup_runs').map((r) => r.state), Array(KEEP_GOOD + 1).fill('ok'));
    assert.equal(fullParts(1), 0);
    for (let run = 2; run <= KEEP_GOOD + 1; run++) assert.ok(fullParts(run) > 0, `run ${run}`);
    assert.deepEqual(copiedOf(env, 1, 'ledger').length, 6);
    for (const t of APPEND) assert.deepEqual(Array.from({ length: KEEP_GOOD + 1 }, (_, i) => copiedOf(env, i + 1, t)).flat(), tableRows(env.DB, t), t);
  });

  test('runs that failed, were too big or were killed go after 30 days; good runs stay; the pruning also runs when a run fails', async () => {
    const env = backupEnv();
    const old = sunday(0) - 31 * DAY;
    const put = (day, started, state) => env.BACKUP.db.prepare('INSERT INTO backup_runs (day, started, state) VALUES (?, ?, ?)').run(day, started, state);
    put('2026-11-01', old, 'ok');
    put('2026-11-02', old, 'failed');
    put('2026-11-03', old, 'too_big');
    put('2026-11-04', old, 'started');
    put('2026-11-23', sunday(0) - 29 * DAY, 'failed');
    await cronAt(env, sunday(0));
    assert.deepEqual(rowsOf(env.BACKUP, 'SELECT day, state FROM backup_runs ORDER BY run').map((r) => `${r.day} ${r.state}`),
      ['2026-11-01 ok', '2026-11-23 failed', '2026-12-20 ok']);
    // a failing run prunes too
    put('2026-11-24', sunday(1) - 31 * DAY, 'failed');
    env.DB = new D1Shim();
    await cronAt(env, sunday(1));
    assert.deepEqual(rowsOf(env.BACKUP, 'SELECT day, state, error FROM backup_runs ORDER BY run').map((r) => `${r.day} ${r.state} ${r.error}`), [
      '2026-11-01 ok ', '2026-12-20 ok ', '2026-12-27 failed the money database has no accounts table: is DB bound to wolf-arena?',
    ]);
  });
});

describe('rows added during a run', () => {
  // config with one long row: a step of 2. `add` rows join config right before the parts are read.
  async function runWith(add) {
    const env = backupEnv();
    seed(env.DB, 0, 4);
    insertRow(env.DB, 'config', { ...rowOf(env.DB, 'config', 50), v: 'B'.repeat(400000) });
    const batch = env.DB.batch.bind(env.DB);
    env.DB.batch = async (list) => {
      if (list[0]?.sql.includes('json_group_array')) for (let i = 0; i < add; i++) insertRow(env.DB, 'config', rowOf(env.DB, 'config', 60 + i));
      return batch(list);
    };
    const got = await backup(env, sunday(0));
    return { env, got };
  }

  test('fewer than `step`: in the last statement of their table, so in the copy', async () => {
    const { env, got } = await runWith(1);
    assert.equal(got.state, 'ok');
    assert.equal(stepOf(400000), 2);
    assert.deepEqual(copiedOf(env, 1, 'config'), tableRows(env.DB, 'config'));
    assert.equal(tableRows(env.DB, 'config').length, 6);
  });

  test('`step` or more: the run fails and keeps nothing (the next night tries again)', async () => {
    const { env, got } = await runWith(2);
    assert.equal(got.state, 'failed');
    assert.equal(runRow(env, 1).error, 'config grew by 2 or more rows during the run');
    assert.deepEqual(partsOf(env, 1), []);
    assert.deepEqual(marksOf(env), {});
  });
});

describe('the run row', () => {
  test('keeps its tables, rows, bytes, took_ms and the backup database\'s size after the run', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 10);
    const sizes = [];
    const batch = env.BACKUP.batch;
    env.BACKUP.batch = async (list) => {
      const out = await batch(list);
      sizes.push(out.at(-1).meta.size_after);
      return out;
    };
    const got = await backup(env, sunday(0));
    const r = runRow(env, 1);
    assert.deepEqual([r.state, r.tables, r.rows, r.bytes], ['ok', 19, 190, got.bytes]);
    assert.ok(Number.isInteger(r.took_ms) && r.took_ms >= 0);
    // the size after the batch that wrote the parts (Q5; Q0 was the first)
    assert.equal(sizes.length, 2);
    assert.ok(r.size > 0 && r.size === sizes[1], `${r.size} ${sizes}`);
    assert.equal(r.schema_v.split(' ').length, 2);
  });
});
