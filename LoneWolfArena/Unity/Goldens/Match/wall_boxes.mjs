// Unity port, tests only: LoneWolfArena/Unity/Goldens/Match/wall_boxes.mjs. THE BOXES OF A SHIELD WALL THE ROOM TOLD OF:
// the match server's own world (server/match/src/core/world.js addWall, read only, imported by relative path) with walls
// where WALL events say they stand (design/MATCH_SERVER.txt EVENTS: pos16 x, y, z, yaw16), box by box, for the phone's
// prediction to walk against the very same ones: a run at a wall's corner goes past it on the same side in both
// (Net.Protocol/Match/MatchPrediction.cs WallUp: Tests/Net.Protocol/Match/MatchWallBoxesTests.cs).
//
//   node LoneWolfArena/Unity/Goldens/Match/wall_boxes.mjs > LoneWolfArena/Unity/Goldens/Match/wall_boxes.json
//
// THE FILE. half: every box's half size. rows: the event's x, y, z, yaw as they are on the wire, then for each of the three
// boxes (from the wall's -X end) its centre x, y, z, its X axis' x and z and its Z axis' x and z (their y is 0; the Y axis is
// (0, 1, 0)): single precision, every digit. A seeded generator places the walls: the same file every run.
import { World, BOX, BOX_STRIDE } from '../../../server/match/src/core/world.js';
import { q } from '../../../server/match/src/core/codec.js';
import { SHIELD } from '../../../server/match/src/core/gen/weapons.js';

const WALLS = 120;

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

const r = rng(20261222), rows = [];
const FLOOR = { c: [0, -0.5, 0], h: [60, 0.5, 60], ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] };
const world = new World({ boxes: [FLOOR], barriers: [], map_rect: [-60, -60, 120, 120] }, 1);
let half = null;
for (let i = 0; i < WALLS; i++) {
  // on the map and beyond; the first ones along the axes
  const x = Math.floor((r() * 2 - 1) * 64 * 40), y = i % 3 ? 0 : Math.floor(r() * 64 * 6), z = Math.floor((r() * 2 - 1) * 64 * 40);
  const yaw = i < 8 ? i * 8192 : Math.floor(r() * 65536);
  const slot = world.addWall(q.posOf16(x), q.posOf16(y), q.posOf16(z), q.yawOf16(yaw), SHIELD), row = [x, y, z, yaw];
  for (let k = 0; k < 3; k++) {
    const o = (world.wallFirst + slot * 3 + k) * BOX_STRIDE, d = world.data;
    row.push(d[o + BOX.CX], d[o + BOX.CX + 1], d[o + BOX.CX + 2], d[o + BOX.AX], d[o + BOX.AX + 2], d[o + BOX.AZ], d[o + BOX.AZ + 2]);
    half ??= [...d.subarray(o + BOX.HX, o + BOX.HX + 3)];
  }
  world.removeWall(slot);
  rows.push(row.map((v) => v + 0));
}
const head = {
  what: 'the three boxes of a shield wall in the room, from the values of its WALL event, for the phone\'s to match',
  made: 'node LoneWolfArena/Unity/Goldens/Match/wall_boxes.mjs (server/match/src/core/world.js addWall)',
  half,
  row_fields: ['x', 'y', 'z', 'yaw', '3 x (cx, cy, cz, xx, xz, zx, zz)'],
};
process.stdout.write(JSON.stringify(head).slice(0, -1) + ',"rows":[\n' + rows.map((x) => JSON.stringify(x)).join(',\n') + '\n]}\n');
