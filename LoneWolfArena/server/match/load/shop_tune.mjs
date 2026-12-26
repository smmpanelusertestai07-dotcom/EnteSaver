// How fair is GUN COUNTER? Plays matches of two equal teams that buy by the three plans (shop.js) and fight
// man against man, the better kitted more often the winner; prints how the money carries a match.
//   node match/load/shop_tune.mjs [matches] [seed]
import { Counter, SHOP, NO_GUN, teamPlan, shopping, lastRound, vestStops, helmetStops } from '../src/core/shop.js';
import { WEAPON_IDS } from '../src/core/gen/weapons.js';
import { Rng } from '../src/core/combat.js';
import { fileURLToPath } from 'node:url';

// a gun's worth in a fight, the WREN 9 = 1 (from the time it needs for 200 HP and how far it reaches)
const POWER = { pistol: 1.35, m1917: 1.6, smg: 1.85, bizon: 1.95, lever: 1.9, sg: 1.9, ar: 2.2, ak: 2.3, groza: 2.45, sks: 2.3, kar98k: 2.35, sniper: 2.45 };
const SKILL = 1.5;                       // how much of a fight the kit decides (0: nothing)

function strength(m) {
  const gun = m.gun === NO_GUN ? 1 : POWER[WEAPON_IDS[m.gun]] ?? 2.2;
  const hp = 0.75 / (1 - vestStops(m.vest)) + 0.25 / (1 - helmetStops(m.helmet));
  return gun * hp * (1 + (m.kits ? 0.08 : 0) + (m.frag ? 0.06 : 0) + (m.bags ? 0.05 : 0));
}

/** Plays `n` matches; what came out of them. */
export function play(n, seed = 7, plans = [teamPlan, teamPlan]) {
  const rng = new Rng(seed);
  const f = () => rng.int(1 << 20) / (1 << 20);
  const out = { matches: n, won: [0, 0], back: 0, again: [0, 0], ends: {}, plans: [0, 0, 0], points: [], rounds: 0 };
  for (let i = 0; i < n; i++) {
    const c = new Counter([0, 1, 2, 3, 4, 5, 6, 7].map((slot) => ({ slot, team: slot >> 2 })));
    const score = [0, 0];
    let first = -1, last = -1;
    for (let r = 1; Math.max(...score) < SHOP.ROUNDS; r++) {
      c.begin(r, score, SHOP.ROUNDS);
      const men = c.men;
      (out.points[r - 1] ??= []).push(...men.map((m) => m.points));
      for (let t = 0; t < 2; t++) {
        const mates = men.filter((m) => m.team === t);
        const plan = plans[t](mates.map((m) => m.points), r, score[1 - t] === SHOP.ROUNDS - 1 || lastRound(r, score, SHOP.ROUNDS));
        out.plans[plan]++;
        for (const m of mates) for (const code of shopping(m, plan, rng.int(1000))) c.order(m.slot, code);
      }
      c.close();
      const alive = [men.filter((m) => m.team === 0), men.filter((m) => m.team === 1)];
      const tired = new Array(8).fill(1);
      while (alive[0].length && alive[1].length) {
        const a = alive[0][rng.int(alive[0].length)], b = alive[1][rng.int(alive[1].length)];
        const sa = (strength(a) * tired[a.slot]) ** SKILL, sb = (strength(b) * tired[b.slot]) ** SKILL;
        const [w, l] = f() < sa / (sa + sb) ? [a, b] : [b, a];
        c.kill(w.slot);
        tired[w.slot] *= 0.8;
        alive[l.team].splice(alive[l.team].indexOf(l), 1);
      }
      const won = alive[0].length ? 0 : 1;
      c.over(won, (s) => alive[men[s].team].includes(men[s]));
      score[won]++;
      if (first < 0) first = won;
      if (last >= 0) out.again[won === last ? 0 : 1]++;
      last = won;
      out.rounds++;
    }
    const winner = score[0] > score[1] ? 0 : 1;
    out.won[winner]++;
    if (winner !== first) out.back++;
    const e = `4:${Math.min(...score)}`;
    out.ends[e] = (out.ends[e] ?? 0) + 1;
  }
  return out;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const o = play(Number(process.argv[2] ?? 2000), Number(process.argv[3] ?? 7));
  const pc = (x, of) => `${Math.round((1000 * x) / of) / 10} %`;
  console.log(`${o.matches} matches, ${o.rounds} rounds`);
  console.log(`who lost round 1 wins the match: ${pc(o.back, o.matches)} (with no money at all: 34.4 %)`);
  console.log(`who won a round wins the next one: ${pc(o.again[0], o.again[0] + o.again[1])}`);
  console.log('ends:', Object.keys(o.ends).sort().map((k) => `${k} ${pc(o.ends[k], o.matches)}`).join(', '));
  console.log('plans: save, half, full', o.plans.map((p) => pc(p, 2 * o.rounds)).join(', '));
  console.log('points at the counter by round:', o.points.map((p) => Math.round(p.reduce((a, b) => a + b, 0) / p.length)).join(', '));
}
