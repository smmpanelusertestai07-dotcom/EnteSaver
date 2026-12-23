// The Cloudflare host (src/cf/): the Worker's routing, the room's Durable Object around core/room.js
// and the matchmaker's around core/matchmaker.js, with stand-ins for the runtime (its ctx, the
// sockets, the base class, the objects' RPC), and wrangler.toml. Node
// cannot import the Worker's main module (it imports cloudflare:workers), so the entry checks read
// its source, as relay/test/entry.test.mjs does for the other Workers.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { handle, makeRoomObject, passAsked, PASS_RETRY, PASS_TTL, ROOM_ID, WATCH_MS } from '../src/cf/room_do.js';
import { MAX_ASK, makeMatchmakerObject, readCapped } from '../src/cf/mm_do.js';
import { MM } from '../src/core/matchmaker.js';
import { PROTO } from '../src/core/codec.js';
import { checkSigned, passedRoom, signHeaders } from '../src/host/sign.js';
import { OUTBOX, REPORT_PATH } from '../src/host/report.js';
import { encodeClient, C as CT, S, KICK, MODE, PHASE } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { signTicket } from '../src/host/ticket.js';
import { Base, FakeCtx, FakeSocket, FakeStorage } from './cf_fakes.mjs';

const MATCH = new URL('../', import.meta.url);
const SERVER = new URL('../../', import.meta.url);
const read = (url) => readFileSync(url, 'utf8');

const CONFIG = {
  id: 'r1', mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2,
  players: [{ slot: 0, team: 0, account: 'acct-0' }, { slot: 1, team: 1, account: 'acct-1' }],
};
const FAR = Math.floor(Date.now() / 1000) + 86400;
const TICKETS = {
  t0: { room: 'r1', account: 'acct-0', slot: 0, team: 0, mode: MODE.SOLO, expires: FAR, nonce: '0000000000000000', name: 'P0', outfit: 'night' },
  t1: { room: 'r1', account: 'acct-1', slot: 1, team: 1, mode: MODE.SOLO, expires: FAR, nonce: '0000000000000001', name: 'P1', outfit: 'day' },
};
const devAdmit = (ticket, room) => (room === 'r1' && TICKETS[ticket]) || { kick: KICK.BAD_TICKET };
/** A frame as the hibernation API hands it over: an ArrayBuffer (a string for a text frame). */
const frame = (msg) => encodeClient(msg).slice().buffer;
const hello = (ticket) => frame({ type: CT.HELLO, proto: 1, numbers: NUMBERS_V, ticket });

function tomlOf(dir) {
  return read(new URL(`${dir}wrangler.toml`, SERVER));
}

test('wrangler.toml: wa-match, its room class with SQLite storage, the game\'s D1 binding as wa-relay\'s', () => {
  const toml = tomlOf('match/');
  const relay = tomlOf('relay/');
  const one = (src, re) => (src.match(re) || [])[1];
  assert.equal(one(toml, /^name\s*=\s*"([^"]+)"/m), 'wa-match');
  assert.equal(one(toml, /^compatibility_date\s*=\s*"([^"]+)"/m), one(relay, /^compatibility_date\s*=\s*"([^"]+)"/m));
  for (const key of ['binding', 'database_name', 'database_id']) {
    const re = new RegExp(`^${key}\\s*=\\s*"([^"]+)"`, 'm');
    assert.equal(one(toml, re), one(relay, re), key);
  }
  assert.equal(one(toml, /^class_name\s*=\s*"([^"]+)"/m), 'MatchRoomObject');
  assert.equal(one(toml, /^name\s*=\s*"(ROOM)"/m), 'ROOM');
  assert.match(toml, /^\[\[migrations\]\]\s*\ntag\s*=\s*"v1"\s*\nnew_sqlite_classes\s*=\s*\["MatchRoomObject"\]/m);
  // the matchmaker: its own binding and a migration of its own after v1 (v1 is never changed)
  assert.match(toml, /^\[\[durable_objects\.bindings\]\]\s*\nname\s*=\s*"MM"\s*\nclass_name\s*=\s*"MatchmakerObject"/m);
  assert.match(toml, /^\[\[migrations\]\]\s*\ntag\s*=\s*"v2"\s*\nnew_sqlite_classes\s*=\s*\["MatchmakerObject"\]/m);
  // the reports to wa-api: its service binding (the Worker named in wa-api's own wrangler.toml)
  const api = one(tomlOf(''), /^name\s*=\s*"([^"]+)"/m);
  assert.match(toml, new RegExp(`^\\[\\[services\\]\\]\\s*\\nbinding\\s*=\\s*"API"\\s*\\nservice\\s*=\\s*"${api}"`, 'm'));
  const settings = toml.split('\n').filter((l) => !l.trim().startsWith('#')).join('\n');
  assert.doesNotMatch(settings, /secret|token|password|_key/i, 'no secret in the file');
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

test('wrangler.toml: no preview URLs; Workers Logs on, without invocation logs (no request URL, room pass, header or IP in them), no traces', () => {
  const keys = tomlKeys(tomlOf('match/'));
  assert.equal(keys.preview_urls, 'false');
  assert.equal(keys['observability.enabled'], 'true');
  assert.equal(keys['observability.logs.invocation_logs'], 'false');
  const more = Object.keys(keys).filter((k) => k.startsWith('observability.') && !['observability.enabled', 'observability.logs.invocation_logs'].includes(k));
  assert.deepEqual(more, [], 'nothing else turned on (traces, sampling, other destinations)');
  assert.equal(keys.name, '"wa-match"');
});

test('the main module exports only the handler and its Durable Object classes', () => {
  const toml = tomlOf('match/');
  const main = toml.match(/^main\s*=\s*"([^"]+)"/m)[1];
  const src = read(new URL(main, MATCH));
  const exports = src.split('\n').filter((l) => /^export\b/.test(l));
  assert.equal(exports.filter((l) => /^export default\b/.test(l)).length, 1, 'one default export');
  const named = exports.filter((l) => !/^export default\b/.test(l)).map((l) => (l.match(/^export class (\w+) extends\b/) || [])[1]);
  const classes = [...toml.matchAll(/^class_name\s*=\s*"([^"]+)"/gm)].map((m) => m[1]);
  assert.deepEqual(named.sort(), classes.sort());
});

test('the Worker: GET /v1/match/<room id>_<pass> with an upgrade goes to that room\'s object near India; no other name reaches or makes one', async () => {
  const calls = [];
  const named = [];
  const env = { // no DB: room_pass is not known, so the pass is asked for (as when on)
    MATCH_SERVER_KEY_CF: SERVER_KEY,
    ROOM: {
      idFromName: (name) => (named.push(name), { name }),
      get: (id, opts) => ({ fetch: async (req) => (calls.push({ id, opts, req }), 'the object\'s answer') }),
    },
  };
  const ws = { upgrade: 'websocket' };
  const req = (path, { method = 'GET', headers = ws } = {}) => new Request(`https://wa-match.example/${path}`, { method, headers });
  const good = await passedRoom(SERVER_KEY, 'Ab_9-x');
  assert.equal(await handle(req(`v1/match/${good}`), env), 'the object\'s answer');
  assert.deepEqual(calls.map((c) => [c.id, c.opts]), [[{ name: 'Ab_9-x' }, { locationHint: 'apac' }]]);
  const flipped = good.slice(0, -1) + (good.at(-1) === 'A' ? 'B' : 'A');
  for (const path of [
    '', 'v1/match/', 'v1/match/Ab_9-x', `v1/match/${flipped}`, `v1/match/x${good}`, `v1/match/${good}/b`,
    `v1/match/${await passedRoom('another-key-0123456789abcdefghijkl', 'Ab_9-x')}`,
    'v1/match/a/b', 'v1/match/a.b', 'v1/match/%41', `v1/match/${'a'.repeat(65)}`, 'v1/matches/a', 'mqtt',
  ]) {
    assert.equal((await handle(req(path), env)).status, 404, path);
  }
  assert.equal((await handle(req(`v1/match/${good}`, { method: 'POST' }), env)).status, 405);
  assert.equal((await handle(req(`v1/match/${good}`, { headers: {} }), env)).status, 426);
  // no key (or a short one): no room is reached at all; the host's own key wins over the shared one
  for (const keys of [{}, { MATCH_SERVER_KEY_CF: 'short' }, { MATCH_SERVER_KEY_CF: 'another-key-0123456789abcdefghijkl', MATCH_SERVER_KEY: SERVER_KEY }]) {
    assert.equal((await handle(req(`v1/match/${good}`), { ROOM: env.ROOM, ...keys })).status, 404, JSON.stringify(keys));
  }
  // until wa-api signs with a key per host: the shared key, as before
  assert.equal(await handle(req(`v1/match/${good}`), { ROOM: env.ROOM, MATCH_SERVER_KEY: SERVER_KEY }), 'the object\'s answer');
  assert.deepEqual(named, ['Ab_9-x', 'Ab_9-x'], 'only the good requests named an object');
  assert.ok(ROOM_ID.test('a'.repeat(64)) && !ROOM_ID.test(''));
});

// The game's database as wa-match reads it: the one read of room_pass, its row ({v}, or null for
// none) from row() (which may throw: a read that fails), each read counted.
function passDb(row) {
  const db = { reads: 0 };
  db.prepare = (sql) => {
    assert.equal(sql, "SELECT v FROM config WHERE k = 'room_pass'");
    return { first: async () => (db.reads++, row()) };
  };
  return db;
}

test('the Worker: while room_pass is off (wa-api\'s urls carry no pass), a room id alone reaches its object too; on, only with its pass', async () => {
  const named = [];
  const ROOM = { idFromName: (name) => (named.push(name), { name }), get: () => ({ fetch: async () => 'the object\'s answer' }) };
  const req = (part) => new Request(`https://wa-match.example/v1/match/${part}`, { headers: { upgrade: 'websocket' } });
  const good = await passedRoom(SERVER_KEY, 'Ab_9-x');
  // the row as wa-api reads it (src/settings.js): JSON, and only true is on
  for (const [v, on] of [[null, false], ['false', false], ['1', false], ['"true"', false], ['not json', false], ['null', false], ['true', true]]) {
    const env = { MATCH_SERVER_KEY_CF: SERVER_KEY, ROOM, DB: passDb(() => (v === null ? null : { v })) };
    named.length = 0;
    const bare = await handle(req('Ab_9-x'), env);
    if (on) assert.equal(bare.status, 404, `${v}: a room id alone`);
    else assert.equal(bare, 'the object\'s answer', `${v}: a room id alone`);
    assert.equal(await handle(req(good), env), 'the object\'s answer', `${v}: with its pass, always`);
    assert.equal((await handle(req(`${'a'.repeat(65)}`), env)).status, 404, `${v}: not a room id`);
    assert.equal((await handle(new Request('https://wa-match.example/v1/match/Ab_9-x', { method: 'POST', headers: { upgrade: 'websocket' } }), env)).status, on ? 404 : 405);
    assert.deepEqual(named, on ? ['Ab_9-x'] : ['Ab_9-x', 'Ab_9-x'], `${v}: the objects named`);
    assert.equal(env.DB.reads, 1, `${v}: one read (a url with its pass reads nothing; the value is kept)`);
  }
  // a pass made with another key is, while off, only a room id of that name (as any other id)
  const env = { MATCH_SERVER_KEY_CF: SERVER_KEY, ROOM, DB: passDb(() => null) };
  named.length = 0;
  const other = await passedRoom('another-key-0123456789abcdefghijkl', 'Ab_9-x');
  assert.equal(await handle(req(other), env), 'the object\'s answer');
  assert.deepEqual(named, [other]);
  // no usable key of this host: no room is reached, off or not, and nothing is read
  for (const keys of [{}, { MATCH_SERVER_KEY_CF: 'short' }]) {
    const none = { ROOM, ...keys, DB: passDb(() => null) };
    named.length = 0;
    assert.equal((await handle(req('Ab_9-x'), none)).status, 404, JSON.stringify(keys));
    assert.equal((await handle(req(good), none)).status, 404, JSON.stringify(keys));
    assert.deepEqual(named, []);
    assert.equal(none.DB.reads, 0);
  }
});

test('room_pass on the host: read at most once every PASS_TTL; a read that fails keeps the value known, with none the pass is asked for and the read comes again PASS_RETRY later', async () => {
  let row = null;
  const env = { DB: passDb(() => (typeof row === 'function' ? row() : row)) };
  const T = 1_800_000_000_000;
  assert.equal(await passAsked(env, T), false, 'no row: off');
  row = { v: 'true' };
  assert.equal(await passAsked(env, T + PASS_TTL - 1), false, 'kept');
  assert.equal(env.DB.reads, 1);
  assert.equal(await passAsked(env, T + PASS_TTL), true, 'read again');
  assert.equal(env.DB.reads, 2);
  // a clock gone back is read again
  row = { v: 'false' };
  assert.equal(await passAsked(env, T), false);
  assert.equal(env.DB.reads, 3);
  // the read fails: the value known stays, and the next read is PASS_RETRY later
  row = () => {
    throw new Error('D1 is down');
  };
  const U = T + 10 * PASS_TTL;
  assert.equal(await passAsked(env, U), false, 'the value known');
  assert.equal(await passAsked(env, U + PASS_RETRY - 1), false);
  assert.equal(env.DB.reads, 4);
  row = { v: 'true' };
  assert.equal(await passAsked(env, U + PASS_RETRY), true);
  assert.equal(env.DB.reads, 5);
  // nothing known and the read fails: the pass is asked for, until a read answers
  const cold = { DB: passDb(() => {
    throw new Error('D1 is down');
  }) };
  assert.equal(await passAsked(cold, T), true);
  assert.equal(await passAsked(cold, T + PASS_RETRY - 1), true);
  assert.equal(cold.DB.reads, 1);
  cold.DB = passDb(() => ({ v: 'false' }));
  assert.equal(await passAsked(cold, T + PASS_RETRY - 1), true, 'kept until the retry');
  assert.equal(await passAsked(cold, T + PASS_RETRY), false);
  // no database at all: asked for
  assert.equal(await passAsked({}, T), true);
  assert.equal(await passAsked(undefined, T), true);
});

test('the object: a socket for a room nobody made gets KICK ROOM_CLOSED; make() makes one room', () => {
  const Room = makeRoomObject(Base);
  const ctx = new FakeCtx();
  const obj = new Room(ctx, {});
  const ws = new FakeSocket();
  obj.take(ws);
  assert.deepEqual(ctx.sockets, [ws], 'accepted with the hibernation API');
  assert.deepEqual(ws.got, [{ type: S.KICK, reason: KICK.ROOM_CLOSED }]);
  assert.equal(ws.closed.code, 4000 + KICK.ROOM_CLOSED);
  obj.webSocketMessage(ws, hello('t0'));   // what was on the way: nothing happens, nothing throws
  obj.webSocketClose(ws, 1000, '', true);
  assert.equal(obj.make(CONFIG), true);
  assert.equal(obj.make(CONFIG), false, 'one room per object');
  obj.host().clearTimer();
});

test('the object: tickets are checked with MATCH_TICKET_KEY; with no key every one is refused (never a ban)', async () => {
  const KEY = 'm'.repeat(40);
  const acct = (s) => `${'0'.repeat(31)}${s}`;
  const config = { ...CONFIG, players: CONFIG.players.map((p) => ({ ...p, account: acct(p.slot) })) };
  const wait = async (ws) => {
    for (let i = 0; i < 2000 && !ws.got.length; i++) await new Promise((r) => setTimeout(r, 1));
  };
  const t0 = await signTicket(KEY, { room: 'r1', account: acct(0), slot: 0, team: 0, mode: MODE.SOLO, name: 'P0' }, Date.now());
  // no key on the host: refused
  const none = new (makeRoomObject(Base))(new FakeCtx(), {});
  none.make(config);
  const a = new FakeSocket();
  none.take(a);
  none.webSocketMessage(a, hello(t0));
  await wait(a);
  assert.deepEqual(a.got, [{ type: S.KICK, reason: KICK.BAD_TICKET }]);
  assert.equal(a.closed.code, 4000 + KICK.BAD_TICKET);
  none.room._close();
  // the key: the ticket is let in; one made with another key is not
  const keyed = new (makeRoomObject(Base))(new FakeCtx(), { MATCH_TICKET_KEY: KEY });
  keyed.make(config);
  const [b, c] = [new FakeSocket(), new FakeSocket()];
  keyed.take(b);
  keyed.take(c);
  keyed.webSocketMessage(b, hello(t0));
  keyed.webSocketMessage(c, hello(await signTicket('x'.repeat(40), { room: 'r1', account: acct(1), slot: 1, team: 1, mode: MODE.SOLO }, Date.now())));
  await wait(b);
  await wait(c);
  assert.equal(b.got[0].type, S.WELCOME);
  assert.deepEqual(c.got, [{ type: S.KICK, reason: KICK.BAD_TICKET }]);
  keyed.room._close();
});

test('the object: a whole join and the clock over the runtime\'s timer; text frames, closes and errors', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
  const obj = new (makeRoomObject(Base, { admit: devAdmit }))(new FakeCtx(), {});
  obj.make(CONFIG);
  const [a, b] = [new FakeSocket(), new FakeSocket()];
  obj.take(a);
  obj.take(b);
  obj.webSocketMessage(a, hello('t0'));
  obj.webSocketMessage(b, hello('t1'));
  assert.deepEqual(a.got.slice(0, 4).map((m) => m.type), [S.WELCOME, S.ROSTER, S.ROUND, S.SNAPSHOT]);
  assert.equal(b.got[0].you, 1);
  for (const ws of [a, b]) obj.webSocketMessage(ws, frame({ type: CT.READY, ready: 1 }));
  assert.equal(obj.room.match.phase, PHASE.PREP);
  // one second of the runtime's clock: 60 ticks, 30 snapshots, a PING (Node's timers wait at
  // least 1 ms, so the last tick's wake may come up to 1 ms late)
  const snaps = a.got.filter((m) => m.type === S.SNAPSHOT).length;
  for (let i = 0; i < 60; i++) t.mock.timers.tick(1000 / 60);
  t.mock.timers.tick(1);
  assert.equal(obj.room.tick, 60);
  assert.equal(a.got.filter((m) => m.type === S.SNAPSHOT).length - snaps, 30);
  assert.ok(a.last(S.PING));
  // the phone goes: its fighter is held, the others are told with the next tick
  obj.webSocketClose(b, 1006, '', false);
  assert.equal(b.closed.code, 1000, 'the close is answered');
  t.mock.timers.tick(1000 / 60 + 1);
  assert.equal(a.last(S.ROSTER).players[1].flags & 1, 0);
  // a text frame closes the socket, even one that holds a good message's bytes (and, after a valid
  // ticket, the store hears of it: STEP 2)
  obj.webSocketMessage(a, String.fromCharCode(...encodeClient({ type: CT.PING, time: 5 })));
  assert.equal(a.last(S.KICK).reason, KICK.BAD_MESSAGE);
  assert.equal(a.closed.code, 4000 + KICK.BAD_MESSAGE);
  const c = new FakeSocket();
  obj.take(c);
  obj.webSocketError(c, new Error('reset'));
  assert.equal(obj.room.conns.size, 0);
  obj.room._close();
});

test('the object: a fault in the room is logged and ends the match VOID; the timer stops', (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
  const logged = [];
  t.mock.method(console, 'error', (...a) => logged.push(a.join(' ')));
  const obj = new (makeRoomObject(Base, { admit: devAdmit }))(new FakeCtx(), {});
  obj.make(CONFIG);
  const a = new FakeSocket();
  obj.take(a);
  obj.webSocketMessage(a, hello('t0'));
  obj.room.match.step = () => {
    throw new Error('a bug');
  };
  t.mock.timers.tick(1000 / 60);
  assert.equal(logged.length, 1);
  assert.match(logged[0], /^wa-match: a room failed: Error: a bug/);
  assert.equal(a.last(S.RESULT).reason, 2);
  assert.equal(a.closed.code, 1000);
  const tick = obj.room.tick;
  t.mock.timers.tick(1000);
  assert.equal(obj.room.tick, tick, 'no timer left');
  const late = new FakeSocket();
  obj.take(late);
  assert.equal(late.last(S.KICK).reason, KICK.ROOM_CLOSED);
});

/** Lets the runtime's own work finish (WebCrypto, the fetches) until cond holds: ten seconds at most, by a clock that no
 * test sets. (A count of turns was over in a moment while a busy computer had not begun the work.) */
async function until(cond, what) {
  const end = performance.now() + 10_000;
  while (!cond() && performance.now() < end) await new Promise((r) => setImmediate(r));
  assert.ok(cond(), what);
}

const SECOND = 60;
const ticks = (t, n) => {
  for (let i = 0; i < n; i++) t.mock.timers.tick(1000 / 60);
};

test('the object: the room saves in its own storage; a restarted object goes on from there, its old sockets closed', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
  const Room = makeRoomObject(Base, { admit: devAdmit });
  const storage = new FakeStorage();
  const stray = new Room(new FakeCtx(storage), {});
  stray.take(new FakeSocket());
  assert.equal(storage.kept(), null, 'an object nobody made a room on writes nothing');
  assert.equal(storage.alarm, null);
  const obj = new Room(new FakeCtx(storage), {});
  obj.make(CONFIG);
  assert.deepEqual(Object.keys(storage.kept()), ['room']);
  assert.equal(storage.alarm, 1_000_000 + WATCH_MS, 'the watch while it runs');
  const [a, b] = [new FakeSocket(), new FakeSocket()];
  for (const [ws, tk] of [[a, 't0'], [b, 't1']]) {
    obj.take(ws);
    obj.webSocketMessage(ws, hello(tk));
    obj.webSocketMessage(ws, frame({ type: CT.READY, ready: 1 }));
  }
  ticks(t, 7 * SECOND);
  const saved = storage.kept().room;
  assert.equal(saved.round.round, 1);
  assert.equal(saved.tick, 1 + 300, 'the joins and the round at the first wake, then every 5 s');
  assert.ok(storage.rows <= 6, `${storage.rows} rows written in 7 s`);
  // a deploy: the old instance is gone (its timer with it), a new one reads the same storage
  obj.host().clearTimer();
  const again = new Room(new FakeCtx(storage, [a, b]), {});
  assert.deepEqual([a.closed.code, b.closed.code], [1012, 1012], 'the old sockets: the phones come back');
  assert.equal(again.room.match.phase, PHASE.PREP);
  assert.deepEqual([again.room.match.round, again.room.tick], [1, saved.tick]);
  assert.equal(storage.alarm, Date.now() + WATCH_MS, 'watched again');
  assert.equal(again.make(CONFIG), false, 'it has its room');
  const c = new FakeSocket();
  again.take(c);
  again.webSocketMessage(c, hello('t0'));
  const w = c.got[0];
  assert.equal(w.type, S.WELCOME);
  assert.equal(w.tick + 1 - w.nextSeq, a.got[0].tick + 1 - a.got[0].nextSeq, 'the same D');
  ticks(t, 2);
  assert.equal(storage.kept().room.restarts, 1);
  // its alarm (the runtime clears it as it fires): the watch is set again while the room runs
  storage.alarm = null;
  again.alarmAt = -1;
  await again.alarm();
  assert.equal(storage.alarm, Date.now() + WATCH_MS);
  // an alarm is only ever moved earlier
  again.arm(Date.now() + 1000);
  again.arm(Date.now() + 5000);
  assert.equal(storage.alarm, Date.now() + 1000);
  again.host().clearTimer();
});

test('the object: a tampering kick in a match that goes on is reported at once; the save stays', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
  const config = { ...CONFIG, mode: MODE.DUO, maxPlayers: 4, players: [0, 1, 2, 3].map((s) => ({ slot: s, team: s % 2, account: `acct-${s}` })) };
  const admit = (ticket) => {
    const s = Number(ticket.slice(1));
    return { room: 'r1', account: `acct-${s}`, slot: s, team: s % 2, mode: MODE.DUO, expires: FAR, nonce: `${s}`.padStart(16, '0'), name: `P${s}` };
  };
  const got = [];
  const env = {
    MATCH_SERVER_KEY: SERVER_KEY,
    API: { fetch: async (req) => (got.push(JSON.parse(await req.text())), new Response('{}', { status: 200 })) },
  };
  const storage = new FakeStorage();
  const obj = new (makeRoomObject(Base, { admit }))(new FakeCtx(storage), env);
  obj.make(config);
  const ws = [0, 1, 2, 3].map((s) => {
    const w = new FakeSocket();
    obj.take(w);
    obj.webSocketMessage(w, hello(`t${s}`));
    obj.webSocketMessage(w, frame({ type: CT.READY, ready: 1 }));
    return w;
  });
  ticks(t, 2);
  obj.webSocketMessage(ws[1], 'not a frame');
  await until(() => got.length === 1 && obj.outbox.sending === null, 'reported');
  assert.deepEqual([got[0].id, got[0].account], ['r1:t:1', 'acct-1']);
  assert.equal(obj.room.match.phase, PHASE.PREP, 'the match goes on');
  ticks(t, 2);
  assert.deepEqual(Object.keys(storage.kept()), ['room'], 'the save stays, the outbox is empty');
  assert.equal(storage.kept().room.players[1].left, true);
  obj.host().clearTimer();
});

test('the object: a restarted object with a report due sends it at once', async () => {
  const got = [];
  const env = {
    MATCH_SERVER_KEY: SERVER_KEY,
    API: { fetch: async (req) => (got.push(JSON.parse(await req.text())), new Response('{}', { status: 200 })) },
  };
  const storage = new FakeStorage();
  storage.sql.exec('CREATE TABLE kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID');
  const report = { id: 'r1:r', host: 'cf', kind: 'result', row: { room: 'r1', players: [] } };
  storage.sql.exec('INSERT INTO kv VALUES (?, ?)', 'out:r1:r', JSON.stringify({ report, at: Date.now(), tries: 0, next: Date.now() }));
  const obj = new (makeRoomObject(Base))(new FakeCtx(storage), env);
  await until(() => got.length === 1 && storage.kept() === null, 'sent, then the storage emptied');
  assert.deepEqual(got[0], report);
  assert.equal(obj.outbox.size, 0);
});

test('the object: with its own key MATCH_SERVER_KEY_CF the reports are signed with it, never with the shared key', async () => {
  const CF_KEY = 'test-only-cf-host-key-0123456789abcdef';
  for (const keys of [{ MATCH_SERVER_KEY_CF: CF_KEY }, { MATCH_SERVER_KEY_CF: CF_KEY, MATCH_SERVER_KEY: SERVER_KEY }]) {
    const got = [];
    const env = {
      ...keys,
      API: {
        fetch: async (req) => {
          const body = new Uint8Array(await req.arrayBuffer());
          const ok = async (key) => checkSigned(key, req.headers, req.method, new URL(req.url).pathname, body, Date.now());
          got.push([await ok(CF_KEY), await ok(SERVER_KEY)]);
          return new Response('{"ok":true}', { status: 200 });
        },
      },
    };
    const storage = new FakeStorage();
    storage.sql.exec('CREATE TABLE kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID');
    const report = { id: 'r1:r', host: 'cf', kind: 'result', row: { room: 'r1', players: [] } };
    storage.sql.exec('INSERT INTO kv VALUES (?, ?)', 'out:r1:r', JSON.stringify({ report, at: Date.now(), tries: 0, next: Date.now() }));
    const obj = new (makeRoomObject(Base))(new FakeCtx(storage), env);
    await until(() => got.length === 1 && storage.kept() === null, 'sent, then the storage emptied');
    assert.deepEqual(got, [[true, false]], Object.keys(keys).join(' '));
    assert.equal(obj.outbox.size, 0);
  }
});

test('the object: the result and its tampering kicks go to wa-api through API, signed, kept until wa-api has them; then the storage is emptied', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1_000_000 });
  const logged = [];
  t.mock.method(console, 'error', (...a) => logged.push(a.join(' ')));
  const got = [];
  let status = 503;
  const env = {
    MATCH_SERVER_KEY: SERVER_KEY,
    API: {
      fetch: async (req) => {
        const body = new Uint8Array(await req.arrayBuffer());
        got.push({ url: req.url, ok: await checkSigned(SERVER_KEY, req.headers, req.method, new URL(req.url).pathname, body, Date.now()), report: JSON.parse(new TextDecoder().decode(body)) });
        return new Response('{"ok":true}', { status });
      },
    },
  };
  const storage = new FakeStorage();
  const Room = makeRoomObject(Base, { admit: devAdmit });
  const obj = new Room(new FakeCtx(storage), env);
  obj.make(CONFIG);
  const [a, b] = [new FakeSocket(), new FakeSocket()];
  for (const [ws, tk] of [[a, 't0'], [b, 't1']]) {
    obj.take(ws);
    obj.webSocketMessage(ws, hello(tk));
    obj.webSocketMessage(ws, frame({ type: CT.READY, ready: 1 }));
  }
  ticks(t, 2);
  // a text frame after a valid ticket: kicked and banned (ANTI-CHEAT b), out of the match: b wins
  obj.webSocketMessage(a, 'not a frame');
  assert.equal(b.last(S.RESULT).winner, 1);
  await until(() => got.length === 2, 'both reports went');
  assert.ok(got.every((g) => g.ok && g.url === `https://wa-api${REPORT_PATH}`), 'signed, through the binding');
  assert.deepEqual(got.map((g) => [g.report.id, g.report.kind, g.report.host]), [['r1:t:0', 'tamper', 'cf'], ['r1:r', 'result', 'cf']]);
  assert.deepEqual([got[0].report.account, got[0].report.reason], ['acct-0', 'BAD_MESSAGE']);
  assert.match(got[0].report.evidence, /^BAD_MESSAGE a text frame, room r1$/);
  assert.deepEqual([got[1].report.row.winner, got[1].report.row.reason], [1, 1]);
  // wa-api is down: both kept (the save is gone with the result), the alarm for the next try
  await until(() => storage.kept()['out:r1:r']?.tries === 1, 'kept');
  assert.deepEqual(Object.keys(storage.kept()).sort(), ['out:r1:r', 'out:r1:t:0']);
  assert.equal(storage.alarm, Date.now() + OUTBOX.FIRST_MS);
  // the room closes 10 s after its result; the reports wait for their alarm; a restart keeps them
  ticks(t, 11 * SECOND);
  assert.ok(obj.room.finished && b.closed);
  assert.equal(obj.make(CONFIG), false);
  const next = storage.alarm;
  const again = new Room(new FakeCtx(storage), env);
  assert.equal(again.room, null);
  assert.equal(again.outbox.size, 2);
  assert.equal(again.make(CONFIG), false, 'not while its reports are on their way');
  await until(() => again.outbox.sending === null, 'nothing due yet');
  assert.equal(got.length, 2);
  assert.equal(storage.alarm, next, 'the same next try');
  // the alarm: wa-api has them now
  status = 200;
  t.mock.timers.tick(OUTBOX.FIRST_MS);
  await again.alarm();
  assert.equal(got.length, 4);
  assert.deepEqual(got.slice(2).map((g) => g.report.id).sort(), ['r1:r', 'r1:t:0']);
  assert.equal(again.outbox.size, 0);
  await until(() => storage.kept() === null, 'the storage emptied');
  assert.equal(storage.alarm, null);
  assert.deepEqual(logged, []);
  const dead = new FakeSocket();
  again.take(dead);
  assert.equal(dead.last(S.KICK).reason, KICK.ROOM_CLOSED);
});

test('the object: a save it cannot make a room of is dropped; one too old is VOID and reported', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 5_000_000 });
  const logged = [];
  t.mock.method(console, 'error', (...a) => logged.push(a.join(' ')));
  const got = [];
  const env = {
    MATCH_SERVER_KEY: SERVER_KEY,
    API: { fetch: async (req) => (got.push(JSON.parse(await req.text())), new Response('{}', { status: 200 })) },
  };
  const Room = makeRoomObject(Base, { admit: devAdmit });
  const storage = new FakeStorage();
  storage.sql.exec('CREATE TABLE kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID');
  storage.sql.exec('INSERT INTO kv VALUES (?, ?)', 'room', JSON.stringify({ v: 1, config: { id: 'r1' } }));
  storage.sql.exec('INSERT INTO kv VALUES (?, ?)', 'out:junk', '{not json');
  const obj = new Room(new FakeCtx(storage), env);
  assert.equal(obj.room, null);
  assert.equal(logged.length, 1, 'logged');
  assert.deepEqual(storage.kept(), {}, 'dropped');
  assert.equal(obj.make(CONFIG), true, 'a room can be made again');
  obj.host().clearTimer();
  // an old save: VOID, its result reported, KICK RESTARTED
  const old = new Room(new FakeCtx(), env);
  old.make(CONFIG);
  const save = old.ctx.storage.kept().room;
  old.host().clearTimer();
  t.mock.timers.tick(61000);
  const st = new FakeStorage();
  st.sql.exec('CREATE TABLE kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID');
  st.sql.exec('INSERT INTO kv VALUES (?, ?)', 'room', JSON.stringify(save));
  const late = new Room(new FakeCtx(st), env);
  assert.equal(late.room.match.phase, PHASE.VOID);
  await until(() => got.length === 1, 'reported');
  assert.deepEqual([got[0].id, got[0].row.reason], ['r1:r', 2]);
  const ws = new FakeSocket();
  late.take(ws);
  late.webSocketMessage(ws, hello('t0'));
  assert.equal(ws.last(S.KICK).reason, KICK.RESTARTED);
  ticks(t, 11 * SECOND);
  await until(() => st.kept() === null, 'emptied once closed and reported');
});

test('the object: each room gets its own random seed, four words', () => {
  const Room = makeRoomObject(Base);
  const seeds = new Set();
  for (let i = 0; i < 8; i++) {
    const s = new Room(new FakeCtx(), {}).host().seed;
    assert.ok(s instanceof Uint32Array && s.length === 4);
    seeds.add(s.join());
  }
  assert.equal(seeds.size, 8);
});

// ------------------------------------------------------------ the matchmaker

const SERVER_KEY = 'test-only-server-key-0123456789abcdef';
const accountOf = (i) => i.toString(16).padStart(32, '0');
const askBody = (i, extra = {}) => ({ account: accountOf(i), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });

async function signedReq(value, { key = SERVER_KEY, path = '/v1/mm', method = 'POST', at = Date.now(), raw = null } = {}) {
  const body = raw ?? new TextEncoder().encode(JSON.stringify(value));
  const h = await signHeaders(key, method, path, body, at);
  return new Request(`https://wa-match.example${path}`, { method, headers: { ...h, 'content-type': 'application/json' }, body });
}

test('the Worker: a signed POST /v1/mm goes to the one matchmaker object near India; nothing unsigned does', async () => {
  const calls = [];
  const env = {
    MATCH_SERVER_KEY: SERVER_KEY,
    MM: {
      idFromName: (name) => ({ name }),
      get: (id, opts) => ({ ask: async (v) => (calls.push({ id, opts, v }), { ok: true, wait: true }) }),
    },
  };
  const r = await handle(await signedReq(askBody(1)), env);
  assert.equal(r.status, 200);
  assert.deepEqual(await r.json(), { ok: true, wait: true });
  assert.deepEqual(calls.map((c) => [c.id, c.opts, c.v.account]), [[{ name: 'mm' }, { locationHint: 'apac' }, accountOf(1)]]);
  const status = async (req, e = env) => (await handle(req, e)).status;
  assert.equal(await status(await signedReq(askBody(1), { key: 'another-key-0123456789abcdefghijkl' })), 401);
  assert.equal(await status(await signedReq(askBody(1), { at: Date.now() - 61000 })), 401, 'too old');
  assert.equal(await status(await signedReq(askBody(1)), { ...env, MATCH_SERVER_KEY: undefined }), 401, 'no key: nothing goes');
  assert.equal(await status(new Request('https://wa-match.example/v1/mm', { method: 'POST', body: '{}' })), 401);
  assert.equal(await status(new Request('https://wa-match.example/v1/mm')), 405);
  assert.equal(await status(await signedReq(null, { raw: new TextEncoder().encode('{"a":') })), 400);
  assert.equal(await status(await signedReq(null, { raw: new Uint8Array([0xff, 0xfe]) })), 400, 'not UTF-8');
  assert.equal(await status(await signedReq({ pad: 'x'.repeat(MAX_ASK) })), 413);
  assert.equal(calls.length, 1, 'only the good request reached the object');
});

test('the Worker: with its own key MATCH_SERVER_KEY_CF an ask is checked with it only; the shared key and the other host\'s key are not taken', async () => {
  const CF_KEY = 'test-only-cf-host-key-0123456789abcdef';
  const NODE_KEY = 'test-only-node-host-key-0123456789abcd';
  let asks = 0;
  const MM = { idFromName: (name) => ({ name }), get: () => ({ ask: async () => (asks++, { ok: true, wait: true }) }) };
  const status = async (key, env) => (await handle(await signedReq(askBody(1), { key }), { MM, ...env })).status;
  // only its own key set
  assert.equal(await status(CF_KEY, { MATCH_SERVER_KEY_CF: CF_KEY }), 200);
  assert.equal(await status(SERVER_KEY, { MATCH_SERVER_KEY_CF: CF_KEY }), 401);
  // both set, and different: the shared one is never read
  assert.equal(await status(CF_KEY, { MATCH_SERVER_KEY_CF: CF_KEY, MATCH_SERVER_KEY: SERVER_KEY }), 200);
  assert.equal(await status(SERVER_KEY, { MATCH_SERVER_KEY_CF: CF_KEY, MATCH_SERVER_KEY: SERVER_KEY }), 401);
  // the other host's key is never this host's
  assert.equal(await status(NODE_KEY, { MATCH_SERVER_KEY_NODE: NODE_KEY }), 401);
  assert.equal(await status(NODE_KEY, { MATCH_SERVER_KEY_NODE: NODE_KEY, MATCH_SERVER_KEY: SERVER_KEY }), 401);
  assert.equal(await status(SERVER_KEY, { MATCH_SERVER_KEY_NODE: NODE_KEY, MATCH_SERVER_KEY: SERVER_KEY }), 200, 'without its own key: the shared one');
  // an empty own key is no key
  assert.equal(await status(SERVER_KEY, { MATCH_SERVER_KEY_CF: '', MATCH_SERVER_KEY: SERVER_KEY }), 200);
  assert.equal(asks, 4);
});

test('readCapped: the body up to its cap, streamed or not', async () => {
  const req = (body, headers = {}) => new Request('https://x.example/', { method: 'POST', body, headers, duplex: 'half' });
  assert.deepEqual(await readCapped(req('abc'), 3), new TextEncoder().encode('abc'));
  assert.equal(await readCapped(req('abcd'), 3), null);
  assert.equal(await readCapped(req('ab', { 'content-length': '99' }), 3), null, 'a length that says too much');
  const stream = new ReadableStream({
    pull(c) {
      c.enqueue(new Uint8Array(2));
      if ((this.n = (this.n ?? 0) + 1) > 3) c.close();
    },
  });
  assert.equal(await readCapped(req(stream), 7), null, 'a stream that goes on past the cap');
  assert.deepEqual(await readCapped(new Request('https://x.example/', { method: 'POST' }), 3), new Uint8Array(0));
});

/** The rooms' namespace as the matchmaker's object sees it: make() calls recorded, failures on demand. */
function roomsEnv({ fail = 0 } = {}) {
  const made = [];
  let failing = fail;
  return {
    made,
    ROOM: {
      idFromName: (name) => ({ name }),
      get: (id, opts) => ({
        make: async (config) => {
          assert.equal(id.name, config.id);
          assert.deepEqual(opts, { locationHint: 'apac' });
          if (failing > 0) {
            failing--;
            throw new Error('the object is away');
          }
          made.push(config);
          return true;
        },
      }),
    },
  };
}

test('the matchmaker object: the room is made before the ask that filled it is answered', async () => {
  const env = roomsEnv();
  const obj = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
  assert.deepEqual(await obj.ask(askBody(1)), { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: 1 });
  const b = await obj.ask(askBody(2));
  assert.match(b.room, /^q-[0-9a-f]{24}$/);
  assert.ok(ROOM_ID.test(b.room));
  assert.equal(env.made.length, 1, 'made by the time the answer came');
  assert.equal(env.made[0].id, b.room);
  assert.deepEqual(env.made[0].players.map((p) => p.account), [accountOf(1), accountOf(2)]);
  assert.equal((await obj.ask(askBody(1))).room, b.room);
  assert.deepEqual(await obj.ask({ account: 'nope' }), { ok: false, err: 'bad' });
  assert.deepEqual(obj.stats(), { waiting: {}, codes: 0, seats: 2 });
  const code = await obj.ask(askBody(3, { code: 'new' }));
  assert.match(code.code, /^[1-9][0-9]{5}$/);
});

test('the matchmaker object: a seat in a room still being made is a wait', async () => {
  let release = null;
  const made = [];
  const env = {
    ROOM: {
      idFromName: (name) => ({ name }),
      get: () => ({ make: (config) => new Promise((ok) => { release = () => ok(made.push(config) > 0); }) }),
    },
  };
  const obj = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
  await obj.ask(askBody(1));
  const filling = obj.ask(askBody(2));                   // fills the room; its make is on its way
  await until(() => release !== null, 'the make was called');
  assert.deepEqual(await obj.ask(askBody(1)), { ok: true, wait: true, retry_ms: MM.POLL_MS }, 'not before the room exists');
  release();
  const b = await filling;
  assert.equal(made.length, 1);
  assert.equal(b.room, made[0].id);
  assert.equal((await obj.ask(askBody(1))).room, b.room, 'its seat once the room is made');
});

test('the matchmaker object: a room tried twice; when it cannot be made its players search again', async (t) => {
  const logged = [];
  t.mock.method(console, 'error', (...a) => logged.push(a.join(' ')));
  const once = roomsEnv({ fail: 1 });
  const a = new (makeMatchmakerObject(Base))(new FakeCtx(), once);
  await a.ask(askBody(1));
  assert.ok((await a.ask(askBody(2))).room, 'the second try made it');
  assert.equal(once.made.length, 1);
  const never = roomsEnv({ fail: 2 });
  const b = new (makeMatchmakerObject(Base))(new FakeCtx(), never);
  await b.ask(askBody(1));
  assert.deepEqual(await b.ask(askBody(2)), { ok: true, wait: true, retry_ms: MM.POLL_MS });
  assert.equal(logged.length, 3);
  assert.match(logged[0], /^wa-match: a room could not be made: Error: the object is away/);
  assert.equal((await b.ask(askBody(1))).wait, true, 'its seat was given up: it waits again');
  assert.ok((await b.ask(askBody(2))).room, 'and plays once a room can be made');
});
