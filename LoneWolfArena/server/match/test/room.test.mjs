// MatchRoom (src/core/room.js) through its host and phones speaking protocol v1: joining and the
// refusals, the lobby, the loop, the seq <-> tick contract (missing, late, early, duplicate), the
// LIMITS and the kicks of ANTI-CHEAT b (with the honest phones that must never be kicked), what
// each phone is sent (INTEREST), the lag compensation's limits, and a whole match to its RESULT.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { LIMITS } from '../src/core/room.js';
import { roomLimitsOf } from '../src/core/limits.js';
import { C as CT, S, KICK, ERR, PHASE, MODE, EV, BTN, NO_SEQ, NONE, q, RECOIL_KEEP } from '../src/core/codec.js';
import * as C from '../src/core/combat.js';
import { PICK_SEEN_S, ticksOf } from '../src/core/rules.js';
import { ARENA, FIGHTER, PLAYER } from '../src/core/gen/weapons.js';
import { Phone, TICK_MS, play, makeRoom, join, tickOf, claims, NUMBERS_V } from './room_harness.mjs';

const ready = (phones) => phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
const evs = (ph, kind) => ph.all(S.SNAPSHOT).flatMap((s) => s.events).filter((e) => e.kind === kind);
const hp = (room, slot) => room.match.fighters[slot].hp;
const body = (room, slot) => room.match.fighters[slot].m.body;

/** A 1 v 1 room with both phones in and ready, stepped into the fight. */
function fighting({ pick = 0, limits = undefined } = {}) {
  const { host, room } = makeRoom({ limits });
  const [a, b] = join(room, 2);
  ready([a, b]);
  a.send({ type: CT.PICK, gun: pick });
  while (room.match.phase !== PHASE.FIGHT) play(host, room, [a, b], 1);
  return { host, room, a, b };
}

test('a join: WELCOME, ROSTER, ROUND and a full snapshot, in that order', () => {
  const { host, room } = makeRoom();
  host.advance(TICK_MS * 10);
  const a = new Phone(room);
  a.hello('t0');
  assert.deepEqual(a.rx.map((m) => m.type), [S.WELCOME, S.ROSTER, S.ROUND, S.SNAPSHOT]);
  const w = a.welcome;
  assert.deepEqual(
    [w.proto, w.numbers, w.you, w.team, w.mode, w.map, w.tickHz, w.snapEvery, w.inputBatch, w.maxPlayers, w.tick, w.nextSeq],
    [1, NUMBERS_V, 0, 0, MODE.SOLO, 1, 60, 2, 2, 2, 10, 0],
  );
  assert.deepEqual([w.rounds, w.ruleFlags, w.hp, w.speed, w.jump, w.gunMode, w.gun], [5, 8 | 16 | 32, 200, 100, 100, 0, 0]);
  assert.deepEqual(a.last(S.ROSTER).players, [
    { slot: 0, team: 0, flags: 1, name: 'P0', outfit: 'night' },
    { slot: 1, team: 1, flags: 0, name: '', outfit: '' },
  ]);
  assert.equal(a.last(S.ROUND).phase, PHASE.LOBBY);
  const s = a.last(S.SNAPSHOT);
  assert.equal(s.tick, 10);
  assert.equal(s.ackSeq, NO_SEQ);
  assert.equal(s.me.x, -23);
  assert.equal(s.me.hp, 2000);
  assert.equal(s.me.extra & 1, 1, 'a fresh start: no smoothing');
  assert.equal(s.me.flags & (8 | 32 | 64), 8 | 32 | 64, 'alive, frozen, holding fire in the lobby');
  // the other phone joins: it gets the roster at once, everyone with the next tick
  const b = new Phone(room);
  b.hello('t1');
  assert.deepEqual(b.last(S.ROSTER).players.map((p) => p.flags), [1, 1]);
  assert.deepEqual(a.last(S.ROSTER).players.map((p) => p.flags), [1, 0]);
  host.advance(TICK_MS);
  assert.deepEqual(a.last(S.ROSTER).players.map((p) => p.flags), [1, 1]);
  assert.equal(b.welcome.you, 1);
});

test('a burst of joins and READYs: one ROSTER a tick for everyone, not one per change', () => {
  const { host, room } = makeRoom({ perTeam: 4 });
  const rosters = (p) => p.all(S.ROSTER).length;
  const ph = join(room, 8);                                   // all within one tick
  assert.deepEqual(ph.map(rosters), [1, 1, 1, 1, 1, 1, 1, 1], 'each its own at its join, nothing more yet');
  host.advance(TICK_MS);
  assert.deepEqual(ph.map(rosters), [2, 2, 2, 2, 2, 2, 2, 2], 'one for everyone with the next tick');
  assert.deepEqual(ph[0].last(S.ROSTER).players.map((p) => p.flags), [1, 1, 1, 1, 1, 1, 1, 1]);
  ph.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  assert.equal(room.match.phase, PHASE.PREP, 'the last READY starts the match at once');
  assert.equal(ph[0].last(S.ROUND).phase, PHASE.PREP, 'and its ROUND goes at once');
  assert.equal(rosters(ph[0]), 2, 'the ROSTER waits for the tick');
  host.advance(TICK_MS);
  assert.deepEqual(ph.map(rosters), [3, 3, 3, 3, 3, 3, 3, 3]);
  assert.deepEqual(ph[0].last(S.ROSTER).players.map((p) => p.flags), [3, 3, 3, 3, 3, 3, 3, 3], 'all shown ready');
});

test('names are cut to 24 bytes of UTF-8, never inside a character; outfits keep printable ASCII', () => {
  const { host, room } = makeRoom();
  host.tickets.t0 = { ...host.tickets.t0, name: `a${'\u20ac'.repeat(10)}`, outfit: 'nig\u0007ht\u00e9-01' };
  const a = new Phone(room);
  a.hello('t0');
  const me = a.last(S.ROSTER).players[0];
  assert.equal(me.name, `a${'\u20ac'.repeat(7)}`, '22 bytes: an eighth 3-byte character would pass 24');
  assert.equal(me.outfit, 'night-01');
});

test('sockets: max_players + PENDING not let in yet; a new one closes the oldest silent one (ROOM_FULL), never a ban', () => {
  const { host, room } = makeRoom();
  const cap = room.maxPlayers + LIMITS.PENDING;
  const open = [];
  for (let i = 0; i < cap; i++) open.push(new Phone(room));
  assert.ok(open.every((p) => p.code === null));
  open[1].hello('t0');                                       // let in: it no longer counts
  const more = new Phone(room);
  assert.equal(more.code, null, 'a place freed by a socket let in');
  const next = new Phone(room);
  assert.deepEqual([next.code, open[0].code, open[2].code], [null, 4000 + KICK.ROOM_FULL, null], 'the oldest silent one goes');
  // sockets whose tickets are being checked are never closed for a new one: the new one is refused
  const pending = makeRoom({ admit: () => new Promise(() => {}) });
  const asked = [];
  for (let i = 0; i < pending.room.maxPlayers + LIMITS.PENDING; i++) {
    asked.push(new Phone(pending.room));
    asked.at(-1).hello('t0');
  }
  assert.equal(new Phone(pending.room).code, 4000 + KICK.ROOM_FULL);
  assert.ok(asked.every((p) => p.code === null));
  assert.deepEqual([host.tampered, pending.host.tampered], [[], []]);
});

test('sockets with no ticket never keep a ticket holder out: the lobby, and a reconnect in the fight', () => {
  // the lobby: 200 silent sockets first, then both players (each HELLO a round trip of 300 ms after its socket)
  {
    const { host, room } = makeRoom();
    for (let i = 0; i < 200; i++) new Phone(room);
    const [a, b] = [new Phone(room), new Phone(room)];
    for (let i = 0; i < 18; i++) {
      new Phone(room);                                       // one more a tick meanwhile
      host.advance(TICK_MS);
    }
    a.hello('t0');
    b.hello('t1');
    assert.deepEqual([a.welcome?.you, b.welcome?.you], [0, 1]);
    assert.ok(room.conns.size <= room.maxPlayers + LIMITS.PENDING + 2);
  }
  // the fight: b's network drops; someone opens a silent socket every tick (60 a second, three
  // times what the Node host lets one address open) for the whole hold; b comes back 5 s later,
  // its HELLO 300 ms after its socket opened, and takes its slot back
  const { host, room, a } = fighting();
  room.closed(room.players[1].conn.conn);
  let back = null;
  for (let t = 0; t < 60 * 32 && !back?.welcome; t++) {
    new Phone(room);
    if (t === 300) back = new Phone(room);
    if (t === 318) back.hello('t1');
    play(host, room, [a], 1);
  }
  assert.equal(back.welcome?.you, 1, `refused with ${back.code}`);
  play(host, room, [a, back], 60 * 32);
  assert.deepEqual([room.players[1].left, room.match.result], [false, null], 'still in the match after the 30 s hold');
  assert.deepEqual(host.tampered, []);
});

test('refused joins: version, numbers, tickets (an async check too); never a ban before a valid HELLO', async () => {
  const { host, room } = makeRoom();
  const v = new Phone(room);
  v.raw(Uint8Array.from([CT.HELLO, 2, 2, 0, 1, 0, 0x41]));
  assert.equal(v.code, 4000 + KICK.BAD_VERSION);
  const n = new Phone(room);
  n.hello('t0', NUMBERS_V + 1);
  assert.equal(n.code, 4000 + KICK.BAD_NUMBERS);
  const t = new Phone(room);
  t.hello('forged');
  assert.equal(t.code, 4000 + KICK.BAD_TICKET);
  host.tickets.wrong = claims(0, { team: 1 });
  const w = new Phone(room);
  w.hello('wrong');
  assert.equal(w.code, 4000 + KICK.BAD_TICKET, 'a ticket for another team');
  host.tickets.other = claims(1, { account: 'acct-9' });
  const o = new Phone(room);
  o.hello('other');
  assert.equal(o.code, 4000 + KICK.BAD_TICKET, 'another account on a slot the room gave');
  const x = new Phone(room);
  x.send({ type: CT.PING, time: 5 });
  assert.equal(x.code, 4000 + KICK.BAD_MESSAGE, 'no HELLO first');
  const big = new Phone(room);
  big.raw(new Uint8Array(1031));
  assert.equal(big.code, 4000 + KICK.TOO_BIG);
  assert.deepEqual(host.tampered, [], 'nothing before a valid HELLO bans');
  // an async ticket check (STEP 2's HMAC): the phone waits; a PING meanwhile is answered
  let release;
  host.admit = () => new Promise((r) => { release = r; });
  const p = new Phone(room);
  p.hello('t0');
  p.send({ type: CT.PING, time: 77 });
  assert.equal(p.last(S.PONG).time, 77);
  assert.equal(p.welcome, null);
  release(host.tickets.t0);
  await Promise.resolve();
  assert.equal(p.welcome.you, 0);
  // a ticket check that never answers: KICK BAD_TICKET 10 s after the socket opened
  host.admit = () => new Promise(() => {});
  const q2 = new Phone(room);
  q2.hello('t1');
  for (let i = 0; i < 4; i++) {
    host.advance(2000);
    q2.send({ type: CT.PING, time: i });
  }
  assert.equal(q2.code, null);
  host.advance(2100);
  assert.equal(q2.code, 4000 + KICK.BAD_TICKET);
  assert.deepEqual(host.tampered, []);
});

test('NO_HELLO after 5 s; IDLE after 10 s silent; the slot is held 30 s and a reconnect takes it back with the same D', () => {
  const { host, room } = makeRoom();
  const lazy = new Phone(room);
  host.advance(LIMITS.HELLO_MS + 20);
  assert.equal(lazy.code, 4000 + KICK.NO_HELLO);
  const [a, b] = join(room, 2);
  ready([a, b]);
  play(host, room, [a, b], 120);
  assert.equal(room.match.phase, PHASE.PREP);
  const D = a.D;
  // a goes silent: IDLE after 10 s; its fighter stays, held
  play(host, room, [b], Math.ceil(LIMITS.IDLE_MS / TICK_MS) + 5);
  assert.equal(a.code, 4000 + KICK.IDLE);
  assert.equal(b.last(S.ROSTER).players[0].flags & 1, 0, 'shown as not connected');
  assert.ok(room.match.fighters[0].alive);
  assert.deepEqual(host.tampered, []);
  // back within 30 s with the same ticket: the seqs go on, D is the same
  const a2 = new Phone(room);
  a2.hello('t0');
  assert.ok(a2.welcome.nextSeq > 0);
  assert.equal(a2.D, D);
  play(host, room, [a2, b], 60);
  assert.ok(a2.last(S.SNAPSHOT).ackSeq >= a2.welcome.nextSeq);
  // away 30 s: out for good; in a 1 v 1 the other side wins
  room.closed(b);
  play(host, room, [a2], Math.ceil(LIMITS.HOLD_MS / TICK_MS) + 5);
  assert.equal(room.match.phase, PHASE.END);
  const r = a2.last(S.RESULT);
  assert.deepEqual([r.winner, r.reason], [0, 1]);
  assert.equal(r.players[1].flags, 1);
  assert.equal(a2.last(S.ROSTER).players[1].flags & 4, 4, 'left for good');
  const late = new Phone(room);
  late.hello('t1');
  assert.equal(late.code, 4000 + KICK.ROOM_CLOSED);
  // the sockets close 10 s after the result, and the room stops
  play(host, room, [a2], Math.ceil(10000 / TICK_MS) + 2);
  assert.equal(a2.code, 1000);
  assert.ok(room.finished && host.finished);
  assert.equal(host.results.length, 1);
  assert.equal(host.results[0].players[1].account, 'acct-1');
});

test('the row for wa-api says the rounds each side won, not only who was out; a match of many sides has no such pair', () => {
  const { host, room } = makeRoom();
  ready(join(room, 2));
  const row = (match) => room._resultRow.call({ ...room, players: room.players, measures: room.measures, match: { ...room.match, result: { winner: 1, reason: 0, tick: 1, players: [] }, ...match } });
  assert.deepEqual(row({ teams: 2, scores: [3, 5] }).scores, [3, 5]);
  assert.equal('scores' in row({ teams: 12, scores: new Array(12).fill(0) }), false);
  assert.equal(host.results.length, 0);
});

test('the lobby: everyone ready starts it; else 20 s after the first join with every team there; else VOID at 60 s', () => {
  const r1 = makeRoom();
  const [a, b] = join(r1.room, 2);
  a.send({ type: CT.READY, ready: 1 });
  play(r1.host, r1.room, [a, b], 1);
  assert.deepEqual(b.last(S.ROSTER).players.map((p) => p.flags), [1 | 2, 1], 'ready is shown (with the next tick)');
  play(r1.host, r1.room, [a, b], 9);
  assert.equal(r1.room.match.phase, PHASE.LOBBY);
  b.send({ type: CT.READY, ready: 1 });
  assert.equal(r1.room.match.phase, PHASE.PREP);
  assert.equal(a.last(S.ROUND).phase, PHASE.PREP);
  assert.equal(a.last(S.ROUND).picker, 0);
  b.send({ type: CT.READY, ready: 0 });
  assert.deepEqual(b.last(S.ERROR), { type: S.ERROR, code: ERR.NOT_NOW, about: CT.READY });
  const r2 = makeRoom();
  const both = join(r2.room, 2);
  play(r2.host, r2.room, both, Math.floor(LIMITS.FILL_MS / TICK_MS) - 5);
  assert.equal(r2.room.match.phase, PHASE.LOBBY);
  play(r2.host, r2.room, both, 10);
  assert.equal(r2.room.match.phase, PHASE.PREP, '20 s after the first join');
  const r3 = makeRoom();
  const [alone] = join(r3.room, 1);
  play(r3.host, r3.room, [alone], Math.ceil(LIMITS.VOID_MS / TICK_MS) + 2);
  assert.equal(r3.room.match.phase, PHASE.VOID);
  const v = alone.last(S.RESULT);
  assert.deepEqual([v.winner, v.reason], [NONE, 2]);
});

test('the seq <-> tick contract: an honest phone keeps its queue near 2 and is stepped on time', () => {
  const { host, room, a, b } = fighting();
  body(room, 0).place(0, 0, -5);                  // the open lane between the containers, along +Z
  const z0 = body(room, 0).z;
  const before = { ...room.players[0].counts };
  play(host, room, [a, b], 120, (ph) => (ph === a ? { my: 1, yaw: Math.PI } : {}));
  const c = room.players[0].counts;
  assert.equal(c.missing - before.missing, 0);
  assert.equal(c.late + c.early + c.duplicate, 0);
  const snaps = a.all(S.SNAPSHOT).slice(-30);
  for (const s of snaps) {
    const queued = s.queue & 31;
    assert.ok(queued >= 1 && queued <= 3, `queue ${queued}`);
    assert.equal(s.queue & (32 | 64), 0);
    assert.equal(s.ackSeq, s.tick - a.D, 'ack_seq is the seq of the snapshot\'s tick');
  }
  const ran = body(room, 0).z - z0;
  assert.ok(Math.abs(ran - FIGHTER.RUN_SPEED * 2) < 0.4, `ran ${ran} m in 2 s`);
  assert.ok(Math.abs(a.last(S.SNAPSHOT).me.z - body(room, 0).z) < 0.2);
});

test('missing ticks: the held values go on (FIRE too) with no presses; away: standing still', () => {
  const { host, room, a, b } = fighting();
  const f = room.match.fighters[0];
  f.m.body.place(0, 0, -5);
  a.input(a.next, [tickOf({ my: 1, yaw: Math.PI, buttons: BTN.FIRE | BTN.JUMP }, a)], room.tick);
  const shots0 = room.match.fighters[0].stats.shots;
  play(host, room, [b], 60);
  assert.ok(room.players[0].counts.missing >= 59);
  assert.ok(f.stats.shots - shots0 >= 5, 'FIRE held on');
  assert.ok(Math.hypot(f.m.body.vx, f.m.body.vz) > 3, 'the stick held on');
  assert.ok(f.m.body.floor, 'one jump only (no presses repeated)');
  room.closed(a);
  play(host, room, [b], 30);
  assert.ok(Math.hypot(f.m.body.vx, f.m.body.vz) < 0.05, 'away: still');
  const shots1 = f.stats.shots;
  play(host, room, [b], 30);
  assert.equal(f.stats.shots, shots1, 'away: no fire');
});

test('late ticks: the newest one\'s look and stick count from the next step on, a press is kept once; bit 5 tells the phone', () => {
  const { host, room, a, b } = fighting();
  const f = room.match.fighters[0];
  // a's next ticks are held up on the way: the room steps them without them, then they come
  const held = a.next;
  play(host, room, [b], 10);
  const y0 = f.m.yaw;
  a.input(held, [tickOf({ yaw: y0 + 1, buttons: BTN.JUMP }, a), tickOf({ yaw: y0 + 2, mx: 1, buttons: BTN.JUMP }, a)], room.tick);
  assert.equal(room.players[0].counts.late, 2);
  assert.deepEqual([f.m.yaw, f.m.body.vx, f.m.body.vz], [y0, 0, 0], 'the steps it was late for are not taken back');
  play(host, room, [b], 2);
  assert.ok(f.m.body.vy > 0, 'the late JUMP');
  assert.equal(q.yaw16(f.m.yaw), q.yaw16(y0 + 2), 'the newest look');
  // each of the two on a step of its own, as in time: its stick steers in the air, 9 m/s^2 on each axis
  assert.deepEqual([f.m.body.vx, f.m.body.vz].map((v) => v.toFixed(6)), [Math.cos(y0 + 2), -Math.sin(y0 + 2)].map((v) => ((Math.sign(v) * 9) / 60).toFixed(6)),
    'and its stick (late_inputs.test.mjs has the rest)');
  const s = a.last(S.SNAPSHOT);
  assert.equal(s.queue & 32, 32);
  // later than 30 ticks: dropped altogether; older than one kept: a duplicate
  play(host, room, [b], 60);
  const n2 = room.players[0].nextSeq;
  a.input(n2 - 40, [tickOf({ buttons: BTN.JUMP }, a)], room.tick);
  play(host, room, [b], 2);
  assert.ok(f.m.body.floor && f.m.body.vy <= 0, 'no jump from a tick 40 late');
  a.input(n2 - 40, [tickOf({ buttons: BTN.JUMP }, a)], room.tick);
  assert.equal(room.players[0].counts.duplicate, 1);
});

test('early ticks are dropped: sending faster than 60 a second does not move a fighter faster', () => {
  const { host, room, a, b } = fighting();
  const f = room.match.fighters[0];
  f.m.body.place(0, 0, -5);
  const z0 = f.m.body.z;
  let seq = a.next;
  for (let i = 0; i < 60; i++) {
    // two ticks of inputs every tick: twice real time
    a.input(seq, [tickOf({ my: 1, yaw: Math.PI }, a), tickOf({ my: 1, yaw: Math.PI }, a)], room.tick);
    seq += 2;
    play(host, room, [b], 1);
  }
  const ran = f.m.body.z - z0;
  assert.ok(ran <= FIGHTER.RUN_SPEED * 1 + 0.05, `ran ${ran} m in 1 s`);
  assert.ok(room.players[0].counts.early >= 40);
  assert.equal(a.last(S.SNAPSHOT).queue & 64, 64);
  assert.equal(a.code, null, 'not yet beyond any honest phone');
});

test('more than 240 early or duplicate ticks within 10 s: the line is closed as a silent one (IDLE), no report; the phone comes back with its ticket', () => {
  const { host, room, a, b } = fighting();
  const p = room.players[0], t = tickOf({ my: 1 }, a);
  const bad = () => p.counts.early + p.counts.duplicate;
  // 8 ticks a message, every one of them early
  const early = (ph) => ph.input(p.nextSeq + 20, new Array(8).fill(t), room.tick);
  while (bad() + 8 <= LIMITS.BAD_TICKS) early(a);
  assert.equal(a.code, null, 'at the limit: not yet');
  const body = room.match.fighters[0].m.body, { x, z } = body;
  early(a);
  assert.deepEqual([a.code, a.last(S.KICK).reason, bad()], [4000 + KICK.IDLE, KICK.IDLE, LIMITS.BAD_TICKS + 1]);
  early(a);
  assert.equal(bad(), LIMITS.BAD_TICKS + 1, 'nothing of that line is read any more');
  assert.deepEqual([p.left, p.conn, host.tampered, b.code], [false, null, [], null], 'its place is held, nobody is told');
  play(host, room, [b], 60);
  assert.deepEqual([body.x, body.z], [x, z], 'and not one of those ticks moved it');
  // back on a new line, with the same D: that one is counted by itself (the 10 s are not over yet)
  const a2 = new Phone(room);
  a2.hello('t0');
  assert.equal(a2.D, a.D);
  early(a2);
  play(host, room, [a2, b], 30, (ph) => (ph === a2 ? { my: 1 } : {}));
  assert.deepEqual([a2.code, p.conn !== null], [null, true]);
  assert.ok(Math.hypot(body.x - x, body.z - z) > 1, 'it plays on');
  // the same ticks again count too
  a2.input(p.nextSeq, new Array(8).fill(t), room.tick);
  const at = bad();
  for (let i = 0; i < 3; i++) a2.input(p.nextSeq, new Array(8).fill(t), room.tick);
  assert.equal(bad() - at, 24);
  // forgotten after 10 s
  play(host, room, [a2, b], LIMITS.WINDOW_S * 60 + 60);
  for (let i = 0; i < LIMITS.BAD_TICKS / 8; i++) early(a2);
  assert.equal(a2.code, null);
  early(a2);
  assert.deepEqual([a2.code, p.left, host.tampered, host.results], [4000 + KICK.IDLE, false, [], []], 'and so on: never a report');
});

test('impossible values are clamped and counted; more than 30 in a match kicks and bans', () => {
  const { host, room, a, b } = fighting();
  const f = room.match.fighters[0];
  const crazy = { mx: 127, my: 127, yaw: q.yaw16(Math.PI), pitch: 32767, buttons: 0xfc00, hand: 7, stance: 9 };
  const fine = { mx: 0, my: 0, yaw: q.yaw16(Math.PI), pitch: 0, buttons: 0, hand: 0, stance: 0 };
  let seq = a.next;
  // each one alone counts
  const one = [{ mx: 127, my: 127 }, { mx: -128 }, { my: -128 }, { pitch: 32767 }, { pitch: -32767 },
    { hand: 3 }, { stance: 3 }, { buttons: 0x8000 }];
  for (const [i, bad] of one.entries()) {
    a.input(seq++, [{ ...fine, ...bad }], room.tick);
    play(host, room, [b], 1);
    assert.equal(room.players[0].counts.impossible, i + 1, JSON.stringify(bad));
  }
  f.m.body.place(0, 0, -5);
  const x0 = f.m.body.x, z0 = f.m.body.z;
  for (let i = one.length; i < 30; i++) {
    a.input(seq++, [crazy], room.tick);
    play(host, room, [b], 1);
  }
  assert.equal(room.players[0].counts.impossible, 30);
  assert.equal(a.code, null);
  const ran = Math.hypot(f.m.body.x - x0, f.m.body.z - z0);
  assert.ok(ran < FIGHTER.RUN_SPEED * ((30 - one.length) / 60) + 0.05, `a stick of 1.41 runs no faster: ${ran} m`);
  assert.ok(f.pitch <= (62 * Math.PI) / 180 + 1e-9);
  // inside the margins: clamped, not counted
  a.input(seq++, [{ ...crazy, mx: 90, my: 90, pitch: q.pitch16((62.4 * Math.PI) / 180), buttons: 0, hand: 0, stance: 0 }], room.tick);
  assert.equal(room.players[0].counts.impossible, 30);
  a.input(seq++, [crazy], room.tick);
  assert.equal(a.code, 4000 + KICK.IMPOSSIBLE);
  assert.equal(host.tampered[0][1], 'IMPOSSIBLE');
});

test('ROOM_LIMITS (a host secret) sets the hidden numbers: BAD_VALUES 5 kicks the 6th impossible tick; without it 30', () => {
  const limits = roomLimitsOf(JSON.stringify({ BAD_VALUES: 5, FLOOD: 100, MEASURE: { FAST: 8 } }));
  const { host, room, a, b } = fighting({ limits });
  assert.deepEqual([room.lim.BAD_VALUES, room.lim.FLOOD, room.lim.BUCKET_RATE], [5, 100, LIMITS.BUCKET_RATE]);
  assert.equal(room.measures.M.FAST, 8);
  const crazy = { mx: 127, my: 127, yaw: q.yaw16(Math.PI), pitch: 32767, buttons: 0xfc00, hand: 7, stance: 9 };
  let seq = a.next;
  for (let i = 0; i < 5; i++) {
    a.input(seq++, [crazy], room.tick);
    play(host, room, [b], 1);
  }
  assert.equal(a.code, null, '5: not yet');
  a.input(seq++, [crazy], room.tick);
  assert.equal(a.code, 4000 + KICK.IMPOSSIBLE);
  assert.equal(host.tampered[0][1], 'IMPOSSIBLE');
  // a room of a host without the secret keeps the code's own numbers
  const plain = makeRoom().room;
  assert.deepEqual([plain.lim.BAD_VALUES, plain.lim.FLOOD, plain.measures.M.FAST], [LIMITS.BAD_VALUES, LIMITS.FLOOD, 9]);
});

test('honest phones are never kicked: a stall and catch-up, a jittery network, a lost second', () => {
  const { host, room, a, b } = fighting();
  // a: the app pauses 3 s (nothing sent), then goes on as the design says (no missed ticks)
  play(host, room, [a, b], 60);
  play(host, room, [b], 180);
  play(host, room, [a, b], 120);
  // b: a network that holds messages up to 150 ms and then releases them together
  let held = [];
  const realInput = b.input.bind(b);
  b.input = (seq, ticks, view) => held.push([seq, ticks, view]);
  for (let i = 0; i < 600; i++) {
    for (const ph of [a, b]) ph.produce(room.tick, () => ({ my: 0.5, buttons: BTN.FIRE }));
    if (i % 9 === 0) {
      for (const h of held) realInput(...h);
      held = [];
    }
    host.advance(TICK_MS);
  }
  // a naive phone that, after a stall, sends every tick it missed at once (all late: never punished)
  play(host, room, [b], 90);
  const from = a.next;
  for (let s = from; s < from + 90; s += 8) a.input(s, new Array(8).fill(tickOf({}, a)), room.tick);
  play(host, room, [a, b], 60);
  assert.equal(a.code, null);
  assert.equal(b.code, null);
  assert.deepEqual(host.tampered, []);
  assert.ok(room.players[0].counts.late > 0);
});

test('FIRE every tick fires at the gun\'s interval only; the magazine empties and the reload takes its time', () => {
  const { host, room, a, b } = fighting({ pick: 0 });
  const f = room.match.fighters[0];
  // aim at the floor so nobody is hit
  play(host, room, [a, b], 600, (ph) => (ph === a ? { buttons: BTN.FIRE, pitch: -1 } : {}));
  const shots = evs(a, EV.SHOT).filter((e) => e.shooter === 0).length;
  // 10 s of FIRE: 30 a magazine every 3 s plus 2.5 s to reload: at most about 60 + one magazine
  assert.ok(shots >= 50 && shots <= 70, `${shots} shots in 10 s`);
  assert.equal(f.weapons[0].reserve + f.weapons[0].ammo + shots, 150, 'every shot came out of the 150 rounds');
});

test('messages: oversized, text, a second HELLO, a server type, a malformed one: kicked, and banned after a valid HELLO', () => {
  for (const [what, send, reason] of [
    ['too big', (ph) => ph.raw(new Uint8Array(97)), KICK.TOO_BIG],
    ['text', (ph) => ph.raw('hello', true), KICK.BAD_MESSAGE],
    ['second HELLO', (ph) => ph.hello('t0'), KICK.BAD_MESSAGE],
    ['server type', (ph) => ph.raw(Uint8Array.from([S.PING, 0, 0, 0, 0])), KICK.BAD_MESSAGE],
    ['trailing byte', (ph) => ph.raw(Uint8Array.from([CT.READY, 1, 0])), KICK.BAD_MESSAGE],
    ['bad count', (ph) => ph.raw(Uint8Array.from([CT.INPUT, 9, ...new Array(9).fill(0)])), KICK.BAD_MESSAGE],
  ]) {
    const { host, room } = makeRoom();
    const [a] = join(room, 1);
    send(a);
    assert.equal(a.code, 4000 + reason, what);
    assert.equal(host.tampered.length, 1, what);
    assert.equal(host.tampered[0][0], 'acct-0');
  }
});

test('the bucket: an honest burst passes; 160 dropped in 10 s is FLOOD (kicked and banned)', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  // 9 s of a phone's messages released at once (33 a second) all pass
  for (let i = 0; i < 300; i++) a.send({ type: CT.PING, time: i });
  assert.equal(room.players[0].counts.dropped, 0);
  assert.equal(a.code, null);
  host.advance(1000);
  for (let i = 0; i < 1000 && b.code === null; i++) b.send({ type: CT.PING, time: i });
  assert.equal(b.code, 4000 + KICK.FLOOD);
  assert.equal(room.players[1].counts.dropped, LIMITS.FLOOD);
  assert.equal(host.tampered[0][1], 'FLOOD');
});

test('a second socket for the same player replaces the first; LEAVE is out for good', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  ready([a, b]);
  play(host, room, [a, b], 30);
  const queued = [...room.players[0].queue.keys()].sort((x, y) => x - y);
  assert.ok(queued.length > 0);
  const a2 = new Phone(room);
  a2.hello('t0');
  assert.equal(a.code, 4000 + KICK.REPLACED);
  assert.equal(a2.D, a.D);
  // the old socket's queued ticks were never stepped: the new one may send them again
  a2.input(queued[0], queued.map(() => tickOf({}, a2)), room.tick);
  assert.deepEqual([room.players[0].counts.duplicate, room.players[0].queue.size], [0, queued.length]);
  a2.next = queued.at(-1) + 1;
  play(host, room, [a2, b], 30);
  assert.deepEqual(host.tampered, []);
  a2.send({ type: CT.LEAVE });
  assert.equal(a2.code, 4000 + KICK.LEFT);
  assert.equal(room.match.phase, PHASE.END);
  assert.deepEqual([b.last(S.RESULT).winner, b.last(S.RESULT).reason], [1, 1]);
  const again = new Phone(room);
  again.hello('t0');
  assert.equal(again.code, 4000 + KICK.ROOM_CLOSED);
});

test('PICK: the picker\'s gun goes to the ROUND; a wrong pick or picker gets ERROR', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  ready([a, b]);
  const r0 = a.last(S.ROUND);
  assert.equal(r0.pickMask, (1 << 12) - 1);
  b.send({ type: CT.PICK, gun: 3 });
  assert.deepEqual(b.last(S.ERROR), { type: S.ERROR, code: ERR.NOT_NOW, about: CT.PICK });
  a.send({ type: CT.PICK, gun: 40 });
  assert.deepEqual(a.last(S.ERROR), { type: S.ERROR, code: ERR.BAD_PICK, about: CT.PICK });
  a.send({ type: CT.PICK, gun: 3 });
  const r = b.last(S.ROUND);
  assert.deepEqual([r.gun, r.pickMask], [3, 0]);
  assert.deepEqual(r, a.last(S.ROUND), 'both hear the same');
  assert.equal(r.phaseEnd, room.tick + ticksOf(PICK_SEEN_S + ARENA.PREP_SHORT), 'and when the fight begins now');
  assert.ok(r.phaseEnd < r0.phaseEnd);
  play(host, room, [a, b], 2);
  assert.equal(b.last(S.SNAPSHOT).me.gun, 3);
});

test('the loop: no drift; a stall steps 6 ticks at once and skips the rest', () => {
  const { host, room } = makeRoom();
  host.advance(50_000);
  assert.equal(room.tick, 3000);
  assert.ok(host.timers <= 3001, 'one wake a tick');
  host.t += 500;                       // a 500 ms stall: the timer comes late
  host.advance(0);
  assert.equal(room.tick, 3006);
  assert.equal(room.lateTicks, 30 - 6);
  host.advance(TICK_MS * 60);
  assert.equal(room.tick, 3066, 'the clock goes on from there');
});

test('lag compensation: a view is held between now and the room\'s measure of the delay', () => {
  const { host, room, a, b } = fighting();
  play(host, room, [a, b], 30);
  const p = room.players[0];
  const n = room.tick + 1;
  assert.equal(room._clampView(p, n + 50, n), n - 1, 'the future is now');
  const cap = room.rewindOf(p);
  assert.ok(cap >= 4 && cap <= LIMITS.REWIND);
  assert.equal(room._clampView(p, n - 100, n), n - 1 - cap);
  assert.equal(room._clampView(p, n - 3, n), n - 3);
  p.rtt = 2000;
  assert.equal(room.rewindOf(p), LIMITS.REWIND, 'never more than 333 ms');
  // the round trip from the room's own PINGs: smoothed; a PONG with a time it never sent is not one
  p.rtt = -1;
  const now = () => Math.floor(host.now());
  a.send({ type: CT.PONG, time: (now() - 100) >>> 0 });
  assert.equal(p.rtt, 100);
  a.send({ type: CT.PONG, time: (now() - 180) >>> 0 });
  assert.equal(p.rtt, 110, '1/8 of the way');
  for (const time of [now() + 5000, now() - 40000]) a.send({ type: CT.PONG, time: time >>> 0 });
  assert.equal(p.rtt, 110, 'not one of ours');
});

test('LEAVE in a team match: out for good, the team plays on; the same ticket again gets KICK LEFT', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const ph = join(room, 4);
  ready(ph);
  play(host, room, ph, 30);
  ph[0].send({ type: CT.LEAVE });
  assert.equal(ph[0].code, 4000 + KICK.LEFT);
  play(host, room, ph.slice(1), 2);
  assert.equal(room.match.phase, PHASE.PREP, 'the teammate plays on');
  assert.equal(ph[2].last(S.ROSTER).players[0].flags & 4, 4, 'left for good');
  const back = new Phone(room);
  back.hello('t0');
  assert.equal(back.code, 4000 + KICK.LEFT);
  assert.deepEqual(host.tampered, []);
});

test('the events waiting for one player are capped, the oldest dropped first', () => {
  const { room } = makeRoom();
  const p = room.players[0];
  for (let i = 0; i < LIMITS.EVENTS_KEPT + 10; i++) room._push(p, { kind: EV.WALL_GONE, id: i % 256 });
  assert.equal(p.events.length, LIMITS.EVENTS_KEPT);
  assert.equal(p.events[0].id, 10);
});

test('interest: a hidden enemy is never sent, a seen one is (for 0.5 s after); teammates always', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const ph = join(room, 4);
  ready(ph);
  while (room.match.phase !== PHASE.FIGHT) play(host, room, ph, 1);
  const place = (slot, x, z) => {
    const b = room.match.fighters[slot].m.body;
    b.place(x, 0, z); b.vx = 0; b.vz = 0;
  };
  // 0 (team 0) behind the container from 1 (team 1); 2 and 3 far apart, out of everyone's way
  place(0, -9, 0); place(1, -1, 0); place(2, -20, 12); place(3, 20, -12);
  play(host, room, ph, 4);
  let s = ph[0].last(S.SNAPSHOT);
  assert.ok(!s.others.some((o) => o.slot === 1), 'hidden: not sent');
  const mate = s.others.find((o) => o.slot === 2);
  assert.ok(mate, 'a teammate always');
  // in the open
  place(0, -2, 0); place(1, 2, 0);
  play(host, room, ph, 2);
  s = ph[0].last(S.SNAPSHOT);
  const seen = s.others.find((o) => o.slot === 1);
  assert.ok(seen && (seen.flags & 4096));
  assert.equal(q.posOf16(seen.x), 2);
  // gone behind cover: still sent for 0.5 s, then not
  place(0, -9, 0); place(1, -1, 0);
  play(host, room, ph, 20);
  assert.ok(ph[0].last(S.SNAPSHOT).others.some((o) => o.slot === 1), 'lingers');
  play(host, room, ph, 20);
  assert.ok(!ph[0].last(S.SNAPSHOT).others.some((o) => o.slot === 1), 'gone after 0.5 s');
  // a shot nobody of team 0 sees: slot 0 hears a NOISE (within 80 m), never the SHOT
  const before = evs(ph[0], EV.SHOT).length;
  play(host, room, ph, 6, (p) => (p === ph[1] ? { buttons: BTN.FIRE, yaw: Math.PI / 2 } : {}));
  assert.equal(evs(ph[0], EV.SHOT).length, before);
  const noise = evs(ph[0], EV.NOISE).filter((e) => e.what === 0).at(-1);
  assert.ok(noise);
  assert.equal(q.posOf16(noise.x) % 2, 0, 'rounded to 2 m');
  assert.ok(evs(ph[1], EV.SHOT).length > 0, 'the shooter gets its SHOT');
  assert.ok(evs(ph[3], EV.SHOT).some((e) => e.shooter === 1), 'and its teammate');
  // running feet behind the container within 10 m: a NOISE; a frag from there: no thrower
  place(1, -1, -3); place(3, 3, -3);
  const steps3 = evs(ph[3], EV.NOISE).filter((e) => e.what === 1).length;
  const throwAt = ph[1].next + 30;
  play(host, room, ph, 60, (p, seq) => (p === ph[1] ? { my: 1, yaw: Math.PI, buttons: seq === throwAt ? BTN.THROW : 0 } : {}));
  assert.ok(!ph[0].last(S.SNAPSHOT).others.some((o) => o.slot === 1), 'still hidden');
  assert.ok(evs(ph[0], EV.NOISE).some((e) => e.what === 1), 'footsteps heard');
  assert.ok(!evs(ph[2], EV.NOISE).some((e) => e.what === 1), 'not by the one 20 m away');
  assert.equal(evs(ph[3], EV.NOISE).filter((e) => e.what === 1).length, steps3, 'nor by one who sees the runner');
  play(host, room, ph, 10);
  const frag0 = evs(ph[0], EV.FRAG).at(-1), frag3 = evs(ph[3], EV.FRAG).at(-1);
  assert.ok(frag0 && frag3, 'everyone sees a frag fly');
  assert.equal(frag0.thrower, NONE);
  assert.equal(frag3.thrower, 1);
});

test('a blow with the fists is no gunshot: who does not see the fighter hears nothing of it, who sees him gets the SHOT', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const ph = join(room, 4);
  ready(ph);
  while (room.match.phase !== PHASE.FIGHT) play(host, room, ph, 1);
  const place = (slot, x, z) => {
    const b = room.match.fighters[slot].m.body;
    b.place(x, 0, z); b.vx = 0; b.vz = 0;
  };
  // 1 (team 1) behind the container from 0 and from 2 (team 0); 3 is his teammate
  place(0, -9, 0); place(1, -1, 0); place(2, -20, 0); place(3, 20, -12);
  play(host, room, ph, 60, (p) => (p === ph[1] ? { hand: C.FISTS } : {}));
  assert.ok(![ph[0], ph[2]].some((p) => p.last(S.SNAPSHOT).others.some((o) => o.slot === 1)), 'hidden from both');
  const had = ph.map((p) => p.rx.length);
  /** What a phone was told of blows and shots since. */
  const told = (i) => ph[i].rx.slice(had[i]).filter((m) => m.type === S.SNAPSHOT).flatMap((m) => m.events)
    .filter((e) => e.kind === EV.SHOT || e.kind === EV.NOISE);
  const blows = room.match.fighters[1].stats.shots;
  play(host, room, ph, 90, (p) => (p === ph[1] ? { hand: C.FISTS, buttons: BTN.FIRE, yaw: Math.PI / 2 } : {}));
  const n = room.match.fighters[1].stats.shots - blows;
  assert.ok(n >= 2, `${n} blows`);
  play(host, room, ph, 4);
  assert.deepEqual([told(0), told(2)], [[], []]);
  for (const i of [1, 3]) {
    assert.equal(told(i).length, n, 'he and his teammate: every blow');
    assert.ok(told(i).every((e) => e.kind === EV.SHOT && e.shooter === 1 && e.weapon === C.FISTS_ID));
  }
  // in the open an enemy who sees him gets it too
  place(0, -2, 0); place(1, 2, 0);
  play(host, room, ph, 4, (p) => (p === ph[1] ? { hand: C.FISTS } : {}));
  play(host, room, ph, 60, (p) => (p === ph[1] ? { hand: C.FISTS, buttons: BTN.FIRE, yaw: Math.PI / 2 } : {}));
  assert.ok(told(0).length > 0 && told(0).every((e) => e.kind === EV.SHOT && e.weapon === C.FISTS_ID));
});

/** The yaw and pitch that put the shot's line (player.gd's rig) through a point. */
function aimAt(room, slot, x, y, z) {
  const f = room.match.fighters[slot], rig = C.newRig();
  let yaw = f.m.yaw, pitch = f.pitch;
  for (let i = 0; i < 30; i++) {
    f.m.yaw = yaw; f.pitch = pitch;
    C.aimRig(room.match.world, f, rig);
    const dx = x - rig.ox, dy = y - rig.oy, dz = z - rig.oz;
    yaw += Math.atan2(-dx, -dz) - Math.atan2(-rig.dx, -rig.dz);
    pitch += Math.atan2(dy, Math.hypot(dx, dz)) - Math.asin(rig.dy);
  }
  return { yaw, pitch };
}

function chestOf(room, slot) {
  const f = room.match.fighters[slot], b = f.m.body, out = { x: 0, y: 0, z: 0 };
  return C.posePoint(b.x, b.y, b.z, f.m.yaw, C.POSES[f.m.stance].chest, out);
}

test('HURT: the direction always, the source only when the victim sees it', () => {
  const { host, room, a, b } = fighting();
  const place = (slot, x, z) => room.match.fighters[slot].m.body.place(x, 0, z);
  place(0, -2, 0); place(1, 2, 0);
  play(host, room, [a, b], 4, (ph) => (ph === b ? { yaw: Math.PI / 2 } : { yaw: -Math.PI / 2 }));
  // b shoots a in the chest
  const c = chestOf(room, 0);
  const aim = aimAt(room, 1, c.x, c.y, c.z);
  play(host, room, [a, b], 10, (ph) => (ph === b ? { buttons: BTN.FIRE, ...aim } : { yaw: -Math.PI / 2 }));
  const hurt = evs(a, EV.HURT).at(-1);
  assert.ok(hurt, 'a was hit');
  assert.equal(hurt.from, 1);
  assert.equal(hurt.dir, q.dir8(-Math.PI / 2), 'the shot came from +X');
  const hit = evs(b, EV.HIT).at(-1);
  assert.equal(hit.victim, 0);
  assert.ok(hp(room, 0) < 200);
  // a hit from a shooter the victim cannot see (gone behind cover within the rewind): no source
  const sight = room._sight.bind(room);
  room._sight = (v, rig, tt) => (v.slot === 0 && tt.slot === 1 ? false : sight(v, rig, tt));
  play(host, room, [a, b], 40, (ph) => (ph === b ? { yaw: Math.PI / 2 } : { yaw: -Math.PI / 2 }));
  const n0 = evs(a, EV.HURT).length;
  play(host, room, [a, b], 10, (ph) => (ph === b ? { buttons: BTN.FIRE, ...aim } : { yaw: -Math.PI / 2 }));
  const hidden = evs(a, EV.HURT).slice(n0);
  assert.ok(hidden.length > 0);
  assert.ok(hidden.every((e) => e.from === NONE && e.dir === q.dir8(-Math.PI / 2)));
});

test('SHOT: a phone that cannot see the fighter a shot met gets where the map would stop it', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const ph = join(room, 4);
  ready(ph);
  while (room.match.phase !== PHASE.FIGHT) play(host, room, ph, 1);
  const fs = room.match.fighters;
  const place = (slot, x, z) => {
    const b = fs[slot].m.body;
    b.place(x, 0, z); b.vx = 0; b.vz = 0;
  };
  // 3 (team 1) shoots 0 (team 0) in the open toward -X (a container's side 2.2 m behind 0);
  // 1, 3's teammate, always gets 3's shots; 2 is far away
  place(0, -2, 0); place(3, 2, 0); place(1, 2, 3); place(2, -20, 12);
  play(host, room, ph, 4, (p) => (p === ph[3] ? { yaw: Math.PI / 2 } : p === ph[0] ? { yaw: -Math.PI / 2 } : {}));
  const c = chestOf(room, 0);
  const aim = aimAt(room, 3, c.x, c.y, c.z);
  const fire = (p) => {
    fs[0].hp = fs[0].hpMax;                          // (0 never falls here)
    return p === ph[3] ? { buttons: BTN.FIRE, ...aim } : p === ph[0] ? { yaw: -Math.PI / 2 } : {};
  };
  const shots = (p, from) => evs(p, EV.SHOT).slice(from).filter((e) => e.shooter === 3);
  const far = (e) => Math.hypot(q.posOf16(e.x) - 2, q.posOf16(e.z)) - 4;   // metres past 0's middle
  let n1 = evs(ph[1], EV.SHOT).length;
  play(host, room, ph, 12, fire);
  const seen = shots(ph[1], n1);
  assert.ok(seen.length > 0 && seen.every((e) => e.what === 3 && Math.abs(far(e)) < 0.5), 'seen: the point on 0');
  // 1 cannot see 0 any more (past the 0.5 s): the same shots end on the container for it
  const sight = room._sight.bind(room);
  room._sight = (v, rig, tt) => (v.slot === 1 && tt.slot === 0 ? false : sight(v, rig, tt));
  play(host, room, ph, 40, (p) => (p === ph[3] ? { yaw: Math.PI / 2 } : p === ph[0] ? { yaw: -Math.PI / 2 } : {}));
  assert.ok(!ph[1].last(S.SNAPSHOT).others.some((o) => o.slot === 0), '0 is hidden from 1');
  n1 = evs(ph[1], EV.SHOT).length;
  const n3 = evs(ph[3], EV.SHOT).length, n0 = evs(ph[0], EV.SHOT).length, hp0 = fs[0].stats.taken;
  play(host, room, ph, 12, fire);
  assert.ok(fs[0].stats.taken > hp0, '0 was hit');
  const blind = shots(ph[1], n1);
  assert.ok(blind.length > 0, '1 still gets 3\'s shots');
  for (const e of blind) {
    assert.equal(e.what, 1, 'the map');
    assert.ok(far(e) > 2, `${far(e).toFixed(2)} m past 0: the container's side, not 0`);
  }
  // those who see 0 (the shooter, 0 itself) get the point on 0
  for (const own of [shots(ph[3], n3), shots(ph[0], n0)]) {
    assert.ok(own.length > 0 && own.some((e) => e.what === 3 && Math.abs(far(e)) < 0.5));
  }
  // a punch the same way: for 1, the fists' 2 m along the line, with nothing there
  place(3, -0.9, 0);
  const fists = (buttons, look) => (p) => {
    fs[0].hp = fs[0].hpMax;
    return p === ph[3] ? { hand: C.FISTS, buttons, ...look } : p === ph[0] ? { yaw: -Math.PI / 2 } : {};
  };
  play(host, room, ph, 30, fists(0, { yaw: Math.PI / 2 }));
  const c2 = chestOf(room, 0), b3 = fs[3].m.body;   // (the fists reach from the eye)
  const aim2 = { yaw: Math.PI / 2, pitch: Math.atan2(c2.y - b3.y - C.POSES[fs[3].m.stance].eye, b3.x - c2.x) };
  n1 = evs(ph[1], EV.SHOT).length;
  const m3 = evs(ph[3], EV.SHOT).length, taken = fs[0].stats.taken;
  play(host, room, ph, 40, fists(BTN.FIRE, aim2));
  assert.ok(fs[0].stats.taken > taken, '0 was punched');
  const eye = b3.y + C.POSES[fs[3].m.stance].eye;
  const reach = (e) => Math.hypot(q.posOf16(e.x) - b3.x, q.posOf16(e.y) - eye, q.posOf16(e.z) - b3.z);
  const punches = shots(ph[1], n1);
  assert.ok(punches.length > 0 && punches.every((e) => e.weapon === C.FISTS_ID));
  for (const e of punches) {
    assert.equal(e.what, 0, 'nothing within reach');
    assert.ok(Math.abs(reach(e) - FIGHTER.MELEE_RANGE) < 0.1, `${reach(e).toFixed(2)} m`);
  }
  assert.ok(shots(ph[3], m3).some((e) => e.what === 3 && reach(e) < 1.3), 'the puncher: the point on 0');
});

test('the drag headshot through the room: one per flick of the look the phone sends; YOUR STATE says when it is spent', () => {
  const { host, room, a, b } = fighting({ pick: 1 });          // the SMG: 14 shots a second
  const fa = room.match.fighters[0], fb = room.match.fighters[1];
  fa.m.body.place(0, 0, 3); fb.m.body.place(0, 0, -2);
  play(host, room, [a, b], 4, (ph) => ({ yaw: ph === a ? 0 : Math.PI }));
  const head = { x: 0, y: 0, z: 0 }, bb = fb.m.body;
  C.posePoint(bb.x, bb.y, bb.z, fb.m.yaw, C.POSES[fb.m.stance].head, head);
  const aim = aimAt(room, 0, head.x, head.y - (PLAYER.ASSIST.head_band + 0.02), head.z);
  const U = Math.PI / 2 / 32767;                    // one pitch16 unit
  let rise = 0;
  const look = (buttons) => ({ buttons, yaw: aim.yaw, pitch: aim.pitch + rise * U });
  const turn = (ph, what) => {
    fb.hp = fb.hpMax;                               // (the target never falls here,
    fa.weapon().ammo = fa.weapon().def.mag;         //  and the magazine never runs out)
    return ph === a ? what() : { yaw: Math.PI };
  };
  // a held drag: the look rises every tick while FIRE and ASSIST are held: one drag headshot
  play(host, room, [a, b], 40, (ph) => turn(ph, () => { rise += 5; return look(BTN.FIRE | BTN.ASSIST); }));
  assert.equal(fa.stats.assistHonoured, 1);
  assert.ok(fa.stats.assistSpent >= 6, `${fa.stats.assistSpent} asked on the spent flick`);
  assert.equal(a.last(S.SNAPSHOT).me.extra & 2, 2, 'YOUR STATE: spent');
  // the phone stalls (the room holds its FIRE, so its kicks go on) and comes back with the same
  // look: held ticks are no rise, nor are those kicks: still spent
  play(host, room, [b], 15, (ph) => turn(ph, () => ({})));
  play(host, room, [a, b], 6, (ph) => turn(ph, () => look(BTN.FIRE | BTN.ASSIST)));
  assert.equal(fa.stats.assistHonoured, 1);
  // its inputs are lost on the way while it fires on (its aim keeps each kick's share, player.gd):
  // the first input that arrives has risen by the kicks since its last one only: no flick
  const kicks = [];
  const onShot = room.match.onShot.bind(room.match);
  room.match.onShot = (f, ...rest) => {
    const w = fa.weapon(), d = w.def;
    if (f === fa) kicks.push({ tick: room.match.tick, deg: d.recoil_v * (1 + d.recoil_ramp * Math.min(w.burst, 14)) * RECOIL_KEEP });
    return onShot(f, ...rest);
  };
  a.flush(room.tick);
  const lastIn = room.tick + 1 + a.lead;            // the tick of the last input that gets there
  const send = a.input;
  a.input = () => {};
  // lost until the room has just fired: its next shot is 4 ticks off, after the next input's tick
  let lost = 0;
  do play(host, room, [a, b], 1, (ph) => turn(ph, () => look(BTN.FIRE | BTN.ASSIST)));
  while (++lost < 15 || kicks.at(-1).tick !== room.tick);
  a.flush(room.tick);
  a.input = send;
  const since = kicks.filter((k) => k.tick >= lastIn);
  assert.ok(since.length >= 2, `${since.length} shots while its inputs were lost`);
  rise += since.reduce((t, k) => t + (k.deg * Math.PI) / 180, 0) / U;
  play(host, room, [a, b], 30, (ph) => turn(ph, () => look(0)));          // (the room's kick settles)
  assert.ok(fa.flickSpent, 'still spent');
  play(host, room, [a, b], 6, (ph) => turn(ph, () => look(BTN.FIRE | BTN.ASSIST)));
  assert.ok(fa.stats.assistSpent >= 8);
  assert.equal(fa.stats.assistHonoured, 1, 'the lost ticks\' kicks are no flick');
  // a new flick after the pause: the next shot is a drag headshot again
  play(host, room, [a, b], 3, (ph) => turn(ph, () => { rise += 6; return look(0); }));
  play(host, room, [a, b], 8, (ph) => turn(ph, () => look(BTN.FIRE | BTN.ASSIST)));
  assert.equal(fa.stats.assistHonoured, 2);
  assert.equal(a.last(S.SNAPSHOT).me.extra & 2, 2);
});

test('a whole 1 v 1 through the room: picks, rounds, the result, the store\'s row, the sockets closed', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  ready([a, b]);
  let guard = 0, aim = null;
  while (room.match.phase !== PHASE.END && guard++ < 60 * 60 * 20) {
    const m = room.match;
    if (m.phase === PHASE.PREP && m.picker !== NONE && m.gun === 255) [a, b][m.picker].send({ type: CT.PICK, gun: m.round === 1 ? 0 : 1 });
    if (m.phase === PHASE.FIGHT && m.fighters[1].alive && m.tick - m.phaseStart === 30) {
      // the room's own damage path: slot 1 goes down to a's gun
      m.fighters[1].hp = 1;
      const f0 = m.fighters[0], v = m.fighters[1].m.body;
      f0.m.body.place(v.x + 3, 0, v.z);
      aim = aimAt(room, 0, v.x, v.y + 1.2, v.z);
    }
    play(host, room, [a, b], 1, (ph) => {
      if (ph !== a || room.match.phase !== PHASE.FIGHT || !aim) return {};
      return { buttons: BTN.FIRE, ...aim };
    });
  }
  assert.equal(room.match.phase, PHASE.END);
  const r = a.last(S.RESULT);
  assert.equal(r.winner, 0);
  assert.equal(r.reason, 0);
  assert.deepEqual(b.last(S.RESULT), r);
  assert.ok(r.players[0].kills >= 5);
  const downs = evs(b, EV.DOWN);
  assert.ok(downs.length >= 5 && downs.every((e) => e.victim === 1 && e.by === 0));
  assert.equal(a.last(S.ROUND).phase, PHASE.END);
  play(host, room, [a, b], Math.ceil(10000 / TICK_MS) + 2);
  assert.equal(a.code, 1000);
  assert.equal(b.code, 1000);
  assert.equal(host.results.length, 1);
  assert.equal(host.results[0].room, 'room-1');
  assert.deepEqual(host.tampered, []);
});

test('a fault in the room\'s own code ends the match VOID at once: RESULT, the store\'s row, the sockets closed', () => {
  for (const [where, breakIt, trigger] of [
    ['the tick', (room) => { room.match.step = () => { throw new Error('a bug'); }; }, (host, room, ph) => play(host, room, ph, 1)],
    ['a message', (room) => { room.match.pick = () => { throw new Error('a bug'); }; }, (host, room, ph) => ph[0].send({ type: CT.PICK, gun: 3 })],
  ]) {
    const { host, room } = makeRoom();
    const errors = [];
    host.error = (e) => errors.push(e.message);
    const ph = join(room, 2);
    ready(ph);
    play(host, room, ph, 5);
    breakIt(room);
    trigger(host, room, ph);
    assert.deepEqual(errors, ['a bug'], where);
    for (const p of ph) {
      assert.equal(p.last(S.RESULT).reason, 2, where);
      assert.equal(p.code, 1000, where);
    }
    assert.equal(host.results.length, 1, where);
    assert.ok(room.finished && host.finished && host.timer === null, where);
    play(host, room, ph, 10);
    assert.deepEqual(errors, ['a bug'], `${where}: nothing runs after`);
  }
});
