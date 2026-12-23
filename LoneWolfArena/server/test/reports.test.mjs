// REPORT A PLAYER (README.txt REPORTS; src/reports.js; migration 0014_reports.sql): the tables and
// what they refuse; POST /v1/reports/send (its checks, the reporter's and the game's caps of the day,
// a report taken once, where the server saw both players, whether the report counts), GET
// /v1/reports (what a reporter reads of his reports) and the cron's upkeep of the reports.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import {
  REPORTS_CLOSE_D, REPORTS_KEEP_D, REPORTS_PER_DAY, REPORT_DAYS_KEEP, RESERVE_AGE_H, RESERVE_MATCHES, RESERVE_PART, SWEEP_ROWS, WINDOW_SEEN_SQL, capOf, sweepReports,
  weightOf,
} from '../src/reports.js';
import { rulesOf } from '../src/reportcheck.js';
import { istDate, istDay } from '../src/util.js';
import { D1Shim, MIGRATION_FILES, MIN, T0, clock, get, makeEnv, makeKeys, migrationSql, players, post, postOfMany, q, q1, sweep } from './helpers.mjs';
import { TEST_RULES, addMatch, veteran } from './report_helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const ID = (c) => c.repeat(32);
const schemaUpTo = (last) => {
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES.filter((x) => x <= last)) DB.db.exec(migrationSql(f));
  return DB.db.prepare("SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
};
// The lane's 0099 got the next free number at its merge: right after 0013 (test/migration_numbers.test.mjs
// checks the numbers as a whole: one file each, no gap).
const F14 = '0014_reports.sql';

test('migration 0014: four new tables and their indexes only; every earlier table and index exactly as it was', () => {
  assert.ok(MIGRATION_FILES.includes(F14), F14);
  assert.equal(MIGRATION_FILES[MIGRATION_FILES.indexOf(F14) - 1], '0013_match_seats.sql', 'it comes right after 0013');
  const before = schemaUpTo(MIGRATION_FILES[MIGRATION_FILES.indexOf(F14) - 1]);
  const after = schemaUpTo(F14);
  for (const o of before) assert.deepEqual(after.find((x) => x.name === o.name), o, o.name);
  const added = after.filter((o) => !before.some((x) => x.name === o.name)).map((o) => [o.type, o.name, o.tbl_name]);
  assert.deepEqual(added, [
    ['table', 'player_bans', 'player_bans'],
    ['index', 'player_bans_account', 'player_bans'],
    ['table', 'report_checks', 'report_checks'],
    ['index', 'report_checks_at', 'report_checks'],
    ['table', 'report_days', 'report_days'],
    ['table', 'reports', 'reports'],
    ['index', 'reports_reporter', 'reports'],
    ['index', 'reports_state', 'reports'],
    ['index', 'reports_target', 'reports'],
  ]);
  const migration = migrationSql(F14);
  assert.doesNotMatch(migration, /\b(ALTER|DROP|UPDATE|DELETE|INSERT)\b/i, 'it creates and changes nothing else');
  assert.doesNotMatch(migration, /\bBEGIN\b|\bCOMMIT\b/i, 'D1 runs the file as one batch');
});

test('migration 0014: what the tables refuse', () => {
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

// ------------------------------------------------------------ POST /v1/reports/send

const ROOM = 'q-0123456789abcdef01234567';
const send = (env, p, body, o) => post(env, p, '/v1/reports/send', body, o);
const mine = (env, p) => get(env, p, '/v1/reports');
const body = (target, o = {}) => ({ target: target.id, reason: 'cheat', ctx: 'match', ctx_id: ROOM, ...o });
const count = (env, sql = 'SELECT COUNT(*) AS n FROM reports', ...a) => q1(env, sql, ...a).n;
const dayRow = (env) => q(env, 'SELECT day, n FROM report_days');

// Every statement the server prepares from now on (one D1 query each, alone or in a batch).
function prepares(env) {
  const db = env.DB;
  const prepare = db.prepare.bind(db);
  const c = { n: 0 };
  db.prepare = (sql) => (c.n++, prepare(sql));
  return c;
}

test('send: the fields checked (400); yourself 409; 404 only for an id that has no account (a blocked one is reported)', async () => {
  const env = makeEnv();
  const [a, b, c] = await players(env, 3);
  const now = Date.now();
  for (const bad of [
    { target: 'x' }, { target: b.id.toUpperCase() }, { reason: 'spam' }, { reason: undefined }, { ctx: 'lobby' }, { ctx: undefined },
    { ctx_id: 'a b' }, { ctx_id: 'q-1_x' }, { ctx_id: 'x'.repeat(65) }, { ctx_id: 7 }, { ctx_t: -1 }, { ctx_t: 1.5 }, { ctx_t: '1' },
    { ctx_t: now - 31 * 24 * 60 * MIN }, { ctx_t: now + 61 * MIN }, { words: 'x'.repeat(201) }, { words: 'a‮b' }, { words: 5 },
    { lines: ['hi'] }, { ctx: 'chat', lines: 'hi' }, { ctx: 'chat', lines: ['1', '2', '3', '4', '5', '6'] }, { ctx: 'chat', lines: [''] },
    { ctx: 'chat', lines: ['x'.repeat(121)] }, { ctx: 'chat', lines: [7] },
  ]) {
    const r = await send(env, a, body(b, bad));
    assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(bad).slice(0, 80));
  }
  assert.equal((await send(env, a, '[]')).status, 400);
  const big = await send(env, a, body(b, { words: 'x'.repeat(9000) }));
  assert.deepEqual([big.status, big.body.err], [413, 'big']);
  assert.deepEqual((await send(env, a, body(a))).body.err, 'self');
  assert.equal((await send(env, a, body(a))).status, 409);
  const unknown = await send(env, a, body({ id: 'f'.repeat(32) }));
  assert.deepEqual([unknown.status, unknown.body.err], [404, 'player']);
  assert.equal(count(env), 0, 'nothing kept');
  assert.deepEqual(dayRow(env), [], 'and no slot of the day taken');
  // the most a report can carry, in any script; fields not named are ignored
  env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(c.id);
  const full = body(c, {
    ctx: 'chat', ctx_id: '', ctx_t: now - 60 * MIN, words: 'अ'.repeat(200), lines: Array(5).fill('\u{1F600}'.repeat(120)), extra: { x: 1 },
  });
  const r = await send(env, a, full);
  assert.deepEqual([r.status, r.body.again, typeof r.body.id], [200, false, 'number'], 'a blocked player is reported like any other');
  const row = q1(env, 'SELECT * FROM reports WHERE id = ?', r.body.id);
  assert.deepEqual(
    { ...row, op: row.op.length, lines: JSON.parse(row.lines).length },
    {
      id: r.body.id, reporter: a.id, target: c.id, reason: 'cheat', ctx: 'chat', ctx_id: '2026-12-17', ctx_t: now - 60 * MIN, seen: '',
      words: 'अ'.repeat(200), lines: 5, weight: 0, at: now, day: '2026-12-17', state: 'owner', why: 'off', decider: '', decided: 0,
      shown: 0, op: 32,
    },
  );
  // ctx_t 0 is now; lines may be empty with any ctx
  const z = await send(env, a, body(b, { ctx: 'history', ctx_id: '', ctx_t: 0, lines: [], words: '  spaces  ' }));
  assert.equal(z.status, 200);
  assert.deepEqual(q1(env, 'SELECT ctx_id, ctx_t, words, lines FROM reports WHERE id = ?', z.body.id), { ctx_id: '2026-12-17', ctx_t: Date.now(), words: 'spaces', lines: '' });
});

test('send: the same report again answers again: true and changes nothing; without a place id, one a day', async () => {
  const env = makeEnv();
  const [a, b] = await players(env, 2);
  const first = await send(env, a, body(b));
  assert.deepEqual([first.status, first.body.again], [200, false]);
  const before = q(env, 'SELECT * FROM reports');
  const days = dayRow(env);
  const again = await send(env, a, body(b, { reason: 'abuse_chat', words: 'other words' }));
  assert.deepEqual([again.status, again.body.again, again.body.id], [200, true, undefined]);
  assert.deepEqual(q(env, 'SELECT * FROM reports'), before, 'no row changed');
  assert.deepEqual(dayRow(env), days, 'no slot of the day taken');
  // the same twice at once: one is taken
  const both = await Promise.all([send(env, a, body(b, { ctx_id: 'q-1' })), send(env, a, body(b, { ctx_id: 'q-1' }))]);
  assert.deepEqual(both.map((r) => r.body.again).sort(), [false, true]);
  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM reports WHERE ctx_id = ?', 'q-1'), 1);
  // card, chat, history without an id: one report per reporter, player and place a day
  for (const ctx of ['card', 'chat', 'history', 'room']) {
    assert.equal((await send(env, a, body(b, { ctx, ctx_id: '' }))).body.again, false, ctx);
    assert.equal((await send(env, a, body(b, { ctx, ctx_id: '' }))).body.again, true, ctx);
  }
  clock.add(24 * 60 * MIN);
  assert.equal((await send(env, a, body(b, { ctx: 'card', ctx_id: '' }))).body.again, false, 'the next day');
  clock.set(T0);
});

test(`send: ${REPORTS_PER_DAY} reports a reporter an IST day; the next one 429 until 00:00 IST (18:30 UTC)`, async () => {
  const env = makeEnv();
  const [a, b, c] = await players(env, 3);
  for (let i = 0; i < REPORTS_PER_DAY; i++) assert.equal((await send(env, a, body(i % 2 ? b : c, { ctx_id: `q-${i}` }))).status, 200);
  const r = await send(env, a, body(b, { ctx_id: 'q-x' }));
  assert.deepEqual([r.status, r.body.err], [429, 'reports']);
  assert.equal((await send(env, a, body(b, { ctx_id: 'q-1' }))).body.again, true, 'a report taken before still answers again');
  assert.equal((await send(env, b, body(c))).status, 200, 'another reporter is not held');
  clock.set(Date.UTC(2026, 11, 17, 18, 29, 59, 999));
  assert.equal((await send(env, a, body(b, { ctx_id: 'q-x' }))).status, 429);
  clock.set(Date.UTC(2026, 11, 17, 18, 30));
  const next = await send(env, a, body(b, { ctx_id: 'q-x' }));
  assert.deepEqual([next.status, q1(env, 'SELECT day FROM reports WHERE id = ?', next.body.id).day], [200, '2026-12-18']);
  clock.set(T0);
});

test('send: day_max reports a day for the whole game, then 503 busy and no query at all in this isolate; 0 pauses reports', async () => {
  const env = makeEnv({ REPORT_RULES: JSON.stringify({ day_max: 2 }) });
  const ps = await players(env, 5);
  const [t] = ps;
  assert.equal((await send(env, ps[1], body(t))).status, 200);
  assert.equal((await send(env, ps[1], body(t))).body.again, true, 'a duplicate takes no slot');
  assert.equal((await send(env, ps[2], body(t))).status, 200);
  assert.deepEqual(dayRow(env), [{ day: 20804, n: 2 }], 'the counter: one per report taken');
  const c = prepares(env);
  const full = await send(env, ps[3], body(t));
  assert.deepEqual([full.status, full.body.err], [503, 'busy']);
  assert.ok(c.n > 0, 'the first refusal asked the counter');
  c.n = 0;
  const later = await send(env, ps[4], body(t));
  assert.deepEqual([later.status, later.body.err, c.n], [503, 'busy', 0], 'later ones send no query');
  assert.deepEqual([count(env), dayRow(env)], [2, [{ day: 20804, n: 2 }]]);
  clock.set(Date.UTC(2026, 11, 17, 18, 30));
  assert.equal((await send(env, ps[4], body(t))).status, 200, 'a new IST day');
  clock.set(T0);
  const paused = makeEnv({ REPORT_RULES: JSON.stringify({ day_max: 0 }) });
  const [x, y] = await players(paused, 2);
  const p = prepares(paused);
  const r = await send(paused, x, body(y));
  assert.deepEqual([r.status, r.body.err, p.n], [503, 'busy', 0]);
  const off = makeEnv({ REPORT_RULES: 'not json' });
  const [u, v] = await players(off, 2);
  assert.equal((await send(off, u, body(v))).status, 200, 'unreadable rules: the default cap');
});

test(`send: calls that overlap cannot pass the caps: ${REPORTS_PER_DAY} of 25 at once from one reporter, day_max of many at once; a refused one takes no slot`, async () => {
  // the caps are decided in the write itself: 25 sends of one reporter at once (each to its own
  // place) leave exactly REPORTS_PER_DAY reports and as many slots of the day
  const env = makeEnv();
  const [a, b] = await players(env, 2);
  const all = await Promise.all(Array.from({ length: 25 }, (_, i) => postOfMany(env, a, '/v1/reports/send', body(b, { ctx_id: `q-par${i}` }))));
  const statuses = all.map((r) => (r.status === 200 ? 200 : `${r.status} ${r.body.err}`));
  assert.deepEqual(statuses.filter((x) => x === 200).length, REPORTS_PER_DAY, JSON.stringify(statuses));
  assert.deepEqual(statuses.filter((x) => x !== 200), Array(25 - REPORTS_PER_DAY).fill('429 reports'));
  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM reports WHERE reporter = ?', a.id), REPORTS_PER_DAY);
  assert.deepEqual(dayRow(env), [{ day: 20804, n: REPORTS_PER_DAY }], 'a slot of the day for each report taken, none for a refused one');
  // the game's cap: 12 reporters at once against day_max 5
  const busy = makeEnv({ REPORT_RULES: JSON.stringify({ day_max: 5 }) });
  const ps = await players(busy, 13);
  const [t] = ps;
  for (const p of ps.slice(1)) veteran(busy, p); // the whole cap (the reserve: the next test)
  const at = await Promise.all(ps.slice(1).map((p) => send(busy, p, body(t))));
  assert.deepEqual(at.map((r) => r.status).sort(), [...Array(5).fill(200), ...Array(7).fill(503)]);
  assert.ok(at.filter((r) => r.status === 503).every((r) => r.body.err === 'busy'));
  assert.deepEqual([count(busy), dayRow(busy)], [5, [{ day: 20804, n: 5 }]]);
  // the same report twice at once: one is taken, and it takes one slot
  const twice = makeEnv();
  const [x, y] = await players(twice, 2);
  const both = await Promise.all([send(twice, x, body(y)), send(twice, x, body(y))]);
  assert.deepEqual(both.map((r) => [r.status, r.body.again]).sort(), [[200, false], [200, true]]);
  assert.deepEqual(dayRow(twice), [{ day: 20804, n: 1 }]);
});

test(`send: the last ${RESERVE_PART * 100} % of the day's cap is kept for reporters who played (${RESERVE_AGE_H} h old, ${RESERVE_MATCHES} refereed match; with REPORT_RULES its bar)`, async () => {
  const env = makeEnv({ REPORT_RULES: JSON.stringify({ day_max: 10 }) });
  const ps = await players(env, 7);
  const [t, n1, n2, young, few, v1, v2] = ps;
  veteran(env, v1, RESERVE_MATCHES, 1);
  veteran(env, v2, 5, 3);
  // just under the bar: an hour too young (with matches), or old enough without a refereed match
  veteran(env, young, 3, 0);
  env.DB.db.prepare('UPDATE accounts SET created = ? WHERE id = ?').run(Date.now() - RESERVE_AGE_H * 60 * MIN + 60 * MIN, young.id);
  env.DB.db.prepare('UPDATE accounts SET created = ? WHERE id = ?').run(Date.now() - 3 * RESERVE_AGE_H * 60 * MIN, few.id);
  // new accounts fill their 8 (10 less the reserve of 2), then get 503 "busy"...
  for (let i = 0; i < 8; i++) assert.equal((await send(env, i % 2 ? n1 : n2, body(t, { ctx_id: `q-new${i}` }))).status, 200, `new ${i}`);
  for (const p of [n1, young, few]) {
    const r = await send(env, p, body(t, { ctx_id: `q-late-${p.name}` }));
    assert.deepEqual([r.status, r.body.err], [503, 'busy'], p.name);
  }
  assert.deepEqual(dayRow(env), [{ day: 20804, n: 8 }], 'a refused report takes no slot');
  // ...while reporters who played still get in, up to the whole cap
  assert.equal((await send(env, v1, body(t, { ctx_id: 'q-v1' }))).status, 200);
  assert.equal((await send(env, v2, body(t, { ctx_id: 'q-v2' }))).status, 200);
  const c = prepares(env);
  const full = await send(env, v1, body(t, { ctx_id: 'q-v1b' }));
  assert.deepEqual([full.status, full.body.err, dayRow(env)], [503, 'busy', [{ day: 20804, n: 10 }]]);
  assert.ok(c.n > 0);
  c.n = 0;
  assert.deepEqual([(await send(env, n1, body(t, { ctx_id: 'q-x' }))).status, c.n], [503, 0], 'the whole cap reached: no query at all');
  // at once: 10 new reporters and 2 who played against day_max 10 (8 for the new): the 2 always get in
  const race = makeEnv({ REPORT_RULES: JSON.stringify({ day_max: 10 }) });
  const rs = await players(race, 13);
  for (const p of rs.slice(11)) veteran(race, p);
  const got = await Promise.all(rs.slice(1).map((p) => send(race, p, body(rs[0]))));
  assert.deepEqual(got.slice(10).map((r) => r.status), [200, 200], 'the reserve held for the two who played');
  assert.deepEqual(got.slice(0, 10).map((r) => r.status).sort(), [...Array(8).fill(200), 503, 503]);
  assert.deepEqual(dayRow(race), [{ day: 20804, n: 10 }]);
});

test('capOf: the reserve\'s bar is REPORT_RULES\' min_age_h and min_matches when they are on; a cap too small to split keeps no reserve', () => {
  const now = Date.now();
  const H = 60 * MIN;
  const off = rulesOf(undefined);
  const on = rulesOf(JSON.stringify({ ...TEST_RULES, day_max: 100 }));
  const x = (ageH, matches) => ({ created: now - ageH * H, matches });
  assert.equal(capOf(off, x(RESERVE_AGE_H, RESERVE_MATCHES), now), 500);
  assert.equal(capOf(off, x(RESERVE_AGE_H - 0.01, 9), now), 400);
  assert.equal(capOf(off, x(99, RESERVE_MATCHES - 1), now), 400);
  assert.equal(capOf(off, { created: null, matches: 9 }, now), 400, 'no account row: the new reporters\' share');
  assert.equal(capOf(on, x(TEST_RULES.min_age_h, TEST_RULES.min_matches), now), 100);
  assert.equal(capOf(on, x(TEST_RULES.min_age_h, TEST_RULES.min_matches - 1), now), 80);
  assert.equal(capOf(rulesOf(JSON.stringify({ day_max: 4 })), x(0, 0), now), 4, '4 x 0.2 is under one report: no reserve');
  assert.equal(capOf(rulesOf(JSON.stringify({ day_max: 0 })), x(99, 9), now), 0);
});

test('send: without REPORT_RULES every report waits for the owner; nothing else is written', async () => {
  const env = makeEnv();
  const [a, b, c] = await players(env, 3);
  for (const [i, reason] of ['cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other'].entries()) {
    assert.equal((await send(env, i % 2 ? a : c, body(b, { reason, ctx_id: `q-${i}` }))).status, 200);
  }
  assert.deepEqual(q(env, 'SELECT reason, state, why, weight, decider, decided, shown FROM reports ORDER BY id').map((x) => [x.reason, x.state, x.why, x.weight, x.decider, x.decided, x.shown]), [
    ['cheat', 'owner', 'off', 0, '', 0, 0], ['abuse_chat', 'owner', 'kind', 0, '', 0, 0], ['abuse_voice', 'owner', 'kind', 0, '', 0, 0],
    ['name', 'owner', 'kind', 0, '', 0, 0], ['leaving', 'owner', 'off', 0, '', 0, 0], ['other', 'owner', 'kind', 0, '', 0, 0],
  ]);
  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM match_actions'), 0);
  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM report_checks'), 0);
  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM player_bans'), 0);
});

test('send: a plain report writes at most 8 rows', async () => {
  const env = makeEnv();
  const [a, b] = await players(env, 2);
  const proto = Object.getPrototypeOf(env.DB.prepare('SELECT 1'));
  const execute = proto.execute;
  const changed = [];
  proto.execute = function () {
    const r = execute.call(this);
    if (/^\s*(INSERT|UPDATE|DELETE)\b[\s\S]*\b(reports|report_days)\b/i.test(this.sql)) changed.push(r.meta.changes);
    return r;
  };
  try {
    await send(env, a, body(b));
    const first = changed.splice(0);
    await send(env, a, body(b, { ctx_id: 'q-2' }));
    const second = changed.splice(0);
    // The first report of the day, in the batch's order: report_days INSERT 1 (day is the INTEGER
    // PRIMARY KEY: no index of its own), reports INSERT 1, report_days UPDATE 1 (gated on the
    // report's row). Rows written as D1 counts them: report_days 2, and
    // the report's row 1 + its indexes reports_target, reports_reporter, reports_state and the
    // UNIQUE's 4 + sqlite_sequence 1 (AUTOINCREMENT) = 6: 8 in all. Later reports of the day: 7.
    assert.deepEqual(first, [1, 1, 1]);
    assert.deepEqual(second, [0, 1, 1]);
  } finally {
    proto.execute = execute;
  }
});

// ------------------------------------------------------------ GET /v1/reports

test('MY REPORTS: every state as the reporter reads it, the newest first, 20 at most of 30 days; nothing about who else reported', async () => {
  const env = makeEnv();
  const [a, b, c] = await players(env, 3);
  for (let i = 0; i < 7; i++) assert.equal((await send(env, a, body(i % 2 ? b : c, { ctx_id: `q-${i}` }))).status, 200);
  assert.equal((await send(env, c, body(b))).status, 200);
  const now = Date.now();
  const set = (ctx_id, state, shown) => env.DB.db.prepare('UPDATE reports SET state = ?, shown = ? WHERE ctx_id = ? AND reporter = ?').run(state, shown, ctx_id, a.id);
  set('q-0', 'open', 0);
  set('q-1', 'owner', 0);
  set('q-2', 'action', now);
  set('q-3', 'action', now + 1);
  set('q-4', 'clear', now - 1);
  set('q-5', 'clear', now + 1);
  set('q-6', 'closed', now + 1);
  const r = await mine(env, a);
  assert.equal(r.status, 200);
  assert.deepEqual(r.body.reports.map((x) => [x.name, x.reason, x.state]), [
    ['P3', 'cheat', 'closed'], ['P2', 'cheat', 'received'], ['P3', 'cheat', 'no_violation'], ['P2', 'cheat', 'received'], ['P3', 'cheat', 'action'],
    ['P2', 'cheat', 'received'], ['P3', 'cheat', 'received'],
  ]);
  assert.deepEqual(Object.keys(r.body.reports[0]).sort(), ['at', 'id', 'name', 'reason', 'state'], 'nothing else of a report');
  assert.deepEqual((await mine(env, b)).body.reports, [], 'the reported player reads nothing of the reports about him');
  assert.equal((await mine(env, c)).body.reports.length, 1, 'and another reporter only his own');
  // the target's account deleted: no name
  env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(b.id);
  assert.deepEqual((await mine(env, a)).body.reports.filter((x) => x.name === '').map((x) => x.state), ['received', 'received', 'received']);
  // 30 days, at most 20
  env.DB.db.prepare("UPDATE reports SET day = '2026-11-16' WHERE ctx_id = 'q-0'").run();
  env.DB.db.prepare("UPDATE reports SET day = '2026-11-17' WHERE ctx_id = 'q-1'").run();
  assert.deepEqual((await mine(env, a)).body.reports.map((x) => x.id).includes(q1(env, "SELECT id FROM reports WHERE ctx_id = 'q-0'").id), false);
  assert.equal((await mine(env, a)).body.reports.length, 6, 'the IST day 30 days back is in, the one before it out');
  for (let i = 0; i < 25; i++) {
    env.DB.db
      .prepare("INSERT INTO reports (reporter, target, reason, ctx, ctx_id, at, day, state) VALUES (?, ?, 'name', 'card', ?, ?, '2026-12-01', 'owner')")
      .run(a.id, c.id, `old-${i}`, now - 16 * 24 * 60 * MIN);
  }
  const twenty = (await mine(env, a)).body.reports;
  assert.equal(twenty.length, 20);
  assert.deepEqual(twenty.map((x) => x.reason), [...Array(5).fill('cheat'), ...Array(15).fill('name')], 'today first; the day 30 days back is past the 20');
});

// ------------------------------------------------------------ co-presence and weight

const HOUR = 60 * MIN;
const RULES = JSON.stringify(TEST_RULES);
const seenOfReport = (env, id) => q1(env, 'SELECT seen, weight FROM reports WHERE id = ?', id);

test('co-presence: the match the report names, a paid challenge\'s room, else the newest match of both around ctx_t', async () => {
  const env = makeEnv();
  const [a, b, c] = await players(env, 3);
  const now = Date.now();
  const PAID = 't-0123456789abcdef-00112233aabbccdd';
  addMatch(env, 'q-both', [[a], [b]], now - 10 * MIN);
  addMatch(env, 'q-not-b', [[a], [c]], now - 5 * MIN);
  env.DB.db.prepare("INSERT INTO match_paid (tid, room, host, at) VALUES ('0123456789abcdef', ?, 'cf', 0)").run(PAID);
  addMatch(env, PAID, [[b], [a]], now - 2 * HOUR);
  addMatch(env, 'q-early', [[c], [b]], now - 2 * HOUR);
  const seenFor = async (p, t, o) => {
    const r = await send(env, p, body(t, { reason: 'name', ...o }));
    assert.equal(r.status, 200, JSON.stringify(r.body));
    return seenOfReport(env, r.body.id).seen;
  };
  assert.equal(await seenFor(a, b, { ctx: 'match', ctx_id: 'q-both' }), 'q-both');
  assert.equal(await seenFor(a, b, { ctx: 'match', ctx_id: 'q-not-b' }), '', 'b was not in that match');
  assert.equal(await seenFor(a, b, { ctx: 'match', ctx_id: 'q-none' }), '', 'no such match: no search around it');
  assert.equal(await seenFor(a, b, { ctx: 'room', ctx_id: '0123456789abcdef' }), PAID);
  assert.equal(await seenFor(a, b, { ctx: 'card', ctx_id: '' }), 'q-both', 'the newest match of both in the window');
  assert.equal(await seenFor(a, b, { ctx: 'history', ctx_id: 'h1', ctx_t: now - 70 * MIN }), 'q-both', 'ended 1 h after ctx_t: in');
  assert.equal(await seenFor(a, b, { ctx: 'history', ctx_id: 'h2', ctx_t: now - 70 * MIN - 1 }), PAID, '1 h + 1 ms after: out');
  assert.equal(await seenFor(c, b, { ctx: 'chat', ctx_id: 'c1', ctx_t: now + HOUR }), 'q-early', 'ended 3 h before ctx_t: in');
  env.DB.db.prepare("UPDATE match_results SET at = at - 1 WHERE room = 'q-early'").run();
  assert.equal(await seenFor(c, b, { ctx: 'chat', ctx_id: 'c2', ctx_t: now + HOUR }), '', '3 h + 1 ms before: out');
  assert.equal(await seenFor(c, a, { ctx: 'card', ctx_id: '' }), 'q-not-b');
});

test('co-presence: the 200 newest rows of the window at most; a broken row without both ids is never parsed, one with them fails closed', async () => {
  const env = makeEnv();
  const [a, b, c] = await players(env, 3);
  const now = Date.now();
  addMatch(env, 'q-old', [[a], [b]], now - 2 * HOUR);
  for (let i = 0; i < 199; i++) addMatch(env, `q-f${i}`, [[c], ['e'.repeat(32)]], now - HOUR + i);
  addMatch(env, 'q-broken', [], now - 30 * MIN, { raw: '{"players": [ not json' });
  const r = await send(env, a, body(b, { ctx: 'card', ctx_id: '' }));
  assert.equal(seenOfReport(env, r.body.id).seen, '', 'q-old is the 201st newest of the window');
  env.DB.db.prepare("DELETE FROM match_results WHERE room = 'q-f0'").run();
  const r2 = await send(env, a, body(b, { ctx: 'chat', ctx_id: '' }));
  assert.equal(seenOfReport(env, r2.body.id).seen, 'q-old', 'the 200th: found, past the broken row that holds neither id');
  addMatch(env, 'q-broken2', [], now - 20 * MIN, { raw: `{"players": [{"account": "${a.id}"}, {"account": "${b.id}"} oops` });
  const logged = [];
  const error = console.error;
  console.error = (...x) => logged.push(x.join(' '));
  try {
    const r3 = await send(env, a, body(b, { ctx: 'history', ctx_id: '' }));
    assert.deepEqual([r3.status, seenOfReport(env, r3.body.id).seen], [200, ''], 'a broken row with both ids: not seen (fails closed)');
  } finally {
    console.error = error;
  }
  assert.match(logged.join('\n'), /co-presence check failed: malformed JSON/);
  const plan = q(env, `EXPLAIN QUERY PLAN ${WINDOW_SEEN_SQL}`, a.id, b.id, 0, now, 200).map((x) => x.detail);
  assert.ok(plan.some((d) => /match_results USING INDEX match_results_at/.test(d)), plan.join(' | '));
  assert.ok(!plan.some((d) => /SCAN match_results\b/.test(d)), plan.join(' | '));
});

test('weight: 1 only with rules on, seen, an old enough account with enough matches, no ban, a good record', async () => {
  const env = makeEnv({ REPORT_RULES: RULES });
  const ps = await players(env, 8);
  const [t, ok1, young, few, banned, owned, bad, fine] = ps;
  for (const p of [ok1, few, banned, owned, bad, fine]) veteran(env, p, p === few ? 1 : 5);
  env.DB.db.prepare('UPDATE accounts SET created = ? WHERE id = ?').run(Date.now() - 59 * MIN, young.id);
  env.DB.db.prepare('INSERT INTO match_trust (account, matches) VALUES (?, 5)').run(young.id);
  const nowS = Math.floor(Date.now() / 1000);
  env.DB.db.prepare("INSERT INTO match_actions (report, account, at, reason, level, until) VALUES ('x:1', ?, 0, 'FLOOD', 1, ?)").run(banned.id, nowS + 60);
  env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, 0, 0, 'name', 'owner', 'op-1')").run(owned.id);
  // a record: 4 clears by the owner (rep (0 + 2) / (0 + 4 + 2 + 3) < 0.25); fine: 9 automatic clears and 3 by the owner (2 / 8: enough)
  const decided = (p, n, decider) => {
    for (let i = 0; i < n; i++) {
      env.DB.db
        .prepare("INSERT INTO reports (reporter, target, reason, ctx, ctx_id, at, day, state, decider) VALUES (?, ?, 'cheat', 'card', ?, 0, '2026-12-01', 'clear', ?)")
        .run(p.id, t.id, `${decider}-${i}`, decider);
    }
  };
  decided(bad, 4, 'owner');
  decided(fine, 9, 'auto');
  decided(fine, 3, 'owner');
  for (const p of ps.slice(1)) addMatch(env, `q-${p.name}`, [[p], [t]], Date.now() - MIN);
  const weights = {};
  for (const p of ps.slice(1)) {
    const r = await send(env, p, body(t, { ctx_id: `q-${p.name}` }));
    weights[p.name] = seenOfReport(env, r.body.id).weight;
  }
  assert.deepEqual(weights, { P2: 1, P3: 0, P4: 0, P5: 0, P6: 0, P7: 0, P8: 1 });
  const unseen = await send(env, ok1, body(t, { ctx_id: 'q-elsewhere' }));
  assert.deepEqual(seenOfReport(env, unseen.body.id), { seen: '', weight: 0 }, 'not seen: weight 0');
  env.DB.db.prepare('UPDATE player_bans SET lifted = 1').run();
  const lifted = await send(env, owned, body(t, { ctx_id: `q-${owned.name}`, ctx: 'history' }));
  assert.equal(seenOfReport(env, lifted.body.id).weight, 1, 'a lifted ban holds nothing');
  // without rules: the same report weighs nothing (seen is kept for the owner)
  const off = makeEnv();
  const [x, y] = await players(off, 2);
  veteran(off, x);
  addMatch(off, 'q-xy', [[x], [y]], Date.now() - MIN);
  const r = await send(off, x, body(y, { ctx_id: 'q-xy' }));
  assert.deepEqual(seenOfReport(off, r.body.id), { seen: 'q-xy', weight: 0 });
});

test('send: a weight read that fails weighs nothing (the report waits for the owner) and is logged once', async (t) => {
  const env = makeEnv({ REPORT_RULES: RULES });
  const [a, b] = await players(env, 2);
  veteran(env, a);
  addMatch(env, 'q-ab', [[a], [b]], Date.now() - MIN);
  const errors = t.mock.method(console, 'error', () => {});
  const prepare = env.DB.prepare.bind(env.DB);
  env.DB.prepare = (sql) => {
    if (sql.includes('AS owner_ban') && sql.includes('AS created')) throw new Error('D1_ERROR: weight down');
    return prepare(sql);
  };
  const r = await send(env, a, body(b, { ctx_id: 'q-ab' }));
  env.DB.prepare = prepare;
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.deepEqual(q1(env, 'SELECT seen, weight, state, why FROM reports WHERE id = ?', r.body.id), { seen: 'q-ab', weight: 0, state: 'owner', why: 'weight' });
  assert.deepEqual(errors.mock.calls.map((c) => c.arguments), [['wa-api: reports: the weight read failed:', 'D1_ERROR: weight down']]);
  assert.deepEqual(dayRow(env), [{ day: 20804, n: 1 }]);
});

test('weightOf: the record counts only from 3 decided reports', () => {
  const rules = rulesOf(JSON.stringify({ ...TEST_RULES, rep_prior: [0, 1], rep_min: 0.9, min_age_h: 0, min_matches: 0 }));
  const x = (a, c) => ({ created: 0, matches: 0, auto_ban: 0, owner_ban: 0, a, c });
  assert.equal(weightOf(rules, 'q-1', x(0, 2), 1), 1, '2 decided: the record does not count yet');
  assert.equal(weightOf(rules, 'q-1', x(0, 3), 1), 0);
  assert.equal(weightOf(rules, 'q-1', x(9, 0), 1), 1, '9 / 10');
  assert.equal(weightOf(rules, 'q-1', x(8, 0), 1), 0, '8 / 9 is under 0.9');
  assert.equal(weightOf(rules, '', x(9, 0), 1), 0, 'not seen');
  assert.equal(weightOf(rulesOf(undefined), 'q-1', x(9, 0), 1), 0, 'rules off');
  assert.equal(weightOf(rules, 'q-1', { ...x(9, 0), created: null }, 1), 0, 'no account row');
});

// ------------------------------------------------------------ the cron's upkeep

const DAY = 24 * HOUR;

// n reports of a about b at `at` in `state`, each with its own place id
function oldReports(env, a, b, n, state, at, tag) {
  const st = env.DB.db.prepare("INSERT INTO reports (reporter, target, reason, ctx, ctx_id, at, day, state) VALUES (?, ?, 'cheat', 'match', ?, ?, ?, ?)");
  for (let i = 0; i < n; i++) st.run(a.id, b.id, `${tag}-${i}`, at, istDate(at), state);
}
const states = (env, tag) => q(env, 'SELECT state, decider, decided, shown FROM reports WHERE ctx_id LIKE ? ORDER BY id', `${tag}-%`);

test(`sweepReports: deletes at ${REPORTS_KEEP_D} days, closes at ${REPORTS_CLOSE_D}, day counters at ${REPORT_DAYS_KEEP}; ${SWEEP_ROWS} rows a statement and run at most, through indexes; bans kept`, async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a, b] = await players(env, 2);
  const now = Date.now();
  const old = now - REPORTS_KEEP_D * DAY;
  const late = now - REPORTS_CLOSE_D * DAY;
  for (const state of ['action', 'clear', 'closed']) oldReports(env, a, b, 35, state, old - 1, `old-${state}`);
  oldReports(env, a, b, 1, 'action', old, 'old-edge');
  oldReports(env, a, b, 130, 'owner', late - DAY, 'late');
  oldReports(env, a, b, 1, 'open', late - 1, 'late-open');
  oldReports(env, a, b, 1, 'owner', late, 'late-edge');
  oldReports(env, a, b, 1, 'action', late - DAY, 'late-action');
  oldReports(env, a, b, 1, 'clear', late - DAY, 'late-clear');
  const check = env.DB.db.prepare("INSERT INTO report_checks (target, at, verdict) VALUES (?, ?, 'nodata')");
  for (let i = 0; i < 103; i++) check.run(`old-${i}`, old - 1);
  check.run('edge', old);
  const counter = env.DB.db.prepare('INSERT INTO report_days (day, n) VALUES (?, 1)');
  for (let d = 0; d < 10; d++) counter.run(istDay(now) - d);
  env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op, lifted) VALUES (?, ?, 0, 'cheat', 'owner', 'op-1', 1)").run(b.id, now - 400 * DAY);

  const batch = env.DB.batch.bind(env.DB);
  const ran = [];
  env.DB.batch = (list) => (ran.push(...list), batch(list));
  assert.deepEqual(await sweepReports(env, now), { deleted: 100, closed: 100, checks: 100, days: 2 });
  assert.deepEqual(await sweepReports(env, now), { deleted: 5, closed: 31, checks: 3, days: 0 });
  assert.deepEqual(await sweepReports(env, now), { deleted: 0, closed: 0, checks: 0, days: 0 });
  env.DB.batch = batch;

  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM reports WHERE at < ?', old), 0, 'every state is deleted at 90 days');
  assert.deepEqual(states(env, 'old-edge'), [{ state: 'action', decider: '', decided: 0, shown: 0 }], 'one 90 days old to the ms is kept');
  assert.equal(count(env, "SELECT COUNT(*) AS n FROM reports WHERE ctx_id LIKE 'late-%' AND state = 'closed' AND decided = ? AND shown = ? AND decider = ''", now, now), 131);
  assert.deepEqual(states(env, 'late-open'), [{ state: 'closed', decider: '', decided: now, shown: now }]);
  assert.deepEqual(states(env, 'late-edge').map((x) => x.state), ['owner'], 'one 30 days old to the ms still waits');
  assert.deepEqual([...states(env, 'late-action'), ...states(env, 'late-clear')].map((x) => x.state), ['action', 'clear'], 'a decided report stays as it is');
  assert.deepEqual(q(env, 'SELECT target FROM report_checks'), [{ target: 'edge' }]);
  assert.deepEqual(q(env, 'SELECT day FROM report_days ORDER BY day').map((x) => x.day), Array.from({ length: 8 }, (_, i) => istDay(now) - 7 + i));
  assert.equal(count(env, 'SELECT COUNT(*) AS n FROM player_bans'), 1, 'the owner\'s bans are kept');

  // each statement reads through an index, never the whole table
  assert.equal(ran.length, 12);
  for (const st of ran.slice(0, 4)) {
    const plan = q(env, `EXPLAIN QUERY PLAN ${st.sql}`, ...st.params).map((x) => x.detail);
    assert.ok(plan.every((d) => !/^SCAN (reports|report_checks|report_days)\b/.test(d)), `${st.sql}\n${plan.join(' | ')}`);
    assert.ok(plan.some((d) => /USING (COVERING )?INDEX (reports_state|report_checks_at)|USING INTEGER PRIMARY KEY/.test(d)), `${st.sql}\n${plan.join(' | ')}`);
  }
  clock.set(T0);
});

test('the cron: the reports\' upkeep runs once an hour (the run of minute 0 to 4), on its own, and logs only what it changed', async (t) => {
  clock.set(T0);
  const env = makeEnv();
  const [a, b] = await players(env, 2);
  const logs = t.mock.method(console, 'log', () => {});
  const errors = t.mock.method(console, 'error', () => {});
  const upkeep = () => logs.mock.calls.map((c) => c.arguments[0]).filter((l) => /^wa-api sweep: reports /.test(l));
  oldReports(env, a, b, 2, 'owner', Date.now() - REPORTS_CLOSE_D * DAY - MIN, 'w1');
  await sweep(env);
  assert.deepEqual(states(env, 'w1').map((x) => x.state), ['closed', 'closed']);
  assert.deepEqual(upkeep(), ['wa-api sweep: reports 0 deleted, 2 closed; 0 checks and 0 day counters deleted']);
  await sweep(env);
  assert.equal(upkeep().length, 1, 'nothing changed: nothing logged');
  // 06:05 to 06:55: the other runs of the hour leave the reports alone
  oldReports(env, a, b, 1, 'owner', Date.now() - REPORTS_CLOSE_D * DAY - MIN, 'w2');
  for (let m = 5; m < 60; m += 5) {
    clock.set(T0 + m * MIN);
    await sweep(env);
  }
  assert.deepEqual(states(env, 'w2').map((x) => x.state), ['owner']);
  clock.set(T0 + 64 * MIN);
  await sweep(env);
  assert.deepEqual(states(env, 'w2').map((x) => x.state), ['closed'], '07:04: the next hour\'s run');
  assert.deepEqual(errors.mock.calls, []);
  // a failure is logged and is the reports part's own
  oldReports(env, a, b, 1, 'owner', Date.now() - REPORTS_CLOSE_D * DAY - MIN, 'w3');
  const prepare = env.DB.prepare.bind(env.DB);
  env.DB.prepare = (sql) => {
    if (sql.includes('DELETE FROM reports')) throw new Error('D1_ERROR: reports down');
    return prepare(sql);
  };
  clock.set(T0 + 2 * HOUR);
  await sweep(env);
  env.DB.prepare = prepare;
  assert.deepEqual(errors.mock.calls.map((c) => c.arguments), [['wa-api sweep: the reports part failed:', 'D1_ERROR: reports down']]);
  assert.deepEqual(states(env, 'w3').map((x) => x.state), ['owner'], 'nothing half done');
  clock.set(T0);
});
