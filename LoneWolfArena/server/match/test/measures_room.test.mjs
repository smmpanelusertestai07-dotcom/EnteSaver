// The aim measures in a real room (src/core/room.js with measures.js): scripted phones play a 1 v 1
// on a yard with one long wall. Again and again the enemy steps out from behind the wall; the
// shooter's phone reacts the way its script says and fires until it hits:
//   a program   turns onto the enemy in one tick the moment its snapshot shows it, and fires
//   a human     sees it on its screen (2 snapshots later), needs 180 to 330 ms, then swipes over
//               6 to 10 ticks (speeding up and slowing down) and fires
//   a laggy human  the same human on a bad network: its INPUTs arrive late, in bursts, with stalls
//   either of them with every INPUT later than its step (TIMING, LATE TICKS)
//   either of them on a machine that stands still now and then (standstill_harness.mjs)
// The program's encounters are fast and its hits snaps (R and S flag it); the human's never are,
// on a good network or a bad one.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MAPS } from '../src/core/rules.js';
import { MatchRoom } from '../src/core/room.js';
import * as C from '../src/core/combat.js';
import { S, MODE, PHASE, BTN, C as CT, encodeClient } from '../src/core/codec.js';
import { flagsOf } from '../src/core/anticheat.js';
import { FakeHost, Phone, TICK_MS, claims } from './room_harness.mjs';
import { ORDERS, SHOWN, fightOn } from './standstill_harness.mjs';

const box = (cx, cy, cz, hx, hy, hz) => ({ c: [cx, cy, cz], h: [hx, hy, hz], ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] });
// a flat yard, a wall 80 m long and 6 m high at z = -35; the enemy hides behind it
const YARD = 99;
MAPS[YARD] = {
  boxes: [box(0, -0.5, 0, 100, 0.5, 100), box(0, 3, -35, 40, 3, 0.5)],
  barriers: [],
  map_rect: [-100, -100, 200, 200],
  spawn_a: [0, 0, 0], spawn_a_yaw: 0,
  spawn_b: [0, 0, -45], spawn_b_yaw: Math.PI,
  zone_center: [0, 0, 0], zone_start_radius: 150,
  constants: { HX: 90, HZ: 90 }, obstacles: [],
};
const HIDE = { x: 0, z: -45 };
const RULES = { gun: 'fixed', gun_id: 'ar', zone: false, aim: false, ammo: true, rounds: 7 };

function rng(seed) {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = s;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** The look that puts the camera's crosshair on point p (what a thumb, or a program, aims for). */
function aimLook(room, slot, p) {
  const f = room.match.fighters[slot];
  const saved = [f.m.yaw, f.pitch];
  let yaw = f.m.yaw, pitch = f.pitch;
  const rig = C.newRig();
  for (let k = 0; k < 30; k++) {
    f.m.yaw = yaw; f.pitch = pitch;
    C.aimRig(room.match.world, f, rig);
    const tx = p.x - rig.cx, ty = p.y - rig.cy, tz = p.z - rig.cz, l = Math.hypot(tx, ty, tz);
    let dy = Math.atan2(-tx, -tz) - Math.atan2(-rig.dx, -rig.dz);
    dy -= 2 * Math.PI * Math.round(dy / (2 * Math.PI));
    yaw += dy;
    pitch += Math.asin(ty / l) - Math.asin(rig.dy);
  }
  [f.m.yaw, f.pitch] = saved;
  return { yaw, pitch };
}

function chestOf(f) {
  const b = f.m.body, out = { x: 0, y: 0, z: 0 };
  C.posePoint(b.x, b.y, b.z, f.m.yaw, C.POSES[f.m.stance].chest, out);
  return out;
}

const ease = (u) => u * u * u * (10 - 15 * u + 6 * u * u);       // a swipe: speeds up, slows down

/**
 * The shooter's phone. kind 'bot' | 'human'; lag: a bad network (its messages arrive late, in
 * order, in bursts); late: every message takes so many ticks (none of its inputs comes in time).
 * The test's driver calls tick(T) before the phone makes its inputs.
 */
class Shooter extends Phone {
  constructor(room, kind, { lag = false, late = 0, seed = 1 } = {}) {
    // a phone on a slow line makes its inputs further ahead (the queue byte tells it how far)
    super(room, { lead: lag ? 10 : 2 });
    this.kind = kind;
    this.r = rng(seed);
    this.lag = lag;
    this.late = late;
    this.outbox = [];
    this.lagOn = false;
    this.state = 'idle';
    this.seen = false;
    this.look = null;                  // {yaw, pitch} it holds when not swiping
    this.target = null;
    this.view = 0;
  }

  send(msg) {
    if (!this.lagOn) return super.send(msg);
    // late and in order: a base delay, and now and then a stall of up to 25 ticks
    const T = this.room.tick;
    const delay = this.late || 3 + (this.r() < 0.06 ? 10 + Math.floor(this.r() * 16) : Math.floor(this.r() * 4));
    const at = Math.max(T + delay, this.outbox.length ? this.outbox.at(-1).at : 0);
    this.outbox.push({ at, bytes: encodeClient(msg) });
  }

  deliver(T) {
    while (this.outbox.length && this.outbox[0].at <= T) this.room.message(this, this.outbox.shift().bytes);
  }

  /** What the phone does at room tick T (it has every snapshot up to T). */
  tick(T) {
    const room = this.room;
    if (!this.look) this.look = { yaw: room.match.fighters[0].m.yaw, pitch: 0 };
    const snap = this.last(S.SNAPSHOT);
    const seen = !!snap && snap.others.some((o) => o.slot === 1);
    const appeared = seen && !this.seen;           // (an enemy that just went stays sent 0.5 s)
    this.seen = seen;
    if (this.state === 'idle' && appeared) {
      this.target = aimLook(room, 0, chestOf(room.match.fighters[1]));
      if (this.kind === 'bot') {
        this.state = 'fire';
        this.view = snap.tick;                       // it shoots where its newest snapshot showed it
      } else {
        // on its screen 2 snapshots later; then 180 .. 330 ms to see, decide and move the thumb
        this.state = 'react';
        this.reactAt = snap.tick + 2 * this.welcome.snapEvery + 11 + Math.floor(this.r() * 10);
      }
    }
    if (this.state === 'react' && T >= this.reactAt) {
      this.state = 'swipe';
      this.from = { ...this.look };
      this.swipeStart = T;
      this.swipeTicks = 6 + Math.floor(this.r() * 5);
    }
    if (this.kind === 'human') this.view = Math.max(0, T - 2 * this.welcome.snapEvery);
  }

  /** The input for the tick the phone makes now. */
  values(T) {
    let lk = this.look;
    if (this.state === 'swipe') {
      const u = Math.min(1, (T - this.swipeStart + 1) / this.swipeTicks);
      let dy = this.target.yaw - this.from.yaw;
      dy -= 2 * Math.PI * Math.round(dy / (2 * Math.PI));
      lk = { yaw: this.from.yaw + dy * ease(u), pitch: this.from.pitch + (this.target.pitch - this.from.pitch) * ease(u) };
      if (u >= 1) this.state = 'fire';
    } else if (this.state === 'fire') lk = this.target;
    this.look = lk;
    return { yaw: lk.yaw, pitch: lk.pitch, buttons: this.state === 'fire' ? BTN.FIRE : 0 };
  }

  flush(T) {
    if (this.pending.length === 0) return;
    this.input(this.pendingFirst, this.pending, this.view);
    this.pending = [];
  }
}

/** A 1 v 1 on the yard: the shooter (slot 0), the enemy's phone (slot 1), in the fight. */
function yardMatch(kind, opts) {
  const host = new FakeHost({ tickets: { t0: claims(0), t1: claims(1) } });
  const room = new MatchRoom(host, {
    id: 'room-1', mode: MODE.SOLO, map: YARD, teams: 2, maxPlayers: 2,
    players: [{ slot: 0, team: 0, account: 'acct-0' }, { slot: 1, team: 1, account: 'acct-1' }],
    rules: RULES,
  });
  room.start();
  const a = new Shooter(room, kind, opts);
  a.hello('t0');
  const b = new Phone(room);
  b.hello('t1');
  for (const ph of [a, b]) ph.send({ type: CT.READY, ready: 1 });
  const phones = [a, b];
  for (let i = 0; i < 60 * 30 && room.match.phase !== PHASE.FIGHT; i++) step(host, room, phones);
  assert.equal(room.match.phase, PHASE.FIGHT);
  return { host, room, a, b, phones };
}

function step(host, room, phones) {
  const T = room.tick;
  for (const ph of phones) {
    if (ph instanceof Shooter) {
      ph.deliver(T);
      ph.tick(T);
      ph.produce(T, () => ph.values(T));
    } else ph.produce(T, () => ({}));
  }
  host.advance(TICK_MS);
}

function put(f, x, z) {
  const b = f.m.body;
  b.x = x; b.y = 0; b.z = z; b.vx = 0; b.vy = 0; b.vz = 0;
}

/**
 * `times` encounters: the enemy hides 100 ticks behind the wall, then stands in the open 12 m away,
 * 40 degrees left or right of the shooter, until it is hit (or 2 s pass).
 */
function encounters(g, times) {
  const { host, room, a, phones } = g;
  const A = room.match.fighters[0], B = room.match.fighters[1];
  let hits = 0;
  for (let e = 0; e < times; e++) {
    put(B, HIDE.x, HIDE.z);
    B.hp = B.hpMax;
    a.state = 'idle';
    A.weapon().ammo = A.weapon().def.mag;
    for (let i = 0; i < 100; i++) step(host, room, phones);
    // (a held trigger can still hit where it stood a few ticks ago: the rewind)
    B.hp = B.hpMax;
    const side = (e % 2 ? -40 : 40) * Math.PI / 180;
    put(B, Math.sin(side) * 12, -Math.cos(side) * 12);
    for (let i = 0; i < 120 && B.hp >= B.hpMax; i++) step(host, room, phones);
    if (B.hp < B.hpMax) hits++;
    assert.equal(room.match.phase, PHASE.FIGHT, 'still the same fight');
  }
  return hits;
}

test('a program: every encounter under 150 ms and every first hit a snap: R and S flag it', () => {
  const g = yardMatch('bot');
  assert.equal(encounters(g, 12), 12);
  const m = g.room.measures.of(0);
  assert.equal(m.enc, 12);
  assert.deepEqual(m.r, [12, 12]);
  assert.ok(m.s[0] >= 12 && m.s[1] >= 12, `snaps ${m.s}`);
  const f = flagsOf(m);
  assert.equal(f.R, 1);
  assert.equal(f.S, 1);
});

test('a human: the same encounters, no reaction under 150 ms and no snap', () => {
  for (const seed of [1, 2, 3]) {
    const g = yardMatch('human', { seed });
    assert.equal(encounters(g, 12), 12);
    const m = g.room.measures.of(0);
    assert.equal(m.enc, 12);
    assert.deepEqual(m.r, [12, 0], `seed ${seed}`);
    assert.equal(m.s[1], 0, `seed ${seed}: snaps ${m.s}`);
    assert.deepEqual(flagsOf(m), { R: 0, S: 0, H: 0, A: 0 });
  }
});

test('a human on a bad network (late, bursty INPUTs with stalls): still no fast reaction and no snap', () => {
  for (const seed of [4, 5, 6]) {
    const g = yardMatch('human', { lag: true, seed });
    g.a.lagOn = true;
    const hits = encounters(g, 12);
    assert.ok(hits >= 11, `seed ${seed}: ${hits} hits`);
    const m = g.room.measures.of(0);
    assert.ok(m.enc >= 11 && m.r[0] >= 10, `seed ${seed}: encounters ${m.enc}, with a hit ${m.r[0]}`);
    assert.equal(m.r[1], 0, `seed ${seed}: fast reactions ${m.r}`);
    assert.equal(m.s[1], 0, `seed ${seed}: snaps ${m.s}`);
    assert.ok(g.room.players[0].counts.missing > 0, 'its stalls made the room hold inputs');
    assert.equal(flagsOf(m).R + flagsOf(m).S, 0);
  }
});

test('every INPUT late: a program\'s reactions are seen all the same, a human\'s are still none under 150 ms', () => {
  for (const [kind, seed] of [['bot', 1], ['human', 7], ['human', 8]]) {
    const g = yardMatch(kind, { late: 5, seed });
    for (let i = 0; i < 10; i++) step(g.host, g.room, g.phones);
    g.a.lagOn = true;
    for (let i = 0; i < 10; i++) step(g.host, g.room, g.phones);
    const p = g.room.players[0], late = p.counts.late, missing = p.counts.missing, n = p.nextSeq;
    assert.equal(encounters(g, 12), 12, kind);
    assert.ok(p.counts.late - late >= p.nextSeq - n - 4, 'none of its ticks came in time');
    assert.equal(p.counts.missing - missing, p.nextSeq - n);
    const m = g.room.measures.of(0);
    assert.equal(m.enc, 12, kind);
    assert.deepEqual(m.r, [12, kind === 'bot' ? 12 : 0], kind);
    if (kind === 'human') assert.equal(m.s[1], 0, `snaps ${m.s}`);
    assert.equal(flagsOf(m).R, kind === 'bot' ? 1 : 0, kind);
  }
});

/**
 * The same encounters on a machine that stands still for a second in each, `at` ms after the enemy stepped out (null: a
 * while before it). The shooter's phone has a clock of its own: he sees the enemy on its screen, turns onto him and
 * fires whatever the machine does.
 */
function encountersOnMachine(kind, first, { way, lead }, times, at) {
  const { m, room, phones: [a] } = fightOn(first, { map: YARD, rules: RULES, each: [{ way, lead }] });
  const [A, B] = room.match.fighters, r = rng(way + lead);
  let look = { yaw: A.m.yaw, pitch: 0 }, from = null, to = null, seen = false, moves = 0, takes = 0;
  if (kind === 'bot') a.shown = 0;                     // it shoots where its newest snapshot showed him
  a.play = () => {
    const sees = !!a.snap && a.snap.others.some((o) => o.slot === 1);
    if (sees && !seen) {
      from = look;
      to = aimLook(room, 0, chestOf(B));
      // on his screen after what it shows behind; then 180 .. 330 ms, and a swipe over 6 .. 10 ticks
      moves = kind === 'bot' ? 0 : m.t + (SHOWN + 11 + Math.floor(r() * 10)) * TICK_MS;
      takes = kind === 'bot' ? 1 : (6 + Math.floor(r() * 5)) * TICK_MS;
    }
    seen = sees;
    if (!to) return look;
    const u = Math.max(0, Math.min(1, (m.t - moves) / takes));
    let dy = to.yaw - from.yaw;
    dy -= 2 * Math.PI * Math.round(dy / (2 * Math.PI));
    look = { yaw: from.yaw + dy * ease(u), pitch: from.pitch + (to.pitch - from.pitch) * ease(u) };
    return { ...look, buttons: sees && u >= 1 && B.hp >= B.hpMax ? BTN.FIRE : 0 };
  };
  let hits = 0;
  for (let e = 0; e < times; e++) {
    put(B, HIDE.x, HIDE.z);
    A.weapon().ammo = A.weapon().def.mag;
    m.advance(1000);
    B.hp = B.hpMax;
    if (at === null) m.stand(1000);
    m.advance(1500);
    const side = (e % 2 ? -40 : 40) * Math.PI / 180;
    put(B, Math.sin(side) * 12, -Math.cos(side) * 12);
    if (at !== null) {
      m.advance(at);
      m.stand(1000);
    }
    m.advance(2000);
    if (B.hp < B.hpMax) hits++;
    assert.equal(room.match.phase, PHASE.FIGHT, 'still the same fight');
  }
  assert.equal(hits, times, `${kind}, ${at} ms`);
  return room.measures.of(0);
}

test('the machine stands still while a player turns onto his enemy: he is on him at once after it, and that is no fast reaction and no snap', () => {
  for (const first of ORDERS) {
    for (const phone of [{ way: 20, lead: 8 }, { way: 40, lead: 2 }, { way: 100, lead: 8 }]) {
      for (const at of [40, 100, 250, 400]) {
        const m = encountersOnMachine('human', first, phone, 4, at), what = `${at} ms after, ${2 * phone.way} ms away, the ${first} first`;
        assert.equal(m.r[1], 0, `${what}: fast reactions ${m.r}`);
        assert.equal(m.s[1], 0, `${what}: snaps ${m.s}`);
      }
    }
  }
});

test('a program on a machine that stands still now and then: R and S flag it as ever', () => {
  const m = encountersOnMachine('bot', 'timer', { way: 20, lead: 2 }, 12, null);
  assert.deepEqual(m.r, [12, 12]);
  assert.ok(m.s[1] >= 12, `snaps ${m.s}`);
  assert.deepEqual([flagsOf(m).R, flagsOf(m).S], [1, 1]);
});

test('the result row carries every player\'s measures', () => {
  const g = yardMatch('bot');
  encounters(g, 3);
  const row = g.room._resultRow.call({ ...g.room, match: { ...g.room.match, result: { winner: 0, reason: 0, tick: 1, players: [{ slot: 0 }, { slot: 1 }] } } });
  assert.deepEqual(row.players[0].measures, g.room.measures.of(0));
  assert.equal(row.players[0].joined, true);
  assert.equal(row.players[1].left, false);
});
