// What a phone is told of its cups wherever it is (src/cups.js cupList, viewOf): its next match, whether it has checked in,
// its own box in the tree, what a free cup's winner gets, and the numbers of the rules, so that no word in the game is a guess.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { AWARDS, CUP, cupOf } from '../src/cups.js';
import { byId, cupWorld } from './cup_kit.mjs';
import { MIN, SEC, T0, clock, makeKeys, players } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(20);
});
after(() => clock.restore());
const fresh = (t) => {
  clock.set(T0);
  t.after(() => clock.set(T0));
};
const card = async (w, p, cid) => (await w.list(p)).list.find((c) => c.cid === cid);

test('the list says my check-in and my next match; a stranger gets none, a match that is over gives none', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 5);
  const [me, , , , stranger] = ps;
  const by = byId(ps);
  const cid = w.make({ least: 4, most: 4 });
  await w.join(cid, ...ps.slice(0, 4));
  let c = await card(w, me, cid);
  assert.deepEqual([c.me, c.checked, c.next, c.place], ['in', false, undefined, undefined]);
  clock.set(T0 + 46 * MIN);
  await w.check(cid, ...ps.slice(0, 4));
  assert.equal((await card(w, me, cid)).checked, true);
  // nobody but the phones that ask for the list: the cup goes on by itself, the check-in closes and the matches are called
  clock.set(T0 + 55 * MIN);
  assert.equal((await card(w, me, cid)).phase, 'set');
  assert.equal(w.cup(cid).state, 'set');
  clock.set(T0 + 60 * MIN);
  c = await card(w, me, cid);
  const mine = () => w.games(cid).filter((x) => x.a === me.id || x.b === me.id).at(-1);
  let g = mine();
  const vs = () => by.get(mine().a === me.id ? mine().b : mine().a).name;
  assert.deepEqual([c.phase, c.next], ['run', { gid: g.gid, vs: vs(), at: g.at, late: g.at + CUP.LATE_MS, play: false }]);
  const s = await card(w, stranger, cid);
  assert.deepEqual([s.me, s.checked, s.next], ['', undefined, undefined], 'who is not in it hears nothing');
  // both at the door: it is on
  await w.door(by.get(g.a), g.gid);
  clock.add(SEC);
  await w.door(by.get(g.b), g.gid);
  assert.equal((await card(w, me, cid)).next.play, true);
  // the first round is over: mine gives none until the final is called; then that one
  const other = w.games(cid).find((x) => x.state === 'call');
  for (const pid of [other.a, other.b]) await w.door(by.get(pid), other.gid);
  clock.add(6 * MIN);
  await w.report(g.gid, { win: g.a === me.id ? 0 : 1 });
  assert.equal((await card(w, me, cid)).next, undefined);
  await w.report(other.gid, { win: 0 });
  c = await card(w, me, cid);
  g = mine();
  assert.deepEqual([g.round, c.next.gid, c.next.vs], [2, g.gid, vs()]);
  while (await w.playAll(cid, by, (a) => (a === me ? 0 : 1)));
  c = await card(w, me, cid);
  assert.deepEqual([c.phase, c.next, c.place], ['paid', undefined, 1]);
});

test('a knock-out: still in it until no match of mine can come', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 8);
  const by = byId(ps);
  const cid = w.make({ least: 8, most: 8 });
  await w.join(cid, ...ps);
  assert.equal('still' in (await card(w, ps[0], cid)), false, 'only while it runs');
  clock.set(T0 + 46 * MIN);
  await w.check(cid, ...ps);
  clock.set(T0 + 60 * MIN);
  await w.tick(cid);
  const still = async (pid) => (await card(w, by.get(pid), cid)).still;
  const round = (r) => w.games(cid).filter((g) => g.round === r && g.spot > 0);
  await w.playAll(cid, by, () => 0);
  assert.deepEqual([await still(round(1)[0].a), await still(round(1)[0].b)], [true, false], 'lost in the first round: out');
  await w.playAll(cid, by, () => 0);
  assert.deepEqual([await still(round(2)[0].a), await still(round(2)[0].b)], [true, true], 'who lost the semi-final plays for place 3');
  const third = w.games(cid).find((g) => g.spot === 0);
  for (const g of w.games(cid).filter((x) => x.state === 'call')) for (const pid of [g.a, g.b]) await w.door(by.get(pid), g.gid);
  clock.add(6 * MIN);
  await w.report(third.gid, { win: 0 });
  assert.deepEqual([await still(third.a), await still(third.b)], [false, false]);
});

test('the tree marks my box: 0 above, 1 below, -1 not mine; a stranger has none', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 4);
  const by = byId(ps);
  const cid = w.make({ least: 4, most: 4 });
  await w.join(cid, ...ps);
  clock.set(T0 + 46 * MIN);
  await w.check(cid, ...ps);
  clock.set(T0 + 60 * MIN);
  await w.tick(cid);
  const marks = async (p) => {
    const d = (await w.page(p, cid)).tree;
    return [...d.rounds.flat(), d.third].map((n) => n.me);
  };
  const g = w.games(cid);
  assert.deepEqual(await marks(by.get(g[0].a)), [0, -1, -1, -1]);
  assert.deepEqual(await marks(by.get(g[0].b)), [1, -1, -1, -1]);
  await w.playAll(cid, by, () => 1);
  assert.deepEqual(await marks(by.get(g[1].b)), [-1, 1, 1, -1]);
  assert.deepEqual(await marks(by.get(g[1].a)), [-1, 0, -1, 1], 'the match for place 3 is mine too');
});

test('each cup says its own rules in numbers, and what its winner gets', async (t) => {
  fresh(t);
  const w = cupWorld();
  const [p] = await players(w.env, 1);
  const cid = w.make();
  const c = await card(w, p, cid);
  assert.deepEqual(c.rules, { check: 15, close: 5, late: 3, games: 4 });
  assert.deepEqual([CUP.CHECK_MS, CUP.CLOSE_MS, CUP.LATE_MS, CUP.GAMES], [15 * MIN, 5 * MIN, 3 * MIN, 4]);
  assert.deepEqual((await w.page(p, cid)).cup.rules, c.rules);
  assert.equal(c.award, '', 'for honour');
  w.env.DB.db.prepare("UPDATE cups SET award = 'plate' WHERE cid = ?").run(cid);
  assert.deepEqual([(await card(w, p, cid)).award, (await w.page(p, cid)).cup.award], ['plate', 'plate']);
  assert.throws(() => w.env.DB.db.prepare("UPDATE cups SET award = 'a car' WHERE cid = ?").run(cid));
});

test('a new cup promises only what the game can show today', () => {
  const good = { name: 'NIGHT CUP', kind: 'league', start: T0 + 60 * MIN, ends: T0 + 180 * MIN, entry: 0, house: 10, least: 4, most: 24 };
  assert.deepEqual([...AWARDS], ['']);
  assert.equal(cupOf(good, T0).award, '');
  assert.equal(cupOf({ ...good, award: '' }, T0).award, '');
  for (const award of ['plate', 'a car', 5]) assert.equal(cupOf({ ...good, award }, T0).err?.[0], 'award');
});
