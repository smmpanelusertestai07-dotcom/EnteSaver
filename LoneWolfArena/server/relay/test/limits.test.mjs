// What a connection and an account may send and what it may cost (src/hub.js, its first lines): the
// bytes of a WebSocket message and of a second, the filters of a packet, and the rows of the hub's
// storage in the daily budget. And that a relayed match with voice, as both games send it, is within
// all of it.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { after, before, describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import {
  BYTES_BURST,
  BYTES_PER_S,
  CONNECT_MESSAGE,
  HEARD_BURST,
  HEARD_BY,
  HEARD_PER_S,
  LOBBY_BURST,
  LOBBY_PER_S,
  MAX_MESSAGE,
  MAX_PAYLOAD,
  MAX_RETAINED_PER_ID,
  MAX_SUBS,
  RATE_PER_S,
  SLOW_BURST,
  SLOW_EACH,
  SLOW_PER_S,
  SAME_MS,
  STORED_BURST,
  STORED_PER_S,
  WRITE_COST,
} from '../src/hub.js';
import { ROOT } from '../src/mqtt.js';
import { MIN, SEC, T0, clock, makeEnv, makeKeys, players, setCfg } from '../../test/helpers.mjs';
import { Client, FakeCtx, FakeSocket, PINGREQ, connectPacket, makeHubFor, publish, relayPass, subscribePacket, unsubscribePacket } from './fakes.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const R = (t) => `${ROOT}/${t}`;
const CONNACK_OK = [{ type: 2, body: [0, 0] }];
const id = (i) => i.toString(16).padStart(32, '0'); // an account id nobody has

async function setup(n, limits) {
  clock.set(T0);
  const env = makeEnv(limits ? { RELAY_LIMITS: JSON.stringify(limits) } : {});
  const ps = await players(env, n, 'L');
  const ctx = new FakeCtx();
  const hub = await makeHubFor(env, ctx);
  return { env, ps, hub, ctx, sql: ctx.storage.sql };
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

const glue = (...packets) => Uint8Array.from(Buffer.concat(packets));

// A publish on a topic that is `size` bytes as a packet (128 to 16,383 of them after its header).
function publishOf(topic, size) {
  const p = publish(R(topic), 'x'.repeat(size - 5 - R(topic).length));
  assert.equal(p.length, size);
  return p;
}

// n more phones that hear a topic (signed in before; the next message finds them).
function crowd(hub, n, topic) {
  const socks = Array.from({ length: n }, (_, i) => {
    const ws = new FakeSocket();
    hub.ctx.acceptWebSocket(ws);
    ws.serializeAttachment({ id: id(100000 + hub.ctx.sockets.length + i), subs: [R(topic)], at: T0 });
    return ws;
  });
  hub.heard = null;
  return socks;
}

// Runs fn with the hub's log lines caught.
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

describe('bytes', () => {
  test('a WebSocket message of 2, 4 or 32 MiB in packets of two bytes closes the socket, signed in or not, and the hub goes on with a heap of 128 MB', async () => {
    const child = spawn(process.execPath, ['--disable-warning=ExperimentalWarning', '--max-old-space-size=128', fileURLToPath(new URL('heap.mjs', import.meta.url)), '2', '4', '32']);
    let out = '';
    let err = '';
    child.stdout.on('data', (d) => (out += d));
    child.stderr.on('data', (d) => (err += d));
    const [code, signal] = await new Promise((r) => child.on('close', (...a) => r(a)));
    assert.deepEqual([code, signal], [0, null], `the hub's process ended early after ${out.trim() || 'nothing'}: ${/FATAL ERROR:.*/.exec(err)?.[0] ?? err.slice(-300)}`);
    assert.deepEqual(
      out.trim().split('\n').map((l) => JSON.parse(l)),
      [2, 4, 32].flatMap((mib) => [false, true].map((signedIn) => ({ mib, signedIn, closed: true, hears: ['lobby=still here'] }))),
    );
  });

  test(`a message of ${MAX_MESSAGE} bytes is taken, one byte more closes the socket; the biggest one the games make goes through whole`, async () => {
    const { ps, hub } = await setup(3);
    const listener = await online(hub, ps[2], 'r/room1');
    const a = await online(hub, ps[0]);
    clock.add(10 * SEC);
    const eight = (last) => glue(...Array.from({ length: 7 }, () => publishOf('r/room1', MAX_MESSAGE / 8)), publishOf('r/room1', MAX_MESSAGE / 8 + last));
    assert.equal(eight(0).length, MAX_MESSAGE);
    await a.send(eight(0));
    assert.deepEqual([a.closed, listener.publishes().length], [false, 8]);
    clock.add(10 * SEC);
    await a.send(eight(1));
    assert.deepEqual([a.closed, listener.publishes().length], [true, 0]);
    // both games fill a message while it is under 65,536 bytes (cloud.gd FLUSH_MAX), at most as many
    // packets as the pace has in hand (SEND_BURST 30): the last one may be the largest there is
    const b = await online(hub, ps[1]);
    clock.add(10 * SEC);
    const biggest = glue(...Array.from({ length: 28 }, () => publishOf('r/room1', 2340)), publish(R('r/room1'), 'y'.repeat(MAX_PAYLOAD)), PINGREQ);
    assert.ok(28 * 2340 < 65536 && 29 * 2340 > 65536 && biggest.length > 80 * 1024 && biggest.length < MAX_MESSAGE, `${biggest.length} bytes`);
    await b.send(biggest);
    assert.deepEqual([b.closed, listener.publishes().length], [false, 29]);
  });

  test(`before its sign-in a socket may send ${CONNECT_MESSAGE} bytes in all; what comes while its login waits for the database is not kept past them`, async () => {
    const { env, ps, hub } = await setup(2);
    const [a, b] = ps;
    // in one message, though the CONNECT in front of it is good
    const big = new Client(hub);
    const connect = connectPacket(a.id, relayPass(a));
    assert.ok(connect.length < 512, `a CONNECT is ${connect.length} bytes`);
    await big.send(glue(connect, new Uint8Array(CONNECT_MESSAGE + 1 - connect.length)));
    assert.deepEqual([big.take(), big.closed], [[], true]);
    // in several, while the database is asked
    let answer;
    const asked = new Promise((r) => {
      answer = r;
    });
    const prepare = env.DB.prepare.bind(env.DB);
    env.DB.prepare = (sql) => {
      const st = prepare(sql);
      return /^SELECT pk FROM accounts/.test(sql) ? { bind: (...v) => ({ first: async () => (await asked, st.bind(...v).first()) }) } : st;
    };
    const sub = (c, i) => hub.webSocketMessage(c.ws, subscribePacket(i, R(`r/room${i}`)));
    const [slow, busy] = [new Client(hub), new Client(hub)];
    const all = [hub.webSocketMessage(slow.ws, connect), sub(slow, 1), sub(slow, 2)];
    all.push(hub.webSocketMessage(busy.ws, connectPacket(b.id, relayPass(b))));
    let sent = connect.length;
    for (let i = 1; sent <= CONNECT_MESSAGE; i++) {
      assert.equal(busy.closed, false, `${sent} bytes`);
      sent += subscribePacket(i, R(`r/room${i}`)).length;
      all.push(sub(busy, i));
    }
    assert.equal(busy.closed, true, 'closed as it comes, before the database answered');
    answer();
    await Promise.all(all);
    assert.deepEqual(slow.take().map((p) => p.type), [2, 9, 9], 'a login\'s own SUBSCRIBEs wait their turn');
    assert.deepEqual([busy.take(), slow.closed], [[], false]);
  });

  test('a text message closes the socket: packets come in binary ones (MQTT 3.1.1, 6.0)', async () => {
    const { ps, hub } = await setup(1);
    const a = await online(hub, ps[0]);
    await a.send('\u00c0\u0000');
    assert.deepEqual([a.take(), a.closed], [[], true]);
  });

  test(`an account's sockets may send ${BYTES_BURST / 1024} KB at once and ${BYTES_PER_S / 1024} KB a second, together: past that the one that sends closes, and a new one goes on with what is left`, async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const listener = await online(hub, c, 'r/room1');
    const [a1, a2, b1] = [await online(hub, a), await online(hub, a), await online(hub, b)];
    clock.add(10 * SEC);
    const kb16 = publishOf('r/room1', 16 * 1024);
    const some = async (s, n) => {
      for (let i = 0; i < n; i++) await s.send(kb16);
      return [s.closed, listener.publishes().length];
    };
    assert.deepEqual(await some(a1, 8), [false, 8]);
    assert.deepEqual(await some(a2, 8), [false, 8], 'the burst, from two sockets');
    assert.deepEqual(await some(a2, 1), [true, 0], 'one more: closed, not passed on');
    assert.equal(a1.closed, false, 'its other socket stays');
    assert.deepEqual(await some(b1, 16), [false, 16], 'another account has its own');
    // a new socket does not start with a full allowance
    const a3 = await online(hub, a);
    assert.deepEqual(await some(a3, 1), [true, 0]);
    // each second brings BYTES_PER_S more (what went over is owed first)
    clock.add(SEC);
    const a4 = await online(hub, a);
    clock.add(SEC);
    assert.deepEqual(await some(a4, 5), [false, 5]);
    for (let s = 0; s < 20; s++) {
      clock.add(SEC);
      assert.deepEqual(await some(a4, 4), [false, 4], `second ${s}`);
    }
    // the hub forgets an account's count once it is full again
    assert.equal(hub.bytes.size, 3);
    clock.add(10 * SEC);
    await hub.alarm();
    assert.equal(hub.bytes.size, 0);
  });

  test(`an account's messages reach at most ${HEARD_BURST} phones at once and ${HEARD_PER_S} a second, a phone counted for each message it hears, all the account's sockets together: past that a message comes back to its own socket only; no socket closes for it`, async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const N = 200;
    const [one] = crowd(hub, N - 1, 'r/hall');
    const heard = () => one.out.splice(0).length;
    const socks = [await online(hub, a, 'r/room1'), await online(hub, a), await online(hub, a, 'r/hall')];
    const other = await online(hub, b);
    const mate = await online(hub, c, 'r/room1');
    const say = async (s, n, text = 'x') => {
      for (let i = 0; i < n; i++) await s.send(publish(R('r/hall'), text));
      return heard();
    };
    clock.add(10 * SEC);
    assert.equal(HEARD_BURST / N, 20);
    assert.deepEqual([await say(socks[0], 10), await say(socks[1], 10), socks[2].publishes().length], [10, 10, 20]);
    assert.deepEqual([await say(socks[1], 20), socks[2].publishes().length], [0, 0]);
    assert.deepEqual([await say(socks[2], 30), socks[2].publishes().length], [0, 30], 'its own come back');
    // another account has its own
    assert.deepEqual([await say(other, 10), socks.map((s) => s.closed)], [10, [false, false, false]]);
    for (let s = 1; s <= 10; s++) {
      clock.add(SEC);
      let n = 0;
      for (const x of socks) n += await say(x, 100);
      assert.equal(n, HEARD_PER_S / N, `second ${s}`);
    }
    // a card is stored all the same, for who asks for it later
    await socks[0].send(publish(R(`p/${a.id}`), 'my card', true));
    await other.send(subscribePacket(1, R('p/+')));
    assert.deepEqual(other.publishes(), [`*p/${a.id}=my card`]);
    // the hub forgets the count once it is full again
    assert.ok(hub.reach.size > 0);
    clock.add((HEARD_BURST / HEARD_PER_S) * SEC);
    await hub.alarm();
    assert.equal(hub.reach.size, 0);
    // a match: eight phones, and one of them sends 120 packets every second (as many as a socket may).
    // (The alarm closed the listeners above: no database knows their accounts.)
    const room = crowd(hub, 6, 'r/room1');
    for (let s = 0; s < 30; s++) {
      clock.add(SEC);
      for (let i = 0; i < RATE_PER_S; i++) await mate.send(publish(R('r/room1'), 'a state'));
      assert.equal(room[0].out.splice(0).length, RATE_PER_S);
    }
    assert.equal(mate.closed, false);
  });

  test(`the lobby: of an account's messages ${LOBBY_BURST} at once and one every ${1 / LOBBY_PER_S} s reach the others there, all its sockets together; one more comes back to its own socket only, and no socket closes for it`, async () => {
    const { ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const s = await online(hub, a, 'lobby', 'r/room1');
    const second = await online(hub, a, 'lobby');
    const other = await online(hub, b, 'lobby', 'r/room1');
    const say = async (w, n, topic = 'lobby') => {
      for (let i = 0; i < n; i++) await w.send(publish(R(topic), 'hi'));
      return [other, s, second].map((x) => x.publishes().length);
    };
    assert.deepEqual(await say(s, LOBBY_BURST), new Array(3).fill(LOBBY_BURST));
    assert.deepEqual(await say(s, 5), [0, 5, 0]);
    assert.deepEqual(await say(second, 5), [0, 0, 5]);
    assert.deepEqual(await say(s, 100, 'r/room1'), [100, 100, 0], 'a room has no such limit');
    // another phone has its own
    const third = await online(hub, c, 'lobby');
    assert.deepEqual(await say(third, 3), [3, 3, 3]);
    assert.equal(third.publishes().length, 3);
    // as often as the games ever announce, once every 2 s: all come back, and the others hear it all along
    clock.add(LOBBY_BURST / LOBBY_PER_S * SEC);
    await say(s, LOBBY_BURST);
    let far = 0;
    let gap = 0;
    for (let t = 0, last = 0; t < 600; t += 2) {
      clock.add(2 * SEC);
      const [o, own] = await say(s, 1);
      assert.equal(own, 1);
      if (o) {
        gap = Math.max(gap, t - last);
        last = t;
        far++;
      }
    }
    assert.deepEqual([far, gap], [600 * LOBBY_PER_S, 1 / LOBBY_PER_S]);
    // three a minute, as a phone in the lobby does: every one of them, for hours
    clock.add(LOBBY_BURST / LOBBY_PER_S * SEC);
    for (let i = 0; i < 540; i++) {
      clock.add(20 * SEC);
      assert.deepEqual(await say(s, 1), [1, 1, 1]);
    }
    assert.deepEqual([s, second, other, third].map((x) => x.closed), [false, false, false, false]);
    // the hub forgets the count once it is full again
    assert.ok(hub.said.size > 0);
    clock.add(LOBBY_BURST / LOBBY_PER_S * SEC);
    await hub.alarm();
    assert.equal(hub.said.size, 0);
  });

  test(`outside rooms and groups ${SLOW_BURST / 1024} KB of an account's messages at once and ${SLOW_PER_S / 1024} KB a second reach the others, all its sockets and all topics together; more comes back to its own socket only, and no socket closes for it`, async () => {
    const { ps, hub } = await setup(4);
    const [a, b, c, d] = ps;
    const socks = [await online(hub, a), await online(hub, a), await online(hub, a, 'mm/seek')];
    const others = [await online(hub, b, `u/${b.id}`, 'mm/seek', 'p/+'), await online(hub, c, `u/${c.id}`)];
    const room = await online(hub, d, 'r/room1', 'g/gid0123', 'g/gid0123/v', `u/${d.id}`);
    const bytes = (s) => s.publishes().reduce((n, p) => n + p.length, 0);
    const big = MAX_PAYLOAD - 100;
    const slow = [`u/${b.id}`, `u/${c.id}`, 'mm/seek', `p/${a.id}`]; // (the search on the socket that hears it)
    const secs = 60;
    clock.add(SEC * 60);
    let heard = 0;
    let own = 0;
    for (let t = 0; t < secs; t++) {
      clock.add(SEC);
      for (let k = 0; k < 4; k++) await socks[k % 3].send(publish(R(slow[k]), 'x'.repeat(big)));
      for (const s of others) heard += bytes(s);
      own += socks[2].publishes().length;
    }
    const most = SLOW_BURST + secs * SLOW_PER_S;
    assert.ok(heard <= most && heard > most - 5 * MAX_PAYLOAD, `${heard} of ${4 * secs * big} bytes, ${most} at the most`);
    assert.deepEqual([own, socks.map((s) => s.closed)], [secs, [false, false, false]], 'its own search came back every time');
    // a match and a group: all of it, as much as an account may send
    for (const topic of ['r/room1', 'g/gid0123', 'g/gid0123/v']) {
      for (let t = 0; t < 20; t++) {
        clock.add(SEC);
        for (let k = 0; k < 60; k++) await socks[0].send(publishOf(topic, 1000));
        assert.equal(room.publishes().length, 60, topic);
      }
    }
    // a short message counts for what every message has around it
    clock.add((SLOW_BURST / SLOW_PER_S) * SEC);
    for (let i = 0; i < 1000; i++) {
      if (i % 100 === 0) clock.add(SEC);
      await socks[i % 2].send(publish(R(`u/${b.id}`), 'x'));
    }
    const short = others[0].publishes().length;
    assert.ok(short <= (SLOW_BURST + 11 * SLOW_PER_S) / (SLOW_EACH + 1) && short > 700, `${short} of 1000`);
    // a room's host whom many ask to join: four answers of 1500 bytes a second, for an hour
    const host = await online(hub, c);
    clock.add(SEC);
    for (let t = 0; t < 3600; t++) {
      clock.add(SEC);
      for (let k = 0; k < 4; k++) await host.send(publish(R(`u/${d.id}`), 'x'.repeat(1500)));
      assert.equal(room.publishes().length, 4);
    }
    // the hub forgets the count once it is full again
    assert.ok(hub.slow.size > 0);
    clock.add((SLOW_BURST / SLOW_PER_S) * SEC);
    await hub.alarm();
    assert.equal(hub.slow.size, 0);
  });

  test('of an account that sends all it can on three sockets, one of them to another phone\'s inbox, that phone hears under 100 KB; the others go on', async () => {
    const { ps, hub } = await setup(4);
    const [a, b, c, d] = ps;
    const inbox = await online(hub, b, `u/${b.id}`, 'r/room1');
    const lobby = await online(hub, d, 'lobby');
    const friend = await online(hub, c);
    const socks = [await online(hub, a), await online(hub, a), await online(hub, a)];
    clock.add(10 * SEC);
    const topics = [`u/${b.id}`, 'lobby', 'lobby'];
    let heard = 0;
    for (let i = 0; i < RATE_PER_S; i++) {
      for (let k = 0; k < 3; k++) if (!socks[k].closed) await socks[k].send(publish(R(topics[k]), 'x'.repeat(MAX_PAYLOAD)));
      for (const p of inbox.publishes()) heard += p.length;
      lobby.take();
    }
    assert.deepEqual(socks.map((s) => s.closed), [true, true, true]);
    assert.ok(heard > 0 && heard < 100 * 1024, `${heard} bytes`);
    await friend.send(publish(R('r/room1'), 'a state'));
    assert.deepEqual([inbox.publishes(), inbox.closed], [['r/room1=a state'], false]);
  });
});

describe('a relayed match with voice', () => {
  // What ONE phone sends the relay in a match, talking and firing its fastest gun all the time: the
  // busiest of 60 seconds of the Godot game's own senders (scripts/cloud.gd: state, voice, events,
  // pings, their sealing and pace; the Unity port has the same). [phones, their packets a second,
  // their bytes a second, WebSocket messages a second]
  const MATCHES = {
    '1 v 1': [2, 57, 18213, 24],
    'DUO, four phones': [4, 59, 21383, 24],
    'SQUAD, eight phones': [8, 63, 25659, 24],
    'SQUAD, two phones, their host playing six bots': [2, 101, 33873, 48],
  };

  for (const [name, [phones, packets, bytes, messages]] of Object.entries(MATCHES)) {
    test(`${name}: ${packets} packets and ${bytes} bytes a second from each phone, every packet arrives and nobody is cut`, async () => {
      const { ps, hub } = await setup(phones);
      const room = [];
      for (const p of ps) room.push(await online(hub, p, 'r/room1'));
      const size = Math.floor(bytes / packets);
      const packet = publishOf('r/room1', size);
      const last = publishOf('r/room1', size + (bytes - size * packets));
      const secs = phones > 4 ? 40 : 120;
      for (let s = 0; s < secs; s++) {
        let left = packets;
        for (let m = 0; m < messages; m++) {
          clock.set(T0 + (10 + s) * SEC + Math.floor((m * SEC) / messages));
          const n = Math.ceil(left / (messages - m));
          left -= n;
          const msg = glue(...Array.from({ length: n }, (_, i) => (left === 0 && i === n - 1 ? last : packet)));
          for (const c of room) await c.send(msg);
        }
        for (const c of room) {
          assert.equal(c.closed, false, `second ${s}`);
          assert.equal(c.ws.out.length - c.seen, phones * packets, `second ${s}`);
          c.ws.out.length = 0;
          c.seen = 0;
        }
      }
    });
  }

  test('a phone whose link held everything back, so that a whole pace of packets lands at once, is not cut either', async () => {
    const { ps, hub } = await setup(2);
    const [a, b] = [await online(hub, ps[0], 'r/room1'), await online(hub, ps[1], 'r/room1')];
    // (the games' pace is 30 packets at once and 80 a second, and a stalled link stops their states:
    // no more than 110 packets land in one second)
    const packet = publishOf('r/room1', 889); // a voice frame, the largest kind there is all the time
    for (let k = 0; k < 6; k++) {
      clock.add(5 * SEC);
      await a.send(glue(...Array.from({ length: 74 }, () => packet)), glue(...Array.from({ length: 36 }, () => packet)));
      assert.deepEqual([a.closed, b.take().length], [false, 110]);
    }
  });
});

describe('rows', () => {
  const card = (n, size = 1750) => String(n).padStart(size, 'c'); // about what a player card has
  const cards = (sql, n, size) => {
    for (let i = 0; i < n; i++) sql.exec('INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?)', R(`p/${id(i)}`), Buffer.from(card(i, size)), T0);
  };
  // What the hub's storage read and wrote while fn ran.
  const rowsOf = async (sql, fn) => {
    const was = [sql.read, sql.written];
    await fn();
    return { read: sql.read - was[0], written: sql.written - was[1] };
  };
  const used = (hub, p) => {
    const b = hub.budget.get(p.id);
    return b.n + b.u;
  };

  test(`a SUBSCRIBE or an UNSUBSCRIBE with more than ${MAX_SUBS} filters closes the socket, and nothing is read for it`, async () => {
    const { ps, hub, sql } = await setup(1);
    cards(sql, 20);
    for (const make of [subscribePacket, unsubscribePacket]) {
      const a = await online(hub, ps[0]);
      await a.send(make(1, ...new Array(MAX_SUBS).fill(R('p/+'))));
      assert.equal(a.closed, false);
      a.take();
      const rows = await rowsOf(sql, () => a.send(make(2, ...new Array(MAX_SUBS + 1).fill(R('p/+')))));
      assert.deepEqual([a.take(), a.closed, rows], [[], true, { read: 0, written: 0 }]);
    }
  });

  test('the stored messages come once for a filter that is new to the connection: not again for one it holds or one named twice; after an UNSUBSCRIBE they do', async () => {
    const { ps, hub, sql } = await setup(1);
    cards(sql, 20);
    const a = await online(hub, ps[0]);
    await a.send(subscribePacket(1, R('p/+'), R('p/+'), R('p/+')));
    assert.deepEqual([a.take().map((p) => p.type).join(), sql.log.filter((x) => /^SELECT topic, payload/.test(x)).length], [`9${',3'.repeat(20)}`, 1]);
    const rows = await rowsOf(sql, async () => {
      for (let i = 0; i < 10; i++) await a.send(subscribePacket(2 + i, R('p/+')));
    });
    assert.deepEqual([a.take().map((p) => p.type), rows], [new Array(10).fill(9), { read: 0, written: 0 }]);
    await a.send(unsubscribePacket(20, R('p/+')), subscribePacket(21, R('p/+')));
    assert.equal(a.publishes().length, 20);
  });

  test(`the stored messages an account's SUBSCRIBEs bring have at most ${STORED_BURST / 1024 / 1024} MB at once and ${STORED_PER_S / 1024} KB a second, all its sockets together: what is over them comes with a later SUBSCRIBE`, async () => {
    const { ps, hub, sql } = await setup(3);
    const [a, b, c] = ps;
    const N = 400;
    cards(sql, N);
    const friend = await online(hub, c, 'r/room1');
    const socks = [await online(hub, a, 'r/room1'), await online(hub, a, 'r/room1'), await online(hub, a, 'r/room1')];
    // the list opened on a socket: how many cards came, and the bytes of all that came
    let bytes = 0;
    const open = async (s) => {
      await s.send(subscribePacket(1, R('p/+')), unsubscribePacket(2, R('p/+')));
      const got = s.ws.out.slice(s.seen).filter((x) => x[0] >> 4 === 3);
      s.take();
      for (const x of got) bytes += x.length;
      return got.length;
    };
    const list = N * (1750 + 2 + 3 + R(`p/${id(0)}`).length); // (a packet's head has three bytes, the topic's length two)
    const whole = Math.floor(STORED_BURST / list);
    assert.ok(whole >= 5, `${whole} openings one after the other`);
    for (let i = 0; i < whole; i++) assert.equal(await open(socks[i % 3]), N, `opening ${i}`);
    assert.equal(bytes, whole * list);
    // over it: a part of the list, then none, and nothing is read for them; no socket closes
    for (const s of socks) await open(s);
    const near = (most) => bytes <= most && bytes > most - 12 * 1024; // (as long as the longest message fits)
    assert.ok(near(STORED_BURST), `${bytes} bytes`);
    const rows = await rowsOf(sql, async () => {
      for (let i = 0; i < 40; i++) assert.equal(await open(socks[i % 3]), 0);
    });
    assert.deepEqual(rows, { read: 0, written: 0 });
    // live messages, and what other accounts are brought, go on as ever
    await friend.send(publish(R('r/room1'), 'a state'));
    assert.deepEqual(socks.map((s) => [s.closed, s.publishes()]), new Array(3).fill([false, ['r/room1=a state']]));
    assert.equal(await open(await online(hub, b)), N);
    bytes = 0;
    for (let s = 1; s <= 20; s++) {
      clock.add(SEC);
      for (const x of socks) await open(x);
      assert.ok(bytes <= s * STORED_PER_S + 12 * 1024 && bytes > s * STORED_PER_S - 12 * 1024, `second ${s}: ${bytes} bytes`);
    }
    // the list is whole again once it has room; a rest brings the burst back, and the hub forgets the count
    clock.add(Math.ceil((list / STORED_PER_S) * SEC));
    assert.equal(await open(socks[0]), N);
    assert.equal(hub.brought.size, 3);
    clock.add(2 * Math.ceil((STORED_BURST / STORED_PER_S) * SEC));
    await hub.alarm();
    assert.equal(hub.brought.size, 0);
    for (let i = 0; i < whole; i++) assert.equal(await open(socks[i % 3]), N);
  });

  test(`a card that is stored as it is already is passed on, but written again only ${SAME_MS / MIN} minutes later`, async () => {
    const { ps, hub, sql } = await setup(2);
    const [a, b] = ps;
    const listener = await online(hub, b, 'p/+');
    const s = await online(hub, a);
    const say = async (text) => {
      const { written } = await rowsOf(sql, () => s.send(publish(R(`p/${a.id}`), text, true)));
      assert.deepEqual(listener.publishes(), [`p/${a.id}=${text}`]);
      return written;
    };
    const at = () => sql.exec('SELECT at FROM retained WHERE topic = ?', R(`p/${a.id}`)).one().at - T0;
    assert.equal(await say(card(1)), 3, 'new: its row and one of each index');
    for (let i = 0; i < 20; i++) {
      clock.add(SEC);
      assert.equal(await say(card(1)), 0);
    }
    assert.equal(await say(card(2)), 1, 'changed: replaced');
    assert.equal(await say(card(2, 1751)), 1);
    assert.equal(at(), 20 * SEC);
    clock.add(SAME_MS - SEC);
    assert.equal(await say(card(2, 1751)), 0);
    clock.add(SEC);
    assert.equal(await say(card(2, 1751)), 1, 'the same for an hour: its age starts again');
    assert.equal(at(), 20 * SEC + SAME_MS);
  });

  test(`every row the storage reads or writes for an account's packets counts in its daily budget, a read one as a packet, a written one as ${WRITE_COST}`, async () => {
    const { ps, hub, ctx, sql } = await setup(1, { day: 100000, save: 10000 });
    const [a] = ps;
    cards(sql, 60);
    const s = await online(hub, a);
    await s.send(PINGREQ);
    const step = async (what, { free = 0, ...want }, ...sent) => {
      const was = used(hub, a);
      const rows = await rowsOf(sql, () => s.send(...sent));
      assert.deepEqual(rows, want, what);
      assert.equal(used(hub, a) - was, sent.length + rows.read - free + WRITE_COST * rows.written, what);
      assert.equal(s.closed, false, what);
    };
    clock.add(SEC);
    const letter = (i, text = 'a letter') => publish(R(`fm/${id(i)}/${a.id}`), text, true);
    await step('a PINGREQ, a live message', { read: 0, written: 0 }, PINGREQ, publish(R('lobby'), 'hello'));
    // (that count is for everybody: the one whose card came first does not pay for it)
    await step('the first new card since the hub woke: all stored messages are counted', { read: 60, free: 60, written: 3 }, publish(R(`p/${a.id}`), 'first', true));
    await step('all cards', { read: 61, written: 0 }, subscribePacket(1, R('p/+')));
    await step('one topic nothing is stored for', { read: 0, written: 0 }, subscribePacket(2, R(`rm/${a.id}`)));
    await step('a new letter', { read: 1, written: 3 }, letter(1));
    await step('another one in its place', { read: 1, written: 1 }, letter(1, 'another'));
    await step('the same again', { read: 1, written: 0 }, letter(1, 'another'));
    await step('deleted', { read: 1, written: 1 }, letter(1, ''));
    await step('deleted again', { read: 0, written: 0 }, letter(1, ''));
    for (let i = 1; i < MAX_RETAINED_PER_ID; i++) {
      if (i % 100 === 0) clock.add(SEC);
      await s.send(letter(i));
    }
    clock.add(SEC);
    await step('one letter more than an account may have stored: only counted', { read: MAX_RETAINED_PER_ID, written: 0 }, letter(900));
    // the count itself is a row as it is written down
    const before = used(hub, a);
    const rows = await rowsOf(sql, () => hub.webSocketClose(s.ws));
    assert.deepEqual(rows, { read: 0, written: 1 });
    assert.equal(sql.exec('SELECT n FROM budget WHERE id = ?', a.id).one().n, before + WRITE_COST);
    const woken = await makeHubFor(hub.env, ctx);
    const again = await online(woken, a);
    await again.send(PINGREQ);
    assert.equal(used(woken, a), before + WRITE_COST + 1);
  });

  test('with the check of used passwords on, the rows a sign-in writes count too; one the budget has no room for is refused', async () => {
    const { env, ps, hub, sql } = await setup(1, { day: 2 * WRITE_COST + 2, save: 2 * WRITE_COST });
    setCfg(env, 'relay_replay_check', true);
    try {
      let a;
      assert.deepEqual(await rowsOf(sql, async () => (a = await online(hub, ps[0]))), { read: 0, written: 1 });
      assert.equal(used(hub, ps[0]), WRITE_COST);
      await a.send(PINGREQ, PINGREQ);
      clock.add(SEC);
      // (the second one reads the first one's row and writes its own)
      const b = new Client(hub);
      const lines = await logged(async () => assert.deepEqual(await b.login(ps[0]), []));
      assert.deepEqual([a.closed, b.ws.closed, lines], [true, { code: 1000, reason: 'bye' }, ['wa-relay: an account used up its daily budget']]);
    } finally {
      setCfg(env, 'relay_replay_check', false);
    }
  });

  test('a packet counts one, and one more for each whole KB of it: an account that sends all the bytes a second it may is cut once it sent about as many KB as its budget has packets', async () => {
    const { ps, hub } = await setup(2, { day: 2000 });
    const [a, b] = ps;
    const small = await online(hub, b);
    // (three bytes of a packet are its head)
    for (const [size, count] of [[889, 1], [1026, 1], [1027, 2], [2050, 2], [2051, 3], [16386, 16]]) {
      clock.add(SEC);
      const was = hub.budget.has(b.id) ? used(hub, b) : 0;
      await small.send(publishOf('r/room1', size));
      assert.equal(used(hub, b) - was, count, `${size} bytes`);
    }
    const s = await online(hub, a);
    let kb = 0;
    await logged(async () => {
      for (; !s.closed && kb < 4000; kb += 64) {
        clock.add(SEC);
        await s.send(glue(...Array.from({ length: 4 }, () => publishOf('r/room1', 16 * 1024))));
      }
    });
    assert.ok(kb > 1200 && kb < 2000, `${kb} KB`);
  });

  test(`a message counts as much again for every ${HEARD_BY} phones that hear it; fewer than that count nothing`, async () => {
    const { ps, hub } = await setup(2, { day: 100000, save: 10000 });
    const [a, b] = ps;
    const [one] = crowd(hub, HEARD_BY - 1, 'lobby');
    crowd(hub, 2 * HEARD_BY + 5, 'r/hall');
    const s = await online(hub, a, 'r/room1');
    const friend = await online(hub, b, 'r/room1');
    await s.send(PINGREQ);
    const count = async (packet) => {
      clock.add(SEC);
      const was = used(hub, a);
      await s.send(packet);
      return used(hub, a) - was;
    };
    assert.equal(await count(publish(R('lobby'), 'hello')), 1, `${HEARD_BY - 1} hear it`);
    crowd(hub, 1, 'lobby');
    assert.equal(await count(publish(R('lobby'), 'hello')), 2);
    assert.equal(one.out.length, 2, 'they heard both');
    assert.equal(await count(publish(R('r/hall'), 'hello')), 3);
    assert.equal(await count(publishOf('r/hall', 5 * 1024)), 5 * 3, 'five for its KB, and as much again twice');
    assert.equal(await count(publish(R('r/room1'), 'a state')), 1);
    assert.equal(await count(publish(R('r/nobody'), 'a state')), 1);
    assert.deepEqual([s.closed, friend.publishes()], [false, ['r/room1=a state']]);
  });

  // One account's three sockets do `turn` as fast as the packet limit lets them until the hub closes
  // them: how many seconds that took, and the rows of the storage.
  async function untilCut(day, turn) {
    const { ps, hub, sql } = await setup(1, { day });
    cards(sql, 100, 40); // (short ones: their rows count, not their bytes)
    const socks = [await online(hub, ps[0]), await online(hub, ps[0]), await online(hub, ps[0])];
    let secs = 0;
    let n = 0;
    let rows;
    const lines = await logged(async () => {
      rows = await rowsOf(sql, async () => {
        for (; socks.some((s) => !s.closed) && secs < 600; secs++) {
          clock.add(SEC);
          for (let k = 0; k < RATE_PER_S / 2 - 1; k++) for (const s of socks) if (!s.closed) await s.send(...turn(ps[0], n++));
          for (const s of socks) s.ws.out.length = s.seen = 0;
        }
      });
    });
    assert.ok(socks.every((s) => s.closed), `still open after ${secs} s`);
    assert.deepEqual(lines, ['wa-relay: an account used up its daily budget']);
    return { ...rows, secs };
  }

  test('an account that asks for the stored messages again and again is cut within its budget', async () => {
    const { read, written } = await untilCut(20000, () => [unsubscribePacket(1, R('p/+')), subscribePacket(2, R('p/+'))]);
    assert.ok(read > 15000 && read + WRITE_COST * written <= 20000 + 101 + 4 * WRITE_COST, `${read} rows read, ${written} written`);
  });

  test('an account that writes changing letters on all the topics it may keep is cut within its budget', async () => {
    const { read, written } = await untilCut(20000, (p, n) => [publish(R(`fr/${id(n % 128)}/${p.id}`), `letter ${n}`, true)]);
    assert.ok(written > 300 && read + WRITE_COST * written <= 20000 + 128 + 7 * WRITE_COST, `${read} rows read, ${written} written`);
  });

  test('an account that signs in, says one thing and hangs up, again and again, is refused within its budget', async () => {
    const { ps, hub, sql } = await setup(1, { day: 5000 });
    let logins = 0;
    const rows = await rowsOf(sql, async () => {
      for (; logins < 1000; logins++) {
        clock.add(100);
        const c = new Client(hub);
        if ((await c.login(ps[0]))[0].body[1] !== 0) break;
        await c.send(PINGREQ);
        await hub.webSocketClose(c.ws);
      }
    });
    assert.ok(logins > 90 && logins < 100, `${logins} logins`);
    assert.ok(WRITE_COST * rows.written <= 5000 + WRITE_COST, `${rows.written} rows written`);
  });
});
