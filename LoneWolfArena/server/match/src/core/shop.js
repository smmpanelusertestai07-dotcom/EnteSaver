// GUN COUNTER: four against four with a counter before every round (Unity's Core.Rules/Shop/ShopRules.cs
// is the same file in C#; both are held by Unity/Goldens/Rules/gun_counter.json, which
// test/make_shop_golden.mjs writes). The rules in five lines:
//  1 round 1: everybody has the pistol WREN 9 and 500 POINTS;
//  2 a won round gives 2,000, a lost one 1,900 and 300 more for each loss in a row (2,800 at most), a kill 200;
//    nobody has more than 9,000 (load/shop_tune.mjs plays how these carry a match);
//  3 the counter is open for the first 12 s of a round, at the start place; what one bought in this round
//    can be given back until it closes;
//  4 who is still in the round when it ends keeps his gun, vest and helmet; bags, grenade and med kits
//    are of one round;
//  5 in the last round everybody has 9,000.
// POINTS are of this match alone: nothing brings them in, nothing takes them out.
//
// No clock and no sockets here: the match (rules.js) opens and closes it and hands it each round's end.

import { KIT, WEAPONS, WEAPON_IDS, ARMOUR, FIGHTER } from './gen/weapons.js';

export const SHOP = {
  START: 500, WIN: 2000, LOSS: 1900, LOSS_STEP: 300, LOSS_MOST: 2800, KILL: 200, MOST: 9000,
  BUY_S: 12,
  ROUNDS: 4,                     // the mode is first to this many
  VEST_LIGHT: 0.2,               // the share of a hit the light vest stops (the full one: today's)
};

export const NO_GUN = 255;       // nothing but the WREN 9

/** What an order's byte means (a PICK's): below 64 a gun's number, then the rest; + BACK: give it back. */
export const ORDER = { VEST: 64, VEST_FULL: 65, HELMET: 66, BAGS: 67, FRAG: 68, KITS: 69, LAY: 96, TAKE: 100, READY: 120, BACK: 128 };

/** A gun without a line of its own costs what its class does. */
const CLASS_PRICE = { PISTOL: 500, SMG: 1300, SG: 1300, AR: 2000, DMR: 2200, SNIPER: 2600, LMG: 2500, MG: 2500 };
const GUN_PRICE = {
  pistol: 500, m1917: 700, smg: 1100, bizon: 1400, lever: 1300, sg: 1300,
  ar: 1800, ak: 2000, groza: 2300, sks: 2200, kar98k: 2400, sniper: 2600,
};
export const ITEM_PRICE = { [ORDER.VEST]: 600, [ORDER.VEST_FULL]: 1200, [ORDER.HELMET]: 500, [ORDER.BAGS]: 300, [ORDER.FRAG]: 400, [ORDER.KITS]: 200 };

/** What gun `g` (its number) costs; 0: it is not on the counter. */
export function gunPrice(g) {
  if (!(g >= 0 && g < KIT.PICKABLE.length)) return 0;
  const id = WEAPON_IDS[g];
  return GUN_PRICE[id] ?? CLASS_PRICE[WEAPONS[id]?.class] ?? 2000;
}

const VEST_PRICE = [0, ITEM_PRICE[ORDER.VEST], ITEM_PRICE[ORDER.VEST_FULL]];

/** What a hit loses on a vest of this level (0 none, 1 light, 2 full) and on a helmet. */
export const vestStops = (level) => (level >= 2 ? ARMOUR.VEST_REDUCTION : level === 1 ? SHOP.VEST_LIGHT : 0);
export const helmetStops = (on) => (on ? ARMOUR.HELMET_REDUCTION : 0);

/** What the k-th loss in a row gives (1: the first). */
export const lossPoints = (k) => Math.min(SHOP.LOSS + SHOP.LOSS_STEP * Math.max(k - 1, 0), SHOP.LOSS_MOST);

/** Round r is the last one there can be: both sides one short of `goal`, or no round after it. */
export function lastRound(r, scores, goal) {
  return r > 1 && (r >= 2 * goal - 1 || scores.every((s) => s === goal - 1));
}

const cut = (n) => Math.min(Math.max(n, 0), SHOP.MOST);

export class Counter {
  /** players: [{ slot, team }], the match's. */
  constructor(players, teams = 2) {
    this.open = false;
    this.full = false;                          // this round everybody has the most
    this.lost = new Array(teams).fill(0);       // losses in a row, by team
    this.men = [];                              // by slot
    for (const p of players) {
      this.men[p.slot] = {
        slot: p.slot, team: p.team, points: SHOP.START,
        gun: NO_GUN, gunOld: NO_GUN, gunPaid: 0,
        vest: 0, vestOld: 0, vestPaid: 0,
        helmet: false, helmetPaid: 0,
        bags: false, frag: false, kits: false,
        laid: false, ready: false, left: false,
        kills: 0, gotRound: 0, gotKills: 0,     // what the round before brought
      };
    }
  }

  /** The counter opens for round r (its score so far, the rounds to win). */
  begin(r, scores, goal) {
    this.open = true;
    this.full = lastRound(r, scores, goal);
    for (const m of this.men) {
      if (!m) continue;
      this._settle(m);
      m.bags = m.frag = m.kits = false;
      m.ready = false;
      m.kills = 0;
      if (this.full) m.points = SHOP.MOST;
    }
  }

  /** The fight begins: nothing is bought or given back any more. */
  close() {
    this.open = false;
    for (const m of this.men) if (m) this._settle(m);
  }

  /** What was bought is his; a gun that lay there for a mate and that nobody took is his again. */
  _settle(m) {
    m.gunOld = m.gun; m.gunPaid = 0;
    m.vestOld = m.vest; m.vestPaid = 0;
    m.helmetPaid = 0;
    m.laid = false;
  }

  /** One order of `slot` (ORDER). True: done, or it was so already. */
  order(slot, code) {
    const m = this.men[slot];
    if (!m || m.left || !this.open) return false;
    const back = code >= ORDER.BACK;
    const c = back ? code - ORDER.BACK : code;
    if (c === ORDER.READY) { m.ready = !back; return true; }
    if (c === ORDER.LAY) {
      if (!back && m.gun === NO_GUN) return false;
      m.laid = !back;
      return true;
    }
    if (c >= ORDER.TAKE && c < ORDER.READY) return !back && this._take(m, this.men[c - ORDER.TAKE]);
    if (c < ORDER.VEST) return back ? this._gunBack(m, c) : this._buyGun(m, c);
    if (c === ORDER.VEST || c === ORDER.VEST_FULL) return back ? this._vestBack(m, c) : this._buyVest(m, c === ORDER.VEST ? 1 : 2);
    const p = ITEM_PRICE[c];
    if (p === undefined) return false;
    if (c === ORDER.HELMET) {
      if (back) {
        if (m.helmetPaid > 0) { m.points = cut(m.points + p); m.helmet = false; m.helmetPaid = 0; }
        return true;
      }
      if (m.helmet) return true;
      if (m.points < p) return false;
      m.points -= p; m.helmet = true; m.helmetPaid = p;
      return true;
    }
    const key = c === ORDER.BAGS ? 'bags' : c === ORDER.FRAG ? 'frag' : 'kits';
    if (m[key] === !back) return true;
    if (!back && m.points < p) return false;
    m.points = cut(m.points + (back ? p : -p));
    m[key] = !back;
    return true;
  }

  // another gun for the one bought just now: that one goes back first
  _buyGun(m, g) {
    const p = gunPrice(g);
    if (p === 0) return false;
    if (m.gun === g) return true;
    if (g === m.gunOld && m.gunPaid > 0) return this._gunBack(m, m.gun);      // (the gun he came with)
    if (m.points + m.gunPaid < p) return false;
    m.points += m.gunPaid - p;
    m.gun = g; m.gunPaid = p;
    m.laid = false;
    return true;
  }

  _gunBack(m, g) {
    if (m.gun !== g || m.gunPaid === 0) return m.gun !== g;
    m.points = cut(m.points + m.gunPaid);
    m.gun = m.gunOld; m.gunPaid = 0;
    m.laid = false;
    return true;
  }

  // the full vest over the light one costs what is between them
  _buyVest(m, level) {
    if (m.vest === level) return true;
    if (m.vestOld >= level) return m.vestPaid > 0 && this._vestBack(m, ORDER.VEST + m.vest - 1);
    const p = VEST_PRICE[level] - VEST_PRICE[m.vestOld];
    if (m.points + m.vestPaid < p) return false;
    m.points += m.vestPaid - p;
    m.vest = level; m.vestPaid = p;
    return true;
  }

  _vestBack(m, c) {
    if (m.vest !== c - ORDER.VEST + 1 || m.vestPaid === 0) return m.vest !== c - ORDER.VEST + 1;
    m.points = cut(m.points + m.vestPaid);
    m.vest = m.vestOld; m.vestPaid = 0;
    return true;
  }

  // a mate's gun that lies on the counter: it is mine, and he has what he had before it, else what I had
  _take(m, from) {
    if (!from || from === m || from.team !== m.team || from.left || !from.laid || from.gun === NO_GUN) return false;
    if (m.gunPaid > 0) { m.points = cut(m.points + m.gunPaid); m.gun = m.gunOld; m.gunPaid = 0; }
    const mine = m.gun;
    m.gun = from.gun; m.gunOld = from.gun; m.laid = false;
    from.gun = from.gunPaid > 0 && from.gunOld !== NO_GUN ? from.gunOld : mine;
    from.gunOld = from.gun; from.gunPaid = 0; from.laid = false;
    return true;
  }

  kill(slot) {
    const m = this.men[slot];
    if (m) m.kills++;
  }

  leave(slot) {
    const m = this.men[slot];
    if (m) { m.left = true; m.laid = false; }
  }

  /** Everybody who is still here has said READY. */
  allReady() {
    return this.men.every((m) => !m || m.left || m.ready);
  }

  /** The round is over: `won` the team that won it (-1: nobody), standing(slot): still in it at its end. */
  over(won, standing) {
    for (let t = 0; t < this.lost.length; t++) if (won >= 0) this.lost[t] = t === won ? 0 : this.lost[t] + 1;
    for (const m of this.men) {
      if (!m) continue;
      m.gotRound = m.team === won ? SHOP.WIN : won < 0 ? SHOP.LOSS : lossPoints(this.lost[m.team]);
      m.gotKills = m.kills * SHOP.KILL;
      m.points = cut(m.points + m.gotRound + m.gotKills);
      if (standing(m.slot)) continue;
      m.gun = NO_GUN; m.vest = 0; m.helmet = false;
    }
  }

  /** Plain data a restarted room goes on from (and back). */
  save() {
    return { lost: [...this.lost], full: this.full, men: this.men.filter(Boolean).map((m) => ({ ...m })) };
  }

  load(s) {
    for (let t = 0; t < this.lost.length; t++) this.lost[t] = s.lost[t] | 0;
    this.full = s.full === true;
    for (const x of s.men) {
      const m = this.men[x.slot];
      if (m) for (const k of Object.keys(m)) if (typeof x[k] === typeof m[k]) m[k] = x[k];
    }
  }
}

/** The items a fighter starts the round's fight with. */
export const itemsOf = (m) => ({
  walls: m.bags ? FIGHTER.START_SHIELDS : 0, frags: m.frag ? FIGHTER.START_GRENADES : 0, medkits: m.kits ? FIGHTER.START_MEDKITS : 0,
});

// ---------------------------------------------------------------- how a bot (and a scripted team) buys

export const PLAN = { SAVE: 0, HALF: 1, FULL: 2 };
export const PLAN_FULL_AT = 2900;               // the team's middle purse for a rifle, the light vest and the helmet
export const PLAN_HALF_AT = 2300;               // ... for an SMG or a shotgun, the light vest and more; below it one round is saved
const HALF_GUNS = ['smg', 'bizon', 'lever', 'sg'];
const FULL_GUNS = ['ak', 'groza', 'ar', 'sks', 'sniper', 'kar98k'];

/** What a team does together this round: `points` its men's, whether a loss now ends the match, its first round. */
export function teamPlan(points, r, mustWin) {
  if (mustWin) return PLAN.FULL;
  if (r <= 1) return PLAN.HALF;
  let sum = 0;
  for (const p of points) sum += p;
  const mid = Math.floor(sum / Math.max(points.length, 1));
  return mid >= PLAN_FULL_AT ? PLAN.FULL : mid >= PLAN_HALF_AT ? PLAN.HALF : PLAN.SAVE;
}

/** The orders of one man under `plan`, in their order; roll 0..999: his own taste. */
export function shopping(m, plan, roll) {
  const list = [];
  let left = m.points, gun = m.gun, vest = m.vest;
  const worth = gun === NO_GUN ? 0 : gunPrice(gun);
  const buy = (code, p) => { if (left < p) return false; left -= p; list.push(code); return true; };
  const pickGun = (ids, keep) => {
    for (let i = 0; i < ids.length; i++) {
      const g = WEAPON_IDS.indexOf(ids[(roll + i) % ids.length]);
      const p = gunPrice(g);
      if (p > worth && left - keep >= p) { buy(g, p); gun = g; return true; }
    }
    return false;
  };
  if (plan === PLAN.SAVE) {
    if (gun === NO_GUN && left >= 1000) buy(WEAPON_IDS.indexOf('pistol'), 500);
    return list;
  }
  if (plan === PLAN.HALF) {
    if (left <= SHOP.START) {                   // the first round: a better pistol, a helmet, or things to throw
      const k = roll % 4;
      if (k === 0) buy(WEAPON_IDS.indexOf('pistol'), 500);
      else if (k === 1) { if (!m.helmet) buy(ORDER.HELMET, 500); }
      else if (k === 2) buy(ORDER.FRAG, 400);
      else { buy(ORDER.BAGS, 300); buy(ORDER.KITS, 200); }
      return list;
    }
    if (worth < 1100) pickGun(HALF_GUNS, vest > 0 ? 0 : 600) || pickGun(HALF_GUNS, 0);
    if (vest === 0) buy(ORDER.VEST, 600);
    if (left >= 700) buy(ORDER.KITS, 200);
    return list;
  }
  if (worth < 1800) pickGun(FULL_GUNS, 1100) || pickGun(FULL_GUNS, 0) || (worth < 1100 && pickGun(HALF_GUNS, 0)) || (gun === NO_GUN && pickGun(['m1917', 'pistol'], 0));
  if (vest < 2) {
    const have = VEST_PRICE[vest];
    if (left >= 1200 - have + (m.helmet ? 0 : 500)) buy(ORDER.VEST_FULL, 1200 - have);
    else if (vest === 0) buy(ORDER.VEST, 600);
  }
  if (!m.helmet) buy(ORDER.HELMET, 500);
  buy(ORDER.KITS, 200);
  if (roll % 2 === 0) { buy(ORDER.FRAG, 400); buy(ORDER.BAGS, 300); } else { buy(ORDER.BAGS, 300); buy(ORDER.FRAG, 400); }
  return list;
}
