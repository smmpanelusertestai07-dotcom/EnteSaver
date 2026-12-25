// REPORTS (README.txt REPORTS; src/reports.js): the reported players (NEEDS YOU, AUTOMATIC, ALL),
// one of them with everything about him, and the owner's decisions NO VIOLATION, BAN and LIFT:
// each a guarded change with its one admin_log row, never done twice for the same op.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, test } from 'node:test';
import { PROTO } from '../../match/src/core/codec.js';
import { NUMBERS_V } from '../../match/src/core/gen/weapons.js';
import { MIN, T0, challenge, clock, get, give, makeKeys, players, post, q, q1 } from '../../test/helpers.mjs';
import { addMatch, measures } from '../../test/report_helpers.mjs';
import { Browser, adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());

const fresh = () => {
  clock.set(T0);
  return adminEnv();
};
const DAY_S = 86400;
const nowS = () => Math.floor(Date.now() / 1000);
const ROOM = 'q-0123456789abcdef01234567';
const send = (env, p, target, o = {}) => post(env, p, '/v1/reports/send', { target: target.id, reason: 'cheat', ctx: 'match', ctx_id: ROOM, ...o });
const mine = async (env, p) => (await get(env, p, '/v1/reports')).body.reports.map((x) => x.state);
const ticket = (env, p) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: 'q-x', mode: 1 });
const states = (env, target) => q(env, 'SELECT state, decider, decided, shown FROM reports WHERE target = ? ORDER BY id', target.id ?? target);
let n = 0;
// a report row as wa-api writes it (for states the routes reach only with REPORT_RULES)
function addReport(env, reporter, target, o = {}) {
  const at = o.at ?? Date.now();
  env.DB.db
    .prepare(`INSERT INTO reports (reporter, target, reason, ctx, ctx_id, at, day, state, why, decider, decided, shown, weight, seen)
      VALUES (?, ?, ?, 'match', ?, ?, '2026-12-17', ?, ?, ?, ?, ?, ?, ?)`)
    .run(reporter.id ?? reporter, target.id ?? target, o.reason ?? 'cheat', `x-${++n}`, at, o.state ?? 'owner', o.why ?? '', o.decider ?? '', o.decided ?? 0,
      o.shown ?? 0, o.weight ?? 0, o.seen ?? '');
}
const autoBan = (env, p, o = {}) =>
  Number(env.DB.db
    .prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room, lifted) VALUES (?, ?, ?, 'AIM', ?, ?, 'report re-check', '', ?)")
    .run(`rc:${++n}:${p.id}`, p.id, o.at ?? Date.now(), o.level ?? 1, o.until ?? nowS() + DAY_S, o.lifted ?? 0).lastInsertRowid);

test('every REPORTS route needs a login', async () => {
  const env = fresh();
  const [a] = await players(env, 1);
  const b = new Browser(env);
  for (const [m, name, body] of [
    ['GET', 'reports'], ['GET', `report?target=${a.id}`], ['POST', 'reports/clear', { target: a.id, op: newOp() }],
    ['POST', 'reports/ban', { target: a.id, days: 1, reason: 'cheat', note: 'x', op: newOp() }],
    ['POST', 'bans/lift', { target: a.id, kind: 'owner', id: 1, op: newOp() }],
  ]) {
    const r = await b.api(m, name, body);
    assert.deepEqual([r.status, r.body.err], [401, 'auth'], name);
  }
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_log').n, 0);
});

test('the list: one row per reported player, NEEDS YOU / AUTOMATIC / ALL, the newest report first, 50 a page', async () => {
  const env = fresh();
  const [a, b, c, d, e] = await players(env, 5);
  const admin = await loggedIn(env);
  // without REPORT_RULES every report waits for the owner
  assert.equal((await send(env, a, b)).status, 200);
  clock.add(MIN);
  assert.equal((await send(env, c, b, { reason: 'name', ctx: 'card', ctx_id: '' })).status, 200);
  clock.add(MIN);
  addReport(env, a, c, { state: 'action', decider: 'auto', weight: 1, seen: ROOM });
  addReport(env, b, c, { state: 'action', decider: 'auto', weight: 1, seen: ROOM, at: Date.now() - 1 });
  addReport(env, a, d, { state: 'clear', decider: 'owner', at: Date.now() - 30 * 1000 });
  env.DB.db.prepare("INSERT INTO report_checks (target, at, verdict, matches) VALUES (?, ?, 'ban', 6)").run(c.id, Date.now());
  const until = autoBan(env, c) && nowS() + DAY_S;
  env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(d.id);

  const needs = await admin.get('reports');
  assert.equal(needs.status, 200);
  assert.equal(needs.body.needs, 1);
  assert.deepEqual(needs.body.list, [{
    target: b.id, name: 'P2', state: 'open', last: T0 + MIN, counts: { cheat: 1, name: 1 }, reporters: 2, weighted: 0, waiting: 2, verdict: null,
    check_at: 0, auto_ban: null, owner_ban: null,
  }]);
  assert.equal(needs.body.next, null);
  const auto = (await admin.get('reports', { view: 'auto' })).body.list;
  assert.deepEqual(auto.map((x) => [x.name, x.counts, x.reporters, x.weighted, x.waiting, x.verdict, x.auto_ban]), [['P3', { cheat: 2 }, 2, 2, 0, 'ban', until]]);
  autoBan(env, c, { level: 3, until: 0 });
  autoBan(env, c, { until });
  assert.equal((await admin.get('reports', { view: 'auto' })).body.list[0].auto_ban, 0, 'one for good holds, whatever shorter one came after it');
  const all = (await admin.get('reports', { view: 'all' })).body.list;
  assert.deepEqual(all.map((x) => [x.target, x.name, x.state]), [[c.id, 'P3', 'open'], [d.id, '', null], [b.id, 'P2', 'open']], 'a deleted player: no name');
  assert.deepEqual((await admin.get('reports', { view: 'mine' })).body.err, 'bad');
  // pages of 50
  for (let i = 0; i < 52; i++) addReport(env, e, `${String(i).padStart(2, '0')}${'f'.repeat(30)}`, { at: T0 - (i % 3) * MIN });
  const p1 = (await admin.get('reports', { view: 'needs' })).body;
  assert.deepEqual([p1.list.length, p1.needs], [50, 53]);
  const p2 = (await admin.get('reports', { view: 'needs', after: p1.next })).body;
  assert.deepEqual([p2.list.length, p2.next, p2.needs], [3, null, null]);
  const seen = [...p1.list, ...p2.list].map((x) => x.target);
  assert.equal(new Set(seen).size, 53, 'each player once');
  assert.deepEqual(seen.map((t) => q1(env, 'SELECT MAX(at) AS at FROM reports WHERE target = ?', t).at), [...seen].map((t) => q1(env, 'SELECT MAX(at) AS at FROM reports WHERE target = ?', t).at).sort((x, y) => y - x));
  assert.equal((await admin.get('reports', { after: 'x.y' })).status, 400);
});

test('one player: his reports with the words and copied lines as typed, the check, his refereed matches with their flags, his bans, a paid room, the breaker', async () => {
  const env = fresh();
  const [a, b, c, d] = await players(env, 4);
  const admin = await loggedIn(env);
  const mark = '<img src=x onerror=alert(1)>';
  assert.equal((await send(env, a, b, { reason: 'abuse_chat', ctx: 'chat', ctx_id: '', words: mark, lines: [mark, 'gg ez'] })).status, 200);
  clock.add(MIN);
  addReport(env, c, b, { state: 'owner', why: 'shadow', weight: 1, seen: ROOM });
  env.DB.db.prepare("INSERT INTO report_checks (target, at, verdict, matches, detail) VALUES (?, ?, 'ban', 5, ?)").run(b.id, Date.now(), JSON.stringify({ matches: 5, flags: { R: 1, S: 0, H: 0, A: 0 } }));
  addMatch(env, 'q-m1', [[b, measures({ r: [20, 19], s: [12, 2] })], [c]], Date.now() - 2 * MIN);
  addMatch(env, 'q-m2', [[b, measures({ r: [3, 0] }), { left: true }], [d]], Date.now() - MIN);
  addMatch(env, 'q-m3', [[c], [d]], Date.now() - MIN);
  // (the paid room before the bans: a banned player makes none, and a ban takes nobody out of his)
  give(env, b, 20);
  const tid = await challenge(env, b, [], { fee: 10 });
  const lifted = autoBan(env, b, { at: Date.now() - 3 * DAY_S * 1000, until: nowS() - 2 * DAY_S, lifted: 1 });
  const holding = autoBan(env, b, { level: 2, until: nowS() + 7 * DAY_S });
  env.DB.db
    .prepare("INSERT INTO player_bans (account, at, until, reason, note, admin, op) VALUES (?, ?, 0, 'name', 'bad name', 'owner', 'op-x')")
    .run(b.id, Date.now());
  env.DB.db.prepare("INSERT INTO match_breaker (reason, until, at) VALUES ('AIM', ?, ?)").run(Date.now() + 60 * MIN, Date.now());

  const r = await admin.get('report', { target: b.id });
  assert.equal(r.status, 200);
  const x = r.body;
  assert.deepEqual(x.account, { id: b.id, name: 'P2', ver: '1.11.1', created: T0, seen: T0 + MIN, state: 'open' });
  assert.deepEqual([x.total, x.waiting], [2, 2]);
  assert.deepEqual(x.reports.map((y) => [y.reporter, y.reporter_name, y.reason, y.state, y.why, y.weight, y.seen]), [
    [c.id, 'P3', 'cheat', 'owner', 'shadow', 1, ROOM], [a.id, 'P1', 'abuse_chat', 'owner', 'kind', 0, ''],
  ]);
  const chat = x.reports[1];
  assert.deepEqual([chat.words, chat.lines, chat.ctx, chat.ctx_id], [mark, [mark, 'gg ez'], 'chat', '2026-12-17'], 'as typed: the page puts them in as text');
  assert.deepEqual(x.check, { at: T0 + MIN, verdict: 'ban', matches: 5, detail: { matches: 5, flags: { R: 1, S: 0, H: 0, A: 0 } } });
  assert.equal(x.shadow, true, 'a report waits only for the shadow: the page says WOULD BAN');
  assert.deepEqual(x.matches.map((m) => [m.room, m.r, m.s, m.left, m.flags]), [
    ['q-m2', [3, 0], [0, 0], true, { R: 0, S: 0, H: 0, A: 0 }],
    ['q-m1', [20, 19], [12, 2], false, { R: 1, S: 0, H: 0, A: 0 }],
  ]);
  assert.deepEqual(x.sums, { matches: 2, r: [23, 19], s: [12, 2], h: [0, 0], a: [0, 0], left: 1 });
  assert.deepEqual(x.bans.auto.map((y) => [y.id, y.level, y.holds, y.lifted]), [[holding, 2, true, 0], [lifted, 1, false, 1]]);
  assert.deepEqual(x.bans.owner.map((y) => [y.until, y.reason, y.note, y.admin, y.holds]), [[0, 'name', 'bad name', 'owner', true]]);
  assert.equal(x.paid, tid, 'IN A PAID ROOM NOW');
  assert.equal(x.breaker, T0 + 61 * MIN);
  assert.deepEqual(x.log, []);
  // a player nobody reported, but one that exists: his page (to ban him); an id nobody knows: 404
  const none = await admin.get('report', { target: d.id });
  assert.deepEqual([none.status, none.body.total, none.body.waiting], [200, 0, 0]);
  assert.equal((await admin.get('report', { target: 'e'.repeat(32) })).status, 404);
  assert.equal((await admin.get('report', { target: 'E'.repeat(32) })).status, 400);
  env.DB.db.prepare('DELETE FROM match_breaker').run();
  assert.equal((await admin.get('report', { target: b.id })).body.breaker, 0);
});

test('NO VIOLATION: the reports waiting for the owner become clear, once; their reporters read NO VIOLATION FOUND', async () => {
  const env = fresh();
  const [a, b, c] = await players(env, 3);
  const admin = await loggedIn(env);
  assert.equal((await send(env, a, b)).status, 200);
  assert.equal((await send(env, c, b, { reason: 'name', ctx: 'card', ctx_id: '' })).status, 200);
  addReport(env, c, b, { state: 'action', decider: 'auto', decided: 5, shown: 6 });
  assert.equal((await admin.post('reports/clear', { target: b.id, note: 'x'.repeat(121), op: newOp() })).status, 400);
  const op = newOp();
  clock.add(MIN);
  const r = await admin.post('reports/clear', { target: b.id, note: 'watched the match', op });
  assert.deepEqual([r.status, r.body.again, r.body.reports], [200, false, 2]);
  assert.deepEqual(states(env, b), [
    { state: 'clear', decider: 'owner', decided: T0 + MIN, shown: T0 + MIN }, { state: 'clear', decider: 'owner', decided: T0 + MIN, shown: T0 + MIN },
    { state: 'action', decider: 'auto', decided: 5, shown: 6 },
  ], 'a decided report stays as it is');
  assert.deepEqual(await mine(env, a), ['no_violation']);
  const again = await admin.post('reports/clear', { target: b.id, note: 'watched the match', op });
  assert.deepEqual([again.status, again.body.again], [200, true]);
  const rows = logRows(env, 'reports_clear');
  assert.equal(rows.length, 1);
  assert.deepEqual([rows[0].user, rows[0].target, rows[0].reason, rows[0].detail], ['owner', b.id, 'watched the match', { name: 'P2', reports: 2 }]);
  const none = await admin.post('reports/clear', { target: b.id, op: newOp() });
  assert.deepEqual([none.status, none.body.err], [409, 'state'], 'nothing waits');
  const other = await admin.post('reports/ban', { target: b.id, days: 1, reason: 'cheat', note: 'x', op });
  assert.deepEqual([other.status, other.body.err], [409, 'op'], 'an op is one change');
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM admin_log WHERE action LIKE 'reports_%'").n, 1);
});

test('BAN: a player_bans row the ticket reads (403 with the reason), the waiting reports become action; for good; once', async () => {
  const env = fresh();
  const [a, b, c, d] = await players(env, 4);
  const admin = await loggedIn(env);
  assert.equal((await send(env, a, b, { reason: 'abuse_chat', ctx: 'chat', ctx_id: '', lines: ['...'] })).status, 200);
  for (const [body, field] of [
    [{ days: 2, reason: 'cheat', note: 'x' }, 'days'], [{ days: '7', reason: 'cheat', note: 'x' }, 'days'], [{ days: 7, reason: 'rude', note: 'x' }, 'reason'],
    [{ days: 7, reason: 'cheat' }, 'note'], [{ days: 7, reason: 'cheat', note: 'x', target: 'nope' }, 'target'],
  ]) {
    const r = await admin.post('reports/ban', { target: b.id, op: newOp(), ...body });
    assert.deepEqual([r.status, r.body.field], [400, field], JSON.stringify(body));
  }
  const op = newOp();
  const r = await admin.post('reports/ban', { target: b.id, days: 7, reason: 'abuse_chat', note: 'insults in chat', op });
  assert.deepEqual([r.status, r.body.again, r.body.until, r.body.reports], [200, false, nowS() + 7 * DAY_S, 1]);
  assert.deepEqual(q(env, 'SELECT account, at, until, reason, note, admin, op, lifted FROM player_bans'), [
    { account: b.id, at: T0, until: nowS() + 7 * DAY_S, reason: 'abuse_chat', note: 'insults in chat', admin: 'owner', op, lifted: 0 },
  ]);
  assert.deepEqual(states(env, b), [{ state: 'action', decider: 'owner', decided: T0, shown: T0 }]);
  assert.deepEqual(await mine(env, a), ['action']);
  const t = await ticket(env, b);
  assert.deepEqual([t.status, t.body.err, t.body.until, t.body.level, t.body.reason], [403, 'banned', nowS() + 7 * DAY_S, 0, 'abuse_chat']);
  assert.deepEqual((await admin.post('reports/ban', { target: b.id, days: 7, reason: 'abuse_chat', note: 'insults in chat', op })).body.again, true);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM player_bans').n, 1);
  const rows = logRows(env, 'reports_ban');
  assert.equal(rows.length, 1);
  assert.deepEqual([rows[0].target, rows[0].reason, rows[0].detail], [b.id, 'insults in chat', {
    name: 'P2', days: 7, ends: nowS() + 7 * DAY_S, ban_reason: 'abuse_chat', reports: 1, in_room: null,
  }]);
  // for good, a player nobody reported (in a paid room: the log says so)
  give(env, c, 20);
  const tid = await challenge(env, c, [], { fee: 10 });
  const g = await admin.post('reports/ban', { target: c.id, days: 0, reason: 'cheat', note: 'seen on video', op: newOp() });
  assert.deepEqual([g.status, g.body.until, g.body.reports], [200, 0, 0]);
  assert.equal(logRows(env, 'reports_ban')[1].detail.in_room, tid);
  const tc = await ticket(env, c);
  assert.deepEqual([tc.status, tc.body.until, tc.body.level, tc.body.reason], [403, 0, 0, 'cheat']);
  // an id with no account and no report: nothing to ban; a deleted one that was reported: banned (its phone comes back with the same id)
  assert.deepEqual((await admin.post('reports/ban', { target: 'e'.repeat(32), days: 1, reason: 'other', note: 'x', op: newOp() })).status, 404);
  assert.equal((await send(env, a, d)).status, 200);
  env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(d.id);
  const del = await admin.post('reports/ban', { target: d.id, days: 30, reason: 'cheat', note: 'x', op: newOp() });
  assert.deepEqual([del.status, del.body.until], [200, nowS() + 30 * DAY_S]);
  assert.equal(logRows(env, 'reports_ban')[2].detail.name, null);
});

test('LIFT: the owner\'s ban or an automatic one, once; with tell the reporters read NO VIOLATION FOUND', async () => {
  const env = fresh();
  const [a, b, c] = await players(env, 3);
  const admin = await loggedIn(env);
  assert.equal((await send(env, a, b)).status, 200);
  assert.equal((await admin.post('reports/ban', { target: b.id, days: 30, reason: 'cheat', note: 'aimbot', op: newOp() })).status, 200);
  const id = q1(env, 'SELECT id FROM player_bans').id;
  for (const [body, field] of [[{ kind: 'manual' }, 'kind'], [{ id: '1' }, 'id'], [{ id: 0 }, 'id'], [{ tell: 'yes' }, 'tell']]) {
    const r = await admin.post('bans/lift', { target: b.id, kind: 'owner', id, op: newOp(), ...body });
    assert.deepEqual([r.status, r.body.field], [400, field], JSON.stringify(body));
  }
  const wrong = await admin.post('bans/lift', { target: c.id, kind: 'owner', id, tell: true, op: newOp() });
  assert.deepEqual([wrong.status, wrong.body.err], [409, 'state'], 'not this player\'s ban');
  clock.add(MIN);
  const op = newOp();
  const r = await admin.post('bans/lift', { target: b.id, kind: 'owner', id, tell: true, note: 'the video was of someone else', op });
  assert.deepEqual([r.status, r.body.again, r.body.told], [200, false, 1]);
  assert.deepEqual(q1(env, 'SELECT lifted, lifted_at, lifted_by FROM player_bans WHERE id = ?', id), { lifted: 1, lifted_at: T0 + MIN, lifted_by: 'owner' });
  assert.deepEqual(states(env, b), [{ state: 'clear', decider: 'owner', decided: T0 + MIN, shown: T0 + MIN }]);
  assert.deepEqual(await mine(env, a), ['no_violation']);
  assert.deepEqual([(await ticket(env, b)).status, (await ticket(env, b)).body.err], [503, 'match_off'], 'no ban: on to the hosts (none here)');
  assert.equal((await admin.post('bans/lift', { target: b.id, kind: 'owner', id, tell: true, op })).body.again, true);
  const twice = await admin.post('bans/lift', { target: b.id, kind: 'owner', id, op: newOp() });
  assert.deepEqual([twice.status, twice.body.err], [409, 'state'], 'lifted already');
  const rows = logRows(env, 'bans_lift');
  assert.equal(rows.length, 1);
  assert.deepEqual([rows[0].target, rows[0].reason, rows[0].detail], [b.id, 'the video was of someone else', {
    name: 'P2', kind: 'owner', ban: id, given: T0, ends: nowS() - 60 + 30 * DAY_S, ban_reason: 'cheat', told: 1,
  }]);
  // an automatic ban, without telling: the reports stay as they are
  addReport(env, a, c, { state: 'action', decider: 'auto', decided: T0, shown: T0 });
  const auto = autoBan(env, c, { level: 1 });
  assert.equal((await ticket(env, c)).body.reason, 'aim');
  const ar = await admin.post('bans/lift', { target: c.id, kind: 'auto', id: auto, op: newOp() });
  assert.deepEqual([ar.status, ar.body.told], [200, 0]);
  assert.equal(q1(env, 'SELECT lifted FROM match_actions WHERE id = ?', auto).lifted, 1);
  assert.deepEqual(states(env, c).map((x) => x.state), ['action']);
  assert.equal((await ticket(env, c)).body.err, 'match_off');
  assert.deepEqual(logRows(env, 'bans_lift')[1].detail, { name: 'P3', kind: 'auto', ban: auto, given: T0 + MIN, ends: nowS() + DAY_S, ban_reason: 'AIM', told: 0 });
  // the detail page lists the decisions
  assert.deepEqual((await admin.get('report', { target: b.id })).body.log.map((x) => x.action), ['bans_lift', 'reports_ban']);
});

test('LIFT of an automatic ban for AIM: the score behind it goes to zero, once; no other lift touches it', async () => {
  const env = fresh();
  const [a, b, c] = await players(env, 3);
  const admin = await loggedIn(env);
  const trust = (p) => q1(env, 'SELECT t, k, low, matches FROM match_trust WHERE account = ?', p.id);
  const low = { t: 10.8, k: 2, low: 1, matches: 4 };
  for (const p of [a, b, c]) q(env, 'INSERT INTO match_trust (account, t, k, low, matches, updated) VALUES (?, 10.8, 2, 1, 4, 0)', p.id);
  const id = autoBan(env, a);
  const op = newOp();
  assert.equal((await admin.post('bans/lift', { target: a.id, kind: 'auto', id, op })).body.again, false);
  assert.deepEqual(trust(a), { t: 0, k: 0, low: 0, matches: 4 });
  // (the same press again changes nothing: what his matches brought since stays)
  q(env, 'UPDATE match_trust SET t = 3, low = 1 WHERE account = ?', a.id);
  assert.equal((await admin.post('bans/lift', { target: a.id, kind: 'auto', id, op })).body.again, true);
  assert.equal(trust(a).t, 3);
  const flood = autoBan(env, b);
  q(env, "UPDATE match_actions SET reason = 'FLOOD' WHERE id = ?", flood);
  assert.equal((await admin.post('bans/lift', { target: b.id, kind: 'auto', id: flood, op: newOp() })).status, 200);
  assert.deepEqual(trust(b), low, 'another reason');
  assert.equal((await admin.post('reports/ban', { target: c.id, days: 1, reason: 'cheat', note: 'x', op: newOp() })).status, 200);
  assert.equal((await admin.post('bans/lift', { target: c.id, kind: 'owner', id: q1(env, 'SELECT id FROM player_bans').id, op: newOp() })).status, 200);
  assert.deepEqual(trust(c), low, 'one of the owner\'s');
});

test('LIFT with tell: only the reports the lifted ban decided read NO VIOLATION FOUND; another ban\'s stay ACTION TAKEN', async () => {
  const env = fresh();
  const [a, b, c] = await players(env, 3);
  const admin = await loggedIn(env);
  // the owner bans b for his chat, from a's report (it reads ACTION TAKEN)
  assert.equal((await send(env, a, b, { reason: 'abuse_chat', ctx: 'chat', ctx_id: '' })).status, 200);
  assert.equal((await admin.post('reports/ban', { target: b.id, days: 30, reason: 'abuse_chat', note: 'insults', op: newOp() })).status, 200);
  const owned = q1(env, 'SELECT id FROM player_bans').id;
  // then the automatic check bans him for aim from c's report (as src/reports.js writes it: the
  // ban's at is its reports' decided), and the referee bans him once more on its own
  clock.add(MIN);
  addReport(env, c, b, { state: 'action', decider: 'auto', decided: Date.now(), shown: Date.now() });
  const aim = autoBan(env, b, { at: Date.now(), level: 1 });
  const referee = Number(env.DB.db
    .prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES ('q-r:t:0', ?, ?, 'FLOOD', 2, 0, 'kick', 'q-r')")
    .run(b.id, Date.now()).lastInsertRowid);
  const reasons = () => q(env, 'SELECT reason, state FROM reports WHERE target = ? ORDER BY id', b.id).map((x) => `${x.reason} ${x.state}`);
  assert.deepEqual(reasons(), ['abuse_chat action', 'cheat action']);
  clock.add(MIN);
  // the referee's ban decided no report: lifting it with tell tells nobody
  const r0 = await admin.post('bans/lift', { target: b.id, kind: 'auto', id: referee, tell: true, op: newOp() });
  assert.deepEqual([r0.status, r0.body.told, reasons()], [200, 0, ['abuse_chat action', 'cheat action']]);
  // the AIM ban: c's cheat report only; a's chat report stays ACTION TAKEN (the owner's ban holds)
  const r1 = await admin.post('bans/lift', { target: b.id, kind: 'auto', id: aim, tell: true, op: newOp() });
  assert.deepEqual([r1.status, r1.body.told, reasons()], [200, 1, ['abuse_chat action', 'cheat clear']]);
  assert.deepEqual([await mine(env, a), await mine(env, c)], [['action'], ['no_violation']]);
  assert.equal(logRows(env, 'bans_lift')[1].detail.told, 1);
  // the owner's ban: a's report now
  const r2 = await admin.post('bans/lift', { target: b.id, kind: 'owner', id: owned, tell: true, op: newOp() });
  assert.deepEqual([r2.status, r2.body.told, reasons()], [200, 1, ['abuse_chat clear', 'cheat clear']]);
  assert.deepEqual(await mine(env, a), ['no_violation']);
});

test('LIFT with tell of the owner\'s ban while an automatic ban holds: only the owner\'s ban\'s reports read NO VIOLATION FOUND', async () => {
  const env = fresh();
  const [a, b, c] = await players(env, 3);
  const admin = await loggedIn(env);
  // the owner bans b for his chat, from a's report; then the automatic check bans him for aim from
  // c's report (the ban's at is its reports' decided)
  assert.equal((await send(env, a, b, { reason: 'abuse_chat', ctx: 'chat', ctx_id: '' })).status, 200);
  assert.equal((await admin.post('reports/ban', { target: b.id, days: 30, reason: 'abuse_chat', note: 'insults', op: newOp() })).status, 200);
  const owned = q1(env, 'SELECT id FROM player_bans').id;
  clock.add(MIN);
  addReport(env, c, b, { state: 'action', decider: 'auto', decided: Date.now(), shown: Date.now() });
  const aim = autoBan(env, b, { at: Date.now(), level: 1 });
  const reasons = () => q(env, 'SELECT reason, state FROM reports WHERE target = ? ORDER BY id', b.id).map((x) => `${x.reason} ${x.state}`);
  clock.add(MIN);
  // the owner's ban first: a's chat report only; c's cheat report stays ACTION TAKEN (the AIM ban holds)
  const r1 = await admin.post('bans/lift', { target: b.id, kind: 'owner', id: owned, tell: true, op: newOp() });
  assert.deepEqual([r1.status, r1.body.told, reasons()], [200, 1, ['abuse_chat clear', 'cheat action']]);
  assert.deepEqual([await mine(env, a), await mine(env, c)], [['no_violation'], ['action']]);
  assert.equal(logRows(env, 'bans_lift')[0].detail.told, 1);
  // then the AIM ban: c's report
  const r2 = await admin.post('bans/lift', { target: b.id, kind: 'auto', id: aim, tell: true, op: newOp() });
  assert.deepEqual([r2.status, r2.body.told, reasons()], [200, 1, ['abuse_chat clear', 'cheat clear']]);
  assert.deepEqual(await mine(env, c), ['no_violation']);
});

test("the AUDIT LOG has words for every decision of REPORTS and for everything its detail holds", async () => {
  const env = fresh();
  const [a, b, c] = await players(env, 3);
  const admin = await loggedIn(env);
  addReport(env, a, b);
  addReport(env, a, c);
  give(env, c, 20);
  await challenge(env, c, [], { fee: 10 });
  assert.equal((await admin.post('reports/clear', { target: b.id, note: 'fine', op: newOp() })).status, 200);
  assert.equal((await admin.post('reports/ban', { target: c.id, days: 3, reason: 'name', note: 'a bad name', op: newOp() })).status, 200);
  const id = q1(env, 'SELECT id FROM player_bans WHERE account = ?', c.id).id;
  assert.equal((await admin.post('bans/lift', { target: c.id, kind: 'owner', id, tell: true, op: newOp() })).status, 200);
  const keys = new Set();
  for (const action of ['reports_clear', 'reports_ban', 'bans_lift']) {
    const rows = logRows(env, action);
    assert.equal(rows.length, 1, action);
    for (const [k, v] of Object.entries(rows[0].detail)) if (v !== null) keys.add(k);
  }
  assert.deepEqual([...keys].sort(), ['ban', 'ban_reason', 'days', 'ends', 'given', 'in_room', 'kind', 'name', 'reports', 'told']);
  // (the panel's tables, ui/panel.js: ACTIONS, ACTION_LOOK and DETAIL_KEYS)
  const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');
  const part = (name, open, close) => {
    const m = new RegExp(`\\n  const ${name} = \\${open}\\n([\\s\\S]*?)\\n  \\${close};\\n`).exec(js);
    assert.ok(m, `${name} was found in panel.js`);
    return m[1];
  };
  const actions = Object.fromEntries([...part('ACTIONS', '[', ']').matchAll(/\['([a-z_]+)', '([^']+)'\]/g)].map((x) => [x[1], x[2]]));
  const looks = new Set([...part('ACTION_LOOK', '{', '}').matchAll(/^ {4}([a-z_]+): \['/gm)].map((x) => x[1]));
  const words = Object.fromEntries([...part('DETAIL_KEYS', '{', '}').matchAll(/^ {4}(\w+): '([^']+)',$/gm)].map((x) => [x[1], x[2]]));
  for (const action of ['reports_clear', 'reports_ban', 'bans_lift']) assert.ok(actions[action] && looks.has(action), action);
  assert.deepEqual([...keys].filter((k) => !words[k]), [], 'a detail without words on the AUDIT LOG');
});
