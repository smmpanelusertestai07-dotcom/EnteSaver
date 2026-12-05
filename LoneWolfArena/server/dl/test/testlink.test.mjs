// The test link (SERVER.txt DOWNLOAD SITE, THE TEST SLOT): /<TOKEN>/t/<key>/<name> serves the test
// build that tools/pack.sh --test stored (the KV key "t" and its parts "t:<id>:000", ...) through the
// build's own code (src/file.js), only while the test is there, its time is not up, and the key and
// the name are its own; never counted, never on the page. Anything else under t/ is the bare 404.
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { describe, test } from 'node:test';
import { BARE_CSP, HEADERS } from '../src/http.js';
import { buildOf } from '../src/build.js';
import { BASE, Ctx, ORIGIN, dlEnv, downloads, get, handle, makeBuild, publish } from './helpers.mjs';

const HOUR = 3600 * 1000;
const KEY = '0123456789abcdef0123456789abcdef'; // a made-up key with letters (for the case tests)
const isTestKey = (k) => k === 't' || /^t:[0-9a-f]{12}:[0-9]{3}$/.test(k);
const isBuildKey = (k) => k === 'm' || /^[0-9a-f]{12}:[0-9]{3}$/.test(k);

// A test build stored the way pack.sh --test stores it: {bytes, t (its manifest), url}. o: name,
// key, until, size, and build (a makeBuild() to store as the test, e.g. the bytes of the build).
async function putTest(env, o = {}) {
  const b = o.build ?? makeBuild({ size: o.size ?? 2500 });
  const { id, size, parts, psize, sha256 } = b.entry;
  const t = { id, name: o.name ?? 'WolfArena-test.apk', size, parts, psize, sha256, key: o.key ?? randomBytes(16).toString('hex'), until: o.until ?? Date.now() + 6 * HOUR };
  for (let i = 0; i < parts; i++) {
    await env.KV.put(`t:${id}:${String(i).padStart(3, '0')}`, b.bytes.subarray(i * psize, Math.min(size, (i + 1) * psize)));
  }
  await env.KV.put('t', JSON.stringify(t));
  env.KV.reads.length = 0;
  return { bytes: b.bytes, t, url: `${BASE}t/${t.key}/${t.name}` };
}

// an answer as a comparable whole: status, every header, the body
async function whole(env, path, init) {
  const r = await get(env, path, init);
  return { status: r.status, headers: [...r.headers].sort(), body: r.body };
}

// the status of a GET at a given time (the Worker's clock)
async function statusAt(env, url, now) {
  const ctx = new Ctx();
  const res = await handle(new Request(url), env, ctx, now);
  await res.arrayBuffer();
  await ctx.settle();
  return res.status;
}

describe('the test link', () => {
  test('t/<key>/<name>: 200, the test build from its own parts, the headers of a download with no-store, never counted', async () => {
    const env = dlEnv();
    const x = await putTest(env, { name: 'WolfArena-unity-0.1.0.apk', size: 2500 });
    const r = await get(env, x.url);
    assert.equal(r.status, 200);
    assert.deepEqual(r.body, x.bytes);
    assert.equal(r.headers.get('content-type'), 'application/vnd.android.package-archive');
    assert.equal(r.headers.get('content-disposition'), 'attachment; filename="WolfArena-unity-0.1.0.apk"');
    assert.equal(r.headers.get('etag'), `"${x.t.sha256}"`);
    assert.equal(r.headers.get('accept-ranges'), 'bytes');
    assert.match(r.headers.get('cache-control'), /(?:^|, )no-store(?:,|$)/);
    assert.equal(r.headers.get('last-modified'), null, 'a test has no date');
    for (const [k, v] of Object.entries(HEADERS)) assert.equal(r.headers.get(k), v, k);
    assert.equal(r.headers.get('content-security-policy'), BARE_CSP);
    assert.equal(r.headers.get('set-cookie'), null);
    const id = x.t.id;
    assert.deepEqual(env.KV.reads, [['t', 'json'], [`t:${id}:000`, 'stream'], [`t:${id}:001`, 'stream'], [`t:${id}:002`, 'stream']]);
    // whole, again from its first byte, and in two pieces: what the counter would count for a build
    await get(env, x.url, { headers: { range: 'bytes=0-' } });
    await get(env, x.url, { headers: { range: 'bytes=0-1499' } });
    await get(env, x.url, { headers: { range: 'bytes=1500-' } });
    assert.deepEqual(downloads(env), [], 'a test download is never counted');
  });

  test('Range, HEAD, ETag, If-Match, If-Range, If-None-Match, 416: the very answers the build gets, from the same reads', async () => {
    const env = dlEnv();
    const b = makeBuild();
    delete b.entry.date; // (a test has no date: no Last-Modified on either)
    await publish(env, b);
    // the same file as the test, under the same name: every answer must be the build's
    const x = await putTest(env, { build: b, name: b.entry.name });
    const etag = `"${b.entry.sha256}"`;
    const variants = [
      {},
      { method: 'HEAD' },
      { headers: { range: 'bytes=990-1009' } },
      { headers: { range: 'bytes=1000-1999' } },
      { headers: { range: 'bytes=500-2100' } },
      { headers: { range: 'bytes=-700' } },
      { headers: { range: 'bytes=2499-' } },
      { method: 'HEAD', headers: { range: 'bytes=10-19' } },
      { headers: { range: 'bytes=2500-' } },
      { headers: { range: 'bytes=0-1,5-9' } },
      { headers: { 'if-none-match': etag } },
      { headers: { 'if-none-match': '"other"' } },
      { headers: { range: 'bytes=1200-', 'if-match': '"another build"' } },
      { method: 'HEAD', headers: { 'if-match': '"another build"' } },
      { headers: { range: 'bytes=1200-', 'if-match': etag } },
      { headers: { range: 'bytes=1000-', 'if-range': etag } },
      { headers: { range: 'bytes=1000-', 'if-range': '"0123"' } },
    ];
    const statuses = [];
    for (const init of variants) {
      env.KV.reads.length = 0;
      const want = await whole(env, BASE + b.entry.name, init);
      const buildReads = env.KV.reads.filter(([k]) => k !== 'm');
      env.KV.reads.length = 0;
      const got = await whole(env, x.url, init);
      const testReads = env.KV.reads.filter(([k]) => k !== 't');
      assert.deepEqual(got, want, JSON.stringify(init));
      assert.deepEqual(testReads, buildReads.map(([k, type]) => [`t:${k}`, type]), `the same parts, read the same way: ${JSON.stringify(init)}`);
      statuses.push(got.status);
    }
    assert.deepEqual(statuses, [200, 200, 206, 206, 206, 206, 206, 206, 416, 200, 304, 200, 412, 412, 206, 206, 200]);
    assert.ok(downloads(env).length > 0, 'the build counted its downloads');
    assert.ok(downloads(env).every((r) => r.build === b.entry.id), 'the test none');
  });

  test('another key, another name or a key of another form: the bare 404 of any unknown path; a malformed address reads nothing', async () => {
    const env = dlEnv();
    const build = await publish(env, makeBuild());
    const x = await putTest(env, { key: KEY });
    assert.equal((await get(env, x.url)).status, 200, 'the test itself is served');
    const name = x.t.name;
    const want = await whole(env, `${ORIGIN}/`);
    const wantHead = await whole(env, `${ORIGIN}/`, { method: 'HEAD' });
    assert.equal(want.status, 404);
    const wellFormed = [
      `t/${KEY.replace(/f$/, 'e')}/${name}`,
      `t/${'0'.repeat(32)}/${name}`,
      `t/${KEY}/WolfArena-other.apk`,
      `t/${KEY}/${build.entry.name}`,
    ];
    const malformed = [
      't', 't/', `t/${KEY}`, `t/${KEY}/`, `t//${name}`, `t/${KEY.slice(1)}/${name}`, `t/${KEY}0/${name}`, `t/${KEY.toUpperCase()}/${name}`,
      `t/${'g'.repeat(32)}/${name}`, `t/${KEY}/${name}/`, `t/${KEY}/${name}/x`, `t/${KEY}/x/${name}`, `t/${KEY}//${name}`, `t//${KEY}/${name}`,
      `t/${KEY}/test.apk`, `t/${KEY}/${name.toLowerCase()}`, `t/${KEY}/${name}.zip`, `T/${KEY}/${name}`, `t%2F${KEY}/${name}`, `t/${KEY}%2F${name}`,
      `t/x/${KEY}/${name}`, `s/t/${KEY}/${name}`, `t/${KEY}/${name.replace('.apk', '%2Eapk')}`,
    ];
    for (const p of [...wellFormed, ...malformed]) {
      assert.deepEqual(await whole(env, BASE + p), want, p);
      assert.deepEqual(await whole(env, BASE + p, { method: 'HEAD' }), wantHead, `HEAD ${p}`);
    }
    env.KV.reads.length = 0;
    for (const p of malformed) await get(env, BASE + p);
    assert.deepEqual(env.KV.reads, [], 'an address that cannot be a test link never reads KV');
    assert.deepEqual(downloads(env), []);
  });

  test('no test, a test whose time is up, or a test manifest that cannot be used: the bare 404', async () => {
    const env = dlEnv();
    const want = await whole(env, `${ORIGIN}/`);
    assert.deepEqual(await whole(env, `${BASE}t/${KEY}/WolfArena-test.apk`), want, 'no test');
    const until = Date.now() + HOUR;
    const x = await putTest(env, { key: KEY, until });
    assert.equal(await statusAt(env, x.url, until - 1), 200, 'a millisecond before its time is up');
    assert.equal(await statusAt(env, x.url, until), 404, 'at its time');
    assert.equal(await statusAt(env, x.url, until + 48 * HOUR), 404);
    const old = await putTest(env, { key: KEY, until: Date.now() - 1 });
    assert.deepEqual(await whole(env, old.url), want, 'its time is up');
    const good = (await putTest(env, { key: KEY })).t;
    assert.equal((await get(env, x.url)).status, 200, 'served again with a time in the future');
    const bad = [
      '{not json', 'null', '[]', '"t"', '{}',
      { key: undefined }, { key: KEY.toUpperCase() }, { key: KEY.slice(1) }, { key: 12345 },
      { until: undefined }, { until: String(good.until) }, { until: good.until + 0.5 }, { until: null },
      { sha256: 'x' }, { parts: 2 }, { id: 'nothex000000' }, { name: 'Wolf.apk' },
    ];
    for (const o of bad) {
      await env.KV.put('t', typeof o === 'string' ? o : JSON.stringify({ ...good, ...o }));
      assert.deepEqual(await whole(env, x.url), want, JSON.stringify(o));
    }
  });

  test('KV down: 503 "try again in a minute" for a test address, as for the build; a malformed one is still the bare 404', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const env = dlEnv();
    const x = await putTest(env);
    assert.equal((await get(env, x.url)).status, 200);
    env.KV.fail = new Error('KV is down');
    const r = await get(env, x.url);
    assert.equal(r.status, 503);
    assert.equal(r.headers.get('retry-after'), '60');
    assert.equal(r.text, 'Try again in a minute\n');
    for (const [k, v] of Object.entries(HEADERS)) assert.equal(r.headers.get(k), v, k);
    assert.equal(r.headers.get('cache-control'), 'no-store');
    assert.equal((await get(env, `${BASE}t/${x.t.key}`)).status, 404);
    assert.match(logged.mock.calls[0].arguments.join(' '), /^wa-dl: the test manifest could not be read: KV is down$/);
  });

  test('never on the page: the page reads only "m", the build never the test keys, the test never the build\'s', async () => {
    const env = dlEnv();
    const b = await publish(env, makeBuild());
    const x = await putTest(env, { name: 'WolfArena-unity-0.1.0.apk' });
    assert.equal((await get(env, x.url)).status, 200);
    env.KV.reads.length = 0;
    const page = await get(env, BASE);
    assert.equal(page.status, 200);
    assert.deepEqual(env.KV.reads, [['m', 'json']]);
    assert.equal(page.text.includes(x.t.key), false, 'the key');
    assert.equal(page.text.includes(x.t.name), false, 'the name');
    assert.doesNotMatch(page.text, /(?:href|src)="t\//);
    env.KV.reads.length = 0;
    await get(env, BASE + b.entry.name);
    await get(env, BASE + b.entry.name, { headers: { range: 'bytes=990-1009' } });
    assert.ok(env.KV.reads.length > 1 && env.KV.reads.every(([k]) => isBuildKey(k)), JSON.stringify(env.KV.reads));
    env.KV.reads.length = 0;
    await get(env, x.url);
    await get(env, x.url, { headers: { range: 'bytes=990-1009' } });
    assert.ok(env.KV.reads.length > 1 && env.KV.reads.every(([k]) => isTestKey(k)), JSON.stringify(env.KV.reads));
    // the test's name under the build's address is just another old name: sent to the current build
    const r = await get(env, BASE + x.t.name);
    assert.equal(r.status, 302);
    assert.equal(r.headers.get('location').endsWith(`/${b.entry.name}`), true);
  });
});

describe('testOf: the test manifest pack.sh writes, checked', () => {
  test('{id, name, size, parts, psize, sha256, key, until}: the build fields as buildOf reads them, id the prefix of its parts', async () => {
    const { testOf } = await import('../src/test.js');
    const e = makeBuild().entry;
    const t = { id: e.id, name: 'WolfArena-test.apk', size: e.size, parts: e.parts, psize: e.psize, sha256: e.sha256, key: KEY, until: Date.UTC(2026, 11, 6) };
    assert.deepEqual(testOf(t), { ...buildOf(t), id: `t:${e.id}`, key: KEY, until: t.until });
    assert.equal(testOf(t).id, `t:${e.id}`);
    for (const o of [{ key: undefined }, { key: KEY.toUpperCase() }, { key: `${KEY}0` }, { key: KEY.slice(1) }, { key: 'g'.repeat(32) }, { key: 7 },
      { until: undefined }, { until: '1' }, { until: 1.5 }, { until: Number.NaN }, { until: 2 ** 53 },
      { sha256: undefined }, { size: 0 }, { parts: 9 }, { name: 'WolfArena-test.zip' }]) {
      assert.equal(testOf({ ...t, ...o }), null, JSON.stringify(o));
    }
    for (const o of [null, undefined, 't', 7, []]) assert.equal(testOf(o), null, String(o));
  });
});
