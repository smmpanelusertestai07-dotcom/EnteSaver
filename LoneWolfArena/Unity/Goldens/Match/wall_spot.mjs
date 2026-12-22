// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/wall_spot.mjs. WHERE THE ROOM PUTS A SHIELD WALL DOWN (WALL,
// design/MATCH_SERVER.txt KIT AND ITEMS): the match server's own ghostSpot (server/match/src/core/combat.js), read only
// and imported by relative path as aim_rig.mjs does, for the ghost of the wall in hand on the phone to stand there
// (Net.Protocol/Match/MatchWallSpot.cs: Tests/Net.Protocol/Match/MatchWallSpotTests.cs). The wall itself stands on the
// WALL event's grid of 1/64 m beside it (wallSpot; server/match/test/wall_wire.test.mjs holds it to a step of the grid).
//
//   node LoneWolfArena/Unity/Goldens/Match/wall_spot.mjs > LoneWolfArena/Unity/Goldens/Match/wall_spot.json
//
// THE FILE. worlds: what stands near the thrower; others: the fighters near it, one list a case: [stance, x, y, z, yaw,
// lies (the way its lying body lies), alive]; rows in row_fields' order: the thrower at (x, y, z) (radians, metres,
// Godot's space), `lies` the way its lying body lies, `open` how far the room's ray along the aim runs free 1 m over its
// feet (the map and the shield walls; 9: farther than any wall goes), then the spot: put 1 or 0 (none), its place, its
// yaw. No randomness: the same file every run.
import { World } from '../../../server/match/src/core/world.js';
import { Mover, setStance } from '../../../server/match/src/core/motion.js';
import { initBody } from '../../../server/match/src/core/bodies.js';
import { LAYER_WORLD, LAYER_SHIELD } from '../../../server/match/src/core/world.js';
import * as C from '../../../server/match/src/core/combat.js';
import { FIGHTER, SHIELD } from '../../../server/match/src/core/gen/weapons.js';

const DEG = Math.PI / 180;
const FLOOR = [0, -0.5, 0, 200, 0.5, 200];
// (yaw 0 looks toward -Z)
const WORLDS = [
  { name: 'open', boxes: [FLOOR] },
  { name: 'a wall 2 m ahead', boxes: [FLOOR, [0, 2, -2.5, 6, 2, 0.5]] },
  { name: 'a wall close ahead', boxes: [FLOOR, [0, 2, -1.3, 6, 2, 0.5]] },
  { name: 'a low box ahead', boxes: [FLOOR, [0, 0.4, -2.0, 1, 0.4, 0.5]] },
  { name: 'a shield wall ahead', boxes: [FLOOR], shield: [0.4, 0, -2.6, 0.3] },
];
// [stance, x, y, z, yaw, lies, alive]
const OTHERS = [
  [],
  [[0, 0.2, 0, -1.9, 0, 0, 1]],                                   // one ahead
  [[0, 0.1, 0, -1.0, 0, 0, 1]],                                   // one right in front
  [[1, 1.9, 0, -2.0, 1, 0, 1]],                                   // one at the wall's end
  [[2, -0.8, 0, -2.4, 0.5, 1.4, 1]],                              // one lying across
  [[0, 0.2, 2.1, -1.9, 0, 0, 1]],                                 // one above the wall's top
  [[0, 0.2, 0, -1.9, 0, 0, 0], [0, 0, 0, 1.2, 0, 0, 1]],           // one out, one behind
];
const PITCHES = [-60, -25, 0, 12, 40, 75];                          // (75: past the limit)
const YAWS = [0, 25, 170];
const LIES = [0, 100, 180];                                         // a lying body's turn off the aim

const num = (v) => Math.round(v * 1e6) / 1e6 + 0;
const LAYERS = LAYER_WORLD | LAYER_SHIELD, OPEN = 9;

function fighter(mover, slot, stance, x, y, z, yaw, lies) {
  const f = new C.Fighter(slot, slot);
  C.resetForRound(f, x, y, z, yaw, FIGHTER.MAX_HP);
  initBody(f.m, slot);
  f.holdFire = false; f.frozen = false;
  if (stance && !setStance(mover, f.m, C.N, stance)) throw new Error('no room for stance ' + stance);
  f.m.bodyYaw = lies;
  return f;
}

const rows = [], hit = {}, out = {};
WORLDS.forEach((w, world) => {
  const boxes = w.boxes.map((b) => ({ c: b.slice(0, 3), h: b.slice(3), ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] }));
  const at = new World({ boxes, barriers: [], map_rect: [-200, -200, 400, 400] }, 4);
  const mover = new Mover(at);
  if (w.shield) at.addWall(...w.shield, SHIELD);
  OTHERS.forEach((list, others) => {
    const solids = list.map(([s, x, y, z, yaw, lies, alive], k) => {
      const o = fighter(mover, k + 1, s, x, y, z, yaw, lies);
      o.m.alive = alive === 1;
      return o.m;
    });
    for (const stance of [0, 1, 2]) for (const turn of stance === 2 ? LIES : [0]) for (const yaw of YAWS) for (const pitch of PITCHES) {
      const lies = (yaw + turn) * DEG;
      const f = fighter(mover, 0, stance, 0.1, 0, 0.2, 0, lies);
      f.m.yaw = yaw * DEG; f.pitch = pitch * DEG;
      const b = f.m.body;
      const open = at.raycast(b.x, b.y + 1, b.z, -Math.sin(f.m.yaw), 0, -Math.cos(f.m.yaw), OPEN, LAYERS, hit) ? hit.t : OPEN;
      const spot = C.ghostSpot(at, f, out, [f.m, ...solids]);
      rows.push([world, others, stance, b.x, b.y, b.z, f.m.yaw, f.pitch, lies, open,
        ...(spot ? [1, spot.x, spot.y, spot.z, spot.yaw] : [0, 0, 0, 0, 0])].map(num));
    }
  });
});
const head = {
  what: 'where the room puts a shield wall down, for the ghost of the wall in hand on the phone to match',
  made: 'node LoneWolfArena/Unity/Goldens/Match/wall_spot.mjs (server/match/src/core/combat.js ghostSpot)',
  worlds: WORLDS,
  others: OTHERS,
  row_fields: ['world', 'others', 'stance', 'x', 'y', 'z', 'yaw', 'pitch', 'lies', 'open', 'put', 'px', 'py', 'pz', 'pyaw'],
};
process.stdout.write(JSON.stringify(head).slice(0, -1) + ',"rows":[\n' + rows.map((r) => JSON.stringify(r)).join(',\n') + '\n]}\n');
