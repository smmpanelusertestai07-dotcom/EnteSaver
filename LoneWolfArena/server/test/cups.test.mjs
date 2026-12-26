// CUPS (src/cups.js, design/CUPS.txt): the rules of a cup, its life through the calls a phone makes, and its coins.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { CUP, cupOf, drawOf, nextStep, pairsOf, placesOf, readReport, sweepCups, tableOf, treeOf, viewOf } from '../src/cups.js';
import { CUPS_PATH } from '../src/cups.js';
import { byId, cupWorld } from './cup_kit.mjs';
import { MIN, SEC, T0, bought, clock, get, give, makeKeys, players, post, q, q1, setCfg, sweep, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());
const fresh = (t) => {
  clock.set(T0);
  t.after(() => clock.set(T0));
};
const HOUR = 60 * MIN;
const first = (n) => n - 1;     // (a draw that leaves the order as it is)

// ------------------------------------------------------------ the rules

const seeds = (n, o = {}) => Array.from({ length: n }, (_, i) => ({ pid: `p${String(i + 1).padStart(2, '0')}`, name: `P${i + 1}`, st: 'in', seed: i + 1, ready: 0, amt: 0, held: 0, ...o[i + 1] }));
const game = (round, spot, a, b, win, o = {}) => ({ gid: `${round}${spot}${o.again ?? 0}${a}${b}`, round, spot, again: 0, a, b, state: 'done', win, ra: win === 0 ? 5 : 2, rb: win === 1 ? 5 : 2, oa: win === 0 ? 5 : 2, ob: win === 1 ? 5 : 2, ended: 0, ...o });

test('the draw: the first two numbers meet in the final only, nobody has more than one free round', () => {
  assert.deepEqual(drawOf(4), [1, 4, 2, 3]);
  assert.deepEqual(drawOf(8), [1, 8, 4, 5, 2, 7, 3, 6]);
  for (let n = 2; n <= 16; n++) {
    const tree = treeOf(seeds(n), []);
    const all = tree.rounds[0].flatMap((x) => [x.a, x.b]).filter(Boolean);
    assert.equal(new Set(all).size, n, `${n} players stand in the first round`);
    for (const x of tree.rounds[0]) assert.ok(x.a || x.b, 'no empty match');
    assert.equal(tree.rounds.length, Math.ceil(Math.log2(n)));
    assert.equal(tree.third === null, n === 2);
  }
});

test('a knock-out played to its end: 8 players, the places, the losers of one round share one', () => {
  const ps = seeds(8);
  const g = [game(1, 1, 'p01', 'p08', 0), game(1, 2, 'p04', 'p05', 1), game(1, 3, 'p02', 'p07', 0), game(1, 4, 'p03', 'p06', 0)];
  let tree = treeOf(ps, g);
  assert.deepEqual(tree.rounds[1].map((x) => [x.a, x.b]), [['p01', 'p05'], ['p02', 'p03']]);
  g.push(game(2, 1, 'p01', 'p05', 1), game(2, 2, 'p02', 'p03', 0));
  tree = treeOf(ps, g);
  assert.deepEqual([tree.third.a, tree.third.b], ['p01', 'p03']);
  g.push(game(3, 0, 'p01', 'p03', 0), game(3, 1, 'p05', 'p02', 0));
  assert.deepEqual(placesOf(ps, treeOf(ps, g)).map((x) => [x.pid, x.place]), [['p05', 1], ['p02', 2], ['p01', 3], ['p03', 4], ['p08', 5], ['p04', 5], ['p07', 5], ['p06', 5]]);
  // the winner is taken out after the final: everybody moves up
  ps[4].st = 'out';
  assert.deepEqual(placesOf(ps, treeOf(ps, g)).slice(0, 4).map((x) => [x.pid, x.place]), [['p02', 1], ['p01', 2], ['p03', 3], ['p08', 4]]);
});

test('nobody came to a match of the tree: both are lost, the next one goes on without playing', () => {
  const ps = seeds(4);
  const g = [game(1, 1, 'p01', 'p04', -1, { why: 'nobody' }), game(1, 2, 'p02', 'p03', 0)];
  const tree = treeOf(ps, g);
  assert.equal(tree.rounds[1][0].win, 'p02');
  assert.equal(tree.third.win, 'p03');
  assert.deepEqual(placesOf(ps, tree).map((x) => [x.pid, x.place]), [['p02', 1], ['p03', 2], ['p01', 3], ['p04', 3]]);
});

test('the table: points, wins, outs, the direct match of two, else the place is shared', () => {
  const ps = seeds(4);
  const row = (g) => tableOf(ps, g).map((r) => [r.pid, r.pts, r.place]);
  assert.deepEqual(row([]), [['p01', 0, 1], ['p02', 0, 1], ['p03', 0, 1], ['p04', 0, 1]]);
  // p02 beat p01; both have one win with the same outs
  const g = [game(1, 1, 'p01', 'p02', 1), game(2, 1, 'p01', 'p03', 0)];
  assert.deepEqual(row(g), [['p01', 37, 1], ['p02', 35, 2], ['p03', 2, 3], ['p04', 0, 4]]);
  const even = [game(1, 1, 'p01', 'p02', 1, { ra: 0, rb: 5, oa: 0 }), game(2, 1, 'p01', 'p03', 0, { rb: 0, ob: 0 })];
  assert.deepEqual(row(even), [['p02', 35, 1], ['p01', 35, 2], ['p03', 0, 3], ['p04', 0, 3]]);
  // three with the same: shared, whoever beat whom
  const ring = [game(1, 1, 'p01', 'p02', 0), game(2, 1, 'p02', 'p03', 0), game(3, 1, 'p03', 'p01', 0)];
  assert.deepEqual(row(ring).map((r) => r[2]), [1, 1, 1, 4]);
  ps[0].st = 'out';
  assert.deepEqual(tableOf(ps, g).map((r) => [r.pid, r.place]), [['p02', 1], ['p03', 2], ['p04', 3], ['p01', 0]]);
});

test('the pairs of a league: who waits longest first, the nearest in points, never the same two again, four matches each', () => {
  const now = 1e6;
  const wait = (n, o = {}) => seeds(n, Object.fromEntries(Array.from({ length: n }, (_, i) => [i + 1, { ready: now - SEC, ...o[i + 1] }])));
  assert.deepEqual(pairsOf(wait(5), [], now), [['p01', 'p02'], ['p03', 'p04']]);
  assert.deepEqual(pairsOf(wait(3, { 2: { ready: now - CUP.READY_MS } }), [], now), [['p01', 'p03']]);
  const met = [game(1, 1, 'p01', 'p02', 0), game(2, 1, 'p03', 'p04', 0)];
  assert.deepEqual(pairsOf(wait(4), met, now), [['p01', 'p03'], ['p02', 'p04']]);
  assert.deepEqual(pairsOf(wait(2), [game(1, 1, 'p01', 'p02', 0)], now), []);
  assert.deepEqual(pairsOf(wait(2), [game(1, 1, 'p01', 'p02', null, { state: 'void' })], now), [['p01', 'p02']], 'a match that broke does not count');
  const four = [3, 4, 5, 6].map((k, i) => game(i + 1, 1, 'p01', `p0${k}`, 0));
  assert.deepEqual(pairsOf(wait(2), four, now), [], 'four matches were his');
  assert.deepEqual(pairsOf(wait(2), [game(1, 1, 'p01', 'p03', null, { state: 'play' })], now), [], 'he plays already');
});

test('a host\'s report: who won, the rounds, a player who never came, a match that broke, a draw', () => {
  const g = { a: 'x', b: 'y' };
  const row = (o, x = {}, y = {}) => JSON.stringify({ winner: 0, reason: 0, players: [{ account: 'x', kills: 5, damage: 900, joined: true, ...x }, { account: 'y', kills: 2, damage: 400, joined: true, ...y }], ...o });
  assert.deepEqual(readReport(g, row({})), { state: 'done', win: 0, ra: 5, rb: 2, oa: 5, ob: 2, why: 'played' });
  assert.deepEqual(readReport(g, row({ winner: 1, scores: [3, 5] })), { state: 'done', win: 1, ra: 3, rb: 5, oa: 5, ob: 2, why: 'played' });
  assert.deepEqual(readReport(g, row({ reason: 2, winner: 255 }, {}, { joined: false })), { state: 'done', win: 0, ra: 0, rb: 0, oa: 0, ob: 0, why: 'late' });
  assert.equal(readReport(g, row({ reason: 2 }, { joined: false })).win, 1);
  assert.equal(readReport(g, row({ winner: 255 }, { kills: 3 }, { kills: 4 })).win, 1);
  assert.equal(readReport(g, row({ winner: 255 }, { kills: 3 }, { kills: 3 })).win, 0, 'more damage');
  assert.deepEqual(readReport(g, row({ winner: 255 }, { kills: 0, damage: 0 }, { kills: 0, damage: 0 })).why, 'nobody');
  for (const t of [row({ reason: 2 }), row({ reason: 2 }, { joined: false }, { joined: false }), 'no json', '{}', row({}, { account: 'z' })]) {
    assert.deepEqual(readReport(g, t), { state: 'void', why: 'broken' });
  }
});

test('a cup as the owner makes it: what is allowed', () => {
  const now = T0;
  const good = { name: ' NIGHT CUP ', kind: 'league', start: now + HOUR, ends: now + 3 * HOUR, entry: 0, house: 10, least: 4, most: 24 };
  assert.deepEqual(cupOf(good, now), { ...good, name: 'NIGHT CUP', award: '', team: 1 });
  assert.equal(cupOf({ ...good, kind: 'knockout', most: 8, ends: 5 }, now).ends, 0);
  for (const [k, o] of [['name', { name: '' }], ['kind', { kind: 'x' }], ['start', { start: now }], ['start', { start: 'soon' }], ['entry', { entry: 15 }], ['house', { house: 31 }],
    ['most', { most: 65 }], ['most', { kind: 'knockout', most: 12 }], ['least', { least: 25 }], ['least', { least: 1 }], ['ends', { ends: now + HOUR }]]) {
    assert.equal(cupOf({ ...good, ...o }, now).err?.[0], k, JSON.stringify(o));
  }
});

// ------------------------------------------------------------ a free cup, from the list to the last match

test('off by default: no list, no sign-up; the cards once it is on', async (t) => {
  fresh(t);
  const w = cupWorld({ cups: false });
  const [p] = await players(w.env, 1);
  const cid = w.make();
  assert.deepEqual([(await w.list(p)).status, (await w.list(p)).err], [404, 'off']);
  assert.equal((await w.do(p, cid, 'join')).status, 404);
  setCfg(w.env, 'cups', true);
  const [c] = (await w.list(p)).list;
  assert.deepEqual([c.cid, c.kind, c.entry, c.n, c.most, c.phase, c.me], [cid, 'knockout', 0, 0, 8, 'sign', '']);
  assert.equal((await w.page(p, 'f'.repeat(16))).status, 404);
  assert.equal((await get(w.env, p, `${CUPS_PATH}/x`)).status, 404);
  // before the migration: no cups, and nothing else breaks
  for (const name of ['cups', 'cup_players', 'cup_games', 'cup_book']) w.env.DB.db.exec(`DROP TABLE ${name}`);
  assert.deepEqual([(await w.list(p)).err, (await w.page(p, cid)).err, (await w.do(p, cid, 'join')).err, (await w.do(p, cid, 'ready')).err, (await w.do(p, cid, 'stop')).err], ['off', 'off', 'off', 'off', 'off']);
  assert.deepEqual(await sweepCups(w.env, Date.now()), { cups: 0, failed: 0 });
  assert.equal((await post(w.env, p, '/v1/match/ticket', { q: 'q1', proto: 1, numbers: 1, tid: 'a'.repeat(16) })).status, 404, 'a paid room\'s door works on');
  await sweep(w.env);
});

test('a free knock-out: 5 of 6 check in, the tree runs to the winner, no coin moves', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 6);
  const by = byId(ps);
  const cid = w.make({ least: 4 });
  await w.join(cid, ...ps);
  assert.equal((await w.do(ps[0], cid, 'join')).status, 200, 'signed up again: the page');
  assert.equal(w.players(cid).length, 6);
  assert.deepEqual([(await w.do(ps[0], cid, 'check')).err, (await w.do(ps[0], cid, 'check')).at], ['early', T0 + 45 * MIN]);
  const page = await w.page(ps[0], cid);
  assert.equal(page.pay, undefined, 'a free cup has no table of prizes');
  assert.equal(JSON.stringify(page).includes('coins'), false);
  assert.deepEqual([page.me.st, page.me.checked, page.cup.phase, page.players.length], ['in', false, 'sign', 6]);
  clock.set(T0 + 46 * MIN);
  await w.check(cid, ...ps.slice(0, 5));
  assert.equal((await w.do(ps[5], cid, 'leave')).status, 200);
  assert.equal((await w.do(ps[5], cid, 'leave')).status, 200, 'left again: the page');
  clock.set(T0 + 55 * MIN);
  assert.deepEqual(await w.push(cid), ['close']);
  assert.equal((await w.page(ps[0], cid)).cup.phase, 'set');
  clock.set(T0 + 60 * MIN);
  assert.deepEqual(await w.push(cid, { draw: first }), ['start', 'call']);
  assert.equal((await w.do(ps[0], cid, 'leave')).err, 'state', 'nobody leaves a cup that runs');
  assert.equal((await w.do(ps[5], cid, 'join')).err, 'state');
  assert.deepEqual(w.games(cid).map((g) => [g.round, g.spot]), [[1, 2], [2, 2]], '5 players: one match, and two who are through already');
  // every match goes to who signed up first
  for (const g of w.games(cid)) {
    const next = (await w.page(by.get(g.a), cid)).next;
    assert.deepEqual([next.gid, next.vs, next.play], [g.gid, by.get(g.b).name, false]);
  }
  while (await w.playAll(cid, by, (a, b) => (ps.indexOf(a) < ps.indexOf(b) ? 0 : 1))) await w.push(cid);
  const c = w.cup(cid);
  assert.deepEqual([c.state, c.players], ['paid', 5]);
  const end = await w.page(ps[0], cid);
  assert.deepEqual(end.players.map((x) => x.place), [1, 2, 3, 4, 5]);
  assert.ok(end.tree.rounds.at(-1)[0].over && end.tree.third.over && end.next === null);
  assert.ok(ps.every((p) => wallet(w.env, p).coins === 0));
  assert.deepEqual(w.book(cid), {});
  w.sound();
  assert.equal((await w.list(ps[0])).list.length, 1);
  clock.add(49 * HOUR);
  assert.equal((await w.list(ps[0])).list.length, 0, 'two days later it is off the list');
});

test('the door: only the two players, both at once, one room on one host; a report from anybody else counts for nothing', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 3);
  const by = byId(ps);
  const cid = w.make({ least: 2, most: 4, start: T0 + 10 * MIN });
  await w.join(cid, ps[0], ps[1]);
  assert.ok(w.of(cid, ps[0]).checked > 0, 'from the check-in on, who signs up is there');
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  const [g] = w.games(cid);
  const [a, b] = [by.get(g.a), by.get(g.b)];
  assert.deepEqual([(await w.door(ps[2], g.gid)).err], ['player']);
  assert.deepEqual([(await w.door(a, g.gid)).wait, (await w.door(a, g.gid)).retry_ms], [true, 2000]);
  clock.add(CUP.HERE_MS + SEC);
  assert.equal((await w.door(b, g.gid)).wait, true, 'the other one went away again');
  clock.add(SEC);
  const seat = await w.door(a, g.gid);
  assert.match(seat.room, new RegExp(`^t-${g.gid}-[0-9a-f]{16}$`));
  assert.deepEqual([seat.team, (await w.door(b, g.gid)).team], [0, 1]);
  assert.equal((await w.door(b, g.gid)).room, seat.room, 'he comes back to the same room');
  assert.equal(w.made.length, 1);
  assert.equal((await w.page(a, cid)).next.play, true);
  assert.equal((await w.report(g.gid, { win: 1, key: 'x'.repeat(40) })).status, 401);
  assert.equal((await w.report(g.gid, { win: 1, room: `t-${g.gid}-${'0'.repeat(16)}` })).applied, true, 'a room no match is bound to: kept, and it decides nothing');
  assert.equal(w.games(cid)[0].state, 'play');
  assert.equal((await w.report(g.gid, { win: 0, kills: [5, 3] })).applied, true);
  assert.deepEqual([w.games(cid)[0].state, w.games(cid)[0].win, w.cup(cid).state], ['done', 0, 'paid']);
  assert.equal((await w.report(g.gid, { win: 1 })).applied, false);
  assert.equal((await w.door(a, g.gid)).err, 'state');
});

test('three minutes late: lost; nobody came: both lost; both came and no room: played again, then the cup is off', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 4);
  const by = byId(ps);
  const start = async (o) => {
    clock.set(T0);
    const cid = w.make({ least: 2, most: 4, start: T0 + 10 * MIN, ...o });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    return [cid, ...w.games(cid)];
  };
  const [cid, one, two] = await start();
  clock.add(2 * MIN + 55 * SEC);
  assert.equal((await w.door(by.get(one.a), one.gid)).wait, true);
  assert.deepEqual(await w.push(cid), []);
  clock.add(6 * SEC);
  assert.deepEqual(await w.push(cid), ['over', 'finish', 'pay']);
  assert.deepEqual(w.games(cid).map((g) => [g.win, g.why]), [[0, 'late'], [-1, 'nobody']]);
  assert.deepEqual([w.of(cid, by.get(one.a)).place, w.of(cid, by.get(one.b)).place, w.of(cid, by.get(two.a)).place, w.of(cid, by.get(two.b)).place], [1, 2, 3, 3]);
  // the clock stands while the owner has the matches switched off
  const [cid2, g1] = await start();
  setCfg(w.env, 'match_open', false);
  clock.add(4 * MIN);
  assert.equal((await w.door(by.get(g1.a), g1.gid)).err, 'off');
  assert.equal(w.games(cid2).filter((g) => g.state === 'call').length, 2);
  setCfg(w.env, 'match_open', true);
  assert.equal((await w.page(ps[0], cid2)).next.late, Date.now() + CUP.LATE_MS);
  // both were there and the match host did not answer
  const [cid3] = await start();
  for (let i = 0; i <= CUP.AGAIN; i++) {
    for (const g of w.games(cid3).filter((x) => x.state === 'call')) {
      w.env.DB.db.prepare('UPDATE cup_games SET here_a = at + ?, here_b = at + ? WHERE gid = ?').run(CUP.LATE_MS, CUP.LATE_MS, g.gid);
    }
    clock.add(CUP.LATE_MS + CUP.HERE_MS + SEC);
    const did = await w.push(cid3);
    assert.deepEqual(did, i < CUP.AGAIN ? ['over', 'call'] : ['over', 'off']);
  }
  assert.deepEqual([w.cup(cid3).state, w.cup(cid3).why], ['off', 'broken']);
});

test('two who never come into their room, three times: both have lost it, the cup goes on and pays what it holds; the only two of a cup have everything back', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 4);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 30, 0);
  const start = async (...list) => {
    clock.set(T0);
    const cid = w.make({ entry: 10, least: 2, most: 4, start: T0 + 60 * MIN });
    await w.join(cid, ...list);
    clock.set(T0 + 45 * MIN);
    await w.check(cid, ...list);
    clock.set(T0 + 60 * MIN);
    await w.push(cid);
    return cid;
  };
  // (the host's row of a room whose lobby ran out with nobody in it)
  const empty = async (cid, gid) => {
    await w.play(gid, by, { reason: 2, win: -1, joined: [false, false], empty: true, long: 1 });
    await w.push(cid);
  };
  const thrice = async (cid, spot) => {
    const last = () => w.games(cid).filter((g) => g.spot === spot).at(-1);
    for (let i = 0; i <= CUP.AGAIN; i++) {
      assert.deepEqual([last().again, last().state], [i, 'call']);
      await empty(cid, last().gid);
    }
    return last();
  };
  const ended = (cid, one, two) => {
    assert.deepEqual(w.games(cid).filter((g) => g.spot === two.spot).map((g) => [g.again, g.state, g.win, g.why]), [[0, 'void', null, 'empty'], [1, 'void', null, 'empty'], [2, 'done', -1, 'nobody']]);
    assert.deepEqual([one.a, one.b, two.a, two.b].map((pid) => w.of(cid, by.get(pid)).place), [1, 2, 3, 3]);
    assert.deepEqual([w.cup(cid).state, w.book(cid)], ['paid', { in: 40, house: 4, prize: 36 }]);
  };
  const both = async (g) => {
    await w.door(by.get(g.a), g.gid);
    assert.ok((await w.door(by.get(g.b), g.gid)).room);
  };
  const cid = await start(...ps);
  const [one, two] = w.games(cid);
  await both(one);
  const last = await thrice(cid, two.spot);
  assert.deepEqual([last.again, last.state, last.why, w.cup(cid).state], [2, 'void', 'empty', 'run'], 'the other two still play: what their room shows is waited for');
  await w.report(one.gid, { win: 0 });
  await w.push(cid);
  ended(cid, one, two);
  assert.deepEqual((await w.page(by.get(two.a), cid)).games, [{ vs: by.get(two.b).name, won: false, mine: 0, his: 0, why: 'nobody' }]);
  // the same again, the step on its own: two pushes at once do it once
  const next = await start(...ps);
  const [g1, g2] = w.games(next);
  await both(g1);
  await thrice(next, g2.spot);
  w.env.DB.db.prepare("UPDATE cup_games SET state = 'done', win = 0, ra = 5, why = 'played', ended = ? WHERE gid = ?").run(Date.now() + 1, g1.gid);
  assert.deepEqual(await w.push(next), ['give', 'finish', 'pay']);
  ended(next, g1, g2);
  // a cup of two: nothing shows whether our rooms worked, so nobody has lost
  const duel = await start(ps[0], ps[1]);
  await thrice(duel, w.games(duel)[0].spot);
  assert.deepEqual([w.cup(duel).state, w.cup(duel).why, w.book(duel)], ['off', 'broken', { in: 20, back: 20 }]);
  w.sound();
});

test('a host that never reports: the match is played again; a league counts it for nobody', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 2);
  const by = byId(ps);
  const cid = w.make({ least: 2, most: 4, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  const [g] = w.games(cid);
  await w.door(ps[0], g.gid);
  await w.door(ps[1], g.gid);
  clock.add(CUP.PLAY_MS - SEC);
  assert.deepEqual(await w.push(cid), []);
  clock.add(SEC);
  assert.deepEqual(await w.push(cid), ['over', 'call']);
  const again = w.games(cid)[1];
  assert.deepEqual([w.games(cid)[0].state, again.again, again.a, again.b], ['void', 1, g.a, g.b]);
  await w.report(g.gid, { win: 0 });
  assert.equal(w.games(cid)[1].state, 'call', 'the lost match\'s late report changes nothing');
  await w.play(again.gid, by, { win: 1 });
  assert.equal(w.of(cid, by.get(g.b)).place, 1);
});

test('a player who is banned in the middle is out: his match and the next ones go to the others', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 4);
  const by = byId(ps);
  const cid = w.make({ least: 2, most: 4, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  const [one, two] = w.games(cid);
  await w.play(two.gid, by, { win: 0, long: 1 });
  w.env.DB.db.prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES ('r', ?, ?, 'AIM', 1, 0, '', '')").run(one.a, Date.now());
  assert.equal((await w.door(by.get(one.a), one.gid)).err, 'banned');
  assert.deepEqual(await w.push(cid), ['out', 'over', 'call']);
  assert.deepEqual([w.of(cid, by.get(one.a)).st, w.games(cid).find((g) => g.gid === one.gid).why], ['out', 'out']);
  const final = w.games(cid).find((g) => g.round === 2 && g.spot === 1);
  assert.equal([final.a, final.b].includes(one.b), true);
  assert.equal(w.games(cid).some((g) => g.spot === 0), false, 'nobody plays him for place 3');
  // (a blocked account is out too)
  w.env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(two.a);
  assert.deepEqual(await w.push(cid), ['out', 'over', 'finish', 'pay']);
  assert.deepEqual([w.of(cid, by.get(one.b)).place, w.of(cid, by.get(two.b)).place, w.of(cid, by.get(one.a)).place, w.of(cid, by.get(two.a)).place], [1, 2, 0, 0]);
});

// ------------------------------------------------------------ the coins

test('an entry is taken in one batch: coins bought first, then coins won; LEAVE gives each part back to where it came from', async (t) => {
  fresh(t);
  const w = cupWorld();
  const [a, b, c, d] = await players(w.env, 4);
  give(w.env, a, 6, 20);
  give(w.env, b, 0, 9);
  bought(w.env, c, 10);
  const cid = w.make({ entry: 10, most: 8 });
  const was = wallet(w.env, a);
  await w.join(cid, a);
  assert.deepEqual([wallet(w.env, a).coins, wallet(w.env, a).win_coins], [16, 16]);
  assert.deepEqual([w.of(cid, a).amt, w.of(cid, a).win_amt, w.of(cid, a).held], [10, 4, 1]);
  assert.deepEqual([(await w.do(b, cid, 'join')).status, (await w.do(b, cid, 'join')).err], [402, 'coins']);
  assert.equal((await w.do(d, cid, 'join')).err, 'coins');
  assert.equal(w.players(cid).length, 1, 'nothing was written for them');
  await w.join(cid, c);
  w.sound();
  assert.equal((await w.do(a, cid, 'join')).status, 200, 'signed up again: nothing is taken twice');
  assert.deepEqual(w.book(cid), { in: 20 });
  const pay = (await w.page(a, cid)).pay;
  assert.deepEqual([pay.entry, pay.now.players, pay.now.places, pay.full.players, pay.full.places], [10, 2, [18], 8, [47, 25]]);
  assert.equal((await w.do(a, cid, 'leave')).status, 200);
  assert.deepEqual(wallet(w.env, a), was);
  assert.equal((await w.do(a, cid, 'leave')).status, 200);
  assert.deepEqual(wallet(w.env, a), was, 'and not twice');
  assert.deepEqual(w.book(cid), { in: 20, back: 10 });
  w.sound();
  for (let i = 1; i < CUP.TIMES; i++) {
    await w.join(cid, a);
    await w.do(a, cid, 'leave');
  }
  assert.deepEqual([(await w.do(a, cid, 'join')).status, (await w.do(a, cid, 'join')).what], [429, 'cup']);
  w.sound();
});

test('who may not: cups_paid or paid rooms off, a ban, a changed app, coins just restored, 18+; none of it stops a free cup but the ban', async (t) => {
  fresh(t);
  const w = cupWorld({ cups_paid: false });
  const [a, b] = await players(w.env, 2);
  give(w.env, a, 50, 0);
  const paid = w.make({ entry: 10 });
  const free = w.make();
  const no = async (p, cid, body = {}) => (({ status, err }) => [status, err])(await w.do(p, cid, 'join', body));
  assert.deepEqual(await no(a, paid), [403, 'off']);
  setCfg(w.env, 'cups_paid', true);
  setCfg(w.env, 'features', { paid: false });
  assert.deepEqual(await no(a, paid), [403, 'off']);
  setCfg(w.env, 'features', {});
  setCfg(w.env, 'maintenance', 'back at 9');
  assert.deepEqual(await no(a, paid), [503, 'maintenance']);
  assert.deepEqual(await no(a, free), [503, 'maintenance']);
  setCfg(w.env, 'maintenance', '');
  setCfg(w.env, 'adult_only', true);
  assert.deepEqual(await no(a, paid), [403, 'adult']);
  setCfg(w.env, 'adult_only', false);
  setCfg(w.env, 'match_integrity_refuse', true);
  assert.deepEqual(await no(a, paid, { integrity: 'v1 sig=mismatch' }), [403, 'integrity']);
  setCfg(w.env, 'paid_restore_wait_h', 72);
  w.env.DB.db.prepare("INSERT INTO ledger (pid, d, kind, at, bal) VALUES (?, 0, 'recover_in', ?, 50)").run(a.id, Date.now());
  assert.deepEqual(await no(a, paid), [403, 'moved_wait']);
  assert.deepEqual(await no(a, free), [200, undefined], 'a free cup is open to him');
  clock.add(73 * HOUR);
  w.env.DB.db.prepare('UPDATE cups SET start = ?').run(Date.now() + HOUR);
  assert.deepEqual(await no(a, paid), [200, undefined]);
  w.env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', 'op1')").run(b.id, Math.floor(Date.now() / 1000));
  assert.deepEqual(await no(b, free), [403, 'banned']);
  w.sound();
});

test('the waiting list: a place that is given up goes to the first of it; no check-in, no place: the entry comes back', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 7);
  for (const p of ps) give(w.env, p, 10, 0);
  const cid = w.make({ entry: 10, least: 2, most: 4 });
  await w.join(cid, ...ps);
  assert.deepEqual(w.players(cid).map((p) => p.st), ['in', 'in', 'in', 'in', 'wait', 'wait', 'wait']);
  assert.deepEqual([(await w.page(ps[4], cid)).me.st, (await w.page(ps[4], cid)).cup.waiting], ['wait', 3]);
  assert.ok(ps.every((p) => wallet(w.env, p).coins === 0));
  await w.do(ps[1], cid, 'leave');
  assert.equal(w.of(cid, ps[4]).st, 'in');
  clock.set(T0 + 46 * MIN);
  await w.check(cid, ps[0], ps[2], ps[5], ps[6]);
  clock.set(T0 + 56 * MIN);
  assert.equal((await w.do(ps[3], cid, 'check')).err, 'state', 'too late');
  assert.deepEqual(w.players(cid).map((p) => [p.st, p.why]), [['in', ''], ['left', 'self'], ['in', ''], ['left', 'late'], ['left', 'late'], ['in', ''], ['in', '']]);
  assert.deepEqual(ps.map((p) => wallet(w.env, p).coins), [0, 10, 0, 10, 10, 0, 0]);
  w.sound();
  // the last minutes: a free place is still there for who comes
  await w.do(ps[6], cid, 'leave');
  assert.equal((await w.do(ps[3], cid, 'join')).me.checked, true);
  assert.equal((await w.do(ps[4], cid, 'join')).err, 'full');
  w.sound();
});

test('on the waiting list with a check-in and still no place, or banned before the start: the entry comes back', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 6);
  for (const p of ps) give(w.env, p, 4, 6);
  const cid = w.make({ entry: 10, least: 2, most: 4 });
  await w.join(cid, ...ps);
  clock.set(T0 + 50 * MIN);
  await w.check(cid, ...ps);
  clock.set(T0 + 55 * MIN);
  assert.deepEqual(await w.push(cid), ['close']);
  assert.deepEqual(w.players(cid).slice(4).map((p) => [p.st, p.why, p.held]), [['left', 'full', 0], ['left', 'full', 0]]);
  w.env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', 'op2')").run(ps[1].id, Date.now());
  assert.deepEqual(await w.push(cid), ['out']);
  assert.deepEqual([w.of(cid, ps[1]).st, w.of(cid, ps[1]).why, w.of(cid, ps[1]).held], ['out', 'ban', 0]);
  assert.deepEqual(ps.map((p) => [wallet(w.env, p).coins, wallet(w.env, p).win_coins]), [[0, 0], [10, 6], [0, 0], [0, 0], [10, 6], [10, 6]]);
  assert.equal((await w.do(ps[1], cid, 'join')).err, 'banned');
  w.sound();
});

test('the place of a player who is banned before the start goes to who waits first, not to who signs up later', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 8);
  for (const p of ps) give(w.env, p, 10, 0);
  const cid = w.make({ entry: 10, least: 2, most: 4 });
  await w.join(cid, ...ps.slice(0, 7));
  assert.deepEqual(w.players(cid).map((p) => p.st), ['in', 'in', 'in', 'in', 'wait', 'wait', 'wait']);
  const ban = w.env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', ?)");
  for (const i of [1, 2]) ban.run(ps[i].id, Date.now(), `op-${i}`);
  assert.deepEqual(await w.push(cid), ['out']);
  assert.deepEqual(ps.slice(0, 7).map((p) => w.of(cid, p).st), ['in', 'out', 'out', 'in', 'in', 'in', 'wait'], 'two places, the first two who waited');
  await w.join(cid, ps[7]);
  assert.equal(w.of(cid, ps[7]).st, 'wait', 'behind the one who waits still');
  assert.deepEqual([1, 2].map((i) => wallet(w.env, ps[i]).coins), [10, 10]);
  w.sound();
});

test('too few at the start: everybody gets everything back, once, whatever pushes it and however often', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 3);
  give(w.env, ps[0], 4, 30);
  give(w.env, ps[1], 50, 0);
  give(w.env, ps[2], 0, 20);
  const was = ps.map((p) => wallet(w.env, p));
  const cid = w.make({ entry: 20, least: 4, most: 8, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  w.sound();
  clock.set(T0 + 10 * MIN);
  await w.tick(cid);
  assert.equal(w.cup(cid).state, 'off');
  assert.deepEqual(ps.map((p) => wallet(w.env, p)), was);
  assert.deepEqual([w.cup(cid).why, w.book(cid)], ['few', { in: 60, back: 60 }]);
  for (let i = 0; i < 3; i++) await Promise.all([w.tick(cid), w.page(ps[0], cid), sweep(w.env)]);
  assert.deepEqual(ps.map((p) => wallet(w.env, p)), was);
  w.sound();
});

test('a step that is cut off in the middle did not happen: the next push does all of it, once', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 3);
  for (const p of ps) give(w.env, p, 3, 30);
  const was = ps.map((p) => wallet(w.env, p));
  const cid = w.make({ entry: 10, least: 4, most: 8, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  clock.set(T0 + 10 * MIN);
  await w.tick(cid);
  assert.equal(w.cup(cid).state, 'off');
  assert.deepEqual(ps.map((p) => wallet(w.env, p)), was);
  // the same with the pay-out: every place of the batch at which it can break
  clock.set(T0);
  const cid2 = w.make({ entry: 10, least: 2, most: 4, start: T0 + 10 * MIN });
  await w.join(cid2, ps[0], ps[1]);
  clock.set(T0 + 10 * MIN);
  await w.push(cid2);
  const [g] = w.games(cid2);
  const real = w.env.DB.batch;
  let left = 0;
  w.env.DB.batch = function cut(list) {
    // (a step begins with its change of the cup; what only reads the cup is as long)
    if (left > 0 && list.length > 4 && /^UPDATE cups /.test(String(list[0].sql)) && /cup_players|cup_book/.test(String(list[1].sql))) {
      left--;
      return real.call(this, [...list, this.prepare('INSERT INTO no_such_table VALUES (1)')]);
    }
    return real.call(this, list);
  };
  await w.door(ps[0], g.gid);
  await w.door(ps[1], g.gid);
  left = 1;
  const before = ps.map((p) => wallet(w.env, p));
  await w.report(g.gid, { win: 0 });
  assert.equal(await w.owner(cid2, 'pay', w.cup(cid2).rev), true);
  await assert.rejects(w.tick(cid2));
  assert.equal(left, 0, 'one batch broke');
  assert.deepEqual(ps.map((p) => wallet(w.env, p)), before);
  w.sound();
  await sweep(w.env);
  assert.equal(w.cup(cid2).state, 'paid');
  assert.deepEqual(w.book(cid2), { in: 20, house: 2, prize: 18 });
  w.sound();
  w.env.DB.batch = real;
});

test('a prize the owner holds: nobody of the cup is paid before he decides; taken out, the others move up', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 8);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 10, 0);
  const cid = w.make({ entry: 10, least: 4, most: 8, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  w.env.DB.db.prepare('UPDATE cup_players SET hold = 1 WHERE cid = ? AND pid = (SELECT a FROM cup_games WHERE cid = ? AND round = 1 AND spot = 1)').run(cid, cid);
  while (await w.playAll(cid, by, () => 0)) await w.push(cid);
  assert.equal(w.cup(cid).state, 'done');
  const winner = w.players(cid).find((p) => p.place === 1);
  assert.equal(winner.hold, 1);
  assert.deepEqual([winner.prize, (await w.page(by.get(winner.pid), cid)).me.held, wallet(w.env, by.get(winner.pid)).coins], [47, true, 0]);
  w.sound();
  w.env.DB.db.prepare('UPDATE cup_players SET hold = 0 WHERE cid = ?').run(cid);
  assert.deepEqual(await w.push(cid), ['pay']);
  assert.deepEqual([wallet(w.env, by.get(winner.pid)).coins, wallet(w.env, by.get(winner.pid)).win_coins], [47, 47]);
  assert.deepEqual(w.book(cid), { in: 80, house: 8, prize: 72 });
  w.sound();
});

test('while the prizes wait: the winner is taken out and the others move up; a ban does the same; called off, everything comes back', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 8);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 24, 6);
  const run = async () => {
    clock.set(T0);
    const cid = w.make({ entry: 10, least: 4, most: 8, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    assert.equal(await w.owner(cid, 'hold', ps[0].id, true), true);
    assert.equal(await w.owner(cid, 'hold', ps[0].id, true), false, 'held already');
    while (await w.playAll(cid, by, (a, b) => (ps.indexOf(a) < ps.indexOf(b) ? 0 : 1))) await w.push(cid);
    assert.deepEqual([w.cup(cid).state, w.of(cid, ps[0]).place, w.book(cid)], ['done', 1, { in: 80 }]);
    return cid;
  };
  const one = await run();
  const second = w.players(one).find((p) => p.place === 2).pid;
  assert.equal(await w.owner(one, 'out', ps[0].id), true);
  assert.deepEqual(await w.push(one), ['finish', 'pay']);
  assert.deepEqual([w.of(one, ps[0]).place, w.of(one, ps[0]).prize, w.of(one, by.get(second)).place, w.of(one, by.get(second)).prize], [0, 0, 1, 47]);
  assert.deepEqual(w.book(one), { in: 80, house: 8, prize: 72 });
  assert.equal(await w.owner(one, 'off'), false, 'a cup that is paid is over');
  w.sound();
  const two = await run();
  const held = w.of(two, ps[0]);
  w.env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', 'op3')").run(ps[0].id, Date.now());
  assert.deepEqual(await w.push(two), ['out', 'finish', 'pay']);
  assert.deepEqual([held.prize, w.of(two, ps[0]).prize], [47, 0]);
  w.env.DB.db.exec('DELETE FROM player_bans');
  w.sound();
  const now = ps.map((p) => wallet(w.env, p));
  const three = await run();
  assert.equal(await w.owner(three, 'off'), true);
  assert.deepEqual([w.cup(three).state, w.cup(three).why, w.book(three)], ['off', 'admin', { in: 80, back: 80 }]);
  assert.ok(w.players(three).every((p) => p.place === 0 && p.prize === 0));
  assert.deepEqual(ps.map((p) => wallet(w.env, p)), now);
  assert.deepEqual(await w.push(three), []);
  w.sound();
});

test('the owner before the start: a player out has his entry back and the first of the waiting list his place; called off, all have', async (t) => {
  fresh(t);
  const w = cupWorld();
  const [other, ...ps] = await players(w.env, 6);
  for (const p of ps) give(w.env, p, 7, 5);
  const cid = w.make({ entry: 10, least: 2, most: 4 });
  await w.join(cid, ...ps);
  assert.equal(await w.owner(cid, 'out', ps[1].id), true);
  assert.deepEqual([w.of(cid, ps[1]).st, w.of(cid, ps[1]).why, w.of(cid, ps[1]).held, w.of(cid, ps[4]).st], ['out', 'admin', 0, 'in']);
  assert.deepEqual(wallet(w.env, ps[1]), { coins: 12, win_coins: 5, deposit: 7 });
  assert.deepEqual([(await w.do(ps[1], cid, 'join')).status, (await w.do(ps[1], cid, 'join')).err], [403, 'kicked']);
  assert.equal(await w.owner(cid, 'out', ps[1].id), false);
  w.sound();
  assert.equal(await w.owner(cid, 'off'), true);
  assert.ok(ps.every((p) => wallet(w.env, p).coins === 12 && wallet(w.env, p).win_coins === 5));
  assert.deepEqual(w.book(cid), { in: 50, back: 50 });
  give(w.env, other, 10, 0);
  assert.equal((await w.do(other, cid, 'join')).err, 'state');
  assert.equal((await w.page(ps[0], cid)).cup.phase, 'off');
  w.sound();
});

test('RESTORE COINS in the middle of a cup: the entry comes back, and a prize goes, to where the player\'s coins are now', async (t) => {
  fresh(t);
  const w = cupWorld();
  const [a, b, c, a2, a3] = await players(w.env, 5);
  for (const p of [a, b, c, a2]) give(w.env, p, 6, 14);
  const move = async (from, to) => {
    const code = (await post(w.env, from, '/v1/recovery/new', {})).body.recovery;
    assert.equal((await post(w.env, to, '/v1/recover', { code })).status, 200);
  };
  const open = (o) => w.make({ entry: 10, least: 2, most: 4, start: Date.now() + 10 * MIN, ...o });
  // (the same player with both his accounts: each entry comes back. Before the check-in, that is: cup_moves.test.mjs)
  const cid = open({ start: Date.now() + 60 * MIN });
  await w.join(cid, a, b, a2);
  await move(a, a2);
  assert.deepEqual(wallet(w.env, a2), { coins: 20, win_coins: 20, deposit: 0 });
  await move(a2, a3);
  w.sound();
  assert.equal(await w.owner(cid, 'off'), true);
  assert.deepEqual([a, a2, a3, b].map((p) => wallet(w.env, p).coins), [0, 0, 40, 20]);
  assert.equal(wallet(w.env, a3).win_coins, 28);
  assert.deepEqual(q(w.env, "SELECT d, w, bal FROM ledger WHERE pid = ? AND kind = 'refund' ORDER BY n", a3.id).map((x) => [x.d, x.w, x.bal]), [[10, 4, 30], [10, 4, 40]]);
  w.sound();
  // the winner restores his coins on another phone before the prizes are paid
  const two = open();
  await w.join(two, b, c);
  clock.set(w.cup(two).start);
  await w.push(two);
  const [g] = w.games(two);
  await w.door(b, g.gid);
  await w.door(c, g.gid);
  const [d] = await players(w.env, 1);
  await w.report(g.gid, { win: g.a === b.id ? 0 : 1 });
  assert.equal(w.cup(two).state, 'done');
  await move(b, d);
  await w.pay(two);
  assert.equal(w.cup(two).state, 'paid');
  assert.deepEqual([wallet(w.env, b).coins, wallet(w.env, d)], [0, { coins: 28, win_coins: 28, deposit: 0 }]);
  assert.deepEqual(q(w.env, "SELECT pid, d, bal FROM ledger WHERE kind = 'prize'").map((x) => [x.pid, x.d, x.bal]), [[d.id, 18, 28]]);
  w.sound();
  // the account it was moved to is gone: it stays with the account that paid
  const three = open();
  await w.join(three, c);
  w.env.DB.db.prepare("UPDATE accounts SET closed = 1, moved_to = 'gone' WHERE id = ?").run(c.id);
  const had = wallet(w.env, c).coins;
  assert.equal(await w.owner(three, 'off'), true);
  assert.equal(wallet(w.env, c).coins, had + 10);
});

test('a league with an entry: 12 players, four matches each at most, never the same two, 71 and 37 to the best', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 12);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 10, 0);
  const cid = w.make({ kind: 'league', entry: 10, least: 8, most: 24, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  clock.set(T0 + 10 * MIN);
  await w.push(cid, { draw: first });
  assert.equal(w.games(cid).length, 0, 'nobody waits yet');
  const rank = (p) => ps.indexOf(p);
  for (let r = 0; r < 12; r++) {
    for (const p of ps) await w.do(p, cid, 'ready');
    if (!(await w.playAll(cid, by, (a, b) => (rank(a) < rank(b) ? 0 : 1)))) break;
  }
  const games = w.games(cid);
  assert.equal(new Set(games.map((g) => [g.a, g.b].sort().join())).size, games.length, 'never the same two');
  for (const p of ps) assert.ok(games.filter((g) => g.a === p.id || g.b === p.id).length <= CUP.GAMES);
  if (w.cup(cid).state === 'run') {
    clock.set(w.cup(cid).ends);
    await w.push(cid);
  }
  if (w.cup(cid).state === 'done') await w.pay(cid);
  assert.equal(w.cup(cid).state, 'paid');
  const page = await w.page(ps[0], cid);
  assert.deepEqual([page.players[0].name, page.players[0].place, page.players[0].prize, page.me.place, page.left], [ps[0].name, 1, page.me.prize, 1, 0]);
  assert.equal(w.book(cid).in, 120);
  assert.deepEqual([w.book(cid).house, w.book(cid).prize], [12, 108]);
  assert.deepEqual([page.pay.now.places, page.pay.now.players], [[71, 37], 12]);
  w.sound();
});

test('a league: who said STOP gets no match; the matches left are never more than the players he has not met', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 3);
  const by = byId(ps);
  const cid = w.make({ kind: 'league', least: 2, most: 8, start: T0 + 10 * MIN });
  await w.join(cid, ...ps);
  assert.equal((await w.page(ps[0], cid)).left, CUP.GAMES, 'before the start others can still come');
  clock.set(T0 + 10 * MIN);
  await w.push(cid);
  const left = async () => Promise.all(ps.map(async (p) => (await w.page(p, cid)).left));
  assert.deepEqual(await left(), [2, 2, 2]);
  await w.do(ps[0], cid, 'ready');
  const r = await w.do(ps[0], cid, 'stop');
  assert.deepEqual([r.status, r.next, w.of(cid, ps[0]).ready], [200, null, 0]);
  await w.do(ps[1], cid, 'ready');
  assert.equal(w.games(cid).length, 0, 'he waits no more');
  await w.do(ps[2], cid, 'ready');
  assert.equal(w.games(cid).length, 1, 'the two who wait play');
  assert.equal((await w.do(ps[1], cid, 'stop')).next.gid, w.games(cid)[0].gid, 'a match that was called stands');
  assert.deepEqual(await left(), [2, 1, 1]);
  await w.playAll(cid, by, () => 0);
  for (const other of [1, 2]) {
    for (const p of [ps[0], ps[other]]) await w.do(p, cid, 'ready');
    await w.playAll(cid, by, () => 0);
  }
  assert.equal(w.games(cid).length, 3);
  const page = await w.page(ps[0], cid);
  assert.deepEqual([page.games.length, page.left], [2, 0], 'everybody met: none is left, though four would count');
  w.sound();
});

test('a league nobody played, and one whose matches mostly broke: off, everything back', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 4);
  for (const p of ps) give(w.env, p, 20, 0);
  const run = async () => {
    clock.set(T0);
    const cid = w.make({ kind: 'league', entry: 10, least: 2, most: 8, start: T0 + 10 * MIN });
    await w.join(cid, ...ps);
    clock.set(T0 + 10 * MIN);
    await w.push(cid);
    return cid;
  };
  const cid = await run();
  clock.set(w.cup(cid).ends);
  assert.deepEqual(await w.push(cid), ['off']);
  assert.equal(w.cup(cid).why, 'nobody');
  const cid2 = await run();
  for (let i = 0; i < 2; i++) {
    for (const p of ps) await w.do(p, cid2, 'ready');
    const open = w.games(cid2).filter((g) => g.state === 'call');
    for (const g of open) for (const pid of [g.a, g.b]) await w.door(byId(ps).get(pid), g.gid);
    for (const g of open) await w.report(g.gid, i === 0 && g === open[0] ? { win: 0 } : { reason: 2 });
  }
  assert.ok(w.games(cid2).filter((g) => g.state === 'void').length > 1);
  clock.set(w.cup(cid2).ends);
  await w.push(cid2);
  assert.deepEqual([w.cup(cid2).state, w.cup(cid2).why], ['off', 'broken']);
  assert.ok(ps.every((p) => wallet(w.env, p).coins === 20));
  w.sound();
});

test('a cup that does not hold what it took is called off, everything back', () => {
  const ps = seeds(2, { 1: { amt: 10, held: 1 }, 2: { amt: 10, held: 0 } });
  const s = { c: { state: 'run', kind: 'knockout', entry: 10, start: 0 }, players: ps, games: [], reports: new Map() };
  assert.deepEqual(nextStep(s, 1), { do: 'off', why: 'broken' });
  assert.deepEqual(nextStep({ ...s, players: ps.map((p) => ({ ...p, st: 'out' })) }, 1), { do: 'off', why: 'nobody' });
  assert.equal(viewOf({ ...s, c: { ...s.c, entry: 0, most: 4, least: 2 } }, 'p01', 1).me.st, 'in');
});

test('the cron pushes every cup that is due and lets the others be', async (t) => {
  fresh(t);
  const w = cupWorld();
  const ps = await players(w.env, 2);
  const now = w.make({ start: T0 + 10 * MIN });
  const later = w.make({ start: T0 + 90 * MIN });
  await w.join(now, ...ps);
  clock.set(T0 + 10 * MIN);
  assert.deepEqual(await sweepCups(w.env, Date.now()), { cups: 1, failed: 0 });
  assert.deepEqual([w.cup(now).state, w.cup(later).state, q1(w.env, 'SELECT COUNT(*) AS n FROM cup_games').n, q(w.env, 'SELECT * FROM cup_book').length], ['run', 'open', 1, 0]);
});

test('a player who is still in a match of another cup is waited for: his three minutes for the next one begin after it', async (t) => {
  fresh(t);
  const w = cupWorld();
  const [a, b, c] = await players(w.env, 3);
  const one = w.make({ start: T0 + 28 * MIN });
  const two = w.make({ start: T0 + 30 * MIN });
  await w.join(one, a, b);
  await w.join(two, a, c);
  clock.set(T0 + 16 * MIN);
  await w.check(one, a, b);
  await w.check(two, a, c);
  clock.set(T0 + 28 * MIN);
  await w.tick(one);
  const [long] = w.games(one);
  await w.door(a, long.gid);
  clock.add(2 * SEC);
  assert.equal((await w.door(b, long.gid)).status, 200);
  clock.set(T0 + 30 * MIN);
  await w.tick(two);
  const [next] = w.games(two);
  assert.equal(next.state, 'call');
  for (let i = 1; i <= 6; i++) {
    clock.set(T0 + (30 + i) * MIN);
    assert.equal((await w.door(c, next.gid)).wait, true);
    await w.tick(two);
    assert.deepEqual([w.games(two).length, w.games(two)[0].state], [1, 'call'], `${i} minutes after the call he still plays the other one`);
  }
  assert.equal((await w.report(long.gid, { win: 0 })).applied, true);
  clock.add(2 * MIN);
  await w.door(c, next.gid);
  await w.tick(two);
  assert.equal(w.games(two)[0].state, 'call', 'two minutes after his other match');
  clock.add(58 * SEC);
  await w.door(c, next.gid);
  clock.add(4 * SEC);
  await w.tick(two);
  const g = w.games(two)[0];
  assert.deepEqual([g.state, g.why, g.win], ['done', 'late', g.a === c.id ? 0 : 1], 'free again and not there after three minutes: as always');
});

test('the list has 24 cups: those to come first, then the ones that are over, the newest of them first', async (t) => {
  fresh(t);
  const w = cupWorld();
  const [p] = await players(w.env, 1);
  const over = [];
  for (let i = 0; i < 25; i++) {
    const cid = w.make({ start: T0 - (300 - 10 * i) * MIN });
    w.env.DB.db.prepare("UPDATE cups SET state = 'paid', ended = start + 480000 WHERE cid = ?").run(cid);
    over.push(cid);
  }
  const late = w.make({ start: T0 + 90 * MIN });
  const soon = w.make({ start: T0 + 30 * MIN });
  const { list } = await w.list(p);
  assert.deepEqual(list.map((c) => c.cid), [soon, late, ...over.reverse().slice(0, 22)]);
});
