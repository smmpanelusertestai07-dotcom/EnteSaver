// THE BIG MAP FOR THE MATCH SERVER. The game's own file (Unity/Assets/WolfArena/Resources/Art/map/bay/bay.bytes, written by
// tools/map/bay/make_bay.py) holds everything of the map, also what is only seen; the match server needs what a body, a shot
// and a look meet, the nine places, where people land and where things lie. One command, again after every change of the map:
//
//   node LoneWolfArena/tools/match/bay_map.mjs
//
// It writes server/match/src/core/gen/map_bay.js. The walks both sides are held to are then recorded again from the phone's
// own movement (Tests/Core.Rules/Bay/BayWalksTests.cs):
//
//   cd LoneWolfArena/Unity && WA_WRITE_FROM_UNITY=1 dotnet test Dotnet/WolfArena.Core.Rules.Tests/*.csproj --filter "FullyQualifiedName~BayWalks"
//
// THE BOXES are eight single-precision numbers each (centre, half size, yaw, pitch) and then one byte each: the group a box
// goes away with when the water comes (255: it stays). They are written as text (base64): a host without files loads it too.
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const HERE = new URL('../../', import.meta.url);
export const BYTES = fileURLToPath(new URL('Unity/Assets/WolfArena/Resources/Art/map/bay/bay.bytes', HERE));
export const OUT = fileURLToPath(new URL('server/match/src/core/gen/map_bay.js', HERE));

const FORM = { BOX: 0, PRISM: 1, POST: 2, PALM: 3, TREE: 4, WIRE: 8 };
const SOLID = 1, TRUNK = Math.fround(1.6), HALF_PLACE = Math.fround(42.2);

/** bay.bytes read as BayMap.cs reads it (BAY1: nine squares; BAY2: places with their own corners). */
export function readBay(file) {
  const v = new DataView(file.buffer, file.byteOffset, file.byteLength), head = file.toString('latin1', 0, 4);
  if (head !== 'BAY1' && head !== 'BAY2') throw new Error(`not a big map: ${head}`);
  const two = head === 'BAY2';
  let at = 4;
  const u8 = () => v.getUint8(at++), i8 = () => v.getInt8(at++);
  const i32 = () => { at += 4; return v.getInt32(at - 4, true); };
  const f32 = () => { at += 4; return v.getFloat32(at - 4, true); };
  const text = () => { const n = u8(); at += n; return file.toString('utf8', at - n, at); };
  const list = (n, one) => Array.from({ length: n }, one);
  const n = list(two ? 10 : 9, i32);
  const groups = list(n[0], () => [text(), i8(), i8()]);
  const shapes = list(n[1], () => {
    const s = { form: u8(), flags: u8(), layer: u8(), group: u8() };
    at += 4;
    s.c = [f32(), f32(), f32()]; s.h = [f32(), f32(), f32()]; s.yaw = f32(); s.pitch = f32();
    return s;
  });
  const places = list(n[2], () => {
    const p = { name: text(), gate: text(), x: f32(), z: f32(), field: i32() };
    if (two) {
      p.corners = list(4, () => [f32(), f32()]);
      p.turn = f32(); p.gateAt = [f32(), f32()]; p.gateYaw = f32();
    } else {
      const e = HALF_PLACE;
      p.corners = [[p.x - e, p.z - e], [p.x + e, p.z - e], [p.x + e, p.z + e], [p.x - e, p.z + e]];
    }
    if (p.field < 0) p.corners = [];
    return p;
  });
  const landings = list(n[3], () => [f32(), f32(), f32(), f32()]);
  const loot = list(n[4], () => [f32(), f32(), f32(), i32()]);
  at += n[5] * (two ? 32 : 28);                                      // the houses: pictures and stairs, their boxes are shapes
  for (let k = 0; k < n[6]; k++) { at += 30; text(); }               // the signs
  const ways = list(n[7], () => [f32(), f32(), f32()]);
  const edges = list(n[8], () => { at += 4; return [v.getUint16(at - 4, true), v.getUint16(at - 2, true)]; });
  if (two) at += n[9] * 52;                                          // the sheets of water: pictures (the level is a rule)
  if (at !== file.length) throw new Error(`the big map file: ${file.length - at} bytes left over`);
  return { groups, shapes, places, landings, loot, ways, edges };
}

/** What a shape is to a body, a shot and a look (BayShape.Body): null for a thing nothing meets. */
export function bodyOf(s) {
  if (!(s.flags & SOLID) || s.form === FORM.PRISM || s.form === FORM.WIRE) return null;
  if (s.form === FORM.PALM || s.form === FORM.TREE) return { c: [s.c[0], Math.fround(s.c[1] + TRUNK), s.c[2]], h: [s.h[2], TRUNK, s.h[2]], yaw: 0, pitch: 0, group: s.group };
  return { c: s.c, h: s.form === FORM.POST ? [s.h[0], s.h[1], s.h[0]] : s.h, yaw: s.yaw, pitch: s.pitch, group: s.group };
}

/** The text of gen/map_bay.js for this file. */
export function makeModule(file) {
  const m = readBay(file), boxes = m.shapes.map(bodyOf).filter(Boolean);
  const raw = Buffer.alloc(boxes.length * 33);
  boxes.forEach((b, i) => {
    [...b.c, ...b.h, b.yaw, b.pitch].forEach((x, k) => raw.writeFloatLE(x, i * 32 + k * 4));
    raw[boxes.length * 32 + i] = b.group < m.groups.length ? b.group : 255;
  });
  const row = (x) => JSON.stringify(x.map((y) => (typeof y === 'number' ? Number(y.toFixed(4)) : y)));
  const rows = (l) => `[\n${l.map((x) => `    ${row(x)},\n`).join('')}  ]`;
  const nine = m.places.filter((p) => p.field >= 0).sort((a, b) => a.field - b.field);
  return `// GENERATED from the game's own big map by tools/match/bay_map.mjs. Do not edit: change the map there and run it again.
export default {
  map: 3,
  map_name: 'MONSOON BAY',
  // the file it was made of (the first bytes of its SHA-256): the walks both sides are held to name it too
  of: '${createHash('sha256').update(file).digest('hex').slice(0, 16)}',
  // the nine places by their field: name, then the four corners of the crest of its wall (x, z), clockwise from the north-west
  places: ${rows(nine.map((p) => [p.name, ...p.corners.flat()]))},
  // what goes away with the water: kind, the place or places it belongs to (-1: none)
  groups: ${rows(m.groups)},
  // x, y, z, yaw
  landings: ${rows(m.landings)},
  // x, y, z, worth (1 a ground floor, 2 upstairs, 3 the keep)
  loot: ${rows(m.loot)},
  count: ${boxes.length},
  boxes:
${raw.toString('base64').match(/.{1,180}/g).map((s, i, a) => `    '${s}'${i < a.length - 1 ? ' +' : ','}\n`).join('')}};
`;
}

if (process.argv[1] && import.meta.url === new URL(`file://${process.argv[1]}`).href) {
  const text = makeModule(readFileSync(BYTES));
  writeFileSync(OUT, text);
  console.log(`${OUT.split('/').slice(-3).join('/')}: ${text.length} bytes`);
}
