// The water that rises (src/core/water.js): how high it stands when, whom it wets and whom it hurts, and
// one real fight under it, stepped by the match's own rules (rules.js), for two and for eight. The numbers that the
// phones are held to as well: Unity/Goldens/Match/water_rules.json, which water_vectors.mjs makes.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { ticksOf } from '../src/core/rules.js';
import * as C from '../src/core/combat.js';
import { EV, MODE, PHASE } from '../src/core/codec.js';
import { ROUND } from '../src/core/gen/weapons.js';
import {
  WATER, waterDamage, waterDepth, waterDps, waterDryAtTheEnd, waterLevel, waterNext, waterOf, waterState, waterWait,
} from '../src/core/water.js';
import { SHED, clock, fight, putOn } from './water_hall.mjs';
import { buildWaterVectors, FILE } from './water_vectors.mjs';

const DUEL = waterOf(SHED, ROUND.STAGE2_S), SQUAD = waterOf(SHED, ROUND.SQUAD_STAGE2_S);
const at = (m, s) => ticksOf(m * 60 + s);

test('COACH SHED: how high the water stands, for the duel\'s clock and for four against four', () => {
  for (const [w, rows] of [
    [DUEL, [[0, 0, 0], [0, 20, 0], [0, 35, 0.225], [0, 50, 0.45], [1, 5, 0.675], [1, 20, 0.9], [1, 36.5, 1.15], [1, 50, 1.15], [9, 0, 1.15]]],
    [SQUAD, [[0, 0, 0], [0, 20, 0], [0, 40, 0.225], [1, 0, 0.45], [1, 20, 0.675], [1, 40, 0.9], [2, 2, 1.15], [2, 20, 1.15], [9, 0, 1.15]]],
  ]) {
    for (const [min, s, level] of rows) assert.equal(waterLevel(w, at(min, s)), level, `${min}:${s}`);
    let last = 0, most = 0;
    for (let t = 0; t <= at(2, 20); t++) {
      const now = waterLevel(w, t);
      assert.ok(now >= last, `it never falls (tick ${t})`);
      most = Math.max(most, now - last);
      last = now;
    }
    assert.ok(most < 0.0003, `no jump: at most ${most} m in one tick`);
  }
  assert.equal(waterLevel(DUEL, -1), 0, 'before the fight');
});

test('a hall without a plan has no water: its zone is the circle', () => {
  assert.equal(waterOf(1, ROUND.STAGE2_S), null);
  assert.equal(waterOf(1, ROUND.SQUAD_STAGE2_S), null);
  assert.equal(waterOf(undefined, ROUND.STAGE2_S), null);
});

test('who stands in it: dry, wet, loud from the knee, hurt from the hip; once it is full only dry feet are safe', () => {
  const knee = at(0, 50), hip = at(1, 20), full = at(1, 36.5);
  assert.equal(waterState(DUEL, at(0, 20), 0), WATER.DRY, 'the first drops wet nobody');
  assert.equal(waterState(DUEL, at(0, 20), -0.002), WATER.DRY, 'a body a hair under the floor neither');
  assert.equal(waterState(DUEL, at(0, 22), 0), WATER.WET);
  assert.equal(waterState(DUEL, knee - 4, 0), WATER.WET);
  assert.equal(waterState(DUEL, knee, 0), WATER.LOUD);
  assert.equal(waterState(DUEL, knee, 0.01), WATER.WET, 'a step higher');
  assert.equal(waterState(DUEL, hip - 4, 0), WATER.LOUD);
  assert.equal(waterState(DUEL, hip, 0), WATER.HURT);
  assert.equal(waterState(DUEL, hip, 0.3), WATER.LOUD, 'on a low box the hip stays dry');
  assert.equal(waterState(DUEL, full - 1, 1), WATER.WET, 'on a wheel frame of 1 m, just before it is full');
  assert.equal(waterState(DUEL, full, 1), WATER.HURT, 'and then');
  assert.equal(waterState(DUEL, full, 1.09), WATER.HURT);
  assert.equal(waterState(DUEL, full, 1.11), WATER.WET, 'a wet sole');
  assert.equal(waterState(DUEL, full, 1.2), WATER.DRY, 'on the platform');
  assert.equal(waterDepth(1.15, 1.2), 0, 'over the water: no depth');
  assert.equal(waterDepth(0.9, 0.25), 0.65);
  assert.deepEqual([0, 1, 1.09, 1.11, 1.2, 3].map((y) => waterDryAtTheEnd(DUEL, y)), [false, false, false, true, true, true]);
});

test('what it takes: 5 HP a second, 10 from the tenth second in it, 20 from the twentieth, as outside the circle', () => {
  assert.deepEqual([1, 599, 600, 1199, 1200, 9999].map((n) => waterDps(DUEL, n)), [5, 5, 10, 10, 20, 20]);
  let hp = 200, n = 0;
  while (hp > 0) hp -= waterDamage(DUEL, ++n);
  assert.equal(n, 1350, '200 HP last 22.5 s');
});

test('the next step and the time to it', () => {
  assert.deepEqual([waterNext(DUEL, 0), waterWait(DUEL, 0)], [0, ticksOf(20)]);
  assert.deepEqual([waterNext(DUEL, at(0, 20) - 1), waterWait(DUEL, at(0, 20) - 1)], [0, 1]);
  assert.deepEqual([waterNext(DUEL, at(0, 20)), waterWait(DUEL, at(0, 20))], [1, ticksOf(30)]);
  assert.deepEqual([waterNext(SQUAD, at(1, 30)), waterWait(SQUAD, at(1, 30))], [2, ticksOf(10)]);
  assert.deepEqual([waterNext(DUEL, at(1, 36.5) - 1), waterWait(DUEL, at(1, 36.5) - 1)], [3, 1]);
  assert.deepEqual([waterNext(DUEL, at(1, 36.5)), waterWait(DUEL, at(1, 36.5))], [-1, 0], 'full: nothing more comes');
  assert.equal(DUEL.hurts, at(1, 20), 'from then on it hurts on the floor');
  assert.equal(SQUAD.hurts, at(1, 40));
});

// ------------------------------------------------------------ a real fight under it

/** Steps to tick `to` of the fight, or to the round's end; each(tick of the fight) after every tick. */
function stepTo(m, to, each) {
  while (clock(m) < to && m.phase === PHASE.FIGHT) {
    m.step(m.tick + 1, () => null);
    each(clock(m));
  }
}

test('a duel under water: on the floor it hurts from 1:20 and 200 HP are gone at 1:42.5, up on a roof nobody loses any', () => {
  const m = fight(MODE.SOLO, 1), [low, high] = m.fighters;
  const roof = m.map.boxes.map((b) => ({ x: b.c[0], z: b.c[2], y: b.c[1] + b.h[1] })).find((b) => b.y > 2 && b.y < 3);
  Object.assign(high.m.body, { x: roof.x, y: roof.y + 0.01, z: roof.z });
  putOn(m, at(1, 19));
  let first = -1, told = 0, gone = -1;
  stepTo(m, at(1, 50), (t) => {
    if (first < 0 && low.hp < 200) first = t;
    if (gone < 0 && !low.alive) gone = t;
    for (const e of m.events) if (e.kind === EV.HURT && e.victim === low.slot) { assert.equal(e.cause, C.CAUSE.ZONE); told += e.damage; }
    m.events.length = 0;
  });
  assert.ok(first >= at(1, 20) && first <= at(1, 20) + 8, `first harm at tick ${first}`);
  assert.ok(Math.abs(told + low.zoneHurt - 200) < 1e-6, `told once a second: ${told}, and the rest with the end`);
  assert.ok(Math.abs(gone - at(1, 42.5)) <= 10, `beaten by the water at tick ${gone}`);
  assert.equal(high.hp, 200, 'dry feet lose nothing');
});

test('the clock alone moves the water: with two left of eight it stands where it stands with all eight', () => {
  assert.equal(waterLevel.length, 2, 'a plan and a tick: nothing else goes in');
  assert.equal(waterOf.length, 2, 'the hall and the clock of its rounds');
  const seen = (beaten) => {
    const m = fight(MODE.SQUAD, 4), man = m.fighters[0], rows = [];
    for (const s of beaten) C.die(m.fighters[s]);
    for (const [from, to] of [[[0, 49.9], [0, 50.1]], [[1, 39.5], [1, 41.5]], [[2, 1.5], [2, 2.5]]]) {
      putOn(m, at(...from));
      stepTo(m, at(...to), (t) => rows.push([t, waterLevel(m.water, t), waterState(m.water, t, man.m.body.y), man.hp]));
    }
    return rows;
  };
  const eight = seen([]);
  assert.deepEqual(eight.map((r) => r[2]).filter((s, i, a) => s !== a[i - 1]), [WATER.WET, WATER.LOUD, WATER.HURT]);
  assert.ok(eight.at(-1)[3] < 200, 'it hurt him');
  assert.deepEqual(seen([2, 3, 4, 5, 6, 7]), eight);
});

test('the shared numbers are what this code makes', (t) => {
  if (!existsSync(FILE)) {
    t.skip('the Unity project\'s Goldens/Match is not in this tree');
    return;
  }
  assert.equal(readFileSync(FILE, 'utf8'), buildWaterVectors(), 'node match/test/water_vectors.mjs writes it again');
});
