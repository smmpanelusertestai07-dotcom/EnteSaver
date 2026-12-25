// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/aim_rig_map.mjs. WHERE THE ROOM SHOOTS FROM ON THE REAL MAP:
// aim_rig.mjs has the rig among plain boxes; here the match server's own camera rig (server/match/src/core/combat.js
// aimRig, read only, imported by relative path) stands where a fighter gets to on CARGO CAGE (containers, crates, ramps,
// turned boxes) with a few shield walls up. Tests/Game.Online/OnlineCameraTests.cs builds the phone's own map (MapBuilder)
// and its shield walls and holds the online camera to these rows: another collider on the phone than in the room would
// pull the crosshair off the line the shot goes along.
//
//   node LoneWolfArena/Unity/Goldens/Match/aim_rig_map.mjs > LoneWolfArena/Unity/Goldens/Match/aim_rig_map.json
//
// THE FILE. walls[]: [x, y, z, yaw] of the shield walls (radians, metres, Godot's space). rows in row_fields' order, as
// aim_rig.json's (angles in degrees; stance 0 standing, 1 crouched, 2 lying; gun: the protocol's weapon index), and moved:
// how much of the step to the pivot was free (1: all of it, under 1: a wall pulled it in).
// The fighter walks the map with the room's own movement (a seeded generator steers it): the same file every run.
import MAP from '../../../server/match/src/core/gen/map_cargo.js';
import { World } from '../../../server/match/src/core/world.js';
import { Mover, setStance, stepMove, doJump, setSprint } from '../../../server/match/src/core/motion.js';
import * as C from '../../../server/match/src/core/combat.js';
import { WEAPON_IDS, FIGHTER, PLAYER, SHIELD } from '../../../server/match/src/core/gen/weapons.js';

const DEG = Math.PI / 180;
const HOLDS = [['ar', 0], ['ar', 1], ['sks', 1], ['sniper', 0], ['sniper', 1]];
const WALLS = [[-15, 0, 3, 0.4], [2, 0, -11, -1.3], [12, 0, 6, 2.6], [0.5, 0, 9, 1.57]];
const ROWS = 1500;

/** A seeded generator of numbers in [0, 1) (mulberry32). */
function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const num = (v) => Math.round(v * 1e6) / 1e6 + 0;
const r = rng(20261222);
const world = new World(MAP, 8);
world.setBarriers(false);
for (const w of WALLS) if (world.addWall(...w, SHIELD) < 0) throw new Error('no slot for a wall');
const mover = new Mover(world);
const f = new C.Fighter(0, 0);
f.gunId = WEAPON_IDS.indexOf('ar');
C.resetForRound(f, ...MAP.spawn_a, MAP.spawn_a_yaw, FIGHTER.MAX_HP);
f.holdFire = false; f.frozen = false;
const rig = C.newRig(), rows = [];
let steps = 0, way = MAP.spawn_a_yaw, pulled = 0;
while (rows.length < ROWS) {
  // half a second to two of a run some way, a jump now and then
  if (f.m.stance !== 0) setStance(mover, f.m, C.N, 0);
  way = r() < 0.7 ? way + (r() - 0.5) * 2.5 : r() * 2 * Math.PI;
  const jump = r() < 0.4;
  for (let n = 30 + Math.floor(r() * 90); n > 0; n--, steps++) {
    f.m.yaw = way; f.m.moveX = 0; f.m.moveY = 1;
    setSprint(f.m, true);
    if (jump && n % 25 === 0) doJump(f.m);
    stepMove(mover, f.m, C.N);
  }
  f.m.moveX = 0; f.m.moveY = 0;
  const stance = Math.floor(r() * 3);
  if (stance) setStance(mover, f.m, C.N, stance);
  for (let n = 0; n < 40; n++) stepMove(mover, f.m, C.N);      // it stands, crouches or lies there
  f.m.eye = C.N.eyes[f.m.stance];                              // (and has done so for a while)
  for (let k = 0; k < 5; k++) {
    const [gun, ads] = HOLDS[Math.floor(r() * HOLDS.length)];
    f.gunId = WEAPON_IDS.indexOf(gun);
    C.setLoadout(f, f.gunId);
    f.ads = f.m.ads = ads === 1;
    const yaw = num(r() * 360 - 180), pitch = num(r() * 90 - 45);
    const rp = r() < 0.5 ? 0 : num(r() * 6), ry = rp ? num(r() - 0.5) : 0;
    f.m.yaw = yaw * DEG; f.pitch = pitch * DEG;
    f.recoilPitch = rp; f.recoilYaw = ry;
    C.aimRig(world, f, rig);
    const b = f.m.body, d = [rig.dx, rig.dy, rig.dz];
    // how far the room's line passes from the head's place the pivot starts at: less than the pivot's own way when pulled in
    const eye = [b.x - rig.cx, b.y + C.POSES[f.m.stance].eye + 0.02 - rig.cy, b.z - rig.cz];
    const along = eye[0] * d[0] + eye[1] * d[1] + eye[2] * d[2];
    const off = Math.hypot(eye[0] - along * d[0], eye[1] - along * d[1], eye[2] - along * d[2]);
    const whole = ads && gun === 'sniper' ? 0 : ads ? Math.hypot(0.42, PLAYER.CAM_RAISE * 0.5) : Math.hypot(PLAYER.CAM_SHOULDER, PLAYER.CAM_RAISE);
    const moved = whole ? Math.min(off / whole, 1) : 1;
    if (moved < 0.999) pulled++;
    rows.push([f.m.stance, f.gunId, ads, b.x, b.y, b.z, yaw, pitch, rp, ry, rig.cx, rig.cy, rig.cz, ...d, moved].map(num));
    if (rows.length === ROWS) break;
  }
}
process.stderr.write(`${rows.length} rows after ${steps} steps, the pivot pulled in in ${pulled}\n`);
const head = {
  what: 'the room\'s camera rig on CARGO CAGE, where a fighter gets to, for the phone\'s online camera on its own map to match',
  made: 'node LoneWolfArena/Unity/Goldens/Match/aim_rig_map.mjs (server/match/src/core/combat.js aimRig, motion.js stepMove)',
  walls: WALLS,
  row_fields: ['stance', 'gun', 'ads', 'x', 'y', 'z', 'yaw', 'pitch', 'recoil_pitch', 'recoil_yaw', 'cx', 'cy', 'cz', 'dx', 'dy', 'dz', 'moved'],
};
process.stdout.write(JSON.stringify(head).slice(0, -1) + ',"rows":[\n' + rows.map((x) => JSON.stringify(x)).join(',\n') + '\n]}\n');
