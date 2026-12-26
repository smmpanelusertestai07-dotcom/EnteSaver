// Combat on the room (design/MATCH_SERVER.txt COMBAT, LAG COMPENSATION, AIM ASSIST): the fighter's
// state, its weapons (weapon_state.gd), the shot (player.gd's ray from the camera's pivot, its
// bullet magnetism and drag headshot judged by the room, the spread with the room's own random
// numbers, fighter.gd's perform_shot and its cover check from the muzzle), the hit shapes per
// stance (src/core/gen/hit_shapes.js) where the shooter saw them, the damage (weapons.gd: falloff,
// zone, penetration; fighter.gd: the armour, whole points), the recoil the room adds, the fists,
// the med kit, the frag (grenade.gd) and the shield wall (fighter.gd shield_spot). The numbers are
// all generated from the game (src/core/gen/weapons.js).
//
// A phone's input is only ever a wish: nothing here takes a position, a hit or a number from it.
// The match (rules.js) owns the fighters and hears what happens through its on* methods.

import { WEAPONS, WEAPON_IDS, KIT, ARMOUR, FIGHTER, PLAYER, GRENADE, SHIELD } from './gen/weapons.js';
import HIT from './gen/hit_shapes.js';
import { LAYER_WORLD, LAYER_SHIELD, MASK_SIGHT } from './world.js';
import { MoveState, STAND, CROUCH, PRONE, setStance, easeEye, fighterNumbers, resetMove } from './motion.js';
import { partsOf, tiltFor, PRONE_FIRE_CONE } from './bodies.js';
import { RECOIL_KEEP, q } from './codec.js';

export const N = fighterNumbers(FIGHTER);
export const GUN = KIT.GUN, FISTS = KIT.FISTS, SIDE = KIT.SIDE;
export const FISTS_ID = WEAPON_IDS.indexOf('fists');
export const SIDEARM_ID = WEAPON_IDS.indexOf(KIT.SIDEARM);
export const DEFAULT_PICK = WEAPON_IDS.indexOf(KIT.DEFAULT_PICK);
export const PICKABLE_COUNT = KIT.PICKABLE.length;
export const NO_WEAPON = 255;
export const ZONE = { HEAD: 0, BODY: 1, LIMB: 2, STORM: 3, FALL: 4 }; // STORM: the safe zone's damage
export const CAUSE = { GUN: 0, FISTS: 1, FRAG: 2, ZONE: 3, FALL: 4, BLEED: 5 };
export const WHAT = { NOTHING: 0, MAP: 1, WALL: 2, FIGHTER: 3 };
export const HIT_FLAG = { OUT: 1, KNOCKED: 2, FINISHED: 4, WALL: 8 };
export const HISTORY = 26;               // ticks of positions kept for the rewind (room.js REWIND 20, and room)
export const FIRE_MOVE_S = 0.2;          // fighter.gd is_firing_recently
export const HEAL_TIME = FIGHTER.HEAL_WINDUP + FIGHTER.HEAL_AMOUNT / FIGHTER.HEAL_RATE;
export const WALL_BLAST = 250;           // grenade.gd: what a frag takes from a wall within RADIUS

const DEG = Math.PI / 180;
const TAU = Math.PI * 2;
const HELMET = ARMOUR.HELMET_REDUCTION;
const VEST = ARMOUR.VEST_REDUCTION;
/** weapons.gd blast_mult: an explosion's factor before the armour, so the vest stops only VEST_EXPLOSION of it. */
export const BLAST_MULT = (1 - ARMOUR.VEST_EXPLOSION) / (1 - VEST);
/** ... for a vest that stops `vest` of a bullet's hit: less of an explosion in the same share. */
const blastMult = (vest) => (vest === VEST ? BLAST_MULT : (1 - (ARMOUR.VEST_EXPLOSION * vest) / VEST) / (1 - vest));
export const PITCH_MIN = PLAYER.PITCH_MIN * DEG;
export const PITCH_MAX = PLAYER.PITCH_MAX * DEG;
const MASK_SHOT = LAYER_WORLD | LAYER_SHIELD; // (fighters' hit shapes are tested apart)
const ASSIST = PLAYER.ASSIST;
const MAGNET_KEEP = 0.1;                 // player.gd _magnet_dir
const SPRING_MARGIN = 0.08;              // player.gd's SpringArm3D margin

/**
 * Where the view hangs whose line a shot goes along (m; the phone's PlayerCamera.cs has the same numbers): DIST behind its pivot, and the pivot
 * SIDE right of the eyes (SIDE_ADS aiming) and viewRaise over them + 0.02. It is at his head's height while he stands: over a wall that hides
 * him he sees no more than he shows.
 */
export const VIEW = { DIST: 3, SIDE: 0.48, SIDE_ADS: 0.42, RAISE_CROUCH: 0.22, RAISE_PRONE: 0.09 };

/** How far over the eyes (+ 0.02) the view's pivot is while they are `eye` up: 0 standing, RAISE_CROUCH crouched, RAISE_PRONE lying, on the way between. */
export function viewRaise(eye) {
  const { EYE_HEIGHT: stand, CROUCH_EYE: low, PRONE_EYE: flat } = FIGHTER;
  return eye >= low ? VIEW.RAISE_CROUCH * clamp((stand - eye) / (stand - low), 0, 1)
    : VIEW.RAISE_PRONE + (VIEW.RAISE_CROUCH - VIEW.RAISE_PRONE) * clamp((eye - flat) / (low - flat), 0, 1);
}
const MUZZLE_GAP = 0.12;
/** The way from the gun to the point under the crosshair is checked against the map and the walls alone (true: a fighter in it stops the shot too). */
const COVER_RAY_MEETS_FIGHTERS = false;
const GRAVITY = 9.8;                     // the project's default gravity (the frag)
const FRAG_DAMP = 0.1;                   // the project's default linear damp
const FRAG_RADIUS = 0.07;
const FRAG_BOUNCE = 0.35;
const FRAG_FRICTION = 0.8;

const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
const lerp = (a, b, t) => a + (b - a) * t;

// ---------------------------------------------------------------- weapons

/** weapon_state.gd: one weapon's magazine, reserve, cooldown, reload, bloom and burst. */
export class WeaponState {
  constructor(id = FISTS_ID) {
    this.set(id);
  }

  set(id) {
    this.id = id;
    this.def = WEAPONS[id];
    this.ammo = this.def.mag;
    this.reserve = this.def.reserve;
    this.cooldown = 0;
    this.reloading = false;
    this.reloadLeft = 0;
    this.bloom = 0;
    this.burst = 0;
    this.sinceShot = 99;
  }

  infinite() {
    return this.def.mag < 0;
  }

  /** Advances the timers; true when a reload finished on this tick. */
  tick(dt) {
    const d = this.def;
    this.cooldown = Math.max(this.cooldown - dt, 0);
    this.sinceShot += dt;
    if (this.sinceShot > Math.max(0.12, d.interval * 1.2)) this.bloom = Math.max(this.bloom - d.spread_recover * dt, 0);
    if (this.sinceShot > 0.3) this.burst = 0;
    if (this.reloading) {
      this.reloadLeft -= dt;
      if (this.reloadLeft <= 0) {
        this.reloading = false;
        const take = Math.min(d.mag - this.ammo, this.reserve);
        this.ammo += take;
        this.reserve -= take;
        return true;
      }
    }
    return false;
  }

  canReload() {
    return !this.infinite() && !this.reloading && this.ammo < this.def.mag && this.reserve > 0;
  }

  /** The seconds a reload takes: with rounds left in the magazine a new one is all it needs, the bolt stays as it is. */
  reloadTakes() {
    return this.ammo > 0 ? this.def.reload_short : this.def.reload;
  }

  startReload() {
    if (!this.canReload()) return false;
    this.reloading = true;
    this.reloadLeft = this.reloadTakes();
    return true;
  }

  cancelReload() {
    this.reloading = false;
  }

  canFire() {
    return !this.reloading && this.cooldown <= 0 && (this.infinite() || this.ammo > 0);
  }

  onFire() {
    const d = this.def;
    if (!this.infinite()) this.ammo -= 1;
    this.cooldown = d.interval;
    this.sinceShot = 0;
    this.burst += 1;
    if (this.burst >= d.spread_free) this.bloom = Math.min(this.bloom + d.spread_per_shot, d.spread_max);   // (the first bullets of a burst stay on the dot)
  }
}

// ---------------------------------------------------------------- damage (weapons.gd, fighter.gd)

export function damageAt(d, base, dist) {
  const fs = d.falloff_start;
  if (dist <= fs) return base;
  const t = clamp((dist - fs) / Math.max(d.range - fs, 0.001), 0, 1);
  return lerp(base, (base * d.min_damage) / d.damage, t);
}

export function zoneMult(d, zone, dist = 0) {
  if (zone === ZONE.LIMB) return d.limb_mult;
  if (zone !== ZONE.HEAD) return 1;
  const far = clamp((dist - d.falloff_start) / Math.max(d.range - d.falloff_start, 0.001), 0, 1);
  return d.head_mult * lerp(1, d.head_far_mult, far);
}

export function penMult(d, zone, vest = VEST, helmet = HELMET) {
  const pen = clamp(d.pen, 0, 1);
  if (pen <= 0 || zone === ZONE.STORM || zone === ZONE.FALL) return 1;
  const r = zone === ZONE.HEAD ? helmet : vest;
  return (1 - r * (1 - pen)) / Math.max(1 - r, 0.01);
}

/** The share of a hit that gets through his armour (a fighter comes with a level 2 helmet and vest: f.vest, f.helmet). */
export function armorMult(zone, vest = VEST, helmet = HELMET) {
  if (zone === ZONE.STORM || zone === ZONE.FALL) return 1;
  return 1 - (zone === ZONE.HEAD ? helmet : vest);
}

/** fighter.gd hit_points: after the armour; bullets, punches and frags in whole points. */
export function hitPoints(amount, zone, vest = VEST, helmet = HELMET) {
  const dmg = amount * armorMult(zone, vest, helmet);
  return zone === ZONE.STORM || zone === ZONE.FALL ? dmg : Math.round(dmg);
}

/** Weapons.move_mult */
export function moveMult(d) {
  if (d.move !== undefined && !d.melee) return Math.min(d.move, ARMOUR.GUN_MOVE_MAX);
  return ARMOUR.CLASS_MOVE[d.class] ?? 1;
}

// ---------------------------------------------------------------- the room's random numbers

/**
 * xoshiro128**: the room's own numbers, never a phone's. seed: its whole state, four random u32 as a host
 * draws them; or one number, from which splitmix32 makes the four (tests).
 */
export class Rng {
  constructor(seed = 1) {
    this.s = new Uint32Array(4);
    if (typeof seed === 'object') this.s.set(seed);
    else this._spread(seed);
    if (!(this.s[0] | this.s[1] | this.s[2] | this.s[3])) this.s[0] = 1;
  }

  _spread(v) {
    let x = v >>> 0;
    for (let i = 0; i < 4; i++) {
      x = (x + 0x9e3779b9) >>> 0;
      let z = x;
      z = Math.imul(z ^ (z >>> 16), 0x85ebca6b) >>> 0;
      z = Math.imul(z ^ (z >>> 13), 0xc2b2ae35) >>> 0;
      this.s[i] = (z ^ (z >>> 16)) >>> 0;
    }
  }

  /** A 32-bit unsigned integer. */
  u32() {
    const s = this.s;
    const r = Math.imul(rotl(Math.imul(s[1], 5) >>> 0, 7), 9) >>> 0;
    const t = (s[1] << 9) >>> 0;
    s[2] ^= s[0]; s[3] ^= s[1]; s[1] ^= s[2]; s[0] ^= s[3];
    s[2] ^= t;
    s[3] = rotl(s[3], 11);
    return r;
  }

  /** 0 <= x < 1 */
  next() {
    return this.u32() / 4294967296;
  }

  range(lo, hi) {
    return lo + (hi - lo) * this.next();
  }

  /** 0 .. n-1 */
  int(n) {
    return Math.floor(this.next() * n);
  }
}

function rotl(x, k) {
  return ((x << k) | (x >>> (32 - k))) >>> 0;
}

/** Weapons.spread_dir: a direction inside a cone of angleDeg around the unit (fx, fy, fz): into out. */
export function spreadDir(fx, fy, fz, angleDeg, rng, out) {
  if (angleDeg <= 0.001) {
    out.x = fx; out.y = fy; out.z = fz;
    return out;
  }
  const a = angleDeg * DEG * Math.sqrt(rng.next());
  const phi = rng.next() * TAU;
  // Basis.looking_at(forward, up): z = -forward, x = up x z (unit), y = z x x
  let uy = 1, uz = 0;
  if (Math.abs(fy) >= 0.98) { uy = 0; uz = -1; }
  const zx = -fx, zy = -fy, zz = -fz;
  let xx = uy * zz - uz * zy, xy = uz * zx, xz = -uy * zx;
  const xl = Math.hypot(xx, xy, xz);
  xx /= xl; xy /= xl; xz /= xl;
  const yx = zy * xz - zz * xy, yy = zz * xx - zx * xz, yz = zx * xy - zy * xx;
  const lx = Math.sin(a) * Math.cos(phi), ly = Math.sin(a) * Math.sin(phi), lz = -Math.cos(a);
  const dx = xx * lx + yx * ly + zx * lz, dy = xy * lx + yy * ly + zy * lz, dz = xz * lx + yz * ly + zz * lz;
  const l = Math.hypot(dx, dy, dz);
  out.x = dx / l; out.y = dy / l; out.z = dz / l;
  return out;
}

// ---------------------------------------------------------------- hit shapes

const STANCE_KEYS = ['STAND', 'CROUCH', 'PRONE'];
const ZONE_OF = { head: ZONE.HEAD, body: ZONE.BODY, limb: ZONE.LIMB };

function shapeOf(s, key) {
  const h = s.shapes.find((x) => x.key === key);
  if (!h) throw new Error(`hit_shapes.js: no ${key}`);
  return h;
}

/**
 * Each stance's still pose in the fighter's frame (feet at 0, facing -Z): the hit shapes
 * [ax ay az bx by bz r] and their zones, a sphere round them all for a quick miss, and the points
 * the assist reads (player.gd: the head, the chest, the body's line from the feet to the top of
 * the head, the torso's line from the pelvis to between the shoulders).
 */
export const POSES = STANCE_KEYS.map((k) => {
  const s = HIT.stances[k];
  const n = s.shapes.length;
  const shapes = new Float64Array(n * 7);
  const zones = new Uint8Array(n);
  let lo = Infinity, hi = -Infinity;
  for (let i = 0; i < n; i++) {
    const h = s.shapes[i];
    shapes.set([h.a[0], h.a[1], h.a[2], h.b[0], h.b[1], h.b[2], h.r], i * 7);
    zones[i] = ZONE_OF[h.zone];
    lo = Math.min(lo, h.a[1] - h.r, h.b[1] - h.r);
    hi = Math.max(hi, h.a[1] + h.r, h.b[1] + h.r);
  }
  const cy = (lo + hi) * 0.5;
  let reach = 0;
  for (let i = 0; i < n; i++) {
    const o = i * 7;
    for (const e of [0, 3]) {
      reach = Math.max(reach, Math.hypot(shapes[o + e], shapes[o + e + 1] - cy, shapes[o + e + 2]) + shapes[o + 6]);
    }
  }
  const footL = shapeOf(s, 'foot_l').a, footR = shapeOf(s, 'foot_r').a;
  const shoulders = shapeOf(s, 'shoulders');
  const mid = (a, b, up = 0) => [(a[0] + b[0]) * 0.5, (a[1] + b[1]) * 0.5 + up, (a[2] + b[2]) * 0.5];
  return {
    shapes, zones, n, cy, reach,
    eye: s.eye_height,
    head: s.head,
    chest: s.chest,
    top: [s.head[0], s.head[1] + FIGHTER.HEAD_RADIUS, s.head[2]],
    bottom: mid(footL, footR, 0.08),
    pelvis: shapeOf(s, 'belly').b,
    shoulders: mid(shoulders.a, shoulders.b),
    muzzlePivot: s.muzzle_pivot,
    muzzleOffset: s.muzzle_offset,
  };
});

/**
 * fighter.gd _draw_offsets and _update_hitboxes: the lean [x, z] (angles in the pose's frame) of a
 * lying fighter's pose and hit shapes with the floor under it (bodies.js tiltFor, along the way they
 * are turned: the aim's yaw), as every phone draws it; none on its feet. Into out.
 */
export function leanOf(m, out) {
  if (m.stance === PRONE) return tiltFor(m.body, m.yaw, out);
  out[0] = 0; out[1] = 0;
  return out;
}
const _lean = new Float64Array(2);

/** A point of a pose (its frame) for a fighter at p facing yaw, leaning by (ax, az) (leanOf): into out. */
export function posePoint(px, py, pz, yaw, local, out, ax = 0, az = 0) {
  let x = local[0], y = local[1], z = local[2];
  if (ax !== 0 || az !== 0) {
    // Basis(UP, yaw) * Basis.from_euler(Vector3(ax, 0, az)) (bodies.js partsAt: the z turn first, then the x)
    const ca = Math.cos(ax), sa = Math.sin(ax), cz = Math.cos(az), sz = Math.sin(az);
    const u = cz * x - sz * y, v = sz * x + cz * y;
    x = u; y = ca * v - sa * z; z = sa * v + ca * z;
  }
  const c = Math.cos(yaw), s = Math.sin(yaw);
  out.x = px + c * x + s * z;
  out.y = py + y;
  out.z = pz - s * x + c * z;
  return out;
}

function raySphere(ox, oy, oz, dx, dy, dz, cx, cy, cz, r) {
  const mx = ox - cx, my = oy - cy, mz = oz - cz;
  const b = mx * dx + my * dy + mz * dz;
  const c = mx * mx + my * my + mz * mz - r * r;
  if (c <= 0) return -1;                 // starts inside: not a hit (intersect_ray)
  const h = b * b - c;
  if (h < 0) return -1;
  const t = -b - Math.sqrt(h);
  return t >= 0 ? t : -1;
}

function rayCapsule(ox, oy, oz, dx, dy, dz, ax, ay, az, bx, by, bz, r) {
  const bax = bx - ax, bay = by - ay, baz = bz - az;
  const oax = ox - ax, oay = oy - ay, oaz = oz - az;
  const baba = bax * bax + bay * bay + baz * baz;
  if (baba < 1e-12) return raySphere(ox, oy, oz, dx, dy, dz, ax, ay, az, r);
  const bard = bax * dx + bay * dy + baz * dz;
  const baoa = bax * oax + bay * oay + baz * oaz;
  const rdoa = dx * oax + dy * oay + dz * oaz;
  const oaoa = oax * oax + oay * oay + oaz * oaz;
  const s0 = clamp(baoa / baba, 0, 1);
  const qx = oax - bax * s0, qy = oay - bay * s0, qz = oaz - baz * s0;
  if (qx * qx + qy * qy + qz * qz <= r * r) return -1; // starts inside
  const a = baba - bard * bard;
  if (a > 1e-12) {
    const b = baba * rdoa - baoa * bard;
    const c = baba * oaoa - baoa * baoa - r * r * baba;
    const h = b * b - a * c;
    if (h < 0) return -1;
    const t = (-b - Math.sqrt(h)) / a;
    const y = baoa + t * bard;
    if (y > 0 && y < baba) return t >= 0 ? t : -1;
  }
  const t1 = raySphere(ox, oy, oz, dx, dy, dz, ax, ay, az, r);
  const t2 = raySphere(ox, oy, oz, dx, dy, dz, bx, by, bz, r);
  if (t1 < 0) return t2;
  if (t2 < 0) return t1;
  return Math.min(t1, t2);
}

/**
 * The first hit shape of a fighter at p facing yaw in stance s, leaning by (ax, az) (leanOf), that
 * the ray o + t d (d unit) meets with t < maxT: into out {t, zone}; false when none.
 */
export function rayFighter(s, px, py, pz, yaw, ox, oy, oz, dx, dy, dz, maxT, out, ax = 0, az = 0) {
  const pose = POSES[s];
  const c = Math.cos(yaw), sn = Math.sin(yaw);
  const wx = ox - px, wy = oy - py, wz = oz - pz;
  let lox = c * wx - sn * wz, loy = wy, loz = sn * wx + c * wz;
  let ldx = c * dx - sn * dz, ldy = dy, ldz = sn * dx + c * dz;
  if (ax !== 0 || az !== 0) {            // into the leaning frame: posePoint's turns back, the x first
    const ca = Math.cos(ax), sa = Math.sin(ax), cz = Math.cos(az), sz = Math.sin(az);
    let u = ca * loy + sa * loz;
    loz = ca * loz - sa * loy; loy = cz * u - sz * lox; lox = cz * lox + sz * u;
    u = ca * ldy + sa * ldz;
    ldz = ca * ldz - sa * ldy; ldy = cz * u - sz * ldx; ldx = cz * ldx + sz * u;
  }
  const qy = loy - pose.cy;
  const b = lox * ldx + qy * ldy + loz * ldz;
  const cc = lox * lox + qy * qy + loz * loz - pose.reach * pose.reach;
  if (cc > 0 && (b > 0 || b * b - cc < 0)) return false;
  let best = maxT, zone = -1;
  const sh = pose.shapes;
  for (let i = 0; i < pose.n; i++) {
    const o = i * 7;
    const t = rayCapsule(lox, loy, loz, ldx, ldy, ldz, sh[o], sh[o + 1], sh[o + 2], sh[o + 3], sh[o + 4], sh[o + 5], sh[o + 6]);
    if (t >= 0 && t < best) { best = t; zone = pose.zones[i]; }
  }
  if (zone < 0) return false;
  out.t = best; out.zone = zone;
  return true;
}

// ---------------------------------------------------------------- the fighter

export function newStats() {
  return {
    kills: 0, deaths: 0, knocks: 0, revives: 0, damage: 0, taken: 0, healed: 0,
    shots: 0, hits: 0, headshots: 0, headFree: 0, assistAsked: 0, assistHonoured: 0, assistSpent: 0, snapMax: 0,
  };
}

/** One fighter on the room: movement (motion.js), weapons, items, health, the rewind history. */
export class Fighter {
  constructor(slot, team) {
    this.slot = slot;
    this.team = team;
    this.m = new MoveState();
    this.m.alive = false;
    this.hp = FIGHTER.MAX_HP;
    this.hpMax = FIGHTER.MAX_HP;
    this.alive = false;
    this.knocked = false;
    this.knockHp = 0;
    this.knockedBy = -1;
    this.vest = VEST; this.helmet = HELMET;   // the share of a hit his armour stops
    this.gone = false;                 // left the match for good (out until it ends)
    this.weapons = [new WeaponState(DEFAULT_PICK), new WeaponState(FISTS_ID), new WeaponState(SIDEARM_ID)];
    this.current = FISTS;
    this.gunId = NO_WEAPON;            // the kit's gun (255: none yet)
    this.awaitingPick = false;
    this.ads = false;
    this.firing = false;               // FIRE held
    this.healing = false;
    this.healT = 0;
    this.healUsed = false;
    this.medkits = 0; this.walls = 0; this.frags = 0;
    this.wallsUsed = 0; this.fragsUsed = 0;   // this round (the room's spawn cap)
    this.throwLeft = 0;                // s until the frag leaves the hand (0: none)
    this.holdFire = true;
    this.frozen = true;
    this.roundOver = false;
    this.lastShot = -99;               // the match clock (s) at the last shot or punch
    this.recoilPitch = 0;              // degrees: the room's part of the kick
    this.recoilYaw = 0;
    this.pitch = 0;                    // the aim's pitch (its yaw is m.yaw)
    this.reviving = -1;                // the slot this one revives
    this.reviveT = 0;
    this.revivedBy = -1;
    this.outside = 0;                  // s outside the zone this round
    this.inFlood = false;              // outside it now (rules.js _zoneStep): no med kit there
    this.zoneHurt = 0;                 // zone damage not yet told (HURT once a second)
    this.zoneHurtT = 0;
    this.moved = false;                // put somewhere by the room (a spawn): phones do not smooth
    this.fired = false;                // fired since the last snapshot (others' flags)
    this.stepT = 0;                    // footsteps
    this.lookTurn = 0;                 // rad the look turned on the last stepped tick (snaps)
    // the drag headshot's flick (flickStep): one drag headshot per flick, as player.gd
    this.flickSpent = false;           // a drag headshot spent it: no other until it ends
    this.flickPaused = false;          // the spent flick is over (the look paused): the next rise starts one
    this.flickIdle = 0;                // stepped ticks since the look last rose
    this.flickP16 = null;              // the pitch16 of the last input tick the room got from the phone
    this.flickKick16 = 0;              // the kept kick of the room's shots since (pitch16 units)
    this.hTick = new Float64Array(HISTORY).fill(-1);
    this.hx = new Float64Array(HISTORY); this.hy = new Float64Array(HISTORY); this.hz = new Float64Array(HISTORY);
    this.hyaw = new Float64Array(HISTORY);
    this.hs = new Uint8Array(HISTORY);
    this.hax = new Float64Array(HISTORY); this.haz = new Float64Array(HISTORY);   // (leanOf)
    this.stats = newStats();
  }

  weapon() {
    return this.weapons[this.current];
  }

  standing() {
    return this.alive && !this.knocked;
  }

  /** Records where it is at the end of tick n (the rewind). */
  remember(n) {
    const i = n % HISTORY, b = this.m.body;
    this.hTick[i] = n;
    this.hx[i] = b.x; this.hy[i] = b.y; this.hz[i] = b.z;
    this.hyaw[i] = this.m.yaw;
    this.hs[i] = this.m.stance;
    leanOf(this.m, _lean);
    this.hax[i] = _lean[0]; this.haz[i] = _lean[1];
  }

  forget() {
    this.hTick.fill(-1);
  }

  /** Where it was at tick time v (between two kept ticks): into out; false when not kept. */
  at(v, out) {
    const n0 = Math.floor(v), f = v - n0;
    const i0 = ((n0 % HISTORY) + HISTORY) % HISTORY, i1 = (i0 + 1) % HISTORY;
    if (this.hTick[i0] !== n0) return false;
    if (f > 0 && this.hTick[i1] === n0 + 1) {
      out.x = lerp(this.hx[i0], this.hx[i1], f);
      out.y = lerp(this.hy[i0], this.hy[i1], f);
      out.z = lerp(this.hz[i0], this.hz[i1], f);
      let dy = this.hyaw[i1] - this.hyaw[i0];
      dy -= TAU * Math.round(dy / TAU);
      out.yaw = this.hyaw[i0] + dy * f;
      const i = f < 0.5 ? i0 : i1;
      out.stance = this.hs[i];
      // (lying on both ticks its lean goes with its yaw; else it has the one of its stance's tick)
      const both = this.hs[i0] === this.hs[i1];
      out.ax = both ? lerp(this.hax[i0], this.hax[i1], f) : this.hax[i];
      out.az = both ? lerp(this.haz[i0], this.haz[i1], f) : this.haz[i];
    } else {
      out.x = this.hx[i0]; out.y = this.hy[i0]; out.z = this.hz[i0];
      out.yaw = this.hyaw[i0]; out.stance = this.hs[i0];
      out.ax = this.hax[i0]; out.az = this.haz[i0];
    }
    return true;
  }
}

/** Where a fighter is for a shot seen at tick time `view` (-1: now): into out. */
export function poseAt(f, view, out) {
  if (view < 0 || !f.at(view, out)) {
    const b = f.m.body;
    out.x = b.x; out.y = b.y; out.z = b.z; out.yaw = f.m.yaw; out.stance = f.m.stance;
    leanOf(f.m, _lean);
    out.ax = _lean[0]; out.az = _lean[1];
  }
  return out;
}

/** What move_speed and set_sprint read, from the fighter's state (before each movement step). */
export function syncMove(f) {
  const m = f.m, d = f.weapon().def;
  m.moveMult = moveMult(d);
  m.fireMove = d.fire_move;
  m.ads = f.ads;
  m.healing = f.healing;
  m.reviving = f.reviving >= 0;
  m.knocked = f.knocked;
  m.alive = f.alive;
  m.firing = f.firing;
}

/** fighter.gd _physics_process's start: the stance change runs out (no shot until it has), and the eye follows it. */
export function beginStep(f, dt) {
  f.m.stanceLock = Math.max(f.m.stanceLock - dt, 0);
  easeEye(f.m, N);
}

/** set_loadout: the kit (the gun, the fists, the sidearm), all full, the gun in hand. */
export function setLoadout(f, gunId) {
  if (!(gunId >= 0 && gunId < PICKABLE_COUNT)) gunId = DEFAULT_PICK;
  f.awaitingPick = false;
  f.gunId = gunId;
  f.weapons[GUN].set(gunId);
  f.weapons[FISTS].set(FISTS_ID);
  f.weapons[SIDE].set(SIDEARM_ID);
  f.current = GUN;
  syncMove(f);
}

/** await_pick: the fists in hand until the pick. */
export function awaitPick(f) {
  f.weapon().cancelReload();
  f.current = FISTS;
  f.awaitingPick = true;
  syncMove(f);
}

export function canDraw(f, index) {
  return index >= 0 && index <= 2 && (!f.awaitingPick || index === FISTS) && (index === FISTS || f.gunId !== NO_WEAPON);
}

/** player.gd select_weapon (fighter.gd switch_weapon, and the sight comes down). */
export function switchWeapon(f, index) {
  if (index === f.current || !canDraw(f, index) || !f.alive || f.knocked) return false;
  f.weapon().cancelReload();
  f.current = index;
  const w = f.weapon();
  w.cooldown = Math.max(w.cooldown, w.def.equip);
  f.ads = false;
  syncMove(f);
  return true;
}

/** reset_for_round: alive at a spawn with full health and items, the round's gun full again. */
export function resetForRound(f, x, y, z, yaw, hpMax) {
  f.alive = true;
  f.roundOver = false;
  f.knocked = false;
  f.knockHp = 0;
  f.knockedBy = -1;
  f.reviving = -1; f.reviveT = 0;
  f.revivedBy = -1;
  f.healing = false;
  f.throwLeft = 0;
  f.hpMax = hpMax;
  f.hp = hpMax;
  f.medkits = FIGHTER.START_MEDKITS;
  f.walls = FIGHTER.START_SHIELDS;
  f.frags = FIGHTER.START_GRENADES;
  f.wallsUsed = 0; f.fragsUsed = 0;
  f.ads = false;
  f.firing = false;
  f.pitch = 0;
  f.recoilPitch = 0; f.recoilYaw = 0;
  f.flickSpent = false; f.flickPaused = false; f.flickIdle = 0; f.flickP16 = null; f.flickKick16 = 0;
  f.outside = 0; f.inFlood = false; f.zoneHurt = 0; f.zoneHurtT = 0;
  f.moved = true;
  resetMove(f.m, N, x, y, z, yaw);
  setLoadout(f, f.gunId === NO_WEAPON ? DEFAULT_PICK : f.gunId);
  f.forget();
}

// ---------------------------------------------------------------- items

/** start_reload */
export function startReload(f) {
  if (f.healing || !f.alive || f.knocked) return false;
  return f.weapon().startReload();
}

/** player.gd use_medkit: starts a med kit, or stops the one going on. None in the flood outside the zone. */
export function useMedkit(f) {
  if (f.healing) {
    cancelHeal(f);
    return true;
  }
  if (f.medkits <= 0 || f.hp >= f.hpMax || !f.alive || f.knocked || f.reviving >= 0 || f.inFlood) return false;
  f.healing = true;
  f.m.sprinting = false;
  f.healT = 0;
  f.healUsed = false;
  f.ads = false;
  f.weapon().cancelReload();
  syncMove(f);
  return true;
}

export function cancelHeal(f) {
  if (!f.healing) return;
  f.healing = false;
  syncMove(f);
}

/** _update_heal: the wind-up, then HEAL_RATE a second up to HEAL_AMOUNT or the room's hp. */
export function updateHeal(f, dt) {
  if (!f.healing) return;
  f.healT += dt;
  if (f.healT >= FIGHTER.HEAL_WINDUP) {
    if (!f.healUsed) {
      f.healUsed = true;
      f.medkits -= 1;
    }
    const add = Math.min(FIGHTER.HEAL_RATE * dt, f.hpMax - f.hp);
    if (add > 0) {
      f.hp += add;
      f.stats.healed += add;
    }
  }
  if (f.healT >= HEAL_TIME || f.hp >= f.hpMax - 0.001) {
    f.healing = false;
    syncMove(f);
  }
}

export function healLeft(f) {
  return f.healing ? Math.max(HEAL_TIME - f.healT, 0) : 0;
}

// ---------------------------------------------------------------- the aim, the camera, the shot's ray

export function newRig() {
  return { cx: 0, cy: 0, cz: 0, ox: 0, oy: 0, oz: 0, dx: 0, dy: 0, dz: -1, ex: 0, ey: 0, ez: 0, scoped: false };
}

/**
 * player.gd's rig for this fighter now: the view (the aim plus the room's recoil), the
 * camera's pivot (the eye, on its way to its stance's height as the camera is, + 0.02, VIEW.SIDE right and viewRaise up in the view's axes; SIDE_ADS
 * right aiming; none in a sniper scope; kept out of walls), the camera (the spring arm straight back:
 * VIEW.DIST, ADS_DIST aiming, x 0.9 prone, 0.05 scoped, short of a wall), the shot's start (on the
 * view's line, level with the eye) and the eye. Into rig.
 */
export function aimRig(world, f, rig) {
  const b = f.m.body, eye = f.m.eye;
  const yaw = f.m.yaw + f.recoilYaw * DEG;
  const pitch = clamp(f.pitch, PITCH_MIN, PITCH_MAX) + f.recoilPitch * DEG;
  const cy = Math.cos(yaw), sy = Math.sin(yaw), cp = Math.cos(pitch), sp = Math.sin(pitch);
  const vx = -sy * cp, vy = sp, vz = -cy * cp;
  const scoped = f.ads && f.weapon().def.scope === 'sniper';
  const sx = scoped ? 0 : f.ads ? VIEW.SIDE_ADS : VIEW.SIDE;
  const su = scoped ? 0 : viewRaise(eye);
  // right (cos y, 0, -sin y) and the view's up (sin y sin p, cos p, cos y sin p)
  let px = cy * sx + sy * sp * su, py = cp * su, pz = -sy * sx + cy * sp * su;
  const rx = b.x, ry = b.y + eye + 0.02, rz = b.z;
  const pl = Math.hypot(px, py, pz);
  if (pl > 1e-6 && world.raycast(rx, ry, rz, px / pl, py / pl, pz / pl, pl + PLAYER.CAM_RADIUS, MASK_SIGHT, _hit)) {
    const k = clamp((_hit.t - PLAYER.CAM_RADIUS) / pl, 0, 1);
    px *= k; py *= k; pz *= k;
  }
  const ox = rx + px, oy = ry + py, oz = rz + pz;
  let arm = scoped ? 0.05 : f.ads ? PLAYER.ADS_DIST : VIEW.DIST;
  if (!scoped && f.m.stance === PRONE) arm *= 0.9;
  if (world.raycast(ox, oy, oz, -vx, -vy, -vz, arm + PLAYER.CAM_RADIUS + SPRING_MARGIN, MASK_SIGHT, _hit)) {
    arm = clamp(_hit.t - PLAYER.CAM_RADIUS - SPRING_MARGIN, 0, arm);
  }
  rig.cx = ox - vx * arm; rig.cy = oy - vy * arm; rig.cz = oz - vz * arm;
  const along = Math.max((b.x - rig.cx) * vx + (b.y + eye - rig.cy) * vy + (b.z - rig.cz) * vz, 0);
  rig.ox = rig.cx + vx * along; rig.oy = rig.cy + vy * along; rig.oz = rig.cz + vz * along;
  rig.dx = vx; rig.dy = vy; rig.dz = vz;
  rig.ex = b.x; rig.ey = b.y + eye; rig.ez = b.z;
  rig.scoped = scoped;
  return rig;
}

/** CharacterModel.muzzle_position at the fighter's aim (spine3, leaning with a lying body, + the muzzle turned by the pitch). */
export function muzzle(f, out) {
  const b = f.m.body, pose = POSES[f.m.stance];
  const pitch = clamp(f.pitch, PITCH_MIN, PITCH_MAX);
  const mp = pose.muzzlePivot, mo = pose.muzzleOffset;
  const cp = Math.cos(pitch), sp = Math.sin(pitch);
  const lx = mo[0], ly = cp * mo[1] - sp * mo[2], lz = sp * mo[1] + cp * mo[2];
  const c = Math.cos(f.m.yaw), s = Math.sin(f.m.yaw);
  leanOf(f.m, _lean);
  posePoint(b.x, b.y, b.z, f.m.yaw, mp, out, _lean[0], _lean[1]);
  out.x += c * lx + s * lz;
  out.y += ly;
  out.z += -s * lx + c * lz;
  return out;
}

function angleTo(dx, dy, dz, tx, ty, tz) {
  const l = Math.hypot(tx, ty, tz);
  if (l < 1e-9) return 0;
  return Math.acos(clamp((dx * tx + dy * ty + dz * tz) / l, -1, 1));
}

/** player.gd _closest_on_segment: the point of a..b closest to the line from o along d: into out. */
function closestOnSegment(ox, oy, oz, dx, dy, dz, a, b, out) {
  const sx = b.x - a.x, sy = b.y - a.y, sz = b.z - a.z;
  const wx = a.x - ox, wy = a.y - oy, wz = a.z - oz;
  const aa = sx * sx + sy * sy + sz * sz;
  const ab = sx * dx + sy * dy + sz * dz;
  const cc = dx * dx + dy * dy + dz * dz;
  const d = sx * wx + sy * wy + sz * wz;
  const e = dx * wx + dy * wy + dz * wz;
  const den = aa * cc - ab * ab;
  const t = Math.abs(den) > 1e-6 ? clamp((ab * e - cc * d) / den, 0, 1) : 0;
  out.x = a.x + sx * t; out.y = a.y + sy * t; out.z = a.z + sz * t;
  return out;
}

const _pA = { x: 0, y: 0, z: 0 }, _pB = { x: 0, y: 0, z: 0 }, _pC = { x: 0, y: 0, z: 0 };
const _hd = { x: 0, y: 0, z: 0 }, _ch = { x: 0, y: 0, z: 0 };
const _pose = { x: 0, y: 0, z: 0, yaw: 0, stance: 0, ax: 0, az: 0 };
const _pose2 = { x: 0, y: 0, z: 0, yaw: 0, stance: 0, ax: 0, az: 0 };

/**
 * player.gd _zone_on, from the rig's camera along its view, on a fighter posed at p: 0 off them
 * (or over the head), 1 the head (within the head band), 2 the body (within the bubble).
 */
export function zoneOn(rig, p) {
  const pose = POSES[p.stance];
  const band = ASSIST.head_band;
  posePoint(p.x, p.y, p.z, p.yaw, pose.head, _hd, p.ax, p.az);
  const tx = _hd.x - rig.cx, ty = _hd.y - rig.cy, tz = _hd.z - rig.cz;
  const hd = Math.hypot(tx, ty, tz);
  const toHead = angleTo(rig.dx, rig.dy, rig.dz, tx, ty, tz);
  if (toHead <= Math.atan(band / Math.max(hd, 0.3))) return 1;
  const uy = ty + band;
  if (rig.dy > uy / Math.hypot(tx, uy, tz) && toHead < 25 * DEG) return 0;
  // _body_miss_angle: a capsule from the feet to the top of the head with the body's half width
  posePoint(p.x, p.y, p.z, p.yaw, pose.bottom, _pA, p.ax, p.az);
  posePoint(p.x, p.y, p.z, p.yaw, pose.top, _pB, p.ax, p.az);
  closestOnSegment(rig.cx, rig.cy, rig.cz, rig.dx, rig.dy, rig.dz, _pA, _pB, _pC);
  const qx = _pC.x - rig.cx, qy = _pC.y - rig.cy, qz = _pC.z - rig.cz;
  const dist = Math.hypot(qx, qy, qz);
  const miss = Math.max(angleTo(rig.dx, rig.dy, rig.dz, qx, qy, qz) - Math.atan(0.32 / Math.max(dist, 0.5)), 0);
  return miss <= ASSIST.bubble_deg * DEG ? 2 : 0;
}

/**
 * player.gd's red crosshair (_update_aim_assist): the last enemy, in slot order, the crosshair is
 * on (head or body, with the on-target margin) within the gun's reach (range x 1.6) and in sight
 * from the shooter's eye, where the shooter saw it (view). Into aim {target, zone}.
 */
export function redTarget(match, f, rig, view, aim) {
  aim.target = -1; aim.zone = 0;
  const d = f.weapon().def;
  for (const o of match.fighters) {
    if (o === f || !o.alive || o.team === f.team) continue;
    const p = poseAt(o, view, _pose2);
    const zone = zoneOn(rig, p);
    if (!zone) continue;
    const pose = POSES[p.stance];
    posePoint(p.x, p.y, p.z, p.yaw, pose.chest, _ch, p.ax, p.az);
    posePoint(p.x, p.y, p.z, p.yaw, pose.head, _hd, p.ax, p.az);
    if (Math.hypot(_ch.x - rig.cx, _ch.y - rig.cy, _ch.z - rig.cz) > d.range * 1.6) continue;
    if (!match.world.clear(rig.ex, rig.ey, rig.ez, _ch.x, _ch.y, _ch.z, MASK_SIGHT, 0.05)
      && !match.world.clear(rig.ex, rig.ey, rig.ez, _hd.x, _hd.y, _hd.z, MASK_SIGHT, 0.05)) continue;
    aim.target = o.slot; aim.zone = zone;
  }
  return aim;
}

/**
 * player.gd _magnet_dir: a shot fired with the crosshair red on a body goes into the torso (within
 * MAGNET_KEEP of the line from the pelvis to between the shoulders, on the crosshair's side); on
 * the head, in a scope, or with no red target it goes where the crosshair is. Into out (unit).
 */
function magnetDir(match, rig, aim, view, out) {
  out.x = rig.dx; out.y = rig.dy; out.z = rig.dz;
  if (aim.target < 0 || aim.zone === 1 || rig.scoped) return out;
  const p = poseAt(match.fighters[aim.target], view, _pose2);
  const pose = POSES[p.stance];
  posePoint(p.x, p.y, p.z, p.yaw, pose.pelvis, _pA, p.ax, p.az);
  posePoint(p.x, p.y, p.z, p.yaw, pose.shoulders, _pB, p.ax, p.az);
  closestOnSegment(rig.ox, rig.oy, rig.oz, rig.dx, rig.dy, rig.dz, _pA, _pB, _pC);
  const along = Math.max((_pC.x - rig.ox) * rig.dx + (_pC.y - rig.oy) * rig.dy + (_pC.z - rig.oz) * rig.dz, 0);
  const fx = rig.ox + rig.dx * along - _pC.x, fy = rig.oy + rig.dy * along - _pC.y, fz = rig.oz + rig.dz * along - _pC.z;
  const off = Math.hypot(fx, fy, fz);
  if (off <= MAGNET_KEEP) return out;
  const tx = _pC.x + (fx / off) * MAGNET_KEEP - rig.ox;
  const ty = _pC.y + (fy / off) * MAGNET_KEEP - rig.oy;
  const tz = _pC.z + (fz / off) * MAGNET_KEEP - rig.oz;
  const tl = Math.hypot(tx, ty, tz);
  out.x = tx / tl; out.y = ty / tl; out.z = tz / tl;
  return out;
}

const wrapAngle = (a) => a - TAU * Math.round(a / TAU);
const yawTo = (rig, x, z) => Math.atan2(-(x - rig.cx), -(z - rig.cz));
function pitchTo(rig, x, y, z) {
  const dx = x - rig.cx, dy = y - rig.cy, dz = z - rig.cz;
  return Math.asin(clamp(dy / Math.max(Math.hypot(dx, dy, dz), 1e-9), -1, 1));
}

/**
 * player.gd _drag_head_dir, judged by the room for a phone that says its drag headshot is armed:
 * an enemy whose chest is within the assist's reach (range_hip), its head in sight from the eye,
 * and the crosshair level with its column from DRAG_HEAD_REACH metres under the head band (the top
 * of the neck; never under the chest) up to the lip's top, and beside the column no more than the
 * head band + 0.15 m (+ 1 degree) or on the head. Of several, the head nearest the crosshair. Into
 * out: the unit line from the shot's start to that head; false when none.
 */
export function dragHeadDir(match, f, rig, view, out) {
  const band = ASSIST.head_band;
  const viewYaw = Math.atan2(-rig.dx, -rig.dz), viewPitch = Math.asin(clamp(rig.dy, -1, 1));
  let best = Infinity;
  for (const o of match.fighters) {
    if (o === f || !o.alive || o.team === f.team) continue;
    const p = poseAt(o, view, _pose2);
    const pose = POSES[p.stance];
    posePoint(p.x, p.y, p.z, p.yaw, pose.head, _hd, p.ax, p.az);
    posePoint(p.x, p.y, p.z, p.yaw, pose.chest, _ch, p.ax, p.az);
    if (Math.hypot(_ch.x - rig.cx, _ch.y - rig.cy, _ch.z - rig.cz) > ASSIST.range_hip) continue;
    const chestP = pitchTo(rig, _ch.x, _ch.y, _ch.z);
    const headLo = pitchTo(rig, _hd.x, _hd.y - band, _hd.z);
    const lipHi = pitchTo(rig, _hd.x, _hd.y + band + ASSIST.lip, _hd.z);
    const reachLo = pitchTo(rig, _hd.x, _hd.y - band - PLAYER.DRAG_HEAD_REACH, _hd.z);
    const lo = Math.max(reachLo, Math.min(chestP, headLo));
    if (viewPitch < lo || viewPitch > lipHi) continue;
    const colYaw = yawTo(rig, _ch.x, _ch.z), headYaw = yawTo(rig, _hd.x, _hd.z);
    const k = clamp((viewPitch - chestP) / Math.max(headLo - chestP, 1e-4), 0, 1);
    const columnYaw = colYaw + wrapAngle(headYaw - colYaw) * k;
    const hd = Math.hypot(_hd.x - rig.cx, _hd.y - rig.cy, _hd.z - rig.cz);
    const sideTol = Math.atan((band + 0.15) / Math.max(hd, 0.5)) + DEG;
    if (Math.abs(wrapAngle(columnYaw - viewYaw)) > sideTol && zoneOn(rig, p) !== 1) continue;
    if (!match.world.clear(rig.ex, rig.ey, rig.ez, _hd.x, _hd.y, _hd.z, MASK_SIGHT, 0.05)) continue;
    const miss = angleTo(rig.dx, rig.dy, rig.dz, _hd.x - rig.cx, _hd.y - rig.cy, _hd.z - rig.cz);
    if (miss >= best) continue;
    const tx = _hd.x - rig.ox, ty = _hd.y - rig.oy, tz = _hd.z - rig.oz;
    const tl = Math.hypot(tx, ty, tz);
    if (tl < 0.01) continue;
    best = miss;
    out.x = tx / tl; out.y = ty / tl; out.z = tz / tl;
  }
  return best < Infinity;
}

/**
 * fighter.gd current_spread with player.gd's: on a red target (with the room's aim rule on) the
 * spray's growth counts a quarter and the spread shrinks with the assist; the first bullet of a
 * single-bullet gun after a pause goes at half.
 */
export function currentSpread(f, onTarget) {
  const w = f.weapon(), d = w.def, b = f.m.body;
  let s = f.ads ? d.spread_ads : d.spread_hip;
  s += d.spread_move * clamp(Math.hypot(b.vx, b.vz) / FIGHTER.RUN_SPEED, 0, 1);
  if (!b.floor) s += d.spread_air;
  if (f.m.stance === CROUCH) s *= 0.75;
  else if (f.m.stance === PRONE) s *= 0.6;
  s += w.bloom;
  if (onTarget) s = (s - w.bloom * 0.75) * lerp(1, ASSIST.on_target_spread, ASSIST.strength * d.assist);
  if (d.pellets === 1 && w.sinceShot > 0.35) s *= 0.5;
  return s;
}

// ---------------------------------------------------------------- tracing a shot

/**
 * What a ray from o along d (unit) meets first within maxT: the map, a shield wall, or an enemy's
 * hit shape where the shooter saw it (`view`). Into tr {what, t, box, wall, victim, zone}.
 * Teammates and the shooter are not in the way; the dead are not either.
 */
export function traceShot(match, shooter, ox, oy, oz, dx, dy, dz, maxT, view, tr, fighters = true) {
  tr.what = WHAT.NOTHING; tr.t = maxT; tr.box = -1; tr.wall = -1; tr.victim = -1; tr.zone = -1;
  const world = match.world;
  if (world.raycast(ox, oy, oz, dx, dy, dz, maxT, MASK_SHOT, _hit)) {
    tr.t = _hit.t;
    tr.box = _hit.box;
    tr.wall = world.wallOf(_hit.box);
    tr.what = tr.wall >= 0 ? WHAT.WALL : WHAT.MAP;
  }
  if (!fighters) return tr;
  for (const o of match.fighters) {
    if (o === shooter || !o.alive || o.team === shooter.team) continue;
    const p = poseAt(o, view, _pose);
    if (rayFighter(p.stance, p.x, p.y, p.z, p.yaw, ox, oy, oz, dx, dy, dz, tr.t, _ray, p.ax, p.az)) {
      tr.t = _ray.t; tr.what = WHAT.FIGHTER; tr.victim = o.slot; tr.zone = _ray.zone; tr.box = -1; tr.wall = -1;
    }
  }
  return tr;
}

/** fighter.gd's cover check: the same collider (a map box, a wall, a fighter's own zones) or not. */
function sameThing(a, b) {
  if (a.what !== b.what) return false;
  if (a.what === WHAT.FIGHTER) return a.victim === b.victim;
  if (a.what === WHAT.WALL) return a.wall === b.wall;
  return a.box === b.box;
}

const _hit = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };
const _ray = { t: 0, zone: 0 };
const _tr = { what: 0, t: 0, box: -1, wall: -1, victim: -1, zone: -1 };
const _tr2 = { what: 0, t: 0, box: -1, wall: -1, victim: -1, zone: -1 };
const _rig = newRig();
const _aim = { target: -1, zone: 0 };
const _mz = { x: 0, y: 0, z: 0 };
const _fwd = { x: 0, y: 0, z: 0 };
const _sd = { x: 0, y: 0, z: 0 };
const _hdir = { x: 0, y: 0, z: 0 };

/** One shot's tally per target (fighter.gd new_tally, kept per victim): what it took, by part. */
const MAX_TALLY = 32;
const tally = {
  n: 0,
  victims: new Int16Array(MAX_TALLY), head: new Float64Array(MAX_TALLY), body: new Float64Array(MAX_TALLY),
  bodyZone: new Uint8Array(MAX_TALLY), wasStanding: new Uint8Array(MAX_TALLY), wasKnocked: new Uint8Array(MAX_TALLY),
  reset() { this.n = 0; },
  slotOf(target) {
    for (let i = 0; i < this.n; i++) if (this.victims[i] === target.slot) return i;
    if (this.n >= MAX_TALLY) return -1;
    const i = this.n++;
    this.victims[i] = target.slot; this.head[i] = 0; this.body[i] = 0; this.bodyZone[i] = ZONE.BODY;
    this.wasStanding[i] = target.standing() ? 1 : 0;
    this.wasKnocked[i] = target.knocked ? 1 : 0;
    return i;
  },
};
/** The last shot's tally (read by the room's measures in onShot; never written there). */
export const shotTally = tally;

/**
 * Whether move state m may shoot along its aim: lying, only once the lying body (it turns toward the
 * aim at PRONE_TURN_RATE) is within PRONE_FIRE_CONE of it, so the gun and the shot never point
 * back along the body (fighter.gd perform_shot).
 */
export function proneFaces(m) {
  return m.stance !== PRONE || Math.abs(wrapAngle((m.bodyYaw ?? m.yaw) - m.yaw)) <= PRONE_FIRE_CONE;
}

/**
 * The trigger for one tick (player.gd _try_fire, fighter.gd perform_shot): fires the weapon in
 * hand when it can, else starts the reload of an empty magazine. `view` is the tick time the
 * shooter saw the others at (already limited: LAG COMPENSATION); `assist` its drag headshot.
 * True when it fired.
 */
export function tryFire(match, f, view, assist) {
  const w = f.weapon();
  if (w.reloading || w.cooldown > 0 || f.m.stanceLock > 0) return false;
  if (!w.infinite() && w.ammo <= 0) {
    startReload(f);
    return false;
  }
  if (!w.canFire() || f.healing || !f.alive || f.holdFire || f.roundOver || f.knocked || f.reviving >= 0) return false;
  if (!proneFaces(f.m)) return false;
  f.m.sprinting = false;
  const d = w.def;
  const rig = aimRig(match.world, f, _rig);
  const assistOn = match.rules.aim;
  if (assistOn) redTarget(match, f, rig, view, _aim);
  else { _aim.target = -1; _aim.zone = 0; }
  const fwd = magnetDir(match, rig, _aim, view, _fwd);
  if (d.melee) return punch(match, f, w, fwd, view);
  // the drag headshot (the phone says it is armed: ASSIST), judged here; then the bullet (a
  // shotgun's centre pellets) goes to that head with a fifth of the spread
  let focused = 0;
  if (assist) {
    f.stats.assistAsked++;
    if (f.flickSpent) f.stats.assistSpent++;          // one per flick (flickStep): an ordinary shot
    else if (assistOn && !rig.scoped && dragHeadDir(match, f, rig, view, _hdir)) {
      focused = d.pellets <= 1 ? 1 : Math.max(1, Math.round(d.pellets * PLAYER.DRAG_HEAD_PELLETS));
      f.stats.assistHonoured++;
      f.flickSpent = true; f.flickPaused = false; f.flickIdle = 0;
    }
  }
  const spread = currentSpread(f, _aim.target >= 0);
  w.onFire();
  f.stats.shots++;
  f.lastShot = match.time;
  f.fired = true;
  muzzle(f, _mz);
  tally.reset();
  const reach = d.range * 1.6;
  let firstWhat = WHAT.NOTHING, ex0 = 0, ey0 = 0, ez0 = 0, line0 = null;
  for (let i = 0; i < d.pellets; i++) {
    const dir = i < focused
      ? spreadDir(_hdir.x, _hdir.y, _hdir.z, spread * PLAYER.DRAG_HEAD_SPREAD, match.rng, _sd)
      : spreadDir(fwd.x, fwd.y, fwd.z, spread, match.rng, _sd);
    const dx = dir.x, dy = dir.y, dz = dir.z;
    const tr = traceShot(match, f, rig.ox, rig.oy, rig.oz, dx, dy, dz, reach, view, _tr);
    let ex = rig.ox + dx * tr.t, ey = rig.oy + dy * tr.t, ez = rig.oz + dz * tr.t;
    if (tr.what !== WHAT.NOTHING) {
      // cover between the gun and that point stops the shot (not the target's own other zones)
      const tx = ex - _mz.x, ty = ey - _mz.y, tz = ez - _mz.z;
      const md = Math.hypot(tx, ty, tz);
      if (md > 0.3) {
        const tr2 = traceShot(match, f, _mz.x, _mz.y, _mz.z, tx / md, ty / md, tz / md, md - MUZZLE_GAP, view, _tr2, COVER_RAY_MEETS_FIGHTERS);
        if (tr2.what !== WHAT.NOTHING && !sameThing(tr2, tr)) {
          tr.what = tr2.what; tr.box = tr2.box; tr.wall = tr2.wall; tr.victim = tr2.victim; tr.zone = tr2.zone;
          ex = _mz.x + (tx / md) * tr2.t; ey = _mz.y + (ty / md) * tr2.t; ez = _mz.z + (tz / md) * tr2.t;
        }
      }
    }
    if (i === 0) {
      firstWhat = tr.what; ex0 = ex; ey0 = ey; ez0 = ez;
      if (tr.what === WHAT.FIGHTER) {
        line0 = { victim: tr.victim, ox: rig.ox, oy: rig.oy, oz: rig.oz, dx, dy, dz, reach };
      }
    }
    const dist = Math.hypot(ex - rig.ox, ey - rig.oy, ez - rig.oz);
    if (tr.what === WHAT.FIGHTER) {
      const v = match.fighters[tr.victim];
      const dmg = damageAt(d, d.damage, dist) * zoneMult(d, tr.zone, dist) * penMult(d, tr.zone, v.vest, v.helmet);
      land(match, f, v, tr.zone, dmg, CAUSE.GUN);
    } else if (tr.what === WHAT.WALL) {
      match.damageWall(tr.wall, damageAt(d, d.damage, dist), f);
    }
  }
  afterShot(match, f, focused > 0);
  match.onShot(f, w.id, ex0, ey0, ez0, firstWhat, line0, rig, focused > 0);
  applyRecoil(match, f, w);
  return true;
}

/** fighter.gd _melee: the fists reach MELEE_RANGE from the eye along the shot's line. */
function punch(match, f, w, fwd, view) {
  w.onFire();
  f.lastShot = match.time;
  f.stats.shots++;
  f.fired = true;
  tally.reset();
  const b = f.m.body, eye = POSES[f.m.stance].eye;
  const tr = traceShot(match, f, b.x, b.y + eye, b.z, fwd.x, fwd.y, fwd.z, FIGHTER.MELEE_RANGE, view, _tr);
  if (tr.what === WHAT.FIGHTER) {
    const d = w.def;
    land(match, f, match.fighters[tr.victim], tr.zone, d.damage * zoneMult(d, tr.zone) * penMult(d, tr.zone), CAUSE.FISTS);
  }
  afterShot(match, f, false);
  const line = tr.what !== WHAT.FIGHTER ? null : {
    victim: tr.victim, ox: b.x, oy: b.y + eye, oz: b.z, dx: fwd.x, dy: fwd.y, dz: fwd.z, reach: FIGHTER.MELEE_RANGE,
  };
  match.onShot(f, w.id, b.x + fwd.x * tr.t, b.y + eye + fwd.y * tr.t, b.z + fwd.z * tr.t, tr.what, line);
  return true;
}

/**
 * Where a shot's first pellet (a punch) would have stopped with no fighter on its line, traced
 * from the eye as the shot was: what a phone that cannot see the fighter it met is sent instead
 * (INTEREST). line: as tryFire and punch give it to onShot.
 */
export function shotMapEnd(match, f, line, out) {
  const { ox, oy, oz, dx, dy, dz } = line;
  const tr = traceShot(match, f, ox, oy, oz, dx, dy, dz, line.reach, -1, _tr, false);
  out.x = ox + dx * tr.t; out.y = oy + dy * tr.t; out.z = oz + dz * tr.t; out.what = tr.what;
  return out;
}

/** fighter.gd land: a pellet (a punch) that met target; the tally gets what it really took. */
function land(match, shooter, target, zone, amount, cause) {
  const i = tally.slotOf(target);
  const dealt = takeDamage(match, target, amount, zone, shooter, cause);
  if (dealt > 0 && i >= 0) {
    if (zone === ZONE.HEAD) tally.head[i] += dealt;
    else { tally.body[i] += dealt; tally.bodyZone[i] = zone; }
  }
  return dealt;
}

/**
 * fighter.gd _after_shot: a shot that took HP counts one hit (and one headshot when its head part
 * did; headFree when the drag headshot did not help it); each target is told as its head part and
 * its body part, the outcome with the last.
 */
function afterShot(match, f, dragged) {
  let any = false, head = false;
  for (let i = 0; i < tally.n; i++) {
    const h = tally.head[i], bd = tally.body[i];
    if (h <= 0 && bd <= 0) continue;
    any = true;
    if (h > 0) head = true;
    f.stats.damage += h + bd;
    const v = match.fighters[tally.victims[i]];
    let flags = 0;
    if (!v.alive) flags |= HIT_FLAG.OUT;
    if (v.knocked && tally.wasStanding[i]) flags |= HIT_FLAG.KNOCKED;
    if (!v.alive && tally.wasKnocked[i]) flags |= HIT_FLAG.FINISHED;
    if (h > 0) match.onHit(f, v.slot, ZONE.HEAD, h, bd > 0 ? 0 : flags);
    if (bd > 0) match.onHit(f, v.slot, tally.bodyZone[i], bd, flags);
  }
  if (any) {
    f.stats.hits++;
    if (head) {
      f.stats.headshots++;
      if (!dragged) f.stats.headFree++;
    }
    f.stats.snapMax = Math.max(f.stats.snapMax, f.lookTurn);
  }
}

/**
 * player.gd _apply_recoil: the room keeps 1 - RECOIL_KEEP of the kick and the sideways kick.
 * RECOIL_KEEP is the online phone's (codec.js), not player.gd's offline value.
 */
function applyRecoil(match, f, w) {
  const d = w.def;
  let k = 1;
  if (f.ads) k *= 0.8;
  if (f.m.stance === CROUCH) k *= 0.75;
  else if (f.m.stance === PRONE) k *= 0.6;
  const ramp = 1 + d.recoil_ramp * Math.min(w.burst, 14);
  f.recoilPitch += d.recoil_v * ramp * k * (1 - RECOIL_KEEP);
  f.recoilYaw += match.rng.range(-d.recoil_h, d.recoil_h) * k;
  // the part the phone keeps in its aim from its next input on: not a flick (flickStep)
  f.flickKick16 += (d.recoil_v * ramp * k * RECOIL_KEEP * 32767) / 90;
}

// ---------------------------------------------------------------- the drag headshot's flick

/** Stepped ticks without a rise that end a spent flick (player.gd: still over 0.1 s, 7 ticks). */
export const FLICK_PAUSE = 6;
/** pitch16 units a tick's look must rise by (its kept kick taken out) to count as rising. */
export const FLICK_RISE = 2;

/**
 * player.gd's one drag headshot per flick, as the room can see it (design AIM ASSIST): a drag
 * headshot the room honours spends the flick (tryFire); the flick is over once the look has not
 * risen on FLICK_PAUSE stepped ticks in a row, and the first rise after that starts the next one.
 * The rise is measured on the pitch the phone sends, less the kept part of the room's kicks since
 * the last input tick it got (the phone adds that to its aim: RECOIL), so a still thumb under fire
 * does not rise. p16: this tick's pitch16 from the phone, or null when the room held the last one
 * (a missing input: no rise). Called once per stepped tick, before the fire step.
 */
export function flickStep(f, p16) {
  let rose = false;
  if (p16 !== null) {
    if (f.flickP16 !== null) rose = p16 - f.flickP16 - Math.round(f.flickKick16) >= FLICK_RISE;
    f.flickP16 = p16;
    f.flickKick16 = 0;
  }
  if (rose) {
    if (f.flickSpent && f.flickPaused) {
      f.flickSpent = false;
      f.flickPaused = false;
    }
    f.flickIdle = 0;
  } else {
    if (f.flickIdle < FLICK_PAUSE) f.flickIdle++;
    if (f.flickIdle >= FLICK_PAUSE && f.flickSpent) f.flickPaused = true;
  }
}

/** The kick settles back (player.gd _process), once a tick. */
export function decayRecoil(f, dt) {
  const rec = 1 - Math.exp(-(f.weapon().sinceShot > 0.08 ? 9 : 3.5) * dt);
  f.recoilPitch = lerp(f.recoilPitch, 0, rec);
  f.recoilYaw = lerp(f.recoilYaw, 0, rec);
}

// ---------------------------------------------------------------- damage taken

/**
 * fighter.gd take_damage: the HP it really took (after the armour, whole points for hits, never
 * more than is left). attacker: a Fighter or null. Friendly fire is off; a fighter's own frag
 * still hurts it. At 0 the match decides (match.down: out in 1 v 1, knocked in team modes; a
 * knocked fighter whose knock HP runs out is finished).
 */
export function takeDamage(match, f, amount, zone, attacker, cause) {
  if (!f.alive || f.roundOver) return 0;
  if (attacker && attacker !== f && attacker.team === f.team) return 0;
  if (f.knocked) {
    if (f.knockHp <= 0) return 0;
    const dmg = clamp(hitPoints(amount, zone, f.vest, f.helmet), 0, f.knockHp);
    f.knockHp -= dmg;
    f.stats.taken += dmg;
    match.onHurt(f, attacker, cause, zone, dmg);
    if (f.knockHp <= 0.001) {
      f.knockHp = 0;
      match.down(f, attacker, zone === ZONE.HEAD, cause);
    }
    return dmg;
  }
  const dmg = clamp(hitPoints(amount, zone, f.vest, f.helmet), 0, f.hp);
  f.hp -= dmg;
  f.stats.taken += dmg;
  if (f.healing && (zone !== ZONE.STORM || f.inFlood)) cancelHeal(f);
  match.onHurt(f, attacker, cause, zone, dmg);
  if (f.hp <= 0.001) {
    f.hp = 0;
    match.down(f, attacker, zone === ZONE.HEAD, cause);
  }
  return dmg;
}

/** knock: down on the floor, crawling, KNOCK_HP that bleeds out unless a teammate revives it. */
export function knock(mover, f, by) {
  if (f.knocked || !f.alive) return;
  f.hp = 0;
  cancelHeal(f);
  f.ads = false;
  f.firing = false;
  f.m.sprinting = false;
  f.m.wantJump = false;
  f.throwLeft = 0;
  f.weapon().cancelReload();
  f.m.knocked = false;                   // (set_stance refuses a knocked fighter)
  f.m.alive = true;
  setStance(mover, f.m, N, PRONE, true, true);   // (down where it is, room or not: moved out if it can)
  f.knocked = true;
  f.knockHp = FIGHTER.KNOCK_HP;
  f.knockedBy = by && by !== f ? by.slot : -1;
  f.reviving = -1; f.reviveT = 0;
  f.revivedBy = -1;
  syncMove(f);
}

/** die */
export function die(f) {
  if (!f.alive) return;
  f.alive = false;
  f.healing = false;
  f.ads = false;
  f.firing = false;
  f.m.sprinting = false;
  const b = f.m.body;
  b.vx = 0; b.vz = 0; b.vy = Math.min(b.vy, 0);
  f.knocked = false;
  f.knockHp = 0;
  f.reviving = -1; f.reviveT = 0;
  f.revivedBy = -1;
  f.throwLeft = 0;
  syncMove(f);
}

/** stand_up: revived with withHp, standing if there is head room, else crouched. */
export function standUp(mover, f, withHp) {
  if (!f.knocked || !f.alive) return;
  f.knocked = false;
  f.knockHp = 0;
  f.knockedBy = -1;
  f.revivedBy = -1;
  f.hp = clamp(withHp, 1, f.hpMax);
  f.m.knocked = false;
  if (!setStance(mover, f.m, N, STAND, true)) setStance(mover, f.m, N, CROUCH, true);
  syncMove(f);
}

// ---------------------------------------------------------------- the frag

/** A frag in the air (grenade.gd: a ball the room flies). */
export class Frag {
  constructor() {
    this.id = 0; this.on = false; this.thrower = -1;
    this.x = 0; this.y = 0; this.z = 0; this.vx = 0; this.vy = 0; this.vz = 0;
    this.fuse = 0;
  }
}

/** throw_grenade: the throw starts; the frag leaves the hand THROW_RELEASE later. */
export function startThrow(f) {
  if (f.frags <= 0 || !f.alive || f.healing || f.holdFire || f.throwLeft > 0 || f.knocked || f.reviving >= 0) return false;
  f.frags -= 1;
  f.fragsUsed += 1;
  f.m.sprinting = false;
  f.throwLeft = FIGHTER.THROW_RELEASE;
  return true;
}

/** grenade_launch: where the frag leaves the hand and how fast (the aim, without the recoil). */
export function launchFrag(f, g) {
  const b = f.m.body, pose = POSES[f.m.stance];
  const yaw = f.m.yaw, pitch = clamp(f.pitch, PITCH_MIN, PITCH_MAX);
  const cp = Math.cos(pitch);
  const dx = -Math.sin(yaw) * cp, dy = Math.sin(pitch), dz = -Math.cos(yaw) * cp;
  const rx = Math.cos(yaw), rz = -Math.sin(yaw);
  g.x = b.x + dx * 0.6 + rx * 0.25;
  g.y = b.y + pose.eye + dy * 0.6;
  g.z = b.z + dz * 0.6 + rz * 0.25;
  g.vx = dx * 17 + b.vx * 0.5;
  g.vy = dy * 17 + 4;
  g.vz = dz * 17 + b.vz * 0.5;
  g.fuse = GRENADE.FUSE;
  g.thrower = f.slot;
  g.on = true;
}

/** One tick of a frag's flight (gravity, the damp, a bounce off the map and the walls); true at 0. */
export function flyFrag(world, g, dt) {
  g.vy -= GRAVITY * dt;
  const damp = Math.max(1 - FRAG_DAMP * dt, 0);
  g.vx *= damp; g.vy *= damp; g.vz *= damp;
  let left = dt;
  for (let k = 0; k < 3 && left > 1e-9; k++) {
    const sp = Math.hypot(g.vx, g.vy, g.vz);
    const step = sp * left;
    if (step < 1e-6) break;
    const dx = g.vx / sp, dy = g.vy / sp, dz = g.vz / sp;
    if (!world.raycast(g.x, g.y, g.z, dx, dy, dz, step + FRAG_RADIUS, MASK_SIGHT, _hit)) {
      g.x += g.vx * left; g.y += g.vy * left; g.z += g.vz * left;
      break;
    }
    const t = Math.min(Math.max(_hit.t - FRAG_RADIUS, 0), step);
    g.x += dx * t; g.y += dy * t; g.z += dz * t;
    left -= t / sp;
    const vn = g.vx * _hit.nx + g.vy * _hit.ny + g.vz * _hit.nz;
    if (vn < 0) {
      // the part along the normal comes back at FRAG_BOUNCE (a slow touch rests); friction
      // takes from the rest in proportion to the push
      let tx = g.vx - vn * _hit.nx, ty = g.vy - vn * _hit.ny, tz = g.vz - vn * _hit.nz;
      const tl = Math.hypot(tx, ty, tz);
      const cut = Math.min(tl, FRAG_FRICTION * -vn);
      if (tl > 1e-9) { const q = (tl - cut) / tl; tx *= q; ty *= q; tz *= q; }
      const back = -vn * FRAG_BOUNCE < 0.5 ? 0 : -vn * FRAG_BOUNCE;
      g.vx = tx + back * _hit.nx; g.vy = ty + back * _hit.ny; g.vz = tz + back * _hit.nz;
    }
  }
  g.fuse -= dt;
  return g.fuse <= 0;
}

/**
 * grenade.gd blast_at: before the armour, MAX_DAMAGE at the centre down to MIN_DAMAGE at 5 m and on
 * to RADIUS, x BLAST_MULT (a body hit: the vest then leaves 1 - VEST_EXPLOSION of the blast); 0 past
 * RADIUS.
 */
export function blastAt(d, vest = VEST) {
  if (d > GRENADE.RADIUS) return 0;
  return lerp(GRENADE.MAX_DAMAGE, GRENADE.MIN_DAMAGE, clamp(d / 5, 0, 1)) * blastMult(vest);
}

/**
 * grenade.gd _explode: blastAt the chest's distance to every fighter with no cover between (a ray
 * from 0.25 m above the frag to the chest); WALL_BLAST to every wall within RADIUS.
 */
export function explodeFrag(match, g) {
  const px = g.x, py = g.y + 0.25, pz = g.z;
  const thrower = g.thrower >= 0 ? match.fighters[g.thrower] : null;
  for (const f of match.fighters) {
    if (!f.alive) continue;
    const b = f.m.body;
    leanOf(f.m, _lean);
    posePoint(b.x, b.y, b.z, f.m.yaw, POSES[f.m.stance].chest, _ch, _lean[0], _lean[1]);
    const d = Math.hypot(_ch.x - px, _ch.y - py, _ch.z - pz);
    if (d > GRENADE.RADIUS) continue;
    if (!match.world.clear(px, py, pz, _ch.x, _ch.y, _ch.z, MASK_SIGHT, 0)) continue;
    const dmg = blastAt(d, f.vest);
    const wasStanding = f.standing(), wasKnocked = f.knocked;
    const dealt = takeDamage(match, f, dmg, ZONE.BODY, thrower, CAUSE.FRAG);
    if (thrower && f !== thrower && dealt > 0) {
      thrower.stats.damage += dealt;
      let flags = 0;
      if (!f.alive) flags |= HIT_FLAG.OUT;
      if (f.knocked && wasStanding) flags |= HIT_FLAG.KNOCKED;
      if (!f.alive && wasKnocked) flags |= HIT_FLAG.FINISHED;
      match.onHit(thrower, f.slot, ZONE.BODY, dealt, flags);
    }
  }
  match.blastWalls(px, py, pz, GRENADE.RADIUS, WALL_BLAST);
}

// ---------------------------------------------------------------- the shield wall

/**
 * quick_wall's spot (fighter.gd shield_spot with player.gd wall_distance): along the aim,
 * flattened, nearer looking down and farther looking up, short of what is in the way, at the
 * thrower's own feet height, facing along the aim. Never on the thrower's own lying body (the aim
 * may point back over its legs: the lying body turns slower than the aim): past its pads, as far
 * as what is in the way lets it, else none (null). Never inside a fighter (solids: the move states
 * of the match, the living ones count): nearer, in front of one in the way; none when one is closer
 * than the nearest spot. Into out {x, y, z, yaw}. This is where the phone shows the ghost of the wall in
 * hand (MatchWallSpot.cs); the wall itself: wallSpot.
 */
export function ghostSpot(world, f, out, solids = null) {
  const b = f.m.body;
  const pitch = clamp(f.pitch, PITCH_MIN, PITCH_MAX);
  const fx = -Math.sin(f.m.yaw), fz = -Math.cos(f.m.yaw);
  let dist = clamp(2.2 + (pitch / DEG) * 0.05, 1.2, 3.4);
  // the thrower's own pads (its capsule is at its feet, nearer than any spot)
  let least = 0.9;
  const own = partsOf(f.m, _wallParts);
  for (let k = 1; k < own; k++) {
    const along = wallAlong(b, fx, fz, k);
    if (along !== null && along[0] + along[1] > least) least = along[0] + along[1];
  }
  dist = Math.max(dist, least);
  if (world.raycast(b.x, b.y + 1.0, b.z, fx, 0, fz, dist + 0.6, LAYER_WORLD | LAYER_SHIELD, _hit)) {
    dist = clamp(_hit.t - 0.7, 0.9, dist);
  }
  if (dist < least) return null;
  for (const o of solids ?? []) {
    if (o === f.m || !o.alive) continue;
    const n = partsOf(o, _wallParts);
    for (let k = 0; k < n; k++) {
      const p = k * 7, r = _wallParts[p + 6];
      if (Math.min(_wallParts[p + 1], _wallParts[p + 4]) - r > b.y + SHIELD.SIZE[1]
        || Math.max(_wallParts[p + 1], _wallParts[p + 4]) + r < b.y) continue;
      const a = wallAlong(b, fx, fz, k);
      if (a === null) continue;
      const along = a[0], reach = a[1];
      if (along - reach > dist || along + reach < least) continue;
      if (along - reach < least) return null;
      dist = along - reach;
    }
  }
  out.x = b.x + fx * dist;
  out.y = b.y;
  out.z = b.z + fz * dist;
  out.yaw = f.m.yaw;
  return out;
}

/**
 * Where the wall put up there stands: ghostSpot's spot as the WALL event has it (q: 1/64 m, 1/65536 of
 * a turn), because the phone's fighter walks against the wall of the event, and a corner 8 mm off is
 * another corner. The nearest place of that grid where the wall stands in no fighter: the way to the
 * grid may be longer than the one ghostSpot leaves free next to a body (then a step or two of the grid
 * farther; the freest should none be free). None where there is no ghost. Into out {x, y, z, yaw}.
 */
export function wallSpot(world, f, out, solids = null) {
  if (!ghostSpot(world, f, out, solids)) return null;
  const x = out.x, z = out.z, x0 = q.posOf16(q.pos16(x)) + 0, z0 = q.posOf16(q.pos16(z)) + 0;     // (+ 0: never -0)
  out.x = x0; out.y = q.posOf16(q.pos16(out.y)) + 0; out.z = z0;
  out.yaw = q.yawOf16(q.yaw16(out.yaw));
  let most = wallFree(x0, out.y, z0, out.yaw, f, solids), near = Infinity;
  if (most >= 0) return out;
  for (let k = 0; k < 25; k++) {
    const gx = x0 + (k % 5 - 2) * WALL_GRID, gz = z0 + (Math.floor(k / 5) - 2) * WALL_GRID;
    const off = (gx - x) * (gx - x) + (gz - z) * (gz - z);
    const free = Math.min(wallFree(gx, out.y, gz, out.yaw, f, solids), 0);
    if (free < most || (free === most && off >= near)) continue;
    most = free; near = off;
    out.x = gx; out.z = gz;
  }
  return out;
}
const WALL_GRID = q.posOf16(1);

/**
 * The free way between a wall standing at (x, y, z) facing yaw (world.js addWall's three boxes) and the
 * bodies it could touch: f's own and the living ones of solids, each with a lying one's pads; flat, under
 * 0 how deep it would stand in one.
 */
function wallFree(x, y, z, yaw, f, solids) {
  const seg = SHIELD.SIZE[0] / 3, hu = (seg + 0.06) * 0.5, hv = (SHIELD.THICK + 0.06) * 0.5;
  const cy = Math.cos(yaw), sy = Math.sin(yaw);
  let least = Infinity;
  for (let j = -1; j < (solids?.length ?? 0); j++) {
    const o = j < 0 ? f.m : solids[j];
    if (j >= 0 && (o === f.m || !o.alive)) continue;
    const n = partsOf(o, _wallParts);
    for (let k = 0; k < n; k++) {
      const p = k * 7, r = _wallParts[p + 6];
      if (Math.min(_wallParts[p + 1], _wallParts[p + 4]) - r > y + SHIELD.SIZE[1]
        || Math.max(_wallParts[p + 1], _wallParts[p + 4]) + r < y) continue;
      const dx = _wallParts[p] - x, dz = _wallParts[p + 2] - z;
      for (let i = -1; i < 2; i++) {
        const phi = i * seg / SHIELD.BEND, a = yaw - phi, ca = Math.cos(a), sa = Math.sin(a);
        const lx = SHIELD.BEND * Math.sin(phi), lz = SHIELD.BEND * (1 - Math.cos(phi));
        const ex = dx - (cy * lx + sy * lz), ez = dz - (cy * lz - sy * lx);
        const u = Math.max(Math.abs(ex * ca - ez * sa) - hu, 0), v = Math.max(Math.abs(ex * sa + ez * ca) - hv, 0);
        least = Math.min(least, Math.hypot(u, v) - r);
      }
    }
  }
  return least;
}

const _wallParts = new Float64Array(4 * 7);

/**
 * Part k of _wallParts against a wall put down from body b along (fx, fz): [how far along the aim
 * it is (the wall's face bends toward the one who puts it down, shield_wall.gd BEND), how near the
 * wall's middle may come to it] (_along), or null when it is off to the side of the wall.
 */
function wallAlong(b, fx, fz, k) {
  const p = k * 7, r = _wallParts[p + 6];
  const rx = (_wallParts[p] + _wallParts[p + 3]) * 0.5 - b.x, rz = (_wallParts[p + 2] + _wallParts[p + 5]) * 0.5 - b.z;
  const side = rx * -fz + rz * fx;
  if (Math.abs(side) > SHIELD.SIZE[0] * 0.5 + 0.05 + r) return null;
  const bend = SHIELD.BEND * (1 - Math.cos(clamp(side, -2, 2) / SHIELD.BEND));
  _along[0] = rx * fx + rz * fz + bend;
  _along[1] = (SHIELD.THICK + 0.06) * 0.5 + r + 0.05;
  return _along;
}
const _along = new Float64Array(2);

export function canWall(f) {
  return f.alive && !f.holdFire && !f.knocked && f.reviving < 0 && f.walls > 0;
}
