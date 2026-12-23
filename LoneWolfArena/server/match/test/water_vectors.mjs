// The numbers the match server and the phones are both held to about the water that rises (src/core/water.js; Unity:
// Core.Rules/WaterRules.cs): water.test.mjs checks that the file is what this makes, WaterRulesTests.cs reads it. From
// server/:
//   node match/test/water_vectors.mjs            writes Unity/Goldens/Match/water_rules.json
//
// THE FILE. plans: every hall's, for each clock. For each plan: levels, [tick, millionths of a metre, the next step,
// ticks to it]; states, [tick, height of the feet, depth, what the water does]; harm, [n, HP a second, HP of the n-th
// tick]. hall: COACH SHED's boxes (water_hall.mjs). A number that is no whole one is written as the 16 hex digits of its
// 64 bits, so that both sides are held to the last one. A seeded generator picks the feet: the same file every time.
import { writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { waterDamage, waterDepth, waterDps, waterLevel, waterNext, waterOf, waterState, waterWait } from '../src/core/water.js';
import { ROUND } from '../src/core/gen/weapons.js';
import { HALL, SHED } from './water_hall.mjs';

export const FILE = fileURLToPath(new URL('../../../Unity/Goldens/Match/water_rules.json', import.meta.url));

const view = new DataView(new ArrayBuffer(8));
function bits(v) {
  view.setFloat64(0, v);
  return view.getBigUint64(0).toString(16).padStart(16, '0');
}

/** A seeded generator of numbers in [0, 1) (mulberry32). */
function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function section(map, stage2, r) {
  const w = waterOf(map, stage2), edges = [0, ...w.ticks, w.hurts, w.full].flatMap((t) => [t - 1, t, t + 1]);
  const ticks = [...new Set([...edges, ...Array.from({ length: 240 }, (_, i) => i * 37)])].sort((a, b) => a - b);
  const levels = ticks.map((t) => [t, Math.round(waterLevel(w, t) * 1e6), waterNext(w, t), waterWait(w, t)]);
  const states = [];
  const state = (t, feet) => states.push([t, bits(feet), bits(waterDepth(waterLevel(w, t), feet)), waterState(w, t, feet)]);
  for (const t of edges) for (const feet of [0, -0.001, 0.001, 1, 1.0999999, 1.1, 1.1000001, 1.15, 1.2]) state(t, feet);
  for (let i = 0; i < 400; i++) {
    // feet anywhere from the floor to over the platform, held as a phone holds them (single precision) and as the room does
    const t = Math.floor(r() * (w.full + 600)), feet = r() * 1.4 - 0.05;
    state(t, i % 2 ? Math.fround(feet) : feet);
  }
  const harm = [1, 2, 599, 600, 601, 1199, 1200, 1201, 6600].map((n) => [n, waterDps(w, n), bits(waterDamage(w, n))]);
  return {
    plan: {
      map, stage2, ticks: w.ticks, um: w.um, full: w.full, hurts: w.hurts, top: bits(w.top),
      wet: bits(w.wet), loud: bits(w.loud), hurt: bits(w.hurt), dry: bits(w.dry), dps: w.dps, safe: w.safe.map(bits),
    },
    levels, states, harm,
  };
}

/** The file's text: one row on each line. */
export function buildWaterVectors() {
  const r = rng(20261223), rows = (list) => `[\n${list.map((x) => JSON.stringify(x)).join(',\n')}\n]`;
  const plans = [ROUND.STAGE2_S, ROUND.SQUAD_STAGE2_S].map((stage2) => {
    const s = section(SHED, stage2, r);
    return `{"plan":${JSON.stringify(s.plan)},\n"levels":${rows(s.levels)},\n"states":${rows(s.states)},\n"harm":${rows(s.harm)}}`;
  });
  return `{"what":"the water that rises: the match server's own numbers, for the phones' to match",
"made":"node LoneWolfArena/server/match/test/water_vectors.mjs (server/match/src/core/water.js)",
"plans":[
${plans.join(',\n')}
],
"hall_fields":["what","x","y","z","length","height","width","length's way x","y","z"],
"hall_unit":"whole ten-thousandths of a metre",
"hall":${rows(HALL.map(([what, ...n]) => [what, ...n.map((v) => Math.round(v * 1e4) + 0)]))}}
`;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  writeFileSync(FILE, buildWaterVectors());
  console.log('wrote Unity/Goldens/Match/water_rules.json');
}
