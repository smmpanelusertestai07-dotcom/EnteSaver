// The movement step (motion.js) against Godot 4.7's own CharacterBody3D, tick by tick: the arena
// lane's motion_vectors.json (the flat stage the Unity port replays too) and this lane's
// map_motion.json (CARGO CAGE's boxes, made by tools/match/make_match_data.gd). Each run starts
// from its "first" row and gets the same inputs on the same ticks.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { compare, loadGolden, mapWorld, replay, stageWorld } from './replay.mjs';

const POS = 0.001; // m
const VEL = 0.01; // m/s

// Map runs that part from Godot where the capsule rides a box's edge or corner: there the engine's
// own rounding (single precision in its contact and recovery steps) tips a touch one way or the
// other, and the paths drift apart by up to a few centimetres. The largest difference each may
// show; a run on this list that starts to match must come off it.
const EDGE_RUNS = {
  ramp_west_across: [0.005, 0.05],
  lean_north: [0.005, 0.2],
  lean_south: [0.005, 0.1],
  pallet_low: [0.005, 0.05],
  pallet_cross: [0.05, 0.2],
  wander_2: [0.005, 0.05],
  wander_7: [0.005, 0.1],
};

function check(golden, world, run) {
  const rows = replay(world, golden, run);
  assert.equal(rows.length, run.ticks.length, run.name);
  return compare(golden, run, rows, POS, VEL);
}

test('the arena lane\'s motion vectors: every run, every tick, within 1 mm and 1 cm/s', () => {
  const g = loadGolden('motion_vectors.json');
  const world = stageWorld(g);
  assert.ok(g.runs.length >= 29);
  for (const run of g.runs) {
    const c = check(g, world, run);
    assert.equal(c.firstBad, -1, `${run.name}: ${c.why}`);
  }
});

test('CARGO CAGE runs: within 1 mm and 1 cm/s, the edge runs within their limits', () => {
  const g = loadGolden('map_motion.json');
  const world = mapWorld();
  assert.ok(g.runs.length >= 23);
  let exact = 0;
  for (const run of g.runs) {
    const c = check(g, world, run);
    const limit = EDGE_RUNS[run.name];
    if (!limit) {
      assert.equal(c.firstBad, -1, `${run.name}: ${c.why}`);
      exact++;
      continue;
    }
    assert.notEqual(c.firstBad, -1, `${run.name} now matches: take it off EDGE_RUNS`);
    assert.ok(c.maxP <= limit[0], `${run.name}: ${c.maxP} m apart`);
    assert.ok(c.maxV <= limit[1], `${run.name}: ${c.maxV} m/s apart`);
  }
  assert.equal(exact, g.runs.length - Object.keys(EDGE_RUNS).length);
  for (const name of Object.keys(EDGE_RUNS)) assert.ok(g.runs.some((r) => r.name === name), name);
});

test('the copy of the arena lane\'s vectors is the file itself (when both are in this tree)', (t) => {
  const theirs = new URL('../../../Unity/Goldens/Arena/motion_vectors.json', import.meta.url);
  if (!existsSync(theirs)) {
    t.skip('the Unity project\'s Goldens/Arena is not in this tree');
    return;
  }
  const ours = new URL('./goldens/motion_vectors.json', import.meta.url);
  assert.ok(readFileSync(ours).equals(readFileSync(theirs)), 'copy test/goldens/motion_vectors.json again');
});

test('a run replays the same twice (no state leaks between steps or worlds)', () => {
  const g = loadGolden('map_motion.json');
  const world = mapWorld();
  const run = g.runs.find((r) => r.name === 'wander_3');
  const a = replay(world, g, run);
  replay(world, g, g.runs.find((r) => r.name === 'pallet_cross'));
  const b = replay(world, g, run);
  assert.deepEqual(a, b);
});
