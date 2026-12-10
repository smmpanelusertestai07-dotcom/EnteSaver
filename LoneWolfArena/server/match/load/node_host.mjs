// The load test's Node host (load/load.mjs starts it as a child process, so its CPU and memory are
// its own): the real NodeHost and NodeStore (src/node/) on a port of this machine, the store in a
// SQLite file of its own, the reports handed to the load test instead of wa-api. The room's code
// is not changed: each tick's step and each wake of its timer are only timed from outside, inside
// a window the load test opens and closes over IPC:
//   {make: config}  -> {made: true | false}
//   {window: true}  -> {window: true}        (the window opens: the counts from zero)
//   {window: false} -> {stats}               (it closes: what was measured in it)
//   {stop: true}    -> the process ends (the host stops as on SIGTERM)
// It says {port} once it listens, and {report} for each report its outbox sends.
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { performance } from 'node:perf_hooks';
import { NodeHost } from '../src/node/server.js';
import { NodeStore } from '../src/node/store.js';
import { MatchRoom } from '../src/core/room.js';

const KEEP = 1 << 16;                                   // timings kept per window at most
const steps = new Float64Array(KEEP);
const wakes = new Float64Array(KEEP);
const lates = new Float64Array(KEEP);
let nSteps = 0, nWakes = 0, measuring = false;
let snapMs = 0, snapN = 0, restMs = 0, restN = 0;   // the steps that send snapshots, and the others
let msgs = 0, msgMs = 0;

const step = MatchRoom.prototype._step;
MatchRoom.prototype._step = function timedStep(n, now) {
  if (!measuring) return step.call(this, n, now);
  const t = performance.now();
  step.call(this, n, now);
  const ms = performance.now() - t;
  if (nSteps < KEEP) steps[nSteps++] = ms;
  if (n % this.snapEvery === 0) {
    snapMs += ms;
    snapN++;
  } else {
    restMs += ms;
    restN++;
  }
};
const wake = MatchRoom.prototype.wake;
MatchRoom.prototype.wake = function timedWake() {
  if (!measuring || this.finished) return wake.call(this);
  const due = this.t0 + ((this.tick + 1) * 1000) / 60;
  const late = Date.now() - due;
  const t = performance.now();
  wake.call(this);
  if (nWakes < KEEP) {
    wakes[nWakes] = performance.now() - t;
    lates[nWakes++] = late;
  }
};
const message = MatchRoom.prototype.message;
MatchRoom.prototype.message = function timedMessage(conn, bytes, text) {
  if (!measuring) return message.call(this, conn, bytes, text);
  const t = performance.now();
  message.call(this, conn, bytes, text);
  msgMs += performance.now() - t;
  msgs++;
};

/** mean, p50, p99 and max of the first n values of a (ms). */
export function spread(a, n) {
  if (n === 0) return { n: 0, mean: 0, p50: 0, p99: 0, max: 0 };
  const s = Float64Array.from(a.subarray(0, n)).sort();
  let sum = 0;
  for (let i = 0; i < n; i++) sum += s[i];
  const at = (f) => s[Math.min(n - 1, Math.floor(f * n))];
  return { n, mean: sum / n, p50: at(0.5), p99: at(0.99), max: s[n - 1] };
}

const KEY_T = process.env.LOAD_TICKET_KEY;
const KEY_S = process.env.LOAD_SERVER_KEY;
const dir = mkdtempSync(join(tmpdir(), 'wa-match-load-'));
const store = new NodeStore({
  file: join(dir, 'match.db'),
  key: KEY_S,
  post: async (path, headers, body) => {
    process.send({ report: { path, headers, body: Buffer.from(body).toString('utf8') } });
    return { status: 200 };
  },
  log: (line) => process.send({ log: line }),
});
const host = new NodeHost({ ticketKey: KEY_T, serverKey: KEY_S, store, log: (line) => process.send({ log: line }) });
host.restore();
const { port } = await host.listen(0, '127.0.0.1');

/** The input ticks the rooms counted (TIMING), all players of all rooms together. */
function inputCounts() {
  const out = { missing: 0, late: 0, early: 0, duplicate: 0 };
  for (const room of host.rooms.values()) {
    for (const p of room.players ?? []) if (p?.counts) for (const k of Object.keys(out)) out[k] += p.counts[k];
  }
  return out;
}

let cpu0 = null, elu0 = null, t0 = 0, counts0 = null;
process.on('message', async (m) => {
  if (m.make) {
    process.send({ made: host.make(m.make) });
  } else if (m.window === true) {
    nSteps = nWakes = msgs = snapN = restN = 0;
    msgMs = snapMs = restMs = 0;
    counts0 = inputCounts();
    cpu0 = process.cpuUsage();
    elu0 = performance.eventLoopUtilization();
    t0 = performance.now();
    measuring = true;
    process.send({ window: true });
  } else if (m.window === false) {
    measuring = false;
    const ms = performance.now() - t0;
    const cpu = process.cpuUsage(cpu0);
    const elu = performance.eventLoopUtilization(elu0);
    const mem = process.memoryUsage();
    const counts = inputCounts();
    for (const k of Object.keys(counts)) counts[k] -= counts0[k];
    process.send({
      stats: {
        ms, step: spread(steps, nSteps), wake: spread(wakes, nWakes), late: spread(lates, nWakes),
        snapStep: snapN ? snapMs / snapN : 0, restStep: restN ? restMs / restN : 0,
        cpuMs: (cpu.user + cpu.system) / 1000, elu: elu.utilization, msgs, msgMs,
        rss: mem.rss, heap: mem.heapUsed, counts,
      },
    });
  } else if (m.stop) {
    await host.stop(500);
    rmSync(dir, { recursive: true, force: true });
    process.exit(0);
  }
});
process.send({ port, rss: process.memoryUsage().rss, heap: process.memoryUsage().heapUsed });
