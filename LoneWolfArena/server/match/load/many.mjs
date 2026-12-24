// HOW MANY PLAYERS A MACHINE HOLDS (design/MATCH_SERVER.txt, LOAD TEST): the match server in several
// processes (MATCH_PROCS, src/node/machine.js), filled up with honest phones over real WebSockets until its
// ticks come late, with one process, two and three. On this machine only, never against a live server;
// on a machine rented for it: world/linode.mjs load.
//
//   node match/load/many.mjs [--procs 1,2,3] [--modes solo,squad,br] [--seconds 60] [--json FILE]
//                            [--server-cores 0-3 --phone-cores 4-7] [--asks 10,100,333 [--seats 1000,10000]]
//                            [--by front] [--serve PORT] [--most N]
//
// For each mode and each N: the parent with N room processes, full at 95 % of a core (MATCH_FULL_AT). A room
// more every second, asked for as wa-api does (2, 8 or 100 players who search, signed), its phones in
// processes of their own (many_parts.mjs), until the ticks of a process come late (1 % of them) or the
// server says it is full. Then a tenth of the rooms ends, and once all others fight, --seconds are
// measured. Still late: a tenth less again, twice at most. A room that is over is replaced.
//
//   a core     players for each process that holds rooms;  against 1: the players against those of one process
//   late       ticks that came more than 8 ms late, % (of the process that has the most);  worst: ms
//   skipped    ticks that were left out because a room was too far behind
//   parent     the CPU of the process that takes all calls;  busy: how busy each room process was
//   phones     how busy the phones' own processes were (the busiest one)
//
// PASS: three processes hold at least 2.6 times the players of one, two at least 1.8 times.
// NOT VALID: a phones' process was more than 85 % busy, or the server had to wait for a processor more than
// 2 % of the time: then the numbers tell of the phones or of another program, not of the server.
//
// --asks: so many asks a second at the parent alone, while it keeps so many seats: its CPU, and how fast it
// answers. --by front: half of what the most processes held once more, through the front (FRONT:
// its name; it passes matches on to PORT, 8080): what a phone costs there. --serve: all of this, and GET
// /state on that port says how far it is and at the end the whole table. --most: no more rooms than so
// many, for a quick try.
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { cpus, tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM_PATH } from '../src/host/mm.js';
import { signedJson } from '../src/host/sign.js';
import { signTicket } from '../src/host/ticket.js';
import { cpuOf, spread, until } from './load.mjs';

const MODES = { solo: [MODE.SOLO, 2], squad: [MODE.SQUAD, 8], br: [MODE.BR, 100] };
const FULL_AT = 95;                                 // MATCH_FULL_AT here: the ticks say when it is enough, not the setting
const LATE = 1;                                     // % of the ticks: no more than this ...
const LATES = 5;                                    // ... so many seconds in a row (a new process has a slow moment or two)
const FULL = 15;                                    // so many seconds without a new room: the server is full (what its rooms really
                                                    // cost it learns within a minute, and after a late moment it waits for ten calm seconds)
export const BUSY = 85;                             // a phones' process: % of its time at most
export const WAITED = 2;                            // the server: % of its time at most that it waits for a processor
const START_MS = 120000;                            // (a busy machine starts processes slowly)
const TRIES = 5;                                    // an ask whose line breaks: so many times at most
const PARTS = fileURLToPath(new URL('./many_parts.mjs', import.meta.url));
const EMPTY = fileURLToPath(new URL('./empty_rooms.mjs', import.meta.url));
const COMMIT = /(?:^|\/)([0-9a-f]{40})(?:\/|$)/.exec(PARTS)?.[1] ?? '';
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const mean = (l) => l.reduce((a, b) => a + b, 0) / (l.length || 1);
const processes = (n) => `${n} process${n === 1 ? '' : 'es'}`;
const roomsOf = (n) => `${n} room${n === 1 ? '' : 's'}`;

/** How many times the players of one process n of them have to hold. */
export const needed = (n) => (n === 2 ? 1.8 : Math.round((n * 26) / 3) / 10);

// ---------------------------------------------------------------- processors

/** '0-2,5' as [0, 1, 2, 5]. */
export const coresOf = (text) => text.split(',').flatMap((p) => {
  const [a, b = a] = p.split('-').map(Number);
  if (!Number.isInteger(a) || !Number.isInteger(b) || b < a) throw new Error(`many: which cores are ${text}?`);
  return Array.from({ length: b - a + 1 }, (_, i) => a + i);
});

/** Two halves of the machine: threads that share one core are never on both sides. siblings: thread_siblings_list of every CPU. */
export function halvesOf(siblings) {
  const pairs = [...new Set(siblings.map((s) => coresOf(s).join()))].map(coresOf);
  const half = Math.ceil(pairs.length / 2);
  const side = (list) => list.flat().sort((a, b) => a - b).join();
  return pairs.length < 2 ? null : { server: side(pairs.slice(0, half)), phones: side(pairs.slice(half)) };
}
function siblings() {
  try {
    return cpus().map((_, i) => readFileSync(`/sys/devices/system/cpu/cpu${i}/topology/thread_siblings_list`, 'utf8').trim());
  } catch {
    return [];                                      // (this system does not say)
  }
}

/** How long a process's main thread was ready and had to wait for a processor, ms so far (null: this system does not say). */
function waited(pid) {
  try {
    return Number(readFileSync(`/proc/${pid}/task/${pid}/schedstat`, 'utf8').split(' ')[1]) / 1e6;
  } catch {
    return null;
  }
}

/** CPU ms of the front so far: of Caddy where it can be seen, else all the machine did beside these processes. */
function frontOf(own) {
  const name = (pid) => {
    try {
      return readFileSync(`/proc/${pid}/comm`, 'utf8').trim();
    } catch {
      return '';
    }
  };
  const caddy = readdirSync('/proc').filter((d) => /^\d+$/.test(d) && name(d) === 'caddy');
  const sum = (pids) => pids.reduce((t, p) => t + cpuOf(p).total, 0);
  if (caddy.length) return sum(caddy);
  const [user, nice, system, , , irq, soft] = readFileSync('/proc/stat', 'utf8').split('\n')[0].split(/\s+/).slice(1).map(Number);
  return (user + nice + system + irq + soft) * 10 - sum(own);
}

// ---------------------------------------------------------------- the processes

/** A process of many_parts.mjs: { child, lines: what it logged, heard(m), send, ask(word, answer) }. */
function part(role, { cores = null, env = process.env } = {}) {
  const args = ['--disable-warning=ExperimentalWarning', PARTS, role];
  const [program, all] = cores ? ['taskset', ['-c', cores, process.execPath, ...args]] : [process.execPath, args];
  const child = spawn(program, all, { env, stdio: ['ignore', 'pipe', 'pipe', 'ipc'] });
  const p = { child, lines: [], heard: () => {}, said: new Map(), gone: null };
  for (const s of [child.stdout, child.stderr]) s.setEncoding('utf8').on('data', (t) => p.lines.push(...t.split('\n').filter(Boolean)));
  child.on('message', (m) => (p.said.has(m.t) ? p.said.get(m.t)(m) : p.heard(m)));
  child.on('error', (e) => (p.gone ??= e.message));
  p.ended = new Promise((r) => {
    child.on('exit', (code, signal) => r((p.gone ??= String(signal ?? code))));
  });
  p.send = (m) => child.connected && child.send(m, () => {});
  p.ask = async (word, answer = word) => {
    let got = null;
    p.said.set(answer, (m) => (got = m));
    if (word) p.send({ t: word });
    await until(() => got || p.gone !== null, START_MS, `the ${role} did not answer`).catch((e) => (p.gone ??= e.message));
    p.said.delete(answer);
    if (!got) throw new Error(`many: the ${role} ended (${p.gone})\n${p.lines.slice(-40).join('\n')}`);
    return got;
  };
  p.stop = async () => {
    p.send({ t: 'stop' });
    const late = setTimeout(() => child.kill('SIGKILL'), 10000);
    if (child.pid !== undefined) await p.ended;
    clearTimeout(late);
  };
  return p;
}

/** The match server with so many room processes. front: it listens where the front asks. empty: with room processes that cost nothing. */
async function serverOf(c, { procs, front = null, empty = false }) {
  const keys = { ticket: randomBytes(32).toString('hex'), server: randomBytes(32).toString('hex') };
  const dir = mkdtempSync(join(process.env.MATCH_DB ? dirname(process.env.MATCH_DB) : tmpdir(), 'wa-many-'));
  const p = part('server', {
    cores: c.serverCores,
    env: {
      ...process.env, MATCH_PROCS: String(procs), MATCH_FULL_AT: String(FULL_AT), MATCH_DB: join(dir, 'match.db'), MATCH_API_URL: c.api,
      MATCH_TICKET_KEY: keys.ticket, MATCH_SERVER_KEY_NODE: keys.server, ...(empty ? { ROOM_PROGRAM: EMPTY } : {}),
      MATCH_HOST: front ? process.env.MATCH_HOST ?? '127.0.0.1' : '127.0.0.1', PORT: String(front?.port ?? 0),
    },
  });
  const s = { keys, part: p };
  s.state = async () => {
    const r = await fetch(`${s.url}/state`, { signal: AbortSignal.timeout(START_MS) }).catch((e) => {
      throw new Error(`many: the server does not answer (${e.cause?.code ?? e.name})\n${p.lines.slice(-40).join('\n')}`);
    });
    return r.json();
  };
  s.stop = async () => {
    await p.stop();
    rmSync(dir, { recursive: true, force: true });
  };
  try {
    s.url = `http://127.0.0.1:${(await p.ask('', 'up')).port}`;
    for (const end = performance.now() + START_MS; (await s.state()).procs.some((x) => x.state === 'start');) {
      if (performance.now() > end) throw new Error(`many: not every process started\n${p.lines.slice(-40).join('\n')}`);
      await sleep(100);
    }
    s.pids = (await p.ask('pids')).pids;
  } catch (e) {
    await s.stop();
    throw e;
  }
  return s;
}

/**
 * One of wa-api's asks. It is made again when its line breaks: the server shuts one on which nothing came
 * for 5 s, and on a busy machine the next ask may go out on it before that is heard here.
 */
export async function ask(s, value) {
  let said = null;
  for (let tries = 1; !said; tries++) {
    const { headers, body } = await signedJson(s.keys.server, 'POST', MM_PATH, value, Date.now());
    said = await fetch(s.url + MM_PATH, { method: 'POST', headers, body }).then((r) => r.json()).catch((e) => {
      if (tries === TRIES) throw new Error(`many: the matchmaker does not answer (${e.cause?.code ?? e.name})\n${s.part?.lines.slice(-40).join('\n') ?? ''}`);
      return sleep(100 * tries);
    });
  }
  if (said.ok === false && said.err !== 'full' && said.err !== 'off') throw new Error(`many: the matchmaker says ${said.err}`);
  return said;
}

let people = 0;
const player = () => {
  const account = (++people).toString(16).padStart(32, '0');
  return { account, name: `L${people}`, outfit: 'night', q: `q${people}` };
};
const search = (p, mode) => ({ ...p, mode, proto: PROTO, numbers: NUMBERS_V });

/** n new players search until each has his seat: the room, or null when the server is full. */
async function gather(s, mode, n) {
  let left = Array.from({ length: n }, player);
  const seats = [];
  for (let k = 0; k < 40 && left.length; k++) {
    if (k) await sleep(Math.min(50 * k, 250));
    const said = await Promise.all(left.map((p) => ask(s, search(p, mode))));
    left = left.filter((p, i) => !(said[i].room && seats.push({ account: p.account, name: p.name, ...said[i] })));
    if (said.some((a) => a.err === 'full')) break;
  }
  await Promise.all(left.map((p) => ask(s, { account: p.account, leave: true })));
  return left.length ? null : { id: seats[0].room, seats };
}

/** The phones: rooms of them, each in the process that has the fewest. */
async function crowdOf(c) {
  const parts = Array.from({ length: c.phoneCores ? coresOf(c.phoneCores).length : Math.max(1, Math.floor(cpus().length / 2)) }, () => part('phones', { cores: c.phoneCores }));
  const crowd = { parts, rooms: new Map(), why: '' };                // rooms: id -> { p, n, fight }; why: how the last phone was cut off
  for (const p of parts) {
    p.phones = 0;
    p.heard = (m) => {
      const r = crowd.rooms.get(m.id);
      if (!r) return;
      if (m.t === 'fight') r.fight = true;
      if (m.t !== 'over') return;
      crowd.rooms.delete(m.id);
      p.phones -= r.n;
      if (m.why) crowd.why = m.why;
    };
  }
  crowd.open = async (s, { id, seats }, mode, at) => {
    const tickets = await Promise.all(seats.map((x) => signTicket(s.keys.ticket, { room: id, account: x.account, slot: x.slot, team: x.team, mode, name: x.name, outfit: 'night' }, Date.now())));
    const p = parts.reduce((a, b) => (b.phones < a.phones ? b : a));
    p.phones += seats.length;
    crowd.rooms.set(id, { p, n: seats.length, fight: false });
    p.send({ t: 'open', id, url: `${at}/v1/match/${id}`, seats: seats.map((x, i) => [x.slot, tickets[i]]), seed: people });
  };
  /** The newest rooms end, until so many are left. */
  crowd.keep = (count) => {
    const ids = [...crowd.rooms.keys()].slice(count);
    for (const p of parts) p.send({ t: 'close', ids: ids.filter((id) => crowd.rooms.get(id).p === p) });
    for (const id of ids) {
      const { p, n } = crowd.rooms.get(id);
      p.phones -= n;
      crowd.rooms.delete(id);
    }
  };
  crowd.stop = () => Promise.all(parts.map((p) => p.stop()));
  try {
    await Promise.all(parts.map((p) => p.ask('', 'up')));
  } catch (e) {
    await crowd.stop();
    throw e;
  }
  return crowd;
}

// ---------------------------------------------------------------- what is measured

/** Waits for the next second of the clock at (a list of one), and never tries to catch up. */
async function second(at) {
  at[0] = Math.max(at[0] + 1000, performance.now());
  await sleep(at[0] - performance.now());
}

/** One row: so many processes and rooms of this mode, as many as the ticks allow (only: or this many). front: through it. */
async function hold(c, { procs, mode, only = Infinity, front = null }) {
  const [m, n] = MODES[mode];
  const { crowd } = c;
  const { rooms } = crowd;
  crowd.why = '';
  const name = `${mode}, ${processes(procs)}${front ? ', through the front' : ''}`;
  const s = await serverOf(c, { procs, front });
  const at = front ? front.url : s.url.replace('http', 'ws');
  const one = async () => {
    const r = await gather(s, m, n);
    if (r) await crowd.open(s, r, m, at);
    return Boolean(r);
  };
  const note = (what) => {
    c.note(`${name}: ${what}`);
    front?.told(s.part);
  };
  try {
    note('it is filled up');
    const clock = [performance.now()];
    for (let lates = 0, misses = 0; rooms.size < only;) {
      misses = await one() ? 0 : misses + 1;
      await second(clock);
      const now = await s.state();
      lates = now.procs.some((p) => p.late >= LATE) ? lates + 1 : 0;
      note(roomsOf(rooms.size));
      if (rooms.size && (lates >= LATES || misses >= FULL)) break;
      if (misses * 1000 > START_MS) throw new Error(`many: ${name}: no room could be made (${crowd.why || 'the server is full'})\n${s.part.lines.slice(-40).join('\n')}`);
    }

    let row = null;
    for (let k = 0; !row || (row.late >= LATE && !row.why.length && rooms.size > 1 && only === Infinity && k < 3); k++) {
      const want = only === Infinity ? Math.max(1, Math.floor(rooms.size * 0.9)) : rooms.size;
      crowd.keep(want);
      const refill = async () => {
        if (rooms.size < want) await one();
      };
      note(`${roomsOf(want)}, until all fight`);
      // (what a process says of itself is about the last ten seconds)
      for (const from = performance.now(); performance.now() < from + Math.min(12, c.seconds) * 1000 || (![...rooms.values()].every((r) => r.fight) && performance.now() < from + START_MS);) {
        await second(clock);
        await refill();
      }
      row = await measured(c, s, { procs, mode, want, refill, clock, note, front });
    }
    return row;
  } finally {
    crowd.keep(0);
    await s.stop();
  }
}

async function measured(c, s, { procs, mode, want, refill, clock, note, front }) {
  const { crowd } = c;
  const own = () => [process.pid, ...s.pids, ...crowd.parts.map((p) => p.child.pid)];
  const read = () => ({
    at: performance.now(), parent: cpuOf(s.pids[0]).total, phones: crowd.parts.map((p) => cpuOf(p.child.pid).total), waits: s.pids.map(waited), front: front ? frontOf(own()) : 0,
  });
  note(`${roomsOf(want)}, measured for ${c.seconds} s`);
  for (const p of crowd.parts) p.send({ t: 'mark' });
  const a = read();
  const looks = [];
  while (looks.length < c.seconds) {
    await second(clock);
    looks.push(await s.state());
    await refill();
  }
  const b = read();
  const busy = await Promise.all(crowd.parts.map((p) => p.ask('read')));
  const ms = b.at - a.at;
  const of = (k) => looks[0].procs.map((_, i) => mean(looks.map((l) => l.procs[i]?.[k] ?? 0)));
  const sum = (k) => mean(looks.map((l) => l.procs.reduce((t, p) => t + p[k], 0)));
  const wait = a.waits.map((w, i) => (w === null || b.waits[i] === null ? null : (100 * (b.waits[i] - w)) / ms));
  const row = {
    mode, procs, rooms: Math.round(sum('rooms')), players: Math.round(sum('players')), late: Math.max(...of('late')),
    worst: Math.max(...looks.flatMap((l) => l.procs.map((p) => p.worst))), skipped: Math.ceil(sum('skipped') * looks.length / 10),
    busy: of('busy'), parent: (100 * (b.parent - a.parent)) / ms, phones: Math.max(...busy.map((x) => x.busy)),
    phonesCpu: b.phones.reduce((t, x, i) => t + (100 * (x - a.phones[i])) / ms, 0), waited: wait.includes(null) ? null : Math.max(...wait),
    cut: busy.reduce((t, x) => t + x.cut, 0), seconds: ms / 1000,
  };
  if (front) row.front = (100 * (b.front - a.front)) / ms;
  row.why = whyNot(row);
  if (row.cut) row.why.push(`${row.cut} phones were cut off in the middle of a match${crowd.why ? ` (${crowd.why})` : ''}`);
  return row;
}

/** What makes a row (or a line of the asks) say nothing about the server. */
export function whyNot({ phones, waited: w }) {
  const why = [];
  if (phones > BUSY) why.push(`the phones' own process was ${Math.round(phones)} % busy (${BUSY} at most)`);
  if (w === null) why.push('this system does not say whether the server had to wait for a processor');
  else if (w > WAITED) why.push(`the server had to wait for a processor ${w.toFixed(1)} % of the time (${WAITED} at most)`);
  return why;
}

/**
 * So many asks a second at the parent while it keeps so many seats: the same players search again and again,
 * two make a room and the first asks once more for his seat, as phones do. Each answer is timed from the moment its ask was due.
 */
async function asked(c, s, { seats, rate, crew }) {
  const [mode] = MODES.solo;
  const count = Math.max(6, Math.round(rate * Math.min(c.seconds, 20)));
  const a = { cpu: cpuOf(s.pids[0]).total, wait: waited(s.pids[0]), own: performance.eventLoopUtilization(), at: performance.now() };
  const took = [];
  let done = 0;
  await Promise.all(Array.from({ length: count }, async (_, k) => {
    const due = a.at + (1000 * k) / rate;
    await sleep(due - performance.now());
    const turn = Math.floor(k / 3) * 2, p = crew[(turn + (k % 3 === 1 ? 1 : 0)) % crew.length];
    if (k % 3 < 2) p.q = `a${++people}`;
    await ask(s, search(p, mode));
    took[k] = performance.now() - due;
    done = performance.now();
  }));
  const ms = done - a.at, w = waited(s.pids[0]);
  const { p50, p99 } = spread(took);
  const row = {
    seats, rate, got: (1000 * count) / ms, parent: (100 * (cpuOf(s.pids[0]).total - a.cpu)) / ms, p50, p99,
    phones: 100 * performance.eventLoopUtilization(a.own).utilization, waited: w === null || a.wait === null ? null : (100 * (w - a.wait)) / ms,
  };
  return { ...row, why: whyNot(row) };
}

async function asks(c, say, out) {
  const s = await serverOf(c, { procs: Math.max(...c.procs), empty: true });
  try {
    for (const seats of c.seats) {
      const crew = Array.from({ length: seats }, player);
      c.note(`the asks: ${seats} seats are given out`);
      for (let i = 0; i < seats; i += 50) for (let k = 0; k < 2; k++) await Promise.all(crew.slice(i, i + 50).map((p) => ask(s, search(p, MODES.solo[0]))));
      for (const rate of c.asks) {
        c.note(`the asks: ${rate} a second, ${seats} seats kept`);
        const row = await asked(c, s, { seats, rate, crew });
        out.asks.push(row);
        say(lineOfAsks(row));
      }
    }
  } finally {
    await s.stop();
  }
}

// ---------------------------------------------------------------- the table

const f1 = (v) => (v === null ? '?' : v.toFixed(1));
const cells = (list, widths) => list.map((v, i) => String(v).padStart(widths[i])).join('').trimEnd();
const ROW = [5, 4, 7, 9, 8, 11, 8, 10, 9, 10, 10];
export const HEAD = `${cells(['mode', 'N', 'rooms', 'players', 'a core', 'against 1', 'late %', 'worst ms', 'skipped', 'parent %', 'phones %'], ROW)}  busy % of each`;
export const lineOf = (r, one) => `${cells([r.mode, r.procs, r.rooms, r.players, Math.round(r.players / r.procs), one ? f1(r.players / one.players) : '-', f1(r.late), Math.round(r.worst), r.skipped, f1(r.parent), Math.round(r.phones)], ROW)}  ${r.busy.map(Math.round).join(' ')}${r.why.length ? '  NOT VALID' : ''}`;
const ASKS = [10, 14, 10, 11, 8, 10];
const HEAD_ASKS = cells(['seats kept', 'asks a second', 'done', 'parent %', 'half ms', '99 % ms'], ASKS);
const lineOfAsks = (r) => `${cells([r.seats.toLocaleString('en-US'), r.rate, f1(r.got), f1(r.parent), f1(r.p50), f1(r.p99)], ASKS)}${r.why.length ? '  NOT VALID' : ''}`;
const FRONT = [5, 4, 7, 9, 10, 16, 10];
const HEAD_FRONT = cells(['mode', 'N', 'rooms', 'phones', 'front %', 'for 100 phones', 'phones %'], FRONT);
const lineOfFront = (r) => `${cells([r.mode, r.procs, r.rooms, r.players, f1(r.front), f1((100 * r.front) / r.players), Math.round(r.phones)], FRONT)}${r.why.length ? '  NOT VALID' : ''}`;

/** The last lines: for each mode whether more processes hold more players, and what makes the numbers worth nothing. */
export function verdictOf({ rows, asks: ask1 = [], front = [] }) {
  const lines = [];
  let good = true;
  const no = (what, why) => {
    good = false;
    lines.push(`NOT VALID   ${what}: ${why}. So this says nothing about the server`);
  };
  for (const mode of new Set(rows.map((r) => r.mode))) {
    const own = rows.filter((r) => r.mode === mode);
    const bad = own.find((r) => r.why.length);
    if (bad) {
      no(`${mode}, ${processes(bad.procs)}`, bad.why.join('; '));
      continue;
    }
    const one = own.find((r) => r.procs === 1), top = own.reduce((a, b) => (b.procs > a.procs ? b : a));
    const late = own.find((r) => r.late >= LATE);
    if (late) {
      good = false;
      lines.push(`FAIL        ${mode}, ${processes(late.procs)}: ${f1(late.late)} % of the ticks still came late with a quarter fewer rooms`);
    } else if (!one || top === one) lines.push(`MEASURED    ${mode}: ${processes(top.procs)} held ${top.players} players in time (nothing to compare it with)`);
    else {
      const times = top.players / one.players, pass = times >= needed(top.procs);
      good &&= pass;
      lines.push(`${pass ? 'PASS' : 'FAIL'}        ${mode}: ${processes(top.procs)} held ${top.players} players in time, ${times.toFixed(2)} times those of one (${needed(top.procs)} is needed)`);
    }
  }
  for (const r of ask1) if (r.why.length) no(`${r.rate} asks a second`, r.why.join('; '));
  for (const r of front) if (r.why.length) no(`${r.mode} through the front`, r.why.join('; '));
  return { good, lines };
}

/**
 * The whole test. o: procs, modes, seconds, asks, serverCores, phoneCores, front ({ url, port, before, after, told }: --by
 * front), seats and most (rooms at most). say(line): the table as it grows; note(text):
 * what is being done.
 */
export async function run(o, { say = console.log, note = () => {} } = {}) {
  const c = { procs: [1], modes: ['solo'], seconds: 60, asks: [], seats: [1000, 10000], serverCores: null, phoneCores: null, front: null, most: Infinity, ...o, note };
  const out = {
    v: 1, commit: COMMIT, began: new Date().toISOString(), cores: cpus().length, processor: cpus()[0]?.model ?? '', node: process.version, serverCores: c.serverCores, phoneCores: c.phoneCores,
    seconds: c.seconds, rows: [], asks: [], front: [],
  };
  // (wa-api, which takes every report at once)
  const api = createServer((req, res) => {
    req.resume().on('end', () => res.writeHead(200, { 'content-type': 'application/json' }).end('{"ok":true}'));
  });
  await new Promise((r) => api.listen(0, '127.0.0.1', r));
  c.api = `http://127.0.0.1:${api.address().port}`;
  try {
    c.crowd = await crowdOf(c);
    say(`THE MATCH SERVER ON A MACHINE WITH ${out.cores} CORES${c.serverCores ? `: it runs on ${c.serverCores}, the phones on ${c.phoneCores}` : ''}`);
    say(HEAD);
    for (const mode of c.modes) {
      for (const procs of c.procs) {
        const row = await hold(c, { procs, mode, only: c.most });
        out.rows.push(row);
        say(lineOf(row, out.rows.find((r) => r.mode === mode && r.procs === 1)));
      }
    }
    if (c.asks.length) {
      say('ASKS AT THE PARENT ALONE, and how long an answer takes');
      say(HEAD_ASKS);
      await asks(c, say, out);
    }
    if (c.front) {
      say('THROUGH THE FRONT, with half of the rooms');
      say(HEAD_FRONT);
      for (const mode of c.modes) {
        const most = out.rows.filter((r) => r.mode === mode).reduce((a, b) => (b.procs > a.procs ? b : a));
        // (the port the front asks is the server's for so long, and comes back however that ends)
        await c.front.before();
        const row = await hold(c, { procs: most.procs, mode, only: Math.max(1, Math.ceil(most.rooms / 2)), front: c.front }).finally(c.front.after);
        out.front.push(row);
        say(lineOfFront(row));
      }
    }
  } finally {
    await c.crowd?.stop();
    api.closeAllConnections();
    api.close();
  }
  Object.assign(out, verdictOf(out));
  for (const l of out.lines) say(l);
  return out;
}

// ---------------------------------------------------------------- the command

/** GET /state on a port: how far the test is ({ v, load: { began, at, done, failed, lines, result } }); anything else: 404. */
function sayAt(port, told) {
  const w = { http: null };
  w.open = () => new Promise((resolve, reject) => {
    w.http = createServer((req, res) => {
      const yes = req.method === 'GET' && req.url === '/state';
      res.writeHead(yes ? 200 : 404, { 'content-type': yes ? 'application/json' : 'text/plain' }).end(yes ? JSON.stringify(told) : 'not found');
    });
    w.http.once('error', reject).listen(port, process.env.MATCH_HOST ?? '127.0.0.1', resolve);
  });
  w.close = () => new Promise((r) => {
    w.http.close(r);
    w.http.closeAllConnections();
  });
  return w;
}

export function optionsOf(argv) {
  const o = { procs: '', modes: 'solo,squad,br', seconds: '60', asks: '', seats: '1000,10000', 'server-cores': '', 'phone-cores': '', by: '', json: '', serve: '', most: '' };
  for (let i = 0; i < argv.length; i += 2) {
    const k = argv[i].replace(/^--/, '');
    if (!argv[i].startsWith('--') || !Object.hasOwn(o, k) || argv[i + 1] === undefined) throw new Error(`many: unknown option ${argv[i]}`);
    o[k] = argv[i + 1];
  }
  const numbers = (text, most) => text.split(',').filter(Boolean).map(Number).map((n) => {
    if (!Number.isInteger(n) || n < 1 || n > most) throw new Error(`many: ${text}: whole numbers from 1 to ${most}`);
    return n;
  });
  const modes = o.modes.split(',');
  if (!modes.every((m) => Object.hasOwn(MODES, m))) throw new Error('many: --modes knows solo, squad and br');
  if (Boolean(o['server-cores']) !== Boolean(o['phone-cores'])) throw new Error('many: --server-cores and --phone-cores go together');
  if (o.by && o.by !== 'front') throw new Error('many: --by knows front');
  let sides = o['server-cores'] ? { server: o['server-cores'], phones: o['phone-cores'] } : null;
  if (sides) for (const list of Object.values(sides)) coresOf(list);
  if (o.serve) sides ??= halvesOf(siblings());
  const room = sides ? coresOf(sides.server).length : cpus().length;
  return {
    procs: numbers(o.procs || (room > 2 ? '1,2,3' : '1,2'), 32), modes, seconds: numbers(o.seconds, 3600)[0], asks: numbers(o.asks || (o.serve ? '10,100,333' : ''), 5000), seats: numbers(o.seats, 100000),
    most: numbers(o.most, 100000)[0] ?? Infinity,
    serverCores: sides?.server ?? null, phoneCores: sides?.phones ?? null, by: o.by || (o.serve && process.env.FRONT ? 'front' : ''), json: o.json, serve: o.serve && numbers(o.serve, 65535)[0],
  };
}

async function main(argv) {
  const { by, json, serve, ...o } = optionsOf(argv);
  const told = { v: 1, load: { began: Date.now(), at: 'it starts', done: false, failed: '', lines: [], result: null } };
  const at = serve ? sayAt(serve, told) : null;
  const say = (line) => {
    told.load.lines.push(line);
    console.log(line);
  };
  const note = (text) => {
    told.load.at = text;
    console.error(text);
  };
  if (by) {
    if (!process.env.FRONT) throw new Error('many: --by front needs the front\'s name in FRONT');
    // (while the server listens where the front asks, it says for this program how far the test is)
    const url = process.env.FRONT.includes('://') ? process.env.FRONT : `wss://${process.env.FRONT}`;
    o.front = { url, port: serve || Number(process.env.PORT ?? 8080), before: async () => at?.close(), after: async () => at?.open(), told: (p) => at && p.send({ t: 'told', told }) };
  }
  await at?.open();
  try {
    told.load.result = await run(o, { say, note });
    if (json) writeFileSync(json, JSON.stringify(told.load.result, null, 1));
  } catch (e) {
    if (!serve) throw e;
    told.load.failed = e.stack || String(e);
    console.error(told.load.failed);
  }
  told.load.done = true;
  if (!serve) process.exit(told.load.result.good ? 0 : 1);   // (with --serve it stays, until its machine goes)
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  main(process.argv.slice(2)).catch((e) => {
    console.error(e.stack || String(e));
    process.exit(1);
  });
}
