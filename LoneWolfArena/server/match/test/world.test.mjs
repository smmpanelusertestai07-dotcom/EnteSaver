// The map as data (src/core/world.js) against brute force over every box: the grid's rays and
// queries find exactly what a scan of all boxes finds, with shield walls going up and coming down
// (the standing walls' boxes are kept apart, in order), and the sight test (blocked / clear) gives
// raycast's answer.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { World, BOX, BOX_STRIDE, LAYER_WORLD, LAYER_SHIELD, MASK_SIGHT } from '../src/core/world.js';
import { Rng } from '../src/core/combat.js';
import { SHIELD } from '../src/core/gen/weapons.js';
import MAP from '../src/core/gen/map_cargo.js';

const [RX, RZ, RW, RH] = MAP.map_rect;

/** Where a ray enters box i (its own frame's slabs) before maxT; -1: it misses or starts inside. */
function rayOne(w, i, ox, oy, oz, dx, dy, dz, maxT) {
  const d = w.data, o = i * BOX_STRIDE;
  const px = ox - d[o + BOX.CX], py = oy - d[o + BOX.CX + 1], pz = oz - d[o + BOX.CX + 2];
  let t0 = 0, t1 = maxT, inside = true;
  for (let k = 0; k < 3; k++) {
    const a = o + BOX.AX + k * 3;
    const p = px * d[a] + py * d[a + 1] + pz * d[a + 2];
    const v = dx * d[a] + dy * d[a + 1] + dz * d[a + 2];
    const h = d[o + BOX.HX + k];
    if (p < -h || p > h) inside = false;
    if (Math.abs(v) < 1e-12) { if (p < -h || p > h) return -1; continue; }
    t0 = Math.max(t0, Math.min((-h - p) / v, (h - p) / v));
    t1 = Math.min(t1, Math.max((-h - p) / v, (h - p) / v));
    if (t0 > t1) return -1;
  }
  return inside || !(t0 > 0) ? -1 : t0;
}

/** The nearest box on mask a ray meets within maxT, by a scan of every box (null: none). */
function bruteRay(w, ox, oy, oz, dx, dy, dz, maxT, mask) {
  const d = w.data;
  let best = maxT, found = -1;
  for (let i = 0; i < w.total; i++) {
    const o = i * BOX_STRIDE;
    if (!d[o + BOX.ON] || !(d[o + BOX.LAYER] & mask)) continue;
    const t = rayOne(w, i, ox, oy, oz, dx, dy, dz, best);
    if (t >= 0 && t < best) { best = t; found = i; }
  }
  return found < 0 ? null : { t: best, box: found };
}

/** The boxes on mask whose AABB meets the given one, ascending, by a scan of every box. */
function bruteQuery(w, x0, y0, z0, x1, y1, z1, mask) {
  const d = w.data, out = [];
  for (let i = 0; i < w.total; i++) {
    const o = i * BOX_STRIDE;
    if (!d[o + BOX.ON] || !(d[o + BOX.LAYER] & mask)) continue;
    if (d[o + BOX.MIN] > x1 || d[o + BOX.MAX] < x0 || d[o + BOX.MIN + 1] > y1 || d[o + BOX.MAX + 1] < y0
      || d[o + BOX.MIN + 2] > z1 || d[o + BOX.MAX + 2] < z0) continue;
    out.push(i);
  }
  return out;
}

/** A world of the real map with walls raised and taken down at random (seeded). */
function walledWorld(rng, slots = 40) {
  const w = new World(MAP, slots);
  const up = [];
  for (let i = 0; i < 30; i++) {
    if (up.length && rng.next() < 0.35) {
      const s = up.splice(rng.int(up.length), 1)[0];
      w.removeWall(s);
    } else {
      const s = w.addWall(rng.range(RX + 4, RX + RW - 4), 0, rng.range(RZ + 4, RZ + RH - 4), rng.range(0, 6.28), SHIELD);
      if (s >= 0) up.push(s);
    }
  }
  return { w, up };
}

test('the standing walls: their boxes kept in order, the rest of the slots never looked at', () => {
  const rng = new Rng(11);
  const { w, up } = walledWorld(rng);
  const want = up.flatMap((s) => [0, 1, 2].map((k) => w.wallFirst + s * 3 + k)).sort((a, b) => a - b);
  assert.deepEqual([...w.wallBoxes.subarray(0, w.wallBoxCount)], want);
  for (const s of up) w.removeWall(s);
  assert.equal(w.wallBoxCount, 0);
  w.removeWall(0);                               // not standing: nothing happens
  assert.equal(w.wallBoxCount, 0);
  // every slot taken: no more walls, none lost
  for (let i = 0; i < w.wallSlots; i++) assert.equal(w.addWall(0, 0, 0, 0, SHIELD), i);
  assert.equal(w.addWall(0, 0, 0, 0, SHIELD), -1);
  assert.equal(w.wallBoxCount, w.wallSlots * 3);
});

test('rays and queries: the grid finds what a scan of every box finds, walls and barriers too', () => {
  const rng = new Rng(5);
  for (const barriers of [true, false]) {
    const { w } = walledWorld(rng);
    w.setBarriers(barriers);
    const hit = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };
    let hits = 0, wallHits = 0;
    for (let i = 0; i < 4000; i++) {
      const ox = rng.range(RX - 5, RX + RW + 5), oy = rng.range(-0.5, 7), oz = rng.range(RZ - 5, RZ + RH + 5);
      let dx = rng.range(-1, 1), dy = rng.range(-0.4, 0.4), dz = rng.range(-1, 1);
      if (i % 50 === 0) { dx = 0; dz = rng.next() < 0.5 ? 1 : -1; dy = 0; }   // along an axis
      const len = Math.hypot(dx, dy, dz) || 1;
      dx /= len; dy /= len; dz /= len;
      const maxT = rng.range(0.5, 90);
      for (const mask of [LAYER_WORLD, LAYER_SHIELD, MASK_SIGHT]) {
        const ref = bruteRay(w, ox, oy, oz, dx, dy, dz, maxT, mask);
        const got = w.raycast(ox, oy, oz, dx, dy, dz, maxT, mask, hit);
        assert.equal(got, ref !== null, `ray ${i}: hit ${got} against ${ref !== null}`);
        assert.equal(w.blocked(ox, oy, oz, dx, dy, dz, maxT, mask), got, `ray ${i}: blocked is raycast's answer`);
        if (ref) {
          // the nearest box (when two meet the ray at the same distance, either: they touch there)
          assert.ok(Math.abs(hit.t - ref.t) < 1e-9, `ray ${i}: the nearest at ${hit.t} against ${ref.t}`);
          if (hit.box !== ref.box) assert.ok(Math.abs(rayOne(w, hit.box, ox, oy, oz, dx, dy, dz, maxT) - ref.t) < 1e-9, `ray ${i}: a tie`);
          hits++;
          if (hit.box >= w.wallFirst) wallHits++;
        }
        const bx = ox + dx * maxT, by = oy + dy * maxT, bz = oz + dz * maxT;
        assert.equal(w.clear(ox, oy, oz, bx, by, bz, mask), maxT < 0.01 || ref === null);
      }
      const x0 = rng.range(RX, RX + RW), z0 = rng.range(RZ, RZ + RH), y0 = rng.range(-1, 5);
      const x1 = x0 + rng.range(0, 6), y1 = y0 + rng.range(0, 3), z1 = z0 + rng.range(0, 6);
      for (const mask of [LAYER_WORLD, LAYER_SHIELD, MASK_SIGHT]) {
        const n = w.query(x0, y0, z0, x1, y1, z1, mask);
        assert.deepEqual([...w.results.subarray(0, n)], bruteQuery(w, x0, y0, z0, x1, y1, z1, mask), `query ${i}`);
      }
    }
    assert.ok(hits > 1000 && wallHits > 20, `the rays met boxes (${hits}) and walls (${wallHits})`);
  }
});
