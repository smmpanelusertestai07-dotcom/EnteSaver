// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/map_steps.mjs. THE LOW STEPS ROUND THE MAP'S PALLETS, AND RUNS
// OVER THEM: the match server's own (server/match/src/core/steps.js, motion.js, read only, imported by relative path), for
// the phone's map to have the very same ones (Core.Rules/Map/MapSteps.cs, Tests/Core.Rules/Motion/MapStepsTests.cs): a step
// on one side alone would pull a fighter back at every pallet of an online match.
//
//   node LoneWolfArena/Unity/Goldens/Match/map_steps.mjs > LoneWolfArena/Unity/Goldens/Match/map_steps.json
//
// THE FILE. boxes[]: a step's centre x, y, z, its half size x, y, z, and its X, Y and Z axis (single precision, every
// digit), in the world's order after the map's own boxes. runs[]: {thing, yaw, side, how, from, free, ticks, at}: a fighter set down
// FAR metres before the middle of a low thing (its x and z), `side` metres beside the line, the stick forward along `yaw`
// ("run", "sprint", "crouch", "slow": the stick at SLOW), and where he is after every tenth tick: x, y, z. Only runs with
// nothing else in their way are here. free: the ticks of the same run with the thing taken away, ticks: with it, up to
// LONG metres further on.
import CARGO from '../../../server/match/src/core/gen/map_cargo.js';
import { MAPS } from '../../../server/match/src/core/rules.js';
import { stepsOf } from '../../../server/match/src/core/steps.js';
import { World } from '../../../server/match/src/core/world.js';
import { Mover, MoveState, fighterNumbers, resetMove, setSprint, setStance, stepMove } from '../../../server/match/src/core/motion.js';
import { FIGHTER } from '../../../server/match/src/core/gen/weapons.js';

const N = fighterNumbers(FIGHTER), FAR = 2.4, LONG = 4.8, SETTLE = 40, SLOW = 0.5, MOST = 400;
const low = CARGO.boxes.filter((b) => stepsOf([b]).length > 0);

/** The run: null when he does not get to the far side. */
export function run(world, thing, yaw, side, how) {
  const mover = new Mover(world), m = new MoveState(), dx = -Math.sin(yaw), dz = -Math.cos(yaw);
  const from = [thing.c[0] - dx * FAR - dz * side, 0, thing.c[2] - dz * FAR + dx * side];
  resetMove(m, N, ...from, yaw);
  if (how === 'crouch') setStance(mover, m, N, 1, true);
  for (let i = 0; i < SETTLE; i++) stepMove(mover, m, N);
  const x0 = m.body.x, z0 = m.body.z, at = [];
  if (Math.hypot(x0 - from[0], z0 - from[2]) > 0.001 || !m.body.floor) return null;
  m.moveY = how === 'slow' ? SLOW : 1;
  for (let t = 1; t <= MOST; t++) {
    if (how === 'sprint') setSprint(m, true);
    stepMove(mover, m, N);
    if (t % 10 === 0) at.push([m.body.x, m.body.y, m.body.z]);
    if ((m.body.x - x0) * dx + (m.body.z - z0) * dz > LONG) return { from, ticks: t, at };
  }
  return null;
}

const runs = [];
const world = new World(MAPS[1], 1), raw = new World(CARGO, 1);
let stopped = 0;
for (const [i, thing] of low.entries()) {
  const free = new World({ ...CARGO, boxes: CARGO.boxes.filter((b) => b !== thing) }, 1);
  for (let a = 0; a < 16; a++) {
    for (const side of [-0.5, 0, 0.5]) {
      const yaw = Math.round((a * Math.PI / 8 + 0.05) * 1e4) / 1e4, how = ['run', 'sprint', 'crouch', 'slow'][(i + a + (side > 0 ? 2 : side < 0 ? 1 : 0)) % 4];
      const f = run(free, thing, yaw, side, how);
      if (!f) continue;
      const r = run(world, thing, yaw, side, how), before = run(raw, thing, yaw, side, how);
      if (!r) throw new Error(`stuck at ${thing.c} yaw ${yaw} side ${side} ${how}`);
      if (!before || before.ticks > f.ticks * 1.5) stopped++;
      runs.push({ thing: [thing.c[0], thing.c[2]], yaw, side, how, from: r.from, free: f.ticks, ticks: r.ticks, at: r.at });
    }
  }
}
const boxes = stepsOf(CARGO.boxes).map((b) => [...b.c, ...b.h, ...b.ax, ...b.ay, ...b.az]);
process.stderr.write(`${boxes.length} steps round ${low.length} things; ${runs.length} runs, ${stopped} of them held up or stopped without the steps; the slowest ${Math.max(...runs.map((r) => r.ticks / r.free)).toFixed(2)} times its free run\n`);
process.stdout.write(`${JSON.stringify({ made: 'node LoneWolfArena/Unity/Goldens/Match/map_steps.mjs (server/match: src/core/steps.js, motion.js)', boxes, runs })}\n`);
