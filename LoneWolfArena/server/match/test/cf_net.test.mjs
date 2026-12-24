// ROUND TRIPS on the Cloudflare host (src/cf/net.js, room_do.js; design/MATCH_SERVER.txt): the
// Worker hands a room's object the phone's line as Cloudflare saw it (colo code, TCP round trip)
// over anything the phone sent; the object reads the two runtime settings once for its room (off by
// default: nothing counted, nothing written, no join measured), counts the round trips by colo, kind
// and bucket while net_stats is on and adds the counts to D1 net_stats once its match is over. The
// core's side (the cap, the measures the room hands its host): round_trips.test.mjs.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { handle, makeRoomObject } from '../src/cf/room_do.js';
import {
  BUCKETS, LINE_HEADER, NET_OFF, NetStats, STATS_KEYS, bucketOf, coloOf, dayOf, lineOf, lineTagged, netOfRows,
  readNet, writeNet,
} from '../src/cf/net.js';
import { KIND } from '../src/core/netcheck.js';
import { encodeClient, C as CT, S, KICK, MODE } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { passedRoom } from '../src/host/sign.js';
import { Base, FakeCtx, FakeSocket, FakeStorage } from './cf_fakes.mjs';
import { D1Shim, MIGRATION_FILES, makeEnv, migrationSql, q, setCfg } from '../../test/helpers.mjs';

const KEY = 'test-only-line-key-0123456789abcdefgh';
const PAID = 't-0123456789abcdef-fedcba9876543210';
const NOW = Date.UTC(2026, 11, 18, 10, 0, 0);
const configOf = (id) => ({
  id, mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2,
  players: [{ slot: 0, team: 0, account: 'acct-0' }, { slot: 1, team: 1, account: 'acct-1' }],
});
const ticketOf = (room, s) => ({
  room, account: `acct-${s}`, slot: s, team: s, mode: MODE.SOLO, expires: Math.floor(NOW / 1000) + 86400,
  nonce: `${s}`.padStart(16, '0'), name: `P${s}`, outfit: 'night',
});
const admit = (ticket, room) => {
  const [r, s] = String(ticket).split('|');
  return r === room ? ticketOf(room, Number(s)) : { kick: KICK.BAD_TICKET };
};
const frame = (msg) => encodeClient(msg).slice().buffer;
const hello = (room, s) => frame({ type: CT.HELLO, proto: 1, numbers: NUMBERS_V, ticket: `${room}|${s}` });
const pings = (ws) => ws.got.filter((m) => m.type === S.PING);

/** A room's object over the game's database (every migration, as wa-api's tests have it), its room made. */
async function made(env, id = PAID) {
  const obj = new (makeRoomObject(Base, { admit }))(new FakeCtx(), env);
  assert.equal(obj.make(configOf(id)), true);
  await obj.netAsk;
  return obj;
}

/** Lets the runtime's own work finish (the D1 stand-in's turns) until cond holds: ten seconds at most, by a clock that no
 * test sets. */
async function until(cond, what) {
  const end = performance.now() + 10_000;
  while (!cond() && performance.now() < end) await new Promise((r) => setImmediate(r));
  assert.ok(cond(), what);
}

const rowsOf = (env) => q(env, 'SELECT day, colo, kind, le_ms, n FROM net_stats ORDER BY colo, kind, le_ms');

/** The i-th of 17576 colo codes (AAA, BAA, ...). */
const coloAt = (i) => String.fromCharCode(65 + (i % 26), 65 + (Math.floor(i / 26) % 26), 65 + (Math.floor(i / 676) % 26));

test('the counts\' parts: buckets, colo codes, a day; NetStats rows hold a day, a colo, a kind, a bucket and a count', () => {
  assert.deepEqual([bucketOf(0), bucketOf(25), bucketOf(25.5), bucketOf(150), bucketOf(151), bucketOf(1000), bucketOf(1001), bucketOf(60000)],
    [25, 25, 50, 150, 175, 1000, 60000, 60000]);
  for (const v of [-1, 60001, NaN, Infinity, '50', null, undefined]) assert.equal(bucketOf(v), -1, String(v));
  assert.deepEqual(BUCKETS.slice(0, 6), [25, 50, 75, 100, 125, 150]);
  assert.deepEqual(['BOM', 'DEL', 'bom', 'BOMB', 'B1M', '', 7, null].map(coloOf), ['BOM', 'DEL', '', '', '', '', '', '']);
  assert.equal(dayOf(Date.UTC(2026, 11, 18, 23, 59)), '2026-12-18');
  const s = new NetStats();
  assert.ok(s.add('BOM', KIND.ROOM, 80));
  assert.ok(s.add('BOM', KIND.ROOM, 90));
  assert.ok(s.add('BOM', KIND.EDGE, 30));
  assert.ok(s.add('sin', KIND.PROBE, 170), 'a colo that is not one counts as not known');
  assert.equal(s.add('BOM', 7, 80), false, 'not a kind');
  assert.equal(s.add('BOM', KIND.ROOM, -1), false, 'not a round trip');
  assert.equal(s.size, 3);
  const rows = s.take('2026-12-18');
  assert.deepEqual(rows.sort((a, b) => a.colo.localeCompare(b.colo) || a.kind - b.kind), [
    { day: '2026-12-18', colo: '', kind: KIND.PROBE, le_ms: 175, n: 1 },
    { day: '2026-12-18', colo: 'BOM', kind: KIND.EDGE, le_ms: 50, n: 1 },
    { day: '2026-12-18', colo: 'BOM', kind: KIND.ROOM, le_ms: 100, n: 2 },
  ]);
  assert.equal(s.size, 0, 'taken out');
  // at most STATS_KEYS counts are kept (a new one past them is dropped, the old ones still count)
  for (let i = 0; s.size < STATS_KEYS; i++) assert.ok(s.add(coloAt(i), i % 3, 10));
  assert.equal(s.add('ZZZ', KIND.EDGE, 59999), false);
  assert.ok(s.add(coloAt(0), 0, 10));
});

test('the Worker hands the room\'s object the line as Cloudflare saw it (colo, TCP round trip), over whatever the phone sent', async () => {
  const seen = [];
  const theirs = new Response('the object\'s answer');
  const env = { MATCH_SERVER_KEY_CF: KEY, ROOM: { idFromName: (name) => ({ name }), get: () => ({ fetch: async (req) => (seen.push(req), theirs) }) } };
  const good = await passedRoom(KEY, 'Ab_9-x');
  const req = (cf, line) => {
    const headers = { upgrade: 'websocket' };
    if (line !== undefined) headers[LINE_HEADER] = line;
    const r = new Request(`https://wa-match.example/v1/match/${good}`, { headers });
    if (cf) Object.defineProperty(r, 'cf', { value: cf });
    return r;
  };
  assert.equal(await handle(req({ colo: 'BOM', clientTcpRtt: 23.4 }, 'SIN;1'), env), theirs);
  assert.equal(seen[0].headers.get(LINE_HEADER), 'BOM;23', 'Cloudflare\'s, never the phone\'s');
  assert.equal(seen[0].headers.get('upgrade'), 'websocket');
  assert.equal(seen[0].url, req().url);
  for (const [cf, want] of [[null, ';'], [{ colo: 'bom', clientTcpRtt: -1 }, ';'], [{ colo: 'DEL' }, 'DEL;'], [{ clientTcpRtt: 0 }, ';0'], [{ colo: 'MAA', clientTcpRtt: 61000 }, 'MAA;']]) {
    seen.length = 0;
    await handle(req(cf, 'BOM;1'), env);
    assert.equal(seen[0].headers.get(LINE_HEADER), want, JSON.stringify(cf));
  }
  assert.equal(lineTagged(req(null)).headers.get(LINE_HEADER), ';');
  assert.deepEqual(['BOM;23', 'DEL;', ';7', ';', 'bom;5', 'BOM;-1', 'BOM;123456', 'BOM;5;x', null, 7].map(lineOf), [
    { colo: 'BOM', rtt: 23 }, { colo: 'DEL', rtt: -1 }, { colo: '', rtt: 7 }, { colo: '', rtt: -1 }, { colo: '', rtt: -1 },
    { colo: '', rtt: -1 }, { colo: '', rtt: -1 }, { colo: '', rtt: -1 }, { colo: '', rtt: -1 }, { colo: '', rtt: -1 },
  ]);
});

test('the two settings: one read of config, off unless set (no row, a bad value, no database or a failed read: off)', async (t) => {
  const env = makeEnv();
  assert.deepEqual(await readNet(env), NET_OFF);
  assert.deepEqual(NET_OFF, { stats: false, cap: 0 });
  setCfg(env, 'net_stats', true);
  setCfg(env, 'paid_rtt_cap_ms', 150);
  assert.deepEqual(await readNet(env), { stats: true, cap: 150 });
  for (const [k, v, want] of [
    ['net_stats', 1, { stats: false, cap: 150 }], ['net_stats', 'true', { stats: false, cap: 150 }], ['net_stats', 'RAW:not json', { stats: false, cap: 150 }],
    ['paid_rtt_cap_ms', 0, { stats: false, cap: 0 }], ['paid_rtt_cap_ms', 1001, { stats: false, cap: 0 }], ['paid_rtt_cap_ms', 150.5, { stats: false, cap: 0 }],
    ['paid_rtt_cap_ms', '150', { stats: false, cap: 0 }], ['paid_rtt_cap_ms', 1000, { stats: false, cap: 1000 }],
  ]) {
    setCfg(env, k, v);
    assert.deepEqual(await readNet(env), want, `${k} ${JSON.stringify(v)}`);
  }
  assert.deepEqual(netOfRows([{ k: 'net_stats', v: 'true' }, { k: 'paid_rtt_cap_ms', v: '{' }, { k: 'room_pass', v: 'true' }]), { stats: true, cap: 0 });
  assert.deepEqual(netOfRows(null), NET_OFF);
  assert.deepEqual(await readNet({}), NET_OFF);
  assert.deepEqual(await readNet(undefined), NET_OFF);
  const asked = [];
  const db = { prepare: (sql) => (asked.push(sql), { all: async () => ({ results: [{ k: 'net_stats', v: 'true' }] }) }) };
  assert.deepEqual(await readNet({ DB: db }), { stats: true, cap: 0 });
  assert.deepEqual(asked, ["SELECT k, v FROM config WHERE k IN ('net_stats', 'paid_rtt_cap_ms')"], 'one query, of these two keys only');
  const logged = [];
  t.mock.method(console, 'error', (...a) => logged.push(a.join(' ')));
  assert.deepEqual(await readNet({ DB: { prepare: () => ({ all: async () => { throw new Error('D1 is down'); } }) } }), NET_OFF);
  assert.equal(logged.length, 1);
  assert.match(logged[0], /^wa-match: the round-trip settings were not read: Error: D1 is down/);
});

test('migration net_stats: one new table (day, colo, kind, le_ms, n), a row a day, colo, kind and bucket; nothing of a player', async () => {
  const files = MIGRATION_FILES.filter((f) => /_net_stats\.sql$/.test(f));
  assert.equal(files.length, 1);
  const sql = migrationSql(files[0]).replace(/--[^\n]*/g, '');
  assert.deepEqual([...sql.matchAll(/\b(CREATE|ALTER|DROP|INSERT|UPDATE|DELETE)\s+(\w+)(?:\s+(\w+))?/gi)].map((m) => m.slice(1).join(' ')), ['CREATE TABLE net_stats']);
  // every earlier table and index exactly as it was
  const upTo = (last) => {
    const DB = new D1Shim();
    for (const f of MIGRATION_FILES.filter((x) => x <= last)) DB.db.exec(migrationSql(f));
    return DB.db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  };
  const before = upTo(MIGRATION_FILES[MIGRATION_FILES.indexOf(files[0]) - 1]);
  const after = upTo(files[0]);
  for (const o of before) assert.deepEqual(after.find((x) => x.name === o.name), o, o.name);
  assert.deepEqual(after.filter((o) => !before.some((x) => x.name === o.name)).map((o) => o.name), ['net_stats']);
  const env = makeEnv();
  assert.deepEqual(q(env, 'PRAGMA table_info(net_stats)').map((c) => c.name), ['day', 'colo', 'kind', 'le_ms', 'n']);
  assert.equal(await writeNet(env, []), false);
  assert.equal(await writeNet({}, [{ day: '2026-12-18', colo: 'BOM', kind: 1, le_ms: 100, n: 1 }]), false, 'no database');
  assert.equal(await writeNet(env, [{ day: '2026-12-18', colo: 'BOM', kind: 1, le_ms: 100, n: 2 }]), true);
  await writeNet(env, [{ day: '2026-12-18', colo: 'BOM', kind: 1, le_ms: 100, n: 3 }, { day: '2026-12-18', colo: '', kind: 0, le_ms: 25, n: 1 }]);
  assert.deepEqual(rowsOf(env), [
    { day: '2026-12-18', colo: '', kind: 0, le_ms: 25, n: 1 },
    { day: '2026-12-18', colo: 'BOM', kind: 1, le_ms: 100, n: 5 },
  ], 'counts add up');
  await assert.rejects(writeNet(env, [{ day: '2026-12-18', colo: 'BOM', kind: 3, le_ms: 100, n: 1 }]), 'not a kind');
  assert.equal(rowsOf(env).length, 2);
  await assert.rejects(writeNet(env, [{ day: '2026-12-19', colo: 'DEL', kind: 1, le_ms: 50, n: 1 }, { day: '2026-12-19', colo: 'DEL', kind: 5, le_ms: 50, n: 1 }]));
  assert.equal(rowsOf(env).length, 2, 'all or nothing');
  // a room's counts as full as they get: one statement, one round trip
  const full = new NetStats();
  for (let i = 0; full.size < STATS_KEYS; i++) full.add(coloAt(i), i % 3, 10 + (i % 60) * 20);
  const calls = env.DB.calls;
  assert.equal(await writeNet(env, full.take('2026-12-19')), true);
  assert.equal(env.DB.calls - calls, 1, 'one round trip');
  assert.equal(q(env, "SELECT COUNT(*) AS c, SUM(n) AS n FROM net_stats WHERE day = '2026-12-19'")[0].c, STATS_KEYS);
  assert.deepEqual(q(env, "SELECT colo, kind, le_ms, n FROM net_stats WHERE day = '2026-12-19' AND colo = 'BAA'"), [{ colo: 'BAA', kind: 1, le_ms: 50, n: 1 }]);
});

/** The room's PINGs from the from-th to the to-th of each socket, each answered ms after it came. */
function answerPings(t, obj, sockets, from, to, ms) {
  for (let k = from; k <= to; k++) {
    for (let i = 0; i < 200 && sockets.some((ws) => pings(ws).length < k); i++) t.mock.timers.tick(1000 / 60);
    t.mock.timers.tick(ms);
    for (const ws of sockets) obj.webSocketMessage(ws, frame({ type: CT.PONG, time: pings(ws)[k - 1].time }));
  }
}

test('the object with both settings off (the default): a paid room lets a phone in at once; nothing counted, nothing written', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: NOW });
  const env = makeEnv();
  const obj = await made(env);
  assert.deepEqual(obj.net, NET_OFF);
  const a = new FakeSocket();
  obj.take(a, lineOf('BOM;23'));
  obj.webSocketMessage(a, hello(PAID, 0));
  assert.equal(a.got[0].type, S.WELCOME, 'not measured');
  answerPings(t, obj, [a], 1, 6, 80);
  assert.equal(obj.stats.size, 0);
  obj.room._close();
  await until(() => obj.wiped, 'settled');
  for (let i = 0; i < 10; i++) await new Promise((r) => setImmediate(r));
  assert.deepEqual(rowsOf(env), []);
});

test('the object with net_stats on: each socket\'s round trip by colo (the room\'s at its 5th PONG, with the edge\'s), in D1 net_stats once the match is over', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: NOW });
  const env = makeEnv();
  setCfg(env, 'net_stats', true);
  const obj = await made(env, 'q-0123456789abcdef');
  assert.deepEqual(obj.net, { stats: true, cap: 0 });
  const [a, b] = [new FakeSocket(), new FakeSocket()];
  obj.take(a, lineOf('BOM;23'));
  obj.take(b, lineOf(';'));                         // no colo and no round trip known (a host that gave none)
  obj.webSocketMessage(a, hello('q-0123456789abcdef', 0));
  obj.webSocketMessage(b, hello('q-0123456789abcdef', 1));
  assert.equal(a.got[0].type, S.WELCOME);
  answerPings(t, obj, [a, b], 1, 4, 80);
  assert.equal(obj.stats.size, 0, 'nothing before the 5th PONG');
  answerPings(t, obj, [a, b], 5, 7, 80);
  assert.equal(obj.stats.size, 3);
  assert.deepEqual(rowsOf(env), [], 'kept until the match is over');
  obj.room._close();
  await until(() => rowsOf(env).length === 3, 'written');
  assert.deepEqual(rowsOf(env), [
    { day: '2026-12-18', colo: '', kind: KIND.ROOM, le_ms: 100, n: 1 },
    { day: '2026-12-18', colo: 'BOM', kind: KIND.EDGE, le_ms: 25, n: 1 },
    { day: '2026-12-18', colo: 'BOM', kind: KIND.ROOM, le_ms: 100, n: 1 },
  ]);
  assert.equal(obj.stats.size, 0);
  obj.settle();                                     // settled again: nothing written twice
  for (let i = 0; i < 10; i++) await new Promise((r) => setImmediate(r));
  assert.equal(rowsOf(env).reduce((n, r) => n + r.n, 0), 3);
});

test('the object with paid_rtt_cap_ms on: a paid room\'s first join is measured before its WELCOME and refused over the cap (SLOW_LINE); other rooms never', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: NOW });
  const env = makeEnv();
  setCfg(env, 'paid_rtt_cap_ms', 150);
  setCfg(env, 'net_stats', true);
  const obj = await made(env);
  assert.deepEqual(obj.net, { stats: true, cap: 150 });
  const [a, b] = [new FakeSocket(), new FakeSocket()];
  obj.take(a, lineOf('DEL;140'));
  obj.webSocketMessage(a, hello(PAID, 0));
  assert.deepEqual(a.got.map((m) => m.type), [S.PING], 'measured first');
  for (let k = 1; k <= 3; k++) {
    for (let i = 0; i < 60 && pings(a).length < k; i++) t.mock.timers.tick(1000 / 60);
    for (let i = 0; i < 19; i++) t.mock.timers.tick(10);     // the answer's way; the room's machine runs meanwhile
    if (!a.closed) obj.webSocketMessage(a, frame({ type: CT.PONG, time: pings(a)[k - 1].time }));
  }
  assert.equal(a.last(S.KICK).reason, KICK.SLOW_LINE);
  assert.equal(a.closed.code, 4000 + KICK.SLOW_LINE);
  obj.take(b, lineOf('BOM;20'));
  obj.webSocketMessage(b, hello(PAID, 1));
  t.mock.timers.tick(40);
  obj.webSocketMessage(b, frame({ type: CT.PONG, time: pings(b)[0].time }));
  assert.equal(b.got.find((m) => m.type === S.WELCOME).you, 1);
  obj.room._close();
  await until(() => rowsOf(env).length === 2, 'written');
  assert.deepEqual(rowsOf(env), [
    { day: '2026-12-18', colo: 'BOM', kind: KIND.PROBE, le_ms: 50, n: 1 },
    { day: '2026-12-18', colo: 'DEL', kind: KIND.PROBE, le_ms: 200, n: 1 },
  ], 'the probes\' best answers (the edge\'s goes with the room\'s own measure only)');
  // a room that is not paid: in at once, the cap on or not
  const other = await made(env, 'c-0123456789abcdef');
  const c = new FakeSocket();
  other.take(c, lineOf('BOM;20'));
  other.webSocketMessage(c, hello('c-0123456789abcdef', 0));
  assert.equal(c.got[0].type, S.WELCOME);
  other.room._close();
});

test('the object reads the settings once for its room, and takes no socket before they are known', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: NOW });
  let release;
  const reads = [];
  const env = {
    DB: {
      prepare: (sql) => ({
        all: () => (reads.push(sql), new Promise((r) => { release = () => r({ results: [{ k: 'paid_rtt_cap_ms', v: '150' }] }); })),
      }),
    },
  };
  const was = { pair: globalThis.WebSocketPair, response: globalThis.Response };
  const servers = [];
  globalThis.WebSocketPair = class {
    constructor() {
      this[0] = {};
      this[1] = new FakeSocket();
      servers.push(this[1]);
    }
  };
  globalThis.Response = class {
    constructor(body, init) {
      Object.assign(this, init);
    }
  };
  t.after(() => {
    globalThis.WebSocketPair = was.pair;
    globalThis.Response = was.response;
  });
  const obj = new (makeRoomObject(Base, { admit }))(new FakeCtx(), env);
  assert.deepEqual(reads, [], 'nothing read for an object with no room');
  obj.make(configOf(PAID));
  assert.equal(reads.length, 1);
  const up = new Request('https://wa-room/', { headers: { upgrade: 'websocket', [LINE_HEADER]: 'BOM;30' } });
  const answer = obj.fetch(up);
  for (let i = 0; i < 10; i++) await new Promise((r) => setImmediate(r));
  assert.deepEqual(servers, [], 'not taken while the settings are being read');
  release();
  assert.equal((await answer).status, 101);
  const [server] = servers;
  assert.equal(server.accepted, true);
  assert.deepEqual(obj.net, { stats: false, cap: 150 });
  assert.deepEqual([obj.lines.get(server).colo, obj.lines.get(server).rtt], ['BOM', 30]);
  obj.webSocketMessage(server, hello(PAID, 0));
  assert.deepEqual(server.got.map((m) => m.type), [S.PING], 'the cap read for this room');
  assert.equal((await obj.fetch(new Request('https://wa-room/', { headers: { upgrade: 'websocket' } }))).status, 101);
  assert.equal(reads.length, 1, 'read once');
  assert.equal(obj.lines.get(servers[1]).colo, '', 'no line known: none');
  obj.room._close();
});

test('a restarted object goes on with the settings its room had (kept with its save while one is on): a read that fails then never turns the cap off', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: NOW });
  let fail = false;
  const reads = [];
  const env = {
    DB: {
      prepare: (sql) => ({
        all: async () => {
          reads.push(sql);
          if (fail) throw new Error('D1 is down');
          return { results: [{ k: 'paid_rtt_cap_ms', v: '150' }] };
        },
      }),
    },
  };
  const Room = makeRoomObject(Base, { admit });
  const storage = new FakeStorage();
  const obj = new Room(new FakeCtx(storage), env);
  obj.make(configOf(PAID));
  await obj.netAsk;
  assert.deepEqual(obj.net, { stats: false, cap: 150 });
  assert.deepEqual(Object.keys(storage.kept()).sort(), ['net', 'room']);
  // a deploy: the old instance is gone, a new one reads the same storage; the database is down now
  obj.host().clearTimer();
  fail = true;
  const again = new Room(new FakeCtx(storage), env);
  assert.deepEqual(again.net, { stats: false, cap: 150 }, 'the room\'s own settings, not a new read');
  assert.equal(reads.length, 1);
  const a = new FakeSocket();
  again.take(a, lineOf('BOM;30'));
  again.webSocketMessage(a, hello(PAID, 0));
  assert.deepEqual(a.got.map((m) => m.type), [S.PING], 'still measured');
  // a save with no settings kept (both were off, or the read had not landed): read again
  again.host().clearTimer();
  storage.sql.exec('DELETE FROM kv WHERE k = ?', 'net');
  const third = new Room(new FakeCtx(storage), env);
  await third.netAsk;
  assert.equal(reads.length, 2);
  assert.deepEqual(third.net, NET_OFF, 'the failed read: off');
  assert.deepEqual(Object.keys(storage.kept()), ['room'], 'nothing kept while both are off');
  third.room._close();
});

test('both settings off: nothing is kept with the room (its storage writes stay as before)', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: NOW });
  const env = makeEnv();
  const storage = new FakeStorage();
  const obj = new (makeRoomObject(Base, { admit }))(new FakeCtx(storage), env);
  obj.make(configOf(PAID));
  await obj.netAsk;
  assert.deepEqual(obj.net, NET_OFF);
  assert.deepEqual(Object.keys(storage.kept()), ['room']);
  obj.room._close();
});
