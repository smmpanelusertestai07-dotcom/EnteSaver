// The test world's program (../world.mjs): its settings, the Workers read from their own files, the
// clock's cron lines, the keys, and the two Workers really running in workerd with the database and
// the keys kept over a restart. No network: everything listens on this machine only.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { FEATURES } from '../../src/settings.js';
import { NEW_ACCOUNTS, NO_MONEY, SERVER, authoritiesFor, bindingsOf, clean, configOf, cronDue, keysOf, modulesOf, originOf, startWorld, wranglerOf } from '../world.mjs';
import { freePort } from './front.mjs';

const folder = (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  return dir;
};

test('ORIGIN is https://<host>[:port] and nothing after it; port 443 is left out', () => {
  assert.equal(originOf('https://world.example'), 'https://world.example');
  assert.equal(originOf('https://world.example:443'), 'https://world.example');
  assert.equal(originOf('https://world.example:8443/'), 'https://world.example:8443');
  assert.equal(originOf('http://127.0.0.1:9000'), 'http://127.0.0.1:9000');
  for (const bad of [undefined, '', 'world.example', 'http://world.example', 'https://world.example/x', 'https://world.example/?a', 'https://a@world.example', 'wss://world.example']) {
    assert.throws(() => originOf(bad), /ORIGIN/, String(bad));
  }
});

test('configOf: the two folders are asked for, a port that is none is refused, the defaults listen on this machine only', () => {
  const c = configOf({ ORIGIN: 'https://world.example', DATA: '/d', KEYS: '/k' });
  assert.deepEqual([c.listen, c.apiPort, c.relayPort, c.statusPort, c.inside], ['127.0.0.1', 8787, 8788, 8789, 'http://127.0.0.1:8080']);
  assert.throws(() => configOf({ ORIGIN: 'https://world.example', DATA: '/d' }), /KEYS/);
  assert.throws(() => configOf({ ORIGIN: 'https://world.example', DATA: '/d', KEYS: '/k', API_PORT: '99999' }), /API_PORT/);
  assert.throws(() => configOf({ ORIGIN: 'https://world.example', DATA: '/d', KEYS: '/k', MATCH_INSIDE: 'https://elsewhere.example/x' }), /MATCH_INSIDE/);
});

test('a log line loses every address and every long run of letters and digits', () => {
  assert.equal(clean('no answer from 203.0.113.7:4431'), 'no answer from ...');
  assert.equal(clean('peer 2001:db8:0:1::7 left'), 'peer ... left');
  assert.equal(clean(`GET /${'a1'.repeat(16)}/v1/me`), 'GET /.../v1/me');
  assert.equal(clean('wa-api: the match host node answered 502'), 'wa-api: the match host node answered 502');
  assert.equal(clean('at 12:30:05 UTC, kj::Exception, [::1]:80'), 'at 12:30:05 UTC, kj::Exception, [...]:80');
});

test('the Workers come from their own wrangler.toml, with every file they import and nothing else', () => {
  const api = wranglerOf(join(SERVER, 'wrangler.toml'));
  assert.equal(api.name, 'wa-api');
  assert.equal(api.main, join(SERVER, 'src', 'index.js'));
  assert.match(api.compatibilityDate, /^\d{4}-\d\d-\d\d$/);
  assert.ok(api.crons.length >= 2);
  assert.equal(api.vars.TEST_MODE, 'false');
  const relay = wranglerOf(join(SERVER, 'relay', 'wrangler.toml'));
  assert.deepEqual([relay.name, relay.objects], ['wa-relay', { HUB: 'Hub' }]);
  const files = modulesOf(api.main).map((f) => f.slice(SERVER.length + 1));
  assert.equal(files[0], 'src/index.js');
  // (every file of src/ but the ones only the admin Worker loads is in; and the match server's shared files)
  for (const f of ['src/match.js', 'src/pay.js', 'src/settings.js', 'match/src/host/ticket.js', 'match/src/core/codec.js']) assert.ok(files.includes(f), f);
  assert.ok(modulesOf(relay.main).some((f) => f.endsWith('relay/src/hub.js')));
});

test('a wrangler.toml that says something this program does not know stops it', (t) => {
  const dir = folder(t);
  const base = 'name = "x"\nmain = "a.js"\ncompatibility_date = "2026-11-01"\n';
  const read = (more) => {
    writeFileSync(join(dir, 'wrangler.toml'), base + more);
    return wranglerOf(join(dir, 'wrangler.toml'));
  };
  assert.equal(read('[vars]\nA = "b # c"   # why\n').vars.A, 'b # c');
  assert.throws(() => read('[[kv_namespaces]]\nbinding = "KV"\n'), /kv_namespaces/);
  assert.throws(() => read('[vars]\nA = {\n'), /cannot read/);
  assert.throws(() => read('compatibility_flags = ["nodejs_compat"]\n'), /compatibility_flags/);
});

test('cronDue reads the crons of wa-api as a clock would', () => {
  const at = (h, m) => new Date(Date.UTC(2026, 11, 22, h, m));                 // a Tuesday
  const minutes = (expr) => Array.from({ length: 60 }, (_, m) => m).filter((m) => cronDue(expr, at(9, m)));
  assert.deepEqual(minutes('*/5 * * * *'), [0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55]);
  assert.deepEqual(minutes('3,8,13 * * * *'), [3, 8, 13]);
  assert.deepEqual(minutes('10-14/2 9 * * *'), [10, 12, 14]);
  assert.deepEqual(minutes('30 8 * * *'), []);
  assert.deepEqual(minutes('7 9 22 12 2'), [7]);
  assert.deepEqual(minutes('7 9 22 12 3'), []);
  assert.throws(() => cronDue('* * * *', at(0, 0)), /five fields/);
  assert.throws(() => cronDue('@daily * * * *', at(0, 0)), /cannot read/);
  for (const c of wranglerOf(join(SERVER, 'wrangler.toml')).crons) assert.ok(minutes(c).length > 0, c);
});

test('the keys are random, made once, for this user only, and in the form the match server reads', (t) => {
  const dir = folder(t);
  const config = { data: join(dir, 'data'), keys: join(dir, 'keys') };
  const one = keysOf(config);
  assert.match(one.MATCH_TICKET_KEY, /^[0-9a-f]{64}$/);
  assert.match(one.MATCH_SERVER_KEY_NODE, /^[0-9a-f]{64}$/);
  assert.notEqual(one.MATCH_TICKET_KEY, one.MATCH_SERVER_KEY_NODE);
  assert.equal(Buffer.from(one.IP_KEY, 'base64').length, 32);
  assert.deepEqual(keysOf(config), one, 'a later start reads the same');
  for (const f of [join(config.keys, 'match.env'), join(config.data, 'ip.key')]) assert.equal(statSync(f).mode & 0o777, 0o600, f);
  assert.deepEqual([readdirSync(config.keys), readdirSync(config.data)], [['match.env'], ['ip.key']], 'nothing half-written is left');
  const other = keysOf({ data: join(dir, 'data2'), keys: join(dir, 'keys2') });
  assert.notEqual(other.MATCH_TICKET_KEY, one.MATCH_TICKET_KEY);
  writeFileSync(join(config.keys, 'match.env'), 'MATCH_TICKET_KEY=short\n');
  assert.throws(() => keysOf(config), (e) => /does not read/.test(e.message) && !e.message.includes('short'));
});

test('a system without certificate authorities gets Node\'s own list, any other keeps its own', (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-ca-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const bare = {};
  authoritiesFor(dir, bare, () => false);
  assert.ok(readFileSync(bare.SSL_CERT_FILE, 'utf8').match(/BEGIN CERTIFICATE/g).length > 50);
  for (const env of [{}, { SSL_CERT_FILE: 'x' }, { SSL_CERT_DIR: 'y' }]) {
    const before = { ...env };
    authoritiesFor(dir, env, () => !env.SSL_CERT_FILE && !env.SSL_CERT_DIR);
    assert.deepEqual(env, before);
  }
});

test('everything about money is off, whatever features the server has', () => {
  assert.deepEqual(Object.keys(NO_MONEY), [...FEATURES]);
  assert.deepEqual(Object.keys(NO_MONEY).filter((k) => NO_MONEY[k]), ['direct_strangers']);
  const env = bindingsOf({ origin: 'https://world.example' }, { MATCH_TICKET_KEY: 'k' }, { TEST_MODE: 'true', MAX_ACCOUNTS: '5', OTHER: 'x' });
  assert.equal(env.TEST_MODE, 'false');
  assert.equal(env.OTHER, 'x');
  assert.equal(env.MATCH_NODE_URL, 'https://world.example');
  assert.deepEqual(JSON.parse(env.API_LIMITS), { NEW_ACCOUNTS_PER_IP: NEW_ACCOUNTS });
  assert.ok(!Object.keys(env).some((k) => /TRANZUPI|PAY|UPI|WEBHOOK/.test(k)), 'no payment gateway');
});

// one signed call, as a phone makes it (src/auth.js)
function phone() {
  const k = generateKeyPairSync('rsa', { modulusLength: 2048, publicKeyEncoding: { type: 'spki', format: 'pem' }, privateKeyEncoding: { type: 'pkcs8', format: 'pem' } });
  const sha = (s) => createHash('sha256').update(s).digest('hex');
  let last = 0;
  return {
    pk: k.publicKey,
    call: async (base, method, path, body, headers = {}) => {
      const text = method === 'GET' ? '' : JSON.stringify(body ?? {});
      last = Math.max(Date.now(), last + 1);
      const res = await fetch(base + path, {
        method,
        headers: {
          'content-type': 'application/json', 'x-wa-id': sha(k.publicKey).slice(0, 32), 'x-wa-ts': String(last),
          'x-wa-sig': sign('sha256', Buffer.from(`WA1\n${method}\n${path}\n${last}\n${sha(text)}`), k.privateKey).toString('base64'), ...headers,
        },
        body: method === 'GET' ? undefined : text,
      });
      return { status: res.status, ...(await res.json()) };
    },
  };
}

// a schema as text: every table, index and view, without the migrations' own list and SQLite's
const schemaOf = (rows) => rows.filter((r) => r.sql && !/^(d1_|sqlite_|_cf_)/.test(r.name)).map((r) => r.sql.replace(/\s+/g, ' ')).sort();

test('the two Workers run in workerd with the real migrations; accounts, keys and the switched-off money outlive a restart', { timeout: 120000 }, async (t) => {
  const dir = folder(t);
  const lines = [];
  const config = configOf({ ORIGIN: 'https://world.example', DATA: join(dir, 'data'), KEYS: join(dir, 'keys'), API_PORT: '0', RELAY_PORT: '0', STATUS_PORT: '0' });
  const start = () => startWorld(config, { log: (l) => lines.push(clean(l)), onDead: () => assert.fail('it gave up'), sayMs: 300 });
  let world = await start();
  t.after(() => world.stop());

  // the database: the schema of the migration files as SQLite itself makes it
  const want = new DatabaseSync(':memory:');
  for (const f of readdirSync(join(SERVER, 'migrations')).sort()) want.exec(readFileSync(join(SERVER, 'migrations', f), 'utf8'));
  const file = readdirSync(join(config.data, 'state', 'd1', 'miniflare-D1DatabaseObject')).find((f) => /^[0-9a-f]{64}\.sqlite$/.test(f));
  const read = () => {
    const db = new DatabaseSync(join(config.data, 'state', 'd1', 'miniflare-D1DatabaseObject', file), { readOnly: true });
    try {
      return db.prepare('SELECT name, sql FROM sqlite_schema').all();
    } finally {
      db.close();
    }
  };
  assert.deepEqual(schemaOf(read()), schemaOf(want.prepare('SELECT name, sql FROM sqlite_schema').all()));

  // money is off, for a real account too
  const status = await (await fetch(`${world.api}/v1/status`)).json();
  assert.deepEqual(status.cfg.features, NO_MONEY);
  assert.equal(status.test_mode, false);
  const a = phone();
  const from = { 'cf-connecting-ip': '203.0.113.7' };
  assert.equal((await a.call(world.api, 'POST', '/v1/hello', { pk: a.pk, name: 'ONE', ver: 'test' }, from)).ok, true);
  for (const [path, what] of [['/v1/buy', 'buy'], ['/v1/withdraw', 'withdraw'], ['/v1/gift', 'gift'], ['/v1/t/create', 'paid']]) {
    const r = await a.call(world.api, 'POST', path, {});
    assert.deepEqual([r.status, r.err, r.what], [403, 'off', what], path);
  }
  // more new accounts from one address than the live game's own limit lets through in a day
  for (let i = 0; i < 24; i++) {
    const p = phone();
    assert.equal((await p.call(world.api, 'POST', '/v1/hello', { pk: p.pk, name: `N${i}`, ver: 'test' }, from)).ok, true, `account ${i + 2}`);
  }
  // a seat: no match server is running here, so the ask ends as it does when one is down; the ask
  // itself went to MATCH_INSIDE and nowhere else (no refusal in the log)
  const seat = await a.call(world.api, 'POST', '/v1/match/ticket', { q: 'q1', mode: 1, proto: 1, numbers: 1 });
  assert.deepEqual([seat.status, seat.err], [503, 'match_off']);
  assert.ok(!lines.some((l) => /refused/.test(l)), lines.join('\n'));

  // the relay and the status for the machine itself
  assert.equal((await fetch(`${world.relay}/status`)).status, 200);
  assert.equal((await fetch(`${world.relay}/mqtt`)).status, 426);
  assert.deepEqual(await (await fetch(`${world.status}/alive`)).json(), { alive: true });
  assert.equal((await (await fetch(`${world.status}/counts`)).json()).accounts, 25);
  // the log says it too, for whoever has the log alone: when something changed, and only then
  const told = () => lines.filter((l) => l.startsWith('now: '));
  for (let i = 0; i < 100 && !told().at(-1)?.includes(' 25 accounts'); i++) await new Promise((ok) => setTimeout(ok, 100));
  assert.match(told().at(-1) ?? '', /^now: database of \d{4}-\d\d-\d\d \d\d:\d\d:\d\d UTC, 25 accounts, 0 matches$/);
  await new Promise((ok) => setTimeout(ok, 1000));
  assert.equal(new Set(told()).size, told().length, 'nothing is said twice');
  assert.equal((await fetch(`${world.status}/`)).status, 404);

  // the clock's calls run in the Worker: the sweep and the notifications, each in its own minutes
  assert.deepEqual(await world.clock(new Date(Date.UTC(2026, 11, 22, 9, 5))), ['ok']);
  assert.deepEqual(await world.clock(new Date(Date.UTC(2026, 11, 22, 9, 8))), ['ok']);
  assert.deepEqual(await world.clock(new Date(Date.UTC(2026, 11, 22, 9, 9))), []);

  // again: the same account, the same keys, nothing migrated twice
  const keys = keysOf(config);
  await world.stop();
  const saidBefore = told().length;
  world = await start();
  assert.deepEqual(keysOf(config), keys);
  assert.equal((await a.call(world.api, 'GET', '/v1/me')).ok, true);
  assert.deepEqual((await (await fetch(`${world.api}/v1/status`)).json()).cfg.features, NO_MONEY);
  assert.ok(lines.some((l) => /^ready: money off, database of .* \(\d+ migrations, 0 new\), 25 accounts, 0 matches$/.test(l)), lines.join('\n'));
  assert.equal(told().length, saidBefore, 'nothing changed since the start: nothing said');
  const secrets = Object.values(keys);
  assert.ok(!lines.some((l) => secrets.some((s) => l.includes(s))), 'no key in the log');
});

test('asked without a pause from its very first moment, wa-api never says that money is on', { timeout: 60000 }, async (t) => {
  const dir = folder(t);
  const port = await freePort();
  const config = configOf({ ORIGIN: 'https://world.example', DATA: join(dir, 'data'), KEYS: join(dir, 'keys'), API_PORT: String(port), RELAY_PORT: '0', STATUS_PORT: '0' });
  const heard = [];
  let done = false;
  const listener = (async () => {
    while (!done) {
      const r = await fetch(`http://127.0.0.1:${port}/v1/status`).then((x) => x.json(), () => null);
      if (r) heard.push(r);
      else await new Promise((ok) => setTimeout(ok, 1));
    }
  })();
  const world = await startWorld(config, { log: () => {}, onDead: () => assert.fail('it gave up') }).finally(() => {
    done = true;
  });
  t.after(() => world.stop());
  await listener;
  assert.ok(heard.length > 0);
  for (const r of heard) assert.deepEqual([r.ok, r.cfg?.features], [true, NO_MONEY]);
});
