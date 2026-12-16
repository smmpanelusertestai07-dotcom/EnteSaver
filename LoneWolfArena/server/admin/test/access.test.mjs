// The way in (SERVER.txt ADMIN PANEL, THE PRIVATE LINK and SECURITY): the secret path and the bare
// 404 for everything else, the headers on every answer, the page's own files, and the CSRF rules of
// the API.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { CSP, HEADERS } from '../src/http.js';
import { T0, clock, q } from '../../test/helpers.mjs';
import { Browser, ORIGIN, SECRET, adminEnv, fetchAdmin, loggedIn, newOp } from './helpers.mjs';

before(() => clock.set(T0));
after(() => clock.restore());

async function shot(res) {
  return { status: res.status, headers: [...res.headers].sort(), body: await res.text() };
}

const get = (env, path, init) => fetchAdmin(env, ORIGIN + path, init);

function hasHeaders(res, type) {
  for (const [k, v] of Object.entries(HEADERS)) assert.equal(res.headers.get(k), v, k);
  if (type) assert.equal(res.headers.get('content-type'), type);
}

describe('the private link', () => {
  test('every path that is not the panel, and every wrong secret, gets the same bare 404', async () => {
    const env = adminEnv();
    const want = await shot(await get(env, '/'));
    assert.equal(want.status, 404);
    assert.equal(want.body, 'Not found\n');
    const near = [
      SECRET.slice(0, -1), `${SECRET}x`, `x${SECRET}`, SECRET.toUpperCase() === SECRET ? `${SECRET.slice(0, -1)}a` : SECRET.toUpperCase(),
      SECRET.replace(/.$/, (c) => (c === 'A' ? 'B' : 'A')), encodeURIComponent(SECRET).replace(/^./, (c) => `%${c.charCodeAt(0).toString(16)}`),
    ];
    const paths = [
      '/admin', '/admin/', '/login', '/api/login', '/favicon.ico', '/robots.txt', '/.env', '/wp-admin/', '/index.html',
      ...near.map((s) => `/${s}/`), ...near.map((s) => `/${s}/api/me`), `/x/${SECRET}/`, `/${SECRET}/nope`, `/${SECRET}/api/`,
      `/${SECRET}/api/nope`, `/${SECRET}/api/me/`, `/${SECRET}/ui/panel.js`, `/${SECRET}/panel.js/`, `/${SECRET}//`, `/${SECRET}/index.html`,
      `/${SECRET}/api%2Fme`, `/${SECRET}%2Fapi/me`, `/${SECRET}/API/me`,
    ];
    for (const p of paths) assert.deepEqual(await shot(await get(env, p)), want, p);
    for (const method of ['POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS']) {
      assert.deepEqual(await shot(await get(env, '/', { method })), want, `${method} /`);
      assert.deepEqual(await shot(await get(env, `/${SECRET}/`, { method })), want, `${method} the page`);
      assert.deepEqual(await shot(await get(env, `/${SECRET}/panel.js`, { method })), want, `${method} panel.js`);
    }
    // an API name with the wrong method is not there either (a GET never reaches a change)
    for (const [method, name] of [['GET', 'logout'], ['GET', 'bonus'], ['GET', 'user/coins'], ['GET', 'withdrawals/answer'], ['GET', 'withdrawals/claim'], ['GET', 'orders/upi_refunded'], ['POST', 'home'], ['POST', 'users'], ['PUT', 'login']]) {
      assert.deepEqual(await shot(await get(env, `/${SECRET}/api/${name}`, { method, headers: { 'x-wa-admin': '1' } })), want, `${method} ${name}`);
    }
    assert.ok(!want.body.includes(SECRET) && !want.headers.some(([, v]) => v.includes(SECRET)));
  });

  test('without a usable ADMIN_PATH secret every path is the 404, and the panel is not served at all', async () => {
    const env = adminEnv();
    const want = await shot(await get(env, '/'));
    for (const secret of [undefined, '', 'short', 'a'.repeat(31), `${'a'.repeat(31)}/`, `${'a'.repeat(31)}.`, `${'a'.repeat(40)} `, 'b'.repeat(129), 12345678901234567890123456789012345]) {
      const e = adminEnv({ ADMIN_PATH: secret });
      if (secret === undefined) delete e.ADMIN_PATH;
      for (const p of ['/', `/${secret}/`, `/${secret}/api/me`, `/${secret}/panel.js`]) assert.deepEqual(await shot(await get(e, p)), want, `${secret} ${p}`);
    }
    const ok = adminEnv({ ADMIN_PATH: 'A_-z09'.repeat(6) });
    assert.equal((await get(ok, `/${'A_-z09'.repeat(6)}/`)).status, 200, '32 or more of A-Z a-z 0-9 _ - is a usable secret');
  });

  test('the secret without its slash is redirected to the page; the page and its files are served with every header', async () => {
    const env = adminEnv();
    const r = await get(env, `/${SECRET}`, { redirect: 'manual' });
    assert.equal(r.status, 308);
    assert.equal(r.headers.get('location'), `/${SECRET}/`);
    hasHeaders(r);
    const files = [
      ['', 'text/html; charset=utf-8'],
      ['panel.css', 'text/css; charset=utf-8'],
      ['panel.js', 'text/javascript; charset=utf-8'],
      ['icon.svg', 'image/svg+xml'],
    ];
    for (const [name, type] of files) {
      const res = await get(env, `/${SECRET}/${name}`);
      assert.equal(res.status, 200, name);
      hasHeaders(res, type);
      const text = await res.text();
      assert.equal(text, readFileSync(new URL(`../ui/${name || 'index.html'}`, import.meta.url), 'utf8'), name);
      const head = await get(env, `/${SECRET}/${name}`, { method: 'HEAD' });
      assert.equal(head.status, 200);
      hasHeaders(head, type);
    }
    assert.equal(CSP, "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'");
  });

  test('the page has no inline script or style, and loads only its own files', () => {
    const html = readFileSync(new URL('../ui/index.html', import.meta.url), 'utf8');
    for (const m of html.matchAll(/<script\b([^>]*)>([\s\S]*?)<\/script>/gi)) {
      assert.match(m[1], /\bsrc="panel\.js"/, 'a script only from its file');
      assert.equal(m[2].trim(), '', 'no inline script');
    }
    assert.doesNotMatch(html, /<style\b/i, 'no style element');
    assert.doesNotMatch(html, /\sstyle\s*=/i, 'no style attribute');
    assert.doesNotMatch(html, /\son[a-z]+\s*=/i, 'no event handler attribute');
    assert.doesNotMatch(html, /javascript:/i);
    for (const m of html.matchAll(/\b(?:src|href)="([^"]*)"/g)) assert.match(m[1], /^(?:panel\.css|panel\.js|icon\.svg|bebas\.woff2|rajdhani-700\.woff2|#[a-z-]*)$/, `only its own files: ${m[1]}`);
    const css = readFileSync(new URL('../ui/panel.css', import.meta.url), 'utf8');
    assert.doesNotMatch(css, /@import|url\(\s*['"]?(?:https?:|\/\/)/i, 'the style loads nothing from elsewhere');
  });

  test('panel.js puts text into the page only as text, and calls only its own API', () => {
    const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');
    for (const bad of [/\.innerHTML\b/, /\.outerHTML\b/, /insertAdjacentHTML/, /document\.write/, /\beval\s*\(/, /new\s+Function\b/, /createContextualFragment/, /\.srcdoc\b/, /setTimeout\s*\(\s*['"`]/, /DOMParser/, /localStorage|sessionStorage|indexedDB/, /https?:\/\//]) {
      assert.doesNotMatch(js, bad, `panel.js must not use ${bad}`);
    }
  });

  test('what the page asks for is an API the server has, and every change it sends carries an op', () => {
    const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');
    const app = readFileSync(new URL('../src/app.js', import.meta.url), 'utf8');
    const routes = new Set([...app.matchAll(/\['((?:GET|POST) [a-z_/]+)', \[/g)].map((m) => m[1]));
    assert.ok(routes.size >= 20, 'the API map of app.js was read');
    const calls = [...js.matchAll(/\bapi\('(GET|POST)', '([a-z_/]+)'([^)]*)\)/g)].map((m) => ({ route: `${m[1]} ${m[2]}`, args: m[3] }));
    assert.ok(calls.length >= 30, 'the API calls of panel.js were read');
    for (const c of calls) assert.ok(routes.has(c.route), `panel.js asks for ${c.route}, which the server does not have`);
    // the calls that change something name an op, so a retry after a lost answer is never done twice
    const once = new Set([
      'POST bonus', 'POST withdrawals/answer', 'POST user/coins', 'POST user/block', 'POST user/unblock', 'POST user/delete', 'POST rooms/refund', 'POST settings',
      'POST settings/reset', 'POST reports/clear', 'POST reports/ban', 'POST bans/lift',
    ]);
    for (const r of once) assert.ok(calls.some((c) => c.route === r), `panel.js still makes ${r}`);
    for (const c of calls.filter((x) => once.has(x.route))) assert.match(c.args, /\bop \}$/, `${c.route} sends its op`);
  });

  test('every icon panel.js draws is in the page', () => {
    const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');
    const html = readFileSync(new URL('../ui/index.html', import.meta.url), 'utf8');
    const have = new Set([...html.matchAll(/<svg id="i-([a-z]+)"/g)].map((m) => m[1]));
    const want = new Set();
    for (const m of js.matchAll(/\bicon\('([a-z]+)'/g)) want.add(m[1]);
    for (const m of js.matchAll(/\bicon\([^()]*\?\s*'([a-z]+)'\s*:\s*'([a-z]+)'\s*[,)]/g)) want.add(m[1]).add(m[2]);
    assert.ok(want.size >= 30, 'the icons of panel.js were read');
    for (const name of want) assert.ok(have.has(name), `index.html has no icon i-${name}`);
  });
});

describe('every answer carries the headers', () => {
  test('the 404, the API, its errors', async () => {
    const env = adminEnv();
    hasHeaders(await get(env, '/nope'), 'text/plain; charset=utf-8');
    const b = new Browser(env);
    const me = await b.get('me');
    assert.deepEqual([me.status, me.body], [401, { ok: false, err: 'auth' }]);
    hasHeaders({ headers: me.headers }, 'application/json; charset=utf-8');
    const bad = await b.post('login', 'not json');
    assert.deepEqual([bad.status, bad.body], [400, { ok: false, err: 'bad' }]);
    hasHeaders({ headers: bad.headers }, 'application/json; charset=utf-8');
  });
});

describe('CSRF', () => {
  test('an API call without X-WA-Admin: 1, or from another site, is refused before anything is read', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    assert.equal((await b.get('me')).status, 200);
    const refused = [
      await b.get('me', null, { drop: ['x-wa-admin'] }),
      await b.get('me', null, { headers: { 'x-wa-admin': 'true' } }),
      await b.get('me', null, { headers: { 'sec-fetch-site': 'cross-site' } }),
      await b.get('me', null, { headers: { 'sec-fetch-site': 'same-site' } }),
      await b.get('me', null, { headers: { 'sec-fetch-site': 'none' } }),
    ];
    for (const r of refused) assert.deepEqual([r.status, r.body], [403, { ok: false, err: 'csrf' }]);
    assert.equal((await b.get('me', null, { drop: ['sec-fetch-site'] })).status, 200, 'a browser that does not say where a call comes from');
  });

  test('a change needs POST, JSON, X-WA-Admin: 1 and the panel\'s own Origin; a refused one changes nothing', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const before = q(env, 'SELECT COUNT(*) AS n FROM admin_log')[0].n;
    const change = { key: 'notice', value: 'changed by a forged form', op: newOp() };
    const forged = [
      await b.post('settings', change, { drop: ['origin'] }),
      await b.post('settings', change, { headers: { origin: 'https://evil.test' } }),
      await b.post('settings', change, { headers: { origin: 'null' } }),
      await b.post('settings', change, { headers: { origin: 'http://wa-admin.test' } }),
      await b.post('settings', change, { headers: { origin: `${ORIGIN}.evil.test` } }),
      await b.post('settings', change, { drop: ['x-wa-admin'] }),
      await b.post('settings', change, { headers: { 'content-type': 'text/plain' } }),
      await b.post('settings', change, { headers: { 'content-type': 'application/x-www-form-urlencoded' } }),
      await b.post('settings', change, { headers: { 'content-type': 'multipart/form-data; boundary=x' } }),
      await b.post('settings', change, { drop: ['content-type'] }),
      await b.post('settings', change, { headers: { 'sec-fetch-site': 'cross-site' } }),
      await b.post('logout', {}, { headers: { origin: 'https://evil.test' } }),
    ];
    for (const r of forged) assert.deepEqual([r.status, r.body], [403, { ok: false, err: 'csrf' }]);
    assert.deepEqual(q(env, 'SELECT k FROM config WHERE k = ?', 'notice'), []);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_log')[0].n, before, 'no audit row: nothing happened');
    assert.equal((await b.get('me')).status, 200, 'the forged LOG OUT did not end the session');
    const real = await b.post('settings', change);
    assert.deepEqual([real.status, real.body.value], [200, 'changed by a forged form']);
    assert.equal((await b.post('logout', {}, { headers: { 'content-type': 'application/json; charset=utf-8' } })).status, 200);
  });

  test('a GET changes nothing: the same session, the same tables', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const tables = () => q(env, "SELECT (SELECT COUNT(*) FROM admin_log) AS log, (SELECT COUNT(*) FROM config) AS cfg, (SELECT COUNT(*) FROM ledger) AS ledger");
    const was = tables();
    for (const name of ['me', 'home', 'withdrawals', 'users', 'ledger', 'orders', 'rooms', 'settings', 'log', 'sessions', 'reports']) {
      assert.equal((await b.get(name)).status, 200, name);
    }
    assert.deepEqual(tables(), was);
  });

  test('bodies: not JSON, not an object, too big', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    for (const body of ['{', '[]', '"x"', 'null', '12']) assert.deepEqual((await b.post('settings', body)).body, { ok: false, err: 'bad' }, body);
    const big = await b.post('settings', { key: 'notice', value: 'x'.repeat(17 * 1024), op: newOp() });
    assert.deepEqual([big.status, big.body.err], [413, 'big']);
  });
});
