// The front of the test world at Cloudflare (../cf_front.js) and its brake (../cf_day.js), really running in
// workerd, with stand-ins for the three Workers behind it: every way in and every way that is shut, the
// caller's address and what a caller may write about it himself, the gate, the size limit, WebSockets
// through a service binding, and the day: counted in batches, over at its share, open again on the next one.
// Nothing here leaves this machine.
import { after, test } from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import http from 'node:http';
import { DatabaseSync } from 'node:sqlite';
import { fileURLToPath } from 'node:url';
import { Log, LogLevel, Miniflare, convertV4MiniflareOptions } from 'miniflare';
import { CALLS_A_MINUTE, Callers } from '../cf_count.js';
import { ALLOWANCE, SHARE, cronDue, makeDay, matchCost, nextDue, nothing, usedOf } from '../cf_day.js';
import { wrongWays } from '../check.mjs';
import { cronDue as machineDue } from '../world.mjs';
import { EDGE } from './cloudflare-local.mjs';

const WORLD = fileURLToPath(new URL('..', import.meta.url));
const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
const DATE = '2026-11-01';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const API = `let asked = 0;
export default {
  async fetch(req) {
    const url = new URL(req.url);
    if (url.pathname === '/v1/asked') return Response.json({ asked });
    asked++;
    if (url.pathname === '/v1/boom') throw new Error('boom');
    if (url.pathname === '/v1/away') return new Response(null, { status: 302, headers: { location: 'https://elsewhere.example/' } });
    const body = await req.text();
    return new Response(JSON.stringify({ host: url.host, method: req.method, path: url.pathname + url.search, headers: Object.fromEntries(req.headers), length: body.length, body: body.slice(0, 99) }), {
      status: url.pathname === '/v1/teapot' ? 418 : 200,
      headers: { 'content-type': 'application/json', 'x-content-type-options': 'nosniff', 'x-world-rows': '7,3', server: 'me', via: 'me' },
    });
  },
};`;

// a stand-in for the relay and for the match host: a socket that says what it was asked with, then echoes
const SOCKETS = `import { DurableObject } from 'cloudflare:workers';
export default { fetch: (req, env) => env.O.get(env.O.idFromName('one')).fetch(req) };
export class O extends DurableObject {
  fetch(req) {
    if (req.headers.get('upgrade') !== 'websocket') return new Response('websocket only', { status: 426 });
    if (new URL(req.url).pathname === '/v1/match/nobody') return new Response(null, { status: 404 });
    const [here, there] = Object.values(new WebSocketPair());
    this.ctx.acceptWebSocket(there);
    there.send(JSON.stringify({ path: new URL(req.url).pathname, headers: Object.fromEntries(req.headers), cf: req.cf ?? null }));
    const mqtt = (req.headers.get('sec-websocket-protocol') ?? '').includes('mqtt');
    const away = new URL(req.url).pathname === '/v1/match/gone' ? { 'x-world-away': '1' } : {};
    return new Response(null, { status: 101, webSocket: here, headers: mqtt ? { 'sec-websocket-protocol': 'mqtt' } : away });
  }
  webSocketMessage(ws, msg) {
    if (msg === 'close me') ws.close(4001, 'as asked');
    else ws.send(msg);
  }
  webSocketClose(ws) { ws.close(1000); }
}`;

// the day itself, with an allowance and a clock of the test's own, and a door for the test
const DAY = (allowance) => `import { DurableObject } from 'cloudflare:workers';
import { makeDay } from './cf_day.js';
let shift = 0;
let broken = false;
class Plain extends makeDay(DurableObject, { allowance: ${JSON.stringify(allowance)}, now: () => Date.now() + shift }) {}
export class Day extends Plain {
  add(n, room) {
    if (broken) throw new Error('no day');
    this.asks = (this.asks ?? 0) + 1;
    return super.add(n, room);
  }
  look() { return { ...this.d, asks: this.asks ?? 0 }; }
}
export default {
  async fetch(req, env) {
    const day = env.DAY.get(env.DAY.idFromName('day'));
    const { what, args = [] } = await req.json();
    if (what === 'shift') shift = args[0];
    else if (what === 'break') broken = args[0];
    else return Response.json((await day[what](...args)) ?? null);
    return Response.json(null);
  },
};`;

async function start(t, { allowance = ALLOWANCE, gate = GATE } = {}) {
  const one = (name, contents, more = {}) => ({ name, modules: [{ type: 'ESModule', path: `${name}.js`, contents }], compatibilityDate: DATE, ...more });
  const file = (f) => ({ type: 'ESModule', path: `${WORLD}${f}` });
  const socket = (name) => one(name, SOCKETS, { durableObjects: { O: { className: 'O', useSQLite: true } } });
  const direct = { unsafeDirectSockets: [{ host: '127.0.0.1', port: 0 }] };
  const mf = new Miniflare(convertV4MiniflareOptions({
    cf: false, host: '127.0.0.1', port: 0, log: new Log(LogLevel.NONE), handleStructuredLogs: () => {},
    workers: [
      one('edge', EDGE, { serviceBindings: { FRONT: 'wolf-world-front' } }),
      {
        name: 'wolf-world-front', modulesRoot: WORLD, modules: [file('cf_front.js'), file('cf_count.js'), file('cf_day.js')], compatibilityDate: DATE, bindings: { GATE: gate },
        serviceBindings: { API: 'api', RELAY: 'relay', MATCH: 'match' }, durableObjects: { DAY: { className: 'Day', scriptName: 'day' } }, ...direct,
      },
      one('api', API), socket('relay'), socket('match'),
      {
        name: 'day', modulesRoot: WORLD, modules: [{ type: 'ESModule', path: `${WORLD}day.js`, contents: DAY(allowance) }, file('cf_day.js')], compatibilityDate: DATE,
        durableObjects: { DAY: { className: 'Day', useSQLite: true } },
      },
    ],
  }));
  t?.after(() => mf.dispose());
  await mf.ready;
  const front = (await mf.unsafeGetDirectURL('wolf-world-front')).origin;
  const day = async (what, ...args) => (await (await mf.getWorker('day')).fetch('http://day/', { method: 'POST', body: JSON.stringify({ what, args }) })).json();
  const asked = async () => (await (await (await mf.getWorker('api')).fetch('http://api/v1/asked')).json()).asked;
  return { mf, front, day, asked, edge: (path, o = {}) => mf.dispatchFetch(`${front}${path}`, { redirect: 'manual', ...o }) };
}

/** One world for all that only looks at the ways in. */
let ways = null;
const theWays = () => (ways ??= start());
after(async () => (await ways)?.mf.dispose());

/** One plain request on a connection of its own, as check.mjs asks: {status, headers, body}. */
function ask(origin, method, path, { headers = {}, body } = {}) {
  const u = new URL(origin);
  return new Promise((resolve, reject) => {
    const req = http.request({ host: u.hostname, port: u.port, path, method, headers: { host: u.host, ...headers }, agent: false }, (res) => {
      const parts = [];
      res.on('data', (d) => parts.push(d));
      res.on('end', () => resolve({ status: res.statusCode, headers: res.headers, body: Buffer.concat(parts) }));
    });
    req.on('upgrade', (res, s) => {
      s.destroy();
      resolve({ status: res.statusCode, headers: res.headers, body: Buffer.alloc(0) });
    });
    req.on('error', reject);
    if (Array.isArray(body)) for (const b of body) req.write(b);
    req.end(Array.isArray(body) ? undefined : body);
  });
}
const UPGRADE = () => ({ connection: 'Upgrade', upgrade: 'websocket', 'sec-websocket-version': '13', 'sec-websocket-key': randomBytes(16).toString('base64') });

/** A socket with what came through it. */
async function open(url, protocols = []) {
  const ws = new WebSocket(url, protocols);
  ws.binaryType = 'arraybuffer';
  const got = [];
  const line = { ws, got, closed: null, next: async () => {
    for (let i = 0; i < 300 && got.length === 0; i++) await sleep(10);
    return got.shift();
  } };
  ws.onmessage = (e) => got.push(e.data);
  ws.onclose = (e) => (line.closed = { code: e.code, reason: e.reason });
  await new Promise((ok, no) => {
    ws.onopen = ok;
    ws.onerror = () => no(new Error('the socket did not open'));
  });
  return line;
}

// ------------------------------------------------------------ the ways in

test('every wrong way of the check, and more: the same empty 404, and nobody behind is asked', async () => {
  const w = await theWays();
  const want = await ask(w.front, 'GET', '/nothing');
  assert.deepEqual([want.status, want.body.length], [404, 0]);
  const plain = (r) => ({ ...r.headers, date: undefined, connection: undefined, 'content-length': undefined });
  const more = [
    ['the gate twice', 'GET', `/${GATE}/${GATE}/v1/status`],
    ['the version alone', 'GET', `/${GATE}/v1/`],
    ['a double slash', 'GET', `//${GATE}/v1/status`],
    ['the gate in the query', 'GET', `/v1/status?gate=${GATE}`],
    ['up and out of the version', 'GET', `/${GATE}/v1/../status`],
    ['a room with a sign in it', 'GET', '/v1/match/a.b', { headers: UPGRADE() }],
    ['a room that is too long', 'GET', `/v1/match/${'a'.repeat(65)}`, { headers: UPGRADE() }],
    ['a socket of an old version', 'GET', '/v1/match/x', { headers: { ...UPGRADE(), 'sec-websocket-version': '8' } }],
    ['another kind of upgrade', 'GET', `/${GATE}/mqtt`, { headers: { ...UPGRADE(), upgrade: 'h2c' } }],
    ['another host name', 'GET', `/${GATE}/v1/status`, { headers: { host: 'world.example' } }],
  ];
  for (const [what, method, path, o] of [...wrongWays(GATE), ...more]) {
    const r = await ask(w.front, method, path, o);
    assert.deepEqual([r.status, r.body.length, plain(r)], [404, 0, plain(want)], what);
  }
  assert.equal(await w.asked(), 0);
  // a path that climbs is read where it leads before the front looks at it: this one is the API's, never the match host's
  const up = await ask(w.front, 'GET', `/${GATE}/v1/match/../../v1/mm`, { headers: UPGRADE() });
  assert.equal(JSON.parse(up.body).path, '/v1/mm');
});

test('a gate that is not set or too short opens nothing', async (t) => {
  for (const gate of ['', 'short']) {
    const w = await start(t, { gate });
    for (const path of ['//v1/status', '/v1/status', `/${gate}/v1/status`, `/${GATE}/v1/status`]) assert.equal((await ask(w.front, 'GET', path)).status, 404, path);
  }
});

test('the API sees the path without the gate, the query, the body and the signature as they were sent', async () => {
  const w = await theWays();
  const r = await ask(w.front, 'POST', `/${GATE}/v1/t/open?mode=2&x=%20`, { body: '{"a":1}', headers: { 'content-type': 'application/json', 'x-wa-id': 'me', 'x-wa-ts': '5', 'x-wa-sig': 'abc=' } });
  const seen = JSON.parse(r.body);
  assert.deepEqual([seen.method, seen.path, seen.body, seen.host], ['POST', '/v1/t/open?mode=2&x=%20', '{"a":1}', new URL(w.front).host]);
  assert.deepEqual(['x-wa-id', 'x-wa-ts', 'x-wa-sig', 'content-type', 'content-length'].map((k) => seen.headers[k]), ['me', '5', 'abc=', 'application/json', '7']);
  assert.ok(!r.body.includes(GATE), 'the gate stays at the front');
  const get = JSON.parse((await ask(w.front, 'GET', `/${GATE}/v1/status`)).body);
  assert.deepEqual([get.method, get.path, get.length], ['GET', '/v1/status', 0]);
});

test('an answer comes back as it is, without what the inside says about itself; an error of the inside has only its number', async () => {
  const w = await theWays();
  const tea = await ask(w.front, 'GET', `/${GATE}/v1/teapot`);
  assert.equal(tea.status, 418);
  assert.deepEqual([tea.headers['content-type'], tea.headers['x-content-type-options']], ['application/json', 'nosniff']);
  for (const k of ['server', 'via', 'x-powered-by', 'x-world-rows', 'alt-svc']) assert.ok(!(k in tea.headers), k);
  const away = await ask(w.front, 'GET', `/${GATE}/v1/away`);
  assert.deepEqual([away.status, away.headers.location], [302, 'https://elsewhere.example/'], 'a redirect is handed on, not followed');
  const boom = await ask(w.front, 'GET', `/${GATE}/v1/boom`);
  assert.deepEqual([boom.status, boom.body.length], [502, 0]);
});

test('the caller\'s address is the edge\'s, whatever the caller wrote about himself', async () => {
  const w = await theWays();
  const lies = {
    'cf-connecting-ip': '198.51.100.66', 'x-real-ip': '198.51.100.66', 'x-forwarded-for': '198.51.100.66', 'x-forwarded-host': 'other.example', 'x-forwarded-proto': 'http',
    forwarded: 'for=198.51.100.66', 'true-client-ip': '198.51.100.66', 'cf-connecting-ipv6': '2001:db8::66', 'cf-pseudo-ipv4': '198.51.100.66', 'x-world-ip': '198.51.100.66',
    'x-world-rows': '0,0', 'x-wa-line': 'XXX;66', 'mf-original-url': 'http://other.example/', 'cf-ew-via': '15', 'cdn-loop': 'x',
  };
  const mf = await (await w.edge(`/${GATE}/v1/status`, { headers: { ...lies, 'x-caller': '203.0.113.9' } })).json();
  assert.deepEqual([mf.headers['cf-connecting-ip'], mf.headers['x-world-ip']], ['203.0.113.9', '203.0.113.9']);
  assert.ok(!JSON.stringify(mf).includes('198.51.100.66') && !JSON.stringify(mf).includes('2001:db8') && !JSON.stringify(mf).includes('other.example'), JSON.stringify(mf.headers));
  assert.deepEqual(Object.keys(mf.headers).filter((k) => /^(x-forwarded-|x-real-ip|forwarded|true-client-ip|mf-|x-wa-line|x-world-rows)/.test(k)), []);
  // over https any name is this world's (the platform asks a Worker for its own names only), over http none but this machine's
  const other = (scheme) => w.mf.dispatchFetch(`${scheme}://world.example/${GATE}/v1/status`, { headers: { 'x-caller': '203.0.113.9' } });
  assert.deepEqual([(await other('https')).status, (await other('http')).status], [200, 404]);
  const six = await (await w.edge(`/${GATE}/v1/status`, { headers: { 'x-caller': '2001:db8::9' } })).json();
  assert.equal(six.headers['x-world-ip'], '2001:db8::9');
  // the sockets are asked with the same
  const line = await open(`${w.front.replace('http', 'ws')}/v1/match/room`);
  assert.ok(!/x-forwarded|x-real-ip/.test(await line.next()));
  line.ws.close();
});

test('a body of 64,000 bytes gets in, one more does not: with its length said, or in pieces without', async () => {
  const w = await theWays();
  const to = [w.front, 'POST', `/${GATE}/v1/hello`];
  assert.equal(JSON.parse((await ask(...to, { body: Buffer.alloc(64000, 32) })).body).length, 64000);
  assert.equal(JSON.parse((await ask(...to, { body: [Buffer.alloc(32000, 32), Buffer.alloc(32000, 32)] })).body).length, 64000);
  const before = await w.asked();
  for (const body of [Buffer.alloc(64001, 32), [Buffer.alloc(40000, 32), Buffer.alloc(40000, 32)]]) {
    const r = await ask(...to, { body });
    assert.deepEqual([r.status, r.body.length], [413, 0]);
  }
  assert.equal(await w.asked(), before, 'the API never sees it');
});

test('a WebSocket goes through a service binding: both ways, text and bytes, its protocol, its end', async () => {
  const w = await theWays();
  const base = w.front.replace('http', 'ws');
  const relay = await open(`${base}/${GATE}/mqtt`, ['mqtt']);
  assert.equal(relay.ws.protocol, 'mqtt');
  const first = JSON.parse(await relay.next());
  assert.equal(first.path, '/mqtt');
  assert.ok(!JSON.stringify(first).includes(GATE));
  relay.ws.send('hello');
  assert.equal(await relay.next(), 'hello');
  relay.ws.send(Uint8Array.from([1, 2, 255]));
  assert.deepEqual([...new Uint8Array(await relay.next())], [1, 2, 255]);
  relay.ws.send('close me');
  for (let i = 0; i < 300 && !relay.closed; i++) await sleep(10);
  assert.deepEqual(relay.closed, { code: 4001, reason: 'as asked' });
  const room = 'c-0123456789abcdef01234567_AbC-d_9';
  const match = await open(`${base}/v1/match/${room}`);
  assert.equal(JSON.parse(await match.next()).path, `/v1/match/${room}`);
  match.ws.close();
  // (as Caddy: the two words may be written in any way)
  assert.equal((await ask(w.front, 'GET', '/v1/match/x', { headers: { ...UPGRADE(), connection: 'keep-alive, upgrade', upgrade: 'WebSocket' } })).status, 101);
});

// ------------------------------------------------------------ the brake

const small = (more) => ({ ...ALLOWANCE, ...more });
const CLOSED = /closed.*00:00 UTC.*error code: 1027/;

test('the requests are counted in batches, and past the share the world is closed: 503, a plain word, until the next day', async (t) => {
  const w = await start(t, { allowance: small({ requests: 1000 }) });              // (so its share is 400)
  const noon = (Math.floor(Date.now() / 86400000) + 1) * 86400000 + 12 * 3600000;
  await w.day('shift', noon - Date.now());
  let sent = 1;
  assert.equal((await ask(w.front, 'GET', `/${GATE}/v1/status`)).status, 200);
  for (let last = 200; last === 200 && sent < 1200; sent += 20) {
    const r = await Promise.all(Array.from({ length: 20 }, () => ask(w.front, 'GET', `/${GATE}/v1/status`)));
    last = Math.max(...r.map((x) => x.status));
  }
  assert.ok(sent >= 400 && sent <= 640, `closed after ${sent}`);
  const d = await w.day('look');
  assert.ok(d.over && d.n.requests >= 400, JSON.stringify(d.n));
  assert.ok(d.asks <= 9, `${d.asks} tellings for ${d.n.requests} requests`);
  assert.ok(d.n.dbRead > 300 * 7 && d.n.dbWritten > 300 * 3, 'the rows of the API\'s answers are counted too');

  const before = await w.asked();
  for (const [method, path, o] of [['GET', `/${GATE}/v1/status`], ['POST', `/${GATE}/v1/hello`, { body: '{}' }], ['GET', `/${GATE}/mqtt`, { headers: UPGRADE() }], ['GET', '/v1/match/x', { headers: UPGRADE() }]]) {
    const r = await ask(w.front, method, path, o);
    assert.equal(r.status, 503, path);
    assert.match(String(r.body), CLOSED);
    assert.match(r.headers['content-type'], /^text\/plain/);
    assert.ok(Math.abs(Number(r.headers['retry-after']) - 12 * 3600) < 120, r.headers['retry-after']);
  }
  for (const path of ['/', '/v1/status', `/${GATE}x/v1/status`]) assert.equal((await ask(w.front, 'GET', path)).status, 404, path);
  assert.equal(await w.asked(), before, 'nothing behind the front is asked any more');
  assert.ok((await w.day('look')).asks - d.asks <= 1, 'and the day is not asked again and again');
});

test('one caller has so many requests a minute; an IPv6 network is one caller, and no address is kept', () => {
  let t = 60000 * 1000 + 5000;
  const c = new Callers(() => t);
  const times = (n, ip) => Array.from({ length: n }, () => c.tooMany(ip));
  assert.ok(!times(CALLS_A_MINUTE, '203.0.113.5').some(Boolean));
  assert.deepEqual([c.tooMany('203.0.113.5'), c.tooMany('203.0.113.6'), c.tooMany('198.51.100.5')], [true, false, false]);
  assert.ok(!times(CALLS_A_MINUTE / 2, '2001:db8:1:2:aaaa::1').some(Boolean));
  assert.ok(!times(CALLS_A_MINUTE / 2, '2001:db8:1:2::7').some(Boolean));
  assert.deepEqual([c.tooMany('2001:db8:1:2:3:4:5:6'), c.tooMany('2001:db8:1:3::7'), c.tooMany('2001:db8::7'), c.tooMany('::1')], [true, false, false, false]);
  assert.ok([...c.seen.keys()].every((k) => Number.isInteger(k)), 'numbers, and nothing that reads like an address');
  const before = [...c.seen.keys()];
  t += 60000;
  assert.equal(c.tooMany('203.0.113.5'), false, 'the next minute is a new one');
  assert.deepEqual([c.seen.size, before.includes([...c.seen.keys()][0])], [1, false], 'and nothing of the last one is there, nor is he the same number');
  // (from very many addresses: the memory stays small)
  for (let i = 0; i < 20000; i++) c.tooMany(`10.${i >> 16}.${i >> 8 & 255}.${i & 255}`);
  assert.ok(c.seen.size <= 5000);
});

test('who has no right way in, or comes too often, closes the world for nobody', async (t) => {
  const w = await start(t, { allowance: small({ requests: 1000 }) });              // (so its share is 400)
  const from = (ip, path) => w.edge(path, { headers: { 'x-caller': ip } });
  const right = `/${GATE}/v1/status`;
  let wrong = 0;
  for (let last = 404; last === 404 && wrong < 1400; wrong += 20) {
    const r = await Promise.all(Array.from({ length: 20 }, (_, i) => from('203.0.113.5', i % 2 ? '/' : `/${GATE}x/v1/status`)));
    last = Math.max(...r.map((x) => x.status));
  }
  assert.ok(wrong >= CALLS_A_MINUTE, `429 after ${wrong}`);
  // (the first request that counts tells the day about all of them)
  assert.equal((await from('203.0.113.6', right)).status, 200, 'another caller does not notice');
  const d = await w.day('look');
  assert.deepEqual([d.n.requests, d.over, d.turned], [1, false, wrong]);
  // (nor does somebody who knocks at rooms in which he has no seat: a room's address has no gate)
  for (const [name, status] of [['nobody', 404], ['gone', 101], ['nobody', 404], ['gone', 101], ['gone', 101]]) {
    assert.equal((await ask(w.front, 'GET', `/v1/match/${name}`, { headers: UPGRADE() })).status, status);
  }
  for (let i = 0; i < 6; i++) await Promise.all(Array.from({ length: 20 }, () => from('203.0.113.6', right)));
  for (const end = Date.now() + 60000; (await w.day('look')).turned < wrong + 5 && Date.now() < end; await sleep(200));
  assert.equal((await w.day('look')).turned, wrong + 5);
  const before = await w.asked();
  for (let i = 0; i < 1300; i++) {
    const r = await from('203.0.113.5', right);
    if (r.status !== 429) continue;                         // (a new minute has begun: he comes too often again)
    assert.deepEqual([(await r.json()).err, Number(r.headers.get('retry-after')) <= 60, i === 0 ? await w.asked() - before : 0], ['slow', true, 0], 'nobody behind the front is asked for him');
    return;
  }
  assert.fail('he was never too many');
});

test('while the matches under way hold the rest of the day, their sockets get in and nothing else does', async (t) => {
  const one = usedOf(matchCost(2), 1).objects;
  const w = await start(t, { allowance: small({ objects: Math.ceil(one * 1.2 / 0.4) }) });
  assert.equal(await w.day('room', 'a', 2), true);
  await w.day('add', { ...nothing(), objects: Math.ceil(one * 0.3) });
  assert.equal((await ask(w.front, 'GET', `/${GATE}/v1/status`)).status, 503);
  assert.equal((await ask(w.front, 'GET', `/${GATE}/mqtt`, { headers: UPGRADE() })).status, 503);
  assert.equal((await ask(w.front, 'GET', '/v1/match/a', { headers: UPGRADE() })).status, 101);
});

test('the next day is a new one, and the front finds that out by itself', async (t) => {
  const midnight = (Math.floor(Date.now() / 86400000) + 2) * 86400000;
  let w, old, last;
  // (all of it has to happen before that midnight: a machine that is busy with other things gets more time for it)
  for (let left = 10000; ; left *= 3) {
    w = await start(t, { allowance: small({ requests: 50 }) });
    const at = Date.now() + left;                                                   // (23:59:50 UTC, the first time)
    await w.day('shift', midnight - at);
    const ten = async () => Math.max(...(await Promise.all(Array.from({ length: 10 }, () => ask(w.front, 'GET', `/${GATE}/v1/status`)))).map((r) => r.status));
    last = 200;
    for (let i = 0; i < 30 && last === 200; i++) last = await ten();
    old = (await w.day('look')).day;
    for (let i = 0; i < 5; i++) await ten();                                        // (still the old day's, more than a new one has)
    if (Date.now() < at || left > 200000) break;
  }
  assert.equal(last, 503);
  assert.equal(old, new Date(midnight - 1).toISOString().slice(0, 10));
  for (const end = Date.now() + 300000; last === 503 && Date.now() < end;) {
    await sleep(250);
    last = (await ask(w.front, 'GET', `/${GATE}/v1/status`)).status;
  }
  assert.equal(last, 200);
  const d = await w.day('look');
  assert.equal(d.day, new Date(midnight).toISOString().slice(0, 10));
  assert.ok(d.n.requests <= 3 && !d.over, `the new day begins with ${d.n.requests} requests`);
});

test('a day that cannot be asked counts as over; it opens again when it answers', async (t) => {
  const w = await start(t);
  await w.day('break', true);
  const r = await ask(w.front, 'GET', `/${GATE}/v1/status`);
  assert.equal(r.status, 503);
  assert.match(String(r.body), /closed.*try again/);
  assert.doesNotMatch(String(r.body), /1027/, 'the game would believe that the whole day is over');
  assert.equal(r.headers['retry-after'], '2');
  assert.equal((await ask(w.front, 'GET', '/')).status, 404);
  await w.day('break', false);
  await sleep(2300);
  assert.equal((await ask(w.front, 'GET', `/${GATE}/v1/status`)).status, 200);
});

// ---- the day alone, over a stand-in for its storage and with a clock that stands until it is moved

const NOON = Date.UTC(2026, 11, 22, 12);
function bare({ allowance = ALLOWANCE, share, messages, crons = [], at = NOON, before } = {}) {
  const db = new DatabaseSync(':memory:');
  const w = { t: at, alarm: 0, swept: [], rows: [] };
  const sql = {
    exec(q, ...v) {
      const s = db.prepare(q);
      const rows = /^SELECT/.test(q) ? s.all(...v) : (s.run(...v), []);
      return { toArray: () => rows };
    },
  };
  const storage = { sql, setAlarm: async (ms) => (w.alarm = ms - Date.now() + w.t) };
  const DB = { prepare: () => ({ bind: (...v) => ({ run: async () => (w.rows.push(v), { meta: { rows_read: 1, rows_written: 2 } }) }) }) };
  const env = { DB, WORLD_CRONS: JSON.stringify(crons), ...(share ? { WORLD_SHARE: String(share) } : {}), ...(messages ? { WORLD_MESSAGES: String(messages) } : {}), ...(before ? { WORLD_BEFORE: JSON.stringify(before) } : {}) };
  const Day = makeDay(class {}, { allowance, now: () => w.t, sweep: async (due) => (w.swept.push(due.toISOString().slice(11, 16)), { dbRead: 5, dbWritten: 2 }) });
  w.day = new Day({ storage }, env);
  w.again = (more = {}) => (w.day = new Day({ storage }, { ...env, ...more }));
  return w;
}
const some = (n) => ({ ...nothing(), ...n });

test('a match starts only when all of it still fits; one that ends gives back what it did not use', async () => {
  const one = usedOf(matchCost(2), 1).objects;
  const { day } = bare({ allowance: small({ objects: Math.ceil(one * 2.4 / 0.4) }) });  // two matches of two and a bit
  assert.equal((await day.add(nothing())).most, 2);
  assert.equal(await day.room('big', 8), false, 'eight players do not fit');
  assert.equal(await day.room('none', 9), false, 'and there is no such match');
  assert.equal(await day.room('a', 2), true);
  assert.equal(await day.room('a', 2), true, 'asked twice for the same room: the same answer, counted once');
  assert.equal(await day.room('b', 1), true, 'a room of its own for less than two is one of two');
  assert.equal(await day.room('c', 2), false);
  assert.equal(day.d.matches, 2);
  const what = ({ open, rooms, most }) => [open, rooms, most];
  assert.deepEqual(what(await day.add(some({ objects: Math.ceil(one * 0.5) }))), [false, true, 0], 'the lobby uses the rest');
  assert.deepEqual(what(await day.add(some({ messages: 1000 }), { id: 'a', over: true })), [true, true, 0]);
  await day.add(some({ messages: 1000 }), { id: 'b', over: true });
  assert.equal((await day.add(nothing())).most, 2);
  // and one that goes on and on is counted past what was kept for it, until the share is used up
  assert.equal(await day.room('d', 2), true);
  assert.deepEqual(what(await day.add(some({ messages: Math.ceil(one * 2) }), { id: 'd', over: false })), [false, false, 0]);
});

test('a room that is not heard of for five minutes keeps its part no longer', async () => {
  const one = usedOf(matchCost(2), 1).objects;
  const w = bare({ allowance: small({ objects: Math.ceil(one * 1.4 / 0.4) }) });
  assert.equal(await w.day.room('a', 2), true);
  assert.equal(await w.day.room('b', 2), false);
  w.t += 4 * 60000;
  await w.day.add(some({ messages: 5 }), { id: 'a', over: false });
  w.t += 4 * 60000;
  assert.equal(await w.day.room('b', 2), false);
  w.t += 2 * 60000;
  assert.equal(await w.day.room('b', 2), true);
});

test('messages count one for one until it is proved that the free plan counts twenty as one', async () => {
  const n = some({ messages: 1000, objects: 10 });
  assert.deepEqual([usedOf(n, 1).objects, usedOf(n, 20).objects], [1010, 60]);
  assert.equal(await bare().day.room('squad', 8), false);
  assert.equal(await bare().day.room('duel', 2), true);
  assert.equal(await bare({ messages: 20 }).day.room('squad', 8), true);
  assert.equal(await bare({ messages: 3 }).day.room('squad', 8), false, 'any other number is not one that Cloudflare names');
});

test('every part of the allowance closes the world at the share, which can be made smaller, never bigger', async () => {
  for (const [share, want] of [[10, 10], [90, SHARE], [undefined, SHARE]]) {
    for (const [k, n] of [['requests', 100000], ['objects', 100000], ['messages', 100000], ['ms', 13000 / 0.128 * 1000], ['shelfRead', 5e6], ['shelfWritten', 100000], ['dbRead', 5e6], ['dbWritten', 100000]]) {
      const { day } = bare({ share });
      assert.equal((await day.add(some({ [k]: n * (want - 0.1) / 100 }))).open, true, k);
      const v = await day.add(some({ [k]: n * 0.1 / 100 }));
      assert.deepEqual([v.open, v.rooms, v.most, v.ms], [false, false, 0, 12 * 3600000], k);
    }
  }
});

test('what the day has is kept when its object starts again, and a new day begins at 00:00 UTC', async () => {
  const w = bare({ at: NOON + 12 * 3600000 - 30000 });
  await w.day.room('a', 2);
  assert.equal((await w.day.add(some({ requests: 40000 }))).ms, 30000, 'a verdict never holds over midnight');
  w.again();
  assert.deepEqual([w.day.d.n.requests, w.day.d.matches, w.day.d.day], [40000, 1, '2026-12-22']);
  w.t += 30000;
  const v = await w.day.add(nothing());
  assert.deepEqual([v.open, w.day.d.n.requests, w.day.d.matches, w.day.d.day, Object.keys(w.day.d.rooms)], [true, 0, 0, '2026-12-23', ['a']]);
});

test('a world that is taken down and put up again on the same day has what is left of its part, not a new one', async () => {
  const before = { day: '2026-12-22', n: some({ requests: 39000 }), matches: 3 };
  const w = bare({ before });
  assert.deepEqual([(await w.day.add(some({ requests: 900 }))).open, w.day.d.matches], [true, 3]);
  assert.equal((await w.day.add(some({ requests: 100 }))).open, false);
  w.again();
  assert.equal(w.day.d.n.requests, 40000, 'and it is counted once, however often the object starts');
  w.t += 12 * 3600000;
  assert.deepEqual([(await w.day.add(nothing())).open, w.day.d.n.requests, w.day.d.matches], [true, 0, 0]);
  assert.equal((await bare({ before: { ...before, day: '2026-12-21' } }).day.add(some({ requests: 5 }))).open, true, 'yesterday is over');
  assert.equal(bare({ before: { ...before, n: { requests: -5, more: 'x' } } }).day.d.n.requests, 0);
});

test('a day that is over opens again when its part is made bigger, or messages count twenty as one', async () => {
  const w = bare({ share: 10 });
  assert.equal((await w.day.add(some({ messages: 12000 }))).open, false);
  w.again();
  assert.equal((await w.day.add(nothing())).open, false, 'not by starting again');
  w.again({ WORLD_SHARE: '40' });
  assert.equal((await w.day.add(nothing())).open, true);
  w.again();
  assert.equal((await w.day.add(nothing())).open, false);
  w.again({ WORLD_MESSAGES: '20' });
  assert.equal((await w.day.add(nothing())).open, true);
});

test('nothing the day is told can make it go backwards', async () => {
  const { day } = bare();
  await day.add(some({ requests: 5 }));
  await day.add({ requests: -100, objects: null, messages: 'x', ms: 1e999, more: 7 }, { id: 'nobody', over: true });
  assert.equal(day.d.n.requests, 5);
  assert.deepEqual(Object.keys(day.d.n).sort(), Object.keys(nothing()).sort());
  assert.ok(Object.values(day.d.n).every((x) => Number.isFinite(x) && x >= 0));
});

test('what the tool reads: one row a day in the world\'s own database, written when a match starts or is refused, and when the world closes', async () => {
  const w = bare();
  await w.day.add(some({ requests: 10 }));
  await w.day.add(some({ requests: 10 }));
  assert.equal(w.rows.length, 0);
  await w.day.room('a', 2);
  await w.day.room('b', 8);
  await w.day.add(some({ requests: 40000 }));
  assert.deepEqual(w.rows.map((r) => r[0]), ['2026-12-22', '2026-12-22', '2026-12-22']);
  const [first, refused, last] = w.rows.map((r) => JSON.parse(r[1]));
  assert.equal(refused.matches, 1);
  assert.deepEqual(first.sizes, [2], 'and how big the matches under way are');
  assert.deepEqual([first.matches, first.under, first.open, first.n.requests, first.share.requests, first.ratio], [1, 1, true, 20, 40000, 1]);
  assert.deepEqual([last.over, last.open], [true, false]);
});

// ------------------------------------------------------------ the clock

test('the crons mean the same here as on a machine', () => {
  const at = Date.UTC(2026, 11, 22);
  for (const c of ['*/5 * * * *', '3,8,13,18 * * * *', '23 21 * * *', '0-10/3 */6 * * 1-5', '15 0 1 1 *']) {
    for (let m = 0; m < 2880; m++) {
      const d = new Date(at + m * 60000);
      assert.equal(cronDue(c, d), machineDue(c, d), `${c} at ${d.toISOString()}`);
    }
  }
  assert.throws(() => cronDue('* * * *', new Date()), /five/);
  const t = Date.UTC(2026, 11, 22, 9, 5, 30);
  assert.equal(new Date(nextDue(['*/5 * * * *', '3,8,13 * * * *'], t)).toISOString(), '2026-12-22T09:08:00.000Z');
  assert.equal(nextDue(['*/5 * * * *'], Date.UTC(2026, 11, 22, 9, 5)), Date.UTC(2026, 11, 22, 9, 10), 'never the minute it is called in');
  assert.equal(nextDue([], t), 0);
});

test('the sweep runs when it is due, while somebody plays, and stops when nobody does', async () => {
  const w = bare({ crons: ['*/5 * * * *', '3,8,13 * * * *'], at: Date.UTC(2026, 11, 22, 9, 4, 30) });
  const clock = () => new Date(Math.round(w.alarm / 1000) * 1000).toISOString().slice(11, 19);
  await w.day.add(some({ objects: 1 }));
  assert.equal(w.alarm, 0, 'an object that tells is nobody who plays');
  await w.day.add(some({ requests: 1 }));
  assert.equal(clock(), '09:05:00');
  w.alarm = 0;
  await w.day.add(some({ requests: 1 }));
  assert.equal(w.alarm, 0, 'one alarm at a time');
  const ring = async (h, m) => {
    w.t = Date.UTC(2026, 11, 22, h, m, 0, 200);
    await w.day.alarm();
  };
  await ring(9, 5);
  assert.deepEqual([w.swept, clock()], [['09:05'], '09:08:00']);
  assert.ok(w.day.d.n.dbRead >= 5 && w.day.d.n.dbWritten >= 2, 'its rows are counted');
  await ring(9, 8);
  await ring(9, 10);
  await ring(9, 13);
  await ring(9, 15);
  assert.deepEqual(w.swept, ['09:05', '09:08', '09:10', '09:13', '09:15']);
  assert.equal(clock(), '09:15:00', 'nobody has asked for ten minutes: no other alarm is set');
  assert.equal(w.day.d.due, 0);
  await w.day.add(some({ requests: 1 }));
  assert.equal(clock(), '09:20:00');
  // an alarm that never came (it is late by more than five minutes) is set again; a day that is over has none
  w.t = Date.UTC(2026, 11, 22, 9, 26);
  await w.day.add(some({ requests: 1 }));
  assert.equal(clock(), '09:30:00');
  await w.day.add(some({ requests: 40000 }));
  await ring(9, 30);
  assert.deepEqual([w.swept.length, w.day.d.due], [5, 0]);
});
