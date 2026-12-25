// THE CONTACTS OF THE BIG MAP: world.js capsuleBoxContacts in single precision, step by step as the phone's own
// (Core.Rules/Motion/GodotCollision.cs BoxCapsuleSat). Two hundred metres from the middle a single is good to a hundredth of a
// millimetre and no more, so a body at a corner slides to the one side here and to the other there unless both round alike.
// `F` stands round every operation the phone rounds. Nothing is allocated.
import { BOX } from '../world.js';

const F = Math.fround, { HX, AX } = BOX;
const EPS = F(0.00001), FACE_FROM = 0.9998, EDGE_BELOW = Math.sqrt(1.0 - 0.99999998 * 0.99999998);
const POINT = 0, EDGE = 1, FACE = 2, SIGNS = [-1, 1, 1, 1, 1, -1, -1, -1];

const dot = (ax, ay, az, bx, by, bz) => F(F(F(ax * bx) + F(ay * by)) + F(az * bz));
const det2 = (a, b, c, d) => F(F(a * b) - F(c * d));

// one test at a time: the box, the capsule (centre, radius, half its middle part), the margin, the best axis so far
let d = null, o = 0, cx = 0, cy = 0, cz = 0, r = 0, hh = 0, margin = 0, best = 0, bx = 0, by = 0, bz = 0;
let ux = 0, uy = 0, uz = 0;                                                    // unit()'s, world()'s and near()'s result
let nA = 0, nB = 0, tA = 0, tB = 0, made = 0, swap = false, nx = 0, ny = 0, nz = 0, sink = null;
let px = 0, py = 0, pz = 0, pd = 0;                                            // plane()'s
let A = new Float32Array(12), B = new Float32Array(12), c1 = new Float32Array(96), c2 = new Float32Array(96);
const h3 = new Float32Array(3), n3 = new Float32Array(3), p3 = new Float32Array(3), four = new Float32Array(4);

function unit(x, y, z) {
  const l2 = dot(x, y, z, x, y, z);
  if (l2 === 0 || !Number.isFinite(l2)) { ux = uy = uz = 0; return; }
  const l = F(Math.sqrt(l2));
  ux = F(x / l); uy = F(y / l); uz = F(z / l);
}
/** A direction along the box's own axis k. */
const along = (k, x, y, z) => dot(d[o + AX + k * 3], d[o + AX + k * 3 + 1], d[o + AX + k * 3 + 2], x, y, z);
/** A point of the box's own space in the world. */
function world(x, y, z) {
  const a = o + AX;
  ux = F(dot(d[a], d[a + 3], d[a + 6], x, y, z) + d[o]);
  uy = F(dot(d[a + 1], d[a + 4], d[a + 7], x, y, z) + d[o + 1]);
  uz = F(dot(d[a + 2], d[a + 5], d[a + 8], x, y, z) + d[o + 2]);
}

function test(x, y, z) {
  if (Math.abs(x) < EPS && Math.abs(y) < EPS && Math.abs(z) < EPS) { x = 0; y = 1; z = 0; }
  const len = dot(Math.abs(along(0, x, y, z)), Math.abs(along(1, x, y, z)), Math.abs(along(2, x, y, z)), d[o + HX], d[o + HX + 1], d[o + HX + 2]);
  const dist = dot(x, y, z, d[o], d[o + 1], d[o + 2]), minA = F(dist - len), maxA = F(dist + len);
  unit(x, y, z);
  const qx = F(ux * r), qz = F(uz * r);
  let qy = F(uy * r);
  qy = F(qy + (qy > 0 ? hh : -hh));
  const half = F(F(maxA - minA) * 0.5), mid = F(F(minA + maxA) * 0.5);
  let minB = F(F(F(dot(x, y, z, F(cx - qx), F(cy - qy), F(cz - qz)) - margin) - half) - mid);
  const maxB = F(F(F(dot(x, y, z, F(qx + cx), F(qy + cy), F(qz + cz)) + margin) + half) - mid);
  if (minB > 0 || maxB < 0) return false;
  if (minB < 0) minB = -minB;
  if (maxB < minB) {
    if (maxB < best) { best = maxB; bx = x; by = y; bz = z; }
  } else if (minB < best) { best = minB; bx = -x; by = -y; bz = -z; }
  return true;
}
const testUnit = (x, y, z) => { unit(x, y, z); return test(ux, uy, uz); };

/** world.js capsuleBoxContacts for a map that asks for this one (map.contacts). */
export function contactsSingle(w, i, x, y, z, radius, h, m, out) {
  d = w.data; o = i * 24; cx = F(x); cy = F(y); cz = F(z); r = F(radius); hh = F(h * 0.5 - radius); margin = F(m);
  best = 1e15; bx = by = bz = 0;
  for (let k = 0; k < 3; k++) if (!testUnit(d[o + AX + k * 3], d[o + AX + k * 3 + 1], d[o + AX + k * 3 + 2])) return false;
  for (let k = 0; k < 3; k++) {                                                // a side of the box x the capsule's axis (0, 1, 0)
    const ax = -d[o + AX + k * 3 + 2], az = d[o + AX + k * 3];
    if (dot(ax, 0, az, ax, 0, az) < EPS) continue;
    if (!testUnit(ax, 0, az)) return false;
  }
  const hx = d[o + HX], hy = d[o + HX + 1], hz = d[o + HX + 2];
  for (let k = 0; k < 8; k++) {                                                // its corners
    let qx = d[o], qz = d[o + 2];
    for (let l = 0; l < 3; l++) {
      const s = l === 0 ? (k & 4 ? hx : -hx) : l === 1 ? (k & 2 ? hy : -hy) : k & 1 ? hz : -hz;
      qx = F(qx + F(d[o + AX + l * 3] * s)); qz = F(qz + F(d[o + AX + l * 3 + 2] * s));
    }
    if (!testUnit(qx, 0, qz)) return false;
  }
  for (let s = 0; s < 2; s++) {                                                // the capsule's two balls
    const sy = F(cy + (s === 0 ? hh : -hh)), rx = F(cx - d[o]), ry = F(sy - d[o + 1]), rz = F(cz - d[o + 2]);
    world(along(0, rx, ry, rz) < 0 ? -hx : hx, along(1, rx, ry, rz) < 0 ? -hy : hy, along(2, rx, ry, rz) < 0 ? -hz : hz);
    unit(F(cx - ux), F(sy - uy), F(cz - uz));
    const qx = ux, qy = uy, qz = uz;
    if (!test(qx, qy, qz)) return false;
    for (let k = 0; k < 3; k++) {
      const ex = d[o + AX + k * 3], ey = d[o + AX + k * 3 + 1], ez = d[o + AX + k * 3 + 2];
      const wx = det2(qy, ez, qz, ey), wy = det2(qz, ex, qx, ez), wz = det2(qx, ey, qy, ex);
      if (!testUnit(det2(wy, ez, wz, ey), det2(wz, ex, wx, ez), det2(wx, ey, wy, ex))) return false;
    }
  }
  sink = out;
  if (bx !== 0 || by !== 0 || bz !== 0) contacts();
  return true;
}

function contacts() {
  unit(along(0, -bx, -by, -bz), along(1, -bx, -by, -bz), along(2, -bx, -by, -bz));
  boxSupports(ux, uy, uz);
  for (let k = 0; k < nA; k++) { world(A[k * 3], A[k * 3 + 1], A[k * 3 + 2]); A[k * 3] = ux; A[k * 3 + 1] = uy; A[k * 3 + 2] = uz; }
  unit(bx, by, bz);
  capsuleSupports(ux, uy, uz);
  for (let k = 0; k < nB; k++) {
    B[k * 3] = F(F(B[k * 3] + cx) + F(bx * margin)); B[k * 3 + 1] = F(F(B[k * 3 + 1] + cy) + F(by * margin)); B[k * 3 + 2] = F(F(B[k * 3 + 2] + cz) + F(bz * margin));
  }
  const e = (nB - 1) * 3, mx = F(F(B[0] + B[e]) * 0.5), my = F(F(B[1] + B[e + 1]) * 0.5), mz = F(F(B[2] + B[e + 2]) * 0.5);
  made = 0; swap = true; nx = bx; ny = by; nz = bz;
  if (tA > tB) {
    swap = false; nx = -bx; ny = -by; nz = -bz;
    supports(B, nB, tB, A, nA, tA);
  } else supports(A, nA, tA, B, nB, tB);
  // they overlap, but the capsule's side line stands just beside the box's face: its middle against the face's plane, or the
  // body hangs in the corner until the stick lets go
  if (made === 0) sink.add(mx, my, mz, F(mx - F(bx * best)), F(my - F(by * best)), F(mz - F(bz * best)), -bx, -by, -bz);
}

function supports(a, na, ta, b, nb, tb) {
  if (ta === POINT && tb === POINT) call(a[0], a[1], a[2], b[0], b[1], b[2], nx, ny, nz);
  else if (ta === POINT && tb === EDGE) { near(a[0], a[1], a[2], b); call(a[0], a[1], a[2], ux, uy, uz, nx, ny, nz); }
  else if (ta === POINT) {
    plane(b);
    const t = F(dot(px, py, pz, a[0], a[1], a[2]) - pd);
    call(a[0], a[1], a[2], F(a[0] - F(px * t)), F(a[1] - F(py * t)), F(a[2] - F(pz * t)), px, py, pz);
  } else if (ta === EDGE && tb === EDGE) edges(a, b);
  else faces(a, na, b, nb);
}

function call(ax, ay, az, qx, qy, qz, x, y, z) {
  made++;
  if (dot(x, y, z, F(qx - ax), F(qy - ay), F(qz - az)) < 0) { x = -x; y = -y; z = -z; }
  if (swap) sink.add(qx, qy, qz, ax, ay, az, -x, -y, -z); else sink.add(ax, ay, az, qx, qy, qz, x, y, z);
}

function boxSupports(x, y, z) {
  n3[0] = x; n3[1] = y; n3[2] = z; h3[0] = d[o + HX]; h3[1] = d[o + HX + 1]; h3[2] = d[o + HX + 2];
  for (let i = 0; i < 3; i++) {
    if (Math.abs(n3[i]) <= FACE_FROM) continue;
    const neg = n3[i] < 0, i1 = (i + 1) % 3, i2 = (i + 2) % 3;
    nA = 4; tA = FACE;
    for (let j = 0; j < 4; j++) {
      const at = (neg ? 3 - j : j) * 3, s = neg ? -1 : 1;                      // (behind: turned, and in the other order)
      A[at + i] = h3[i] * s; A[at + i1] = SIGNS[j * 2] * h3[i1] * s; A[at + i2] = SIGNS[j * 2 + 1] * h3[i2] * s;
    }
    return;
  }
  for (let i = 0; i < 3; i++) {
    if (Math.abs(n3[i]) >= EDGE_BELOW) continue;
    nA = 2; tA = EDGE;
    for (let k = 0; k < 3; k++) p3[k] = k !== i && n3[k] < 0 ? -h3[k] : h3[k];
    for (let k = 0; k < 3; k++) { A[k] = p3[k]; A[3 + k] = k === i ? -p3[k] : p3[k]; }
    return;
  }
  nA = 1; tA = POINT;
  for (let k = 0; k < 3; k++) A[k] = n3[k] < 0 ? -h3[k] : h3[k];
}

function capsuleSupports(x, y, z) {
  if (hh > 0 && Math.abs(y) < EDGE_BELOW) {
    unit(x, 0, z);
    nB = 2; tB = EDGE;
    B[0] = B[3] = F(ux * r); B[1] = hh; B[4] = -hh; B[2] = B[5] = F(uz * r);
  } else {
    nB = 1; tB = POINT;
    B[0] = F(x * r); B[1] = F(F(y * r) + (y > 0 ? hh : -hh)); B[2] = F(z * r);
  }
}

/** The point of the line through b's two nearest to x, y, z: into ux, uy, uz. */
function near(x, y, z, b) {
  const ex = F(b[3] - b[0]), ey = F(b[4] - b[1]), ez = F(b[5] - b[2]), l2 = dot(ex, ey, ez, ex, ey, ez);
  const t = l2 < 1e-20 ? 0 : F(dot(ex, ey, ez, F(x - b[0]), F(y - b[1]), F(z - b[2])) / l2);
  ux = F(b[0] + F(ex * t)); uy = F(b[1] + F(ey * t)); uz = F(b[2] + F(ez * t));
}

function plane(p) {
  const ax = F(p[0] - p[6]), ay = F(p[1] - p[7]), az = F(p[2] - p[8]), qx = F(p[0] - p[3]), qy = F(p[1] - p[4]), qz = F(p[2] - p[5]);
  unit(det2(ay, qz, az, qy), det2(az, qx, ax, qz), det2(ax, qy, ay, qx));
  px = ux; py = uy; pz = uz; pd = dot(px, py, pz, p[0], p[1], p[2]);
}

function edges(a, b) {
  const ax = F(a[3] - a[0]), ay = F(a[4] - a[1]), az = F(a[5] - a[2]), ex = F(b[3] - b[0]), ey = F(b[4] - b[1]), ez = F(b[5] - b[2]);
  const kx = det2(ay, ez, az, ey), ky = det2(az, ex, ax, ez), kz = det2(ax, ey, ay, ex);
  const qx = det2(ky, ez, kz, ey), qy = det2(kz, ex, kx, ez), qz = det2(kx, ey, ky, ex), den = dot(ax, ay, az, qx, qy, qz);
  if (Math.abs(den) < EPS) {
    unit(ax, ay, az);
    const x = ux, y = uy, z = uz, da = dot(x, y, z, a[0], a[1], a[2]), db = dot(x, y, z, b[0], b[1], b[2]);
    const fx = F(a[0] - F(x * da)), fy = F(a[1] - F(y * da)), fz = F(a[2] - F(z * da)), gx = F(b[0] - F(x * db)), gy = F(b[1] - F(y * db)), gz = F(b[2] - F(z * db));
    four[0] = da; four[1] = dot(x, y, z, a[3], a[4], a[5]); four[2] = db; four[3] = dot(x, y, z, b[3], b[4], b[5]);
    four.sort();
    for (let k = 1; k <= 2; k++) {
      const vx = F(x * four[k]), vy = F(y * four[k]), vz = F(z * four[k]);
      call(F(fx + vx), F(fy + vy), F(fz + vz), F(gx + vx), F(gy + vy), F(gz + vz), nx, ny, nz);
    }
    return;
  }
  let t = F(F(dot(qx, qy, qz, b[0], b[1], b[2]) - dot(a[0], a[1], a[2], qx, qy, qz)) / den);
  t = t < 0 ? 0 : t > 1 ? 1 : t;
  const x = F(a[0] + F(ax * t)), y = F(a[1] + F(ay * t)), z = F(a[2] + F(az * t));
  near(x, y, z, b);
  const l = F(Math.sqrt(dot(kx, ky, kz, kx, ky, kz)));
  if (l > F(1e-3)) call(x, y, z, ux, uy, uz, F(kx / l), F(ky / l), F(kz / l)); else call(x, y, z, ux, uy, uz, nx, ny, nz);
}

/** a (an edge or a face) cut off at the sides of the face b, each point left against b's plane. */
function faces(a, na, b, nb) {
  let src = c1, dst = c2, len = na;
  for (let k = 0; k < na * 3; k++) src[k] = a[k];
  plane(b);
  for (let i = 0; i < nb; i++) {
    const e0 = i * 3, e1 = ((i + 1) % nb) * 3, ex = F(b[e0] - b[e1]), ey = F(b[e0 + 1] - b[e1 + 1]), ez = F(b[e0 + 2] - b[e1 + 2]);
    unit(det2(ey, pz, ez, py), det2(ez, px, ex, pz), det2(ex, py, ey, px));
    const x = ux, y = uy, z = uz, off = dot(x, y, z, b[e0], b[e0 + 1], b[e0 + 2]), line = len === 2;
    let n = 0;
    for (let j = 0; j < len; j++) {
      const p = j * 3, q = ((j + 1) % len) * 3;
      const t0 = F(dot(x, y, z, src[p], src[p + 1], src[p + 2]) - off), t1 = F(dot(x, y, z, src[q], src[q + 1], src[q + 2]) - off);
      if (t0 <= 0) { dst[n * 3] = src[p]; dst[n * 3 + 1] = src[p + 1]; dst[n * 3 + 2] = src[p + 2]; n++; }
      if (F(t0 * t1) < 0 && !(line && j)) {
        const lx = F(src[q] - src[p]), ly = F(src[q + 1] - src[p + 1]), lz = F(src[q + 2] - src[p + 2]), t = F(-t0 / dot(x, y, z, lx, ly, lz));
        dst[n * 3] = F(src[p] + F(lx * t)); dst[n * 3 + 1] = F(src[p + 1] + F(ly * t)); dst[n * 3 + 2] = F(src[p + 2] + F(lz * t)); n++;
      }
    }
    len = n;
    [src, dst] = [dst, src];
  }
  for (let i = 0; i < len; i++) {
    const x = src[i * 3], y = src[i * 3 + 1], z = src[i * 3 + 2], t = F(dot(px, py, pz, x, y, z) - pd);
    const qx = F(x - F(px * t)), qy = F(y - F(py * t)), qz = F(z - F(pz * t));
    if (dot(nx, ny, nz, x, y, z) < dot(nx, ny, nz, qx, qy, qz)) call(x, y, z, qx, qy, qz, px, py, pz);
  }
}
