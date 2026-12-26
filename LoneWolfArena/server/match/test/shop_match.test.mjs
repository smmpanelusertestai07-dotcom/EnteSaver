// GUN COUNTER online, a whole match: two scripted teams of four on the room's own wire (WELCOME, SHOP, PICK, STATE, RESULT). Before
// each round every phone buys what its team's plan says out of the points the room told it, then they fight it out; first to 4.
import test from 'node:test';
import assert from 'node:assert/strict';
import { S, C as CT, PHASE, SHOP_FLAG } from '../src/core/codec.js';
import { SHOP, ORDER, PLAN, shopping, teamPlan } from '../src/core/shop.js';
import { Rng } from '../src/core/combat.js';
import { makeRoom, join, play, brawler } from './room_harness.mjs';

const NOTHING = () => ({});
const buy = (ph, ...codes) => { for (const c of codes) ph.send({ type: CT.PICK, gun: c }); };
const mine = (ph) => ph.last(S.SHOP).men.find((m) => m.slot === ph.welcome.you);
const errors = (ph) => ph.all(S.ERROR).map((e) => e.code);

test('a whole match of two teams that buy: four rounds won, nobody ever below 0 or over 9,000', () => {
  const { host, room } = makeRoom({ perTeam: 4, rules: { gun: 'counter', rounds: 4 } });
  const phones = join(room, 8);
  for (const ph of phones) {
    ph.answers = true;
    const read = ph.receive.bind(ph);             // (the snapshots of a whole match have their own tests: not read here)
    ph.receive = (bytes) => { if (bytes[0] !== S.SNAPSHOT) read(bytes); };
  }
  for (const ph of phones) ph.send({ type: CT.READY, ready: 1 });
  play(host, room, phones, 1);
  const m = room.match, rng = new Rng(11), fight = brawler(room, rng);
  let guard = 0, round = 0;
  const plans = new Set(), guns = new Set();
  while (m.phase !== PHASE.END && guard++ < 60 * 60 * 25) {
    if (m.phase === PHASE.PREP && m.round !== round) {
      round = m.round;
      for (const team of [0, 1]) {
        const mates = phones.filter((ph) => ph.welcome.team === team);
        const plan = teamPlan(mates.map((ph) => mine(ph).points), round, m.scores[1 - team] === m.goal - 1);
        plans.add(plan);
        for (const ph of mates) {
          const me = mine(ph), has = { points: me.points, gun: me.gun, vest: me.vest & 3, helmet: (me.flags & SHOP_FLAG.HELMET) !== 0 };
          for (const c of shopping(has, plan, rng.int(1000))) buy(ph, c);
          buy(ph, ORDER.READY);
          assert.deepEqual(errors(ph), []);
          guns.add(mine(ph).gun);
        }
      }
      for (const x of m.counter.men) assert.ok(x.points >= 0 && x.points <= SHOP.MOST);
      assert.ok(m.phaseEnd - m.phaseStart <= SHOP.BUY_S * 60);
    }
    play(host, room, phones, 1, m.phase === PHASE.FIGHT ? fight : NOTHING);
  }
  const r = phones[0].last(S.RESULT);
  assert.ok(r, 'a result');
  assert.equal(Math.max(...m.scores), 4);
  assert.equal(r.winner, m.scores.indexOf(4));
  assert.ok(round >= 4 && round <= 7);
  assert.ok(plans.has(PLAN.FULL) && plans.size >= 2, 'they saved and they spent');
  assert.ok(guns.size >= 4, 'more than one gun was carried');
  assert.deepEqual(host.tampered, []);
});
