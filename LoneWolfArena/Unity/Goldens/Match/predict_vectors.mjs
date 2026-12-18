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
// Four DUEL rooms (the lobby, the prep behind the barriers, the fight), phone 0 recorded in each: "move" (the stick,
// the look, jumps, crouch, prone, sprint, ADS, the side arm), "shoot" (the same, FIRE held half of every 3 s), "corner"
// (the stick forward into the spawn room's corner, the look swaying, a jump every 100 ticks and a crouch in every 150:
// where FighterMotion and motion.js part, MatchPredictionGoldenTests) and "kit" (a room of the sniper alone, its fight
// scripted for the weapon's timers: two shots, the side arm drawn between and the sniper drawn back on its own
// cooldown, RELOAD, a med kit (HEAL) stopping that reload, FIRE stopping the med kit, the magazine emptied, a med kit
// with it empty: no reload until it ends; phone 0's health set 60 under the room's as the fight starts, as a hit
// would, for a med kit to start). The other phone stands still in "corner" and "kit".
// The prediction's weapons are the room's (combat.js WeaponState, one for each of the kit's three: the one in hand
// ticks, the two put away keep their cooldowns, as rules.js _fighterStep and combat.js switchWeapon, startReload and
// useMedkit have them); a med kit's end, which the room alone times, it leaves to YOUR STATE, as the phone does. Tests/Net.Protocol/Match/MatchPredictionGoldenTests.cs steps every pair of snapshots a phone can predict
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
//   pairs       each pair of snapshots (k - 1, k) it can step through: [k, pushed, touched, timed], and when "plain"'s
//               fighter at the end of snapshot k's ack_seq is not exactly (to the float) where snapshot k's YOUR STATE
//               has it, that fighter after them: x, y, z, vx, vy, vz, stance, floor, sprint; timed 1: "plain"'s weapon
//               in hand there is YOUR STATE's (the kit index, the cooldown and the reload to the ms, the magazine) and so
//               is its med kit (going on or not); pushed 1: the room's body rules or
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
  'revive', 'partner', 'extra', 'hp', 'medkits'];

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
    this.hpMax = welcome.hp;
    this.ws = [];                               // the kit's weapons by kit index (C.GUN, C.FISTS, C.SIDE)
    for (const k of [C.GUN, C.FISTS, C.SIDE]) this.ws[k] = new C.WeaponState();
    this.cools = new Map();                     // seq -> the kit's cooldowns after it (the two put away keep theirs)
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
    // the kit as YOUR STATE has it (the gun's and the side arm's magazines and reserves); the two put away with the
    // cooldowns this step left them after the ack's tick (none at a new round's place: resetForRound's setLoadout)
    const cools = (me.extra & 1) === 0 ? this.cools.get(want.seq) : undefined;
    for (const k of [C.GUN, C.FISTS, C.SIDE]) {
      const w = this.ws[k];
      w.set(this.idOf(k));
      w.cooldown = cools ? cools[k] : 0;
    }
    this.ws[C.GUN].ammo = me.gunMag;
    this.ws[C.GUN].reserve = me.gunReserve;
    this.ws[C.SIDE].ammo = me.sideMag;
    this.ws[C.SIDE].reserve = me.sideReserve;
    this.hold(me.hand);
    const w = this.ws[me.hand];                  // the weapon in hand, its timers from YOUR STATE
    w.cooldown = own && q.ms16(own.cooldown) === me.cooldown ? own.cooldown : me.cooldown / 1000;
    w.reloading = me.reload > 0;
    w.reloadLeft = own && own.reloading && q.ms16(own.reloadLeft) === me.reload ? own.reloadLeft : me.reload / 1000;
    m.healing = me.heal > 0;
    m.reviving = me.revive > 0 && me.partner !== 255;
    m.firing = false;
    this.wasFiring = (want.buttons & BTN.FIRE) !== 0;
    this.hp = me.hp / 10;
    this.medkits = me.medkits;
    this.since = Math.round(me.sinceShot * 60 / 1000);
    this.world.setBarriers(phase !== PHASE.FIGHT);
    this.wantStance = want.stance;
    this.wantHand = want.hand;
    m.yaw = q.yawOf16(want.yaw);
    m.bodyYaw = this.bodyYaw.get(want.seq) ?? m.yaw;
  }

  /** The weapon index of kit index k (the gun's: none yet, the fists). */
  idOf(k) {
    return k === C.GUN ? (this.gun === C.NO_WEAPON ? C.FISTS_ID : this.gun) : k === C.FISTS ? C.FISTS_ID : C.SIDEARM_ID;
  }

  hold(hand) {
    this.hand = hand;
    this.id = this.idOf(hand);
    this.def = WEAPONS[this.id];
    this.m.moveMult = C.moveMult(this.def);
    this.m.fireMove = this.def.fire_move;
  }

  keep(seq) {
    const w = this.ws[this.hand];
    this.kept = { seq, hand: this.hand, stanceLock: this.m.stanceLock, cooldown: w.cooldown, reloading: w.reloading, reloadLeft: w.reloadLeft };
  }

  step(t, seq) {
    const m = this.m;
    m.nudge = 0;
    m.yaw = q.yawOf16(t.yaw);
    let fire = false;
    if (!this.frozen) {
      // rules.js _input
      m.moveX = t.mx / 127; m.moveY = t.my / 127;
      fire = (t.buttons & BTN.FIRE) !== 0 && !m.knocked;
      if (m.knocked) {
        m.ads = false;
        m.sprinting = false;
        m.firing = false;
        this.wasFiring = false;
      } else {
        if (t.hand !== this.wantHand) {
          this.wantHand = t.hand;
          this.switchWeapon(t.hand);
        }
        if (t.stance !== this.wantStance) {
          this.wantStance = t.stance;
          setStance(this.mover, m, N, t.stance);
        }
        if (fire && !this.wasFiring) m.healing = false;   // FIRE pressed: the med kit stops (cancelHeal)
        m.firing = fire;
        this.wasFiring = fire;
        m.ads = (t.buttons & BTN.ADS) !== 0 && !m.healing && !m.reviving && !this.def.melee;
        setSprint(m, (t.buttons & BTN.SPRINT) !== 0 && !fire);
        if (t.buttons & BTN.JUMP) doJump(m);
        if (t.buttons & BTN.RELOAD) this.startReload();
        if (t.buttons & BTN.HEAL) this.useMedkit();
      }
    } else {
      m.moveX = 0; m.moveY = 0;
      m.firing = false;
      this.wasFiring = false;
    }
    m.stanceLock = Math.max(m.stanceLock - DT, 0);
    this.since++;
    const w = this.ws[this.hand];
    if (m.alive && !this.frozen) {
      if (fire) {                                 // combat.js tryFire's gates
        if (!(w.reloading || w.cooldown > 0 || m.stanceLock > 0)) {
          if (!w.infinite() && w.ammo <= 0) this.startReload();
          else if (w.canFire() && !m.healing && !this.holdFire && !m.knocked && !m.reviving && C.proneFaces(m)) {
            m.sprinting = false;
            w.onFire();
            this.since = 0;
          }
        }
      } else if (!w.infinite() && w.ammo <= 0 && !w.reloading) this.startReload();
    }
    w.tick(DT);                                   // (the weapon in hand only)
    m.firedRecently = this.since < FIRE_MOVE_TICKS;
    if (this.bodies) moveBody(this.mover, this.solids, m, N, DT);
    else {
      turnFree(m, DT);
      stepMove(this.mover, m, N);
    }
    if (m.body.wall || m.body.ceiling) this.touches++;
    this.bodyYaw.set(seq, m.bodyYaw);
    this.cools.set(seq, this.ws.map((x) => x.cooldown));
  }

  /** combat.js switchWeapon (canDraw): the reload of the one put away stops; the one drawn waits for its equip time. */
  switchWeapon(index) {
    const m = this.m;
    const draw = index <= 2 && (!this.awaitingPick || index === C.FISTS) && (index === C.FISTS || this.gun !== C.NO_WEAPON);
    if (index === this.hand || !draw || !m.alive || m.knocked) return;
    this.ws[this.hand].cancelReload();
    this.hold(index);
    const w = this.ws[index];
    w.cooldown = Math.max(w.cooldown, w.def.equip);
    m.ads = false;
  }

  /** combat.js startReload: never while a med kit goes on, down or dead. */
  startReload() {
    const m = this.m;
    if (m.healing || !m.alive || m.knocked) return;
    this.ws[this.hand].startReload();
  }

  /** combat.js useMedkit: a med kit starts (the sprint, the sight and the reload stop), or the one going on stops. */
  useMedkit() {
    const m = this.m;
    if (m.healing) {
      m.healing = false;
      return;
    }
    if (this.medkits <= 0 || this.hp >= this.hpMax || !m.alive || m.knocked || m.reviving) return;
    m.healing = true;
    m.sprinting = false;
    m.ads = false;
    this.ws[this.hand].cancelReload();
  }

  /** The weapon in hand and the med kit as YOUR STATE `me` has them (the file's "timed"). */
  timed(me) {
    const w = this.ws[this.hand];
    const mag = this.hand === C.GUN ? me.gunMag : this.hand === C.SIDE ? me.sideMag : w.ammo;
    return this.hand === me.hand && q.ms16(w.cooldown) === me.cooldown && (w.reloading ? q.ms16(w.reloadLeft) : 0) === me.reload
      && w.ammo === mag && this.m.healing === (me.heal > 0);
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

/**
 * "kit": phone 0 in a room of the sniper alone (its interval 1.35 s over its equip 0.6 s), its fight scripted by the
 * fight's input tick (ft, from the first it sent in the fight): FIRE held to ft 84 (a shot at once, one at 1.35 s),
 * the side arm from 84 to 104 (the sniper put away on its cooldown) and the sniper again, FIRE held from 104 to 200
 * (its next shot on that cooldown, not on its equip), RELOAD at 220, HEAL at 260 (the reload stops), FIRE from 330 to
 * 600 (the med kit stops, the magazine emptied, its reload begun), HEAL at 610 (the reload stops, and none begins while
 * the med kit goes on, the magazine empty); the stick wandering with SPRINT held, the look high above the other (no
 * shot hits). Its health 60 under the room's as the fight starts, as a hit would leave it. Phone 1 stands still.
 */
function kitScript(room, r) {
  let first = null, fightAt = -1, dir = 0;
  return (ph, seq) => {
    first ??= ph;
    if (ph !== first) return { mx: 0, my: 0, yaw: 0, pitch: 0, buttons: 0, stance: 0, hand: C.GUN };
    const match = room.match;
    if (fightAt < 0 && match.phase === PHASE.FIGHT) {
      fightAt = seq;
      const f = match.fighters[ph.welcome.you];
      f.hp = f.hpMax - 60;
    }
    if (seq % 45 === 0) dir = r.range(-Math.PI, Math.PI);
    const ft = fightAt < 0 ? -1 : seq - fightAt;
    const held = (a, b) => ft >= a && ft < b;
    let buttons = BTN.SPRINT;
    if (held(0, 84) || held(104, 200) || held(330, 600)) buttons |= BTN.FIRE;
    if (ft === 220) buttons |= BTN.RELOAD;
    if (ft === 260 || ft === 610) buttons |= BTN.HEAL;
    const hand = held(84, 104) ? C.SIDE : C.GUN;
    return { mx: Math.sin(dir), my: Math.cos(dir), yaw: 0.6 * Math.sin(seq / 150), pitch: 1.0, buttons, stance: 0, hand };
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
function run(name, seed, shooting, { seconds = RUN_S, rules = {}, script = null } = {}) {
  const { host, room } = makeRoom({ perTeam: 1, rules: { rounds: 3, zone: false, ...rules } });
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
  const what = script ? script(room, rng(seed)) : name === 'corner' ? cornered() : wanderer(rng(seed), shooting);
  play(host, room, phones, seconds * 60, what);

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
  let exact = 0, pushedN = 0, timedN = 0;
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
    const timed = plain.timed(b.me) ? 1 : 0;
    timedN += timed;
    pairs.push(same ? [k, pushed ? 1 : 0, touched, timed] : [k, pushed ? 1 : 0, touched, timed, ...got]);
  }
  process.stderr.write(`${name}: ${snaps.length} snapshots, ${ticks.length} ticks, ${pairs.length} pairs (${exact} plain exactly the room, ${timedN} its weapon timers, ${pushedN} pushed)\n`);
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
  pair_fields: ['k', 'pushed', 'touched', 'timed', 'x', 'y', 'z', 'vx', 'vy', 'vz', 'stance', 'floor', 'sprint'],
  weapon_fields: ['move_mult', 'fire_move', 'equip', 'interval', 'reload', 'mag', 'melee'],
  weapons: WEAPONS.map((d) => [C.moveMult(d), d.fire_move, d.equip, d.interval, d.reload, d.mag, d.melee ? 1 : 0]),
  runs: [run('move', 21, false), run('shoot', 22, true), run('corner', 23, false),
    run('kit', 24, false, { seconds: 42, rules: { gun: 'fixed', gun_id: 'sniper' }, script: kitScript })],
};
process.stdout.write(JSON.stringify(out) + '\n');
