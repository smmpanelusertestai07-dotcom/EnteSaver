// Fighters' bodies as solids on the room (design/MATCH_SERVER.txt BODIES): fighter.gd's rules around
// its move_and_slide that keep a body out of the map, the shield walls and the other fighters. The
// movement step (motion.js) moves one upright capsule exactly as Godot does; these run around it:
//   parts       the capsule's axis, and prone the three pads of the lying body (fighter.gd PRONE_PADS:
//               the head and the arms with the gun, the hips, the legs) laid along its body yaw and
//               leaning with the floor under it (fighter.gd _tilt_for), so a slope never digs in
//   planStance  where a stance's body fits (set_stance): moved sideways out of what it overlaps, at
//               most NUDGE_MAX and never through a wall; lying down, turned off its facing if it must
//               (PRONE_TURNS, the nearest first); none: the stance change is refused (a knock: the
//               body falls further out, FORCE_REACH). A nudged body stops there: with the tick's
//               move from a stop it stays within one tick of a sprint (the room never moves a body
//               faster, but for a knock with no room at hand)
//   turnProne   prone, the lying body turns toward the aim at PRONE_TURN_RATE, as far as it fits
//   padsBack    the pads are not in the engine's step: what the step's move made of a pad's overlap
//               with the map or a wall is taken back along the move (fighter.gd's pads are swept
//               with its body and stop it the same way: a low ceiling, a wall the head meets)
//   keepApart   after a fighter's move (_keep_apart): what its move made of an overlap with another
//               is taken back at once, flat against another's side (a body is a wall: nobody climbs
//               it), along the way out on top of it or under it; back along the move where that is
//               blocked; an overlap it did not make eases out at half its depth a tick, at most
//               SOFT_PUSH; the velocity into the other goes; every push is swept against the map
//   keepOut     after that (_keep_out_of_room): out of anything of the map or a wall the body is in by
//               more than FIT_SLOP (a rounding of the step, a pad brushing what the capsule passed),
//               never across a wall
// A pad that touches the map from above (its way out within FLOOR_MAX of straight up: a stair, a
// curb, the foot or the crest of a ramp) rests on it: the floor under the lying body is the
// capsule's (the step holds it there), so such a touch neither pushes, stops a move or a turn, nor
// counts as inside (a push off it would lift the body for the step's snap to pull it straight back
// down: on a slope a creep downhill, tick by tick; at the foot of a ramp a hop).
// A move state here carries, besides motion.js's: bodyYaw (the way the lying body lies), salt (a
// number of its own: the side it takes off a body it is right on top of) and pushes (a count of the
// times these moved it): initBody. The lean comes from the floor normal as YOUR STATE carries it
// (to 1/32767), so a phone predicting its own fighter leans it exactly as the room does.
// The room and a phone predicting its own fighter run the same three: initBody, fitStance (its
// mover's fit) and moveBody (the step with these around it).
// Arithmetic as motion.js's (square roots of sums, cos and sin in single precision) so a port can
// match it to the bit.
//
// Nothing here allocates on a tick.

import { LAYER_WORLD, LAYER_SHIELD, capsuleBoxContacts } from './world.js';
import { FLOOR_MAX, stepMove } from './motion.js';
import { q } from './codec.js';

const f32 = Math.fround;
const MASK = LAYER_WORLD | LAYER_SHIELD;
const PRONE = 2;

// fighter.gd's numbers (by name)
export const PRONE_PAD_R = 0.28;
export const PRONE_PADS = [[0.25, 0.30, -0.37], [-0.02, 0.30, 0.44], [0.03, 0.30, 0.93]];
export const PRONE_TURN_RATE = 3.5;   // rad/s
export const PRONE_TURNS = [0, Math.PI / 4, -Math.PI / 4, Math.PI / 2, -Math.PI / 2, Math.PI * 0.75, -Math.PI * 0.75, Math.PI];
export const FIT_SLOP = 0.002;
export const NUDGE_MAX = 0.09;
export const SOFT_PUSH = 0.04;
export const TILT_MIN = 0.0785;       // rad: a floor flatter than this under a lying body: it lies level
export const PRONE_FIRE_CONE = 0.6;   // rad: lying, a shot goes once the body is within this of the aim
// a forced stance (a knock) with no room within NUDGE_MAX: the body falls as far out as it must,
// along a clear way, the nearest of these first (m)
export const FORCE_REACH = [0.25, 0.5, 1, 1.5];
// a way out of another fighter flatter than the floor's steepest (50 degrees from up) is against
// its side; a pad's way out of the map steeper than that (closer to straight up) is a floor under it
const WALL_Y = Math.cos(FLOOR_MAX);
const TILT_Y = Math.cos(TILT_MIN);

export const PART = 7;                // a part: [ax, ay, az, bx, by, bz, r] (a pad: a = b)
export const MAX_PARTS = 1 + PRONE_PADS.length;
// m: how far a lying body reaches from its feet on the floor (its farthest pad, leaning any way)
export const PRONE_REACH = PRONE_PADS.reduce((a, p) => Math.max(a, Math.sqrt(p[0] * p[0] + p[1] * p[1] + p[2] * p[2])), 0) + PRONE_PAD_R;
export const NEAR = 3.2;              // m: bodies farther apart than this on the floor never touch (> 2 PRONE_REACH)

/**
 * Gives move state m the numbers these keep, for the fighter in slot `slot` (on the room, or on its
 * own phone predicting it): salt, bodyYaw, pushes, nudge (how far its stance changes moved it on
 * this tick) and from (where its move on this tick began). m.
 */
export function initBody(m, slot) {
  m.salt = slot * 1999 + 7;
  m.bodyYaw = 0;
  m.pushes = 0;
  m.nudge = 0;
  m.fromX = 0; m.fromY = 0; m.fromZ = 0;
  return m;
}

/** Overlaps found: the way out (unit) and the depth of each. */
export class Contacts {
  constructor(max = 64) {
    this.max = max;
    this.n = 0;
    this.x = new Float64Array(max); this.y = new Float64Array(max); this.z = new Float64Array(max);
    this.d = new Float64Array(max);
    this.pad = false;                 // (roomContacts: a pad's now: a floor under it is no overlap)
  }

  /** capsuleBoxContacts' callback: a point on the body, then one on the box. */
  add(ax, ay, az, bx, by, bz) {
    const dx = bx - ax, dy = by - ay, dz = bz - az;
    const d = Math.sqrt(dx * dx + dy * dy + dz * dz);
    if (d > 0.00001 && !(this.pad && dy / d >= WALL_Y)) this.push(dx / d, dy / d, dz / d, d);
  }

  push(x, y, z, d) {
    if (this.n === this.max) return;
    const i = this.n++;
    this.x[i] = x; this.y[i] = y; this.z[i] = z; this.d[i] = d;
  }

  /** The deepest (its index), -1 if none. */
  deepest() {
    let best = -1;
    for (let i = 0; i < this.n; i++) if (best < 0 || this.d[i] > this.d[best]) best = i;
    return best;
  }
}

/** wrapf(a, -PI, PI) */
export function wrapAngle(a) {
  const t = Math.PI * 2;
  return a - t * Math.floor((a + Math.PI) / t);
}

/**
 * fighter.gd _tilt_for: the lean [x, z] (angles in the lying body's frame) that lays a body lying
 * along yaw on the floor body b stands on (its floor normal as YOUR STATE carries it); none off the
 * floor or on one flatter than TILT_MIN. Into out.
 */
export function tiltFor(b, yaw, out) {
  out[0] = 0; out[1] = 0;
  if (!b.floor) return out;
  let nx = q.nOf16(q.n16(b.fnx)), ny = q.nOf16(q.n16(b.fny)), nz = q.nOf16(q.n16(b.fnz));
  const l = Math.sqrt(nx * nx + ny * ny + nz * nz);
  if (l < 1e-6) return out;
  nx /= l; ny /= l; nz /= l;
  if (ny >= TILT_Y || ny <= 0.1) return out;
  // Basis(UP, -yaw) * n
  const c = f32(Math.cos(yaw)), s = f32(Math.sin(yaw));
  const lx = nx * c - nz * s, lz = nx * s + nz * c;
  out[0] = f32(Math.atan2(lz, ny));
  out[1] = f32(Math.asin(-lx < -1 ? -1 : -lx > 1 ? 1 : -lx));
  return out;
}
const _tilt = new Float64Array(2);

/**
 * The solid parts of a body of stance s with its feet at (x, y, z), capsule radius r and height h,
 * lying (prone) along yaw leaning by (ax, az) (tiltFor), into out (PART numbers each): the capsule's
 * axis, then prone the pads. Their count.
 */
export function partsAt(s, x, y, z, r, h, yaw, out, ax = 0, az = 0) {
  out[0] = x; out[1] = y + r; out[2] = z; out[3] = x; out[4] = y + h - r; out[5] = z; out[6] = r;
  if (s !== PRONE) return 1;
  const c = f32(Math.cos(yaw)), sn = f32(Math.sin(yaw));
  const ca = f32(Math.cos(ax)), sa = f32(Math.sin(ax)), cz = f32(Math.cos(az)), sz = f32(Math.sin(az));
  for (let k = 0; k < PRONE_PADS.length; k++) {
    const p = PRONE_PADS[k], o = (k + 1) * PART;
    // Basis(UP, yaw) * Basis.from_euler(Vector3(ax, 0, az)) * p (combat.js posePoint; YXZ order:
    // the z turn first, then the x)
    const q0 = cz * p[0] - sz * p[1], q1 = sz * p[0] + cz * p[1], q2 = p[2];
    const w1 = ca * q1 - sa * q2, w2 = sa * q1 + ca * q2;
    out[o] = out[o + 3] = x + c * q0 + sn * w2;
    out[o + 1] = out[o + 4] = y + w1;
    out[o + 2] = out[o + 5] = z - sn * q0 + c * w2;
    out[o + 6] = PRONE_PAD_R;
  }
  return MAX_PARTS;
}

/** Move state m's body of stance s, its feet at (x, y, z), lying (prone) along yaw and leaning with its floor: partsAt. */
function partsFor(m, s, x, y, z, r, h, yaw, out) {
  if (s !== PRONE) return partsAt(s, x, y, z, r, h, yaw, out);
  tiltFor(m.body, yaw, _tilt);
  return partsAt(s, x, y, z, r, h, yaw, out, _tilt[0], _tilt[1]);
}

/** A move state's body as it is now (partsAt). */
export function partsOf(m, out) {
  const b = m.body;
  return partsFor(m, m.stance, b.x, b.y, b.z, b.r, b.h, m.bodyYaw ?? m.yaw, out);
}

/**
 * The overlaps of the parts (from index `first`) with the map and the shield walls: into out. A
 * pad's touch from above (a floor under it) is none: it rests there.
 */
export function roomContacts(world, parts, n, out, first = 0) {
  for (let k = first; k < n; k++) {
    const o = k * PART, r = parts[o + 6];
    const ax = parts[o], ay = parts[o + 1], az = parts[o + 2], by = parts[o + 4];
    const qn = world.query(ax - r, ay - r, az - r, ax + r, by + r, az + r, MASK);
    for (let i = 0; i < qn; i++) _boxes[i] = world.results[i];
    out.pad = k > 0;
    for (let i = 0; i < qn; i++) {
      // an upright capsule (centre, radius, full height); a pad is one of height 2r: a ball
      capsuleBoxContacts(world, _boxes[i], ax, (ay + by) * 0.5, az, r, by - ay + 2 * r, 0, out);
    }
    out.pad = false;
  }
  return out;
}
const _boxes = new Int32Array(256);

/** How far a body of stance s and capsule radius r reaches from its feet on the floor. */
function reachOf(s, r) {
  return s === PRONE ? PRONE_REACH : r;
}

/**
 * Whether move state o's body, as it is now, cannot touch a body reaching `reach` from its feet at
 * (x, y, z): farther apart on the floor than the two reach (or 3 m up or down).
 */
function far(o, x, y, z, reach) {
  const ob = o.body, dx = ob.x - x, dz = ob.z - z, d = reach + reachOf(o.stance, ob.r) + 0.001;
  return dx * dx + dz * dz > d * d || Math.abs(ob.y - y) > 3;
}

/**
 * The overlaps of the parts (from index `first`) with the body of move state o as it is now: into
 * out, the way out of o (for a part right on one of o's, (apartX, 0, apartZ)).
 */
export function bodyContacts(parts, n, o, out, apartX = 1, apartZ = 0, first = 0) {
  if (far(o, parts[0], parts[1] - parts[6], parts[2], n > 1 ? PRONE_REACH : parts[6])) return out;
  const on = partsOf(o, _other);
  for (let j = 0; j < on; j++) {
    const qo = j * PART;
    for (let k = first; k < n; k++) {
      const p = k * PART;
      closestPoints(parts, p, _other, qo);
      const vx = _cp[0] - _cp[3], vy = _cp[1] - _cp[4], vz = _cp[2] - _cp[5];
      const dist = Math.sqrt(vx * vx + vy * vy + vz * vz);
      const depth = parts[p + 6] + _other[qo + 6] - dist;
      if (depth <= 0) continue;
      if (dist > 0.0001) out.push(vx / dist, vy / dist, vz / dist, depth);
      else out.push(apartX, 0, apartZ, depth);
    }
  }
  return out;
}
const _other = new Float64Array(MAX_PARTS * PART);
const _cp = new Float64Array(6);

/** The closest points of segments a (at ia) and b (at ib) of two parts arrays into _cp (Ericson). */
function closestPoints(a, ia, b, ib) {
  const p1x = a[ia], p1y = a[ia + 1], p1z = a[ia + 2];
  const p2x = b[ib], p2y = b[ib + 1], p2z = b[ib + 2];
  const d1x = a[ia + 3] - p1x, d1y = a[ia + 4] - p1y, d1z = a[ia + 5] - p1z;
  const d2x = b[ib + 3] - p2x, d2y = b[ib + 4] - p2y, d2z = b[ib + 5] - p2z;
  const rx = p1x - p2x, ry = p1y - p2y, rz = p1z - p2z;
  const A = d1x * d1x + d1y * d1y + d1z * d1z, E = d2x * d2x + d2y * d2y + d2z * d2z;
  const F = d2x * rx + d2y * ry + d2z * rz;
  let s = 0, t = 0;
  if (A <= 1e-9 && E > 1e-9) {
    t = clamp01(F / E);
  } else if (A > 1e-9) {
    const C = d1x * rx + d1y * ry + d1z * rz;
    if (E <= 1e-9) {
      s = clamp01(-C / A);
    } else {
      const B = d1x * d2x + d1y * d2y + d1z * d2z;
      const denom = A * E - B * B;
      s = denom > 1e-9 ? clamp01((B * F - C * E) / denom) : 0;
      t = (B * s + F) / E;
      if (t < 0) { t = 0; s = clamp01(-C / A); } else if (t > 1) { t = 1; s = clamp01((B - C) / A); }
    }
  }
  _cp[0] = p1x + d1x * s; _cp[1] = p1y + d1y * s; _cp[2] = p1z + d1z * s;
  _cp[3] = p2x + d2x * t; _cp[4] = p2y + d2y * t; _cp[5] = p2z + d2z * t;
}

function clamp01(v) {
  return v < 0 ? 0 : v > 1 ? 1 : v;
}

/** Away from o on the floor (a side of m's own when right on top of it): into _away. */
function apartFrom(m, o) {
  let x = m.body.x - o.body.x, z = m.body.z - o.body.z;
  const l = Math.sqrt(x * x + z * z);
  if (l > 0.001) { x /= l; z /= l; } else { const a = (m.salt ?? 0) * 0.001; x = f32(Math.cos(a)); z = -f32(Math.sin(a)); }
  _away[0] = x; _away[1] = z;
}
const _away = new Float64Array(2);

/**
 * Every overlap of stance s's body at (x, y, z) lying along yaw (radius r, height h; its parts from
 * index `first`: 1 for the pads alone; leaning with m's floor) with the map, the walls and
 * (fighters) the solids but m: into out.
 */
export function overlaps(world, solids, m, s, x, y, z, r, h, yaw, out, first = 0, fighters = true) {
  out.n = 0;
  const n = partsFor(m, s, x, y, z, r, h, yaw, _mine);
  roomContacts(world, _mine, n, out, first);
  if (!fighters) return out;
  for (const o of solids) {
    if (o === m || !o.alive || far(o, x, y, z, reachOf(s, r))) continue;
    apartFrom(m, o);
    bodyContacts(_mine, n, o, out, _away[0], _away[1], first);
  }
  return out;
}
const _mine = new Float64Array(MAX_PARTS * PART);
const _found = new Contacts();

function deepestOf(c) {
  let d = 0;
  for (let k = 0; k < c.n; k++) d = Math.max(d, c.d[k]);
  return d;
}

/**
 * fighter.gd _find_room: the feet nearest (x, y, z) where stance s's body (radius r, height h, lying
 * along yaw) fits among the map, the walls and the solids (move states; m itself is skipped), at
 * most `most` (NUDGE_MAX) away with nothing of the map in between: into out {x, y, z}; false when
 * there is none. Each overlap deeper than half FIT_SLOP is taken out sideways along its own way
 * out, all of it at once (from above or below there is no way out to the side).
 */
export function findRoom(world, solids, m, s, x, y, z, r, h, yaw, out, most = NUDGE_MAX) {
  let ax = x, az = z;
  for (let i = 0; i < 6; i++) {
    const c = overlaps(world, solids, m, s, ax, y, az, r, h, yaw, _found);
    let px = 0, pz = 0;
    for (let k = 0; k < c.n; k++) {
      const depth = c.d[k] - (c.x[k] * px + c.z[k] * pz);
      if (depth <= FIT_SLOP * 0.5) continue;
      const kk = Math.sqrt(c.x[k] * c.x[k] + c.z[k] * c.z[k]);
      if (kk < 0.25) continue;
      const push = (depth + FIT_SLOP * 0.5) / kk;
      px += (c.x[k] / kk) * push; pz += (c.z[k] / kk) * push;
    }
    if (deepestOf(c) <= FIT_SLOP) {
      if ((ax !== x || az !== z) && !wayClear(world, x, y, z, ax, az, Math.min(m.body.h, h))) return false;
      out.x = ax; out.y = y; out.z = az;
      return true;
    }
    if (Math.sqrt(px * px + pz * pz) < 0.0005) return false;
    ax += px; az += pz;
    if (Math.sqrt((ax - x) * (ax - x) + (az - z) * (az - z)) > most) return false;
  }
  return false;
}

/**
 * fighter.gd stance_plan: where and how move state m can take stance s (radius r, height h) now:
 * into out {x, y, z (its feet, findRoom: at most `most` away), yaw (the way it lies)}; false when
 * there is no room. Lying down it lies along its facing (the aim), else turned by the nearest of
 * PRONE_TURNS that fits; leaning with the floor it is on.
 */
export function planStance(world, solids, m, s, r, h, out, most = NUDGE_MAX) {
  const b = m.body;
  const face = m.stance === PRONE ? (m.bodyYaw ?? m.yaw) : m.yaw;
  const turns = s === PRONE ? PRONE_TURNS : _noTurn;
  for (const turn of turns) {
    const yaw = wrapAngle(face + turn);
    if (findRoom(world, solids, m, s, b.x, b.y, b.z, r, h, yaw, out, most)) {
      out.yaw = yaw;
      return true;
    }
  }
  out.yaw = face;
  return false;
}
const _noTurn = [0];

/**
 * set_stance's room (motion.js mover.fit) for move state m among the solids: stance s's body
 * (radius r, height h) must fit among the map, the walls and the other fighters where it is, or
 * moved a little (at most NUDGE_MAX on a tick, all its stance changes together: m.nudge), or lying
 * down turned (planStance: it is moved there and stops, and lies that way); false: no room. Forced
 * (a knock) it takes the stance all the same: where it fits as near as it can (FORCE_REACH: it
 * falls out of a tight corner, along a clear way), else where it is, lying along its facing.
 */
export function fitStance(world, solids, m, s, r, h, force) {
  const b = m.body;
  let ok = planStance(world, solids, m, s, r, h, _room, Math.max(NUDGE_MAX - m.nudge, 0));
  for (let i = 0; !ok && force && i < FORCE_REACH.length; i++) ok = planStance(world, solids, m, s, r, h, _room, FORCE_REACH[i]);
  if (!ok && !force) return false;
  if (ok && (_room.x !== b.x || _room.z !== b.z)) {
    const dx = _room.x - b.x, dz = _room.z - b.z;
    m.nudge += Math.sqrt(dx * dx + dz * dz);
    b.place(_room.x, _room.y, _room.z);
    m.fromX = _room.x; m.fromY = _room.y; m.fromZ = _room.z;
    b.vx = 0; b.vz = 0;
    m.pushes++;
  }
  m.bodyYaw = _room.yaw;
  return true;
}
const _room = { x: 0, y: 0, z: 0, yaw: 0 };

/** Nothing of the map or a wall between feet (x, y, z) and (tx, y, tz), low, in the middle and high on a body `top` tall. */
export function wayClear(world, x, y, z, tx, tz, top) {
  for (let i = 0; i < 3; i++) {
    const k = i === 0 ? Math.min(0.3, top * 0.5) : i === 1 ? top * 0.5 : Math.max(top - 0.2, top * 0.5);
    if (!world.clear(x, y + k, z, tx, y + k, tz, MASK) || !world.clear(tx, y + k, tz, x, y + k, z, MASK)) return false;
  }
  return true;
}

/** The deepest overlap (m) of the pads of prone move state m lying along yaw, where it is. */
function padsDepth(world, solids, m, yaw) {
  const b = m.body;
  return deepestOf(overlaps(world, solids, m, PRONE, b.x, b.y, b.z, b.r, b.h, yaw, _found, 1));
}

/**
 * fighter.gd _turn_prone: prone, the lying body turns toward the aim at PRONE_TURN_RATE, as far as
 * its pads fit (never into a wall or a fighter: then it stays turned as it is).
 */
export function turnProne(world, solids, m, dt) {
  if (m.stance !== PRONE) return;
  const from = m.bodyYaw ?? m.yaw;
  const diff = wrapAngle(m.yaw - from);
  if (Math.abs(diff) < 0.001) return;
  const now = padsDepth(world, solids, m, from);
  const max = PRONE_TURN_RATE * dt;
  const step = diff < -max ? -max : diff > max ? max : diff;
  for (let i = 0; i < 3; i++) {
    const yaw = wrapAngle(from + step * (i === 0 ? 1 : i === 1 ? 0.5 : 0.25));
    if (padsDepth(world, solids, m, yaw) <= Math.max(FIT_SLOP, now)) {
      m.bodyYaw = yaw;
      return;
    }
  }
}

/**
 * The deepest overlap (m) of move state m's body as it is now with the map and the walls (a pad
 * resting on a floor is none: roomContacts).
 */
export function depthInRoom(world, m) {
  const b = m.body;
  return deepestOf(overlaps(world, null, m, m.stance, b.x, b.y, b.z, b.r, b.h, m.bodyYaw ?? m.yaw, _found, 0, false));
}

/** The deepest overlap (m) of move state m's body as it is now with any living one of the solids. */
export function depthAmong(solids, m) {
  const n = partsOf(m, _mine);
  let d = 0;
  for (const o of solids) {
    if (o === m || !o.alive) continue;
    _found.n = 0;
    bodyContacts(_mine, n, o, _found);
    d = Math.max(d, deepestOf(_found));
  }
  return d;
}

/**
 * The solids that may touch move state m on this tick: the living others whose bodies reach within
 * `extra` (m: how far it moved and may be pushed) of its body, its feet at (x, y, z). Into _near
 * (their indexes in solids); their count.
 */
function nearOf(solids, m, x, y, z, extra) {
  if (_near.length < solids.length) _near = new Int32Array(solids.length * 2);
  const mine = reachOf(m.stance, m.body.r) + extra;
  let n = 0;
  for (let j = 0; j < solids.length; j++) {
    const o = solids[j];
    if (o === m || !o.alive) continue;
    const ob = o.body, dx = ob.x - x, dz = ob.z - z, d = mine + reachOf(o.stance, ob.r) + 0.001;
    if (dx * dx + dz * dz > d * d || Math.abs(ob.y - y) > 3 + extra) continue;
    _near[n++] = j;
  }
  return n;
}
let _near = new Int32Array(64);

/**
 * fighter.gd _keep_apart for move state m after its move from feet (fx, fy, fz) (its body then as it
 * is now): what the move made of an overlap with another solid (the depth beyond the one it had back
 * where it started, with the other where it is now) is taken back at once, against the other's side
 * flat (a body is a wall: nobody climbs it), on top of it or under it along the way out; what was
 * there before (the other's doing) eases out at half its depth a tick, at most SOFT_PUSH, to the
 * side; the velocity into the other goes. Where that is blocked (a third body, the map), back along
 * its own move as far as that frees it, the velocity along it gone. The pushes are the mover's
 * move_and_collide (swept against the map). True when it moved. Only the others within reach are
 * looked at (nearOf: bodies farther apart than the two reach never touch), and with nothing touched
 * nothing more is done.
 */
export function keepApart(mover, solids, m, fx, fy, fz) {
  const b = m.body;
  const mx = b.x - fx, my = b.y - fy, mz = b.z - fz;
  const nn = nearOf(solids, m, b.x, b.y, b.z, Math.sqrt(mx * mx + my * my + mz * mz) + 2 * SOFT_PUSH);
  if (nn === 0) return false;
  if (_was.length < solids.length) _was = new Float64Array(solids.length * 2);
  const yaw = m.bodyYaw ?? m.yaw;
  const n0 = partsFor(m, m.stance, fx, fy, fz, b.r, b.h, yaw, _mine);
  for (let i = 0; i < nn; i++) {
    const j = _near[i];
    _found.n = 0;
    bodyContacts(_mine, n0, solids[j], _found);
    _was[j] = deepestOf(_found);
  }
  const x0 = b.x, y0 = b.y, z0 = b.z;
  let touched = false;
  for (let pass = 0; pass < 2; pass++) {
    const n = partsOf(m, _mine);
    let px = 0, py = 0, pz = 0;
    for (let i = 0; i < nn; i++) {
      const j = _near[i], o = solids[j];
      apartFrom(m, o);
      _found.n = 0;
      bodyContacts(_mine, n, o, _found, _away[0], _away[1]);
      const k = _found.deepest();
      if (k < 0) continue;
      touched = true;
      const ox = _found.x[k], oy = _found.y[k], oz = _found.z[k];
      const depth = _found.d[k] - (ox * px + oy * py + oz * pz);
      if (depth <= 0.0005) continue;
      const made = Math.min(Math.max(depth - _was[j], 0), depth);
      const soft = pass === 0 ? Math.min((depth - made) * 0.5, SOFT_PUSH) : 0;
      const side = Math.sqrt(ox * ox + oz * oz);
      if (Math.abs(oy) < WALL_Y) {
        const hx = ox / side, hz = oz / side, t = made / side + soft;
        px += hx * t; pz += hz * t;
        const into = -(b.vx * hx + b.vz * hz);
        if (into > 0) { b.vx = f32(b.vx + hx * into); b.vz = f32(b.vz + hz * into); }
      } else {
        px += ox * made; py += oy * made; pz += oz * made;
        let sx = ox, sz = oz, sl = side;
        if (sl < 0.3) { sx = _away[0]; sz = _away[1]; sl = 1; }
        px += (sx / sl) * soft; pz += (sz / sl) * soft;
        const into = -(b.vx * ox + b.vy * oy + b.vz * oz);
        if (into > 0) { b.vx = f32(b.vx + ox * into); b.vy = f32(b.vy + oy * into); b.vz = f32(b.vz + oz * into); }
      }
    }
    if (py < 0 && b.floor) py = 0;                  // (the floor holds it: the push to the side stays)
    if (Math.sqrt(px * px + py * py + pz * pz) < 0.0001) break;
    mover.moveAndCollide(b, px, py, pz, 1, false, true, mover.res);
  }
  // squeezed: back the way it came, as far as that frees it (where it started it was free of this
  // move's overlaps). Nothing touched: nothing was made.
  if (touched && madeAt(solids, nn, m, b.x, b.y, b.z, yaw) > FIT_SLOP) {
    const dx = b.x - fx, dy = b.y - fy, dz = b.z - fz;
    let lo = 0, hi = 1;
    for (let i = 0; i < 10; i++) {
      const t = (lo + hi) * 0.5;
      if (madeAt(solids, nn, m, fx + dx * t, fy + dy * t, fz + dz * t, yaw) > FIT_SLOP) hi = t; else lo = t;
    }
    mover.moveAndCollide(b, fx + dx * lo - b.x, fy + dy * lo - b.y, fz + dz * lo - b.z, 1, false, true, mover.res);
    alongGone(b, dx, dy, dz);
  }
  const moved = b.x !== x0 || b.y !== y0 || b.z !== z0;
  if (moved) m.pushes = (m.pushes ?? 0) + 1;
  return moved;
}
let _was = new Float64Array(64);

/** The velocity of body b along (dx, dy, dz) (a move taken back) goes. */
function alongGone(b, dx, dy, dz) {
  const l = Math.sqrt(dx * dx + dy * dy + dz * dz);
  const along = l > 1e-6 ? (b.vx * dx + b.vy * dy + b.vz * dz) / l : 0;
  if (along > 0) { b.vx = f32(b.vx - (dx / l) * along); b.vy = f32(b.vy - (dy / l) * along); b.vz = f32(b.vz - (dz / l) * along); }
}

/** The deepest of move state m's overlaps with the near others (its body's feet at x, y, z) beyond what was (keepApart's _was). */
function madeAt(solids, nn, m, x, y, z, yaw) {
  const b = m.body;
  const n = partsFor(m, m.stance, x, y, z, b.r, b.h, yaw, _mine);
  let worst = 0;
  for (let i = 0; i < nn; i++) {
    const j = _near[i];
    _found.n = 0;
    bodyContacts(_mine, n, solids[j], _found);
    worst = Math.max(worst, deepestOf(_found) - _was[j]);
  }
  return worst;
}

/** The deepest overlap (m) of the pads of prone move state m with the map and the walls, its feet at (x, y, z). */
function padsInRoom(world, m, x, y, z) {
  const b = m.body;
  return deepestOf(overlaps(world, null, m, PRONE, x, y, z, b.r, b.h, m.bodyYaw ?? m.yaw, _found, 1, false));
}

/**
 * The lying body's pads after the step's move of move state m from feet (fx, fy, fz): the step
 * moves the capsule alone (motion.js), so what the move made of a pad's overlap with the map or a
 * wall (beyond the one it had where the move began: a low ceiling the head goes under, a wall the
 * legs swing into; a pad resting on a floor is none: roomContacts) is taken back along the
 * move as far as that frees it, swept against the map, and the velocity along it goes, as
 * fighter.gd's pads, swept with its body, stop it. True when it moved.
 */
export function padsBack(mover, m, fx, fy, fz) {
  if (m.stance !== PRONE) return false;
  const b = m.body, world = mover.world;
  const dx = b.x - fx, dy = b.y - fy, dz = b.z - fz;
  if (dx === 0 && dy === 0 && dz === 0) return false;
  const most = Math.max(padsInRoom(world, m, fx, fy, fz), FIT_SLOP);
  if (padsInRoom(world, m, b.x, b.y, b.z) <= most) return false;
  let lo = 0, hi = 1;
  for (let i = 0; i < 10; i++) {
    const t = (lo + hi) * 0.5;
    if (padsInRoom(world, m, fx + dx * t, fy + dy * t, fz + dz * t) > most) hi = t; else lo = t;
  }
  const x0 = b.x, y0 = b.y, z0 = b.z;
  mover.moveAndCollide(b, fx + dx * lo - b.x, fy + dy * lo - b.y, fz + dz * lo - b.z, 1, false, true, mover.res);
  alongGone(b, dx, dy, dz);
  const moved = b.x !== x0 || b.y !== y0 || b.z !== z0;
  if (moved) m.pushes = (m.pushes ?? 0) + 1;
  return moved;
}

/**
 * fighter.gd _keep_out_of_room for move state m: out of anything of the map or a wall its body is
 * in by more than FIT_SLOP, along each overlap's own way out (all of it at once), and the velocity
 * into it goes; never across a wall (wayClear) and only further out (a pad pressed through a thin
 * wall points out of its far side: it would go through, or back and forth), else it stays. True
 * when it moved (mover.stats.fixes counts it).
 */
export function keepOut(mover, m) {
  const b = m.body, world = mover.world, yaw = m.bodyYaw ?? m.yaw;
  let tx = 0, ty = 0, tz = 0, before = 0;
  for (let i = 0; i < 3; i++) {
    _found.n = 0;
    const n = partsFor(m, m.stance, b.x + tx, b.y + ty, b.z + tz, b.r, b.h, yaw, _mine);
    roomContacts(world, _mine, n, _found);
    if (i === 0) before = deepestOf(_found);
    let sx = 0, sy = 0, sz = 0;
    for (let k = 0; k < _found.n; k++) {
      const ox = _found.x[k], oy = _found.y[k], oz = _found.z[k];
      const depth = _found.d[k] - (ox * sx + oy * sy + oz * sz);
      if (depth > FIT_SLOP) { sx += ox * depth; sy += oy * depth; sz += oz * depth; }
    }
    if (Math.sqrt(sx * sx + sy * sy + sz * sz) < 0.0005) break;
    tx += sx; ty += sy; tz += sz;
  }
  if (tx === 0 && ty === 0 && tz === 0) return false;
  if ((tx !== 0 || tz !== 0) && !wayClear(world, b.x, b.y, b.z, b.x + tx, b.z + tz, b.h)) return false;
  _found.n = 0;
  roomContacts(world, _mine, partsFor(m, m.stance, b.x + tx, b.y + ty, b.z + tz, b.r, b.h, yaw, _mine), _found);
  if (deepestOf(_found) > before - 0.0005) return false;
  mover.stats.fixes++;
  m.pushes = (m.pushes ?? 0) + 1;
  b.place(b.x + tx, b.y + ty, b.z + tz);
  const l = Math.sqrt(tx * tx + ty * ty + tz * tz), nx = tx / l, ny = ty / l, nz = tz / l;
  const into = -(b.vx * nx + b.vy * ny + b.vz * nz);
  if (into > 0) { b.vx = f32(b.vx + nx * into); b.vy = f32(b.vy + ny * into); b.vz = f32(b.vz + nz * into); }
  return true;
}

/**
 * fighter.gd's movement (design MOVEMENT 3) with the body's rules around the engine's step: the
 * lying body turns (turnProne), the step (motion.js stepMove), the pads' part of the move
 * (padsBack), then the body is kept out of the other fighters (keepApart) and the map (keepOut).
 * The room's and a phone's own. stepMove's fall.
 */
export function moveBody(mover, solids, m, N, dt) {
  turnProne(mover.world, solids, m, dt);
  const b = m.body;
  m.fromX = b.x; m.fromY = b.y; m.fromZ = b.z;   // (a stand-up for a jump in the step may move it: fitStance)
  const fall = stepMove(mover, m, N);
  padsBack(mover, m, m.fromX, m.fromY, m.fromZ);
  keepApart(mover, solids, m, m.fromX, m.fromY, m.fromZ);
  keepOut(mover, m);
  return fall;
}
