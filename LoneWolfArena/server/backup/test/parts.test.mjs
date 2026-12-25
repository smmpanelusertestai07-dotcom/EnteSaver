// THE WEEKLY BACKUP's copy (src/snapshot.js, README.txt): every row of every copied table in the
// run's parts, money first; APPEND tables as increments past their marks; what a run keeps when not
// everything fits (accounts, payouts, orders and the ledger always, the rooms under way, then the
// rest) and how a long ledger is copied on over the next nights; the part size from the longest row;
// the FULL parts kept 8 weeks, and a table's newest whole copy for as long as there is no newer one;
// bad runs pruned after 30 days; rows added during a run; what the run row keeps.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { describe, test } from 'node:test';
import {
  APPEND, BACKUP_MAX_BYTES, CORE, KEEP_BAD_DAYS, KEEP_DAYS, MONEY, PART_BYTES, PARTS_MAX, ROOMS, ROW_MAX, SKIP, STEP_MAX, UNDER_WAY, backup, fitOf,
  kindOf, planOf, rangesOf, stepOf,
} from '../src/snapshot.js';
import { restoreSql } from '../src/restore.js';
import { D1Shim } from '../../test/helpers.mjs';
import { backupEnv, cronAt, cronTime, insertRow, moneyDb, partsOf, rowOf, rowsOf, seed, tableRows } from './helpers.mjs';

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
    // (the 16 copied tables of migrations 0001..0013 and pay/, 0014's player_bans (its reports,
    // report_checks and report_days are left out), 0015's gift_backs, 0023's site_days, the
    // public website's numbers, and 0026's four tables of the cups)
    assert.equal(names.length, 23);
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
    assert.deepEqual([m.skipped_size, m.behind], [[], {}]);
    for (const t of SKIP) assert.ok(!env.DB.asked.some((a) => a.sql.includes(`"${t}"`)), `${t} was read`);
    // DB: the schema, the columns, the sizes, the bounds, the parts; BACKUP: start, parts and end, size
    assert.deepEqual([env.DB.calls, env.BACKUP.calls], [5, 3]);
  });

  test('APPEND tables are copied as increments past their marks, FULL tables whole every run; the runs together hold every APPEND row once', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 20);
    await cronAt(env, sunday(0));
    assert.deepEqual(marksOf(env), { ledger: 20, pay_events: 20, gifts: 20, gift_backs: 20, cup_book: 20, admin_log: 20 });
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
    assert.deepEqual(marksOf(env), { ledger: 25, pay_events: 25, gifts: 25, gift_backs: 25, cup_book: 25, admin_log: 25 });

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

// The database a run gives back (its parts into a new money database), and a table's rows in it.
function restored(env, run) {
  const got = restoreSql(rowsOf(env.BACKUP, 'SELECT run, state, manifest FROM backup_runs'), rowsOf(env.BACKUP, 'SELECT * FROM backup_parts'), run);
  const db = moneyDb();
  for (const s of got.statements) db.db.exec(s);
  return { db, chains: got.chains, left: got.left };
}
// The rows of the rooms under way in a table of the ROOMS.
const underWayRows = (db, t) => {
  const cols = db.db.prepare(`PRAGMA table_info("${t}")`).all().map((c) => `"${c.name}"`);
  return db.db.prepare(`SELECT json_array(${cols.join(', ')}) AS j FROM "${t}" WHERE ${UNDER_WAY} ORDER BY rowid`).all().map((r) => JSON.parse(r.j));
};
// n rooms with two entries each; state of the i-th from `states`
function rooms(db, from, n, states) {
  for (let i = from; i < from + n; i++) {
    const tid = `room-${i}`;
    insertRow(db, 'challenges', { ...rowOf(db, 'challenges', i), tid, state: states[i % states.length] });
    for (const k of [0, 1]) insertRow(db, 'entries', { ...rowOf(db, 'entries', 2 * i + k), tid });
  }
}

describe('not everything fits: what is left out is named, the rest is kept', () => {
  test('a long room history never stops the copy: every other table whole, of the rooms those under way', async () => {
    const env = backupEnv();
    const others = [...MONEY, 'admin_log', 'match_trust'].filter((t) => !ROOMS.includes(t));
    seed(env.DB, 0, 20, others);
    rooms(env.DB, 0, 12, ['open', 'started', 'done', 'refunded']);
    await cronAt(env, sunday(0));
    assert.equal(runRow(env, 1).state, 'ok');
    const max = needOf(env.DB, [...others, ...ROOMS]) + 4000;
    rooms(env.DB, 12, 400, ['refunded', 'done']);
    seed(env.DB, 20, 5, ['ledger']);
    for (let k = 1; k <= 4; k++) {
      const got = await backup(env, sunday(k), max);
      const run = k + 1;
      assert.equal(got.state, 'partial', `week ${k}`);
      assert.equal(runRow(env, run).state, 'partial');
      const m = manifestOf(env, run);
      assert.deepEqual([m.skipped_size, m.behind], [['challenges', 'entries'], {}]);
      for (const t of others.filter((x) => kindOf(x) === 'full')) assert.deepEqual(copiedOf(env, run, t), tableRows(env.DB, t), t);
      for (const t of ['challenges', 'entries']) {
        assert.equal(m.tables[t].only, 'under way', t);
        assert.deepEqual(copiedOf(env, run, t), underWayRows(env.DB, t), t);
        assert.ok(m.tables[t].rows >= 6 && m.tables[t].rows < tableRows(env.DB, t).length, `${t}: ${m.tables[t].rows} rows`);
      }
      assert.equal(m.tables.accounts.only, undefined);
      assert.equal(marksOf(env).ledger, 25);
    }
    // the ledger is whole over the runs; what a partial run gives back is what it says it holds
    const { db } = restored(env, 5);
    assert.deepEqual(tableRows(db, 'ledger'), tableRows(env.DB, 'ledger'));
    assert.deepEqual(tableRows(db, 'accounts'), tableRows(env.DB, 'accounts'));
    assert.deepEqual(tableRows(db, 'challenges'), underWayRows(env.DB, 'challenges'));
    // with room for them the next run has every room again
    await cronAt(env, sunday(5));
    assert.equal(runRow(env, 6).state, 'ok');
    assert.deepEqual(copiedOf(env, 6, 'entries'), tableRows(env.DB, 'entries'));
    assert.equal(manifestOf(env, 6).tables.challenges.only, undefined);
  });

  test('the same at the real limit, through the cron (1000 finished rooms with long rules); the log says what is not whole', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 5);
    for (let i = 10; i < 1010; i++) insertRow(env.DB, 'challenges', { ...rowOf(env.DB, 'challenges', i), tid: `r${i}`, state: 'refunded', rules: '\u0905'.repeat(2000) });
    assert.ok(needOf(env.DB, ['challenges']) > BACKUP_MAX_BYTES);
    const lines = await cronAt(env, sunday(0));
    assert.ok(lines.includes('log: wa-backup: run 1 partial: not whole: challenges, entries, match_paid, match_seats'), lines.join('\n'));
    for (const t of CORE) assert.deepEqual(copiedOf(env, 1, t), tableRows(env.DB, t), t);
    assert.deepEqual(copiedOf(env, 1, 'challenges'), underWayRows(env.DB, 'challenges'));
  });

  test('a ledger with more new rows than one run may copy: the oldest that fit, then on from there every night until it is whole; no row twice, none missing', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 10);
    await cronAt(env, sunday(0));
    seed(env.DB, 10, 700, ['ledger']);
    const max = needOf(env.DB, ['accounts', 'withdrawals', 'pay_orders']) + 30000;
    const state = [];
    for (let night = 0; night < 9; night++) {
      const got = await backup(env, sunday(1) + night * DAY, max);
      if (!got.due) break;
      const m = manifestOf(env, got.run);
      state.push([got.state, m.behind.ledger ?? 0]);
      assert.ok(runRow(env, got.run).bytes <= max, `run ${got.run}: ${runRow(env, got.run).bytes} bytes`);
      assert.equal(m.tables.ledger.from, manifestOf(env, got.run - 1).tables.ledger.to);
      assert.equal(marksOf(env).ledger, m.tables.ledger.to);
      assert.equal(m.tables.ledger.to + (m.behind.ledger ?? 0), 710, 'the rows to go are counted');
      for (const t of ['accounts', 'withdrawals', 'pay_orders']) assert.deepEqual(copiedOf(env, got.run, t), tableRows(env.DB, t), t);
      // what this run gives back: the ledger up to where it came
      assert.deepEqual(tableRows(restored(env, got.run).db, 'ledger'), tableRows(env.DB, 'ledger').slice(0, m.tables.ledger.to));
      seed(env.DB, 1000 + night, 1, ['gifts']);
    }
    assert.ok(state.length >= 3, JSON.stringify(state));
    for (const [s, behind] of state.slice(0, -1)) assert.ok(s === 'partial' && behind > 0, JSON.stringify(state));
    assert.deepEqual(state.at(-1), ['ok', 0], 'the last night ends it');
    // and then only on Sundays again
    assert.equal((await backup(env, sunday(1) + state.length * DAY, max)).due, false);
    assert.deepEqual(tableRows(restored(env, 1 + state.length).db, 'ledger'), tableRows(env.DB, 'ledger'));
  });

  test('the ledger leaves a quarter for the small tables; the first copy of a long ledger is cut too; a night that fails is tried again', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 10);
    const small = Object.keys(planOf(rowsOf(env.DB, "SELECT type, name, tbl_name AS tbl, sql FROM sqlite_master")).tables).length;
    const others = ['gifts', 'gift_backs', 'pay_events', 'config', 'admin_log', 'downloads', 'site_days', 'match_trust', 'match_actions', 'match_breaker', 'player_bans', 'cups', 'cup_players', 'cup_games', 'cup_book'];
    assert.equal(small, others.length + CORE.length + ROOMS.length, 'every copied table is in one of the three groups');
    seed(env.DB, 10, 1500, ['ledger']);
    const max = needOf(env.DB, ['accounts', 'withdrawals', 'pay_orders', ...ROOMS]) + 4 * needOf(env.DB, others);
    const first = await backup(env, sunday(0), max);
    const m = manifestOf(env, 1);
    assert.deepEqual([first.state, Object.keys(first.behind)], ['partial', ['ledger']]);
    assert.equal(m.tables.ledger.from, 0);
    assert.ok(m.tables.ledger.rows > 100 && m.tables.ledger.rows < 1500, `${m.tables.ledger.rows} rows`);
    for (const t of others) assert.deepEqual(copiedOf(env, 1, t), tableRows(env.DB, t), t);
    // Monday: the money database does not answer; Tuesday goes on where Sunday ended
    const DB = env.DB;
    env.DB = new D1Shim();
    assert.equal((await backup(env, sunday(0) + DAY, max)).state, 'failed');
    env.DB = DB;
    assert.equal((await backup(env, sunday(0) + 2 * DAY, max)).due, true);
    assert.equal(manifestOf(env, 3).tables.ledger.from, m.tables.ledger.to);
  });

  test('accounts alone over the limit: it is named, and the payouts, the orders and the ledger are kept all the same', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 20);
    seed(env.DB, 100, 300, ['accounts']);
    const got = await backup(env, sunday(0), needOf(env.DB, ['accounts']) - 1);
    assert.equal(got.state, 'partial');
    assert.deepEqual(manifestOf(env, 1).skipped_size, ['accounts']);
    for (const t of MONEY.filter((x) => x !== 'accounts')) assert.deepEqual(copiedOf(env, 1, t), tableRows(env.DB, t), t);
  });

  test('a row over ROW_MAX: a table copied whole is left out; one that only grows is copied up to it and stays there', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 5);
    const long = 'x'.repeat(ROW_MAX);
    insertRow(env.DB, 'config', { ...rowOf(env.DB, 'config', 50), v: long });
    insertRow(env.DB, 'admin_log', { ...rowOf(env.DB, 'admin_log', 50), detail: long });
    seed(env.DB, 60, 2, ['admin_log']);
    for (const run of [1, 2]) {
      const got = await backup(env, sunday(0) + (run - 1) * DAY, 5 * ROW_MAX);
      const m = manifestOf(env, run);
      // (a table that is cut gets every byte that is left: of the rooms only those under way)
      assert.deepEqual([got.state, m.skipped_size, m.behind], ['partial', ['config', ...ROOMS], { admin_log: 3 }], `run ${run}`);
      assert.equal(m.tables.admin_log.to, 5);
      assert.deepEqual(copiedOf(env, run, 'admin_log'), run === 1 ? tableRows(env.DB, 'admin_log').slice(0, 5) : []);
      assert.deepEqual(copiedOf(env, run, 'accounts'), tableRows(env.DB, 'accounts'));
    }
  });
});

describe('the part size', () => {
  test('one long row sets the step of its table: every part holds at most `step` rows and at most PART_BYTES of rows, however sparse the rowids', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 3, ['accounts']);
    // 40 rows of config 1000 rowids apart, one of them 300,000 characters long
    for (let k = 0; k < 40; k++) {
      const row = { rowid: 5000 + 1000 * k, ...rowOf(env.DB, 'config', 100 + k) };
      if (k === 17) row.v = 'A'.repeat(300000);
      insertRow(env.DB, 'config', row);
    }
    const got = await backup(env, sunday(0));
    assert.equal(got.state, 'ok');
    const longest = Math.max(...tableRows(env.DB, 'config').map((r) => Buffer.byteLength(JSON.stringify(r))));
    const step = stepOf(longest);
    assert.equal(step, 2);
    const parts = partsOf(env, 1).filter((p) => p.tbl === 'config');
    assert.equal(parts.length, 20);
    for (const p of parts) {
      assert.ok(p.rows <= step, `part ${p.part}: ${p.rows} rows`);
      assert.ok(JSON.stringify(p.data).length <= PART_BYTES + step + 2, `part ${p.part}`);
    }
    assert.deepEqual(parts.flatMap((p) => p.data), tableRows(env.DB, 'config'));
    // its statements: one per part and the last one
    assert.equal(env.DB.asked.filter((a) => a.sql.includes('json_group_array') && a.sql.includes('FROM "config"')).length, 21);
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
    // a cut table: at most so many ranges, nothing after them
    assert.deepEqual(rangesOf([5, 105, 1005], { n: 250, hi: 2000 }, 0, 9), [[1, 104], [105, 1004], [1005, 2000]]);
    assert.deepEqual(rangesOf([5, 105, 1005], { n: 250, hi: 2000 }, 0, 2), [[1, 104], [105, 1004]]);
    assert.deepEqual(rangesOf([5], { n: 2, hi: 9 }, 0, 0), []);
    assert.deepEqual(rangesOf([], { n: 0, hi: null }, 7, 3), []);
  });

  test('fitOf: who gets the bytes first', () => {
    const t = (name) => ({ name, kind: kindOf(name) });
    const s = (n, bytes, longest = 100) => ({ n, bytes, longest, step: stepOf(longest) });
    const need = (x) => x.bytes + x.n + 2;
    const tables = ['accounts', 'withdrawals', 'pay_orders', 'ledger', 'gifts', 'challenges', 'entries', 'downloads', 'match_trust'].map(t);
    const sizes = {
      accounts: s(10, 1000), withdrawals: s(1, 100), pay_orders: s(2, 200), ledger: s(100, 9000), gifts: s(5, 500),
      challenges: s(20, 4000), entries: s(40, 6000), downloads: s(10, 1000), match_trust: s(1, 10),
    };
    const way = { challenges: s(2, 400), entries: s(4, 600) };
    const how = (max, over = {}, w = way) => {
      const got = fitOf(tables, { ...sizes, ...over }, w, max);
      return {
        left: got.skippedSize,
        cut: Object.fromEntries(got.copy.filter((x) => x.cut).map((x) => [x.name, x.cut])),
        where: got.copy.filter((x) => x.where).map((x) => x.name),
        copied: got.copy.map((x) => x.name),
      };
    };
    const total = Object.values(sizes).reduce((a, x) => a + need(x), 0);
    const all = tables.map((x) => x.name);
    assert.deepEqual(fitOf(tables, sizes, way, total), { copy: tables, skippedSize: [] });
    // one byte short: the finished rooms go, never one of the others
    assert.deepEqual(how(total - 1), { left: ['challenges', 'entries'], cut: {}, where: ['challenges', 'entries'], copied: all });
    // a room table with only rooms under way loses nothing by it, so it is not named
    assert.deepEqual(how(total - 1, { challenges: s(2, 400) }).left, []);
    assert.deepEqual(how(need(s(10, 1000)) + need(s(1, 100)) + need(s(2, 200)) + need(s(2, 400)) + need(s(4, 600)) + 9000, { challenges: s(2, 400), entries: s(40, 60000) }).where, ['entries']);
    // the ledger is cut before the money before it is touched; it leaves the small tables their share
    const core = need(sizes.accounts) + need(sizes.withdrawals) + need(sizes.pay_orders) + need(way.challenges) + need(way.entries);
    const small = need(sizes.gifts) + need(sizes.downloads) + need(sizes.match_trust);
    assert.deepEqual(how(core + 8000), {
      left: ['challenges', 'entries'], cut: { ledger: { bytes: 8000 - small, parts: PARTS_MAX - 6 - 4 - 6 } }, where: ['challenges', 'entries'], copied: all,
    });
    // (more than a quarter is not kept for them: downloads does not fit, gifts, which only grows, is cut)
    assert.deepEqual(how(core + 2000), {
      left: ['challenges', 'entries', 'downloads'], cut: { ledger: { bytes: 1500, parts: PARTS_MAX - 6 - 4 - 6 }, gifts: { bytes: 500 - need(sizes.match_trust), parts: 4 } },
      where: ['challenges', 'entries'], copied: all.filter((x) => x !== 'downloads'),
    });
    // the money tables first, a smaller one after a bigger one that does not fit; the rooms under way before the ledger
    assert.deepEqual(how(core - 1).where, []);
    assert.deepEqual(how(core - 1).left, ['challenges', 'entries', 'downloads']);
    assert.deepEqual(how(1000).left.slice(0, 1), ['accounts']);
    assert.ok(how(1000).copied.includes('withdrawals') && how(1000).copied.includes('pay_orders'));
    // a row over ROW_MAX, and more parts than one run may ask for
    const big = 100 * ROW_MAX;
    assert.deepEqual(how(big, { downloads: s(1, ROW_MAX + 1, ROW_MAX + 1) }).left, ['downloads']);
    assert.deepEqual(how(big, { accounts: s(1, ROW_MAX + 1, ROW_MAX + 1) }).left, ['accounts']);
    assert.deepEqual(how(big, { entries: s(41, ROW_MAX + 1, ROW_MAX + 1) }).left, ['challenges', 'entries']);
    assert.deepEqual(Object.keys(how(big, { ledger: s(2, ROW_MAX + 9, ROW_MAX + 1) }).cut), ['ledger']);
    const many = s(PARTS_MAX, PARTS_MAX * 100, PART_BYTES);
    assert.deepEqual(how(big, { downloads: many }).left, ['downloads']);
    assert.deepEqual(how(big, { ledger: many }).cut.ledger.parts, PARTS_MAX - 6 - 4 - 6);
    assert.equal(BACKUP_MAX_BYTES, 5000000);
    // the first player limit, 2,000 accounts, with a busy week (the rows as README.txt measured them): all of it
    const week = { accounts: s(2000, 1400000, 900), withdrawals: s(200, 60000, 400), pay_orders: s(2000, 580000, 400), ledger: s(20000, 1800000, 200) };
    assert.deepEqual([how(BACKUP_MAX_BYTES, week).left, how(BACKUP_MAX_BYTES, week).cut], [[], {}]);
    assert.deepEqual(CORE, ['accounts', 'withdrawals', 'pay_orders', 'ledger']);
  });
});

test('README.txt SIZE lists the constants as they are', () => {
  const readme = readFileSync(new URL('../README.txt', import.meta.url), 'utf8');
  const sizes = { BACKUP_MAX_BYTES, PART_BYTES, ROW_MAX, STEP_MAX, PARTS_MAX, KEEP_DAYS, KEEP_BAD_DAYS };
  for (const [k, v] of Object.entries(sizes)) assert.match(readme, new RegExp(`^ {4}${k} +${v} {2}`, 'm'), k);
});

describe('what is kept', () => {
  const fullOf = (env, run, t = null) =>
    rowsOf(env.BACKUP, `SELECT count(*) AS n FROM backup_parts WHERE run = ? AND kind = 'full'${t ? ` AND tbl = '${t}'` : ''}`, run)[0].n;

  test(`a run keeps its FULL parts ${KEEP_DAYS} days, however many runs come after it; its APPEND parts and every run row stay`, async () => {
    const env = backupEnv();
    seed(env.DB, 0, 5);
    const weeks = KEEP_DAYS / 7;
    for (let k = 0; k <= weeks; k++) {
      seed(env.DB, 5 + k, 1, ['ledger']);
      await cronAt(env, sunday(k));
      if (k === weeks - 1) assert.ok(fullOf(env, 1) > 0, `run 1 after ${weeks} runs`);
    }
    assert.deepEqual(rowsOf(env.BACKUP, 'SELECT run, state FROM backup_runs').map((r) => r.state), Array(weeks + 1).fill('ok'));
    assert.equal(fullOf(env, 1), 0);
    for (let run = 2; run <= weeks + 1; run++) assert.ok(fullOf(env, run) > 0, `run ${run}`);
    assert.deepEqual(copiedOf(env, 1, 'ledger').length, 6);
    for (const t of APPEND) assert.deepEqual(Array.from({ length: weeks + 1 }, (_, i) => copiedOf(env, i + 1, t)).flat(), tableRows(env.DB, t), t);
  });

  test('a table\'s newest whole copy is kept for as long as no newer run has it whole (the rooms under way alone do not count); a failed run prunes too', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 5, ['accounts', 'ledger', 'config']);
    rooms(env.DB, 0, 8, ['open', 'done']);
    await cronAt(env, sunday(0));
    const max = needOf(env.DB, [...MONEY, 'downloads']) + 200;
    rooms(env.DB, 8, 100, ['done']);
    const weeks = KEEP_DAYS / 7;
    for (let k = 1; k <= weeks + 2; k++) await backup(env, sunday(k), max);
    assert.deepEqual(manifestOf(env, 2).skipped_size, ['challenges', 'entries']);
    // runs 1..3 are 8 weeks old: only the rooms of run 1, the last whole ones, are left of them
    for (const run of [1, 2, 3]) assert.equal(fullOf(env, run, 'accounts'), 0, `run ${run}`);
    assert.deepEqual([1, 2, 3].map((run) => fullOf(env, run, 'challenges') + fullOf(env, run, 'entries')), [2, 2, 2]);
    assert.ok(fullOf(env, 4, 'accounts') > 0);
    // all rooms again in one run: the old ones go 8 weeks after it
    await cronAt(env, sunday(weeks + 3));
    assert.equal(manifestOf(env, weeks + 4).tables.challenges.only, undefined);
    assert.deepEqual([1, 2, 3, 4].map((run) => fullOf(env, run)), [0, 0, 0, 0]);
    assert.ok(fullOf(env, 5, 'challenges') > 0);
    // a run that fails prunes too
    const { DB } = env;
    env.DB = new D1Shim();
    assert.equal((await backup(env, sunday(weeks + 4))).state, 'failed');
    assert.equal(fullOf(env, 5), 0);
    env.DB = DB;
  });

  test('what no run may copy goes out of the older runs too, with the next run, a failed one as well (the first version copied the phones\' reinstall copies)', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 5);
    await cronAt(env, sunday(0));
    // run 1 as the first version left it: `restores` whole, in its parts and in its manifest
    const cols = env.DB.db.prepare('PRAGMA table_info("restores")').all().map((c) => c.name);
    const asBefore = () => {
      const data = JSON.stringify(tableRows(env.DB, 'restores'));
      env.BACKUP.db.prepare("INSERT INTO backup_parts (run, part, tbl, kind, lo, rows, data) VALUES (1, 900, 'restores', 'full', 1, 5, ?)").run(data);
      const m = manifestOf(env, 1);
      m.tables.restores = { kind: 'full', cols, rows: 5, bytes: data.length };
      env.BACKUP.db.prepare('UPDATE backup_runs SET manifest = ? WHERE run = 1').run(JSON.stringify(m));
    };
    const held = () => rowsOf(env.BACKUP, "SELECT run FROM backup_parts WHERE tbl = 'restores'").length;
    const whole = () => {
      const { db, left } = restored(env, 1);
      assert.deepEqual(left, ['restores']);
      assert.deepEqual(tableRows(db, 'restores'), [], 'no restore brings one back');
      for (const t of MONEY) assert.deepEqual(tableRows(db, t), tableRows(env.DB, t), t);
    };
    asBefore();
    const others = fullOf(env, 1) - 1;
    whole();
    await cronAt(env, sunday(1));
    assert.deepEqual([runRow(env, 2).state, held(), fullOf(env, 1)], ['ok', 0, others]);
    whole(); // (run 1 can still be restored)
    asBefore();
    const { DB } = env;
    env.DB = new D1Shim();
    assert.equal((await backup(env, sunday(2))).state, 'failed');
    env.DB = DB;
    assert.deepEqual([held(), fullOf(env, 1)], [0, others]);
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
    assert.deepEqual([r.state, r.tables, r.rows, r.bytes], ['ok', 23, 230, got.bytes]);
    assert.ok(Number.isInteger(r.took_ms) && r.took_ms >= 0);
    // the size after the batch that wrote the parts (Q5; Q0 was the first)
    assert.equal(sizes.length, 2);
    assert.ok(r.size > 0 && r.size === sizes[1], `${r.size} ${sizes}`);
    assert.equal(r.schema_v.split(' ').length, 2);
  });
});
