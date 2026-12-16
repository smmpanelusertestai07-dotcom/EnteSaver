// Signed requests between wa-api and the hosts (src/host/sign.js, design HOSTS AND STORAGE): what is
// signed (method, path, time, body), the 60 s window at its edges, and every way a request fails;
// each host's own key, and the room pass of the Cloudflare host's urls.
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import { test } from 'node:test';
import {
  HOST_KEY, ROOM_PASS_LEN, SIGN_SKEW_MS, checkSigned, hostKey, passedRoom, roomOfPassed, roomPass, sha256Hex, signHeaders, signedJson,
} from '../src/host/sign.js';

const KEY = 'test-only-server-key-0123456789abcdef';
const NOW = 1_800_000_000_000;
const body = new TextEncoder().encode('{"a":1}');

test('a signed request checks; each part it covers changes the answer', async () => {
  const h = await signHeaders(KEY, 'POST', '/v1/mm', body, NOW);
  assert.equal(h['x-wam-ts'], String(NOW));
  assert.match(h['x-wam-sig'], /^[A-Za-z0-9_-]{43}$/);
  assert.equal(await checkSigned(KEY, h, 'POST', '/v1/mm', body, NOW), true);
  assert.equal(await checkSigned(KEY, new Headers(h), 'POST', '/v1/mm', body, NOW), true, 'a Headers object too');
  assert.equal(await checkSigned(KEY + 'x', h, 'POST', '/v1/mm', body, NOW), false, 'another key');
  assert.equal(await checkSigned(KEY, h, 'GET', '/v1/mm', body, NOW), false, 'another method');
  assert.equal(await checkSigned(KEY, h, 'POST', '/v1/match/report', body, NOW), false, 'another path');
  const other = new TextEncoder().encode('{"a":2}');
  assert.equal(await checkSigned(KEY, h, 'POST', '/v1/mm', other, NOW), false, 'another body');
  assert.equal(await checkSigned(KEY, { ...h, 'x-wam-ts': String(NOW + 1) }, 'POST', '/v1/mm', body, NOW), false, 'another time');
});

test('the 60 s window, at its edges', async () => {
  const h = await signHeaders(KEY, 'POST', '/v1/mm', body, NOW);
  for (const [d, ok] of [[SIGN_SKEW_MS, true], [-SIGN_SKEW_MS, true], [SIGN_SKEW_MS + 1, false], [-SIGN_SKEW_MS - 1, false]]) {
    assert.equal(await checkSigned(KEY, h, 'POST', '/v1/mm', body, NOW + d), ok, `clock off by ${d} ms`);
  }
});

test('no key, a short key, bad headers: never accepted', async () => {
  assert.equal(await signHeaders(undefined, 'POST', '/v1/mm', body, NOW), null);
  assert.equal(await signHeaders('short', 'POST', '/v1/mm', body, NOW), null);
  assert.equal(await signedJson('', 'POST', '/v1/mm', {}, NOW), null);
  const h = await signHeaders(KEY, 'POST', '/v1/mm', body, NOW);
  assert.equal(await checkSigned(undefined, h, 'POST', '/v1/mm', body, NOW), false);
  assert.equal(await checkSigned('short', h, 'POST', '/v1/mm', body, NOW), false);
  for (const bad of [
    {}, null, { ...h, 'x-wam-sig': '' }, { ...h, 'x-wam-sig': h['x-wam-sig'].slice(0, 42) },
    { ...h, 'x-wam-sig': h['x-wam-sig'] + 'A' }, { ...h, 'x-wam-sig': h['x-wam-sig'].replace(/.$/, (c) => (c === 'A' ? 'B' : 'A')) },
    { ...h, 'x-wam-ts': '' }, { ...h, 'x-wam-ts': 'abc' }, { ...h, 'x-wam-ts': '1.8e12' }, { ...h, 'x-wam-ts': `-${NOW}` },
    { ...h, 'x-wam-ts': ` ${NOW}` },
  ]) assert.equal(await checkSigned(KEY, bad, 'POST', '/v1/mm', body, NOW), false, JSON.stringify(bad));
});

test('signedJson: the exact bytes it sends are the ones signed', async () => {
  const r = await signedJson(KEY, 'POST', '/v1/match/report', { id: 'x', n: [1, 2] }, NOW);
  assert.equal(r.headers['content-type'], 'application/json');
  assert.equal(new TextDecoder().decode(r.body), '{"id":"x","n":[1,2]}');
  assert.equal(await checkSigned(KEY, r.headers, 'POST', '/v1/match/report', r.body, NOW), true);
  assert.equal(await sha256Hex(new Uint8Array(0)), 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855');
});

test('each host its own key; the shared one only for a host without its own; nothing for another name', () => {
  const env = { MATCH_SERVER_KEY_CF: 'cf-key', MATCH_SERVER_KEY_NODE: 'node-key', MATCH_SERVER_KEY: 'shared' };
  assert.deepEqual(HOST_KEY, { cf: 'MATCH_SERVER_KEY_CF', node: 'MATCH_SERVER_KEY_NODE' });
  assert.deepEqual([hostKey(env, 'cf'), hostKey(env, 'node')], ['cf-key', 'node-key']);
  assert.deepEqual([hostKey({ MATCH_SERVER_KEY: 'shared' }, 'cf'), hostKey({ MATCH_SERVER_KEY_CF: '', MATCH_SERVER_KEY: 'shared' }, 'node')], ['shared', 'shared']);
  assert.equal(hostKey({ MATCH_SERVER_KEY_CF: 'cf-key' }, 'node'), undefined, 'never the other host\'s');
  for (const name of ['other', 'toString', '__proto__', undefined]) assert.equal(hostKey(env, name), undefined, String(name));
  assert.equal(hostKey(undefined, 'cf'), undefined);
});

test('the room pass: 22 characters of HMAC-SHA256 over "WAM1-ROOM\\n<room id>"; only the right one gives the room back', async () => {
  const room = 'q-0123456789abcdef01234567';
  const part = await passedRoom(KEY, room);
  const pass = createHmac('sha256', KEY).update(`WAM1-ROOM\n${room}`).digest().subarray(0, 16).toString('base64url');
  assert.equal(await roomPass(KEY, room), pass);
  assert.equal(part, `${room}_${pass}`);
  assert.equal(pass.length, ROOM_PASS_LEN);
  assert.equal(await roomOfPassed(KEY, part), room);
  const paid = `t-${'0123456789abcdef'}-${'fedcba9876543210'}`; // the longest id wa-api makes (a paid room)
  assert.equal(await roomOfPassed(KEY, await passedRoom(KEY, paid)), paid);
  assert.ok((await passedRoom(KEY, 'a'.repeat(41))).length === 64, 'the longest id with a pass fills the 64 characters');
  assert.equal(await passedRoom(KEY, 'a'.repeat(42)), null);
  assert.equal(await roomOfPassed(KEY, await passedRoom(KEY, 'a_b')), 'a_b', 'a "_" in the id itself');
  const flip = (s, i) => s.slice(0, i) + (s[i] === 'A' ? 'B' : 'A') + s.slice(i + 1);
  for (const [why, bad] of [
    ['the room alone', room],
    ['another key', await passedRoom('another-key-0123456789abcdefghijkl', room)],
    ['another room', `${room}x_${pass}`],
    ['a changed pass', flip(part, part.length - 1)],
    ['a changed room', flip(part, 2)],
    ['no "_"', `${room}${pass}`.padEnd(part.length, 'A')],
    ['too long', `${'a'.repeat(42)}_${pass}`],
    ['nothing', ''],
    ['not text', null],
  ]) assert.equal(await roomOfPassed(KEY, bad), null, why);
  for (const key of [undefined, '', 'short']) {
    assert.equal(await roomPass(key, room), null);
    assert.equal(await roomOfPassed(key, part), null, 'no usable key: nothing passes');
  }
});
