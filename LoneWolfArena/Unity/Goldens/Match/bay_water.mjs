// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/bay_water.mjs. THE WATER OF THE BIG MAP as the match server has
// it (server/match/src/core/bay/water.js, imported by relative path), for the phone's own (Core.Rules/Bay/BayWater.cs) to be
// the very same: on one side alone a place would be dry in which a man drowns.
//
//   node LoneWolfArena/Unity/Goldens/Match/bay_water.mjs > LoneWolfArena/Unity/Goldens/Match/bay_water.json
//
// THE FILE. every: the seconds between two rows; river[k], canals[k]: their level at k * every seconds. seeds[]: {seed, order
// (the nine places as they break), breakAt[place], told[k] (how many of the order have been told), level[k][place] (null:
// dry)}: metres to the millimetre. goes: {kind: seconds after its place's break it goes} and loose: the second the loose
// things go. wade[]: [metres deep, pace, may sprint]. cost[]: [seconds in deep water, HP a second].
import { BANK1, BANK2, BayWater, DRY, costOf, mayRun, river, wade } from '../../../server/match/src/core/bay/water.js';
import { BAY_WORLD, CANALS, FIELDS } from '../../../server/match/src/core/bay/map.js';

const EVERY = 5, ROWS = 121, mm = (v) => (v === DRY ? null : Math.round(v * 1000) / 1000);
export function golden() {
  const at = Array.from({ length: ROWS }, (_, k) => k * EVERY), first = new BayWater(1);
  const seeds = [];
  for (let seed = 1; seed <= 40; seed++) {
    const w = new BayWater(seed);
    seeds.push({
      seed, order: w.order, breakAt: w.breakAt, told: at.map((t) => w.told(t)),
      level: at.map((t) => Array.from({ length: FIELDS }, (_, f) => mm(w.level(f, t)))),
    });
  }
  return {
    every: EVERY, river: at.map((t) => mm(river(t))), canals: at.map((t) => mm(first.level(CANALS, t))),
    goes: { gate: 0, bank1: BANK1, bank2: BANK2, bridge: BANK2 },
    loose: Math.round(first.goneAt[BAY_WORLD.groups.findIndex((g) => g.kind === 'loose')] * 1000) / 1000,
    wade: [0, 0.3, 0.45, 0.46, 0.9, 0.91, 1.4, 1.41, 3].map((d) => [d, wade(d), mayRun(d)]),
    cost: [0, 3, 3.01, 8, 8.01, 13, 13.01, 60].map((s) => [s, costOf(s)]), seeds,
  };
}
export const text = () => `${JSON.stringify(golden()).replace(/\{"seed"/g, '\n{"seed"')}\n`;
if (process.argv[1]?.endsWith('bay_water.mjs')) process.stdout.write(text());
