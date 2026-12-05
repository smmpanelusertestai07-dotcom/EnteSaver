// The way in (SERVER.txt DOWNLOAD SITE, PRIVATE): the secret first path segment and the one bare 404
// for everything else, the headers on every answer, no cookie, the page's own files.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { BARE_CSP, HEADERS, PAGE_CSP, sameText, tokenOf, within } from '../src/http.js';
import { ASSETS, BASE, ORIGIN, TOKEN, dlEnv, get, makeBuild, publish } from './helpers.mjs';

// an answer as a comparable whole: status, every header, the body
async function whole(env, path, init) {
  const r = await get(env, path, init);
  return { status: r.status, headers: [...r.headers].sort(), body: r.text };
}

function hasHeaders(headers, csp) {
  for (const [k, v] of Object.entries(HEADERS)) assert.equal(headers.get(k), v, k);
  assert.equal(headers.get('content-security-policy'), csp);
  assert.equal(headers.get('set-cookie'), null, 'no cookie');
}

const NEAR = [
  TOKEN.slice(0, -1),
  `${TOKEN}x`,
  `x${TOKEN}`,
  TOKEN.replace(/.$/, (c) => (c === 'A' ? 'B' : 'A')),
  TOKEN.replace(/^./, (c) => (c === 'A' ? 'B' : 'A')),
  TOKEN.toLowerCase() === TOKEN ? TOKEN.toUpperCase() : TOKEN.toLowerCase(),
  encodeURIComponent(TOKEN).replace(/^./, (c) => `%${c.charCodeAt(0).toString(16).toUpperCase()}`),
  TOKEN.slice(0, 24),
  '',
];

describe('the secret path', () => {
  test('every path that is not the site, and every wrong token, gets the same bare 404', async () => {
    const env = dlEnv();
    await publish(env, makeBuild());
    const want = await whole(env, `${ORIGIN}/`);
    assert.equal(want.status, 404);
    assert.equal(want.body, 'Not found\n');
    const name = 'WolfArena-1.14.0.apk';
    const paths = [
      '/index.html', '/robots.txt', '/favicon.ico', '/.env', '/wp-login.php', `/${name}`, '/s/site.css', '/m', '/api/', '//',
      ...NEAR.map((t) => `/${t}/`),
      ...NEAR.map((t) => `/${t}/${name}`),
      ...NEAR.map((t) => `/${t}/s/site.css`),
      `/x/${TOKEN}/`, `/x/${TOKEN}/${name}`, `//${TOKEN}/`, `/${TOKEN}/x.apk`, `/${TOKEN}/wolfarena-1.14.0.apk`,
      `/${TOKEN}/index.html`, `/${TOKEN}/m`, `/${TOKEN}/s/`, `/${TOKEN}/s/nope.css`, `/${TOKEN}/s/../m`, `/${TOKEN}/s/site.css/`,
      `/${TOKEN}/S/site.css`, `/${TOKEN}/s%2Fsite.css`, `/${TOKEN}%2F`, `/${TOKEN}%2F${name}`, `/${TOKEN}/${name}/`,
      `/${TOKEN}/sub/${name}`, `/${TOKEN}//`, `/${TOKEN}/.apk/x`, `/${TOKEN}/assets.js`, `/${TOKEN}/src/index.js`,
    ];
    for (const p of paths) assert.deepEqual(await whole(env, ORIGIN + p), want, p);
    for (const method of ['POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS']) {
      assert.deepEqual(await whole(env, `${ORIGIN}/`, { method }), want, method);
      assert.deepEqual(await whole(env, `${ORIGIN}/${NEAR[0]}/`, { method }), want, `${method} near`);
    }
    const head = await get(env, '/nope', { method: 'HEAD' });
    assert.equal(head.status, 404);
    hasHeaders(head.headers, BARE_CSP);
    assert.equal(head.headers.get('cache-control'), 'no-store');
    assert.equal(env.KV.reads.length, 0, 'a wrong path never reads KV');
  });

  test('without a usable TOKEN secret, every path is the bare 404 (the page included)', async (t) => {
    t.mock.method(console, 'error', () => {});
    const want = await whole(dlEnv(), `${ORIGIN}/`);
    for (const token of [undefined, '', 'short', 'x'.repeat(31), 'x'.repeat(129), `${'x'.repeat(40)}!`, `${'x'.repeat(40)} `, 12345]) {
      const env = dlEnv({ TOKEN: token });
      await publish(env, makeBuild());
      for (const p of [`/${token}/`, `/${token}`, `/${token}/WolfArena-1.14.0.apk`, `/${token}/s/site.css`, '/']) {
        assert.deepEqual(await whole(env, ORIGIN + p), want, `${token} ${p}`);
      }
    }
  });

  test('the token is compared whole, in a time that depends only on its own length', () => {
    assert.equal(sameText(TOKEN, TOKEN), true);
    assert.equal(sameText(`${TOKEN}`.slice(0), TOKEN), true);
    for (const t of NEAR) assert.equal(sameText(t, TOKEN), false, t);
    assert.equal(sameText('', ''), true);
    assert.equal(sameText('a', ''), false);
    assert.equal(sameText('', 'a'), false);
    assert.equal(sameText('ab', 'a'), false);
    assert.equal(sameText('a\u0000', 'a'), false);
    assert.equal(tokenOf({ TOKEN }), TOKEN);
    assert.equal(tokenOf({ TOKEN: 'a'.repeat(32) }), 'a'.repeat(32));
    assert.equal(tokenOf({ TOKEN: 'a'.repeat(128) }), 'a'.repeat(128));
    assert.equal(tokenOf({}), null);
    assert.equal(tokenOf(undefined), null);
    assert.equal(tokenOf({ TOKEN: `${'a'.repeat(31)}/` }), null);
  });

  test('within(): the rest of a path under the token', () => {
    assert.equal(within(`/${TOKEN}/`, TOKEN), '');
    assert.equal(within(`/${TOKEN}`, TOKEN), undefined);
    assert.equal(within(`/${TOKEN}/a/b`, TOKEN), 'a/b');
    assert.equal(within(`/${TOKEN}x/`, TOKEN), null);
    assert.equal(within('/', TOKEN), null);
    assert.equal(within(`//${TOKEN}/`, TOKEN), null);
  });
});

describe('under the token', () => {
  test('/<TOKEN> goes to /<TOKEN>/ (308), other methods are 405, both with the headers', async () => {
    const env = dlEnv();
    const r = await get(env, `/${TOKEN}`);
    assert.equal(r.status, 308);
    assert.equal(r.headers.get('location'), `/${TOKEN}/`);
    hasHeaders(r.headers, BARE_CSP);
    for (const method of ['POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS']) {
      for (const p of ['', 'WolfArena-1.14.0.apk', 's/site.css']) {
        const x = await get(env, BASE + p, { method });
        assert.equal(x.status, 405, `${method} ${p}`);
        assert.equal(x.headers.get('allow'), 'GET, HEAD');
        hasHeaders(x.headers, BARE_CSP);
      }
    }
    assert.equal(env.KV.reads.length, 0);
  });

  test('the page: HTML with the strict CSP, never stored, no cookie, robots kept out', async () => {
    const env = dlEnv();
    await publish(env, makeBuild());
    const r = await get(env, BASE);
    assert.equal(r.status, 200);
    assert.equal(r.headers.get('content-type'), 'text/html; charset=utf-8');
    assert.equal(r.headers.get('cache-control'), 'no-store');
    hasHeaders(r.headers, PAGE_CSP);
    assert.match(PAGE_CSP, /default-src 'none'/);
    assert.doesNotMatch(PAGE_CSP, /script-src|unsafe-|https?:|\*/);
    assert.match(r.text, /<meta name="robots" content="noindex, nofollow/);
    assert.match(r.text, /<meta name="referrer" content="no-referrer">/);
    assert.equal(r.text.includes(TOKEN), false, 'the token is never written into the page');
    const head = await get(env, BASE, { method: 'HEAD' });
    assert.equal(head.status, 200);
    assert.equal(head.body.length, 0);
    assert.equal(head.headers.get('content-type'), 'text/html; charset=utf-8');
  });

  test("the page's own files: the right type and bytes, a year's cache only with the current hash", async () => {
    const env = dlEnv();
    const names = Object.keys(ASSETS);
    assert.ok(names.includes('site.css') && names.includes('hero.webp') && names.includes('bebas.woff2'));
    for (const name of names) {
      const [type, body, hash] = ASSETS[name];
      const r = await get(env, `${BASE}s/${name}?v=${hash}`);
      assert.equal(r.status, 200, name);
      assert.equal(r.headers.get('content-type'), type, name);
      assert.equal(r.headers.get('cache-control'), 'private, max-age=31536000, immutable', name);
      assert.equal(r.headers.get('etag'), `"${hash}"`, name);
      hasHeaders(r.headers, PAGE_CSP);
      assert.deepEqual(r.body, Buffer.from(typeof body === 'string' ? Buffer.from(body, 'utf8') : new Uint8Array(body)), name);
      // the same file again (one ArrayBuffer serves every answer: it must not be used up)
      assert.deepEqual((await get(env, `${BASE}s/${name}?v=${hash}`)).body, r.body, `${name} twice`);
      for (const q of ['', '?v=0000000000', `?v=${hash}x`]) {
        const old = await get(env, `${BASE}s/${name}${q}`);
        assert.equal(old.status, 200);
        assert.equal(old.headers.get('cache-control'), 'no-cache', `${name}${q}`);
      }
      const again = await get(env, `${BASE}s/${name}?v=${hash}`, { headers: { 'if-none-match': `W/"x", "${hash}"` } });
      assert.equal(again.status, 304, name);
      assert.equal(again.body.length, 0);
      const head = await get(env, `${BASE}s/${name}?v=${hash}`, { method: 'HEAD' });
      assert.equal(head.status, 200);
      assert.equal(head.body.length, 0);
    }
    assert.equal(env.KV.reads.length, 0, "the page's files never read KV");
  });

  test('every answer carries the headers and no cookie: the file, a range, 416, 304, 412, the redirect', async () => {
    const env = dlEnv();
    const b = await publish(env, makeBuild());
    const path = BASE + b.entry.name;
    const answers = [
      await get(env, path),
      await get(env, path, { headers: { range: 'bytes=0-9' } }),
      await get(env, path, { headers: { range: 'bytes=999999-' } }),
      await get(env, path, { headers: { 'if-none-match': `"${b.entry.sha256}"` } }),
      await get(env, path, { headers: { 'if-match': '"another build"' } }),
      await get(env, `${BASE}WolfArena-1.0.0.apk`),
    ];
    assert.deepEqual(answers.map((a) => a.status), [200, 206, 416, 304, 412, 302]);
    for (const a of answers) hasHeaders(a.headers, BARE_CSP);
    assert.equal(ORIGIN.startsWith('https://'), true);
  });
});
