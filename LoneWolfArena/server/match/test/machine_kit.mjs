// What machine.test.mjs starts and ends: a machine with several processes, in the test's own process
// (its insides can be looked at) or in one of its own (it can be stopped and killed); wa-api's
// stand-in; the phones' asks. Whatever a test started is ended as soon as that test is over, also
// after a failure, and what a process said when it died is printed.
import assert from 'node:assert/strict';
import { AsyncLocalStorage } from 'node:async_hooks';
import { fork } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { connect } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, test as run } from 'node:test';
import { fileURLToPath } from 'node:url';
import { Machine } from '../src/node/machine.js';
import { configOf } from '../src/node/server.js';
import { S } from '../src/core/codec.js';
import { Phone, SERVER_KEY, TICKET_KEY, WAIT_MS, ask, askOf, fakeApi, sleep, ticket, until, upgradeReq } from './node_kit.mjs';

// (a busy computer: no make is given up, no process is taken for silent, where a test is not about that)
const PATIENT = { MAKE_MS: WAIT_MS, LOOK_MS: 5000, LISTEN_MS: WAIT_MS, STOP_MS: WAIT_MS };
const at = (name) => fileURLToPath(new URL(name, import.meta.url));
export const ROOMS = at('./machine_rooms.mjs');
const root = mkdtempSync(join(tmpdir(), 'wa-match-machine-'));
after(() => rmSync(root, { recursive: true, force: true }));

const mine = new AsyncLocalStorage();        // what is to be done when the test that runs here is over
const atEnd = (end) => mine.getStore().push(end);

/** node:test's test; what fn started with this file is ended with it, the last one first (several tests run side by side). */
export const test = (name, fn) => run(name, (t) => mine.run([], async () => {
  try {
    await fn(t);
  } finally {
    for (const end of mine.getStore().reverse()) await end();
  }
}));

/** A signal to a process (one that has ended already does not mind). */
export function signal(pid, name) {
  try {
    if (pid > 0) process.kill(pid, name);
  } catch (e) {
    if (e.code !== 'ESRCH') throw e;
  }
}

/** Whether a process is there (not a dead one its parent has not looked at yet); its state: R, S, T (stopped) ... */
export function stateOf(pid) {
  try {
    return /\) (\S)/.exec(readFileSync(`/proc/${pid}/stat`, 'utf8'))[1];
  } catch {
    return '';
  }
}
export const lives = (pid) => !['', 'Z', 'X'].includes(stateOf(pid));
/** Whether it is dead with all its threads (its connections are closed), its parent not told yet. */
export const dead = (pid) => stateOf(pid) === 'Z' && readdirSync(`/proc/${pid}/task`).length === 1;

/** A process's children (Linux). */
export const childrenOf = (pid) => readFileSync(`/proc/${pid}/task/${pid}/children`, 'utf8').trim().split(' ').filter(Boolean).map(Number);

/** These room processes are ended when the test is over, also when their parent is gone. */
export function endLater(pids) {
  atEnd(() => {
    for (const pid of pids) if (lives(pid) && readFileSync(`/proc/${pid}/cmdline`, 'utf8').includes('machine_rooms.mjs')) signal(pid, 'SIGKILL');
  });
}

/** Stops a process where it stands, and lets it go on when the test is over. */
export async function freeze(pid) {
  atEnd(() => signal(pid, 'SIGCONT'));
  signal(pid, 'SIGSTOP');
  await until(() => stateOf(pid) === 'T', `process ${pid} stands still`);
}

/** A folder for one machine's files. */
export const folder = () => mkdtempSync(join(root, 'm-'));

/** What its processes find when they start: {<number> or all: {...}} (machine_rooms.mjs). */
export const tell = (dir, o) => writeFileSync(join(dir, 'test.json'), JSON.stringify(o));

/** A file that holds processes up while it is there (machine_rooms.mjs until): {path, go()}. */
export function barrier(dir, name = 'barrier') {
  const path = join(dir, name);
  writeFileSync(path, '');
  return { path, go: () => rmSync(path, { force: true }), closed: () => existsSync(path) };
}

/** wa-api's stand-in, closed when the test is over. */
export async function api(status) {
  const a = await fakeApi(status);
  atEnd(() => a.close());
  return a;
}

const envOf = (dir, procs, more) => ({
  MATCH_PROCS: String(procs), PORT: '0', MATCH_DB: join(dir, 'match.db'), MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY, ...more,
});

const reach = (port) => ({
  port, url: `http://127.0.0.1:${port}`, ws: (room) => `ws://127.0.0.1:${port}/v1/match/${room}`,
  state: async () => (await fetch(`http://127.0.0.1:${port}/state`, { headers: { connection: 'close' } })).json(),
});

/** A machine in this process: {m, dir, logged, stop(), ...reach}. ready: whether to wait for all its processes; numbers: some of MACHINE's. */
export async function machine({ procs = 3, dir = folder(), env = {}, ready = true, numbers = {}, ...opts } = {}) {
  const logged = [];
  const e = envOf(dir, procs, env);
  const m = new Machine(configOf(e), e, { log: (line) => logged.push(line), program: ROOMS, numbers: { ...PATIENT, ...numbers }, ...opts });
  const all = (name) => {
    for (const p of m.procs) if (p.child) signal(p.child.pid, name);
  };
  const stop = () => {
    all('SIGCONT');
    return m.stop();
  };
  atEnd(() => {
    all('SIGKILL');                          // (one that is held would never hear "stop")
    return m.stop();
  });
  await m.start();
  if (ready) await until(() => m.procs.every((p) => p.ready), () => `every process ready\n${logged.join('\n')}`);
  return { m, dir, logged, stop, ...reach(m.server.address().port) };
}

/** A machine whose parent is a process of its own: {pid, dir, lines, who(), ended, ...reach}. main: what it runs. */
export async function parent({ procs = 3, dir = folder(), env = {}, main = at('./machine_main.mjs'), execArgv = [], numbers = {}, ...opts } = {}) {
  const lines = [];
  const child = fork(main, [JSON.stringify({ program: ROOMS, numbers: { ...PATIENT, ...numbers }, ...opts })], {
    execArgv: ['--disable-warning=ExperimentalWarning', ...execArgv], env: envOf(dir, procs, env), stdio: ['ignore', 'pipe', 'pipe', 'ipc'],
  });
  const h = { pid: child.pid, dir, lines, child, code: null };
  const heard = [];
  h.ended = new Promise((resolve) => {
    child.on('exit', (code, sig) => resolve((h.code = sig ?? code)));
  });
  for (const s of [child.stdout, child.stderr]) s.setEncoding('utf8').on('data', (t) => lines.push(...t.split('\n').filter(Boolean)));
  child.on('message', (m) => heard.push(m));
  child.on('error', () => {});
  atEnd(async () => {
    signal(child.pid, 'SIGCONT');
    signal(child.pid, 'SIGKILL');
    await h.ended;
  });
  const said = () => `(it said:\n${lines.join('\n')})`;
  await until(() => heard.length || h.code !== null || lines.some((l) => / port [0-9]+/.test(l)), () => `the parent listens ${said()}`);
  assert.equal(h.code, null, `the parent runs ${said()}`);
  const port = heard[0]?.port ?? Number(/ port ([0-9]+)/.exec(lines.join('\n'))[1]);
  h.who = async () => {
    const n = heard.length;
    child.send({ who: true });
    const answer = () => heard.slice(n).find((m) => m.pids);              // (its word that it listens may come only now)
    await until(() => answer() || h.code !== null, () => `the parent answers ${said()}`);
    return answer();
  };
  return Object.assign(h, reach(port));
}

/** Asks as a phone does, again and again, until it has its seat (what: said when it never gets one). */
export async function seat(h, value, what = 'a seat') {
  const end = Date.now() + WAIT_MS;
  for (;;) {
    const r = await ask(h.url, value);
    if (r.status === 200 && r.body.room) return r.body;
    assert.ok(Date.now() < end, `${what}: ${JSON.stringify(r)}`);
    await sleep(100);
  }
}

/** n quick 1 v 1 at once, of the accounts first, first + 1, ...: [{room, by: [who has slot 0, who slot 1]}]. */
export async function matches(h, first, n = 1) {
  const rooms = new Map();
  await Promise.all(Array.from({ length: 2 * n }, async (_, k) => {
    const s = await seat(h, askOf(first + k));
    if (!rooms.has(s.room)) rooms.set(s.room, []);
    rooms.get(s.room)[s.slot] = first + k;
  }));
  return [...rooms].map(([room, by]) => ({ room, by }));
}

/** Both phones of a match in its room, welcomed: m.phones (m.tickets: theirs, also for the way back). */
export async function play(h, m) {
  m.tickets ??= await Promise.all(m.by.map((i, slot) => ticket(m.room, i, slot)));
  m.phones = await Promise.all(m.tickets.map((t) => back(h, m.room, t)));
  return m;
}

/** A phone that comes with its ticket, and again whenever it is cut or told to come later, until it is welcomed. */
export async function back(h, room, t) {
  const end = Date.now() + WAIT_MS;
  for (;;) {
    const p = new Phone(h.ws(room));
    if (await p.opened.catch(() => false)) {
      p.hello(t);
      if (await p.welcome()) return p;
      assert.equal(p.last(S.KICK), undefined, 'never sent away');
    }
    assert.ok(Date.now() < end, 'a phone is let in');
    await sleep(100);
  }
}

/** The ticks of the snapshots a phone got, from its from-th message on. */
export const ticksOf = (p, from = 0) => p.got.slice(from).filter((m) => m.type === S.SNAPSHOT).map((m) => m.tick);

/**
 * An upgrade request on a connection of its own: {socket, status, bytes: all that came so far,
 * closed, answer: a promise of itself once it has a status or is closed}. from: its address, as a
 * proxy says it; behind: bytes that go out together with the request; then: bytes to send in the
 * moment the 101 is there.
 */
export function knocking(port, room, { from = null, behind = null, then = null } = {}) {
  const socket = connect(port, '127.0.0.1', () => {
    const req = Buffer.from(upgradeReq(`/v1/match/${room}`, from ? `X-Forwarded-For: ${from}\r\n` : ''));
    socket.write(behind ? Buffer.concat([req, behind]) : req);
  });
  atEnd(() => socket.destroy());
  const k = { socket, status: 0, bytes: Buffer.alloc(0), closed: false };
  k.answer = new Promise((resolve) => {
    socket.on('data', (d) => {
      k.bytes = Buffer.concat([k.bytes, d]);
      const end = k.bytes.indexOf('\r\n\r\n');
      if (k.status || end < 0) return;
      k.status = Number(/^HTTP\/1\.1 (\d{3})/.exec(k.bytes.toString('latin1'))[1]);
      if (then && k.status === 101) socket.write(then);
      resolve(k);
    });
    socket.on('error', () => {});
    socket.on('close', () => {
      k.closed = true;
      resolve(k);
    });
  });
  return k;
}
export const knock = (port, room, o) => knocking(port, room, o).answer;

/** One room process with this test as its parent: {child, said: its messages, tell(m, socket), code}. */
export function roomProcess(dir, { env = {}, program = ROOMS } = {}) {
  const e = envOf(dir, 1, { MATCH_PROCS: undefined, PORT: undefined, ...env });
  const child = fork(program, [], { execArgv: ['--disable-warning=ExperimentalWarning'], env: e });
  const r = { child, said: [], code: null, tell: (m, socket) => child.send(m, socket) };
  child.on('message', (m) => r.said.push(m));
  r.ended = new Promise((resolve) => {
    child.on('exit', (code, sig) => resolve((r.code = sig ?? code)));
  });
  r.of = (t) => r.said.filter((m) => m.t === t);
  r.hear = async (t, n = 1) => {
    await until(() => r.of(t).length >= n || r.code !== null, `it says ${t}`);
    return r.of(t)[n - 1];
  };
  atEnd(async () => {
    signal(child.pid, 'SIGCONT');
    signal(child.pid, 'SIGKILL');
    await r.ended;
  });
  return r;
}
