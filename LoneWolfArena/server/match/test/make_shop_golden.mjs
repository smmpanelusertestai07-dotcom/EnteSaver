// Writes Unity/Goldens/Shop/gun_counter.json: matches of GUN COUNTER played with random orders by the match server's
// own shop.js, every answer and the state after it (a hash; in words at each round's end), and what bots buy. The
// app's ShopRules.cs replays it (ShopGoldenTests), shop.test.mjs says that it is what shop.js does today.
//   node match/test/make_shop_golden.mjs
import { writeFileSync, mkdirSync } from 'node:fs';
import { dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Counter, SHOP, ORDER, NO_GUN, gunPrice, ITEM_PRICE, lossPoints, teamPlan, shopping, vestStops, helmetStops } from '../src/core/shop.js';
import { KIT } from '../src/core/gen/weapons.js';
import { Rng } from '../src/core/combat.js';

export const FILE = fileURLToPath(new URL('../../../Unity/Goldens/Shop/gun_counter.json', import.meta.url));

const bit = (b) => (b ? 1 : 0);
export const stateOf = (c) => Array.from(c.men, (m) => (m ? `${m.points},${m.gun},${m.vest},${bit(m.helmet)},${bit(m.bags)}${bit(m.frag)}${bit(m.kits)}${bit(m.laid)}${bit(m.ready)}${bit(m.left)},${m.gotRound},${m.gotKills}` : '-')).join(';') + `|${c.lost.join(',')}`;

export function hash(text) {
  let h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 0x01000193) >>> 0;
  return h;
}

const ITEMS = [ORDER.VEST, ORDER.VEST_FULL, ORDER.HELMET, ORDER.BAGS, ORDER.FRAG, ORDER.KITS];

function match(rng, goal, teams) {
  const players = teams.map((team, slot) => ({ slot, team })).filter((p) => p.team >= 0);
  const c = new Counter(players);
  const steps = [];
  const put = (...row) => steps.push([...row, hash(stateOf(c))]);
  const score = [0, 0];
  for (let r = 1; Math.max(...score) < goal && r < 2 * goal; r++) {
    c.begin(r, score, goal);
    put('b', r, score[0], score[1], goal, bit(c.full));
    for (let i = 0; i < 46; i++) {
      const slot = rng.int(10) === 0 ? rng.int(teams.length + 2) : players[rng.int(players.length)].slot;
      const k = rng.int(100);
      let code = k < 40 ? rng.int(KIT.PICKABLE.length) : k < 70 ? ITEMS[rng.int(ITEMS.length)] : k < 78 ? ORDER.LAY
        : k < 88 ? ORDER.TAKE + rng.int(teams.length) : k < 92 ? ORDER.READY : rng.int(128);
      if (rng.int(100) < 30) code += ORDER.BACK;
      put('o', slot, code, bit(c.order(slot, code)));
    }
    c.close();
    put('c', bit(c.allReady()));
    for (let i = rng.int(9); i > 0; i--) { const s = players[rng.int(players.length)].slot; c.kill(s); put('k', s); }
    if (rng.int(12) === 0) { const s = players[rng.int(players.length)].slot; c.leave(s); put('l', s); }
    const won = rng.int(9) === 0 ? -1 : rng.int(2);
    const mask = rng.int(1 << teams.length);
    c.over(won, (s) => (mask & (1 << s)) !== 0);
    put('x', won, mask);
    steps.push(['s', stateOf(c)]);
    if (won >= 0) score[won]++;
  }
  return { goal, teams, steps };
}

export function make() {
  const rng = new Rng(20261225);
  const matches = [];
  for (let i = 0; i < 14; i++) {
    const teams = i % 4 === 3 ? [0, 1, -1, 1, 0] : i % 4 === 2 ? [0, 0, 1, 1] : [0, 0, 0, 0, 1, 1, 1, 1];
    matches.push(match(rng, i % 5 === 4 ? 1 + rng.int(7) : SHOP.ROUNDS, teams));
  }
  const buys = [];
  for (let i = 0; i < 400; i++) {
    const m = { points: 100 * rng.int(91), gun: rng.int(3) === 0 ? rng.int(KIT.PICKABLE.length) : NO_GUN, vest: rng.int(3), helmet: rng.int(2) === 1 };
    if (i % 8 === 0) Object.assign(m, { points: SHOP.START, gun: NO_GUN, vest: 0, helmet: false });
    const plan = rng.int(3), roll = rng.int(1000);
    buys.push([m.points, m.gun, m.vest, bit(m.helmet), plan, roll, shopping(m, plan, roll).join(' ')]);
  }
  const plans = [];
  for (let i = 0; i < 60; i++) {
    const points = Array.from({ length: 1 + rng.int(4) }, () => 100 * rng.int(60));
    const r = 1 + rng.int(7), must = rng.int(5) === 0;
    plans.push([points, r, bit(must), teamPlan(points, r, must)]);
  }
  return {
    about: 'GUN COUNTER: orders at the counter, the answer and the state after each; what bots buy',
    maker: 'LoneWolfArena/server/match/test/make_shop_golden.mjs',
    amounts: [SHOP.START, SHOP.WIN, SHOP.LOSS, SHOP.LOSS_STEP, SHOP.LOSS_MOST, SHOP.KILL, SHOP.MOST, SHOP.BUY_S, SHOP.ROUNDS],
    guns: KIT.PICKABLE.map((id, g) => [id, gunPrice(g)]),
    items: ITEMS.map((code) => [code, ITEM_PRICE[code]]),
    losses: [1, 2, 3, 4, 5, 6].map(lossPoints),
    stops: [vestStops(0), vestStops(1), vestStops(2), helmetStops(false), helmetStops(true)],
    matches, buys, plans,
  };
}

/** The file's text: one line a match step, so a change can be read. */
export function text(g = make()) {
  const line = (rows) => `[\n${rows.map((r) => JSON.stringify(r)).join(',\n')}\n]`;
  const { matches, buys, plans, ...head } = g;
  const m = matches.map((x) => `{"goal":${x.goal},"teams":${JSON.stringify(x.teams)},"steps":${line(x.steps)}}`).join(',\n');
  return `${JSON.stringify(head).slice(0, -1)},\n"matches":[\n${m}\n],\n"buys":${line(buys)},\n"plans":${line(plans)}}\n`;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  mkdirSync(dirname(FILE), { recursive: true });
  writeFileSync(FILE, text());
  console.log(FILE.split('/').slice(-3).join('/'), text().length, 'bytes');
}
