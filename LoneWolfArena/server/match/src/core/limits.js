// THE HIDDEN NUMBERS of a match host (design/MATCH_SERVER.txt LIMITS and ANTI-CHEAT c; server
// README.txt THE HIDDEN NUMBERS): the optional secret ROOM_LIMITS (the Cloudflare host: a Worker
// secret of wa-match; the Node host: the environment variable of that name), JSON. Each key is
// optional: a key that is missing, not a number or out of its range below keeps the code's own value
// (room.js LIMITS, measures.js MEASURE: the numbers in the public repository, which a host without
// the secret uses). Never in wrangler.toml [vars]: the repository is public. The ranges keep an
// honest phone safe whatever is set (LIMITS: it sends at most about 33 messages a second and a 10 s
// network freeze releases at most 330 at once); inside them, check new values on the cloud phones
// and in the local match stack first.
//
// ROOM_LIMITS {                                                range          (the code's own value)
//   BUCKET_RATE    messages a second per socket                40 .. 1000     (80)
//   BUCKET_DEPTH   the bucket's depth                          340 .. 10000   (400)
//   FLOOD          messages dropped within WINDOW_S: KICK FLOOD 20 .. 10000   (160)
//   WINDOW_S       seconds                                     5 .. 60        (10)
//   BAD_TICKS      early or duplicate input ticks within WINDOW_S: the line is closed (KICK IDLE; no
//                  report, the phone comes back)               60 .. 10000    (240)
//   BAD_VALUES     input ticks with impossible values in a match: KICK IMPOSSIBLE
//                                                              5 .. 1000      (30)
//   MEASURE {      the aim measures (measures.js), in ticks (1/60 s), degrees and metres
//     ENC_GAP 30..300 (60), ENC_OFF 3..45 deg (10), REACT_WINDOW 30..180 (60), FAST 4..12 (9),
//     SNAP_TURN 5..60 deg (15), SNAP_ON 0.5..5 deg (1.5), SNAP_OFF 6..45 deg (10),
//     SNAP_STILL 1..20 deg (5), STILL_TICKS 2..12 (6), RANGE_M 20..150 (40),
//     RANGE_CONE 0.5..10 deg (3), BODY_R 0.2..0.8 m (0.45)
//   }
// }
import { LIMITS } from './room.js';
import { MEASURE } from './measures.js';

const DEG = Math.PI / 180;

// [key, lowest, highest, whole number]
const ROOM_KEYS = [
  ['BUCKET_RATE', 40, 1000, false],
  ['BUCKET_DEPTH', 340, 10000, true],
  ['FLOOD', 20, 10000, true],
  ['WINDOW_S', 5, 60, true],
  ['BAD_TICKS', 60, 10000, true],
  ['BAD_VALUES', 5, 1000, true],
];
// [key, lowest, highest, whole number, the unit's factor to the code's (degrees -> radians)]
const MEASURE_KEYS = [
  ['ENC_GAP', 30, 300, true, 1],
  ['ENC_OFF', 3, 45, false, DEG],
  ['REACT_WINDOW', 30, 180, true, 1],
  ['FAST', 4, 12, true, 1],
  ['SNAP_TURN', 5, 60, false, DEG],
  ['SNAP_ON', 0.5, 5, false, DEG],
  ['SNAP_OFF', 6, 45, false, DEG],
  ['SNAP_STILL', 1, 20, false, DEG],
  ['STILL_TICKS', 2, 12, true, 1],
  ['RANGE_M', 20, 150, false, 1],
  ['RANGE_CONE', 0.5, 10, false, DEG],
  ['BODY_R', 0.2, 0.8, false, 1],
];

const inRange = (v, lo, hi, whole) => typeof v === 'number' && Number.isFinite(v) && v >= lo && v <= hi && (!whole || Number.isInteger(v));
const isObj = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);

/** The code's own numbers (what a host without ROOM_LIMITS uses). */
export const ROOM_DEFAULTS = Object.freeze({
  room: Object.freeze(Object.fromEntries(ROOM_KEYS.map(([k]) => [k, LIMITS[k]]))),
  measure: Object.freeze({ ...MEASURE }),
  ignored: Object.freeze([]),
});

/**
 * ROOM_LIMITS as a host uses it: {room: the six LIMITS keys, measure: every MEASURE key (in the
 * code's units), ignored: the names of the keys not used ('json' when the text is not a JSON
 * object)}. Never throws; missing text: the defaults.
 */
export function roomLimitsOf(text) {
  if (text === undefined || text === null || text === '') return ROOM_DEFAULTS;
  let j = null;
  if (typeof text === 'string' && text.length <= 4096) {
    try {
      j = JSON.parse(text);
    } catch {
      j = null;
    }
  }
  if (!isObj(j)) return Object.freeze({ ...ROOM_DEFAULTS, ignored: Object.freeze(['json']) });
  const ignored = [];
  const room = { ...ROOM_DEFAULTS.room };
  for (const [k, lo, hi, whole] of ROOM_KEYS) {
    if (j[k] === undefined) continue;
    if (inRange(j[k], lo, hi, whole)) room[k] = j[k];
    else ignored.push(k);
  }
  const measure = { ...MEASURE };
  const m = j.MEASURE;
  if (m !== undefined && !isObj(m)) ignored.push('MEASURE');
  for (const [k, lo, hi, whole, unit] of isObj(m) ? MEASURE_KEYS : []) {
    if (m[k] === undefined) continue;
    if (inRange(m[k], lo, hi, whole)) measure[k] = m[k] * unit;
    else ignored.push(`MEASURE.${k}`);
  }
  for (const k of isObj(m) ? Object.keys(m) : []) if (!MEASURE_KEYS.some(([x]) => x === k)) ignored.push(`MEASURE.${k}`);
  for (const k of Object.keys(j)) if (k !== 'MEASURE' && !ROOM_KEYS.some(([x]) => x === k)) ignored.push(k);
  return Object.freeze({ room: Object.freeze(room), measure: Object.freeze(measure), ignored: Object.freeze(ignored) });
}

let memo = null; // [text, limits]: a secret does not change while an isolate lives

/**
 * roomLimitsOf, worked out once per text; the keys not used are logged once, by name only (never a
 * value), with the host's log (src/core has no console of its own).
 */
export function roomLimits(text, log = () => {}) {
  if (memo && memo[0] === text) return memo[1];
  const l = roomLimitsOf(text);
  if (l.ignored.length) log(`wa-match: ROOM_LIMITS: ${l.ignored.join(', ')} not used (the code's own values instead)`);
  memo = [text, l];
  return l;
}
