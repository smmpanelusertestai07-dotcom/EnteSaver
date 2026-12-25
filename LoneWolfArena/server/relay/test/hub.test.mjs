// The relay hub (src/hub.js) with stand-ins for the Durable Object runtime (./fakes.mjs) and the
// game's database (the API's D1 stand-in, with real accounts made by hello): login, limits, the
// topic rules, retained messages, fan-out, and the retention alarm.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { serialize } from 'node:v8';
import {
  CLOCK_SLACK,
  CONNECT_PART,
  CONNECT_WAIT,
  KEEP_MAX,
  MAX_CONNS,
  MAX_CONNS_PER_ID,
  MAX_PAYLOAD,
  MAX_RETAINED,
  MAX_RETAINED_PAYLOAD,
  MAX_RETAINED_PER_ID,
  MAX_STRANGE,
  MAX_SUBS,
  PRUNE_EVERY,
  RATE_PER_S,
  RECHECK_EVERY,
  fromOf,
} from '../src/hub.js';
import { ROOT, TOPIC_MAX } from '../src/mqtt.js';
import { MIN, Player, SEC, T0, clock, makeEnv, makeKeys, players, q, setCfg } from '../../test/helpers.mjs';
import {
  ATTACHMENT_MAX, Client, DISCONNECT, FakeCtx, FakeSocket, PINGREQ, connectPacket, makeHubFor, publish, relayPass, subscribePacket, unsubscribePacket,
} from './fakes.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());

const R = (t) => `${ROOT}/${t}`;
const HOUR = 3600 * 1000;
const CONNACK_OK = [{ type: 2, body: [0, 0] }];
const CONNACK_REFUSED = [{ type: 2, body: [0, 5] }];

// A database with `n` accounts (hello through the API) and a hub on it.
async function setup(n = 3) {
  clock.set(T0);
  const env = makeEnv();
  const ps = await players(env, n, 'R');
  const hub = await makeHubFor(env);
  return { env, ps, hub };
}

async function online(hub, p, ...filters) {
  const c = new Client(hub);
  assert.deepEqual(await c.login(p), CONNACK_OK);
  if (filters.length) {
    await c.send(subscribePacket(1, ...filters.map(R)));
    c.take();
  }
  return c;
}

const stored = (hub) => hub.ctx.storage.sql.exec('SELECT topic, at FROM retained ORDER BY topic').toArray().map((r) => r.topic.replace(`${ROOT}/`, ''));

describe('login', () => {
  test('a good signature gets CONNACK 0; a bad one, an unknown or closed account, a time off by more than 12 h get CONNACK 5 and the socket closes', async () => {
    const { env, ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const ok = new Client(hub);
    assert.deepEqual(await ok.login(a), CONNACK_OK);
    assert.equal(ok.closed, false);
    const stranger = new Player('X');
    q(env, 'UPDATE accounts SET closed = 1 WHERE id = ?', c.id);
    const refused = [
      ['another key', b, { pass: relayPass(b, Date.now(), a.sk) }],
      ['another id', b, { user: a.id }],
      ['no such account', stranger, {}],
      ['a closed account', c, {}],
      ['13 hours early', b, { ts: Date.now() - CLOCK_SLACK - MIN }],
      ['13 hours late', b, { ts: Date.now() + CLOCK_SLACK + MIN }],
      ['no dot', b, { pass: 'abc' }],
      ['a ts that is no number', b, { pass: 'x1.abc' }],
      ['a leading zero', b, { pass: `0${Date.now()}.abc` }],
      ['a user that is no id', b, { user: 'B'.repeat(32) }],
    ];
    for (const [why, p, o] of refused) {
      const s = new Client(hub);
      assert.deepEqual(await s.login(p, o), CONNACK_REFUSED, why);
      assert.equal(s.closed, true, why);
    }
    // within the slack: in
    assert.deepEqual(await new Client(hub).login(b, { ts: Date.now() - CLOCK_SLACK + MIN }), CONNACK_OK);
  });

  test('anything but CONNECT first closes the socket without an answer; a second CONNECT closes it', async () => {
    const { ps, hub } = await setup(1);
    const s = new Client(hub);
    await s.send(subscribePacket(1, R('lobby')));
    assert.deepEqual([s.take(), s.closed], [[], true]);
    const t = await online(hub, ps[0]);
    await t.send(connectPacket(ps[0].id, relayPass(ps[0])));
    assert.equal(t.closed, true);
  });

  test('a database that does not answer is no refusal: the socket closes with 1011 and gets no CONNACK, and the next login is taken', async () => {
    const { env, ps, hub } = await setup(1);
    const prepare = env.DB.prepare;
    const down = () => {
      throw new Error('D1 down');
    };
    // it fails at once, or as the answer comes
    for (const fail of [down, () => ({ bind: () => ({ first: async () => down() }) })]) {
      env.DB.prepare = fail;
      const s = new Client(hub);
      assert.deepEqual([await s.login(ps[0]), s.ws.closed], [[], { code: 1011, reason: 'bye' }]);
      env.DB.prepare = prepare;
      const again = new Client(hub);
      assert.deepEqual([await again.login(ps[0]), again.closed], [CONNACK_OK, false]);
    }
    // a refusal is a CONNACK 5 and a close with 1000
    const no = new Client(hub);
    assert.deepEqual([await no.login(ps[0], { pass: 'abc' }), no.ws.closed], [CONNACK_REFUSED, { code: 1000, reason: 'bye' }]);
  });

  test('any other fault of the hub closes the socket with 1011 too; the other sockets go on', async () => {
    const { ps, hub } = await setup(2);
    const [a, b] = [await online(hub, ps[0]), await online(hub, ps[1])];
    const { send } = a.ws;
    a.ws.send = () => {
      throw new Error('a fault');
    };
    await a.send(PINGREQ);
    assert.deepEqual([a.ws.closed, hub.conns.has(a.ws)], [{ code: 1011, reason: 'bye' }, false]);
    a.ws.send = send;
    await b.send(PINGREQ);
    assert.deepEqual([b.take().map((p) => p.type), b.closed], [[13], false]);
  });

  test('a phone that hangs up while its login waits for the database leaves nothing behind', async () => {
    const { env, ps, hub } = await setup(1);
    let answer;
    const asked = new Promise((r) => {
      answer = r;
    });
    const prepare = env.DB.prepare.bind(env.DB);
    env.DB.prepare = (sql) => {
      const st = prepare(sql);
      return { bind: (...v) => ({ first: async () => (await asked, st.bind(...v).first()) }) };
    };
    const s = new Client(hub);
    const login = s.login(ps[0]);
    await hub.webSocketClose(s.ws);
    answer();
    assert.deepEqual([await login, s.ws.att.id, hub.conns.size], [[], '', 0]);
  });

  test('CONNECT and SUBSCRIBE sent together, or right after each other, are handled in order', async () => {
    const { ps, hub } = await setup(2);
    const [a, b] = ps;
    const glued = new Client(hub);
    await glued.send(Uint8Array.from([...connectPacket(a.id, relayPass(a)), ...subscribePacket(1, R('lobby'))]));
    assert.deepEqual(glued.take().map((p) => p.type), [2, 9]);
    const quick = new Client(hub);
    const both = [quick.hub.webSocketMessage(quick.ws, connectPacket(b.id, relayPass(b))), quick.hub.webSocketMessage(quick.ws, subscribePacket(2, R('lobby')))];
    await Promise.all(both);
    assert.deepEqual(quick.take().map((p) => [p.type, p.body]), [[2, [0, 0]], [9, [0, 2, 0]]]);
    await glued.send(publish(R('lobby'), 'hi'));
    assert.deepEqual(quick.publishes(), ['lobby=hi']);
  });

  test(`an account keeps its ${MAX_CONNS_PER_ID} newest sockets`, async () => {
    const { ps, hub } = await setup(1);
    const socks = [];
    for (let i = 0; i < MAX_CONNS_PER_ID + 2; i++) {
      clock.add(SEC);
      socks.push(await online(hub, ps[0]));
    }
    assert.deepEqual(socks.map((s) => s.closed), [true, true, false, false, false]);
  });
});

describe('limits', () => {
  test(`more than ${RATE_PER_S} packets in a second closes the socket; the next second starts again`, async () => {
    const { ps, hub } = await setup(2);
    const steady = await online(hub, ps[0]);
    clock.add(SEC);
    for (let s = 0; s < 3; s++) {
      await steady.send(Uint8Array.from(Array.from({ length: RATE_PER_S }, () => [...PINGREQ]).flat()));
      clock.add(SEC);
    }
    assert.equal(steady.closed, false);
    assert.equal(steady.take().length, 3 * RATE_PER_S, 'a PINGRESP for each');
    const flood = await online(hub, ps[1]);
    clock.add(SEC);
    await flood.send(Uint8Array.from(Array.from({ length: RATE_PER_S + 1 }, () => [...PINGREQ]).flat()));
    assert.equal(flood.closed, true);
  });

  test(`a message without a whole packet counts as one toward the ${RATE_PER_S} a second, signed in or not; before sign-in more than ${CONNECT_PART} bytes of a packet not yet whole close the socket`, async () => {
    const { ps, hub } = await setup(2);
    const bytes = (b) => [...b].map((x) => Uint8Array.of(x));
    // signed in: a publish sent a byte a message
    const a = await online(hub, ps[0]);
    clock.add(SEC);
    const card = publish(R('lobby'), 'x'.repeat(2 * RATE_PER_S));
    await a.send(...bytes(card.subarray(0, RATE_PER_S)));
    assert.equal(a.closed, false);
    await a.send(...bytes(card.subarray(RATE_PER_S, RATE_PER_S + 1)));
    assert.equal(a.closed, true, 'one more message in the same second');
    // not signed in: the same with a CONNECT
    const login = connectPacket(ps[1].id, relayPass(ps[1]));
    assert.ok(login.length > RATE_PER_S && login.length < 512, `a CONNECT is ${login.length} bytes`);
    const b = new Client(hub);
    await b.send(...bytes(login.subarray(0, RATE_PER_S)));
    assert.equal(b.closed, false);
    await b.send(...bytes(login.subarray(RATE_PER_S, RATE_PER_S + 1)));
    assert.equal(b.closed, true);
    // the game's way (each packet whole in one message) and a CONNECT in a few parts still sign in
    const c = new Client(hub);
    await c.send(login.subarray(0, 100), login.subarray(100, 300), login.subarray(300));
    assert.deepEqual(c.take(), CONNACK_OK);
    // not signed in: a packet that claims to be long closes the socket past CONNECT_PART bytes
    const long = (n) => Uint8Array.from([0x10, 0xa0, 0x1f, ...new Uint8Array(n - 3)]); // CONNECT of 4000 bytes, n of them sent
    const d = new Client(hub);
    await d.send(long(CONNECT_PART));
    assert.equal(d.closed, false);
    await d.send(Uint8Array.of(0));
    assert.equal(d.closed, true);
    const e = new Client(hub);
    await e.send(long(CONNECT_PART + 1));
    assert.equal(e.closed, true);
  });

  test(`${MAX_SUBS} subscriptions at most; a payload over ${MAX_PAYLOAD} bytes closes the socket`, async () => {
    const { ps, hub } = await setup(2);
    const a = await online(hub, ps[0]);
    for (let i = 0; i < MAX_SUBS; i++) await a.send(subscribePacket(i + 1, R(`r/room${i}`)));
    await a.send(subscribePacket(99, R('r/room0'))); // the same one again: not one more
    assert.equal(a.closed, false);
    await a.send(subscribePacket(100, R('r/one-too-many')));
    assert.equal(a.closed, true);
    const b = await online(hub, ps[1]);
    await b.send(publish(R('lobby'), 'x'.repeat(MAX_PAYLOAD)));
    assert.equal(b.closed, false);
    await b.send(publish(R('lobby'), 'x'.repeat(MAX_PAYLOAD + 1)));
    assert.equal(b.closed, true);
    // the most a socket's attachment holds, MAX_SUBS filters of TOPIC_MAX characters of a script
    // the runtime keeps in two bytes a character, still fits what it keeps of one (ATTACHMENT_MAX):
    // the socket stays open, and with where it came from and a budget's count added (save: from, u, ud) it
    // still fits
    const c = await online(hub, ps[0]);
    const wide = (i) => R(`g/${String.fromCharCode(0x4e00 + i)}`).padEnd(TOPIC_MAX, '\u4e8c');
    for (let i = 0; i < MAX_SUBS; i++) await c.send(subscribePacket(i + 1, wide(i)));
    assert.deepEqual([c.closed, c.take().length, c.ws.att.subs.length, c.ws.att.subs[0].length], [false, MAX_SUBS, MAX_SUBS, TOPIC_MAX]);
    const most = serialize({ ...c.ws.att, from: 2 ** 32 - 1, u: 2 ** 31 - 1, ud: 2 ** 31 - 1 }).length;
    assert.ok(most > 16000 && most <= ATTACHMENT_MAX, `the largest attachment: ${most} bytes`);
  });

  test(`at most ${MAX_CONNS} sockets: then the one that has waited longest to sign in makes room for a new one, never one that is signed in; when all are, 503`, async () => {
    const { env, ps, hub } = await setup(2);
    const signedIn = await online(hub, ps[0]);
    const idle = [];
    for (let i = 0; i < MAX_CONNS - 1; i++) {
      idle.push(new Client(hub));
      if (i < 3) clock.add(1);
    }
    assert.equal(idle.every((c) => c.accepted && !c.closed), true);
    // a new one, at once: it takes the place of the oldest, and signs in
    const late = await online(hub, ps[1]);
    assert.deepEqual(idle.map((c) => c.closed).indexOf(false), 1);
    assert.deepEqual(idle[0].ws.closed, { code: 1011, reason: 'bye' }, 'a broken link to its phone, not a refusal');
    assert.deepEqual([new Client(hub).accepted, idle.filter((c) => c.closed).length, idle[1].closed], [true, 2, true]);
    assert.deepEqual([signedIn.closed, late.closed], [false, false]);
    const open = () => hub.ctx.getWebSockets().filter((w) => w.readyState === 1);
    assert.equal(open().length, MAX_CONNS);
    // every place taken by a socket that is signed in: a new one is refused, and none of them closes
    for (const ws of open()) ws.serializeAttachment({ ...ws.att, id: ps[0].id });
    const full = await makeHubFor(env, hub.ctx);
    assert.equal(new Client(full).accepted, false, 'full');
    assert.equal(open().length, MAX_CONNS);
  });

  test('in a full relay the address with the most sockets that are not signed in makes room first, with its oldest one: a phone that waits alone keeps its place', async () => {
    const { ps, hub } = await setup(1);
    for (let i = 0; i < MAX_CONNS - 12; i++) new Client(hub).ws.serializeAttachment({ id: ps[0].id, subs: [], at: T0 }); // signed in
    const alone = new Client(hub, T0, 1); // the oldest of all
    const pair = [1, 2].map((ms) => new Client(hub, T0 + ms, 2));
    const many = Array.from({ length: 9 }, (_, i) => new Client(hub, T0 + 10 + i, 3));
    const closed = (list) => list.map((c) => c.closed);
    for (let i = 0; i < 5; i++) many.push(new Client(hub, T0 + 20 + i, 3));
    assert.deepEqual([many.every((c) => c.accepted), closed(many).lastIndexOf(true), closed(many).filter(Boolean).length], [true, 4, 5]);
    assert.deepEqual([alone.closed, closed(pair)], [false, [false, false]]);
    // phones from elsewhere, one each: that address makes room for them until it has no more than another
    for (const c of many) if (c.closed) await c.end();
    const others = [];
    for (let i = 0; i < 7; i++) {
      others.push(new Client(hub, T0 + 30 + i, 100 + i));
      await many[5 + i].end();
    }
    assert.deepEqual([closed(many).filter(Boolean).length, alone.closed, closed(pair), others.every((c) => c.accepted && !c.closed)], [12, false, [false, false], true]);
    others.push(new Client(hub, T0 + 40, 200));
    assert.deepEqual([closed(pair), alone.closed, closed(many).filter(Boolean).length], [[true, false], false, 12], 'two and two: the oldest of the four');
  });

  test(`from one address at most ${MAX_STRANGE} sockets that have not signed in, or that the hub closed while their phone has not answered; signed in they do not count, and no other address has fewer for it`, async () => {
    const { env, ps, hub } = await setup(3);
    const [here, there] = [0x11111111, 0xffffffff];
    const wait = [];
    for (let i = 0; i < MAX_STRANGE; i++) wait.push(new Client(hub, Date.now(), here));
    assert.equal(wait.every((c) => c.accepted), true);
    assert.equal(new Client(hub, Date.now(), here).accepted, false, 'one more from there');
    assert.deepEqual([new Client(hub, Date.now(), there).accepted, new Client(hub).accepted], [true, true], 'from elsewhere, or not known');
    const more = () => new Client(hub, Date.now(), here);
    // one of them signs in: its place among them is free again; so it is when one hangs up
    assert.deepEqual(await wait[0].login(ps[0]), CONNACK_OK);
    wait.push(more());
    assert.deepEqual([wait.at(-1).accepted, more().accepted], [true, false]);
    await wait[1].end();
    wait.push(more());
    assert.deepEqual([wait.at(-1).accepted, more().accepted], [true, false]);
    // the hub closes one: it counts until its phone has answered, whether it was signed in or not
    await wait[2].send(PINGREQ);
    assert.deepEqual([wait[2].closed, more().accepted], [true, false]);
    await wait[2].end();
    wait.push(more());
    assert.deepEqual([wait.at(-1).accepted, more().accepted], [true, false]);
    await wait[0].send(DISCONNECT);
    await wait[3].end();
    assert.deepEqual([wait[0].closed, more().accepted], [true, false], 'the closed one took the place of the one that hung up');
    // the same once the hub slept, and a socket closed twice or one whose phone was gone first counts no second time
    const woken = await makeHubFor(env, hub.ctx);
    const again = () => new Client(woken, Date.now(), here);
    assert.equal(again().accepted, false);
    for (const c of wait) c.hub = woken;
    await wait[0].end();
    woken.drop(wait[0].ws);
    wait.push(again());
    assert.deepEqual([wait.at(-1).accepted, again().accepted], [true, false]);
    for (const c of wait) if (hub.ctx.sockets.includes(c.ws)) await c.end();
    for (let i = 0; i < MAX_STRANGE; i++) assert.equal(again().accepted, true);
    assert.equal(again().accepted, false);
    // the alarm counts anew, from the runtime's own list: sockets that ended without a word to the hub are gone from it
    hub.ctx.sockets.length = 0;
    assert.equal(again().accepted, false);
    await woken.alarm();
    assert.equal(again().accepted, true);
  });

  test('where a socket comes from is its address, an IPv6 one by its first 48 bits, as a number; the request brings it to the hub', async () => {
    const at = (ip) => fromOf(new Request('https://relay.example/mqtt', { headers: ip ? { 'cf-connecting-ip': ip } : {} }));
    assert.equal(at(''), 0);
    const some = ['203.0.113.7', '203.0.113.8', '2001:db8:1:2::3', '2001:db8:2:2::3'].map(at);
    assert.equal(new Set(some).size, 4);
    assert.ok(some.every((n) => Number.isInteger(n) && n > 0 && n < 2 ** 32));
    assert.deepEqual([at('2001:db8:1:ffff:1:2:3:4'), at('2001:db8:1::')], [some[2], some[2]]);
    const { hub } = await setup(1);
    const had = globalThis.WebSocketPair;
    globalThis.WebSocketPair = class {
      constructor() {
        this[0] = new FakeSocket();
        this[1] = new FakeSocket();
      }
    };
    const ask = (ip) => hub.fetch(new Request('https://relay.example/mqtt', { headers: { upgrade: 'websocket', 'cf-connecting-ip': ip } })).then((r) => r.status, () => 'taken');
    try {
      // (Node's Response takes no 101: a socket that is taken ends in its RangeError)
      for (let i = 0; i < MAX_STRANGE; i++) assert.equal(await ask('203.0.113.7'), 'taken');
      assert.deepEqual([await ask('203.0.113.7'), await ask('203.0.113.8')], [503, 'taken']);
    } finally {
      globalThis.WebSocketPair = had;
    }
  });

  test('a socket the hub closed is done with, also while its phone has not answered and once the hub slept: what it still sends goes nowhere, and it takes no place of its account', async () => {
    const { env, ps, hub } = await setup(2);
    const listener = await online(hub, ps[1], 'lobby');
    const old = await online(hub, ps[0], 'lobby');
    await old.send(DISCONNECT);
    assert.equal(old.closed, true);
    assert.equal(hub.ctx.getWebSockets().length, 2, 'the runtime still lists it');
    const woken = await makeHubFor(env, hub.ctx);
    listener.hub = old.hub = woken;
    await old.send(publish(R('lobby'), 'still here'), PINGREQ);
    assert.deepEqual(listener.publishes(), []);
    const next = [];
    for (let i = 0; i < MAX_CONNS_PER_ID; i++) next.push(await online(woken, ps[0], 'lobby'));
    await listener.send(publish(R('lobby'), 'hello'));
    assert.deepEqual(next.map((s) => [s.closed, s.publishes()]), new Array(MAX_CONNS_PER_ID).fill([false, ['lobby=hello']]));
  });

  test('DISCONNECT and unknown packets close the socket', async () => {
    const { ps, hub } = await setup(2);
    const a = await online(hub, ps[0]);
    await a.send(DISCONNECT);
    assert.equal(a.closed, true);
    const b = await online(hub, ps[1]);
    await b.send(Uint8Array.from([0x40, 2, 0, 1])); // PUBACK: QoS 1 is not spoken
    assert.equal(b.closed, true);
  });
});

describe('topics', () => {
  test('of u, fr, fa, fm only one\'s own (SUBACK 0x80 for the rest); no class wildcard; malformed filters close the socket', async () => {
    const { ps, hub } = await setup(2);
    const [a, b] = ps;
    const s = await online(hub, a);
    await s.send(subscribePacket(5, R(`u/${a.id}`), R(`u/${b.id}`), R(`fr/${b.id}/+`), R(`fm/${a.id}/+`), R('#'), R('+/x'), R('p/+')));
    assert.deepEqual(s.take(), [{ type: 9, body: [0, 5, 0, 0x80, 0x80, 0, 0x80, 0x80, 0] }]);
    const other = await online(hub, b);
    await other.send(publish(R(`u/${b.id}`), 'invite for b'), publish(R(`u/${a.id}`), 'invite for a'));
    assert.deepEqual(s.publishes(), ['u/' + a.id + '=invite for a']);
    for (const f of ['p/a+', 'g/#/v', 'x/#x']) {
      const t = await online(hub, a);
      await t.send(subscribePacket(1, R(f)));
      assert.equal(t.closed, true, f);
    }
  });

  test('every topic the game subscribes on CONNACK and in play is granted', async () => {
    const { ps, hub } = await setup(1);
    const me = ps[0].id;
    const s = await online(hub, ps[0]);
    const game = [`u/${me}`, `fr/${me}/+`, `fa/${me}/+`, `fm/${me}/+`, 'p/+', 'rm/+', 'lobby', 'mm/seek', 'mm/t2', 'mm/g4', 'r/0f1e2d3c4b5a6978', 'g/gid0123', 'g/gid0123/v', 'c/123456', 'gc/12'];
    await s.send(subscribePacket(1, ...game.map(R)));
    const [ack] = s.take();
    assert.deepEqual(ack.body, [0, 1, ...game.map(() => 0)]);
  });

  test('publishes reach only the matching subscriptions of signed-in sockets', async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const lobby = await online(hub, a, 'lobby');
    const cards = await online(hub, b, 'p/+');
    const room = await online(hub, c, 'r/room1', 'g/#');
    const anon = new Client(hub);
    await lobby.send(publish(R('lobby'), 'hello'), publish(R('r/room1'), 'state'), publish(R('r/room2'), 'other room'), publish(R('g/x/v'), 'voice'));
    await cards.send(publish(R(`p/${b.id}`), 'card-b', true));
    assert.deepEqual(lobby.publishes(), ['lobby=hello']);
    assert.deepEqual(cards.publishes(), [`p/${b.id}=card-b`]);
    assert.deepEqual(room.publishes(), ['r/room1=state', 'g/x/v=voice']);
    assert.deepEqual(anon.take(), []);
    await room.send(unsubscribePacket(3, R('r/room1')));
    assert.deepEqual(room.take(), [{ type: 11, body: [0, 3] }]);
    await lobby.send(publish(R('r/room1'), 'after'));
    assert.deepEqual(room.publishes(), []);
  });

  test('refused publishes are dropped quietly: another\'s card, a request in another\'s name, anything retained elsewhere', async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const watcher = await online(hub, c, 'p/+', 'lobby', `fr/${c.id}/+`);
    const s = await online(hub, a);
    await s.send(
      publish(R(`p/${b.id}`), 'fake card of b', true),
      publish(R(`p/${b.id}`), 'fake card of b, live'),
      publish(R(`fr/${c.id}/${b.id}`), 'request in b\'s name', true),
      publish(R('lobby'), 'kept lobby?', true),
      publish(R(`fr/${c.id}/${a.id}`), 'a real request', true),
    );
    assert.equal(s.closed, false);
    assert.deepEqual(watcher.publishes(), [`fr/${c.id}/${a.id}=a real request`]);
    assert.deepEqual(stored(hub), [`fr/${c.id}/${a.id}`]);
  });
});

describe('retained messages', () => {
  test('kept for later subscribers (flagged retained); replaced by the next; deleted by an empty one, by the writer or the receiver only', async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const s = await online(hub, a);
    await s.send(publish(R(`p/${a.id}`), 'card v1', true), publish(R(`p/${a.id}`), 'card v2', true), publish(R(`fm/${b.id}/${a.id}`), 'sealed line', true));
    const later = await online(hub, b, 'p/+', `fm/${b.id}/+`);
    assert.deepEqual(new Set(stored(hub)), new Set([`p/${a.id}`, `fm/${b.id}/${a.id}`]));
    void later;
    const fresh = new Client(hub);
    await fresh.login(b);
    await fresh.send(subscribePacket(1, R('p/+'), R(`fm/${b.id}/+`)));
    assert.deepEqual(fresh.publishes(), [`*p/${a.id}=card v2`, `*fm/${b.id}/${a.id}=sealed line`]);
    // a third party cannot delete; the receiver can
    const third = await online(hub, c);
    await third.send(publish(R(`fm/${b.id}/${a.id}`), '', true), publish(R(`p/${a.id}`), '', true));
    assert.equal(stored(hub).length, 2);
    await fresh.send(publish(R(`fm/${b.id}/${a.id}`), '', true));
    assert.deepEqual(stored(hub), [`p/${a.id}`]);
    await s.send(publish(R(`p/${a.id}`), '', true));
    assert.deepEqual(stored(hub), []);
  });

  test(`limits: ${MAX_RETAINED_PAYLOAD} bytes (a bigger one still goes to who listens now), ${MAX_RETAINED_PER_ID} per writer, ${MAX_RETAINED} in all`, async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const listener = await online(hub, c, 'p/+');
    const s = await online(hub, a);
    await s.send(publish(R(`p/${a.id}`), 'x'.repeat(MAX_RETAINED_PAYLOAD + 1), true));
    assert.deepEqual([stored(hub), listener.publishes().length], [[], 1]);
    await s.send(publish(R(`p/${a.id}`), 'x'.repeat(MAX_RETAINED_PAYLOAD), true));
    assert.deepEqual(stored(hub), [`p/${a.id}`]);
    // per writer: requests to MAX_RETAINED_PER_ID - 1 more players fill a's share
    const to = (i) => i.toString(16).padStart(32, '0');
    for (let i = 0; i < MAX_RETAINED_PER_ID + 5; i++) {
      if (i % 100 === 99) clock.add(SEC); // (the packets-a-second limit)
      await s.send(publish(R(`fr/${to(i)}/${a.id}`), 'req', true));
    }
    assert.equal(stored(hub).length, MAX_RETAINED_PER_ID);
    clock.add(SEC);
    await s.send(publish(R(`fr/${to(0)}/${a.id}`), 'req again', true)); // replacing one is fine
    assert.equal(hub.ctx.storage.sql.exec('SELECT payload FROM retained WHERE topic = ?', R(`fr/${to(0)}/${a.id}`)).one().payload.length, 9);
    // in all: the store full of others' messages
    assert.ok(MAX_RETAINED >= 10 * 2000, 'the cards of far more players than the first player limit');
    const sql = hub.ctx.storage.sql;
    const have = sql.exec('SELECT COUNT(*) AS n FROM retained').one().n;
    for (let i = 0; i < MAX_RETAINED - have; i++) {
      sql.exec('INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?)', R(`p/9${i.toString(16).padStart(31, '0')}`), new Uint8Array([1]), Date.now());
    }
    hub.count = null;
    const t = await online(hub, b);
    await t.send(publish(R(`p/${b.id}`), 'card b', true));
    assert.equal(sql.exec('SELECT COUNT(*) AS n FROM retained WHERE topic = ?', R(`p/${b.id}`)).one().n, 0);
    assert.equal(listener.publishes().at(-1), `p/${b.id}=card b`, 'still passed on live');
  });

  test('cheap: retained reads use the primary key or the writer index; the total is counted once, not per publish', async () => {
    const { ps, hub } = await setup(1);
    const sql = hub.ctx.storage.sql;
    assert.match(sql.plan('SELECT topic, payload FROM retained WHERE topic >= ? AND topic < ?'), /SEARCH retained USING INDEX sqlite_autoindex_retained_1 \(topic>\? AND topic<\?\)/);
    assert.match(sql.plan('SELECT COUNT(*) AS n FROM retained WHERE substr(topic, -32) = ?'), /USING (COVERING )?INDEX retained_by/);
    const s = await online(hub, ps[0]);
    sql.log.length = 0;
    for (let i = 0; i < 20; i++) await s.send(publish(R(`fr/${i.toString(16).padStart(32, '0')}/${ps[0].id}`), 'r', true));
    assert.equal(sql.log.filter((x) => x === 'SELECT COUNT(*) AS n FROM retained').length, 1);
    assert.ok(!sql.log.some((x) => /LIKE/.test(x)));
  });
});

describe('retention (the alarm)', () => {
  test('the hub sets its alarm; each run deletes old chat lines, old cards and requests, and what belongs to closed or deleted accounts, then sets the next', async () => {
    const { env, ps, hub } = await setup(4);
    const [a, b, c, d] = ps;
    const ctx = hub.ctx;
    assert.equal(ctx.alarm, T0 + PRUNE_EVERY, 'set when the hub starts');
    setCfg(env, 'chat_keep_h', 2);
    const sql = ctx.storage.sql;
    const put = (t, at) => sql.exec('INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?)', R(t), new Uint8Array([1]), at);
    const now = T0 + 10 * 24 * HOUR;
    put(`fm/${b.id}/${a.id}`, now - 2 * HOUR - 1); // an old chat line
    put(`fm/${a.id}/${b.id}`, now - 2 * HOUR + MIN); // a fresh one
    put(`p/${a.id}`, now - KEEP_MAX - 1); // an old card
    put(`p/${b.id}`, now - KEEP_MAX + MIN); // a card from this week
    put(`fr/${b.id}/${a.id}`, now - KEEP_MAX + MIN);
    put(`p/${c.id}`, now - MIN); // c gets closed
    put(`fa/${c.id}/${b.id}`, now - MIN); // ... and something waiting for c
    put(`rm/${d.id}`, now - MIN); // d gets deleted
    put(`p/${'e'.repeat(32)}`, now - MIN); // never an account
    put('lobby', now - MIN); // nothing may keep this
    put(`fr/not-an-id/${b.id}`, now - MIN);
    q(env, 'UPDATE accounts SET closed = 1 WHERE id = ?', c.id);
    // live sockets: b stays, c (closed) goes, one that never signed in goes
    clock.set(now - CONNECT_WAIT - SEC);
    const idle = new Client(hub);
    clock.set(now - MIN);
    const sb = await online(hub, b);
    const sc = new Client(hub);
    assert.deepEqual(await sc.login(c), CONNACK_REFUSED, '(closed: refused at login anyway)');
    const scOld = new Client(hub);
    scOld.ws.serializeAttachment({ id: c.id, subs: [], at: now - HOUR }); // signed in before it was closed
    hub.conns.delete(scOld.ws);
    q(env, 'DELETE FROM accounts WHERE id = ?', d.id);
    clock.set(now);
    await hub.alarm();
    assert.deepEqual(stored(hub).sort(), [`fm/${a.id}/${b.id}`, `fr/${b.id}/${a.id}`, `p/${b.id}`].sort());
    assert.deepEqual([sb.closed, scOld.closed, idle.closed], [false, true, true]);
    assert.equal(ctx.alarm, now + RECHECK_EVERY, 'a socket is signed in: the re-check comes first');
    // the default keeps chat lines 24 h
    setCfg(env, 'chat_keep_h', 24);
    clock.set(now + 21 * HOUR); // the line is 22 h 59 min old
    await hub.alarm();
    assert.ok(stored(hub).includes(`fm/${a.id}/${b.id}`));
    clock.set(now + 22 * HOUR + 2 * MIN); // 24 h 1 min
    await hub.alarm();
    assert.ok(!stored(hub).includes(`fm/${a.id}/${b.id}`));
  });

  test('the database not answering: only the age rules run, nothing is deleted for want of an account, the alarm is set again', async () => {
    const { env, ps, hub } = await setup(1);
    const sql = hub.ctx.storage.sql;
    sql.exec('INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?)', R(`p/${ps[0].id}`), new Uint8Array([1]), T0);
    sql.exec('INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?)', R(`p/${'e'.repeat(32)}`), new Uint8Array([1]), T0);
    sql.exec('INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?)', R(`p/${'f'.repeat(32)}`), new Uint8Array([1]), T0 - KEEP_MAX - 1);
    env.DB.prepare = () => {
      throw new Error('D1 down');
    };
    clock.set(T0 + PRUNE_EVERY);
    await hub.alarm();
    assert.deepEqual(stored(hub).sort(), [`p/${'e'.repeat(32)}`, `p/${ps[0].id}`].sort());
    assert.equal(hub.ctx.alarm, T0 + 2 * PRUNE_EVERY);
  });

  test('a hub that wakes with its alarm set keeps it', async () => {
    const env = makeEnv();
    const ctx = new FakeCtx();
    ctx.alarm = T0 + 5 * MIN;
    await makeHubFor(env, ctx);
    assert.equal(ctx.alarm, T0 + 5 * MIN);
  });
});

describe('the re-check (the alarm between two retention runs)', () => {
  // The statements the database is given from now on.
  function d1Log(env) {
    const prepare = env.DB.prepare.bind(env.DB);
    const seen = [];
    env.DB.prepare = (sql) => {
      seen.push(sql);
      return prepare(sql);
    };
    return seen;
  }

  test(`while sockets are signed in the alarm comes every ${RECHECK_EVERY / MIN} min: the sockets of an account closed or blocked meanwhile are closed, with one read`, async () => {
    const { env, ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const ctx = hub.ctx;
    assert.equal(ctx.alarm, T0 + PRUNE_EVERY, 'nobody signed in: the retention run');
    const sa = await online(hub, a);
    assert.equal(ctx.alarm, T0 + RECHECK_EVERY, 'a socket signed in: the re-check comes first');
    clock.add(MIN);
    const sa2 = await online(hub, a);
    const sb = await online(hub, b);
    const sc = await online(hub, c);
    assert.equal(ctx.alarm, T0 + RECHECK_EVERY, 'more sockets do not move it');
    await sa.send(publish(R(`p/${a.id}`), 'card', true));
    clock.set(T0 - CONNECT_WAIT);
    const idle = new Client(hub); // never signs in
    q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', a.id); // the admin panel's BLOCK
    const seen = d1Log(env);
    clock.set(T0 + RECHECK_EVERY);
    await hub.alarm();
    assert.deepEqual([sa.closed, sa2.closed, sb.closed, sc.closed, idle.closed], [true, true, false, false, true]);
    assert.deepEqual(seen, ['SELECT id FROM accounts WHERE closed = 0 AND id IN (SELECT value FROM json_each(?1))']);
    assert.deepEqual(stored(hub), [`p/${a.id}`], 'its retained messages wait for the retention run');
    assert.equal(ctx.alarm, T0 + 2 * RECHECK_EVERY);
    // a hub evicted in between knows when the retention run is due
    const hub2 = await makeHubFor(env, ctx);
    q(env, 'DELETE FROM accounts WHERE id = ?', c.id);
    clock.set(T0 + 2 * RECHECK_EVERY);
    await hub2.alarm();
    assert.deepEqual([sb.closed, sc.closed], [false, true]);
    assert.deepEqual(stored(hub2), [`p/${a.id}`]);
    // the retention run comes when due; the last socket gone, the alarm waits for the next one
    clock.set(T0 + PRUNE_EVERY);
    await hub2.alarm();
    assert.deepEqual(stored(hub2), []);
    assert.equal(ctx.alarm, T0 + PRUNE_EVERY + RECHECK_EVERY);
    await hub2.webSocketClose(sb.ws);
    clock.set(T0 + PRUNE_EVERY + RECHECK_EVERY);
    await hub2.alarm();
    assert.equal(ctx.alarm, T0 + 2 * PRUNE_EVERY);
  });

  test('the database not answering: the re-check closes nothing and comes again', async () => {
    const { env, ps, hub } = await setup(1);
    const s = await online(hub, ps[0]);
    q(env, 'UPDATE accounts SET closed = 1 WHERE id = ?', ps[0].id);
    env.DB.prepare = () => {
      throw new Error('D1 down');
    };
    clock.set(T0 + RECHECK_EVERY);
    await hub.alarm();
    assert.equal(s.closed, false);
    assert.equal(hub.ctx.alarm, T0 + 2 * RECHECK_EVERY);
  });
});
