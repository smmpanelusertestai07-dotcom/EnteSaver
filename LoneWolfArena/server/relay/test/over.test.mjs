// A line the hub has closed is over (src/hub.js stray, shutOut, endAll; SERVER.txt THE RELAY): what
// still comes from it is borne up to a number, past it its account (or, for a line that never signed in,
// its address) is let in no more for a while and the hub ends every line it has; the phones come back.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import {
  CONNECT_MESSAGE, END_REST, END_WAIT, MAX_MESSAGE, PRUNE_EVERY, RECHECK_EVERY, SHUT_PLACE, STORE_REST, STRAY_BURST, STRAY_LEAST, STRAY_MORE, STRAY_PART, STRAY_SAVE,
  WRITE_COST, fromOf, istDay,
} from '../src/hub.js';
import { front } from '../src/front.js';
import { ROOT } from '../src/mqtt.js';
import { MIN, SEC, T0, clock, makeEnv, makeKeys, players } from '../../test/helpers.mjs';
import { Client, DISCONNECT, FakeCtx, PINGREQ, connectPacket, lineHeaders, makeHubFor, publish, relayPass, subscribePacket } from './fakes.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const R = (t) => `${ROOT}/${t}`;
const DAY = 24 * 3600 * SEC;
const HERE = 0x11111111;
const THERE = 0x22222222;
const CONNACK_OK = [{ type: 2, body: [0, 0] }];
const CONNACK_REFUSED = [{ type: 2, body: [0, 5] }];
const nextIstDay = (ms) => (istDay(ms) + 1) * DAY - 330 * MIN; // the first ms of the next IST day
const ENDED = 'wa-relay: every line was ended, the phones open theirs again';

// The game's database with n accounts, a hub on it, and what the hub writes to the log.
async function setup(n = 3, vars = {}) {
  clock.set(T0);
  const env = makeEnv(vars);
  const ps = await players(env, n, 'O');
  const ctx = new FakeCtx();
  const w = { env, ps, ctx, hub: await makeHubFor(env, ctx), log: [] };
  w.again = async () => {
    assert.ok(ctx.ended, 'the hub ended itself');
    ctx.ended = null;
    w.hub = await makeHubFor(env, ctx);
  };
  w.online = async (p, o = {}) => {
    const c = new Client(w.hub, Date.now(), o.from ?? 0, o.by ?? '');
    assert.deepEqual(await c.login(p), CONNACK_OK);
    await c.send(subscribePacket(1, R('lobby')));
    c.take();
    return c;
  };
  // a request for a line, as the hub gets it from the front: its status (Node's Response takes no 101)
  w.asks = async (headers, from) => {
    const was = [globalThis.WebSocketPair, globalThis.Response];
    globalThis.WebSocketPair = class { constructor() { [this[0], this[1]] = [new Client(w.hub).ws, new Client(w.hub).ws]; } };
    globalThis.Response = function (body, init = {}) {
      return init.status === 101 ? { status: 101 } : new was[1](body, init);
    };
    try {
      env.HUB = { idFromName: (name) => name, get: () => w.hub };
      const ip = from ? { 'cf-connecting-ip': from } : {};
      return (await front(new Request('https://relay.example/mqtt', { headers: { upgrade: 'websocket', ...ip, ...headers } }), env)).status;
    } finally {
      [globalThis.WebSocketPair, globalThis.Response] = was;
    }
  };
  return w;
}

// n more messages from a line, whatever they are (empty: nothing in any of them).
async function more(c, n, empty = false) {
  for (let i = 0; i < n; i++) await c.hub.webSocketMessage(c.ws, i % 2 && !empty ? PINGREQ : new Uint8Array(0));
}

// Runs fn and returns the lines the hub wrote to the log meanwhile.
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

// Who is let in no more, and every count, as the storage has them.
const shut = (ctx) => ctx.storage.sql.exec('SELECT who, until FROM strays WHERE until > 0 ORDER BY until').toArray();
const counted = (ctx) => ctx.storage.sql.exec('SELECT who, until, full FROM strays ORDER BY full').toArray();

describe('what still comes from a line the hub closed', () => {
  test(`${STRAY_BURST} messages of an account are borne: nothing is read or answered, and every other line stays; their count alone is stored, every ${STRAY_SAVE}`, async () => {
    const { ps, ctx, hub, online } = await setup(2);
    const listener = await online(ps[1]);
    const a = await online(ps[0]);
    await a.send(DISCONNECT);
    assert.equal(a.closed, true);
    const { log } = ctx.storage.sql;
    const was = log.length;
    await more(a, STRAY_SAVE - 1);
    assert.equal(log.length, was, 'the few that were under way');
    assert.deepEqual(await logged(() => more(a, STRAY_BURST - STRAY_SAVE + 1)), []);
    assert.deepEqual([ctx.ended, listener.closed, listener.take(), a.take()], [null, false, [], []]);
    assert.deepEqual([log.length - was, log.slice(was).filter((x) => !x.startsWith('INSERT INTO strays'))], [STRAY_BURST / STRAY_SAVE, []]);
    // the account itself is as before: its phone comes back at once
    assert.deepEqual(await new Client(hub).login(ps[0]), CONNACK_OK);
  });

  test('one more, and the account is let in no more until the next day (IST), and every line is ended; the other phones come back', async () => {
    const w = await setup(3);
    const [a, b, c] = w.ps;
    const [listener, card] = [await w.online(b), await w.online(c)];
    await card.send(publish(R(`p/${c.id}`), 'card', true));
    listener.take();
    const [one, two] = [await w.online(a), await w.online(a)];
    await one.send(DISCONNECT);
    await more(one, STRAY_BURST);
    assert.deepEqual([w.ctx.ended, two.closed], [null, false]);
    const lines = await logged(() => more(one, 1));
    assert.deepEqual([w.ctx.ended, lines, two.closed, w.ctx.getWebSockets().length], [ENDED, [ENDED], true, 0]);
    assert.deepEqual(w.ctx.lost, [], 'what was written before the end is safe');
    // a new hub, on what the storage kept
    await w.again();
    const back = await w.online(b);
    assert.deepEqual(await w.asks(lineHeaders(c)), 101);
    assert.deepEqual(await w.asks(lineHeaders(a)), 403, 'the account, at the door');
    const { prepare } = w.env.DB;
    w.env.DB.prepare = () => assert.fail('the database is not asked');
    assert.deepEqual(await new Client(w.hub).login(a), CONNACK_REFUSED, 'and by its CONNECT');
    w.env.DB.prepare = prepare;
    await back.send(subscribePacket(2, R('p/+')));
    assert.deepEqual(back.publishes(), [`*p/${c.id}=card`], 'the stored messages');
    assert.ok(w.ctx.alarm > Date.now() && w.ctx.alarm <= Date.now() + RECHECK_EVERY, 'and the alarm');
    // until the next day, also for a hub that slept
    const until = nextIstDay(T0);
    assert.deepEqual(shut(w.ctx).at(-1), { who: a.id, until });
    clock.set(until - 1);
    w.hub = await makeHubFor(w.env, w.ctx);
    assert.deepEqual([await w.asks(lineHeaders(a)), await new Client(w.hub).login(a)], [403, CONNACK_REFUSED]);
    clock.set(until);
    assert.deepEqual([await w.asks(lineHeaders(a)), await new Client(w.hub).login(a)], [101, CONNACK_OK]);
    await w.hub.alarm();
    assert.deepEqual(shut(w.ctx), [], 'then it is forgotten');
  });

  test('an account\'s lines count together, also one that was opened for it and never signed in, and also once the hub slept; another account has its own count', async () => {
    const w = await setup(2);
    const [a, b] = w.ps;
    const lines = [await w.online(a), await w.online(a), new Client(w.hub, Date.now(), HERE, a.id), await w.online(b)];
    for (const c of lines) await c.send('text');
    assert.ok(lines.every((c) => c.closed));
    await more(lines[3], STRAY_BURST);
    for (const c of lines.slice(0, 3)) await more(c, STRAY_BURST / 4);
    assert.equal(w.ctx.ended, null);
    const slept = await makeHubFor(w.env, w.ctx);
    for (const c of lines) c.hub = slept;
    await more(lines[1], STRAY_BURST / 4);
    assert.equal(w.ctx.ended, null);
    await logged(() => more(lines[2], 1));
    assert.equal(w.ctx.ended, ENDED);
    assert.deepEqual(shut(w.ctx).filter((r) => r.who.length > 4), [{ who: a.id, until: nextIstDay(T0) }]);
  });

  test(`a long one counts once more for every ${STRAY_PART / 1024} KB of it`, async () => {
    const w = await setup(1);
    const a = await w.online(w.ps[0]);
    await a.send(DISCONNECT);
    const [bytes, text] = [new Uint8Array(3 * STRAY_PART + 1), 'x'.repeat(4 * STRAY_PART - 1)];
    for (let i = 0; i < STRAY_BURST / 8; i++) await a.send(bytes, text);
    assert.equal(w.ctx.ended, null);
    assert.deepEqual(await logged(() => more(a, 1)), [ENDED]);
  });

  test(`one over ${MAX_MESSAGE / 1024} KB, which no game sends, counts with the line it closes, before the sign-in too`, async () => {
    const w = await setup(2);
    const [a, b] = w.ps;
    const lines = [await w.online(a), await w.online(a), new Client(w.hub, Date.now(), HERE, b.id)];
    await lines[0].send(new Uint8Array(MAX_MESSAGE + 1));
    assert.deepEqual([lines.map((c) => c.closed), shut(w.ctx)], [[true, false, false], []]);
    const longest = new Uint8Array(32 * 1024 * 1024); // the runtime hands the hub none that is longer
    await lines[1].send(longest);
    await lines[2].send(longest);
    const until = nextIstDay(T0);
    assert.deepEqual([lines.map((c) => c.closed), shut(w.ctx).map((r) => r.until)], [[true, true, true], [until, until]]);
    assert.deepEqual([await w.asks(lineHeaders(a)), await w.asks(lineHeaders(b)), w.ctx.ended], [403, 403, null]);
    assert.deepEqual(await logged(() => more(lines[2], 1)), [ENDED]);
  });

  test('a hub that sleeps between them goes on counting', async () => {
    const w = await setup(1);
    const a = await w.online(w.ps[0]);
    await a.send(DISCONNECT);
    for (let i = 0; i < STRAY_BURST / STRAY_SAVE; i++) {
      await more(a, STRAY_SAVE);
      a.hub = await makeHubFor(w.env, w.ctx);
    }
    assert.deepEqual([w.ctx.ended, counted(w.ctx)], [null, [{ who: w.ps[0].id, until: 0, full: T0 + STRAY_BURST * SEC }]]);
    await logged(() => more(a, 1));
    assert.equal(w.ctx.ended, ENDED);
  });

  test('the storage keeps a count no longer than it counts, and one more round of the alarm', async () => {
    const w = await setup(1);
    const [stranger, a] = [new Client(w.hub, Date.now(), HERE), await w.online(w.ps[0])];
    await a.send(DISCONNECT);
    await stranger.send(PINGREQ);
    await more(stranger, 400);
    await more(a, 390);
    assert.deepEqual(counted(w.ctx).map((r) => [r.until, r.full]), [[0, T0 + 380 * SEC], [0, T0 + 400 * SEC]]);
    w.ctx.sockets.length = 0; // (nobody is signed in)
    const alarms = [];
    w.hub = await makeHubFor(w.env, w.ctx);
    while (counted(w.ctx).length > 0 && alarms.length < 4) {
      alarms.push(w.ctx.alarm - T0);
      clock.set(w.ctx.alarm);
      await w.hub.alarm();
    }
    assert.deepEqual([alarms, w.hub.strays.size, w.ctx.alarm], [[RECHECK_EVERY, 2 * RECHECK_EVERY], 0, T0 + PRUNE_EVERY]);
  });

  test('the count runs down: one a second', async () => {
    const { ps, ctx, online } = await setup(1);
    const a = await online(ps[0]);
    await a.send(DISCONNECT);
    await more(a, STRAY_BURST);
    clock.add(10 * SEC);
    await more(a, 10);
    assert.equal(ctx.ended, null);
    await logged(() => more(a, 1));
    assert.equal(ctx.ended, ENDED);
  });

  test('what the sockets alone know is written down before the end: the day\'s counts of the budget', async () => {
    const w = await setup(3, { RELAY_LIMITS: JSON.stringify({ day: 10000, save: 5000 }) }); // the test's own numbers
    const [a, b, c] = w.ps;
    const [bad, one, two] = [await w.online(a), await w.online(b), await w.online(c)];
    await more(one, 6);
    await more(two, 9);
    await bad.send(DISCONNECT);
    await more(bad, STRAY_BURST);
    const counts = () => new Map(w.ctx.storage.sql.exec('SELECT id, n FROM budget').toArray().map((r) => [r.id, r.n]));
    assert.deepEqual([counts().has(b.id), counts().has(c.id)], [false, false], 'not yet');
    await logged(() => more(bad, 1));
    assert.deepEqual([counts().get(b.id), counts().get(c.id)], [1 + 6 + WRITE_COST, 1 + 9 + WRITE_COST], 'the SUBSCRIBE and the messages of each, and the row that takes');
    assert.deepEqual([w.ctx.ended, w.ctx.lost], [ENDED, []]);
  });
});

describe('a line that never signed in', () => {
  test(`its address is let in no more for ${SHUT_PLACE / MIN} minutes, but for phones whose request brings a sign-in; other addresses come in`, async () => {
    const w = await setup(2);
    const from = w.hub.whose(new Client(w.hub, Date.now(), HERE).ws);
    const stranger = new Client(w.hub, Date.now(), HERE);
    const inside = await w.online(w.ps[1], { from: HERE });
    await stranger.send(PINGREQ);
    assert.equal(stranger.closed, true);
    await more(stranger, STRAY_BURST);
    assert.equal(w.ctx.ended, null);
    await logged(() => more(stranger, 1));
    assert.deepEqual([w.ctx.ended, inside.closed], [ENDED, true]);
    const until = T0 + SHUT_PLACE;
    assert.deepEqual(shut(w.ctx).at(-1), { who: from, until });
    await w.again();
    const opens = (at, by) => new Client(w.hub, Date.now(), at, by).accepted;
    assert.deepEqual([opens(HERE), opens(HERE, w.ps[0].id), opens(THERE), opens(0)], [false, true, true, true]);
    // the storage has no address: 16 bits of its number, which one of 65,536 addresses has
    assert.deepEqual([from, opens(HERE + 0x10000), opens(HERE + 1)], ['@4369', false, true]);
    clock.set(until - 1);
    assert.equal(opens(HERE), false);
    clock.set(until);
    assert.equal(opens(HERE), true);
    // its number stays in the storage no longer than one more round of the alarm
    clock.set(T0);
    w.ctx.sockets.length = 0; // (nobody is signed in)
    w.hub = await makeHubFor(w.env, w.ctx);
    while (shut(w.ctx).length > 0) {
      assert.ok(w.ctx.alarm > Date.now() && w.ctx.alarm <= until + RECHECK_EVERY);
      clock.set(w.ctx.alarm);
      await w.hub.alarm();
    }
    assert.ok(w.ctx.alarm > until + RECHECK_EVERY, 'then the alarm has its old pace');
  });

  test('its request gets 503, which a phone takes for a broken line; those whose address nobody knows are one address', async () => {
    const w = await setup(1);
    const [here, there] = ['203.0.113.7', '203.0.113.8'];
    const c = new Client(w.hub, Date.now(), fromOf(new Request('https://relay.example/mqtt', { headers: { 'cf-connecting-ip': here } })));
    await c.send(PINGREQ);
    await more(c, STRAY_BURST);
    await logged(() => more(c, 1));
    await w.again();
    assert.deepEqual([await w.asks({}, here), await w.asks({}, there), await w.asks(lineHeaders(w.ps[0]), here), await w.asks({})], [503, 101, 101, 101]);
    clock.add(END_REST);
    const unknown = new Client(w.hub);
    await unknown.send(PINGREQ);
    await more(unknown, STRAY_BURST);
    await logged(() => more(unknown, 1));
    assert.equal(w.ctx.ended, ENDED);
    await w.again();
    assert.deepEqual([await w.asks({}), await w.asks({}, there), await w.asks(lineHeaders(w.ps[0]))], [503, 101, 101]);
    clock.add(SHUT_PLACE);
    assert.equal(await w.asks({}), 101);
  });

  test(`before the sign-in only the CONNECT is waited for: what comes beside it counts the same, each message at least ${STRAY_LEAST} bytes of the ${CONNECT_MESSAGE}`, async () => {
    const w = await setup(2);
    // one line: closed after CONNECT_MESSAGE / STRAY_LEAST empty messages (never more than a line's pace)
    const one = new Client(w.hub, Date.now(), HERE);
    for (let left = CONNECT_MESSAGE / STRAY_LEAST; left > 0; left -= 64) {
      assert.equal(one.closed, false);
      await more(one, 64, true);
      clock.add(SEC);
    }
    assert.equal(one.closed, false);
    await more(one, 1, true);
    assert.equal(one.closed, true);
    // many lines of one address: past STRAY_BURST in all they are closed and the address is shut out ...
    clock.add(DAY);
    const lines = Array.from({ length: 20 }, () => new Client(w.hub, Date.now(), HERE));
    const inside = await w.online(w.ps[0], { from: HERE });
    const waits = new Client(w.hub, Date.now(), HERE, w.ps[1].id);
    for (const c of lines) await more(c, 1 + STRAY_BURST / lines.length, true); // (the first of each is none of them)
    assert.deepEqual([lines.some((c) => c.closed), w.ctx.ended], [false, null]);
    await more(lines[0], 1, true);
    assert.ok(lines.every((c) => c.closed));
    assert.deepEqual([inside.closed, waits.closed, w.ctx.ended, new Client(w.hub, Date.now(), HERE).accepted], [false, false, null, false]);
    assert.deepEqual(await waits.login(w.ps[1]), CONNACK_OK);
    // ... and when one of them goes on all the same, every line is ended
    assert.deepEqual(await logged(() => more(lines[7], 1)), [ENDED]);
    assert.equal(w.ctx.ended, ENDED);
  });

  test('a phone\'s own sign-in is none of it, however many sign in from one address', async () => {
    const w = await setup(2);
    for (let i = 0; i < STRAY_BURST + 5; i++) {
      const c = new Client(w.hub, Date.now(), HERE);
      await c.send(connectPacket(w.ps[0].id, 'no'));
      assert.deepEqual([c.take(), c.closed], [CONNACK_REFUSED, true]);
      await c.end();
    }
    assert.deepEqual([w.ctx.ended, w.hub.strays.size], [null, 0]);
    assert.deepEqual(await new Client(w.hub, Date.now(), HERE).login(w.ps[1], { pass: relayPass(w.ps[1]) }), CONNACK_OK);
  });
});

describe(`the lines are ended at most once in ${END_REST / SEC} seconds`, () => {
  // A hub whose lines were ended a moment ago by the first account, and the second one's closed line.
  async function twice(vars) {
    const w = await setup(3, vars);
    const first = await w.online(w.ps[0]);
    await first.send(DISCONNECT);
    await logged(() => more(first, STRAY_BURST + 1));
    await w.again();
    clock.add(5 * SEC);
    w.listener = await w.online(w.ps[2]);
    w.open = await w.online(w.ps[1]);
    w.second = await w.online(w.ps[1]);
    await w.second.send(DISCONNECT);
    return w;
  }

  test('a second one meanwhile is let in no more at once, but the other lines stay until the time is over', async () => {
    const w = await twice();
    await more(w.second, STRAY_BURST + 1);
    assert.deepEqual([w.ctx.ended, w.listener.closed, w.open.closed], [null, false, true], 'its own other line is closed');
    assert.deepEqual([await w.asks(lineHeaders(w.ps[1])), await new Client(w.hub).login(w.ps[1])], [403, CONNACK_REFUSED]);
    await more(w.second, 100);
    clock.set(T0 + END_REST - 1);
    await more(w.second, 60);
    assert.equal(w.ctx.ended, null);
    clock.set(T0 + END_REST);
    assert.deepEqual(await logged(() => more(w.second, 1)), [ENDED]);
    assert.equal(w.ctx.ended, ENDED);
  });

  test(`it is borne for ${STRAY_MORE} messages more, then the lines are ended all the same`, async () => {
    const w = await twice();
    await more(w.second, STRAY_BURST + STRAY_MORE);
    assert.deepEqual([w.ctx.ended, w.listener.closed], [null, false]);
    assert.deepEqual(await logged(() => Promise.all([more(w.second, 1), more(w.second, 1)])), [ENDED], 'once, also when two come together');
    assert.equal(w.ctx.ended, ENDED);
    assert.deepEqual(w.ctx.lost, []);
    // the rest starts anew
    await w.again();
    assert.deepEqual(shut(w.ctx)[0].until, Date.now() + END_REST);
  });

  test('a sign-in of its account that waits for the database just then is refused', async () => {
    const w = await twice();
    const late = new Client(w.hub, Date.now(), THERE);
    const signs = late.send(connectPacket(w.ps[1].id, relayPass(w.ps[1])));
    await more(w.second, STRAY_BURST + 1);
    assert.deepEqual([late.closed, late.take()], [false, []], 'the database has not answered yet');
    await signs;
    assert.deepEqual([late.take(), late.closed, w.ctx.ended], [CONNACK_REFUSED, true, null]);
  });

  test('the same when the hub sleeps meanwhile: it knows who is let in no more and how many came', async () => {
    const w = await twice();
    const wakes = async () => (w.second.hub = await makeHubFor(w.env, w.ctx));
    await more(w.second, STRAY_BURST + 1);
    await wakes();
    await more(w.second, STRAY_MORE - STRAY_SAVE);
    await wakes();
    await more(w.second, STRAY_SAVE - 1);
    assert.equal(w.ctx.ended, null);
    await logged(() => more(w.second, 1));
    assert.equal(w.ctx.ended, ENDED);
    assert.deepEqual(shut(w.ctx).filter((r) => r.who === w.ps[1].id), [{ who: w.ps[1].id, until: nextIstDay(T0) }]);
  });

  test('... and when the time is over before it goes on', async () => {
    const w = await twice(); // (5 seconds after the first)
    await more(w.second, STRAY_BURST + 1);
    clock.set(T0 + END_REST);
    w.second.hub = await makeHubFor(w.env, w.ctx);
    await more(w.second, END_REST / SEC - 5 - 1); // (what ran down meanwhile)
    assert.equal(w.ctx.ended, null);
    assert.deepEqual(await logged(() => more(w.second, 1)), [ENDED]);
    assert.equal(w.ctx.ended, ENDED);
  });

  for (const slept of [false, true]) {
    test(`an address that is let in again has a new count${slept ? ', also for a hub that slept' : ''}`, async () => {
      const w = await twice();
      const [one, two] = [new Client(w.hub, Date.now(), HERE), new Client(w.hub, Date.now(), HERE)];
      await one.send(PINGREQ);
      await more(one, STRAY_BURST + STRAY_MORE);
      assert.deepEqual([w.ctx.ended, two.closed, new Client(w.hub, Date.now(), HERE).accepted], [null, true, false]);
      const until = Date.now() + SHUT_PLACE;
      const who = w.hub.whose(one.ws);
      assert.deepEqual(shut(w.ctx).at(1), { who, until });
      // its socket was silent meanwhile, and now goes on
      clock.set(until);
      if (slept) one.hub = w.hub = await makeHubFor(w.env, w.ctx);
      const next = new Client(w.hub, Date.now(), HERE);
      assert.equal(next.accepted, true);
      await more(one, 1);
      assert.deepEqual(counted(w.ctx).find((r) => r.who === who), { who, until: 0, full: until + SEC });
      await more(one, STRAY_BURST - 1);
      assert.deepEqual([w.ctx.ended, next.closed], [null, false]);
      await logged(() => more(one, 1));
      assert.deepEqual([w.ctx.ended, next.closed], [ENDED, true]);
    });
  }

  test('without the storage nobody can be written down: the same, and the hub goes on', async () => {
    const w = await setup(2);
    const listener = await w.online(w.ps[1]);
    const a = await w.online(w.ps[0]);
    await a.send(DISCONNECT);
    w.ctx.storage.sql.broken = true;
    const lines = await logged(() => more(a, STRAY_BURST + STRAY_MORE));
    assert.deepEqual([w.ctx.ended, listener.closed, lines.filter((l) => l === ENDED)], [null, false, []]);
    assert.equal(await w.asks(lineHeaders(w.ps[0])), 403, 'this hub knows it all the same');
    await logged(() => more(a, 1));
    assert.equal(w.ctx.ended, ENDED);
    // it answers again: what is asked first is what it kept
    w.ctx.storage.sql.broken = false;
    clock.add(STORE_REST);
    await w.again();
    assert.equal(await w.asks(lineHeaders(w.ps[0])), 101);
  });

  test('once the storage answers again it is written down, and the lines are ended', async () => {
    const w = await setup(2);
    const a = await w.online(w.ps[0]);
    await a.send(DISCONNECT);
    await more(a, STRAY_BURST / 2);
    // a hub that slept and finds no storage counts by itself, and goes on from the storage's count once it answers
    w.ctx.storage.sql.broken = true;
    await logged(async () => {
      a.hub = await makeHubFor(w.env, w.ctx);
      await more(a, STRAY_SAVE);
    });
    w.ctx.storage.sql.broken = false;
    clock.add(STORE_REST);
    await more(a, STRAY_BURST / 2);
    assert.deepEqual([w.ctx.ended, counted(w.ctx)], [null, [{ who: w.ps[0].id, until: 0, full: T0 + STRAY_BURST * SEC }]]);
    // and one that is past it while the storage does not answer
    w.ctx.storage.sql.broken = true;
    await logged(() => more(a, STRAY_SAVE));
    assert.equal(w.ctx.ended, null);
    w.ctx.storage.sql.broken = false;
    clock.add(STORE_REST);
    assert.deepEqual(await logged(() => more(a, 1)), [ENDED]);
    assert.deepEqual([w.ctx.ended, shut(w.ctx).at(-1)], [ENDED, { who: w.ps[0].id, until: nextIstDay(T0) }]);
  });

  test(`a storage that takes its time is waited for ${END_WAIT / SEC} seconds, then the lines are ended all the same`, async (t) => {
    const w = await setup(2);
    const listener = await w.online(w.ps[1]);
    const a = await w.online(w.ps[0]);
    await a.send(DISCONNECT);
    await more(a, STRAY_BURST);
    const syncs = [];
    w.ctx.storage.sync = () => new Promise(() => syncs.push(Date.now()));
    t.mock.timers.enable({ apis: ['setTimeout'] });
    const lines = await logged(async () => {
      const last = more(a, 1);
      await new Promise((ok) => setImmediate(ok));
      t.mock.timers.tick(END_WAIT - 1);
      await new Promise((ok) => setImmediate(ok));
      assert.deepEqual([syncs.length, w.ctx.ended, listener.closed], [1, null, false]);
      const was = w.ctx.storage.sql.log.length;
      await more(a, 2 * STRAY_SAVE);
      assert.equal(w.ctx.storage.sql.log.length, was, 'what comes meanwhile is not counted any more');
      t.mock.timers.tick(1);
      await Promise.race([last, new Promise((ok) => setImmediate(ok))]);
    });
    assert.deepEqual([w.ctx.ended, listener.closed, syncs.length, lines], [ENDED, true, 1, [ENDED]]);
  });
});

describe('an account past its daily budget', () => {
  test('gets no line for a request with its sign-in (403), as its CONNECT is refused; the next day it does', async () => {
    const w = await setup(1, { RELAY_LIMITS: JSON.stringify({ day: 6, save: 2 }) }); // the test's own numbers
    const [a] = w.ps;
    assert.equal(await w.asks(lineHeaders(a)), 101);
    const c = await w.online(a);
    await logged(() => more(c, 7));
    assert.equal(c.closed, true);
    assert.deepEqual([await w.asks(lineHeaders(a)), await new Client(w.hub).login(a)], [403, CONNACK_REFUSED]);
    clock.set(nextIstDay(T0));
    assert.deepEqual([await w.asks(lineHeaders(a)), await new Client(w.hub).login(a)], [101, CONNACK_OK]);
    assert.ok(w.ctx.alarm <= T0 + PRUNE_EVERY);
  });
});
