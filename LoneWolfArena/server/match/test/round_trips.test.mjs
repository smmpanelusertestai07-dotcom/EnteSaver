// ROUND TRIPS (src/core/netcheck.js, room.js _lineHeld; design/MATCH_SERVER.txt): the paid rooms'
// cap on a join's round trip, off unless the host gives one (the runtime setting paid_rtt_cap_ms),
// measured with the room's own PINGs of the host's random values; and the measures the room hands
// its host (the socket, a kind and the ms: nothing of a player). The Cloudflare host's counts of
// them: cf_net.test.mjs.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { MatchRoom, LIMITS } from '../src/core/room.js';
import { C as CT, S, KICK, MODE, PHASE } from '../src/core/codec.js';
import { RESULT_REASON } from '../src/core/rules.js';
import { NET, KIND, PAID_ROOM, capOf, isPaidRoom, tripOf } from '../src/core/netcheck.js';
import { FakeHost, Phone, TICK_MS, claims } from './room_harness.mjs';

const PAID = 't-0123456789abcdef-fedcba9876543210';

/**
 * A 1 v 1 room of id `id` whose host gives the cap `cap` (ms), random numbers (random false: none)
 * and hears the measures (hook false: none of the three).
 */
function capRoom({ id = PAID, cap = 150, hook = true, random = true } = {}) {
  const tickets = { t0: claims(0, { room: id }), t1: claims(1, { room: id }) };
  const host = new FakeHost({ tickets });
  host.samples = [];
  if (hook) capHost(host, cap, random);
  const room = new MatchRoom(host, {
    id, mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2,
    players: [{ slot: 0, team: 0, account: 'acct-0' }, { slot: 1, team: 1, account: 'acct-1' }],
  });
  room.start();
  return { host, room };
}

/** The host gives the cap `cap` (ms), random numbers (random false: none) and hears the measures. */
function capHost(host, cap, random = true) {
  let x = 0x2545f491;
  host.samples ??= [];
  host.rttCap = () => cap;
  if (random) host.random32 = () => (x = (Math.imul(x, 1664525) + 1013904223) >>> 0);
  host.netSample = (conn, kind, ms) => host.samples.push({ conn, kind, ms });
  return host;
}

/** A 2 v 2 paid room (slots 0 and 2 on team 0, 1 and 3 on team 1) whose host gives the cap `cap`. rules: as wa-api gives them. */
function teamRoom({ cap = 150, rules = null } = {}) {
  const tickets = {}, players = [];
  for (let s = 0; s < 4; s++) {
    players.push({ slot: s, team: s % 2, account: `acct-${s}` });
    tickets[`t${s}`] = claims(s, { room: PAID, mode: MODE.DUO });
  }
  const host = capHost(new FakeHost({ tickets }), cap);
  const room = new MatchRoom(host, { id: PAID, mode: MODE.DUO, map: 1, teams: 2, maxPlayers: 4, players, rules });
  room.start();
  return { host, room };
}

const pings = (ph) => ph.all(S.PING);

/** The phone answers the room's newest probe exactly ms after the room sent it. */
function answer(host, room, ph, ms) {
  const ping = pings(ph).at(-1);
  const at = room.conns.get(ph).probe.sent.get(ping.time);
  assert.ok(at !== undefined && at + ms >= host.t, 'a probe still waiting for its answer');
  host.advance(at + ms - host.t);
  ph.send({ type: CT.PONG, time: ping.time });
}

/** The room's clock runs on until it has sent the phone its n-th PING. */
function nthPing(host, ph, n) {
  for (let i = 0; i < 600 && pings(ph).length < n; i++) host.advance(TICK_MS);
  assert.equal(pings(ph).length, n);
}

/** A first join refused for its line: each of the room's probes answered over the cap. */
function refused(host, room, ticket) {
  const ph = new Phone(room);
  ph.hello(ticket);
  for (let n = 1; n <= NET.PROBES; n++) {
    nthPing(host, ph, n);
    answer(host, room, ph, 220);
  }
  assert.equal(ph.code, 4000 + KICK.SLOW_LINE);
  return ph;
}

/** A first join measured within the cap (ms after each probe): let in, and READY. */
function admitted(host, room, ticket, ms = 40) {
  const ph = new Phone(room);
  ph.hello(ticket);
  answer(host, room, ph, ms);
  assert.ok(ph.welcome, `${ticket} let in`);
  ph.send({ type: CT.READY, ready: 1 });
  return ph;
}

/** The clock runs on ms; the phones let in answer the room's PINGs on the way (none goes IDLE). */
function live(host, phones, ms) {
  const end = host.t + ms;
  while (host.t < end) {
    host.advance(Math.min(250, end - host.t));
    for (const ph of phones) {
      const ping = ph.last(S.PING);
      if (ph.open && ping && ping !== ph.answered) {
        ph.answered = ping;
        ph.send({ type: CT.PONG, time: ping.time });
      }
    }
  }
}

test('the parts: paid rooms as the matchmaker knows them, the cap\'s value, a round trip', () => {
  assert.deepEqual(KIND, { EDGE: 0, ROOM: 1, PROBE: 2 });
  assert.ok(isPaidRoom(PAID));
  for (const id of ['q-0123456789abcdef', 'c-0123456789abcdef', 'room-1', `${PAID}x`, PAID.toUpperCase(), null]) assert.equal(isPaidRoom(id), false, String(id));
  // the same shape as the matchmaker's own (core/matchmaker.js PAID_ROOM: wa-api makes these ids)
  const mm = readFileSync(new URL('../src/core/matchmaker.js', import.meta.url), 'utf8');
  assert.equal(/const PAID_ROOM = \/(.+)\/;/.exec(mm)[1], PAID_ROOM.source);
  assert.deepEqual([150, 1, 1000, 0, 1001, -150, 150.5, '150', null, true].map(capOf), [150, 1, 1000, 0, 0, 0, 0, 0, 0, 0]);
  assert.deepEqual([tripOf(1120.9, 1000.2), tripOf(999, 1000), tripOf(31001, 1000)], [120, null, null]);
});

test('off by default: with no cap from the host (or 0, a value that is not one, or no random numbers), a paid room lets a phone in at once, unmeasured', () => {
  for (const o of [{ hook: false }, { cap: 0 }, { cap: -5 }, { cap: 150.5 }, { cap: 5000 }, { cap: '150' }, { cap: null }, { random: false }]) {
    const { host, room } = capRoom(o);
    const a = new Phone(room);
    a.hello('t0');
    assert.equal(a.rx[0].type, S.WELCOME, JSON.stringify(o));
    assert.equal(pings(a).length, 0, 'no probe');
    assert.deepEqual(host.samples, []);
  }
});

test('the cap on: a paid room\'s first join waits for one PING of a random value; an answer within the cap lets it in', () => {
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  assert.deepEqual(a.rx.map((m) => m.type), [S.PING], 'measured first: nothing of the room yet');
  assert.notEqual(pings(a)[0].time, Math.floor(host.t) >>> 0, 'not the room\'s time: a value nobody can guess');
  assert.equal(room.players[0].conn, null, 'not in yet');
  answer(host, room, a, 120);
  assert.equal(a.rx[1].type, S.WELCOME);
  assert.equal(a.welcome.you, 0);
  assert.equal(a.code, null);
  assert.deepEqual(host.samples.map((s) => [s.conn === a, s.kind, s.ms]), [[true, KIND.PROBE, 120]]);
  assert.equal(room.conns.get(a).probe, null, 'measured and done');
  // exactly the cap is within it
  const b = new Phone(room);
  b.hello('t1');
  answer(host, room, b, 150);
  assert.equal(b.welcome.you, 1);
});

test('over the cap: refused with KICK SLOW_LINE (close 4017) once 3 answers came over it; never a ban, its ticket good for another try', () => {
  assert.equal(KICK.SLOW_LINE, 17);
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  answer(host, room, a, 180);
  assert.equal(a.code, null, 'one answer over the cap: another probe');
  nthPing(host, a, 2);
  answer(host, room, a, 170);
  nthPing(host, a, 3);
  answer(host, room, a, 160);
  assert.equal(a.last(S.KICK).reason, KICK.SLOW_LINE);
  assert.equal(a.code, 4000 + KICK.SLOW_LINE);
  assert.equal(a.all(S.WELCOME).length, 0);
  assert.deepEqual(host.tampered, [], 'never a ban');
  assert.deepEqual(host.samples.map((s) => [s.kind, s.ms]), [[KIND.PROBE, 160]], 'the best of the three, counted once');
  assert.equal(room.players[0].joined, false, 'the slot is still its owner\'s');
  // the same ticket on a better line: in
  const b = new Phone(room);
  b.hello('t0');
  answer(host, room, b, 40);
  assert.equal(b.welcome.you, 0);
});

test('the best answer counts: one over the cap, then one within it lets the phone in', () => {
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  answer(host, room, a, 190);                       // a slow first answer (the radio waking up)
  nthPing(host, a, 2);
  answer(host, room, a, 90);
  assert.equal(a.welcome.you, 0);
  assert.deepEqual(host.samples.map((s) => [s.kind, s.ms]), [[KIND.PROBE, 90]]);
});

test('no answer within the cap PROBE_MS after the first probe: refused (SLOW_LINE), after PROBES probes at most', () => {
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  host.advance(NET.PROBE_MS - 2 * TICK_MS);
  assert.equal(a.code, null);
  assert.equal(pings(a).length, NET.PROBES, 'its probes, PROBE_GAP_MS apart, then no more');
  host.advance(3 * TICK_MS);
  assert.equal(a.code, 4000 + KICK.SLOW_LINE);
  assert.deepEqual(host.samples, [], 'no measure: nothing counted');
  // answers that come too late, slow ones among them, change nothing
  const b = new Phone(room);
  b.hello('t1');
  answer(host, room, b, 2000);
  assert.equal(b.code, null);
  host.advance(NET.PROBE_MS);
  assert.equal(b.code, 4000 + KICK.SLOW_LINE);
});

test('a PONG with a value the room never sent (a guessed time, a value made up, an answer given twice) is no measure', () => {
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  const first = pings(a)[0];
  host.advance(300);                                // the honest answer would be over the cap
  for (const time of [Math.floor(host.t) >>> 0, (Math.floor(host.t) - 50) >>> 0, (first.time + 1) >>> 0, 0, 0xffffffff]) a.send({ type: CT.PONG, time });
  assert.equal(a.all(S.WELCOME).length, 0, 'none of them let it in');
  assert.equal(room.conns.get(a).probe.got, 0, 'none of them counted');
  a.send({ type: CT.PONG, time: first.time });
  assert.equal(room.conns.get(a).probe.got, 1);
  a.send({ type: CT.PONG, time: first.time });
  assert.equal(room.conns.get(a).probe.got, 1, 'an answer given again is nothing');
  assert.equal(a.code, null);
});

test('rooms that are not paid are never measured, the cap on or not', () => {
  for (const id of ['q-0123456789abcdef', 'c-0123456789abcdef', 'room-1']) {
    const { host, room } = capRoom({ id });
    const a = new Phone(room);
    a.hello('t0');
    assert.equal(a.rx[0].type, S.WELCOME, id);
    assert.deepEqual(host.samples, []);
  }
});

test('a slot that joined once is never measured again: its reconnect goes in at once (its match goes on)', () => {
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  answer(host, room, a, 60);
  assert.equal(a.welcome.you, 0);
  host.advance(1000);
  const again = new Phone(room);                    // the same player on a new socket (a slow line now)
  again.hello('t0');
  assert.equal(again.rx[0].type, S.WELCOME, 'no probe');
  assert.equal(a.code, 4000 + KICK.REPLACED);
  // the other slot's first join is still measured
  const b = new Phone(room);
  b.hello('t1');
  assert.deepEqual(b.rx.map((m) => m.type), [S.PING]);
});

test('a join being measured still meets the room\'s other checks when its answer comes (a match over by then: ROOM_CLOSED)', () => {
  const { host, room } = capRoom();
  const a = new Phone(room);
  a.hello('t0');
  room.match.voidMatch(room.tick);
  answer(host, room, a, 50);
  assert.equal(a.code, 4000 + room.closedKick);
  assert.equal(a.all(S.WELCOME).length, 0);
});

test('the room\'s own measure of a socket goes to its host once, at the socket\'s 5th PONG', () => {
  const { host, room } = capRoom({ cap: 0 });       // the measures without the cap
  const a = new Phone(room);
  a.hello('t0');
  for (let n = 1; n <= 7; n++) {
    nthPing(host, a, n);
    host.advance(room.conns.get(a).pingAt + 80 - host.t);   // 80 ms after the room sent it
    a.send({ type: CT.PONG, time: a.last(S.PING).time });
  }
  assert.equal(host.samples.length, 1, 'once a socket');
  const [s] = host.samples;
  assert.equal(s.conn, a);
  assert.equal(s.kind, KIND.ROOM);
  assert.equal(s.ms, 80, 'the room\'s own (smoothed) measure: room.js p.rtt');
  assert.equal(room.players[0].rtt, 80);
});

test('one ticket sent again and again holds one place at most among the sockets not let in yet: a newer socket of a slot being measured replaces the older (REPLACED), as with the cap off, and the other slots still get in', () => {
  for (const cap of [150, 0]) {
    const { host, room } = teamRoom({ cap });
    const flood = [];
    for (let i = 0; i < room.maxPlayers + LIMITS.PENDING + 4; i++) {
      const ph = new Phone(room);
      ph.hello('t2');                                // and never answers a probe
      flood.push(ph);
    }
    const newest = flood.at(-1);
    for (const ph of flood.slice(0, -1)) assert.equal(ph.code, 4000 + KICK.REPLACED, `cap ${cap}`);
    assert.equal(newest.code, null);
    assert.ok([...room.conns.values()].filter((c) => !c.player).length <= 1, 'one place held at most');
    const other = new Phone(room);                   // not ROOM_FULL
    other.hello('t1');
    if (cap) answer(host, room, other, 60);
    assert.equal(other.welcome?.you, 1, `cap ${cap}: another slot gets in`);
    if (cap) answer(host, room, newest, 60);
    assert.equal(newest.welcome?.you, 2, 'the newest is still its ticket\'s, measured as any');
    assert.deepEqual(host.tampered, [], 'never a ban');
  }
});

test('a team paid room with the cap on waits for every seat: one refused for its line is never played without, and the room is VOID at the lobby\'s 60 s (each seated player\'s "no result")', () => {
  const { host, room } = teamRoom();
  refused(host, room, 't0');
  const ins = ['t1', 't2', 't3'].map((t) => admitted(host, room, t));
  live(host, ins, LIMITS.FILL_MS + 5000);
  assert.ok(room.firstJoin >= 0 && host.t - room.firstJoin > LIMITS.FILL_MS + 4000, 'well past the lobby\'s 20 s start');
  assert.equal(room.match.phase, PHASE.LOBBY, 'both sides there and ready, but a seat is out: no start');
  assert.equal(host.results.length, 0);
  live(host, ins, room.createdAt + LIMITS.VOID_MS + 100 - host.t);
  assert.equal(room.match.phase, PHASE.VOID);
  const [row] = host.results;
  assert.equal(row.reason, RESULT_REASON.VOID, 'no side wins: wa-api writes each seated player\'s -1');
  assert.deepEqual(row.players.map((x) => [x.slot, x.joined]), [[0, false], [1, true], [2, true], [3, true]]);
  for (const ph of ins) assert.ok(ph.last(S.RESULT), 'every phone let in hears it');
});

test('a team paid room with the cap on starts as soon as the seat it refused comes back on a better line (all four in)', () => {
  const { host, room } = teamRoom();
  refused(host, room, 't0');
  const ins = ['t1', 't2', 't3'].map((t) => admitted(host, room, t));
  live(host, ins, LIMITS.FILL_MS + 2000);
  assert.equal(room.match.phase, PHASE.LOBBY);
  ins.push(admitted(host, room, 't0', 60));          // the same ticket again: measured within the cap
  live(host, ins, 100);
  assert.equal(room.match.phase, PHASE.PREP, 'every seat in: the 20 s start goes on at once');
  assert.ok(room.slots.every((p) => p.joined && p.conn));
});

test('a cup\'s match of teams (rules.short) starts by the 20 s rule without a seat that has not come, also with the cap on', () => {
  const { host, room } = teamRoom({ rules: { short: true } });
  refused(host, room, 't0');
  const ins = ['t1', 't2', 't3'].map((t) => admitted(host, room, t));
  live(host, ins, LIMITS.FILL_MS + 500);
  assert.equal(room.match.phase, PHASE.PREP);
  assert.deepEqual(room.slots.map((p) => p.joined), [false, true, true, true]);
  const usual = teamRoom().room.match;
  assert.deepEqual([room.match.goal, room.match.rules], [usual.goal, usual.rules], 'it is a team match as every other one, not a room with rules of its own');
  // (a side with nobody there is no side: the lobby waits for it to its end)
  const alone = teamRoom({ rules: { short: true } });
  const two = ['t1', 't3'].map((t) => admitted(alone.host, alone.room, t));
  live(alone.host, two, LIMITS.FILL_MS + 500);
  assert.equal(alone.room.match.phase, PHASE.LOBBY);
});

test('with the cap off a team paid room starts by the 20 s rule without a seat that has not come, as before', () => {
  const { host, room } = teamRoom({ cap: 0 });
  const ins = ['t1', 't2', 't3'].map((t) => {
    const ph = new Phone(room);
    ph.hello(t);
    assert.ok(ph.welcome, 'in at once: not measured');
    return ph;
  });
  live(host, ins, LIMITS.FILL_MS + 500);
  assert.equal(room.match.phase, PHASE.PREP);
  assert.equal(room.players[0].joined, false);
  assert.ok(room.players[0].awaySince >= 0, 'the hold runs for the seat that has not come');
  assert.deepEqual(host.samples.map((s) => s.kind), [KIND.ROOM, KIND.ROOM, KIND.ROOM], 'no join measured (only the room\'s own measures)');
});

test('the wait for every seat holds over a restart of the room (each seat\'s first join is in its save)', () => {
  const { host, room } = teamRoom();
  refused(host, room, 't0');
  ['t1', 't2', 't3'].map((t) => admitted(host, room, t));
  host.advance(1000);                                // saved at the next wake after a join
  assert.deepEqual(host.saved.players.map((x) => x.joined), [false, true, true, true]);
  const h = capHost(new FakeHost({ seed: 9, tickets: host.tickets, t: host.saved.savedAt + 3000 }), 150);
  const again = MatchRoom.restore(h, host.saved);
  assert.equal(again.match.phase, PHASE.LOBBY, 'the lobby as it was');
  const back = ['t1', 't2', 't3'].map((t) => {
    const ph = new Phone(again);
    ph.hello(t);
    assert.ok(ph.welcome, 'a seat that got in once comes back unmeasured');
    return ph;
  });
  live(h, back, LIMITS.FILL_MS + 2000);
  assert.ok(h.t - again.firstJoin > LIMITS.FILL_MS);
  assert.equal(again.match.phase, PHASE.LOBBY, 'still waiting for the seat it refused');
});
