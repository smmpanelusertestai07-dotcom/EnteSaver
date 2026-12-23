// Protocol v1 (codec.js against design/MATCH_SERVER.txt): every message both ways round trips,
// the sizes are the design's, wrong lengths, counts, types and versions are refused, and the
// vectors file for the Unity client is exactly what the codec makes.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import {
  C,
  ME_BYTES,
  OTHER_BYTES,
  ProtoError,
  S,
  TICK_BYTES,
  decodeClient,
  decodeServer,
  encodeClient,
  encodeServer,
  q,
} from '../src/core/codec.js';
import { SAMPLES, buildVectors } from './vectors.mjs';

const enc = (dir, m) => (dir === 'c2s' ? encodeClient(m) : encodeServer(m));
const dec = (dir, b) => (dir === 'c2s' ? decodeClient(b) : decodeServer(b));
const fromHex = (h) => Uint8Array.from(Buffer.from(h, 'hex'));

function refuses(dir, bytes, code) {
  assert.throws(
    () => dec(dir, bytes),
    (e) => e instanceof ProtoError && e.code === code,
    `${Buffer.from(bytes).toString('hex')} should be ${code}`,
  );
}

test('every message type both ways round trips through its bytes', () => {
  const seen = new Set();
  for (const [name, dir, msg] of SAMPLES) {
    const bytes = enc(dir, msg);
    assert.deepEqual(dec(dir, bytes), msg, name);
    seen.add(`${dir}:${msg.type}`);
  }
  for (const t of Object.values(C)) assert.ok(seen.has(`c2s:${t}`), `client type ${t} has a sample`);
  for (const t of Object.values(S)) assert.ok(seen.has(`s2c:${t}`), `server type ${t} has a sample`);
});

test('sizes are the design file\'s', () => {
  assert.equal(TICK_BYTES, 10);
  assert.equal(ME_BYTES, 72);
  assert.equal(OTHER_BYTES, 14);
  const by = Object.fromEntries(SAMPLES.map(([name, dir, m]) => [name, enc(dir, m)]));
  assert.equal(by.welcome.length, 28);
  assert.equal(by.input_2_ticks.length, 11 + 2 * 10);
  assert.equal(by.input_4_ticks.length, 11 + 4 * 10);
  assert.equal(by.ping.length, 5);
  assert.equal(by.server_pong.length, 9);
  assert.equal(by.pick.length, 2);
  assert.equal(by.leave.length, 1);
  assert.equal(by.kick.length, 2);
  assert.equal(by.error.length, 3);
  assert.equal(by.round.length, 34 + 2);
  assert.equal(by.result.length, 8 + 14 * 2);
  assert.equal(by.snapshot_empty.length, 11 + 72 + 3);
  // the full sample: one other, one frag, events of 10+6+7+5+3+15+8+13+4+2+8 bytes
  assert.equal(by.snapshot.length, 11 + 72 + 1 + 14 + 1 + 7 + 1 + (10 + 6 + 7 + 5 + 3 + 15 + 8 + 13 + 4 + 2 + 8));
  assert.equal(by.hello.length, 6 + 'eyJyIjoiYWJjIn0.c2ln'.length);
});

test('a message one byte short or one byte long is malformed', () => {
  for (const [name, dir, msg] of SAMPLES) {
    const bytes = enc(dir, msg);
    refuses(dir, bytes.subarray(0, bytes.length - 1), 'MALFORMED');
    const long = new Uint8Array(bytes.length + 1);
    long.set(bytes);
    refuses(dir, long, 'MALFORMED');
    assert.ok(name);
  }
});

test('unknown types, other versions, bad counts and bad strings are refused', () => {
  refuses('c2s', new Uint8Array(0), 'MALFORMED');
  refuses('c2s', Uint8Array.of(0x7f), 'UNKNOWN_TYPE');
  refuses('c2s', Uint8Array.of(S.SNAPSHOT), 'UNKNOWN_TYPE');
  refuses('s2c', Uint8Array.of(C.INPUT), 'UNKNOWN_TYPE');
  const hello = encodeClient({ type: C.HELLO, proto: 1, numbers: 2, ticket: 'abc' });
  for (const v of [0, 2, 255]) {
    const other = hello.slice();
    other[1] = v;
    refuses('c2s', other, 'BAD_VERSION');
  }
  const welcome = encodeServer(SAMPLES.find(([n]) => n === 'welcome')[2]);
  welcome[1] = 2;
  refuses('s2c', welcome, 'BAD_VERSION');
  const input = encodeClient(SAMPLES.find(([n]) => n === 'input_2_ticks')[2]);
  for (const count of [0, 1, 3, 9]) {
    const b = input.slice();
    b[1] = count;
    refuses('c2s', b, 'MALFORMED');
  }
  refuses('c2s', Uint8Array.of(C.HELLO, 1, 2, 0, 0, 0), 'MALFORMED'); // no ticket
  refuses('c2s', Uint8Array.of(C.HELLO, 1, 2, 0, 1, 0, 0x0a), 'MALFORMED'); // a control character
  refuses('s2c', Uint8Array.of(S.SNAPSHOT, ...new Array(10 + 72).fill(0), 0, 0, 1, 99), 'MALFORMED'); // event 99
  assert.throws(() => encodeClient({ type: C.HELLO, proto: 1, numbers: 2, ticket: 'x'.repeat(1025) }), TypeError);
  assert.throws(() => encodeClient({ type: C.PICK, gun: 256 }), TypeError);
  assert.throws(() => encodeServer({ type: S.KICK, reason: -1 }), TypeError);
});

test('the wire conversions keep their meaning', () => {
  assert.equal(q.yaw16(0), 0);
  assert.equal(q.yaw16(Math.PI), 32768);
  assert.equal(q.yaw16(-Math.PI / 2), 49152);
  assert.equal(q.yaw16(2 * Math.PI), 0);
  assert.ok(Math.abs(q.yawOf16(q.yaw16(0.6)) - 0.6) < (Math.PI * 2) / 65536);
  assert.equal(q.pitch16(Math.PI / 2), 32767);
  assert.equal(q.pitch16(-3), -32767);
  assert.ok(Math.abs(q.pitchOf16(q.pitch16(-0.5)) + 0.5) < 1e-4);
  assert.equal(q.pos16(1), 64);
  assert.equal(q.pos16(1000), 32767);
  assert.equal(q.stick8(1.5), 127);
  assert.equal(q.stickOf8(-128), -1);
  assert.equal(q.hp10(199.95), 2000);
  assert.equal(q.ms16(0.45), 450);
  assert.equal(q.ms16(100), 65535);
});

test('vectors/protocol_v1.json is what the codec makes, and decodes to its fields', () => {
  const file = JSON.parse(readFileSync(new URL('./vectors/protocol_v1.json', import.meta.url), 'utf8'));
  const now = JSON.parse(JSON.stringify(buildVectors()));
  assert.deepEqual(file, now, 'stale vectors: run node match/test/make_vectors.mjs');
  for (const m of file.messages) assert.deepEqual(dec(m.dir, fromHex(m.hex)), m.fields, m.name);
  for (const b of file.bad) refuses(b.dir, fromHex(b.hex), b.error);
  assert.ok(file.bad.length >= 2 * file.messages.length + 10);
});
