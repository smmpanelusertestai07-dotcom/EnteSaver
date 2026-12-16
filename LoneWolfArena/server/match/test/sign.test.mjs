// Signed requests between wa-api and the hosts (src/host/sign.js, design HOSTS AND STORAGE): what is
// signed (method, path, time, body), the 60 s window at its edges, and every way a request fails.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { SIGN_SKEW_MS, checkSigned, sha256Hex, signHeaders, signedJson } from '../src/host/sign.js';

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
