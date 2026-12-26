// Combat on the room (src/core/combat.js): the weapon's state, the damage numbers, the hit shapes,
// the shot from the camera's ray with the cover check from the muzzle, lag compensation, the drag
// headshot the room judges, the fists, the frag, the shield wall's spot, the med kit, the recoil
// and the knock; one lying on a ramp is hit along it. A small match stands in for rules.js: a flat floor, the fighters, the room's
// random numbers and lists of what it was told.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { World } from '../src/core/world.js';
import { Mover, stepMove, setStance, CROUCH, PRONE } from '../src/core/motion.js';
import * as C from '../src/core/combat.js';
import { WEAPON_IDS, WEAPONS, ARMOUR, FIGHTER, GRENADE, PLAYER, SHIELD } from '../src/core/gen/weapons.js';
import { q, RECOIL_KEEP } from '../src/core/codec.js';
import { meOf } from '../src/core/snapshot.js';
import { MatchRoom } from '../src/core/room.js';

const DT = 1 / 60;
const id = (name) => WEAPON_IDS.indexOf(name);
const box = (cx, cy, cz, hx, hy, hz) => ({ c: [cx, cy, cz], h: [hx, hy, hz], ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] });

function makeMatch(boxes = [], { aim = false, seed = 7, team = false } = {}) {
  const world = new World({ boxes: [box(0, -0.5, 0, 80, 0.5, 80), ...boxes], barriers: [], map_rect: [-80, -80, 160, 160] }, 4);
  return {
    world, mover: new Mover(world), rules: { aim }, fighters: [], time: 10, rng: new C.Rng(seed),
    shots: [], hits: [], hurts: [], downs: [], wallHits: [], blasts: [],
    damageWall(wall, dmg, f) { this.wallHits.push({ wall, dmg, by: f.slot }); },
    blastWalls(x, y, z, r, dmg) { this.blasts.push({ x, y, z, r, dmg }); },
    onShot(f, weapon, x, y, z, what) { this.shots.push({ by: f.slot, weapon, x, y, z, what }); },
    onHit(f, victim, zone, dmg, flags) { this.hits.push({ by: f.slot, victim, zone, dmg, flags }); },
    onHurt(f, by, cause, zone, dmg) { this.hurts.push({ slot: f.slot, by: by ? by.slot : -1, cause, zone, dmg }); },
    down(f, by, head, cause) {
      this.downs.push({ slot: f.slot, by: by ? by.slot : -1, head, cause, knocked: f.knocked });
      if (team && !f.knocked) C.knock(this.mover, f, by);
      else C.die(f);
    },
  };
}

/** A fighter standing on the floor at (x, z) facing yaw, the gun in hand, free to fire. */
function addFighter(match, team, x, z, yaw, gun = 'ar') {
  const f = new C.Fighter(match.fighters.length, team);
  f.gunId = id(gun);
  C.resetForRound(f, x, 0, z, yaw, FIGHTER.MAX_HP);
  f.holdFire = false;
  f.frozen = false;
  stepMove(match.mover, f.m, C.N);      // onto the floor
  match.fighters.push(f);
  return f;
}

const _rig = C.newRig();
/** Turns f's aim until the camera's crosshair is on the point (what a player's thumb does). */
function aimAt(match, f, p) {
  for (let k = 0; k < 40; k++) {
    C.aimRig(match.world, f, _rig);
    const tx = p.x - _rig.cx, ty = p.y - _rig.cy, tz = p.z - _rig.cz;
    const l = Math.hypot(tx, ty, tz);
    let dy = Math.atan2(-tx, -tz) - Math.atan2(-_rig.dx, -_rig.dz);
    dy -= 2 * Math.PI * Math.round(dy / (2 * Math.PI));
    f.m.yaw += dy;
    f.pitch += Math.asin(ty / l) - Math.asin(_rig.dy);
  }
}

function point(f, key, up = 0) {
  const b = f.m.body;
  const out = { x: 0, y: 0, z: 0 };
  C.posePoint(b.x, b.y, b.z, f.m.yaw, C.POSES[f.m.stance][key], out);
  out.y += up;
  return out;
}

function ticks(match, n, ...fs) {
  for (let i = 0; i < n; i++) {
    match.time += DT;
    for (const f of fs) {
      C.beginStep(f, DT);
      f.weapon().tick(DT);
      C.decayRecoil(f, DT);
    }
  }
}

const headDamage = (match, victim) => match.hits.filter((h) => h.victim === victim && h.zone === C.ZONE.HEAD).reduce((a, h) => a + h.dmg, 0);

test('weapon state: the magazine, the fire interval, the reload and the reserve (weapon_state.gd)', () => {
  const w = new C.WeaponState(id('ar'));
  assert.equal(w.ammo, 30);
  assert.equal(w.reserve, 120);
  assert.ok(w.canFire());
  w.onFire();
  assert.equal(w.ammo, 29);
  assert.ok(!w.canFire(), 'the interval holds the next shot');
  // held FIRE for 10 s: never faster than the interval (Godot's own float steps make it every 10th tick)
  let shots = 1;
  for (let i = 0; i < 600; i++) {
    w.tick(DT);
    if (w.canFire()) { w.onFire(); shots++; }
    if (w.ammo === 0) { w.ammo = 30; }
  }
  assert.ok(shots <= 61, `${shots} shots in 10 s`);
  assert.ok(shots >= 59, `${shots} shots in 10 s`);
  // an empty magazine: no shot, a reload of 1.6 s takes 30 from the reserve
  const r = new C.WeaponState(id('ar'));
  r.ammo = 0;
  assert.ok(!r.canFire());
  assert.ok(r.startReload());
  assert.ok(!r.startReload(), 'one reload at a time');
  let done = -1;
  for (let i = 1; i <= 200 && done < 0; i++) if (r.tick(DT)) done = i;
  assert.ok(done >= 96 && done <= 97, `reload took ${done} ticks`);
  assert.equal(r.ammo, 30);
  assert.equal(r.reserve, 90);
  // the reserve runs out: no more reloads, no more shots
  r.reserve = 0; r.ammo = 0;
  assert.ok(!r.startReload());
  assert.ok(!r.canFire());
  // the fists never run out
  const fists = new C.WeaponState(C.FISTS_ID);
  assert.ok(fists.infinite());
  for (let i = 0; i < 50; i++) { fists.onFire(); fists.cooldown = 0; }
  assert.ok(fists.canFire());
  assert.ok(!fists.startReload());
});

test('a reload with rounds left is over once the new magazine is in: 0.76 of it, for guns with one', () => {
  // (the others are loaded shell by shell, with a clip or by the bolt: the same time always)
  const SHORT = { ar: 1.216, smg: 1.216, groza: 1.216, ak: 1.368, bizon: 1.368, pistol: 1.0868, sniper: 2.052, sidearm: 0.874 };
  for (const def of WEAPONS) {
    if (def.id === 'fists') continue;
    for (const left of [0, 1, def.mag - 1]) {
      const w = new C.WeaponState(id(def.id));
      w.ammo = left;
      const takes = left > 0 ? SHORT[def.id] ?? def.reload : def.reload;
      assert.equal(w.reloadTakes(), takes, `${def.id} with ${left}`);
      assert.ok(w.startReload());
      let done = -1;
      for (let i = 1; i <= 300 && done < 0; i++) {
        assert.ok(!w.canFire(), `${def.id} with ${left}: no shot before it is over`);
        if (w.tick(DT)) done = i;
      }
      assert.ok(done >= takes * 60 - 1e-6 && done <= takes * 60 + 1.001, `${def.id} with ${left}: ${done} ticks`);
      assert.equal(w.ammo, def.mag);
      assert.equal(w.reserve, def.reserve - (def.mag - left));
    }
  }
});

test('YOUR STATE: a reload says 0 only once it is over (one with under 0.5 ms left ends on the next tick)', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0, 'sidearm');
  a.current = C.SIDE;
  const w = a.weapon();
  assert.equal(w.def.id, 'sidearm');
  w.ammo = 0;
  assert.ok(w.startReload());
  // the sidearm's 1.15 s in steps of 1/60 s: the 69th ends it
  let ticks = 0;
  while (w.reloading && ticks < 200) {
    const left = meOf(match, a, false).reload;
    assert.ok(left >= 1, `tick ${ticks}: still reloading, YOUR STATE says ${left}`);
    if (w.tick(DT)) break;
    ticks++;
  }
  assert.ok(!w.reloading && w.ammo === w.def.mag, `reload over after ${ticks} ticks`);
  assert.equal(meOf(match, a, false).reload, 0);
  // a remainder under half a ms says 1, never 0
  w.ammo = 0;
  w.startReload();
  w.reloadLeft = 1e-12;
  assert.equal(meOf(match, a, false).reload, 1);
});

test('damage: falloff, zones, the pen through the armour, whole points', () => {
  const W = (name) => new C.WeaponState(id(name)).def;
  const shot = (name, zone, dist) => {
    const d = W(name);
    return C.hitPoints(C.damageAt(d, d.damage, dist) * C.zoneMult(d, zone, dist) * C.penMult(d, zone), zone);
  };
  // AR: 36 a bullet, pen 0.08: the vest lets 68 % through, the helmet 58.6 %; limbs count as the body
  assert.equal(shot('ar', C.ZONE.BODY, 10), 24);     // 24.41
  assert.equal(shot('ar', C.ZONE.HEAD, 10), 76);     // x 3.6: 75.96
  assert.equal(shot('ar', C.ZONE.LIMB, 10), 24);     // limb_mult 1.0
  assert.equal(shot('ar', C.ZONE.BODY, 79), 20);     // half way down the falloff: 28.8 -> 19.53
  assert.equal(shot('ar', C.ZONE.BODY, 200), 15);    // past the range: min_damage 21.6 -> 14.64
  // the fists: 31 a punch, 65 % through the vest (20.15 -> 20), x 1.9 on the head
  assert.equal(shot('fists', C.ZONE.BODY, 1), 20);
  assert.equal(shot('fists', C.ZONE.HEAD, 1), 32);
  // a shotgun pellet: 21.3 near, 6.39 at its range, the head bonus fading to 0.8 of it
  assert.equal(shot('sg', C.ZONE.BODY, 3), 14);
  assert.equal(shot('sg', C.ZONE.BODY, 20), 4);
  assert.equal(shot('sg', C.ZONE.HEAD, 14.3), 6);
  // the zone's and the fall's damage are not armoured and stay fractional
  assert.equal(C.hitPoints(5 / 60, C.ZONE.STORM), 5 / 60);
  assert.equal(C.hitPoints(12.5, C.ZONE.FALL), 12.5);
});

test('how far each kind of gun carries: hits on the vest, and the seconds they take, at 10, 11, 20 and 25 m', () => {
  // [damage of one shot on the body, the shots a full fighter takes, the seconds from the first to the last]
  const AT = [10, 11, 20, 25];
  const WANT = {
    lever: [[104, 2, 0.33], [96, 3, 2.03], [40, 5, 4.06], [40, 5, 4.06]],        // two barrels are enough up to 10 m
    smg: [[16, 13, 0.79], [16, 13, 0.79], [11, 19, 1.19], [8, 25, 1.58]],        // 28 rounds: one magazine is enough at 25 m
    ar: [[24, 9, 1.33], [24, 9, 1.33], [24, 9, 1.33], [24, 9, 1.33]],
    sidearm: [[15, 14, 2.59], [15, 14, 2.59], [13, 16, 2.99], [12, 17, 3.18]],   // and so is the sidearm's
  };
  for (const [name, rows] of Object.entries(WANT)) {
    const d = WEAPONS[id(name)];
    AT.forEach((m, i) => {
      const one = d.pellets * C.hitPoints(C.damageAt(d, d.damage, m) * C.penMult(d, C.ZONE.BODY), C.ZONE.BODY);
      const shots = Math.ceil(FIGHTER.MAX_HP / one), reloads = Math.floor((shots - 1) / d.mag);
      const takes = (shots - 1 - reloads) * d.interval + reloads * d.reload;
      assert.deepEqual([one, shots, Math.round(takes * 100) / 100], rows[i], `${name} at ${m} m`);
    });
  }
});

test('hit shapes: head, body and legs where the pose has them, turned with the yaw', () => {
  const out = { t: 0, zone: -1 };
  // facing -Z at the origin; rays come from the front (z = -5) going +Z
  assert.ok(C.rayFighter(0, 0, 0, 0, 0, 0.055, 1.607, -5, 0, 0, 1, 99, out));
  assert.equal(out.zone, C.ZONE.HEAD);
  assert.ok(Math.abs(out.t - (5 - 0.122 - 0.12)) < 0.005, `head at ${out.t}`);
  assert.ok(C.rayFighter(0, 0, 0, 0, 0, 0, 1.12, -5, 0, 0, 1, 99, out));
  assert.equal(out.zone, C.ZONE.BODY);
  assert.ok(C.rayFighter(0, 0, 0, 0, 0, -0.12, 0.7, -5, 0, 0, 1, 99, out));
  assert.equal(out.zone, C.ZONE.LIMB);
  assert.ok(!C.rayFighter(0, 0, 0, 0, 0, 0.8, 1.2, -5, 0, 0, 1, 99, out), 'beside the body');
  assert.ok(!C.rayFighter(0, 0, 0, 0, 0, 0.055, 1.607, -5, 0, 0, 1, 4.5, out), 'short of the head');
  assert.ok(!C.rayFighter(0, 0, 0, 0, 0, 0, 1.12, 0.01, 0, 0, 1, 99, out), 'a ray from inside meets nothing');
  // turned to face -X (yaw 90 degrees): the head is at (-0.122, 1.607, -0.055)
  assert.ok(C.rayFighter(0, 0, 0, 0, Math.PI / 2, -5, 1.607, -0.055, 1, 0, 0, 99, out));
  assert.equal(out.zone, C.ZONE.HEAD);
  // crouched and prone the head is lower: a standing head's height misses
  assert.ok(!C.rayFighter(1, 0, 0, 0, 0, 0.055, 1.607, -5, 0, 0, 1, 99, out));
  assert.ok(C.rayFighter(1, 0, 0, 0, 0, 0.059, 1.035, -5, 0, 0, 1, 99, out));
  assert.equal(out.zone, C.ZONE.HEAD);
  assert.ok(!C.rayFighter(1, 0, 0, 0, 0, 0.059, 1.185, -5, 0, 0, 1, 99, out), 'over a crouching man: his head is lower since numbers 4');
  assert.ok(C.rayFighter(2, 0, 0, 0, 0, 0.176, 0.385, -5, 0, 0, 1, 99, out));
  assert.equal(out.zone, C.ZONE.HEAD);
});

test('a shot: the room traces the camera\'s ray and takes the damage itself', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  a.ads = true;
  aimAt(match, a, point(b, 'chest'));
  assert.ok(C.tryFire(match, a, -1, false));
  assert.equal(match.hits.length, 1);
  assert.deepEqual(match.hits[0], { by: 0, victim: 1, zone: C.ZONE.BODY, dmg: 24, flags: 0 });
  assert.equal(b.hp, 176);
  assert.equal(match.shots[0].what, C.WHAT.FIGHTER);
  assert.equal(a.weapon().ammo, 29);
  assert.equal(a.stats.hits, 1);
  assert.equal(a.stats.damage, 24);
  assert.ok(!C.tryFire(match, a, -1, false), 'no second shot within the interval');
  ticks(match, 10, a);
  aimAt(match, a, point(b, 'chest'));
  assert.ok(C.tryFire(match, a, -1, false));
  assert.equal(b.hp, 152);
  // nine body hits (24 each) take the 200 HP; the last says OUT
  for (let i = 0; i < 20 && b.alive; i++) {
    ticks(match, 10, a);
    aimAt(match, a, point(b, 'chest'));
    C.tryFire(match, a, -1, false);
  }
  assert.ok(!b.alive);
  assert.equal(match.hits.length, 9);
  assert.equal(match.hits.at(-1).flags, C.HIT_FLAG.OUT);
  assert.equal(match.downs.length, 1);
  assert.equal(b.hp, 0);
  assert.equal(match.hits.reduce((s, h) => s + h.dmg, 0), 200, 'never more than the HP left');
});

test('a headshot: 76 through the helmet (AR at 10 m), counted as a headshot of its own', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  a.ads = true;
  aimAt(match, a, point(b, 'head'));
  assert.ok(C.tryFire(match, a, -1, false));
  assert.deepEqual(match.hits[0], { by: 0, victim: 1, zone: C.ZONE.HEAD, dmg: 76, flags: 0 });
  assert.equal(a.stats.headshots, 1);
  assert.equal(a.stats.headFree, 1);
});

test('each fighter\'s own vest and helmet: with none he takes the whole of every hit', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  a.ads = true;
  assert.deepEqual([b.vest, b.helmet], [ARMOUR.VEST_REDUCTION, ARMOUR.HELMET_REDUCTION], 'he comes with both');
  const hit = (gun, zone, vest, helmet) => {
    b.vest = vest; b.helmet = helmet; b.hp = 1000;
    b.m.body.place(0, 0, gun === C.FISTS ? -1 : -10);
    a.current = gun;
    a.holdFire = false;
    ticks(match, 60, a);
    const key = zone === C.ZONE.HEAD ? 'head' : 'chest';
    if (gun === C.FISTS) { a.m.yaw = 0; a.pitch = Math.atan2(point(b, key).y - (a.m.body.y + C.POSES[0].eye), 1); } else aimAt(match, a, point(b, key));
    assert.ok(C.tryFire(match, a, -1, false));
    const got = match.hits.at(-1);
    assert.equal(got.zone, zone);
    assert.equal(1000 - b.hp, got.dmg);
    return got.dmg;
  };
  const vest = ARMOUR.VEST_REDUCTION, helmet = ARMOUR.HELMET_REDUCTION, { BODY, HEAD } = C.ZONE;
  // AR at 10 m: 36 a bullet, x 3.6 on the head (129.6)
  assert.deepEqual([hit(C.GUN, BODY, 0, 0), hit(C.GUN, HEAD, 0, 0)], [36, 130]);
  assert.deepEqual([hit(C.GUN, BODY, vest, 0), hit(C.GUN, HEAD, 0, helmet)], [24, 76], 'each guards its own part');
  assert.deepEqual([hit(C.GUN, BODY, 0, helmet), hit(C.GUN, HEAD, vest, 0)], [36, 130]);
  // the fists: 31 a punch, x 1.9 on the head (58.9)
  assert.deepEqual([hit(C.FISTS, BODY, 0, 0), hit(C.FISTS, HEAD, 0, 0)], [31, 59]);
  // a frag 1 m from the chest: 116, a quarter of it kept off by the vest
  const c = point(b, 'chest'), g = new C.Frag();
  g.thrower = a.slot; g.x = c.x + 1; g.y = c.y - 0.25; g.z = c.z;
  for (const [own, whole] of [[0, 116], [vest, 87]]) {
    b.vest = own; b.hp = 1000;
    C.explodeFrag(match, g);
    assert.equal(1000 - b.hp, whole);
  }
  // the water and a fall ask for no armour
  b.vest = b.helmet = 0; b.hp = 1000;
  assert.equal(C.takeDamage(match, b, 12.5, C.ZONE.FALL, null, C.CAUSE.FALL), 12.5);
});

test('no hit through a wall: the shot stops at the box between', () => {
  const match = makeMatch([box(0, 1.5, -5, 2, 1.5, 0.2)]);
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  a.ads = true;
  aimAt(match, a, point(b, 'chest'));
  assert.ok(C.tryFire(match, a, -1, false), 'it fires');
  assert.equal(match.hits.length, 0);
  assert.equal(b.hp, 200);
  assert.equal(match.shots[0].what, C.WHAT.MAP);
  assert.ok(Math.abs(match.shots[0].z - -4.8) < 0.01, `stopped at z ${match.shots[0].z}`);
});

test('a shield wall stops the shot and takes its damage (less from afar: the falloff)', () => {
  const ar = WEAPONS[id('ar')];
  for (const [wallZ, near] of [[-5, true], [-70, false]]) {
    const match = makeMatch();
    const a = addFighter(match, 0, 0, 0, 0);
    const b = addFighter(match, 1, 0, wallZ - 5, Math.PI);
    const slot = match.world.addWall(0, 0, wallZ, 0, SHIELD);
    a.ads = true;
    aimAt(match, a, point(b, 'chest'));
    assert.ok(C.tryFire(match, a, -1, false));
    assert.equal(match.hits.length, 0, 'the fighter behind is not hit');
    assert.equal(match.shots[0].what, C.WHAT.WALL);
    assert.equal(match.wallHits.length, 1);
    assert.equal(match.wallHits[0].wall, slot);
    if (near) assert.equal(match.wallHits[0].dmg, ar.damage);
    else assert.ok(match.wallHits[0].dmg < ar.damage && match.wallHits[0].dmg > ar.min_damage, `${match.wallHits[0].dmg}`);
  }
});

test('a shot reaches the gun\'s range x 1.6 (at its least damage), and no farther', () => {
  const smg = WEAPONS[id('smg')];
  const reach = smg.range * 1.6;
  for (const [dist, hit] of [[reach - 2, true], [reach + 2, false]]) {
    const match = makeMatch();
    const a = addFighter(match, 0, 0, 0, 0, 'smg');
    const b = addFighter(match, 1, 0, -dist, Math.PI);
    a.ads = true;
    aimAt(match, a, point(b, 'chest'));
    assert.ok(C.tryFire(match, a, -1, false));
    assert.equal(match.hits.length, hit ? 1 : 0, `${dist.toFixed(1)} m`);
    if (hit) assert.equal(match.hits[0].dmg, C.hitPoints(smg.min_damage * C.penMult(smg, C.ZONE.BODY), C.ZONE.BODY));
    else assert.equal(match.shots[0].what, C.WHAT.NOTHING);
  }
});

test('the camera sees over a low wall, the gun does not: the cover check from the muzzle stops it', () => {
  const match = makeMatch([box(0, 0.75, -1.4, 1, 0.75, 0.1)]);   // top at 1.5 m, just past the muzzle
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  a.ads = true;
  aimAt(match, a, point(b, 'head'));
  // the camera's own line is clear to the head
  const tr = { what: 0, t: 0, box: -1, wall: -1, victim: -1, zone: -1 };
  const rig = C.aimRig(match.world, a, C.newRig());
  C.traceShot(match, a, rig.ox, rig.oy, rig.oz, rig.dx, rig.dy, rig.dz, 50, -1, tr);
  assert.equal(tr.what, C.WHAT.FIGHTER);
  assert.ok(C.tryFire(match, a, -1, false));
  assert.equal(match.hits.length, 0);
  assert.equal(b.hp, 200);
  assert.equal(match.shots[0].what, C.WHAT.MAP);
});

/** Moves o along x at depth z until the gun's own line to the point under a's crosshair touches it and the crosshair's does not. */
function besideTheSight(match, a, o, z) {
  const sight = { what: 0, t: 0, box: -1, wall: -1, victim: -1, zone: -1 }, gun = { ...sight };
  const rig = C.aimRig(match.world, a, C.newRig()), m = C.muzzle(a, { x: 0, y: 0, z: 0 });
  for (let x = -1.2; x <= 1.2; x += 0.01) {
    o.m.body.place(x, o.m.body.y, z);
    C.traceShot(match, a, rig.ox, rig.oy, rig.oz, rig.dx, rig.dy, rig.dz, 50, -1, sight);
    if (sight.victim === o.slot) continue;
    const tx = rig.ox + rig.dx * sight.t - m.x, ty = rig.oy + rig.dy * sight.t - m.y, tz = rig.oz + rig.dz * sight.t - m.z;
    const l = Math.hypot(tx, ty, tz);
    C.traceShot(match, a, m.x, m.y, m.z, tx / l, ty / l, tz / l, l - 0.12, -1, gun);
    if (gun.victim === o.slot) return sight;
  }
  return null;
}

test('a bullet hits who is under the crosshair: a man beside it is not hit for standing in the gun\'s own line', () => {
  const match = makeMatch([box(0, 2, -12, 8, 2, 0.1)]);          // a wall behind him
  const a = addFighter(match, 0, 0, 0, 0, 'sniper');             // (with its sight up it has no spread)
  const b = addFighter(match, 1, 0, -4, Math.PI);
  a.ads = true;
  aimAt(match, a, { x: 0, y: 1.2, z: -11.9 });
  const seen = besideTheSight(match, a, b, -4);
  assert.ok(seen, 'he stands in the gun\'s line, beside the crosshair');
  assert.equal(seen.what, C.WHAT.MAP);
  assert.ok(C.tryFire(match, a, -1, false));
  assert.equal(match.hits.length, 0);
  assert.equal(b.hp, 200);
  assert.equal(match.shots[0].what, C.WHAT.MAP);
});

test('two men in line: the one under the crosshair is hit, not the one the gun\'s own line touches first', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0, 'sniper');
  const b = addFighter(match, 1, 0, -4, Math.PI);
  const c = addFighter(match, 1, 0, -12, Math.PI);
  b.m.body.place(6, b.m.body.y, -4);                             // (out of the way while the crosshair goes onto c)
  a.ads = true;
  aimAt(match, a, point(c, 'chest'));
  const seen = besideTheSight(match, a, b, -4);
  assert.ok(seen, 'he stands in the gun\'s line, beside the crosshair');
  assert.equal(seen.victim, c.slot);
  assert.ok(C.tryFire(match, a, -1, false));
  assert.deepEqual(match.hits.map((h) => h.victim), [c.slot]);
  assert.equal(b.hp, 200);
});

test('lag compensation: the shot meets the target where the shooter saw it', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  // b runs +X at 6 m/s: 0.1 m a tick, kept for ticks 100 .. 112
  for (let n = 100; n <= 112; n++) {
    b.m.body.place((n - 100) * 0.1, 0, -10);
    b.remember(n);
    a.remember(n);
  }
  a.ads = true;
  const then = point(b, 'chest');
  then.x = 0.4;                          // where it was at tick 104
  aimAt(match, a, then);
  assert.ok(C.tryFire(match, a, 104, false));
  assert.equal(match.hits.length, 1, 'hit where it was seen');
  ticks(match, 10, a);
  aimAt(match, a, then);
  assert.ok(C.tryFire(match, a, -1, false));
  assert.equal(match.hits.length, 1, 'now it is 0.8 m on: a miss');
  ticks(match, 10, a);
  then.x = 0.45;                         // between two kept ticks
  aimAt(match, a, then);
  assert.ok(C.tryFire(match, a, 104.5, false));
  assert.equal(match.hits.length, 2);
  // a view older than what is kept is now
  const at = { x: 0, y: 0, z: 0, yaw: 0, stance: 0 };
  C.poseAt(b, 90, at);
  assert.equal(at.x, b.m.body.x);
  C.poseAt(b, 103.25, at);
  assert.ok(Math.abs(at.x - 0.325) < 1e-6);
});

// A steel ramp as CARGO's (28.6 degrees, 2.4 m wide), rising toward +x, the middle of its top at (0, 2, 0).
const SLOPE = (28.6 * Math.PI) / 180;
const RAMP_N = [-Math.sin(SLOPE), Math.cos(SLOPE), 0];
const RAMP = {
  c: [-RAMP_N[0] * 0.15, 2 - RAMP_N[1] * 0.15, 0], h: [2.7, 0.15, 1.2],
  ax: [Math.cos(SLOPE), Math.sin(SLOPE), 0], ay: RAMP_N, az: [0, 0, 1],
};

/** A fighter lying still on the ramp's middle, facing yaw. */
function lieOnRamp(match, team, yaw) {
  const f = addFighter(match, team, 30, 30, yaw), b = f.m.body;
  b.place(0, 2.4, 0);
  b.floor = false;
  for (let i = 0; i < 60; i++) stepMove(match.mover, f.m, C.N);
  assert.ok(setStance(match.mover, f.m, C.N, PRONE));
  for (let i = 0; i < 60; i++) stepMove(match.mover, f.m, C.N);
  assert.ok(b.floor && Math.abs(b.fny - RAMP_N[1]) < 0.001 && Math.abs(b.x) < 0.3, 'on the ramp');
  return f;
}

/** A point of the lying pose along the ramp: the pose's up on the ramp's normal, its length along the slope the way it faces. */
function onRamp(f, l, yaw = f.m.yaw, b = f.m.body) {
  const [nx, ny, nz] = RAMP_N;
  const hx = -Math.sin(yaw), hz = -Math.cos(yaw), hy = -(hx * nx + hz * nz) / ny, k = Math.hypot(1, hy);
  const ax = hx / k, ay = hy / k, az = hz / k;                                 // ahead, along the slope
  const rx = ay * nz - az * ny, ry = az * nx - ax * nz, rz = ax * ny - ay * nx; // ahead x up
  return {
    x: b.x + rx * l[0] + nx * l[1] - ax * l[2], y: b.y + ry * l[0] + ny * l[1] - ay * l[2],
    z: b.z + rz * l[0] + nz * l[1] - az * l[2],
  };
}

/** One who shoots from a stand 3 m up at z = 9 (or -9), the ramp in clear view. */
function onStand(match, team, side, gun) {
  const f = addFighter(match, team, -30, 30, side > 0 ? 0 : Math.PI, gun);
  f.m.body.place(0, 3, 9 * side);
  for (let i = 0; i < 5; i++) stepMove(match.mover, f.m, C.N);
  assert.ok(f.m.body.floor && f.m.body.y > 2.9, 'on the stand');
  f.ads = true;
  return f;
}
const STANDS = [box(0, 1.5, 9, 2, 1.5, 1), box(0, 1.5, -9, 2, 1.5, 1)];

test('lying on a ramp a fighter is hit where every phone draws it: along the slope, not level', () => {
  // the hit shape farthest down the legs, by its middle
  const P = C.POSES[PRONE], mids = [];
  for (let i = 0; i < P.n; i++) if (P.zones[i] === C.ZONE.LIMB) mids.push([0, 1, 2].map((k) => (P.shapes[i * 7 + k] + P.shapes[i * 7 + 3 + k]) / 2));
  const foot = mids.sort((u, v) => v[2] - u[2])[0];
  for (const [name, yaw] of [['up', -Math.PI / 2], ['down', Math.PI / 2], ['across', 0], ['across the other way', Math.PI],
    ['up at a slant', -Math.PI / 2 + 0.6], ['down at a slant', Math.PI / 2 + 0.6]]) {
    const match = makeMatch([RAMP, ...STANDS]);
    const a = onStand(match, 0, Math.cos(yaw) > 0.1 ? -1 : 1, 'sniper');       // (the side it faces: its head in front)
    const b = lieOnRamp(match, 1, yaw);
    b.hp = b.hpMax = 1e6;
    const head = onRamp(b, P.head), level = point(b, 'head');
    assert.ok(Math.hypot(head.x - level.x, head.y - level.y, head.z - level.z) > 0.15, `${name}: the slope moves the head`);
    aimAt(match, a, head);
    assert.ok(C.tryFire(match, a, -1, false));
    assert.deepEqual(match.hits.map((h) => h.zone), [C.ZONE.HEAD], `${name}: the head where it is drawn`);
    if (Math.abs(Math.cos(yaw)) > 0.7) continue;                               // (its legs behind it)
    ticks(match, 120, a);
    match.hits.length = 0;
    aimAt(match, a, onRamp(b, foot));
    assert.ok(C.tryFire(match, a, -1, false));
    assert.deepEqual(match.hits.map((h) => h.zone), [C.ZONE.LIMB], `${name}: the foot where it is drawn`);
  }
});

test('and rewound: where it lay on the ramp when the shooter saw it, turned as it turned', () => {
  const match = makeMatch([RAMP, ...STANDS]);
  const a = onStand(match, 0, 1, 'sniper');
  const b = lieOnRamp(match, 1, 2.2), from = 2.2, to = 2.8;
  const at = { x: b.m.body.x, y: b.m.body.y, z: b.m.body.z };
  for (let n = 100; n < 110; n++) {
    b.m.yaw = n < 105 ? from : to;
    b.remember(n);
  }
  b.m.body.place(20, 0, 20);                              // gone since, on its feet on the flat
  b.m.stance = 0;
  b.m.body.fnx = 0; b.m.body.fny = 1; b.m.body.fnz = 0;
  b.remember(110);
  b.hp = b.hpMax = 1e6;
  for (const [view, yaw] of [[102, from], [104.5, (from + to) / 2], [107.25, to]]) {
    match.hits.length = 0;
    ticks(match, 120, a);
    aimAt(match, a, onRamp(b, C.POSES[PRONE].head, yaw, at));
    assert.ok(C.tryFire(match, a, view, false));
    assert.deepEqual(match.hits.map((h) => h.zone), [C.ZONE.HEAD], `seen at tick ${view}`);
  }
  // a stance change between two ticks takes the lean of the tick its stance is from
  const seen = { x: 0, y: 0, z: 0, yaw: 0, stance: 0, ax: 0, az: 0 };
  C.poseAt(b, 109.25, seen);
  assert.ok(seen.stance === PRONE && Math.hypot(seen.ax, seen.az) > 0.3, `lying: leaning ${seen.ax}, ${seen.az}`);
  C.poseAt(b, 109.75, seen);
  assert.deepEqual([seen.stance, seen.ax, seen.az], [0, 0, 0]);
});

test('a frag reaches the chest of one lying on a ramp where it lies', () => {
  const match = makeMatch([RAMP]);
  addFighter(match, 0, 0, 9, 0);
  const b = lieOnRamp(match, 1, Math.PI / 2);
  const chest = onRamp(b, C.POSES[PRONE].chest), level = point(b, 'chest');
  // past the chest from the level pose's: RADIUS less 5 cm from the one, more than RADIUS from the other
  const u = [chest.x - level.x, chest.y - level.y, chest.z - level.z], l = Math.hypot(...u), k = (GRENADE.RADIUS - 0.05) / l;
  assert.ok(l > 0.1, `${l} m apart`);
  C.explodeFrag(match, { x: chest.x + u[0] * k, y: chest.y + u[1] * k - 0.25, z: chest.z + u[2] * k, thrower: 0 });
  assert.equal(match.hits.length, 1, 'within its RADIUS of the chest');
  assert.equal(match.hits[0].dmg, C.hitPoints(C.blastAt(GRENADE.RADIUS - 0.05), C.ZONE.BODY));
});

test('the room tells a phone of an enemy of whom it sees only the head of a body lying up a ramp', () => {
  const match = makeMatch([RAMP, box(0, 0.6, 9, 2, 0.6, 1)]);
  const b = lieOnRamp(match, 1, -Math.PI / 2);
  const head = onRamp(b, C.POSES[PRONE].head), level = point(b, 'head');
  assert.ok(head.y - level.y > 0.1, `${head.y - level.y} m higher`);
  // cover beside the ramp, its top between the head as it lies and as a level one would
  const top = level.y + 0.075;
  match.world = new World({ boxes: [box(0, -0.5, 0, 80, 0.5, 80), RAMP, box(0, 0.6, 9, 2, 0.6, 1), box(0, top / 2, 1.5, 4, top / 2, 0.1)],
    barriers: [], map_rect: [-80, -80, 160, 160] }, 4);
  const a = addFighter(match, 0, -30, 30, 0);
  a.m.body.place(head.x, 1.2, 9);
  assert.ok(Math.abs(a.m.body.y + C.POSES[0].eye - head.y) < 0.35, 'its eye about as high as that head');
  assert.ok(MatchRoom.prototype._sight.call({ match }, a, C.aimRig(match.world, a, _rig), b));
  b.m.body.place(b.m.body.x, b.m.body.y - 0.12, 0);        // (with its head lower than the cover: not)
  assert.ok(!MatchRoom.prototype._sight.call({ match }, a, C.aimRig(match.world, a, _rig), b));
});

test('the red crosshair is on the head of one lying on a ramp where it is drawn', () => {
  const match = makeMatch([RAMP]);
  const a = addFighter(match, 0, 0, 9, 0);
  const b = lieOnRamp(match, 1, Math.PI);
  const aim = { target: -1, zone: 0 };
  aimAt(match, a, onRamp(b, C.POSES[PRONE].head));
  C.redTarget(match, a, C.aimRig(match.world, a, _rig), -1, aim);
  assert.deepEqual(aim, { target: b.slot, zone: 1 }, 'on the head');
});

test('friendly fire is off; a fighter\'s own frag still hurts it', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const mate = addFighter(match, 0, 2, 0, 0);
  assert.equal(C.takeDamage(match, mate, 50, C.ZONE.BODY, a, C.CAUSE.GUN), 0);
  assert.equal(mate.hp, 200);
  assert.equal(C.takeDamage(match, a, 50, C.ZONE.BODY, a, C.CAUSE.FRAG), 33);
  assert.equal(a.hp, 167);
});

test('a gun shoots when its change is over, by its kind: a pistol after 0.3 s, a rifle 0.45, the longest 0.6', () => {
  const TAKES = { PISTOL: 0.3, SMG: 0.38, SG: 0.45, AR: 0.45, DMR: 0.5, SNIPER: 0.6 };
  for (const def of WEAPONS) {
    if (def.id === 'fists') continue;
    assert.equal(def.equip, TAKES[def.class], `${def.id} (${def.class})`);
    const match = makeMatch();
    const a = addFighter(match, 0, 0, 0, 0, def.id === 'sidearm' ? 'ar' : def.id);
    assert.ok(C.switchWeapon(a, C.FISTS));
    ticks(match, 60, a);
    assert.ok(C.switchWeapon(a, def.id === 'sidearm' ? C.SIDE : C.GUN));
    let n = 0;
    while (!C.tryFire(match, a, -1, false)) {
      ticks(match, 1, a);
      assert.ok(++n < 60, def.id);
    }
    assert.ok(n >= def.equip * 60 - 1e-6 && n <= def.equip * 60 + 1.001, `${def.id}: ${n} ticks`);
  }
});

test('the fists reach 2 m from the eye along the aim, and no farther', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -1.0, Math.PI);
  assert.ok(C.switchWeapon(a, C.FISTS));
  assert.ok(!C.tryFire(match, a, -1, false), 'the draw takes equip time');
  ticks(match, 13, a);
  assert.ok(C.tryFire(match, a, -1, false), 'looking level: the line from the eye meets the head');
  assert.deepEqual(match.hits[0], { by: 0, victim: 1, zone: C.ZONE.HEAD, dmg: 32, flags: 0 });
  ticks(match, 30, a);
  a.pitch = Math.atan2(point(b, 'chest').y - (a.m.body.y + C.POSES[0].eye), 1.0);
  assert.ok(C.tryFire(match, a, -1, false));
  assert.equal(match.hits[1].zone, C.ZONE.BODY);
  assert.equal(match.hits[1].dmg, 20);
  b.m.body.place(0, 0, -3);
  a.pitch = 0;
  ticks(match, 30, a);
  assert.ok(C.tryFire(match, a, -1, false), 'it swings');
  assert.equal(match.hits.length, 2, 'out of reach');
  assert.equal(a.weapon().ammo, a.weapon().def.mag, 'the fists use no ammo');
});

test('the frag: thrown along the aim, it flies, lands and goes off with grenade.gd\'s numbers', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  assert.equal(a.frags, FIGHTER.START_GRENADES);
  assert.ok(C.startThrow(a));
  assert.ok(!C.startThrow(a), 'one throw at a time, and only what it carries');
  assert.equal(a.frags, 0);
  const g = new C.Frag();
  C.launchFrag(a, g);
  assert.ok(Math.abs(g.vz - -17) < 1e-9 && Math.abs(g.vy - 4) < 1e-9);
  let n = 0;
  while (!C.flyFrag(match.world, g, DT)) n++;
  assert.ok(n >= 179 && n <= 181, `${n} ticks`);
  assert.ok(g.y > -0.01 && g.y < 0.3, `rests on the floor at ${g.y}`);
  assert.ok(g.z < -8, `went ${-g.z} m`);
  // grenade.gd blast_at: 130 at the centre .. 60 from 5 m to RADIUS 6 m, x BLAST_MULT (the vest stops only
  // a quarter of a blast, weapons.gd blast_mult), then through the vest as a body hit
  assert.equal(C.BLAST_MULT, 0.75 / (1 - 0.35));
  assert.equal(C.blastAt(0), 130 * C.BLAST_MULT);
  assert.equal(C.blastAt(5), 60 * C.BLAST_MULT);
  assert.equal(C.blastAt(GRENADE.RADIUS), 60 * C.BLAST_MULT);
  assert.equal(C.blastAt(GRENADE.RADIUS + 0.01), 0);
  assert.equal(C.hitPoints(C.blastAt(0), C.ZONE.BODY), 98, '97.5 through the vest at the centre, in whole points');
  // 1 m from a chest: 116, three quarters through the vest: 87
  const b = addFighter(match, 1, 10, 0, 0);
  const c = point(b, 'chest');
  g.x = c.x + 1; g.y = c.y - 0.25; g.z = c.z;
  C.explodeFrag(match, g);
  assert.equal(b.hp, 200 - 87);
  assert.deepEqual(match.hits.at(-1), { by: 0, victim: 1, zone: C.ZONE.BODY, dmg: 87, flags: 0 });
  assert.deepEqual(match.blasts.at(-1), { x: g.x, y: g.y + 0.25, z: g.z, r: GRENADE.RADIUS, dmg: C.WALL_BLAST });
  // 5.5 m: 60 (no fade-out to the edge any more), three quarters through the vest: 45; past 6 m nothing
  g.x = c.x + 5.5;
  C.explodeFrag(match, g);
  assert.equal(b.hp, 113 - 45);
  g.x = c.x + 6.1;
  C.explodeFrag(match, g);
  assert.equal(b.hp, 68);
});

test('the frag does not hurt behind cover', () => {
  const match = makeMatch([box(11, 1, 0, 0.2, 1, 2)]);
  const thrower = addFighter(match, 0, 20, 20, 0);
  const b = addFighter(match, 1, 10, 0, 0);
  const g = new C.Frag();
  g.thrower = thrower.slot;
  const c = point(b, 'chest');
  g.x = c.x + 2; g.y = c.y - 0.25; g.z = c.z;
  C.explodeFrag(match, g);
  assert.equal(b.hp, 200);
});

test('the shield wall\'s spot: along the aim, nearer looking down, short of a box', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const s = { x: 0, y: 0, z: 0, yaw: 0 };
  C.ghostSpot(match.world, a, s);
  assert.ok(Math.abs(s.z - -2.2) < 1e-6 && Math.abs(s.x) < 1e-6 && s.y === a.m.body.y);
  a.pitch = (-20 * Math.PI) / 180;
  C.ghostSpot(match.world, a, s);
  assert.ok(Math.abs(s.z - -1.2) < 1e-6);
  a.pitch = (40 * Math.PI) / 180;
  C.ghostSpot(match.world, a, s);
  assert.ok(Math.abs(s.z - -3.4) < 1e-6);
  const blocked = makeMatch([box(0, 1, -2, 2, 1, 0.1)]);
  const b = addFighter(blocked, 0, 0, 0, 0);
  C.ghostSpot(blocked.world, b, s);
  assert.ok(Math.abs(s.z - -(1.9 - 0.7)) < 1e-6, `${s.z}`);
  assert.ok(C.canWall(b));
  b.walls = 0;
  assert.ok(!C.canWall(b));
});

test('the med kit: a second\'s wind-up, then 25 HP a second up to 75; a hit stops it', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  assert.ok(!C.useMedkit(a), 'not at full health');
  a.hp = 100;
  assert.ok(C.useMedkit(a));
  for (let i = 0; i < 59; i++) C.updateHeal(a, DT);
  assert.equal(a.hp, 100, 'nothing during the wind-up');
  assert.equal(a.medkits, 2);
  for (let i = 0; i < 260 && a.healing; i++) C.updateHeal(a, DT);
  assert.ok(!a.healing);
  assert.equal(a.medkits, 1);
  // 25 a second on every tick from the wind-up's end to HEAL_TIME, as fighter.gd's own float steps
  // count them: a hair over 75
  assert.ok(a.hp >= 175 && a.hp < 176, `${a.hp}`);
  // stopped by a hit, and by the flood outside the zone
  for (const [amount, zone, cause] of [[10, C.ZONE.BODY, C.CAUSE.FALL], [0.1, C.ZONE.STORM, C.CAUSE.ZONE]]) {
    a.medkits = 1;
    assert.ok(C.useMedkit(a));
    for (let i = 0; i < 70; i++) C.updateHeal(a, DT);
    a.inFlood = zone === C.ZONE.STORM;
    C.takeDamage(match, a, amount, zone, null, cause);
    a.inFlood = false;
    assert.ok(!a.healing, `stopped by ${amount} HP of cause ${cause}`);
    assert.equal(a.medkits, 0, 'the wind-up was over: that kit is used');
    assert.ok(!C.useMedkit(a), 'none left');
  }
  // none is begun in the flood; on dry ground again it is, and other water (the big map's) leaves it on
  a.medkits = 1;
  a.inFlood = true;
  assert.ok(!C.useMedkit(a) && !a.healing, 'not in the flood');
  a.inFlood = false;
  assert.ok(C.useMedkit(a) && a.healing);
  C.takeDamage(match, a, 0.1, C.ZONE.STORM, null, C.CAUSE.ZONE);
  assert.ok(a.healing);
  C.cancelHeal(a);
  // a second press stops it too
  a.hp = 50;
  a.medkits = 1;
  assert.ok(C.useMedkit(a));
  assert.ok(C.useMedkit(a));
  assert.ok(!a.healing);
});

test('recoil: the room keeps 80 % of the kick, then lets it settle', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0, 'groza');
  const b = addFighter(match, 1, 0, -10, Math.PI);
  aimAt(match, a, point(b, 'chest'));
  assert.ok(C.tryFire(match, a, -1, false));
  // GROZA 0.6 degrees at the hip, 1 - RECOIL_KEEP (the online phone's 0.2) of it
  assert.equal(RECOIL_KEEP, 0.2);
  assert.ok(Math.abs(a.recoilPitch - 0.6 * (1 - RECOIL_KEEP)) < 1e-12);
  assert.ok(Math.abs(a.recoilYaw) < 1e-12);
  ticks(match, 60, a);
  assert.ok(a.recoilPitch < 0.002, `${a.recoilPitch}`);
});

test('the drag headshot: honoured just under the head band, never from the chest or with the aim rule off', () => {
  const run = (aim, assist, where) => {
    const match = makeMatch([], { aim, seed: 11 });
    const a = addFighter(match, 0, 0, 0, 0, 'sg');
    const b = addFighter(match, 1, 0, -5, Math.PI);
    aimAt(match, a, where(b));
    assert.ok(C.tryFire(match, a, -1, assist));
    return { match, a };
  };
  const underHead = (b) => point(b, 'head', -(PLAYER.ASSIST.head_band + 0.03));
  const withIt = run(true, true, underHead);
  assert.equal(withIt.a.stats.assistAsked, 1);
  assert.equal(withIt.a.stats.assistHonoured, 1);
  assert.equal(withIt.a.stats.headFree, 0);
  assert.ok(headDamage(withIt.match, 1) >= 3 * 9, `head ${headDamage(withIt.match, 1)}`);
  const without = run(true, false, underHead);
  assert.equal(without.a.stats.assistAsked, 0);
  assert.ok(headDamage(without.match, 1) < headDamage(withIt.match, 1));
  const chest = run(true, true, (b) => point(b, 'chest'));
  assert.equal(chest.a.stats.assistHonoured, 0);
  const ruleOff = run(false, true, underHead);
  assert.equal(ruleOff.a.stats.assistAsked, 1);
  assert.equal(ruleOff.a.stats.assistHonoured, 0);
  // the head out of sight: not honoured
  const match = makeMatch([box(0, 1.65, -4, 2, 0.1, 0.1)], { aim: true, seed: 11 });  // a bar at eye height
  const a = addFighter(match, 0, 0, 0, 0, 'sg');
  const b = addFighter(match, 1, 0, -5, Math.PI);
  aimAt(match, a, underHead(b));
  C.tryFire(match, a, -1, true);
  assert.equal(a.stats.assistHonoured, 0);
});

test('one drag headshot per flick: spent until the look pauses 0.1 s and rises again; the kept kick is no rise', () => {
  const match = makeMatch([], { aim: true, seed: 11 });
  const a = addFighter(match, 0, 0, 0, 0, 'smg');
  const b = addFighter(match, 1, 0, -5, Math.PI);
  aimAt(match, a, point(b, 'head', -(PLAYER.ASSIST.head_band + 0.02)));
  const U = Math.PI / 2 / 32767;                    // one pitch16 unit (radians)
  let aim = a.pitch;                                // the phone's aim; it sends q.pitch16 of it
  const s = a.stats;
  // player.gd _apply_recoil: the part of a shot's kick the phone keeps in its aim (degrees)
  const keptKick = () => {
    const w = a.weapon(), d = w.def;
    return d.recoil_v * (1 + d.recoil_ramp * Math.min(w.burst, 14)) * RECOIL_KEEP;
  };
  // one tick as the room steps it: the look (flickStep: null when the room held the last input),
  // then FIRE with ASSIST; the phone adds the kept part of each kick to its aim (RECOIL)
  const tick = (rise, { fire = true, sent = true } = {}) => {
    aim += rise * U;
    a.pitch = aim;
    C.flickStep(a, sent ? q.pitch16(aim) : null);
    assert.ok(a.flickIdle <= C.FLICK_PAUSE);
    const shot = fire && C.tryFire(match, a, -1, true);
    if (shot) aim += (keptKick() * Math.PI) / 180;
    a.weapon().ammo = a.weapon().def.mag;           // (the magazine never runs dry here)
    b.hp = b.hpMax;                                 // (nor does the target fall)
    ticks(match, 1, a, b);
    return shot;
  };
  // a held drag: the look rises every tick while the gun sprays: one drag headshot, not ten
  for (let i = 0; i < 40; i++) tick(5);
  assert.ok(s.assistAsked >= 8, `${s.assistAsked} shots asked`);
  assert.equal(s.assistHonoured, 1);
  assert.equal(s.assistSpent, s.assistAsked - 1);
  assert.equal(meOf(match, a, false).extra & 2, 2, 'YOUR STATE says the flick is spent');
  // a quick stroke down and up again (player.gd would take it as a new flick): not online
  tick(-40, { fire: false }); tick(40, { fire: false });
  while (!tick(0)) { /* the next shot */ }
  assert.equal(s.assistHonoured, 1);
  // a still thumb under fire for 0.2 s: the aim rises by the kept kick only, which is no rise
  for (let i = 0; i < 12; i++) tick(0);
  assert.ok(a.flickPaused, 'the look paused');
  assert.equal(s.assistHonoured, 1, 'a pause alone is no new flick');
  // a new flick: the next shot is a drag headshot again
  tick(12, { fire: false });
  while (!tick(3)) { /* the next shot */ }
  assert.equal(s.assistHonoured, 2);
  assert.equal(meOf(match, a, false).extra & 2, 2);
  // inputs the room held count as no rise: their shots' kicks wait for the next input it gets
  const asked = s.assistAsked;
  for (let i = 0; i < 12; i++) tick(0, { sent: false });
  assert.ok(s.assistAsked >= asked + 2, 'shots while the room held the inputs');
  assert.ok(a.flickPaused);
  tick(0, { fire: false });
  assert.ok(a.flickSpent, 'the kicks of the held ticks are no rise either');
  for (let i = 0; i < 12; i++) tick(0, { sent: false });
  tick(12, { fire: false });
  assert.ok(!a.flickSpent, 'a rise after the pause (the first input after held ones): a new flick');
  assert.equal(meOf(match, a, false).extra & 2, 0);
  // a drag headshot after a still look restarts the pause: a quick stroke right after is no flick
  for (let i = 0; i < 8; i++) tick(0, { fire: false });
  while (!tick(0)) { /* the next shot */ }
  assert.equal(s.assistHonoured, 3);
  tick(-40, { fire: false }); tick(40, { fire: false });
  while (!tick(0)) { /* the next shot */ }
  assert.equal(s.assistHonoured, 3);
  // the edge of the pause: 5 still ticks and a rise are no new flick; 6 and a rise are
  tick(12, { fire: false });
  for (let i = 0; i < 5; i++) tick(0, { fire: false });
  tick(12, { fire: false });
  assert.ok(a.flickSpent, '5 still ticks are no pause');
  for (let i = 0; i < 6; i++) tick(0, { fire: false });
  assert.ok(a.flickSpent && a.flickPaused);
  tick(12, { fire: false });
  assert.ok(!a.flickSpent, '6 are');
  // a new round: a fresh flick
  while (!tick(0)) { /* the next shot */ }
  assert.equal(s.assistHonoured, 4);
  C.resetForRound(a, 0, 0, 0, 0, FIGHTER.MAX_HP);
  assert.ok(!a.flickSpent && a.flickP16 === null && a.flickKick16 === 0);
});

test('team play: a fighter at 0 is knocked, and the next hits finish it', () => {
  const match = makeMatch([], { team: true });
  const a = addFighter(match, 0, 0, 0, 0);
  const b = addFighter(match, 1, 0, -10, Math.PI);
  b.hp = 20;
  a.ads = true;
  aimAt(match, a, point(b, 'chest'));
  assert.ok(C.tryFire(match, a, -1, false));
  assert.ok(b.knocked && b.alive);
  assert.equal(b.knockHp, FIGHTER.KNOCK_HP);
  assert.equal(b.m.stance, PRONE);
  assert.equal(match.hits[0].dmg, 20, 'only the HP left');
  assert.equal(match.hits[0].flags, C.HIT_FLAG.KNOCKED);
  assert.ok(!C.tryFire(match, b, -1, false), 'no gun while knocked');
  let left = b.knockHp;
  for (let i = 0; i < 20 && b.alive; i++) {
    ticks(match, 10, a);
    aimAt(match, a, point(b, 'chest'));
    left = b.knockHp;
    C.tryFire(match, a, -1, false);
  }
  assert.ok(!b.alive);
  assert.equal(match.hits.at(-1).flags, C.HIT_FLAG.OUT | C.HIT_FLAG.FINISHED);
  assert.ok(left > 0 && match.hits.at(-1).dmg === left, `the finishing hit takes only the knock HP left (${left})`);
  assert.equal(match.downs.length, 2);
  assert.ok(match.downs[1].knocked);
});

test('a crouch fires at once, lying down holds fire for its time; a knocked or healing fighter cannot fire', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  assert.ok(setStance(match.mover, a.m, C.N, CROUCH));
  assert.ok(C.tryFire(match, a, -1, false));
  ticks(match, 12, a);
  assert.ok(setStance(match.mover, a.m, C.N, PRONE));
  assert.ok(!C.tryFire(match, a, -1, false));
  ticks(match, Math.ceil(FIGHTER.STANCE_TIME[PRONE] * 60) + 1, a);
  assert.ok(C.tryFire(match, a, -1, false));
  ticks(match, 10, a);
  a.hp = 100;
  assert.ok(C.useMedkit(a));
  assert.ok(!C.tryFire(match, a, -1, false));
  C.cancelHeal(a);
  a.holdFire = true;
  assert.ok(!C.tryFire(match, a, -1, false), 'held (PREP)');
});

test('FIRE held through a crouch and up again loses no shot, and each leaves from the height the camera has on its way', () => {
  const match = makeMatch();
  const a = addFighter(match, 0, 0, 0, 0);
  const shots = [];
  match.onShot = (f, weapon, x, y, z, what, line, rig) => shots.push({ tick, eye: rig.ey - f.m.body.y, camera: rig.cy - f.m.body.y });
  let tick = 0, eye = FIGHTER.EYE_HEIGHT;
  const heights = [];
  for (; tick < 90; tick++) {
    if (tick === 25) assert.ok(setStance(match.mover, a.m, C.N, CROUCH));
    if (tick === 58) assert.ok(setStance(match.mover, a.m, C.N, 0));
    match.time += DT;
    C.beginStep(a, DT);
    eye += ((tick >= 25 && tick < 58 ? FIGHTER.CROUCH_EYE : FIGHTER.EYE_HEIGHT) - eye) * (1 - Math.exp(-FIGHTER.EYE_RATE / 60));
    assert.ok(Math.abs(a.m.eye - eye) < 1e-12);
    heights.push(a.m.eye);
    a.recoilPitch = a.recoilYaw = 0;
    C.tryFire(match, a, -1, false);
    a.weapon().tick(DT);
  }
  // the AR's interval is every tenth tick: through both changes too
  assert.deepEqual(shots.map((s) => s.tick), [0, 10, 20, 30, 40, 50, 60, 70, 80]);
  for (const s of shots) assert.ok(Math.abs(s.eye - heights[s.tick]) < 1e-12, `the shot of tick ${s.tick} leaves at ${s.eye}`);
  // 1.6 m to 1.12 m: under 1.46 m in the first tick, within 4 cm after seven
  assert.ok(heights[25] < 1.46 && heights[25] > 1.44, `${heights[25]}`);
  assert.ok(heights[31] < FIGHTER.CROUCH_EYE + 0.04, `${heights[31]}`);
  assert.ok(Math.abs(heights[57] - FIGHTER.CROUCH_EYE) < 1e-4);
});

test('the room\'s random numbers: seeded, repeatable, the spread inside its cone', () => {
  const r1 = new C.Rng(1234), r2 = new C.Rng(1234), r3 = new C.Rng(1235);
  const a = [], b = [], c = [];
  for (let i = 0; i < 8; i++) { a.push(r1.u32()); b.push(r2.u32()); c.push(r3.u32()); }
  assert.deepEqual(a, b);
  assert.notDeepEqual(a, c);
  const rng = new C.Rng(9), out = { x: 0, y: 0, z: 0 };
  let widest = 0;
  for (let i = 0; i < 2000; i++) {
    C.spreadDir(0, 0, -1, 3, rng, out);
    assert.ok(Math.abs(Math.hypot(out.x, out.y, out.z) - 1) < 1e-12);
    widest = Math.max(widest, Math.acos(-out.z));
  }
  assert.ok(widest <= (3 * Math.PI) / 180 + 1e-9);
  assert.ok(widest > (2.8 * Math.PI) / 180);
  C.spreadDir(0, 1, 0, 2, rng, out);         // straight up: still a cone round it
  assert.ok(Math.acos(out.y) <= (2 * Math.PI) / 180 + 1e-9);
});

test('the room\'s random numbers start from the four random words of its host: every bit of them counts', () => {
  const words = Uint32Array.of(1, 2, 3, 4);
  const first = (w) => {
    const r = new C.Rng(w);
    return Array.from({ length: 8 }, () => r.u32()).join();
  };
  assert.deepEqual([...new C.Rng(words).s], [1, 2, 3, 4]);
  const seen = new Set([first(words)]);
  for (let bit = 0; bit < 128; bit++) {
    const w = words.slice();
    w[bit >> 5] ^= 1 << (bit & 31);
    seen.add(first(w));
  }
  assert.equal(seen.size, 129);
  assert.deepEqual([...words], [1, 2, 3, 4], 'the host keeps its own');
  assert.notEqual(first(new Uint32Array(4)), new Array(8).fill(0).join(), 'four zeros would stay zeros');
});
