// HOME's LAST BACKUP and NEW CRASHES (src/home.js): wa-backup's runs read from its own database (the
// binding BACKUP) with SELECTs only, the late, failed and partial cases; the new crash groups of 7
// days from wa-diag's (DIAG); NOT SET UP without a binding or its table; HOME loads when either
// database does not answer. Then the page: the red lines (failed, cut off, late, not whole), the two
// cards.
import { readFileSync } from 'node:fs';
import { describe, test } from 'node:test';
import assert from 'node:assert/strict';
import { BASE, ORIGIN, admin, adminEnv, loggedIn } from './helpers.mjs';
import { runPanel, textsOf } from './minidom.mjs';
import { BACKUP_LATE } from '../src/home.js';
import { D1Shim } from '../../test/helpers.mjs';
import { backupDb } from '../../backup/test/helpers.mjs';
import { diagDb } from '../../diag/test/helpers.mjs';
import { DAY } from '../../src/config.js';

const SELECT_ONLY = /^\s*SELECT\b/i;

// a database whose every statement is kept and refused unless it is a SELECT
function selectOnly(db) {
  db.seenSql = [];
  const prepare = db.prepare.bind(db);
  db.prepare = (sql) => {
    db.seenSql.push(sql);
    if (!SELECT_ONLY.test(sql)) throw new Error(`refused by the test: ${sql.slice(0, 60)}`);
    return prepare(sql);
  };
  return db;
}

function run(db, o) {
  const r = { day: '2026-12-13', tables: 17, rows: 0, bytes: 0, took_ms: 0, error: '', manifest: '{}', size: 0, ...o };
  db.db
    .prepare('INSERT INTO backup_runs (day, started, state, tables, rows, bytes, took_ms, error, manifest, size) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)')
    .run(r.day, r.started, r.state, r.tables, r.rows, r.bytes, r.took_ms, r.error, r.manifest, r.size);
}

async function homeOf(env) {
  const b = await loggedIn(env);
  const r = await b.get('home');
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body;
}

describe('the bindings', () => {
  // the [[d1_databases]] blocks of a wrangler.toml: {binding: {database_name, database_id, migrations_dir}}
  const d1Of = (file) => {
    const lines = readFileSync(new URL(`../../${file}`, import.meta.url), 'utf8').split('\n').filter((l) => !l.startsWith('#'));
    const blocks = lines.join('\n').split(/^\[\[d1_databases\]\]$/m).slice(1);
    return Object.fromEntries(blocks.map((b) => {
      const keys = Object.fromEntries([...b.split(/^\[/m)[0].matchAll(/^(\w+) = "([^"]*)"$/gm)].map((m) => [m[1], m[2]]));
      return [keys.binding, keys];
    }));
  };

  test("admin/wrangler.toml binds wa-backup's and wa-diag's databases, each by the id its own Worker has", () => {
    const admin = d1Of('admin/wrangler.toml');
    const backup = d1Of('backup/wrangler.toml');
    const diag = d1Of('diag/wrangler.toml');
    assert.deepEqual(Object.keys(admin), ['DB', 'DIAG', 'BACKUP']);
    for (const [name, own] of [['DB', d1Of('wrangler.toml').DB], ['BACKUP', backup.BACKUP], ['DIAG', diag.DIAG]]) {
      assert.match(own.database_id, /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/, name);
      assert.deepEqual([admin[name].database_name, admin[name].database_id], [own.database_name, own.database_id], name);
    }
    assert.equal(new Set(Object.values(admin).map((b) => b.database_id)).size, 3);
    // (a "d1 migrations apply" run in admin/ must stop, not put a folder's files into one of the three)
    for (const b of Object.values(admin)) assert.throws(() => readFileSync(new URL(`../${b.migrations_dir ?? 'migrations'}/`, import.meta.url)), /ENOENT/, b.binding);
  });
});

describe('HOME: LAST BACKUP', () => {
  test('without the bindings: both NOT SET UP (null), and HOME as before', async () => {
    const d = await homeOf(adminEnv());
    assert.equal(d.backup, null);
    assert.equal(d.crashes, null);
    assert.equal(typeof d.accounts, 'number');
  });

  test('a good copy 2 days old: the run, its rows, bytes, time and the database size; not late', async () => {
    const BACKUP = selectOnly(backupDb());
    const now = Date.now();
    run(BACKUP, { started: now - 9 * DAY, state: 'ok', rows: 900, bytes: 80000, took_ms: 5, size: 90112 });
    run(BACKUP, { started: now - 2 * DAY, state: 'ok', rows: 1234, bytes: 123456, took_ms: 6, size: 98304 });
    run(BACKUP, { started: now - DAY, state: 'started' });
    const d = await homeOf(adminEnv({ BACKUP }));
    assert.deepEqual(d.backup, {
      last: { run: 2, at: now - 2 * DAY, state: 'ok', tables: 17, rows: 1234, bytes: 123456, took_ms: 6, size: 98304, skipped_size: [], only: [], behind: {} },
      newest: { run: 3, at: now - DAY, state: 'started', error: '' },
      db_size: 98304,
      late: false,
    });
    assert.ok(BACKUP.seenSql.length >= 3, 'the runs were read');
    assert.deepEqual(BACKUP.seenSql.filter((sql) => !SELECT_ONLY.test(sql)), [], 'only SELECTs');
  });

  test('late: the last good copy older than 8 days, or none at all', async () => {
    const now = Date.now();
    let BACKUP = selectOnly(backupDb());
    run(BACKUP, { started: now - BACKUP_LATE - 60000, state: 'ok', rows: 5 });
    let d = await homeOf(adminEnv({ BACKUP }));
    assert.equal(d.backup.late, true);
    assert.equal(d.backup.last.run, 1);
    run(BACKUP, { started: now - BACKUP_LATE + 60000, state: 'partial', rows: 5 });
    d = await homeOf(adminEnv({ BACKUP }));
    assert.equal(d.backup.late, false, "a 'partial' copy is a good copy");
    BACKUP = selectOnly(backupDb());
    run(BACKUP, { started: now - DAY, state: 'failed', error: 'the money database has no accounts table' });
    d = await homeOf(adminEnv({ BACKUP }));
    assert.deepEqual([d.backup.last, d.backup.late, d.backup.newest.state], [null, true, 'failed']);
    BACKUP = selectOnly(backupDb());
    d = await homeOf(adminEnv({ BACKUP }));
    assert.deepEqual(d.backup, { last: null, newest: null, db_size: 0, late: true });
  });

  test('failed and too_big: the newest run and its error, the last good copy still shown; partial: the tables left out, of which the rooms under way are in it, the rows still to go', async () => {
    const now = Date.now();
    const BACKUP = selectOnly(backupDb());
    const manifest = { tables: { accounts: { kind: 'full' }, challenges: { kind: 'full', only: 'under way' } }, skipped_size: ['challenges', 'downloads'], behind: { ledger: 1234 } };
    run(BACKUP, { started: now - 3 * DAY, state: 'partial', rows: 77, manifest: JSON.stringify(manifest), size: 4096 });
    run(BACKUP, { started: now - DAY, state: 'too_big', error: 'the money tables need 1200000 characters: over BACKUP_MAX_BYTES (1000000)' });
    const d = await homeOf(adminEnv({ BACKUP }));
    assert.equal(d.backup.last.state, 'partial');
    assert.deepEqual(d.backup.last.skipped_size, ['challenges', 'downloads']);
    assert.deepEqual(d.backup.last.only, ['challenges']);
    assert.deepEqual(d.backup.last.behind, { ledger: 1234 });
    assert.deepEqual(d.backup.newest, { run: 2, at: now - DAY, state: 'too_big', error: 'the money tables need 1200000 characters: over BACKUP_MAX_BYTES (1000000)' });
    assert.equal(d.backup.db_size, 4096, 'the size of the newest run that measured it');
    assert.equal(d.backup.late, false);
    assert.deepEqual(BACKUP.seenSql.filter((sql) => !SELECT_ONLY.test(sql)), []);
  });

  test("a BACKUP without its table is NOT SET UP; one that fails is {err: true} and HOME loads", async () => {
    let d = await homeOf(adminEnv({ BACKUP: new D1Shim() }));
    assert.equal(d.backup, null);
    const broken = backupDb();
    broken.batch = async () => {
      throw new Error('D1_ERROR: storage operation exceeded timeout');
    };
    d = await homeOf(adminEnv({ BACKUP: broken, DIAG: Object.assign(diagDb(), { prepare: () => { throw new Error('D1_ERROR: network'); } }) }));
    assert.deepEqual(d.backup, { err: true });
    assert.deepEqual(d.crashes, { err: true });
  });
});

describe('HOME: NEW CRASHES', () => {
  test('the groups in NEW reported in the last 7 days, with SELECTs only', async () => {
    const DIAG = selectOnly(diagDb());
    const now = Date.now();
    const put = (hash, state, last, back = 0) =>
      DIAG.db.prepare("INSERT INTO crash_groups (hash, kind, first_at, last_at, state, back) VALUES (?, 'exception', ?, ?, ?, ?)").run(hash, last, last, state, back);
    put('0000000000000001', 'new', now - DAY);
    put('0000000000000002', 'new', now - 6 * DAY);
    put('0000000000000003', 'new', now - 8 * DAY);
    put('0000000000000004', 'fixed', now - DAY);
    put('0000000000000005', 'ignored', now - DAY);
    put('0000000000000006', 'new', now - 60000, 1);
    const d = await homeOf(adminEnv({ DIAG }));
    assert.deepEqual(d.crashes, { new: 3 });
    assert.deepEqual(DIAG.seenSql.filter((sql) => !SELECT_ONLY.test(sql)), []);
    assert.equal(d.backup, null);
  });
});

// HOME in the document stand-in (minidom.mjs), as the browser b
async function homeDoc(env) {
  const b = await loggedIn(env);
  const p = runPanel({
    hash: '#/home',
    fetch: async (url, init) => {
      const headers = new Headers(init.headers);
      headers.set('cookie', `__Host-wa_admin=${b.cookie}`);
      headers.set('sec-fetch-site', 'same-origin');
      headers.set('cf-connecting-ip', b.ip);
      headers.set('user-agent', b.ua);
      if (init.method === 'POST') headers.set('origin', ORIGIN);
      return admin.fetch(new Request(BASE + url, { method: init.method, headers, body: init.body }), env);
    },
  });
  await p.settle();
  assert.deepEqual(p.doc.sinks, []);
  return p.doc;
}
const homePage = async (env) => textsOf(await homeDoc(env));

describe('HOME: the page', () => {
  test('NOT SET UP on both cards without the bindings, and no red line', async () => {
    const t = await homePage(adminEnv());
    assert.ok(t.includes('BACKUP AND CRASHES'), t.join(' | '));
    assert.equal(t.filter((x) => x === 'NOT SET UP').length, 2);
    assert.deepEqual(t.filter((x) => /^BACKUP (LATE|FAILED|NOT)/.test(x)), []);
  });

  test('a good copy: LAST BACKUP with its rows, size and time; NEW CRASHES links to the list', async () => {
    const now = Date.now();
    const BACKUP = backupDb();
    run(BACKUP, { started: now - DAY, state: 'ok', rows: 12345, bytes: 1234567, took_ms: 6, size: 14000000 });
    const DIAG = diagDb();
    DIAG.db.prepare("INSERT INTO crash_groups (hash, kind, first_at, last_at) VALUES ('00000000000000aa', 'anr', ?, ?)").run(now, now);
    const t = await homePage(adminEnv({ BACKUP, DIAG }));
    assert.ok(t.includes('LAST BACKUP'));
    assert.ok(t.some((x) => /^\d{1,2}:\d{2} [ap]m, 12,345 rows: 1\.2 MB in 6 ms$/.test(x)), t.join(' | '));
    assert.ok(t.includes('Backup database 14.0 MB of 500 MB'));
    assert.ok(t.includes('NEW CRASHES'));
    assert.deepEqual(t.filter((x) => /^BACKUP (LATE|FAILED|NOT)/.test(x)), []);
  });

  // the red lines over the page: [title, text] of every banner-bad
  const redOf = async (env) => {
    const doc = await homeDoc(env);
    const lines = (cls) => doc.querySelectorAll(`.${cls}`).map((b) => [b.querySelector('b').textContent, b.querySelectorAll('p').map((p) => p.textContent).join(' ')]);
    assert.deepEqual(lines('banner-warm'), [], 'nothing about the backup is only amber');
    return lines('banner-bad');
  };

  test('red: FAILED with its error, LATE with the age', async () => {
    const now = Date.now();
    const BACKUP = backupDb();
    run(BACKUP, { started: now - 9 * DAY - 3600000, state: 'ok', rows: 10 });
    run(BACKUP, { started: now - DAY, state: 'failed', error: 'config grew by 2 or more rows during the run' });
    assert.deepEqual((await redOf(adminEnv({ BACKUP }))).map(([t]) => t), ['BACKUP FAILED: config grew by 2 or more rows during the run', 'BACKUP LATE: THE LAST GOOD COPY IS 9 DAYS OLD']);
    const none = await homePage(adminEnv({ BACKUP: backupDb() }));
    assert.ok(none.includes('BACKUP LATE: NO GOOD COPY YET'));
    assert.ok(none.includes('NONE YET'));
  });

  test('red: a run that was cut off (still "started" an hour later: over its CPU time, most likely); not one that is just running', async () => {
    const now = Date.now();
    const BACKUP = backupDb();
    run(BACKUP, { started: now - 2 * DAY, state: 'ok', rows: 10 });
    run(BACKUP, { started: now - 5 * 60000, state: 'started' });
    assert.deepEqual(await redOf(adminEnv({ BACKUP })), []);
    BACKUP.db.prepare('UPDATE backup_runs SET started = ? WHERE run = 2').run(now - 61 * 60000);
    assert.deepEqual((await redOf(adminEnv({ BACKUP }))).map(([t]) => t), ['BACKUP FAILED: THE RUN WAS CUT OFF']);
  });

  test('red: what is not in the last copy, in words the owner knows; the money that is in it is said only when it is', async () => {
    const now = Date.now();
    const rooms = Object.fromEntries(['challenges', 'entries', 'match_seats'].map((t) => [t, { kind: 'full', only: 'under way' }]));
    const cases = [
      // [the manifest, the titles, the text of the first]
      [{ tables: rooms, skipped_size: ['challenges', 'entries', 'match_seats'], behind: {} }, ['BACKUP NOT WHOLE: FINISHED ROOMS LEFT OUT'], /^They did not fit into the last copy\. The players, their COINS, the withdrawals and the coin orders are in it\.$/],
      [{ tables: {}, skipped_size: ['challenges', 'entries', 'downloads'], behind: {} }, ['BACKUP NOT WHOLE: ROOMS, downloads LEFT OUT'], /are in it\.$/],
      [{ tables: rooms, skipped_size: ['accounts', 'challenges'], behind: {} }, ['BACKUP NOT WHOLE: PLAYERS, FINISHED ROOMS LEFT OUT'], /^They did not fit into the last copy, and without them it cannot give the COINS back\. The backup needs a higher limit now/],
      [{ tables: {}, skipped_size: ['withdrawals', 'pay_orders'], behind: {} }, ['BACKUP NOT WHOLE: WITHDRAWALS, COIN ORDERS LEFT OUT'], /cannot give the COINS back/],
      [{ tables: rooms, skipped_size: ['challenges'], behind: { ledger: 1234, admin_log: 1 } }, ['BACKUP NOT WHOLE: FINISHED ROOMS LEFT OUT', 'BACKUP NOT WHOLE: 1,234 ROWS OF THE COIN LOG TO GO', 'BACKUP NOT WHOLE: 1 ROW OF THE AUDIT LOG TO GO'], /are in it\.$/],
      [{ skipped_size: [], behind: { gifts: 5 } }, ['BACKUP NOT WHOLE: 5 ROWS OF gifts TO GO'], /^Too many for one night\. The next nights copy the rest\.$/],
    ];
    for (const [manifest, titles, text] of cases) {
      const BACKUP = backupDb();
      run(BACKUP, { started: now - DAY, state: 'partial', rows: 10, manifest: JSON.stringify(manifest) });
      const got = await redOf(adminEnv({ BACKUP }));
      assert.deepEqual(got.map(([t]) => t), titles);
      assert.match(got[0][1], text);
    }
  });
});
