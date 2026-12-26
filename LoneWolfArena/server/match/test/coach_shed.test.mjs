// COACH SHED on the match server's own movement, shots and walls: what is drawn closed stays closed (nobody
// jumps onto the start rooms' roofs, the coaches' or the cupboards; no shot goes through a coach's wall, and
// one goes in at its window and doors), nobody leaves the hall, however high and fast its room lets fighters
// jump, and a room goes on in it after a restart. What the list itself has to keep (both halves the same, the
// starts, the last circle) is checked where it is made:
// Unity/Assets/WolfArena/Tests/Core.Rules/Map/CoachShedTests.cs.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import MAP from '../src/core/gen/map_coach.js';
import { FIGHTER, GRENADE, ROOM, SHIELD, WEAPONS, WEAPON_IDS } from '../src/core/gen/weapons.js';
import { MODE, PHASE } from '../src/core/codec.js';
import * as C from '../src/core/combat.js';
import { MAPS, Match } from '../src/core/rules.js';
import { LAYER_WORLD, World } from '../src/core/world.js';
import { Mover, MoveState, STAND, doJump, fighterNumbers, stepMove } from '../src/core/motion.js';
import { join, makeRoom, play, restart } from './room_harness.mjs';

const N = fighterNumbers(FIGHTER);       // the game's own speeds of today

const GRAVITY = N.gravity, FASTEST = Math.max(...WEAPONS.map(C.moveMult));   // the lightest hands run fastest
const HX = MAP.constants.HX, HZ = MAP.constants.HZ;

test('a match in it: each side starts in its own start room, its barrier before it, and every last circle ends on free floor', () => {
  assert.equal(MAPS[2].boxes, MAP.boxes, 'the list the app writes');
  const players = [...Array(8).keys()].map((slot) => ({ slot, team: slot % 2 }));
  const m = new Match({ mode: MODE.SQUAD, map: 2, teams: 2, maxPlayers: 8, players, rules: null, seed: 5 });
  assert.deepEqual([m.world.boxCount, m.world.barrierCount], [MAP.boxes.length, 2]);
  for (let slot = 0; slot < 8; slot++) {
    const s = m.spawnOf({ slot, team: slot % 2 }, {}), side = slot % 2 ? 1 : -1;
    assert.ok(s.x * side > HX + 0.4 && s.x * side < HX + 5.6 && s.z * -side > 8.4 && s.z * -side < HZ - 0.4, `slot ${slot} at (${s.x}, ${s.z})`);
    assert.equal(s.yaw, side * Math.PI / 2);
  }
  const at = { x: 0, z: 0 };
  let middle = 0;
  for (let i = 0; i < 2000; i++) {
    m._zoneFinal(at);
    if (at.x === 0 && at.z === 0) { middle++; continue; }
    assert.ok(Math.abs(at.x) <= HX - 5 && Math.abs(at.z) <= HZ - 5, `(${at.x}, ${at.z}) in the hall`);
    for (const [x, z, w, d] of MAP.obstacles) assert.ok(at.x < x - 1 || at.x >= x + w + 1 || at.z < z - 1 || at.z >= z + d + 1, `(${at.x}, ${at.z}) off the cover`);
  }
  assert.ok(middle < 40, `${middle} of 2000 took the middle of the hall`);
});

// the level tops of the hall, walls left out: { y, x0, x1, z0, z1 }; the closed ones: nobody gets on those
const TOPS = MAP.boxes.filter((b) => b.ay[1] > 0.9999 && Math.min(b.h[0], b.h[2]) > 0.3 && b.c[1] + b.h[1] < 6).map((b) => ({
  y: b.c[1] + b.h[1], x0: b.c[0] - b.h[0], x1: b.c[0] + b.h[0], z0: b.c[2] - b.h[2], z1: b.c[2] + b.h[2],
}));
const CLOSED = TOPS.filter((t) => t.y > 3.8);

const between = (a, b) => Math.hypot(Math.max(0, a.x0 - b.x1, b.x0 - a.x1), Math.max(0, a.z0 - b.z1, b.z0 - a.z1));

/** A fighter at (x, y, z) at a full run toward (tx, tz), of a room's `speed` and `jump` (%), jumping now. */
function leap(m, x, y, z, tx, tz, speed, jump) {
  const l = Math.hypot(tx - x, tz - z) || 1, v = N.sprint * FASTEST * speed / 100, b = m.body;
  b.place(x, y + 0.001, z);
  m.yaw = Math.atan2(x - tx, z - tz);
  m.moveX = 0; m.moveY = 1; m.stance = STAND; m.sprinting = true;
  m.moveMult = FASTEST; m.ruleSpeed = speed / 100; m.ruleJump = Math.sqrt(jump / 100);
  b.vx = Math.fround((tx - x) / l * v); b.vy = 0; b.vz = Math.fround((tz - z) / l * v);
  b.floor = true; b.fnx = 0; b.fny = 1; b.fnz = 0;
  m.wasAir = false; m.peakY = y;
  doJump(m);
}

test('a jump at a full run gets nobody onto a closed roof: the start rooms\', the coaches\', the cupboards', () => {
  assert.equal(CLOSED.length, 6);
  const world = new World(MAP, 1), mover = new Mover(world), m = new MoveState();
  // the most a jump gains, and what a body's round foot still climbs over an edge
  const gain = N.jumpV * N.jumpV / (2 * GRAVITY) + 0.32;
  const far = N.sprint * FASTEST * (2 * N.jumpV / GRAVITY + 0.25) + 1;
  let flights = 0, near = 0;
  for (const roof of CLOSED) {
    for (const s of TOPS) {
      if (CLOSED.includes(s) || roof.y - s.y > gain || between(s, roof) > far) continue;
      near++;
      // from all along its edge, and from just over it, to the roof's near and far sides
      for (const out of [-0.1, 0.25]) {
        const x0 = s.x0 - out, x1 = s.x1 + out, z0 = s.z0 - out, z1 = s.z1 + out, from = [];
        for (let x = x0; x <= x1; x += 0.6) from.push([x, z0], [x, z1]);
        for (let z = z0; z <= z1; z += 0.6) from.push([x0, z], [x1, z]);
        for (const [x, z] of from) {
          if (between({ x0: x, x1: x, z0: z, z1: z }, roof) > far) continue;
          for (const tx of [roof.x0 + 0.1, roof.x1 - 0.1]) {
            for (const tz of [roof.z0 + 0.1, roof.z1 - 0.1]) {
              leap(m, x, s.y, z, tx, tz, 100, 100);
              for (let t = 0; t < 70 && !(t > 2 && m.body.floor); t++) stepMove(mover, m, N);
              flights++;
              assert.ok(m.body.y < roof.y - 0.1, `from (${x}, ${s.y}, ${z}) onto the roof at ${roof.y}`);
            }
          }
        }
      }
    }
  }
  assert.ok(near > 0 && flights > 200, `${near} things in reach of a roof, ${flights} jumps`);
});

/** Fighters standing at these feet in the hall, a rifle in hand, one against the next. */
function standing(...feet) {
  const world = new World(MAP, 4), m = {
    world, mover: new Mover(world), rules: { aim: false }, fighters: [], time: 10, rng: new C.Rng(3), met: 0,
    damageWall() {}, blastWalls() {}, onShot() {}, onHit() { m.met++; }, onHurt() {}, down(f) { C.die(f); },
  };
  feet.forEach(([x, y, z], i) => {
    const f = new C.Fighter(i, i % 2);
    f.gunId = WEAPON_IDS.indexOf('ar');
    C.resetForRound(f, x, y, z, 0, FIGHTER.MAX_HP);
    f.holdFire = false; f.frozen = false;
    stepMove(m.mover, f.m, N);
    assert.ok(Math.abs(f.m.body.y - y) < 0.05 && f.m.body.floor, `(${x}, ${y}, ${z}): it stands there`);
    m.fighters.push(f);
  });
  return m;
}

/** How many of ten shots in a row (the rifle's spread and all) from `from` meet the one at `to`, the crosshair on its `part`. */
function shots(from, to, part) {
  const m = standing(from, to), [a, b] = m.fighters, rig = C.newRig(), p = { x: 0, y: 0, z: 0 };
  C.posePoint(b.m.body.x, b.m.body.y, b.m.body.z, b.m.yaw, C.POSES[STAND][part], p);
  for (let i = 0; i < 10; i++) {
    a.recoilPitch = 0; a.recoilYaw = 0; b.hp = FIGHTER.MAX_HP;
    for (let k = 0; k < 40; k++) {
      C.aimRig(m.world, a, rig);
      const x = p.x - rig.cx, y = p.y - rig.cy, z = p.z - rig.cz, l = Math.hypot(x, y, z);
      const turn = Math.atan2(-x, -z) - Math.atan2(-rig.dx, -rig.dz);
      a.m.yaw += turn - 2 * Math.PI * Math.round(turn / (2 * Math.PI));
      a.pitch += Math.asin(y / l) - Math.asin(rig.dy);
    }
    a.weapon().cooldown = 0;
    assert.ok(C.tryFire(m, a, -1, false));
  }
  return m.met;
}

test('a shot goes in at a coach\'s window and its three doors, and through none of its walls', () => {
  const inside = [-7.4, 1.2, 4.3];
  const open = [
    ['the window, from the lane', [-7.4, 0, 9.6], inside, 'head'],
    ['the platform\'s door', [-7, 1.2, 0.4], inside, 'chest'],
    ['the lane\'s door, up its ramp', [-2.5, 0, 10.4], [-2.5, 1.2, 4.3], 'chest'],
    ['the door to the deck', [2.6, 1.2, 3.8], [-3, 1.2, 4.3], 'chest'],
  ];
  const closed = [
    ['the wall to the platform', [-3.8, 1.2, 0.4], [-3.8, 1.2, 4.3], 'chest'],
    ['the wall to the lane', [-4.2, 0, 9.6], [-4.2, 1.2, 4.8], 'head'],
    ['the closed end', [-13.6, 0, 4.3], [-9.3, 1.2, 4.3], 'head'],
    ['the partition', [-3.4, 1.2, 3.5], [-7.4, 1.2, 3.4], 'chest'],
    ['the roof', [-6.4, 4.2, 4.3], inside, 'head'],
  ];
  for (const side of [1, -1]) {
    const at = ([x, y, z]) => [x * side, y, z * side];
    for (const [what, from, to, part] of open) assert.ok(shots(at(from), at(to), part) >= 5, `${what}, side ${side}`);
    for (const [what, from, to, part] of closed) assert.equal(shots(at(from), at(to), part), 0, `${what}, side ${side}`);
  }
});

test('a frag thrown at a coach goes in at the window, or stays out', () => {
  const m = standing([-7.4, 0, 9.8]), f = m.fighters[0], g = new C.Frag(), wall = 5.9;
  let inside = 0, over = 0, out = 0;
  for (let pitch = -0.4; pitch <= 0.8; pitch += 0.01) {
    f.pitch = pitch;
    C.launchFrag(f, g);
    for (let last = { ...g }, done = false; !done; last = { ...g }) {
      done = C.flyFrag(m.world, g, 1 / 60);
      if ((last.z > wall) === (g.z > wall)) continue;
      const k = (last.z - wall) / (last.z - g.z), x = last.x + (g.x - last.x) * k, y = last.y + (g.y - last.y) * k;
      assert.ok(y > 4.2 || (y > 2.2 && y < 3.1 && x > -8.2 && x < -6.6), `pitch ${pitch}: through the wall at (${x}, ${y})`);
    }
    if (g.y > 4) over++;
    else if (g.z < 5.8 && g.z > 2.8 && g.x > -9.8 && g.x < -1.2) inside++;
    else out++;
  }
  assert.ok(inside >= 5 && out >= 20, `${inside} in, ${out} out, ${over} on its roof; a blast reaches ${GRENADE.RADIUS} m`);
});

test('a host that starts again goes on in it, round and all', () => {
  const { host, room } = makeRoom({ perTeam: 2, map: 2 });
  const phones = join(room, 4);
  play(host, room, phones, 400);
  assert.ok(phones.every((p) => p.welcome.map === 2));
  for (let i = 0; i < 2000 && room.match.phase !== PHASE.FIGHT; i++) play(host, room, phones, 1);
  assert.equal(room.match.phase, PHASE.FIGHT);
  play(host, room, phones, 400);
  const again = restart(host);
  assert.deepEqual([again.room.match.mapId, again.room.match.map, again.room.match.round], [2, MAPS[2], room.match.round]);
  const back = join(again.room, 4);
  play(again.host, again.room, back, 60);
  assert.ok(back.every((p) => p.welcome.map === 2 && p.code === null));
});

// a repeatable draw of 0..1
function draws(seed) {
  let s = seed >>> 0;
  return () => {
    s = (Math.imul(s, 1664525) + 1013904223) >>> 0;
    return s / 4294967296;
  };
}

test('the hall is closed on every side: no way out of it, or of a start room, meets no wall', () => {
  const world = new World(MAP, 1), hit = {}, r = draws(7);
  for (let i = 0; i < 30000; i++) {
    const room = i % 5 === 0 ? Math.sign(r() - 0.5) || 1 : 0;      // (a start room, or the hall up to its roof)
    const x = room ? room * (HX + r() * 5.9) : (r() * 2 - 1) * (HX - 0.05);
    const z = room ? -room * (8.05 + r() * 5.9) : (r() * 2 - 1) * (HZ - 0.05);
    const y = 0.05 + r() * (room ? 4.5 : 11.2);
    const up = r() * 2 - 1, turn = r() * Math.PI * 2, flat = Math.sqrt(1 - up * up);
    assert.ok(world.raycast(x, y, z, flat * Math.cos(turn), up, flat * Math.sin(turn), 90, LAYER_WORLD, hit),
      `from (${x}, ${y}, ${z}) along (${flat * Math.cos(turn)}, ${up}, ${flat * Math.sin(turn)})`);
  }
});

test('the highest and fastest room keeps its fighters in the hall, off a wall put on a wall too', () => {
  const speed = Math.max(...ROOM.SPEED), jump = Math.max(...ROOM.JUMP), r = draws(11);
  const world = new World(MAP, 8), mover = new Mover(world), m = new MoveState();
  // shield walls high up beside the outer walls, one step under the hall's roof
  const high = 6.6, stands = [];
  for (const [x, z, yaw] of [[-12, -HZ + 1, 0], [12, HZ - 1, Math.PI], [-HX + 1, -6, Math.PI / 2], [HX - 1, 6, -Math.PI / 2], [HX - 1, -11, -Math.PI / 2]]) {
    assert.ok(world.addWall(x, high, z, yaw, SHIELD) >= 0);
    stands.push([x, high + SHIELD.SIZE[1], z]);
  }
  // (the start rooms' roofs reach a hand's breadth into the hall)
  for (const t of TOPS) if (t.y > 0.5) stands.push([Math.min(Math.max((t.x0 + t.x1) / 2, 0.37 - HX), HX - 0.37), t.y, (t.z0 + t.z1) / 2]);
  let highest = 0;
  for (let run = 0; run < 300; run++) {
    const [x, y, z] = stands[run % stands.length], turn = r() * Math.PI * 2;
    // out over the nearest wall first, then anywhere
    const [tx, tz] = run < stands.length * 2 ? [x + (Math.abs(x) > 15 ? Math.sign(x) * 9 : 0), z + (Math.abs(x) > 15 ? 0 : Math.sign(z || 1) * 9)]
      : [x + Math.cos(turn), z + Math.sin(turn)];
    leap(m, x, y, z, tx, tz, speed, jump);
    for (let t = 0; t < 240; t++) {
      stepMove(mover, m, N);
      const b = m.body;
      highest = Math.max(highest, b.y);
      const inHall = Math.abs(b.x) < HX && Math.abs(b.z) < HZ, inStart = Math.abs(b.x) < HX + 6 && b.z * -Math.sign(b.x) > 8 && Math.abs(b.z) < HZ && b.y < 4.6;
      assert.ok(b.y > -0.05 && b.y < 11.4 && (inHall || inStart), `run ${run} from (${x}, ${y}, ${z}): (${b.x}, ${b.y}, ${b.z}) after ${t} ticks`);
      if (b.floor && r() < 0.3) { m.yaw = r() * Math.PI * 2; doJump(m); }
    }
  }
  assert.ok(highest > 9.2, `the jumps went as high as the roof: ${highest}`);
});

test('nobody gets stuck: 400 random walks through the hall, and from where each one ends a run leads away', () => {
  const world = new World(MAPS[2], 1), mover = new Mover(world), m = new MoveState(), b = m.body, r = draws(400);
  const on = (yaw, sprint, ticks) => {
    m.yaw = yaw; m.moveX = 0; m.moveY = 1; m.sprinting = sprint;
    for (let t = 0; t < ticks; t++) stepMove(mover, m, N);
  };
  const { HX, HZ } = MAPS[2].constants, stuck = [], floors = { ground: 0, up: 0 };
  let walks = 0, metres = 0;
  for (let tries = 0; walks < 400 && tries < 4000; tries++) {
    const x = (r() * 2 - 1) * (HX - 1), z = (r() * 2 - 1) * (HZ - 1);
    m.stance = STAND; m.moveMult = 1; m.ruleSpeed = 1; m.ruleJump = 1; m.wasAir = false; m.peakY = 0;
    b.vx = 0; b.vy = 0; b.vz = 0; b.place(x, 0.02, z);
    m.moveX = 0; m.moveY = 0; m.sprinting = false;
    for (let t = 0; t < 12; t++) stepMove(mover, m, N);
    if (!b.floor || Math.abs(b.y) > 0.05 || Math.hypot(b.x - x, b.z - z) > 0.001) continue;      // (inside a thing: no start)
    walks++;
    for (let k = 0; k < 12; k++) {
      if (r() < 0.4) doJump(m);
      const fx = b.x, fz = b.z;
      on(r() * Math.PI * 2, r() < 0.5, 20 + Math.floor(r() * 40));
      metres += Math.hypot(b.x - fx, b.z - fz);
    }
    floors[b.y > 0.5 ? 'up' : 'ground']++;
    // away from there: half a second in one of eight directions, on foot or with a jump first
    const at = [b.x, b.y, b.z];
    let far = 0;
    for (let k = 0; k < 16 && far < 1; k++) {
      b.vx = 0; b.vy = 0; b.vz = 0; b.place(...at);
      m.moveY = 0; stepMove(mover, m, N);
      if (k >= 8) doJump(m);
      on(k * Math.PI / 4, true, 30);
      far = Math.max(far, Math.hypot(b.x - at[0], b.z - at[2]));
    }
    if (far < 1) stuck.push(`${at.map((v) => v.toFixed(2))}: ${far.toFixed(2)} m`);
  }
  assert.equal(walks, 400);
  assert.deepEqual(stuck, []);
  assert.ok(metres > 400 * 12, `they walked: ${Math.round(metres)} m`);
  assert.ok(floors.ground > 100 && floors.up > 10, `over the ground and up on the platform: ${JSON.stringify(floors)}`);
});
