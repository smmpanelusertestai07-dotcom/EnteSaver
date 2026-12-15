// REPORT A PLAYER (README.txt REPORTS; migration 0099_reports.sql): the tables and what they refuse.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { D1Shim, MIGRATION_FILES, migrationSql } from './helpers.mjs';

const ID = (c) => c.repeat(32);
const schemaUpTo = (last) => {
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES.filter((x) => x <= last)) DB.db.exec(migrationSql(f));
  return DB.db.prepare("SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
};
const F99 = MIGRATION_FILES.find((f) => f.startsWith('0099'));

test('migration 0099: four new tables and their indexes only; every earlier table and index exactly as it was', () => {
  assert.equal(F99, '0099_reports.sql');
  assert.equal(MIGRATION_FILES.at(-1), F99, 'it sorts last');
  const before = schemaUpTo(MIGRATION_FILES[MIGRATION_FILES.indexOf(F99) - 1]);
  const after = schemaUpTo(F99);
  for (const o of before) assert.deepEqual(after.find((x) => x.name === o.name), o, o.name);
  const added = after.filter((o) => !before.some((x) => x.name === o.name)).map((o) => [o.type, o.name, o.tbl_name]);
  assert.deepEqual(added, [
    ['table', 'player_bans', 'player_bans'],
    ['index', 'player_bans_account', 'player_bans'],
    ['table', 'report_checks', 'report_checks'],
    ['table', 'report_days', 'report_days'],
    ['table', 'reports', 'reports'],
    ['index', 'reports_reporter', 'reports'],
    ['index', 'reports_state', 'reports'],
    ['index', 'reports_target', 'reports'],
  ]);
  const migration = migrationSql(F99);
  assert.doesNotMatch(migration, /\b(ALTER|DROP|UPDATE|DELETE|INSERT)\b/i, 'it creates and changes nothing else');
  assert.doesNotMatch(migration, /\bBEGIN\b|\bCOMMIT\b/i, 'D1 runs the file as one batch');
});

test('migration 0099: what the tables refuse', () => {
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES) DB.db.exec(migrationSql(f));
  const report = (o = {}) =>
    DB.db
      .prepare(`INSERT INTO reports (reporter, target, reason, ctx, ctx_id, weight, at, day, state)
        VALUES (?, ?, ?, ?, ?, ?, 1, '2026-12-17', ?) RETURNING id`)
      .get(o.reporter ?? ID('a'), o.target ?? ID('b'), o.reason ?? 'cheat', o.ctx ?? 'match', o.ctx_id ?? 'q-1', o.weight ?? 0, o.state ?? 'open');
  assert.equal(report().id, 1);
  const row = DB.db.prepare('SELECT * FROM reports').get();
  assert.deepEqual(
    { ...row },
    {
      id: 1, reporter: ID('a'), target: ID('b'), reason: 'cheat', ctx: 'match', ctx_id: 'q-1', ctx_t: 0, seen: '', words: '', lines: '', weight: 0,
      at: 1, day: '2026-12-17', state: 'open', why: '', decider: '', decided: 0, shown: 0, op: '',
    },
    'the defaults',
  );
  assert.throws(() => report(), /UNIQUE/, 'the same reporter, target, place and id: once');
  for (const [reason, ctx] of [['cheat', 'room'], ['abuse_chat', 'chat'], ['abuse_voice', 'card'], ['name', 'history'], ['leaving', 'match'], ['other', 'match']]) {
    assert.ok(report({ reason, ctx, ctx_id: `${reason}-${ctx}` }).id > 1, `${reason} from ${ctx}`);
  }
  for (const [o, what] of [
    [{ reason: 'spam', ctx_id: 'x1' }, 'reason'], [{ ctx: 'lobby', ctx_id: 'x2' }, 'ctx'], [{ weight: 2, ctx_id: 'x3' }, 'weight'],
    [{ state: 'done', ctx_id: 'x4' }, 'state'],
  ]) assert.throws(() => report(o), /CHECK/, what);
  for (const state of ['owner', 'action', 'clear', 'closed']) assert.ok(report({ state, ctx_id: `s-${state}` }).id > 1, state);

  const check = DB.db.prepare("INSERT INTO report_checks (target, at, verdict) VALUES (?, 1, ?)");
  for (const [i, v] of ['ban', 'clear', 'unsure', 'nodata'].entries()) check.run(ID(String(i)), v);
  assert.throws(() => check.run(ID('9'), 'maybe'), /CHECK/);
  assert.throws(() => check.run(ID('0'), 'ban'), /UNIQUE|PRIMARY/, 'one row per reported player');
  assert.equal(DB.db.prepare('SELECT detail FROM report_checks LIMIT 1').get().detail, '{}');

  const day = DB.db.prepare('INSERT INTO report_days (day, n) VALUES (?, ?)');
  day.run(20804, 0);
  assert.throws(() => day.run(20804, 0), /UNIQUE|PRIMARY/);
  assert.throws(() => day.run(20805, -1), /CHECK/);

  const ban = DB.db.prepare(`INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, 1, 0, ?, 'owner', ?)`);
  for (const reason of ['cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other']) ban.run(ID('c'), reason, `op-${reason}`);
  assert.throws(() => ban.run(ID('c'), 'spam', 'op-x'), /CHECK/);
  assert.throws(() => ban.run(ID('d'), 'cheat', 'op-cheat'), /UNIQUE/, 'an admin change sent twice bans once');
  assert.deepEqual(
    { ...DB.db.prepare("SELECT note, lifted, lifted_at, lifted_by FROM player_bans WHERE op = 'op-name'").get() },
    { note: '', lifted: 0, lifted_at: 0, lifted_by: '' },
  );
  assert.throws(() => DB.db.prepare('UPDATE player_bans SET lifted = 2').run(), /CHECK/);
});
