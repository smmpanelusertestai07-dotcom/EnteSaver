// THE CRASH DATABASE'S RETENTION (src/prune.js, ../diag/README.txt RETENTION), run by wa-backup's
// cron after the backup: each table at its own age, at most 500 rows per table a night, groups only
// once nothing of theirs is left, only DELETEs on DIAG.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { describe, test } from 'node:test';
import { DAYS_DAYS, GROUPS_DAYS, HITS_DAYS, PRUNE_MAX, SAMPLES_DAYS, prune } from '../src/prune.js';
import { dateOf, istDay } from '../src/snapshot.js';
import { DELETE_ONLY, backupEnv, cronAt, cronTime, rowsOf } from './helpers.mjs';

const DAY = 86400000;
const NOW = cronTime(2026, 12, 19); // the cron of Sunday 20 Dec 2026 (IST)
const TODAY = istDay(NOW);
const ago = (days) => dateOf(TODAY - days);

// Rows of wa-diag's tables, as wa-diag writes them (straight into SQLite: the proxy lets only DELETEs through).
const put = {
  group: (db, hash, lastAt) =>
    db.db.prepare("INSERT INTO crash_groups (hash, kind, first_at, last_at, total) VALUES (?, 'exception', ?, ?, 1)").run(hash, lastAt, lastAt),
  sample: (db, hash, got) =>
    db.db.prepare("INSERT INTO crash_samples (hash, at, got, code, ver, os, api, model, gfx, mem, scene, frames, log) VALUES (?, ?, ?, 40, '1.15', '14', 34, 'm', 'g', 4096, 'lobby', '[]', '[]')").run(hash, got, got),
  hit: (db, hash, day) => db.db.prepare('INSERT INTO crash_hits (hash, day, code, n) VALUES (?, ?, 40, 1)').run(hash, day),
  ip: (db, k, day) => db.db.prepare('INSERT INTO diag_ips (k, day, n) VALUES (?, ?, 1)').run(k, day),
  day: (db, day) => db.db.prepare('INSERT INTO diag_days (day, n) VALUES (?, 1)').run(day),
};
const list = (db, sql) => rowsOf(db, sql).map((r) => Object.values(r).join(' '));

describe('the crash database\'s retention', () => {
  test('each table at its own age: samples 30 days, day counts 90, groups 180 after last seen (with theirs), address rows before yesterday, day counters 7', async () => {
    const env = backupEnv();
    const db = env.DIAG;
    put.sample(db, 'aaaa000000000001', NOW - (SAMPLES_DAYS + 1) * DAY);
    put.sample(db, 'aaaa000000000001', NOW - (SAMPLES_DAYS - 1) * DAY);
    put.hit(db, 'aaaa000000000001', ago(HITS_DAYS + 1));
    put.hit(db, 'aaaa000000000001', ago(HITS_DAYS));
    put.group(db, 'aaaa000000000001', NOW - DAY);
    put.group(db, 'bbbb000000000002', NOW - (GROUPS_DAYS + 1) * DAY); // nothing of its own left
    put.group(db, 'cccc000000000003', NOW - (GROUPS_DAYS + 20) * DAY); // its old sample and day count go with it
    put.sample(db, 'cccc000000000003', NOW - (GROUPS_DAYS + 20) * DAY);
    put.hit(db, 'cccc000000000003', ago(GROUPS_DAYS + 20));
    put.group(db, 'dddd000000000004', NOW - (GROUPS_DAYS - 1) * DAY); // not yet
    put.group(db, 'eeee000000000005', NOW - (GROUPS_DAYS + 1) * DAY); // a day count still kept: it stays
    put.hit(db, 'eeee000000000005', ago(1));
    db.db.exec("UPDATE crash_groups SET state = 'fixed' WHERE hash = 'cccc000000000003'");
    for (const [k, d] of [['k2', 2], ['k1', 1], ['k0', 0]]) put.ip(db, k, ago(d));
    for (const d of [DAYS_DAYS + 1, DAYS_DAYS, 0]) put.day(db, ago(d));

    const lines = await cronAt(env, NOW);
    assert.ok(lines.includes('log: wa-backup: pruned crash_samples 2, crash_hits 2, crash_groups 2, diag_ips 1, diag_days 1'), lines.join('\n'));
    assert.deepEqual(list(db, 'SELECT hash FROM crash_groups ORDER BY hash'), ['aaaa000000000001', 'dddd000000000004', 'eeee000000000005']);
    assert.deepEqual(rowsOf(db, 'SELECT got FROM crash_samples').map((r) => r.got), [NOW - (SAMPLES_DAYS - 1) * DAY]);
    assert.deepEqual(list(db, 'SELECT hash, day FROM crash_hits ORDER BY day'), [`aaaa000000000001 ${ago(HITS_DAYS)}`, `eeee000000000005 ${ago(1)}`]);
    assert.deepEqual(list(db, 'SELECT k FROM diag_ips ORDER BY k'), ['k0', 'k1']);
    assert.deepEqual(list(db, 'SELECT day FROM diag_days ORDER BY day'), [ago(DAYS_DAYS), ago(0)]);
    // nothing past its time: nothing deleted
    assert.deepEqual((await prune(env, NOW)).deleted, { crash_samples: 0, crash_hits: 0, crash_groups: 0, diag_ips: 0, diag_days: 0 });
  });

  test(`at most ${PRUNE_MAX} rows per table a night; a backlog goes on the next nights`, async () => {
    const env = backupEnv();
    const db = env.DIAG;
    db.db.exec('BEGIN');
    for (let i = 0; i < 1200; i++) put.sample(db, 'ffff000000000006', NOW - (SAMPLES_DAYS + 1) * DAY - i);
    for (let i = 0; i < 700; i++) put.ip(db, `old${i}`, ago(3));
    db.db.exec('COMMIT');
    const left = () => [rowsOf(db, 'SELECT count(*) AS n FROM crash_samples')[0].n, rowsOf(db, 'SELECT count(*) AS n FROM diag_ips')[0].n];
    assert.equal((await prune(env, NOW)).deleted.crash_samples, PRUNE_MAX);
    assert.deepEqual(left(), [700, 200]);
    await prune(env, NOW + DAY);
    assert.deepEqual(left(), [200, 0]);
    await prune(env, NOW + 2 * DAY);
    assert.deepEqual(left(), [0, 0]);
  });

  test('DIAG gets only DELETEs, in one batch, after the backup is done; without DIAG the cron says so and still backs up', async () => {
    const env = backupEnv();
    const calls = env.DIAG.calls;
    await cronAt(env, NOW);
    assert.equal(rowsOf(env.BACKUP, 'SELECT state FROM backup_runs')[0].state, 'ok');
    assert.equal(env.DIAG.calls - calls, 1);
    assert.equal(env.DIAG.asked.length, 5);
    for (const { sql } of env.DIAG.asked) assert.match(sql, DELETE_ONLY, sql);
    const lastBackup = Math.max(...[...env.DB.asked, ...env.BACKUP.asked].map((a) => a.at));
    assert.ok(Math.min(...env.DIAG.asked.map((a) => a.at)) > lastBackup, 'the prune after the backup');
    assert.throws(() => env.DIAG.prepare('UPDATE crash_groups SET note = 1'), /refused by the test's proxy/);

    const bare = backupEnv();
    delete bare.DIAG;
    const lines = await cronAt(bare, NOW);
    assert.ok(lines.includes('warn: wa-backup: no prune: the D1 binding DIAG is missing'), lines.join('\n'));
    assert.equal(rowsOf(bare.BACKUP, 'SELECT state FROM backup_runs')[0].state, 'ok');
  });

  test('../diag/README.txt RETENTION states these periods', () => {
    const readme = readFileSync(new URL('../../diag/README.txt', import.meta.url), 'utf8');
    const part = readme.slice(readme.indexOf('RETENTION ('), readme.indexOf('RUN LOCALLY'));
    assert.match(part, new RegExp(`at most ${PRUNE_MAX} rows per table a run`));
    assert.match(part, new RegExp(`samples ${SAMPLES_DAYS} days`));
    assert.match(part, new RegExp(`\\(crash_hits\\) ${HITS_DAYS} days`));
    assert.match(part, new RegExp(`a group\\s+${GROUPS_DAYS} days after it was last seen`));
    assert.match(part, /\(diag_ips\) from\s+before yesterday/);
    assert.match(part, new RegExp(`\\(diag_days\\) after ${DAYS_DAYS} days`));
  });
});
