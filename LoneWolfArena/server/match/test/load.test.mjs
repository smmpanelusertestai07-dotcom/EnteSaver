// The load test (load/load.mjs; design/MATCH_SERVER.txt LOAD TEST) kept working: its rooms are the
// ones the matchmaker makes, and a short run on each host plays a match through over real sockets:
// the Node host, and wa-match's src/cf/ in workerd (Cloudflare's own runtime, on this machine). The
// phones keep the protocol's rates (TIMING), nobody is kicked, and the result comes back signed.
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { test } from 'node:test';
import { MODE, PHASE, PROTO, S } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM, Matchmaker, askOf } from '../src/core/matchmaker.js';
import { busiest, busyOf, line, roomConfig, run, sampleBusy, spread, stateOf, threadTimes } from '../load/load.mjs';
import { Phone, TICK_MS, mulberry32 } from '../load/phones.mjs';

const acc = (i) => i.toString(16).padStart(32, '0');

/** The room the matchmaker makes for n players asking for mode, each asking again as a phone does. */
function madeBy(n, mode) {
  let now = 0;
  const made = [];
  const mm = new Matchmaker({ now: () => now, roomId: (p) => `${p}x`, code: () => '123456', make: (c) => made.push(c) });
  for (; now <= MM.BR_WAIT_MS && !made.length; now += MM.POLL_MS) {
    for (let i = 1; i <= n && !made.length; i++) mm.ask(askOf({ account: acc(i), q: `q${i}`, mode, proto: PROTO, numbers: NUMBERS_V }));
  }
  assert.equal(made.length, 1, `one room for ${n}`);
  return made[0];
}

test("the load test's rooms have the matchmaker's shape: 1 v 1, SQUAD 4 v 4, BR", () => {
  for (const [n, mode] of [[2, MODE.SOLO], [8, MODE.SQUAD], [50, MODE.BR]]) {
    const mm = madeBy(n, mode);
    const ours = roomConfig(n, mm.id);
    for (const k of ['mode', 'map', 'teams', 'maxPlayers', 'numbers', 'rules']) assert.deepEqual(ours[k], mm[k], `${n}: ${k}`);
    const seats = (c) => c.players.map((p) => [p.slot, p.team]);
    assert.deepEqual(seats(ours), seats(mm), `${n}: the slots and their sides`);
  }
});

test('the load test: its percentiles and its seeded players', () => {
  assert.deepEqual(spread([]), { n: 0, mean: 0, p50: 0, p99: 0, max: 0 });
  const s = spread(Array.from({ length: 100 }, (_, i) => 100 - i));
  assert.deepEqual([s.n, s.mean, s.p50, s.p99, s.max], [100, 50.5, 51, 100, 100]);
  const a = mulberry32(7), b = mulberry32(7);
  const same = Array.from({ length: 5 }, () => a());
  assert.deepEqual(same, Array.from({ length: 5 }, () => b()));
  assert.ok(same.every((v) => v >= 0 && v < 1));
  // the same seed plays the same ticks; every stick within 1 and every pitch inside the limits
  const one = new Phone({ url: '', ticket: '', slot: 0, seed: 3 });
  const two = new Phone({ url: '', ticket: '', slot: 0, seed: 3 });
  for (let i = 0; i < 600; i++) {
    const t = one._tick();
    assert.deepEqual(t, two._tick());
    assert.ok(Math.hypot(t.mx, t.my) <= 127 * 1.01, 'the stick');
    assert.ok(Math.abs(t.pitch) < 0.35 * 32767 / (Math.PI / 2), 'the pitch');
  }
});

test("the load test's snapshot times: one late, the gaps, and a stall the room skipped", () => {
  // a phone in its window gets the room's SNAPSHOTs (its tick, the queue byte, the phase) at given times
  const phone = () => Object.assign(new Phone({ url: '', ticket: '', slot: 0, seed: 1, spots: 1024 }), { welcome: { snapEvery: 2 }, keepSpots: true });
  const snap = (p, tick, at) => {
    const b = new Uint8Array(11);
    b[0] = S.SNAPSHOT;
    new DataView(b.buffer).setUint32(1, tick, true);
    b[9] = 3;
    b[10] = PHASE.FIGHT;
    p._got(b, at);
  };
  const seen = (p) => {
    const out = { late: [], gaps: [], shift: [] };
    p.arrivals(out);
    return out;
  };
  // on time: every 2 ticks, 5 ms after its tick
  const even = phone();
  for (let t = 100; t < 700; t += 2) snap(even, t, t * TICK_MS + 5);
  let s = seen(even);
  assert.equal(s.late.length, 300);
  assert.ok(s.late.every((v) => Math.abs(v) < 1e-6), 'none late');
  assert.ok(s.gaps.every((v) => Math.abs(v - 2 * TICK_MS) < 1e-6), 'every 33 ms');
  assert.deepEqual(s.shift.map(Math.round), [0]);
  // one 20 ms late: only that one, and the gaps on both sides of it
  const one = phone();
  for (let t = 100; t < 700; t += 2) snap(one, t, t * TICK_MS + 5 + (t === 400 ? 20 : 0));
  s = seen(one);
  assert.deepEqual(s.late.map(Math.round).filter((v) => v !== 0), [20]);
  assert.deepEqual([Math.round(Math.max(...s.gaps)), Math.round(Math.min(...s.gaps))], [53, 13]);
  assert.deepEqual(s.shift.map(Math.round), [0]);
  // a stall of 12 ticks after tick 398: the room steps 6 at once (3 snapshots together, late) and
  // skips 6 (its clock 100 ms behind from then on). Late: the 3, and for one second the ones after
  // them (as a phone's buffer sees them); then none. The clock fell back 100 ms; the gap 233 ms.
  const skip = phone();
  for (let t = 100; t <= 398; t += 2) snap(skip, t, t * TICK_MS + 5);
  for (const t of [400, 402, 404]) snap(skip, t, 412 * TICK_MS + 5);
  for (let t = 406; t < 700; t += 2) snap(skip, t, t * TICK_MS + 105);
  s = seen(skip);
  const late = s.late.map(Math.round);
  assert.deepEqual(late.slice(150, 153), [200, 167, 133]);
  assert.equal(late.filter((v) => v === 100).length, 27, 'the second after the stall');
  assert.equal(late.filter((v) => v !== 0).length, 30);
  assert.equal(late.at(-1), 0, 'not every snapshot after a skip');
  assert.equal(Math.round(Math.max(...s.gaps)), 233);
  assert.deepEqual(s.shift.map(Math.round), [100]);
  assert.equal(skip.c.missed, 0, 'none missed: the room skips time, not snapshots');
  // nothing kept outside a window
  const off = phone();
  off.keepSpots = false;
  snap(off, 100, 0);
  s = seen(off);
  assert.deepEqual([s.late.length, s.gaps.length, s.shift.length], [0, 0, 0]);
});

test("the room's thread, a tick at a time: its share of each tick on a CPU, and which thread it is", () => {
  // its CPU time read every ms for 100 ms: idle, then 20 ms of work from 30 ms on, then half the
  // time from 60 ms on
  const at = [], cpu = [];
  let used = 0;
  for (let t = 0; t <= 100; t++) {
    at.push(t);
    cpu.push(used);
    if (t >= 30 && t < 50) used += 1;
    else if (t >= 60) used += 0.5;
  }
  const b = busyOf(at, cpu);
  assert.equal(b.length, 84, 'each reading with a whole tick after it');
  assert.deepEqual([b[0], b[30], b[83]], [0, 1, 0.5]);
  assert.equal(Math.max(...b), 1, 'a whole tick of work');
  assert.ok(b.every((v) => v >= 0 && v <= 1));
  assert.deepEqual(busyOf([], []), []);
  assert.deepEqual(busyOf([0, 5], [0, 5]), [], 'no tick after it: nothing');
  // the room's thread: the one that used the most CPU since the last reading
  const before = { threads: new Map([['11', 10], ['12', 5]]) };
  const after = { threads: new Map([['11', 12], ['12', 50], ['13', 7]]) };
  assert.equal(busiest(before, after), '12');
});

test("the room's thread is found by what it did, to the ns: a thread that works 30 ms between two readings", { skip: !existsSync('/proc/self/task') && 'no /proc here' }, async () => {
  // this process's main thread (its id is the process's) works 30 ms; its helpers wait. Read to
  // the clock tick (10 ms) the choice could fall on a helper (a short run measured the wrong one).
  const main = String(process.pid);
  const a = threadTimes(process.pid);
  assert.ok(a.threads.get(main) > 0, 'the main thread read');
  // (30 ms on a CPU, not of the clock: on a busy machine it waits for one in between)
  const end = performance.now() + 20000;
  while (threadTimes(process.pid).threads.get(main) - a.threads.get(main) < 30 && performance.now() < end);
  assert.equal(busiest(a, threadTimes(process.pid)), main);
  // reading it: its share of each tick on a CPU and waiting for one; the reading thread never keeps
  // the process alive
  const reading = sampleBusy(process.pid, String(process.pid), 1);
  const until = performance.now() + 200;
  while (performance.now() < until) await new Promise((r) => setImmediate(r));
  const got = await reading.stop();
  // (how much of each tick: busyOf's test; a machine this busy may even starve the reading thread)
  assert.equal(got.wait.length, got.busy.length, 'its wait for a CPU, read at the same times');
  assert.ok([...got.busy, ...got.wait].every((v) => v >= 0 && v <= 1), 'shares of a tick');
  assert.equal(await reading.stop(), got, 'a second stop gives the same');
  assert.deepEqual(await sampleBusy(process.pid, 'no-such-thread', 1).stop(), { busy: [], wait: [] }, 'no such thread: nothing');
});

test("the load phones' clock: a late snapshot does not hold it back; the room's early says it is ahead", () => {
  const p = new Phone({ url: '', ticket: '', slot: 0, seed: 1 });
  const snap = (tick, at, queue = 3) => {
    const b = new Uint8Array(11);
    b[0] = S.SNAPSHOT;
    new DataView(b.buffer).setUint32(1, tick, true);
    b[9] = queue;
    b[10] = PHASE.FIGHT;
    p._got(b, at);
  };
  p.welcome = { snapEvery: 3 };
  p._clock(5, true);                               // WELCOME: the room's tick 0 seen 5 ms after this phone's 0
  for (let t = 3; t <= 90; t += 3) snap(t, t * TICK_MS + 5);
  assert.equal(Math.round(p.off), 5, 'the earliest offset');
  // one snapshot 120 ms late: the clock stays where the earliest of the last 30 put it
  snap(93, 93 * TICK_MS + 125);
  assert.equal(Math.round(p.off), 5);
  // the room skipped 100 ms (its clock fell back): the next snapshots come 100 ms later. The clock
  // follows once the room says the phone's ticks came early (bit 6), not before
  for (let t = 96; t <= 105; t += 3) snap(t, t * TICK_MS + 105);
  assert.equal(Math.round(p.off), 5, 'still the earliest');
  snap(108, 108 * TICK_MS + 105, 3 | 0x40);
  assert.equal(Math.round(p.off), 105, 'early: set again from this snapshot');
});

test('a failed run says what it saw: the phones, the reports and the host\'s last log lines', () => {
  const phone = (phase, kick, code, result = null) => Object.assign(new Phone({ url: '', ticket: '', slot: 0, seed: 1 }), { phase, kick, code, result });
  const phones = [phone(5, null, 1000, { winner: 255, reason: 2 }), phone(5, null, 1000), phone(2, 16, 4016)];
  const logs = ['wa-match: a room failed: Error: boom\n    at step\n', ...Array.from({ length: 50 }, (_, i) => `line ${i}\n`)];
  const s = stateOf(phones, [{ body: '{"id":"x","kind":"tamper"}' }, { body: '{"kind":"result"}' }], logs);
  assert.match(s, /phones: 3; phase VOID x 2, FIGHT x 1; kick null x 2, 16 x 1; closed 1000 x 2, 4016 x 1/);
  assert.match(s, /phone 0: result winner 255 reason 2/);
  assert.match(s, /reports: tamper, result/);
  assert.match(s, /line 49$/);
  assert.doesNotMatch(s, /line 9\n/, 'only the last 40 lines');
  assert.match(stateOf([], [], []), /phones: 0;.*\n  phone 0: result none\n  reports: none/);
});

/**
 * A short run in which the machine gave the phones and the room's thread their time. One in which it did not (it has more to
 * do than its processor can) shows the machine and not the host: it is made again, five times at most, and the last one is
 * checked whatever it was.
 */
async function shortRun(kind) {
  for (let i = 1; ; i++) {
    const r = await run(kind, 2, { seconds: 1.5, warm: 0.5, phase: 'any' });
    if (i === 5 || (r.phonesLag.p99 < 30 && r.wait.mean < 0.5)) return r;
    await new Promise((done) => setTimeout(done, i * 2000));          // (the machine's busy moment passes)
  }
}

/** What a short run must show on either host. */
function check(r) {
  assert.equal(r.kicks, 0, 'nobody kicked');
  assert.equal(r.errors, 0, 'no ERROR');
  assert.equal(r.tampers, 0, 'no tampering reported');
  assert.equal(r.reason, 1, 'the match ended as the others left (LEFT)');
  assert.ok(r.signed, 'the report is signed with the server key');
  assert.ok(Number.isInteger(r.lateTicks), 'the room says its late ticks');
  // a phone sends 60 / b INPUTs and about 1.5 PING and PONG a second, never more; the room 60 /
  // snap_every snapshots (a busy machine may run either late, so the lower bounds are loose)
  const up = 60 / r.batch + 1.5, snaps = 60 / r.snapEvery;
  assert.ok(r.in / r.players >= up * 0.5 && r.in / r.players <= up * 1.25, `${r.in / r.players} messages a second up, not about ${up}`);
  assert.ok(r.snaps >= snaps * 0.5 && r.snaps <= snaps * 1.25, `${r.snaps} snapshots a second, not about ${snaps}`);
  assert.ok(r.downBytes > 0 && r.upFrames > r.upBytes, 'bytes counted, and the frames around them');
  assert.ok(r.rss > 0, 'the host process measured');
  // every phone's snapshot times read (their gaps about 1000 x snap_every / 60 ms)
  assert.equal(r.shiftMs.n, r.players, 'each phone says how far the room\'s clock fell back');
  assert.ok(r.gapMs.n > 0 && r.lateMs.n === r.gapMs.n + r.players, 'the snapshot times');
  assert.ok(r.gapMs.p50 > (r.snapEvery * 1000 / 60) * 0.5 && r.gapMs.p50 < (r.snapEvery * 1000 / 60) * 1.5, `the gaps ${r.gapMs.p50} ms`);
  if (existsSync('/proc/self/schedstat')) {
    assert.ok(r.busy.n > 0 && r.busy.max > 0 && r.busy.max <= 1, 'the room\'s thread read');
    assert.equal(r.wait.n, r.busy.n, 'and its wait for a CPU');
  }
  assert.match(line(r), /the room's thread on a CPU, a tick at a time: mean [\d.]+ \/ p50 [\d.]+ \/ p99 [\d.]+ \/ max [\d.]+ % \(\d+ readings\); waiting for a CPU mean [\d.]+ \/ p99 [\d.]+ \/ max [\d.]+ %/);
  assert.match(line(r), / ms against the second before; gaps p99 [\d.]+ \/ max [\d.]+ ms \(every [\d.]+\); the room's clock fell back -?[\d.]+ ms/);
}

test('a short load run on the Node host', async () => {
  const r = await shortRun('node');
  assert.equal(r.host, 'node');
  assert.equal(r.mode, MODE.SOLO);
  assert.equal(r.batch, 2);
  assert.ok(r.step.n > 0 && r.step.mean > 0, 'the steps timed');
  check(r);
});

test("a short load run on the Cloudflare host in workerd (wa-match's src/cf/ as deployed)", async () => {
  const r = await shortRun('cf');
  assert.equal(r.host, 'cf');
  assert.equal(r.snapEvery, 2);
  // the room thread's CPU a tick of the clock, and a tick it stepped (its snapshots x snap_every:
  // after a stall that skipped ticks it stepped fewer than the clock), both of the same CPU time
  assert.ok(r.threadPerTick > 0 && r.threadPerStep > 0, 'the room thread\'s CPU a tick');
  const stepped = r.snaps * r.snapEvery, clock = 60;
  assert.ok(Math.abs(r.threadPerStep * stepped - r.threadPerTick * clock) < 1e-9 * r.threadPerTick * clock, 'one CPU time, two counts of ticks');
  assert.match(line(r), /room thread [\d.]+ % \([\d.]+ ms a tick of the clock, [\d.]+ ms a tick it stepped\)/);
  check(r);
});
