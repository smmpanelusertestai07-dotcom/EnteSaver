// Who hears a topic (src/listeners.js), and that the hub (src/hub.js) keeps it right while phones come,
// subscribe, unsubscribe and go, and over a hub that slept: always the sockets a look at every filter
// of every socket finds.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { clock, makeEnv, makeKeys, players, T0 } from '../../test/helpers.mjs';
import { Listeners } from '../src/listeners.js';
import { MAX_SUBS } from '../src/hub.js';
import { matches, okTopic, ROOT } from '../src/mqtt.js';
import { Client, DISCONNECT, makeHubFor, publish, subscribePacket, unsubscribePacket } from './fakes.mjs';

// The same numbers every run (mulberry32).
function random(seed) {
  let a = seed;
  return (n) => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) % n;
  };
}
const LEVELS = ['a', 'b', ''];
// A topic under ROOT/r of one to four more levels, or a filter: some of its levels "+", perhaps "#" at its end.
const topicOf = (r) => [ROOT, 'r', ...Array.from({ length: 1 + r(4) }, () => LEVELS[r(3)])].join('/');
function filterOf(r) {
  const levels = topicOf(r).split('/');
  for (let i = 3; i < levels.length; i++) if (r(4) === 0) levels[i] = '+';
  if (r(5) === 0) levels.push('#');
  return levels.join('/');
}

test('of: the sockets with a filter that matches, each once, whatever was added and removed', () => {
  const r = random(7);
  const held = new Map(Array.from({ length: 25 }, (_, i) => [`s${i}`, new Set()]));
  const all = [...held.keys()];
  const l = new Listeners();
  let heard = 0;
  for (let k = 0; k < 6000; k++) {
    const ws = all[r(all.length)];
    const have = held.get(ws);
    if (r(5) < 2) {
      const f = filterOf(r);
      assert.ok(okTopic(f, true), f);
      have.add(f);
      l.add(ws, f);
    } else if (r(3) === 0 && have.size > 0) {
      const f = [...have][r(have.size)];
      have.delete(f);
      l.remove(ws, f);
    } else l.remove(ws, filterOf(r) + '/x'); // one it does not hold
    const t = topicOf(r);
    const got = [...l.of(t)];
    assert.equal(new Set(got).size, got.length, `${t}: each once`);
    assert.deepEqual(got.sort(), all.filter((w) => [...held.get(w)].some((f) => matches(f, t))).sort(), t);
    heard += got.length;
  }
  assert.ok(heard > 6000, `${heard}`);
  for (const [ws, have] of held) for (const f of have) l.remove(ws, f);
  assert.deepEqual([l.by.size, l.wide.size], [0, 0], 'nothing is left of what was removed');
});

test('the hub: every message reaches exactly the phones with a filter that matches, as they come and go, subscribe and unsubscribe, and after it slept', async () => {
  clock.set(T0);
  await makeKeys(8);
  const env = makeEnv();
  const ps = await players(env, 8, 'L');
  const r = random(11);
  let hub = await makeHubFor(env);
  let phones = []; // {c, p, subs}
  const join = async () => {
    const p = ps[r(ps.length)];
    const c = new Client(hub);
    assert.equal((await c.login(p))[0].body[1], 0);
    phones.push({ c, p, subs: [] });
    phones = phones.filter((x) => !x.c.closed); // (an account's fourth socket closes its first)
  };
  let heard = 0;
  for (let k = 0; k < 1500; k++) {
    clock.set(Date.now() + 1000);
    const what = r(12);
    if (phones.length < 4 || (what === 0 && phones.length < 14)) await join();
    const x = phones[r(phones.length)];
    if (what === 1) {
      // it goes: with a DISCONNECT, or its link breaks
      if (r(2)) await x.c.send(DISCONNECT);
      else {
        x.c.ws.closed = { code: 1006 };
        await hub.webSocketError(x.c.ws);
      }
      phones = phones.filter((y) => y !== x);
      continue;
    }
    if (what === 2) {
      // the hub slept: a new one on the same storage and sockets
      hub = await makeHubFor(env, hub.ctx);
      for (const y of phones) y.c.hub = hub;
    }
    if (what < 6 && x.subs.length < MAX_SUBS - 3) {
      const add = Array.from({ length: 1 + r(3) }, () => filterOf(r));
      await x.c.send(subscribePacket(1, ...add));
      x.subs = [...new Set([...x.subs, ...add])];
    } else if (what < 8 && x.subs.length > 0) {
      const gone = [x.subs[r(x.subs.length)], filterOf(r)];
      await x.c.send(unsubscribePacket(2, ...gone));
      x.subs = x.subs.filter((f) => !gone.includes(f));
    }
    const y = phones[r(phones.length)];
    const t = topicOf(r);
    for (const z of phones) z.c.take();
    await y.c.send(publish(t, `${k}`));
    const line = `${t.replace(`${ROOT}/`, '')}=${k}`;
    for (const z of phones) {
      const want = z.subs.some((f) => matches(f, t)) ? [line] : [];
      assert.deepEqual(z.c.publishes(), want, `${k}: ${t}`);
      heard += want.length;
    }
  }
  assert.ok(heard > 1500, `${heard}`);
});

test('a message asks nothing about the sockets that do not hear it', async () => {
  clock.set(T0);
  const env = makeEnv();
  const ps = await players(env, 2, 'M');
  const hub = await makeHubFor(env);
  const [a, b] = [new Client(hub), new Client(hub)];
  await a.login(ps[0]);
  await b.login(ps[1]);
  const room = `${ROOT}/r/abc`;
  await b.send(subscribePacket(1, room));
  await a.send(publish(room, 'first'));
  let asked = 0;
  const list = hub.ctx.getWebSockets;
  hub.ctx.getWebSockets = () => {
    asked++;
    return list.call(hub.ctx);
  };
  for (const c of [a, b]) {
    const { ws } = c;
    const { subs } = hub.conn(ws);
    hub.conn(ws).subs = new Proxy(subs, { get: (o, k) => (asked++, Reflect.get(o, k)) });
  }
  b.take();
  await a.send(publish(room, 'second'), publish(`${ROOT}/r/other`, 'third'));
  assert.deepEqual([b.publishes(), asked], [['r/abc=second'], 0]);
});
