// The big map as a match is played on it (gen/map_bay.js, made by tools/match/bay_map.mjs from the game's own file): its
// boxes for world.js, the nine places behind their walls, where people land and where things lie. The numbers are the
// phone's own, to the last place: Unity Core.Rules/Bay/BayMap.cs (the boxes' axes), BayPlaces.cs (which place a point lies in).
import BAY from '../gen/map_bay.js';
import { contactsSingle } from './contacts.js';

const F = Math.fround;

export const BAY_MAP = BAY.map;
/** A region of the map: a place 0 .. 8, the canals between the places, the river round them. */
export const FIELDS = 9, CANALS = 9, RIVER = 10;

/** The boxes: centre, half size, their own three axes in single precision (BayShape.Axes), the group each goes away with (255: none). */
function boxesOf(text, count) {
  const raw = atob(text), bytes = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  const v = new DataView(bytes.buffer), boxes = [];
  for (let i = 0; i < count; i++) {
    const n = (k) => v.getFloat32(i * 32 + k * 4, true);
    const yaw = n(6), pitch = n(7), cy = F(Math.cos(yaw)), sy = F(Math.sin(yaw)), cp = F(Math.cos(pitch)), sp = F(Math.sin(pitch));
    boxes.push({
      c: [n(0), n(1), n(2)], h: [n(3), n(4), n(5)],
      ax: [F(cy * cp), sp, F(-sy * cp)], ay: [F(-cy * sp), cp, F(sy * sp)], az: [sy, 0, cy],
      group: bytes[count * 32 + i],
    });
  }
  return boxes;
}

// (unpacked when the first match asks for them: a server that only starts pays nothing for this map)
let unpacked = null;
const boxes = () => (unpacked ??= boxesOf(BAY.boxes, BAY.count));

// every group with its boxes, for the moment it goes away
const groups = BAY.groups.map(([kind, a, b], g) => {
  let own = null;
  return { kind, a, b, get boxes() { return (own ??= boxes().flatMap((o, i) => (g > 0 && o.group === g ? [i] : []))); } };
});
const places = BAY.places.map(([name, ...c]) => ({ name, corners: [[c[0], c[1]], [c[2], c[3]], [c[4], c[5]], [c[6], c[7]]] }));

/** What world.js and rules.js read of a map; the hall's own words (its two starts, its circle) have no meaning here. */
export const BAY_WORLD = {
  map: BAY.map, map_name: BAY.map_name, of: BAY.of, get boxes() { return boxes(); }, barriers: [], steps: [], map_rect: [-200, -200, 400, 400],
  zone_center: [0, 0, 0], zone_start_radius: 600, obstacles: [], constants: { HX: 200, HZ: 200 },
  contacts: contactsSingle,                                                    // (200 m from the middle single and double differ)
  places, groups,
  landings: BAY.landings.map(([x, y, z, yaw]) => ({ x, y, z, yaw })),
  loot: BAY.loot.map(([x, y, z, worth]) => ({ x, y, z, worth })),
};

/** The place 0 .. 8 whose walls a point lies in (within the crest of its wall), else -1. */
export function fieldAt(x, z) {
  for (let f = 0; f < places.length; f++) {
    const q = places[f].corners;
    let inside = true;
    for (let k = 0; k < 4 && inside; k++) {
      const a = q[k], b = q[(k + 1) & 3];
      inside = (b[0] - a[0]) * (z - a[1]) - (b[1] - a[1]) * (x - a[0]) >= 0;
    }
    if (inside) return f;
  }
  return -1;
}

// round all nine: place and corner (0 north-west, 1 north-east, 2 south-east, 3 south-west), clockwise
const ROUND = [0, 0, 0, 1, 1, 0, 1, 1, 2, 0, 2, 1, 2, 2, 5, 1, 5, 2, 8, 1, 8, 2, 8, 3, 7, 2, 7, 3, 6, 2, 6, 3, 6, 0, 3, 3, 3, 0, 0, 3];
const OUTLINE = Array.from({ length: ROUND.length / 2 }, (_, i) => places[ROUND[2 * i]].corners[ROUND[2 * i + 1]]);

/** The region a point lies in: its place, else inside the line round all nine the canals, else the river. */
export function regionAt(x, z) {
  const f = fieldAt(x, z);
  if (f >= 0) return f;
  let inside = false;
  for (let i = 0, j = OUTLINE.length - 1; i < OUTLINE.length; j = i++) {
    const a = OUTLINE[i], b = OUTLINE[j];
    if ((a[1] > z) !== (b[1] > z) && x < ((b[0] - a[0]) * (z - a[1])) / (b[1] - a[1]) + a[0]) inside = !inside;
  }
  return inside ? CANALS : RIVER;
}
