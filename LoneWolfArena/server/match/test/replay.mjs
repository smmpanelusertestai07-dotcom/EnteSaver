// Replays the movement goldens (the Godot game's, and the phone's own for its later maps) with the
// room's motion.js (test/motion.test.mjs and the tools that look into a run).
import { readFileSync } from 'node:fs';
import { World } from '../src/core/world.js';
import {
  Mover, MoveState, fighterNumbers, setSprint, doJump, toggleCrouch, toggleProne, stepMove, STAND,
} from '../src/core/motion.js';
import { FIGHTER } from '../src/core/gen/weapons.js';
import MAP from '../src/core/gen/map_cargo.js';

export const N = fighterNumbers({ ...FIGHTER, WALK_DEFLECT: 0.45, ...loadGolden('motion_vectors.json').constants })   // the speeds of the day they were recorded;

export function loadGolden(name) {
  return JSON.parse(readFileSync(new URL(`./goldens/${name}`, import.meta.url), 'utf8'));
}

/** The arena lane's flat stage as a world (boxes not turned). */
export function stageWorld(golden) {
  const boxes = golden.stage.map((s) => ({
    c: s.center, h: s.size.map((v) => v * 0.5), ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1],
  }));
  return new World({ boxes, barriers: [], map_rect: [-100, -100, 200, 200] }, 1);
}

/** A map's list as a world (the first arena's when none is named), its barriers down. */
export function mapWorld(map = MAP) {
  return new World(map, 1);
}

/**
 * Replays one run from its "first" row: one idle tick (the generators' await order), then each
 * tick's inputs and the step. Returns the rows the room computes, as the golden's columns.
 */
export function replay(world, golden, run) {
  const n = golden.constants ? fighterNumbers({ ...FIGHTER, WALK_DEFLECT: 0.45, ...golden.constants }) : N;     // (at the speeds it was recorded with)
  const cols = golden.row_columns;
  const at = (row, name) => row[cols.indexOf(name)];
  const mover = new Mover(world);
  const m = new MoveState();
  const b = m.body;
  const first = run.first;
  b.place(at(first, 'x'), at(first, 'y'), at(first, 'z'));
  b.vx = Math.fround(at(first, 'vx')); b.vy = Math.fround(at(first, 'vy')); b.vz = Math.fround(at(first, 'vz'));
  b.floor = at(first, 'floor') === 1;
  if (cols.includes('fnx')) {
    b.fnx = Math.fround(at(first, 'fnx')); b.fny = Math.fround(at(first, 'fny')); b.fnz = Math.fround(at(first, 'fnz'));
  } else if (b.floor) {
    b.fnx = 0; b.fny = 1; b.fnz = 0;
  }
  m.stance = at(first, 'stance');
  if (m.stance !== STAND) throw new Error('a run must start standing');
  m.sprinting = at(first, 'sprint') === 1;
  m.yaw = run.yaw;
  m.peakY = b.y;
  m.wasAir = !b.floor;
  stepMove(mover, m, n);              // the idle tick between "first" and tick 0
  const out = [];
  for (let t = 0; t < run.ticks.length; t++) {
    for (const e of run.inputs) {
      if (e[0] !== t) continue;
      switch (e[1]) {
        case 'move': m.moveX = e[2]; m.moveY = e[3]; break;
        case 'sprint': setSprint(m, e[2] !== 0); break;
        case 'jump': doJump(m); break;
        case 'crouch': toggleCrouch(mover, m, n); break;
        case 'prone': toggleProne(mover, m, n); break;
        case 'yaw': m.yaw = e[2]; break;
        default: throw new Error(`unknown input ${e[1]}`);
      }
    }
    stepMove(mover, m, n);
    const row = { x: b.x, y: b.y, z: b.z, vx: b.vx, vy: b.vy, vz: b.vz, floor: b.floor ? 1 : 0,
      fnx: b.floor ? b.fnx : 0, fny: b.floor ? b.fny : 0, fnz: b.floor ? b.fnz : 0,
      stance: m.stance, sprint: m.sprinting ? 1 : 0 };
    out.push(cols.map((c) => row[c]));
  }
  return out;
}

/** The largest position and velocity differences of a replay, and where they first exceed the limits. */
export function compare(golden, run, rows, posTol = 0.001, velTol = 0.01) {
  const cols = golden.row_columns;
  const ix = ['x', 'y', 'z'].map((c) => cols.indexOf(c));
  const iv = ['vx', 'vy', 'vz'].map((c) => cols.indexOf(c));
  const others = ['floor', 'stance', 'sprint'].map((c) => cols.indexOf(c));
  let maxP = 0, maxV = 0, firstBad = -1, why = '';
  for (let t = 0; t < rows.length; t++) {
    const g = run.ticks[t], r = rows[t];
    let dp = 0, dv = 0;
    for (const i of ix) dp = Math.max(dp, Math.abs(g[i] - r[i]));
    for (const i of iv) dv = Math.max(dv, Math.abs(g[i] - r[i]));
    maxP = Math.max(maxP, dp); maxV = Math.max(maxV, dv);
    let flags = true;
    for (const i of others) if (g[i] !== r[i]) flags = false;
    if (firstBad < 0 && (dp > posTol || dv > velTol || !flags)) {
      firstBad = t;
      why = `tick ${t}: golden ${JSON.stringify(g)} room ${JSON.stringify(r.map((v) => +Number(v).toFixed(6)))}`;
    }
  }
  return { maxP, maxV, firstBad, why };
}
