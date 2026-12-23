// A new file of the game goes into the store (tools/load_apk.mjs), and the state of the site is
// changed in one place (tools/state.mjs). The store here answers as Cloudflare's API does.
import test from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { factsOf, withFacts } from '../tools/apk.mjs';
import { forget, listed, load, storeOf } from '../tools/load_apk.mjs';
import { switched } from '../tools/state.mjs';
import { PART_BYTES } from '../../dl/src/build.js';
import { makeApk } from './apk-maker.mjs';
import { CHROME, client, envWith, finished, sha } from './helpers.mjs';

const TOKEN = 'not-a-real-token';

// Cloudflare's store over HTTP; trouble(n, method, key) may answer in its place
function cloud(trouble = () => null) {
  const values = new Map();
  const calls = [];
  const reply = (status, body) => new Response(body, { status });
  const ask = async (url, { method = 'GET', headers, body } = {}) => {
    const u = new URL(url);
    const [, path] = /^\/client\/v4\/accounts\/acc\/storage\/kv\/namespaces\/ns\/(.*)$/.exec(u.pathname);
    const key = decodeURIComponent(path.replace(/^values\//, ''));
    calls.push(`${method} ${key}`);
    if (headers.authorization !== `Bearer ${TOKEN}`) return reply(403, JSON.stringify({ errors: [{ message: 'Authentication error' }] }));
    const odd = trouble(calls.length, method, key);
    if (odd) { if (odd instanceof Error) throw odd; return odd; }
    if (path === 'keys') return reply(200, JSON.stringify({ result: [...values.keys()].filter((k) => k.startsWith(u.searchParams.get('prefix'))).map((name) => ({ name })), result_info: { cursor: '' } }));
    if (method === 'PUT') { values.set(key, Buffer.from(body)); return reply(200, '{}'); }
    if (method === 'DELETE') { values.delete(key); return reply(200, '{}'); }
    return values.has(key) ? reply(200, values.get(key)) : reply(404, '{}');
  };
  const waits = [];
  const wait = async (ms) => { waits.push(ms); };
  return { values, calls, waits, wait, store: storeOf({ token: TOKEN, account: 'acc', namespace: 'ns', ask, wait }), other: storeOf({ token: 'wrong', account: 'acc', namespace: 'ns', ask, wait }) };
}

const quiet = { say: () => {}, day: '2026-12-27' };
const APK = makeApk();
const brandOf = (apk, day = '2026-12-26') => withFacts(finished(), factsOf(apk), day);

test('the file is stored in parts, read back, and the site hands out exactly these bytes', async () => {
  const big = makeApk({ library: randomBytes(PART_BYTES / 2 + 5000) }); // (twice in the file, once for each processor)
  const c = cloud();
  const raw = brandOf(big);
  const build = await load(raw, big, c.store, { ...quiet, wait: c.wait });
  assert.equal(build.id, `s:${sha(big).slice(0, 12)}`);
  assert.deepEqual([...c.values].map(([k, v]) => [k, v.length]).slice(0, 2), [[`${build.id}:000`, PART_BYTES], [`${build.id}:001`, big.length - PART_BYTES]]);
  assert.deepEqual(JSON.parse(c.values.get(`${build.id}:about`)), { version: '1.0.0', bytes: big.length, stored: '2026-12-27' });
  const env = await envWith(null);
  for (const [k, v] of c.values) await env.KV.put(k, v);
  const ask = client(raw, env);
  const start = await ask('/get', { 'user-agent': CHROME });
  const file = await ask(start.to, { 'user-agent': CHROME });
  assert.equal(file.body.length, big.length);
  assert.equal(sha(file.body), sha(big));
});

test('a file that is not the one of brand.json, or must not go out, is not stored', async () => {
  const c = cloud();
  await assert.rejects(load(brandOf(APK), makeApk({ version: '1.0.1', version_code: 8 }), c.store, quiet), /nothing was stored:[\s\S]*version: brand\.json says 1\.0\.0, the file says 1\.0\.1/);
  const debug = makeApk({ certificate: 'debug' });
  await assert.rejects(load(brandOf(debug), debug, c.store, quiet), /debug key/);
  assert.equal(c.calls.length, 0);
});

test('a call that fails is made again; a wrong token is not, and is never shown', async () => {
  const c = cloud((n) => (n === 1 ? new Response('{"errors":[{"message":"try later"}]}', { status: 503 }) : n === 2 ? Object.assign(new TypeError('fetch failed'), { cause: { code: 'ECONNRESET' } }) : null));
  await load(brandOf(APK), APK, c.store, { ...quiet, wait: c.wait });
  assert.deepEqual(c.waits, [5000, 5000]);
  await assert.rejects(load(brandOf(APK), APK, c.other, quiet), (e) => /storing s:[0-9a-f]{12}:000 failed: 403 Authentication error/.test(e.message) && !e.message.includes('wrong'));
  const never = cloud(() => new Response('{}', { status: 500 }));
  await assert.rejects(load(brandOf(APK), APK, never.store, { ...quiet, wait: never.wait }), /failed: 500/);
  assert.equal(never.calls.length, 5);
});

test('it says yes only once every part comes back the same', async () => {
  let reads = 0;
  const slow = cloud((n, method, key) => (method === 'GET' && /:000$/.test(key) && ++reads < 4 ? new Response('{}', { status: 404 }) : null));
  await load(brandOf(APK), APK, slow.store, { ...quiet, wait: slow.wait });
  assert.deepEqual(slow.waits, [10_000, 10_000, 10_000], 'a new value can take a minute');
  const broken = cloud((n, method, key) => (method === 'GET' && /:000$/.test(key) ? new Response('something else') : null));
  await assert.rejects(load(brandOf(APK), APK, broken.store, { ...quiet, wait: broken.wait }), /part 1 does not come back/);
  assert.ok(![...broken.values.keys()].some((k) => k.endsWith(':about')));
});

test('the list of the store, and an old file taken out; never the one players download', async () => {
  const c = cloud();
  const next = makeApk({ version: '1.0.1', version_code: 8 });
  await load(brandOf(APK), APK, c.store, quiet);
  await load(brandOf(next, '2026-12-28'), next, c.store, { ...quiet, day: '2026-12-28' });
  c.values.set('m', Buffer.from('the other page\'s own key'));
  c.values.set(`s:${'0'.repeat(12)}:000`, Buffer.from('a part without the rest'));
  const raw = brandOf(next);
  const all = await listed(raw, c.store);
  assert.deepEqual(all.map((b) => [b.version, b.parts, b.whole, b.current]), [['1.0.0', 1, true, false], ['1.0.1', 1, true, true], ['?', 1, false, false]]);
  await assert.rejects(forget(raw, all[1].id, c.store), /players download it/);
  await assert.rejects(forget(raw, 'm', c.store), /an id looks like/);
  assert.equal(await forget(raw, all[0].id, c.store), 2);
  assert.ok(c.values.has('m') && c.values.has(`${all[1].id}:000`) && !c.values.has(`${all[0].id}:000`));
});

test('the state changes in one place, with the day; "live" only when nothing is missing', () => {
  const raw = finished({ state: 'soon' });
  const none = () => [];
  assert.deepEqual(switched(raw, 'live', { day: '2026-12-27', faults: none }), { ...raw, state: 'live', updated: '2026-12-27' });
  assert.throws(() => switched(raw, 'live', { faults: () => ['the texts are drafts'] }), /not ready for "live":\n  - the texts are drafts/);
  assert.equal(switched(finished(), 'paused', { faults: () => ['x'] }).state, 'paused', 'a pause never waits for anything');
  assert.equal(switched(finished(), 'soon', { faults: () => ['x'] }).state, 'soon');
  assert.throws(() => switched(raw, 'open'), /soon, live, paused/);
});
