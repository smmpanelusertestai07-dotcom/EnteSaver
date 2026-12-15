// Fighters' bodies on the room (src/core/bodies.js, design/MATCH_SERVER.txt BODIES): fighters are
// solid to each other and never end inside the map, a wall or another fighter, on a stage of the
// room's own (a wall, a corner, a thin corner, a doorway, stairs, a crate, a shelf): every stance
// next to each (lying down, crouching, standing up, jumping, crawling and walking along it),
// standing on and lying next to another fighter, fighters walking and crawling into each other
// head on and off centre, four into one spot, a knock against a wall and in a tight corner (it
// falls out of it), a quick wall in front of a fighter. Each tick of each case: no overlap of 1 cm
// or more, and nobody through anybody. And a lying body found through a thin wall is never pushed
// across it, nor back and forth; one on CARGO's steel ramp lies still and crawls up and down it, and
// one under a ceiling lower than its head stops with its head out of it. Lying, a fighter shoots only
// once its body has turned to within PRONE_FIRE_CONE of the aim, and puts a quick wall past its legs.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Match, MAPS, ticksOf } from '../src/core/rules.js';
import * as C from '../src/core/combat.js';
import { PHASE, MODE, BTN } from '../src/core/codec.js';
import { STAND, CROUCH, PRONE } from '../src/core/motion.js';
import {
  PART, PRONE_PADS, PRONE_PAD_R, NUDGE_MAX, FIT_SLOP, SOFT_PUSH, FORCE_REACH, PRONE_FIRE_CONE, PRONE_TURN_RATE, partsAt,
  depthAmong, depthInRoom, wrapAngle, tiltFor,
} from '../src/core/bodies.js';
import CARGO from '../src/core/gen/map_cargo.js';

const PEN = 0.01;                                 // m: the deepest overlap a case may show
const box = (c, size) => ({ c, h: size.map((v) => v / 2), ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] });

// The stage (map 99 here): a floor with its top at y = 0 and, along z = -2, the faces of what the
// fighters are tried against, each at its own x (the thin corner's walls are a container's).
const STAIRS = [];                                // up toward -z at x = 24 from z = -0.6: 0.1 m high, 0.35 m deep
for (let i = 0; i < 8; i++) STAIRS.push(box([24, (i + 1) * 0.05, -0.6 - 0.175 - i * 0.35], [3, (i + 1) * 0.1, 0.35]));
const STAGE = {
  map_name: 'COLLIDE STAGE', constants: CARGO.constants, map_rect: [-60, -60, 120, 120],
  spawn_a: [-40, 0, 30], spawn_a_yaw: 0, spawn_b: [40, 0, 30], spawn_b_yaw: 0,
  zone_center: [0, 0, 0], zone_start_radius: 47, obstacles: [], barriers: [],
  boxes: [
    box([0, -1, 0], [120, 2, 120]),             // the floor
    box([0, 1.5, -2.5], [12, 3, 1]),            // the wall: its face at z = -2, x -6 .. 6
    box([15, 1.5, -2.5], [6, 3, 1]),            // the corner: a face at z = -2 (x 12 .. 18) ...
    box([18.5, 1.5, 0], [1, 3, 6]),             // ... and one at x = 18
    box([-15, 0.5, -1.5], [1, 1, 1]),           // a crate: its face at z = -1
    box([-26, 0.95, -2.5], [6, 0.1, 1.6]),      // a shelf 0.9 .. 1.0 m up, out to z = -1.7 ...
    box([-26, 1.5, -3.6], [6, 3, 0.6]),         // ... on a wall
    box([-47.75, 1.5, -2.5], [4.5, 3, 1]),      // a doorway 1 m wide at x = -45 in a wall 1 m thick ...
    box([-42.25, 1.5, -2.5], [4.5, 3, 1]),
    box([-45, 2.6, -2.5], [1, 0.8, 1]),         // ... and its lintel 2.2 m up
    ...STAIRS,
    box([37, 1.5, -2.1], [6, 3, 0.2]),          // a thin corner (walls 0.2 m, a container's): a face at z = -2 ...
    box([40.1, 1.5, 0.8], [0.2, 3, 6]),         // ... and one at x = 40
    box([-28, 0.56 + 0.15, 20], [4, 0.3, 4]),   // ceilings lower than a lying head (0.58 m): 0.56 m up from x = -30 ...
    box([-18, 0.5 + 0.15, 20], [4, 0.3, 4]),    // ... and 0.5 m up from x = -20
  ],
};
MAPS[99] = STAGE;

/** A match on the stage (or another map) in its FIGHT, n fighters (two teams), everyone's body solid. */
function fight(n = 2, seed = 5, map = 99) {
  const players = [];
  for (let i = 0; i < n; i++) players.push({ slot: i, team: i % 2 });
  const m = new Match({ mode: n > 2 ? MODE.SQUAD : MODE.SOLO, map, teams: 2, maxPlayers: n, players, rules: { zone: false }, seed });
  m.begin(0);
  for (let i = 0; i < ticksOf(60) && m.phase !== PHASE.FIGHT; i++) m.step(m.tick + 1, (s) => input(m, s));
  assert.equal(m.phase, PHASE.FIGHT);
  for (const f of m.fighters) f.hp = f.hpMax = 1e6;           // (nobody dies of anything here)
  return m;
}

/** What each fighter does this tick (want: slot -> {mx, my, yaw, stance, buttons}); idle by default. */
function input(m, slot, want = {}) {
  const f = m.fighters[slot];
  const w = want[slot] ?? {};
  return {
    mx: w.mx ?? 0, my: w.my ?? 0, yaw: w.yaw ?? f.m.yaw, pitch: w.pitch ?? 0, buttons: w.buttons ?? 0,
    hand: f.wantHand, stance: w.stance ?? f.wantStance, view: -1,
  };
}

/** Puts fighter slot standing still at (x, z) on the floor facing yaw. */
function put(m, slot, x, z, yaw, y = 0) {
  const f = m.fighters[slot], b = f.m.body;
  b.place(x, y, z);
  b.vx = 0; b.vy = 0; b.vz = 0;
  b.floor = y === 0;
  f.m.yaw = yaw; f.m.bodyYaw = yaw;
}

const yawTo = (dx, dz) => Math.atan2(-dx, -dz);   // the yaw that faces along (dx, dz)

/**
 * Steps `ticks` ticks with want(tick) -> {slot: input}; after each one checks every fighter: no
 * overlap of PEN or more with the map or another fighter. Returns the worst seen.
 */
function play(m, ticks, want = () => ({}), check = null) {
  let worst = 0, where = '';
  for (let i = 0; i < ticks; i++) {
    const w = want(i);
    m.step(m.tick + 1, (s) => input(m, s, w));
    for (const f of m.fighters) {
      if (!f || !f.alive) continue;
      const room = depthInRoom(m.world, f.m), among = depthAmong(m.solids, f.m);
      if (Math.max(room, among) > worst) {
        worst = Math.max(room, among);
        where = `slot ${f.slot} tick ${i}: ${room >= among ? 'in the map' : 'in a fighter'} by ${worst.toFixed(4)} m`;
      }
    }
    if (check) check(i);
  }
  return { worst, where };
}

const flat = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);

test('the lying body: the capsule and three pads along the body\'s yaw (fighter.gd PRONE_PADS)', () => {
  const out = new Float64Array(4 * PART);
  assert.equal(partsAt(STAND, 1, 0, 2, 0.36, 1.8, 0, out), 1);
  assert.deepEqual(Array.from(out.slice(0, 7)), [1, 0.36, 2, 1, 1.8 - 0.36, 2, 0.36]);
  assert.equal(partsAt(PRONE, 0, 0, 0, 0.32, 0.7, 0, out), 4);
  // facing -z (yaw 0): the head pad ahead (-z) and to the right (+x), the legs behind
  const head = out.slice(PART, PART + 3), legs = out.slice(3 * PART, 3 * PART + 3);
  assert.ok(head[2] < -0.3 && head[0] > 0.2 && legs[2] > 0.9);
  assert.equal(out[PART + 6], PRONE_PAD_R);
  // turned a quarter to the left (yaw PI/2: facing -x) the head is at -x
  partsAt(PRONE, 0, 0, 0, 0.32, 0.7, Math.PI / 2, out);
  assert.ok(out[PART] < -0.3 && Math.abs(out[PART + 2] + PRONE_PADS[0][0]) < 1e-9);
  // the pads clear a flat floor (the body moves on the flat as its capsule alone)
  for (const p of PRONE_PADS) assert.ok(p[1] - PRONE_PAD_R > 0.01);
  assert.equal(wrapAngle(Math.PI * 3), -Math.PI);
});

// the spots: [name, feet x, feet z, facing yaw]: each next to something of the stage
const SPOTS = [
  ['the wall, facing it', 0, -2 + 0.4, 0],
  ['the wall, its back to it', 0, -2 + 0.4, Math.PI],
  ['the wall, along it', 0, -2 + 0.38, Math.PI / 2],
  ['the corner', 17.58, -1.58, -Math.PI / 4],
  ['the doorway', -45, -2.5, 0],
  ['the crate', -15, -1 + 0.4, 0],
  ['the foot of the stairs', 24, -0.2, 0],
  ['the shelf\'s edge', -26, -1.7 + 0.37, 0],
];

test('every stance next to a wall, a corner, a doorway, a crate, stairs and a shelf: never inside, a nudge at most NUDGE_MAX', () => {
  for (const [name, x, z, yaw] of SPOTS) {
    for (const seq of [[PRONE, STAND], [PRONE, CROUCH, STAND], [CROUCH, PRONE, STAND], [CROUCH, STAND]]) {
      const m = fight();
      const f = m.fighters[0];
      put(m, 0, x, z, yaw);
      put(m, 1, x + 30, z + 30, 0);
      const r = play(m, 3);
      assert.ok(r.worst < PEN, `${name}: ${r.where}`);
      for (const s of seq) {
        const before = { x: f.m.body.x, z: f.m.body.z }, was = f.m.stance;
        const step = play(m, 40, () => ({ 0: { stance: s, yaw } }));
        assert.ok(step.worst < PEN, `${name}, ${was} -> ${s}: ${step.where}`);
        const moved = flat(before, f.m.body);
        if (f.m.stance === s) assert.ok(moved <= NUDGE_MAX + 0.02, `${name}, ${was} -> ${s}: moved ${moved.toFixed(3)} m`);
        else assert.ok(f.m.stance === was && moved < 0.01, `${name}, ${was} -> ${s} refused: the body stays (${f.m.stance}, moved ${moved.toFixed(3)} m)`);
        if (s === PRONE && f.m.stance === PRONE) {
          // lying down, the body lies within PRONE_TURNS of its facing, as far as it fits
          assert.ok(depthInRoom(m.world, f.m) <= FIT_SLOP + 1e-9, `${name}: the lying body in the map`);
        }
      }
    }
  }
});

test('under a low shelf: lying fits, standing and crouching are refused until crawled out', () => {
  const m = fight();
  const f = m.fighters[0];
  put(m, 0, -26, -1.2, 0);
  put(m, 1, 10, 30, 0);
  assert.ok(play(m, 30, () => ({ 0: { stance: PRONE } })).worst < PEN);
  assert.equal(f.m.stance, PRONE);
  // crawl in under it (toward -z)
  let r = play(m, 90, () => ({ 0: { stance: PRONE, my: 1, yaw: 0 } }));
  assert.ok(r.worst < PEN, r.where);
  assert.ok(f.m.body.z < -1.75, `under the shelf (z ${f.m.body.z.toFixed(2)})`);
  const at = { x: f.m.body.x, z: f.m.body.z };
  for (const s of [STAND, CROUCH]) {
    r = play(m, 20, () => ({ 0: { stance: s, yaw: 0 } }));
    assert.ok(r.worst < PEN, r.where);
    assert.equal(f.m.stance, PRONE, `${s} under the shelf refused`);
    assert.ok(flat(at, f.m.body) < 0.01);
    play(m, 1, () => ({ 0: { stance: PRONE, yaw: 0 } }));
  }
  // crawl out backward, then stand
  r = play(m, 150, () => ({ 0: { stance: PRONE, my: -1, yaw: 0 } }));
  assert.ok(r.worst < PEN, r.where);
  r = play(m, 20, () => ({ 0: { stance: STAND, yaw: 0 } }));
  assert.ok(r.worst < PEN, r.where);
  assert.equal(f.m.stance, STAND);
});

test('crawling head first into a wall: the lying body stops with its pads out of it; turning the aim into the wall does not turn the body into it', () => {
  const m = fight();
  const f = m.fighters[0];
  put(m, 0, 0, 0, 0);
  put(m, 1, 10, 30, 0);
  play(m, 30, () => ({ 0: { stance: PRONE, yaw: 0 } }));
  assert.equal(f.m.stance, PRONE);
  let r = play(m, 240, () => ({ 0: { stance: PRONE, my: 1, yaw: 0 } }));
  assert.ok(r.worst < PEN, r.where);
  const reach = -PRONE_PADS[0][2] + PRONE_PAD_R;   // the head pad's reach ahead of the feet
  assert.ok(f.m.body.z - -2 >= reach - 0.02, `stopped with the head out of the wall (feet ${(f.m.body.z + 2).toFixed(3)} m from it)`);
  // lying along the wall, the aim swung into it: the body turns as far as it fits
  put(m, 0, 0, -2 + 0.35, Math.PI / 2);
  f.m.bodyYaw = Math.PI / 2;
  r = play(m, 60, () => ({ 0: { stance: PRONE, yaw: 0 } }));
  assert.ok(r.worst < PEN, r.where);
  r = play(m, 60, () => ({ 0: { stance: PRONE, yaw: Math.PI } }));
  assert.ok(r.worst < PEN, r.where);
});

test('jumping next to the wall, into the corner, up the stairs and onto a crate: never inside', () => {
  for (const [name, x, z, yaw] of SPOTS) {
    const m = fight();
    put(m, 0, x, z, yaw);
    put(m, 1, x + 30, z + 30, 0);
    const r = play(m, 120, (i) => ({ 0: { my: 1, yaw, buttons: i % 30 === 0 ? BTN.JUMP : 0 } }));
    assert.ok(r.worst < PEN, `${name}: ${r.where}`);
  }
});

test('walking, crouching and crawling into another fighter, head on and off centre: it stops or slides along, never through or over it, never pushes it', () => {
  for (const s of [STAND, CROUCH, PRONE]) {
    for (const off of [0, 0.3, 0.6]) {
      for (const other of [STAND, PRONE]) {
        const m = fight();
        const a = m.fighters[0], b = m.fighters[1];
        put(m, 0, -3, 10 + off, -Math.PI / 2);   // facing +x
        put(m, 1, 0, 10, -Math.PI / 2);
        play(m, 30, () => ({ 0: { stance: s, yaw: -Math.PI / 2 }, 1: { stance: other, yaw: -Math.PI / 2 } }));
        const still = { x: b.m.body.x, z: b.m.body.z };
        let closest = Infinity, highest = 0;
        const r = play(m, 360, () => ({ 0: { stance: s, my: 1, yaw: -Math.PI / 2 }, 1: { stance: other, yaw: -Math.PI / 2 } }), () => {
          closest = Math.min(closest, b.m.body.x - a.m.body.x);
          highest = Math.max(highest, a.m.body.y);
        });
        const name = `${['standing', 'crouched', 'prone'][s]} into a ${['standing', '', 'lying'][other]} one, ${off} m off centre`;
        assert.ok(r.worst < PEN, `${name}: ${r.where}`);
        assert.ok(flat(still, b.m.body) < SOFT_PUSH, `${name}: the other was pushed ${flat(still, b.m.body).toFixed(3)} m`);
        assert.ok(highest < 0.01, `${name}: never climbs it (feet ${highest.toFixed(3)} m up)`);
        // head on, upright into upright, it stops in front (a lying body is not round: its head and
        // gun lie off its middle, so it slides round as off centre)
        if (off === 0 && s !== PRONE && other !== PRONE) assert.ok(closest > 0.3, `${name}: head on it stops in front (${closest.toFixed(2)} m)`);
      }
    }
  }
});

test('two fighters walking into each other stop face to face, never swap; four into one spot stay apart', () => {
  let m = fight();
  const a = m.fighters[0], b = m.fighters[1];
  put(m, 0, -3, 10, -Math.PI / 2);
  put(m, 1, 3, 10, Math.PI / 2);
  let r = play(m, 240, () => ({ 0: { my: 1, yaw: -Math.PI / 2 }, 1: { my: 1, yaw: Math.PI / 2 } }), () => {
    assert.ok(a.m.body.x < b.m.body.x, 'never swapped');
  });
  assert.ok(r.worst < PEN, r.where);
  assert.ok(b.m.body.x - a.m.body.x > 0.6, 'face to face');
  m = fight(4);
  const at = [[-3, 0], [3, 0], [0, -3], [0, 3]];
  at.forEach(([x, z], i) => put(m, i, x, 10 + z, yawTo(-x, -z)));
  r = play(m, 300, () => Object.fromEntries(at.map(([x, z], i) => [i, { my: 1, yaw: yawTo(-x, -z) }])));
  assert.ok(r.worst < PEN, r.where);
  // sprinting into one another off centre, with jumps
  m = fight(4);
  at.forEach(([x, z], i) => put(m, i, x * 2 + (i % 2) * 0.4, 10 + z * 2, yawTo(-x, -z)));
  r = play(m, 300, (t) => Object.fromEntries(at.map(([x, z], i) => [i, { my: 1, yaw: yawTo(-x, -z), buttons: BTN.SPRINT | (t % 40 === i * 7 ? BTN.JUMP : 0) }])));
  assert.ok(r.worst < PEN, r.where);
});

test('standing on another fighter\'s head and lying down next to one: never inside it', () => {
  const m = fight();
  const a = m.fighters[0], b = m.fighters[1];
  put(m, 1, 0, 10, 0);
  put(m, 0, 0.1, 10, 0, 1.85);                    // dropped onto its head
  let r = play(m, 60);
  assert.ok(r.worst < PEN, r.where);
  r = play(m, 40, () => ({ 0: { stance: PRONE } }));
  assert.ok(r.worst < PEN, r.where);
  r = play(m, 40, () => ({ 0: { stance: STAND } }));
  assert.ok(r.worst < PEN, r.where);
  // lying down right beside a standing one: the lying body takes the room it has
  put(m, 0, 0.75, 10, 0);
  r = play(m, 40, () => ({ 0: { stance: PRONE } }));
  assert.ok(r.worst < PEN, r.where);
  r = play(m, 40, () => ({ 0: { stance: STAND } }));
  assert.ok(r.worst < PEN, r.where);
  assert.ok(Number.isFinite(a.m.body.x) && Number.isFinite(b.m.body.x));
});

test('knocked down facing a wall: lying where it fits, never inside it', () => {
  const m = fight(4);
  const f = m.fighters[0];
  put(m, 0, 0, -2 + 0.37, 0);
  for (let i = 1; i < 4; i++) put(m, i, 10 * i, 30, 0);
  C.knock(m.mover, f, null);
  assert.ok(f.knocked && f.m.stance === PRONE);
  const r = play(m, 60, () => ({ 0: { my: 1, yaw: 0 } }));
  assert.ok(r.worst < PEN, r.where);
});

test('knocked down in a tight corner, a thin one too: it falls out to where it fits, never inside, never through, then lies still', () => {
  // no room for the lying body within NUDGE_MAX here, whichever way it lies
  for (const [name, cx, cz] of [['the corner', 18, -2], ['the thin corner', 40, -2]]) {
    for (const gap of [0.37, 0.5]) {
      for (let k = 0; k < 8; k++) {
        const yaw = wrapAngle(-Math.PI / 4 + (k * Math.PI) / 4);
        const m = fight(4);
        const f = m.fighters[0], b = f.m.body;
        put(m, 0, cx - gap, cz + gap, yaw);
        for (let i = 1; i < 4; i++) put(m, i, 10 * i, 30, 0);
        const what = `${name}, ${gap} m from both faces, facing ${yaw.toFixed(2)}`;
        C.knock(m.mover, f, null);
        assert.ok(f.knocked && f.m.stance === PRONE, `${what}: knocked down`);
        const fell = flat(b, { x: cx - gap, z: cz + gap });
        assert.ok(fell <= FORCE_REACH[FORCE_REACH.length - 1] + 1e-9, `${what}: fell ${fell.toFixed(3)} m`);
        const at = { x: b.x, z: b.z };
        let most = 0;
        const r = play(m, 60, () => ({}), () => {
          most = Math.max(most, flat(b, at));
          assert.ok(b.x < cx && b.z > cz, `${what}: through the wall, feet at ${b.x.toFixed(3)}, ${b.z.toFixed(3)}`);
        });
        assert.ok(r.worst < PEN, `${what}: ${r.where}`);
        assert.ok(most < 0.001, `${what}: lying still, it moved ${most.toFixed(4)} m after its fall`);
      }
    }
  }
});

test('a lying body found through a thin wall (as with no room anywhere) is never pushed across it, nor back and forth', () => {
  for (let k = 0; k < 8; k++) {
    const yaw = wrapAngle((k * Math.PI) / 4);
    const m = fight();
    const f = m.fighters[0], b = f.m.body;
    put(m, 0, 40 - 0.37, -2 + 0.37, yaw);           // in the thin corner, lying down there as it is
    put(m, 1, 10, 30, 0);
    f.m.stance = PRONE; b.r = C.N.radii[PRONE]; b.h = C.N.heights[PRONE]; f.m.bodyYaw = yaw; f.wantStance = PRONE;
    const first = depthInRoom(m.world, f.m);
    let last = { x: b.x, z: b.z }, after = 0;
    for (let t = 0; t < 30; t++) {
      m.step(m.tick + 1, (s) => input(m, s, { 0: { yaw } }));
      if (t > 0) after = Math.max(after, flat(b, last));
      last = { x: b.x, z: b.z };
      assert.ok(b.x < 40 && b.z > -2, `facing ${yaw.toFixed(2)}: through the wall at tick ${t}, feet at ${b.x.toFixed(3)}, ${b.z.toFixed(3)}`);
    }
    assert.ok(after < 0.001, `facing ${yaw.toFixed(2)}: back and forth, ${after.toFixed(3)} m a tick`);
    assert.ok(depthInRoom(m.world, f.m) <= first + 1e-9, `facing ${yaw.toFixed(2)}: deeper in than it was`);
  }
});

test('out of the map at once: a body put into a wall is out after its next tick, the velocity into it gone; a pad the step cannot free is pushed out, counted', () => {
  const m = fight();
  const f = m.fighters[0], b = f.m.body;
  put(m, 0, 0, -2 + 0.36 - 0.05, 0);             // 5 cm into the wall
  put(m, 1, 10, 30, 0);
  m.step(m.tick + 1, (s) => input(m, s, { 0: { my: 1, yaw: 0 } }));
  assert.ok(depthInRoom(m.world, f.m) <= FIT_SLOP + 1e-9, `${depthInRoom(m.world, f.m)} m in`);
  assert.ok(b.vz >= -1e-6, 'no velocity into the wall');
  // lying facing the wall with the head pad 5 cm into it, the capsule clear of it: the step moves
  // the capsule alone, so only the push out of the map frees it, and counts it once
  const reach = -PRONE_PADS[0][2] + PRONE_PAD_R;
  put(m, 0, 0, -2 + reach - 0.05, 0);
  f.m.stance = PRONE; b.r = C.N.radii[PRONE]; b.h = C.N.heights[PRONE]; f.wantStance = PRONE;
  assert.ok(depthInRoom(m.world, f.m) > 0.04, 'the head pad in the wall');
  const fixes = m.mover.stats.fixes;
  m.step(m.tick + 1, (s) => input(m, s, { 0: { yaw: 0, stance: PRONE } }));
  assert.ok(depthInRoom(m.world, f.m) <= FIT_SLOP + 1e-9, `the head pad ${depthInRoom(m.world, f.m)} m in`);
  assert.equal(m.mover.stats.fixes, fixes + 1, 'the push out counted once');
  assert.ok(Math.abs(b.z - (-2 + reach + FIT_SLOP)) < 0.01, `pushed straight out (feet at z ${b.z.toFixed(4)})`);
});

test('a quick wall never lands inside a fighter: in front of one in the way, none when one is right there', () => {
  const m = fight();
  const a = m.fighters[0], b = m.fighters[1];
  a.walls = 2;
  put(m, 0, 0, 10, 0);
  put(m, 1, 0, 10 - 1.6, 0);                       // 1.6 m ahead
  play(m, 2, () => ({ 0: { buttons: BTN.WALL, pitch: 0 } }));
  const wall = m.walls.find((w) => w.on);
  assert.ok(wall, 'a wall');
  assert.ok(a.m.body.z - wall.z < 1.6 - (0.36 + 0.15), `in front of the fighter (${(a.m.body.z - wall.z).toFixed(2)} m out)`);
  for (const w of m.walls) if (w.on) m._removeWall(w, false);
  put(m, 1, 0, 10 - 0.8, 0);                       // too near for any wall
  const left = a.walls;
  play(m, 2, () => ({ 0: { buttons: BTN.WALL, pitch: 0 } }));
  assert.ok(!m.walls.some((w) => w.on), 'no wall');
  assert.equal(a.walls, left, 'and none spent');
  assert.ok(flat(b.m.body, { x: 0, z: 10 - 0.8 }) < 0.01, 'the other where it was');
});

test('a quick wall put down lying, the aim back over the own legs: it stands past them, the thrower never in it nor moved; no room past them: none, none spent', () => {
  for (const pitch of [-0.9, -0.6, -0.3]) {
    for (const aim of [Math.PI, Math.PI * 0.75]) {
      const what = `the aim ${aim.toFixed(2)} back over the legs, pitch ${pitch}`;
      const m = fight();
      const f = m.fighters[0], b = f.m.body;
      f.walls = 3;
      put(m, 0, 30, 10, 0);
      put(m, 1, 10, 30, 0);
      play(m, 30, () => ({ 0: { stance: PRONE, yaw: 0 } }));
      assert.ok(f.m.stance === PRONE && Math.abs(f.m.bodyYaw) < 1e-6, `${what}: lying along 0`);
      const at = { x: b.x, z: b.z };
      play(m, 1, () => ({ 0: { stance: PRONE, yaw: aim, pitch, buttons: BTN.WALL } }));
      const wall = m.walls.find((w) => w.on);
      assert.ok(wall, `${what}: a wall`);
      assert.equal(f.walls, 2, `${what}: one spent`);
      const out = (wall.x - at.x) * -Math.sin(aim) + (wall.z - at.z) * -Math.cos(aim);
      assert.ok(out > 0.9 - 1e-6, `${what}: along the aim (${out.toFixed(2)} m out)`);
      assert.ok(depthInRoom(m.world, f.m) <= FIT_SLOP, `${what}: the thrower in its own wall by ${depthInRoom(m.world, f.m).toFixed(4)} m`);
      let most = 0;
      const r = play(m, 20, () => ({ 0: { stance: PRONE, yaw: aim, pitch } }), () => { most = Math.max(most, flat(b, at)); });
      assert.ok(r.worst < PEN, `${what}: ${r.where}`);
      assert.ok(most < 0.001, `${what}: the thrower moved ${most.toFixed(4)} m`);
    }
  }
  // lying with the legs toward the stage's wall (its face at z = -2), 1.3 m off it: they reach
  // 1.21 m, so a wall put down back at it has no room past them
  const m = fight();
  const f = m.fighters[0], b = f.m.body;
  f.walls = 3;
  put(m, 0, -3, -0.7, Math.PI);
  put(m, 1, 10, 30, 0);
  play(m, 30, () => ({ 0: { stance: PRONE, yaw: Math.PI } }));
  assert.ok(f.m.stance === PRONE && Math.abs(Math.abs(f.m.bodyYaw) - Math.PI) < 1e-6, 'lying with its legs to the wall');
  const at = { x: b.x, z: b.z };
  play(m, 3, () => ({ 0: { stance: PRONE, yaw: 0, pitch: -0.6, buttons: BTN.WALL } }));
  assert.ok(!m.walls.some((w) => w.on), 'no wall');
  assert.equal(f.walls, 3, 'and none spent');
  assert.ok(flat(b, at) < 0.001, 'the thrower where it was');
});

test('firing lying, the aim swung back over the own legs: no shot until the lying body has turned to within PRONE_FIRE_CONE of the aim; with its turn blocked, none at all', () => {
  const m = fight(4);
  const f = m.fighters[0], b = f.m.body;
  put(m, 0, 30, 10, 0);
  for (const s of [1, 2, 3]) put(m, s, -20 + s * 5, 30, 0);
  play(m, 60, () => ({ 0: { stance: PRONE, yaw: 0 } }));
  assert.ok(f.m.stance === PRONE && Math.abs(f.m.bodyYaw) < 1e-6 && f.m.stanceLock <= 0, 'lying along 0, free to fire');
  const ammo = f.weapon().ammo, shots = f.stats.shots;
  let first = -1, offAtFirst = 0;
  play(m, 90, () => ({ 0: { stance: PRONE, yaw: Math.PI, buttons: BTN.FIRE } }), (t) => {
    if (first < 0 && f.stats.shots > shots) {
      first = t;
      offAtFirst = Math.abs(wrapAngle(f.m.bodyYaw - Math.PI));
    }
    if (first < 0) assert.equal(f.weapon().ammo, ammo, `a round gone at tick ${t} with no shot`);
  });
  // the body turns 3.5 rad/s: within 0.6 rad of the aim after (PI - 0.6) / 3.5 s, 44 ticks; the shot
  // is judged before the tick's turn
  const want = Math.ceil(((Math.PI - PRONE_FIRE_CONE) / PRONE_TURN_RATE) * 60);
  assert.ok(first >= want && first <= want + 2, `the first shot at tick ${first} (the body within the cone after ${want})`);
  assert.ok(offAtFirst <= PRONE_FIRE_CONE + PRONE_TURN_RATE / 60 + 1e-9, `the body ${offAtFirst.toFixed(3)} rad off the aim at the first shot`);
  assert.ok(f.stats.shots > shots + 3, `it went on firing (${f.stats.shots - shots} shots)`);
  // two fighters standing at the legs' sides: the lying body cannot turn, and never fires back over
  // itself (the aim behind it, the trigger held 2 s)
  put(m, 0, 30, 10, 0);
  play(m, 10, () => ({ 0: { stance: PRONE, yaw: 0 } }));
  assert.ok(f.m.stance === PRONE && Math.abs(f.m.bodyYaw) < 1e-6, 'lying along 0 again');
  put(m, 1, b.x + 0.03 + 0.66, b.z + 0.93, 0);
  put(m, 2, b.x + 0.03 - 0.66, b.z + 0.93, 0);
  const ammo2 = f.weapon().ammo, shots2 = f.stats.shots;
  let most = 0;
  const r = play(m, 120, () => ({ 0: { stance: PRONE, yaw: Math.PI, buttons: BTN.FIRE } }), () => {
    most = Math.max(most, Math.abs(wrapAngle(f.m.bodyYaw)));
  });
  assert.ok(r.worst < PEN, r.where);
  assert.ok(most < 0.2, `the lying body turned ${most.toFixed(3)} rad between them`);
  assert.equal(f.stats.shots, shots2, 'no shot back over itself');
  assert.equal(f.weapon().ammo, ammo2, 'no round spent');
});

// CARGO's steel ramp (map 1, box 29): 28.6 degrees, rising toward +x from its foot at x -11.45 to
// its crest at x -6.69 (2.59 m up), across z 1.55 .. 3.95
const RAMP_Z = 2.75, UP = -Math.PI / 2, DOWN = Math.PI / 2;

/** A fighter lying on CARGO at (x, z), dropped from y, its aim yaw; the match and it. */
function lieOnCargo(x, z, y, yaw, knock = false) {
  const m = fight(2, 5, 1);
  const f = m.fighters[0], b = f.m.body;
  put(m, 1, 20, -10, 0);
  put(m, 0, x, z, yaw, y);
  b.floor = false;
  play(m, 40, () => ({ 0: { yaw } }));
  if (knock) C.knock(m.mover, f, null);
  else play(m, 30, () => ({ 0: { yaw, stance: PRONE } }));
  assert.equal(f.m.stance, PRONE);
  return { m, f, b };
}

test('lying on a steel ramp (28.6 degrees) facing up, down or across it, knocked down there too: the body leans with it and lies still, never creeps down it', () => {
  for (const knock of [false, true]) {
    for (const [name, yaw] of [['up', UP], ['down', DOWN], ['across', 0], ['across the other way', Math.PI], ['up at a slant', UP + 0.6]]) {
      const what = `${knock ? 'knocked down' : 'lying'} facing ${name}`;
      const { m, f, b } = lieOnCargo(-9.3, RAMP_Z, 2.0, yaw, knock);
      play(m, 20, () => ({ 0: { yaw } }));
      assert.ok(b.floor && b.fny < 0.95, `${what}: on the ramp (floor ${b.floor}, normal y ${b.fny.toFixed(3)})`);
      const tilt = tiltFor(b, f.m.bodyYaw, new Float64Array(2));
      assert.ok(Math.abs(tilt[0]) + Math.abs(tilt[1]) > 0.3, `${what}: leaning with it (${tilt[0].toFixed(3)}, ${tilt[1].toFixed(3)})`);
      const at = { x: b.x, y: b.y, z: b.z }, fixes = m.mover.stats.fixes;
      let most = 0;
      const r = play(m, 120, () => ({ 0: { yaw } }), () => {
        most = Math.max(most, Math.hypot(b.x - at.x, b.y - at.y, b.z - at.z));
      });
      assert.ok(r.worst < PEN, `${what}: ${r.where}`);
      assert.ok(most < 0.001, `${what}: moved ${most.toFixed(4)} m lying still`);
      assert.equal(m.mover.stats.fixes, fixes, `${what}: pushed out of the ramp while lying still`);
      assert.ok(depthInRoom(m.world, f.m) <= FIT_SLOP, `${what}: in the ramp by ${depthInRoom(m.world, f.m).toFixed(4)} m`);
    }
  }
});

test('crawling onto a steel ramp from the floor, head or legs first, along it to its top and back down: never in the air, never in it, always on its way', () => {
  for (const [name, yaw, my] of [['head first', UP, 1], ['legs first', DOWN, -1]]) {
    const { m, b } = lieOnCargo(-13.6, RAMP_Z, 0, yaw);
    let lastX = b.x, stalls = 0;
    const r = play(m, 420, () => ({ 0: { yaw, my, stance: PRONE } }), (t) => {
      assert.ok(b.floor, `${name}: in the air at tick ${t}, feet at ${b.x.toFixed(3)}, ${b.y.toFixed(3)}`);
      if (b.x - lastX < 0.005) stalls++;
      lastX = b.x;
    });
    assert.ok(r.worst < PEN, `${name}: ${r.where}`);
    assert.ok(stalls < 5, `${name}: held up ${stalls} ticks on its way`);
    assert.ok(b.y > 1.0 && b.x > -10, `${name}: up the ramp, feet at ${b.x.toFixed(3)}, ${b.y.toFixed(3)}`);
    const back = play(m, 420, () => ({ 0: { yaw, my: -my, stance: PRONE } }), (t) => {
      assert.ok(b.floor, `${name}, back down: in the air at tick ${t}, feet at ${b.x.toFixed(3)}, ${b.y.toFixed(3)}`);
    });
    assert.ok(back.worst < PEN, `${name}, back down: ${back.where}`);
    assert.ok(b.y < 0.05 && b.x < -12, `${name}: back down on the floor, feet at ${b.x.toFixed(3)}, ${b.y.toFixed(3)}`);
  }
});

test('lying across the foot and the crest of a steel ramp: still, never in it, never lifted off and dropped', () => {
  for (const [name, x, y, yaw] of [
    ['on the floor, the head over the foot', -11.75, 0, UP], ['on the floor, the legs over the foot', -11.75, 0, DOWN],
    ['just up the ramp, the legs over the floor', -11.0, 0.3, UP], ['just up the ramp, the head over the floor', -11.0, 0.3, DOWN],
    ['below the crest, the head over the platform', -7.2, 2.4, UP], ['on the platform, the legs over the ramp', -6.4, 2.6, UP],
  ]) {
    const { m, b } = lieOnCargo(x, RAMP_Z, y, yaw);
    const at = { x: b.x, y: b.y, z: b.z }, fixes = m.mover.stats.fixes;
    let most = 0;
    const r = play(m, 120, () => ({ 0: { yaw } }), (t) => {
      assert.ok(b.floor, `${name}: in the air at tick ${t}`);
      most = Math.max(most, Math.hypot(b.x - at.x, b.y - at.y, b.z - at.z));
    });
    assert.ok(r.worst < PEN, `${name}: ${r.where}`);
    assert.ok(most < 0.001, `${name}: moved ${most.toFixed(4)} m lying still`);
    assert.equal(m.mover.stats.fixes, fixes, `${name}: pushed about lying still`);
  }
});

test('crawling under a ceiling lower than the lying head (0.56 m, 0.5 m): it stops with its head out of it, its feet on the floor, and stands up there', () => {
  for (const [name, face] of [['0.56 m', -30], ['0.5 m', -20]]) {
    for (const [how, yaw, my] of [['head first', UP, 1], ['legs first', DOWN, -1], ['at a slant', UP + 0.5, 1]]) {
      const what = `${name}, ${how}`;
      const m = fight();
      const f = m.fighters[0], b = f.m.body;
      put(m, 0, face - 2, 20, yaw);
      put(m, 1, 10, 30, 0);
      play(m, 30, () => ({ 0: { yaw, stance: PRONE } }));
      assert.equal(f.m.stance, PRONE, `${what}: lying`);
      let deepest = 0, lowest = 0;
      const r = play(m, 240, () => ({ 0: { yaw, my, stance: PRONE } }), () => {
        deepest = Math.max(deepest, depthInRoom(m.world, f.m));
        lowest = Math.min(lowest, b.y);
      });
      assert.ok(r.worst < PEN, `${what}: ${r.where}`);
      assert.ok(deepest <= FIT_SLOP + 1e-6, `${what}: in the ceiling by ${deepest.toFixed(4)} m`);
      assert.ok(lowest > -0.001, `${what}: feet into the floor, ${lowest.toFixed(4)} m`);
      assert.ok(b.x < face, `${what}: under it, feet at x ${b.x.toFixed(3)}`);
      play(m, 30, () => ({ 0: { yaw, stance: STAND } }));
      assert.equal(f.m.stance, STAND, `${what}: stands up where it stopped`);
      assert.ok(depthInRoom(m.world, f.m) <= FIT_SLOP, `${what}: standing in the ceiling`);
    }
  }
});
