// The low steps round the map's pallets (src/core/steps.js): a run goes over a pallet or two of them on each other as it
// goes past them, which without the steps ended dead there; a higher stack is still a wall; and they are under a fighter's
// feet alone: no ray (a shot, a view, the camera, a wall's spot) and no lying body meets them.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import CARGO from '../src/core/gen/map_cargo.js';
import { MAPS } from '../src/core/rules.js';
import { LEAST, MOST, RISE, stepsOf } from '../src/core/steps.js';
import { World, LAYER_STEP, LAYER_WORLD, MASK_SIGHT } from '../src/core/world.js';
import { DT, Mover, MoveState, fighterNumbers, resetMove, setSprint, setStance } from '../src/core/motion.js';
import { fitStance, initBody, moveBody } from '../src/core/bodies.js';
import { FIGHTER } from '../src/core/gen/weapons.js';

const N = fighterNumbers(FIGHTER);
const low = CARGO.boxes.filter((b) => stepsOf([b]).length > 0);
const high = (b) => b.h[1] * 2;

/** A fighter 2.6 m before the middle of a thing, the stick forward: the ticks to 5.2 m further on (Infinity: never). */
function run(world, thing, yaw, side, how, most = 700) {
  const mover = new Mover(world), m = initBody(new MoveState(), 0), solids = [m], b = m.body;
  mover.fit = (x, s, force) => fitStance(world, solids, x, s, N.radii[s], N.heights[s], force);
  const dx = -Math.sin(yaw), dz = -Math.cos(yaw);
  resetMove(m, N, thing.c[0] - dx * 2.6 - dz * side, 0, thing.c[2] - dz * 2.6 + dx * side, yaw);
  m.bodyYaw = yaw;
  for (let i = 0; i < 20; i++) moveBody(mover, solids, m, N, DT);
  if (how === 'crouch' || how === 'lie') setStance(mover, m, N, how === 'lie' ? 2 : 1);
  for (let i = 0; i < 60; i++) moveBody(mover, solids, m, N, DT);
  const x0 = b.x, z0 = b.z, way = [];
  m.moveY = 1;
  let ticks = Infinity, top = 0;
  for (let t = 1; t <= most && ticks === Infinity; t++) {
    if (how === 'sprint') setSprint(m, true);
    moveBody(mover, solids, m, N, DT);
    top = Math.max(top, b.y);
    way.push(b.x, b.y, b.z);
    if ((b.x - x0) * dx + (b.z - z0) * dz > 5.2) ticks = t;
  }
  return { ticks, top, way };
}

const world = new World(MAPS[1], 1), raw = new World(CARGO, 1);

test('the steps: round the six low stacks alone, each no higher than the movement climbs', () => {
  assert.deepEqual(low.map((b) => Math.round(high(b) * 1000)).sort(), [144, 144, 288, 288, 288, 288]);
  assert.equal(MAPS[1].boxes, CARGO.boxes, 'the map itself is as it was');
  assert.equal(MAPS[1].steps.length, 10);
  for (const thing of low) {
    let under = 0;
    for (const s of stepsOf([thing])) {
      const top = s.c[1] + s.h[1];
      assert.ok(Math.abs(s.c[1] - s.h[1]) < 1e-6, 'a step stands on the floor');
      assert.ok(top - under <= RISE + 1e-6 && top > under, `${top} on ${under}`);
      assert.ok(s.h[0] > thing.h[0] && s.h[2] > thing.h[2], 'and reaches out beyond the thing');
      under = top;
    }
    assert.ok(high(thing) - under <= RISE + 1e-6, 'the last one leads to the top');
    assert.ok(high(thing) > LEAST && high(thing) <= MOST);
  }
});

test('a run, a sprint and a crouched walk go over a pallet at their pace, from every side', () => {
  let runs = 0, held = 0;
  for (const thing of low) {
    const free = new World({ ...CARGO, boxes: CARGO.boxes.filter((b) => b !== thing) }, 1);
    for (let a = 0; a < 8; a++) {
      for (const side of [-0.4, 0, 0.4]) {
        const yaw = a * Math.PI / 4 + 0.05, how = ['run', 'sprint', 'crouch'][(a + (side > 0 ? 1 : side < 0 ? 2 : 0)) % 3];
        const past = run(free, thing, yaw, side, how);
        if (past.ticks === Infinity) continue;                    // (something else stands in this one's way)
        const over = run(world, thing, yaw, side, how), before = run(raw, thing, yaw, side, how);
        runs++;
        if (before.ticks > past.ticks * 1.25) held++;
        assert.ok(over.ticks <= past.ticks * 1.15, `${how} at ${thing.c} from ${yaw}, ${side} aside: ${over.ticks} ticks, ${past.ticks} beside it`);
        assert.ok(over.top <= Math.max(high(thing), past.top) + 0.01, `he walks over it, no hop: ${over.top}`);
      }
    }
  }
  assert.ok(runs > 80, `${runs} runs`);
  assert.ok(held > runs * 0.3, `without the steps ${held} of them were held up or stopped`);
});

test('a higher stack is a wall as before', () => {
  const tall = CARGO.boxes.filter((b) => b.ay[1] > 0.9999 && Math.abs(b.c[1] - b.h[1]) < 0.01 && Math.abs(high(b) - 0.432) < 0.001);
  assert.equal(tall.length, 2);
  for (const thing of tall) {
    assert.deepEqual(stepsOf([thing]), []);
    const over = run(world, thing, 0.05, 0, 'run', 200);
    assert.equal(over.ticks, Infinity);
    assert.ok(over.top < 0.01);
  }
});

test('no ray meets a step, and a lying body goes as if there were none', () => {
  const hit = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };
  let looked = 0;
  for (const s of MAPS[1].steps) {
    for (const [u, v] of [[0.97, 0], [-0.97, 0], [0, 0.97], [0, -0.97]]) {
      const x = s.c[0] + s.ax[0] * s.h[0] * u + s.az[0] * s.h[2] * v, z = s.c[2] + s.ax[2] * s.h[0] * u + s.az[2] * s.h[2] * v;
      const n = world.query(x, 0.01, z, x, s.h[1], z, LAYER_STEP);
      assert.ok(n > 0, 'a step is there');
      if (world.query(x, 0.01, z, x, 0.02, z, LAYER_WORLD) > 0) continue;
      looked++;
      const down = world.raycast(x, 0.5, z, 0, -1, 0, 2, MASK_SIGHT, hit), depth = hit.t;
      assert.ok(down && raw.raycast(x, 0.5, z, 0, -1, 0, 2, MASK_SIGHT, hit));
      assert.equal(depth, hit.t, 'a shot into the floor beside a pallet hits the floor');
      assert.equal(world.blocked(x, 0.05, z, 0, 1, 0, 0.4, MASK_SIGHT), raw.blocked(x, 0.05, z, 0, 1, 0, 0.4, MASK_SIGHT));
    }
  }
  assert.ok(looked >= 20, `${looked} places`);
  for (const thing of low.slice(0, 3)) {
    for (const yaw of [0.05, 0.85, 1.6, 3.2]) {
      const a = run(world, thing, yaw, 0.6, 'lie', 260), b = run(raw, thing, yaw, 0.6, 'lie', 260);
      const from = a.way.findIndex((v, i) => Math.abs(v - b.way[i]) > 1e-6);
      assert.equal(from, -1, `the same crawl to the bit at ${thing.c}, ${yaw}`);
    }
  }
});
