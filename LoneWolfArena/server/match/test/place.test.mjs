// Where a new room goes on the Node host, and when the host is full (src/node/place.js; design/
// MATCH_SERVER.txt LATE AND FULL): a room's cost, what a process measures of itself, when it is
// shut and open again, the choice between processes, and what the matchmaker does with "full".
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Meter, PLACE, choose, costOf, heard, least, loadOf, newPlace } from '../src/node/place.js';
import { NodeHost, configOf } from '../src/node/server.js';
import { MM, Matchmaker, askOf } from '../src/core/matchmaker.js';
import { LIMITS } from '../src/core/room.js';
import { MODE } from '../src/core/codec.js';
import { SERVER_KEY, TICKET_KEY, acc, ask, askOf as body, config, join, paidId, paidOf, startHost, until } from './node_kit.mjs';

const place = (o = {}) => Object.assign(newPlace(), o);
/** A second in which the loop was busy for `busy` % (a meter's own running totals). */
class Seconds {
  constructor() {
    this.m = new Meter();
    this.active = 0;
    this.idle = 0;
  }

  /** timers on time and late ones (each ms after it was due), then the second is over. */
  run(busy, { onTime = 0, late = [], skipped = 0, sum = 0 } = {}) {
    for (let i = 0; i < onTime; i++) this.m.came(0.3);
    for (const ms of late) this.m.came(ms);
    this.active += busy * 10;
    this.idle += 1000 - busy * 10;
    return this.m.second(this.active, this.idle, skipped, sum);
  }
}

test('what a room costs, and the largest that still fits', () => {
  assert.deepEqual([1, 2, 3, 4, 8, 9, 16, 32, 50, 51, 75, 76, 100].map(costOf), [4, 4, 6, 6, 7, 8, 8, 9, 10, 15, 15, 19, 19]);
  for (let n = 2; n <= 100; n++) assert.ok(costOf(n) >= costOf(n - 1), `${n} players never cost less than ${n - 1}`);
  const largest = (p) => {
    let n = 0;
    while (n < 100 && choose([p], { n: n + 1, limit: 70 }) === p) n++;
    return n;
  };
  assert.deepEqual([0, 51, 52, 56, 60, 61, 63, 66, 67].map((sum) => largest(place({ sum }))), [100, 100, 75, 50, 50, 32, 8, 2, 0]);
  assert.equal(largest(place({ sum: 10, busy: 61 })), 32, 'what it measures counts when that is more than its rooms');
  assert.equal(largest(place({ sum: 40, own: 1.5 })), 50, 'its rooms cost half more than the table');
  assert.equal(largest(place({ sum: 40, coming: 21 })), 32, 'the rooms on their way to it count');
  assert.equal(choose([place({ sum: 70 })], { n: 100, limit: 70 }), null);
  assert.ok(choose([place({ sum: 76 })], { n: 2, limit: 70, paid: true }), 'a paid room: ten more');
  assert.equal(choose([place({ sum: 77 })], { n: 2, limit: 70, paid: true }), null);
});

test('1 % late shuts a process, 10 s under half of it opens it, an idle one is not shut', () => {
  const s = new Seconds();
  const p = place();
  // 6 rooms, 60 timers a second each, 40 % busy; in one second 36 of 3,600 come 9 ms late: 1 % of the last 10 s
  for (let i = 0; i < 9; i++) heard(p, s.run(40, { onTime: 360 }));
  assert.deepEqual([p.shut, p.late, p.busy, p.p99], [false, 0, 40, 1]);
  heard(p, s.run(40, { onTime: 324, late: new Array(36).fill(9) }));
  assert.deepEqual([p.shut, p.late, p.worst, p.p99], [true, 1, 9, 1]);
  assert.equal(choose([p], { n: 2, limit: 70 }), null, 'no new room there');
  // those 36 count for ten seconds; then ten seconds under half a percent
  let n = 0;
  while (p.shut && n < 60) {
    heard(p, s.run(40, { onTime: 360 }));
    n++;
  }
  assert.equal(n, 9 + PLACE.OPEN_S);
  assert.deepEqual([p.late, p.worst], [0, 0]);
  assert.ok(choose([p], { n: 2, limit: 70 }), 'open again');
  // half a percent late in between: the ten seconds begin again
  const q = place({ shut: true });
  for (let i = 0; i < 9; i++) heard(q, { late: 0.4, busy: 40 });
  heard(q, { late: 0.5, busy: 40 });
  for (let i = 0; i < 9; i++) heard(q, { late: 0.4, busy: 40 });
  assert.equal(q.shut, true);
  heard(q, { late: 0, busy: 40 });
  assert.equal(q.shut, false);
  // a timer exactly 8 ms late is not late; a tick a room skipped shuts at once
  assert.deepEqual([s.run(40, { onTime: 100, late: new Array(900).fill(8) }).late, new Seconds().run(40, { late: [8.01], onTime: 0 }).late], [0, 100]);
  heard(q, { late: 0, busy: 40, skipped: 1 });
  assert.equal(q.shut, true);

  // an idle process (its own ten timers a second): one hiccup of 50 ms in ten seconds is 1 % late, and no reason to shut it
  const idle = new Seconds(), r = place();
  for (let i = 0; i < 9; i++) heard(r, idle.run(2, { onTime: 10 }));
  heard(r, idle.run(2, { onTime: 9, late: [50] }));
  assert.deepEqual([r.shut, r.late, r.worst, r.p99], [false, 1, 50, 1]);
  // two of them: the 99 % value is over 33 ms, whatever little it does itself
  heard(r, idle.run(2, { onTime: 9, late: [50] }));
  assert.deepEqual([r.shut, r.late, r.p99], [true, 2, 50]);
  // it opens by the measure that shuts it: the odd late timer of the machine alone does not keep it shut, however long that goes on
  const quiet = () => idle.run(2, { onTime: 9, late: [12] });
  n = 0;
  while (r.shut && n < 60) {
    heard(r, quiet());
    n++;
  }
  assert.deepEqual([r.shut, r.late, r.p99, n], [false, 10, 12, 8 + PLACE.OPEN_S]);
  // a busy one waits until its timers come on time, and so does an idle one whose room skips ticks
  const busy = place({ shut: true }), skips = place({ shut: true });
  for (let i = 0; i < 60; i++) {
    heard(busy, { late: 0.6, busy: PLACE.IDLE, p99: 12 });
    heard(skips, { late: 0.6, busy: 2, p99: 12, skipped: 1 });
  }
  assert.deepEqual([busy.shut, skips.shut], [true, true]);
});

test('own is slow: a busy process does not talk itself free', () => {
  // fifteen rooms (60 % by the table) that do nothing for a while: after 5 s they still count nearly whole
  const s = new Seconds(), p = place();
  for (let i = 0; i < 5; i++) heard(p, { ...s.run(3, { sum: 60 }), sum: 60 });
  assert.ok(loadOf(p) > 56 && loadOf(p) < 60, `${loadOf(p)}`);
  // the average of a minute, never under 0.3 of the table
  for (let i = 0; i < 25; i++) heard(p, { ...s.run(3, { sum: 60 }), sum: 60 });
  assert.equal(p.own, 0.65);
  for (let i = 0; i < 60; i++) heard(p, { ...s.run(3, { sum: 60 }), sum: 60 });
  assert.deepEqual([p.own, loadOf(p)], [0.3, 18]);
  // and slow up again; at most twice the table
  for (let i = 0; i < 30; i++) heard(p, { ...s.run(100, { sum: 40 }), sum: 40 });
  assert.ok(p.own > 0.9 && p.own < 1.2, `${p.own}`);
  assert.equal(loadOf(p), 100, 'what it measures counts at once');
  for (let i = 0; i < 60; i++) heard(p, { ...s.run(100, { sum: 40 }), sum: 40 });
  assert.equal(p.own, 2);
  // few rooms say nothing about what rooms cost: the table counts
  heard(p, { ...s.run(100, { sum: 8 }), sum: 8 });
  assert.equal(p.own, 1);
});

test('the lowest load, then the fewest rooms, all together under N x the limit', () => {
  const a = place({ sum: 20, rooms: 5 }), b = place({ sum: 12, rooms: 3 }), c = place({ sum: 12, rooms: 2 });
  const all = [a, b, c];
  const want = { n: 2, limit: 70, count: 3 };
  assert.equal(choose(all, want), c);
  c.coming = 4;
  assert.equal(choose(all, want), b, 'a room on its way counts');
  b.busy = 40;
  assert.equal(choose(all, want), c, 'what it measures counts');
  for (const [k, v, back] of [['on', false, true], ['shut', true, false], ['quiet', PLACE.QUIET, 0]]) {
    c[k] = v;
    assert.equal(choose(all, want), a, `not there: ${k}`);
    c[k] = back;
  }
  c.quiet = PLACE.QUIET - 1;
  assert.equal(choose(all, want), c, 'two looks without a word: still');
  // two of three have room, but an old process that ends holds rooms too: all together 3 x 70
  const old = place({ on: false, sum: 60, rooms: 12 });
  const full = [place({ sum: 48 }), place({ sum: 50 }), place({ sum: 48 })];
  assert.ok(choose([...full, old], want));
  full[1].sum = 51;
  assert.equal(choose([...full, old], want), null);
  assert.ok(choose(full, want), 'without the old one there is room');
  assert.ok(choose([...full, old], { ...want, paid: true }), 'a paid room: ten more for each');
  // no room anywhere: a paid room goes to the lowest load of those that speak, late or not
  const x = place({ sum: 90 }), y = place({ sum: 80, shut: true }), z = place({ sum: 10, quiet: 9 });
  assert.equal(choose([x, y, z], { ...want, paid: true }), null);
  assert.equal(least([x, y, z]), y);
  assert.equal(least([place({ on: false }), z]), z, 'none speaks: the one that is on');
  assert.equal(least([place({ on: false })]), null);
});

test('a gathering BR keeps its place', () => {
  const want = (br, o = {}) => ({ n: 2, limit: 70, count: 3, br, ...o });
  const a = place({ sum: 30 }), b = place({ sum: 48 }), c = place({ sum: 60 });
  assert.equal(choose([a, b, c], want(0)), a);
  assert.equal(choose([a, b, c], want(50)), a, 'a BR of 100 (19 %) still fits beside it');
  a.sum = 48;
  assert.equal(choose([a, c], want(50)), c, 'it would not: the small room goes to the next one');
  assert.equal(choose([a, c], want(50, { n: 8 })), c);
  assert.equal(choose([a, c], want(50, { n: 16 })), a, 'only small rooms make way');
  assert.equal(choose([a, c], want(12)), a, 'a BR of 24 (9 %) fits');
  assert.equal(choose([a], want(50, { count: 1 })), null, 'the only process: the small room waits');
  assert.equal(choose([a], want(50, { count: 1, paid: true })), a, 'a paid one does not');
  assert.equal(choose([a], { n: 100, limit: 70 }), a, 'and the BR itself takes it');
});

/** A matchmaker whose host has the two questions; room: whether a room can be made now, starting: whether a process is just starting. */
function asked() {
  const h = { t: 1e6, room: true, starting: false, made: [], heard: [], n: 0 };
  const mm = new Matchmaker({
    now: () => h.t,
    roomId: (prefix) => `${prefix}${++h.n}`,
    code: () => String(100000 + ++h.n),
    make: (c) => h.made.push(c),
    fits: (mode, n) => (h.heard.push(['fits', mode, n]), h.room),
    full: (mode, n) => (h.heard.push(['full', mode, n]), !h.room && !h.starting),
  });
  h.mm = mm;
  h.ask = (i, extra) => mm.ask(askOf(body(i, extra)));
  /** What was asked since the last look. */
  h.words = () => h.heard.splice(0);
  return h;
}
const FULL = { ok: false, err: 'full' };

test('full: a new search hears it, who waits keeps his turn, START keeps the code, a paid room never hears it', () => {
  const h = asked();
  // 1 v 1: only a new search is asked about (a room of two), and only a full set about its room
  assert.equal(h.ask(1).wait, true);
  assert.deepEqual(h.words(), [['full', MODE.SOLO, 2]]);
  h.room = false;
  assert.deepEqual(h.ask(2), FULL);
  assert.deepEqual([h.mm.stats().waiting, h.words()], [{ '1:n': 1 }, [['full', MODE.SOLO, 2]]], 'nobody more waits');
  assert.equal(h.ask(1).wait, true, 'who waits goes on');
  assert.equal(h.ask(1, { q: 'again' }).wait, true, 'also with a new search of his own');
  assert.deepEqual(h.words(), [], 'without a question');
  assert.deepEqual(h.ask(3, { mode: MODE.DUO }), FULL);
  assert.deepEqual(h.words(), [['full', MODE.DUO, 4]]);
  assert.deepEqual(h.mm.stats().waiting, { '1:n': 1 }, 'no empty line is left behind');

  // a process is just starting: a new search is taken, a full set waits on in its order
  h.starting = true;
  h.t += 1000;
  assert.equal(h.ask(2).wait, true);
  h.t += 1000;
  assert.equal(h.ask(3).wait, true);
  assert.deepEqual(h.words().filter((w) => w[0] === 'fits'), [['fits', MODE.SOLO, 2], ['fits', MODE.SOLO, 2]]);
  assert.deepEqual([h.made.length, h.mm.stats().waiting], [0, { '1:n': 3 }]);
  h.room = true;
  assert.equal(h.ask(3).wait, true, 'the last one asks: the two before him play');
  assert.deepEqual(h.made.map((c) => c.players.map((p) => p.account)), [[acc(1), acc(2)]]);
  assert.equal(h.ask(1, { q: 'again' }).room, h.made[0].id);
  h.words();

  // a party: its first member hears it; once one of them waits, the others are taken
  const party = [acc(11), acc(12)];
  h.room = false;
  h.starting = false;
  assert.deepEqual(h.ask(11, { mode: MODE.DUO, group: party }), FULL);
  h.room = true;
  assert.equal(h.ask(11, { mode: MODE.DUO, group: party }).wait, true);
  h.room = false;
  assert.equal(h.ask(12, { mode: MODE.DUO, group: party }).wait, true, 'his party waits already');
  assert.deepEqual(h.ask(13, { mode: MODE.DUO, group: [acc(13), acc(11)] }), FULL, 'another party with one of them');
  h.room = true;
  assert.equal(h.ask(14, { mode: MODE.SQUAD, group: [acc(14), acc(15)] }).wait, true);
  h.room = false;
  h.t += MM.STALE_MS - 500;
  assert.deepEqual(h.ask(16), FULL);                       // (who gave up was looked for just now: not again for a second)
  h.t += 500;
  assert.deepEqual(h.ask(15, { mode: MODE.SQUAD, group: [acc(14), acc(15)] }), FULL, 'his party has given up');
  h.words();

  // BR: the question is for all who wait and this one; when it is due and has no room, everybody waits on
  h.room = true;
  for (let i = 0; i < 5; i++) h.ask(20 + i, { mode: MODE.BR });
  assert.deepEqual(h.words(), [1, 2, 3, 4, 5].map((n) => ['full', MODE.BR, n]));
  const all = (t) => {
    h.t += t;
    return [0, 1, 2, 3, 4].map((i) => h.ask(20 + i, { mode: MODE.BR }));
  };
  for (let t = 0; t < MM.BR_WAIT_MS; t += 5000) all(5000);
  assert.ok(h.made.at(-1).mode === MODE.BR && h.made.at(-1).players.length === 5, 'due after 60 s');
  const n = h.made.length;
  for (let i = 0; i < 5; i++) h.ask(20 + i, { mode: MODE.BR, q: 'next' });
  h.room = false;
  h.words();
  const next = (t) => {
    h.t += t;
    return [0, 1, 2, 3, 4].map((i) => h.ask(20 + i, { mode: MODE.BR, q: 'next' }));
  };
  for (let t = 0; t < MM.BR_WAIT_MS + 10000; t += 5000) assert.ok(next(5000).every((r) => r.wait), 'nobody is sent away');
  assert.ok(h.words().every((w) => w[0] === 'fits' && w[1] === MODE.BR && w[2] === 5));
  assert.equal(h.made.length, n);
  h.room = true;
  assert.ok(next(1000)[0].room, 'the first ask with room starts it');
  assert.deepEqual(h.made.at(-1).players.map((p) => p.account), [20, 21, 22, 23, 24].map(acc), 'in the order they came');

  // a room code: "new" hears it (the code he has stays), START hears it and keeps the lobby and its code
  h.words();
  const { code } = h.ask(31, { code: 'new' });
  assert.deepEqual(h.words(), [['full', MODE.SOLO, 2]]);
  h.ask(32, { code, team: 1 });
  h.room = false;
  assert.deepEqual(h.ask(33, { code: 'new' }), FULL);
  assert.deepEqual(h.ask(31, { code: 'new' }), FULL);
  assert.equal(h.mm.stats().codes, 1);
  h.words();
  assert.deepEqual(h.ask(31, { code, start: true }), FULL);
  assert.deepEqual(h.words(), [['fits', MODE.SOLO, 2]]);
  assert.deepEqual(h.ask(32, { code }).members.map((m) => [m.name, m.team, m.owner]), [['p31', 0, true], ['p32', 1, false]]);
  h.room = true;
  const seat = h.ask(31, { code, start: true });
  assert.deepEqual([seat.ok, seat.slot, h.ask(32, { code }).room], [true, 0, seat.room]);

  // a paid room: made, and nobody asked
  h.room = false;
  h.words();
  const room = paidId(3);
  assert.deepEqual(h.ask(41, { paid: paidOf(room, 41) }), { ok: true, room, slot: 0, team: 0, mode: MODE.SOLO });
  assert.deepEqual([h.made.at(-1).id, h.words()], [room, []]);
});

const TODAY = ['port', 'host', 'db', 'api', 'ticketKey', 'serverKey', 'warnings', 'roomLimits'];

test('nothing set: the one process is never full', async () => {
  for (const env of [{}, { MATCH_FULL_AT: '' }]) assert.deepEqual(Object.keys(configOf(env)), TODAY);
  const h = await startHost();
  try {
    assert.deepEqual([h.host.meter, h.host.mm.mm.host.fits, h.host.mm.mm.host.full], [null, undefined, undefined], 'nothing is measured, nobody is asked');
    for (let i = 0; i < 40; i++) assert.equal(h.host.make(config(`r-${i}`, 2, 100 + 2 * i)), true);     // (160 % of a core by the table)
    assert.equal((await ask(h.url, body(1))).body.wait, true);
    const b = await ask(h.url, body(2));
    assert.deepEqual([b.status, b.body.ok, b.body.slot], [200, true, 1]);
    assert.ok(h.host.rooms.has(b.body.room));
    assert.deepEqual(h.logged, []);
  } finally {
    await h.host.stop();
  }
});

test('MATCH_FULL_AT: the one process says "full" to a new search, keeps who waits, and takes no room while its timers come late', async () => {
  for (const bad of ['29', '96', '70.5', 'x', '070', '-70']) assert.throws(() => configOf({ MATCH_FULL_AT: bad }), /MATCH_FULL_AT/, bad);
  const c = configOf({ MATCH_FULL_AT: '70' });
  assert.deepEqual([Object.keys(c), c.fullAt], [[...TODAY, 'fullAt'], 70]);
  const h = await startHost({ fullAt: 30 });
  try {
    // (what it measures is the test's: this machine may be as busy as it likes)
    const now = { busy: 5, late: 0, worst: 1, p99: 1, skipped: 0, own: 1 };
    clearInterval(h.host.seconds);
    h.host.meter.second = () => ({ ...now });
    h.host._second();
    for (let i = 0; i < 6; i++) h.host.make(config(`r-${i}`, 2, 100 + 2 * i));     // 24 %
    assert.equal((await ask(h.url, body(1))).body.wait, true, 'room for one more');
    h.host.make(config('r-6', 2, 120));                                               // 28 %
    assert.deepEqual(await ask(h.url, body(2)), { status: 200, body: FULL });
    assert.equal((await ask(h.url, body(1))).body.wait, true, 'who waits goes on');
    assert.equal((await ask(h.url, body(3, { paid: paidOf(paidId(1), 3) }))).body.room, paidId(1), 'a paid room is made');
    h.host.rooms.get(paidId(1)).match.voidMatch(1);                                    // (over: it costs nothing any more)
    h.host.rooms.get('r-6').match.voidMatch(1);
    const b = (await ask(h.url, body(2))).body;
    assert.deepEqual([b.ok, b.slot], [true, 1], 'a match is over: they play');
    // late: no new room, whatever room there is; on time for ten seconds: open again; both said once
    Object.assign(now, { busy: 45, late: 2.4, worst: 51 });
    h.host._second();
    h.host._second();
    for (let i = 0; i < 7; i++) h.host.rooms.get(`r-${i}`).match.voidMatch(1);
    h.host.rooms.get(b.room).match.voidMatch(1);
    assert.deepEqual((await ask(h.url, body(4))).body, FULL);
    assert.equal((await ask(h.url, body(5, { paid: paidOf(paidId(2), 5) }))).body.room, paidId(2));
    assert.ok(h.host.rooms.has(paidId(2)), 'a paid room all the same');
    Object.assign(now, { busy: 5, late: 0, worst: 1 });
    for (let i = 0; i < PLACE.OPEN_S - 1; i++) h.host._second();
    assert.deepEqual((await ask(h.url, body(4))).body, FULL);
    h.host._second();
    assert.equal((await ask(h.url, body(4))).body.wait, true);
    assert.deepEqual(h.logged, [
      'wa-match: 2.4 % of its timers come late (51 ms at worst): no new room',
      'wa-match: full, and a paid room is made all the same',
      'wa-match: on time again: new rooms',
    ]);
  } finally {
    await h.host.stop();
  }
});

test('what a process measures: how late its rooms\' timers come, the ticks they skip, its own timer without rooms', async () => {
  const h = await startHost({ measure: true });
  const spin = (ms) => {
    for (const end = performance.now() + ms; performance.now() < end;);
  };
  const timers = () => h.host.meter.timers.reduce((a, b) => a + b, 0);
  clearInterval(h.host.seconds);                          // (the seconds are the test's)
  try {
    assert.equal(h.host.mm.mm.host.fits, undefined, 'measuring alone makes nobody full');
    await until(() => timers() >= 3, 'its own timer, without a room');
    h.host._second();
    const { rooms, players, sum } = h.host.place;
    assert.deepEqual([rooms, players, sum], [0, 0, 0]);
    // a match in its lobby with both players in: its timers are looked at from now on
    h.host.make(config('r-1'));
    await join(h, 'r-1', 1);
    const room = h.host.rooms.get('r-1');
    const before = room.lateTicks;
    spin(1000 * (LIMITS.CATCH_UP + 10) / 60);            // the loop stands still: longer than a room catches up
    await until(() => room.lateTicks > before, 'the room skipped ticks');
    h.host._second();
    const p = h.host.place;
    assert.ok(p.worst >= 1000 * LIMITS.CATCH_UP / 60 && p.late > 0, `worst ${p.worst} ms, late ${p.late} %`);
    assert.ok(p.busy > 0 && p.busy <= 100, `busy ${p.busy} %`);
    assert.equal(p.skipped, room.lateTicks, 'every tick it skipped, once');
    h.host._second();
    assert.equal(h.host.place.skipped, room.lateTicks);
    assert.deepEqual([p.rooms, p.players, p.sum], [1, 2, 4]);
    // the same match in a new process: what it skipped before is no reason to give this one no new room
    room.saveNow();
    const next = new NodeHost({ ticketKey: TICKET_KEY, serverKey: SERVER_KEY, store: h.store, measure: true });
    clearInterval(next.seconds);
    next.restore();
    next._second();
    for (const id of [...next.timers.keys()]) next._stopTimer(id);
    clearTimeout(next.own);
    assert.deepEqual([next.rooms.get('r-1').lateTicks, next.place.skipped, next.place.rooms], [room.lateTicks, 0, 1]);
    room.match.voidMatch(room.tick);
    h.host._second();
    assert.deepEqual([p.rooms, p.players, p.sum], [0, 0, 0], 'a match that is over costs nothing');
  } finally {
    await h.host.stop();
  }
});
