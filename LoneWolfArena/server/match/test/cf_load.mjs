// What the rooms of the cloud host take (../../DEPLOY_MATCH_CF.txt, HOW MUCH A ROOM TAKES), measured on this machine only:
// wa-match's src/cf in workerd, the runtime Cloudflare runs it on, and phones that walk, turn and shoot at the game's own
// rates over real sockets (../load/phones.mjs). All the rooms are objects of ONE workerd, that is of one thread and one
// memory, as Cloudflare itself may put objects of one class together. Their storage is in this machine's memory where it
// has a place for that (/dev/shm): a room saves itself every 5 s, and how long this machine's disk takes is not asked here.
//
//   node match/test/cf_load.mjs [--rooms 1] [--players 2,4,8] [--seconds 60] [--json file]
//
// 2 phones are a 1 v 1, 4 a 2 v 2, 8 a 4 v 4; any other number is one room of that many sides, to see how much one object
// can take. Once every room is in its first fight, a window of --seconds is measured:
//   the thread   the CPU it used for each tick (1/60 s) that a room went on, and the share of each tick-long stretch it
//                was at work (at 100 % the next tick waits); how long it was ready to work and the machine had no CPU for
//                it (then the machine makes the rooms late, not the rooms: on a busy one, echo -15 > /proc/self/autogroup
//                in the same shell first puts this measurement ahead of the rest)
//   memory       its JavaScript heap, asked every second: without a room, and the least and the most with the rooms
//                (Cloudflare gives an object 128 MB, which objects of one class may share)
//   messages     to the rooms and from them, and of one phone
//   on time      the longest time between two snapshots at a phone; the ticks the rooms left out over the whole match
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { cpus, loadavg, tmpdir } from 'node:os';
import { join } from 'node:path';
import { monitorEventLoopDelay } from 'node:perf_hooks';
import { fileURLToPath } from 'node:url';
import { busiest, roomConfig, rssOf, sampleBusy, spread, stateOf, threadTimes, workerdConfig } from '../load/load.mjs';
import { Phone } from '../load/phones.mjs';
import { MODE, PHASE } from '../src/core/codec.js';
import { passedRoom } from '../src/host/sign.js';
import { signTicket } from '../src/host/ticket.js';
import { freePort, sleep, until } from './cf_local.mjs';

const MATCH = fileURLToPath(new URL('..', import.meta.url));
const TICKS_S = 60;

/** A room of n as the matchmaker makes it; 4 are a 2 v 2, and no match is over within the longest window (FIRST TO 7). */
export function configOf(n, id) {
  const c = roomConfig(n, id);
  if (n !== 4) return c;
  return { ...c, mode: MODE.DUO, teams: 2, players: c.players.map((p) => ({ ...p, team: p.slot % 2 })) };
}

/** workerd with wa-match and the load test's helper Worker, a sink for the reports, and a way to read the isolate's heap. */
async function start() {
  const pkg = await import('workerd');
  const workerd = typeof pkg.default === 'string' ? pkg.default : pkg.default.default;
  const compat = /^compatibility_date\s*=\s*"([^"]+)"/m.exec(readFileSync(join(MATCH, 'wrangler.toml'), 'utf8'))[1];
  const keys = { ticket: randomBytes(32).toString('hex'), server: randomBytes(32).toString('hex') };
  const dir = mkdtempSync(join(existsSync('/dev/shm') ? '/dev/shm' : tmpdir(), 'wa-match-cf-load-'));
  mkdirSync(join(dir, 'do'));
  for (const d of ['src', 'load']) symlinkSync(join(MATCH, d), join(dir, d));
  const reports = [];
  const sink = createServer(async (req, res) => {
    const parts = [];
    for await (const c of req) parts.push(c);
    reports.push({ body: Buffer.concat(parts).toString('utf8') });
    res.end('{"ok":true}');
  });
  await new Promise((ok) => sink.listen(0, '127.0.0.1', ok));
  const [matchPort, loadPort, inspect] = [await freePort(), await freePort(), await freePort()];
  writeFileSync(join(dir, 'config.capnp'), workerdConfig({ dir, matchPort, loadPort, driverPort: sink.address().port, keys, compat }));
  const child = spawn(workerd, ['serve', join(dir, 'config.capnp'), '--experimental', `--inspector-addr=127.0.0.1:${inspect}`], { stdio: ['ignore', 'pipe', 'pipe'] });
  const logs = [];
  for (const s of [child.stdout, child.stderr]) s.on('data', (d) => logs.push(String(d)));
  const stop = async () => {
    const gone = new Promise((ok) => child.once('exit', ok));
    if (child.exitCode === null && child.signalCode === null) {
      child.kill('SIGTERM');
      await Promise.race([gone, sleep(5000)]);
      child.kill('SIGKILL');
    }
    sink.closeAllConnections();
    sink.close();
    rmSync(dir, { recursive: true, force: true });
  };
  const probe = `http://127.0.0.1:${matchPort}/v1/match/${await passedRoom(keys.server, 'x')}`;
  try {
    await until('workerd starts', async () => (await fetch(probe).then((r) => r.status, () => 0)) === 426, 60000);
  } catch (e) {
    await stop();
    throw new Error(`${e.message}\n${logs.join('')}`, { cause: e });
  }
  return {
    pid: child.pid, keys, reports, logs, stop,
    make: async (config) => (await (await fetch(`http://127.0.0.1:${loadPort}/make`, { method: 'POST', body: JSON.stringify(config) })).json()).made,
    url: async (room) => `ws://127.0.0.1:${matchPort}/v1/match/${await passedRoom(keys.server, room)}`,
    heap: await heapAt(inspect),
  };
}

/** Asks workerd's inspector for the bytes wa-match's isolate has in use: its JavaScript heap with the buffers it points to. */
async function heapAt(port) {
  const list = await until('the inspector answers', () => fetch(`http://127.0.0.1:${port}/json/list`).then((r) => r.json(), () => null));
  const ws = new WebSocket(list.find((t) => /wa-match/.test(t.webSocketDebuggerUrl)).webSocketDebuggerUrl);
  await new Promise((ok, no) => {
    ws.onopen = ok;
    ws.onerror = no;
  });
  const waiting = [];
  ws.onmessage = ({ data }) => {
    const { id, result: h } = JSON.parse(data);
    if (id) waiting.shift()?.(h.usedSize + (h.backingStorageSize ?? 0));
  };
  return () => new Promise((ok) => {
    waiting.push(ok);
    ws.send(JSON.stringify({ id: 1, method: 'Runtime.getHeapUsage', params: {} }));
  });
}

/** rooms rooms of n phones at once in one workerd: what a window of seconds measured. */
export async function measure(n, { rooms = 1, seconds = 60, warm = 3, log = () => {} } = {}) {
  const host = await start();
  const games = [];
  let pump = null, busy = null, look = null;
  const phones = () => games.flatMap((g) => g.phones);
  try {
    const heap0 = await host.heap();
    for (let r = 0; r < rooms; r++) {
      const config = configOf(n, `load-${n}-${r}-${randomBytes(4).toString('hex')}`);
      if (!(await host.make(config))) throw new Error('the room was not made');
      const url = await host.url(config.id);
      const game = { id: config.id, phones: [] };
      games.push(game);
      for (const p of config.players) {
        const ticket = await signTicket(host.keys.ticket, { room: config.id, account: p.account, slot: p.slot, team: p.team, mode: config.mode, name: `L${p.slot}`, outfit: 'night' }, Date.now());
        game.phones.push(new Phone({ url, ticket, slot: p.slot, seed: r * 1000 + p.slot + 1, spots: Math.ceil(seconds * 40) + 64 }));
      }
      await Promise.all(game.phones.map((p) => p.open()));
      for (const p of game.phones) p.hello();
    }
    await until('a WELCOME for every phone', () => phones().every((p) => p.welcome || p.kick !== null));
    pump = setInterval(() => {
      const t = performance.now();
      for (const g of games) for (const p of g.phones) p.pump(t);
    }, 4);
    for (const p of phones()) p.ready();
    await until('every match in its fight', () => games.every((g) => g.phones[0].phase === PHASE.FIGHT), 90000);
    log(`${rooms} x ${n}: in the fight`);
    const w0 = threadTimes(host.pid);
    await sleep(warm * 1000);
    const tid = busiest(w0, threadTimes(host.pid));

    busy = sampleBusy(host.pid, tid, seconds);
    const own = monitorEventLoopDelay({ resolution: 1 });
    own.enable();
    for (const p of phones()) p.window(true);
    const held = [];
    look = setInterval(async () => held.push(await host.heap()), 1000);
    const [t0, cpu0, load0] = [performance.now(), threadTimes(host.pid).threads.get(tid), loadavg()[0]];
    await sleep(seconds * 1000);
    const [t1, cpu1, load1] = [performance.now(), threadTimes(host.pid).threads.get(tid), loadavg()[0]];
    clearInterval(look);
    const thread = await busy.stop();
    own.disable();
    const all = phones();
    for (const p of all) p.keepSpots = false;
    const s = (t1 - t0) / 1000;
    const sum = (k) => all.reduce((a, p) => a + p.c[k], 0);
    const seen = { late: [], gaps: [], shift: [] };
    for (const p of all) p.arrivals(seen);
    // (the ticks the rooms stepped: a room that stood still leaves some out)
    const stepped = games.reduce((a, g) => a + (g.phones.reduce((b, p) => b + p.c.snaps, 0) / n) * g.phones[0].welcome.snapEvery, 0);
    const out = {
      rooms, players: n, seconds: s, load: [load0, load1], cores: cpus().length,
      cpu: (cpu1 - cpu0) / (t1 - t0), msPerTick: (cpu1 - cpu0) / stepped, stepped: stepped / (s * TICKS_S * rooms), busy: spread(thread.busy), wait: spread(thread.wait),
      in: sum('up') / s, out: sum('down') / s, phoneIn: sum('up') / s / all.length, upBytes: sum('upFrames') / s / all.length, downBytes: sum('downFrames') / s / all.length,
      gapMs: spread(seen.gaps), lateMs: spread(seen.late), missed: sum('missed'), own: own.percentile(99) / 1e6,
      heap0, heap: [Math.min(...held), Math.max(...held)], rss: rssOf(host.pid), kicks: all.filter((p) => p.kick !== null).length,
    };
    // the end: one phone of each room stays; every room reports its result, with the ticks it left out
    for (const g of games) for (const p of g.phones.slice(1)) p.leave();
    const rows = () => host.reports.map((r) => JSON.parse(r.body)).filter((r) => r.kind === 'result').map((r) => r.row);
    await until('a result of every room', () => rows().length === rooms, 60000);
    out.lateTicks = rows().map((r) => r.lateTicks);
    out.ticks = rows().map((r) => r.endTick);
    return out;
  } catch (e) {
    throw new Error(`${e.message}\n${stateOf(phones(), host.reports, host.logs)}`, { cause: e });
  } finally {
    clearInterval(pump);
    clearInterval(look);
    await busy?.stop();
    for (const p of phones()) p.close();
    await host.stop();
  }
}

const f = (v, d = 1) => v.toFixed(d);
const share = (v) => `${f(v * 100)} %`;
const mb = (v) => `${f(v / 1048576)} MB`;

export function told(r) {
  return [
    `${r.rooms} room${r.rooms > 1 ? 's' : ''} of ${r.players}, ${f(r.seconds)} s; the machine's load ${f(r.load[0])} to ${f(r.load[1])} on ${r.cores} cores`,
    `  the thread: ${f(r.msPerTick, 2)} ms of CPU for a room's tick, ${share(r.cpu)} busy; a tick at a time p50 ${share(r.busy.p50)}, p99 ${share(r.busy.p99)}, most ${share(r.busy.max)}; it waited for a CPU ${share(r.wait.mean)} of the time`,
    `  memory: heap ${mb(r.heap0)} without a room, ${mb(r.heap[0])} to ${mb(r.heap[1])} with ${r.rooms}; the whole process ${mb(r.rss)}`,
    `  messages: ${f(r.in)} a second in, ${f(r.out)} out; a phone sends ${f(r.phoneIn)} a second, ${f(r.upBytes / 1024)} KB/s up and ${f(r.downBytes / 1024)} KB/s down`,
    `  on time: between two snapshots p99 ${f(r.gapMs.p99)} ms, most ${f(r.gapMs.max)} ms; late p99 ${f(r.lateMs.p99)} ms; ${r.missed} missed; left out ${r.lateTicks.reduce((a, v) => a + v, 0)} of ${r.ticks.reduce((a, v) => a + v, 0)} ticks; kicked ${r.kicks}; the phones' own clock p99 ${f(r.own)} ms`,
  ].join('\n');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const opt = { rooms: '1', players: '2,4,8', seconds: '60', json: '' };
  for (let i = 2; i < process.argv.length; i += 2) {
    const k = process.argv[i].replace(/^--/, '');
    if (!(k in opt) || process.argv[i + 1] === undefined) throw new Error(`unknown option ${process.argv[i]}`);
    opt[k] = process.argv[i + 1];
  }
  const all = [];
  for (const rooms of opt.rooms.split(',').map(Number)) {
    for (const n of opt.players.split(',').map(Number)) {
      const r = await measure(n, { rooms, seconds: Number(opt.seconds), log: (l) => console.error(l) });
      all.push(r);
      console.log(told(r));
    }
  }
  if (opt.json) writeFileSync(opt.json, JSON.stringify(all, null, 1));
}
