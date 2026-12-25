// GUN COUNTER in the room (core/shop.js through rules.js and room.js): phones buy by PICK, the room decides and tells each
// team its own counter (SHOP); the round, the fight, the armour, a restart. (A whole match: shop_match.test.mjs.)
import test from 'node:test';
import assert from 'node:assert/strict';
import { S, C as CT, PHASE, ERR, decodeServer, encodeServer } from '../src/core/codec.js';
import { SHOP, ORDER, NO_GUN, gunPrice } from '../src/core/shop.js';
import { WEAPON_IDS, KIT } from '../src/core/gen/weapons.js';
import * as CB from '../src/core/combat.js';
import { makeRoom, join, play, restart } from './room_harness.mjs';

const RULES = { gun: 'counter', rounds: 4 };
const gun = (id) => WEAPON_IDS.indexOf(id);
const SIDEARM = gun(KIT.SIDEARM);
const NOTHING = () => ({});

function started(rules = RULES, o = {}) {
  const { host, room } = makeRoom({ perTeam: 4, rules, ...o });
  const phones = join(room, 8);
  for (const ph of phones) ph.answers = true;
  for (const ph of phones) ph.send({ type: CT.READY, ready: 1 });
  play(host, room, phones, 1);
  assert.equal(room.match.phase, PHASE.PREP);
  return { host, room, phones };
}

const buy = (ph, ...codes) => { for (const c of codes) ph.send({ type: CT.PICK, gun: c }); };
const mine = (ph) => ph.last(S.SHOP).men.find((m) => m.slot === ph.welcome.you);
const errors = (ph) => ph.all(S.ERROR).map((e) => e.code);

test('the counter opens before the first round: 500 points, the side arm, 12 seconds; each team is told its own', () => {
  const { host, room, phones } = started();
  for (const ph of phones) {
    assert.equal(ph.welcome.gunMode, 3);
    const told = ph.last(S.SHOP);
    assert.deepEqual(told.men.map((m) => m.slot), [0, 1, 2, 3, 4, 5, 6, 7].filter((s) => s % 2 === ph.welcome.team));
    assert.equal(mine(ph).points, SHOP.START);
    assert.equal(mine(ph).gun, NO_GUN);
    assert.equal(ph.last(S.ROUND).pickMask, 0);
  }
  const r = phones[0].last(S.ROUND);
  assert.equal(r.phaseEnd - r.phaseStart, SHOP.BUY_S * 60);
  play(host, room, phones, 3);
  const me = phones[0].last(S.SNAPSHOT).me;
  assert.equal(me.gun, SIDEARM);
  assert.deepEqual([me.medkits, me.walls, me.frags], [0, 0, 0]);
});

test('one order buys, another gives back; what is too dear gets an ERROR and costs nothing', () => {
  const { host, room, phones } = started();
  const [a, b, c] = phones;
  const tellings = b.all(S.SHOP).length;
  buy(a, gun('ak'));
  assert.deepEqual(errors(a), [ERR.BAD_PICK]);
  buy(a, gun('pistol'));
  assert.equal(mine(a).points, SHOP.START - gunPrice(gun('pistol')));
  assert.equal(mine(a).gun, gun('pistol'));
  play(host, room, phones, 3);
  assert.equal(a.last(S.SNAPSHOT).me.gun, gun('pistol'));
  buy(a, gun('pistol') + ORDER.BACK, ORDER.KITS, ORDER.BAGS);
  assert.equal(mine(a).points, 0);
  assert.equal(mine(c).points, SHOP.START, 'a mate has his own');
  assert.equal(c.last(S.SHOP).men.find((m) => m.slot === 0).points, 0, 'and sees mine');
  assert.equal(b.all(S.SHOP).length, tellings, 'the other side is told nothing of it');
  play(host, room, phones, 3);
  const me = a.last(S.SNAPSHOT).me;
  assert.deepEqual([me.gun, me.medkits, me.walls, me.frags], [SIDEARM, 2, 2, 0]);
});

test('a gun laid down goes to the mate who takes it', () => {
  const { host, room, phones } = started();
  const [a, b, c] = phones;
  buy(a, gun('pistol'), ORDER.LAY);
  buy(b, ORDER.TAKE + 0);
  assert.deepEqual(errors(b), [ERR.BAD_PICK], 'not to the other side');
  buy(c, ORDER.TAKE + 0);
  assert.deepEqual([mine(c).gun, mine(a).gun], [gun('pistol'), NO_GUN]);
  assert.deepEqual([mine(c).points, mine(a).points], [500, 0]);
  play(host, room, phones, 3);
  assert.deepEqual([c.last(S.SNAPSHOT).me.gun, a.last(S.SNAPSHOT).me.gun], [gun('pistol'), SIDEARM]);
});

test('everybody READY: the fight begins 3 seconds later, and the counter is closed', () => {
  const { host, room, phones } = started();
  play(host, room, phones, 60);
  for (const ph of phones.slice(1)) buy(ph, ORDER.READY);
  assert.equal(phones[0].last(S.ROUND).phaseEnd, room.match.phaseStart + SHOP.BUY_S * 60);
  phones[0].send({ type: CT.LEAVE });
  assert.equal(phones[1].last(S.ROUND).phaseEnd, room.tick + 3 * 60, 'nobody waits for one who has left');
  play(host, room, phones.slice(1), 3 * 60 + 2);
  assert.equal(room.match.phase, PHASE.FIGHT);
  buy(phones[1], ORDER.KITS);
  assert.deepEqual(errors(phones[1]), [ERR.NOT_NOW]);
});

test('the armour of the counter is what stops a hit', () => {
  const { room, phones } = started();
  const m = room.match, [f, foe] = m.fighters;
  m.counter.men[0].points = 9000;
  // what a hit of 100 costs him: on the body, on the head
  const hits = () => [CB.ZONE.BODY, CB.ZONE.HEAD].map((zone) => { f.hp = f.hpMax; return CB.takeDamage(m, f, 100, zone, foe, CB.CAUSE.GUN); });
  assert.deepEqual([f.vest, f.helmet, ...hits()], [0, 0, 100, 100]);
  buy(phones[0], ORDER.VEST);
  assert.deepEqual([f.vest, f.helmet, ...hits()], [0.2, 0, 80, 100]);
  buy(phones[0], ORDER.VEST_FULL, ORDER.HELMET);
  assert.deepEqual([f.vest, f.helmet, ...hits()], [0.35, 0.45, 65, 55]);
});

test('the round after: points for the round and the kills; who still stands keeps his gun', () => {
  const { host, room, phones } = started();
  const m = room.match;
  buy(phones[0], gun('pistol'));
  buy(phones[2], gun('pistol'));
  play(host, room, phones, SHOP.BUY_S * 60 + 2);
  assert.equal(m.phase, PHASE.FIGHT);
  for (const s of [1, 3, 5, 7]) m.down(m.fighters[s], m.fighters[0], false, 0);
  m.down(m.fighters[2], m.fighters[2], false, 0);
  m._out(m.fighters[2], -1, false, 0);
  let guard = 0;
  while (!(m.phase === PHASE.PREP && m.round === 2) && guard++ < 60 * 30) play(host, room, phones, 1);
  const kills = m.fighters[0].stats.kills;
  assert.equal(kills, 4);
  const told = phones[0].last(S.SHOP);
  assert.deepEqual([told.gotRound, told.gotKills], [SHOP.WIN, kills * SHOP.KILL]);
  assert.equal(mine(phones[0]).points, SHOP.WIN + kills * SHOP.KILL);
  assert.equal(mine(phones[0]).gun, gun('pistol'));
  assert.equal(mine(phones[2]).gun, NO_GUN);
  assert.equal(mine(phones[1]).points, SHOP.START + SHOP.LOSS);
});

test('a restarted room goes on with everybody\'s points and guns', () => {
  const { host, room, phones } = started();
  const m = room.match;
  buy(phones[0], gun('pistol'));
  play(host, room, phones, SHOP.BUY_S * 60 + 2);
  for (const s of [1, 3, 5, 7]) m.down(m.fighters[s], m.fighters[0], false, 0);
  let guard = 0;
  while (!(m.phase === PHASE.PREP && m.round === 2) && guard++ < 60 * 30) play(host, room, phones, 1);
  const before = m.counter.men.map((x) => [x.points, x.gun, x.vest]);
  buy(phones[0], ORDER.VEST);
  play(host, room, phones, 120);
  const again = restart(host);
  const back = join(again.room, 8);
  play(again.host, again.room, back, 60 * 3);
  const k = again.room.match;
  assert.equal(k.round, 2);
  assert.deepEqual(k.counter.men.map((x) => [x.points, x.gun, x.vest]), before, 'the round begins again from its start');
  assert.equal(mine(back[0]).points, before[0][0]);
});

test('a room without a counter: no word of it on any line', () => {
  const { room, phones } = started(null);
  assert.equal(room.match.counter, null);
  for (const ph of phones) {
    assert.equal(ph.all(S.SHOP).length, 0);
    assert.equal(ph.welcome.gunMode, 0);
  }
  buy(phones[0], gun('ak'));
  assert.deepEqual(errors(phones[0]), []);
});

test('a duel has no counter: such a rule is the pick there', () => {
  const { room } = makeRoom({ rules: RULES });
  assert.equal(room.match.counter, null);
  assert.equal(room.match.rules.gun, 'pick');
});

test('SHOP on the wire: what goes in comes out', () => {
  const msg = {
    type: S.SHOP, flags: 1, gotRound: 2000, gotKills: 400,
    men: [{ slot: 3, points: 9000, gun: 11, gunOld: NO_GUN, gunPaid: 2600, vest: 6, vestPaid: 600, flags: 0x7f }],
  };
  assert.deepEqual(decodeServer(encodeServer(msg)), msg);
});
