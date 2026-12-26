// The movement step (motion.js) against Godot 4.7's own CharacterBody3D, tick by tick: the arena
// lane's motion_vectors.json (the flat stage the Unity port replays too) and this lane's
// map_motion.json (CARGO CAGE's boxes, made by tools/match/make_match_data.gd). COACH SHED was never
// in the Godot game: its coach_motion.json is the phone's own movement (Unity/Assets/WolfArena/Tests/
// Net.Protocol/Match/MapExport.cs), so phone and server are held against each other there. Each run
// starts from its "first" row and gets the same inputs on the same ticks.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import COACH from '../src/core/gen/map_coach.js';
import { withSteps } from '../src/core/steps.js';
import { FIGHTER } from '../src/core/gen/weapons.js';
import { fighterNumbers, moveSpeed, MoveState } from '../src/core/motion.js';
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

// The same for COACH SHED's runs, measured on the recording at today's speeds: in these seven the phone and the room come to
// lie 1 to 10 mm apart for some ticks: these runs touch two edges at once; each side rests on another one. Six end less than
// 1 mm apart, platform_off 10 mm. Floor, stance and sprint are the same in all of them. The list never grows, in runs or in mm.
const COACH_EDGE_RUNS = {
  ramp_down: [0.005, 0.01],
  coach_door_frame: [0.005, 0.05],
  platform_off: [0.0101, 0.2],
  bins_jump: [0.005, 0.01],
  wheel_frame_jump: [0.005, 0.01],
  wander_4: [0.005, 0.2],
  wander_5: [0.005, 0.05],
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

/** Every run of a map's golden on that map: exact, or on the map's list of edge runs and within its limit there. */
function follows(g, world, edges) {
  let exact = 0;
  for (const run of g.runs) {
    const c = check(g, world, run);
    const limit = edges[run.name];
    if (!limit) {
      assert.equal(c.firstBad, -1, `${run.name}: ${c.why}`);
      exact++;
      continue;
    }
    assert.notEqual(c.firstBad, -1, `${run.name} now matches: take it off the list of edge runs`);
    assert.ok(c.maxP <= limit[0], `${run.name}: ${c.maxP} m apart`);
    assert.ok(c.maxV <= limit[1], `${run.name}: ${c.maxV} m/s apart`);
  }
  assert.equal(exact, g.runs.length - Object.keys(edges).length);
  for (const name of Object.keys(edges)) assert.ok(g.runs.some((r) => r.name === name), name);
}

test('CARGO CAGE runs: within 1 mm and 1 cm/s, the edge runs within their limits', () => {
  const g = loadGolden('map_motion.json');
  assert.ok(g.runs.length >= 23);
  follows(g, mapWorld(), EDGE_RUNS);
});

test('COACH SHED runs: where the phone\'s own movement goes, within the same limits', () => {
  const g = loadGolden('coach_motion.json');
  assert.ok(g.runs.length >= 28);
  follows(g, mapWorld(withSteps(COACH)), COACH_EDGE_RUNS);
  const limits = Object.values(COACH_EDGE_RUNS);
  assert.ok(limits.length <= 7 && limits.every(([m]) => m <= 0.0101), 'at most seven runs, at most 10 mm');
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

test('the stick: a light push walks, from 0.22 of the way he runs', () => {
  const N = fighterNumbers(FIGHTER), m = new MoveState();
  const at = (x, y) => { m.moveX = x; m.moveY = y; return moveSpeed(m, N); };
  assert.equal(at(0, 0.25), 4.05);
  assert.equal(at(0.25, 0), 4.05, 'to the side as well');
  assert.equal(at(0, 1), 4.05);
  assert.ok(Math.abs(at(0, 0.15) - 1.26) < 0.002, String(at(0, 0.15)));
  assert.ok(Math.abs(at(0, 0.2199) - 1.85) < 0.001, 'the fastest walk');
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
