// THE WATER of the big map: a pure function of (seed, seconds since the fight began). The river rises by the clock; the nine
// places break one after the other, each told 45 s before; what stands in the way (a gate, the banks, the bridges, loose
// crates) goes with it; whoever stands in deep water is slower and then loses HP. The phone's own half is Core.Rules/Bay/
// BayWater.cs, the same draw and the same numbers: Unity/Goldens/Match/bay_water.json holds both.
// On the server the seed is the room's own and is never sent: a phone hears the order only as far as it has been told.
import { BAY_WORLD, CANALS, FIELDS, RIVER } from './map.js';

export const KNEE = 0.45, HIP = 0.9, CHEST = 1.4;                 // m deep
export const WARN = 45, FILL = 0.17, FILL_LAST = 0.10;            // s before a break; m a second
export const BANK1 = 20, BANK2 = 40, LOOSE = 8.5;                 // s after a break; m of the river
export const WET_FREE = 3;                                        // s in deep water that cost nothing
export const FLOOR = 2, CANAL = 5, DRY = -100;
export const BREAKS = [180, 180, 255, 255, 315, 315, 375, 420, 465];
const T = [0, 105, 135, 180, 210, 255, 280, 360, 390, 545, 565];
const Y = [0.75, 0.75, 3.5, 3.5, 5.9, 5.9, 7.4, 7.4, 9.9, 9.9, 14];
export const ENDS = 600, RISE = 0.3;                              // s: from here on it rises, m a second, until nothing is left
/** The fight is over by then at the latest: every roof has been under water for so long that nobody can live. */
export const LAST_S = 660;

/** The phones' random numbers (Core/Godot/Pcg32.cs: a generator seeded with `seed`), for what both sides must draw alike. */
export function pcg32(seed) {
  const M = (1n << 64n) - 1n, inc = ((1442695040888963407n << 1n) | 1n) & M;
  let s = 0n;
  const next = () => {
    const old = s;
    s = (old * 6364136223846793005n + inc) & M;
    const x = Number((((old >> 18n) ^ old) >> 27n) & 0xffffffffn), r = Number(old >> 59n);
    return ((x >>> r) | (x << (-r & 31))) >>> 0;
  };
  next();
  s = (s + (BigInt(seed) & M)) & M;
  next();
  return next;
}

/** The nine places in the order they break: the last three a row or a column, the last two of them neighbours. */
export function orderOf(seed) {
  const u = pcg32(seed), line = u() % 6, at = u() % 3;
  const of = (i) => (line < 3 ? line * 3 + i : i * 3 + line - 3);
  const second = at === 1 ? (u() % 2 === 0 ? 0 : 2) : 1;
  const last = [of(3 - at - second), of(second), of(at)];
  const first = Array.from({ length: FIELDS }, (_, f) => f).filter((f) => !last.includes(f));
  for (let i = 5; i > 0; i--) {
    const j = u() % (i + 1);
    [first[i], first[j]] = [first[j], first[i]];
  }
  return [...first, ...last];
}

/**
 * The same draw, but where the last three lie at an edge those farthest from them go first: so every place that is still dry
 * has a dry way to the last ones, and nobody sits on an island whose turn comes.
 */
export function fairOf(order) {
  const row = Math.floor(order[6] / 3) === Math.floor(order[7] / 3), line = (f) => (row ? Math.floor(f / 3) : f % 3);
  const far = 2 - line(order[8]), first = order.slice(0, 6);
  if (far === 1) return order;
  return [...first.filter((f) => line(f) === far), ...first.filter((f) => line(f) !== far), ...order.slice(6)];
}

/** The river's level at t. */
export function river(t) {
  for (let i = 1; i < T.length; i++) if (t < T[i]) return Y[i - 1] + ((Y[i] - Y[i - 1]) * Math.max(0, t - T[i - 1])) / (T[i] - T[i - 1]);
  return Y[Y.length - 1] + Math.max(0, t - ENDS) * RISE;             // (the last roof goes too)
}

const looseAt = (() => {
  for (let i = 1; i < T.length; i++) if (Y[i] > LOOSE) return T[i - 1] + ((LOOSE - Y[i - 1]) / (Y[i] - Y[i - 1])) * (T[i] - T[i - 1]);
  return Infinity;
})();

export class BayWater {
  /** The water of a match: no dry place is ever cut off. */
  static fair(seed) {
    return new BayWater(seed, BAY_WORLD.groups, fairOf(orderOf(seed)));
  }

  /** @param {number|bigint} seed  @param {object[]} groups  what goes away ({kind, a, b}: map.js)  @param {number[]} order */
  constructor(seed, groups = BAY_WORLD.groups, order = orderOf(seed)) {
    this.order = order;
    this.breakAt = new Array(FIELDS).fill(0);
    this.order.forEach((f, i) => { this.breakAt[f] = BREAKS[i]; });
    /** When each group of the map goes; Infinity: never. */
    this.goneAt = groups.map(({ kind, a, b }) => {
      const first = Math.min(a >= 0 ? this.breakAt[a] : Infinity, b >= 0 ? this.breakAt[b] : Infinity);
      return kind === 'gate' ? first : kind === 'bank1' ? first + BANK1 : kind === 'bank2' || kind === 'bridge' ? first + BANK2 : kind === 'loose' ? looseAt : Infinity;
    });
  }

  /** The level in a region (map.js regionAt) at t; DRY where there is no water. */
  level(region, t) {
    if (region === RIVER) return river(t);
    if (region === CANALS) return Math.max(CANAL, river(t));
    const since = t - this.breakAt[region];
    return since < 0 ? DRY : Math.min(river(t), FLOOR + since * (region === this.order[8] ? FILL_LAST : FILL));
  }

  /** How many of the order have been told at t. */
  told(t) {
    let n = 0;
    while (n < FIELDS && t >= BREAKS[n] - WARN) n++;
    return n;
  }
}

/** A man's pace in water this deep, as a factor. */
export const wade = (depth) => (depth <= KNEE ? 1 : depth <= HIP ? 0.85 : depth <= CHEST ? 0.7 : 0.4);
/** ... and whether he may sprint in it. */
export const mayRun = (depth) => depth <= HIP;
/** HP a second after `wet` seconds in deep water. */
export const costOf = (wet) => (wet <= WET_FREE ? 0 : wet <= WET_FREE + 5 ? 5 : wet <= WET_FREE + 10 ? 10 : 20);
/** Those seconds after dt more: they grow in deep water and go twice as fast out of it. */
export const wetAfter = (wet, depth, dt) => (depth <= HIP ? Math.max(0, wet - 2 * dt) : wet + dt);
