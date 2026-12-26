// The match on the room (design/MATCH_SERVER.txt ROOM LIFECYCLE, MOVEMENT, COMBAT): the phases
// and rounds of arena.gd (1 v 1) and team_arena.gd with team_referee.gd (DUO, SQUAD; any number of
// teams, so a BR is the same code), the picks and their cooldowns (round_rules.gd), the safe zone,
// knock, bleed and revive, the shield walls and frags in the room, a custom room's rules
// (room_rules.gd), and every fighter's tick in fighter.gd's order. Inputs only ever ask: every
// position, hit and number here is the room's own.
//
// No sockets and no clock here: the room (room.js) gives each tick's inputs and sends what this
// records (the ROUND state, the events, the result).

import { World } from './world.js';
import { Mover, stepMove, setStance, setSprint, doJump, STAND, CROUCH, PRONE } from './motion.js';
import { initBody, fitStance, moveBody } from './bodies.js';
import * as C from './combat.js';
import {
  FIGHTER, ROUND, ARENA, TEAM, ROOM, KIT, WEAPON_IDS, SHIELD, PLAYER,
} from './gen/weapons.js';
import CARGO from './gen/map_cargo.js';
import COACH from './gen/map_coach.js';
import { withSteps } from './steps.js';
import { FIRST_MAP } from './maps.js';
import { PHASE, MODE, EV, BTN, NONE, q } from './codec.js';
import { Counter, ORDER, SHOP, NO_GUN, itemsOf, vestStops, helmetStops } from './shop.js';

export const TICK_HZ = 60;
export const DT = 1 / TICK_HZ;
export const ticksOf = (s) => Math.round(s * TICK_HZ);

/** The maps this server has, by their number (maps.js), each with its pallets as steps (steps.js). */
export const MAPS = { [FIRST_MAP]: withSteps(CARGO), [COACH.map]: withSteps(COACH) };
export const DRAW = 254;                 // ROUND's last winner when a round was a draw
/** DOWN's weapon byte when no gun did it */
export const DOWN_BY = { FRAG: 254, ZONE: 253, FALL: 252, BLEED: 251 };
export const DOWN_FLAG = { HEADSHOT: 1, KNOCKED: 2, OUT: 4 };
export const ROUND_FLAG = { BARRIERS: 1, ZONE: 2 };
export const RULE_FLAG = { AMMO: 1, WALLS: 2, FRAGS: 4, THROW: 8, ZONE: 16, AIM: 32 };
export const GUN_MODE = { pick: 0, fixed: 1, random: 2, counter: 3 };   // (counter: the rule `shop`, core/shop.js)
export const RESULT_REASON = { ROUNDS: 0, LEFT: 1, VOID: 2 };
export const END_S = 10;                 // the sockets close this long after RESULT
export const DEAL_PREP_S = 10;           // a dealt match's first prep; every later one is PREP_SHORT (nobody picks)
/** The pick is over this long after the last SELECT, then the prep goes on as a round's without a pick (PREP_SHORT): one sees
 *  what was taken, and a phone with 200 ms to the room has the gun before PREPARE counts. */
export const PICK_SEEN_S = 0.6;
/** GUN COUNTER: everybody is READY, and the fight begins so much later (Arena.Shop.cs SHOP_READY_S). */
export const SHOP_READY_S = 3;
const STATUS = { UP: 0, KNOCKED: 1, OUT: 2 };
const ZONE_DPS = [5, 10, 20];            // arena.gd _update_zone: < 10 s outside, < 20 s, after
const ZONE_TELL_S = 1;                   // zone damage is told (HURT) once a second
const START_DEEP = 6, START_HALF = 3;    // m: a start room behind the hall's end wall, its depth and half its width (map_builder.gd AL_D, AL_HW)
const ZONE_BEYOND = 1.8;                 // m: the zone starts this far beyond the farthest floor of the hall (RoundRules.ZONE_BEYOND)
const STEP_S = 0.45;                     // a running fighter's footstep (NOISE)
const STEP_SPEED = 2.2;                  // m/s: slower is quiet
const MAX_FRAGS = 64;
const PITCH_MIN = C.PITCH_MIN, PITCH_MAX = C.PITCH_MAX;
const N = C.N;

const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
const lerp = (a, b, t) => a + (b - a) * t;

/**
 * The zone's radius at the start of a round: just beyond the farthest floor (a corner of the hall, or of a start room), so that it
 * is on its way as soon as stage 2 begins; never more than the map's own number, and that alone for a map without start rooms.
 */
export function zoneStartFor(map) {
  if (!map.spawn_a) return map.zone_start_radius;
  const K = map.constants;
  const farthest = Math.max(Math.hypot(K.HX, K.HZ), Math.hypot(K.HX + START_DEEP, Math.abs(map.spawn_a[2]) + START_HALF));
  return Math.min(map.zone_start_radius, farthest + ZONE_BEYOND);
}

// ---------------------------------------------------------------- the room's rules (room_rules.gd)

/**
 * room_rules.gd sanitize: a custom room's rules from untrusted data, every value one of its
 * choices (anything else: the default); the rounds any number cut to 1 .. 7. A fresh object.
 */
export function sanitizeRules(r = {}) {
  const D = ROOM.DEFAULTS;
  const pick = (v, choices, fallback) => (choices.includes(v) ? v : fallback);
  const bool = (v, fallback) => (typeof v === 'boolean' ? v : fallback);
  const rounds = typeof r.rounds === 'number' && Number.isFinite(r.rounds) ? clamp(Math.trunc(r.rounds), 1, 7) : D.rounds;
  return {
    rounds,
    ammo: bool(r.ammo, D.ammo),
    walls: bool(r.walls, D.walls),
    frags: bool(r.frags, D.frags),
    throw: bool(r.throw, D.throw),
    hp: pick(r.hp, ROOM.HP, D.hp),
    speed: pick(r.speed, ROOM.SPEED, D.speed),
    jump: pick(r.jump, ROOM.JUMP, D.jump),
    gun: pick(r.gun, ROOM.GUNS, D.gun),
    gun_id: pick(r.gun_id, KIT.PICKABLE, D.gun_id),
    zone: bool(r.zone, D.zone),
    aim: bool(r.aim, D.aim),
    shop: r.gun === 'counter',                    // GUN COUNTER (a team room's: core/shop.js)
  };
}

export function ruleFlags(r) {
  return (r.ammo ? RULE_FLAG.AMMO : 0) | (r.walls ? RULE_FLAG.WALLS : 0) | (r.frags ? RULE_FLAG.FRAGS : 0)
    | (r.throw ? RULE_FLAG.THROW : 0) | (r.zone ? RULE_FLAG.ZONE : 0) | (r.aim ? RULE_FLAG.AIM : 0);
}

// ---------------------------------------------------------------- picks (round_rules.gd)

export const pickRoundOf = (r) => r - ((r - 1) % ROUND.PICK_ROUNDS);

/** Rounds `gun` (a weapon index) still waits at the pick of round r; picks: pick round -> gun. */
export function cooldownLeft(gun, r, picks) {
  let left = 0;
  for (const [p, g] of picks) {
    if (g !== gun || p >= r) continue;
    const lastOut = p + ROUND.PICK_ROUNDS - 1 + ROUND.COOLDOWN_ROUNDS;
    if (r <= lastOut) left = Math.max(left, lastOut - r + 1);
  }
  return left;
}

/** `gun` when it is pickable and free at round r, else the first free one (legal_pick). */
export function legalPick(gun, r, picks) {
  if (gun >= 0 && gun < C.PICKABLE_COUNT && cooldownLeft(gun, r, picks) === 0) return gun;
  for (let g = 0; g < C.PICKABLE_COUNT; g++) if (cooldownLeft(g, r, picks) === 0) return g;
  return 0;
}

export function pickMask(r, picks) {
  let m = 0;
  for (let g = 0; g < C.PICKABLE_COUNT; g++) if (cooldownLeft(g, r, picks) === 0) m |= 1 << g;
  return m;
}

/** Every gun of the pick once, shuffled: the order a dealt match has them in. */
function dealGuns(rng) {
  const guns = Array.from({ length: C.PICKABLE_COUNT }, (_, g) => g);
  for (let i = guns.length - 1; i > 0; i--) {
    const k = rng.int(i + 1);
    [guns[i], guns[k]] = [guns[k], guns[i]];
  }
  return guns;
}

/** arena.gd match_over_after: a side has the rounds to win, or that was the last round. */
export function matchOverAfter(r, scores, goal) {
  return scores.some((s) => s >= goal) || r >= Math.min(2 * goal - 1, ARENA.MAX_ROUNDS);
}

/** team_arena.gd spawn_spot: member `index` of a team beside / behind its alcove's spot. */
export function spawnSpot(base, yaw, index, out) {
  const side = TEAM.SPAWN_SIDE * (index % 2 === 0 ? -1 : 1);
  const back = TEAM.SPAWN_BACK * Math.floor(index / 2);
  const c = Math.cos(yaw), s = Math.sin(yaw);
  out.x = base[0] + c * side + s * back;
  out.y = base[1];
  out.z = base[2] - s * side + c * back;
  return out;
}

// ---------------------------------------------------------------- the match

/** A shield wall standing in the room. */
class Wall {
  constructor(slot) {
    this.slot = slot; this.on = false; this.id = 0; this.team = 0; this.by = -1;
    this.x = 0; this.y = 0; this.z = 0; this.yaw = 0; this.hp = 0; this.life = 0;
  }
}

/**
 * config: { mode (MODE), map (its number, maps.js; none: 1), teams (count), maxPlayers, players:
 * [{slot, team}], rules (a custom room's, or null), deal (true: a 1 v 1 without rules of its own whose guns are dealt, a new
 * one for both every PICK_ROUNDS rounds, each once until all have been; the phones are told of it as
 * of a room's RANDOM), seed (from the host: where the room's random numbers start, combat.js Rng) }.
 */
export class Match {
  constructor(config) {
    this.mode = config.mode;
    this.team = this.mode !== MODE.SOLO;          // knock and revive (team_referee.gd)
    this.teams = config.teams ?? 2;
    this.maxPlayers = config.maxPlayers;
    // a room's rules (RoomRules.new: a non-empty dictionary), else today's; a team match that is
    // not a custom room's plays to TEAM_ROUNDS_TO_WIN (team_arena.gd)
    const r = config.rules;
    this.custom = !!r && typeof r === 'object' && Object.keys(r).length > 0;
    this.rules = sanitizeRules(this.custom ? r : {});
    if (!this.custom && this.team) this.rules.rounds = TEAM.TEAM_ROUNDS_TO_WIN;
    this.dealt = null;                            // the guns of a dealt match, in their order (begin)
    this.deal = config.deal === true && !this.team && !this.custom;
    if (this.deal) this.rules.gun = 'random';
    this.goal = this.mode === MODE.BR ? 1 : this.rules.rounds;
    this.mapId = config.map ?? FIRST_MAP;
    this.map = MAPS[this.mapId];
    if (!this.map) throw new Error(`no map ${this.mapId}`);
    this.counter = this.team && this.rules.shop ? new Counter(config.players, this.teams) : null;   // GUN COUNTER
    this.shopTold = 0;                            // the teams whose counter changed (a bit each: the room tells them)
    this.world = new World(this.map, Math.min(Math.max(32, this.maxPlayers * 2), 256));
    this.mover = new Mover(this.world);
    this.mover.fit = (m, s, force) => this._fit(m, s, force);
    this.rng = new C.Rng(config.seed ?? 1);
    this.fighters = [];                           // by slot (null: nobody has it)
    this.solids = [];                             // every fighter's move state (the living ones are solid: bodies.js)
    this.teamSize = new Array(this.teams).fill(0);
    for (const p of config.players) {
      const f = new C.Fighter(p.slot, p.team);
      f.wantHand = C.GUN; f.wantStance = STAND;
      f.status = STATUS.UP;
      f.knocker = -1;
      f.knockCause = C.CAUSE.GUN;
      f.left = false;
      f.lastPick = NONE;                          // team rounds: its pick this round (else NONE)
      f.look = { x: 0, y: 0, z: -1 };             // the look's unit vector now
      f.lookPrev = { x: 0, y: 0, z: -1 };         // ... a tick ago
      f.lookPrev2 = { x: 0, y: 0, z: -1 };        // ... two ticks ago
      f.wasFiring = false;
      f.assist = false;
      f.view = -1;
      initBody(f.m, p.slot);                      // (bodies.js: the numbers its body's rules keep)
      this.fighters[p.slot] = f;
      this.solids.push(f.m);
      this.teamSize[p.team]++;
    }
    this.stage2 = this.team && Math.max(...this.teamSize) >= 4 ? ROUND.SQUAD_STAGE2_S : ROUND.STAGE2_S;
    this.tick = 0;
    this.time = 0;
    this.phase = PHASE.LOBBY;
    this.round = 0;
    this.phaseStart = 0;
    this.phaseEnd = 0;
    this.scores = new Array(this.teams).fill(0);
    this.lastWinner = NONE;
    this.barriers = true;
    this.gun = C.NO_WEAPON;                       // the 1 v 1 round's gun
    this.picker = NONE;
    this.pickOver = false;                        // this prep's pick is made (_pickIsOver)
    this.picks = new Map();                       // pick round -> weapon index (the cooldowns)
    this.zoneFrom = { x: this.map.zone_center[0], z: this.map.zone_center[2] };
    this.zoneTo = { x: this.zoneFrom.x, z: this.zoneFrom.z };
    this.zoneStartR = zoneStartFor(this.map);
    this.zoneR = this.zoneStartR;
    this.zoneX = this.zoneFrom.x; this.zoneZ = this.zoneFrom.z;
    this.fightStart = 0;
    this.settleUntil = -1;
    this.result = null;
    this.roundChanged = true;
    this.events = [];                             // this tick's (the room takes them)
    this.walls = [];
    for (let s = 0; s < this.world.wallSlots; s++) this.walls.push(new Wall(s));
    this.wallIds = 0;
    this.frags = [];
    for (let i = 0; i < MAX_FRAGS; i++) this.frags.push(new C.Frag());
    this.fragIds = 0;
    this.listener = null;                         // the room's measures (measures.js: its gun shots)
    // what a restarted room starts the round that was going from (PERSISTENCE): taken as each
    // round begins (roundSaveTick: the tick it was taken on)
    this.roundSave = null;
    this.roundSaveTick = -1;
    this.blast = null;                            // the frag going off now (HURT's source)
    this.world.setBarriers(true);
    for (const f of this.fighters) if (f) this._place(f);
    for (const f of this.fighters) if (f) { f.frozen = true; f.holdFire = true; }
  }

  // ------------------------------------------------------------ what the room asks

  fighter(slot) {
    return this.fighters[slot] ?? null;
  }

  /** LOBBY -> the first round's PREP (the room decides when). */
  begin(tick) {
    if (this.phase !== PHASE.LOBBY) return;
    this.tick = tick;
    this.round = 1;
    if (this.deal) this.dealt = dealGuns(this.rng);
    this._saveRound();
    this._nextRound(true);
  }

  /**
   * A restarted room (PERSISTENCE): the round that was going begins again from its start, with
   * the scores, picks, guns, numbers and departures it began with (s: a roundSave). LOBBY only.
   */
  resume(s, tick) {
    if (this.phase !== PHASE.LOBBY) return false;
    if (!(Number.isInteger(s.round) && s.round >= 1 && s.rng.length === this.rng.s.length)) throw new Error('not a round start');
    if (this.deal && s.dealt?.length !== C.PICKABLE_COUNT) throw new Error('not a dealt round start');
    this.tick = tick;
    this.round = s.round;
    for (let t = 0; t < this.teams; t++) this.scores[t] = s.scores[t] | 0;
    this.lastWinner = s.lastWinner;
    this.gun = s.gun;
    this.picks = new Map(s.picks);
    if (this.deal) this.dealt = s.dealt;
    if (this.counter) this.counter.load(s.shop);
    this.rng.s.set(s.rng);
    for (const x of s.fighters) {
      const f = x ? this.fighters[x.slot] : null;
      if (!f) continue;
      f.left = x.left === true;
      f.gone = f.left;
      if (f.left) C.die(f);                       // out before this round began, as leave() left it
      f.gunId = x.gunId;
      for (const k of Object.keys(f.stats)) if (Number.isFinite(x.stats[k])) f.stats[k] = x.stats[k];
    }
    this._saveRound();
    this._nextRound(this.round === 1);
    return true;
  }

  /** The round's start as resume() takes it (plain data: the host stores it as it is). */
  _saveRound() {
    this.roundSaveTick = this.tick;
    this.roundSave = {
      round: this.round, scores: [...this.scores], lastWinner: this.lastWinner, gun: this.gun, picks: [...this.picks],
      rng: Array.from(this.rng.s),
      fighters: this.fighters.filter(Boolean).map((f) => ({ slot: f.slot, left: f.left, gunId: f.gunId, stats: { ...f.stats } })),
    };
    if (this.deal) this.roundSave.dealt = this.dealt;
    if (this.counter) this.roundSave.shop = this.counter.save();
  }

  /** Nobody came, or a restart could not resume: VOID, nobody wins. */
  voidMatch(tick) {
    if (this.phase === PHASE.END || this.phase === PHASE.VOID) return;
    this.tick = tick;
    this._freezeAll();
    this._setPhase(PHASE.VOID, ticksOf(END_S));
    this.result = this._result(NONE, RESULT_REASON.VOID);
  }

  /**
   * A PICK from slot: 0 when taken, else the ERROR code (3 NOT_NOW, 4 BAD_PICK). 1 v 1: the
   * picker of a pick round, once, a free gun (round_rules.gd). Teams: anyone in the prep, any
   * pickable gun, again until the fight.
   */
  pick(slot, gun) {
    const f = this.fighter(slot);
    if (!f || f.left || this.phase !== PHASE.PREP) return 3;
    if (this.counter) return this._order(f, gun);
    if (this.rules.gun !== 'pick') return 3;
    if (!this.team) {
      if (slot !== this.picker || this.gun !== C.NO_WEAPON) return 3;
      if (!(gun >= 0 && gun < C.PICKABLE_COUNT) || cooldownLeft(gun, this.round, this.picks) > 0) return 4;
      this._applyRoundGun(gun);
      this._pickIsOver();
      return 0;
    }
    if (!(gun >= 0 && gun < C.PICKABLE_COUNT)) return 4;
    f.lastPick = gun;
    C.setLoadout(f, gun);
    this._kit(f);
    this._pickIsOver();
    return 0;
  }

  /** GUN COUNTER: one order (core/shop.js ORDER, in PICK's number). 0 when it is done, else 4 BAD_PICK. */
  _order(f, code) {
    if (!this.counter.order(f.slot, code)) return 4;
    this._kit(f);
    if (code >= ORDER.TAKE && code < ORDER.READY) this._kit(this.fighters[code - ORDER.TAKE]);
    this.shopTold |= 1 << f.team;
    this._pickIsOver();
    return 0;
  }

  /**
   * Everyone who picks has picked: nobody waits for the rest of the pick's time. The prep ends PICK_SEEN_S + PREP_SHORT from
   * now, never later than it would have; a pick that is changed after that moves nothing. Who is away has not picked: the
   * others wait for it as long as the prep lasts anyway. (GUN COUNTER: everyone READY, SHOP_READY_S from now.)
   */
  _pickIsOver() {
    if (this.phase !== PHASE.PREP || this.pickOver || !this._everyonePicked()) return;
    this.pickOver = true;
    const end = this.tick + ticksOf(this.counter ? SHOP_READY_S : PICK_SEEN_S + ARENA.PREP_SHORT);
    if (end >= this.phaseEnd) return;
    this.phaseEnd = end;
    this.roundChanged = true;
  }

  _everyonePicked() {
    if (this.counter) return this.counter.allReady();
    if (this.rules.gun !== 'pick') return false;
    return this.team ? !this.fighters.some((f) => f && !f.left && f.lastPick === NONE) : this.gun !== C.NO_WEAPON;
  }

  /** The slot is gone for good (LEAVE, or 30 s away): out for the rest of the match. */
  leave(slot) {
    const f = this.fighter(slot);
    if (!f || f.left) return;
    f.left = true;
    f.gone = true;
    if (this.counter) { this.counter.leave(slot); this.shopTold |= 1 << f.team; }
    if (this.phase === PHASE.END || this.phase === PHASE.VOID) return;
    if (f.alive) {
      this._cancelRevivesOf(f);
      C.die(f);
    }
    f.status = STATUS.OUT;
    if (this.team) this._wipeIfNoneUp(f.team);
    // a side with nobody left loses the match at once (1 v 1: the other side wins)
    const present = new Set();
    for (const o of this.fighters) if (o && !o.left) present.add(o.team);
    if (present.size === 1 && this.phase !== PHASE.LOBBY) {
      const [winner] = present;
      this._conclude(winner, RESULT_REASON.LEFT);
    } else if (present.size === 0) {
      this.voidMatch(this.tick);
    } else if (this.team) this._pickIsOver();      // (the last one the others waited for)
  }

  // ------------------------------------------------------------ the tick

  /**
   * Steps one tick: the phase's clock, then every fighter with its input (input(slot): this tick's
   * {mx, my, yaw, pitch, buttons, hand, stance, view} or null for nobody's), the frags and the walls.
   */
  step(tick, input) {
    this.tick = tick;
    this.time = tick * DT;
    this._phaseStep();
    for (const f of this.fighters) if (f) this._fighterStep(f, f.left ? null : input(f.slot));
    if (this.phase === PHASE.FIGHT) this._revives();
    this._fragsStep();
    this._wallsStep();
    for (const f of this.fighters) if (f) f.remember(tick);
  }

  _phaseStep() {
    const t = this.tick;
    switch (this.phase) {
      case PHASE.PREP:
        if (t >= this.phaseEnd) this._startFight();
        break;
      case PHASE.FIGHT:
        this._zoneStep();
        if (this.phase !== PHASE.FIGHT) break;
        if (this.settleUntil >= 0) {
          if (t >= this.settleUntil) this._decide(false);
        } else if (this._winner() !== -1) {
          this.settleUntil = t + ticksOf(ARENA.DEATH_SETTLE_S);
        } else if (t >= this.phaseEnd) {
          this._decide(true);
        }
        break;
      case PHASE.BREAK:
        if (t >= this.phaseEnd) {
          this.round++;
          this._saveRound();
          this._nextRound(false);
        }
        break;
      default:
        break;
    }
  }

  // ------------------------------------------------------------ rounds

  _setPhase(phase, length) {
    this.phase = phase;
    this.phaseStart = this.tick;
    this.phaseEnd = length > 0 ? this.tick + length : 0;
    this.roundChanged = true;
  }

  /** Where slot's fighter starts a round (1 v 1: its side's spot; teams: beside its mates). */
  spawnOf(f, out) {
    const a = f.team % 2 === 0;
    const base = a ? this.map.spawn_a : this.map.spawn_b;
    const yaw = a ? this.map.spawn_a_yaw : this.map.spawn_b_yaw;
    out.yaw = yaw;
    if (!this.team) {
      out.x = base[0]; out.y = base[1]; out.z = base[2];
      return out;
    }
    let index = 0;
    for (const o of this.fighters) if (o && o.team === f.team && o.slot < f.slot) index++;
    index += Math.floor(f.team / 2) * 4;          // (more than two teams: a BR's later teams behind)
    return spawnSpot(base, yaw, index, out);
  }

  _place(f) {
    const s = this.spawnOf(f, _spawn);
    C.resetForRound(f, s.x, s.y, s.z, s.yaw, this.rules.hp);
    f.m.bodyYaw = s.yaw;
    f.m.ruleSpeed = this.rules.speed / 100;
    f.m.ruleJump = Math.sqrt(this.rules.jump / 100);
    f.wantHand = f.current; f.wantStance = STAND;
    f.look.x = -Math.sin(s.yaw); f.look.y = 0; f.look.z = -Math.cos(s.yaw);
    copy(f.lookPrev, f.look); copy(f.lookPrev2, f.look);
    f.knocker = -1;
    this._kit(f);
  }

  /** arena.gd _apply_room_rules: the room's items and ammo on a fighter. */
  _kit(f) {
    if (this.counter) return this._dress(f);
    const r = this.rules;
    if (!r.throw) {
      f.walls = 0;
      f.frags = 0;
    } else {
      if (r.walls) f.walls = Math.min(9, ARENA.ROOM_SPAWN_CAP - f.wallsUsed);
      if (r.frags) f.frags = Math.min(9, ARENA.ROOM_SPAWN_CAP - f.fragsUsed);
    }
    if (r.ammo) for (const w of f.weapons) if (!w.infinite() && w.reserve < 300) w.reserve = 999;
  }

  /** GUN COUNTER: what the counter's book says of him, on the fighter: the gun (none: the side arm in its place), armour, things. */
  _dress(f) {
    const m = this.counter.men[f.slot], gun = m.gun === NO_GUN ? C.SIDEARM_ID : m.gun, it = itemsOf(m);
    if (f.gunId !== gun || f.weapons[C.GUN].id !== gun) {
      C.setLoadout(f, m.gun === NO_GUN ? C.DEFAULT_PICK : m.gun);
      f.gunId = gun;
      f.weapons[C.GUN].set(gun);
      C.syncMove(f);
    }
    f.vest = vestStops(m.vest);
    f.helmet = helmetStops(m.helmet);
    f.walls = it.walls; f.frags = it.frags; f.medkits = it.medkits;
  }

  /** _next_round / _reset_round, then _start_prep. */
  _nextRound(first) {
    for (const w of this.walls) if (w.on) this._removeWall(w, false);
    for (const g of this.frags) g.on = false;
    for (const f of this.fighters) {
      if (!f) continue;
      f.status = f.left ? STATUS.OUT : STATUS.UP;
      f.knocker = -1;
      if (f.left) continue;
      this._place(f);
      f.outside = 0; f.zoneHurt = 0; f.zoneHurtT = 0;
    }
    this.settleUntil = -1;
    this.world.setBarriers(true);
    this.barriers = true;
    this.zoneR = this.zoneStartR;
    this.zoneX = this.zoneFrom.x; this.zoneZ = this.zoneFrom.z;
    this.zoneTo.x = this.zoneFrom.x; this.zoneTo.z = this.zoneFrom.z;
    // the prep: the barriers up, nobody fires; the pick
    let prep;
    this.picker = NONE;
    this.pickOver = false;
    const forced = this._forcedGun();
    if (!this.team) {
      const pickRound = (this.round - 1) % ROUND.PICK_ROUNDS === 0;
      prep = pickRound ? ARENA.PREP_TIME : ARENA.PREP_SHORT;
      if (this.deal) prep = first ? DEAL_PREP_S : ARENA.PREP_SHORT;
      if (pickRound) {
        this.gun = C.NO_WEAPON;
        if (forced !== NONE) this._applyRoundGun(forced);
        else {
          const pickerTeam = Math.floor((this.round - 1) / ROUND.PICK_ROUNDS) % 2;
          const p = this.fighters.find((o) => o && o.team === pickerTeam && !o.left);
          this.picker = p ? p.slot : NONE;
          for (const f of this.fighters) if (f && !f.left) C.awaitPick(f);
        }
      }
    } else {
      prep = TEAM.TEAM_PREP_S;
      if (this.counter) {
        this.counter.begin(this.round, this.scores, this.goal);
        this.shopTold = -1;
        prep = SHOP.BUY_S;
      }
      this.gun = forced;
      for (const f of this.fighters) {
        if (!f || f.left) continue;
        f.lastPick = NONE;
        if (forced !== NONE) C.setLoadout(f, forced);
      }
    }
    for (const f of this.fighters) {
      if (!f || f.left) continue;
      f.holdFire = true;
      f.frozen = false;
      f.roundOver = false;
      this._kit(f);
    }
    this._setPhase(PHASE.PREP, ticksOf(prep));
    if (first) this.firstPrep = this.tick;
  }

  /** A dealt match's gun of this round, a custom room's ONE GUN or RANDOM at a pick (NONE: the pick as usual). */
  _forcedGun() {
    if (this.counter) return NONE;
    if (this.deal) return this.dealt[Math.floor((this.round - 1) / ROUND.PICK_ROUNDS) % this.dealt.length];
    if (this.rules.gun === 'fixed') return WEAPON_IDS.indexOf(this.rules.gun_id);
    if (this.rules.gun === 'random') return this.rng.int(C.PICKABLE_COUNT);
    return NONE;
  }

  _applyRoundGun(gun) {
    this.gun = gun;
    this.picks.set(pickRoundOf(this.round), gun);
    for (const f of this.fighters) {
      if (!f || f.left) continue;
      C.setLoadout(f, gun);
      f.wantHand = C.GUN;
      this._kit(f);
    }
    this.roundChanged = true;
  }

  _startFight() {
    // the picks nobody made: the 1 v 1's DEFAULT_PICK or the first gun off cooldown; a team
    // fighter keeps the gun it had
    if (!this.team && this.gun === C.NO_WEAPON) this._applyRoundGun(legalPick(C.DEFAULT_PICK, this.round, this.picks));
    if (this.counter) this.counter.close();
    for (const f of this.fighters) {
      if (!f || f.left) continue;
      if (f.awaitingPick) C.setLoadout(f, f.gunId === C.NO_WEAPON ? C.DEFAULT_PICK : f.gunId);
      f.holdFire = false;
      f.frozen = false;
      this._kit(f);
    }
    this.world.setBarriers(false);
    this.barriers = false;
    this.fightStart = this.tick;
    this.zoneR = this.zoneStartR;
    this.zoneX = this.zoneFrom.x; this.zoneZ = this.zoneFrom.z;
    this._zoneFinal(this.zoneTo);
    this.settleUntil = -1;
    this._setPhase(PHASE.FIGHT, ticksOf(ROUND.STAGE1_S + this.stage2));
  }

  /**
   * arena.gd zone_final_for: a random spot of the hall's floor, the last circle inside the walls
   * and its centre off the cover (each obstacle grown by 1 m), 16 tries, else the centre.
   */
  _zoneFinal(out) {
    const K = this.map.constants;
    const mx = K.HX - ARENA.ZONE_EDGE - 1, mz = K.HZ - ARENA.ZONE_EDGE - 1;
    out.x = this.zoneFrom.x; out.z = this.zoneFrom.z;
    for (let i = 0; i < 16; i++) {
      const x = this.rng.range(-mx, mx), z = this.rng.range(-mz, mz);
      let free = true;
      for (const o of this.map.obstacles) {
        if (x >= o[0] - 1 && x < o[0] + o[2] + 1 && z >= o[1] - 1 && z < o[1] + o[3] + 1) { free = false; break; }
      }
      if (free) { out.x = x; out.z = z; return out; }
    }
    return out;
  }

  /** The zone's circle now and its damage (arena.gd _update_zone). */
  _zoneStep() {
    if (!this.rules.zone) return;
    const elapsed = (this.tick - this.fightStart) * DT;
    const k = clamp((elapsed - ROUND.STAGE1_S) / Math.max(this.stage2, 0.01), 0, 1);
    this.zoneR = lerp(this.zoneStartR, ROUND.ZONE_FINAL_R, k);
    this.zoneX = lerp(this.zoneFrom.x, this.zoneTo.x, k);
    this.zoneZ = lerp(this.zoneFrom.z, this.zoneTo.z, k);
    for (const f of this.fighters) {
      if (!f || !f.alive) continue;
      const b = f.m.body;
      f.inFlood = Math.hypot(b.x - this.zoneX, b.z - this.zoneZ) > this.zoneR;
      if (!f.inFlood) continue;
      f.outside += DT;
      const dps = ZONE_DPS[f.outside < 10 ? 0 : f.outside < 20 ? 1 : 2];
      const dealt = C.takeDamage(this, f, dps * DT, C.ZONE.STORM, null, C.CAUSE.ZONE);
      if (dealt > 0) f.zoneHurt += dealt;
    }
  }

  /** team_referee.gd winner(): the only team with someone UP (-2 nobody: a draw; -1 not yet). */
  _winner() {
    let team = -1;
    for (const f of this.fighters) {
      if (!f || f.status !== STATUS.UP) continue;
      if (team === -1) team = f.team;
      else if (team !== f.team) return -1;
    }
    return team === -1 ? -2 : team;
  }

  /** timeout_winner: the most HP standing, 0.5 clear of the next team (else a draw). */
  _timeoutWinner() {
    const sum = new Array(this.teams).fill(0);
    for (const f of this.fighters) if (f && f.status === STATUS.UP && f.alive && !f.knocked) sum[f.team] += Math.max(f.hp, 0);
    let best = 0;
    for (let t = 1; t < this.teams; t++) if (sum[t] > sum[best]) best = t;
    for (let t = 0; t < this.teams; t++) if (t !== best && Math.abs(sum[best] - sum[t]) < 0.5) return -2;
    return best;
  }

  _decide(timedOut) {
    if (this.phase !== PHASE.FIGHT) return;
    this.settleUntil = -1;
    let w = this._winner();
    if (w === -1) {
      if (!timedOut) return;
      w = this._timeoutWinner();
    }
    for (const f of this.fighters) if (f && f.reviving >= 0) this._endRevive(f);
    if (w >= 0) this.scores[w]++;
    this.lastWinner = w >= 0 ? w : DRAW;
    if (this.counter) this.counter.over(w >= 0 ? w : -1, (s) => this.fighters[s].status !== STATUS.OUT);
    this._freezeAll();
    if (matchOverAfter(this.round, this.scores, this.goal)) {
      const top = Math.max(...this.scores);
      const leaders = this.scores.filter((s) => s === top).length;
      this._conclude(leaders === 1 ? this.scores.indexOf(top) : NONE, RESULT_REASON.ROUNDS);
    } else {
      this._setPhase(PHASE.BREAK, ticksOf(ROUND.BREAK_S));
    }
  }

  _freezeAll() {
    for (const f of this.fighters) {
      if (!f) continue;
      f.frozen = true;
      f.roundOver = true;
      f.firing = false;
      f.m.moveX = 0; f.m.moveY = 0;
    }
  }

  _conclude(winner, reason) {
    if (this.phase === PHASE.END || this.phase === PHASE.VOID) return;
    this._freezeAll();
    this._setPhase(PHASE.END, ticksOf(END_S));
    this.result = this._result(winner, reason);
  }

  _result(winner, reason) {
    const players = [];
    for (const f of this.fighters) {
      if (!f) continue;
      const s = f.stats;
      players.push({
        slot: f.slot, team: f.team, kills: s.kills, deaths: s.deaths, damage: Math.round(s.damage),
        headshots: s.headshots, flags: f.left ? 1 : 0,
      });
    }
    return { winner, reason, tick: this.tick, players };
  }

  // ------------------------------------------------------------ downs (combat.js calls these)

  /**
   * HP (or knock HP) ran out: team_referee.gd down(). A fighter whose team still has someone UP is
   * knocked; else it is out, and so is every knocked teammate (the wipe). A knocked fighter that
   * runs out is finished: the kill is the finisher's when an enemy did it, else its knocker's.
   */
  down(f, attacker, headshot, cause) {
    const by = attacker && attacker !== f ? attacker.slot : -1;
    if (f.status === STATUS.OUT) { C.die(f); return; }
    if (f.status === STATUS.KNOCKED) {
      const enemy = by >= 0 && this.fighters[by].team !== f.team;
      const credit = enemy ? by : f.knocker;
      this._out(f, credit, headshot && enemy, cause);
      return;
    }
    if (this.team && this._mateUp(f)) {
      f.status = STATUS.KNOCKED;
      f.knocker = by;
      f.knockCause = cause;
      this._cancelRevivesOf(f);
      C.knock(this.mover, f, attacker);
      f.wantStance = PRONE;
      if (by >= 0) this.fighters[by].stats.knocks++;
      this._event({ kind: EV.DOWN, victim: f.slot, by: by >= 0 ? by : NONE, weapon: this._downWeapon(attacker, cause), flags: (headshot ? DOWN_FLAG.HEADSHOT : 0) | DOWN_FLAG.KNOCKED });
      return;
    }
    this._out(f, by, headshot, cause);
    if (this.team) this._wipeIfNoneUp(f.team);
  }

  _out(f, by, headshot, cause) {
    f.status = STATUS.OUT;
    this._cancelRevivesOf(f);
    C.die(f);
    f.stats.deaths++;
    if (by >= 0 && this.fighters[by].team !== f.team) {
      this.fighters[by].stats.kills++;
      if (this.counter) this.counter.kill(by);
    }
    const killer = by >= 0 ? this.fighters[by] : null;
    this._event({ kind: EV.DOWN, victim: f.slot, by: by >= 0 ? by : NONE, weapon: this._downWeapon(killer, cause), flags: (headshot ? DOWN_FLAG.HEADSHOT : 0) | DOWN_FLAG.OUT });
  }

  _downWeapon(attacker, cause) {
    switch (cause) {
      case C.CAUSE.FRAG: return DOWN_BY.FRAG;
      case C.CAUSE.ZONE: return DOWN_BY.ZONE;
      case C.CAUSE.FALL: return DOWN_BY.FALL;
      case C.CAUSE.BLEED: return DOWN_BY.BLEED;
      default: return attacker ? attacker.weapon().id : NONE;
    }
  }

  _mateUp(f) {
    for (const o of this.fighters) if (o && o !== f && o.team === f.team && o.status === STATUS.UP) return true;
    return false;
  }

  /** No one UP in the team: its knocked fighters are out too (credited to their knockers). */
  _wipeIfNoneUp(team) {
    for (const o of this.fighters) if (o && o.team === team && o.status === STATUS.UP) return;
    for (const o of this.fighters) {
      if (o && o.team === team && o.status === STATUS.KNOCKED) this._out(o, o.knocker, false, o.knockCause);
    }
  }

  // ------------------------------------------------------------ revive (team_arena.gd)

  _reviveCandidate(f) {
    let best = null, bestD = FIGHTER.REVIVE_RANGE;
    for (const o of this.fighters) {
      if (!o || o === f || !o.alive || !o.knocked || o.team !== f.team) continue;
      if (o.revivedBy >= 0 && o.revivedBy !== f.slot) continue;
      const d = dist3(f.m.body, o.m.body);
      if (d <= bestD) { best = o; bestD = d; }
    }
    return best;
  }

  _startRevive(f, t) {
    if (this.phase !== PHASE.FIGHT || !f.alive || f.knocked || !t.alive || !t.knocked || t.team !== f.team) return false;
    if (f.reviving === t.slot) return true;
    if (f.reviving >= 0 || (t.revivedBy >= 0 && t.revivedBy !== f.slot)) return false;
    if (dist3(f.m.body, t.m.body) > FIGHTER.REVIVE_RANGE) return false;
    C.cancelHeal(f);
    f.ads = false;
    f.m.sprinting = false;
    f.reviving = t.slot;
    f.reviveT = 0;
    t.revivedBy = f.slot;
    C.syncMove(f);
    return true;
  }

  _endRevive(f) {
    const t = this.fighter(f.reviving);
    f.reviving = -1;
    f.reviveT = 0;
    if (t && t.revivedBy === f.slot) t.revivedBy = -1;
    C.syncMove(f);
  }

  _cancelRevivesOf(f) {
    if (f.reviving >= 0) this._endRevive(f);
    for (const o of this.fighters) if (o && o.reviving === f.slot) this._endRevive(o);
  }

  /** _update_revives: REVIVE_S still next to the teammate, then it stands up with REVIVE_HP. */
  _revives() {
    for (const f of this.fighters) {
      if (!f || f.reviving < 0) continue;
      const t = this.fighter(f.reviving);
      const m = f.m;
      const stop = !f.alive || f.knocked || !t || !t.alive || !t.knocked || Math.hypot(m.moveX, m.moveY) > 0.2
        || dist3(f.m.body, t.m.body) > TEAM.REVIVE_CANCEL_M || f.firing;
      if (stop) { this._endRevive(f); continue; }
      f.reviveT += DT;
      if (f.reviveT >= FIGHTER.REVIVE_S) {
        this._endRevive(f);
        t.status = STATUS.UP;
        t.knocker = -1;
        C.standUp(this.mover, t, FIGHTER.REVIVE_HP);
        t.wantStance = t.m.stance;
        f.stats.revives++;
        this._event({ kind: EV.REVIVED, slot: t.slot, by: f.slot });
      }
    }
  }

  // ------------------------------------------------------------ a fighter's tick

  _fighterStep(f, inp) {
    const m = f.m;
    m.nudge = 0;
    if (!f.alive) {
      f.firing = false;
      stepMove(this.mover, m, N);                 // (the body falls)
      return;
    }
    // 1. the input
    if (inp) this._look(f, inp);
    if (inp && !f.frozen) this._input(f, inp);
    else {
      m.moveX = 0; m.moveY = 0;
      f.firing = false;
      f.wasFiring = false;
    }
    // 2. the stance change's lock, bleeding, firing, the weapon's timers, the heal, the throw
    C.beginStep(f, DT);
    if (f.knocked && !f.frozen && f.revivedBy < 0 && f.knockHp > 0) {
      f.knockHp = Math.max(f.knockHp - (FIGHTER.KNOCK_HP / FIGHTER.BLEED_S) * DT, 0);
      if (f.knockHp <= 0) this.down(f, null, false, C.CAUSE.BLEED);
    }
    const w = f.weapon();
    if (f.alive && !f.frozen) {
      if (f.firing) C.tryFire(this, f, f.view, f.assist);
      else if (!w.infinite() && w.ammo <= 0 && !w.reloading) C.startReload(f);
    }
    if (w.tick(DT) && this.rules.ammo) this._kit(f);
    C.updateHeal(f, DT);
    if (f.throwLeft > 0) {
      f.throwLeft -= DT;
      if (f.throwLeft <= 1e-9) {
        f.throwLeft = 0;
        if (f.alive && !f.knocked) this._launch(f);
      }
    }
    C.decayRecoil(f, DT);
    // 3. the movement, then never inside another fighter or the map (bodies.js)
    C.syncMove(f);
    // is_firing_recently: the shot's tick and the 11 after it (0.2 s); half a tick of slack so that
    // the clock's rounding never decides the 12th (the phone predicts it from YOUR STATE's ms)
    m.firedRecently = this.time - f.lastShot < C.FIRE_MOVE_S - DT / 2;
    const fall = moveBody(this.mover, this.solids, m, N, DT);
    if (fall > 0 && f.alive) C.takeDamage(this, f, fall, C.ZONE.FALL, null, C.CAUSE.FALL);
    // footsteps (heard by those near who cannot see the runner)
    const b = m.body;
    if (b.floor && m.stance === STAND && Math.hypot(b.vx, b.vz) > STEP_SPEED) {
      f.stepT += DT;
      if (f.stepT >= STEP_S) {
        f.stepT = 0;
        this._event({ kind: 'step', slot: f.slot, x: b.x, y: b.y, z: b.z });
      }
    } else f.stepT = STEP_S * 0.5;
    if (f.zoneHurt > 0) {
      f.zoneHurtT += DT;
      if (f.zoneHurtT >= ZONE_TELL_S || !f.alive) {
        this._event({ kind: EV.HURT, victim: f.slot, by: -1, cause: C.CAUSE.ZONE, zone: C.ZONE.STORM, damage: f.zoneHurt, sx: NaN, sz: NaN });
        f.zoneHurt = 0; f.zoneHurtT = 0;
      }
    }
  }

  /** set_stance's room (motion.js mover.fit): stance s's body must fit (bodies.js fitStance). */
  _fit(m, s, force) {
    return fitStance(this.world, this.solids, m, s, N.radii[s], N.heights[s], force);
  }

  /** The look: every tick, also when the fighter may not move (the camera turns). */
  _look(f, inp) {
    const m = f.m;
    m.yaw = inp.yaw;
    f.pitch = clamp(inp.pitch, PITCH_MIN, PITCH_MAX);
    // the drag headshot's flick: the pitch16 the phone sent (none when the room held its last input)
    C.flickStep(f, inp.held ? null : inp.p16 ?? q.pitch16(f.pitch));
    copy(f.lookPrev2, f.lookPrev);
    copy(f.lookPrev, f.look);
    const cp = Math.cos(f.pitch);
    f.look.x = -Math.sin(m.yaw) * cp; f.look.y = Math.sin(f.pitch); f.look.z = -Math.cos(m.yaw) * cp;
    const d = f.look.x * f.lookPrev.x + f.look.y * f.lookPrev.y + f.look.z * f.lookPrev.z;
    f.lookTurn = Math.acos(clamp(d, -1, 1));
    f.view = inp.view;
  }

  /** player.gd's buttons on this tick (design MOVEMENT 1). */
  _input(f, inp) {
    const m = f.m, bt = inp.buttons;
    m.moveX = inp.mx; m.moveY = inp.my;
    const fire = (bt & BTN.FIRE) !== 0 && !f.knocked;
    if (f.knocked) {
      f.ads = false;
      m.sprinting = false;
      f.firing = false;
      f.wasFiring = false;
      C.syncMove(f);
      return;
    }
    // hand and stance: acted on when the wanted value changes
    if (inp.hand !== f.wantHand) {
      f.wantHand = inp.hand;
      if (C.switchWeapon(f, inp.hand)) f.ads = false;
    }
    if (inp.stance !== f.wantStance) {
      f.wantStance = inp.stance;
      setStance(this.mover, m, N, inp.stance);
    }
    // FIRE pressed: a revive and a heal stop (set_firing)
    if (fire && !f.wasFiring) {
      if (f.reviving >= 0) this._endRevive(f);
      if (f.healing) C.cancelHeal(f);
    }
    f.firing = fire;
    f.wasFiring = fire;
    f.assist = (bt & BTN.ASSIST) !== 0;
    f.ads = (bt & BTN.ADS) !== 0 && !f.healing && f.reviving < 0 && !f.weapon().def.melee;
    C.syncMove(f);
    setSprint(m, (bt & BTN.SPRINT) !== 0 && !fire);
    if (bt & BTN.JUMP) doJump(m);
    if (bt & BTN.RELOAD) C.startReload(f);
    if (bt & BTN.HEAL) C.useMedkit(f);
    if (bt & BTN.WALL) this._quickWall(f);
    if (bt & BTN.THROW) {
      if (f.frags > 0 && C.startThrow(f)) {
        if (this.rules.frags) this._kit(f);
      }
    }
    if (this.team) {
      if (bt & BTN.REVIVE) {
        if (f.reviving < 0) {
          const t = this._reviveCandidate(f);
          if (t) this._startRevive(f, t);
        }
      } else if (f.reviving >= 0) this._endRevive(f);
    }
    C.syncMove(f);
  }

  // ------------------------------------------------------------ walls and frags

  _quickWall(f) {
    if (!C.canWall(f) || f.wallsUsed >= ARENA.ROOM_SPAWN_CAP) return false;
    C.cancelHeal(f);
    const s = C.wallSpot(this.world, f, _spot, this.solids);
    if (!s) return false;
    let slot = this.world.addWall(s.x, s.y, s.z, s.yaw, SHIELD);
    if (slot < 0) {
      this._removeWall(this._wallToGo(f), true);
      slot = this.world.addWall(s.x, s.y, s.z, s.yaw, SHIELD);
    }
    const w = this.walls[slot];
    w.on = true; w.id = this.wallIds = (this.wallIds + 1) & 0xff; w.team = f.team; w.by = f.slot;
    w.x = s.x; w.y = s.y; w.z = s.z; w.yaw = s.yaw; w.hp = SHIELD.MAX_HP; w.life = SHIELD.LIFETIME;
    f.walls -= 1;
    f.wallsUsed += 1;
    if (this.rules.walls) this._kit(f);
    this._event({ kind: EV.WALL, id: w.id, team: w.team, by: f.slot, x: w.x, y: w.y, z: w.z, yaw: w.yaw, hp: w.hp });
    return true;
  }

  /** Every place is taken: the wall that makes room for f's new one, the one with the least time left of its own, else of its team's, else of all. */
  _wallToGo(f) {
    let go = null, near = -1;
    for (const w of this.walls) {
      if (!w.on) continue;
      const n = w.by === f.slot ? 2 : w.team === f.team ? 1 : 0;
      if (n > near || (n === near && w.life < go.life)) { go = w; near = n; }
    }
    return go;
  }

  _removeWall(w, tell) {
    this.world.removeWall(w.slot);
    w.on = false;
    if (tell) this._event({ kind: EV.WALL_GONE, id: w.id });
  }

  /** combat.js: a bullet into a wall (shield_wall.gd take_bullet). */
  damageWall(slot, dmg, f) {
    const w = this.walls[slot];
    if (!w || !w.on) return;
    w.hp -= dmg;
    if (f) this._event({ kind: EV.HIT, by: f.slot, victim: w.id, zone: C.ZONE.BODY, damage: dmg, flags: 8 | (w.hp <= 0 ? 1 : 0) });
    if (w.hp <= 0) this._removeWall(w, true);
    else this._event({ kind: EV.WALL_HP, id: w.id, hp: w.hp });
  }

  /** combat.js: a frag's blast reaches every wall whose foot is within r. */
  blastWalls(x, y, z, r, dmg) {
    for (const w of this.walls) {
      if (w.on && Math.hypot(w.x - x, w.y - y, w.z - z) < r) this.damageWall(w.slot, dmg, null);
    }
  }

  _wallsStep() {
    for (const w of this.walls) {
      if (!w.on) continue;
      w.life -= DT;
      if (w.life <= 0) this._removeWall(w, true);
    }
  }

  _launch(f) {
    const g = this.frags.find((x) => !x.on);
    if (!g) return;
    C.launchFrag(f, g);
    g.id = this.fragIds = (this.fragIds + 1) & 0xff;
    this._event({ kind: EV.FRAG, id: g.id, thrower: f.slot, x: g.x, y: g.y, z: g.z, vx: g.vx, vy: g.vy, vz: g.vz });
  }

  _fragsStep() {
    for (const g of this.frags) {
      if (!g.on) continue;
      if (C.flyFrag(this.world, g, DT)) {
        g.on = false;
        this._event({ kind: EV.BOOM, id: g.id, x: g.x, y: g.y, z: g.z });
        this.blast = g;
        C.explodeFrag(this, g);
        this.blast = null;
      }
    }
  }

  // ------------------------------------------------------------ what combat.js tells

  onShot(f, weapon, x, y, z, what, line = null, rig = null, dragged = false) {
    // line: the first pellet's, when it met a fighter (victim): for those who cannot see it (INTEREST)
    this._event({ kind: EV.SHOT, shooter: f.slot, weapon, x, y, z, what, victim: line ? line.victim : -1, line });
    // a gun shot (rig: its aim; the fists give none) for the room's measures, with what it met
    if (this.listener && rig) this.listener.shot(f, rig, dragged, C.shotTally);
  }

  onHit(f, victim, zone, dmg, flags) {
    this._event({ kind: EV.HIT, by: f.slot, victim, zone, damage: dmg, flags });
  }

  onHurt(f, by, cause, zone, dmg) {
    if (cause === C.CAUSE.ZONE || dmg <= 0) return;      // (told once a second: _fighterStep)
    // where it came from (the victim's HURT points there): the frag's blast, else the attacker
    const src = cause === C.CAUSE.FRAG && this.blast ? this.blast : by ? by.m.body : null;
    this._event({ kind: EV.HURT, victim: f.slot, by: by ? by.slot : -1, cause, zone, damage: dmg, sx: src ? src.x : NaN, sz: src ? src.z : NaN });
  }

  _event(e) {
    e.tick = this.tick;
    this.events.push(e);
  }
}

const _spawn = { x: 0, y: 0, z: 0, yaw: 0 };
const _spot = { x: 0, y: 0, z: 0, yaw: 0 };

function copy(to, from) {
  to.x = from.x; to.y = from.y; to.z = from.z;
}

function dist3(a, b) {
  return Math.hypot(a.x - b.x, a.y - b.y, a.z - b.z);
}

export { STATUS, PLAYER, CROUCH, PRONE, STAND };
