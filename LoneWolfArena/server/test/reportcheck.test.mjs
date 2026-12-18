// REPORT A PLAYER's automatic part (src/reportcheck.js, src/reports.js decide): the REPORT_RULES
// secret as the server reads it, the pooled check of a reported player's refereed matches and its
// verdict, and what the server does by itself with it: the automatic ban (the AIM ladder, the
// breaker, never while a ban holds, in a paid room or on evidence that already banned), the
// automatic clear, QUITTING, shadow, the reveal delay. The numbers here are the tests' own, none of
// them the live ones (README.txt REPORTS).
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { FLAG, acRulesOf } from '../match/src/core/anticheat.js';
import { PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { DAY_MAX, POOL_SQL, matchesOf, parseRules, poolOf, rulesOf, verdictOf } from '../src/reportcheck.js';
import { MIN, T0, clock, get, makeEnv, makeKeys, players, post, q, q1 } from './helpers.mjs';
import { TEST_RULES, addMatch, measures, veteran } from './report_helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(60);
});
after(() => clock.restore());

const text = (o) => JSON.stringify(o);
const without = (k) => Object.fromEntries(Object.entries(TEST_RULES).filter(([x]) => x !== k));

test('REPORT_RULES missing, unreadable or without auto: nothing automatic; day_max read on its own', () => {
  for (const t of [undefined, '', 'not json', '[1]', 'null', '5', 'x'.repeat(6000)]) {
    assert.deepEqual({ ...rulesOf(t) }, { auto: false, shadow: true, day_max: DAY_MAX, bad: t === undefined || t === '' ? '' : 'json' }, String(t).slice(0, 20));
  }
  assert.deepEqual({ ...rulesOf(text({ day_max: 7 })) }, { auto: false, shadow: true, day_max: 7, bad: '' });
  assert.deepEqual({ ...rulesOf(text({ day_max: 0, auto: false })) }, { auto: false, shadow: true, day_max: 0, bad: '' }, '0: reports paused');
  for (const d of [-1, 1.5, '7', null, 2e6]) assert.equal(rulesOf(text({ day_max: d })).day_max, DAY_MAX, String(d));
  assert.deepEqual({ ...rulesOf(text({ ...TEST_RULES, auto: 'yes' })) }, { auto: false, shadow: true, day_max: 40, bad: 'auto' });
  assert.equal(rulesOf(text({ ...TEST_RULES, auto: false })).auto, false);
});

test('REPORT_RULES: every field checked; one missing or out of range turns everything off (by its name)', () => {
  const r = rulesOf(text(TEST_RULES));
  assert.equal(r.auto, true);
  assert.equal(r.bad, '');
  assert.deepEqual({ ...r, pool: { ...r.pool }, min_events: { ...r.min_events } }, { ...TEST_RULES, bad: '' });
  assert.equal(rulesOf(text(without('shadow'))).shadow, true, 'shadow missing: on');
  assert.equal(rulesOf(text(without('day_max'))).day_max, DAY_MAX);
  for (const k of Object.keys(TEST_RULES).filter((x) => !['auto', 'shadow', 'day_max'].includes(x))) {
    const off = rulesOf(text(without(k)));
    assert.deepEqual([off.auto, off.bad], [false, k], `${k} missing`);
  }
  for (const [k, v] of [
    ['shadow', 'no'], ['window_d', 0], ['window_d', 91], ['window_d', 1.5], ['trigger', 1], ['min_age_h', -1], ['min_matches', -1], ['rep_min', 1.5],
    ['rep_prior', [1]], ['rep_prior', [0, 0]], ['rep_prior', [-1, 2]], ['recheck_h', 1000], ['days', 15], ['last_n', 0], ['min_matches_t', 0],
    ['min_events', { r: 1, s: 1, h: 1 }], ['min_events', { r: -1, s: 1, h: 1, a: 1 }], ['pool', { R: [1, 2], S: [1, 2], H: [1, 2] }],
    ['pool', { R: [3, 2], S: [1, 2], H: [1, 2], A: [1, 2] }], ['pool', { R: [1, 0], S: [1, 2], H: [1, 2], A: [1, 2] }], ['ban_points', 0],
    ['clear_points', -1], ['leave', { last_n: 4, min: 6, clear_max: 1 }], ['leave', { last_n: 4, min: 2 }], ['reveal_h', '6'],
    // R and S are the strong flags (3 points each): over 6 never bans; clear_points must stay below
    // ban_points (3 here) and below 8 (every flag): else it clears what a ban needs, or every pool
    ['ban_points', 6.5], ['ban_points', 9], ['ban_points', 100], ['clear_points', 3], ['clear_points', 8], ['clear_points', 100],
  ]) {
    const off = rulesOf(text({ ...TEST_RULES, [k]: v }));
    assert.deepEqual([off.auto, off.bad, off.day_max], [false, k, 40], `${k} ${JSON.stringify(v)}`);
  }
});

test('REPORT_RULES: ban_points up to 6 (both strong flags), clear_points below it and below 8', () => {
  for (const [ban, clear] of [[6, 5.99], [6, 0], [3, 2.99], [0.5, 0], [6, 0.25]]) {
    const r = rulesOf(text({ ...TEST_RULES, ban_points: ban, clear_points: clear }));
    assert.deepEqual([r.auto, r.bad, r.ban_points, r.clear_points], [true, '', ban, clear], `${ban} ${clear}`);
  }
  for (const [ban, clear, bad] of [[6, 6, 'clear_points'], [3, 3, 'clear_points'], [0.5, 0.5, 'clear_points'], [7, 1, 'ban_points'], [0, 0, 'ban_points']]) {
    assert.deepEqual([rulesOf(text({ ...TEST_RULES, ban_points: ban, clear_points: clear })).bad], [bad], `${ban} ${clear}`);
  }
  // what the bounds keep out: ban_points 9 never bans; clear_points 8 would clear a pool with both strong flags
  const both = { matches: 4, r: [12, 12], s: [24, 24], h: [0, 0], a: [0, 0], left: 0 };
  assert.equal(verdictOf(both, rulesOf(text({ ...TEST_RULES, ban_points: 6, clear_points: 5 }))).verdict, 'ban');
});

test('REPORT_RULES: a pooled flag is never looser than one match\'s flag (anticheat.js FLAG)', () => {
  const r = rulesOf(text({ ...TEST_RULES, min_events: { r: 0, s: 1, h: 99, a: 2 }, pool: { R: [1, 2], S: [1, 3], H: [99, 100], A: [0, 1] } }));
  assert.equal(r.auto, true);
  assert.deepEqual({ ...r.min_events }, { r: FLAG.R.n, s: FLAG.S.n, h: 99, a: FLAG.A.n });
  assert.deepEqual({ ...r.pool }, { R: FLAG.R.share, S: FLAG.S.share, H: [99, 100], A: FLAG.A.share });
});

test('REPORT_RULES: with AC_RULES (a secret) the pooled flags are never looser than the live flag, not the public FLAG', () => {
  const live = acRulesOf(text({ FLAG: { R: { n: 8, share: [7, 10] }, H: { share: [4, 5] } } })).FLAG;
  const t = text({ ...TEST_RULES, min_events: { r: 6, s: 1, h: 2, a: 2 }, pool: { R: [13, 20], S: [1, 3], H: [3, 4], A: [9, 10] } });
  const r = rulesOf(t, live);
  assert.deepEqual({ ...r.min_events }, { r: 8, s: FLAG.S.n, h: FLAG.H.n, a: FLAG.A.n });
  assert.deepEqual({ ...r.pool }, { R: [7, 10], S: FLAG.S.share, H: [4, 5], A: [9, 10] });
  assert.deepEqual({ ...rulesOf(t).pool }, { R: [13, 20], S: FLAG.S.share, H: [3, 4], A: [9, 10] }, 'the public FLAG: R 13/20 and H 3/4 stand');
  assert.equal(parseRules(t, live).pool.R[0], 7, 'parseRules keeps them apart by the flag');
  assert.equal(parseRules(t).pool.R[0], 13);
});

test('parseRules: read once per text; an unusable secret logged once, by the field\'s name only', () => {
  const logged = [];
  const error = console.error;
  console.error = (...a) => logged.push(a.join(' '));
  try {
    const t = text({ ...TEST_RULES, days: 99, secret_note: 'x' });
    const a = parseRules(t);
    assert.equal(parseRules(t), a);
    assert.equal(a.auto, false);
    assert.deepEqual(logged, ['wa-api: REPORT_RULES is not used (days): every report waits for the owner']);
    assert.equal(parseRules(undefined).auto, false);
    assert.equal(logged.length, 1, 'no secret: nothing to log');
  } finally {
    console.error = error;
  }
});

// ------------------------------------------------------------ the pool and its verdict

const HOUR = 60 * MIN;
const DAY = 24 * HOUR;
const RULES = rulesOf(JSON.stringify(TEST_RULES));
// a target's measures in one match: under one match's flag, flagged when pooled over 4 (R and S)
const AIMBOT = measures({ r: [3, 3], s: [6, 6] });
const CLEAN = measures({ r: [3, 0], s: [6, 1] });
const pool = (o) => ({ matches: 4, r: [12, 0], s: [24, 0], h: [0, 0], a: [0, 0], left: 0, ...o });

test('verdictOf: nodata, ban, clear, unsure; never looser than one match\'s flag', () => {
  assert.equal(verdictOf(pool({ matches: 3 }), RULES).verdict, 'nodata', 'too few matches');
  assert.deepEqual(verdictOf(pool({ r: [12, 12], s: [24, 24] }), RULES), { verdict: 'ban', flags: { R: 1, S: 1, H: 0, A: 0 } });
  assert.equal(verdictOf(pool({ r: [12, 9] }), RULES).verdict, 'ban', 'R alone: 3 strong points');
  assert.equal(verdictOf(pool({ r: [12, 8] }), RULES).verdict, 'clear', '8 of 12 is under 7 of 10');
  assert.equal(verdictOf(pool({ r: [5, 5] }), RULES).verdict, 'nodata', 'too few events of R: nothing to clear him on');
  assert.equal(verdictOf(pool({ s: [10, 0] }), RULES).verdict, 'nodata', 'too few events of S');
  assert.equal(verdictOf(pool({ h: [20, 20] }), RULES).verdict, 'clear', 'one point: at most clear_points');
  assert.equal(verdictOf(pool({ h: [20, 20], a: [21, 21] }), RULES).verdict, 'unsure');
  assert.equal(verdictOf(pool(), RULES).verdict, 'clear');
  // rules asking for less than one match's flag are raised to it: 55 % of R is no flag
  const loose = rulesOf(JSON.stringify({ ...TEST_RULES, min_events: { r: 1, s: 1, h: 1, a: 1 }, pool: { R: [1, 2], S: [1, 3], H: [1, 2], A: [1, 2] } }));
  assert.equal(verdictOf(pool({ r: [20, 11] }), loose).verdict, 'clear', `R at 55 %: under FLAG.R ${FLAG.R.share.join('/')}`);
  assert.equal(verdictOf(pool({ r: [20, 12] }), loose).verdict, 'ban');
  assert.equal(verdictOf(pool({ r: [4, 4] }), loose).verdict, 'nodata', `R needs FLAG.R.n = ${FLAG.R.n} events`);
});

test('poolOf: the last last_n matches within days, after the cut, among the 2,000 newest rows; a row without the id is never parsed', async () => {
  const env = makeEnv();
  const t = 'a'.repeat(32);
  const o = 'b'.repeat(32);
  const now = Date.now();
  addMatch(env, 'q-old', [[t, AIMBOT]], now - 7 * DAY - 1);
  addMatch(env, 'q-left', [[t, CLEAN, { left: true }], [o]], now - 3 * DAY);
  addMatch(env, 'q-gone', [[t, measures(), { joined: false }], [o]], now - 2 * DAY);
  for (let i = 0; i < 5; i++) addMatch(env, `q-${i}`, [[o], [t, AIMBOT]], now - DAY + i * MIN);
  addMatch(env, 'q-broken', [], now - HOUR, { raw: '{"players": [ oops' });
  const list = await matchesOf(env.DB, t, 30, 7, now);
  assert.deepEqual(list.map((m) => [m.room, m.left]), [
    ['q-4', false], ['q-3', false], ['q-2', false], ['q-1', false], ['q-0', false], ['q-gone', true], ['q-left', true],
  ], 'newest first; 7 days; the broken row (no id in it) never parsed');
  assert.deepEqual(await poolOf(env.DB, t, RULES, now), { matches: 7, r: [18, 15], s: [36, 31], h: [0, 0], a: [0, 0], left: 2 });
  assert.equal((await poolOf(env.DB, t, { ...RULES, last_n: 2 }, now)).matches, 2);
  assert.equal((await poolOf(env.DB, t, RULES, now, now - DAY + 2 * MIN)).matches, 2, 'only matches after the cut');
  // 2,500 rows in the window: only the newest 2,000 are read
  const many = makeEnv();
  const ins = many.DB.db.prepare("INSERT INTO match_results (room, report, host, mode, reason, winner, players, row, op, at) VALUES (?, ?, 'cf', 1, 0, 0, 1, ?, 'op', ?)");
  for (let i = 0; i < 2500; i++) {
    const who = i < 500 ? t : o;
    ins.run(`q-m${i}`, `r-m${i}`, JSON.stringify({ players: [{ account: who, joined: true, left: false, measures: AIMBOT }] }), now - DAY + i);
  }
  assert.equal((await poolOf(many.DB, t, { ...RULES, last_n: 500 }, now)).matches, 0, 'his 500 rows are older than the newest 2,000');
  many.DB.db.prepare("DELETE FROM match_results WHERE room IN ('q-m2499', 'q-m2498')").run();
  assert.equal((await poolOf(many.DB, t, { ...RULES, last_n: 500 }, now)).matches, 2);
  // a row that holds his id and is broken: the check fails
  addMatch(env, 'q-broken2', [], now - MIN, { raw: `{"players": [{"account": "${t}"} oops` });
  await assert.rejects(poolOf(env.DB, t, RULES, now), /malformed JSON/);
  const plan = q(env, `EXPLAIN QUERY PLAN ${POOL_SQL}`, t, 0, 2000, 30).map((x) => x.detail);
  assert.ok(plan.some((d) => /match_results USING INDEX match_results_at/.test(d)), plan.join(' | '));
  assert.ok(!plan.some((d) => /SCAN match_results\b/.test(d)), plan.join(' | '));
});

// ------------------------------------------------------------ what the server does by itself

const send = (env, p, body) => post(env, p, '/v1/reports/send', body);
const ticket = (env, p) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: 'q-x', mode: 1 });
const reportsOf = (env, t) => q(env, 'SELECT id, reason, state, why, weight, decider, decided, shown FROM reports WHERE target = ? ORDER BY id', t.id);
const bans = (env, t) => q(env, 'SELECT report, reason, level, until, evidence, room, lifted FROM match_actions WHERE account = ? ORDER BY id', t.id);

/** A target and reporters who can weigh (old accounts with refereed matches), under the test rules (+ o). */
async function scene(o = {}, n = 3) {
  const env = makeEnv({ REPORT_RULES: JSON.stringify({ ...TEST_RULES, ...o }) });
  const [t, ...rs] = await players(env, 1 + n);
  for (const p of rs) veteran(env, p);
  return { env, t, rs };
}

/** `n` refereed matches of the target with every reporter, the target's measures m, ending from `at` on. */
function play(env, t, rs, m, n, at = Date.now() - HOUR, tag = 'm') {
  for (let i = 0; i < n; i++) addMatch(env, `q-${tag}${i}`, [[t, m], ...rs.map((p) => [p])], at + i * MIN);
  return `q-${tag}0`;
}

test('automatic ban: two weighted reporters and a ban pool; one AIM ban on the ladder; the reports read ACTION TAKEN after reveal_h', async () => {
  const { env, t, rs } = await scene({}, 4);
  const stranger = rs.pop();
  const room = play(env, t, rs, AIMBOT, 4);
  const first = await send(env, rs[0], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: room });
  assert.equal(first.status, 200);
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.why, x.weight]), [['owner', 'reporters', 1]], 'one reporter: the owner');
  assert.equal(q1(env, 'SELECT verdict FROM report_checks WHERE target = ?', t.id).verdict, 'ban');
  // an unseen report (he played none of those matches) and an abuse one wait for the owner whatever happens
  await send(env, stranger, { target: t.id, reason: 'cheat', ctx: 'card' });
  await send(env, rs[2], { target: t.id, reason: 'abuse_chat', ctx: 'chat', lines: ['x'] });
  const now = Date.now();
  const second = await send(env, rs[1], { target: t.id, reason: 'cheat', ctx: 'history', ctx_id: 'q-m2' });
  assert.equal(second.status, 200);
  assert.deepEqual(bans(env, t), [
    { report: `rc:${second.body.id}:${t.id}`, reason: 'AIM', level: 1, until: Math.floor(now / 1000) + 86400, evidence: 'report re-check: 2 reporters, 4 matches', room: '', lifted: 0 },
  ]);
  const reveal = now + 6 * HOUR;
  assert.deepEqual(reportsOf(env, t).map((x) => [x.reason, x.state, x.why, x.decider, x.decided, x.shown]), [
    ['cheat', 'action', '', 'auto', now, reveal], ['cheat', 'owner', 'weight', '', 0, 0], ['abuse_chat', 'owner', 'kind', '', 0, 0],
    ['cheat', 'action', '', 'auto', now, reveal],
  ]);
  const r = await ticket(env, t);
  assert.deepEqual([r.status, r.body.err, r.body.level, r.body.until, r.body.reason], [403, 'banned', 1, Math.floor(now / 1000) + 86400, 'aim']);
  await send(env, rs[2], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m3' });
  assert.deepEqual([reportsOf(env, t).at(-1).why, bans(env, t).length], ['nodata', 1], 'a third reporter: no second ban on the same matches');
  const mine = async () => (await get(env, rs[0], '/v1/reports')).body.reports.map((x) => x.state);
  assert.deepEqual(await mine(), ['received']);
  clock.set(reveal - 1);
  assert.deepEqual(await mine(), ['received'], 'not before reveal_h');
  clock.set(reveal);
  assert.deepEqual(await mine(), ['action']);
  // the ladder: after the day, new matches and new reports: 7 days; then for good
  clock.set(T0 + DAY + HOUR);
  play(env, t, rs, AIMBOT, 4, Date.now() - 30 * MIN, 'n');
  await send(env, rs[0], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-n0' });
  await send(env, rs[1], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-n1' });
  assert.deepEqual(bans(env, t).map((x) => [x.level, x.until]), [[1, Math.floor(now / 1000) + 86400], [2, Math.floor(Date.now() / 1000) + 7 * 86400]]);
  clock.set(T0 + 9 * DAY);
  play(env, t, rs, AIMBOT, 4, Date.now() - 30 * MIN, 'o');
  await send(env, rs[0], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-o0' });
  await send(env, rs[1], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-o1' });
  assert.deepEqual(bans(env, t).map((x) => [x.level, x.until]).at(-1), [3, 0], 'the third is for good');
  clock.set(T0);
});

test('automatic ban: a send with a new check and a ban stays under 20 D1 queries; within recheck_h the stored check is used', async () => {
  const counted = async (env, f) => {
    const db = env.DB;
    const prepare = db.prepare.bind(db);
    const sql = [];
    db.prepare = (x) => (sql.push(x), prepare(x));
    try {
      await f();
    } finally {
      db.prepare = prepare;
    }
    return sql;
  };
  // the worst case: a new check and a ban in one send
  const a = await scene();
  play(a.env, a.t, a.rs, AIMBOT, 4);
  await send(a.env, a.rs[0], { target: a.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  a.env.DB.db.prepare('DELETE FROM report_checks').run();
  const worst = await counted(a.env, () => send(a.env, a.rs[1], { target: a.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' }));
  assert.equal(bans(a.env, a.t).length, 1);
  assert.ok(worst.includes(POOL_SQL), 'a new check');
  assert.ok(worst.length <= 20, `${worst.length} queries`);
  // the stored check of the first report used by the second
  const b = await scene();
  play(b.env, b.t, b.rs, AIMBOT, 4);
  await send(b.env, b.rs[0], { target: b.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  const checked = q1(b.env, 'SELECT at, detail FROM report_checks WHERE target = ?', b.t.id);
  assert.deepEqual(JSON.parse(checked.detail), { matches: 4, r: [12, 12], s: [24, 24], h: [0, 0], a: [0, 0], left: 0, flags: { R: 1, S: 1, H: 0, A: 0 }, since: 0 });
  clock.add(MIN);
  const reused = await counted(b.env, () => send(b.env, b.rs[1], { target: b.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' }));
  assert.equal(bans(b.env, b.t).length, 1);
  assert.ok(!reused.includes(POOL_SQL), 'no pool query');
  assert.equal(q1(b.env, 'SELECT at FROM report_checks WHERE target = ?', b.t.id).at, checked.at, 'the stored check kept');
  clock.set(T0);
});

test('no automatic ban while a ban holds, in a paid room, or with the AIM breaker on; never twice on the same evidence', async () => {
  // a ban that holds (the owner's): the owner decides
  const a = await scene();
  play(a.env, a.t, a.rs, AIMBOT, 4);
  a.env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'name', 'owner', 'op-1')").run(a.t.id, Date.now() - 30 * MIN);
  await send(a.env, a.rs[0], { target: a.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  await send(a.env, a.rs[1], { target: a.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' });
  assert.deepEqual(reportsOf(a.env, a.t).map((x) => x.why), ['nodata', 'nodata'], 'his matches before the owner\'s ban are cut');
  a.env.DB.db.prepare('UPDATE player_bans SET at = ?').run(Date.now() - 3 * HOUR);
  await send(a.env, a.rs[2], { target: a.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m2' });
  assert.deepEqual(reportsOf(a.env, a.t).map((x) => x.why).at(-1), 'nodata', 'the stored check: no new one within recheck_h');
  a.env.DB.db.prepare('DELETE FROM report_checks').run();
  await send(a.env, a.rs[2], { target: a.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m3' });
  assert.deepEqual(reportsOf(a.env, a.t).map((x) => x.why).at(-1), 'banned', 'a ban holds: the owner decides');
  assert.equal(bans(a.env, a.t).length, 0);
  // a live paid entry
  const b = await scene();
  play(b.env, b.t, b.rs, AIMBOT, 4);
  b.env.DB.db.prepare("INSERT INTO entries (tid, pid, name, amt, st, joined) VALUES ('0123456789abcdef', ?, 'X', 10, 'in', 0)").run(b.t.id);
  await send(b.env, b.rs[0], { target: b.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  await send(b.env, b.rs[1], { target: b.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' });
  assert.deepEqual([reportsOf(b.env, b.t).map((x) => x.why), bans(b.env, b.t).length], [['reporters', 'paid'], 0]);
  // the AIM breaker on, then its window cut from the pool
  const c = await scene();
  play(c.env, c.t, c.rs, AIMBOT, 4);
  c.env.DB.db.prepare("INSERT INTO match_breaker (reason, until, at) VALUES ('AIM', ?, ?)").run(Date.now() + MIN, Date.now() - DAY);
  await send(c.env, c.rs[0], { target: c.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  await send(c.env, c.rs[1], { target: c.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' });
  assert.deepEqual([reportsOf(c.env, c.t).map((x) => x.why), bans(c.env, c.t).length], [['breaker', 'breaker'], 0]);
  clock.add(2 * MIN);
  await send(c.env, c.rs[0], { target: c.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m2' });
  await send(c.env, c.rs[1], { target: c.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m3' });
  assert.deepEqual([reportsOf(c.env, c.t).map((x) => x.why).slice(2), bans(c.env, c.t).length], [['nodata', 'nodata'], 0], 'matches before the breaker\'s end never count');
  clock.set(T0);
  // banned for a day on matches M1..M4; reported again after the day with no newer match: no data, no second ban
  const d = await scene();
  play(d.env, d.t, d.rs, AIMBOT, 4);
  await send(d.env, d.rs[0], { target: d.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  await send(d.env, d.rs[1], { target: d.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' });
  assert.equal(bans(d.env, d.t).length, 1);
  clock.add(DAY + MIN);
  await send(d.env, d.rs[0], { target: d.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m2' });
  await send(d.env, d.rs[2], { target: d.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m3' });
  assert.deepEqual([reportsOf(d.env, d.t).map((x) => x.why).slice(2), bans(d.env, d.t).length], [['nodata', 'nodata'], 1]);
  clock.set(T0);
});

test('after a restore (no backup copies the reports: their ids start again at 1), a ban whose key an old one has is held for the owner and moves no report', async () => {
  const { env, t, rs } = await scene();
  play(env, t, rs, AIMBOT, 4);
  // the old automatic ban of report 2 (before the restore), ended long ago
  const old = T0 - 60 * DAY;
  env.DB.db
    .prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES (?, ?, ?, 'AIM', 1, ?, 'old', '')")
    .run(`rc:2:${t.id}`, t.id, old, Math.floor(old / 1000) + 86400);
  await send(env, rs[0], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  const second = await send(env, rs[1], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' });
  assert.deepEqual([second.status, second.body.id], [200, 2]);
  assert.deepEqual(bans(env, t).map((x) => [x.report, x.evidence]), [[`rc:2:${t.id}`, 'old']], 'no new ban: the key is taken');
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.why, x.decider]), [['owner', 'reporters', ''], ['owner', 'held', '']], 'both wait for the owner');
  clock.set(T0);
});

test('automatic clear: NO VIOLATION FOUND after reveal_h while fewer than trigger reporters; with trigger or more, the owner', async () => {
  const { env, t, rs } = await scene();
  play(env, t, rs, CLEAN, 4);
  const now = Date.now();
  const r = await send(env, rs[0], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.decider, x.decided, x.shown]), [['clear', 'auto', now, now + 6 * HOUR]]);
  const mine = async () => (await get(env, rs[0], '/v1/reports')).body.reports.map((x) => x.state);
  assert.deepEqual(await mine(), ['received']);
  clock.set(now + 6 * HOUR);
  assert.deepEqual(await mine(), ['no_violation']);
  clock.set(T0);
  await send(env, rs[1], { target: t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m1' });
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.why]).at(-1), ['owner', 'many'], 'two reporters: the owner looks, data or not');
  assert.equal(bans(env, t).length, 0, 'reports alone never ban');
  assert.ok(r.body.id > 0);
  // nodata and unsure go to the owner
  const n = await scene();
  play(n.env, n.t, n.rs, AIMBOT, 3);
  await send(n.env, n.rs[0], { target: n.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  assert.deepEqual(reportsOf(n.env, n.t).map((x) => [x.state, x.why]), [['owner', 'nodata']]);
  const u = await scene();
  play(u.env, u.t, u.rs, measures({ r: [3, 0], s: [6, 0], h: [5, 5], a: [6, 6] }), 4);
  await send(u.env, u.rs[0], { target: u.t.id, reason: 'cheat', ctx: 'match', ctx_id: 'q-m0' });
  assert.deepEqual(reportsOf(u.env, u.t).map((x) => [x.state, x.why]), [['owner', 'unsure']]);
});

test('QUITTING: cleared when his last refereed matches show no quitting, else the owner; never a ban', async () => {
  const { env, t, rs } = await scene();
  play(env, t, rs, AIMBOT, 4);
  await send(env, rs[0], { target: t.id, reason: 'leaving', ctx: 'match', ctx_id: 'q-m0' });
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.decider]), [['clear', 'auto']], 'he stayed in all 4 (his aim does not matter here)');
  await send(env, rs[1], { target: t.id, reason: 'leaving', ctx: 'match', ctx_id: 'q-m1' });
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.why]).at(-1), ['owner', 'many'], 'two weighted reporters: the owner looks');
  const b = await scene();
  play(b.env, b.t, b.rs, measures(), 2, Date.now() - 2 * HOUR, 'k');
  play(b.env, b.t, b.rs, measures(), 2, Date.now() - 30 * MIN, 'l');
  b.env.DB.db.prepare(`UPDATE match_results SET row = replace(row, '"account":"${b.t.id}","joined":true,"left":false', '"account":"${b.t.id}","joined":true,"left":true') WHERE room LIKE 'q-l%'`).run();
  await send(b.env, b.rs[0], { target: b.t.id, reason: 'leaving', ctx: 'match', ctx_id: 'q-k0' });
  assert.deepEqual(reportsOf(b.env, b.t).map((x) => [x.state, x.why]), [['owner', 'leave']], 'he left 2 of his last 4');
  assert.equal(bans(env, t).length + bans(b.env, b.t).length, 0);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM report_checks').n + q1(b.env, 'SELECT COUNT(*) AS n FROM report_checks').n, 0, 'QUITTING keeps no check');
});

test('shadow (the default with auto): the check runs and is kept, every report goes to the owner, nothing is done', async () => {
  const { env, t, rs } = await scene({ shadow: undefined });
  play(env, t, rs, AIMBOT, 4);
  for (const [i, p] of rs.entries()) await send(env, p, { target: t.id, reason: i === 2 ? 'leaving' : 'cheat', ctx: 'match', ctx_id: `q-m${i}` });
  assert.deepEqual(reportsOf(env, t).map((x) => [x.state, x.why]), [['owner', 'shadow'], ['owner', 'shadow'], ['owner', 'shadow']]);
  assert.equal(q1(env, 'SELECT verdict FROM report_checks WHERE target = ?', t.id).verdict, 'ban', 'the verdict is kept for the admin panel');
  assert.equal(bans(env, t).length, 0);
  assert.equal((await ticket(env, t)).body.err, 'match_off', 'no ban: the ticket goes on (no host here)');
});
