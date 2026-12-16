// A banned player is told why (README.txt REPORTS; src/match.js standingOf): the ticket's 403
// "banned" carries until and level as before, and the reason, from the automatic ban
// (match_actions) or the owner's (player_bans, the admin panel's REPORTS), whichever lasts longer.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { standingOf } from '../src/match.js';
import { T0, clock, makeEnv, makeKeys, players, post } from './helpers.mjs';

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
