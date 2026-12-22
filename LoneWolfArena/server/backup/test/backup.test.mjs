// THE WEEKLY BACKUP (src/snapshot.js, src/index.js, README.txt): when a run starts, its run row, the
// three lists of tables (pinned to every CREATE TABLE of server/migrations and server/pay/migrations),
// and that the money database only ever gets SELECTs.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { describe, test } from 'node:test';
import { APPEND, FULL, MONEY, SKIP, SKIP_PREFIXES, kindOf, planOf, startRun } from '../src/snapshot.js';
import worker from '../src/index.js';
import { MONEY_MIGRATIONS, PAY_MIGRATIONS, READ_ONLY, backupDb, backupEnv, cronAt, cronTime, rowsOf, seed } from './helpers.mjs';

const SERVER = new URL('../../', import.meta.url);
const runs = (env) => rowsOf(env.BACKUP, 'SELECT run, day, state, error FROM backup_runs ORDER BY run');
// a run row as an earlier night left it
const pastRun = (env, day, state) =>
  env.BACKUP.db.prepare('INSERT INTO backup_runs (day, started, state) VALUES (?, 0, ?)').run(day, state);
// the run startRun starts, without the APPEND marks it also reads
const startOf = async (db, ms) => {
  const got = await startRun(db, ms);
  return got && { run: got.run, day: got.day };
};

describe('wrangler.toml and fetch', () => {
  const toml = readFileSync(new URL('backup/wrangler.toml', SERVER), 'utf8');
  const block = (binding) => toml.split('[[d1_databases]]').find((b) => new RegExp(`^binding = "${binding}"$`, 'm').test(b));

  test('wa-backup: no route, no workers.dev address, one cron at 21:23 UTC, the money database by its real id and never migrated from here', () => {
    assert.match(toml, /^name = "wa-backup"$/m);
    assert.match(toml, /^workers_dev = false$/m);
    assert.match(toml, /^preview_urls = false$/m);
    assert.match(toml, /^crons = \["23 21 \* \* \*"\]$/m);
    assert.match(toml, /^invocation_logs = false$/m);
    assert.doesNotMatch(toml, /^\[vars\]/m);
    const money = readFileSync(new URL('wrangler.toml', SERVER), 'utf8').match(/^database_id = "([^"]+)"$/m)[1];
    assert.match(block('DB'), new RegExp(`^database_id = "${money}"$`, 'm'));
    assert.match(block('DB'), /^database_name = "wolf-arena"$/m);
    assert.match(block('BACKUP'), /^database_name = "wolf-arena-backup"$/m);
    assert.match(block('BACKUP'), /^migrations_dir = "migrations"$/m);
    assert.match(block('DIAG'), /^database_name = "wa-diag"$/m);
    // DB's and DIAG's migrations_dir name a folder that does not exist (wrangler's default would be
    // this Worker's own migrations: a "d1 migrations apply wolf-arena" here must stop, not run them)
    for (const b of ['DB', 'DIAG']) {
      const dir = block(b).match(/^migrations_dir = "([^"]+)"$/m)?.[1];
      assert.ok(dir && dir !== 'migrations', b);
      assert.throws(() => statSync(new URL(`backup/${dir}`, SERVER)), /ENOENT/, b);
    }
    const diagId = readFileSync(new URL('diag/wrangler.toml', SERVER), 'utf8').match(/^database_id = "([^"]+)"$/m)[1];
    assert.match(block('DIAG'), new RegExp(`^database_id = "${diagId}"$`, 'm'));
  });

  test('fetch answers 404 to everything', async () => {
    for (const [method, path] of [['GET', '/'], ['POST', '/v1/diag'], ['GET', '/backup'], ['DELETE', '/x']]) {
      const r = await worker.fetch(new Request(`http://wa-backup.test${path}`, { method }), backupEnv());
      assert.equal(r.status, 404, `${method} ${path}`);
      assert.deepEqual(await r.json(), { ok: false, err: 'route' });
    }
  });
});

describe('when a run starts', () => {
  // (15 Dec 2026 is a Tuesday and 20 Dec a Sunday; the cron of a UTC day is 02:53 IST of the next)
  test('the first night ever: a run; never a second one on the same IST day, whatever became of the first', async () => {
    const env = backupEnv();
    await cronAt(env, cronTime(2026, 12, 15));
    assert.deepEqual(runs(env).map((r) => [r.run, r.day]), [[1, '2026-12-16']]);
    for (const ms of [cronTime(2026, 12, 15) + 60000, Date.UTC(2026, 11, 16, 18, 29)]) {
      await cronAt(env, ms);
      assert.equal(runs(env).length, 1, new Date(ms).toISOString());
    }
    for (const state of ['started', 'ok', 'partial', 'failed', 'too_big']) {
      env.BACKUP.db.prepare('UPDATE backup_runs SET state = ?').run(state);
      assert.equal(await startOf(env.BACKUP, cronTime(2026, 12, 15) + 120000), null, state);
    }
    // the next IST day starts at 18:30 UTC
    assert.deepEqual(await startOf(env.BACKUP, Date.UTC(2026, 11, 16, 18, 30)), { run: 2, day: '2026-12-17' });
  });

  test('the week: Sunday in IST (the cron of Saturday, 21:23 UTC) runs; Monday to Saturday after a good Sunday run do not', async () => {
    const env = { BACKUP: backupDb() };
    pastRun(env, '2026-12-19', 'ok');
    assert.deepEqual(await startOf(env.BACKUP, cronTime(2026, 12, 19)), { run: 2, day: '2026-12-20' });
    env.BACKUP.db.exec("UPDATE backup_runs SET state = 'ok'");
    for (let d = 20; d <= 25; d++) assert.equal(await startOf(env.BACKUP, cronTime(2026, 12, d)), null, `${d + 1} Dec`);
    assert.deepEqual(await startOf(env.BACKUP, cronTime(2026, 12, 26)), { run: 3, day: '2026-12-27' });
  });

  test('a catch-up run on any day once no good run is newer than 7 days ("partial" is good; failed, too_big and started are not)', async () => {
    const cases = [
      // [the newest run of each state before, the IST day of tonight's cron (its UTC day), runs?]
      [[['2026-12-14', 'ok']], 18, false], // 5 days
      [[['2026-12-14', 'ok']], 20, true], // 7 days
      [[['2026-12-14', 'ok']], 21, true], // 8 days
      [[['2026-12-14', 'partial']], 18, false],
      [[['2026-12-14', 'partial']], 21, true],
      [[['2026-12-10', 'ok'], ['2026-12-14', 'failed'], ['2026-12-15', 'too_big'], ['2026-12-16', 'started']], 18, true],
      [[['2026-12-10', 'ok'], ['2026-12-15', 'partial']], 18, false],
      [[], 18, true],
    ];
    for (const [before, d, want] of cases) {
      const env = { BACKUP: backupDb() };
      for (const [day, state] of before) pastRun(env, day, state);
      const got = await startOf(env.BACKUP, cronTime(2026, 12, d));
      assert.equal(got !== null, want, `${JSON.stringify(before)} then ${d + 1} Dec`);
    }
  });

  test('while the newest good run is behind (a growing table not copied to its end): every night, also after a night that failed; "partial" alone is no reason', async () => {
    const cases = [
      // [the runs before: day, state, the manifest's behind; runs on 17 Dec (a Thursday)?]
      [[['2026-12-16', 'partial', { ledger: 120 }]], true],
      [[['2026-12-15', 'partial', { ledger: 120 }], ['2026-12-16', 'failed', {}]], true],
      [[['2026-12-15', 'partial', { ledger: 120 }], ['2026-12-16', 'started', null]], true],
      [[['2026-12-15', 'partial', { ledger: 120 }], ['2026-12-16', 'ok', {}]], false],
      [[['2026-12-16', 'partial', {}]], false], // (the finished rooms left out: every Sunday)
      [[['2026-12-16', 'ok', null]], false], // (a run of the first version: its manifest has no `behind`)
      [[['2026-12-17', 'partial', { ledger: 120 }]], false], // (one run a day)
    ];
    for (const [before, want] of cases) {
      const env = { BACKUP: backupDb() };
      for (const [day, state, behind] of before) {
        env.BACKUP.db.prepare('INSERT INTO backup_runs (day, started, state, manifest) VALUES (?, 0, ?, ?)').run(day, state, JSON.stringify(behind ? { behind } : {}));
      }
      assert.equal((await startOf(env.BACKUP, cronTime(2026, 12, 16))) !== null, want, JSON.stringify(before));
    }
  });

  test('a run killed while "started" (Sunday) is tried again the next night', async () => {
    const env = { BACKUP: backupDb() };
    pastRun(env, '2026-12-13', 'ok');
    pastRun(env, '2026-12-20', 'started');
    assert.deepEqual(await startOf(env.BACKUP, cronTime(2026, 12, 20)), { run: 3, day: '2026-12-21' });
  });
});

describe('the run row', () => {
  test('"started" before the money database is read; an error ends it "failed" with the message only, and the prune still runs', async () => {
    const env = backupEnv();
    const real = env.DB.prepare;
    let seen = null;
    env.DB.prepare = (sql) => {
      seen = rowsOf(env.BACKUP, 'SELECT state FROM backup_runs');
      return real(sql.replace('sqlite_master', 'sqlite_mastr'));
    };
    const lines = await cronAt(env, cronTime(2026, 12, 19));
    assert.deepEqual(seen, [{ state: 'started' }]);
    const [r] = rowsOf(env.BACKUP, 'SELECT state, error, took_ms, manifest FROM backup_runs');
    assert.equal(r.state, 'failed');
    assert.match(r.error, /no such table: sqlite_mastr/);
    assert.ok(r.took_ms >= 0);
    assert.ok(lines.some((l) => /run 1 failed/.test(l)), lines.join('\n'));
    assert.ok(lines.some((l) => /prune/.test(l)), 'the prune part ran');
  });

  test('without its bindings the cron says so and does nothing else', async () => {
    for (const missing of ['DB', 'BACKUP']) {
      const env = backupEnv();
      const keep = env.BACKUP;
      delete env[missing];
      const lines = await cronAt(env, cronTime(2026, 12, 19));
      assert.ok(lines.some((l) => l.includes(`no backup: the D1 binding ${missing} is missing`)), lines.join('\n'));
      assert.deepEqual(rowsOf(keep, 'SELECT * FROM backup_runs'), []);
    }
  });

  test('the manifest: the copied tables (money first) and their kinds, the tables left out, both migrations lists, the schema of what is copied', async () => {
    const env = backupEnv();
    await cronAt(env, cronTime(2026, 12, 19));
    const [r] = rowsOf(env.BACKUP, 'SELECT schema_v, manifest FROM backup_runs');
    const m = JSON.parse(r.manifest);
    assert.deepEqual(Object.keys(m.tables).slice(0, MONEY.length), [...MONEY]);
    for (const [t, v] of Object.entries(m.tables)) assert.equal(v.kind, kindOf(t), t);
    assert.deepEqual([...m.skipped].sort(), [...SKIP].sort());
    assert.deepEqual(m.migrations, MONEY_MIGRATIONS);
    assert.deepEqual(m.migrations_pay, PAY_MIGRATIONS);
    assert.equal(r.schema_v, `${MONEY_MIGRATIONS.at(-1)} ${PAY_MIGRATIONS.at(-1)}`);
    const named = new Set(m.schema.map(([, name]) => name));
    for (const t of Object.keys(m.tables)) assert.ok(named.has(t), t);
    for (const t of SKIP) assert.ok(!named.has(t), t);
    assert.ok(named.has('ledger_pid') && !named.has('match_results_at'), 'indexes go with their tables');
    // without the migrations tables (a database migrated by hand): empty lists
    const bare = backupEnv({ migrations: false });
    await cronAt(bare, cronTime(2026, 12, 19));
    const m2 = JSON.parse(rowsOf(bare.BACKUP, 'SELECT manifest FROM backup_runs')[0].manifest);
    assert.deepEqual([m2.migrations, m2.migrations_pay], [[], []]);
  });

  test('the money database only ever gets SELECTs (PRAGMA table_info aside)', async () => {
    const env = backupEnv();
    seed(env.DB, 0, 30);
    await cronAt(env, cronTime(2026, 12, 19));
    assert.equal(rowsOf(env.BACKUP, 'SELECT state FROM backup_runs')[0].state, 'ok');
    assert.ok(env.DB.asked.length > 50, `${env.DB.asked.length} statements`);
    for (const { sql } of env.DB.asked) assert.match(sql, READ_ONLY, sql);
    // and the proxy refuses anything else
    assert.throws(() => env.DB.prepare('DELETE FROM ledger'), /refused by the test's proxy/);
  });
});

describe('the three lists of tables', () => {
  // every table the money database has once server/migrations and server/pay/migrations are applied
  const db = new DatabaseSync(':memory:');
  for (const f of MONEY_MIGRATIONS) db.exec(readFileSync(new URL(`migrations/${f}`, SERVER), 'utf8'));
  for (const f of PAY_MIGRATIONS) db.exec(readFileSync(new URL(`pay/migrations/${f}`, SERVER), 'utf8'));
  const master = db.prepare('SELECT type, name, tbl_name AS tbl, sql FROM sqlite_master ORDER BY rowid').all().map((r) => ({ ...r }));
  const tables = master.filter((r) => r.type === 'table').map((r) => r.name).filter((n) => !SKIP_PREFIXES.some((p) => n.startsWith(p)));

  test('every table of the money database is in exactly one list, and every listed table exists (a new table fails here until it is listed)', () => {
    for (const t of tables) {
      const lists = [['SKIP', SKIP], ['APPEND', APPEND], ['FULL', FULL]].filter(([, l]) => l.includes(t)).map(([n]) => n);
      assert.equal(lists.length, 1, `${t}: in ${lists.join(', ') || 'no list'} (SKIP, APPEND or FULL in src/snapshot.js)`);
    }
    for (const t of [...SKIP, ...APPEND, ...FULL]) assert.ok(tables.includes(t), `${t} is listed but no migration makes it`);
    for (const t of MONEY) assert.ok(APPEND.includes(t) || FULL.includes(t), `money table ${t} must be copied`);
    assert.equal(new Set(MONEY).size, MONEY.length);
    // REPORT A PLAYER: no copy keeps a report's words and lines past its 90 days; the bans are copied
    for (const t of ['reports', 'report_checks', 'report_days']) assert.equal(kindOf(t), 'skip', t);
    for (const t of ['player_bans', 'match_actions']) assert.equal(kindOf(t), 'full', t);
  });

  test('every copied table can be copied as JSON rows by rowid and restored by plain INSERTs: no BLOB column, no WITHOUT ROWID, no column that hides the rowid, no foreign key, trigger or view', () => {
    assert.deepEqual(master.filter((r) => r.type === 'trigger' || r.type === 'view').map((r) => r.name), []);
    for (const t of tables.filter((n) => kindOf(n) !== 'skip')) {
      const sql = master.find((r) => r.name === t).sql;
      assert.doesNotMatch(sql, /WITHOUT\s+ROWID|REFERENCES/i, t);
      for (const c of db.prepare(`PRAGMA table_info("${t}")`).all()) {
        assert.doesNotMatch(c.type, /BLOB/i, `${t}.${c.name}`);
        // (the copy says rowid, which a column of that name would hide; pay_orders.oid hides only oid)
        assert.doesNotMatch(c.name, /^(rowid|_wa_backup_rowid_)$/i, `${t}.${c.name}`);
      }
    }
  });

  test('planOf: money first in the order of MONEY, then the rest as made; a table no list knows is copied whole', () => {
    const plan = planOf([...master, { type: 'table', name: 'brand_new', tbl: 'brand_new', sql: 'CREATE TABLE brand_new (x)' }]);
    assert.deepEqual(plan.tables.map((t) => t.name).slice(0, MONEY.length), [...MONEY]);
    assert.deepEqual(plan.tables.at(-1), { name: 'brand_new', kind: 'full', sql: 'CREATE TABLE brand_new (x)' });
    assert.ok(!plan.tables.some((t) => SKIP.includes(t.name) || t.name.startsWith('sqlite_')));
    for (const n of ['_cf_KV', 'd1_migrations', 'd1_migrations_pay', 'sqlite_sequence']) assert.equal(kindOf(n), 'skip', n);
  });

  // The statements of server/ that write a table: INSERT is the only one an APPEND table may get.
  const APPEND_WRITES = (text) => {
    const found = [];
    const name = '["\'`]?(\\w+)';
    const kinds = [
      [new RegExp(`\\bUPDATE\\s+(?:OR\\s+\\w+\\s+)?${name}`, 'gi'), 'UPDATE'],
      [new RegExp(`\\bDELETE\\s+FROM\\s+${name}`, 'gi'), 'DELETE'],
      [new RegExp(`\\b(?:REPLACE|INSERT\\s+OR\\s+REPLACE)\\s+INTO\\s+${name}`, 'gi'), 'REPLACE'],
    ];
    for (const [re, what] of kinds) for (const m of text.matchAll(re)) if (APPEND.includes(m[1].toLowerCase())) found.push(`${what} ${m[1]}`);
    // an upsert belongs to the INSERT before it; its DO UPDATE may come lines later
    for (const m of text.matchAll(/\bON\s+CONFLICT\b[\s\S]{0,400}?\bDO\s+(UPDATE|NOTHING)\b/gi)) {
      const ins = [...text.slice(0, m.index).matchAll(/\bINSERT\s+(?:OR\s+\w+\s+)?INTO\s+["'`]?(\w+)/gi)].at(-1);
      if (ins && APPEND.includes(ins[1].toLowerCase()) && /update/i.test(m[1])) found.push(`upsert ${ins[1]}`);
    }
    return found;
  };

  test('the check below finds what it must (and not an UPDATE of another table that reads one)', () => {
    const cases = [
      ['UPDATE ledger SET d = 0', ['UPDATE ledger']],
      ["db.prepare('DELETE FROM \"gifts\" WHERE pid = ?')", ['DELETE gifts']],
      ['INSERT OR REPLACE INTO admin_log (n) VALUES (1)', ['REPLACE admin_log']],
      ["'INSERT INTO pay_events (id, at) VALUES (?1, ?2) ' +\n  'ON CONFLICT (id) ' +\n  'DO UPDATE SET at = excluded.at'", ['upsert pay_events']],
      ['INSERT INTO gifts (pid, op) VALUES (?, ?) ON CONFLICT DO NOTHING', []],
      ['UPDATE accounts SET coins = coins + (SELECT d FROM ledger WHERE n = 1)', []],
      ['INSERT INTO ledger (pid) VALUES (?); INSERT INTO accounts (id) VALUES (?) ON CONFLICT (id) DO UPDATE SET seen = 1', []],
    ];
    for (const [text, want] of cases) assert.deepEqual(APPEND_WRITES(text), want, text);
  });

  test('APPEND tables are only ever INSERTed into: no statement of server/ (every src and tools folder, the migrations) updates, deletes or replaces their rows', () => {
    const files = [];
    const walk = (url) => {
      for (const n of readdirSync(url)) {
        if (n === 'node_modules' || n === 'test' || n.startsWith('.')) continue;
        const u = new URL(n, url);
        if (statSync(u).isDirectory()) walk(new URL(`${n}/`, url));
        else if (/\.(js|mjs|sql)$/.test(n)) files.push(u);
      }
    };
    walk(SERVER);
    assert.ok(files.length > 50, `${files.length} files`);
    for (const f of files) assert.deepEqual(APPEND_WRITES(readFileSync(f, 'utf8')), [], f.pathname.slice(SERVER.pathname.length));
  });
});
