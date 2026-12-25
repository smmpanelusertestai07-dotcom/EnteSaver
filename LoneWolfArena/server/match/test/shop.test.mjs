// GUN COUNTER's rules (src/core/shop.js): the amounts, the orders at the counter, what a round leaves, how bots buy;
// the golden the app's ShopRules.cs is held to is what they do today; the money does not decide a match in round 1.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { Counter, SHOP, ORDER, NO_GUN, gunPrice, lossPoints, lastRound, itemsOf, shopping, PLAN } from '../src/core/shop.js';
import { WEAPON_IDS, KIT } from '../src/core/gen/weapons.js';
import { FILE, text } from './make_shop_golden.mjs';
import { play } from '../load/shop_tune.mjs';

const G = (id) => WEAPON_IDS.indexOf(id);
const eight = () => new Counter([0, 1, 2, 3, 4, 5, 6, 7].map((slot) => ({ slot, team: slot >> 2 })));
const none = () => false;

test('the golden the app replays is what the rules do today', () => {
  assert.equal(readFileSync(FILE, 'utf8'), text(), 'run node match/test/make_shop_golden.mjs when a rule changed on purpose');
});

test('round 1: 500 points and no gun but the pistol everybody has; what costs more is not sold', () => {
  const c = eight();
  c.begin(1, [0, 0], 4);
  assert.deepEqual([c.men[0].points, c.men[0].gun, c.men[0].vest, c.men[0].helmet], [500, NO_GUN, 0, false]);
  assert.equal(c.order(0, G('ak')), false);
  assert.equal(c.order(0, ORDER.VEST), false);
  assert.equal(c.order(0, G('pistol')), true);
  assert.deepEqual([c.men[0].points, c.men[0].gun], [0, G('pistol')]);
});

test('every gun of the pick has a price, from the pistol to the sniper', () => {
  for (let g = 0; g < KIT.PICKABLE.length; g++) assert.ok(gunPrice(g) >= 400 && gunPrice(g) <= 2600, WEAPON_IDS[g]);
  assert.equal(gunPrice(KIT.PICKABLE.length), 0);
  assert.equal(gunPrice(-1), 0);
});

test('what was bought in this round goes back for all its points, until the fight', () => {
  const c = eight();
  c.men[0].points = 5000;
  c.begin(2, [1, 0], 4);
  for (const code of [G('ak'), ORDER.VEST, ORDER.VEST_FULL, ORDER.HELMET, ORDER.BAGS, ORDER.FRAG]) assert.equal(c.order(0, code), true);
  assert.equal(c.men[0].points, 5000 - 2000 - 1200 - 500 - 300 - 400);
  for (const code of [G('ak'), ORDER.VEST_FULL, ORDER.HELMET, ORDER.BAGS, ORDER.FRAG]) assert.equal(c.order(0, code + ORDER.BACK), true);
  assert.deepEqual([c.men[0].points, c.men[0].gun, c.men[0].vest, c.men[0].helmet], [5000, NO_GUN, 0, false]);
  c.order(0, G('ak'));
  c.close();
  assert.equal(c.order(0, G('ak') + ORDER.BACK), false);
  assert.equal(c.men[0].points, 3000);
});

test('another gun takes the place of the one bought just now; the gun one came with is there again', () => {
  const c = eight();
  Object.assign(c.men[0], { points: 3000, gun: G('smg') });
  c.begin(3, [1, 1], 4);
  c.order(0, G('ak'));
  c.order(0, G('groza'));
  assert.deepEqual([c.men[0].points, c.men[0].gun], [700, G('groza')]);
  c.order(0, G('smg'));
  assert.deepEqual([c.men[0].points, c.men[0].gun], [3000, G('smg')]);
  assert.equal(c.order(0, G('smg') + ORDER.BACK), false);       // (it is his since the last round)
});

test('the full vest over a light one of the last round costs what is between them', () => {
  const c = eight();
  Object.assign(c.men[0], { points: 700, vest: 1 });
  c.begin(3, [1, 1], 4);
  assert.equal(c.order(0, ORDER.VEST_FULL), true);
  assert.deepEqual([c.men[0].points, c.men[0].vest], [100, 2]);
  c.order(0, ORDER.VEST_FULL + ORDER.BACK);
  assert.deepEqual([c.men[0].points, c.men[0].vest], [700, 1]);
});

test('a gun laid down for a mate: he takes it, its owner has what he had before; nobody else can', () => {
  const c = eight();
  Object.assign(c.men[0], { points: 5000, gun: G('smg') });
  c.begin(3, [1, 1], 4);
  c.order(0, G('ak'));
  assert.equal(c.order(1, ORDER.TAKE + 0), false);              // (it does not lie there yet)
  c.order(0, ORDER.LAY);
  assert.equal(c.order(4, ORDER.TAKE + 0), false);
  assert.equal(c.order(1, ORDER.TAKE + 0), true);
  assert.deepEqual([c.men[0].gun, c.men[1].gun, c.men[0].points], [G('smg'), G('ak'), 3000]);
  assert.equal(c.order(1, G('ak') + ORDER.BACK), false);        // (a gift brings no points)
  c.order(0, ORDER.LAY);
  c.close();
  assert.equal(c.men[0].gun, G('smg'));                         // nobody took it: his again
});

test('a round: who is still in it keeps gun, vest and helmet; bags, grenade and kits are of one round', () => {
  const c = eight();
  c.begin(1, [0, 0], 4);
  for (const m of c.men) Object.assign(m, { gun: G('ak'), vest: 2, helmet: true, points: 0 });
  c.men[1].bags = c.men[1].kits = true;
  assert.deepEqual(itemsOf(c.men[1]), { walls: 2, frags: 0, medkits: 2 });
  c.close();
  c.kill(0); c.kill(0);
  c.over(0, (s) => s === 0 || s === 1);
  assert.deepEqual([c.men[0].points, c.men[0].gotRound, c.men[0].gotKills, c.men[0].gun, c.men[0].vest], [2400, 2000, 400, G('ak'), 2]);
  assert.deepEqual([c.men[2].points, c.men[2].gun, c.men[2].vest, c.men[2].helmet], [2000, NO_GUN, 0, false]);
  assert.equal(c.men[4].points, SHOP.LOSS);
  c.begin(2, [1, 0], 4);
  assert.deepEqual([c.men[1].bags, c.men[1].kits, c.men[1].kills], [false, false, 0]);
});

test('losses in a row give more, a won round ends the row, nobody has more than the most', () => {
  assert.deepEqual([1, 2, 3, 4, 5].map(lossPoints), [1900, 2200, 2500, 2800, 2800]);
  const c = eight();
  c.over(0, none); c.over(0, none);
  assert.equal(c.men[4].gotRound, 2200);
  c.over(1, none); c.over(0, none);
  assert.equal(c.men[4].gotRound, 1900);
  c.over(-1, none);
  assert.deepEqual([c.men[0].gotRound, c.men[4].gotRound, c.lost], [1900, 1900, [0, 1]]);
  c.men[0].points = 8900;
  c.over(0, none);
  assert.equal(c.men[0].points, SHOP.MOST);
});

test('the last round: everybody has the most; a match to one round begins as any', () => {
  assert.equal(lastRound(7, [3, 3], 4), true);
  assert.equal(lastRound(6, [3, 2], 4), false);
  assert.equal(lastRound(7, [3, 2], 4), true);                  // (a drawn round before)
  assert.equal(lastRound(1, [0, 0], 1), false);
  const c = eight();
  c.begin(7, [3, 3], 4);
  assert.ok(c.full && c.men.every((m) => m.points === SHOP.MOST));
});

test('what a restarted room kept goes on where it was', () => {
  const c = eight();
  c.begin(2, [1, 0], 4);
  c.order(0, ORDER.HELMET); c.leave(3); c.over(1, (s) => s < 2);
  const d = eight();
  d.load(JSON.parse(JSON.stringify(c.save())));
  assert.deepEqual(d.men, c.men);
  assert.deepEqual(d.lost, c.lost);
});

test('bots spend what they have and never more; with the full plan a rifle, a vest and a helmet', () => {
  for (let roll = 0; roll < 1000; roll += 7) {
    for (const plan of [PLAN.SAVE, PLAN.HALF, PLAN.FULL]) {
      for (const points of [500, 1900, 2400, 3300, 9000]) {
        const c = eight();
        c.begin(2, [1, 0], 4);
        c.men[0].points = points;
        for (const code of shopping(c.men[0], plan, roll)) assert.equal(c.order(0, code), true, `${plan} ${points} ${roll} ${code}`);
        assert.ok(c.men[0].points >= 0);
        if (plan === PLAN.FULL && points >= 3300) assert.ok(gunPrice(c.men[0].gun) >= 1800 && c.men[0].vest > 0 && c.men[0].helmet);
      }
    }
  }
});

test('2,000 matches of equal teams: who lost round 1 still wins more than one in three, and few end 4:0', () => {
  const o = play(2000, 7);
  assert.ok(o.back / o.matches > 0.36, `${o.back}`);            // (with no money at all: 0.344)
  assert.ok(o.again[0] / (o.again[0] + o.again[1]) < 0.6);
  assert.ok(o.ends['4:0'] / o.matches < 0.18);
});
