// WHAT LIES ON THE GROUND of the big map: drawn from the room's own random numbers by each place's share and each spot's worth
// (a ground floor, upstairs, the keep), the shares and lists of the phone's own (Core.Rules/Bay/BayLoot.cs). Who walks over a
// thing and needs it has it; a second gun, and another one for his own, only when he asks. The room alone decides who took what.
import { BAY_WORLD, FIELDS, fieldAt } from './map.js';
import { ARMOUR, WEAPONS, WEAPON_IDS } from '../gen/weapons.js';

export const KIND = { GUN: 0, ROUNDS: 1, MEDKIT: 2, WALL: 3, GRENADE: 4, VEST: 5, HELMET: 6 };
export const CARRY = { medkits: 3, walls: 3, frags: 2 };                   // what one man carries (rounds: each gun's own reserve)
export const ROUNDS_MAGS = 2;                                              // a box of rounds: so many magazines for each of his guns
/** The share of a hit a vest and a helmet of each level keep off (none, 1, 2: the hall's own). */
export const VEST = [0, 0.18, ARMOUR.VEST_REDUCTION], HELMET = [0, 0.24, ARMOUR.HELMET_REDUCTION];
export const REACH = 1.35, LIST = 2.2, HIGH = 1.4;                         // m: walking over it; a gun he may change for; up and down
export const THINGS_MAX = 640;
// guns, rounds, med kits, walls, grenades, vests, helmets: the middle place, one beside it, a corner, all the river's land
const SHARE = [[4, 8, 4, 3, 3, 3, 3], [3, 6, 3, 2, 2, 2, 2], [2, 4, 2, 1, 1, 2, 2], [8, 12, 6, 0, 0, 3, 3]];
const ids = (list) => list.map((id) => WEAPON_IDS.indexOf(id));
const PLAIN = ids(['smg', 'ar', 'sg', 'm1917', 'bizon']);
const GOOD = ids(['ak', 'ar', 'sks', 'lever', 'pistol', 'bizon']);
const BEST = ids(['groza', 'sniper', 'kar98k', 'ak']);

export class BayLoot {
  constructor(rng, map = BAY_WORLD) {
    this.rng = rng;
    /** By their number: {id, kind, gun, ammo, reserve, count (of a vest or helmet: its level, 1 or 2), x, y, z, not (the slot
     *  that just put it down), v} or null. */
    this.things = [];
    this.v = 0;                                    // one up with each change
    const spots = Array.from({ length: FIELDS + 1 }, () => []);
    for (const s of map.loot) { const f = fieldAt(s.x, s.z); spots[f < 0 ? FIELDS : f].push(s); }
    spots.forEach((free, f) => {
      for (let i = free.length - 1; i > 0; i--) {
        const j = rng.int(i + 1);
        [free[i], free[j]] = [free[j], free[i]];
      }
      const share = SHARE[f === FIELDS ? 3 : f === 4 ? 0 : f % 2 === 1 ? 1 : 2], keep = free.findIndex((s) => s.worth === 3);
      if (keep >= 0) {                             // the crate on the keep: a gun of the best, its rounds beside it
        this._lay(free[keep], KIND.GUN, 0);
        this._lay(free[keep], KIND.ROUNDS, 0.7);
        free.splice(keep, 1);
      }
      let next = 0;
      share.forEach((many, kind) => {
        for (let n = 0; n < many && free.length > 0; n++) {
          const s = free[next++ % free.length];
          this._lay(s, kind, next > free.length ? 0.8 : 0);
        }
      });
    });
  }

  _lay(s, kind, beside) {
    const a = this.rng.next() * 2 * Math.PI, t = { kind, count: 1, x: s.x + Math.cos(a) * beside, y: s.y, z: s.z + Math.sin(a) * beside };
    if (kind === KIND.GUN) {
      const of = s.worth >= 3 ? BEST : s.worth === 2 || this.rng.next() < 0.25 ? GOOD : PLAIN;
      t.gun = of[this.rng.int(of.length)];
      t.ammo = t.reserve = WEAPONS[t.gun].mag;
    } else if (kind === KIND.VEST || kind === KIND.HELMET) t.count = s.worth >= 3 || this.rng.next() < (s.worth === 2 ? 0.6 : 0.2) ? 2 : 1;
    this.put(t);
  }

  /** Lays a thing down; its number, or -1 when there is no room for one more. */
  put({ kind, gun = 255, ammo = 0, reserve = 0, count = 1, x, y, z, not = -1 }) {
    let id = this.things.indexOf(null);
    if (id < 0) id = this.things.length;
    if (id >= THINGS_MAX) return -1;
    this.things[id] = { id, kind, gun, ammo, reserve, count, x, y, z, not, v: ++this.v };
    return id;
  }

  take(t) {
    this.things[t.id] = null;
    this.v++;
  }

  /** Whether a thing is within r of a man's feet. */
  static within(t, b, r) {
    const dx = t.x - b.x, dz = t.z - b.z, dy = t.y - b.y;
    return dy > -HIGH && dy < HIGH && dx * dx + dz * dz < r * r;
  }
}
