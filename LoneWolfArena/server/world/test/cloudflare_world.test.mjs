// The whole test world at Cloudflare on this machine: the four Workers as the pinned wrangler bundles them
// (../cf_build.mjs), with the bindings and settings they are uploaded with, in workerd, on a database made
// by the tool's own statements. check.mjs plays its match on it, as on a world on a machine; then the day
// is looked at (what the match cost), and what happens when it is used up. Nothing here leaves this machine.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import net from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { MIGRATIONS_TABLE, MONEY_OFF, OWN_TABLES, PARTS, OWN_DOORS, SECRETS, bundle, idsIn, migrationsOf, nameOf, newKeys, settingsOf, wranglerOf, wrongIn } from '../cf_build.mjs';
import { nothing, usedOf, matchCost } from '../cf_day.js';
import { NUMBERS_V } from '../../match/src/core/gen/weapons.js';
import { KICK, PROTO, S, encodeServer } from '../../match/src/core/codec.js';
import { Account, RelayLine, addressOf, check, seatsOf } from '../check.mjs';
import { NEW_ACCOUNTS, SERVER, wranglerOf as machineOf } from '../world.mjs';
import { runUploads } from './cloudflare-local.mjs';

const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
const ID = '00000000-0000-4000-8000-000000000001';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const until = async (what, fn, ms = 90000) => {
  for (const end = Date.now() + ms; Date.now() < end; await sleep(250)) {
    const v = await fn();
    if (v) return v;
  }
  throw new Error(`never: ${what}`);
};

const dir = mkdtempSync(join(tmpdir(), 'wolf-world-'));
let bundles = null;
before(async () => {
  bundles = await bundle(SERVER, dir);
});
after(() => rmSync(dir, { recursive: true, force: true }));

const o = { server: SERVER, database: ID, origin: 'https://wolf-world-front.example.workers.dev', gate: GATE, keys: newKeys(), share: 40, messages: 1, note: 'a test' };
const uploads = () => Object.fromEntries(PARTS.map((p) => [nameOf(p), { metadata: settingsOf(p, o), modules: { [bundles[p].file]: bundles[p].text } }]));
async function fill(db) {
  for (const sql of [...OWN_TABLES, MIGRATIONS_TABLE]) await db.prepare(sql).run();
  for (const [, sql] of migrationsOf(SERVER)) await db.batch([db.prepare(sql)]);
  for (const sql of [MONEY_OFF, OWN_DOORS]) await db.prepare(sql).run();
}
const start = async (t, vars) => {
  const w = await runUploads(uploads(), { front: nameOf('front'), database: ID, gate: GATE, fill, vars });
  t.after(() => w.stop());
  return w;
};
/** The day as the tool reads it. (An ask for a match that nobody can have writes it down.) */
const dayOf = async (w) => {
  await w.day('room', 'nobody', 99);
  return JSON.parse((await (await w.db()).prepare('SELECT v FROM world_days ORDER BY day DESC').first()).v);
};

test('each bundle is one module of what belongs there, and nothing real is written in it', () => {
  const ids = idsIn(SERVER);
  assert.ok(ids.length >= 1, 'the live database is known by its id');
  for (const p of PARTS) assert.deepEqual(wrongIn(p, bundles[p], [...ids, ...Object.values(o.keys), GATE]), [], p);
  // and the look sees what is wrong
  const api = bundles.api;
  for (const [what, b, re] of [
    ['an id', { ...api, text: `${api.text}\n// ${ids[0]}` }, /an id or a key/],
    ['a module from elsewhere', { ...api, inputs: [...api.inputs, 'admin/src/index.js'] }, /do not belong.*admin/],
    ['a module of a package', { ...api, inputs: [...api.inputs, 'node_modules/x/index.js'] }, /do not belong/],
    ['a second file', { ...api, files: [...api.files, 'more.wasm'] }, /not the one module/],
    ['another thing for the runtime', { ...api, exports: [...api.exports, 'More'] }, /gives the runtime/],
    ['a module of Node', { ...api, imports: ['cloudflare:workers', 'node:fs'] }, /asks for/],
    ['nothing', { ...api, text: '' }, /0 bytes/],
  ]) assert.match(wrongIn('api', b, ids).join('\n'), re, what);
});

test('each Worker gets what it needs: no address of its own, no log, the world\'s own database, names that are the world\'s', () => {
  const ids = idsIn(SERVER);
  const text = JSON.stringify(PARTS.map((p) => settingsOf(p, o)));
  for (const id of ids) assert.ok(!text.includes(id));
  for (const p of PARTS) {
    const m = settingsOf(p, o);
    assert.deepEqual(m.observability, { enabled: false });
    for (const b of m.bindings) {
      if (b.type === 'service') assert.match(b.service, /^wolf-world-(api|relay|match)$/);
      if (b.type === 'd1') assert.equal(b.id, ID);
      if (b.script_name) assert.equal(b.script_name, 'wolf-world-api');
    }
  }
  const of = (p, more) => Object.fromEntries(settingsOf(p, { ...o, ...more }).bindings.map((b) => [b.name, b.text ?? b.service ?? b.class_name ?? b.id]));
  assert.deepEqual([of('api').TEST_MODE, of('api').MAX_ACCOUNTS, of('api').API_LIMITS, of('api').MATCH_CF_URL], ['false', `${NEW_ACCOUNTS}`, `{"NEW_ACCOUNTS_PER_IP":${NEW_ACCOUNTS}}`, o.origin]);
  assert.ok(!('MATCH_NODE_URL' in of('api')) && !('MATCH' in of('api', { without: 'match' })) && of('api').MATCH === 'wolf-world-match');
  assert.deepEqual(Object.keys(of('front')).sort(), ['API', 'DAY', 'GATE', 'MATCH', 'RELAY']);
  // an update sends no key: it names each as one that has to be there already, and the rest is the same
  for (const p of PARTS) {
    const kept = settingsOf(p, { ...o, keys: null, gate: null }).bindings;
    assert.deepEqual(kept.filter((b) => b.type === 'inherit').map((b) => b.name), SECRETS[p], p);
    assert.deepEqual(kept.filter((b) => b.type !== 'inherit'), settingsOf(p, o).bindings.filter((b) => b.type !== 'secret_text'), p);
  }
});

test('the game\'s settings are read as a machine\'s world reads them, and what is new in them is refused', () => {
  for (const f of ['wrangler.toml', 'relay/wrangler.toml']) {
    const { vars, crons, objects, compatibilityDate } = machineOf(join(SERVER, f));
    assert.deepEqual(wranglerOf(join(SERVER, f)), { vars, crons, objects, compatibilityDate, update: null });
  }
  const match = wranglerOf(join(SERVER, 'match/wrangler.toml'));
  assert.deepEqual([match.objects, match.update], [{ ROOM: 'MatchRoomObject', MM: 'MatchmakerObject' }, { mode: 'deferred', max_delay: 3600 }]);
  const file = join(dir, 'new.toml');
  for (const more of ['[[kv_namespaces]]\nbinding = "KV"', '[[services]]\nbinding = "PAY"', '[[d1_databases]]\nbinding = "MORE"', 'compatibility_flags = ["x"]', 'what is this']) {
    writeFileSync(file, `name = "wa-api"\ncompatibility_date = "2026-11-01"\n${more}\n`);
    assert.throws(() => wranglerOf(file), /is new|cannot read/, more);
  }
});

test('check.mjs plays its match on it, and the day knows what it cost', async (t) => {
  const w = await start(t, { WORLD_CRONS: '["* * * * *"]' });
  await (await w.db()).prepare("INSERT INTO ip_days (h, day, n) VALUES ('old', 1, 1)").run();
  // (a match in real time on a machine that is busy with other things: only its pace may be tried again)
  let said, r, went = 0;
  for (let i = 0; i < 3; i++) {
    said = [];
    const t0 = Date.now();
    r = await check(addressOf(w.url), { say: (l) => said.push(l), seconds: 12 });
    went = (Date.now() - t0) / 1000;
    if (r.ok || r.failed.join() !== 'inputs sent, snapshots received') break;
  }
  assert.ok(r.ok, said.join('\n'));
  // (there is no TLS here; and where a match's result is stored, a machine's own program says, here the database)
  assert.deepEqual(r.left, ['HTTP/2 and the certificate', 'the result is stored']);
  await until('the result is stored', async () => (await (await w.db()).prepare('SELECT COUNT(*) AS n FROM match_results').first()).n > 0, 30000);
  // (a room stays open for a while after its result, and the front tells what it counted a while after it came)
  await until('all of it is counted', async () => {
    const x = await dayOf(w);
    return x.under === 0 && x.n.requests + x.turned >= 40;
  }, 60000);
  const d = await dayOf(w);
  t.diagnostic(`${JSON.stringify(d.n)} and ${d.turned} turned away in ${went.toFixed(0)} s, ${d.matches} match(es)`);
  assert.ok(d.matches >= 1 && d.under === 0, 'the match is counted, and it is over');
  // (what the phones sent while they played, and a little before and after it: how much that is, the machine's pace says)
  assert.ok(r.sent > 0 && d.n.messages >= r.sent && d.n.messages < 2 * 60 * 80 * d.matches, `${d.n.messages} messages, ${r.sent} of them in the 12 s`);
  assert.ok(d.n.ms > 12000 && d.n.ms < 1000 * 200 * d.matches, `${d.n.ms} ms awake`);
  // (the check knocks at every wrong way as well: those are a sum of their own)
  assert.ok(d.n.requests >= 10 && d.turned >= 10 && d.n.shelfWritten >= 5 && d.n.dbRead > 0 && d.n.dbWritten >= 2, JSON.stringify(d.n));
  assert.deepEqual([d.open, d.over], [true, false]);
  assert.deepEqual([...new Set(w.outside)], ['GET https://www.cloudflare.com/cdn-cgi/trace'], 'the matchmaker looks where it stands; no Worker called anything else outside');
  // the clock: wa-api's sweep ran without any cron trigger
  await until('the sweep', async () => (await (await w.db()).prepare("SELECT COUNT(*) AS n FROM ip_days WHERE h = 'old'").first()).n === 0);
  assert.deepEqual(w.said.filter((l) => /^(error|warn)/.test(l)), []);
});

test('a room\'s address without its pass reaches no object: the answer is that of a room that is not there', async (t) => {
  const w = await start(t);
  const { hostname, port, host } = new URL(w.origin);
  // (who has a seat gets the room's pass with its address)
  const { seats: [seat] } = await seatsOf(...await Promise.all(['A', 'B'].map(async (name) => {
    const a = new Account(w.url, name);
    assert.equal((await a.hello()).ok, true);
    return a;
  })));
  assert.match(seat.url, new RegExp(`^ws://${host}/v1/match/${seat.room}_[A-Za-z0-9_-]{22}$`));
  await until('that match is over', async () => (await dayOf(w)).under === 0);
  // (and everything has told what it counted until now: in three seconds the day hears nobody but this test)
  let before = (await dayOf(w)).n;
  await until('nobody tells the day anything more', async () => {
    const last = before.objects;
    await sleep(3000);
    before = (await dayOf(w)).n;
    return before.objects - last === 1;
  });
  // (a name out of the air, one with a pass that is none, and a real one without its own)
  for (const name of ['nobody', `${'a'.repeat(24)}_${'b'.repeat(22)}`, seat.room]) {
    const line = net.connect(Number(port), hostname);
    t.after(() => line.destroy());
    let got = Buffer.alloc(0);
    line.on('error', () => {}).on('data', (d) => (got = Buffer.concat([got, d])));
    line.write([`GET /v1/match/${name} HTTP/1.1`, `Host: ${host}`, 'Connection: Upgrade', 'Upgrade: websocket', 'Sec-WebSocket-Version: 13', `Sec-WebSocket-Key: ${randomBytes(16).toString('base64')}`, '', ''].join('\r\n'));
    const after = () => got.subarray(got.indexOf('\r\n\r\n') + 4);
    await until('the goodbye', () => got.includes('\r\n\r\n') && after().length >= 8, 20000);
    assert.match(String(got), /^HTTP\/1\.1 101 /, name);
    assert.deepEqual([...after()], [0x82, 2, ...encodeServer({ type: S.KICK, reason: KICK.ROOM_CLOSED }), 0x88, 2, ...[4000 + KICK.ROOM_CLOSED].flatMap((c) => [c >> 8, c & 255])], name);
    // (and nothing that comes after it is taken either)
    line.write(Buffer.concat(Array(2000).fill(Buffer.from([0x81, 0x81, 0, 0, 0, 0, 0x78]))));
  }
  await sleep(4000);                       // (an object tells the day a second after the first of it)
  const { n } = await dayOf(w);
  assert.deepEqual([n.messages - before.messages, n.objects - before.objects <= 3], [0, true], JSON.stringify(n));
});

test('wa-api counts new accounts by the address the edge saw, whatever the caller wrote about himself', async (t) => {
  const w = await start(t);
  const own = globalThis.fetch;
  t.after(() => (globalThis.fetch = own));
  const from = async (ip, lie) => {
    const lies = Object.fromEntries(['cf-connecting-ip', 'x-world-ip', 'x-forwarded-for', 'x-real-ip', 'forwarded'].map((k) => [k, lie]));
    globalThis.fetch = (url, o) => own(url, { ...o, headers: { ...o.headers, ...lies, 'x-caller': ip } });
    assert.equal((await new Account(w.url, 'A').hello()).fresh, true);
  };
  const counts = async () => (await (await w.db()).prepare('SELECT n FROM ip_days ORDER BY n').all()).results.map((r) => r.n);
  await from('203.0.113.7', '198.51.100.1');
  await from('203.0.113.7', '198.51.100.2');
  assert.deepEqual(await counts(), [2]);
  await from('203.0.113.8', '198.51.100.2');
  assert.deepEqual(await counts(), [1, 2]);
  // (Cloudflare may write another address there between two Workers: what counts is the one the front saw)
  const api = await w.mf.getWorker(nameOf('api'));
  globalThis.fetch = (url, o) => api.fetch(url.replace(`/${GATE}`, ''), { ...o, headers: { ...o.headers, 'x-world-ip': '203.0.113.7', 'cf-connecting-ip': '2001:db8::1' } });
  assert.equal((await new Account(w.url, 'A').hello()).fresh, true);
  assert.deepEqual(await counts(), [1, 3]);
});

test('a used up day closes the world: nobody waits for a match any more, and the sockets that are open are closed', async (t) => {
  const w = await start(t);
  const two = ['A', 'B'].map((name) => new Account(w.url, name));
  for (const a of two) assert.equal((await a.hello()).status, 200);
  const line = new RelayLine(`${w.url.replace('http', 'ws')}/mqtt`, two[0], two[0].relayPass());
  assert.ok(await line.next(2), 'the relay takes the sign-in');
  await until('its message is counted', async () => (await dayOf(w)).n.messages === 1);
  let how = null;
  line.ws.addEventListener('close', (e) => (how = { code: e.code, reason: e.reason }));
  // nearly all of it: the lobby is open, and no match fits any more
  await w.day('add', { ...nothing(), objects: 40000 - Math.floor(usedOf(matchCost(2), 1).objects / 2) });
  const search = (a) => a.call('POST', '/v1/match/ticket', { q: 'search-1', mode: 1, proto: PROTO, numbers: NUMBERS_V });
  await until('the matchmaker says so', async () => {
    const got = await search(two[0]);
    return got.status === 503 && got.err === 'full';
  });
  assert.deepEqual((await two[1].call('POST', '/v1/match/ticket', { q: 'search-2', code: 'new', proto: PROTO, numbers: NUMBERS_V })).err, 'full', 'no custom room either');
  // (who hears that began to search and goes without a seat: the matchmaker tells wa-api both beside its answer)
  const n = await (await w.db()).prepare('SELECT host, mode, SUM(begun) AS begun, SUM(seated) AS seated, SUM(gone) AS gone FROM search_slots GROUP BY host, mode').all();
  assert.equal(n.results.length, 1, 'the searches are counted, and a room with a code is none');
  assert.ok(n.results[0].begun > 0);
  assert.deepEqual(n.results[0], { host: 'cf', mode: 1, begun: n.results[0].begun, seated: 0, gone: n.results[0].begun });
  assert.equal((await two[0].call('GET', '/v1/lobby')).status, 200, 'and everything else goes on');
  // all of it
  await w.day('add', { ...nothing(), objects: 40000 });
  await until('the relay\'s socket is closed', () => {
    if (how === null) line.ws.send(Uint8Array.from([0xc0, 0]));
    return how;
  });
  assert.deepEqual(how, { code: 1013, reason: 'closed until 00:00 UTC' });
  const r = await until('the front is closed', async () => {
    const x = await fetch(`${w.url}/v1/status`);
    return x.status === 503 ? x : x.arrayBuffer().then(() => null);
  }, 150000);
  assert.match(await r.text(), /error code: 1027/);
  assert.equal((await fetch(`${w.origin}/v1/status`)).status, 404);
});
