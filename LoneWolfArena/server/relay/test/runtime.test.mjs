// The relay on the runtime it has at Cloudflare (local.mjs: workerd, on this machine): what a stand-in cannot say,
// whether a line that is over is gone, and that a request the door refuses never reaches the hub.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { SHUT_PLACE, STRAY_BURST } from '../src/hub.js';
import { ROOT, T, parsePublish, split } from '../src/mqtt.js';
import { MIN, Player, makeKeys } from '../../test/helpers.mjs';
import { DISCONNECT, PINGREQ, connectPacket, lineHeaders, publish, relayPass, subscribePacket } from './fakes.mjs';
import { Line, startRelay } from './local.mjs';

const R = (t) => `${ROOT}/${t}`;
const HERE = { 'cf-connecting-ip': '203.0.113.7' };
const THERE = { 'cf-connecting-ip': '203.0.113.8' };
const ENDED = 'wa-relay: every line was ended, the phones open theirs again';

let phones;
let relay;
const log = [];
before(async () => {
  await makeKeys(4);
  phones = ['A', 'B', 'C', 'D'].map((n) => new Player(n));
  relay = await startRelay(phones.map((p) => p.pk), { log: (line) => log.push(line) });
});
after(() => relay?.stop());

async function until(what, done) {
  const t = Date.now();
  while (!done()) {
    assert.ok(Date.now() - t < 20000, `${what}: not within 20 s`);
    await new Promise((ok) => setTimeout(ok, 5));
  }
}

const packets = (line) => line.packets.flatMap((b) => split(b).packets);

// A phone's line, signed in; signed: its request brings the sign-in too.
async function online(p, headers = {}, signed = true) {
  const line = await Line.open(relay, { ...headers, ...(signed ? lineHeaders(p) : {}) });
  assert.ok(line instanceof Line, `refused: ${line}`);
  line.send(connectPacket(p.id, relayPass(p)), subscribePacket(1, R('lobby'), R('p/+')));
  await until('the answers', () => packets(line).length >= 2);
  assert.deepEqual([...packets(line)[0].body], [0, 0]);
  return line;
}

const hears = async (from, to, text) => {
  from.send(publish(R('lobby'), text));
  await until(`"${text}"`, () => packets(to).some((p) => p.type === T.PUBLISH && Buffer.from(parsePublish(p.flags, p.body).payload).toString() === text));
};

describe('on the runtime', () => {
  test('with relay_signed_door on, a request without the sign-in gets 403 and never reaches the hub, however many come; one with it opens a line', async () => {
    await relay.set({ relay_signed_door: true });
    for (let i = 0; i < 50; i++) assert.equal(await Line.open(relay, i % 2 ? HERE : {}), 403);
    assert.equal(await Line.open(relay, lineHeaders(phones[0], Date.now(), phones[1].sk)), 403);
    assert.deepEqual(await relay.counts(), { made: 0, asked: 0, messages: 0 });
    const line = await online(phones[0]);
    assert.deepEqual(await relay.counts(), { made: 1, asked: 1, messages: 2 });
    line.sock.destroy();
    await relay.set({ relay_signed_door: false });
  });

  test(`a line that never signed in and goes on after the hub closed it is gone after ${STRAY_BURST} messages; every other line is ended with it and comes back, and what the hub had stored is there`, async () => {
    const [a, b] = [await online(phones[0], THERE), await online(phones[1], HERE, false)];
    await hears(a, b, 'before');
    a.send(publish(R(`p/${phones[0].id}`), 'card', true));
    const bad = await Line.open(relay, HERE);
    bad.send(PINGREQ);
    await until('the hub\'s close', () => bad.closed === 1000);
    const was = await relay.counts();
    await bad.goOn(Buffer.alloc(0));
    const now = await relay.counts();
    // (the one after the last of them ends it; a few more may reach the hub while it writes down who it was)
    const handed = now.messages - was.messages;
    assert.ok(handed > STRAY_BURST && handed < 2 * STRAY_BURST, `${handed} messages`);
    await Promise.all([a.gone, b.gone]);
    assert.equal(log.filter((l) => l === ENDED).length, 1, log.join('\n'));
    // the phones come back; its address gets no line without a sign-in for a while
    assert.equal(await Line.open(relay, HERE), 503, `for ${SHUT_PLACE / MIN} minutes`);
    const [a2, b2] = [await online(phones[0], THERE), await online(phones[1], HERE)];
    assert.equal((await relay.counts()).made, now.made + 1);
    await hears(b2, a2, 'after');
    await until('the stored card', () => packets(a2).some((p) => p.type === T.PUBLISH && parsePublish(p.flags, p.body).topic === R(`p/${phones[0].id}`)));
    for (const l of [a2, b2]) l.sock.destroy();
  });

  test('a line has every message as it was sent: a request that offers to pack them, as no game does, gets one without', async () => {
    const offer = { 'sec-websocket-extensions': 'permessage-deflate; client_max_window_bits' };
    const one = await Line.open(relay, offer);
    assert.doesNotMatch(one.head, /extensions/i);
    one.sock.destroy();
    const line = await online(phones[2], offer);
    await hears(line, line, 'as on any other');
    const was = (await relay.counts()).messages;
    line.sock.write(Buffer.from([0xc2, 0x81, 0, 0, 0, 0, 0])); // (its first bits say: packed)
    await until('the close', () => line.closed === 1002);
    assert.equal((await relay.counts()).messages, was, 'and the hub is not handed one that is');
    line.sock.destroy();
  });
});
