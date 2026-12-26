// WHICH MAP A MATCH IS PLAYED ON (design/MATCH_SERVER.txt MATCHMAKING: THE MAP). A map is its number,
// the one WELCOME tells the phones (codec.js 'map'); its boxes are rules.js MAPS's here and the
// game's own on a phone (Unity: Core.Rules.Map.Maps). A phone's ask says which maps its game has;
// one that says nothing has the first arena alone. A match is only ever played on a map that every
// phone in it has: the first such map of its mode's list.
import { MODE } from './codec.js';

export const FIRST_MAP = 1;              // CARGO CAGE: every phone has it
export const MAPS_MAX = 16;              // maps in an ask's list, at most

/** Each mode's maps, the one it is played on first; the next ones are for phones that have not got it. */
export const MAPS_OF_MODE = {
  [MODE.SOLO]: [FIRST_MAP],
  [MODE.DUO]: [FIRST_MAP],
  [MODE.SQUAD]: [FIRST_MAP],
  [MODE.BR]: [FIRST_MAP],
};

/** An ask's list of the maps its phone has (1 to 255 each): undefined when it is not one; absent: the first arena alone. */
export function mapList(v) {
  if (v == null) return [FIRST_MAP];
  if (!Array.isArray(v) || v.length > MAPS_MAX || !v.every((x) => Number.isInteger(x) && x >= 1 && x <= 255)) return undefined;
  return [...new Set(v)];
}

/** The first map of `list` that every one of `phones` (each one's maps) has; none: the first arena. */
export function mapFor(list, phones) {
  return (list ?? []).find((id) => phones.every((maps) => maps.includes(id))) ?? FIRST_MAP;
}
