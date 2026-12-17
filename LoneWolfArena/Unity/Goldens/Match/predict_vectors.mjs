// sp-net lane, tests only: LoneWolfArena/Unity/Goldens/Match/predict_vectors.mjs. THE OWN FIGHTER'S PREDICTION's
// golden (design/MATCH_SERVER.txt PREDICTION AND RECONCILIATION): what the room did with a phone's inputs, and what the
// room's own movement code says a phone predicts from each YOUR STATE, made by the match server's own code, read only
// and imported by relative path (as local_match.mjs does): an in-process room (server/match/test/room_harness.mjs: the
// room's own MatchRoom on a fake host, phones that send INPUTs as an honest phone does), and the prediction of
// test/predict.test.mjs (its Prediction: motion.js, bodies.js and combat.js stepped from YOUR STATE through the phone's
// own inputs), here twice:
//   - with the body rules (bodies.js fitStance and moveBody, the others where the last snapshot showed them), as that
//     test proves the room is predicted: it lands where the next snapshot says unless a push moved the fighter; and
//   - without them ("plain"): motion.js's step alone (no stance fit, no pads, no pushes; the lying body turns toward
//     the aim unblocked), which is what the Unity client's MatchPrediction steps (FighterMotion is motion.js's step;
//     the body rules come with the Unity port of bodies.js).
// Three DUEL rooms of 30 s (the lobby, the prep behind the barriers, the fight), phone 0 recorded in each: "move" (the
// stick, the look, jumps, crouch, prone, sprint, ADS, the side arm), "shoot" (the same, FIRE held half of every 3 s)
// and "corner" (the stick forward into the spawn room's corner, the look swaying, a jump every 100 ticks and a crouch
// in every 150: where FighterMotion and motion.js part, MatchPredictionGoldenTests). The other phone stands still in
// "corner". Tests/Net.Protocol/Match/MatchPredictionGoldenTests.cs steps every pair of snapshots a phone can predict
// through (predict.test.mjs judge's rules) and holds the Unity step to "plain" within 1 mm and 1 cm/s, and so to the
// room wherever the body rules did not touch the fighter.
//
//   node LoneWolfArena/Unity/Goldens/Match/predict_vectors.mjs > LoneWolfArena/Unity/Goldens/Match/predict_vectors.json
//
// THE FILE. weapons[]: the room's numbers of each weapon index (gen/weapons.js: combat.js moveMult, fire_move, equip,
// interval, reload, mag, melee 1/0), which it steps by. runs[]: {name, welcome: {you, map, speed, jump}, first_seq, ticks,
// snapshots, pairs}:
//   ticks       every input tick phone 0 sent, seq first_seq + i: [mx, my, yaw, pitch, buttons, hand, stance] (wire)
//   snapshots   every SNAPSHOT it read from the first of the prep on: [tick, phase, ack_seq, queue, then YOUR STATE's
//               wire fields in ME_FIELDS's order]
//   pairs       each pair of snapshots (k - 1, k) it can step through: [k, pushed, touched], and when "plain"'s fighter
//               at the end of snapshot k's ack_seq is not exactly (to the float) where snapshot k's YOUR STATE has it,
//               that fighter after them: x, y, z, vx, vy, vz, stance, floor, sprint; pushed 1: the room's body rules or
//               the phone's (with them) moved the fighter in the pair's ticks (bodies.js counts each push); touched 1:
//               "plain"'s move_and_slide ended a tick of them on a wall or under a ceiling (where two ports of Godot's
//               single-precision touch test may tip a touch differently: the design's MOVEMENT)
// No randomness but the room's own (its seed) and the inputs' (a seeded generator): the same file every run.
import { C as CT, S, BTN, PHASE, q } from '../../../server/match/src/core/codec.js';
import { World } from '../../../server/match/src/core/world.js';
import { Mover, MoveState, setStance, setSprint, doJump, stepMove, DT } from '../../../server/match/src/core/motion.js';
import { PRONE_TURN_RATE, initBody, fitStance, moveBody, wrapAngle } from '../../../server/match/src/core/bodies.js';
import * as C from '../../../server/match/src/core/combat.js';
import { WEAPONS } from '../../../server/match/src/core/gen/weapons.js';
import MAP from '../../../server/match/src/core/gen/map_cargo.js';
import { makeRoom, join, play } from '../../../server/match/test/room_harness.mjs';

const N = C.N;
const PRONE = 2;
const FIRE_MOVE_TICKS = Math.round(C.FIRE_MOVE_S / DT);   // the shot's tick and the 11 after
const RUN_S = 30;

/** YOUR STATE's wire fields the prediction reads, in the file's order. */
export const ME_FIELDS = ['x', 'y', 'z', 'vx', 'vy', 'vz', 'fnx', 'fny', 'fnz', 'stance', 'flags', 'stanceLock',
  'sinceShot', 'hand', 'gun', 'gunMag', 'gunReserve', 'sideMag', 'sideReserve', 'cooldown', 'reload', 'heal',
  'revive', 'partner', 'extra'];

/**
 * test/predict.test.mjs's Prediction (its from, hold, keep and step as they stand), with the body rules switched by
 * `bodies`. Without them: no stance fit (a lying body lies along the aim), the step is motion.js stepMove alone, and
 * the lying body turns toward the aim at PRONE_TURN_RATE unblocked (bodies.js turnProne's first try).
 */
class Prediction {
  constructor(welcome, bodies) {
    this.bodies = bodies;
    this.world = new World(MAP, 8);
    this.mover = new Mover(this.world);
    this.m = initBody(new MoveState(), welcome.you);
    this.m.ruleSpeed = welcome.speed / 100;
    this.m.ruleJump = Math.sqrt(welcome.jump / 100);
    this.w = new C.WeaponState();
    this.solids = [this.m];
    this.seen = [];
    this.mover.fit = bodies
      ? (m, s, force) => fitStance(this.world, this.solids, m, s, N.radii[s], N.heights[s], force)
      : (m) => { m.bodyYaw = wrapAngle(m.stance === PRONE ? (m.bodyYaw ?? m.yaw) : m.yaw); return true; };
    this.bodyYaw = new Map();
    this.touches = 0;           // ticks whose move_and_slide ended on a wall or under a ceiling
  }

  see(snap) {
    this.solids.length = 1;
    if (!this.bodies) return;
    let k = 0;
    for (const o of snap.others) {
      if (o.flags & 1024) continue;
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
    const own = this.kept && this.kept.seq === want.seq && this.kept.hand === me.hand ? this.kept : null;
    m.stanceLock = own && q.ms16(own.stanceLock) === me.stanceLock ? own.stanceLock : me.stanceLock / 1000;
    this.gun = me.gun;
    this.hold(me.hand);
    const w = this.w;
    w.set(this.id);
    w.ammo = me.hand === C.GUN ? me.gunMag : me.sideMag;
    w.cooldown = own && q.ms16(own.cooldown) === me.cooldown ? own.cooldown : me.cooldown / 1000;
    w.reloading = me.reload > 0;
    w.reloadLeft = own && own.reloading && q.ms16(own.reloadLeft) === me.reload ? own.reloadLeft : me.reload / 1000;
    m.healing = me.heal > 0;
    m.reviving = me.revive > 0 && me.partner !== 255;
    m.firing = false;
    this.since = Math.round(me.sinceShot * 60 / 1000);
    this.world.setBarriers(phase !== PHASE.FIGHT);
    this.wantStance = want.stance;
    this.wantHand = want.hand;
    m.yaw = q.yawOf16(want.yaw);
    m.bodyYaw = this.bodyYaw.get(want.seq) ?? m.yaw;
  }

  hold(hand) {
    this.hand = hand;
    this.id = hand === C.GUN ? this.gun : hand === C.FISTS ? C.FISTS_ID : C.SIDEARM_ID;
    this.def = WEAPONS[this.id];
    this.m.moveMult = C.moveMult(this.def);
    this.m.fireMove = this.def.fire_move;
  }

  keep(seq) {
    const w = this.w;
    this.kept = { seq, hand: this.hand, stanceLock: this.m.stanceLock, cooldown: w.cooldown, reloading: w.reloading, reloadLeft: w.reloadLeft };
  }

  step(t, seq) {
    const m = this.m, w = this.w;
    m.nudge = 0;
    m.yaw = q.yawOf16(t.yaw);
    let fire = false;
    if (!this.frozen) {
      m.moveX = t.mx / 127; m.moveY = t.my / 127;
      if (t.hand !== this.wantHand) {
        this.wantHand = t.hand;
        const draw = t.hand <= 2 && (!this.awaitingPick || t.hand === C.FISTS) && (t.hand === C.FISTS || this.gun !== 255);
        if (t.hand !== this.hand && draw && m.alive && !m.knocked) {
          this.hold(t.hand);
          w.set(this.id);
          w.ammo = Math.max(w.ammo, 1);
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
    if (this.bodies) moveBody(this.mover, this.solids, m, N, DT);
    else {
      turnFree(m, DT);
      stepMove(this.mover, m, N);
    }
    if (m.body.wall || m.body.ceiling) this.touches++;
    this.bodyYaw.set(seq, m.bodyYaw);
  }

  /** Where it is now: x, y, z, vx, vy, vz, stance, floor, sprint (the file's pairs). */
  get result() {
    const b = this.m.body;
    return [b.x, b.y, b.z, b.vx, b.vy, b.vz, this.m.stance, b.floor ? 1 : 0, this.m.sprinting ? 1 : 0];
  }
}

/** bodies.js turnProne with nothing in the way: toward the aim at PRONE_TURN_RATE. */
function turnFree(m, dt) {
  if (m.stance !== PRONE) return;
  const from = m.bodyYaw ?? m.yaw;
  const diff = wrapAngle(m.yaw - from);
  if (Math.abs(diff) < 0.001) return;
  const max = PRONE_TURN_RATE * dt;
  m.bodyYaw = wrapAngle(from + (diff < -max ? -max : diff > max ? max : diff));
}

/** A seeded generator of numbers in [0, 1) (mulberry32): the inputs' only randomness. */
function rng(seed) {
  let a = seed >>> 0;
  const next = () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  return { next, range: (lo, hi) => lo + (hi - lo) * next(), int: (n) => Math.floor(next() * n) };
}

/** predict.test.mjs's wanderer: the stick, the look, jumps, stances, sprint, ADS, the side arm (and FIRE, if shooting). */
function wanderer(r, shooting) {
  const of = new Map();
  return (ph, seq) => {
    if (!of.has(ph)) of.set(ph, { dir: 0, push: 1, yaw: r.range(-Math.PI, Math.PI), stance: 0 });
    const p = of.get(ph);
    if (seq % 30 === 0) {
      p.dir = r.range(-Math.PI, Math.PI);
      p.push = [0, 0.3, 0.6, 1, 1, 1][r.int(6)];
    }
    if (seq % 240 === 0) p.stance = [0, 0, 0, 1, 2][r.int(5)];
    p.yaw += r.range(-0.05, 0.05);
    let buttons = 0;
    if (r.next() < 0.02) buttons |= BTN.JUMP;
    if (r.next() < 0.5) buttons |= BTN.SPRINT;
    if (r.next() < 0.1) buttons |= BTN.ADS;
    if (shooting && seq % 180 < 90) buttons |= BTN.FIRE;
    const hand = seq % 600 >= 300 ? C.SIDE : C.GUN;
    return { mx: Math.sin(p.dir) * p.push, my: Math.cos(p.dir) * p.push, yaw: p.yaw, pitch: -0.3, buttons, stance: p.stance, hand };
  };
}

/** "corner": phone 0 runs into the spawn room's corner, the look swaying, jumping and crouching there; phone 1 stands. */
function cornered() {
  let first = null;
  return (ph, seq) => {
    first ??= ph;
    if (ph !== first) return { mx: 0, my: 0, yaw: 0, pitch: 0, buttons: 0, stance: 0, hand: C.GUN };
    const buttons = seq % 100 === 50 ? BTN.JUMP : 0;
    return { mx: 0, my: 1, yaw: 0.8 * Math.sin(seq / 90), pitch: 0, buttons, stance: seq % 150 > 110 ? 1 : 0, hand: C.GUN };
  };
}

/** The room's count of its body rules' pushes of each fighter after each tick (bodies.js m.pushes). */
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

/** One DUEL room of RUN_S seconds; phone 0's inputs, snapshots and predictable pairs. */
function run(name, seed, shooting) {
  const { host, room } = makeRoom({ perTeam: 1, rules: { rounds: 3, zone: false } });
  const pushesAt = countPushes(room);
  const phones = join(room, 2);
  const ph = phones[0];
  const sent = new Map();
  const input = ph.input.bind(ph);
  ph.input = (seq, ticks, view) => {
    ticks.forEach((t, k) => sent.set(seq + k, t));
    input(seq, ticks, view);
  };
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  play(host, room, phones, RUN_S * 60, name === 'corner' ? cornered() : wanderer(rng(seed), shooting));

  const all = ph.all(S.SNAPSHOT);
  const start = all.findIndex((s) => s.phase === PHASE.PREP);
  const snaps = all.slice(start);
  const firstSeq = Math.min(...sent.keys());
  const lastSeq = Math.max(...sent.keys());
  const ticks = [];
  for (let seq = firstSeq; seq <= lastSeq; seq++) {
    const t = sent.get(seq);
    ticks.push(t ? [t.mx, t.my, t.yaw, t.pitch, t.buttons, t.hand, t.stance] : null);
  }
  const withBodies = new Prediction(ph.welcome, true);
  const plain = new Prediction(ph.welcome, false);
  const pairs = [];
  let exact = 0, pushedN = 0;
  for (let k = 1; k < snaps.length; k++) {
    const a = snaps[k - 1], b = snaps[k];
    // predict.test.mjs judge: one phase it may move in, nothing dropped or moved by the room, alive at both ends with
    // the same alive, knocked and frozen, every input in between its own
    if (a.phase !== b.phase || (a.phase !== PHASE.PREP && a.phase !== PHASE.FIGHT)) continue;
    if (a.ackSeq === 0xffffffff || b.ackSeq <= a.ackSeq || (b.queue & 0x60) !== 0 || (b.me.extra & 1) !== 0) continue;
    if (((a.me.flags ^ b.me.flags) & (8 | 16 | 32)) !== 0 || (a.me.flags & 8) === 0) continue;
    let own = true;
    for (let seq = a.ackSeq; seq <= b.ackSeq; seq++) if (!sent.has(seq)) own = false;
    if (!own) continue;
    const want = { ...sent.get(a.ackSeq), seq: a.ackSeq };
    const before = withBodies.m.pushes, touchesBefore = plain.touches;
    for (const p of [withBodies, plain]) {
      p.see(a);
      p.from(a.me, a.phase, want);
      for (let seq = a.ackSeq + 1; seq <= b.ackSeq; seq++) p.step(sent.get(seq), seq);
      p.keep(b.ackSeq);
    }
    const ra = pushesAt.get(a.tick), rb = pushesAt.get(b.tick), slot = ph.welcome.you;
    const pushed = withBodies.m.pushes !== before || !ra || !rb || ra[slot] !== rb[slot];
    const got = plain.result;
    const room = [b.me.x, b.me.y, b.me.z, b.me.vx, b.me.vy, b.me.vz, b.me.stance, b.me.flags & 1, (b.me.flags >> 1) & 1];
    const same = got.every((v, j) => Math.fround(v) === room[j]);
    if (same) exact++;
    if (pushed) pushedN++;
    const touched = plain.touches !== touchesBefore ? 1 : 0;
    pairs.push(same ? [k, pushed ? 1 : 0, touched] : [k, pushed ? 1 : 0, touched, ...got]);
  }
  process.stderr.write(`${name}: ${snaps.length} snapshots, ${ticks.length} ticks, ${pairs.length} pairs (${exact} plain exactly the room, ${pushedN} pushed)\n`);
  return {
    name,
    welcome: { you: ph.welcome.you, map: ph.welcome.map, speed: ph.welcome.speed, jump: ph.welcome.jump },
    first_seq: firstSeq,
    ticks,
    snapshots: snaps.map((s) => [s.tick, s.phase, s.ackSeq, s.queue, ...ME_FIELDS.map((f) => s.me[f])]),
    pairs,
  };
}

const out = {
  what: 'the own fighter\'s prediction from YOUR STATE through the phone\'s own inputs (design PREDICTION AND RECONCILIATION)',
  made: 'node LoneWolfArena/Unity/Goldens/Match/predict_vectors.mjs (server/match: test/room_harness.mjs, src/core/motion.js, bodies.js, combat.js)',
  me_fields: ME_FIELDS,
  pair_fields: ['k', 'pushed', 'touched', 'x', 'y', 'z', 'vx', 'vy', 'vz', 'stance', 'floor', 'sprint'],
  weapon_fields: ['move_mult', 'fire_move', 'equip', 'interval', 'reload', 'mag', 'melee'],
  weapons: WEAPONS.map((d) => [C.moveMult(d), d.fire_move, d.equip, d.interval, d.reload, d.mag, d.melee ? 1 : 0]),
  runs: [run('move', 21, false), run('shoot', 22, true), run('corner', 23, false)],
};
process.stdout.write(JSON.stringify(out) + '\n');
