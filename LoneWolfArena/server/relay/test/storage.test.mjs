// The hub without its storage (src/hub.js stored): it does not answer, as past the free plan's rows of
// a day. Live messages, sign-ins and the budget go on; nothing is stored; once it answers again,
// so does everything else.
import assert from 'node:assert/strict';
import { beforeEach, describe, test } from 'node:test';
import { clock, makeEnv, makeKeys, players, setCfg, T0 } from '../../test/helpers.mjs';
import { PRUNE_EVERY, RECHECK_EVERY, STORE_REST } from '../src/hub.js';
import { ROOT } from '../src/mqtt.js';
import { Client, FakeCtx, makeHubFor, publish, PINGREQ, subscribePacket } from './fakes.mjs';

const R = (t) => `${ROOT}/${t}`;
const logged = [];
let env, ps, hub, ctx, sql;
beforeEach(async (t) => {
  clock.set(T0);
  logged.length = 0;
  t.mock.method(console, 'error', (...a) => logged.push(a.join(' ')));
  await makeKeys(4);
});
async function start(vars = {}) {
  env = makeEnv(vars);
  ps = await players(env, 4, 'S');
  ctx = new FakeCtx();
  sql = ctx.storage.sql;
}
async function phone(p) {
  const c = new Client(hub);
  assert.deepEqual((await c.login(p)).map((x) => [x.type, x.body[1]]), [[2, 0]], 'signed in');
  return c;
}
const cards = () => sql.db.prepare('SELECT topic FROM retained ORDER BY topic').all().map((r) => r.topic.replace(`${ROOT}/`, ''));
const counts = () => sql.db.prepare('SELECT id, n FROM budget').all().map((r) => [r.id, r.n]);

describe('the storage does not answer', () => {
  test('messages, subscriptions and sign-ins go on, nothing is stored; it is asked again after STORE_REST, with one line in the log', async () => {
    await start();
    hub = await makeHubFor(env, ctx);
    const [a, b] = [await phone(ps[0]), await phone(ps[1])];
    await a.send(publish(R(`p/${ps[0].id}`), 'before', true));
    await b.send(subscribePacket(1, R('r/room'), R('p/+')));
    b.take();
    sql.broken = true;
    await a.send(publish(R('r/room'), 'shot'), publish(R(`p/${ps[0].id}`), 'card', true), publish(R(`p/${ps[0].id}`), '', true));
    assert.deepEqual(b.publishes(), ['r/room=shot', `p/${ps[0].id}=card`, `p/${ps[0].id}=`]);
    const c = await phone(ps[2]);
    await c.send(subscribePacket(1, R('p/+'), R('r/room')));
    assert.deepEqual(c.take(), [{ type: 9, body: [0, 1, 0, 0] }], 'a SUBACK and no stored message');
    await b.send(publish(R('r/room'), 'back'));
    assert.deepEqual(c.publishes(), ['r/room=back']);
    assert.deepEqual([a.closed, b.closed, c.closed], [false, false, false]);
    assert.deepEqual(logged, ['wa-relay: the hub goes on without its storage: Exceeded allowed rows written in Durable Objects free tier.']);
    // however much is sent, it is asked once every STORE_REST (and once a sign-in, for the alarm)
    const asked = sql.asked;
    for (let s = 0; s < 60; s++) {
      clock.set(Date.now() + 1000);
      await a.send(publish(R(`p/${ps[0].id}`), `card ${s}`, true), publish(R(`p/${ps[0].id}`), `card ${s}!`, true));
    }
    assert.equal(sql.asked - asked, 60000 / STORE_REST);
    assert.equal(logged.length, 1, 'still one line');
    // it answers again
    sql.broken = false;
    assert.deepEqual(cards(), [`p/${ps[0].id}`]);
    await a.send(publish(R(`p/${ps[1].id}`), 'not its own', true));
    clock.set(Date.now() + STORE_REST);
    await a.send(publish(R(`p/${ps[0].id}`), 'after', true));
    const d = await phone(ps[3]);
    await d.send(subscribePacket(1, R('p/+')));
    assert.deepEqual(d.publishes(), [`*p/${ps[0].id}=after`]);
    // the next time it does not: a line again
    sql.broken = true;
    await a.send(publish(R(`p/${ps[0].id}`), 'once more', true));
    assert.equal(logged.length, 2);
    assert.equal(a.closed, false);
  });

  test('the budget goes on counting in memory: an account is cut at its budget and refused; what an open socket counted is written down once the storage answers', async () => {
    await start({ RELAY_LIMITS: JSON.stringify({ day: 200, save: 20 }) });
    hub = await makeHubFor(env, ctx);
    const [a, b] = [await phone(ps[0]), await phone(ps[1])];
    sql.broken = true;
    let n = 0;
    for (; n < 400 && !a.closed; n++) {
      if (n % 50 === 49) clock.set(Date.now() + 1000);
      await a.send(PINGREQ);
    }
    assert.equal(n, 201, 'cut at the budget');
    assert.deepEqual((await new Client(hub).login(ps[0])).map((x) => x.body[1]), [5], 'and refused');
    for (let i = 0; i < 30; i++) await b.send(PINGREQ);
    assert.deepEqual(counts(), []);
    // the hub sleeps and wakes without its storage: the open socket's count is still known
    hub = await makeHubFor(env, ctx);
    b.hub = hub;
    await b.send(PINGREQ);
    sql.broken = false;
    clock.set(Date.now() + STORE_REST);
    await b.send(PINGREQ);
    assert.deepEqual(counts(), [[ps[1].id, 32 + 50]], '(and the row it is written in: WRITE_COST)');
  });

  test('a hub that starts without its storage takes phones and makes its tables once it answers; the alarm is set then', async () => {
    await start();
    sql.broken = true;
    hub = await makeHubFor(env, ctx);
    const [a, b] = [await phone(ps[0]), await phone(ps[1])];
    await b.send(subscribePacket(1, R('p/+')));
    b.take();
    await a.send(publish(R(`p/${ps[0].id}`), 'card', true));
    assert.deepEqual(b.publishes(), [`p/${ps[0].id}=card`]);
    assert.equal(ctx.alarm, null);
    sql.broken = false;
    clock.set(Date.now() + STORE_REST);
    await a.send(publish(R(`p/${ps[0].id}`), 'card', true));
    assert.deepEqual(cards(), [`p/${ps[0].id}`]);
    await phone(ps[2]);
    assert.equal(ctx.alarm, Date.now() + RECHECK_EVERY);
  });

  test('an alarm that could not be set is set at the next sign-in, or by the runtime calling it again', async () => {
    await start();
    hub = await makeHubFor(env, ctx);
    assert.equal(ctx.alarm, T0 + PRUNE_EVERY);
    sql.broken = true;
    await phone(ps[0]);
    assert.equal(ctx.alarm, T0 + PRUNE_EVERY, 'not moved');
    ctx.alarm = null; // (it comes)
    clock.set(T0 + PRUNE_EVERY);
    await assert.rejects(hub.alarm(), /free tier/);
    sql.broken = false;
    await phone(ps[1]);
    assert.equal(ctx.alarm, Date.now() + RECHECK_EVERY);
    ctx.alarm = null;
    clock.set(Date.now() + RECHECK_EVERY);
    await hub.alarm();
    assert.equal(ctx.alarm, Date.now() + RECHECK_EVERY);
  });

  test('with the check of used passwords on, a sign-in needs the storage: without it the socket closes with 1011 and gets no CONNACK', async () => {
    await start();
    setCfg(env, 'relay_replay_check', true);
    hub = await makeHubFor(env, ctx);
    const a = await phone(ps[0]);
    await a.send(subscribePacket(1, R('r/room')));
    a.take();
    sql.broken = true;
    const b = new Client(hub);
    assert.deepEqual([await b.login(ps[1]), b.ws.closed?.code], [[], 1011]);
    await a.send(publish(R('r/room'), 'on'));
    assert.deepEqual(a.publishes(), ['r/room=on']);
    sql.broken = false;
    await phone(ps[1]);
  });
});
