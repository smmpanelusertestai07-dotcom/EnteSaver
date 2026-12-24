// HOW A SCRIPTED PLAYER OF fill.mjs PLAYS. Field: a map as a grid of floor cells to walk on, one for all players of
// a match. Brain: what one player does on each tick, from nothing but what the room tells its phone (so it knows no
// more than a person who holds one): where it goes, whom it looks at, when it fires.
//
// It plays like the offline bots of the game (scripts/bot.gd), whose first two levels are its two settings: it
// walks about towards where the others were last seen or heard, fights whom it sees after a moment of surprise, with
// an aim that is off by some degrees and finds its mark with time, keeps inside the zone, takes a med kit when it is
// low and nobody is there, and stands up a teammate who lies near by when all is quiet. It never throws a frag and
// never puts up a wall. Stuck at something, it steps aside and takes another way.
import { BTN, EV, NONE, PHASE, S, q } from '../src/core/codec.js';
import { POSES, ZONE } from '../src/core/combat.js';
import { FIGHTER, KIT, PLAYER, ROUND, SHIELD, WEAPONS } from '../src/core/gen/weapons.js';
import { LAYER_WORLD, MASK_SIGHT, World } from '../src/core/world.js';

const HZ = 60;
const DEG = Math.PI / 180;
const TAU = Math.PI * 2;
const clamp = (x, a, b) => Math.min(b, Math.max(a, x));
const lerp = (a, b, t) => a + (b - a) * t;
const wrap = (a) => a - TAU * Math.round(a / TAU);
const s = (seconds) => Math.round(seconds * HZ);

/**
 * bot.gd DIFF, EASY and NORMAL (seconds, degrees, degrees a second; head: the share of bursts at the head; first: a
 * first sight takes this long at least), but for how well they aim: the room helps a phone's aim (a body under the
 * crosshair draws the shot), as it helps no bot of the offline game, so error, how far beside him the aim is, is larger
 * here. lag: the aim trails so far behind one who moves; hold: how much of a gun's recoil the thumb pulls down again.
 * Of the shots of eight of them against each other hit about 24 of 100 (weak) and 35 of 100 (middle).
 */
export const AIM = {
  weak: { reaction: 0.85, error: 15, lag: 0.35, head: 0.06, burst: [3, 5], pause: 0.75, turn: 150, strafe: 0.55, hear: 30, first: 0.9, hold: 0.5 },
  middle: { reaction: 0.68, error: 10, lag: 0.12, head: 0.4, burst: [3, 6], pause: 0.6, turn: 185, strafe: 0.65, hear: 38, first: 0.6, hold: 0.8 },
};

// how far right of the eye and above it the camera stands whose line a shot goes along (core/combat.js aimRig), m
const HIP = [PLAYER.CAM_SHOULDER, PLAYER.CAM_RAISE], SIGHTS = [0.42, PLAYER.CAM_RAISE / 2], SCOPE = [0, 0];

/** bot.gd _range_band: how far away a gun of a class likes its enemy, m. */
const BAND = { SG: [2.5, 7], SMG: [4, 12], PISTOL: [7, 18], DMR: [12, 26], SNIPER: [16, 32], MELEE: [0.8, 1.6], AR: [9, 22] };

// ---------------------------------------------------------------- the map

const CELL = 0.4;                                  // m
const NEAR = 0.44;                                 // m: a way keeps a body's middle so far from every box (its radius: 0.36)
const STEP = 0.15, HEAD = 1.85;                    // m: lower is walked over, higher is walked under
const AROUND = [[1, 0, 10], [-1, 0, 10], [0, 1, 10], [0, -1, 10], [1, 1, 14], [1, -1, 14], [-1, 1, 14], [-1, -1, 14]];

export class Field {
  constructor(map) {
    this.map = map;
    this.world = new World(map);
    const [x0, z0, w, d] = map.map_rect;
    this.x0 = x0; this.z0 = z0;
    this.w = Math.ceil(w / CELL); this.h = Math.ceil(d / CELL);
    const n = this.w * this.h;
    this.open = new Uint8Array(n);                 // 1: a body stands there, and there is a way to it from the spawns
    this.edge = new Uint8Array(n);                 // 1: at something (a way keeps off it where it can)
    this.shut = new Uint8Array(n);                 // so many shield walls stand there
    this.walls = new Map();                        // a wall's id -> {slot, cells}
    const fits = new Uint8Array(n);
    for (let c = 0; c < n; c++) fits[c] = this._fits(this.xOf(c), this.zOf(c), NEAR) ? 1 : 0;
    const first = this._nearest(map.spawn_a[0], map.spawn_a[2], fits), ways = [first];
    this.open[first] = 1;
    for (const c of ways) for (const [i, k] of AROUND) {
      const to = this._step(c, i, k, fits);
      if (to >= 0 && !this.open[to]) ways.push(to), (this.open[to] = 1);
    }
    this.cells = Int32Array.from(ways).sort();
    for (const c of ways) for (const [i, k] of AROUND) if (this._step(c, i, k, this.open) < 0) this.edge[c] = 1;
    // a way's search: the cost so far, whence, whether this search has been there; its heap
    this.cost = new Float32Array(n); this.whence = new Int32Array(n); this.been = new Uint32Array(n); this.search = 0;
    this.heap = new Int32Array(8 * n); this.rank = new Float32Array(8 * n);
  }

  xOf(c) { return this.x0 + ((c % this.w) + 0.5) * CELL; }
  zOf(c) { return this.z0 + (Math.floor(c / this.w) + 0.5) * CELL; }

  /** Whether nothing of the map is within r of a body that stands on the floor at x, z. */
  _fits(x, z, r) {
    const n = this.world.query(x - r, STEP, z - r, x + r, HEAD, z + r, LAYER_WORLD);
    for (let i = 0; i < n; i++) if (within(this.map.boxes[this.world.results[i]], x, z, r)) return false;
    return true;
  }

  // the cell a step of a way leads to on a grid (-1: none), never across a corner
  _step(c, i, k, grid) {
    const x = (c % this.w) + i, z = Math.floor(c / this.w) + k;
    if (x < 0 || z < 0 || x >= this.w || z >= this.h || !grid[z * this.w + x]) return -1;
    return i && k && !(grid[c + i] && grid[c + k * this.w]) ? -1 : z * this.w + x;
  }

  _nearest(x, z, grid) {
    const cx = clamp(Math.floor((x - this.x0) / CELL), 0, this.w - 1), cz = clamp(Math.floor((z - this.z0) / CELL), 0, this.h - 1);
    for (let r = 0; r < this.w; r++) {
      let best = -1, least = Infinity;
      for (let k = -r; k <= r; k++) for (let i = -r; i <= r; i += Math.abs(k) === r ? 1 : Math.max(1, 2 * r)) {
        const a = cx + i, b = cz + k, c = b * this.w + a;
        if (a < 0 || b < 0 || a >= this.w || b >= this.h || !grid[c]) continue;
        const d = Math.hypot(this.xOf(c) - x, this.zOf(c) - z);
        if (d < least) least = d, (best = c);
      }
      if (best >= 0) return best;
    }
    return -1;
  }

  free(c) { return this.open[c] === 1 && this.shut[c] === 0; }

  /** The free cell nearest to a spot. */
  near(x, z) {
    const c = this._nearest(x, z, this.open);
    return this.free(c) || this.walls.size === 0 ? c : this._nearest(x, z, this.open.map((o, i) => (o && !this.shut[i] ? 1 : 0)));
  }

  any(rand) { return this.cells[Math.floor(rand() * this.cells.length)]; }

  /** Whether a body can walk straight from one spot to another. */
  straight(ax, az, bx, bz) {
    const n = Math.ceil(Math.hypot(bx - ax, bz - az) / (CELL / 2));
    for (let i = 1; i <= n; i++) {
      const x = Math.floor((ax + ((bx - ax) * i) / n - this.x0) / CELL), z = Math.floor((az + ((bz - az) * i) / n - this.z0) / CELL);
      if (x < 0 || z < 0 || x >= this.w || z >= this.h || !this.free(z * this.w + x)) return false;
    }
    return true;
  }

  /** The way between two spots, its cells from the one after the first on (A*; none: no way). */
  way(ax, az, bx, bz) {
    const from = this.near(ax, az), to = this.near(bx, bz), { cost, whence, been } = this;
    const tx = to % this.w, tz = Math.floor(to / this.w), at = ++this.search;
    const rest = (c) => {
      const i = Math.abs((c % this.w) - tx), k = Math.abs(Math.floor(c / this.w) - tz);
      return 10 * Math.max(i, k) + 4 * Math.min(i, k);
    };
    this.n = 0;
    been[from] = at; cost[from] = 0; whence[from] = -1;
    this._put(from, rest(from));
    while (this.n > 0) {
      const c = this._take();
      if (c === to) break;
      for (const [i, k, price] of AROUND) {
        const next = this._step(c, i, k, this.open);
        if (next < 0 || this.shut[next]) continue;
        const sum = cost[c] + price + (this.edge[next] ? 6 : 0);
        if (been[next] === at && cost[next] <= sum) continue;
        been[next] = at; cost[next] = sum; whence[next] = c;
        this._put(next, sum + rest(next));
      }
    }
    const out = [];
    if (been[to] === at) for (let c = to; c !== from; c = whence[c]) out.push(c);
    return out.reverse();
  }

  _put(c, rank) {
    if (this.n >= this.heap.length) return;
    let i = this.n++;
    for (; i > 0 && this.rank[(i - 1) >> 1] > rank; i = (i - 1) >> 1) this._set(i, this.heap[(i - 1) >> 1], this.rank[(i - 1) >> 1]);
    this._set(i, c, rank);
  }

  _take() {
    const top = this.heap[0], c = this.heap[--this.n], rank = this.rank[this.n];
    let i = 0;
    for (let k = 1; k < this.n; k = 2 * i + 1) {
      if (k + 1 < this.n && this.rank[k + 1] < this.rank[k]) k++;
      if (this.rank[k] >= rank) break;
      this._set(i, this.heap[k], this.rank[k]);
      i = k;
    }
    this._set(i, c, rank);
    return top;
  }

  _set(i, c, rank) { this.heap[i] = c; this.rank[i] = rank; }

  /** A shield wall somebody put up (each player of the match tells of it: the first one counts), and one that is gone. */
  wall(w) {
    if (this.walls.has(w.id)) return;
    const x = q.posOf16(w.x), z = q.posOf16(w.z), yaw = q.yawOf16(w.yaw);
    const slot = this.world.addWall(x, q.posOf16(w.y), z, yaw, SHIELD), cells = [];
    // (its middle and its two ends: a wall is wide and thin)
    for (const c of this.cells) {
      const dx = this.xOf(c) - x, dz = this.zOf(c) - z;
      const along = Math.abs(dx * Math.cos(yaw) - dz * Math.sin(yaw)), off = Math.abs(dx * Math.sin(yaw) + dz * Math.cos(yaw));
      if (along < SHIELD.SIZE[0] / 2 + NEAR && off < SHIELD.THICK + NEAR) cells.push(c);
    }
    for (const c of cells) this.shut[c]++;
    this.walls.set(w.id, { slot, cells });
  }

  gone(id) {
    const w = this.walls.get(id);
    if (!w) return;
    this.walls.delete(id);
    this.world.removeWall(w.slot);
    for (const c of w.cells) this.shut[c]--;
  }

  cleared() {
    for (const id of [...this.walls.keys()]) this.gone(id);
  }
}

// whether a box is within r of a body's middle at x, z (a turned one by its own sides, a sloping one by what it takes up)
function within(b, x, z, r) {
  const dx = x - b.c[0], dz = z - b.c[2];
  if (Math.abs(b.ay[1]) > 0.999) {
    const u = Math.max(Math.abs(dx * b.ax[0] + dz * b.ax[2]) - b.h[0], 0), v = Math.max(Math.abs(dx * b.az[0] + dz * b.az[2]) - b.h[2], 0);
    return u * u + v * v < r * r;
  }
  const e = [0, 2].map((k) => Math.abs(b.ax[k]) * b.h[0] + Math.abs(b.ay[k]) * b.h[1] + Math.abs(b.az[k]) * b.h[2]);
  return Math.hypot(Math.max(Math.abs(dx) - e[0], 0), Math.max(Math.abs(dz) - e[1], 0)) < r;
}

// ---------------------------------------------------------------- a player

// YOUR STATE's flags, and those of the others
const ALIVE = 8, KNOCKED = 16, FROZEN = 32;
const HE = { KNOCKED: 0x100, REVIVING: 0x200, DEAD: 0x400, FIRED: 0x800 };
const LOW = 0.42;                                  // of the health: a med kit
const REVIVE_M = 8;                                // so near a teammate has to lie for it to be easy
const QUIET = s(1.5), INFO = s(12), ZONE_AHEAD = s(8);

export class Brain {
  /**
   * field: the match's Field; aim: AIM.weak or AIM.middle; rand: a random source of its own; team: its side; maxHp:
   * what a full health is; zone: whether there is one; mayPick: whether everybody takes the gun he likes.
   */
  constructor({ field, aim, rand, team, maxHp = FIGHTER.MAX_HP, zone = true, mayPick = true }) {
    Object.assign(this, { field, aim, rand, team, maxHp, zone, mayPick });
    this.n = 0;                                    // ticks
    this.me = null;
    this.pics = [];                                // the last pictures of the others: {tick, others: slot -> {...}}
    this.teams = new Map();
    this.round = null;
    this.yaw = this.pitch = 0;
    this.pick = NONE;                              // a gun to ask for now (fill.mjs sends it)
    this.out = { mx: 0, my: 0, yaw: 0, pitch: 0, buttons: 0, hand: KIT.GUN, stance: 0 };
    this._anew();
  }

  // a round begins
  _anew() {
    this.foe = -1;                                 // whom it fights (his slot)
    this.sees = this.clear = false;                // it sees him now; nothing is between them
    this.wait = this.track = 0;                    // ticks till it reacts; ticks it has had him in sight
    this.seenAt = this.hurtAt = -INFO;             // when it last knew of somebody; when it was hit last
    this.info = null;                              // where he was seen or heard then
    this.headed = this.scope = false;              // this burst goes for the head; down the sights
    this.offYaw = this.offPitch = 0;               // how far beside him its aim is, radians
    this.errIn = this.burst = this.gap = this.cool = 0;
    this.side = this.rand() < 0.5 ? 1 : -1;
    this.sideIn = this.asideIn = 0;
    this.goal = null; this.path = []; this.pathIn = 0;
    this.stuck = 0; this.wasX = this.wasZ = 0;
    this.heal = 0;
    this.spot = null; this.spotIn = 0;             // where the zone sends it
    this.hand = KIT.GUN;
  }

  // ------------------------------------------------------------ what it is told

  heard(m) {
    if (m.type === S.ROSTER) for (const p of m.players) this.teams.set(p.slot, p.team);
    else if (m.type === S.ROUND) this._round(m);
    else if (m.type === S.SNAPSHOT) this._picture(m);
  }

  _round(m) {
    const prep = m.phase === PHASE.PREP && (this.round?.phase !== PHASE.PREP || this.round.round !== m.round);
    this.round = m;
    if (!prep) return;
    this._anew();
    this.field.cleared();
    // in DUO and 4 V 4 each one takes the gun he likes: a new one now and then
    this.pickIn = this.mayPick && m.picker === NONE && m.pickMask && (m.round === 1 || this.rand() < 0.35) ? s(1 + this.rand() * 3) : 0;
  }

  _picture(m) {
    const was = this.pics.at(-1), others = new Map();
    for (const o of m.others) {
      const x = q.posOf16(o.x), z = q.posOf16(o.z), p = was?.others.get(o.slot), dt = was ? (m.tick - was.tick) / HZ : 1;
      others.set(o.slot, { slot: o.slot, x, y: q.posOf16(o.y), z, flags: o.flags, vx: p ? (x - p.x) / dt : 0, vz: p ? (z - p.z) / dt : 0 });
    }
    this.pics.push({ tick: m.tick, others });
    if (this.pics.length > 4) this.pics.shift();
    this.me = m.me;
    if (m.me.extra & 1) {                          // the room put it somewhere: it looks the way its side starts
      this.yaw = this.team % 2 === 0 ? this.field.map.spawn_a_yaw : this.field.map.spawn_b_yaw;
      this.pitch = 0;
    }
    for (const e of m.events) {
      if (e.kind === EV.WALL) this.field.wall(e);
      else if (e.kind === EV.WALL_GONE) this.field.gone(e.id);
      else if (e.kind === EV.HURT && e.zone !== ZONE.STORM && e.zone !== ZONE.FALL) this._hurt(e);
      else if (e.kind === EV.NOISE && !this.sees) {
        const x = q.posOf16(e.x), z = q.posOf16(e.z);
        if (Math.hypot(x - m.me.x, z - m.me.z) < this.aim.hear) this._warned(x, z);
      }
    }
  }

  // he who was hit looks where it came from
  _hurt(e) {
    this.hurtAt = this.n;
    if (this.sees) return;
    const a = (e.dir * TAU) / 256, him = this.pics.at(-1).others.get(e.from);
    if (him) this._warned(him.x, him.z);
    else this._warned(this.me.x - Math.sin(a) * 8, this.me.z - Math.cos(a) * 8);
  }

  // somebody is there: known a little less well than one it has in sight
  _warned(x, z) {
    this.info = { x, z };
    this.seenAt = Math.max(this.seenAt, this.n - s(1));
  }

  // ------------------------------------------------------------ a tick

  /** One tick's input. view: the tick whose picture of the others the phone draws; ahead: so many ticks after the last snapshot this one is stepped. */
  tick(view, ahead) {
    const { me, out } = this, phase = this.round?.phase;
    this.n++;
    out.mx = out.my = out.buttons = 0;
    if (me && (me.flags & ALIVE) && !(me.flags & FROZEN)) {
      this.x = me.x + (me.vx * ahead) / HZ;
      this.z = me.z + (me.vz * ahead) / HZ;
      this.eye = me.y + POSES[me.stance].eye;
      if (phase === PHASE.FIGHT) this._fight(view);
    }
    if (phase === PHASE.PREP && this.pickIn > 0 && --this.pickIn === 0) this.pick = this._gun();
    out.yaw = q.yaw16(this.yaw);
    out.pitch = q.pitch16(this.pitch);
    out.hand = this.hand;
    return out;
  }

  _gun() {
    const may = WEAPONS.map((_, i) => i).filter((i) => this.round.pickMask & (1 << i));
    return may[Math.floor(this.rand() * may.length)] ?? NONE;
  }

  _fight(view) {
    const { me } = this;
    if (this.n % 6 === 0) this._look(view);
    if (me.flags & KNOCKED) return this._crawl();
    const him = this.sees ? this._pic(view)?.others.get(this.foe) : null;
    this.wait--;
    if (him) this.track++;
    if (this.heal > 0 && this._healing(him)) return;
    if (this._zoned()) this._go(this.spot.x, this.spot.z, !him);
    else if (him) this._duel(him);
    else if (this._errand()) return;
    else if (me.medkits > 0 && me.hp < 10 * this.maxHp * LOW && this._quiet()) {
      this.heal = s(6);
      this.out.buttons |= BTN.HEAL;
      return;
    } else if (this.info && this.n - this.seenAt < INFO) {
      if (!this._go(this.info.x, this.info.z, true) || Math.hypot(this.info.x - me.x, this.info.z - me.z) < 1.5) this.info = null;
    } else this._wander();
    if (him) this._shoot(him);
    this._arm(him);
    this._unstick();
  }

  _pic(view) {
    let pic = this.pics[0];
    for (const p of this.pics) if (p.tick <= view) pic = p;
    return pic;
  }

  _quiet() { return !this.sees && this.n - this.seenAt > QUIET && this.n - this.hurtAt > QUIET; }

  // ------------------------------------------------------------ whom it sees

  // ten times a second: the nearest enemy in front of it who is on his feet, else one who lies there (it stays with the one
  // it fights unless another is clearly nearer). The room sends only those a phone may see; one behind its back is seen
  // when he is near, or when it has been warned
  _look(view) {
    const pic = this._pic(view), { me } = this;
    const warned = this.n - this.seenAt < s(4) || this.n - this.hurtAt < s(3);
    let best = null, least = Infinity;
    for (const o of pic?.others.values() ?? []) {
      if (this.teams.get(o.slot) === this.team || !this.teams.has(o.slot) || (o.flags & HE.DEAD)) continue;
      const dx = o.x - me.x, dz = o.z - me.z, d = Math.hypot(dx, dz);
      if (d > 6 && !warned && Math.abs(wrap(Math.atan2(-dx, -dz) - this.yaw)) > 70 * DEG) continue;
      const rank = d + (o.flags & HE.KNOCKED ? 1000 : 0) - (this.sees && o.slot === this.foe ? 3 : 0);
      if (rank < least) least = rank, (best = o);
    }
    if (!best) {
      this.sees = false;
      return;
    }
    if (best.slot !== this.foe || !this.sees) {
      // a new face: a moment of surprise, a longer one when nobody has fired at it yet
      this.foe = best.slot;
      this.track = 0;
      this.wait = s(this.aim.reaction * lerp(0.8, 1.25, this.rand()));
      if (!(best.flags & HE.FIRED) && this.n - this.hurtAt > s(3)) this.wait = Math.max(this.wait, s(this.aim.first + this.rand() * 0.3));
      this.headed = this.rand() < this.aim.head;
      this.scope = this.rand() < 0.5;
    }
    this.sees = true;
    this.seenAt = this.n;
    this.info = { x: best.x, z: best.z };
    this.clear = this.field.world.clear(me.x, this.eye, me.z, best.x, best.y + this._height(best, false), best.z, MASK_SIGHT, 0.3);
  }

  // how high over his feet the middle of his chest (his head) is
  _height(o, head) {
    if (o.flags & HE.KNOCKED) return 0.35;
    const pose = POSES[o.flags & 3];
    return (head ? pose.head : pose.chest)[1];
  }

  // ------------------------------------------------------------ the fight

  _def() {
    const { me } = this;
    return WEAPONS[me.hand === KIT.SIDE ? 12 : me.hand === KIT.FISTS || me.gun === NONE ? 13 : me.gun];
  }

  // bot.gd _engage: from side to side, at the distance its gun likes (between two boxes it stands)
  _duel(him) {
    const dx = him.x - this.x, dz = him.z - this.z, d = Math.hypot(dx, dz) || 1, [least, most] = BAND[this._def().class] ?? BAND.AR;
    if ((!this.clear || d > most + 6) && this._go(him.x, him.z, false)) return;
    this.path = [];
    this.asideIn = 0;
    if (--this.sideIn <= 0) {
      this.sideIn = s(lerp(0.35, 1.2, this.rand()));
      if (this.rand() < 0.7) this.side = -this.side;
    }
    const fx = dx / d, fz = dz / d;
    let on = d > most ? 1 : d < least ? -0.7 : 0, across = this.aim.strafe;
    if (this._blocked(-fz * this.side, fx * this.side)) {
      if (this._blocked(fz * this.side, -fx * this.side)) across = 0;
      else this.side = -this.side;
    }
    if (on && this._blocked(fx * Math.sign(on), fz * Math.sign(on))) on = 0;
    this._push(-fz * this.side * across + fx * on, fx * this.side * across + fz * on);
  }

  _blocked(dx, dz) { return this.field.world.blocked(this.x, this.me.y + 0.6, this.z, dx, 0, dz, 1.3, MASK_SIGHT); }

  // bot.gd _aim_and_shoot: the aim wanders about him, less and less; once it is on that mark, short bursts
  _shoot(him) {
    const { aim, rand, out, me } = this, def = this._def();
    const x = him.x - him.vx * aim.lag, y = him.y + this._height(him, this.headed), z = him.z - him.vz * aim.lag;
    const d = Math.hypot(x - this.x, y - this.eye, z - this.z);
    if (--this.errIn <= 0) {
      this.errIn = s(0.22);
      const most = aim.error * DEG * (1 + 1.4 * Math.exp((-this.track / HZ) * 1.6)) * (0.75 + (Math.hypot(him.vx, him.vz) / 5) * 0.6);
      const off = most * lerp(0.3, 1, rand()), way = rand() * TAU;
      this.offYaw = lerp(this.offYaw, off * Math.cos(way), 0.6);
      this.offPitch = lerp(this.offPitch, off * Math.sin(way) * 0.7, 0.6);
    }
    const sights = !def.melee && (def.scope === 'sniper' || (this.scope && d > 12 && def.class !== 'SG'));
    if (sights) out.buttons |= BTN.ADS;
    // (a shot at the chest that goes wide goes wide of the head, too)
    const up = this.headed ? this.offPitch : Math.min(this.offPitch, 0.12 / Math.max(d, 1));
    const on = this._turn(x, y, z, 1, !sights ? HIP : def.scope === 'sniper' ? SCOPE : SIGHTS, this.offYaw, up);
    if (this.cool > 0) this.cool--;
    if (this.gap > 0) this.gap--;
    if (this.wait > 0 || !this.clear || on > 4 * DEG || this.gap > 0 || me.reload > 0 || d > def.range * 1.6) return;
    if (def.melee && d > 1.7) return;
    if (this.burst <= 0) {
      this.burst = aim.burst[0] + Math.floor(rand() * (aim.burst[1] - aim.burst[0] + 1));
      this.headed = rand() < aim.head;
    }
    out.buttons |= BTN.FIRE;
    if (this.cool > 0) return;
    this.cool = Math.ceil(def.interval * HZ);
    if (--this.burst <= 0) this.gap = this.cool + s(aim.pause * lerp(0.7, 1.4, rand()));
  }

  /**
   * Turns the look towards a point, no faster than a thumb does (mult of the setting's turn). The crosshair is the line
   * of a camera beside the head (HIP, SIGHTS, SCOPE), so the look that meets the point is found in a few rounds; what a
   * gun's recoil adds to it is pulled down in part; offYaw, offPitch: so far beside the point. How far off it still is,
   * radians.
   */
  _turn(x, y, z, mult, [across, up] = HIP, offYaw = 0, offPitch = 0) {
    let dx = x - this.x, dy = y - this.eye, dz = z - this.z, yaw = 0, pitch = 0;
    for (let i = 0; i < 4; i++) {
      yaw = Math.atan2(-dx, -dz);
      pitch = Math.atan2(dy, Math.hypot(dx, dz));
      const cy = Math.cos(yaw), sy = Math.sin(yaw), cp = Math.cos(pitch), sp = Math.sin(pitch);
      dx = x - this.x - cy * across - sy * sp * up;
      dy = y - this.eye - 0.02 - cp * up;
      dz = z - this.z + sy * across - cy * sp * up;
    }
    yaw += offYaw - (this.me.recoilYaw / 100) * DEG * this.aim.hold;
    pitch = clamp(pitch + offPitch - (this.me.recoilPitch / 100) * DEG * this.aim.hold, -60 * DEG, 60 * DEG);
    const rate = (this.aim.turn * mult * DEG) / HZ, a = wrap(yaw - this.yaw), b = pitch - this.pitch;
    this.yaw = wrap(this.yaw + clamp(a, -rate, rate));
    this.pitch += clamp(b, -rate, rate);
    return Math.max(Math.abs(wrap(yaw - this.yaw)), Math.abs(pitch - this.pitch));
  }

  // bot.gd _choose_arm, _arm_up: the sidearm when the gun runs empty with him near, the gun again after it, the fists with
  // both dry; a reload when nobody is there
  _arm(him) {
    const { me } = this, reload = me.reload > 0, d = him ? Math.hypot(him.x - this.x, him.z - this.z) : Infinity;
    const gunDry = me.gunMag === 0 && me.gunReserve === 0 && !(reload && me.hand === KIT.GUN);
    const sideDry = me.sideMag === 0 && me.sideReserve === 0 && !(reload && me.hand === KIT.SIDE);
    if (this.hand === KIT.SIDE) {
      if (!gunDry && (me.sideMag === 0 || d > 12)) this.hand = KIT.GUN;
      else if (gunDry && sideDry) this.hand = KIT.FISTS;
    } else if (this.hand === KIT.GUN) {
      if (me.gunMag === 0 && d <= 8 && me.sideMag > 0 && !(reload && me.reload < 900)) this.hand = KIT.SIDE;
      else if (gunDry) this.hand = sideDry ? KIT.FISTS : KIT.SIDE;
      else if (!him && !reload && me.gunReserve > 0 && me.gunMag < 0.4 * WEAPONS[me.gun === NONE ? 0 : me.gun].mag && this.n % 30 === 0) this.out.buttons |= BTN.RELOAD;
    } else if (!gunDry) this.hand = KIT.GUN;
    else if (!sideDry) this.hand = KIT.SIDE;
  }

  // ------------------------------------------------------------ when nobody is there

  _wander() {
    const { me, field, rand, map = field.map } = this;
    if (!this.goal || Math.hypot(field.xOf(this.goal) - me.x, field.zOf(this.goal) - me.z) < 1.5) {
      // more often than not towards the other side of the map: they come from there
      const there = this.team % 2 === 0 ? map.spawn_b : map.spawn_a, k = rand();
      this.goal = rand() < 0.55
        ? field.near(lerp(me.x, there[0], k) + lerp(-9, 9, rand()), lerp(me.z, there[2], k) + lerp(-9, 9, rand()))
        : field.any(rand);
    }
    this._go(field.xOf(this.goal), field.zOf(this.goal), true);
  }

  // a teammate who lies near by, while all is quiet
  _errand() {
    if (!this._quiet()) return false;
    const { me } = this, all = [...(this.pics.at(-1)?.others.values() ?? [])].filter((o) => this.teams.get(o.slot) === this.team && !(o.flags & HE.DEAD));
    let him = null, least = REVIVE_M;
    for (const o of all) {
      const d = Math.hypot(o.x - me.x, o.z - me.z);
      if (!(o.flags & HE.KNOCKED) || d >= least) continue;
      if (me.partner !== o.slot && all.some((x) => x !== o && (x.flags & HE.REVIVING) && Math.hypot(x.x - o.x, x.z - o.z) < FIGHTER.REVIVE_RANGE + 0.5)) continue;
      him = o;
      least = d;
    }
    if (!him) return false;
    if (Math.hypot(him.x - me.x, him.z - me.z, him.y - me.y) > FIGHTER.REVIVE_RANGE - 0.3) {
      this._go(him.x, him.z, false);
      this._unstick();
      return true;
    }
    this._turn(him.x, him.y + 0.3, him.z, 0.8);
    this.out.buttons |= BTN.REVIVE;                // (held, and still, till he stands: 5 s)
    return true;
  }

  // still, till the med kit has done its work; not with somebody there
  _healing(him) {
    this.heal--;
    if (him || (this.heal < s(5.5) && this.me.heal === 0)) this.heal = 0;
    return this.heal > 0;
  }

  // on the floor: towards the nearest teammate on his feet
  _crawl() {
    const { me } = this;
    let to = null, least = Infinity;
    for (const o of this.pics.at(-1)?.others.values() ?? []) {
      const d = Math.hypot(o.x - me.x, o.z - me.z);
      if (this.teams.get(o.slot) === this.team && !(o.flags & (HE.DEAD | HE.KNOCKED)) && d < least) least = d, (to = o);
    }
    if (to && least > 1.5) this._go(to.x, to.z, false);
  }

  // ------------------------------------------------------------ the zone

  /** The zone at a tick (core/rules.js _zoneStep): {x, z, r}. */
  zoneAt(tick) {
    const r = this.round, k = clamp(((tick - r.fightStart) / HZ - ROUND.STAGE1_S) / Math.max(r.stage2, 0.01), 0, 1);
    return {
      x: lerp(q.posOf16(r.zoneFromX), q.posOf16(r.zoneToX), k), z: lerp(q.posOf16(r.zoneFromZ), q.posOf16(r.zoneToZ), k),
      r: lerp(r.zoneStartR / 16, ROUND.ZONE_FINAL_R, k),
    };
  }

  // bot.gd _zone_pressure: in time to where the zone will be in 8 s, on its own side of the middle
  _zoned() {
    if (!this.zone) return false;
    const { me } = this, at = this.zoneAt((this.pics.at(-1)?.tick ?? 0) + ZONE_AHEAD), d = Math.hypot(me.x - at.x, me.z - at.z);
    if (d <= at.r - Math.min(2.5, at.r * 0.3)) {
      this.spot = null;
      return false;
    }
    if (at.r <= 3) this.spot = { x: at.x, z: at.z };
    else if (!this.spot || --this.spotIn <= 0 || Math.hypot(me.x - this.spot.x, me.z - this.spot.z) < 1.2) {
      this.spotIn = s(2);
      const keep = clamp(at.r * 0.45, 0.5, 8), jitter = Math.min(keep * 0.3, 2);
      const c = this.field.near(at.x + ((me.x - at.x) / d) * keep + lerp(-1, 1, this.rand()) * jitter, at.z + ((me.z - at.z) / d) * keep + lerp(-1, 1, this.rand()) * jitter);
      this.spot = { x: this.field.xOf(c), z: this.field.zOf(c) };
    }
    return true;
  }

  // ------------------------------------------------------------ walking

  /**
   * On the way to a spot, looking where it goes (run: it sprints when it is far). False: it is there, or as near as a way
   * leads (he may stand on top of something).
   */
  _go(x, z, run) {
    const { me, field } = this, d = Math.hypot(x - me.x, z - me.z);
    if (d < 0.25) return false;
    if (this.asideIn > 0) this.asideIn--;
    else if (--this.pathIn <= 0 || this.path.length === 0) {
      this.pathIn = s(1);
      this.path = field.way(me.x, me.z, x, z);
      this.at = 0;
      if (this.path.length === 0 && d > 1) return false;
    }
    let tx = x, tz = z;
    if (this.asideIn > 0) tx = this.aside.x, (tz = this.aside.z);
    else if (this.path.length) {
      // the farthest cell of the way it can walk straight to
      if (this.n % 6 === 0 || !this.path[this.at]) {
        let far = Math.min(this.at, this.path.length - 1);
        for (let i = far; i < this.path.length && i < this.at + 14; i++) if (field.straight(me.x, me.z, field.xOf(this.path[i]), field.zOf(this.path[i]))) far = i;
        this.at = far;
      }
      const c = this.path[this.at];
      if (Math.hypot(field.xOf(c) - me.x, field.zOf(c) - me.z) < 0.5 && this.at < this.path.length - 1) this.at++;
      tx = field.xOf(this.path[this.at]); tz = field.zOf(this.path[this.at]);
      if (this.at === this.path.length - 1 && d < 1.2) tx = x, (tz = z);
    }
    const dx = tx - me.x, dz = tz - me.z, l = Math.max(Math.hypot(dx, dz), 0.05);
    this._push(dx / l, dz / l);
    if (!this.sees || (me.flags & KNOCKED)) {
      this._turn(me.x + (dx / l) * 6, this.eye - 0.1, me.z + (dz / l) * 6, 0.6);
      if (run && d > 8) this.out.buttons |= BTN.SPRINT;
    }
    return true;
  }

  // the stick, for a way in the world
  _push(dx, dz) {
    const l = Math.max(Math.hypot(dx, dz), 1), c = Math.cos(this.yaw), t = Math.sin(this.yaw);
    this.out.mx = q.stick8((dx * c - dz * t) / l);
    this.out.my = q.stick8((-dx * t - dz * c) / l);
  }

  // bot.gd _check_stuck: pushed for 1.2 s and hardly moved: aside for a moment (now and then with a jump), then another way
  _unstick() {
    const { me, out, field } = this;
    if (Math.hypot(out.mx, out.my) < 25) {
      this.stuck = 0; this.wasX = me.x; this.wasZ = me.z;
      return;
    }
    if (++this.stuck <= s(1.2)) return;
    if (Math.hypot(me.x - this.wasX, me.z - this.wasZ) < 0.5) {
      const c = Math.cos(this.yaw), t = Math.sin(this.yaw), dx = c * out.mx - t * out.my, dz = -t * out.mx - c * out.my, l = Math.hypot(dx, dz);
      this.side = -this.side;
      const to = field.near(me.x + (-dz / l) * 2.5 * this.side - (dx / l) * 0.5, me.z + (dx / l) * 2.5 * this.side - (dz / l) * 0.5);
      this.aside = { x: field.xOf(to), z: field.zOf(to) };
      this.asideIn = s(0.8);
      this.goal = null; this.path = []; this.spotIn = 0;
      if (this.rand() < 0.3) out.buttons |= BTN.JUMP;
    }
    this.stuck = 0; this.wasX = me.x; this.wasZ = me.z;
  }
}
