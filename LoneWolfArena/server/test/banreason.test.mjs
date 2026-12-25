// A banned player is told why (README.txt REPORTS; src/match.js standingOf): the ticket's 403
// "banned" carries until and level as before, and the reason, from the automatic ban
// (match_actions) or the owner's (player_bans, the admin panel's REPORTS), whichever lasts longer.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { earlierBans, standingOf } from '../src/match.js';
import { MIN, T0, audit, challenge, clock, give, makeEnv, makeKeys, players, post, q, q1, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());

const DAY_S = 86400;
const nowS = () => Math.floor(Date.now() / 1000);
const ticket = (env, p, body = { proto: PROTO, numbers: NUMBERS_V, q: 'q-x', mode: 1 }) => post(env, p, '/v1/match/ticket', body);
let n = 0;
const auto = (env, p, o) =>
  env.DB.db
    .prepare('INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room, lifted) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)')
    .run(`x-${++n}`, p.id, o.at ?? Date.now(), o.reason ?? 'AIM', o.level ?? 1, o.until, '', '', o.lifted ?? 0);
const owner = (env, p, o) =>
  env.DB.db
    .prepare("INSERT INTO player_bans (account, at, until, reason, admin, op, lifted) VALUES (?, ?, ?, ?, 'owner', ?, ?)")
    .run(p.id, o.at ?? Date.now(), o.until, o.reason ?? 'name', `op-${++n}`, o.lifted ?? 0);

test('standingOf: the ban that lasts longer; for good wins; the same end: the newer one; only bans that hold', () => {
  const now = 1000;
  const a = (until, at = 1, reason = 'AIM', level = 2) => ({ until, at, reason, level });
  const o = (until, at = 1, reason = 'abuse_chat') => ({ until, at, reason });
  assert.equal(standingOf(null, null, now), null);
  assert.deepEqual(standingOf(a(2000), null, now), { until: 2000, level: 2, reason: 'aim' });
  for (const r of ['BAD_MESSAGE', 'TOO_BIG', 'FLOOD', 'IMPOSSIBLE']) assert.equal(standingOf(a(2000, 1, r), null, now).reason, 'tamper', r);
  assert.deepEqual(standingOf(null, o(0), now), { until: 0, level: 0, reason: 'abuse_chat' });
  assert.deepEqual(standingOf(a(2000), o(3000), now), { until: 3000, level: 0, reason: 'abuse_chat' });
  assert.deepEqual(standingOf(a(4000), o(3000), now), { until: 4000, level: 2, reason: 'aim' });
  assert.deepEqual(standingOf(a(0), o(9e9), now), { until: 0, level: 2, reason: 'aim' }, 'for good beats any end');
  assert.deepEqual(standingOf(a(9e9), o(0), now), { until: 0, level: 0, reason: 'abuse_chat' });
  assert.equal(standingOf(a(0, 5), o(0, 6), now).reason, 'abuse_chat', 'both for good: the newer');
  assert.equal(standingOf(a(0, 7), o(0, 6), now).reason, 'aim');
  assert.equal(standingOf(a(2000, 7), o(2000, 6), now).reason, 'aim', 'the same end: the newer');
  assert.equal(standingOf(a(1000), o(999), now), null, 'ended ones hold nothing');
  assert.equal(standingOf({ ...a(0), level: 0 }, null, now), null, 'a kick only (level 0) is no ban');
  assert.equal(standingOf({ level: null, until: null, reason: null, at: null, low: 1 }, null, now), null, 'no automatic ban');
});

test('the ticket: 403 banned with until, level and reason; the owner\'s bans count, the longer wins; lifted or ended ones do not', async () => {
  const env = makeEnv();
  const [a, b, c, d, e, f] = await players(env, 6);
  auto(env, a, { reason: 'AIM', level: 1, until: nowS() + DAY_S });
  const r = await ticket(env, a);
  assert.equal(r.status, 403);
  assert.deepEqual(r.body, { ok: false, err: 'banned', until: nowS() + DAY_S, level: 1, reason: 'aim', now: Date.now() }, 'until and level as before, and the reason');
  auto(env, b, { reason: 'FLOOD', level: 2, until: nowS() + 7 * DAY_S });
  assert.deepEqual((await ticket(env, b)).body.reason, 'tamper');
  owner(env, c, { until: 0, reason: 'name' });
  const g = await ticket(env, c);
  assert.deepEqual([g.status, g.body.until, g.body.level, g.body.reason], [403, 0, 0, 'name'], 'the owner\'s ban for good');
  // the longer wins
  auto(env, d, { level: 1, until: nowS() + DAY_S });
  owner(env, d, { until: nowS() + 7 * DAY_S, reason: 'abuse_voice' });
  const dd = (await ticket(env, d)).body;
  assert.deepEqual([dd.until, dd.level, dd.reason], [nowS() + 7 * DAY_S, 0, 'abuse_voice']);
  auto(env, e, { level: 3, until: 0 });
  owner(env, e, { until: nowS() + 30 * DAY_S, reason: 'other' });
  const ee = (await ticket(env, e)).body;
  assert.deepEqual([ee.until, ee.level, ee.reason], [0, 3, 'aim']);
  // lifted and ended bans hold nothing; a banned phone may still leave
  owner(env, f, { until: 0, reason: 'cheat', lifted: 1 });
  owner(env, f, { until: nowS(), reason: 'cheat' });
  auto(env, f, { level: 1, until: 0, lifted: 1 });
  const free = await ticket(env, f);
  assert.deepEqual([free.status, free.body.err], [503, 'match_off'], 'no ban: on to the hosts (none here)');
  const left = await ticket(env, c, { leave: true });
  assert.deepEqual([left.status, left.body.left], [200, true]);
});

test('RESTORE COINS: the coins move, and the old account\'s bans move with them, with their reasons and ends; once', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 0 });
  const [old, me, host, next] = await players(env, 4);
  give(env, old, 100, 50);
  const tid = await challenge(env, host);
  const past = Date.now() - 3 * DAY_S * 1000;
  auto(env, old, { level: 1, reason: 'AIM', at: past, until: nowS() - 2 * DAY_S });      // ended, and it counts for the next one's number
  auto(env, old, { level: 2, reason: 'FLOOD', at: past + 5, until: nowS() + 4 * DAY_S });
  auto(env, old, { level: 3, at: past + 6, until: 0, lifted: 1 });
  owner(env, old, { until: nowS() + 30 * DAY_S, reason: 'cheat', at: past + 7 });
  owner(env, old, { until: nowS() - 1, reason: 'name' });
  owner(env, old, { until: 0, reason: 'other', lifted: 1 });
  const of = (p) => [
    q(env, 'SELECT level, reason, at, until, lifted FROM match_actions WHERE account = ? ORDER BY id', p.id),
    q(env, 'SELECT reason, at, until, admin, lifted FROM player_bans WHERE account = ? ORDER BY id', p.id),
  ];
  const kept = [
    [{ level: 1, reason: 'AIM', at: past, until: nowS() - 2 * DAY_S, lifted: 0 }, { level: 2, reason: 'FLOOD', at: past + 5, until: nowS() + 4 * DAY_S, lifted: 0 }],
    [{ reason: 'cheat', at: past + 7, until: nowS() + 30 * DAY_S, admin: 'owner', lifted: 0 }],
  ];
  const had = { me: wallet(env, me), old: wallet(env, old) };
  const code = (await post(env, old, '/v1/recovery/new', {})).body.recovery;
  assert.equal((await ticket(env, me)).body.err, 'match_off', 'no ban yet: on to the hosts (none here)');
  assert.equal((await post(env, me, '/v1/recover', { code })).status, 200);
  assert.deepEqual(of(me), kept);
  assert.equal(wallet(env, me).coins, q1(env, 'SELECT coins FROM accounts WHERE id = ?', me.id).coins);
  assert.ok(wallet(env, me).coins >= had.me.coins + 50, 'the coins came');
  const end = nowS() + 30 * DAY_S;
  for (const [what, r] of [
    ['the ticket', await ticket(env, me)],
    ['a paid room made', await post(env, me, '/v1/t/create', { code: '345678', name: 'ROOM', size: 1, fee: 10 })],
    ['a paid room joined', await post(env, me, `/v1/t/${tid}/join`, {})],
  ]) assert.deepEqual([r.status, r.body.err, r.body.until, r.body.level, r.body.reason], [403, 'banned', end, 0, 'cheat'], what);
  assert.equal(await earlierBans(env, me.id), 2, 'the next one is the third');
  // the same call again: the code is used up, and no ban is there twice
  assert.equal((await post(env, me, '/v1/recover', { code })).status, 404);
  assert.deepEqual(of(me), kept);
  // and on to one more phone
  clock.add(MIN);
  const more = (await post(env, me, '/v1/recovery/new', {})).body.recovery;
  assert.equal((await post(env, next, '/v1/recover', { code: more })).status, 200);
  assert.deepEqual(of(next), kept);
  assert.equal((await ticket(env, next)).body.err, 'banned');
  audit(env);
  clock.set(T0);
});

test('a ban for good stays the one that holds when a shorter automatic one is written after it, as a restored account\'s', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 0 });
  const [old, me] = await players(env, 2);
  give(env, old, 10, 0);
  auto(env, me, { level: 3, reason: 'AIM', until: 0 });
  auto(env, old, { level: 1, reason: 'FLOOD', until: nowS() + DAY_S });
  const code = (await post(env, old, '/v1/recovery/new', {})).body.recovery;
  assert.equal((await post(env, me, '/v1/recover', { code })).status, 200);
  assert.equal(q(env, 'SELECT id FROM match_actions WHERE account = ? AND lifted = 0', me.id).length, 2, 'both are his now');
  const told = (b) => [b.err, b.until, b.level, b.reason];
  assert.deepEqual(told((await ticket(env, me)).body), ['banned', 0, 3, 'aim'], 'for good, not the day that came with the coins');
  clock.add(2 * DAY_S * 1000);
  assert.deepEqual(told((await ticket(env, me)).body), ['banned', 0, 3, 'aim'], 'nor is it over when the short one is');
  clock.set(T0);
});
