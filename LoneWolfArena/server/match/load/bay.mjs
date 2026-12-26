// WHAT ROOMS ON THE BIG MAP COST (core/bay): some rooms of scripted walkers on this machine, over real WebSockets, on the Node
// host (load/node_host.mjs, a child process, so its CPU and memory are its own). The walkers go along the map's own ways at a
// run, pick up what lies there and shoot into the sky, so that nobody goes out while it measures.
//
//   node match/load/bay.mjs [--rooms 5] [--people 20] [--seconds 120] [--warm 5] [--village]
//
// --village: they all go to the middle of the map first and stay there (give them --warm 60). Nobody's server but its own.
import { randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { cpus, loadavg } from 'node:os';
import { fileURLToPath } from 'node:url';
import { BTN, MODE, PHASE, S, q } from '../src/core/codec.js';
import { BAY_MAP } from '../src/core/bay/map.js';
import { signTicket } from '../src/host/ticket.js';
import { nodeHost, until } from './load.mjs';
import { Phone, TICK_MS } from './phones.mjs';
import { BYTES, readBay } from '../../../tools/match/bay_map.mjs';

const map = readBay(readFileSync(BYTES)), to = map.ways.map(() => []);
for (const [a, b] of map.edges) { to[a].push(b); to[b].push(a); }
const middle = nearest(0, 0), hops = map.ways.map(() => Infinity);
hops[middle] = 0;
for (let line = [middle]; line.length; line = line.flatMap((i) => to[i].filter((j) => hops[j] === Infinity && (hops[j] = hops[i] + 1, true))));

function nearest(x, z) {
  let best = 0;
  map.ways.forEach((p, i) => { if ((p[0] - x) ** 2 + (p[2] - z) ** 2 < (map.ways[best][0] - x) ** 2 + (map.ways[best][2] - z) ** 2) best = i; });
  return best;
}

/** A phone whose fighter goes from point to point of the ways, where the room's snapshots say it is. */
export class Walker extends Phone {
  constructor(o) {
    super(o);
    this.village = o.village;
    this.x = this.z = NaN;
    this.next = this.was = -1;
    this.waited = 0;
    this.people = this.most = 0;
  }

  _got(bytes, now) {
    super._got(bytes, now);
    if (bytes[0] !== S.SNAPSHOT) return;
    const dv = new DataView(bytes.buffer, bytes.byteOffset);
    this.x = dv.getFloat32(11, true); this.z = dv.getFloat32(19, true);
    this.people += bytes[83];
    this.most = Math.max(this.most, bytes[83]);
  }

  _tick() {
    if (!(this.x > -1000)) return { mx: 0, my: 0, yaw: 0, pitch: 0, buttons: 0, hand: 0, stance: 0 };
    const p = map.ways[this.next];
    if (!p || Math.hypot(p[0] - this.x, p[2] - this.z) < 0.7 || ++this.waited > 480) {
      const at = p ? this.next : nearest(this.x, this.z);
      const near = to[at].filter((i) => i !== this.was), all = near.length ? near : to[at];
      const home = this.village ? all.filter((i) => hops[i] < hops[at] || Math.hypot(map.ways[i][0], map.ways[i][2]) < 40) : all;
      const from = home.length ? home : all;
      this.was = at;
      this.next = p || from.length === 0 ? from[Math.floor(this.rand() * from.length)] ?? at : at;
      this.waited = 0;
      return this._tick0();
    }
    return this._tick0();
  }

  _tick0() {
    const p = map.ways[this.next], fires = this.phase === PHASE.FIGHT && (this.sentSeq + this.slot * 17) % 120 < 30;
    return {
      mx: 0, my: q.stick8(1), yaw: q.yaw16(Math.atan2(-(p[0] - this.x), -(p[2] - this.z))), pitch: q.pitch16(fires ? 0.9 : 0),
      buttons: fires ? BTN.FIRE : BTN.SPRINT, hand: 0, stance: 0,
    };
  }
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

export async function run({ rooms = 5, people = 20, seconds = 120, warm = 5, village = false } = {}) {
  const keys = { ticket: randomBytes(32).toString('hex'), server: randomBytes(32).toString('hex') };
  const host = await nodeHost(keys, []);
  const phones = [];
  let pump = null;
  try {
    for (let r = 0; r < rooms; r++) {
      const id = `load-bay-${r}`, players = Array.from({ length: people }, (_, slot) => ({ account: (r * 100 + slot).toString(16).padStart(32, '0'), q: `q${slot}`, slot, team: slot }));
      if (!(await host.make({ id, mode: MODE.BR, map: BAY_MAP, teams: people, maxPlayers: people, players, rules: null }))) throw new Error('no room');
      const url = await host.url(id);
      for (const p of players) {
        const ticket = await signTicket(keys.ticket, { room: id, account: p.account, slot: p.slot, team: p.team, mode: MODE.BR, name: `L${p.slot}`, outfit: 'night' }, Date.now());
        phones.push(new Walker({ url, ticket, slot: p.slot, seed: r * 100 + p.slot, spots: seconds * 40 + 64, village }));
      }
    }
    for (let i = 0; i < phones.length; i += 20) await Promise.all(phones.slice(i, i + 20).map((p) => p.open().then(() => p.hello())));   // (HELLO within 5 s)
    await until(() => phones.every((p) => p.welcome), 90000, 'no WELCOME for every phone');
    pump = setInterval(() => { const t = performance.now(); for (const p of phones) p.pump(t); }, 4);
    for (const p of phones) p.ready();
    await until(() => phones.every((p) => p.phase === PHASE.FIGHT), 90000, 'the matches did not begin');
    await sleep(warm * 1000);
    for (const p of phones) { p.window(true); p.people = p.most = 0; }
    await host.open();
    await sleep(seconds * 1000);
    const s = await host.close(), sum = (k) => phones.reduce((a, p) => a + p.c[k], 0), S1 = s.ms / 1000;
    const bytes = phones.map((p) => p.c.downBytes / S1).sort((a, b) => a - b);
    return {
      rooms, people, seconds: S1, cores: cpus().length, load: loadavg()[0],
      cpu: s.cpuMs / s.ms, step: s.step, late: s.late, ticks: s.step.n, due: rooms * s.ms / TICK_MS, rss: s.rss, heap: s.heap,
      down: { mean: sum('downBytes') / S1 / phones.length, most: bytes.at(-1) }, up: sum('upBytes') / S1 / phones.length,
      seen: { mean: phones.reduce((a, p) => a + p.people, 0) / Math.max(1, sum('snaps') || phones.reduce((a, p) => a + p.nSpots, 0)), most: Math.max(...phones.map((p) => p.most)) },
      inputs: s.counts, live: phones.filter((p) => p.live).length,
    };
  } finally {
    clearInterval(pump);
    for (const p of phones) p.close();
    await host.stop();
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const o = {};
  for (let i = 2; i < process.argv.length; i++) {
    const k = process.argv[i].replace(/^--/, '');
    o[k] = k === 'village' ? true : Number(process.argv[++i]);
  }
  const r = await run(o), f = (x, d = 1) => x.toFixed(d);
  console.log(`${r.rooms} rooms of ${r.people} for ${f(r.seconds, 0)} s on ${r.cores} cores (the machine's load ${f(r.load, 0)}): ${f(r.cpu * 100, 0)} % of one core, `
    + `${f(r.rss / 1e6, 0)} MB (${f(r.heap / 1e6, 0)} of it heap); a tick ${f(r.step.mean, 2)} ms (half ${f(r.step.p50, 2)}, 99 of 100 ${f(r.step.p99, 1)}, longest ${f(r.step.max, 0)}); `
    + `${r.ticks} of ${f(r.due, 0)} ticks, woken late by ${f(r.late.p50, 1)} ms (99 of 100 ${f(r.late.p99, 0)}); a phone gets ${f(r.down.mean / 1000, 2)} kB/s (the most ${f(r.down.most / 1000, 2)}), `
    + `sends ${f(r.up / 1000, 2)}; ${f(r.seen.mean)} people in its snapshots (at most ${r.seen.most}); input ticks missing ${r.inputs.missing}, late ${r.inputs.late}; ${r.live} phones there at the end`);
  process.exit(0);
}
