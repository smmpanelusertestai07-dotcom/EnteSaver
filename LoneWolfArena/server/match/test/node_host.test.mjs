// The Node host (src/node/: server.js, store.js, main.js) over real sockets on this machine: the
// same answers as the Cloudflare Worker, wa-api's signed asks making rooms here, a whole match
// from the tickets to the signed report, the address limits, a stop and a new process going on
// from the SQLite file (or VOID with a save too old), the outbox trying again, and the one
// command started and stopped.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { createServer } from 'node:http';
import { connect } from 'node:net';
import { tmpdir } from 'node:os';
import { join as pathJoin } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { clock } from '../src/node/desk.js';
import { NODE, NodeHost, AddressLimits, addressKey, addressOf, configOf, startNodeHost } from '../src/node/server.js';
import { NodeStore } from '../src/node/store.js';
import { ROOM_DEFAULTS } from '../src/core/limits.js';
import { C as CT, KICK, MODE, PHASE, PROTO, S, decodeServer, encodeClient } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { PERSIST } from '../src/core/room.js';
import { MM } from '../src/core/matchmaker.js';
import { OUTBOX, REPORT_PATH } from '../src/host/report.js';
import { checkSigned, signHeaders } from '../src/host/sign.js';
import { signTicket } from '../src/host/ticket.js';

const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const SERVER_KEY = 'test-only-server-key-0123456789abcdef';
const MATCH_DIR = fileURLToPath(new URL('..', import.meta.url));
const dir = mkdtempSync(pathJoin(tmpdir(), 'wa-match-node-'));
after(() => rmSync(dir, { recursive: true, force: true }));
let files = 0;
const dbFile = () => pathJoin(dir, `match-${++files}.db`);

const acc = (i) => i.toString(16).padStart(32, '0');
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function until(cond, what, ms = 90000) {          // (a busy machine is slow)
  const end = Date.now() + ms;
  while (!cond() && Date.now() < end) await sleep(5);
  assert.ok(cond(), what);
}

/** A 1 v 1 room's config as the matchmaker makes it (accounts 1 and 2). */
const config = (id) => ({
  id, mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, numbers: NUMBERS_V, rules: null,
  players: [{ slot: 0, team: 0, account: acc(1) }, { slot: 1, team: 1, account: acc(2) }],
});

const ticket = (room, slot, o = {}) => signTicket(TICKET_KEY, {
  room, account: acc(slot + 1), slot, team: slot, mode: MODE.SOLO, name: `P${slot}`, outfit: 'night', ...o,
}, Date.now());

/** wa-api as the host sees it: a local server that checks the signature and answers status(report). */
async function fakeApi(status = () => 200) {
  const got = [];
  const server = createServer(async (req, res) => {
    const parts = [];
    for await (const c of req) parts.push(c);
    const body = new Uint8Array(Buffer.concat(parts));
    const signed = await checkSigned(SERVER_KEY, req.headers, req.method, req.url, body, Date.now());
    const r = { path: req.url, signed, report: JSON.parse(Buffer.from(body).toString()) };
    got.push(r);
    res.writeHead(status(r), { 'content-type': 'application/json' });
    res.end('{"ok":true}');
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return { got, url: `http://127.0.0.1:${server.address().port}`, close: () => new Promise((r) => server.close(r)) };
}

/** A host on a port of this machine (its store in a file, or in memory); clocks: its own ones ({now, steady}). */
async function startHost({ file = ':memory:', post = null, limits = NODE, now, clocks = {} } = {}) {
  const logged = [];
  const log = (line) => logged.push(line);
  const store = new NodeStore({ file, post, key: SERVER_KEY, log, now });
  const host = new NodeHost({ ticketKey: TICKET_KEY, serverKey: SERVER_KEY, store, log, limits, ...clocks });
  host.restore();
  const { port } = await host.listen(0, '127.0.0.1');
  return { host, store, port, logged, url: `http://127.0.0.1:${port}`, ws: (room) => `ws://127.0.0.1:${port}/v1/match/${room}` };
}

/** A phone over a real WebSocket (Node's own client): what it got, decoded; its close code. */
class Phone {
  constructor(url) {
    this.got = [];
    this.code = null;
    this.ws = new WebSocket(url);
    this.ws.binaryType = 'arraybuffer';
    this.opened = new Promise((ok, no) => {
      this.ws.onopen = ok;
      this.ws.onerror = no;
    });
    this.opened.catch(() => {});
    this.ws.onmessage = (e) => this.got.push(decodeServer(new Uint8Array(e.data)));
    this.closed = new Promise((ok) => {
      this.ws.onclose = (e) => ok((this.code = e.code));
    });
  }

  send(msg) {
    this.ws.send(encodeClient(msg));
  }

  hello(t) {
    this.send({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: t });
  }

  last(type) {
    return this.got.filter((m) => m.type === type).at(-1);
  }

  async welcome() {
    await until(() => this.last(S.WELCOME) || this.last(S.KICK), 'an answer to its HELLO');
    return this.last(S.WELCOME);
  }
}

/** Two phones in a room, welcomed (tickets made now unless given). */
async function joinBoth(h, room, tickets = null) {
  const t = tickets ?? [await ticket(room, 0), await ticket(room, 1)];
  const phones = [new Phone(h.ws(room)), new Phone(h.ws(room))];
  await Promise.all(phones.map((p) => p.opened));
  phones.forEach((p, i) => p.hello(t[i]));
  for (const p of phones) assert.ok(await p.welcome(), 'welcomed');
  return { phones, tickets: t };
}

/** An HTTP request with raw bytes on its own connection: the status code of the answer. */
function rawStatus(port, text) {
  return new Promise((resolve, reject) => {
    const s = connect(port, '127.0.0.1', () => s.write(text));
    let got = '';
    s.on('data', (d) => {
      got += d.toString('latin1');
      const m = /^HTTP\/1\.1 (\d{3})/.exec(got);
      if (m) {
        resolve(Number(m[1]));
        s.destroy();
      }
    });
    s.on('error', reject);
  });
}

const upgradeReq = (path, extra = '') =>
  `GET ${path} HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n${extra}\r\n`;

async function signedPost(url, value, { key = SERVER_KEY, at = Date.now(), raw = null, path = '/v1/mm' } = {}) {
  const body = raw ?? new TextEncoder().encode(JSON.stringify(value));
  const h = await signHeaders(key, 'POST', path, body, at);
  const res = await fetch(url + path, { method: 'POST', headers: { ...h, 'content-type': 'application/json' }, body });
  return { status: res.status, body: await res.json().catch(() => null) };
}

const askBody = (i, extra = {}) => ({ account: acc(i), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });

test('HTTP: the Worker\'s answers (404, 405, 426); a socket for a room this host does not have gets KICK ROOM_CLOSED', async () => {
  const h = await startHost();
  try {
    const st = async (path, init) => (await fetch(h.url + path, init)).status;
    assert.equal(await st('/v1/match/room-1'), 426);
    assert.equal(await st('/v1/match/room-1', { method: 'POST' }), 405);
    assert.equal(await st('/v1/match/room-1?x=1'), 426);
    assert.equal(await st('/'), 404);
    assert.equal(await st('/v1/match/a.b'), 404);
    assert.equal(await st('/v1/match/a/b'), 404);
    assert.equal(await st(`/v1/match/${'x'.repeat(65)}`), 404);
    assert.equal(await rawStatus(h.port, upgradeReq('/v1/nope')), 404);
    assert.equal(await rawStatus(h.port, upgradeReq('/v1/match/r', 'Sec-WebSocket-Version: 8\r\n').replace('Sec-WebSocket-Version: 13\r\n', '')), 426);
    const p = new Phone(h.ws('nobody-made-it'));
    await p.opened;
    assert.equal(await p.closed, 4000 + KICK.ROOM_CLOSED);
    assert.deepEqual(p.got, [{ type: S.KICK, reason: KICK.ROOM_CLOSED }]);
    await until(() => h.host.sockets.size === 0 && h.host.addresses.open === 0, 'its socket counted out');
  } finally {
    await h.host.stop();
  }
});

test('a whole match: wa-api\'s signed asks make the room here; tickets checked; the result reported to wa-api, signed, and the save gone', async () => {
  const api = await fakeApi();
  const logged = [];
  const host = await startNodeHost({ ...configOf({ PORT: '0', MATCH_DB: ':memory:', MATCH_API_URL: `${api.url}/`, MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY }) }, (l) => logged.push(l));
  try {
    const { port } = host.server.address();
    const url = `http://127.0.0.1:${port}`;
    assert.deepEqual(logged, [`wa-match: listening on 127.0.0.1 port ${port}; 0 rooms restored; DUEL_GUN=pick`]);
    assert.deepEqual((await signedPost(url, askBody(1))).body, { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: 1 });
    const b = (await signedPost(url, askBody(2))).body;
    const a = (await signedPost(url, askBody(1))).body;
    assert.match(a.room, /^q-[0-9a-f]{24}$/);
    assert.deepEqual([a.room, a.slot, b.slot], [b.room, 0, 1]);
    const made = host.rooms.get(a.room);
    assert.ok(made, 'made here before the answer');
    assert.equal(host.make(config(a.room)), true, 'made again (a paid room\'s next ask): it keeps its first');
    assert.equal(host.rooms.get(a.room), made);
    assert.deepEqual([made.host.seed.length, [...made.match.rng.s]], [4, [...made.host.seed]], 'its random numbers start from the four words this host drew for it');
    assert.equal(host.make({ id: 'r-bad' }), false, 'a config no room can be made of');
    assert.deepEqual([host.rooms.has('r-bad'), host.timers.has('r-bad')], [false, false]);
    assert.match(logged.at(-1), /^wa-match: a room could not be made: TypeError/);
    assert.deepEqual([host.server.headersTimeout, host.server.requestTimeout], [NODE.HEADERS_MS, NODE.REQUEST_MS]);
    const h = { ws: (room) => `ws://127.0.0.1:${port}/v1/match/${room}` };
    const { phones: [pa, pb] } = await joinBoth(h, a.room);
    assert.deepEqual([pa.last(S.WELCOME).you, pb.last(S.WELCOME).you], [0, 1]);
    pa.send({ type: CT.READY, ready: 1 });
    pb.send({ type: CT.READY, ready: 1 });
    await until(() => pa.last(S.ROUND)?.phase === PHASE.PREP, 'the round began');
    pb.send({ type: CT.LEAVE });
    await until(() => pa.last(S.RESULT), 'a wins');
    assert.deepEqual([pa.last(S.RESULT).winner, pa.last(S.RESULT).reason], [0, 1]);
    assert.equal(await pb.closed, 4000 + KICK.LEFT);
    await until(() => api.got.length === 1 && host.store.outbox.size === 0 && !host.store.outbox.sending, 'reported');
    const r = api.got[0];
    assert.deepEqual([r.path, r.signed, r.report.id, r.report.host, r.report.kind], [REPORT_PATH, true, `${a.room}:r`, 'node', 'result']);
    assert.deepEqual([r.report.row.room, r.report.row.winner, r.report.row.reason], [a.room, 0, 1]);
    assert.deepEqual(r.report.row.players.map((p) => [p.account, p.left]), [[acc(1), false], [acc(2), true]]);
    assert.deepEqual(host.store.db.prepare('SELECT id FROM rooms UNION ALL SELECT id FROM outbox').all(), [], 'nothing kept');
  } finally {
    await host.stop();
    await api.close();
  }
});

test('POST /v1/mm: signed with this host\'s key only, at most 16 KB, JSON only', async () => {
  const h = await startHost();
  try {
    assert.equal((await signedPost(h.url, askBody(1), { key: 'another-key-0123456789abcdefghijkl' })).status, 401);
    assert.equal((await signedPost(h.url, askBody(1), { at: Date.now() - 61000 })).status, 401, 'too old');
    assert.equal((await fetch(`${h.url}/v1/mm`, { method: 'POST', body: '{}' })).status, 401);
    assert.equal((await fetch(`${h.url}/v1/mm`)).status, 405);
    assert.deepEqual(await signedPost(h.url, null, { raw: new TextEncoder().encode('{"a":') }), { status: 400, body: { ok: false, err: 'bad' } });
    assert.equal((await signedPost(h.url, null, { raw: new Uint8Array([0xff, 0xfe]) })).status, 400, 'not UTF-8');
    assert.deepEqual(await signedPost(h.url, { account: 'nope' }), { status: 400, body: { ok: false, err: 'bad' } });
    assert.deepEqual(await signedPost(h.url, { pad: 'x'.repeat(16384) }), { status: 413, body: { ok: false, err: 'big' } });
    const chunked = await new Promise((resolve) => {
      const s = connect(h.port, '127.0.0.1', () => {
        s.write('POST /v1/mm HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n');
        for (let i = 0; i < 20; i++) s.write(`400\r\n${'x'.repeat(1024)}\r\n`);
      });
      let got = '';
      s.on('data', (d) => {
        got += d;
        if (got.includes('\r\n\r\n')) resolve(Number(got.slice(9, 12)));
      });
      s.on('error', () => {});
    });
    assert.equal(chunked, 413, 'a body with no length that goes on past the cap');
    assert.equal(await rawStatus(h.port, 'POST /v1/mm HTTP/1.1\r\nHost: x\r\nContent-Length: 16385\r\n\r\n{}'), 413, 'a length past the cap: at once');
    assert.equal(h.host.rooms.size, 0);
  } finally {
    await h.host.stop();
  }
});

test('address limits: sockets at once and new ones a second per address (IPv6 by its /64), all together; a proxy\'s X-Forwarded-For', async () => {
  let t = 0;
  const L = new AddressLimits({ ...NODE, PER_ADDRESS: 2, RATE: 1, BURST: 3, SOCKETS: 4 }, () => t);
  assert.deepEqual([L.take('a'), L.take('a'), L.take('a')], [null, null, 429], 'two at once');
  L.release('a');
  assert.deepEqual([L.take('a'), L.take('a')], [null, 429], 'three new ones, then one a second');
  L.release('a');
  t += 999;
  assert.equal(L.take('a'), 429);
  t += 1;
  assert.equal(L.take('a'), null);
  assert.deepEqual([L.take('b'), L.take('c'), L.take('d')], [null, null, 503], 'four on the host');
  L.release('b');
  L.release('c');
  L.sweep();
  assert.deepEqual([...L.by.keys()], ['a', 'b', 'c'], 'nothing open but buckets not full: kept (no fresh burst)');
  t += 1000;
  L.sweep();
  assert.deepEqual([...L.by.keys()], ['a'], 'b and c forgotten once their buckets are full; a has sockets open');
  t += 5000;
  L.release('a');
  L.release('a');
  L.sweep();
  assert.deepEqual([L.by.size, L.open], [0, 0]);

  assert.equal(addressKey('203.0.113.9'), '203.0.113.9');
  assert.equal(addressKey('::ffff:203.0.113.9'), '203.0.113.9');
  assert.equal(addressKey('2001:0DB8:0001:0002:0003:0004:0005:0006'), '2001:db8:1:2::/64');
  assert.equal(addressKey('2001:db8:1:2:aaaa::1'), '2001:db8:1:2::/64');
  assert.equal(addressKey('2001:db8::1'), '2001:db8:0:0::/64');
  assert.equal(addressKey('2001:db8:1:2:3:4::'), '2001:db8:1:2::/64');
  const req = (peer, xff) => ({ socket: { remoteAddress: peer }, headers: xff === undefined ? {} : { 'x-forwarded-for': xff } });
  assert.equal(addressOf(req('127.0.0.1', '198.51.100.7, 203.0.113.9')), '203.0.113.9', 'the proxy\'s own entry: the last');
  assert.equal(addressOf(req('::ffff:127.0.0.1', '203.0.113.9')), '203.0.113.9');
  assert.equal(addressOf(req('10.1.2.3', '2001:db8::5')), '2001:db8:0:0::/64');
  assert.equal(addressOf(req('172.20.0.2', '203.0.113.9')), '203.0.113.9');
  assert.equal(addressOf(req('192.168.1.1', '203.0.113.9')), '203.0.113.9');
  assert.equal(addressOf(req('::1', '203.0.113.9')), '203.0.113.9');
  assert.equal(addressOf(req('198.51.100.1', '203.0.113.9')), '198.51.100.1', 'not a proxy: its own address');
  assert.equal(addressOf(req('172.32.0.1', '203.0.113.9')), '172.32.0.1');
  assert.equal(addressOf(req('127.0.0.1', 'junk')), '127.0.0.1');
  assert.equal(addressOf(req('127.0.0.1')), '127.0.0.1');

  const h = await startHost({ limits: { ...NODE, PER_ADDRESS: 1 } });
  try {
    h.host.make(config('x'));
    const one = new Phone(h.ws('x'));
    await one.opened;
    assert.equal(await rawStatus(h.port, upgradeReq('/v1/match/x')), 429);
    assert.equal(await rawStatus(h.port, upgradeReq('/v1/match/x', 'X-Forwarded-For: 203.0.113.9\r\n')), 101, 'another address behind the proxy');
    one.ws.close();
    await one.closed;
    await until(() => h.host.addresses.open === 0, 'both counted out');
    assert.equal(await rawStatus(h.port, upgradeReq('/v1/match/x')), 101, 'its place free again');
  } finally {
    await h.host.stop();
  }
});

test('the machine\'s clock is set back or on: who comes back is let in as ever, and who waits for a match waits no longer and no shorter', async () => {
  for (const by of [-60_000, -5000, 3_600_000]) {
    let wall = Date.now(), t = 5000;
    const h = await startHost({ limits: { ...NODE, RATE: 1, BURST: 3 }, clocks: { now: () => wall, steady: () => t } });
    const knock = () => rawStatus(h.port, upgradeReq('/v1/match/x'));
    /** So many seconds go by, on both. */
    const go = (s) => {
      for (let i = 0; i < s; i++) {
        wall += 1000;
        t += 1000;
        h.host.mm.running();                             // (as its timer does every second)
      }
    };
    try {
      h.host.make(config('x'));
      assert.deepEqual([await knock(), await knock()], [101, 101]);
      assert.equal((await h.host.mm.ask(askBody(1))).wait, true);
      go(1);
      wall += by;
      assert.deepEqual([await knock(), await knock(), await knock()], [101, 101, 429], `${by} ms: the same three at once, and one a second`);
      go(1);
      assert.equal(await knock(), 101, `${by} ms`);
      // the first one is still looked for: he asks every second or so, and one who comes now plays him
      assert.deepEqual((await h.host.mm.ask(askBody(1))).waiting, 1);
      // he gives up without a word, and nobody is sent to play against him later
      go(MM.STALE_MS / 1000 + 1);
      assert.deepEqual([(await h.host.mm.ask(askBody(2))).waiting, h.host.rooms.size], [1, 1], `${by} ms: alone, no room made`);
    } finally {
      await h.host.stop();
    }
  }
  // a host that is told of no clock, as main.js makes it, times them by the machine's own that nobody sets
  const { host } = await startHost();
  try {
    assert.equal(host.addresses.now, clock);
  } finally {
    await host.stop();
  }
});

test('stop: every room saved now and its phones told 1012; a new process on the file goes on; the phones come back with their tickets', async () => {
  const file = dbFile();
  const api = await fakeApi();
  const post = (path, headers, body) => fetch(api.url + path, { method: 'POST', headers, body });
  const h1 = await startHost({ file, post });
  h1.host.make(config('r-stop'));
  const { phones, tickets } = await joinBoth(h1, 'r-stop');
  const D = phones.map((p) => p.last(S.WELCOME).tick + 1 - p.last(S.WELCOME).nextSeq);
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  await until(() => phones[0].last(S.ROUND)?.phase === PHASE.PREP, 'the round began');
  await sleep(100);
  const tick = h1.host.rooms.get('r-stop').tick;
  const before = Date.now();
  await h1.host.stop();
  assert.deepEqual(await Promise.all(phones.map((p) => p.closed)), [1012, 1012]);
  const db = new DatabaseSync(file);
  const saved = JSON.parse(db.prepare('SELECT state FROM rooms WHERE id = ?').get('r-stop').state);
  db.close();
  assert.ok(saved.savedAt >= before && saved.tick >= tick, 'saved as it stopped');
  assert.equal(h1.host.make(config('r-late')), false, 'no room made while stopping');

  const h2 = await startHost({ file, post });
  try {
    const room = h2.host.rooms.get('r-stop');
    assert.ok(room, 'made again');
    assert.deepEqual([room.match.phase, room.match.round, room.tick], [PHASE.PREP, 1, saved.tick]);
    assert.ok(room.slots.every((p) => p.joined && p.conn === null && p.awaySince >= 0), 'its players away');
    const back = await joinBoth(h2, 'r-stop', tickets);
    assert.deepEqual(back.phones.map((p) => p.last(S.WELCOME).tick + 1 - p.last(S.WELCOME).nextSeq), D, 'the same D');
    back.phones[1].send({ type: CT.LEAVE });
    await until(() => api.got.length === 1, 'the result reported');
    assert.deepEqual([api.got[0].report.id, api.got[0].report.row.reason, api.got[0].report.row.winner], ['r-stop:r', 1, 0]);
  } finally {
    await h2.host.stop();
    await api.close();
  }
});

test('a save too old at the start: VOID at once, reported; a late phone gets KICK RESTARTED; the save goes once the room closes', async () => {
  const file = dbFile();
  const h1 = await startHost({ file });
  h1.host.make(config('r-old'));
  await h1.host.stop();
  const db = new DatabaseSync(file);
  const s = JSON.parse(db.prepare('SELECT state FROM rooms WHERE id = ?').get('r-old').state);
  s.savedAt -= PERSIST.RESUME_MS + 1000;
  db.prepare('UPDATE rooms SET state = ? WHERE id = ?').run(JSON.stringify(s), 'r-old');
  db.prepare('INSERT INTO rooms VALUES (?, ?)').run('r-junk', '{not json');
  db.prepare('INSERT INTO rooms VALUES (?, ?)').run('r-none', JSON.stringify({ config: null }));
  db.close();
  const got = [];
  const post = async (path, headers, body) => (got.push(JSON.parse(Buffer.from(body).toString())), new Response('{}'));
  const h2 = await startHost({ file, post, limits: { ...NODE, LINGER_MS: 30 } });
  try {
    assert.deepEqual([...h2.host.rooms.keys()], ['r-old']);
    assert.ok(h2.logged.some((l) => l.includes('r-junk')), 'an unreadable save logged and dropped');
    assert.equal(h2.host.rooms.get('r-old').match.phase, PHASE.VOID);
    await until(() => got.length === 1, 'reported');
    assert.deepEqual([got[0].id, got[0].row.reason], ['r-old:r', 2]);
    const late = new Phone(h2.ws('r-old'));
    await late.opened;
    late.hello(await ticket('r-old', 0));
    assert.equal(await late.closed, 4000 + KICK.RESTARTED);
    assert.deepEqual(h2.store.db.prepare('SELECT id FROM rooms').all(), [], 'the result took the save; the others dropped');
    h2.host.rooms.get('r-old')._close();
    await until(() => !h2.host.rooms.has('r-old'), 'forgotten after LINGER_MS');
    const later = new Phone(h2.ws('r-old'));
    assert.equal(await later.closed, 4000 + KICK.ROOM_CLOSED);
  } finally {
    await h2.host.stop();
  }
});

test('a result the file could not keep: logged and sent from memory; the save goes once the room closes', async () => {
  const got = [];
  const post = async (path, headers, body) => (got.push(JSON.parse(Buffer.from(body).toString()).id), new Response('{}'));
  const h = await startHost({ file: dbFile(), post });
  try {
    h.host.make(config('r-disk'));
    const { phones } = await joinBoth(h, 'r-disk');
    const real = h.store.sql.delRoom;
    h.store.sql.delRoom = { run: () => { h.store.sql.delRoom = real; throw new Error('disk full'); } };
    phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
    phones[1].send({ type: CT.LEAVE });
    await until(() => got.length === 1, 'sent from memory');
    assert.deepEqual(got, ['r-disk:r']);
    assert.ok(h.logged.some((l) => l === 'wa-match: the result is not kept: Error: disk full'));
    const rows = () => h.store.db.prepare('SELECT id FROM rooms UNION ALL SELECT id FROM outbox').all().map((r) => r.id);
    assert.deepEqual(rows(), ['r-disk'], 'its save still there');
    assert.equal(h.store.db.isTransaction, false, 'rolled back');
    h.host.rooms.get('r-disk')._close();
    assert.deepEqual(rows(), [], 'gone with the room');
  } finally {
    await h.host.stop();
  }
});

test('a socket that asks while the host stops: 503', async () => {
  const h = await startHost();
  await h.host.stop();
  let wrote = '';
  const socket = Object.assign(new (await import('node:events')).EventEmitter(), {
    end: (text) => (wrote += text), destroy: () => {}, write: (text) => (wrote += text),
  });
  h.host._upgrade({ url: '/v1/match/r', method: 'GET', headers: {}, socket: { remoteAddress: '127.0.0.1' } }, socket, Buffer.alloc(0));
  assert.match(wrote, /^HTTP\/1\.1 503 Service Unavailable\r\n/);
});

test('the outbox: a report wa-api did not take waits in the file and goes on its timer; a new process sends it', async (t) => {
  const file = dbFile();
  let answer = 503;
  const got = [];
  const post = async (path, headers, body) => {
    got.push(JSON.parse(Buffer.from(body).toString()).id);
    return new Response('{}', { status: answer });
  };
  // (the clock and the timers are the test's: the waits below are setImmediate's)
  const settle = async (cond, what) => {
    const end = performance.now() + 10_000;               // (by a clock that this test does not set)
    while (!cond() && performance.now() < end) await new Promise((r) => setImmediate(r));
    assert.ok(cond(), what);
  };
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
  const store = new NodeStore({ file, post, key: SERVER_KEY });
  store.room('r-out').tamper(acc(1), 'FLOOD', 'FLOOD 170 messages dropped in 10 s, room r-out', 0);
  await settle(() => got.length === 1 && !store.outbox.sending && store.timer, 'tried, and its next try set');
  const kept = (db) => db.prepare('SELECT id, entry FROM outbox').all().map((r) => [r.id, JSON.parse(r.entry).tries]);
  assert.deepEqual(kept(store.db), [['r-out:t:0', 1]]);
  let flushes = 0;
  const flush = store.outbox.flush.bind(store.outbox);
  store.outbox.flush = () => (flushes++, flush());
  for (let ms = 0; ms < OUTBOX.FIRST_MS - 1000; ms += 1000) {
    t.mock.timers.tick(1000);
    for (let i = 0; i < 20; i++) await new Promise((r) => setImmediate(r));
  }
  t.mock.timers.tick(999);
  for (let i = 0; i < 20; i++) await new Promise((r) => setImmediate(r));
  assert.deepEqual([got.length, flushes], [1, 0], 'nothing tried before 30 s');
  t.mock.timers.tick(1);
  await settle(() => got.length === 2 && !store.outbox.sending && store.timer, 'tried again after 30 s');
  assert.deepEqual(kept(store.db), [['r-out:t:0', 2]]);
  // closed while a try is on its way: nothing after it, no timer
  let release = null;
  store.outbox.post = () => new Promise((ok) => { release = () => ok(new Response('{}', { status: 503 })); });
  t.mock.timers.tick(2 * OUTBOX.FIRST_MS);
  await settle(() => release !== null, 'the third try on its way');
  store.close();
  release();
  await settle(() => !store.outbox.sending, 'its answer came');
  assert.equal(store.timer, null);
  store.outbox.post = post;
  answer = 200;
  t.mock.timers.tick(2 * OUTBOX.FIRST_MS);
  assert.equal(got.length, 2, 'a closed store sends nothing');
  const again = new NodeStore({ file, post, key: SERVER_KEY });
  assert.equal(again.outbox.size, 1, 'kept in the file');
  const host = new NodeHost({ ticketKey: TICKET_KEY, serverKey: SERVER_KEY, store: again, log: () => {} });
  host.restore();                                      // a new process: what it kept goes at once
  await settle(() => got.length === 3 && !again.outbox.sending, 'sent by the new process');
  assert.deepEqual([got, kept(again.db), again.timer], [['r-out:t:0', 'r-out:t:0', 'r-out:t:0'], [], null]);
  await host.stop();
});

test('the one command: node src/node/main.js listens, answers, and stops cleanly on SIGTERM; a bad setting stops it at once', async (t) => {
  assert.throws(() => configOf({ PORT: 'x' }), /PORT/);
  assert.throws(() => configOf({ PORT: '70000' }), /PORT/);
  assert.throws(() => configOf({ MATCH_API_URL: 'http://wa-api.example' }), /MATCH_API_URL/);
  assert.throws(() => configOf({ MATCH_API_URL: 'https://wa-api.example/v1' }), /MATCH_API_URL/);
  const c = configOf({ MATCH_API_URL: 'https://wa-api.example/', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY, MATCH_HOST: '0.0.0.0', PORT: '9000', MATCH_DB: 'x.db' });
  assert.deepEqual(c, { port: 9000, host: '0.0.0.0', db: 'x.db', api: 'https://wa-api.example', ticketKey: TICKET_KEY, serverKey: SERVER_KEY, warnings: [], roomLimits: ROOM_DEFAULTS });
  assert.deepEqual(configOf({ MATCH_TICKET_KEY: 'short' }).warnings.length, 3);
  assert.deepEqual([configOf({ MATCH_MAPS: '1,2' }).open, 'open' in configOf({}), 'open' in configOf({ MATCH_MAPS: '' })], [[1, 2], false, false]);
  assert.throws(() => configOf({ MATCH_MAPS: '1,77' }), /MATCH_MAPS/);
  // this host's own key; the shared one only without it (with a word in the log); the Cloudflare host's never
  const other = 'the-shared-key-0123456789abcdefghijkl';
  assert.equal(configOf({ MATCH_SERVER_KEY_NODE: SERVER_KEY, MATCH_SERVER_KEY: other }).serverKey, SERVER_KEY);
  const shared = configOf({ MATCH_API_URL: 'https://wa-api.example', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: other });
  assert.deepEqual([shared.serverKey, shared.warnings], [other, ['no MATCH_SERVER_KEY_NODE: the shared MATCH_SERVER_KEY signs (give this host its own key)']]);
  const cfOnly = configOf({ MATCH_API_URL: 'https://wa-api.example', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_CF: other });
  assert.deepEqual([cfOnly.serverKey, cfOnly.warnings], [undefined, ['no MATCH_SERVER_KEY_NODE (32 characters at least): no ask is taken and no report goes']]);
  assert.equal(configOf({}).api, null);
  assert.equal(configOf({ MATCH_API_URL: 'http://127.0.0.1:8787' }).api, 'http://127.0.0.1:8787');

  const file = dbFile();
  const run = (env) => {
    const p = spawn(process.execPath, ['--disable-warning=ExperimentalWarning', 'src/node/main.js'], {
      cwd: MATCH_DIR, env: { PATH: process.env.PATH, ...env }, stdio: ['ignore', 'ignore', 'pipe'],
    });
    p.err = '';
    p.stderr.on('data', (d) => (p.err += d));
    p.exited = new Promise((ok) => p.on('exit', (code) => ok(code)));
    t.after(() => p.kill('SIGKILL'));                    // (one left behind would hold this file open for ever)
    return p;
  };
  const p = run({ PORT: '0', MATCH_DB: file, MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY });
  await until(() => /listening on 127\.0\.0\.1 port \d+/.test(p.err), 'it listens');
  assert.match(p.err, /^wa-match: no MATCH_API_URL: the reports wait in the file until it is set\n/);
  const port = Number(/port (\d+)/.exec(p.err)[1]);
  assert.equal((await fetch(`http://127.0.0.1:${port}/v1/match/r`)).status, 426);
  p.kill('SIGTERM');
  assert.equal(await p.exited, 0);
  const db = new DatabaseSync(file);
  assert.deepEqual(db.prepare("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name").all().map((r) => r.name), ['outbox', 'rooms']);
  db.close();
  const bad = run({ PORT: 'nope' });
  assert.notEqual(await bad.exited, 0);
  assert.match(bad.err, /PORT: not a port number/);
});
