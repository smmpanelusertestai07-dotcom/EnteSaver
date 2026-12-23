// The relay's daily budget (src/hub.js: limitsOf, spend, spent, cut), only with the Worker secret
// RELAY_LIMITS. The numbers here are the tests' own: the live ones are in the secret only. (What the
// rows of the hub's storage count in it: limits.test.mjs.)
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { RATE_PER_S, WRITE_COST, istDay, limitsOf } from '../src/hub.js';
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
const W = WRITE_COST; // each time a socket's count is written down: the row that takes counts as well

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
  test('limitsOf: the secret\'s JSON; no secret: none; a secret that cannot be read: none, and one line in the log (once per isolate) without its value', async () => {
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
    let hub, again;
    const lines = await logged(async () => {
      const { env } = ({ hub } = await setup('{"day": "abc-the-value"}'));
      again = await makeHubFor(env, new FakeCtx()); // a hub made again in the same isolate (it woke)
    });
    assert.deepEqual([hub.lim, again.lim], [null, null]);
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
    assert.deepEqual(Object.keys(a.ws.att).sort(), ['at', 'id', 'subs'], 'the attachment as without a budget');
    assert.deepEqual(await new Client(hub).login(ps[0]), CONNACK_OK);
  });

  test('past the budget every socket of the account closes and its logins are refused until the next IST day; the others go on', async () => {
    const { env, ps, hub } = await setup({ day: 30 + 2 * W, save: 10 }, 2); // (a1 writes its count down twice)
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

  test('a hub that wakes (a new one on the same storage and sockets) goes on from what each socket counted: the account is refused exactly past its budget', async () => {
    const { env, ps, ctx } = await setup({ day: 40 + 3 * W, save: 10 }, 2);
    const [a, b] = ps;
    const today = istDay(Date.now());
    let hub = await makeHubFor(env, ctx);
    const s1 = await online(hub, a);
    const s2 = await online(hub, a);
    const o = await online(hub, b);
    const mine = () => rows(ctx).filter((r) => r.id === a.id);
    // bursts below "save", the hub waking after each one
    const burst = async (s, n) => {
      for (let i = 0; i < n; i++) await s.send(PINGREQ);
      hub = await makeHubFor(env, ctx);
      for (const c of [s1, s2, o]) c.hub = hub;
    };
    await burst(s1, 7); // 7
    await burst(s2, 9); // 16
    assert.deepEqual(mine(), [], 'nothing written down yet');
    await burst(s1, 9); // 25: s1 wrote down 10
    await burst(s2, 9); // 34: s2 wrote down 10
    await burst(o, 30); // the other account's own
    await burst(s1, 6); // 40: s1 wrote down 10 more
    assert.deepEqual(mine(), [{ id: a.id, day: today, n: 30 + 3 * W }]);
    assert.deepEqual([s1.ws.att.u, s2.ws.att.u], [2, 8], 'the rest is in the sockets\' attachments');
    assert.deepEqual([s1.closed, s2.closed], [false, false], 'the budget itself is allowed');
    const lines = await logged(() => s2.send(PINGREQ)); // 41
    assert.deepEqual([s1.closed, s2.closed, o.closed], [true, true, false]);
    assert.deepEqual(lines, [USED_UP]);
    assert.deepEqual(mine(), [{ id: a.id, day: today, n: 41 + 5 * W }], 'each socket wrote its count down as it closed');
    // the hub wakes again: still refused; the other account goes on
    hub = await makeHubFor(env, ctx);
    assert.deepEqual(await new Client(hub).login(a), CONNACK_REFUSED);
    o.hub = hub;
    await o.send(PINGREQ);
    assert.equal(o.closed, false);
  });

  test('a socket the phone closes, or one that breaks, writes its count down; the account goes on from it', async () => {
    const { env, ps, hub, ctx } = await setup({ day: 20 + 3 * W, save: 10 }, 1);
    const [a] = ps;
    const today = istDay(Date.now());
    const s1 = await online(hub, a);
    const s2 = await online(hub, a);
    for (let i = 0; i < 7; i++) await s1.send(PINGREQ);
    for (let i = 0; i < 3; i++) await s2.send(PINGREQ);
    assert.deepEqual(rows(ctx), []);
    await hub.webSocketClose(s1.ws);
    assert.deepEqual(rows(ctx), [{ id: a.id, day: today, n: 7 + W }]);
    const woken = await makeHubFor(env, ctx);
    await woken.webSocketError(s2.ws);
    assert.deepEqual(rows(ctx), [{ id: a.id, day: today, n: 10 + 2 * W }]);
    const s3 = await online(woken, a);
    for (let i = 0; i < 10; i++) await s3.send(PINGREQ); // 20, written down
    assert.equal(s3.closed, false);
    await logged(() => s3.send(PINGREQ)); // 21
    assert.equal(s3.closed, true);
    assert.deepEqual(rows(ctx), [{ id: a.id, day: today, n: 21 + 4 * W }]);
  });

  test('sockets the runtime does not list as the hub wakes still add what they counted before, once', async () => {
    const { env, ps, ctx } = await setup({ day: 30 + 2 * W, save: 10 }, 1);
    const [a] = ps;
    let hub = await makeHubFor(env, ctx);
    const [s1, s2, s3] = [await online(hub, a), await online(hub, a), await online(hub, a)];
    for (const s of [s1, s2, s3]) for (let i = 0; i < 8; i++) await s.send(PINGREQ); // 24, nothing written down
    hub = await makeHubFor(env, ctx);
    for (const s of [s1, s2, s3]) s.hub = hub;
    const list = ctx.getWebSockets;
    ctx.getWebSockets = () => list.call(ctx).filter((w) => w === s1.ws);
    await s1.send(PINGREQ); // 25
    ctx.getWebSockets = list;
    await hub.webSocketClose(s3.ws); // its 8 written down
    for (let i = 0; i < 5; i++) await s2.send(PINGREQ); // 30 (s2 wrote down 10)
    assert.deepEqual([s1.closed, s2.closed], [false, false]);
    await logged(() => s1.send(PINGREQ)); // 31
    assert.deepEqual([s1.closed, s2.closed], [true, true]);
    assert.deepEqual(rows(ctx).map((r) => r.n), [31 + 4 * W], 's1 and s2 wrote theirs down');
  });

  test('a login that waits for the database while the account\'s other socket uses up the budget is refused', async () => {
    const { env, ps, hub } = await setup({ day: 30, save: 10 }, 2);
    const [a] = ps;
    const a1 = await online(hub, a);
    // the next login's account read waits until a1 is past the budget
    let open;
    const gate = new Promise((r) => {
      open = r;
    });
    const prepare = env.DB.prepare.bind(env.DB);
    env.DB.prepare = (sql) => {
      const st = prepare(sql);
      if (!/^SELECT pk FROM accounts/.test(sql)) return st;
      return { bind: (...v) => ({ first: async () => (await gate, st.bind(...v).first()) }) };
    };
    const late = new Client(hub);
    const answer = late.login(a);
    for (let i = 0; i < 31; i++) await a1.send(PINGREQ);
    assert.equal(a1.closed, true, 'past the budget');
    open();
    assert.deepEqual(await answer, CONNACK_REFUSED);
    assert.equal(late.closed, true);
  });

  test('a message\'s packets are counted in the socket\'s attachment once, at the end of the message, not once a packet', async () => {
    const { ps, hub } = await setup({ day: 1000, save: 50 }, 1);
    const a = await online(hub, ps[0]);
    const saves = () => a.ws.saves;
    let was = saves();
    await a.send(Uint8Array.from(Array.from({ length: 10 }, () => [...PINGREQ]).flat()));
    assert.deepEqual([saves() - was, a.ws.att.u], [1, 10]);
    was = saves();
    await a.send(PINGREQ, PINGREQ, PINGREQ);
    assert.deepEqual([saves() - was, a.ws.att.u], [3, 13], 'one a message');
    // past save packets the count is written down (and the attachment saved) on the way
    was = saves();
    await a.send(Uint8Array.from(Array.from({ length: 45 }, () => [...PINGREQ]).flat()));
    assert.deepEqual([saves() - was, a.ws.att.u], [2, 8], 'written down at 50, then 8 more');
    assert.equal(a.closed, false);
  });

  test('a refused login or one to another account costs nothing; the retention run deletes the counts of the days before', async () => {
    const { ps, hub, ctx } = await setup({ day: 30 + 2 * W, save: 5 }, 2);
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
