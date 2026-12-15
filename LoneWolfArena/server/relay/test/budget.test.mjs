// The relay's daily budget (src/hub.js: limitsOf, spend, spent, cut), only with the Worker secret
// RELAY_LIMITS. The numbers here are the tests' own: the live ones are in the secret only.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { RATE_PER_S, istDay, limitsOf } from '../src/hub.js';
import { ROOT } from '../src/mqtt.js';
import { MIN, SEC, T0, clock, makeEnv, makeKeys, players } from '../../test/helpers.mjs';
import { Client, FakeCtx, PINGREQ, makeHubFor, publish, subscribePacket } from './fakes.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(6);
});
after(() => clock.restore());

const R = (t) => `${ROOT}/${t}`;
const DAY = 24 * 3600 * SEC;
const IST = 330 * MIN;
const CONNACK_OK = [{ type: 2, body: [0, 0] }];
const CONNACK_REFUSED = [{ type: 2, body: [0, 5] }];
const USED_UP = 'wa-relay: an account used up its daily budget';

// A database with `n` accounts and a hub on it; limits: the secret's value (an object is sent as
// JSON, a text as it is, undefined: no secret).
async function setup(limits, n = 2) {
  clock.set(T0);
  const vars = limits === undefined ? {} : { RELAY_LIMITS: typeof limits === 'string' ? limits : JSON.stringify(limits) };
  const env = makeEnv(vars);
  const ps = await players(env, n, 'B');
  const ctx = new FakeCtx();
  const hub = await makeHubFor(env, ctx);
  return { env, ps, hub, ctx };
}

async function online(hub, p) {
  const c = new Client(hub);
  assert.deepEqual(await c.login(p), CONNACK_OK);
  return c;
}

// The lines the code writes to console.error while fn runs.
async function logged(fn) {
  const lines = [];
  const was = console.error;
  console.error = (...a) => lines.push(a.join(' '));
  try {
    await fn();
  } finally {
    console.error = was;
  }
  return lines;
}

// How many statements the database is given from now on.
function d1Count(env) {
  const prepare = env.DB.prepare.bind(env.DB);
  let n = 0;
  env.DB.prepare = (sql) => {
    n++;
    return prepare(sql);
  };
  return () => n;
}

const rows = (ctx) => ctx.storage.sql.exec('SELECT id, day, n FROM budget ORDER BY id').toArray();
const writes = (ctx) => ctx.storage.sql.log.filter((x) => /INSERT INTO budget/.test(x)).length;
const nextIstDay = (ms) => (istDay(ms) + 1) * DAY - IST; // the first ms of the next IST day

describe('the daily budget', () => {
  test('limitsOf: the secret\'s JSON; no secret: none; a secret that cannot be read: none, and one line in the log without its value', async () => {
    assert.equal(limitsOf({}), null);
    assert.equal(limitsOf({ RELAY_LIMITS: ' ' }), null);
    assert.equal(limitsOf(undefined), null);
    assert.deepEqual(limitsOf({ RELAY_LIMITS: '{"day": 40, "save": 7}' }), { day: 40, save: 7 });
    assert.deepEqual(limitsOf({ RELAY_LIMITS: '{"day": 40, "save": 100}' }), { day: 40, save: 40 }, 'save at most day');
    const dflt = limitsOf({ RELAY_LIMITS: '{"day": 40}' });
    assert.ok(dflt.day === 40 && dflt.save >= 1 && dflt.save < 40, 'without save: written down several times a day');
    for (const bad of ['nope', '[]', 'null', '7', '{"day": 0}', '{"day": -5}', '{"day": 1.5}', '{"day": "40"}', '{"day": 40, "save": 0}', '{"save": 3}']) {
      assert.equal(limitsOf({ RELAY_LIMITS: bad }), undefined, bad);
    }
    let hub;
    const lines = await logged(async () => {
      ({ hub } = await setup('{"day": "abc-the-value"}'));
    });
    assert.equal(hub.lim, null);
    assert.deepEqual(lines, ['wa-relay: RELAY_LIMITS cannot be read: no daily budget']);
  });

  test('no secret: no budget, nothing counted, nothing written, nothing logged', async () => {
    const { ps, hub, ctx } = await setup(undefined, 1);
    assert.equal(hub.lim, null);
    const a = await online(hub, ps[0]);
    clock.add(SEC); // the CONNECT counts against the second's packets
    const lines = await logged(async () => {
      for (let s = 0; s < 40; s++) {
        await a.send(Uint8Array.from(Array.from({ length: RATE_PER_S }, () => [...PINGREQ]).flat()));
        clock.add(SEC);
      }
    });
    assert.equal(a.closed, false);
    assert.equal(a.take().length, 40 * RATE_PER_S, 'a PINGRESP for each');
    assert.deepEqual([rows(ctx), writes(ctx), lines], [[], 0, []]);
    assert.deepEqual(await new Client(hub).login(ps[0]), CONNACK_OK);
  });

  test('past the budget every socket of the account closes and its logins are refused until the next IST day; the others go on', async () => {
    const { env, ps, hub } = await setup({ day: 30, save: 10 }, 2);
    const [a, b] = ps;
    const a1 = await online(hub, a);
    clock.add(SEC);
    const a2 = await online(hub, a);
    const b1 = await online(hub, b);
    await b1.send(subscribePacket(1, R('lobby')));
    b1.take();
    // the packets a sends: one each, also glued in one message; a message without a whole packet: one
    await a1.send(subscribePacket(1, R('lobby'))); // 1 (the CONNECT does not count)
    for (let i = 0; i < 9; i++) await a1.send(PINGREQ); // 10
    await a2.send(Uint8Array.from([...PINGREQ, ...PINGREQ, ...PINGREQ])); // 13
    const card = publish(R('lobby'), 'hello');
    await a2.send(card.subarray(0, 3)); // 14: no whole packet
    await a2.send(card.subarray(3)); // 15: the publish
    assert.deepEqual(b1.publishes(), ['lobby=hello']);
    for (let i = 0; i < 15; i++) await a1.send(PINGREQ); // 30
    assert.deepEqual([a1.closed, a2.closed], [false, false], 'the budget itself is allowed');
    const lines = await logged(() => a2.send(PINGREQ)); // 31
    assert.deepEqual([a1.closed, a2.closed, b1.closed], [true, true, false]);
    assert.deepEqual(lines, [USED_UP]);
    assert.ok(!lines.join('').includes(a.id), 'no account id in the log');
    // its logins are refused, without asking the database; b goes on
    const reads = d1Count(env);
    assert.deepEqual(await new Client(hub).login(a), CONNACK_REFUSED);
    assert.equal(reads(), 0);
    const b2 = await online(hub, b);
    await b2.send(publish(R('lobby'), 'still here'));
    assert.deepEqual(b1.publishes(), ['lobby=still here']);
    // the next day (IST midnight) it is in again
    const midnight = nextIstDay(Date.now());
    clock.set(midnight - SEC);
    assert.deepEqual(await new Client(hub).login(a), CONNACK_REFUSED);
    clock.set(midnight);
    const again = await online(hub, a);
    await again.send(PINGREQ);
    assert.equal(again.closed, false);
  });

  test('the counts are written down every "save" packets and once past the budget; a hub that was evicted goes on from them', async () => {
    const { env, ps, ctx } = await setup({ day: 50, save: 10 }, 1);
    const [a] = ps;
    const today = istDay(Date.now());
    const s = await online(await makeHubFor(env, ctx), a);
    for (let i = 0; i < 25; i++) await s.send(PINGREQ);
    assert.deepEqual(rows(ctx), [{ id: a.id, day: today, n: 20 }]);
    assert.equal(writes(ctx), 2);
    // evicted: a new hub on the same storage and sockets forgets the 5 not written down
    s.hub = await makeHubFor(env, ctx);
    for (let i = 0; i < 30; i++) await s.send(PINGREQ); // 20 + 30 = 50
    assert.equal(s.closed, false);
    await logged(() => s.send(PINGREQ)); // 51
    assert.equal(s.closed, true);
    assert.deepEqual(rows(ctx), [{ id: a.id, day: today, n: 51 }]);
    assert.equal(writes(ctx), 2 + 3 + 1);
    // evicted again: still refused
    assert.deepEqual(await new Client(await makeHubFor(env, ctx)).login(a), CONNACK_REFUSED);
  });

  test('a refused login or one to another account costs nothing; the retention run deletes the counts of the days before', async () => {
    const { ps, hub, ctx } = await setup({ day: 30, save: 5 }, 2);
    const [a, b] = ps;
    // a stranger's CONNECTs with a's id: refused, nothing counted or kept
    for (let i = 0; i < 5; i++) assert.deepEqual(await new Client(hub).login(b, { user: a.id }), CONNACK_REFUSED);
    assert.deepEqual([rows(ctx), hub.budget.size], [[], 0]);
    const s = await online(hub, a);
    for (let i = 0; i < 12; i++) await s.send(PINGREQ);
    assert.equal(rows(ctx).length, 1);
    clock.set(nextIstDay(Date.now()) + MIN);
    await hub.alarm(); // the retention run (due an hour after the start)
    assert.deepEqual([rows(ctx), hub.budget.size], [[], 0]);
    await s.send(PINGREQ);
    assert.equal(s.closed, false, 'a new day: the count starts again');
  });
});
