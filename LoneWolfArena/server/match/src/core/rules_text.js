// A room's rules as the game writes them in one line of text (room_rules.gd text() and parse()):
// JSON [TEXT_V, rounds, ammo, walls, frags, throw, hp, speed, jump, gun, gun_id, zone, aim, name]
// and, when the host picked another map than the first arena, that map's number (maps.js) after them.
// A paid challenge keeps its rules so (wa-api's challenges.rules) and a custom room's owner sends
// them so; the room sanitizes what this gives (rules.js sanitizeRules). No imports: wa-api reads it.
export const RULES_TEXT_V = 1;
export const RULES_TEXT_MAX = 400;
const KEYS = ['rounds', 'ammo', 'walls', 'frags', 'throw', 'hp', 'speed', 'jump', 'gun', 'gun_id', 'zone', 'aim', 'name'];

/** The rules of a text() line, or {} when it is not one (free text, too long, another layout). */
export function rulesOfText(t) {
  if (typeof t !== 'string' || t.length > RULES_TEXT_MAX || !t.startsWith('[')) return {};
  let a;
  try {
    a = JSON.parse(t);
  } catch {
    return {};
  }
  if (!Array.isArray(a) || a.length < KEYS.length + 1 || typeof a[0] !== 'number' || Math.trunc(a[0]) !== RULES_TEXT_V) return {};
  const out = {};
  KEYS.forEach((k, i) => {
    const v = a[i + 1];
    if (v === null || ['number', 'boolean', 'string'].includes(typeof v)) out[k] = v;
  });
  const map = a[KEYS.length + 1];
  if (Number.isInteger(map) && map > 1 && map <= 255) out.map = map;
  return out;
}
