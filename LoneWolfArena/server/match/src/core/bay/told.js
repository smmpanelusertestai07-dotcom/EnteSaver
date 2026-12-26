// WHAT A PHONE IS TOLD on the big map (room.js asks here): of the people only those it could see (within SIGHT_M with a clear
// line: room.js _sight), the nearest CROWD of them; of the things only those within THINGS_M of where its fighter stands; of
// walls and booms those within SIGHT_M, of a frag in the air within FRAG_M; of the water what everybody has been told.
import { PHASE, S, q } from '../codec.js';

export const SIGHT_M = 140;
export const CROWD = 10;                 // people in one snapshot at most: the nearest
export const BODY_TICKS = 300;           // one who is out is still shown for five seconds
export const THINGS_M = 40, FORGET_M = 46;
export const FRAG_M = 60;
const LOOK_EVERY = 12;                   // ticks: each phone's things are looked through five times a second
const STAYS = 0.8;                       // one who was sent counts as this much nearer: two at the same distance do not take turns
const MANY = 40;                         // things in one message at most (the rest a fifth of a second later)

export class BayTold {
  /** sees(viewer slot, slot, tick): room.js's own; send(slot, message); wallAt(slot, wall): that wall into its next snapshot. */
  constructor(match, maxPlayers, sees, send, wallAt) {
    this.match = match;
    this.sees = sees;
    this.send = send;
    this.wallAt = wallAt;
    this.shown = new Uint32Array(maxPlayers);                                 // a bit for each slot in its snapshots
    this.count = new Uint8Array(maxPlayers);
    this.known = Array.from({ length: maxPlayers }, () => new Map());         // thing -> its state as told
    this.walls = Array.from({ length: maxPlayers }, () => new Set());         // the standing walls it knows, by id
    this.word = new Array(maxPlayers).fill('');
    this.list = [];
  }

  /** A phone that comes in knows nothing yet. */
  joined(slot) {
    this.known[slot].clear();
    this.walls[slot].clear();
    this.word[slot] = '';
    this.shown[slot] = 0;
    this.count[slot] = 0;
  }

  /** Whether something at `at` is within r of slot's fighter. */
  near(slot, at, r) {
    return flat2(at, this.match.fighters[slot].m.body) < r * r;
  }

  /** A wall stands at w: whether slot is told now (else when it comes near: tell). */
  wall(slot, w) {
    const near = this.near(slot, w, SIGHT_M);
    if (near) this.walls[slot].add(w.id);
    else this.walls[slot].delete(w.id);                    // (the ids go round)
    return near;
  }

  /** Whether `other` is in slot's snapshots or, seen a moment ago, comes in with the next. */
  room(slot, other) {
    return this.shows(slot, other) || this.count[slot] < CROWD;
  }

  /** Who is in slot's snapshots now (shows). */
  look(slot, n) {
    const fs = this.match.fighters, b = fs[slot].m.body, near = this.list, had = this.shown[slot];
    near.length = 0;
    for (const o of fs) {
      if (!o || o.slot === slot || (!o.alive && n - o.outAt > BODY_TICKS) || !this.sees(slot, o.slot, n)) continue;
      const p = o.m.body, d = (p.x - b.x) ** 2 + (p.y - b.y) ** 2 + (p.z - b.z) ** 2;
      near.push({ slot: o.slot, d: had & (1 << o.slot) ? d * STAYS * STAYS : d });
    }
    if (near.length > CROWD) near.sort((x, y) => x.d - y.d).length = CROWD;
    let bits = 0;
    for (const o of near) bits |= 1 << o.slot;
    this.shown[slot] = bits;
    this.count[slot] = near.length;
  }

  shows(slot, other) {
    return (this.shown[slot] & (1 << other)) !== 0;
  }

  /** What changed for slot: the match's own state, and the things round it. */
  tell(slot, n) {
    const m = this.match, f = m.fighters[slot];
    let alive = 0;
    for (const o of m.fighters) if (o && o.status === 0) alive++;
    const over = m.phase === PHASE.END;
    const msg = {
      type: S.BAY, alive, place: f.place, kills: Math.min(255, f.stats.kills), side: f.side, vest: f.vestLevel, helmet: f.helmetLevel,
      order: m.water ? m.water.order.slice(0, m.told) : [],
      places: over ? Array.from(m.fighters, (o) => o?.place ?? 0) : [],
    };
    const word = `${alive},${f.place},${msg.kills},${f.side},${f.vestLevel},${f.helmetLevel},${m.told},${over}`;
    if (word !== this.word[slot]) {
      this.word[slot] = word;
      this.send(slot, msg);
    }
    if (m.phase === PHASE.END || (n + slot * m.snapStep) % LOOK_EVERY !== 0) return;
    for (const w of m.walls) if (w.on && !this.walls[slot].has(w.id) && this.wall(slot, w)) this.wallAt(slot, w);
    if (m.loot) this._things(slot, f.m.body);
  }

  _things(slot, b) {
    const known = this.known[slot], here = [], gone = [];
    for (const [id, v] of known) {
      const t = this.match.loot.things[id];
      if (!t || flat2(t, b) > FORGET_M * FORGET_M) {
        if (gone.length >= MANY) break;
        gone.push({ id });
        known.delete(id);
      } else if (t.v !== v && here.length < MANY) here.push(t);
    }
    for (const t of this.match.loot.things) {
      if (here.length >= MANY) break;
      if (t && !known.has(t.id) && flat2(t, b) < THINGS_M * THINGS_M) here.push(t);
    }
    if (here.length === 0 && gone.length === 0) return;
    for (const t of here) known.set(t.id, t.v);
    this.send(slot, {
      type: S.THINGS, gone,
      here: here.map((t) => ({ id: t.id, kind: t.kind, gun: t.gun, count: Math.min(255, t.kind === 0 ? t.ammo : t.count), x: q.pos16(t.x), y: q.pos16(t.y), z: q.pos16(t.z) })),
    });
  }
}

const flat2 = (t, b) => (t.x - b.x) ** 2 + (t.z - b.z) ** 2;
