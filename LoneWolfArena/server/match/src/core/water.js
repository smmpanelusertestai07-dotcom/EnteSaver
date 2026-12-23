// THE WATER RISES: a hall's safe place that is no circle. A map may have a water plan: how high muddy water stands
// over the hall's floor (y 0) at which second of a fight, from what depth it hurts, and the level at which it stays,
// where only dry feet are safe. The round's clock alone moves it, never who or how many are left.
//
// Nobody is told the level. The room and every phone work it out from the round's clock, the same to the last bit
// (the game's own copy: Unity, Core.Rules/WaterRules.cs), so it is kept in whole numbers: ticks of the fight and
// millionths of a metre. The numbers both are held to: Unity/Goldens/Match/water_rules.json (test/water_vectors.mjs).
//
// Every function takes a plan that waterOf gave and a tick counted from the fight's start (rules.js fightStart).
import * as C from './combat.js';
import { DT } from './motion.js';

const HZ = Math.round(1 / DT);
const UM = 1e6;                        // millionths of a metre in a metre

/** What the water does to somebody (waterState): nothing, wet feet, loud splashing steps, harm. */
export const WATER = { DRY: 0, WET: 1, LOUD: 2, HURT: 3 };

/**
 * One plan. how: what is the same for every clock of the hall (WATERS). steps: [second of the fight, metres over the
 * floor], rising; between two of them the water rises evenly, after the last one it stands.
 */
function planOf(how, steps) {
  const ticks = steps.map(([s]) => Math.round(s * HZ)), um = steps.map(([, m]) => Math.round(m * UM));
  const w = { ...how, ticks, um, full: ticks.at(-1), top: um.at(-1) / UM, hurts: 0 };
  while (waterState(w, w.hurts, 0) !== WATER.HURT) w.hurts++;
  return Object.freeze(w);
}

/**
 * COACH SHED. Its platform and its two coaches stand 1.2 m high, one piece of 167 m2 in the middle of the hall that
 * nobody has farther than 4 s to: the water stops 5 cm under it, so that nothing lower is a place to wait on (four
 * wheel frames of 1.0 m stand in the lanes).
 *   wet, loud, hurt   m of water over the feet: from there on they are wet, their steps splash loud, HP go
 *   dry               m: at the final level this deep already costs HP
 *   dps               HP a second: the first 10 s in it, the next 10, then
 *   safe              [x, z, radius], m: a round place in the middle of what stays dry (where computer players go)
 */
const SHED = { wet: 0.02, loud: 0.45, hurt: 0.9, dry: 0.05, dps: [5, 10, 20], safe: [0, 0, 5] };

/** The halls with water, by their map's number: the plan for a stage 2 of 90 s and the one for 120 s (4 v 4). */
const WATERS = {
  2: {
    short: planOf(SHED, [[20, 0], [50, 0.45], [80, 0.9], [96.5, 1.15]]),
    long: planOf(SHED, [[20, 0], [60, 0.45], [100, 0.9], [122, 1.15]]),
  },
};

/** The water of a hall whose rounds have this stage 2 (s); null: a hall whose zone is the circle. */
export function waterOf(map, stage2) {
  const w = WATERS[map];
  return w ? (stage2 > 90 ? w.long : w.short) : null;
}

/** m over the hall's floor at this tick of the fight. */
export function waterLevel(w, tick) {
  const { ticks, um } = w;
  if (tick >= w.full) return w.top;
  let i = 0;
  while (tick >= ticks[i]) i++;
  if (i === 0) return um[0] / UM;
  const t = ticks[i - 1], m = um[i - 1];
  return (m + Math.floor((um[i] - m) * (tick - t) / (ticks[i] - t))) / UM;
}

/** m of water over feet at height `feet` (0 when they are over it). */
export function waterDepth(level, feet) {
  return Math.max(level - feet, 0);
}

/** What it does at this tick to somebody whose feet are at height `feet` (WATER). */
export function waterState(w, tick, feet) {
  const deep = waterDepth(waterLevel(w, tick), feet);
  if (deep >= (tick >= w.full ? w.dry : w.hurt)) return WATER.HURT;
  return deep >= w.loud ? WATER.LOUD : deep >= w.wet ? WATER.WET : WATER.DRY;
}

/** HP a second for somebody in his `n`-th tick in water that hurts, this round. */
export function waterDps(w, n) {
  return w.dps[n < 10 * HZ ? 0 : n < 20 * HZ ? 1 : 2];
}

/** The HP that tick costs him. */
export function waterDamage(w, n) {
  return waterDps(w, n) * DT;
}

/** The step the water has not reached yet at this tick (its place in the plan's steps); -1: it is full. */
export function waterNext(w, tick) {
  return tick >= w.full ? -1 : w.ticks.findIndex((t) => tick < t);
}

/** Ticks until then (0: it is full). */
export function waterWait(w, tick) {
  return tick >= w.full ? 0 : w.ticks[waterNext(w, tick)] - tick;
}

/** Whether feet at height `feet` are safe at the final level. */
export function waterDryAtTheEnd(w, feet) {
  return waterDepth(w.top, feet) < w.dry;
}

/**
 * One tick of match m's fight under water w (rules.js _zoneStep, for a hall with water): whoever stands too deep
 * loses HP, as outside the circle. `outside` counts his seconds in it, zoneHurt what his phone is still to be told.
 */
export function waterStep(m, w) {
  const tick = m.tick - m.fightStart;
  for (const f of m.fighters) {
    if (!f || !f.alive || waterState(w, tick, f.m.body.y) !== WATER.HURT) continue;
    f.outside += DT;
    const dealt = C.takeDamage(m, f, waterDamage(w, Math.round(f.outside * HZ)), C.ZONE.STORM, null, C.CAUSE.ZONE);
    if (dealt > 0) f.zoneHurt += dealt;
  }
}
