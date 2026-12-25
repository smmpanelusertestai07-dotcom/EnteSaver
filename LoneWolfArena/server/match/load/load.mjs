// The match server's load test (design/MATCH_SERVER.txt, LOAD TEST), on this machine only: one room
// of N honest phones (load/phones.mjs) over real WebSockets, on the Node host (load/node_host.mjs,
// a child process) and on the Cloudflare host in workerd, Cloudflare's own runtime (wa-match's
// src/cf/ as it is deployed, with a helper Worker that makes the room and takes its reports:
// load/cf_worker.js). Never against Cloudflare itself: the account's free daily quota is shared
// with the live game.
//
//   node load/load.mjs [--hosts node,cf] [--players 2,8,50,100] [--seconds 20] [--warm 3]
//                      [--seed 1] [--batch 0] [--phase fight|any] [--json file]
//
// For each host and each N: the room is made as the matchmaker makes it (2: 1 v 1; 8: SQUAD 4 v 4;
// otherwise BR, every player a side), the phones join with signed tickets, all READY, and once the
// match is in FIGHT (after its PREP) and warm, a window of --seconds is measured:
//   tick time   Node: each tick's step and each wake of the room's timer, timed (mean, p99, max);
//               workerd: the CPU time of its busiest thread (the room's) per tick, from /proc
//               (inside workerd the clock stands still while code runs, so it cannot time itself);
//               both: the share of each tick-long stretch that the room's thread spent on a CPU
//               (/proc's schedstat read about every ms: mean, p50, p99, max; at 100 % it worked
//               a whole tick and the next one waited), and the share it spent ready but waiting
//               for a CPU the machine gave to something else (a busy machine, not a busy room)
//   CPU         of the host's process, in % of one core; memory: its RSS (and before the room)
//   messages    in (phones to room) and out (room to phones) a second; bytes a player a second
//               up and down (the payloads, and with the WebSocket frames)
//   late        each snapshot's arrival against the best of the second before it, at its phone
//               (ms: p50, p99, max); the gaps between snapshots (p99, max); how far the room's
//               clock fell back against the phones' in the window (the ticks it skipped after a
//               stall of more than 6, TIMING); the snapshots that never came; the snapshots that
//               said a phone's ticks came late or not at all; and from the result, the whole
//               match's late ticks and the input ticks counted missing, late or early
// Then all but one phone LEAVE: the result's report (signed, checked here) gives the late ticks.
import { execFileSync, fork, spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { createServer as netServer } from 'node:net';
import { cpus, loadavg, tmpdir } from 'node:os';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { monitorEventLoopDelay } from 'node:perf_hooks';
import { Worker } from 'node:worker_threads';
import { MODE, PHASE } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { REPORT_PATH } from '../src/host/report.js';
import { checkSigned, passedRoom } from '../src/host/sign.js';
import { signTicket } from '../src/host/ticket.js';
import { Phone, TICK_MS } from './phones.mjs';

const MATCH = fileURLToPath(new URL('..', import.meta.url));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

export async function until(cond, ms, what) {
  const end = performance.now() + ms;
  while (!cond()) {
    if (performance.now() > end) throw new Error(`load: ${what} (waited ${ms} ms)`);
    await sleep(20);
  }
}

/**
 * A room's config as the matchmaker makes it: 2 is 1 v 1, 8 SQUAD (4 v 4), any other N a BR room
 * (every player a side). Two sides take the slots in turns, as the matchmaker seats them.
 */
export function roomConfig(n, id) {
  const mode = n === 2 ? MODE.SOLO : n === 8 ? MODE.SQUAD : MODE.BR;
  const teams = mode === MODE.BR ? n : 2;
  const players = [];
  for (let slot = 0; slot < n; slot++) {
    players.push({ slot, team: mode === MODE.BR ? slot : slot % 2, account: (slot + 1).toString(16).padStart(32, '0') });
  }
  return { id, mode, map: 1, teams, maxPlayers: n, numbers: NUMBERS_V, players, rules: null };
}

/** mean, p50, p99 and max of a list of numbers. */
export function spread(list) {
  const n = list.length;
  if (n === 0) return { n: 0, mean: 0, p50: 0, p99: 0, max: 0 };
  const s = Float64Array.from(list).sort();
  let sum = 0;
  for (const v of s) sum += v;
  const at = (f) => s[Math.min(n - 1, Math.floor(f * n))];
  return { n, mean: sum / n, p50: at(0.5), p99: at(0.99), max: s[n - 1] };
}

function freePort() {
  return new Promise((resolve, reject) => {
    const s = netServer();
    s.on('error', reject);
    s.listen(0, '127.0.0.1', () => {
      const { port } = s.address();
      s.close(() => resolve(port));
    });
  });
}

// ---------------------------------------------------------------- /proc (Linux)

let clockTick = 0;
function hz() {
  if (!clockTick) {
    try {
      clockTick = Number(execFileSync('getconf', ['CLK_TCK']).toString().trim()) || 100;
    } catch {
      clockTick = 100;
    }
  }
  return clockTick;
}

/** CPU ms of a process: in all, and per thread (0 and none where there is no /proc). */
export function cpuOf(pid) {
  const ms = (file) => {
    const s = readFileSync(file, 'utf8');
    const f = s.slice(s.lastIndexOf(')') + 2).split(' ');
    return ((Number(f[11]) + Number(f[12])) * 1000) / hz();
  };
  const threads = new Map();
  try {
    for (const tid of readdirSync(`/proc/${pid}/task`)) {
      try {
        threads.set(tid, ms(`/proc/${pid}/task/${tid}/stat`));
      } catch {
        // the thread ended
      }
    }
    return { total: ms(`/proc/${pid}/stat`), threads };
  } catch {
    return { total: 0, threads };
  }
}

/** CPU ms between two cpuOf readings: in all, and of the busiest thread. */
function cpuSince(a, b) {
  let top = 0;
  for (const [tid, v] of b.threads) top = Math.max(top, v - (a.threads.get(tid) ?? 0));
  return { total: b.total - a.total, top };
}

/**
 * Each thread's time on a CPU (ms, to the ns: /proc's schedstat), in cpuOf's shape; cpuOf's (to
 * the clock tick, 10 ms) where there is no schedstat. A short warm-up tells the room's thread
 * from the runtime's helpers only at this resolution.
 */
export function threadTimes(pid) {
  const threads = new Map();
  try {
    for (const tid of readdirSync(`/proc/${pid}/task`)) {
      try {
        threads.set(tid, Number(readFileSync(`/proc/${pid}/task/${tid}/schedstat`, 'utf8').split(' ')[0]) / 1e6);
      } catch {
        // the thread ended, or no schedstat
      }
    }
  } catch {
    // no /proc
  }
  return threads.size ? { total: 0, threads } : cpuOf(pid);
}

/** The thread of a process that used the most CPU between two cpuOf or threadTimes readings (its id). */
export function busiest(a, b) {
  let top = null, most = -1;
  for (const [tid, v] of b.threads) {
    const used = v - (a.threads.get(tid) ?? 0);
    if (used > most) [top, most] = [tid, used];
  }
  return top;
}

// A worker thread of this process reads a thread's time on a CPU and its time ready but waiting
// for one (/proc/<pid>/task/<tid>/schedstat: both in ns) about every ms, until told to stop.
const SAMPLER = `
const { workerData, parentPort } = require('node:worker_threads');
const { readFileSync } = require('node:fs');
const { file, flag, max } = workerData;
const stop = new Int32Array(flag);
const at = new Float64Array(max), cpu = new Float64Array(max), wait = new Float64Array(max);
let n = 0;
while (Atomics.load(stop, 0) === 0 && n < max) {
  try {
    const f = readFileSync(file, 'utf8').split(' ');
    cpu[n] = Number(f[0]) / 1e6;
    wait[n] = Number(f[1]) / 1e6;
  } catch {
    break;
  }
  at[n++] = performance.now();
  Atomics.wait(stop, 0, 0, 1);
}
parentPort.postMessage({ at: at.slice(0, n), cpu: cpu.slice(0, n), wait: wait.slice(0, n) });
`;

/**
 * Starts reading a thread (where /proc has schedstat); stop() resolves to {busy, wait}: busyOf of
 * its time on a CPU and of its time waiting for one (empty lists elsewhere; a second stop() gives
 * the same). The reading thread never keeps the process alive.
 */
export function sampleBusy(pid, tid, seconds) {
  const flag = new SharedArrayBuffer(4);
  const file = `/proc/${pid}/task/${tid}/schedstat`;
  const none = { at: [], cpu: [], wait: [] };
  let worker = null, done = Promise.resolve(none);
  try {
    readFileSync(file);
    worker = new Worker(SAMPLER, { eval: true, workerData: { file, flag, max: Math.ceil(seconds * 1500) + 1000 } });
    worker.unref();
    done = new Promise((resolve) => {
      worker.once('message', resolve);
      worker.once('error', () => resolve(none));
      worker.once('exit', () => resolve(none));
    });
  } catch {
    // no schedstat here
  }
  let out = null;
  return {
    async stop() {
      if (!out) {
        Atomics.store(new Int32Array(flag), 0, 1);
        Atomics.notify(new Int32Array(flag), 0);
        const { at, cpu, wait } = await done;
        await worker?.terminate();
        out = { busy: busyOf(at, cpu), wait: busyOf(at, wait) };
      }
      return out;
    },
  };
}

/**
 * From a thread's CPU time (ms) read at times at (ms): for each reading, the share of the tick
 * (1/60 s) after it that the thread spent on a CPU (0 .. 1). Its mean is how busy the thread was;
 * its p99 and max, how close the busiest ticks came to a whole tick of work (at 1, the room's
 * thread worked for a whole tick: the next tick waited). The same of its time waiting for a CPU
 * says how much the machine held it back.
 */
export function busyOf(at, cpu) {
  const out = [];
  for (let i = 0, j = 0; i < at.length; i++) {
    j = Math.max(j, i + 1);
    while (j < at.length && at[j] < at[i] + TICK_MS) j++;
    if (j >= at.length) break;
    out.push(Math.min(1, (cpu[j] - cpu[i]) / (at[j] - at[i])));
  }
  return out;
}

export function rssOf(pid) {
  try {
    const m = /VmRSS:\s+(\d+) kB/.exec(readFileSync(`/proc/${pid}/status`, 'utf8'));
    return m ? Number(m[1]) * 1024 : 0;
  } catch {
    return 0;
  }
}

// ---------------------------------------------------------------- the hosts

/** The Node host as a child process (load/node_host.mjs). */
export async function nodeHost(keys, reports) {
  const child = fork(fileURLToPath(new URL('./node_host.mjs', import.meta.url)), [], {
    env: { ...process.env, LOAD_TICKET_KEY: keys.ticket, LOAD_SERVER_KEY: keys.server },
    execArgv: ['--disable-warning=ExperimentalWarning'],
    stdio: ['ignore', 'inherit', 'inherit', 'ipc'],
  });
  const waiting = [];
  const logs = [];
  let first = null;
  child.on('message', (m) => {
    if (m.report) reports.push(m.report);
    else if (m.log) logs.push(m.log);
    else if (m.port) first = m;
    else waiting.shift()?.(m);
  });
  const ask = (m) => new Promise((resolve) => {
    waiting.push(resolve);
    child.send(m);
  });
  try {
    await until(() => first !== null, 60000, 'the Node host did not start');   // a busy machine starts it slowly
  } catch (e) {
    child.kill('SIGKILL');
    throw new Error(`${e.message}\n${logs.join('\n')}`, { cause: e });
  }
  return {
    kind: 'node',
    pid: child.pid,
    url: async (room) => `ws://127.0.0.1:${first.port}/v1/match/${room}`,
    rss0: first.rss,
    logs,
    make: async (config) => (await ask({ make: config })).made,
    open: () => ask({ window: true }),
    close: async () => (await ask({ window: false })).stats,
    stop: async () => {
      const gone = new Promise((r) => child.once('exit', r));
      child.send({ stop: true });
      await Promise.race([gone, sleep(5000)]);
      child.kill('SIGKILL');
    },
  };
}

/** The modules of src/ that the Cloudflare host loads (src/node/ is the Node host's). */
function cfModules() {
  const out = [];
  const walk = (dir) => {
    for (const e of readdirSync(dir, { withFileTypes: true })) {
      const p = join(dir, e.name);
      if (e.isDirectory()) {
        if (relative(MATCH, p) !== join('src', 'node')) walk(p);
      } else if (e.name.endsWith('.js')) out.push(relative(MATCH, p).split('\\').join('/'));
    }
  };
  walk(join(MATCH, 'src'));
  // the Worker's main module first (wrangler.toml's main)
  const main = /^main\s*=\s*"([^"]+)"/m.exec(readFileSync(join(MATCH, 'wrangler.toml'), 'utf8'))[1];
  return [main, ...out.filter((m) => m !== main)];
}

/** workerd's config: wa-match as wrangler.toml has it (the keys test-only), the helper Worker, the report sink. */
export function workerdConfig({ dir, matchPort, loadPort, driverPort, keys, compat }) {
  const mods = cfModules().map((m) => `    (name = "${m}", esModule = embed "${m}"),`).join('\n');
  return `using Workerd = import "/workerd/workerd.capnp";

const config :Workerd.Config = (
  services = [
    (name = "wa-match", worker = .matchWorker),
    (name = "load", worker = .loadWorker),
    (name = "driver", external = (address = "127.0.0.1:${driverPort}", http = ())),
    (name = "disk", disk = (path = "${join(dir, 'do')}", writable = true)),
  ],
  sockets = [
    (name = "match", address = "127.0.0.1:${matchPort}", http = (), service = "wa-match"),
    (name = "load", address = "127.0.0.1:${loadPort}", http = (), service = "load"),
  ],
);

const matchWorker :Workerd.Worker = (
  modules = [
${mods}
  ],
  compatibilityDate = "${compat}",
  bindings = [
    (name = "MATCH_TICKET_KEY", text = "${keys.ticket}"),
    (name = "MATCH_SERVER_KEY_CF", text = "${keys.server}"),
    (name = "API", service = "load"),
    (name = "ROOM", durableObjectNamespace = "MatchRoomObject"),
    (name = "MM", durableObjectNamespace = "MatchmakerObject"),
  ],
  durableObjectNamespaces = [
    (className = "MatchRoomObject", uniqueKey = "wa-match-load-room", enableSql = true),
    (className = "MatchmakerObject", uniqueKey = "wa-match-load-mm", enableSql = true),
  ],
  durableObjectStorage = (localDisk = "disk"),
);

const loadWorker :Workerd.Worker = (
  modules = [(name = "cf_worker.js", esModule = embed "load/cf_worker.js")],
  compatibilityDate = "${compat}",
  bindings = [
    (name = "ROOM", durableObjectNamespace = (className = "MatchRoomObject", serviceName = "wa-match")),
    (name = "DRIVER", service = "driver"),
  ],
);
`;
}

/** The report sink workerd's helper Worker hands each report to (its signature checked). */
async function reportSink(keys, reports) {
  const server = createServer(async (req, res) => {
    const parts = [];
    for await (const c of req) parts.push(c);
    const body = new Uint8Array(Buffer.concat(parts));
    const signed = await checkSigned(keys.server, req.headers, 'POST', REPORT_PATH, body, Date.now());
    reports.push({ path: REPORT_PATH, signed, body: Buffer.from(body).toString('utf8') });
    res.writeHead(signed ? 200 : 401, { 'content-type': 'application/json' });
    res.end('{"ok":true}');
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return { port: server.address().port, close: () => new Promise((r) => server.close(r)) };
}

/** The Cloudflare host: workerd (the wrangler devDependency's) with wa-match's src/cf/ and the helper. */
async function cfHost(keys, reports) {
  const pkg = await import('workerd');                 // (a CommonJS module: its exports are the default)
  const workerd = typeof pkg.default === 'string' ? pkg.default : pkg.default.default;
  const compat = /^compatibility_date\s*=\s*"([^"]+)"/m.exec(readFileSync(join(MATCH, 'wrangler.toml'), 'utf8'))[1];
  const dir = mkdtempSync(join(tmpdir(), 'wa-match-load-cf-'));
  mkdirSync(join(dir, 'do'));
  symlinkSync(join(MATCH, 'src'), join(dir, 'src'));
  symlinkSync(join(MATCH, 'load'), join(dir, 'load'));
  const sink = await reportSink(keys, reports);
  const [matchPort, loadPort] = [await freePort(), await freePort()];
  writeFileSync(join(dir, 'config.capnp'), workerdConfig({ dir, matchPort, loadPort, driverPort: sink.port, keys, compat }));
  const logs = [];
  const child = spawn(workerd, ['serve', join(dir, 'config.capnp'), '--experimental'], { stdio: ['ignore', 'pipe', 'pipe'] });
  child.stdout.on('data', (d) => logs.push(String(d)));
  child.stderr.on('data', (d) => logs.push(String(d)));
  let up = false, last = 'no answer';
  const t0 = performance.now(), end = t0 + 60000;     // a busy machine starts it slowly
  const probe = await passedRoom(keys.server, 'x');   // a room's url as wa-api makes it: 426 without the upgrade
  while (!up && performance.now() < end && child.exitCode === null && child.signalCode === null) {
    try {
      const status = (await fetch(`http://127.0.0.1:${matchPort}/v1/match/${probe}`, { signal: AbortSignal.timeout(5000) })).status;
      up = status === 426;
      last = `HTTP ${status}`;
    } catch (e) {
      last = e.cause?.code ?? e.name;
    }
    if (!up) await sleep(50);
  }
  if (!up) {
    const how = child.exitCode !== null || child.signalCode !== null
      ? `it ended (code ${child.exitCode}, signal ${child.signalCode})`
      : `no answer on port ${matchPort} in ${((performance.now() - t0) / 1000).toFixed(1)} s (${last})`;
    child.kill('SIGKILL');
    await sink.close();
    rmSync(dir, { recursive: true, force: true });
    throw new Error(`load: workerd did not start: ${how}\n${logs.join('')}`);
  }
  return {
    kind: 'cf',
    pid: child.pid,
    url: async (room) => `ws://127.0.0.1:${matchPort}/v1/match/${await passedRoom(keys.server, room)}`,
    rss0: rssOf(child.pid),
    logs,
    make: async (config) => {
      const r = await fetch(`http://127.0.0.1:${loadPort}/make`, { method: 'POST', body: JSON.stringify(config) });
      return r.status === 200 && (await r.json()).made === true;
    },
    open() {
      this.cpu0 = cpuOf(child.pid);
      this.t0 = performance.now();
    },
    close() {
      const ms = performance.now() - this.t0;
      const cpu = cpuSince(this.cpu0, cpuOf(child.pid));
      return { ms, cpuMs: cpu.total, topMs: cpu.top, rss: rssOf(child.pid) };
    },
    stop: async () => {
      const gone = new Promise((r) => child.once('exit', r));
      child.kill('SIGTERM');
      await Promise.race([gone, sleep(5000)]);
      child.kill('SIGKILL');
      await sink.close();
      rmSync(dir, { recursive: true, force: true });
    },
  };
}

// ---------------------------------------------------------------- one run

/** What a failed run saw: the phones' phases, kicks and closes, the reports, the host's last log lines. */
export function stateOf(phones, reports, logs) {
  const tally = (f) => {
    const m = new Map();
    for (const p of phones) m.set(f(p), (m.get(f(p)) ?? 0) + 1);
    return [...m].map(([k, v]) => `${k} x ${v}`).join(', ');
  };
  const name = (ph) => Object.keys(PHASE).find((k) => PHASE[k] === ph) ?? String(ph);
  return [
    `  phones: ${phones.length}; phase ${tally((p) => name(p.phase))}; kick ${tally((p) => p.kick)}; closed ${tally((p) => p.code)}`,
    `  phone 0: result ${phones[0]?.result ? `winner ${phones[0].result.winner} reason ${phones[0].result.reason}` : 'none'}`,
    `  reports: ${reports.map((r) => /"kind":"(\w+)"/.exec(r.body)?.[1] ?? '?').join(', ') || 'none'}`,
    `  the host's log (last lines):`,
    ...logs.join('').split('\n').filter(Boolean).slice(-40).map((l) => `    ${l}`),
  ].join('\n');
}

/** One room of n phones on one host: what the window measured (see the top of this file). */
export async function run(kind, n, { seconds = 20, warm = 3, seed = 1, batch = 0, phase = 'fight', log = () => {} } = {}) {
  const keys = { ticket: randomBytes(32).toString('hex'), server: randomBytes(32).toString('hex') };
  const reports = [];
  const host = kind === 'node' ? await nodeHost(keys, reports) : await cfHost(keys, reports);
  const phones = [];
  let pump = null, busy = null, watch = null;
  try {
    const config = roomConfig(n, `load-${kind}-${n}-${seed}`);
    if (!(await host.make(config))) throw new Error('load: the room was not made');
    const now = Date.now();
    const url = await host.url(config.id);
    for (const p of config.players) {
      const ticket = await signTicket(keys.ticket, {
        room: config.id, account: p.account, slot: p.slot, team: p.team, mode: config.mode, name: `L${p.slot}`, outfit: 'night',
      }, now);
      phones.push(new Phone({ url, ticket, slot: p.slot, seed: seed * 1000 + p.slot, batch, spots: Math.ceil(seconds * 40) + 64 }));
    }
    for (let i = 0; i < phones.length; i += 25) await Promise.all(phones.slice(i, i + 25).map((p) => p.open()));
    for (const p of phones) p.hello();
    await until(() => phones.every((p) => p.welcome || p.kick !== null), 20000, 'no WELCOME for every phone');
    const kicked = phones.filter((p) => p.kick !== null);
    if (kicked.length) throw new Error(`load: ${kicked.length} phones kicked at the join (KICK ${kicked[0].kick})`);
    pump = setInterval(() => {
      const t = performance.now();
      for (const p of phones) p.pump(t);
    }, 4);
    for (const p of phones) p.ready();
    if (phase === 'fight') await until(() => phones[0].phase === PHASE.FIGHT, 60000, 'the match did not reach FIGHT');
    log(`${kind} ${n}: ${phase === 'fight' ? 'in FIGHT' : 'joined'}; warming ${warm} s`);
    const warm0 = threadTimes(host.pid);
    await sleep(warm * 1000);
    busy = sampleBusy(host.pid, busiest(warm0, threadTimes(host.pid)), seconds);   // the room's thread

    // the window
    for (const p of phones) p.window(true);
    const lag = monitorEventLoopDelay({ resolution: 1 });   // this process's own delay (the phones' side)
    lag.enable();
    await host.open();
    const phases = new Set();
    watch = setInterval(() => phases.add(phones[0].phase), 100);
    await sleep(seconds * 1000);
    const srv = await host.close();
    const thread = await busy.stop();
    lag.disable();
    clearInterval(watch);
    for (const p of phones) p.keepSpots = false;
    const win = srv.ms / 1000;
    const sum = (k) => phones.reduce((a, p) => a + p.c[k], 0);
    const seen = { late: [], gaps: [], shift: [] };
    for (const p of phones) p.arrivals(seen);
    const out = {
      host: kind, players: n, mode: config.mode, batch: phones[0].b, snapEvery: phones[0].welcome.snapEvery,
      phases: [...phases].map((ph) => Object.keys(PHASE).find((k) => PHASE[k] === ph) ?? String(ph)),
      seconds: win,
      in: sum('up') / win, out: sum('down') / win,
      upBytes: sum('upBytes') / n / win, upFrames: sum('upFrames') / n / win,
      downBytes: sum('downBytes') / n / win, downFrames: sum('downFrames') / n / win,
      snaps: sum('snaps') / n / win, missedSnaps: sum('missed'),
      queue: { late: sum('qLate'), early: sum('qEarly'), empty: sum('qEmpty'), of: sum('snaps') },
      lateMs: spread(seen.late), gapMs: spread(seen.gaps), shiftMs: spread(seen.shift),
      cpu: srv.cpuMs / srv.ms, cpuPerTick: srv.cpuMs / (win * 60), busy: spread(thread.busy), wait: spread(thread.wait),
      rss: srv.rss, rss0: host.rss0,
      kicks: phones.filter((p) => p.kick !== null).length, errors: phones.reduce((a, p) => a + p.errors, 0),
      phonesLag: { p99: lag.percentile(99) / 1e6, max: lag.max / 1e6 },
      machine: { load: loadavg()[0], cpus: cpus().length, cpu: cpus()[0]?.model ?? '' },
    };
    if (kind === 'node') Object.assign(out, { step: srv.step, snapStep: srv.snapStep, restStep: srv.restStep, wake: srv.wake, wakeLate: srv.late, elu: srv.elu, heap: srv.heap, msgUs: srv.msgs ? (srv.msgMs * 1000) / srv.msgs : 0, inputs: srv.counts });
    else {
      // the ticks the room stepped (a stall it skipped steps fewer than the clock's): its snapshots x snap_every
      const stepped = (sum('snaps') / n) * out.snapEvery;
      Object.assign(out, { thread: srv.topMs / srv.ms, threadPerTick: srv.topMs / (win * 60), threadPerStep: stepped ? srv.topMs / stepped : 0 });
    }

    // the end: all but one leave; the result's report
    for (const p of phones.slice(1)) p.leave();
    await until(() => phones[0].result !== null, 15000, 'no RESULT');
    await until(() => reports.some((r) => r.body.includes('"kind":"result"')), 15000, 'no result report');
    const rep = reports.find((r) => r.body.includes('"kind":"result"'));
    const row = JSON.parse(rep.body).row;
    const counts = { missing: 0, late: 0, early: 0, duplicate: 0, impossible: 0, dropped: 0 };
    for (const p of row.players) for (const k of Object.keys(counts)) counts[k] += p.counts[k] ?? 0;
    Object.assign(out, { lateTicks: row.lateTicks, endTick: row.endTick, reason: row.reason, counts, signed: rep.signed !== false, tampers: reports.filter((r) => r.body.includes('"kind":"tamper"')).length });
    return out;
  } catch (e) {
    throw new Error(`${e.message}\n${stateOf(phones, reports, host.logs)}`, { cause: e });
  } finally {
    clearInterval(pump);
    clearInterval(watch);
    await busy?.stop();
    for (const p of phones) p.close();
    await host.stop();
  }
}

// ---------------------------------------------------------------- the table

const f1 = (v) => v.toFixed(1);
const f2 = (v) => v.toFixed(2);
const f3 = (v) => v.toFixed(3);
const mb = (v) => (v / 1048576).toFixed(0);

export function line(r) {
  const tick = r.host === 'node'
    ? `step ${f3(r.step.mean)}/${f3(r.step.p99)}/${f2(r.step.max)} ms (with snapshots ${f3(r.snapStep)}, without ${f3(r.restStep)}), wake late p99 ${f1(r.wakeLate.p99)} ms, msg ${f1(r.msgUs)} us`
    : `room thread ${f1(r.thread * 100)} % (${f3(r.threadPerTick)} ms a tick of the clock, ${f3(r.threadPerStep)} ms a tick it stepped)`;
  return [
    `${r.host.padEnd(4)} ${String(r.players).padStart(3)} players (b ${r.batch}, snap ${r.snapEvery}, ${r.phases.join('+')}, ${f1(r.seconds)} s)`,
    `  ${tick}; process CPU ${f1(r.cpu * 100)} % of a core (${f3(r.cpuPerTick)} ms a tick)`,
    `  the room's thread on a CPU, a tick at a time: mean ${f1(r.busy.mean * 100)} / p50 ${f1(r.busy.p50 * 100)} / p99 ${f1(r.busy.p99 * 100)} / max ${f1(r.busy.max * 100)} % (${r.busy.n} readings); waiting for a CPU mean ${f1(r.wait.mean * 100)} / p99 ${f1(r.wait.p99 * 100)} / max ${f1(r.wait.max * 100)} %`,
    `  in ${f1(r.in)}/s, out ${f1(r.out)}/s; a player: up ${f1(r.upBytes)} B/s (${f1(r.upFrames)} framed), down ${f1(r.downBytes / 1024)} KB/s (${f1(r.downFrames / 1024)} framed), ${f1(r.snaps)} snapshots/s`,
    `  RSS ${mb(r.rss)} MB (${mb(r.rss0)} before the room)${r.heap ? `, heap ${mb(r.heap)} MB` : ''}; the phones' own delay p99 ${f1(r.phonesLag.p99)} / max ${f1(r.phonesLag.max)} ms; the machine's load ${f1(r.machine.load)} on ${r.machine.cpus} CPUs`,
    `  late: snapshots p50 ${f1(r.lateMs.p50)} / p99 ${f1(r.lateMs.p99)} / max ${f1(r.lateMs.max)} ms against the second before; gaps p99 ${f1(r.gapMs.p99)} / max ${f1(r.gapMs.max)} ms (every ${f1((r.snapEvery * 1000) / 60)}); the room's clock fell back ${f1(r.shiftMs.mean)} ms (max ${f1(r.shiftMs.max)}); ${r.missedSnaps} missed`,
    `  snapshots saying the queue was empty ${r.queue.empty}, ticks came late ${r.queue.late}, early ${r.queue.early} (of ${r.queue.of})${r.inputs ? `; input ticks in the window missing ${r.inputs.missing}, late ${r.inputs.late}, early ${r.inputs.early}` : ''}`,
    `  the whole match: room late ticks ${r.lateTicks}; input ticks missing ${r.counts.missing}, late ${r.counts.late}, early ${r.counts.early}; kicks ${r.kicks}, tampering ${r.tampers}`,
  ].join('\n');
}

async function main(argv) {
  const opt = { hosts: 'node,cf', players: '2,8,50,100', seconds: '20', warm: '3', seed: '1', batch: '0', phase: 'fight', json: '' };
  for (let i = 0; i < argv.length; i += 2) {
    const k = argv[i].replace(/^--/, '');
    if (!(k in opt) || argv[i + 1] === undefined) throw new Error(`load: unknown option ${argv[i]}`);
    opt[k] = argv[i + 1];
  }
  const results = [];
  for (const kind of opt.hosts.split(',')) {
    for (const n of opt.players.split(',').map(Number)) {
      const r = await run(kind, n, {
        seconds: Number(opt.seconds), warm: Number(opt.warm), seed: Number(opt.seed), batch: Number(opt.batch), phase: opt.phase,
        log: (s) => console.error(s),
      });
      results.push(r);
      console.log(line(r));
    }
  }
  if (opt.json) writeFileSync(opt.json, JSON.stringify(results, null, 2));
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  main(process.argv.slice(2)).catch((e) => {
    console.error(e.stack || String(e));
    process.exit(1);
  });
}
