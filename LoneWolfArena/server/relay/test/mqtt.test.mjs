// The relay's packets and topic rules (src/mqtt.js): pure functions.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import {
  ROOT,
  T,
  TOPIC_MAX,
  connack,
  matches,
  mayPublish,
  mayRetain,
  maySubscribe,
  okTopic,
  packet,
  parseConnect,
  parsePublish,
  parseSub,
  pingresp,
  publishPacket,
  retainedIds,
  split,
  suback,
  unsuback,
} from '../src/mqtt.js';
import { connectPacket, publish, subscribePacket, unsubscribePacket } from './fakes.mjs';

const enc = new TextEncoder();
const R = (t) => `${ROOT}/${t}`;
const ME = 'a'.repeat(32);
const YOU = 'b'.repeat(32);
const body = (pkt) => split(pkt).packets[0].body;

describe('split and packet', () => {
  test('remaining length: 1 to 4 bytes, at every boundary', () => {
    for (const [n, head] of [
      [0, [0]],
      [127, [0x7f]],
      [128, [0x80, 0x01]],
      [16383, [0xff, 0x7f]],
      [16384, [0x80, 0x80, 0x01]],
      [2097151, [0xff, 0xff, 0x7f]],
      [2097152, [0x80, 0x80, 0x80, 0x01]],
    ]) {
      const p = packet(0x30, new Uint8Array(n));
      assert.deepEqual([...p.subarray(1, 1 + head.length)], head, String(n));
      assert.equal(p.length, 1 + head.length + n);
      const s = split(p, 1 << 22);
      assert.deepEqual([s.bad, s.packets.length, s.packets[0].body.length, s.rest.length], [false, 1, n, 0], String(n));
    }
  });

  test('whole packets, a partial one kept as the rest, one cut in its length bytes', () => {
    const a = publish(R('lobby'), 'one');
    const b = publish(R('lobby'), 'x'.repeat(300));
    const both = Uint8Array.from([...a, ...b]);
    const s = split(both);
    assert.deepEqual([s.packets.length, s.rest.length, s.bad], [2, 0, false]);
    assert.deepEqual([s.packets[0].type, s.packets[0].flags], [T.PUBLISH, 0]);
    for (let cut = 0; cut < both.length; cut++) {
      const first = split(both.subarray(0, cut));
      assert.equal(first.bad, false);
      const again = split(Uint8Array.from([...first.rest, ...both.subarray(cut)]));
      assert.equal(first.packets.length + again.packets.length, 2, `cut at ${cut}`);
      assert.equal(again.rest.length, 0);
    }
    assert.deepEqual(split(new Uint8Array(0)), { packets: [], rest: new Uint8Array(0), bad: false });
  });

  test('oversized (over max) and malformed (a fifth length byte) packets are bad', () => {
    assert.equal(split(packet(0x30, new Uint8Array(1001)), 1000).bad, true);
    assert.equal(split(packet(0x30, new Uint8Array(1000)), 1000).bad, false);
    // the announced length alone decides: the bytes need not have come yet
    assert.equal(split(packet(0x30, new Uint8Array(5000)).subarray(0, 10), 1000).bad, true);
    assert.equal(split(Uint8Array.from([0x30, 0xff, 0xff, 0xff, 0xff, 0x01])).bad, true);
    assert.equal(split(Uint8Array.from([0x30, 0xff, 0xff, 0xff])).bad, false, 'not complete yet');
  });

  test('with a most it stops at the first packet over it: the rest is not looked at', () => {
    const ping = [0xc0, 0];
    const pings = (n, ...more) => Uint8Array.from([...Array.from({ length: n }, () => ping).flat(), ...more]);
    assert.deepEqual([split(pings(5), 1000, 5).packets.length, split(pings(5), 1000, 5).rest.length], [5, 0]);
    for (const more of [[], ping, [0x30, 0xff, 0xff, 0xff, 0xff, 0x01]]) {
      const s = split(pings(6, ...more), 1000, 5);
      assert.deepEqual([s.packets.length, s.bad, [...s.rest]], [6, false, more]);
    }
  });

  test('the builders: CONNACK, SUBACK (granted and refused), UNSUBACK, PINGRESP, PUBLISH with and without retain', () => {
    assert.deepEqual([...connack(0)], [0x20, 2, 0, 0]);
    assert.deepEqual([...connack(5)], [0x20, 2, 0, 5]);
    assert.deepEqual([...suback(0x1234, 2)], [0x90, 4, 0x12, 0x34, 0, 0]);
    assert.deepEqual([...suback(7, [0, 0x80, 0])], [0x90, 5, 0, 7, 0, 0x80, 0]);
    assert.deepEqual([...unsuback(0xfffe)], [0xb0, 2, 0xff, 0xfe]);
    assert.deepEqual([...pingresp()], [0xd0, 0]);
    const p = publishPacket('a/b', enc.encode('hi'));
    assert.deepEqual([...p], [0x30, 7, 0, 3, 97, 47, 98, 104, 105]);
    assert.equal(publishPacket('a/b', enc.encode('hi'), true)[0], 0x31);
  });
});

describe('parsers', () => {
  test('CONNECT as the game sends it: the user name and the password; a will is skipped', () => {
    assert.deepEqual(parseConnect(body(connectPacket(ME, '123.abc=='))), { user: ME, pass: '123.abc==', keepAlive: 60, clientId: 'lw0123456789abcdef0123' });
    const s = (t) => [t.length >> 8, t.length & 0xff, ...enc.encode(t)];
    const will = Uint8Array.from([...s('MQTT'), 4, 0x80 | 0x40 | 0x04 | 0x02, 0, 30, ...s('c'), ...s('will/topic'), ...s('bye'), ...s(ME), ...s('p')]);
    assert.deepEqual(parseConnect(will), { user: ME, pass: 'p', keepAlive: 30, clientId: 'c' });
    const none = Uint8Array.from([...s('MQTT'), 4, 0x02, 0, 60, ...s('c')]);
    assert.deepEqual(parseConnect(none), { user: '', pass: '', keepAlive: 60, clientId: 'c' });
    for (const bad of [
      Uint8Array.from([...s('MQIsdp'), 3, 0x02, 0, 60, ...s('c')]),
      Uint8Array.from([...s('MQTT'), 5, 0x02, 0, 60, ...s('c')]),
      Uint8Array.from([...s('MQTT'), 4, 0xc2, 0, 60, ...s('c'), ...s(ME)]),
      Uint8Array.from([...s('MQTT'), 4]),
      Uint8Array.from([0, 4, 0x4d, 0x51, 0xff, 0x54, 4, 0x02, 0, 60]),
      new Uint8Array(0),
    ]) {
      assert.equal(parseConnect(bad), null);
    }
  });

  test('PUBLISH at QoS 0 (retain or not, an empty payload); QoS 1 and 2 are not taken', () => {
    const p = split(publish(R('p/' + ME), 'card', true)).packets[0];
    assert.deepEqual(parsePublish(p.flags, p.body), { topic: R('p/' + ME), payload: enc.encode('card'), retain: true });
    const e = split(publish(R('fr/' + ME + '/' + YOU), '', true)).packets[0];
    assert.equal(parsePublish(e.flags, e.body).payload.length, 0);
    assert.equal(parsePublish(0x02, Uint8Array.from([0, 1, 97, 0, 1, 104])), null, 'QoS 1');
    assert.equal(parsePublish(0x04, Uint8Array.from([0, 1, 97, 0, 1])), null, 'QoS 2');
    assert.equal(parsePublish(0, Uint8Array.from([0, 9, 97])), null, 'topic cut short');
    assert.equal(parsePublish(0, Uint8Array.from([0])), null);
  });

  test('SUBSCRIBE and UNSUBSCRIBE: the packet id and every filter', () => {
    assert.deepEqual(parseSub(body(subscribePacket(9, R('lobby'), R('p/+'))), true), { pid: 9, topics: [R('lobby'), R('p/+')] });
    assert.deepEqual(parseSub(body(unsubscribePacket(300, R('lobby'))), false), { pid: 300, topics: [R('lobby')] });
    assert.equal(parseSub(Uint8Array.from([0, 1]), true), null, 'no filter');
    assert.equal(parseSub(Uint8Array.from([0]), true), null);
    assert.equal(parseSub(Uint8Array.from([0, 1, 0, 5, 97]), true), null, 'cut short');
    // with a most: one filter more is none
    for (const [make, qos] of [[subscribePacket, true], [unsubscribePacket, false]]) {
      const some = (n) => body(make(1, ...Array.from({ length: n }, (_, i) => R(`r/${i}`))));
      assert.deepEqual([parseSub(some(3), qos, 3).topics.length, parseSub(some(4), qos, 3)], [3, null]);
    }
  });
});

describe('topics', () => {
  test('matches: exact, "+" one level, "#" the rest (and the parent)', () => {
    assert.equal(matches('a/b', 'a/b'), true);
    assert.equal(matches('a/b', 'a/c'), false);
    assert.equal(matches('a/+', 'a/b'), true);
    assert.equal(matches('a/+', 'a/b/c'), false);
    assert.equal(matches('a/+', 'a'), false);
    assert.equal(matches('a/+/c', 'a/b/c'), true);
    assert.equal(matches('a/#', 'a/b/c'), true);
    assert.equal(matches('a/#', 'a'), true);
    assert.equal(matches('a/b/#', 'a/c/d'), false);
    assert.equal(matches('a/b', 'a/b/c'), false);
    assert.equal(matches(R('fr/' + ME + '/+'), R('fr/' + ME + '/' + YOU)), true);
    assert.equal(matches(R('fr/' + ME + '/+'), R('fr/' + YOU + '/' + ME)), false);
  });

  test('okTopic: under ROOT, at most 200 characters, no NUL; wildcards only in filters, as whole levels, "#" last', () => {
    for (const t of [R('lobby'), R('u/' + ME), R('g/abc/v'), R('x'.repeat(TOPIC_MAX - ROOT.length - 1))]) assert.equal(okTopic(t), true, t);
    for (const t of ['lobby', `${ROOT}`, 'other/v1/lobby', R('x'.repeat(TOPIC_MAX)), R('a\u0000b'), R('p/+'), R('#'), R('a+b'), 7, null]) {
      assert.equal(okTopic(t), false, String(t));
    }
    for (const f of [R('p/+'), R('fr/' + ME + '/+'), R('g/#'), R('+/x'), R('#'), R('lobby')]) assert.equal(okTopic(f, true), true, f);
    for (const f of [R('p/a+'), R('p/+a'), R('g/#/v'), R('g/a#'), R('##'), 'lonewolfarena/#', '#']) assert.equal(okTopic(f, true), false, f);
  });

  test('maySubscribe: one class at a time; of u, fr, fa, fm only one\'s own', () => {
    const ok = [
      'lobby', 'p/+', 'rm/+', 'mm/seek', 'mm/t2', 'mm/g4', 'r/room1', 'g/gid1', 'g/gid1/v', 'g/#', 'c/123456', 'gc/12',
      `u/${ME}`, `fr/${ME}/+`, `fa/${ME}/+`, `fm/${ME}/+`, `fm/${ME}/${YOU}`, 'newclass/x',
    ];
    for (const f of ok) assert.equal(maySubscribe(ME, R(f)), true, f);
    const no = ['#', '+/x', '+/+/+', `u/${YOU}`, 'u/+', 'u/#', `u/${ME}/x`, `fr/${YOU}/+`, 'fr/+/+', 'fr/#', `fa/${YOU}/${ME}`, `fm/+/${ME}`, `fr/${ME}`, `fm/${ME}/+/x`];
    for (const f of no) assert.equal(maySubscribe(ME, R(f)), false, f);
  });

  test('mayPublish / mayRetain: cards and requests only by their writer; the receiver may delete; nothing else retained', () => {
    const cases = [
      // [topic, retain, empty, allowed]
      [`p/${ME}`, true, false, true],
      [`p/${ME}`, false, false, true],
      [`p/${ME}`, true, true, true],
      [`p/${YOU}`, true, false, false],
      [`p/${YOU}`, false, false, false],
      [`p/${YOU}`, true, true, false],
      [`p/${ME}/x`, true, false, false],
      [`rm/${ME}`, true, false, true],
      [`rm/${YOU}`, true, true, false],
      [`fr/${YOU}/${ME}`, true, false, true],
      [`fa/${YOU}/${ME}`, true, false, true],
      [`fm/${YOU}/${ME}`, true, false, true],
      [`fm/${YOU}/${ME}`, false, false, true],
      [`fr/${YOU}/${ME}`, true, true, true],
      [`fr/${ME}/${YOU}`, true, true, true], // read: the receiver clears it
      [`fm/${ME}/${YOU}`, true, true, true],
      [`fr/${ME}/${YOU}`, true, false, false], // never write in another's name
      [`fr/${ME}/${YOU}`, false, true, false],
      [`fm/${YOU}/${'c'.repeat(32)}`, true, true, false], // a third party
      [`fr/not-an-id/${ME}`, true, false, false],
      [`fr/not-an-id/${ME}`, true, true, true], // (an old odd one can still be cleared)
      [`fr/${YOU}`, true, false, false],
      [`fr/${YOU}/${ME}/x`, true, false, false],
      ['lobby', false, false, true],
      ['lobby', true, false, false],
      ['lobby', true, true, false],
      [`u/${YOU}`, false, false, true],
      [`u/${YOU}`, true, false, false],
      ['r/room', false, false, true],
      ['g/gid/v', false, false, true],
      ['mm/seek', false, false, true],
      ['c/123456', false, false, true],
    ];
    for (const [t, retain, empty, want] of cases) {
      assert.equal(mayPublish(ME, R(t), retain, empty), want, `${t} retain=${retain} empty=${empty}`);
      if (retain) assert.equal(mayRetain(ME, R(t), empty), want, t);
    }
  });

  test('retainedIds: the accounts a stored topic belongs to', () => {
    assert.deepEqual(retainedIds(R(`p/${ME}`)), [ME]);
    assert.deepEqual(retainedIds(R(`rm/${ME}`)), [ME]);
    assert.deepEqual(retainedIds(R(`fm/${YOU}/${ME}`)), [YOU, ME]);
    for (const t of [R('lobby'), R(`p/${ME}/x`), R(`fr/${ME}`), 'other/v1/p/x', R(`u/${ME}`)]) assert.equal(retainedIds(t), null, t);
  });
});
