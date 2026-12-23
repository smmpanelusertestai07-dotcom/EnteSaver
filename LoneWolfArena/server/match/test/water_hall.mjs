// COACH SHED as its solid boxes, and what a body can do in it: where it can stand and get to, what stays dry at a
// level of the water, and how long the way there is. All of it with the match server's own world and mover (world.js,
// motion.js). For water.test.mjs, water_hall.test.mjs and water_vectors.mjs.
import { World } from '../src/core/world.js';
import { Match } from '../src/core/rules.js';
import { waterOf, waterStep } from '../src/core/water.js';
import { Mover, MoveState, doJump, fighterNumbers, resetMove, setSprint, stepMove } from '../src/core/motion.js';
import { PHASE } from '../src/core/codec.js';
import { FIGHTER } from '../src/core/gen/weapons.js';

const N = fighterNumbers(FIGHTER);

/** COACH SHED's number among the maps. */
export const SHED = 2;

/** The match's rules with that hall's water in the circle's place, on whatever map the match is played. */
export class Flooded extends Match {
  constructor(config) {
    super(config);
    this.water = waterOf(SHED, this.stage2);
  }

  _zoneStep() {
    waterStep(this, this.water);
  }
}

/** Such a match of two teams at the first tick of its first fight. */
export function fight(mode, perTeam, map = 1) {
  const players = Array.from({ length: perTeam * 2 }, (_, slot) => ({ slot, team: slot % 2 }));
  const m = new Flooded({ mode, map, teams: 2, maxPlayers: perTeam * 2, players, rules: null, seed: 42 });
  m.begin(0);
  while (m.phase === PHASE.PREP) m.step(m.tick + 1, () => null);
  return m;
}

/** The tick of the fight. */
export const clock = (m) => m.tick - m.fightStart;

/** The fight's clock put on to tick t. */
export function putOn(m, t) {
  const by = t - clock(m);
  m.fightStart -= by;
  m.phaseEnd -= by;
}

/**
 * Side A's boxes and the two that lie across the middle: what it is, its middle, its size (along its length, up,
 * across), and the way its length points where that is not +x (the ramps). Metres; x and z in the game's own space.
 */
const HALF = [
  ['floor', 0, -1, 0, 42, 2, 28],
  ['floor', -24, -1, 11, 6.4, 2, 6],
  ['wall', 0, 4.5, -14.2, 42.4, 9, 0.4],
  ['wall', -21.2, 4.5, -3, 0.4, 9, 22],
  ['lintel', -21.2, 6.8, 11, 0.4, 4.4, 6],
  ['wall', -27.2, 2.3, 11, 0.4, 4.6, 6.8],
  ['wall', -24, 2.3, 7.8, 6, 4.6, 0.4],
  ['wall', -24, 2.3, 14.2, 6, 4.6, 0.4],
  ['roof', -24, 4.75, 11, 6.4, 0.3, 6.8],
  ['platform', 0, 0.6, 0, 20, 1.2, 5.2],
  ['ramp', -10.63, -0.853, 1.1, 2.864, 3.2, 3, 0.908, 0.4191, 0],
  ['coachfloor', -2.5, 0.6, 4.3, 15, 1.2, 3.4],
  ['coachroof', -5.5, 3.9, 4.3, 9, 0.6, 3.4],
  ['coachwall', -9.2, 2.4, 2.7, 1.6, 2.4, 0.2],
  ['coachwall', -7.5, 3.45, 2.7, 1.8, 0.3, 0.2],
  ['coachwall', -3.8, 2.4, 2.7, 5.6, 2.4, 0.2],
  ['coachwall', -9.1, 2.4, 5.9, 1.8, 2.4, 0.2],
  ['coachwall', -7.4, 1.7, 5.9, 1.6, 1, 0.2],
  ['coachwall', -7.4, 3.35, 5.9, 1.6, 0.5, 0.2],
  ['coachwall', -5, 2.4, 5.9, 3.2, 2.4, 0.2],
  ['coachwall', -2.5, 3.45, 5.9, 1.8, 0.3, 0.2],
  ['coachwall', -1.3, 2.4, 5.9, 0.6, 2.4, 0.2],
  ['coachwall', -9.9, 2.4, 4.3, 0.2, 2.4, 3],
  ['coachwall', -1.1, 2.4, 3.1, 0.2, 2.4, 0.6],
  ['coachwall', -1.1, 2.4, 5.5, 0.2, 2.4, 0.6],
  ['coachwall', -1.1, 3.45, 4.3, 0.2, 0.3, 1.8],
  ['partition', -5.2, 2.4, 3.55, 0.5, 2.4, 1.5],
  ['ramp', -2.5, -0.853, 6.63, 2.864, 3.2, 1.8, 0, 0.4191, -0.908],
  ['bin', -20.4, 1.2, -3.4, 1.2, 2.4, 1.2],
  ['step', -19.2, 0.6, -3.4, 1.2, 1.2, 1.2],
  ['high', -17.95, 1.3, -12.8, 6.1, 2.6, 2.4],
  ['high', -16.4, 1.3, 1.9, 2.4, 2.6, 4.6],
  ['high', -5.5, 2.6, -1, 1, 2.8, 3.2],
  ['low', -8.2, 1.7, -1.8, 2, 1, 1],
  ['low', 2.4, 1.7, 5.2, 3, 1, 1.2],
  ['high', -11.4, 1.2, 9.7, 1.2, 2.4, 3],
  ['high', -3.8, 1.2, 12, 1.6, 2.4, 4],
  ['high', -12.4, 1.2, -6.8, 1.2, 2.4, 4.2],
  ['frame', -6.2, 0.5, -9.4, 2.4, 1, 3.4],
  ['frame', -1, 0.5, -12.2, 3.4, 1, 2.4],
];

/** Every box: side A's, each followed by side B's, which is the same one turned half around the middle. */
export const HALL = HALF.flatMap(([what, x, y, z, l, h, w, ax = 1, ay = 0, az = 0]) => {
  const a = [what, x, y, z, l, h, w, ax, ay, az];
  return x === 0 && z === 0 ? [a] : [a, [what, 0 - x, y, 0 - z, l, h, w, 0 - ax, ay, 0 - az]];
});

/** The hall as the match server holds a map. change: a box (a row of HALL) as it shall be, or null: left out. */
export function hallMap(change = (box) => box) {
  const boxes = HALL.map((box) => change(box)).filter(Boolean).map(([, x, y, z, l, h, w, ax, ay, az]) => {
    // up: square to the length, as near to straight up as it goes; across: square to both
    const n = Math.hypot(ax * ay, 1 - ay * ay, az * ay), u = [-ax * ay / n, (1 - ay * ay) / n, -az * ay / n];
    return {
      c: [x, y, z], h: [l / 2, h / 2, w / 2], ax: [ax, ay, az], ay: u,
      az: [ay * u[2] - az * u[1], az * u[0] - ax * u[2], ax * u[1] - ay * u[0]],
    };
  });
  return {
    map_name: 'COACH SHED', constants: { HX: 21, HZ: 14 }, map_rect: [-28, -15, 56, 30],
    spawn_a: [-24, 0, 11], spawn_a_yaw: -Math.PI / 2, spawn_b: [24, 0, -11], spawn_b_yaw: Math.PI / 2,
    zone_center: [0, 0, 0], zone_start_radius: 47, obstacles: [], boxes, barriers: [],
  };
}

export const CELL = 0.5;               // m between two places that are tried
export const CLIMB = 1.5;              // m that jumping on the spot gets a body up, at most (water_hall.test.mjs tries it)
const LEAP = 3.6;                      // m from one place to another, at most, that a running jump is tried over
const NEAR = [[1, 0], [-1, 0], [0, 1], [0, -1]];
const middle = (i) => (i + 0.5) * CELL;
const key = (i, j, k) => ((i + 64) * 128 + j + 64) * 8 + k;

const inside = (map, x, y, z) => map.boxes.some((b) => {
  const p = [x - b.c[0], y - b.c[1], z - b.c[2]];
  return [b.ax, b.ay, b.az].every((a, k) => Math.abs(p[0] * a[0] + p[1] * a[1] + p[2] * a[2]) < b.h[k]);
});

/** One body and the world it moves in. */
export class Walker {
  constructor(map) {
    this.mover = new Mover(new World(map, 1));
    this.m = new MoveState();
  }

  put(x, y, z) {
    resetMove(this.m, N, x, y + 0.02, z, 0);
  }

  /** One tick: sprinting towards (x, z), or standing still; `hop`: it jumps. */
  step(x = null, z = 0, hop = false) {
    const m = this.m;
    m.moveX = 0;
    m.moveY = x === null ? 0 : 1;
    if (x !== null) m.yaw = Math.atan2(m.body.x - x, m.body.z - z);
    setSprint(m, x !== null);
    if (hop) doJump(m);
    stepMove(this.mover, m, N);
  }

  /** Whether a body put down there stays there, on its feet. */
  stands(x, y, z) {
    this.put(x, y, z);
    for (let i = 0; i < 4; i++) this.step();
    const b = this.m.body;
    return b.floor && Math.abs(b.y - y) < 0.05 && Math.hypot(b.x - x, b.z - z) < 0.03;
  }

  /** Whether a running jump from place p gets a body up on place q's box: jumps of many lengths, some with a hop at its edge. */
  leaps(p, q) {
    const b = this.m.body;
    for (const at of [2, 5, 8, 11, 14]) for (const hops of [false, true]) {
      this.put(p.x, p.y, p.z);
      for (let n = 0; n < 60 && b.y > p.y - 0.3; n++) {
        const near = Math.hypot(q.x - b.x, q.z - b.z) < 0.1;
        this.step(near ? null : q.x, q.z, n === at || (hops && n > at + 6 && b.floor && b.y > p.y + 0.3));
        if (n > at + 6 && b.floor && Math.abs(b.y - q.y) < 0.04) return true;
      }
    }
    return false;
  }

  /** Ticks from the first place of `path` to its last, a runner's who hops where something is in his way; null: never. */
  run(path) {
    const b = this.m.body;
    this.put(path[0][0], path[0][1], path[0][2]);
    for (let i = 0; i < 3; i++) this.step();
    let k = 0;
    for (let n = 0; n < 900; n++) {
      while (k < path.length - 1 && Math.hypot(path[k][0] - b.x, path[k][2] - b.z) < 0.9) k++;
      const [x, y, z] = path[k];
      if (k === path.length - 1 && Math.hypot(x - b.x, z - b.z) < 0.5 && b.floor && Math.abs(b.y - y) < 0.1) return n;
      this.step(x, z, b.floor && n > 6 && Math.hypot(b.vx, b.vz) < 2);
    }
    return null;
  }
}

/**
 * Every place of the hall (one each CELL metres) where a body can stand and that somebody can get to from the start
 * rooms: key -> { i, j, k, x, y, z }.
 */
export function ground(map) {
  const walker = new Walker(map), found = new Map(), all = new Map();
  for (let i = -56; i < 56; i++) for (let j = -30; j < 30; j++) {
    const x = middle(i), z = middle(j), tops = new Set();
    for (const b of map.boxes) {
      const y = b.c[1] + (b.h[1] - b.ay[0] * (x - b.c[0]) - b.ay[2] * (z - b.c[2])) / b.ay[1];      // its top face there
      const p = [x - b.c[0], y - b.c[1], z - b.c[2]];
      if (y > -0.01 && y < 4 && [[b.ax, 0], [b.az, 2]].every(([a, e]) => Math.abs(p[0] * a[0] + p[1] * a[1] + p[2] * a[2]) < b.h[e])) tops.add(Math.round(y * 1000) / 1000);
    }
    let k = 0;
    for (const y of [...tops].sort((a, b) => a - b)) {
      if ([0.1, 0.9, 1.7].some((up) => inside(map, x, y + up, z)) || !walker.stands(x, y, z)) continue;
      all.set(key(i, j, k), { i, j, k, x, y, z });
      k++;
    }
  }
  let open = [...all.values()].filter((p) => Math.abs(p.x) > 22 && p.y < 0.1);
  while (open.length) {
    for (const p of open) found.set(key(p.i, p.j, p.k), p);
    while (open.length) {
      const p = open.pop();
      for (const q of around(all, p)) {
        if (q.y - p.y > CLIMB || found.has(key(q.i, q.j, q.k))) continue;
        found.set(key(q.i, q.j, q.k), q);
        open.push(q);
      }
    }
    // what is still out of reach on foot: the tops that a running jump gets to from somewhere high enough
    const from = [...found.values()].filter((p) => p.y > 0.5);
    for (const top of pieces(all, (p) => !found.has(key(p.i, p.j, p.k)) && p.y < 4)) {
      const near = from.flatMap((p) => {
        const q = top.reduce((a, b) => (Math.hypot(b.x - p.x, b.z - p.z) < Math.hypot(a.x - p.x, a.z - p.z) ? b : a));
        return q.y - p.y <= CLIMB && Math.hypot(q.x - p.x, q.z - p.z) < LEAP ? [[p, q]] : [];
      });
      if (near.some(([p, q]) => walker.leaps(p, q))) open.push(top[0]);
    }
  }
  return found;
}

function* around(places, p, ways = NEAR) {
  for (const [a, b] of ways) for (let k = 0; k < 8; k++) {
    const q = places.get(key(p.i + a, p.j + b, k));
    if (q) yield q;
  }
}

/** The places that `keep` lets through, in pieces that hang together, the largest first. */
export function pieces(places, keep) {
  const left = new Set([...places.values()].filter(keep)), out = [];
  for (const first of left) {
    const piece = [], open = [first];
    left.delete(first);
    while (open.length) {
      const p = open.pop();
      piece.push(p);
      for (const q of around(places, p)) if (left.has(q) && Math.abs(q.y - p.y) <= CLIMB) { left.delete(q); open.push(q); }
    }
    out.push(piece);
  }
  return out.sort((a, b) => b.length - a.length);
}

/** For each place the next one on its shortest way to `goal` (places), and the metres to it. */
export function waysTo(places, goal) {
  const next = new Map(), far = new Map(goal.map((p) => [p, 0]));
  let edge = [...goal];
  while (edge.length) {
    const then = new Set();
    for (const p of edge) for (const q of around(places, p, [...NEAR, [1, 1], [1, -1], [-1, 1], [-1, -1]])) {
      if (p.y - q.y > 1.25) continue;
      // (a corner is not cut: both places beside a slanting step are there)
      if (q.i !== p.i && q.j !== p.j && ![[q.i, p.j], [p.i, q.j]].every(([i, j]) => [0, 1, 2].some((k) => places.has(key(i, j, k))))) continue;
      const m = far.get(p) + Math.hypot(q.x - p.x, q.z - p.z) + (p.y - q.y > 0.35 ? 1.5 : 0);           // (a hop costs time)
      if (m < (far.get(q) ?? Infinity) - 1e-9) { far.set(q, m); next.set(q, p); then.add(q); }
    }
    edge = [...then];
  }
  return { next, far };
}
