// The relay's HTTP answers (src/front.js: index.js's fetch, and the hub's 503) and its wrangler.toml.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, test } from 'node:test';
import { NOSNIFF, front } from '../src/front.js';
import { MAX_CONNS } from '../src/hub.js';
import { T0, clock, makeEnv } from '../../test/helpers.mjs';
import { Client, FakeSocket, makeHubFor } from './fakes.mjs';

before(() => clock.set(T0));
after(() => clock.restore());

test('every answer but the WebSocket\'s says nosniff: /status, 404, 426; only /mqtt with an upgrade reaches the hub', async () => {
  const calls = [];
  const env = {
    HUB: {
      idFromName: (name) => (calls.push(['id', name]), `id:${name}`),
      get: (id, o) => (calls.push(['get', id, o]), { fetch: (req) => (calls.push(['fetch', new URL(req.url).pathname]), new Response('the hub')) }),
    },
  };
  const at = (path, headers = {}) => front(new Request(`https://relay.example/${path}`, { headers }), env);
  const status = await at('status');
  assert.deepEqual(
    [status.status, await status.text(), status.headers.get('content-type'), status.headers.get('x-content-type-options')],
    [200, '{"ok":true}', 'application/json', 'nosniff'],
  );
  for (const [path, code, body] of [
    ['', 404, 'not found'],
    ['mqtt/x', 404, 'not found'],
    ['status/', 404, 'not found'],
    ['MQTT', 404, 'not found'],
    ['mqtt', 426, 'websocket only'],
  ]) {
    const r = await at(path);
    assert.deepEqual([r.status, await r.text(), r.headers.get('x-content-type-options')], [code, body, 'nosniff'], path);
  }
  assert.deepEqual(calls, [], 'none of these reach the hub');
  const ws = await at('mqtt', { upgrade: 'WebSocket' });
  assert.equal(await ws.text(), 'the hub');
  assert.deepEqual(calls, [['id', 'hub'], ['get', 'id:hub', { locationHint: 'apac' }], ['fetch', '/mqtt']]);
  assert.deepEqual(NOSNIFF, { 'x-content-type-options': 'nosniff' });
});

test('a hub that does not answer: 503 with nosniff, and one line in the log without the request', async () => {
  const boom = () => {
    throw new Error('hub gone for https://relay.example/mqtt?who=x');
  };
  for (const HUB of [
    { idFromName: boom },
    { idFromName: (n) => n, get: boom },
    { idFromName: (n) => n, get: () => ({ fetch: boom }) },
    { idFromName: (n) => n, get: () => ({ fetch: async () => boom() }) },
  ]) {
    const lines = [];
    const was = console.error;
    console.error = (...a) => lines.push(a.join(' '));
    let r;
    try {
      r = await front(new Request('https://relay.example/mqtt?who=x', { headers: { upgrade: 'websocket' } }), { HUB });
    } finally {
      console.error = was;
    }
    assert.deepEqual([r.status, await r.text(), r.headers.get('x-content-type-options')], [503, 'try later', 'nosniff']);
    assert.deepEqual(lines, ['wa-relay: the hub did not answer']);
  }
});

test('the hub\'s 503 (full) says nosniff too', async () => {
  const had = globalThis.WebSocketPair;
  globalThis.WebSocketPair = class {
    constructor() {
      this[0] = new FakeSocket();
      this[1] = new FakeSocket();
    }
  };
  try {
    const hub = await makeHubFor(makeEnv());
    for (let i = 0; i < MAX_CONNS; i++) new Client(hub);
    const r = await hub.fetch(new Request('https://relay.example/mqtt', { headers: { upgrade: 'websocket' } }));
    assert.deepEqual([r.status, await r.text(), r.headers.get('x-content-type-options')], [503, 'full', 'nosniff']);
  } finally {
    globalThis.WebSocketPair = had;
  }
});

// The keys of a wrangler.toml as "table.key" -> its value's text (enough for these checks).
function tomlKeys(text) {
  const out = {};
  let table = '';
  for (const raw of text.split('\n')) {
    const line = raw.replace(/\s+#.*$|^#.*$/, '').trim();
    if (!line) continue;
    const head = /^\[\[?\s*([^\]]+?)\s*\]\]?$/.exec(line);
    if (head) table = head[1];
    else {
      const kv = /^([\w.-]+)\s*=\s*(.+)$/.exec(line);
      if (kv) out[table ? `${table}.${kv[1]}` : kv[1]] = kv[2];
    }
  }
  return out;
}

test('wrangler.toml: no preview URLs; Workers Logs on, without invocation logs (no request URL, header or IP in them), no traces', () => {
  const keys = tomlKeys(readFileSync(new URL('../wrangler.toml', import.meta.url), 'utf8'));
  assert.equal(keys.preview_urls, 'false');
  assert.equal(keys['observability.enabled'], 'true');
  assert.equal(keys['observability.logs.invocation_logs'], 'false');
  const more = Object.keys(keys).filter((k) => k.startsWith('observability.') && !['observability.enabled', 'observability.logs.invocation_logs'].includes(k));
  assert.deepEqual(more, [], 'nothing else turned on (traces, sampling, other destinations)');
  assert.equal(keys.name, '"wa-relay"');
});
