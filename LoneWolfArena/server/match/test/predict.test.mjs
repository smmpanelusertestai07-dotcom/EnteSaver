// The phone's prediction (design PREDICTION AND RECONCILIATION) from the phone's side: on each
// snapshot it puts its fighter where YOUR STATE says and steps again every input it sent after
// ack_seq. Here phones do that with the room's own movement and weapon code and nothing but what
// the protocol gives them (WELCOME, the snapshots, their own inputs, the map), and land where the
// next snapshot says the room put them: walking, running, sprinting, crouching, prone, jumps, ADS
// and the side arm, shooting, into crates, ramps and the barriers: exactly, every time (YOUR STATE
// carries all of the room's movement state: an honest phone is never corrected). The weapon's
// timers and the stance lock come in whole ms: the phone keeps its own exact ones while they agree
// with YOUR STATE's (to the ms), as a phone should.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { C as CT, S, BTN, PHASE, q } from '../src/core/codec.js';
import { World } from '../src/core/world.js';
import { Mover, MoveState, stepMove, setStance, setSprint, doJump, DT } from '../src/core/motion.js';
import * as C from '../src/core/combat.js';
import { WEAPONS } from '../src/core/gen/weapons.js';
import MAP from '../src/core/gen/map_cargo.js';
import { makeRoom, join, play } from './room_harness.mjs';

const N = C.N;
const FIRE_MOVE_TICKS = Math.round(C.FIRE_MOVE_S / DT);  // the shot's tick and the 11 after

/** What a phone keeps to predict its own fighter: the map, its movement, its weapon in hand. */
class Prediction {
  constructor(welcome) {
    this.world = new World(MAP, 8);
    this.mover = new Mover(this.world);
    this.m = new MoveState();
    this.m.ruleSpeed = welcome.speed / 100;
    this.m.ruleJump = Math.sqrt(welcome.jump / 100);
    this.w = new C.WeaponState();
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
    this.kept = { seq, hand: this.hand, stanceLock: this.m.stanceLock, cooldown: w.cooldown, reloading: w.reloading, reloadLeft: w.reloadLeft };
  }

  /** One input tick as the room steps it (MOVEMENT 1 to 3; a shot as combat.js tryFire gates it). */
  step(t) {
    const m = this.m, w = this.w;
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
    this.since++;
    if (m.alive && !this.frozen) {
      if (fire) {
        if (!(w.reloading || w.cooldown > 0 || m.stanceLock > 0)) {
          if (!w.infinite() && w.ammo <= 0) w.startReload();
          else if (w.canFire() && !m.healing && !this.holdFire && !m.knocked && !m.reviving) {
            m.sprinting = false;
            w.onFire();
            this.since = 0;
          }
        }
      } else if (!w.infinite() && w.ammo <= 0 && !w.reloading) w.startReload();
    }
    w.tick(DT);
    m.firedRecently = this.since < FIRE_MOVE_TICKS;
    stepMove(this.mover, m, N);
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

/**
 * Four phones in a SQUAD room for 60 s (the lobby, the prep behind the barriers, the fight), each
 * predicting itself from every snapshot to the next: how far each prediction lands from the room.
 */
function predictAll(shooting) {
  const { host, room } = makeRoom({ perTeam: 2, rules: { rounds: 3, zone: false } });
  const phones = join(room, 4);
  const sent = phones.map(() => new Map());       // every input tick a phone sent, by seq
  phones.forEach((ph, i) => {
    const input = ph.input.bind(ph);
    ph.input = (seq, ticks, view) => {
      ticks.forEach((t, k) => sent[i].set(seq + k, t));
      input(seq, ticks, view);
    };
  });
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  const move = wanderer(new C.Rng(21), shooting);
  const preds = phones.map((p) => new Prediction(p.welcome));
  const done = phones.map(() => 0);
  const out = { off: [], moved: 0, air: 0, crouched: 0, prone: 0, sprinting: 0, side: 0, shots: 0, wrong: [] };
  for (let s = 0; s < 60; s++) {
    play(host, room, phones, 60, move);
    phones.forEach((ph, i) => {
      const snaps = ph.all(S.SNAPSHOT);
      for (let k = Math.max(done[i], 1); k < snaps.length; k++) {
        const a = snaps[k - 1], b = snaps[k];
        // a pair the phone can step through: one phase it may move in, nothing dropped or moved by
        // the room, alive and standing (or not) at both ends, every input in between its own
        if (a.phase !== b.phase || (a.phase !== PHASE.PREP && a.phase !== PHASE.FIGHT)) continue;
        if (a.ackSeq === 0xffffffff || b.ackSeq <= a.ackSeq || (b.queue & 0x60) !== 0 || (b.me.extra & 1) !== 0) continue;
        if (((a.me.flags ^ b.me.flags) & (8 | 16 | 32)) !== 0 || (a.me.flags & 8) === 0) continue;
        let own = true;
        for (let seq = a.ackSeq; seq <= b.ackSeq; seq++) if (!sent[i].has(seq)) own = false;
        if (!own) continue;
        const p = preds[i];
        p.from(a.me, a.phase, { ...sent[i].get(a.ackSeq), seq: a.ackSeq });
        for (let seq = a.ackSeq + 1; seq <= b.ackSeq; seq++) p.step(sent[i].get(seq));
        p.keep(b.ackSeq);
        const pb = p.m.body;
        const got = [pb.x, pb.y, pb.z, pb.vx, pb.vy, pb.vz, p.m.stance, pb.floor ? 1 : 0, p.m.sprinting ? 1 : 0];
        const want = [b.me.x, b.me.y, b.me.z, b.me.vx, b.me.vy, b.me.vz, b.me.stance, b.me.flags & 1, (b.me.flags >> 1) & 1];
        const off = got.some((v, j) => Math.fround(v) !== want[j]) ? Math.max(Math.hypot(got[0] - want[0], got[1] - want[1], got[2] - want[2]), 1e-9) : 0;
        out.off.push(off);
        if (off > 0 && out.wrong.length < 5) out.wrong.push(`phone ${i} tick ${b.tick}: ${got.map((v) => +v.toFixed(5))} against ${want.map((v) => +v.toFixed(5))}`);
        if (Math.hypot(b.me.vx, b.me.vz) > 0.5) out.moved++;
        if (!(b.me.flags & 1)) out.air++;
        if (b.me.stance === 1) out.crouched++;
        if (b.me.stance === 2) out.prone++;
        if (b.me.flags & 2) out.sprinting++;
        if (b.me.hand === C.SIDE) out.side++;
        if (b.me.sinceShot < a.me.sinceShot) out.shots++;
      }
      done[i] = snaps.length;
    });
  }
  return out;
}

test('a phone that moves predicts itself from YOUR STATE exactly: never corrected', () => {
  const r = predictAll(false);
  assert.deepEqual(r.wrong, []);
  assert.ok(r.off.length > 5000, `${r.off.length} snapshots predicted`);
  assert.ok(r.moved > 3000 && r.air > 1000 && r.crouched > 200 && r.prone > 40 && r.sprinting > 300 && r.side > 1000,
    `moving ${r.moved}, in the air ${r.air}, crouched ${r.crouched}, prone ${r.prone}, sprinting ${r.sprinting}, side arm ${r.side}`);
});

test('a phone that shoots as it moves predicts itself exactly too (its own exact timers kept while they agree)', () => {
  const r = predictAll(true);
  assert.deepEqual(r.wrong, []);
  assert.ok(r.off.length > 5000 && r.shots > 300, `${r.off.length} snapshots, ${r.shots} with shots`);
});
