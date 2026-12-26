// One machine, several processes (src/node/machine.js, desk.js, rooms.js; design/MATCH_SERVER.txt
// HOSTS AND STORAGE: SEVERAL PROCESSES): the parent hands each socket to its room's process and holds
// the queue; matches, restarts and failures of every part, over real sockets on this machine. The
// tests run some at a time, each with processes of its own (machine_kit.mjs), and wait for what
// happens, never for a time that a busy computer would need more of.
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import fs, { closeSync, copyFileSync, openSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync, writeSync } from 'node:fs';
import { syncBuiltinESMExports } from 'node:module';
import { availableParallelism } from 'node:os';
import { join } from 'node:path';
import { describe } from 'node:test';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';
import { C as CT, KICK, MODE, PHASE, S, encodeClient, decodeServer } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM } from '../src/core/matchmaker.js';
import { HostMatchmaker } from '../src/host/mm.js';
import { resultReport } from '../src/host/report.js';
import { clock } from '../src/node/desk.js';
import { AddressLimits, NODE, configOf, door, serverOf, startNodeHost } from '../src/node/server.js';
import { MACHINE, Machine, startMachine } from '../src/node/machine.js';
import { NodeStore, SIDE_FILES, fileOf, reportsIn } from '../src/node/store.js';
import { Phone, SERVER_KEY, TICKET_KEY, WAIT_MS, acc, ask, askOf, config, paidId, paidOf, sleep, startHost, ticket, until } from './node_kit.mjs';
import {
  ROOMS, api, back, barrier, childrenOf, dead, endLater, folder, freeze, knock, knocking, lives, machine, matches, parent, play, roomProcess, seat, signal, stateOf, tell, test, ticksOf,
} from './machine_kit.mjs';

const MAIN = fileURLToPath(new URL('../src/node/main.js', import.meta.url));
const RUN = fileURLToPath(new URL('../src/node/rooms.js', import.meta.url));
const together = { concurrency: 3, timeout: 10 * 60 * 1000 };        // (some waits have no end of their own: a phone's socket that closes)
const statusOf = async (url) => (await fetch(url, { headers: { connection: 'close' } })).status;

test('a START whose room cannot be made: the lobby and its code are there again; where nobody asks for that, the code is gone as ever', async () => {
  let good = false;
  const made = [];
  const start = async (back, at) => {
    const mm = new HostMatchmaker(async (c) => (made.push(c), good), () => 1e6, { back });
    const { code } = await mm.ask(askOf(at, { code: 'new' }));
    for (const i of [1, 2, 3]) await mm.ask(askOf(at + i, { code, team: i & 1 }));
    return { mm, code, me: (i, o = {}) => mm.ask(askOf(at + i, { code, ...o })) };
  };
  const wait = { ok: true, wait: true, retry_ms: 2000 };
  const a = await start(true, 10);
  assert.deepEqual(await a.me(0, { start: true }), wait, 'the owner is asked to come again');
  assert.deepEqual(a.mm.stats(), { waiting: {}, codes: 1, seats: 0 });
  const lobby = await a.me(1);
  assert.deepEqual([lobby.code, lobby.owner, lobby.members.map((m) => [m.name, m.team, m.owner])],
    [a.code, false, [['p10', 0, true], ['p11', 1, false], ['p12', 0, false], ['p13', 1, false]]]);

  // while the room is being made one of them goes elsewhere: he is not in the lobby that comes back
  let failed = null;
  a.mm.makeRoom = () => new Promise((r) => { failed = () => r(false); });
  const starts = a.me(0, { start: true });
  assert.deepEqual(await a.me(2), wait, 'the others wait for the room');
  assert.equal((await a.mm.ask(askOf(13, { q: 'other', mode: 2 }))).waiting, 1);
  failed();
  assert.deepEqual(await starts, wait);
  assert.deepEqual((await a.me(1)).members.map((m) => m.name), ['p10', 'p11', 'p12']);
  assert.deepEqual(a.mm.stats(), { waiting: { '2:n': 1 }, codes: 1, seats: 0 });

  // his next START, with room: everybody has his seat, and nothing is kept
  good = true;
  a.mm.makeRoom = async (c) => (made.push(c), good);
  const seat = await a.me(0, { start: true });
  assert.deepEqual([seat.ok, seat.slot, (await a.me(1)).room, a.mm.mm.starting.size], [true, 0, seat.room, 0]);
  assert.deepEqual(made.at(-1).players.map((p) => p.account), [acc(10), acc(11), acc(12)]);
  assert.deepEqual(await a.me(9), { ok: false, err: 'code' }, 'the code is gone');

  // the owner himself has gone elsewhere: the lobby ends with him, as ever
  good = false;
  const b = await start(true, 30);
  b.mm.makeRoom = () => new Promise((r) => { failed = () => r(false); });
  const other = b.me(0, { start: true });
  await b.mm.ask({ account: acc(30), leave: true });
  failed();
  await other;
  assert.deepEqual([await b.me(1), b.mm.stats().codes, b.mm.mm.starting.size], [{ ok: false, err: 'code' }, 0, 0]);

  // one process, and Cloudflare: nobody asks for it
  const c = await start(undefined, 50);
  assert.deepEqual(await c.me(0, { start: true }), wait);
  assert.deepEqual(await c.me(0, { start: true }), { ok: false, err: 'code' });
  assert.deepEqual([await c.me(1), c.mm.stats()], [{ ok: false, err: 'code' }, { waiting: {}, codes: 0, seats: 0 }]);
});

/** A phone's message as a frame of its own (masked with zeros), for a socket without a WebSocket client. */
function frame(msg) {
  const body = encodeClient(msg), long = body.length > 125;
  const head = Buffer.alloc(long ? 8 : 6);
  head[0] = 0x82;
  head[1] = 0x80 | (long ? 126 : body.length);
  if (long) head.writeUInt16BE(body.length, 2);
  return Buffer.concat([head, body]);
}

/** The first message after the 101 on a knock()'s socket, decoded (null: not all of it has come). */
function firstOf(k) {
  const b = k.bytes.subarray(k.bytes.indexOf('\r\n\r\n') + 4);
  if (b.length < 2) return null;
  const at = b[1] === 126 ? 4 : 2, n = b[1] === 126 ? b.readUInt16BE(2) : b[1];
  return b.length < at + n ? null : decodeServer(new Uint8Array(b.subarray(at, at + n)));
}

const hello = (t) => ({ type: CT.HELLO, proto: 1, numbers: NUMBERS_V, ticket: t });

/** A machine that is not started: no process, no port, nothing that happens by itself. */
function asleep(log = assert.fail, more = {}) {
  const env = { MATCH_PROCS: '1', MATCH_DB: ':memory:', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY, ...more };
  return new Machine(configOf(env), env, { log });
}

test('the machine\'s clock is set back an hour: a phone it has seen comes in as ever, and who went away is forgotten', async (t) => {
  const m = asleep(), { hrtime } = process, before = Date.now();
  assert.equal(m.addresses.take('203.0.113.7'), null);
  assert.equal((await m.desk.ask(askOf(1))).wait, true);
  t.mock.method(Date, 'now', () => before - 3600000);
  assert.equal(m.addresses.take('203.0.113.7'), null, 'it does not wait at the door for an hour');
  t.mock.method(process, 'hrtime', () => {
    const [s, ns] = hrtime();
    return [s + MM.STALE_MS / 1000, ns];
  });
  assert.equal((await m.desk.ask(askOf(2))).wait, true);
  assert.deepEqual(m.desk.stats().waiting, { '1:n': 1 }, 'he is not matched with somebody who is gone');
});

test('the parent\'s own numbers: 10 looks for a process, 30 for one that starts, 1,024 in a list, 512 held, a line every 60 looks', async () => {
  const { LOOK_MS, MAKE_MS, HOLD_MS, LISTEN_MS, STOP_MS } = MACHINE;
  assert.deepEqual([LOOK_MS, MAKE_MS, HOLD_MS, LISTEN_MS, STOP_MS], [1000, 1000, 3000, 5000, 4000], 'and its times, as the design has them');
  const lines = [], killed = [];
  const m = asleep((l) => lines.push(l)), [p] = m.procs;
  p.child = { kill: (signal) => killed.push(signal), send: () => {} };
  // how many looks until it is ended; heard: whether it says a word before each of them
  const looks = (heard) => {
    p.quiet = killed.length = 0;
    let n = 0;
    for (; !killed.length && n < 100; n++) {
      if (heard) p.said({ t: 'load', outbox: 0 });
      m._look();
    }
    return n;
  };
  const get = async (path) => {
    let status = 0;
    await m._request({ url: path, method: 'GET' }, { writeHead: (s) => { status = s; }, end() {} }, { log: assert.fail });
    return status;
  };
  assert.equal(looks(false), 30, 'it starts, and says nothing');
  assert.deepEqual([await get('/'), m.blind], [503, 30], 'no process ready for 30 looks');
  m.blind = 29;
  assert.equal(await get('/'), 404, 'not yet');
  p.ready = p.on = true;
  assert.equal(looks(false), 10, 'it says nothing any more');
  assert.equal(looks(true), 100, 'it speaks');
  p.way = { looks: 0 };
  assert.equal(looks(true), 10, 'it speaks, and takes no socket');

  const answers = [];
  const phone = () => ({ socket: { end: (text) => answers.push(text.split('\r\n')[0]), destroy() {} }, gone() {} });
  for (let i = 0; i < 1024; i++) p.take(phone());
  assert.deepEqual([p.list.length, answers.length], [1024, 0]);
  p.take(phone());
  assert.deepEqual([p.list.length, answers.splice(0)], [1024, ['HTTP/1.1 503 Service Unavailable']]);
  for (let i = 0; i < 512; i++) m._hold(phone());
  assert.deepEqual([m.held.size, answers.length], [512, 0]);
  m._hold(phone());
  assert.deepEqual([m.held.size, answers.splice(0)], [512, ['HTTP/1.1 503 Service Unavailable']]);

  Object.defineProperty(m.server, 'listening', { value: true });
  p.way = null;
  m.last = m._states();
  lines.length = 0;
  for (let i = 0; i < 59; i++) m._look();
  assert.equal(lines.filter((l) => l.startsWith('wa-match: 1 process, ')).length, 0);
  m._look();
  assert.equal(lines.filter((l) => l.startsWith('wa-match: 1 process, ')).length, 1, 'nothing changed for 60 looks');
  p.child = null;
  await m.stop();
  assert.deepEqual([m.held.size, p.list.length, answers.length], [0, 0, 1536], 'all of them are told to come again');
});

test('a process that is gone is not ready, though "ready" was its last word: its phones wait until it is back', async () => {
  const m = asleep(() => {}), [p] = m.procs;
  p.child = { kill() {}, send: assert.fail };
  p.exit = 'SIGKILL';                                                   // (its end may be told first, its last words after it)
  p.said({ t: 'ready', ipc: 1, ver: '1.2', rooms: ['q-1'], done: [], outbox: 0 });
  p.ended();
  clearTimeout(p.timer);                                                // (it is about to start again)
  assert.deepEqual([p.ready, p.on, p.state, p.starting], [false, false, 'start', true]);
  assert.equal(m._route({ id: 'q-1', socket: {}, gone: assert.fail }), false, 'no phone goes to a process that is not there');
  await m.stop();
});

test('a fault in the parent while a phone comes in: it is cut, and its address is not counted any more', async () => {
  const lines = [], m = asleep((l) => lines.push(l)), [p] = m.procs;
  m.where.set('q-1', p);
  p.ready = p.named = true;
  p.send = () => { throw new Error('a fault of the test'); };
  let cut = 0;
  const socket = { on() {}, destroy: () => { cut++; }, destroyed: false };
  const headers = { upgrade: 'websocket', connection: 'Upgrade', 'sec-websocket-version': '13', 'sec-websocket-key': 'dGhlIHNhbXBsZSBub25jZQ==' };
  m.server.emit('upgrade', { url: '/v1/match/q-1', method: 'GET', headers, socket: { remoteAddress: '127.0.0.1' } }, socket, Buffer.alloc(0));
  assert.deepEqual([lines.length, cut > 0, m.addresses.open, m.addresses.by.get('127.0.0.1').open], [1, true, 0, 0]);
  assert.match(lines[0], /^wa-match: the parent failed: Error: a fault of the test/);
  p.ended();                                                            // (it still had that phone in its books)
  clearTimeout(p.timer);
  assert.deepEqual([m.addresses.open, m.addresses.by.get('127.0.0.1').open], [0, 0], 'counted out once');
});

test('a new search needs room also beside who gathers for a BR, and beside the matches of old files', async () => {
  const m = asleep(assert.fail, { MATCH_PROCS: '2' }), [a, b] = m.procs;
  for (const p of [a, b]) Object.assign(p, { ready: true, named: true, on: true, sum: 48 });
  const search = async (i, mode = MODE.SOLO) => {
    const r = await m.desk.ask(askOf(i, { mode, q: `${m.desk.n}` }));
    await m.desk.ask({ account: acc(i), leave: true });
    return r.wait ? 'waits' : r.err;
  };
  // 50 wait for a BR: only one of the two has room for theirs (19 % of a core), and keeps it
  b.sum = 68;
  assert.equal(await search(1), 'waits', 'nobody waits for a BR yet');
  for (let i = 0; i < 50; i++) assert.equal((await m.desk.ask(askOf(100 + i, { mode: MODE.BR }))).wait, true);
  assert.deepEqual([await search(1), await search(2, MODE.BR)], ['full', 'waits']);
  b.sum = 60;
  assert.equal(await search(1), 'waits', 'a small room fits into the other one');
  for (let i = 0; i < 50; i++) await m.desk.ask({ account: acc(100 + i), leave: true });
  // an old file's process takes no new room, and what it still has counts: 48 + 48 + 60 of 2 x 70
  b.sum = 48;
  const old = Object.assign(new a.constructor(m, 5, ':memory:', true), { ready: true, named: true, sum: 40, rooms: 10 });
  m.procs.push(old);
  assert.equal(await search(1), 'waits', '136 + 4');
  old.sum = 41;
  assert.equal(await search(1), 'full');
});

test('what a process gets of the settings: its own file, the keys, where wa-api is, its name and the hidden numbers; nothing else', () => {
  const MATCH_DB = join(folder(), 'match.db'), warned = [];
  const more = { MATCH_NAME: 'one', ROOM_LIMITS: '{"HOLD_MS":1}', MATCH_API_URL: 'http://127.0.0.1:1/', PORT: '0', MATCH_FULL_AT: '50', OTHER: 'x' };
  const of = (o) => {
    const m = asleep((l) => warned.push(l), { MATCH_PROCS: '2', MATCH_DB, ...o });
    return m.procs.map((p) => m.envOf(p));
  };
  const keys = { MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY };
  const want = { MATCH_API_URL: 'http://127.0.0.1:1', MATCH_NAME: 'one', ROOM_LIMITS: '{"HOLD_MS":1}', ...keys };
  assert.deepEqual(of(more), [{ MATCH_DB, ...want }, { MATCH_DB: fileOf(MATCH_DB, 1), ...want }]);
  // the shared key, while this host has none of its own
  assert.deepEqual(of({ MATCH_SERVER_KEY_NODE: undefined, MATCH_SERVER_KEY: SERVER_KEY })[0], { MATCH_DB, ...keys });
});

test('while it stops: an ask and a phone hear 503, and nobody waits, has a seat or is counted', async (t) => {
  const m = asleep();
  for (const p of m.procs) p.ready = p.named = p.on = true;               // (it would take asks, and tell a phone that a room is gone)
  t.after(() => m.server.close());
  await new Promise((ok) => m.server.listen(0, '127.0.0.1', ok));
  const { port } = m.server.address();
  m.stopping = true;
  assert.deepEqual(await ask(`http://127.0.0.1:${port}`, askOf(1)), { status: 503, body: { ok: false, err: 'off' } });
  assert.equal((await knock(port, 'q-1')).status, 503);
  assert.deepEqual([m.desk.stats(), m.addresses.open, m.held.size], [{ waiting: {}, codes: 0, seats: 0 }, 0, 0]);
});

describe('matches on several processes', together, () => {
  test('a room process and its parent, word by word: a room only in time, a phone only once the parent has let go of it, no end but the parent\'s', async (own) => {
    const dir = folder();
    const r = roomProcess(dir);
    assert.deepEqual(await r.hear('ready'), { t: 'ready', ipc: 1, ver: `1.${NUMBERS_V}`, rooms: [], done: [], outbox: 0 });
    r.tell({ t: 'make', n: 1, until: clock() - 1, config: config('q-late') });          // (it slept: nobody waits for this room)
    assert.deepEqual(await r.hear('made'), { t: 'made', n: 1, ok: false });
    assert.deepEqual(r.said.slice(0, 2).map((m) => m.t), ['ready', 'load'], 'how loaded it is, at once');
    const next = async (m) => (await until(() => r.said.length > r.said.indexOf(m) + 1, 'and its load'), r.said[r.said.indexOf(m) + 1]);
    let load = await next(r.of('made')[0]);
    assert.deepEqual([load.t, load.rooms, load.sum], ['load', 0, 0]);
    assert.deepEqual(Object.keys(load), ['t', 'busy', 'late', 'worst', 'p99', 'skipped', 'sum', 'own', 'rooms', 'players', 'mb', 'outbox']);
    r.tell({ t: 'make', n: 2, until: clock() + 60000, config: config('q-one') });
    assert.deepEqual(await r.hear('made', 2), { t: 'made', n: 2, ok: true });
    load = await next(r.of('made')[1]);
    assert.deepEqual([load.t, load.rooms, load.sum], ['load', 1, 4]);
    const from = r.said.length;
    for (let i = 0; i < 5; i++) r.tell({ t: 'make', n: 20 + i, until: clock() + 60000, config: config('q-one') });
    await r.hear('made', 7);
    const last = r.said.indexOf(r.of('made')[6]);
    await next(r.of('made')[6]);
    assert.deepEqual(r.said.slice(from, last + 2).filter((m, i, all) => m.t === 'made' || all[i - 1]?.t === 'made').map((m) => m.t), Array(5).fill(['made', 'load']).flat(),
      'its load comes with each answer, not a second later');

    // a phone: this test's own server takes it in as the parent does
    let n = 2;
    const addresses = new AddressLimits(NODE, Date.now);
    const server = serverOf(NODE, () => {}, (req, socket, head) => {
      const at = door(req, socket, addresses, false);
      r.tell({ t: 'sock', n: ++n, room: at.id, accept: at.accept, head: head.toString('base64') }, socket);
    });
    own.after(() => server.close());
    await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
    const t = await ticket('q-one', 1, 0);
    const k = knocking(server.address().port, 'q-one', { then: frame(hello(t)) });
    assert.deepEqual(await r.hear('got'), { t: 'got', n: 3 });
    await sleep(200);
    assert.equal(k.bytes.length, 0, 'not a byte before "free"');
    r.tell({ t: 'free', n: 3 });
    assert.equal((await k.answer).status, 101);
    await until(() => firstOf(k), 'heard, and answered');
    assert.deepEqual([firstOf(k).type, firstOf(k).you], [S.WELCOME, 0]);
    k.socket.destroy();
    assert.deepEqual(await r.hear('gone'), { t: 'gone', n: 3 });
    r.tell({ t: 'sock', n: 9, room: 'q-one', accept: '', head: '' });                    // (a phone that hung up on its way)
    assert.deepEqual([await r.hear('got', 2), await r.hear('gone', 2)], [{ t: 'got', n: 9 }, { t: 'gone', n: 9 }]);
    r.tell({ t: 'free', n: 9 });

    // the signals of the whole container are the parent's business
    for (const s of ['SIGTERM', 'SIGINT']) signal(r.child.pid, s);
    r.tell({ t: 'make', n: 4, until: clock() + 60000, config: config('q-two') });
    assert.equal((await r.hear('made', 8)).ok, true);
    // the parent is gone: the rooms are saved, and the process ends
    r.child.disconnect();
    assert.equal(await r.ended, 0);
    const again = roomProcess(dir);
    assert.deepEqual((await again.hear('ready')).rooms.sort(), ['q-one', 'q-two']);
    again.tell({ t: 'stop' });
    assert.equal(await again.ended, 0);
  });

  test('8 matches on 3 processes: the parent stands still for 3 s (SIGSTOP) and no phone misses a snapshot', async () => {
    const h = await parent({ procs: 3 });
    const ms = await matches(h, 100, 8);
    const { pids, rooms } = await h.who();
    assert.deepEqual(pids, childrenOf(h.pid), 'three processes, all its own');
    const of = [0, 0, 0];
    for (const m of ms) of[rooms[m.room]]++;
    assert.deepEqual(of.sort(), [2, 3, 3], 'each process has its share');
    await Promise.all(ms.map((m) => play(h, m)));
    const phones = ms.flatMap((m) => m.phones);
    await freeze(h.pid);
    const from = phones.map((p) => p.got.length), t0 = clock();
    await until(() => clock() - t0 >= 3000 && phones.every((p, i) => ticksOf(p, from[i]).length >= 90), '3 s of snapshots while the parent stands still');
    assert.equal(stateOf(h.pid), 'T');
    signal(h.pid, 'SIGCONT');
    for (const p of phones) {
      const ticks = ticksOf(p).slice(1);                     // (the first one comes with the WELCOME, at any tick)
      assert.deepEqual([...new Set(ticks.slice(1).map((x, i) => x - ticks[i]))], [2], 'every second tick, none missed');
      assert.equal(p.code, null);
    }
    const { procs } = await h.state();
    assert.deepEqual(procs.map((p) => [p.state, p.deaths]), [['on', 0], ['on', 0], ['on', 0]]);
    assert.equal(procs.reduce((n, p) => n + p.players, 0), 16);
  });

  test('the 601st socket of one address gets 429 whatever process the others are in', async () => {
    const h = await machine({ limits: { ...NODE, BURST: 700 } });
    const ids = Array.from({ length: 21 }, (_, i) => `q-${i}`);
    for (const id of ids) assert.equal(await h.m.desk.make(config(id)), true);
    assert.deepEqual(h.m.procs.map((p) => p.rooms), [7, 7, 7]);
    const open = [];
    for (let i = 0; i < 600; i++) open.push(knock(h.port, ids[i % 21], { from: '203.0.113.7' }));
    const in600 = await Promise.all(open);
    assert.deepEqual([...new Set(in600.map((k) => k.status))], [101]);
    assert.deepEqual([h.m.addresses.open, h.m.addresses.by.get('203.0.113.7').open], [600, 600]);
    for (const id of [ids[0], ids[1], ids[2], 'q-nobody']) assert.equal((await knock(h.port, id, { from: '203.0.113.7' })).status, 429);
    assert.equal((await knock(h.port, ids[0], { from: '203.0.113.8' })).status, 101, 'another address');
    in600[4].socket.destroy();
    await until(() => h.m.addresses.by.get('203.0.113.7').open === 599, 'one of them has gone, and its process said so');
    assert.equal((await knock(h.port, ids[7], { from: '203.0.113.7' })).status, 101, 'its place is free');
    for (const k of in600) k.socket.destroy();
  });

  test('a phone that speaks at the 101 is heard', async () => {
    const h = await machine({ procs: 2 });
    const ms = await matches(h, 200, 2);
    assert.deepEqual(h.m.procs.map((p) => p.rooms), [1, 1]);
    // each of them comes 20 times with its ticket, its HELLO in the same moment as the 101 is there
    await Promise.all(ms.flatMap((m) => m.by.map(async (i, slot) => {
      const t = await ticket(m.room, i, slot);
      for (let k = 0; k < 20; k++) {
        const one = await knock(h.port, m.room, { then: frame(hello(t)) });
        assert.equal(one.status, 101);
        await until(() => firstOf(one) || one.closed, 'an answer');
        assert.deepEqual([firstOf(one).type, firstOf(one).you], [S.WELCOME, slot]);
        one.socket.destroy();
      }
    })));
  });

  test('what comes together with the request is heard, up to 4,096 bytes; more is a 400; too many who wait for one process: a 503', async () => {
    const h = await machine({ procs: 1, numbers: { LIST: 2 } });
    const [m] = await matches(h, 240, 1);
    const first = frame(hello(await ticket(m.room, m.by[1], 1)));
    const behind = (n) => {                                             // (its HELLO, then pongs nobody asked for)
      let all = first;
      while (all.length < n) {
        const left = n - all.length, k = left <= 131 ? left : Math.min(131, left - 6);
        all = Buffer.concat([all, Buffer.from([0x8a, 0x80 | (k - 6), 0, 0, 0, 0]), Buffer.alloc(k - 6)]);
      }
      return all;
    };
    const one = await knock(h.port, m.room, { behind: behind(4096) });
    assert.equal(one.status, 101);
    await until(() => firstOf(one) || one.closed, 'an answer');
    assert.deepEqual([firstOf(one).type, firstOf(one).you], [S.WELCOME, 1]);
    assert.equal((await knock(h.port, m.room, { behind: behind(4097) })).status, 400);
    assert.equal(h.m.addresses.open, 1, 'and does not count any more');

    const { pid } = h.m.procs[0].child;
    await freeze(pid);
    const three = Array.from({ length: 3 }, () => knocking(h.port, m.room));
    await until(() => h.m.procs[0].way && h.m.procs[0].list.length === 2, 'one on its way, two wait');
    const more = await knock(h.port, m.room);
    assert.equal(more.status, 503);
    assert.match(more.bytes.toString(), /\r\nretry-after: 1\r\n/i);
    assert.equal(h.m.addresses.open, 4);
    signal(pid, 'SIGCONT');
    assert.deepEqual((await Promise.all(three.map((k) => k.answer))).map((k) => k.status), [101, 101, 101]);
  });

  test('no key, ticket, address or account in a line or in /state', async () => {
    const h = await parent({ procs: 2 });
    const [m] = await matches(h, 300, 1);
    await play(h, m);
    await seat(h, askOf(310, { paid: paidOf(paidId(5), 310) }));
    await ask(h.url, askOf(320));                                     // (one who waits)
    await ask(h.url, askOf(321), { key: 'x'.repeat(40) });            // (a wrong signature)
    await ask(h.url, { account: acc(322) });
    const far = await knock(h.port, m.room, { from: '203.0.113.7' });
    assert.equal(far.status, 101);
    const { pids } = await h.who();
    const states = [await h.state()];
    signal(pids[0], 'SIGKILL');
    await until(() => h.lines.some((l) => l.includes('process 0 is back')), 'its process is back');
    states.push(await h.state());
    await until(() => h.lines.some((l) => l.endsWith('; 1 deaths')), 'the line of the log says so');
    signal(h.pid, 'SIGTERM');
    assert.equal(await h.ended, 0);
    const text = `${h.lines.join('\n')}\n${states.map((s) => JSON.stringify(s)).join('\n')}`;
    for (const secret of [TICKET_KEY, SERVER_KEY, ...m.tickets, '203.0.113.7', acc(300), m.room, paidId(5)]) assert.ok(!text.includes(secret), 'not said');
    assert.doesNotMatch(text, /[0-9a-f]{16}/, 'nothing that looks like an account or a room');
    assert.equal(text.match(/\d+\.\d+\.\d+\.\d+/g).join(), '127.0.0.1', 'one address: its own');
    // /state: these fields, and numbers
    for (const s of states) {
      assert.deepEqual(Object.keys(s), ['v', 'commit', 'up_s', 'full_at', 'duel_gun', 'waiting', 'codes', 'seats', 'procs']);
      assert.deepEqual([s.v, s.commit, s.full_at, s.duel_gun, s.waiting], [1, '', 70, 'pick', { '1:n': 1 }]);
      for (const p of s.procs) {
        const { n, commit, ver, state, ...numbers } = p;
        assert.deepEqual([commit, ver], ['', `1.${NUMBERS_V}`]);
        assert.ok(['start', 'on', 'late', 'drain'].includes(state));
        assert.deepEqual(Object.keys(numbers), ['rooms', 'players', 'busy', 'late', 'worst', 'skipped', 'mb', 'outbox', 'up_s', 'deaths']);
        for (const x of Object.values(numbers)) assert.equal(typeof x, 'number');
      }
    }
    assert.deepEqual(states.map((s) => s.procs.map((p) => p.deaths)), [[0, 0], [1, 0]]);
    // the line of the log, at each change: its form
    for (const l of h.lines.filter((x) => / processes, /.test(x))) {
      assert.match(l, /^wa-match: 2 processes, \d+ rooms, \d+ players; busy \d+ \d+ %, late \d+\.\d \d+\.\d %; \d+ wait; [01] deaths$/);
    }
  });

  test('machine.js read and not asked does nothing: no process, no timer, no listener, no word', async () => {
    const js = (file) => JSON.stringify(new URL(`../src/node/${file}`, import.meta.url).href);
    const look = `const at = () => JSON.stringify([process.eventNames().map((n) => [String(n), process.listenerCount(n)]), process.getActiveResourcesInfo()]);
      await import(${js('server.js')});
      const before = at();
      await import(${js('machine.js')});
      const after = at();
      console.log(before === after ? 'as before' : before + ' -> ' + after);`;
    const r = await promisify(execFile)(process.execPath, ['--disable-warning=ExperimentalWarning', '--input-type=module', '-e', look], { timeout: WAIT_MS });
    assert.deepEqual(r, { stdout: 'as before\n', stderr: '' }, 'and it ends by itself');
  });

  test('MATCH_PROCS unset: no child process, /state is a 404, a START that fails is as today', async () => {
    // main.js as the container starts it (--import: an argument of the parent's own)
    const main = (MATCH_PROCS) => parent({ main: MAIN, execArgv: ['--import', 'data:text/javascript,'], env: { MATCH_PROCS } });
    const [none, empty, two] = await Promise.all([main(undefined), main(''), main('2')]);
    for (const h of [none, empty]) {
      assert.deepEqual([childrenOf(h.pid), h.lines.filter((l) => /machine/.test(l))], [[], []]);
      assert.equal(await statusOf(`${h.url}/state`), 404);
      assert.match(h.lines.at(-1), /^wa-match: listening on 127\.0\.0\.1 port \d+; 0 rooms restored; DUEL_GUN=pick$/);
      assert.ok((await seat(h, askOf(400, { paid: paidOf(paidId(9), 400) }))).room);
    }
    // (on a machine at its limit its first count of how busy it is can come behind that line)
    assert.match(two.lines.filter((l) => !/^wa-match: 2 processes, /.test(l)).at(-1), /^wa-match: machine on 127\.0\.0\.1 port \d+; 2 processes; 0 rooms restored; DUEL_GUN=pick$/);
    const [a, b] = childrenOf(two.pid).map((pid) => (what) => readFileSync(`/proc/${pid}/${what}`, 'utf8').split('\0').filter(Boolean));
    for (const of of [a, b]) {
      assert.deepEqual(of('cmdline').slice(1), ['--disable-warning=ExperimentalWarning', RUN], 'a process has nothing of the parent\'s own arguments');
      const names = of('environ').map((v) => v.slice(0, v.indexOf('='))).filter((k) => !k.startsWith('NODE_CHANNEL_'));
      assert.deepEqual(names.sort(), ['MATCH_DB', 'MATCH_SERVER_KEY_NODE', 'MATCH_TICKET_KEY'], 'and of its settings what it needs');
    }
    assert.equal((await two.state()).procs.length, 2);
    for (const h of [none, empty, two]) {
      const of = childrenOf(h.pid);
      signal(h.pid, 'SIGTERM');
      assert.deepEqual([await h.ended, of.filter(lives)], [0, []]);
    }

    // a START whose room is not made, in one process: its code is gone
    const one = await startHost();
    try {
      const { code } = (await ask(one.url, askOf(410, { code: 'new' }))).body;
      await ask(one.url, askOf(411, { code, team: 1 }));
      one.host.mm.makeRoom = () => false;
      assert.equal((await ask(one.url, askOf(410, { code, start: true }))).body.wait, true);
      assert.deepEqual((await ask(one.url, askOf(410, { code, start: true }))).body, { ok: false, err: 'code' });
    } finally {
      await one.host.stop();
    }
  });

  test('the line of the log comes at a change, and again every so many looks', async () => {
    const h = await machine({ procs: 1, numbers: { LOOK_MS: 20, HUNG: 1e9, HUNG_START: 1e9, SAY: 5 } });
    const [p] = h.m.procs, lines = () => h.logged.filter((l) => l.startsWith('wa-match: 1 process, '));
    await until(() => lines().length >= 3, 'nothing changes, and it comes');
    assert.match(lines()[0], /^wa-match: 1 process, 0 rooms, 0 players; busy \d+ %, late \d+\.\d %; 0 wait; 0 deaths$/);
    h.m.numbers.SAY = 1e9;
    signal(p.child.pid, 'SIGKILL');
    await until(() => p.deaths === 1 && p.ready, 'it is back');
    await until(() => lines().at(-1).endsWith('; 1 deaths'), 'said at once');
  });

  test('MATCH_PROCS: 1 to 32, or auto; anything else ends the start', () => {
    const none = configOf({});
    assert.ok(!('procs' in none));
    assert.deepEqual(configOf({ MATCH_PROCS: '' }), none);
    for (const n of ['1', '3', '32']) assert.deepEqual(configOf({ MATCH_PROCS: n }), { ...none, procs: Number(n) });
    const cores = availableParallelism();
    assert.equal(configOf({ MATCH_PROCS: 'auto' }).procs, cores < 3 ? 1 : Math.min(32, Math.floor((3 * cores) / 4)), 'three quarters of the cores');
    for (const wrong of ['0', '33', '-1', '1.5', 'two', ' 2', '100', 'AUTO']) assert.throws(() => configOf({ MATCH_PROCS: wrong }), /MATCH_PROCS/);
  });
});

/** Every snapshot of these phones came: every second tick, from their second snapshot on. */
function noneMissed(phones) {
  for (const p of phones) {
    const ticks = ticksOf(p).slice(1);
    assert.deepEqual([...new Set(ticks.slice(1).map((x, i) => x - ticks[i]))], [2]);
    assert.equal(p.code, null, 'its socket is open');
  }
}

describe('a process dies, hangs or starts', together, () => {
  test('a killed process: its phones are back with the same ticket, the others skip no tick, who waits keeps his place', async () => {
    const h = await machine();
    const ms = await matches(h, 500, 3);
    await Promise.all(ms.map((m) => play(h, m)));
    const [dead, ...others] = ms, p = h.m.where.get(dead.room), { pid } = p.child;
    assert.deepEqual(h.m.procs.map((x) => x.rooms), [1, 1, 1]);
    const first = seat(h, askOf(590));                                 // (he goes on asking all the time)
    await until(() => h.m.desk.stats().waiting['1:n'] === 1, 'one waits');
    const place = () => h.m.desk.mm.mm.buckets.get('1:n').get(acc(590)).since;
    const since = place();

    signal(pid, 'SIGKILL');
    await Promise.all(dead.phones.map((x) => x.closed));
    const again = await Promise.all(dead.tickets.map((t) => back(h, dead.room, t)));
    assert.deepEqual(again.map((x) => x.last(S.WELCOME).you), [0, 1], 'their slots, with the tickets they had');
    assert.deepEqual([h.m.where.get(dead.room).n, p.deaths, p.child.pid === pid], [p.n, 1, false], 'the same process, started again');
    const from = again.map((x) => x.got.length);
    await until(() => again.every((x, i) => ticksOf(x, from[i]).length > 30), 'their match goes on');
    noneMissed(others.flatMap((m) => m.phones));
    assert.deepEqual(h.m.procs.filter((x) => x !== p).map((x) => x.deaths), [0, 0]);
    await until(() => h.m.addresses.open === 6, 'the sockets that died with it are not counted any more');

    assert.equal(place(), since, 'he waits since then');
    const second = await seat(h, askOf(591));
    assert.equal((await first).room, second.room, 'and plays the next one who comes');
    assert.ok(h.logged.some((l) => l === `wa-match: process ${p.n} ended (SIGKILL), 1 rooms: again in 250 ms`), h.logged.join('\n'));
    assert.ok(h.logged.includes(`wa-match: process ${p.n} is back: 1 rooms`));
  });

  test('a hung process is killed', async () => {
    const h = await machine({ procs: 2, numbers: { LOOK_MS: 1000, HUNG: 1e9 } });
    const ms = await matches(h, 600, 2);
    await Promise.all(ms.map((m) => play(h, m)));
    const p = h.m.where.get(ms[0].room), other = h.m.procs.find((x) => x !== p), { pid } = p.child;
    await freeze(pid);
    await until(() => p.quiet >= 3, 'three looks without a word');
    const more = await matches(h, 620, 2);
    assert.deepEqual(more.map((m) => h.m.where.get(m.room).n), [other.n, other.n], 'no new room there');
    assert.equal(p.deaths, 0, 'not ended yet');
    h.m.numbers.HUNG = Math.max(MACHINE.HUNG, p.quiet + 2);             // (those two matches may have taken long here)
    await Promise.all(ms[0].phones.map((x) => x.closed));
    assert.ok(h.logged.includes(`wa-match: process ${p.n} does not answer: it is ended`));
    const again = await Promise.all(ms[0].tickets.map((t) => back(h, ms[0].room, t)));
    assert.deepEqual(again.map((x) => x.last(S.WELCOME).you), [0, 1]);
    assert.deepEqual([lives(pid), p.deaths, other.deaths], [false, 1, 0]);
  });

  test('a parent that stood still for 12 s kills nobody', async () => {
    const h = await parent({ numbers: { LOOK_MS: 1000 } });
    const { pids } = await h.who();
    await freeze(h.pid);
    await sleep(12000);
    signal(h.pid, 'SIGCONT');
    const { up_s: up } = await h.state();
    let now;                                                            // (asked one after the other: no ask is open when this test ends)
    do {
      await sleep(100);
      now = await h.state();
    } while (now.up_s < up + 3);                                        // (it has looked at them again and again)
    assert.deepEqual(now.procs.map((p) => [p.state, p.deaths]), [['on', 0], ['on', 0], ['on', 0]]);
    assert.deepEqual((await h.who()).pids, pids);
  });

  test('40 sends to a dead process: the parent goes on', async () => {
    const h = await machine({ procs: 2 });
    const p = h.m.procs[0], { pid } = p.child;
    signal(pid, 'SIGKILL');
    while (!dead(pid));                                                 // (and this process has not heard it yet)
    for (let i = 0; i < 40; i++) p.send({ t: 'make', n: -1 - i, until: 0, config: {} });
    await until(() => p.deaths === 1 && p.ready, 'it is back');         // (an error nobody takes would fail this test here)
    assert.equal(h.logged.filter((l) => l.startsWith('wa-match: process 0 is not reached: ')).length, 1, 'said once');
    const more = await matches(h, 640, 2);
    assert.deepEqual(more.map((m) => h.m.where.get(m.room).n).sort(), [0, 1]);
  });

  test('60 sockets wait for a process that dies: none stays open, their addresses are free again', async () => {
    const h = await machine({ procs: 2 });
    const [m] = await matches(h, 660, 1);
    const p = h.m.where.get(m.room), { pid } = p.child;
    await freeze(pid);
    const all = Array.from({ length: 60 }, (_, i) => knocking(h.port, m.room, { from: `203.0.113.${i % 5}` }));
    await until(() => p.list.length === 59 && p.way, 'one on its way, the others in the list');
    assert.equal(h.m.addresses.open, 60);
    signal(pid, 'SIGKILL');
    await until(() => all.every((k) => k.closed), () => `${all.filter((k) => !k.closed).length} of them are still open`);
    assert.deepEqual([...new Set(all.map((k) => k.status))], [0], 'cut, not answered: the phones come again');
    assert.deepEqual([h.m.addresses.open, [...h.m.addresses.by.values()].map((e) => e.open), p.list.length, p.socks.size, p.way], [0, [0, 0, 0, 0, 0], 0, 0, null]);
    const t = await ticket(m.room, m.by[0], 0);
    assert.equal((await back(h, m.room, t)).last(S.WELCOME).you, 0, 'and its room takes them again');
  });

  test('a room of a process that starts: held, then 503, never closed', async () => {
    const dir = folder();
    const first = await machine({ procs: 2, dir });
    const ms = await matches(first, 680, 2);
    const at = (n) => ms.find((m) => first.m.where.get(m.room).n === n);
    const here = at(0), late = at(1);
    late.tickets = await Promise.all(late.by.map((i, slot) => ticket(late.room, i, slot)));
    await first.stop();

    const hold = barrier(dir);
    tell(dir, { 1: { hold: true, until: hold.path } });
    const h = await machine({ procs: 2, dir, ready: false, numbers: { LISTEN_MS: 200, HELD: 3 } });
    await until(() => h.m.procs[0].ready, 'one of the two');
    await play(h, here);                                                // (its rooms are open)
    const knocked = clock();
    const three = await Promise.all([late.room, late.room, 'q-nobody'].map((room) => knock(h.port, room)));
    assert.ok(clock() - knocked >= 2900, 'held for 3 s');
    for (const k of three) {
      assert.match(k.bytes.toString(), /^HTTP\/1\.1 503 [^]*retry-after: 1\r\n/, 'come again: never "closed"');
    }
    h.m.numbers.HOLD_MS = WAIT_MS;                                      // (a busy computer starts a process slowly)
    const held = [late.room, late.room, 'q-nobody'].map((room) => knocking(h.port, room));
    await until(() => h.m.held.size === 3, 'three are held');
    assert.equal((await knock(h.port, late.room)).status, 503, 'one more than there is room for: at once');
    held[1].socket.destroy();
    hold.go();
    const [a, , nobody] = await Promise.all(held.map((k) => k.answer));
    assert.equal(a.status, 101, 'as soon as its process is ready');
    await until(() => firstOf(nobody), 'an answer');
    assert.deepEqual([nobody.status, firstOf(nobody)], [101, { type: S.KICK, reason: KICK.ROOM_CLOSED }], 'now it is known that nobody has it');
    a.socket.destroy();
    assert.equal((await back(h, late.room, late.tickets[0])).last(S.WELCOME).you, 0);

    // from now on a dead process holds up its own rooms' phones only
    const shut = barrier(dir);
    signal(h.m.procs[1].child.pid, 'SIGKILL');
    await until(() => h.m.procs[1].deaths === 1, 'it is dead');
    const own = knocking(h.port, late.room);
    const none = await knock(h.port, 'q-nobody');
    await until(() => firstOf(none), 'an answer at once');
    assert.equal(firstOf(none).reason, KICK.ROOM_CLOSED);
    assert.deepEqual([h.m.held.size, own.status], [1, 0]);
    shut.go();
    assert.equal((await own.answer).status, 101);
    own.socket.destroy();
  });

  test('a START that fails keeps its code', async () => {
    const h = await machine({ procs: 1, numbers: { MAKE_MS: 300 } });
    const { code } = (await ask(h.url, askOf(700, { code: 'new' }))).body;
    assert.match(code, /^[0-9]{6}$/);
    assert.equal((await ask(h.url, askOf(701, { code, team: 1 }))).body.members.length, 2);
    const { pid } = h.m.procs[0].child;
    await freeze(pid);
    assert.deepEqual((await ask(h.url, askOf(700, { code, start: true }))).body, { ok: true, wait: true, retry_ms: 2000 }, 'no room in time: come again');
    const lobby = (await ask(h.url, askOf(701, { code }))).body;
    assert.deepEqual([lobby.code, lobby.members.map((m) => m.name)], [code, ['p700', 'p701']], 'everybody is still in');
    h.m.desk.makeMs = WAIT_MS;
    signal(pid, 'SIGCONT');
    const [start, other] = await Promise.all([seat(h, askOf(700, { code, start: true })), seat(h, askOf(701, { code }))]);
    assert.deepEqual([start.slot, other.slot, other.room], [0, 1, start.room]);
    await until(() => h.m.desk.makes.size === 0, 'every make is answered');
    assert.deepEqual([h.m.where.size, h.m.procs[0].rooms], [1, 1], 'the room nobody waited for was not made');
  });

  test('a process that dies again and again: ever later, five times in a minute: after a minute; no process ready: GET / says so', async () => {
    const dir = folder();
    const die = barrier(dir);
    tell(dir, { all: { die: true, until: die.path } });
    const said = (h) => h.logged.map((l) => /^wa-match: process 0 ended \(exit 7\), 0 rooms: again in (\d+) ms$/.exec(l)?.[1]).filter(Boolean).map(Number);
    const a = await machine({ procs: 1, dir, ready: false, numbers: { AGAIN_MS: 20, LISTEN_MS: 10, LOOK_MS: 50, HUNG_START: 1e9, BLIND: 20 } });
    assert.equal(await statusOf(a.url), 404, 'as ever');
    await until(() => said(a).length === 5, 'five deaths');
    assert.deepEqual(said(a), [20, 40, 80, 160, 60000]);
    const [p] = (await a.state()).procs;
    assert.deepEqual([p.state, p.deaths, p.rooms], ['start', 5, 0]);
    assert.deepEqual((await ask(a.url, askOf(720))).body, { ok: false, err: 'full' }, 'nobody waits for it');
    await until(() => a.m.blind >= 20, 'not ready for so many looks');
    assert.equal(await statusOf(a.url), 503);
    const b = await machine({ procs: 1, dir, ready: false, numbers: { AGAIN_MS: 2, AGAIN_MAX_MS: 9, DEATHS: 9, LISTEN_MS: 10 } });
    assert.equal((await ask(b.url, askOf(721))).body.wait, true, 'it is just starting: he waits');
    await until(() => said(b).length >= 5, 'five deaths');
    assert.deepEqual(said(b).slice(0, 5), [2, 4, 8, 9, 9]);
    die.go();
    await until(() => b.m.procs[0].ready, 'and it is there');
    assert.equal((await b.state()).procs[0].state, 'on');
  });
});

/** A match ends: who has slot 1 leaves once its round has begun, and slot 0 wins. */
async function finish(m) {
  const [a, b] = m.phones;
  for (const p of m.phones) p.send({ type: CT.READY, ready: 1 });
  await until(() => a.last(S.ROUND)?.phase === PHASE.PREP, 'its round began');
  b.send({ type: CT.LEAVE });
  await until(() => a.last(S.RESULT), 'it is over');
  assert.equal(a.last(S.RESULT).winner, 0);
}

/** A process's file as the test writes it, a result of the match room in its outbox (due now). */
function fileWith(file, room, saves = 0) {
  const open = () => new NodeStore({ file, post: null, key: SERVER_KEY });
  let s = open();
  for (let i = 0; i < saves; i++) s.room(`${room}-${i}`).save({ x: 'y'.repeat(3000) });
  s.close();                                                            // (closed well: all of it is in the main file)
  s = open();
  s.outbox.add(resultReport('node', { room, mode: MODE.SOLO, winner: 0, reason: 0, players: [] }));
  return s;
}

/** The pages of its saves become rubbish; the newest report lies in the -wal alone, as a killed process leaves it. */
function brokenFile(file, room) {
  const s = fileWith(`${file}.made`, room, 12);
  for (const side of SIDE_FILES) copyFileSync(`${file}.made${side}`, file + side);
  s.close();
  for (const side of SIDE_FILES) rmSync(`${file}.made${side}`, { force: true });
  const fd = openSync(file, 'r+'), pages = statSync(file).size / 4096;
  for (let p = 4; p < pages; p++) writeSync(fd, Buffer.alloc(4096, 0x5a), 0, 4096, p * 4096);
  closeSync(fd);
}

/** The results wa-api has taken. */
const resultsAt = (wa) => wa.got.filter((r) => r.signed && r.report.kind === 'result' && r.status === 200).map((r) => r.report.id);

describe('the files of the processes', together, () => {
  test('from 3 processes to 1: nothing is lost', async () => {
    let status = 503;
    const wa = await api(() => status);
    const dir = folder(), env = { MATCH_API_URL: wa.url };
    tell(dir, { all: { linger: 200, retry: 200 } });
    const three = await machine({ dir, env });
    const ms = await matches(three, 800, 4);
    await Promise.all(ms.map((m) => play(three, m)));
    const in2 = ms.find((m) => three.m.where.get(m.room).n === 2), others = ms.filter((m) => m !== in2);
    await finish(in2);                                                  // (wa-api does not take its result yet)
    await until(() => three.m.procs[2].outbox === 1, 'it waits');
    await three.stop();
    for (const m of others) assert.deepEqual(await Promise.all(m.phones.map((p) => p.closed)), [1012, 1012], 'come back');
    assert.deepEqual(readdirSync(dir).filter((f) => f.endsWith('.db')).sort(), ['match.1.db', 'match.2.db', 'match.db']);

    const one = await machine({ procs: 1, dir, env });
    assert.deepEqual((await one.state()).procs.map((p) => [p.n, p.state]), [[0, 'on'], [1, 'drain'], [2, 'drain']]);
    await Promise.all(others.map((m) => play(one, m)));                 // (with the tickets they had)
    const more = await matches(one, 820, 3);
    assert.deepEqual(more.map((m) => one.m.where.get(m.room).n), [0, 0, 0], 'no new room in an old file');
    assert.deepEqual([one.m.procs.length, resultsAt(wa)], [3, []], 'an old one stays while it has a room, or a report wa-api did not take');
    status = 200;
    await Promise.all(others.map(finish));
    await until(() => one.m.procs.length === 1, 'the old ones have ended');
    assert.deepEqual((await one.state()).procs.map((p) => [p.n, p.state, p.deaths]), [[0, 'on', 0]]);
    assert.deepEqual(readdirSync(dir).filter((f) => /^match\.[12]\./.test(f)), [], 'and their files are gone');
    await until(() => ms.every((m) => resultsAt(wa).includes(`${m.room}:r`)), 'every result is with wa-api');
    assert.deepEqual(one.logged.filter((l) => l.includes('of an old file')).sort(), [1, 2].map((n) => `wa-match: process ${n}, of an old file, is done`));
  });

  test('MATCH_PROCS taken away too early: the one process names the files that still lie there', async () => {
    const dir = folder();
    for (const i of [1, 2]) fileWith(fileOf(join(dir, 'match.db'), i), `q-10${i}`).close();
    const linesOf = async (o) => {
      const logged = [];
      const host = await startNodeHost(configOf({ PORT: '0', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY, MATCH_API_URL: 'http://127.0.0.1:1', ...o }), (l) => logged.push(l));
      await host.stop();
      return logged.slice(0, -1);                                       // (the last one: it listens)
    };
    assert.deepEqual(await linesOf({ MATCH_DB: join(dir, 'match.db') }), [
      'wa-match: match.1.db, match.2.db: from a machine with more processes; their rooms and reports wait until MATCH_PROCS=1',
    ]);
    assert.deepEqual([await linesOf({ MATCH_DB: join(dir, 'another.db') }), await linesOf({ MATCH_DB: ':memory:' })], [[], []]);
  });

  test('a folder that may be used and not listed: the one process starts in it as ever, and says so', async () => {
    const env = { PORT: '0', MATCH_DB: join(folder(), 'match.db'), MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY, MATCH_API_URL: 'http://127.0.0.1:1' };
    const list = fs.readdirSync, logged = [];
    fs.readdirSync = () => { throw Object.assign(new Error('EACCES: permission denied, scandir'), { code: 'EACCES' }); };
    syncBuiltinESMExports();
    const starts = startNodeHost(configOf(env), (l) => logged.push(l));      // (it lists before it waits for anything: the other tests never meet this)
    fs.readdirSync = list;
    syncBuiltinESMExports();
    await (await starts).stop();
    assert.match(logged.pop(), /^wa-match: listening on /);
    assert.deepEqual(logged, ['wa-match: the folder of match.db cannot be listed (EACCES): files of more processes would not be named here']);
  });

  test('a process that cannot use its file says why', async () => {
    const dir = folder();
    const say = async (file) => {
      const r = roomProcess(dir, { env: { MATCH_DB: file } });
      const { code } = await r.hear('bad');
      assert.equal(await r.ended, 1);
      return code;
    };
    const text = join(dir, 'text.db'), broken = join(dir, 'broken.db'), busy = join(dir, 'busy.db');
    writeFileSync(text, 'this is a text, no database, and of more than a hundred bytes '.repeat(20));
    brokenFile(broken, 'q-1');
    const other = fileWith(busy, 'q-2');
    other.db.exec('PRAGMA locking_mode = EXCLUSIVE; BEGIN EXCLUSIVE; COMMIT');
    assert.deepEqual(await Promise.all([text, broken, busy, join(dir, 'none/x.db')].map(say)), [26, 11, 5, 14]);
    other.close();
  });

  test('a corrupt file is put aside, its reports are sent; with a full disk it stays', async () => {
    let status = 503;
    const wa = await api(() => status);
    const dir = folder();
    brokenFile(join(dir, 'match.db'), 'q-100');
    fileWith(join(dir, 'match.1.db'), 'q-101').close();
    const full = barrier(dir);
    tell(dir, { 0: { retry: 200 }, 1: { bad: 13, until: full.path } }); // (SQLite's word for a disk without space)
    const h = await machine({ procs: 2, dir, env: { MATCH_API_URL: wa.url }, ready: false, numbers: { LISTEN_MS: 10, AGAIN_MS: 10 } });
    const [a, b] = h.m.procs;
    await until(() => a.ready && a.outbox === 1, 'wa-api is away: the report of the broken file waits');
    assert.deepEqual(reportsIn(join(dir, 'match.db')).map(([id]) => id), ['q-100:r'], 'in the new file: this process may end, too');
    status = 200;
    await until(() => resultsAt(wa).includes('q-100:r'), 'the report of the broken file is with wa-api');
    const aside = readdirSync(dir).filter((f) => f.includes('.bad-')).sort();
    assert.match(aside[0], /^match\.db\.bad-\d{13}$/);
    assert.ok(aside.includes(`${aside[0]}-wal`), 'with the log its newest reports are in');
    assert.ok(h.logged.includes(`wa-match: the file of process 0 is broken (11): it is put aside as ${aside[0]}, a new one begins`), h.logged.join('\n'));
    assert.deepEqual([a.deaths, a.rooms], [1, 0]);

    await until(() => b.deaths >= 5, 'the other one tries again and again');
    assert.deepEqual(readdirSync(dir).filter((f) => f.startsWith('match.1.db.bad')), [], 'its file stays where it is');
    assert.ok(!resultsAt(wa).includes('q-101:r'), 'its report waits');
    assert.ok(h.logged.at(-1).endsWith('again in 60000 ms') || h.logged.some((l) => l.startsWith('wa-match: process 1 ended') && l.endsWith('again in 60000 ms')));
    full.go();
    clearTimeout(b.timer);                                              // (this test does not wait for its minute)
    b.start();
    await until(() => b.ready && resultsAt(wa).includes('q-101:r'), 'with space again it is there, and its report goes');
    await until(() => a.outbox + b.outbox === 0, 'nothing waits');
  });

  test('of a broken file every report is read but those on the pages that do not read', () => {
    const file = join(folder(), 'match.db'), s = new NodeStore({ file, post: null, key: SERVER_KEY });
    const ids = Array.from({ length: 300 }, (_, i) => `q-${1000 + i}:r`);
    for (const id of ids) s.take(id, { report: { id, row: 'y'.repeat(200) } });
    s.close();
    const fd = openSync(file, 'r+'), pages = statSync(file).size / 4096;
    writeSync(fd, Buffer.alloc(4096, 0x5a), 0, 4096, 4096 * Math.floor(pages / 2));
    closeSync(fd);
    const read = new Map(reportsIn(file)), gone = ids.filter((id) => !read.has(id));
    assert.ok(gone.length > 0 && gone.length < 40, `${pages} pages, ${gone.length} reports not read`);
    assert.deepEqual(gone, ids.slice(ids.indexOf(gone[0])).slice(0, gone.length), 'one page of them');
    assert.deepEqual([read.has(ids[0]), read.has(ids.at(-1)), read.get(ids[0]).report.id], [true, true, ids[0]]);
  });

  test('a file its process dies of five times without a word is put aside, while another process did start; one alone keeps its file', async () => {
    const wa = await api();
    const dir = folder(), alone = folder();
    fileWith(join(dir, 'match.1.db'), 'q-102').close();
    tell(dir, { 1: { die: true, until: join(dir, 'match.1.db') } });    // (it dies as long as that file is there)
    const numbers = { LISTEN_MS: 10, AGAIN_MS: 10, PAUSE_MS: 20 };
    const h = await machine({ procs: 2, dir, env: { MATCH_API_URL: wa.url }, ready: false, numbers });
    await until(() => h.m.procs[0].ready, 'one did start');
    await until(() => h.m.procs[1].ready && resultsAt(wa).includes('q-102:r'), 'the other one with a new file, and the report is sent');
    assert.ok(h.logged.some((l) => /^wa-match: the file of process 1 is broken \(it ends before a word\): it is put aside as match\.1\.db\.bad-\d{13}, a new one begins$/.test(l)), h.logged.join('\n'));
    assert.equal(h.m.procs[0].deaths, 0);

    writeFileSync(join(alone, 'match.db'), '');
    tell(alone, { 0: { die: true, until: join(alone, 'match.db') } });
    const o = await machine({ procs: 1, dir: alone, ready: false, numbers });
    await until(() => o.m.procs[0].deaths >= 7, 'it dies again and again');
    assert.deepEqual(readdirSync(alone).filter((f) => f.includes('.bad-')), [], 'it may be this commit, not the file');
  });

  test('a broken file that ends the process that reads its reports, too, is let go: the process starts without them', async () => {
    const dir = folder(), file = join(dir, 'match.db');
    fileWith(file, 'q-103').close();
    tell(dir, { all: { bad: 11, until: file, choke: true } });          // (its file is corrupt; what is put aside ends it)
    const h = await machine({ procs: 1, dir, ready: false, numbers: { LISTEN_MS: 10, AGAIN_MS: 10, PAUSE_MS: 20 } });
    await until(() => h.m.procs[0].ready, () => `it is there, and takes paid rooms again\n${h.logged.join('\n')}`);
    const [aside] = readdirSync(dir).filter((f) => f.includes('.bad-'));
    assert.ok(h.logged.includes(`wa-match: process 0 ends before a word with ${aside} to read, too: what is in it stays there`), h.logged.join('\n'));
    assert.deepEqual([h.m.procs[0].deaths, reportsIn(join(dir, aside)).map(([id]) => id)], [6, ['q-103:r']], 'nothing of it is lost');
  });

  test('a process that never starts while another one does: its file is put aside once, however often it dies', async () => {
    const dir = folder(), never = barrier(dir);
    fileWith(join(dir, 'match.1.db'), 'q-104').close();
    tell(dir, { 1: { make: join(dir, 'match.1.db'), die: true, until: never.path } });
    const h = await machine({ procs: 2, dir, ready: false, numbers: { LISTEN_MS: 10, AGAIN_MS: 10, PAUSE_MS: 20 } });
    await until(() => h.m.procs[0].ready && h.m.procs[1].deaths >= 22, 'one is there, the other one dies again and again');
    const aside = readdirSync(dir).filter((f) => /\.bad-\d+$/.test(f));
    assert.equal(aside.length, 1, h.logged.join('\n'));
    assert.deepEqual(reportsIn(join(dir, aside[0])).map(([id]) => id), ['q-104:r']);
    never.go();
    await until(() => h.m.procs[1].ready, 'and once it can, it starts');
  });
});

describe('paid rooms, and a machine that is full', together, () => {
  const OFF = { status: 503, body: { ok: false, err: 'off' } };
  const seatOf = (room, slot) => ({ status: 200, body: { ok: true, room, slot, team: slot, mode: MODE.SOLO } });
  const paidAsk = (h, room, first, k = 0, q = 'q') => ask(h.url, askOf(first + k, { q: `${q}-${k}`, paid: paidOf(room, first) }));

  test('a paid room: never in two processes, never a wait, not made before all rooms are named nor while its result waits', async () => {
    let status = 503;
    const wa = await api(() => status);
    const dir = folder(), env = { MATCH_API_URL: wa.url };
    const mute = barrier(dir, 'mute'), hold = barrier(dir, 'hold');
    hold.go();
    tell(dir, { 0: { mute: true, until: mute.path, linger: 100, retry: 200 }, 1: { hold: true, until: hold.path, linger: 100, retry: 200 } });
    const h = await machine({ procs: 2, dir, env, numbers: { MAKE_MS: 500 } });
    const [p0, p1] = h.m.procs, room = paidId(11);

    // process 0 makes it and does not say so: nobody knows whether it is there
    assert.deepEqual(await paidAsk(h, room, 900), OFF, 'not "wait": an app that was closed would give its seat up');
    await until(() => p0.rooms === 1, 'the room is there');
    for (const k of [1, 0, 1]) assert.deepEqual(await paidAsk(h, room, 900, k), OFF);
    assert.deepEqual([h.m.desk.n, p1.rooms], [1, 0], 'asked for once, and not made in the other process');
    // it ends; what it has when it is back is known again
    mute.go();
    signal(p0.child.pid, 'SIGKILL');
    await until(() => p0.deaths === 1 && p0.ready, 'it is back');
    for (const k of [0, 1]) assert.deepEqual(await paidAsk(h, room, 900, k), seatOf(room, k));
    assert.deepEqual([h.m.where.get(room).n, h.m.desk.n, p1.rooms], [0, 1, 0], 'the room it had made');

    // both players at once: one room (in the other process: it has none)
    h.m.desk.makeMs = WAIT_MS;
    const two = paidId(12);
    assert.deepEqual(await Promise.all([0, 1].map((k) => paidAsk(h, two, 910, k))), [seatOf(two, 0), seatOf(two, 1)]);
    assert.deepEqual([h.m.where.get(two).n, h.m.desk.n], [1, 2]);

    // its match is over and forgotten, wa-api has not taken the result: the seat again, no second match
    const m = await play(h, { room: two, by: [910, 911] });
    await finish(m);
    await until(() => !h.m.where.has(two), 'its room is forgotten');
    assert.ok(p1.outbox > 0, 'its result waits');
    assert.deepEqual([await paidAsk(h, two, 910, 0, 'again'), h.m.desk.n, h.m.where.has(two)], [seatOf(two, 0), 2, false]);
    const told = new Phone(h.ws(two));
    assert.equal(await told.closed, 4000 + KICK.ROOM_CLOSED);
    await h.stop();

    // the whole machine again, one process still starting: no paid room before all of them are named
    writeFileSync(hold.path, '');
    const g = await machine({ procs: 2, dir, env, ready: false, numbers: { LISTEN_MS: 10 } });
    await until(() => g.m.procs[0].ready, 'one of the two');
    const three = paidId(13);
    for (const [r, first] of [[two, 910], [three, 920]]) assert.deepEqual(await paidAsk(g, r, first), OFF);
    assert.deepEqual(await paidAsk(g, room, 900), seatOf(room, 0), 'one that is named already: its seat');
    assert.equal(g.m.desk.n, 0, 'nothing is made');
    hold.go();
    await until(() => g.m.desk.named, 'all are named');
    assert.deepEqual([await paidAsk(g, two, 910), g.m.desk.n], [seatOf(two, 0), 0], 'over: its process said that the result waits');
    assert.deepEqual([await paidAsk(g, three, 920), g.m.desk.n], [seatOf(three, 0), 1]);
    status = 200;
    await until(() => resultsAt(wa).includes(`${two}:r`), 'the first result, and no other, is with wa-api');
    await until(() => g.m.procs.every((p) => p.done.size === 0), 'nothing waits any more');
    assert.deepEqual([...new Set(resultsAt(wa))], [`${two}:r`]);
  });

  test('a process dies before it makes the paid room asked of it: who asked hears so at once, and the next ask has it made', async () => {
    const h = await machine({ procs: 1, numbers: { MAKE_MS: 3 * WAIT_MS } });
    const [p] = h.m.procs, room = paidId(16);
    await freeze(p.child.pid);
    let first = null;
    paidAsk(h, room, 926).then((r) => { first = r; }, (e) => { first = e; });
    await until(() => h.m.desk.n === 1, 'it is asked for');
    signal(p.child.pid, 'SIGKILL');
    await until(() => first, 'an answer, though a make may take its time here');
    assert.deepEqual(first, OFF);
    await until(() => p.deaths === 1 && p.ready, 'it is back, and has named its rooms: this one is not there');
    assert.deepEqual([await paidAsk(h, room, 926), h.m.desk.n, p.rooms], [seatOf(room, 0), 2, 1]);
  });

  test('a paid room whose file is lost is made again; its players are never seated in a room that is gone', async () => {
    const dir = folder();
    const h = await machine({ procs: 1, dir });
    const [p] = h.m.procs, room = paidId(21);
    assert.deepEqual(await paidAsk(h, room, 930), seatOf(room, 0));
    signal(p.child.pid, 'SIGKILL');
    await until(() => !p.child, 'it is dead');
    for (const side of SIDE_FILES) rmSync(join(dir, `match.db${side}`), { force: true });
    await until(() => p.ready, 'it is back, with nothing');
    assert.equal(h.m.where.has(room), false);
    assert.deepEqual([await paidAsk(h, room, 930), h.m.where.get(room).n, p.rooms], [seatOf(room, 0), 0, 1]);
  });

  test('no process ready: who leaves has left, and hears 503 as long as no paid room could be made', async () => {
    const dir = folder();
    const [a, b] = [barrier(dir, 'a'), barrier(dir, 'b')];
    tell(dir, { 0: { hold: true, until: a.path }, 1: { hold: true, until: b.path } });
    const h = await machine({ procs: 2, dir, ready: false, numbers: { LISTEN_MS: 10 } });
    const leave = () => ask(h.url, { account: acc(940), leave: true });
    assert.equal((await ask(h.url, askOf(940))).body.wait, true, 'he waits: a process is just starting');
    assert.deepEqual(await leave(), OFF);
    assert.deepEqual(h.m.desk.stats().waiting, {}, 'he has left all the same');
    a.go();
    await until(() => h.m.procs[0].ready, 'one of the two');
    assert.deepEqual(await leave(), OFF, 'the other one may have his room');
    b.go();
    await until(() => h.m.procs[1].ready, 'both');
    assert.deepEqual(await leave(), { status: 200, body: { ok: true, left: true } });
    for (const x of [a, b]) writeFileSync(x.path, '');
    for (const p of h.m.procs) signal(p.child.pid, 'SIGKILL');
    await until(() => h.m.procs.every((p) => p.deaths === 1), 'both are dead');
    assert.deepEqual(await leave(), OFF);
    assert.deepEqual(await ask(h.url, { account: acc(940), leave: 'yes' }), { status: 400, body: { ok: false, err: 'bad' } });
  });

  test('every process is full: a new search hears it, who waits keeps his place, a paid room goes to the one with the least', async () => {
    const h = await machine({ procs: 2, env: { MATCH_FULL_AT: '30' } });
    assert.equal((await ask(h.url, askOf(950))).body.wait, true, 'one waits');
    for (let i = 0; i < 14; i++) assert.equal(await h.m.desk.make(config(`q-${i}`, 2, 1000 + 2 * i)), true);
    assert.deepEqual(h.m.procs.map((p) => p.rooms), [7, 7], 'seven rooms of 4 % each');
    assert.equal(await h.m.desk.make(config('q-more', 2, 1100)), false);
    assert.equal((await h.state()).full_at, 30);
    assert.deepEqual((await ask(h.url, askOf(951))), { status: 200, body: { ok: false, err: 'full' } });
    assert.deepEqual((await ask(h.url, askOf(950))).body.waiting, 1, 'he keeps his place');
    const room = paidId(31);
    assert.deepEqual(await paidAsk(h, room, 960), seatOf(room, 0));
    for (let i = 0; i < 5; i++) assert.equal((await paidAsk(h, paidId(32 + i), 970 + 2 * i)).status, 200);
    assert.deepEqual([h.m.procs.map((p) => p.rooms), h.logged.filter((l) => l.includes('paid room'))], [[10, 10], []], 'it may go 10 over the limit');
    assert.deepEqual((await paidAsk(h, paidId(40), 990)).status, 200, 'and further: its fee is taken');
    assert.deepEqual(h.logged.filter((l) => l.includes('paid room')), ['wa-match: no process has room for a paid room: process 0 takes it, 40 % loaded']);
    assert.deepEqual(h.m.procs.map((p) => p.rooms), [11, 10]);
  });
});

describe('the parent ends', together, () => {
  test('the parent killed and started again: the rooms go on, no process is left over', async () => {
    const dir = folder();
    const h = await parent({ procs: 2, dir });
    const ms = await matches(h, 1200, 2);
    await Promise.all(ms.map((m) => play(h, m)));
    const { pids, rooms } = await h.who();
    endLater(pids);
    signal(h.pid, 'SIGKILL');
    assert.equal(await h.ended, 'SIGKILL');
    await until(() => !pids.some(lives), 'its processes end by themselves');
    await Promise.all(ms.flatMap((m) => m.phones.map((p) => p.closed)));

    const g = await parent({ procs: 2, dir, numbers: { LISTEN_MS: WAIT_MS } });
    const listens = () => g.lines.find((l) => / port \d+; /.test(l));
    await until(listens, 'it says so');
    assert.match(listens(), /; 2 processes; 2 rooms restored; DUEL_GUN=pick$/, 'it listens once both have named their rooms');
    await Promise.all(ms.map((m) => play(g, m)));                       // (with the tickets they had)
    assert.deepEqual((await g.who()).rooms, rooms, 'every room where it was');
    const phones = ms.flatMap((m) => m.phones), from = phones.map((p) => p.got.length);
    await until(() => phones.every((p, i) => ticksOf(p, from[i]).length > 30), 'the matches go on');
  });

  test('SIGTERM to all of them at once: every room saved, every phone told to come back', async () => {
    const dir = folder();
    const h = await parent({ procs: 2, dir });
    const ms = await matches(h, 1210, 2);
    await Promise.all(ms.map((m) => play(h, m)));
    const { pids } = await h.who();
    endLater(pids);
    for (const pid of [...pids, h.pid]) signal(pid, 'SIGTERM');         // (a terminal's Ctrl-C and some tools signal the whole group)
    assert.equal(await h.ended, 0);
    assert.deepEqual([...new Set(await Promise.all(ms.flatMap((m) => m.phones.map((p) => p.closed))))], [1012]);
    assert.deepEqual(pids.filter(lives), []);
    const saved = [0, 1].map((i) => {
      const s = new NodeStore({ file: fileOf(join(dir, 'match.db'), i), post: null, key: SERVER_KEY });
      const ids = s.saves().map(([id]) => id);
      s.close();
      return ids;
    });
    assert.deepEqual(saved.flat().sort(), ms.map((m) => m.room).sort());
  });

  test('a stop does not wait for a process that hangs: who waits for it is told to come again', async () => {
    const h = await machine({ procs: 2, numbers: { STOP_MS: 8000 } });
    const ms = await matches(h, 1220, 2);
    await Promise.all(ms.map((m) => play(h, m)));
    const hung = h.m.where.get(ms[0].room), { pid } = hung.child;
    await freeze(pid);
    const waits = Array.from({ length: 3 }, () => knocking(h.port, ms[0].room));
    await until(() => hung.way && hung.list.length === 2, 'three phones on their way to it');
    const none = ask(h.url, askOf(1229, { paid: paidOf(paidId(51), 1229) }));     // (its make goes to the hung process, or to the other one)
    await until(() => h.m.desk.n === 3, 'one more ask on its way');
    await h.m.stop();
    assert.ok([200, 503].includes((await none).status), 'answered');
    await until(() => waits.every((k) => k.closed), 'the three are not left hanging');
    assert.deepEqual(waits.map((k) => k.status).sort(), [0, 503, 503]);
    assert.deepEqual(await Promise.all(ms[1].phones.map((p) => p.closed)), [1012, 1012]);
    await until(() => !lives(pid), 'and it is ended');
    assert.equal(h.m.addresses.open, 0);
  });

  test('a fault nobody caught: the parent goes on; the sixth in a minute ends it with an error, and its processes save', async () => {
    const h = await parent({ procs: 1 });
    const [m] = await matches(h, 1230, 1);
    await play(h, m);
    const { pids } = await h.who();
    endLater(pids);
    const faults = () => h.lines.filter((l) => l.startsWith('wa-match: the parent failed: Error: a fault of the test')).length;
    for (let i = 1; i <= 5; i++) {
      h.child.send({ fault: true });
      await until(() => faults() === i, 'it is said');
    }
    assert.deepEqual([(await h.who()).pids, (await h.state()).procs[0].deaths, m.phones.map((p) => p.code)], [pids, 0, [null, null]]);
    const from = m.phones[0].got.length;
    await until(() => ticksOf(m.phones[0], from).length > 30, 'the match goes on');
    h.child.send({ fault: true });
    assert.equal(await h.ended, 1);
    await until(() => !pids.some(lives), 'its process has ended by itself');
    assert.deepEqual(await Promise.all(m.phones.map((p) => p.closed)), [1012, 1012]);

    // eight of them, each when the one before is long over: it goes on
    const calm = await parent({ procs: 1, numbers: { FAULTS_MS: 20 } });
    for (let i = 1; i <= 8; i++) {
      calm.child.send({ fault: true });
      await until(() => calm.lines.filter((l) => l.includes('a fault of the test')).length >= i, 'it is said');
      await sleep(40);
    }
    assert.equal((await calm.state()).procs[0].state, 'on');
  });

  test('the port is taken: the start fails, and leaves no process', async () => {
    const h = await machine({ procs: 1 });
    const dir = folder();
    const e = { MATCH_PROCS: '2', PORT: String(h.port), MATCH_DB: join(dir, 'match.db') };
    const logged = [];
    const from = process.listenerCount('uncaughtException');
    await assert.rejects(startMachine(e, { log: (l) => logged.push(l), program: ROOMS, numbers: { STOP_MS: WAIT_MS } }), { code: 'EADDRINUSE' });
    assert.equal(process.listenerCount('uncaughtException'), from);
    assert.ok(!childrenOf(process.pid).some((pid) => readFileSync(`/proc/${pid}/environ`, 'utf8').includes(dir)), 'both have ended');
  });
});
