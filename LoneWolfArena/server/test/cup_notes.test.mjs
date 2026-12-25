// THE INBOX of a cup (src/notify.js, src/cups.js): that the check-in is open, once a cup, to who has not checked in; that a place
// won. Nothing of it while `notes` is off, and never twice, whoever pushes the cup and however often.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { CUP, sweepCups } from '../src/cups.js';
import { KINDS } from '../src/notify.js';
import { byId, cupWorld } from './cup_kit.mjs';
import { MIN, T0, clock, get, give, makeKeys, players, q } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());
const fresh = (t) => {
  clock.set(T0);
  t.after(() => clock.set(T0));
};
const rows = (w) => q(w.env, 'SELECT pid, kind, ref, num FROM notes ORDER BY n');
const inbox = async (w, p) => (await get(w.env, p, '/v1/notes')).body.notes.map((x) => [x.title, x.body, x.go]);
const clockOf = (ms) => new Date(ms + 330 * MIN).toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit', timeZone: 'UTC' });

test('the check-in is open: everybody who has a place or waits and has not checked in is told, once', async (t) => {
  fresh(t);
  const w = cupWorld({ notes: true });
  const ps = await players(w.env, 6);
  const start = T0 + 60 * MIN;
  const cid = w.make({ kind: 'league', least: 2, most: 4, start });
  await w.join(cid, ...ps.slice(0, 5));
  clock.set(start - CUP.CHECK_MS - 1000);
  await sweepCups(w.env, Date.now());
  assert.deepEqual(rows(w), [], 'not before it opens');
  clock.set(start - CUP.CHECK_MS);
  await w.check(cid, ps[0]);
  await sweepCups(w.env, Date.now());
  assert.deepEqual(rows(w).map((x) => [x.pid, x.kind, x.ref].join()).sort(), ps.slice(1, 5).map((p) => [p.id, 'cup_soon', cid].join()).sort(), 'the one who checked in needs no word');
  assert.deepEqual(await inbox(w, ps[1]), [[
    `Your cup begins at ${clockOf(start)}`, `The check-in is open until ${clockOf(start - CUP.CLOSE_MS)}. Open the cup and press CHECK IN, or your place goes to the next player.`, `cup:${cid}`,
  ]]);
  clock.add(MIN);
  await w.join(cid, ps[5]);
  await sweepCups(w.env, Date.now());
  await w.push(cid);
  assert.equal(rows(w).length, 4, 'told once a cup');
  w.sound();
});

test('a cup with an entry: the winner and every other place that won something are told, after the prizes were paid', async (t) => {
  fresh(t);
  const w = cupWorld({ notes: true });
  const ps = await players(w.env, 8);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 10, 0);
  const cid = w.make({ entry: 10, least: 4, most: 8, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  const before = rows(w).length;
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  w.person = false;
  while (await w.playAll(cid, by, (a, b) => (ps.indexOf(a) < ps.indexOf(b) ? 0 : 1))) await w.push(cid);
  assert.equal(rows(w).length, before, 'nobody is told of a prize that waits');
  await w.pay(cid);
  const place = (n) => w.players(cid).find((p) => p.place === n);
  const [one, two] = [place(1), place(2)];
  assert.deepEqual(rows(w).slice(before).map((x) => [x.pid, x.kind, x.ref, x.num]), [[one.pid, 'cup_prize', cid, 47], [two.pid, 'cup_prize', cid, 25]]);
  assert.deepEqual((await inbox(w, by.get(one.pid)))[0], [KINDS.cup_won[0], 'Your place in the cup won 47 diamonds: they are in your wallet.', `cup:${cid}`]);
  assert.equal((await inbox(w, by.get(two.pid)))[0][0], KINDS.cup_prize[0]);
  const n = rows(w).length;
  await w.push(cid);
  await sweepCups(w.env, Date.now());
  assert.equal(rows(w).length, n);
  w.sound();
});

test('a free cup: place 1 is told that he won it, without a word about diamonds; with `notes` off nobody is told anything', async (t) => {
  fresh(t);
  for (const notes of [true, false]) {
    const w = cupWorld({ notes });
    const ps = await players(w.env, 4);
    const by = byId(ps);
    const cid = w.make({ least: 2, most: 4, start: Date.now() + 20 * MIN });
    await w.join(cid, ...ps);
    clock.add(5 * MIN);
    await sweepCups(w.env, Date.now());
    assert.equal(rows(w).length, notes ? 4 : 0);
    await w.check(cid, ...ps);
    clock.add(15 * MIN);
    await w.push(cid);
    while (await w.playAll(cid, by, (a, b) => (ps.indexOf(a) < ps.indexOf(b) ? 0 : 1))) await w.push(cid);
    assert.equal(w.cup(cid).state, 'paid');
    assert.deepEqual(rows(w).slice(4).map((x) => [x.pid, x.kind]), notes ? [[ps[0].id, 'cup_won']] : []);
    if (notes) assert.ok(!/diamond|coin|\d+ /i.test((await inbox(w, ps[0]))[0].join(' ').replace('place 1', '')));
    w.sound();
  }
});
