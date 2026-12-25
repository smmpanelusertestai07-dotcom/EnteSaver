// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/aim_rig.mjs. WHERE THE ROOM SHOOTS FROM: the match
// server's own camera rig (server/match/src/core/combat.js aimRig: "player.gd's rig at rest"), read only and imported
// by relative path as predict_vectors.mjs does, for every stance x hold x pitch x recoil, in the open and with a wall
// close behind, at the right shoulder or overhead. Tests/Game.Online/OnlineCameraTests.cs holds the phone's online
// camera (Game/Online/OnlineCamera.cs) to it: the crosshair must lie on the room's line, or shots miss it.
//
//   node LoneWolfArena/Unity/Goldens/Match/aim_rig.mjs > LoneWolfArena/Unity/Goldens/Match/aim_rig.json
//
// THE FILE. pitch_min, pitch_max: the aim's limits, degrees. worlds[]: {name, boxes: [centre x, y, z, half x, y, z]}
// (axis-aligned boxes; Godot's space: -Z is forward at yaw 0). row_fields names rows[]'s columns, a row for each case:
//   world       the index in worlds[]
//   stance      0 standing, 1 crouched, 2 lying (settled: the stance's change is over)
//   gun         the protocol's weapon index
//   ads         1 while aiming down the sight (a sniper: through the scope)
//   x, y, z     the feet
//   yaw, pitch  the aim, degrees (before the limits)
//   recoil_pitch, recoil_yaw   the room's recoil, degrees
//   camera      cx, cy, cz: the rig's camera
//   from        ox, oy, oz: where the shot's ray starts (on the camera's line, level with the eye)
//   dir         dx, dy, dz: the shot's line
//   scoped      1 in a sniper scope
// change_fields names changes[]'s columns, a row for each tick of a fighter who changes his stance in the open, from the tick
// he changes it on: gun, ads as above; was, stance: from which to which; tick: 1, 2, ..; eye: how high he looks and shoots
// from then (YOUR STATE's, in m), on its way from the one stance's height to the other's; the feet; yaw, pitch; camera, from
// and dir as above.
// Numbers are rounded to 1e-6 (m, or of the unit vector). No randomness: the same file every run.
import { World } from '../../../server/match/src/core/world.js';
import { Mover, setStance, easeEye, stepMove, DT } from '../../../server/match/src/core/motion.js';
import * as C from '../../../server/match/src/core/combat.js';
import { WEAPON_IDS, FIGHTER, PLAYER } from '../../../server/match/src/core/gen/weapons.js';

const DEG = Math.PI / 180;
const FLOOR = [0, -0.5, 0, 200, 0.5, 200];
// (yaw 0: the camera hangs toward +Z behind the fighter at the origin, the shoulder toward +X)
const WORLDS = [
  { name: 'open', boxes: [FLOOR] },
  { name: 'wall behind', boxes: [FLOOR, [0, 2, 1.7, 6, 2, 0.5]] },          // its face 1.2 m behind the feet
  { name: 'wall at the right', boxes: [FLOOR, [1.0, 2, 0, 0.5, 2, 6]] },    // its face 0.5 m right of the feet
  { name: 'low roof', boxes: [FLOOR, [0, 2.4, 0, 6, 0.5, 6]] },             // its underside 1.9 m over the floor
];
const HOLDS = [['ar', 0], ['ar', 1], ['sks', 1], ['sniper', 0], ['sniper', 1]];
const PITCHES = [-60, -25, 0, 12, 40, 75];                                  // (75: past the limit)
const RECOILS = [[0, 0], [2.4, -0.35], [7.5, 0.9]];
const YAWS = [0, 20];

const num = (v) => Math.round(v * 1e6) / 1e6 + 0;
const rows = [];
const rig = C.newRig();
WORLDS.forEach((w, world) => {
  const boxes = w.boxes.map((b) => ({ c: b.slice(0, 3), h: b.slice(3), ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] }));
  const at = new World({ boxes, barriers: [], map_rect: [-200, -200, 400, 400] }, 4);
  const mover = new Mover(at);
  for (const stance of [0, 1, 2]) {
    for (const [gun, ads] of HOLDS) {
      const f = new C.Fighter(0, 0);
      f.gunId = WEAPON_IDS.indexOf(gun);
      C.resetForRound(f, 0, 0, 0, 0, FIGHTER.MAX_HP);
      f.holdFire = false; f.frozen = false;
      if (stance) setStance(mover, f.m, C.N, stance);
      for (let i = 0; i < 2 / DT; i++) { easeEye(f.m, C.N); stepMove(mover, f.m, C.N); }     // it settles on the floor in the stance
      f.ads = f.m.ads = ads === 1;
      for (const yaw of YAWS) for (const pitch of PITCHES) for (const [rp, ry] of RECOILS) {
        f.m.yaw = yaw * DEG; f.pitch = pitch * DEG;
        f.recoilPitch = rp; f.recoilYaw = ry;
        C.aimRig(at, f, rig);
        const b = f.m.body;
        if (f.m.stance !== stance) throw new Error(`${w.name}: the body did not take stance ${stance}`);
        rows.push([world, stance, f.gunId, ads, b.x, b.y, b.z, yaw, pitch, rp, ry, rig.cx, rig.cy, rig.cz,
          rig.ox, rig.oy, rig.oz, rig.dx, rig.dy, rig.dz, rig.scoped ? 1 : 0].map(num));
      }
    }
  }
});
const changes = [];
{
  const at = new World({ boxes: [{ c: FLOOR.slice(0, 3), h: FLOOR.slice(3), ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] }], barriers: [], map_rect: [-200, -200, 400, 400] }, 4);
  const mover = new Mover(at);
  for (const [gun, ads] of [['smg', 0], ['ar', 1], ['sniper', 1]]) for (const pitch of [0, -12]) {
    const f = new C.Fighter(0, 0);
    f.gunId = WEAPON_IDS.indexOf(gun);
    C.resetForRound(f, 0, 0, 0, 20 * DEG, FIGHTER.MAX_HP);
    f.holdFire = false; f.frozen = false;
    f.ads = f.m.ads = ads === 1;
    f.pitch = pitch * DEG;
    for (let i = 0; i < 30; i++) stepMove(mover, f.m, C.N);
    for (const [was, stance] of [[0, 1], [1, 0], [0, 2], [2, 1], [1, 2], [2, 0]]) {
      if (f.m.stance !== was || !setStance(mover, f.m, C.N, stance)) throw new Error(`no change ${was} to ${stance}`);
      for (let tick = 1; tick <= 30; tick++) {
        C.beginStep(f, DT);
        C.aimRig(at, f, rig);
        const b = f.m.body;
        changes.push([f.gunId, ads, was, stance, tick, f.m.eye, b.x, b.y, b.z, 20, pitch, rig.cx, rig.cy, rig.cz,
          rig.ox, rig.oy, rig.oz, rig.dx, rig.dy, rig.dz].map(num));
        stepMove(mover, f.m, C.N);
      }
    }
  }
}
const head = {
  what: 'the room\'s camera rig (where a shot starts and where it goes) for the phone\'s online camera to match',
  made: 'node LoneWolfArena/Unity/Goldens/Match/aim_rig.mjs (server/match/src/core/combat.js aimRig)',
  pitch_min: PLAYER.PITCH_MIN,
  pitch_max: PLAYER.PITCH_MAX,
  worlds: WORLDS,
  row_fields: ['world', 'stance', 'gun', 'ads', 'x', 'y', 'z', 'yaw', 'pitch', 'recoil_pitch', 'recoil_yaw',
    'cx', 'cy', 'cz', 'ox', 'oy', 'oz', 'dx', 'dy', 'dz', 'scoped'],
  change_fields: ['gun', 'ads', 'was', 'stance', 'tick', 'eye', 'x', 'y', 'z', 'yaw', 'pitch', 'cx', 'cy', 'cz',
    'ox', 'oy', 'oz', 'dx', 'dy', 'dz'],
};
process.stdout.write(JSON.stringify(head).slice(0, -1) + ',"rows":[\n' + rows.map((r) => JSON.stringify(r)).join(',\n')
  + '\n],"changes":[\n' + changes.map((r) => JSON.stringify(r)).join(',\n') + '\n]}\n');
