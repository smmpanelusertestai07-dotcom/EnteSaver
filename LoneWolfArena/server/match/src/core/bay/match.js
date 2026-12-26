// THE MATCH ON THE BIG MAP (mode BR on map 3): up to twenty people, everyone for himself. Each lands at a place of his own by
// lot and looks round for ten seconds; then he finds his things himself, the water takes one place after the other (water.js),
// who is down is out, and the last one standing has won. What a fighter does in a tick, his shots, throws and walls are the
// hall's own (rules.js, combat.js); here is what is different.
import { BTN, MODE, NONE, PHASE } from '../codec.js';
import * as C from '../combat.js';
import { LAYER_WORLD } from '../world.js';
import { DT, MAPS, Match, RESULT_REASON, STATUS, ticksOf } from '../rules.js';
import { BAY_MAP, BAY_WORLD, regionAt } from './map.js';
import { BayLoot, CARRY, HELMET, KIND, LIST, REACH, ROUNDS_MAGS, VEST } from './loot.js';
import { BayWater, HIP, LAST_S, costOf, mayRun, wade, wetAfter } from './water.js';

MAPS[BAY_MAP] = BAY_WORLD;
export const PLACES = BAY_WORLD.landings.length;
export const LOOK_S = 10;                          // everybody is there and looks round, nobody moves
const TAKE_EVERY = 6;                              // ticks: a man walking over a thing has it within a tenth of a second
const _hit = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };
const LAG_M = 0.6;                                 // m more for one who asked for a gun: what his phone showed him is a moment old
/** Whether a room with this config is one of these. */
export const isBay = (config) => config.mode === MODE.BR && config.map === BAY_MAP;

export class BayMatch extends Match {
  constructor(config) {
    if (config.players.length > PLACES) throw new Error(`the big map has ${PLACES} places to land`);
    super({ ...config, rules: null });
    this.bay = true;
    this.rules.zone = false;
    this.rules.gun = 'random';                     // (nobody picks: ROUND and WELCOME say so)
    this.water = null;                             // begin(): from the room's own random numbers
    this.loot = null;
    this.gone = 0;                                 // so many of `goes` are away
    this.goes = [];
    this.told = 0;                                 // so many of the water's order have been told
    this.placed = [];                              // the slots that went out, the first one first
    for (const f of this.fighters) if (f) { f.place = 0; f.outAt = -1; f.wet = 0; f.depth = 0; this._bare(f); }
  }

  /** A place to land for each slot, by lot: never two on one. */
  spawnOf(f, out) {
    if (!this.lots) {
      this.lots = BAY_WORLD.landings.map((_, i) => i);
      for (let i = this.lots.length - 1; i > 0; i--) {
        const j = this.rng.int(i + 1);
        [this.lots[i], this.lots[j]] = [this.lots[j], this.lots[i]];
      }
    }
    const l = BAY_WORLD.landings[this.lots[f.slot % PLACES]];
    out.x = l.x; out.y = l.y + 0.05; out.z = l.z; out.yaw = l.yaw + Math.PI;      // (looking inland)
    return out;
  }

  /** With empty hands, no kit and no armour: as everybody steps out of his boat. */
  _place(f) {
    super._place(f);
    f.wantHand = C.FISTS;
    this._bare(f);
    C.syncMove(f);
  }

  /** f with nothing. Its guns: f.gunId in the first hand (C.GUN), f.side in the second (C.SIDE), never only there. */
  _bare(f) {
    f.gunId = f.side = C.NO_WEAPON;
    f.weapons[C.SIDE].set(C.FISTS_ID);
    f.current = C.FISTS;
    f.medkits = f.walls = f.frags = 0;
    this._wear(f, KIND.VEST, 0);
    this._wear(f, KIND.HELMET, 0);
  }

  /** f.vest and f.helmet: the share of a hit they keep off (combat.js), beside them the level that lies there and is told. */
  _wear(f, kind, level) {
    if (kind === KIND.VEST) { f.vestLevel = level; f.vest = VEST[level]; } else { f.helmetLevel = level; f.helmet = HELMET[level]; }
  }

  _kit() {}                                        // (nothing comes by itself)

  _nextRound() {
    this.water = BayWater.fair(this.rng.u32());
    this.loot = new BayLoot(this.rng);
    this.goes = this.water.goneAt.map((at, g) => ({ at, g })).filter((o) => o.at < Infinity).sort((a, b) => a.at - b.at);
    this.barriers = false;
    this.gun = C.NO_WEAPON;
    for (const f of this.fighters) {
      if (!f) continue;
      f.status = f.left ? STATUS.OUT : STATUS.UP;
      if (f.left) { this._last(f); continue; }
      this._place(f);
      f.holdFire = true;
      f.frozen = true;                             // (he looks round: the look goes on, the feet do not)
    }
    this._setPhase(PHASE.PREP, ticksOf(LOOK_S));
    this.firstPrep = this.tick;
  }

  /** A match is one round: a room that stops in it cannot go on fairly (nobody knows what was taken): VOID. */
  resume() { throw new Error('a match on the big map does not begin again'); }

  _startFight() {
    for (const f of this.fighters) if (f && !f.left) { f.holdFire = false; f.frozen = false; }
    this.fightStart = this.tick;
    this._setPhase(PHASE.FIGHT, ticksOf(LAST_S));
  }

  /** Seconds since the fight began. */
  get at() { return this.phase === PHASE.FIGHT ? (this.tick - this.fightStart) * DT : 0; }

  _phaseStep() {
    if (this.phase !== PHASE.PREP && this.phase !== PHASE.FIGHT) return;
    const up = this.fighters.filter((f) => f && f.status === STATUS.UP);
    if (up.length <= 1) return this._over(up[0] ?? this.fighters[this.placed.at(-1)]);
    if (this.phase === PHASE.PREP) {
      if (this.tick >= this.phaseEnd) this._startFight();
      return;
    }
    const t = this.at;
    while (this.gone < this.goes.length && t >= this.goes[this.gone].at) {
      for (const i of BAY_WORLD.groups[this.goes[this.gone].g].boxes) this.world.setBox(i, false);
      this.gone++;
    }
    this.told = this.water.told(t);
    if (t >= LAST_S) return this._over(up.reduce((a, b) => (b.hp > a.hp ? b : a)));
    for (const f of up) this._wade(f, t);
    if (this.tick % TAKE_EVERY === 0) {            // (another one is asked first each time)
      const n = up.length, first = (this.tick / TAKE_EVERY) % n;
      for (let i = 0; i < n; i++) if (up[(first + i) % n].status === STATUS.UP) this._walksOver(up[(first + i) % n]);
    }
  }

  _result(winner, reason) {
    const r = super._result(winner, reason);
    for (const x of r.players) x.place = this.fighters[x.slot].place;
    return r;
  }

  _over(winner) {
    if (winner) { winner.place = 1; this.scores[winner.team] = 1; }
    for (const f of this.fighters) if (f && f.place === 0) f.place = 2;        // (the time was over with two standing)
    this.lastWinner = winner ? winner.team : NONE;
    this._conclude(winner ? winner.team : NONE, RESULT_REASON.ROUNDS);
  }

  /** The water round a man: his pace in it, what it costs him after three seconds, and no med kit where it is that deep. */
  _wade(f, t) {
    const b = f.m.body;
    f.depth = Math.max(0, this.water.level(regionAt(b.x, b.z), t) - b.y);
    f.inFlood = f.depth > HIP;
    f.m.ruleSpeed = wade(f.depth);
    f.wet = wetAfter(f.wet, f.depth, DT);
    f.outside = f.wet;
    const cost = costOf(f.wet);
    if (cost > 0 && f.inFlood) {
      const dealt = C.takeDamage(this, f, cost * DT, C.ZONE.STORM, null, C.CAUSE.ZONE);
      if (dealt > 0) f.zoneHurt += dealt;
    }
  }

  _fighterStep(f, inp) {
    if (inp) {
      if (inp.hand === C.SIDE && f.side === C.NO_WEAPON) inp.hand = f.wantHand;
      if (!mayRun(f.depth)) { inp.buttons &= ~BTN.SPRINT; f.m.sprinting = false; }
    }
    super._fighterStep(f, inp);
  }

  // ------------------------------------------------------------ out

  /** f goes out now: its place counts from the end, and what it had lies where it stood. */
  _last(f) {
    if (f.place) return;
    let up = 0;
    for (const o of this.fighters) if (o && o !== f && o.status === STATUS.UP) up++;
    f.place = up + 1;
    f.outAt = this.tick;
    this.placed.push(f.slot);
    if (this.loot && this.phase === PHASE.FIGHT) this._bundle(f);
  }

  _out(f, by, headshot, cause) {
    super._out(f, by, headshot, cause);
    this._last(f);
  }

  /** The ground dx, dz beside a man's feet: not through a wall and not over an edge (then the ground right under him). */
  _spot(b, dx, dz) {
    const w = this.world, far = Math.hypot(dx, dz), y = b.y + 0.5;
    const down = (x, z) => (w.raycast(x, y, z, 0, -1, 0, 60, LAYER_WORLD, _hit) ? y - _hit.t : b.y);
    if (!w.raycast(b.x, y, b.z, dx / far, 0, dz / far, far + 0.1, LAYER_WORLD, _hit)) {
      const at = down(b.x + dx, b.z + dz);
      if (at > b.y - 1) return { x: b.x + dx, y: at, z: b.z + dz };
    }
    return { x: b.x, y: down(b.x, b.z), z: b.z };
  }

  _bundle(f) {
    const b = f.m.body, put = (k, t) => this.loot.put({ ...t, ...this._spot(b, Math.cos(k * 1.3) * 0.7, Math.sin(k * 1.3) * 0.7) });
    if (f.gunId !== C.NO_WEAPON) put(0, gunOf(f, C.GUN));
    if (f.side !== C.NO_WEAPON) put(4, gunOf(f, C.SIDE));
    if (f.medkits > 0) put(1, { kind: KIND.MEDKIT, count: f.medkits });
    if (f.walls > 0) put(2, { kind: KIND.WALL, count: f.walls });
    if (f.frags > 0) put(3, { kind: KIND.GRENADE, count: f.frags });
    if (f.vestLevel > 0) put(2.4, { kind: KIND.VEST, count: f.vestLevel });
    if (f.helmetLevel > 0) put(3.4, { kind: KIND.HELMET, count: f.helmetLevel });
    this._bare(f);
  }

  /** LEAVE, or away for too long: out at that moment. */
  leave(slot) {
    const f = this.fighter(slot);
    if (!f || f.left) return;
    f.left = true;
    f.gone = true;
    if (this.phase === PHASE.END || this.phase === PHASE.VOID) return;
    const was = f.status === STATUS.UP && this.phase !== PHASE.LOBBY;
    f.status = STATUS.OUT;
    if (was) this._last(f);
    if (f.alive) C.die(f);
    if (this.fighters.every((o) => !o || o.left)) this.voidMatch(this.tick);
  }

  // ------------------------------------------------------------ things

  _walksOver(f) {
    const b = f.m.body;
    for (const t of this.loot.things) {
      if (!t) continue;
      const near = BayLoot.within(t, b, REACH);
      if (t.not === f.slot) {
        if (!BayLoot.within(t, b, REACH + 1)) t.not = -1;                      // (he put it down and went away)
        continue;
      }
      if (near) this._have(f, t);
    }
  }

  /** f takes of t what it has room for. */
  _have(f, t) {
    const some = (name, most) => {
      const n = Math.min(t.count, most - f[name]);
      if (n <= 0) return;
      f[name] += n;
      if (n === t.count) this.loot.take(t);
      else { t.count -= n; t.v = ++this.loot.v; }
    };
    if (t.kind === KIND.MEDKIT) return some('medkits', CARRY.medkits);
    if (t.kind === KIND.WALL) return some('walls', CARRY.walls);
    if (t.kind === KIND.GRENADE) return some('frags', CARRY.frags);
    if (t.kind === KIND.GUN) { if (f.gunId === C.NO_WEAPON) this._arm(f, t); return; }
    if (t.kind === KIND.VEST || t.kind === KIND.HELMET) {                      // (the better one; his old one lies there then)
      const had = t.kind === KIND.VEST ? f.vestLevel : f.helmetLevel;
      if (t.count <= had) return;
      this.loot.take(t);
      this._wear(f, t.kind, t.count);
      if (had > 0) this.loot.put({ kind: t.kind, count: had, ...this._before(f) });
      return;
    }
    let had = false;                                                           // a box of rounds: for each gun, up to its reserve
    for (const hand of [C.GUN, C.SIDE]) {
      const w = f.weapons[hand];
      if ((hand === C.GUN ? f.gunId : f.side) === C.NO_WEAPON || w.reserve >= w.def.reserve) continue;
      w.reserve = Math.min(w.def.reserve, w.reserve + ROUNDS_MAGS * w.def.mag);
      had = true;
    }
    if (had) this.loot.take(t);
  }

  /** The gun t into a free hand, else in place of the one he holds, which lies there then; drawn at once when that hand is out
   *  or he has no gun in it (what his phone last asked for stays asked: rules.js _input). */
  _arm(f, t) {
    const hand = f.gunId === C.NO_WEAPON ? C.GUN : f.side === C.NO_WEAPON || f.current === C.SIDE ? C.SIDE : C.GUN, w = f.weapons[hand];
    this.loot.take(t);
    C.cancelHeal(f);
    if ((hand === C.GUN ? f.gunId : f.side) !== C.NO_WEAPON) this.loot.put({ ...gunOf(f, hand), ...this._before(f) });
    w.set(t.gun);
    w.ammo = t.ammo; w.reserve = t.reserve;
    if (hand === C.GUN) f.gunId = t.gun; else f.side = t.gun;
    if (f.current === hand || f.current === C.FISTS) this._draw(f, hand);
  }

  _draw(f, hand) {
    f.weapon().cancelReload();
    f.current = hand;
    f.weapon().cooldown = f.weapon().def.equip;
    f.ads = false;
    C.syncMove(f);
  }

  /** TAKE: the gun he stands at (_arm), or anything else he needs. 0 when done, else the ERROR code (NOT_NOW). */
  take(slot, id) {
    const f = this.fighter(slot), t = this.loot?.things[id];
    if (this.phase !== PHASE.FIGHT || !f || f.status !== STATUS.UP || f.throwLeft > 0) return 3;
    if (!t || !BayLoot.within(t, f.m.body, LIST + LAG_M)) return 3;
    if (t.kind === KIND.GUN) this._arm(f, t); else this._have(f, t);
    return 0;
  }

  /** DROP: 0 the gun he holds (with bare fists: his first), 1 a med kit, 2 a wall, 3 a grenade. */
  drop(slot, what) {
    const f = this.fighter(slot);
    if (this.phase !== PHASE.FIGHT || !f || f.status !== STATUS.UP || f.throwLeft > 0) return 3;
    return this._putDown(f, what) ? 0 : 3;
  }

  /** On the ground before him; he himself has it again only once he went away from it. */
  _before(f) {
    return { ...this._spot(f.m.body, -Math.sin(f.m.yaw) * 0.6, -Math.cos(f.m.yaw) * 0.6), not: f.slot };
  }

  _putDown(f, what) {
    const at = this._before(f);
    if (what === 0) {
      if (f.gunId === C.NO_WEAPON) return false;
      const hand = f.current === C.SIDE ? C.SIDE : C.GUN;
      if (this.loot.put({ ...gunOf(f, hand), ...at }) < 0) return false;
      f.weapon().cancelReload();
      if (hand === C.GUN) {                                                    // (the other one comes into the first hand)
        [f.weapons[C.GUN], f.weapons[C.SIDE]] = [f.weapons[C.SIDE], f.weapons[C.GUN]];
        f.gunId = f.side;
      }
      f.side = C.NO_WEAPON;
      f.weapons[C.SIDE].set(C.FISTS_ID);
      if (f.current !== C.FISTS) this._draw(f, f.gunId === C.NO_WEAPON ? C.FISTS : C.GUN);
      return true;
    }
    const [name, kind] = [null, ['medkits', KIND.MEDKIT], ['walls', KIND.WALL], ['frags', KIND.GRENADE]][what] ?? [];
    if (!name || f[name] <= 0 || this.loot.put({ kind, ...at }) < 0) return false;
    if (name === 'medkits') C.cancelHeal(f);
    f[name]--;
    return true;
  }
}

/** The gun in f's hand as a thing. */
const gunOf = (f, hand) => ({ kind: KIND.GUN, gun: f.weapons[hand].id, ammo: f.weapons[hand].ammo, reserve: f.weapons[hand].reserve });
