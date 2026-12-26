// The movement step (design/MATCH_SERVER.txt MOVEMENT): fighter.gd's movement lines over Godot
// 4.7's CharacterBody3D.move_and_slide in grounded mode (character_body_3d.cpp), its
// move_and_collide (physics_body_3d.cpp) and GodotPhysics3D's body_test_motion
// (godot_space_3d.cpp: free the body from what it overlaps, sweep it, take the contacts), against
// the map's boxes as data (world.js). Positions and velocities are kept as Godot keeps them, in
// single precision (Math.fround) each time it stores them. The proof: test/motion.test.mjs replays
// Godot's own runs.
//
// Fighters do not block each other here; shield walls do. The room keeps fighters apart, and out
// of the map, around this step (bodies.js, as fighter.gd does around move_and_slide). Nothing here
// allocates per step.

import { LAYER_WORLD, LAYER_SHIELD, LAYER_STEP, capsuleBoxContacts, gjkSeparated } from './world.js';

const f32 = Math.fround;

export const DT = 1 / 60;
export const MARGIN = f32(0.001);              // safe_margin
export const SNAP = f32(0.35);                 // floor_snap_length (fighter.gd)
export const FLOOR_MAX = f32(50 * Math.PI / 180); // floor_max_angle (fighter.gd)
const WALL_MIN_SLIDE = f32(15 * Math.PI / 180); // wall_min_slide_angle
const MAX_SLIDES = 6;
const FLOOR_ANGLE_THRESHOLD = 0.01;
const CMP_EPSILON = 0.00001;
const MARGIN_MIN = 0.0001;                       // TEST_MOTION_MARGIN_MIN_VALUE
const MIN_CONTACT_DEPTH_FACTOR = 0.05;           // TEST_MOTION_MIN_CONTACT_DEPTH_FACTOR
const MASK = LAYER_WORLD | LAYER_SHIELD;         // fighter.gd's collision_mask (LAYER_BODY: not here)
const FEET = MASK | LAYER_STEP;                  // and the pallets' low steps, under a body on its feet (steps.js)
const MAX_COLLISIONS = 6;

// Godot's Math::acos (clamped)
function acos(x) {
  return x <= -1 ? Math.PI : x >= 1 ? 0 : Math.acos(x);
}

function isZeroApprox(x, y, z) {
  return Math.abs(x) < CMP_EPSILON && Math.abs(y) < CMP_EPSILON && Math.abs(z) < CMP_EPSILON;
}

/** A motion's result (PhysicsServer3D::MotionResult). */
class MotionResult {
  constructor() {
    this.tx = 0; this.ty = 0; this.tz = 0;      // travel
    this.rx = 0; this.ry = 0; this.rz = 0;      // remainder
    this.safe = 1; this.unsafe = 1;
    this.count = 0;
    this.cn = new Float64Array(MAX_COLLISIONS * 3); // normals
    this.cp = new Float64Array(MAX_COLLISIONS * 3); // positions
    this.cd = new Float64Array(MAX_COLLISIONS);     // depths
    this.cbox = new Int32Array(MAX_COLLISIONS);     // the box
  }
}

// _shape_col_cbk: the recovery's contact pairs (at most 32, the shallowest replaced when full)
class PairCollector {
  constructor() {
    this.n = 0;
    this.max = 32;
    this.p = new Float64Array(32 * 6);
  }
  add(ax, ay, az, bx, by, bz) {
    let i = this.n;
    if (this.n === this.max) {
      let minD = 1e20, minI = 0;
      for (let k = 0; k < this.n; k++) {
        const o = k * 6;
        const dx = this.p[o] - this.p[o + 3], dy = this.p[o + 1] - this.p[o + 4], dz = this.p[o + 2] - this.p[o + 5];
        const d = dx * dx + dy * dy + dz * dz;
        if (d < minD) { minD = d; minI = k; }
      }
      const dx = ax - bx, dy = ay - by, dz = az - bz;
      if (dx * dx + dy * dy + dz * dz < minD) return;
      i = minI;
    } else {
      this.n++;
    }
    const o = i * 6;
    this.p[o] = ax; this.p[o + 1] = ay; this.p[o + 2] = az;
    this.p[o + 3] = bx; this.p[o + 4] = by; this.p[o + 5] = bz;
  }
}

// _rest_cbk_result: the deepest contact first, then up to max - 1 others
class RestCollector {
  constructor() {
    this.max = 1;
    this.count = 0;
    this.minDepth = 0;
    this.box = 0;
    this.best = { len: 0, px: 0, py: 0, pz: 0, nx: 0, ny: 0, nz: 0, box: -1 };
    this.others = [];
    for (let i = 0; i < MAX_COLLISIONS; i++) this.others.push({ len: 0, px: 0, py: 0, pz: 0, nx: 0, ny: 0, nz: 0, box: -1 });
  }
  reset(max, minDepth) {
    this.max = max;
    this.count = 0;
    this.minDepth = minDepth;
    this.best.len = 0;
    this.best.box = -1;
  }
  add(ax, ay, az, bx, by, bz, nx, ny, nz) {
    const dx = bx - ax, dy = by - ay, dz = bz - az;
    const len = Math.sqrt(dx * dx + dy * dy + dz * dz);
    if (len < this.minDepth) return;
    const isBest = len > this.best.len;
    if (this.max > 1 && this.count > 0) {
      const prev = this.count++;
      let ri = 0;
      const tested = isBest ? this.best.len : len;
      for (; ri < prev - 1; ++ri) {
        if (tested > this.others[ri].len) {
          this.count--;
          break;
        }
      }
      if (ri < this.max - 1) {
        const r = this.others[ri];
        if (isBest) {
          copyRest(r, this.best);
        } else {
          r.len = len; r.px = bx; r.py = by; r.pz = bz; r.nx = nx; r.ny = ny; r.nz = nz; r.box = this.box;
        }
      } else {
        this.count--;
      }
    } else if (isBest) {
      this.count = 1;
    }
    if (!isBest) return;
    const b = this.best;
    b.len = len; b.px = bx; b.py = by; b.pz = bz; b.nx = nx; b.ny = ny; b.nz = nz; b.box = this.box;
  }
}

function copyRest(to, from) {
  to.len = from.len; to.px = from.px; to.py = from.py; to.pz = from.pz;
  to.nx = from.nx; to.ny = from.ny; to.nz = from.nz; to.box = from.box;
}

/**
 * The capsule body the step moves: feet at (x, y, z), velocity, the capsule (radius r, height h,
 * standing on its feet), and move_and_slide's state carried between ticks.
 */
export class Body {
  constructor() {
    this.x = 0; this.y = 0; this.z = 0;
    this.vx = 0; this.vy = 0; this.vz = 0;
    this.r = f32(0.36); this.h = f32(1.8);
    this.floor = false; this.wall = false; this.ceiling = false;
    this.fnx = 0; this.fny = 0; this.fnz = 0;   // floor_normal
    this.wnx = 0; this.wny = 0; this.wnz = 0;   // wall_normal
    this.cnx = 0; this.cny = 0; this.cnz = 0;   // ceiling_normal
  }

  place(x, y, z) {
    this.x = f32(x); this.y = f32(y); this.z = f32(z);
  }
}

/** move_and_slide and its parts for one world (a room). */
export class Mover {
  constructor(world) {
    this.world = world;
    this.res = new MotionResult();
    this.snapRes = new MotionResult();
    this.pairs = new PairCollector();
    this.rest = new RestCollector();
    this.stats = { tests: 0, stuck: 0, fixes: 0 };
    this.mask = MASK;           // what a motion meets
    this.fit = null;            // the room's stance fit (setStance), else none
  }

  // ------------------------------------------------------------ GodotSpace3D::test_body_motion

  /** The motion of body b from (fx, fy, fz) by (mx, my, mz): into res; true when it collided. */
  testMotion(b, fx, fy, fz, mx, my, mz, margin, maxCollisions, recoveryAsCollision, res) {
    this.stats.tests++;
    const w = this.world;
    margin = Math.max(margin, MARGIN_MIN);
    const r = b.r, h = b.h;
    // the body's AABB, grown by the margin
    let ax0 = fx - r - margin, ay0 = fy - margin, az0 = fz - r - margin;
    let ax1 = fx + r + margin, ay1 = fy + h + margin, az1 = fz + r + margin;
    const minContactDepth = margin * MIN_CONTACT_DEPTH_FACTOR;
    const motionLength = Math.sqrt(mx * mx + my * my + mz * mz);
    let bx = fx, by = fy, bz = fz;
    let recovered = false;

    // STEP 1: free the body if stuck
    const pairs = this.pairs;
    for (let attempts = 4; attempts > 0; attempts--) {
      pairs.n = 0;
      let collided = false;
      const n = w.query(ax0, ay0, az0, ax1, ay1, az1, this.mask);
      for (let k = 0; k < n; k++) {
        if (capsuleBoxContacts(w, w.results[k], bx, by + h * 0.5, bz, r, h, margin, pairs)) collided = pairs.n > 0;
      }
      if (!collided) break;
      recovered = true;
      let rx = 0, ry = 0, rz = 0;
      const p = pairs.p;
      for (let i = 0; i < pairs.n; i++) {
        const o = i * 6;
        let nx = p[o] - p[o + 3], ny = p[o + 1] - p[o + 4], nz = p[o + 2] - p[o + 5];
        const l = Math.sqrt(nx * nx + ny * ny + nz * nz);
        if (l > 0) { nx /= l; ny /= l; nz /= l; } else { nx = 0; ny = 0; nz = 0; }
        const dd = nx * p[o + 3] + ny * p[o + 4] + nz * p[o + 5];
        const depth = nx * (p[o] + rx) + ny * (p[o + 1] + ry) + nz * (p[o + 2] + rz) - dd;
        if (depth > minContactDepth + CMP_EPSILON) {
          const k = (depth - minContactDepth) * 0.4;
          rx -= nx * k; ry -= ny * k; rz -= nz * k;
        }
      }
      if (rx === 0 && ry === 0 && rz === 0) break;
      bx += rx; by += ry; bz += rz;
      ax0 += rx; ay0 += ry; az0 += rz; ax1 += rx; ay1 += ry; az1 += rz;
    }

    // STEP 2: the sweep. As Godot: GJK asks "does the capsule swept this far touch the box?",
    // and 8 halvings find the fraction. (Its swept shape keeps the last fraction tried when it
    // goes on to the next box, so a box met only further along is not looked at: kept.)
    let safe = 1, unsafe = 1;
    {
      const n = w.query(
        Math.min(ax0, ax0 + mx), Math.min(ay0, ay0 + my), Math.min(az0, az0 + mz),
        Math.max(ax1, ax1 + mx), Math.max(ay1, ay1 + my), Math.max(az1, az1 + mz), this.mask);
      let stuck = false;
      let bestSafe = 1, bestUnsafe = 1;
      let swept = 1;
      // the engine's single-precision inputs: the shape's centre and the swept motion
      const gx = f32(bx), gy = f32(f32(by) + f32(h * 0.5)), gz = f32(bz);
      const gr = f32(r), gh = f32(h), fmx = f32(mx), fmy = f32(my), fmz = f32(mz);
      for (let k = 0; k < n; k++) {
        const i = w.results[k];
        if (gjkSeparated(w, i, gx, gy, gz, gr, gh, f32(fmx * swept), f32(fmy * swept), f32(fmz * swept))) continue;
        if (!gjkSeparated(w, i, gx, gy, gz, gr, gh, 0, 0, 0)) { stuck = true; break; }
        let low = 0, hi = 1, coeff = 0.5;
        for (let s = 0; s < 8; s++) {
          const fraction = low + (hi - low) * coeff;
          swept = fraction;
          if (!gjkSeparated(w, i, gx, gy, gz, gr, gh, f32(fmx * fraction), f32(fmy * fraction), f32(fmz * fraction))) {
            hi = fraction;
            coeff = (s === 0 || low > 0) ? 0.5 : 0.25;
          } else {
            low = fraction;
            coeff = (s === 0 || hi < 1) ? 0.5 : 0.75;
          }
        }
        if (low < bestSafe) { bestSafe = low; bestUnsafe = hi; }
      }
      if (stuck) {
        safe = 0; unsafe = 0;
        this.stats.stuck++;
      } else if (bestSafe < safe) {
        safe = bestSafe; unsafe = bestUnsafe;
      }
    }

    // STEP 3: the contacts at the unsafe point
    let collided = false;
    if ((recoveryAsCollision && recovered) || safe < 1) {
      const ux = bx + mx * unsafe, uy = by + my * unsafe, uz = bz + mz * unsafe;
      const rest = this.rest;
      rest.reset(maxCollisions, Math.min(motionLength, minContactDepth));
      const n = w.query(ax0 + mx * unsafe, ay0 + my * unsafe, az0 + mz * unsafe,
        ax1 + mx * unsafe, ay1 + my * unsafe, az1 + mz * unsafe, this.mask);
      for (let k = 0; k < n; k++) {
        rest.box = w.results[k];
        capsuleBoxContacts(w, rest.box, ux, uy + h * 0.5, uz, r, h, margin, rest);
      }
      if (rest.count > 0) {
        res.count = rest.count;
        for (let c = 0; c < rest.count; c++) {
          const e = c > 0 ? rest.others[c - 1] : rest.best;
          res.cn[c * 3] = e.nx; res.cn[c * 3 + 1] = e.ny; res.cn[c * 3 + 2] = e.nz;
          res.cp[c * 3] = e.px; res.cp[c * 3 + 1] = e.py; res.cp[c * 3 + 2] = e.pz;
          res.cd[c] = e.len;
          res.cbox[c] = e.box;
        }
        res.tx = safe * mx + (bx - fx); res.ty = safe * my + (by - fy); res.tz = safe * mz + (bz - fz);
        res.rx = mx - safe * mx; res.ry = my - safe * my; res.rz = mz - safe * mz;
        res.safe = safe; res.unsafe = unsafe;
        collided = true;
      }
    }
    if (!collided) {
      res.count = 0;
      res.tx = mx + (bx - fx); res.ty = my + (by - fy); res.tz = mz + (bz - fz);
      res.rx = 0; res.ry = 0; res.rz = 0;
      res.safe = 1; res.unsafe = 1;
    }
    return collided;
  }

  // ------------------------------------------------------------ PhysicsBody3D::move_and_collide

  moveAndCollide(b, mx, my, mz, maxCollisions, testOnly, cancelSliding, res) {
    const colliding = this.testMotion(b, b.x, b.y, b.z, mx, my, mz, MARGIN, maxCollisions, true, res);
    if (cancelSliding) {
      const motionLength = Math.sqrt(mx * mx + my * my + mz * mz);
      let precision = 0.001;
      if (colliding) {
        precision += motionLength * (res.unsafe - res.safe);
        if (res.cd[0] > MARGIN + precision) cancelSliding = false;
      }
      if (cancelSliding) {
        let nx = 0, ny = 0, nz = 0;
        if (motionLength > CMP_EPSILON) { nx = mx / motionLength; ny = my / motionLength; nz = mz / motionLength; }
        const projected = res.tx * nx + res.ty * ny + res.tz * nz;
        const rx = res.tx - nx * projected, ry = res.ty - ny * projected, rz = res.tz - nz * projected;
        if (Math.sqrt(rx * rx + ry * ry + rz * rz) < MARGIN + precision) {
          res.tx = nx * projected; res.ty = ny * projected; res.tz = nz * projected;
          res.rx = mx - res.tx; res.ry = my - res.ty; res.rz = mz - res.tz;
        }
      }
    }
    if (!testOnly) b.place(b.x + res.tx, b.y + res.ty, b.z + res.tz);
    return colliding;
  }

  // ------------------------------------------------------------ CharacterBody3D

  /** _set_collision_direction; apply: bit 1 floor, 2 wall, 4 ceiling. Returns the result state bits. */
  _collisionDirection(b, res, apply) {
    let state = 0;
    let wallDepth = -1, floorDepth = -1;
    const wasOnWall = b.wall;
    const pwx = b.wnx, pwy = b.wny, pwz = b.wnz;
    let wallCount = 0;
    let cwx = 0, cwy = 0, cwz = 0;
    let tx = 0, ty = 0, tz = 0;
    for (let i = res.count - 1; i >= 0; i--) {
      const nx = res.cn[i * 3], ny = res.cn[i * 3 + 1], nz = res.cn[i * 3 + 2];
      const depth = res.cd[i];
      if (acos(ny) <= FLOOR_MAX + FLOOR_ANGLE_THRESHOLD) {
        state |= 1;
        if ((apply & 1) && depth > floorDepth) {
          b.floor = true;
          b.fnx = f32(nx); b.fny = f32(ny); b.fnz = f32(nz);
          floorDepth = depth;
        }
        continue;
      }
      if (acos(-ny) <= FLOOR_MAX + FLOOR_ANGLE_THRESHOLD) {
        state |= 4;
        if (apply & 4) {
          b.cnx = f32(nx); b.cny = f32(ny); b.cnz = f32(nz);
          b.ceiling = true;
        }
        continue;
      }
      state |= 2;
      if ((apply & 2) && depth > wallDepth) {
        b.wall = true;
        wallDepth = depth;
        b.wnx = f32(nx); b.wny = f32(ny); b.wnz = f32(nz);
      }
      if (!(isEqualApprox(nx, tx) && isEqualApprox(ny, ty) && isEqualApprox(nz, tz))) {
        tx = nx; ty = ny; tz = nz;
        cwx += nx; cwy += ny; cwz += nz;
        wallCount++;
      }
    }
    if ((state & 2) && wallCount > 1 && !(state & 1)) {
      const l = Math.sqrt(cwx * cwx + cwy * cwy + cwz * cwz);
      if (l > 0) { cwx /= l; cwy /= l; cwz /= l; } else { cwx = 0; cwy = 0; cwz = 0; }
      if (acos(cwy) <= FLOOR_MAX + FLOOR_ANGLE_THRESHOLD) {
        state |= 1;
        state &= ~2;
        if (apply & 1) {
          b.floor = true;
          b.fnx = f32(cwx); b.fny = f32(cwy); b.fnz = f32(cwz);
        }
        if (apply & 2) {
          b.wall = wasOnWall;
          b.wnx = pwx; b.wny = pwy; b.wnz = pwz;
        }
      }
    }
    return state;
  }

  /** apply_floor_snap */
  _applyFloorSnap(b) {
    if (b.floor) return;
    const length = Math.max(SNAP, MARGIN);
    const res = this.snapRes;
    if (this.moveAndCollide(b, 0, -length, 0, 4, true, false, res)) {
      const state = this._collisionDirection(b, res, 1);
      if (state & 1) {
        let tx = 0, ty = 0, tz = 0;
        if (Math.sqrt(res.tx * res.tx + res.ty * res.ty + res.tz * res.tz) > MARGIN) ty = res.ty;
        b.place(b.x + tx, b.y + ty, b.z + tz);
      }
    }
  }

  _snapOnFloor(b, wasOnFloor, facingUp) {
    if (b.floor || !wasOnFloor || facingUp) return;
    this._applyFloorSnap(b);
  }

  /** CharacterBody3D::move_and_slide in grounded mode (no platforms on this map); on its feet a body meets the steps. */
  moveAndSlide(b, dt = DT, feet = true) {
    const wasOnFloor = b.floor;
    b.floor = false; b.wall = false; b.ceiling = false;
    this.mask = feet ? FEET : MASK;
    this._grounded(b, dt, wasOnFloor);
    this.mask = MASK;
  }

  _grounded(b, dt, wasOnFloor) {
    let mx = b.vx * dt, my = b.vy * dt, mz = b.vz * dt;
    // motion_slide_up = motion.slide(up)
    const msx = mx, msz = mz;
    const motionSlideUpZero = isZeroApprox(msx, 0, msz);
    const motionSlideUpLen = Math.sqrt(msx * msx + msz * msz);
    const pfx = b.fnx, pfy = b.fny, pfz = b.fnz;     // prev_floor_normal
    b.fnx = 0; b.fny = 0; b.fnz = 0;
    b.wnx = 0; b.wny = 0; b.wnz = 0;
    b.cnx = 0; b.cny = 0; b.cnz = 0;
    let slidingEnabled = false;                      // !floor_stop_on_slope
    const facingUp = b.vy > 0;
    const res = this.res;

    for (let iteration = 0; iteration < MAX_SLIDES; ++iteration) {
      const collided = this.moveAndCollide(b, mx, my, mz, MAX_COLLISIONS, false, !slidingEnabled, res);
      if (collided) {
        const prevWall = b.wall;
        const state = this._collisionDirection(b, res, 7);

        if (b.floor && (normLen(b.vx, b.vy, b.vz, 0, 1, 0) < 0.01)) {
          // floor_stop_on_slope with a velocity straight down
          if (Math.sqrt(res.tx * res.tx + res.ty * res.ty + res.tz * res.tz) <= MARGIN + CMP_EPSILON) {
            b.place(b.x - res.tx, b.y - res.ty, b.z - res.tz);
          }
          b.vx = 0; b.vy = 0; b.vz = 0;
          mx = 0; my = 0; mz = 0;
          break;
        }

        if (isZeroApprox(res.rx, res.ry, res.rz)) {
          mx = 0; my = 0; mz = 0;
          break;
        }

        let applyDefaultSliding = true;

        if ((state & 2) && (msx * b.wnx + msz * b.wnz <= 0)) {
          // floor_block_on_wall
          const hl = Math.sqrt(mx * mx + mz * mz);
          const hmx = hl > 0 ? mx / hl : 0, hmz = hl > 0 ? mz / hl : 0;
          let hnx = b.wnx, hnz = b.wnz;
          const hnl = Math.sqrt(hnx * hnx + hnz * hnz);
          if (hnl > 0) { hnx /= hnl; hnz /= hnl; } else { hnx = 0; hnz = 0; }
          const motionAngle = Math.abs(acos(-(hnx * hmx + hnz * hmz)));
          if (motionAngle < 0.5 * Math.PI) {
            applyDefaultSliding = false;
            if (wasOnFloor && !facingUp) {
              const travelTotal = Math.sqrt(res.tx * res.tx + res.ty * res.ty + res.tz * res.tz);
              const cancelDistMax = Math.min(0.1, MARGIN * 20);
              if (travelTotal <= MARGIN + CMP_EPSILON) {
                b.place(b.x - res.tx, b.y - res.ty, b.z - res.tz);
                res.tx = 0; res.ty = 0; res.tz = 0;
              } else if (travelTotal < cancelDistMax) {
                b.place(b.x - res.tx, b.y, b.z - res.tz);
                my = 0;
                res.tx = 0; res.ty = 0; res.tz = 0;
              } else {
                res.ty = 0;
                mx = res.rx; my = res.ry; mz = res.rz;
              }
              this._snapOnFloor(b, true, false);
            } else {
              mx = res.rx; my = res.ry; mz = res.rz;
            }
            // only lateral motion along the wall from here
            const fx = hnx, fz = hnz;                  // forward = wall_normal.slide(up).normalized()
            let dd = mx * fx + mz * fz;
            mx -= fx * dd; mz -= fz * dd;
            if (facingUp) {
              const n0x = res.cn[0], n0y = res.cn[1], n0z = res.cn[2];
              const dv = b.vx * n0x + b.vy * n0y + b.vz * n0z;
              const sx = b.vx - n0x * dv, sz = b.vz - n0z * dv;
              b.vx = f32(sx); b.vz = f32(sz);
            } else {
              dd = b.vx * fx + b.vz * fz;
              b.vx = f32(b.vx - fx * dd); b.vz = f32(b.vz - fz * dd);
            }
            if (wasOnFloor && !facingUp && my > 0) {
              // slide along the corner of the wall and the floor it was on
              let sx = pfy * b.wnz - pfz * b.wny, sy = pfz * b.wnx - pfx * b.wnz, sz = pfx * b.wny - pfy * b.wnx;
              if (sx !== 0 || sy !== 0 || sz !== 0) {
                const k = mx * sx + my * sy + mz * sz;
                mx = sx * k; my = sy * k; mz = sz * k;
              }
            }
            let stopAll = prevWall && !facingUp;
            if (!b.floor && my < 0) {
              const k = mx * b.wnx + my * b.wny + mz * b.wnz;
              const sx = mx - b.wnx * k, sy = my - b.wny * k, sz = mz - b.wnz * k;
              if (sy < 0) {
                stopAll = false;
                mx = sx; my = sy; mz = sz;
              }
            }
            if (stopAll) {
              mx = 0; my = 0; mz = 0;
              b.vx = 0; b.vy = 0; b.vz = 0;
            }
          }
          // under the wall slide angle: keep only the vertical part
          if (wasOnFloor && WALL_MIN_SLIDE > 0 && (state & 2)) {
            let hnx2 = b.wnx, hnz2 = b.wnz;
            const l2 = Math.sqrt(hnx2 * hnx2 + hnz2 * hnz2);
            if (l2 > 0) { hnx2 /= l2; hnz2 /= l2; } else { hnx2 = 0; hnz2 = 0; }
            const mul = motionSlideUpLen > 0 ? 1 / motionSlideUpLen : 0;
            const angle = Math.abs(acos(-(hnx2 * msx * mul + hnz2 * msz * mul)));
            if (angle < WALL_MIN_SLIDE) {
              mx = 0; mz = 0;
              b.vx = 0; b.vz = 0;
              applyDefaultSliding = false;
            }
          }
        }

        if (applyDefaultSliding) {
          if ((slidingEnabled || !b.floor) && (!b.ceiling || true || !facingUp)) {
            // slide_on_ceiling is on: the middle test always passes
            const n0x = res.cn[0], n0y = res.cn[1], n0z = res.cn[2];
            const k = res.rx * n0x + res.ry * n0y + res.rz * n0z;
            let sx = res.rx - n0x * k, sy = res.ry - n0y * k, sz = res.rz - n0z * k;
            if (b.floor && !b.wall && !motionSlideUpZero) {
              // along the line where the motion's plane meets the floor
              const ml = Math.sqrt(sx * sx + sy * sy + sz * sz);
              // up.cross(remainder)
              const ux = res.rz, uy = 0, uz = -res.rx;
              // .cross(floor_normal)
              let cx = uy * b.fnz - uz * b.fny, cy = uz * b.fnx - ux * b.fnz, cz = ux * b.fny - uy * b.fnx;
              const cl = Math.sqrt(cx * cx + cy * cy + cz * cz);
              if (cl > 0) { cx /= cl; cy /= cl; cz /= cl; } else { cx = 0; cy = 0; cz = 0; }
              sx = cx * ml; sy = cy * ml; sz = cz * ml;
            }
            if (sx * b.vx + sy * b.vy + sz * b.vz > 0) {
              mx = sx; my = sy; mz = sz;
            } else {
              mx = 0; my = 0; mz = 0;
            }
            if (state & 4) {
              // slide_on_ceiling with a ceiling hit
              if (facingUp) {
                const dv = b.vx * n0x + b.vy * n0y + b.vz * n0z;
                b.vx = f32(b.vx - n0x * dv); b.vy = f32(b.vy - n0y * dv); b.vz = f32(b.vz - n0z * dv);
              } else {
                b.vx = 0; b.vz = 0;
              }
            }
          } else {
            mx = res.rx; my = res.ry; mz = res.rz;
            // (slide_on_ceiling is on: no ceiling stop here)
          }
        }
      }
      // (floor_constant_speed is off)

      if (!collided || isZeroApprox(mx, my, mz)) break;
      slidingEnabled = true;
    }

    this._snapOnFloor(b, wasOnFloor, facingUp);
    if (b.floor && !facingUp) b.vy = 0;   // velocity.slide(up)
  }
}

// |v.normalized() + n|
function normLen(vx, vy, vz, nx, ny, nz) {
  const l = Math.sqrt(vx * vx + vy * vy + vz * vz);
  if (l > 0) { vx /= l; vy /= l; vz /= l; } else { vx = 0; vy = 0; vz = 0; }
  const x = vx + nx, y = vy + ny, z = vz + nz;
  return Math.sqrt(x * x + y * y + z * z);
}

// Godot's Math::is_equal_approx
function isEqualApprox(a, b) {
  if (a === b) return true;
  let tol = CMP_EPSILON * Math.abs(a);
  if (tol < CMP_EPSILON) tol = CMP_EPSILON;
  return Math.abs(a - b) < tol;
}

// ---------------------------------------------------------------- fighter.gd's movement lines

export const STAND = 0, CROUCH = 1, PRONE = 2;

/**
 * The fighter numbers the step needs (src/core/gen/weapons.js FIGHTER), kept as Godot keeps them.
 */
export function fighterNumbers(F) {
  return {
    gravity: F.GRAVITY, jumpV: F.JUMP_V, run: F.RUN_SPEED, sprint: F.SPRINT_SPEED, walk: F.WALK_SPEED, walkTo: F.WALK_DEFLECT,
    crouch: F.CROUCH_SPEED, prone: F.PRONE_SPEED, knock: F.KNOCK_SPEED, ads: F.ADS_MULT, heal: F.HEAL_MULT,
    fallSafe: F.FALL_SAFE, fallPerM: F.FALL_DMG_PER_M,
    heights: [f32(F.STAND_HEIGHT), f32(F.CROUCH_HEIGHT), f32(F.PRONE_HEIGHT)],
    radii: [f32(0.36), f32(0.36), f32(0.32)],
    eyes: [F.EYE_HEIGHT, F.CROUCH_EYE, F.PRONE_EYE],
    eyeStep: 1 - Math.exp(-F.EYE_RATE * DT),
    stanceTime: F.STANCE_TIME,
  };
}

/**
 * The movement state of one fighter (what fighter.gd and player.gd keep for it).
 * The room's fighter carries one of these as .m.
 */
export class MoveState {
  constructor() {
    this.body = new Body();
    this.stance = STAND;
    this.stanceLock = 0;
    this.eye = 0;                     // how high it looks and shoots from (easeEye; resetMove: standing)
    this.sprinting = false;
    this.wantJump = false;
    this.moveX = 0; this.moveY = 0;   // move_dir (the stick)
    this.yaw = 0;                     // aim_yaw
    this.peakY = 0;
    this.wasAir = false;
    // what move_speed() reads besides the stance
    this.alive = true;
    this.knocked = false;
    this.ads = false;
    this.healing = false;
    this.reviving = false;
    this.firing = false;              // FIRE held (set_sprint refuses then)
    this.firedRecently = false;       // a shot in the last 0.2 s
    this.moveMult = 1;                // Weapons.move_mult of the weapon in hand
    this.fireMove = 0.85;             // its fire_move
    this.ruleSpeed = 1;
    this.ruleJump = 1;
    this.fall = 0;                    // the last landing's fall damage (0: none), for the referee
  }
}

/** reset_for_round's movement part: at (x, y, z) facing yaw, standing, still. */
export function resetMove(m, N, x, y, z, yaw) {
  m.body.place(x, y, z);
  m.body.vx = 0; m.body.vy = 0; m.body.vz = 0;
  m.wasAir = false; m.peakY = m.body.y;       // (no fall of the round before goes on)
  m.yaw = yaw;
  m.sprinting = false;
  m.wantJump = false;
  m.moveX = 0; m.moveY = 0;
  m.ads = false; m.healing = false; m.reviving = false; m.knocked = false; m.alive = true;
  m.stance = STAND;
  m.body.r = N.radii[STAND]; m.body.h = N.heights[STAND];
  m.stanceLock = 0;
  m.eye = N.eyes[STAND];
  m.fall = 0;
}

/**
 * The eye on its way to its stance's height, once a tick before the tick's shot: the camera hangs on it and the shots
 * leave along its line, so that both stay one through a change of the stance (the phone steps the same:
 * FighterMotion.EaseEye). It is in YOUR STATE.
 */
export function easeEye(m, N) {
  m.eye += (N.eyes[m.stance] - m.eye) * N.eyeStep;
}

const _ray = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };

/**
 * set_stance: false when it cannot (a taller stance needs head room against the map). On the room
 * the new body must also have room (mover.fit, bodies.js: it may move the body a little to where it
 * fits, else it refuses; force: it takes the stance where it is all the same, as a knock does); the
 * movement vectors' replays have no fit.
 */
export function setStance(mover, m, N, s, instant = false, force = false) {
  if (s === m.stance) return true;
  if (!m.alive || m.knocked) return false;
  const h = N.heights[s];
  const b = m.body;
  if (h > b.h) {
    if (mover.world.raycast(b.x, b.y + (b.h - 0.1), b.z, 0, 1, 0, h - b.h + 0.15, LAYER_WORLD, _ray)) return false;
  }
  if (mover.fit && !mover.fit(m, s, force)) return false;
  m.stance = s;
  m.sprinting = m.sprinting && s === STAND;
  b.r = N.radii[s];
  b.h = h;
  m.stanceLock = instant ? 0 : N.stanceTime[s];
  return true;
}

/** player.gd's toggle_crouch / toggle_prone. */
export function toggleCrouch(mover, m, N) {
  return setStance(mover, m, N, m.stance === CROUCH ? STAND : CROUCH);
}
export function toggleProne(mover, m, N) {
  return setStance(mover, m, N, m.stance === PRONE ? STAND : PRONE);
}

/** player.gd's set_sprint. */
export function setSprint(m, on) {
  m.sprinting = on && m.stance === STAND && !m.ads && !m.healing && !m.firing;
}

/** player.gd's do_jump. */
export function doJump(m) {
  m.wantJump = !m.knocked;
}

/** move_speed() */
export function moveSpeed(m, N) {
  if (m.knocked) return N.knock;
  const len = Math.sqrt(m.moveX * m.moveX + m.moveY * m.moveY);
  const deflect = len > 1 ? 1 : len;
  let speed = N.run;
  if (m.stance === CROUCH) speed = N.crouch;
  else if (m.stance === PRONE) speed = N.prone;
  else if (m.sprinting && m.moveY > 0.3) speed = N.sprint;
  else if (deflect < N.walkTo) speed = N.walk * deflect / N.walkTo;
  speed *= m.moveMult;
  if (m.ads) speed *= N.ads;
  if (m.firedRecently) speed *= m.fireMove;
  if (m.healing) speed *= N.heal;
  if (m.reviving) speed = 0;
  return speed * m.ruleSpeed;
}

function moveToward(from, to, delta) {
  return Math.abs(to - from) <= delta ? to : from + Math.sign(to - from) * delta;
}

/**
 * One tick of fighter.gd's _physics_process movement for a living fighter (the wish from the
 * stick, the speed, the jump or the fall, move_and_slide, the landing; the stance lock counts down
 * in the fighter's own step before it: combat.js beginStep).
 * Returns the fall damage of a landing this tick (0 if none).
 */
export function stepMove(mover, m, N, dt = DT) {
  const b = m.body;
  m.fall = 0;
  if (!m.alive) {
    b.vx = 0; b.vz = 0;
    if (!b.floor) b.vy = f32(b.vy - N.gravity * dt);
    mover.moveAndSlide(b, dt, m.stance !== PRONE);
    return 0;
  }
  // (the stance lock counts down in the fighter's own step, before it may fire: combat.js)
  // wish: the stick (limit_length 1) turned by the aim's yaw
  let dx = m.moveX, dy = m.moveY;
  const dl = Math.sqrt(dx * dx + dy * dy);
  if (dl > 1) { dx /= dl; dy /= dl; }
  const dlen = dl > 1 ? 1 : dl;
  const c = f32(Math.cos(m.yaw)), s = f32(Math.sin(m.yaw));
  let wx = f32(dx * c - dy * s), wz = f32(-dx * s - dy * c);
  const wl = Math.sqrt(wx * wx + wz * wz);
  if (wl > 0.001) { wx = f32(wx / wl); wz = f32(wz / wl); }
  if (m.sprinting && (dlen < 0.3 || dy < 0.3 || m.stance !== STAND || m.ads || m.healing)) m.sprinting = false;
  const speed = dlen > 0.08 ? moveSpeed(m, N) : 0;
  const tx = f32(wx * speed), tz = f32(wz * speed);
  const onFloor = b.floor;
  const accel = onFloor ? 38.0 : 9.0;
  b.vx = f32(moveToward(b.vx, tx, accel * dt));
  b.vz = f32(moveToward(b.vz, tz, accel * dt));
  if (onFloor) {
    if (m.wantJump && !m.healing && !m.knocked) {
      if (m.stance !== STAND) {
        setStance(mover, m, N, STAND);
      } else {
        b.vy = f32(N.jumpV * m.ruleJump);
        m.peakY = b.y;
      }
    }
  } else {
    b.vy = f32(b.vy - N.gravity * dt);
    m.peakY = Math.max(m.peakY, b.y);
  }
  m.wantJump = false;
  mover.moveAndSlide(b, dt, m.stance !== PRONE);
  const nowFloor = b.floor;
  let fall = 0;
  if (m.wasAir && nowFloor) {
    const drop = m.peakY - b.y;
    if (drop > N.fallSafe) fall = (drop - N.fallSafe) * N.fallPerM;
  }
  if (nowFloor) m.peakY = b.y;
  m.wasAir = !nowFloor;
  m.fall = fall;
  return fall;
}
