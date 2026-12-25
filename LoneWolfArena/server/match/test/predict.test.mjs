// The phone's prediction (design PREDICTION AND RECONCILIATION) from the phone's side: on each
// snapshot it puts its fighter where YOUR STATE says and steps again every input it sent after
// ack_seq. Here phones do that with the room's own movement, body and weapon code and nothing but
// what the protocol gives them (WELCOME, the snapshots, their own inputs, the map), and land where
// the next snapshot says the room put them: walking, running, sprinting, crouching, prone, jumps,
// ADS and the side arm, shooting, into crates, ramps and the barriers: exactly (place, velocity,
// stance, floor, sprint), every time neither the room's body rules nor the phone's pushed its
// fighter (YOUR STATE carries all of the room's movement state but the way a lying body lies,
// which the phone turns as the room does: an honest phone is never corrected), near another
// fighter too. Bodies are solid (design BODIES): the phone runs bodies.js around the step as the
// room does, with the others where the last snapshot showed them, but sees them late, so where one
// of them pushed (a push apart, a stance's room, a push out of the map) the two may differ: there
// it is corrected by at most what a fighter moves in a tick and a light push (SOFT_PUSH) a tick
// (one it saw ahead that has run on held it back: the chase), never in its stance. The weapon's
// timers and the stance lock come in whole ms: the phone keeps its own exact ones while they agree
// with YOUR STATE's (to the ms), as a phone should.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { C as CT, S, BTN, PHASE, q } from '../src/core/codec.js';
import { World } from '../src/core/world.js';
import { Mover, MoveState, setStance, easeEye, setSprint, doJump, DT } from '../src/core/motion.js';
import { NEAR, SOFT_PUSH, initBody, fitStance, moveBody } from '../src/core/bodies.js';
import * as C from '../src/core/combat.js';
import { WEAPONS, ARMOUR } from '../src/core/gen/weapons.js';
import { MAPS } from '../src/core/rules.js';
import { makeRoom, join, play } from './room_harness.mjs';

const N = C.N;
const FIRE_MOVE_TICKS = Math.round(C.FIRE_MOVE_S / DT);  // the shot's tick and the 11 after
// m/s: no fighter moves faster (a sprint with the lightest weapon in hand; a knock's fall is a
// change of flags, never predicted)
const FASTEST = N.sprint * Math.max(ARMOUR.GUN_MOVE_MAX, ...Object.values(ARMOUR.CLASS_MOVE));
// m a tick: the most a correction may be where a push was (one fighter's tick and a light push)
const PUSHED_MOST = FASTEST * DT + SOFT_PUSH;

/**
 * What a phone keeps to predict its own fighter: the map, its movement and body (bodies.js, as the
 * room: its stance's room, the lying body's turn, kept out of the others and the map), the others
 * where the last snapshot showed them, its weapon in hand.
 */
class Prediction {
  constructor(welcome) {
    this.world = new World(MAPS[1], 8);
    this.mover = new Mover(this.world);
    this.m = initBody(new MoveState(), welcome.you);
    this.m.ruleSpeed = welcome.speed / 100;
    this.m.ruleJump = Math.sqrt(welcome.jump / 100);
    this.w = new C.WeaponState();
    this.solids = [this.m];                     // its own body and the others it sees (see)
    this.seen = [];
    this.mover.fit = (m, s, force) => fitStance(this.world, this.solids, m, s, N.radii[s], N.heights[s], force);
    this.bodyYaw = new Map();                   // seq -> the way its lying body lay after it (the snapshot has none)
  }

  /** The others as a snapshot shows them (their places in 1/64 m, the lying ones along their aim). */
  see(snap) {
    this.solids.length = 1;
    let k = 0;
    for (const o of snap.others) {
      if (o.flags & 1024) continue;             // (dead: not solid)
      const om = this.seen[k] ??= new MoveState();
      k++;
      om.alive = true;
      om.stance = o.flags & 3;
      om.yaw = om.bodyYaw = q.yawOf16(o.yaw);
      om.body.r = N.radii[om.stance]; om.body.h = N.heights[om.stance];
      om.body.x = q.posOf16(o.x); om.body.y = q.posOf16(o.y); om.body.z = q.posOf16(o.z);
      this.solids.push(om);
    }
  }

  /** The fighter where YOUR STATE puts it (the barriers stand until the fight); want: the input of ack_seq. */
  from(me, phase, want) {
    const m = this.m, b = m.body;
    b.x = me.x; b.y = me.y; b.z = me.z;
    b.vx = me.vx; b.vy = me.vy; b.vz = me.vz;
    b.floor = (me.flags & 1) !== 0;
    b.fnx = Math.fround(q.nOf16(me.fnx)); b.fny = Math.fround(q.nOf16(me.fny)); b.fnz = Math.fround(q.nOf16(me.fnz));
    m.stance = me.stance;
    b.r = N.radii[me.stance]; b.h = N.heights[me.stance];
    m.sprinting = (me.flags & 2) !== 0;
    m.ads = (me.flags & 4) !== 0;
    m.alive = (me.flags & 8) !== 0;
    m.knocked = (me.flags & 16) !== 0;
    this.frozen = (me.flags & 32) !== 0;
    this.holdFire = (me.flags & 64) !== 0;
    this.awaitingPick = (me.flags & 128) !== 0;
    // the timers come in whole ms: the phone keeps its own exact ones when they agree with them
    const own = this.kept && this.kept.seq === want.seq && this.kept.hand === me.hand ? this.kept : null;
    m.stanceLock = own && q.ms16(own.stanceLock) === me.stanceLock ? own.stanceLock : me.stanceLock / 1000;
    m.eye = own && q.ms16(own.eye) === me.eye ? own.eye : me.eye / 1000;   // (its eye's height, in whole mm, the same way)
    this.gun = me.gun;
    this.hold(me.hand);
    const w = this.w;                             // the weapon in hand, its timers from YOUR STATE
    w.set(this.id);
    w.ammo = me.hand === C.GUN ? me.gunMag : me.sideMag;
    w.cooldown = own && q.ms16(own.cooldown) === me.cooldown ? own.cooldown : me.cooldown / 1000;
    w.reloading = me.reload > 0;
    w.reloadLeft = own && own.reloading && q.ms16(own.reloadLeft) === me.reload ? own.reloadLeft : me.reload / 1000;
    m.healing = me.heal > 0;
    m.reviving = me.revive > 0 && me.partner !== 255;
    m.firing = false;
    this.since = Math.round(me.sinceShot * 60 / 1000);   // ticks since the last shot
    this.world.setBarriers(phase !== PHASE.FIGHT);
    this.wantStance = want.stance;
    this.wantHand = want.hand;
    m.yaw = q.yawOf16(want.yaw);
    m.bodyYaw = this.bodyYaw.get(want.seq) ?? m.yaw;   // its own, as it turned it (none yet: along the aim)
  }

  /** The kit index in hand: its weapon's move_mult and fire_move. */
  hold(hand) {
    this.hand = hand;
    this.id = hand === C.GUN ? this.gun : hand === C.FISTS ? C.FISTS_ID : C.SIDEARM_ID;
    this.def = WEAPONS[this.id];
    this.m.moveMult = C.moveMult(this.def);
    this.m.fireMove = this.def.fire_move;
  }

  /** What it predicted for the end of seq (to keep its exact timers on the next snapshot). */
  keep(seq) {
    const w = this.w;
    this.kept = { seq, hand: this.hand, stanceLock: this.m.stanceLock, eye: this.m.eye, cooldown: w.cooldown, reloading: w.reloading, reloadLeft: w.reloadLeft };
  }

  /** One input tick (seq's) as the room steps it (MOVEMENT 1 to 3 and BODIES; a shot as combat.js tryFire gates it). */
  step(t, seq) {
    const m = this.m, w = this.w;
    m.nudge = 0;
    m.yaw = q.yawOf16(t.yaw);
    let fire = false;
    if (!this.frozen) {
      m.moveX = t.mx / 127; m.moveY = t.my / 127;
      if (t.hand !== this.wantHand) {             // (combat.js switchWeapon, canDraw)
        this.wantHand = t.hand;
        const draw = t.hand <= 2 && (!this.awaitingPick || t.hand === C.FISTS) && (t.hand === C.FISTS || this.gun !== 255);
        if (t.hand !== this.hand && draw && m.alive && !m.knocked) {
          this.hold(t.hand);
          w.set(this.id);                         // (the phone keeps the other weapon's numbers too:
          w.ammo = Math.max(w.ammo, 1);           //  this test switches between full ones)
          w.cooldown = Math.max(w.cooldown, this.def.equip);
        }
      }
      if (t.stance !== this.wantStance) {
        this.wantStance = t.stance;
        setStance(this.mover, m, N, t.stance);
      }
      fire = (t.buttons & BTN.FIRE) !== 0 && !m.knocked;
      m.firing = fire;
      m.ads = (t.buttons & BTN.ADS) !== 0 && !m.healing && !m.reviving && !this.def.melee;
      setSprint(m, (t.buttons & BTN.SPRINT) !== 0 && !fire);
      if (t.buttons & BTN.JUMP) doJump(m);
    } else {
      m.moveX = 0; m.moveY = 0;
      m.firing = false;
    }
    m.stanceLock = Math.max(m.stanceLock - DT, 0);
    easeEye(m, N);
    this.since++;
    if (m.alive && !this.frozen) {
      if (fire) {
        if (!(w.reloading || w.cooldown > 0 || m.stanceLock > 0)) {
          if (!w.infinite() && w.ammo <= 0) w.startReload();
          else if (w.canFire() && !m.healing && !this.holdFire && !m.knocked && !m.reviving && C.proneFaces(m)) {
            m.sprinting = false;
            w.onFire();
            this.since = 0;
          }
        }
      } else if (!w.infinite() && w.ammo <= 0 && !w.reloading) w.startReload();
    }
    w.tick(DT);
    m.firedRecently = this.since < FIRE_MOVE_TICKS;
    moveBody(this.mover, this.solids, m, N, DT);
    this.bodyYaw.set(seq, m.bodyYaw);
  }
}

/** A player moving about: the stick, the look, jumps, stances, sprint, ADS, the side arm (and FIRE, if shooting). */
function wanderer(rng, shooting) {
  const of = new Map();                           // each phone's own player
  return (ph, seq) => {
    if (!of.has(ph)) of.set(ph, { dir: 0, push: 1, yaw: rng.range(-Math.PI, Math.PI), stance: 0 });
    const p = of.get(ph);
    if (seq % 30 === 0) {
      p.dir = rng.range(-Math.PI, Math.PI);
      p.push = [0, 0.3, 0.6, 1, 1, 1][rng.int(6)];
    }
    if (seq % 240 === 0) p.stance = [0, 0, 0, 1, 2][rng.int(5)];
    p.yaw += rng.range(-0.05, 0.05);
    let buttons = 0;
    if (rng.next() < 0.02) buttons |= BTN.JUMP;
    if (rng.next() < 0.5) buttons |= BTN.SPRINT;
    if (rng.next() < 0.1) buttons |= BTN.ADS;
    if (shooting && seq % 180 < 90) buttons |= BTN.FIRE;
    const hand = seq % 600 >= 300 ? C.SIDE : C.GUN;
    return { mx: Math.sin(p.dir) * p.push, my: Math.cos(p.dir) * p.push, yaw: p.yaw, pitch: -0.3, buttons, stance: p.stance, hand };
  };
}

/** How near (m, on the floor) the nearest living other in snapshot s is to the feet at (x, z). */
function nearest(s, x, z) {
  let d = Infinity;
  for (const o of s.others) if (!(o.flags & 1024)) d = Math.min(d, Math.hypot(q.posOf16(o.x) - x, q.posOf16(o.z) - z));
  return d;
}

/** The room's own count of its body rules' pushes of each fighter (bodies.js m.pushes), after each tick. */
function countPushes(room) {
  const at = new Map();
  const match = room.match, stepMatch = match.step.bind(match);
  match.step = (n, input) => {
    const r = stepMatch(n, input);
    at.set(n, match.fighters.map((f) => f?.m.pushes ?? 0));
    return r;
  };
  return at;
}

/** Every input tick each phone sends, by seq (one map a phone). */
function recordSent(phones) {
  const sent = phones.map(() => new Map());
  phones.forEach((ph, i) => {
    const input = ph.input.bind(ph);
    ph.input = (seq, ticks, view) => {
      ticks.forEach((t, k) => sent[i].set(seq + k, t));
      input(seq, ticks, view);
    };
  });
  return sent;
}

function tally() {
  return {
    off: [], moved: 0, air: 0, crouched: 0, prone: 0, sprinting: 0, side: 0, shots: 0, wrong: [],
    near: 0, nearExact: 0, pushed: 0, corrected: 0, worstPush: 0, pushedWrong: [], eyeOff: 0, eyes: 0,
  };
}

/**
 * Phone i (ph, predicting with p) steps itself through each pair of its snapshots from index
 * `start` on (a pair after room tick `after` only): how far each prediction lands from the room,
 * into out. A prediction is pushed when the room's body rules or the phone's moved its fighter in
 * the pair's ticks (bodies.js m.pushes: a push apart, a stance's room, the pads or a push out of the
 * map): then it may be corrected (the phone sees the others late), by PUSHED_MOST a tick at most;
 * else it must land exactly, near another fighter too (one is near when within reach at either end:
 * bodies farther apart than NEAR never touch, and in the pair's ticks both may close in at
 * FASTEST). The count of its snapshots.
 */
function judge(ph, i, p, sent, pushesAt, out, start = 1, after = -1) {
  const snaps = ph.all(S.SNAPSHOT);
  for (let k = Math.max(start, 1); k < snaps.length; k++) {
    const a = snaps[k - 1], b = snaps[k];
    if (a.tick <= after) continue;
    // a pair the phone can step through: one phase it may move in, nothing dropped or moved by
    // the room, alive and standing (or not) at both ends, every input in between its own
    if (a.phase !== b.phase || (a.phase !== PHASE.PREP && a.phase !== PHASE.FIGHT)) continue;
    if (a.ackSeq === 0xffffffff || b.ackSeq <= a.ackSeq || (b.queue & 0x60) !== 0 || (b.me.extra & 1) !== 0) continue;
    if (((a.me.flags ^ b.me.flags) & (8 | 16 | 32)) !== 0 || (a.me.flags & 8) === 0) continue;
    let own = true;
    for (let seq = a.ackSeq; seq <= b.ackSeq; seq++) if (!sent.has(seq)) own = false;
    if (!own) continue;
    p.see(a);
    p.from(a.me, a.phase, { ...sent.get(a.ackSeq), seq: a.ackSeq });
    const pushes = p.m.pushes;
    for (let seq = a.ackSeq + 1; seq <= b.ackSeq; seq++) p.step(sent.get(seq), seq);
    p.keep(b.ackSeq);
    const ra = pushesAt.get(a.tick), rb = pushesAt.get(b.tick), slot = ph.welcome.you;
    const pushed = p.m.pushes !== pushes || !ra || !rb || ra[slot] !== rb[slot];
    const pb = p.m.body;
    const got = [pb.x, pb.y, pb.z, pb.vx, pb.vy, pb.vz, p.m.stance, pb.floor ? 1 : 0, p.m.sprinting ? 1 : 0];
    const want = [b.me.x, b.me.y, b.me.z, b.me.vx, b.me.vy, b.me.vz, b.me.stance, b.me.flags & 1, (b.me.flags >> 1) & 1];
    const off = got.some((v, j) => Math.fround(v) !== want[j]) ? Math.max(Math.hypot(got[0] - want[0], got[1] - want[1], got[2] - want[2]), 1e-9) : 0;
    out.off.push(off);
    out.eyeOff = Math.max(out.eyeOff, Math.abs(q.ms16(p.m.eye) - b.me.eye));
    if (b.me.eye % 10 !== 0) out.eyes++;
    const ticks = b.ackSeq - a.ackSeq;
    const reach = NEAR + 2 * ticks * FASTEST * DT + 1 / 32;
    const what = `phone ${i} tick ${b.tick}: ${got.map((v) => +v.toFixed(5))} against ${want.map((v) => +v.toFixed(5))}`;
    const near = Math.min(nearest(a, a.me.x, a.me.z), nearest(b, b.me.x, b.me.z)) < reach;
    if (near) out.near++;
    if (pushed) {
      // corrected where a push was: by a fighter's tick and a light push a tick at most, in place
      // only (its stance is its own)
      out.pushed++;
      if (off > 0) {
        out.corrected++;
        out.worstPush = Math.max(out.worstPush, off / ticks);
        if ((off > PUSHED_MOST * ticks || got[6] !== want[6]) && out.pushedWrong.length < 5) out.pushedWrong.push(what);
      }
    } else {
      if (near && off === 0) out.nearExact++;
      if (off > 0 && out.wrong.length < 5) out.wrong.push(`${what}${near ? ' (another near, no push)' : ''}`);
    }
    if (Math.hypot(b.me.vx, b.me.vz) > 0.5) out.moved++;
    if (!(b.me.flags & 1)) out.air++;
    if (b.me.stance === 1) out.crouched++;
    if (b.me.stance === 2) out.prone++;
    if (b.me.flags & 2) out.sprinting++;
    if (b.me.hand === C.SIDE) out.side++;
    if (b.me.sinceShot < a.me.sinceShot) out.shots++;
  }
  return snaps.length;
}

/** Four phones in a SQUAD room for 60 s (the lobby, the prep behind the barriers, the fight), each predicting itself from every snapshot to the next (judge). */
function predictAll(shooting) {
  const { host, room } = makeRoom({ perTeam: 2, rules: { rounds: 3, zone: false } });
  const pushesAt = countPushes(room);
  const phones = join(room, 4);
  const sent = recordSent(phones);
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  const move = wanderer(new C.Rng(21), shooting);
  const preds = phones.map((p) => new Prediction(p.welcome));
  const done = phones.map(() => 0);
  const out = tally();
  for (let s = 0; s < 60; s++) {
    play(host, room, phones, 60, move);
    phones.forEach((ph, i) => { done[i] = judge(ph, i, preds[i], sent[i], pushesAt, out, done[i]); });
  }
  return out;
}

/**
 * Corrected only where a push was, by PUSHED_MOST a tick at most, never in its stance (some were);
 * near another fighter with no push, exact (many were).
 */
function nearOnlyPushed(r) {
  assert.deepEqual(r.pushedWrong, [], `at most ${PUSHED_MOST} m a tick where a push was, the stance its own`);
  assert.ok(r.pushed > 20 && r.corrected > 5, `${r.pushed} snapshots pushed, ${r.corrected} of them corrected`);
  assert.ok(r.near > 1000 && r.nearExact > 500, `${r.near} snapshots near another fighter, ${r.nearExact} of them with no push and exact`);
  assert.ok(r.worstPush <= PUSHED_MOST, `the worst correction ${r.worstPush} m a tick`);
}

test('a phone that moves predicts itself from YOUR STATE exactly: never corrected (but by a light push near another)', () => {
  const r = predictAll(false);
  assert.deepEqual(r.wrong, []);
  assert.ok(r.eyeOff <= 1 && r.eyes > 100, `its eye within 1 mm of the room's in ${r.eyes} snapshots on its way: ${r.eyeOff} mm`);
  assert.ok(r.off.length > 5000 && r.off.length - r.near > 4000, `${r.off.length} snapshots predicted, ${r.off.length - r.near} with nobody near`);
  assert.ok(r.moved > 3000 && r.air > 1000 && r.crouched > 200 && r.prone > 40 && r.sprinting > 300 && r.side > 1000,
    `moving ${r.moved}, in the air ${r.air}, crouched ${r.crouched}, prone ${r.prone}, sprinting ${r.sprinting}, side arm ${r.side}`);
  nearOnlyPushed(r);
});

test('a phone that shoots as it moves predicts itself exactly too (its own exact timers kept while they agree)', () => {
  const r = predictAll(true);
  assert.deepEqual(r.wrong, []);
  assert.ok(r.eyeOff <= 1 && r.eyes > 100, `its eye within 1 mm of the room's in ${r.eyes} snapshots on its way: ${r.eyeOff} mm`);
  assert.ok(r.off.length > 5000 && r.off.length - r.near > 4000 && r.shots > 300,
    `${r.off.length} snapshots, ${r.off.length - r.near} with nobody near, ${r.shots} with shots`);
  nearOnlyPushed(r);
});

test('the chase: running into one walking ahead, who then runs on (the phone sees it a snapshot late): corrected only where a push was, by PUSHED_MOST a tick at most', () => {
  const { host, room } = makeRoom({ perTeam: 1, rules: { zone: false } });
  const pushesAt = countPushes(room);
  const phones = join(room, 2);
  const sent = recordSent(phones);
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  const EAST = -Math.PI / 2;                      // facing +x, along a clear stretch of CARGO's floor
  let stage = 'wait';
  const move = (ph) => {
    const a = ph.welcome.you === 0;
    if (stage === 'wait') return { yaw: EAST, pitch: -0.3, hand: C.GUN };
    if (stage === 'bump') return { my: a ? 1 : 0.15, yaw: EAST, pitch: -0.3, hand: C.GUN };
    return { my: 1, yaw: EAST, pitch: -0.3, buttons: BTN.SPRINT, hand: C.GUN };
  };
  for (let s = 0; s < 60 && room.match.phase !== PHASE.FIGHT; s++) play(host, room, phones, 60, move);
  assert.equal(room.match.phase, PHASE.FIGHT);
  const [fa, fb] = room.match.fighters;
  for (const [f, x] of [[fa, -20], [fb, -19.26]]) {
    f.m.body.place(x, 0, -12);
    f.m.body.vx = 0; f.m.body.vy = 0; f.m.body.vz = 0;
  }
  const from = room.tick;
  stage = 'bump';                                 // A runs into B, who walks ahead: A keeps bumping into it
  play(host, room, phones, 90, move);
  const gap = fb.m.body.x - fa.m.body.x;
  stage = 'run';                                  // B sprints off, A after it
  play(host, room, phones, 45, move);
  assert.ok(gap < 0.8 && fb.m.body.x - fa.m.body.x > gap, `A on B's heels (${gap.toFixed(3)} m), then B ran off (${(fb.m.body.x - fa.m.body.x).toFixed(3)} m)`);
  const out = tally();
  judge(phones[0], 0, new Prediction(phones[0].welcome), sent[0], pushesAt, out, 1, from + 6);
  assert.deepEqual(out.wrong, []);
  assert.deepEqual(out.pushedWrong, [], `at most ${PUSHED_MOST} m a tick where a push was`);
  assert.ok(out.off.length > 40 && out.pushed > 10, `${out.off.length} snapshots predicted, ${out.pushed} of them pushed`);
});
