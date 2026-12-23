// The Cloudflare host's door on the runtime it has at Cloudflare (cf_local.mjs: workerd, on this machine): what a
// stand-in cannot say, that a line which is over is gone, alone, while the match on the same object goes on; and that
// a room's object is reached with the room's pass only.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { Phone } from '../load/phones.mjs';
import { C as CT, KICK, PHASE, PROTO, S, decodeServer, encodeClient } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { PLACE_LINES, STRAYS, STRAY_PART } from '../src/cf/line.js';
import { END_MS } from '../src/cf/room_do.js';
import { Line, addressOf, configOf, startMatch, ticketOf, until } from './cf_local.mjs';

let host;
const log = [];
before(async () => {
  host = await startMatch({ log: (line) => log.push(line) });
});
after(() => host?.stop());

const helloOf = (ticket) => encodeClient({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket });
const said = (line, type) => line.got.map((b) => decodeServer(new Uint8Array(b))).find((m) => m.type === type);
const EMPTY = Buffer.alloc(0);

/** The line goes on after it was closed: the same message, over and over, until the connection is gone. */
async function goesOn(line, bytes = EMPTY, most = 200000) {
  const sent = await line.goOn(bytes, most);
  await until(`the connection is gone (${sent} messages sent after the close)`, () => line.ended);
}

/** A room of n with its players on it, each a phone that plays, but for the slots left out. */
async function play(t, id, n, without = []) {
  const config = configOf(id, n);
  assert.equal(await host.make(config), true);
  const url = await addressOf(host, id);
  const phones = [];
  for (const { slot } of config.players) {
    if (!without.includes(slot)) phones.push(new Phone({ url, ticket: await ticketOf(config, slot), slot, seed: slot + 1 }));
  }
  await Promise.all(phones.map((p) => p.open()));
  const pump = setInterval(() => phones.forEach((p) => p.pump(performance.now())), 4);
  t.after(() => {
    clearInterval(pump);
    phones.forEach((p) => p.close());
  });
  phones.forEach((p) => p.hello());
  await until('everybody is in', () => phones.every((p) => p.welcome));
  phones.forEach((p) => p.ready());
  return { config, url, phones };
}

describe('the door, on the runtime', () => {
  test('without the room\'s pass there is no object, whatever room_pass says; with it the line opens', async () => {
    const url = await addressOf(host, 'q-door');
    const was = await host.counts();
    for (const on of [true, false]) {
      await host.set({ room_pass: on });
      for (const bad of [url.replace(/_[^_]*$/, ''), `${url.slice(0, -1)}${url.endsWith('A') ? 'B' : 'A'}`, url.replace('q-door', 'q-other')]) assert.equal(await Line.open(bad), 404, bad);
    }
    assert.deepEqual(await host.counts(), was, 'no object was made or asked');
    await host.set({ room_pass: true });
    const line = await Line.open(url);
    assert.ok(line instanceof Line);
    await until('its close', () => line.closed);
    line.sock.destroy();
  });

  test('a room that is not there says so, and its line is over: nothing of what still comes reaches an object, and the connection is gone', async () => {
    const line = await Line.open(await addressOf(host, 'q-nobody'));
    await until('the close', () => line.closed);
    assert.deepEqual([said(line, S.KICK).reason, line.closed], [KICK.ROOM_CLOSED, 4000 + KICK.ROOM_CLOSED]);
    const was = (await host.counts()).messages;
    await goesOn(line);
    assert.equal((await host.counts()).messages, was);
  });

  test(`a player the room put out has his line ended after ${STRAYS} messages more; the match goes on for the others, on the same object`, async (t) => {
    const { config, url, phones } = await play(t, 'q-out', 4, [3]);
    const bad = await Line.open(url);
    bad.send(helloOf(await ticketOf(config, 3)));
    await until('his WELCOME', () => said(bad, S.WELCOME));
    bad.send(encodeClient({ type: CT.READY, ready: 1 }));
    await until('the match has begun', () => phones[0].phase === PHASE.PREP || phones[0].phase === PHASE.FIGHT);
    bad.text('no phone says this');
    await until('the close', () => bad.closed);
    assert.deepEqual([said(bad, S.KICK).reason, bad.closed], [KICK.BAD_MESSAGE, 4000 + KICK.BAD_MESSAGE]);
    const before = await host.look('q-out');
    const { made, messages } = await host.counts();
    const t0 = performance.now();
    await goesOn(bad);
    const now = await host.counts();
    const others = ((performance.now() - t0) / 1000 + 1) * 80 * phones.length;       // (what the other three may have sent meanwhile)
    assert.ok(now.messages - messages <= STRAYS + 1 + others, `${now.messages - messages} messages handed on`);
    await until('the others play on', async () => (await host.look('q-out')).tick > before.tick + 60);
    assert.deepEqual([(await host.counts()).made, (await host.look('q-out')).restarts, phones.map((p) => p.code)], [made, 0, [null, null, null]]);
  });

  test(`long messages count once more for every ${STRAY_PART / 1024} KB`, async (t) => {
    const { config, url } = await play(t, 'q-long', 2, [1]);
    const bad = await Line.open(url);
    bad.send(helloOf(await ticketOf(config, 1)));
    await until('his WELCOME', () => said(bad, S.WELCOME));
    bad.text('no phone says this');
    await until('the close', () => bad.closed);
    const { messages } = await host.counts();
    const long = Buffer.alloc(1 << 20);
    await goesOn(bad, long, 500);
    assert.ok((await host.counts()).messages - messages <= Math.ceil(STRAYS / (1 + long.length / STRAY_PART)) + 1 + 80 * 30);
  });

  test('a line has every message as it was sent: a request that offers to pack them, as no game does, gets one without', async (t) => {
    const offer = { 'sec-websocket-extensions': 'permessage-deflate; client_max_window_bits' };
    const { config, url } = await play(t, 'q-pack', 2, [1]);
    for (const at of [url, await addressOf(host, 'q-nobody')]) {
      const line = await Line.open(at, offer);
      assert.doesNotMatch(line.head, /extensions/i, at);
      line.sock.destroy();
    }
    const line = await Line.open(url, offer);
    line.send(helloOf(await ticketOf(config, 1)));
    await until('his WELCOME, as on any other line', () => said(line, S.WELCOME));
    line.sock.destroy();
  });

  test(`from one address a room keeps at most ${PLACE_LINES} lines that are not gone; another address still comes in`, async (t) => {
    const { config, url } = await play(t, 'q-many', 2, [1]);
    const here = { 'cf-connecting-ip': '203.0.113.7' };
    const lines = [];
    t.after(() => lines.forEach((l) => l.sock?.destroy()));
    // (each takes the place of the one before: closed, and its other side never answers)
    for (let i = 0; i < PLACE_LINES; i++) {
      const l = await Line.open(url, here);
      assert.ok(l instanceof Line, `line ${i + 1}`);
      l.send(helloOf(await ticketOf(config, 1)));
      await until('his WELCOME', () => said(l, S.WELCOME));
      lines.push(l);
    }
    assert.equal(await Line.open(url, here), 503);
    const other = await Line.open(url, { 'cf-connecting-ip': '203.0.113.8' });
    lines.push(other);
    other.send(helloOf(await ticketOf(config, 1)));
    await until('his WELCOME from the other address', () => said(other, S.WELCOME));
    // one that goes makes room for one
    lines[0].sock.destroy();
    await until('a line from there again', async () => {
      const l = await Line.open(url, here);
      if (l === 503) return false;
      lines.push(l);
      return true;
    });
  });

  test('once the match is over every line is closed, and one whose other side says nothing is ended too', async (t) => {
    const { config, url, phones } = await play(t, 'q-end', 2, [1]);
    const silent = await Line.open(url);
    silent.send(helloOf(await ticketOf(config, 1)));
    await until('his WELCOME', () => said(silent, S.WELCOME));
    silent.send(encodeClient({ type: CT.READY, ready: 1 }));
    await until('the match has begun', () => phones[0].phase === PHASE.PREP || phones[0].phase === PHASE.FIGHT);
    phones[0].leave();
    const beat = setInterval(() => silent.closed || silent.send(encodeClient({ type: CT.PING, time: 1 })), 1000);
    t.after(() => clearInterval(beat));
    await until('the result', () => said(silent, S.RESULT));
    await until('the close', () => silent.closed);
    assert.equal(silent.closed, 1000);
    assert.equal(silent.ended, false);
    const t0 = performance.now();
    await until('the connection is gone', () => silent.ended);
    assert.ok(performance.now() - t0 > END_MS / 2, 'a phone had its time to answer');
    assert.equal(host.reports.filter((r) => JSON.parse(r.body).row?.room === 'q-end').length, 1, 'the result was reported');
    // the room is over: its address says so
    const late = await Line.open(url);
    await until('the close', () => late.closed);
    assert.equal(late.closed, 4000 + KICK.ROOM_CLOSED);
    late.sock.destroy();
  });
});
