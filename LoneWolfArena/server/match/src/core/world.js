// The map as data (design/MATCH_SERVER.txt MOVEMENT, INTEREST): every box collider of the map
// (src/core/gen/map_cargo.js), the spawn barriers (up in PREP) and the shield walls (three turned boxes
// each), in one flat array; a grid over the floor so a test meets only the boxes near it; rays
// (shots, sight, head room) and the two shape tests the movement step needs, ported from Godot
// 4.7's own physics (GodotPhysics3D): the box against capsule contacts of its separating axis test
// (godot_collision_solver_3d_sat.cpp) and its GJK (gjk_epa.cpp), which answers the sweep's
// "does the swept capsule touch this box?".
//
// Nothing here allocates once the world is built: results go into the caller's objects or into
// buffers made once.

export const LAYER_WORLD = 1;
export const LAYER_SHIELD = 8;
export const LAYER_STEP = 16;               // the low steps round a pallet (steps.js): under a fighter's feet alone, no shot or view meets them
export const MASK_SIGHT = LAYER_WORLD | LAYER_SHIELD;

// A box: 24 numbers. Centre, half size, its three axes (unit, world space), its AABB, layer, on.
const B = 24;
const CX = 0, HX = 3, AX = 6, AY = 9, AZ = 12, MIN = 15, MAX = 18, LAYER = 21, ON = 22;

const CELL = 4; // m, the grid's cells over x and z
const MAX_RESULTS = 256;

const F = Math.fround;

// The boxes and the grid of a map with thousands of them, made once for all the rooms on it (they are the same numbers in
// each; what a room switches off, _set and setBox, is in its own copy).
const made = new WeakMap();
const BIG = 2000;

/**
 * The three box shapes of a shield wall at (px, py, pz) facing (fx, 0, fz), all single precision, as
 * Godot's nodes hold them (shield_wall.gd _ready; Node3D.look_at, whose basis goes through its Euler
 * angles and back; Transform3D's product), step by step in single precision: the same numbers as the
 * phone's own (ShieldWallBoxes.cs BoxOf), but for the last place of its machine's own sines. Worked out
 * in doubles more than half of them were others, by up to 3 um: enough for a run at a wall's corner to
 * pass on one side here and on the other there.
 */
export function shieldPanels(px, py, pz, fx, fz, shield) {
  // look_at: the way to the target, then Basis::looking_at: z against it, x across
  const dx = F(F(px + fx) - px), dz = F(F(pz + fz) - pz);
  let l = F(Math.sqrt(F(F(dx * dx) + F(dz * dz))));
  let zx = -F(dx / l), zz = -F(dz / l);
  l = F(Math.sqrt(F(F(zz * zz) + F(zx * zx))));
  let xx = F(zz / l), xz = F(-zx / l);
  // the node's scale set again: orthonormalized, its turn as an angle, the basis of that angle
  l = F(Math.sqrt(F(F(xx * xx) + F(xz * xz))));
  xx = F(xx / l); xz = F(xz / l);
  const d = F(F(xx * zx) + F(xz * zz));
  zx = F(zx - F(xx * d)); zz = F(zz - F(xz * d));
  l = F(Math.sqrt(F(F(zx * zx) + F(zz * zz))));
  const turn = F(Math.atan2(F(zx / l), F(zz / l))), c = F(Math.cos(turn)), s = F(Math.sin(turn));
  const seg = shield.SIZE[0] / 3, panels = [];
  const h = [F(F(seg + 0.06) * 0.5), F(shield.SIZE[1] * 0.5), F(F(shield.THICK + 0.06) * 0.5)];
  for (let k = 0; k < 3; k++) {
    const phi = (k - 1) * seg / shield.BEND;
    const lx = F(shield.BEND * Math.sin(phi)), lz = F(shield.BEND * (1 - Math.cos(phi)));
    const own = F(-phi), ck = F(Math.cos(own)), sk = F(Math.sin(own));
    panels.push({
      c: [F(F(F(c * lx) + F(s * lz)) + px), F(h[1] + py), F(F(F(-s * lx) + F(c * lz)) + pz)],
      h,
      ax: [F(F(ck * c) - F(sk * s)), 0, F(F(ck * -s) - F(sk * c))],
      ay: [0, 1, 0],
      az: [F(F(sk * c) + F(ck * s)), 0, F(F(sk * -s) + F(ck * c))],
    });
  }
  return panels;
}

export class World {
  /**
   * @param {object} map  the generated map (boxes, barriers, map_rect), and its steps (steps.js withSteps)
   * @param {number} wallSlots  how many shield walls can stand at once (3 boxes each)
   */
  constructor(map, wallSlots = 32) {
    this.boxCount = map.boxes.length;
    this.barrierFirst = this.boxCount;
    this.barrierCount = map.barriers.length;
    const steps = map.steps ?? [];
    this.stepFirst = this.barrierFirst + this.barrierCount;
    this.wallFirst = this.stepFirst + steps.length;
    this.wallSlots = wallSlots;
    this.total = this.wallFirst + wallSlots * 3;
    this.data = new Float64Array(this.total * B);
    this.wallUsed = new Uint8Array(wallSlots);
    // the boxes of the walls standing now, ascending: every ray and query looks only at these
    this.wallBoxes = new Int32Array(wallSlots * 3);
    this.wallBoxCount = 0;
    this._stamp = new Uint32Array(this.total);
    this._stampNow = 0;
    this.results = new Int32Array(MAX_RESULTS);
    this.rect = map.map_rect;
    this.contacts = map.contacts ?? null;       // (the big map's own capsuleBoxContacts: bay/contacts.js)
    const base = made.get(map);
    if (base) {
      this.data.set(base.data);
      ({ gx0: this.gx0, gz0: this.gz0, gw: this.gw, gh: this.gh, cellStart: this.cellStart, cellBoxes: this.cellBoxes } = base);
      return;
    }
    for (let i = 0; i < this.boxCount; i++) this._set(i, map.boxes[i], LAYER_WORLD, true);
    for (let i = 0; i < this.barrierCount; i++) this._set(this.barrierFirst + i, map.barriers[i], LAYER_WORLD, false);
    for (let i = 0; i < steps.length; i++) this._set(this.stepFirst + i, steps[i], LAYER_STEP, true);

    // The grid holds the map's boxes, the barriers and the steps (they never move); the walls are looked at
    // one by one (few, short-lived).
    let minX = Infinity, minZ = Infinity, maxX = -Infinity, maxZ = -Infinity;
    const d = this.data;
    for (let i = 0; i < this.wallFirst; i++) {
      const o = i * B;
      minX = Math.min(minX, d[o + MIN]); maxX = Math.max(maxX, d[o + MAX]);
      minZ = Math.min(minZ, d[o + MIN + 2]); maxZ = Math.max(maxZ, d[o + MAX + 2]);
    }
    this.gx0 = Math.floor(minX / CELL) * CELL - CELL;
    this.gz0 = Math.floor(minZ / CELL) * CELL - CELL;
    this.gw = Math.ceil((maxX - this.gx0) / CELL) + 2;
    this.gh = Math.ceil((maxZ - this.gz0) / CELL) + 2;
    const lists = [];
    for (let c = 0; c < this.gw * this.gh; c++) lists.push([]);
    for (let i = 0; i < this.wallFirst; i++) {
      const o = i * B;
      const [c0, c1, r0, r1] = this._cells(d[o + MIN], d[o + MIN + 2], d[o + MAX], d[o + MAX + 2]);
      for (let r = r0; r <= r1; r++) for (let c = c0; c <= c1; c++) lists[r * this.gw + c].push(i);
    }
    this.cellStart = new Int32Array(this.gw * this.gh + 1);
    let n = 0;
    for (let c = 0; c < lists.length; c++) { this.cellStart[c] = n; n += lists[c].length; }
    this.cellStart[lists.length] = n;
    this.cellBoxes = new Int32Array(n);
    n = 0;
    for (const l of lists) for (const i of l) this.cellBoxes[n++] = i;
    if (this.boxCount >= BIG) {
      const { gx0, gz0, gw, gh, cellStart, cellBoxes } = this;
      made.set(map, { data: d.slice(0, this.wallFirst * B), gx0, gz0, gw, gh, cellStart, cellBoxes });
    }
  }

  /** One of the map's own boxes there, or gone (a gate, a bank or a bridge the water took). */
  setBox(i, on) {
    this.data[i * B + ON] = on ? 1 : 0;
  }

  _set(i, box, layer, on) {
    const d = this.data, o = i * B;
    d[o + CX] = box.c[0]; d[o + CX + 1] = box.c[1]; d[o + CX + 2] = box.c[2];
    d[o + HX] = box.h[0]; d[o + HX + 1] = box.h[1]; d[o + HX + 2] = box.h[2];
    for (let k = 0; k < 3; k++) {
      d[o + AX + k] = box.ax[k]; d[o + AY + k] = box.ay[k]; d[o + AZ + k] = box.az[k];
    }
    for (let k = 0; k < 3; k++) {
      const e = Math.abs(box.ax[k]) * box.h[0] + Math.abs(box.ay[k]) * box.h[1] + Math.abs(box.az[k]) * box.h[2];
      d[o + MIN + k] = box.c[k] - e;
      d[o + MAX + k] = box.c[k] + e;
    }
    d[o + LAYER] = layer;
    d[o + ON] = on ? 1 : 0;
  }

  _cells(x0, z0, x1, z1) {
    const c0 = Math.max(0, Math.min(this.gw - 1, Math.floor((x0 - this.gx0) / CELL)));
    const c1 = Math.max(0, Math.min(this.gw - 1, Math.floor((x1 - this.gx0) / CELL)));
    const r0 = Math.max(0, Math.min(this.gh - 1, Math.floor((z0 - this.gz0) / CELL)));
    const r1 = Math.max(0, Math.min(this.gh - 1, Math.floor((z1 - this.gz0) / CELL)));
    return [c0, c1, r0, r1];
  }

  /** The spawn barriers (PREP) up or down. */
  setBarriers(on) {
    for (let i = 0; i < this.barrierCount; i++) this.data[(this.barrierFirst + i) * B + ON] = on ? 1 : 0;
  }

  /**
   * A shield wall (shield_wall.gd): three panels on a curve of radius bend around the thrower,
   * standing at (x, y, z) facing yaw (its front, -Z, away from the thrower): the boxes the engine and the
   * phone have of it (shieldPanels). Returns its slot or -1.
   */
  addWall(x, y, z, yaw, shield) {
    let slot = -1;
    for (let s = 0; s < this.wallSlots; s++) if (!this.wallUsed[s]) { slot = s; break; }
    if (slot < 0) return -1;
    this.wallUsed[slot] = 1;
    const panels = shieldPanels(F(x), F(y), F(z), F(-Math.sin(yaw)), F(-Math.cos(yaw)), shield);
    for (let k = 0; k < 3; k++) this._set(this.wallFirst + slot * 3 + k, panels[k], LAYER_SHIELD, true);
    // its three boxes join the standing ones, in order
    const first = this.wallFirst + slot * 3, list = this.wallBoxes;
    let at = 0;
    while (at < this.wallBoxCount && list[at] < first) at++;
    list.copyWithin(at + 3, at, this.wallBoxCount);
    list[at] = first; list[at + 1] = first + 1; list[at + 2] = first + 2;
    this.wallBoxCount += 3;
    return slot;
  }

  removeWall(slot) {
    if (slot < 0 || slot >= this.wallSlots || !this.wallUsed[slot]) return;
    this.wallUsed[slot] = 0;
    for (let k = 0; k < 3; k++) this.data[(this.wallFirst + slot * 3 + k) * B + ON] = 0;
    const first = this.wallFirst + slot * 3, list = this.wallBoxes;
    let at = 0;
    while (at < this.wallBoxCount && list[at] !== first) at++;
    if (at < this.wallBoxCount) {
      list.copyWithin(at, at + 3, this.wallBoxCount);
      this.wallBoxCount -= 3;
    }
  }

  /** The wall slot a box belongs to (-1: the map). */
  wallOf(box) {
    return box >= this.wallFirst ? Math.floor((box - this.wallFirst) / 3) : -1;
  }

  /**
   * The boxes on `mask` whose AABB meets the given one, in ascending order, into this.results.
   * Returns how many.
   */
  query(x0, y0, z0, x1, y1, z1, mask) {
    const d = this.data, out = this.results;
    let n = 0;
    const stamp = ++this._stampNow;
    if (stamp === 0xffffffff) { this._stamp.fill(0); this._stampNow = 1; }
    const s = this._stampNow;
    const c0 = Math.max(0, Math.floor((x0 - this.gx0) / CELL)), c1 = Math.min(this.gw - 1, Math.floor((x1 - this.gx0) / CELL));
    const r0 = Math.max(0, Math.floor((z0 - this.gz0) / CELL)), r1 = Math.min(this.gh - 1, Math.floor((z1 - this.gz0) / CELL));
    for (let r = r0; r <= r1; r++) {
      for (let c = c0; c <= c1; c++) {
        const cell = r * this.gw + c;
        for (let k = this.cellStart[cell]; k < this.cellStart[cell + 1]; k++) {
          const i = this.cellBoxes[k];
          if (this._stamp[i] === s) continue;
          this._stamp[i] = s;
          const o = i * B;
          if (!d[o + ON] || !(d[o + LAYER] & mask)) continue;
          if (d[o + MIN] > x1 || d[o + MAX] < x0 || d[o + MIN + 1] > y1 || d[o + MAX + 1] < y0
            || d[o + MIN + 2] > z1 || d[o + MAX + 2] < z0) continue;
          if (n < MAX_RESULTS) out[n++] = i;
        }
      }
    }
    // ascending (the grid's cells give them out of order)
    for (let a = 1; a < n; a++) {
      const v = out[a];
      let b = a - 1;
      while (b >= 0 && out[b] > v) { out[b + 1] = out[b]; b--; }
      out[b + 1] = v;
    }
    if (mask & LAYER_SHIELD) {
      for (let k = 0; k < this.wallBoxCount; k++) {
        const w = this.wallBoxes[k], o = w * B;
        if (!d[o + ON]) continue;
        if (d[o + MIN] > x1 || d[o + MAX] < x0 || d[o + MIN + 1] > y1 || d[o + MAX + 1] < y0
          || d[o + MIN + 2] > z1 || d[o + MAX + 2] < z0) continue;
        if (n < MAX_RESULTS) out[n++] = w;
      }
    }
    return n;
  }

  /**
   * The first box on `mask` a ray from o along the unit d meets within maxDist (a box the ray
   * starts inside does not count, as Godot's intersect_ray). Fills hit {t, nx, ny, nz, box} and
   * returns true, or returns false.
   */
  raycast(ox, oy, oz, dx, dy, dz, maxDist, mask, hit) {
    let best = maxDist, found = -1, bnx = 0, bny = 0, bnz = 0;
    const d = this.data;
    // Walk the grid's cells along the ray (2D DDA over x, z); a box in several cells is tested once.
    const stamp = ++this._stampNow;
    if (stamp === 0xffffffff) { this._stamp.fill(0); this._stampNow = 1; }
    const s = this._stampNow;
    let cx = Math.floor((ox - this.gx0) / CELL), cz = Math.floor((oz - this.gz0) / CELL);
    const stepX = dx > 0 ? 1 : -1, stepZ = dz > 0 ? 1 : -1;
    const tdx = dx !== 0 ? Math.abs(CELL / dx) : Infinity, tdz = dz !== 0 ? Math.abs(CELL / dz) : Infinity;
    let tmx = dx !== 0 ? ((this.gx0 + (cx + (dx > 0 ? 1 : 0)) * CELL) - ox) / dx : Infinity;
    let tmz = dz !== 0 ? ((this.gz0 + (cz + (dz > 0 ? 1 : 0)) * CELL) - oz) / dz : Infinity;
    let tCell = 0;
    for (let guard = 0; guard < 4096; guard++) {
      if (cx >= 0 && cx < this.gw && cz >= 0 && cz < this.gh) {
        const cell = cz * this.gw + cx;
        for (let k = this.cellStart[cell]; k < this.cellStart[cell + 1]; k++) {
          const i = this.cellBoxes[k];
          if (this._stamp[i] === s) continue;
          this._stamp[i] = s;
          const o = i * B;
          if (!d[o + ON] || !(d[o + LAYER] & mask)) continue;
          if (rayBox(d, o, ox, oy, oz, dx, dy, dz, best, _rb)) {
            best = _rb.t; found = i; bnx = _rb.nx; bny = _rb.ny; bnz = _rb.nz;
          }
        }
      } else if ((cx < 0 && stepX < 0) || (cx >= this.gw && stepX > 0) || (cz < 0 && stepZ < 0) || (cz >= this.gh && stepZ > 0)) {
        break; // left the grid for good
      }
      // the next cell, unless the best hit so far is before it
      tCell = Math.min(tmx, tmz);
      if (tCell > best) break;
      if (tmx < tmz) { cx += stepX; tmx += tdx; } else { cz += stepZ; tmz += tdz; }
    }
    if (mask & LAYER_SHIELD) {
      for (let k = 0; k < this.wallBoxCount; k++) {
        const w = this.wallBoxes[k], o = w * B;
        if (!d[o + ON]) continue;
        if (rayBox(d, o, ox, oy, oz, dx, dy, dz, best, _rb)) {
          best = _rb.t; found = w; bnx = _rb.nx; bny = _rb.ny; bnz = _rb.nz;
        }
      }
    }
    if (found < 0) return false;
    hit.t = best; hit.nx = bnx; hit.ny = bny; hit.nz = bnz; hit.box = found;
    return true;
  }

  /**
   * Whether raycast would meet anything (the same boxes, the same test), without looking for the
   * nearest: it stops at the first box on the ray within maxDist. For sight, where only "is the
   * line clear" counts.
   */
  blocked(ox, oy, oz, dx, dy, dz, maxDist, mask) {
    const d = this.data;
    if (mask & LAYER_SHIELD) {                     // (few, and often the nearest)
      for (let k = 0; k < this.wallBoxCount; k++) {
        const o = this.wallBoxes[k] * B;
        if (d[o + ON] && rayBox(d, o, ox, oy, oz, dx, dy, dz, maxDist, _rb)) return true;
      }
    }
    const stamp = ++this._stampNow;
    if (stamp === 0xffffffff) { this._stamp.fill(0); this._stampNow = 1; }
    const s = this._stampNow;
    let cx = Math.floor((ox - this.gx0) / CELL), cz = Math.floor((oz - this.gz0) / CELL);
    const stepX = dx > 0 ? 1 : -1, stepZ = dz > 0 ? 1 : -1;
    const tdx = dx !== 0 ? Math.abs(CELL / dx) : Infinity, tdz = dz !== 0 ? Math.abs(CELL / dz) : Infinity;
    let tmx = dx !== 0 ? ((this.gx0 + (cx + (dx > 0 ? 1 : 0)) * CELL) - ox) / dx : Infinity;
    let tmz = dz !== 0 ? ((this.gz0 + (cz + (dz > 0 ? 1 : 0)) * CELL) - oz) / dz : Infinity;
    for (let guard = 0; guard < 4096; guard++) {
      if (cx >= 0 && cx < this.gw && cz >= 0 && cz < this.gh) {
        const cell = cz * this.gw + cx;
        for (let k = this.cellStart[cell]; k < this.cellStart[cell + 1]; k++) {
          const i = this.cellBoxes[k];
          if (this._stamp[i] === s) continue;
          this._stamp[i] = s;
          const o = i * B;
          if (!d[o + ON] || !(d[o + LAYER] & mask)) continue;
          if (rayBox(d, o, ox, oy, oz, dx, dy, dz, maxDist, _rb)) return true;
        }
      } else if ((cx < 0 && stepX < 0) || (cx >= this.gw && stepX > 0) || (cz < 0 && stepZ < 0) || (cz >= this.gh && stepZ > 0)) {
        break;
      }
      if (Math.min(tmx, tmz) > maxDist) break;
      if (tmx < tmz) { cx += stepX; tmx += tdx; } else { cz += stepZ; tmz += tdz; }
    }
    return false;
  }

  /** True when nothing on `mask` lies between a and b (stops `short` m before b). */
  clear(ax, ay, az, bx, by, bz, mask = MASK_SIGHT, short = 0) {
    const dx = bx - ax, dy = by - ay, dz = bz - az;
    const len = Math.sqrt(dx * dx + dy * dy + dz * dz);
    if (len < 0.01) return true;
    return !this.blocked(ax, ay, az, dx / len, dy / len, dz / len, len - short, mask);
  }

  /** The box's numbers, for the shape tests (offset into this.data). */
  offset(i) {
    return i * B;
  }
}

const _rb = { t: 0, nx: 0, ny: 0, nz: 0 };

// A ray against one box (in its own frame, AABB::intersects_segment's slabs): the entry distance
// below maxT and the face's normal. A ray from inside the box meets nothing.
function rayBox(d, o, ox, oy, oz, dx, dy, dz, maxT, out) {
  const px = ox - d[o], py = oy - d[o + 1], pz = oz - d[o + 2];
  let tmin = 0, tmax = maxT, axis = -1, sign = 0;
  let inside = true;
  for (let k = 0; k < 3; k++) {
    const a = o + AX + k * 3;
    const ux = d[a], uy = d[a + 1], uz = d[a + 2];
    const p = px * ux + py * uy + pz * uz;
    const v = dx * ux + dy * uy + dz * uz;
    const h = d[o + HX + k];
    if (p < -h || p > h) inside = false;
    if (Math.abs(v) < 1e-12) {
      if (p < -h || p > h) return false;
      continue;
    }
    let t0 = (-h - p) / v, t1 = (h - p) / v, s = -1;
    if (t0 > t1) { const t = t0; t0 = t1; t1 = t; s = 1; }
    if (t0 > tmin) { tmin = t0; axis = k; sign = s; }
    if (t1 < tmax) tmax = t1;
    if (tmin > tmax) return false;
  }
  if (inside || axis < 0) return false;
  const a = o + AX + axis * 3;
  out.t = tmin; out.nx = d[a] * sign; out.ny = d[a + 1] * sign; out.nz = d[a + 2] * sign;
  return true;
}

// ---------------------------------------------------------------- box against capsule (SAT)

const EDGE_LOWER = Math.sqrt(1.0 - 0.99999998 * 0.99999998); // godot_shape_3d.cpp edge_support_threshold_lower
const FACE_THRESHOLD = 0.9998;
const CMP_EPSILON = 0.00001;
const POINT = 0, EDGE = 1, FACE = 2;

// the test's state (one test at a time)
const sat = {
  best: 1e15, bx: 0, by: 0, bz: 0,
  // the box (A)
  d: null, o: 0,
  // the capsule (B): centre, radius, half height of its middle part, margin
  cx: 0, cy: 0, cz: 0, r: 0, hh: 0, m: 0,
};
const supA = new Float64Array(16 * 3);
const supB = new Float64Array(16 * 3);
let nA = 0, nB = 0, tA = 0, tB = 0;
const cb = { swap: false, nx: 0, ny: 0, nz: 0, out: null };
const clip1 = new Float64Array(32 * 3);
const clip2 = new Float64Array(32 * 3);
const sort4 = new Float64Array(4);

function boxRange(ax, ay, az) {
  const d = sat.d, o = sat.o;
  const lx = d[o + AX] * ax + d[o + AX + 1] * ay + d[o + AX + 2] * az;
  const ly = d[o + AY] * ax + d[o + AY + 1] * ay + d[o + AY + 2] * az;
  const lz = d[o + AZ] * ax + d[o + AZ + 1] * ay + d[o + AZ + 2] * az;
  const len = Math.abs(lx) * d[o + HX] + Math.abs(ly) * d[o + HX + 1] + Math.abs(lz) * d[o + HX + 2];
  const dist = ax * d[o] + ay * d[o + 1] + az * d[o + 2];
  _range.min = dist - len;
  _range.max = dist + len;
}
const _range = { min: 0, max: 0 };

// SeparatorAxisTest::test_axis (withMargin, the box's margin 0): false when the axis separates.
function testAxis(ax, ay, az) {
  if (Math.abs(ax) < CMP_EPSILON && Math.abs(ay) < CMP_EPSILON && Math.abs(az) < CMP_EPSILON) {
    ax = 0; ay = 1; az = 0;
  }
  boxRange(ax, ay, az);
  const minA = _range.min, maxA = _range.max;
  // the capsule's range (GodotCapsuleShape3D::project_range, an upright capsule)
  let l = Math.sqrt(ax * ax + ay * ay + az * az);
  let nx = 0, ny = 0, nz = 0;
  if (l > 0) { nx = ax / l * sat.r; ny = ay / l * sat.r; nz = az / l * sat.r; }
  ny += ny > 0 ? sat.hh : -sat.hh;
  const c = ax * sat.cx + ay * sat.cy + az * sat.cz;
  const e = ax * nx + ay * ny + az * nz;
  let maxB = c + e + sat.m;
  let minB = c - e - sat.m;
  const half = (maxA - minA) * 0.5, mid = (minA + maxA) * 0.5;
  minB -= half; maxB += half;
  minB -= mid; maxB -= mid;
  if (minB > 0 || maxB < 0) return false;
  if (minB < 0) minB = -minB;
  if (maxB < minB) {
    if (maxB < sat.best) { sat.best = maxB; sat.bx = ax; sat.by = ay; sat.bz = az; }
  } else if (minB < sat.best) {
    sat.best = minB; sat.bx = -ax; sat.by = -ay; sat.bz = -az;
  }
  return true;
}

function testNormalized(x, y, z) {
  const l = Math.sqrt(x * x + y * y + z * z);
  if (l === 0 || !Number.isFinite(l)) return testAxis(0, 0, 0);
  return testAxis(x / l, y / l, z / l);
}

/**
 * Godot's solve_static(capsule, box) with the capsule's margin: the contacts between an upright
 * capsule (centre c, radius r, full height h) grown by margin m and box i, each passed to
 * out.add(ax, ay, az, bx, by, bz, nx, ny, nz) with the capsule's point first and the box's second,
 * the normal pointing from the first to the second. Returns true when the shapes overlap.
 */
export function capsuleBoxContacts(world, i, cx, cy, cz, r, h, m, out) {
  if (world.contacts) return world.contacts(world, i, cx, cy, cz, r, h, m, out);
  const d = world.data, o = i * B;
  sat.d = d; sat.o = o; sat.best = 1e15; sat.bx = 0; sat.by = 0; sat.bz = 0;
  sat.cx = cx; sat.cy = cy; sat.cz = cz; sat.r = r; sat.hh = h * 0.5 - r; sat.m = m;
  // faces of A
  for (let k = 0; k < 3; k++) {
    const a = o + AX + k * 3;
    if (!testNormalized(d[a], d[a + 1], d[a + 2])) return false;
  }
  // edges of A with the capsule's axis (0, 1, 0)
  for (let k = 0; k < 3; k++) {
    const a = o + AX + k * 3;
    // box_axis x (0, 1, 0)
    const x = -d[a + 2], y = 0, z = d[a];
    if (Math.abs(x * x + y * y + z * z) < CMP_EPSILON) continue;
    if (!testNormalized(x, y, z)) return false;
  }
  // points of A: Plane(cyl_axis).project(the corner) (the corner's own position, as Godot)
  const hx = d[o + HX], hy = d[o + HX + 1], hz = d[o + HX + 2];
  for (let i2 = 0; i2 < 2; i2++) {
    for (let j = 0; j < 2; j++) {
      for (let k = 0; k < 2; k++) {
        const sx = (i2 * 2 - 1) * hx, sy = (j * 2 - 1) * hy, sz = (k * 2 - 1) * hz;
        const px = d[o] + d[o + AX] * sx + d[o + AY] * sy + d[o + AZ] * sz;
        const pz = d[o + 2] + d[o + AX + 2] * sx + d[o + AY + 2] * sy + d[o + AZ + 2] * sz;
        if (!testNormalized(px, 0, pz)) return false;
      }
    }
  }
  // capsule balls, edges of A
  for (let s = 0; s < 2; s++) {
    const spx = cx, spy = cy + (s === 0 ? sat.hh : -sat.hh), spz = cz;
    const rx = spx - d[o], ry = spy - d[o + 1], rz = spz - d[o + 2];
    const lx = d[o + AX] * rx + d[o + AX + 1] * ry + d[o + AX + 2] * rz;
    const ly = d[o + AY] * rx + d[o + AY + 1] * ry + d[o + AY + 2] * rz;
    const lz = d[o + AZ] * rx + d[o + AZ + 1] * ry + d[o + AZ + 2] * rz;
    const qx = lx < 0 ? -hx : hx, qy = ly < 0 ? -hy : hy, qz = lz < 0 ? -hz : hz;
    const cpx = d[o] + d[o + AX] * qx + d[o + AY] * qy + d[o + AZ] * qz;
    const cpy = d[o + 1] + d[o + AX + 1] * qx + d[o + AY + 1] * qy + d[o + AZ + 1] * qz;
    const cpz = d[o + 2] + d[o + AX + 2] * qx + d[o + AY + 2] * qy + d[o + AZ + 2] * qz;
    let px = spx - cpx, py = spy - cpy, pz = spz - cpz;
    const pl = Math.sqrt(px * px + py * py + pz * pz);
    if (pl > 0) { px /= pl; py /= pl; pz /= pl; } else { px = 0; py = 0; pz = 0; }
    if (!testAxis(px, py, pz)) return false;
    for (let k = 0; k < 3; k++) {
      const a = o + AX + k * 3;
      const ux = d[a], uy = d[a + 1], uz = d[a + 2];
      // (point_axis x u) x u
      const wx = py * uz - pz * uy, wy = pz * ux - px * uz, wz = px * uy - py * ux;
      if (!testNormalized(wy * uz - wz * uy, wz * ux - wx * uz, wx * uy - wy * ux)) return false;
    }
  }
  generateContacts(out);
  return true;
}

// SeparatorAxisTest::generate_contacts, then _generate_contacts_from_supports.
function generateContacts(out) {
  const bx = sat.bx, by = sat.by, bz = sat.bz;
  if (bx === 0 && by === 0 && bz === 0) return;
  const d = sat.d, o = sat.o;
  // the box's supports along -best (its frame), to world
  let lx = -(d[o + AX] * bx + d[o + AX + 1] * by + d[o + AX + 2] * bz);
  let ly = -(d[o + AY] * bx + d[o + AY + 1] * by + d[o + AY + 2] * bz);
  let lz = -(d[o + AZ] * bx + d[o + AZ + 1] * by + d[o + AZ + 2] * bz);
  let l = Math.sqrt(lx * lx + ly * ly + lz * lz);
  if (l > 0) { lx /= l; ly /= l; lz /= l; }
  boxSupports(lx, ly, lz);
  for (let k = 0; k < nA; k++) {
    const sx = supA[k * 3], sy = supA[k * 3 + 1], sz = supA[k * 3 + 2];
    supA[k * 3] = d[o] + d[o + AX] * sx + d[o + AY] * sy + d[o + AZ] * sz;
    supA[k * 3 + 1] = d[o + 1] + d[o + AX + 1] * sx + d[o + AY + 1] * sy + d[o + AZ + 1] * sz;
    supA[k * 3 + 2] = d[o + 2] + d[o + AX + 2] * sx + d[o + AY + 2] * sy + d[o + AZ + 2] * sz;
  }
  // the capsule's supports along best, to world, then out by its margin
  l = Math.sqrt(bx * bx + by * by + bz * bz);
  capsuleSupports(bx / l, by / l, bz / l);
  for (let k = 0; k < nB; k++) {
    supB[k * 3] += sat.cx + bx * sat.m;
    supB[k * 3 + 1] += sat.cy + by * sat.m;
    supB[k * 3 + 2] += sat.cz + bz * sat.m;
  }
  // collision_solver swapped (capsule, box) to (box, capsule): the callback swaps back
  cb.swap = true;
  cb.nx = bx; cb.ny = by; cb.nz = bz;
  cb.out = out;
  let pa = supA, pb = supB, na = nA, nb = nB, ta = tA, tb = tB;
  if (ta > tb) {
    cb.swap = !cb.swap;
    cb.nx = -cb.nx; cb.ny = -cb.ny; cb.nz = -cb.nz;
    pa = supB; pb = supA; na = nB; nb = nA; ta = tB; tb = tA;
  }
  if (ta === POINT && tb === POINT) {
    call(pa[0], pa[1], pa[2], pb[0], pb[1], pb[2], cb.nx, cb.ny, cb.nz);
  } else if (ta === POINT && tb === EDGE) {
    closestUncapped(pa[0], pa[1], pa[2], pb, 0, 3);
    call(pa[0], pa[1], pa[2], _cp.x, _cp.y, _cp.z, cb.nx, cb.ny, cb.nz);
  } else if (ta === POINT && tb === FACE) {
    plane3(pb);
    const dist = _pl.nx * pa[0] + _pl.ny * pa[1] + _pl.nz * pa[2] - _pl.d;
    call(pa[0], pa[1], pa[2], pa[0] - _pl.nx * dist, pa[1] - _pl.ny * dist, pa[2] - _pl.nz * dist, _pl.nx, _pl.ny, _pl.nz);
  } else if (ta === EDGE && tb === EDGE) {
    edgeEdge(pa, pb);
  } else if (ta === EDGE && tb === FACE) {
    faceFace(pa, na, pb, nb);
  }
}

// _CollectorCallback::call, then the caller's callback with the capsule's point first.
function call(ax, ay, az, bx, by, bz, nx, ny, nz) {
  if (nx * (bx - ax) + ny * (by - ay) + nz * (bz - az) < 0) { nx = -nx; ny = -ny; nz = -nz; }
  if (cb.swap) cb.out.add(bx, by, bz, ax, ay, az, -nx, -ny, -nz);
  else cb.out.add(ax, ay, az, bx, by, bz, nx, ny, nz);
}

// GodotBoxShape3D::get_supports (local frame) into supA
const _n3 = new Float64Array(3);
const _h3 = new Float64Array(3);
const _p3 = new Float64Array(3);
function boxSupports(nx, ny, nz) {
  const d = sat.d, o = sat.o;
  _n3[0] = nx; _n3[1] = ny; _n3[2] = nz;
  _h3[0] = d[o + HX]; _h3[1] = d[o + HX + 1]; _h3[2] = d[o + HX + 2];
  for (let i = 0; i < 3; i++) {
    const dot = _n3[i];
    if (Math.abs(dot) > FACE_THRESHOLD) {
      const neg = dot < 0;
      nA = 4; tA = FACE;
      const i1 = (i + 1) % 3, i2 = (i + 2) % 3;
      const s = neg ? -1 : 1;
      for (let j = 0; j < 4; j++) {
        _p3[i] = _h3[i];
        _p3[i1] = FACE_SIGNS[j * 2] * _h3[i1];
        _p3[i2] = FACE_SIGNS[j * 2 + 1] * _h3[i2];
        supA[j * 3] = _p3[0] * s; supA[j * 3 + 1] = _p3[1] * s; supA[j * 3 + 2] = _p3[2] * s;
      }
      if (neg) { swap3(supA, 1, 2); swap3(supA, 0, 3); }
      return;
    }
  }
  for (let i = 0; i < 3; i++) {
    if (Math.abs(_n3[i]) < EDGE_LOWER) {
      nA = 2; tA = EDGE;
      const i1 = (i + 1) % 3, i2 = (i + 2) % 3;
      _p3[0] = _h3[0]; _p3[1] = _h3[1]; _p3[2] = _h3[2];
      if (_n3[i1] < 0) _p3[i1] = -_p3[i1];
      if (_n3[i2] < 0) _p3[i2] = -_p3[i2];
      supA[0] = _p3[0]; supA[1] = _p3[1]; supA[2] = _p3[2];
      _p3[i] = -_p3[i];
      supA[3] = _p3[0]; supA[4] = _p3[1]; supA[5] = _p3[2];
      return;
    }
  }
  nA = 1; tA = POINT;
  supA[0] = nx < 0 ? -_h3[0] : _h3[0];
  supA[1] = ny < 0 ? -_h3[1] : _h3[1];
  supA[2] = nz < 0 ? -_h3[2] : _h3[2];
}
const FACE_SIGNS = [-1, 1, 1, 1, 1, -1, -1, -1];

function swap3(a, i, j) {
  for (let k = 0; k < 3; k++) { const t = a[i * 3 + k]; a[i * 3 + k] = a[j * 3 + k]; a[j * 3 + k] = t; }
}

// GodotCapsuleShape3D::get_supports (an upright capsule) into supB, relative to its centre
function capsuleSupports(nx, ny, nz) {
  const r = sat.r, h = sat.hh;
  if (h > 0 && Math.abs(ny) < EDGE_LOWER) {
    let fx = nx, fz = nz;
    const l = Math.sqrt(fx * fx + fz * fz);
    if (l > 0) { fx /= l; fz /= l; } else { fx = 0; fz = 0; }
    nB = 2; tB = EDGE;
    supB[0] = fx * r; supB[1] = h; supB[2] = fz * r;
    supB[3] = fx * r; supB[4] = -h; supB[5] = fz * r;
  } else {
    nB = 1; tB = POINT;
    supB[0] = nx * r; supB[1] = ny * r + (ny > 0 ? h : -h); supB[2] = nz * r;
  }
}

const _cp = { x: 0, y: 0, z: 0 };
// Geometry3D::get_closest_point_to_segment_uncapped(p, a, b), a and b at offsets ia, ib of arr
function closestUncapped(px, py, pz, arr, ia, ib) {
  const ax = arr[ia], ay = arr[ia + 1], az = arr[ia + 2];
  const nx = arr[ib] - ax, ny = arr[ib + 1] - ay, nz = arr[ib + 2] - az;
  const l2 = nx * nx + ny * ny + nz * nz;
  if (l2 < 1e-20) { _cp.x = ax; _cp.y = ay; _cp.z = az; return; }
  const t = (nx * (px - ax) + ny * (py - ay) + nz * (pz - az)) / l2;
  _cp.x = ax + nx * t; _cp.y = ay + ny * t; _cp.z = az + nz * t;
}

const _pl = { nx: 0, ny: 0, nz: 0, d: 0 };
// Plane(p0, p1, p2) (clockwise): normal (p0 - p2) x (p0 - p1), normalized
function plane3(p) {
  const ux = p[0] - p[6], uy = p[1] - p[7], uz = p[2] - p[8];
  const vx = p[0] - p[3], vy = p[1] - p[4], vz = p[2] - p[5];
  let nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
  const l = Math.sqrt(nx * nx + ny * ny + nz * nz);
  if (l > 0) { nx /= l; ny /= l; nz /= l; } else { nx = 0; ny = 0; nz = 0; }
  _pl.nx = nx; _pl.ny = ny; _pl.nz = nz; _pl.d = nx * p[0] + ny * p[1] + nz * p[2];
}

// _generate_contacts_edge_edge
function edgeEdge(a, b) {
  const rax = a[3] - a[0], ray = a[4] - a[1], raz = a[5] - a[2];
  const rbx = b[3] - b[0], rby = b[4] - b[1], rbz = b[5] - b[2];
  // c = (rel_A x rel_B) x rel_B
  const kx = ray * rbz - raz * rby, ky = raz * rbx - rax * rbz, kz = rax * rby - ray * rbx;
  const cx = ky * rbz - kz * rby, cy = kz * rbx - kx * rbz, cz = kx * rby - ky * rbx;
  const den = rax * cx + ray * cy + raz * cz;
  if (Math.abs(den) < CMP_EPSILON) {
    const l = Math.sqrt(rax * rax + ray * ray + raz * raz);
    const ux = l > 0 ? rax / l : 0, uy = l > 0 ? ray / l : 0, uz = l > 0 ? raz / l : 0;
    const da = ux * a[0] + uy * a[1] + uz * a[2];
    const db = ux * b[0] + uy * b[1] + uz * b[2];
    const bax = a[0] - ux * da, bay = a[1] - uy * da, baz = a[2] - uz * da;
    const bbx = b[0] - ux * db, bby = b[1] - uy * db, bbz = b[2] - uz * db;
    sort4[0] = da; sort4[1] = ux * a[3] + uy * a[4] + uz * a[5];
    sort4[2] = db; sort4[3] = ux * b[3] + uy * b[4] + uz * b[5];
    sort4.sort();
    for (let k = 1; k <= 2; k++) {
      const t = sort4[k];
      call(bax + ux * t, bay + uy * t, baz + uz * t, bbx + ux * t, bby + uy * t, bbz + uz * t, cb.nx, cb.ny, cb.nz);
    }
    return;
  }
  let t = (cx * b[0] + cy * b[1] + cz * b[2] - (a[0] * cx + a[1] * cy + a[2] * cz)) / den;
  if (t < 0) t = 0; else if (t > 1) t = 1;
  const qx = a[0] + rax * t, qy = a[1] + ray * t, qz = a[2] + raz * t;
  closestUncapped(qx, qy, qz, b, 0, 3);
  let nx = kx, ny = ky, nz = kz;
  const nl = Math.sqrt(nx * nx + ny * ny + nz * nz);
  if (nl > 1e-3) { nx /= nl; ny /= nl; nz /= nl; } else { nx = cb.nx; ny = cb.ny; nz = cb.nz; }
  call(qx, qy, qz, _cp.x, _cp.y, _cp.z, nx, ny, nz);
}

// _generate_contacts_face_face (A an edge or a face, B a face): A's points clipped by B's sides
function faceFace(a, na, b, nb) {
  let src = clip1, dst = clip2, len = na;
  for (let k = 0; k < na * 3; k++) src[k] = a[k];
  plane3(b);
  const pnx = _pl.nx, pny = _pl.ny, pnz = _pl.nz, pd = _pl.d;
  for (let i = 0; i < nb; i++) {
    const i2 = (i + 1) % nb;
    const e0x = b[i * 3], e0y = b[i * 3 + 1], e0z = b[i * 3 + 2];
    const ex = e0x - b[i2 * 3], ey = e0y - b[i2 * 3 + 1], ez = e0z - b[i2 * 3 + 2];
    // (edge0 - edge1) x plane normal, normalized
    let cnx = ey * pnz - ez * pny, cny = ez * pnx - ex * pnz, cnz = ex * pny - ey * pnx;
    const cl = Math.sqrt(cnx * cnx + cny * cny + cnz * cnz);
    if (cl > 0) { cnx /= cl; cny /= cl; cnz /= cl; } else { cnx = 0; cny = 0; cnz = 0; }
    const cd = cnx * e0x + cny * e0y + cnz * e0z;
    let n = 0;
    const edge = len === 2;
    for (let j = 0; j < len; j++) {
      const j2 = (j + 1) % len;
      const ax = src[j * 3], ay = src[j * 3 + 1], az = src[j * 3 + 2];
      const bx = src[j2 * 3], by = src[j2 * 3 + 1], bz = src[j2 * 3 + 2];
      const d0 = cnx * ax + cny * ay + cnz * az - cd;
      const d1 = cnx * bx + cny * by + cnz * bz - cd;
      if (d0 <= 0) {
        if (n >= 32) return;
        dst[n * 3] = ax; dst[n * 3 + 1] = ay; dst[n * 3 + 2] = az; n++;
      }
      if (d0 * d1 < 0 && !(edge && j)) {
        const rx = bx - ax, ry = by - ay, rz = bz - az;
        const den = cnx * rx + cny * ry + cnz * rz;
        const t = -(cnx * ax + cny * ay + cnz * az - cd) / den;
        if (n >= 32) return;
        dst[n * 3] = ax + rx * t; dst[n * 3 + 1] = ay + ry * t; dst[n * 3 + 2] = az + rz * t; n++;
      }
    }
    len = n;
    const t = src; src = dst; dst = t;
  }
  for (let i = 0; i < len; i++) {
    const px = src[i * 3], py = src[i * 3 + 1], pz = src[i * 3 + 2];
    const dd = pnx * px + pny * py + pnz * pz - pd;
    const qx = px - pnx * dd, qy = py - pny * dd, qz = pz - pnz * dd;
    if (cb.nx * px + cb.ny * py + cb.nz * pz >= cb.nx * qx + cb.ny * qy + cb.nz * qz) continue;
    call(px, py, pz, qx, qy, qz, pnx, pny, pnz);
  }
}

export const BOX_STRIDE = B;
export const BOX = { CX, HX, AX, AY, AZ, MIN, MAX, LAYER, ON };

// ---------------------------------------------------------------- GJK (the sweep's touch test)

// GodotPhysics3D's gjk_epa.cpp (Bullet's GJK): its Distance() decides "separated" (true) or
// "touching or inside" (false) between the capsule (centre c, radius r, middle half height hh,
// swept by m) and box i. Ported step by step and in single precision, each operation rounded as
// the engine's floats round it: its tolerances (a ray under 1e-4 is touching, a support point
// within 1 cm of one of the last four ends the search as separated) make the verdict near a touch
// depend on the last bit, and the halving of the sweep follows the verdicts.
const GJK_MIN_DISTANCE = F(0.0001);
const GJK_ACCURACY = F(0.0001);
const GJK_DUPLICATED_EPS = F(0.0001);
const GJK_MAX_ITERATIONS = 128;

const g = {
  // the box: centre, rows of its basis (rows[r][c] = axis c's component r), half size
  ox: 0, oy: 0, oz: 0,
  r00: 0, r01: 0, r02: 0, r10: 0, r11: 0, r12: 0, r20: 0, r21: 0, r22: 0,
  hx: 0, hy: 0, hz: 0,
  // the capsule: centre, radius, h = height / 2 - radius; the sweep
  cx: 0, cy: 0, cz: 0, r: 0, hh: 0, mx: 0, my: 0, mz: 0,
};
const svW = new Float64Array(12);   // the 4 stored support vertices' Minkowski points
const simC = new Int32Array(8);     // two simplices of up to 4 vertex indices
const simP = new Float64Array(8);
const simRank = new Int32Array(2);
const freeV = new Int32Array(4);
let nfree = 0;
const lastw = new Float64Array(12);
const weights = new Float64Array(4);
let mask = 0;
let rayX = 0, rayY = 0, rayZ = 0;

function dot3(ax, ay, az, bx, by, bz) {
  return F(F(F(ax * bx) + F(ay * by)) + F(az * bz));
}
function len2(x, y, z) {
  return F(F(F(x * x) + F(y * y)) + F(z * z));
}
const _v = { x: 0, y: 0, z: 0 };
function cross3(ax, ay, az, bx, by, bz) {
  _v.x = F(F(ay * bz) - F(az * by));
  _v.y = F(F(az * bx) - F(ax * bz));
  _v.z = F(F(ax * by) - F(ay * bx));
}

// shape.Support(d) into svW[v]: Support0(d) - Support1(-d), d = the given direction / its length
function gjkSupport(v, ex, ey, ez) {
  const l = F(Math.sqrt(len2(ex, ey, ez)));
  const dx = F(ex / l), dy = F(ey / l), dz = F(ez / l);
  // Support0: the swept capsule (its basis the identity): get_support(d.normalized())
  let nl = len2(dx, dy, dz), nx = dx, ny = dy, nz = dz;
  if (nl === 0) { nx = 0; ny = 0; nz = 0; } else { nl = F(Math.sqrt(nl)); nx = F(nx / nl); ny = F(ny / nl); nz = F(nz / nl); }
  let sx = F(nx * g.r), sy = F(ny * g.r), sz = F(nz * g.r);
  sy = F(sy + (sy > 0 ? g.hh : -g.hh));
  if (dot3(nx, ny, nz, g.mx, g.my, g.mz) > 0) { sx = F(sx + g.mx); sy = F(sy + g.my); sz = F(sz + g.mz); }
  // transform_A.xform: identity rows, plus the origin
  sx = F(sx + g.cx); sy = F(sy + g.cy); sz = F(sz + g.cz);
  // Support1(-d): the box, basis.xform_inv(-d) normalized, its support, xform
  const qx = -dx, qy = -dy, qz = -dz;
  let lx = F(F(F(g.r00 * qx) + F(g.r10 * qy)) + F(g.r20 * qz));
  let ly = F(F(F(g.r01 * qx) + F(g.r11 * qy)) + F(g.r21 * qz));
  let lz = F(F(F(g.r02 * qx) + F(g.r12 * qy)) + F(g.r22 * qz));
  const ll = len2(lx, ly, lz);
  if (ll === 0) { lx = 0; ly = 0; lz = 0; } else { const k = F(Math.sqrt(ll)); lx = F(lx / k); ly = F(ly / k); lz = F(lz / k); }
  const px = lx < 0 ? -g.hx : g.hx, py = ly < 0 ? -g.hy : g.hy, pz = lz < 0 ? -g.hz : g.hz;
  const bx = F(dot3(g.r00, g.r01, g.r02, px, py, pz) + g.ox);
  const by = F(dot3(g.r10, g.r11, g.r12, px, py, pz) + g.oy);
  const bz = F(dot3(g.r20, g.r21, g.r22, px, py, pz) + g.oz);
  svW[v * 3] = F(sx - bx); svW[v * 3 + 1] = F(sy - by); svW[v * 3 + 2] = F(sz - bz);
}

function appendVertex(s, dx, dy, dz) {
  const k = s * 4 + simRank[s];
  simP[k] = 0;
  const v = freeV[--nfree];
  simC[k] = v;
  simRank[s]++;
  gjkSupport(v, dx, dy, dz);
}

function removeVertex(s) {
  freeV[nfree++] = simC[s * 4 + --simRank[s]];
}

const PW2 = new Float64Array(2);
let PM2 = 0;
function po2(ax, ay, az, bx, by, bz) {
  const dx = F(bx - ax), dy = F(by - ay), dz = F(bz - az);
  const l = len2(dx, dy, dz);
  if (l > 0) {
    const t = l > 0 ? F(-dot3(ax, ay, az, dx, dy, dz) / l) : 0;
    if (t >= 1) { PW2[0] = 0; PW2[1] = 1; PM2 = 2; return len2(bx, by, bz); }
    if (t <= 0) { PW2[0] = 1; PW2[1] = 0; PM2 = 1; return len2(ax, ay, az); }
    PW2[1] = t; PW2[0] = F(1 - t); PM2 = 3;
    return len2(F(ax + F(dx * t)), F(ay + F(dy * t)), F(az + F(dz * t)));
  }
  return -1;
}

const IMD3 = [1, 2, 0];
const V3 = new Float64Array(9);
const DL3 = new Float64Array(9);
const PW3 = new Float64Array(3);
let PM3 = 0;
function po3(ax, ay, az, bx, by, bz, cx, cy, cz) {
  V3[0] = ax; V3[1] = ay; V3[2] = az; V3[3] = bx; V3[4] = by; V3[5] = bz; V3[6] = cx; V3[7] = cy; V3[8] = cz;
  DL3[0] = F(ax - bx); DL3[1] = F(ay - by); DL3[2] = F(az - bz);
  DL3[3] = F(bx - cx); DL3[4] = F(by - cy); DL3[5] = F(bz - cz);
  DL3[6] = F(cx - ax); DL3[7] = F(cy - ay); DL3[8] = F(cz - az);
  cross3(DL3[0], DL3[1], DL3[2], DL3[3], DL3[4], DL3[5]);
  const nx = _v.x, ny = _v.y, nz = _v.z;
  const l = len2(nx, ny, nz);
  if (l > 0) {
    let mindist = -1;
    PW2[0] = 0; PW2[1] = 0; PM2 = 0; // the engine's subw, subm: fresh for each call
    for (let i = 0; i < 3; i++) {
      cross3(DL3[i * 3], DL3[i * 3 + 1], DL3[i * 3 + 2], nx, ny, nz);
      if (dot3(V3[i * 3], V3[i * 3 + 1], V3[i * 3 + 2], _v.x, _v.y, _v.z) > 0) {
        const j = IMD3[i];
        const subd = po2(V3[i * 3], V3[i * 3 + 1], V3[i * 3 + 2], V3[j * 3], V3[j * 3 + 1], V3[j * 3 + 2]);
        if (mindist < 0 || subd < mindist) {
          mindist = subd;
          PM3 = ((PM2 & 1) ? 1 << i : 0) + ((PM2 & 2) ? 1 << j : 0);
          PW3[i] = PW2[0];
          PW3[j] = PW2[1];
          PW3[IMD3[j]] = 0;
        }
      }
    }
    if (mindist < 0) {
      const d = dot3(ax, ay, az, nx, ny, nz);
      const s = F(Math.sqrt(l));
      const k = F(d / l);
      const px = F(nx * k), py = F(ny * k), pz = F(nz * k);
      mindist = len2(px, py, pz);
      PM3 = 7;
      cross3(DL3[3], DL3[4], DL3[5], F(bx - px), F(by - py), F(bz - pz));
      PW3[0] = F(F(Math.sqrt(len2(_v.x, _v.y, _v.z))) / s);
      cross3(DL3[6], DL3[7], DL3[8], F(cx - px), F(cy - py), F(cz - pz));
      PW3[1] = F(F(Math.sqrt(len2(_v.x, _v.y, _v.z))) / s);
      PW3[2] = F(1 - F(PW3[0] + PW3[1]));
    }
    return mindist;
  }
  return -1;
}

function det(ax, ay, az, bx, by, bz, cx, cy, cz) {
  let v = F(F(ay * bz) * cx);
  v = F(v + F(F(az * bx) * cy));
  v = F(v - F(F(ax * bz) * cy));
  v = F(v - F(F(ay * bx) * cz));
  v = F(v + F(F(ax * by) * cz));
  v = F(v - F(F(az * by) * cx));
  return v;
}

const V4 = new Float64Array(12);
const DL4 = new Float64Array(9);
const PW4 = new Float64Array(4);
let PM4 = 0;
function po4(ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz) {
  V4[0] = ax; V4[1] = ay; V4[2] = az; V4[3] = bx; V4[4] = by; V4[5] = bz;
  V4[6] = cx; V4[7] = cy; V4[8] = cz; V4[9] = dx; V4[10] = dy; V4[11] = dz;
  DL4[0] = F(ax - dx); DL4[1] = F(ay - dy); DL4[2] = F(az - dz);
  DL4[3] = F(bx - dx); DL4[4] = F(by - dy); DL4[5] = F(bz - dz);
  DL4[6] = F(cx - dx); DL4[7] = F(cy - dy); DL4[8] = F(cz - dz);
  const vl = det(DL4[0], DL4[1], DL4[2], DL4[3], DL4[4], DL4[5], DL4[6], DL4[7], DL4[8]);
  cross3(F(bx - cx), F(by - cy), F(bz - cz), F(ax - bx), F(ay - by), F(az - bz));
  const ng = F(vl * dot3(ax, ay, az, _v.x, _v.y, _v.z)) <= 0;
  if (ng && Math.abs(vl) > 0) {
    let mindist = -1;
    PW3[0] = 0; PW3[1] = 0; PW3[2] = 0; PM3 = 0; // the engine's subw, subm: fresh for each call
    for (let i = 0; i < 3; i++) {
      const j = IMD3[i];
      cross3(DL4[i * 3], DL4[i * 3 + 1], DL4[i * 3 + 2], DL4[j * 3], DL4[j * 3 + 1], DL4[j * 3 + 2]);
      const s = F(vl * dot3(dx, dy, dz, _v.x, _v.y, _v.z));
      if (s > 0) {
        const subd = po3(V4[i * 3], V4[i * 3 + 1], V4[i * 3 + 2], V4[j * 3], V4[j * 3 + 1], V4[j * 3 + 2], dx, dy, dz);
        if (mindist < 0 || subd < mindist) {
          mindist = subd;
          PM4 = (PM3 & 1 ? 1 << i : 0) + (PM3 & 2 ? 1 << j : 0) + (PM3 & 4 ? 8 : 0);
          PW4[i] = PW3[0];
          PW4[j] = PW3[1];
          PW4[IMD3[j]] = 0;
          PW4[3] = PW3[2];
        }
      }
    }
    if (mindist < 0) {
      mindist = 0;
      PM4 = 15;
      PW4[0] = F(det(cx, cy, cz, bx, by, bz, dx, dy, dz) / vl);
      PW4[1] = F(det(ax, ay, az, cx, cy, cz, dx, dy, dz) / vl);
      PW4[2] = F(det(bx, by, bz, ax, ay, az, dx, dy, dz) / vl);
      PW4[3] = F(1 - F(F(PW4[0] + PW4[1]) + PW4[2]));
    }
    return mindist;
  }
  return -1;
}

/**
 * GJK's verdict for the upright capsule (centre c, radius r, full height h) swept by m against
 * box i: true when it finds them apart (Godot's solve_distance returns true). All inputs are the
 * engine's single-precision values.
 */
export function gjkSeparated(world, i, cx, cy, cz, r, h, mx, my, mz) {
  const d = world.data, o = i * B;
  g.ox = F(d[o]); g.oy = F(d[o + 1]); g.oz = F(d[o + 2]);
  // rows[r][c] = axis c's component r
  g.r00 = F(d[o + AX]); g.r10 = F(d[o + AX + 1]); g.r20 = F(d[o + AX + 2]);
  g.r01 = F(d[o + AY]); g.r11 = F(d[o + AY + 1]); g.r21 = F(d[o + AY + 2]);
  g.r02 = F(d[o + AZ]); g.r12 = F(d[o + AZ + 1]); g.r22 = F(d[o + AZ + 2]);
  g.hx = F(d[o + HX]); g.hy = F(d[o + HX + 1]); g.hz = F(d[o + HX + 2]);
  g.cx = cx; g.cy = cy; g.cz = cz; g.r = r; g.hh = F(F(h * 0.5) - r);
  g.mx = mx; g.my = my; g.mz = mz;
  // guess: the box's origin - the capsule's
  rayX = F(g.ox - cx); rayY = F(g.oy - cy); rayZ = F(g.oz - cz);
  let iterations = 0;
  let alpha = 0;
  let clastw = 0;
  freeV[0] = 0; freeV[1] = 1; freeV[2] = 2; freeV[3] = 3;
  nfree = 4;
  let current = 0;
  let status = 0; // 0 valid, 1 inside, 2 failed
  simRank[0] = 0; simRank[1] = 0;
  const sqrl = len2(rayX, rayY, rayZ);
  if (sqrl > 0) appendVertex(0, -rayX, -rayY, -rayZ); else appendVertex(0, 1, 0, 0);
  simP[0] = 1;
  const v0 = simC[0];
  rayX = svW[v0 * 3]; rayY = svW[v0 * 3 + 1]; rayZ = svW[v0 * 3 + 2];
  for (let k = 0; k < 4; k++) { lastw[k * 3] = rayX; lastw[k * 3 + 1] = rayY; lastw[k * 3 + 2] = rayZ; }
  do {
    const next = 1 - current;
    const cs = current, ns = next;
    const rl = F(Math.sqrt(len2(rayX, rayY, rayZ)));
    if (rl < GJK_MIN_DISTANCE) { status = 1; break; }
    appendVertex(cs, -rayX, -rayY, -rayZ);
    const wv = simC[cs * 4 + simRank[cs] - 1];
    const wx = svW[wv * 3], wy = svW[wv * 3 + 1], wz = svW[wv * 3 + 2];
    let found = false;
    for (let k = 0; k < 4; k++) {
      if (len2(F(wx - lastw[k * 3]), F(wy - lastw[k * 3 + 1]), F(wz - lastw[k * 3 + 2])) < GJK_DUPLICATED_EPS) { found = true; break; }
    }
    if (found) { removeVertex(current); break; }
    clastw = (clastw + 1) & 3;
    lastw[clastw * 3] = wx; lastw[clastw * 3 + 1] = wy; lastw[clastw * 3 + 2] = wz;
    const omega = F(dot3(rayX, rayY, rayZ, wx, wy, wz) / rl);
    alpha = Math.max(omega, alpha);
    if (F(F(rl - alpha) - F(GJK_ACCURACY * rl)) <= 0) { removeVertex(current); break; }
    let sqdist = -1;
    const rank = simRank[cs];
    const c0 = simC[cs * 4] * 3, c1 = simC[cs * 4 + 1] * 3, c2 = simC[cs * 4 + 2] * 3, c3 = simC[cs * 4 + 3] * 3;
    if (rank === 2) {
      sqdist = po2(svW[c0], svW[c0 + 1], svW[c0 + 2], svW[c1], svW[c1 + 1], svW[c1 + 2]);
      weights[0] = PW2[0]; weights[1] = PW2[1]; mask = PM2;
    } else if (rank === 3) {
      sqdist = po3(svW[c0], svW[c0 + 1], svW[c0 + 2], svW[c1], svW[c1 + 1], svW[c1 + 2], svW[c2], svW[c2 + 1], svW[c2 + 2]);
      weights[0] = PW3[0]; weights[1] = PW3[1]; weights[2] = PW3[2]; mask = PM3;
    } else if (rank === 4) {
      sqdist = po4(svW[c0], svW[c0 + 1], svW[c0 + 2], svW[c1], svW[c1 + 1], svW[c1 + 2],
        svW[c2], svW[c2 + 1], svW[c2 + 2], svW[c3], svW[c3 + 1], svW[c3 + 2]);
      weights[0] = PW4[0]; weights[1] = PW4[1]; weights[2] = PW4[2]; weights[3] = PW4[3]; mask = PM4;
    }
    if (sqdist >= 0) {
      simRank[ns] = 0;
      rayX = 0; rayY = 0; rayZ = 0;
      current = next;
      for (let k = 0; k < rank; k++) {
        const v = simC[cs * 4 + k];
        if (mask & (1 << k)) {
          simC[ns * 4 + simRank[ns]] = v;
          simP[ns * 4 + simRank[ns]++] = weights[k];
          rayX = F(rayX + F(svW[v * 3] * weights[k]));
          rayY = F(rayY + F(svW[v * 3 + 1] * weights[k]));
          rayZ = F(rayZ + F(svW[v * 3 + 2] * weights[k]));
        } else {
          freeV[nfree++] = v;
        }
      }
      if (mask === 15) status = 1;
    } else {
      removeVertex(current);
      break;
    }
    if (++iterations >= GJK_MAX_ITERATIONS) status = 2;
  } while (status === 0);
  return status === 0;
}
