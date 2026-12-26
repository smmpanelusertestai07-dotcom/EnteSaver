// CUPS OF TEAMS, 4 against 4 (src/cups.js TEAMS, design/CUPS.txt): a team is made with a code, has a place with its four, comes to
// the door together, and stands in the tree, the table and the places as one player does in a cup 1 against 1.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { CUP, TEAMS, cupOf, nextStep, readReport, unitsOf } from '../src/cups.js';
import { MODE } from '../match/src/core/codec.js';
import { byId, cupWorld } from './cup_kit.mjs';
import { MIN, SEC, T0, clock, give, makeKeys, players, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());
const START = T0 + 60 * MIN;
/** A cup of teams and `n` players with 50 coins each. */
async function world(t, n, o = {}) {
  clock.set(T0);
  t.after(() => clock.set(T0));
  const w = cupWorld();
  const all = await players(w.env, n);
  for (const p of all) give(w.env, p, 50);
  const cid = w.make({ team: 4, entry: 20, least: 2, most: 4, start: START, ...o });
  return { w, all, cid, by: byId(all), team: (i) => all.slice(4 * i, 4 * i + 4), coins: (list) => list.map((p) => wallet(w.env, p).coins) };
}
const both = (call) => Promise.all([call(), call()]);
const st = (w, cid, list) => list.map((p) => { const r = w.of(cid, p); return r.why ? `${r.st} ${r.why}` : r.st; });

test('one makes a team and has its code, three friends come with it, each with his own entry; it has a place once it has its four', async (t) => {
  const { w, all, cid, team, coins } = await world(t, 10);
  const [a, b, c, d, e, f] = all;
  const made = await w.do(a, cid, 'join');
  const code = made.me.team.code;
  assert.match(code, /^[0-9]{6}$/);
  assert.deepEqual([made.cup.team, made.cup.n, made.cup.waiting, made.me.st, made.players.map((x) => [x.id, x.n])], [4, 0, 1, 'wait', [[a.id, 1]]]);
  const no = code === '123456' ? '654321' : '123456';
  assert.deepEqual([await w.do(b, cid, 'join', { team: no }), await w.do(b, cid, 'join', { team: 'x' })].map((r) => [r.status, r.err]), [[404, 'code'], [400, 'bad']]);
  assert.equal(coins([b])[0], 50, 'no entry for a place he does not have');
  for (const p of [b, c, d]) {
    clock.add(10);
    assert.ok((await both(() => w.do(p, cid, 'join', { team: code }))).some((r) => r.status === 200));
  }
  const page = await w.page(d, cid);
  assert.deepEqual([page.cup.n, page.cup.waiting, page.me.st], [1, 0, 'in']);
  assert.deepEqual(page.me.team, { code, players: [a, b, c, d].map((p) => ({ name: p.name, checked: false, me: p === d })) });
  assert.deepEqual(page.players, [{ id: d.id, name: a.name, st: 'in', place: 0, n: 4 }], 'a team goes by the name of its first player, mine by my id');
  assert.deepEqual(coins(team(0)), [30, 30, 30, 30], 'one entry each, also for a call that came twice');
  assert.deepEqual([(await w.do(e, cid, 'join', { team: code })).err, coins([e])[0]], ['team', 50], 'it has its four');
  // the next one makes a team of his own, and is in no other one then
  const second = await w.do(e, cid, 'join');
  assert.equal((await w.do(e, cid, 'join', { team: code })).err, 'other');
  assert.equal((await w.do(f, cid, 'join', { team: second.me.team.code })).status, 200);
  assert.ok(!JSON.stringify([await w.page(e, cid), await w.list(e)]).includes(code), 'the code is for its own four');
  assert.deepEqual((await w.list(a)).list.map((x) => [x.team, x.n, x.waiting, x.me]), [[4, 1, 1, 'in']]);
  w.sound();
});

test('who leaves his team while the sign-up is open has his entry back; the others wait for a new one, and the team that waited longest has their place', async (t) => {
  const { w, all, cid, team, coins } = await world(t, 14, { kind: 'league', most: 2 });
  const code = [];
  for (const i of [0, 1, 2]) code.push(await w.team(cid, team(i)));
  assert.deepEqual([0, 1, 2].map((i) => st(w, cid, team(i))[3]), ['in', 'in', 'wait']);
  await both(() => w.do(team(0)[1], cid, 'leave'));
  assert.deepEqual(coins(team(0)), [30, 50, 30, 30]);
  assert.deepEqual(st(w, cid, team(0)), ['wait', 'left self', 'wait', 'wait']);
  assert.deepEqual(st(w, cid, team(2)), ['in', 'in', 'in', 'in']);
  w.sound();
  // a new fourth: complete again, but the last in the line now; the place of the next team that breaks is theirs
  assert.equal((await w.do(all[12], cid, 'join', { team: code[0] })).me.st, 'wait');
  await w.do(team(1)[0], cid, 'leave');
  assert.deepEqual([st(w, cid, [team(0)[0], all[12], team(1)[2]]), (await w.page(team(1)[2], cid)).me.team.players.map((p) => p.name)],
    [['in', 'in', 'wait'], team(1).slice(1).map((p) => p.name)]);
  // the last one of a team goes: the team is no more, and its code neither
  for (const p of team(1).slice(1)) await w.do(p, cid, 'leave');
  assert.equal((await w.do(all[13], cid, 'join', { team: code[1] })).err, 'code');
  assert.deepEqual(coins(team(1)), [50, 50, 50, 50]);
  w.sound();
});

test('when the check-in closes only a team whose four checked in keeps its place; everybody else has his entry back, once', async (t) => {
  const { w, all, cid, team, coins } = await world(t, 15, { kind: 'league', most: 2 });
  for (const i of [0, 1, 2]) await w.team(cid, team(i));
  const two = await w.do(all[12], cid, 'join');
  await w.do(all[13], cid, 'join', { team: two.me.team.code });
  clock.set(START - CUP.CHECK_MS);
  await w.check(cid, ...team(0), ...team(1).slice(0, 3), ...team(2), all[12], all[13]);
  clock.set(START - CUP.CLOSE_MS);
  assert.deepEqual(await w.push(cid), ['close']);
  assert.deepEqual(st(w, cid, team(1)), ['left team', 'left team', 'left team', 'left late']);
  assert.deepEqual(st(w, cid, [all[12], all[13]]), ['left team', 'left team']);
  assert.deepEqual([...st(w, cid, team(0)), ...st(w, cid, team(2))], Array(8).fill('in'), 'the team that waited has the free place');
  assert.deepEqual(coins([...team(1), all[12], all[13]]), Array(6).fill(50));
  w.sound();
  // from now on nobody can come: who leaves takes his team with him
  assert.equal((await w.do(all[14], cid, 'join')).err, 'state');
  await both(() => w.do(team(0)[2], cid, 'leave'));
  assert.deepEqual(st(w, cid, team(0)), ['left team', 'left team', 'left self', 'left team']);
  assert.deepEqual(coins(team(0)), [50, 50, 50, 50]);
  assert.equal((await w.page(team(0)[0], cid)).me.team, undefined);
  clock.set(START);
  assert.deepEqual([await w.push(cid), w.cup(cid).why], [['off'], 'few']);
  assert.deepEqual(coins(all), Array(15).fill(50));
  w.sound();
});

/** `n` teams that have checked in, and the cup under way. */
async function begun(t, n, o = {}) {
  const x = await world(t, 4 * n, { least: 2, ...o });
  for (let i = 0; i < n; i++) await x.w.team(x.cid, x.team(i));
  clock.set(START - CUP.CHECK_MS);
  await x.w.check(x.cid, ...x.all);
  clock.set(START - CUP.CLOSE_MS);
  await x.w.push(x.cid);
  clock.set(START);
  assert.deepEqual(await x.w.push(x.cid, { draw: (k) => k - 1 }), o.kind === 'league' ? ['start'] : ['start', 'call']);
  return x;
}

test('a match of teams begins once all eight are at the door: a room with eight seats, and its report is read side by side', async (t) => {
  const { w, all, cid, team } = await begun(t, 2);
  const [g] = w.games(cid);
  assert.equal(w.cup(cid).players, 2, 'two teams play for it');
  assert.deepEqual((await w.list(all[5])).list.map((c) => [c.next.gid, c.next.vs, c.next.play, c.still]), [[g.gid, team(0)[0].name, false, true]]);
  for (let i = 0; i < 7; i++) {
    assert.equal((await w.door(all[i], g.gid)).wait, true);
    clock.add(SEC);
  }
  const { wait, n, of } = await w.door(all[0], g.gid);
  assert.deepEqual([wait, n, of], [true, 7, 8]);
  const seats = [await w.door(all[7], g.gid)];
  for (const p of all.slice(0, 7)) seats.push(await w.door(p, g.gid));
  assert.deepEqual([new Set(seats.map((s) => s.room)).size, new Set(seats.map((s) => s.slot)).size, seats[0].mode], [1, 8, MODE.SQUAD]);
  assert.deepEqual([...seats.slice(1).map((s) => s.team), seats[0].team], [0, 0, 0, 0, 1, 1, 1, 1]);
  assert.equal(w.made.length, 1);
  assert.deepEqual([w.made[0].maxPlayers, w.made[0].rules.short], [8, true]);
  assert.deepEqual((await w.page(all[0], cid)).next.play, true);
  clock.add(6 * MIN);
  await w.report(g.gid, { win: 1, scores: [3, 5], kills: [9, 14] });
  const page = await w.page(all[6], cid);
  assert.deepEqual([page.games, page.me.place, page.me.prize], [[{ vs: team(0)[0].name, won: true, mine: 5, his: 3, why: 'played' }], 1, 36]);
  assert.deepEqual(page.tree.rounds[0][0], { round: 1, spot: 1, a: team(0)[0].name, b: team(1)[0].name, win: 1, over: true, ra: 3, rb: 5, me: 1 });
  w.sound();
});

test('three minutes after the call they play with who is there; who comes later has no seat, and a side with nobody there has lost', async (t) => {
  const { w, all, cid, team } = await begun(t, 4);
  const [one, two] = w.games(cid);
  const at = (g) => w.sides(g).map((pids) => pids.map((pid) => all.find((p) => p.id === pid)));
  const [[a, b], [c, d]] = [at(one), at(two)];
  clock.set(START + CUP.LATE_MS - 5 * SEC);
  for (const p of [...a.slice(0, 3), b[0]]) assert.equal((await w.door(p, one.gid)).wait, true);
  for (const p of c) assert.equal((await w.door(p, two.gid)).wait, true);
  clock.set(START + CUP.LATE_MS);
  const seat = await w.door(b[0], one.gid);
  assert.deepEqual([seat.mode, w.made[0].players.map((p) => p.team).sort()], [MODE.SQUAD, [0, 0, 0, 1]]);
  assert.equal((await w.door(a[1], one.gid)).room, seat.room);
  assert.deepEqual([(await w.door(b[1], one.gid)).err, (await w.page(b[1], cid)).next.without, (await w.page(b[0], cid)).next.without], ['late', true, undefined]);
  await w.push(cid);
  assert.deepEqual(w.games(cid).filter((g) => g.gid === two.gid).map((g) => [g.state, g.win, g.why]), [['done', 0, 'late']]);
  assert.equal(d.length, 4);
  assert.equal(w.games(cid).find((g) => g.gid === one.gid).state, 'play');
  w.sound();
  assert.ok(team(0));
});

test('one of a team is taken out: before the start his friends wait for a new one, in a cup under way the whole team is out', async (t) => {
  const { w, all, cid, team, coins } = await world(t, 13);
  const code = await w.team(cid, team(0));
  await w.team(cid, team(1));
  await w.team(cid, team(2));
  assert.equal(await w.owner(cid, 'out', team(0)[1].id), true);
  assert.deepEqual([st(w, cid, team(0)), coins(team(0))], [['wait', 'out admin', 'wait', 'wait'], [30, 50, 30, 30]]);
  assert.equal((await w.do(team(0)[1], cid, 'join', { team: code })).err, 'kicked');
  assert.equal((await w.do(all[12], cid, 'join', { team: code })).me.st, 'in');
  w.sound();
  const list = [team(0)[0], all[12], team(0)[2], team(0)[3], ...team(1), ...team(2)];
  clock.set(START - CUP.CHECK_MS);
  await w.check(cid, ...list);
  clock.set(START);
  await w.push(cid, { draw: (k) => k - 1 });
  const called = w.games(cid).find((g) => g.a === w.of(cid, team(1)[0]).side || g.b === w.of(cid, team(1)[0]).side);
  assert.equal(await w.owner(cid, 'out', team(1)[2].id), true);
  assert.deepEqual([st(w, cid, team(1)), coins(team(1))], [['out team', 'out team', 'out admin', 'out team'], [30, 30, 30, 30]]);
  await w.push(cid);
  assert.deepEqual(w.games(cid).filter((g) => g.gid === called.gid).map((g) => [g.state, g.why]), [['done', 'out']]);
  assert.equal((await w.door(team(1)[0], called.gid)).status, 409);
  w.sound();
});

test('the table of a league and the prizes go by teams: each of the four has his part, the odd rupees go to the first', async (t) => {
  const { w, all, cid, by, team, coins } = await begun(t, 3, { kind: 'league', most: 7, ends: START + 60 * MIN });
  // one of a team says that they are ready: all of it is called
  for (let round = 0; round < 3; round++) {
    for (const i of [0, 1, 2]) await w.do(team(i)[round], cid, 'ready');
    await w.push(cid);
    assert.equal(w.games(cid).filter((g) => g.state === 'call').length, 1);
    await w.playAll(cid, by, (a, b) => (all.indexOf(a) < all.indexOf(b) ? 0 : 1));
    await w.push(cid);
  }
  assert.equal(w.cup(cid).state, 'paid', 'everybody has met everybody');
  // three teams, 240 coins: 24 for the game, 216 for the first place
  assert.deepEqual(coins(team(0)), [84, 84, 84, 84]);
  assert.deepEqual(coins(team(1)), [30, 30, 30, 30]);
  const page = await w.page(team(2)[1], cid);
  assert.deepEqual(page.players.map((r) => [r.id, r.name, r.place, r.games, r.wins, r.prize]),
    [[team(0)[0].id, team(0)[0].name, 1, 2, 2, 54], [team(1)[0].id, team(1)[0].name, 2, 2, 1, 0], [team(2)[1].id, team(2)[0].name, 3, 2, 0, 0]]);
  assert.deepEqual([page.me.place, page.pay.now], [3, { players: 3, in: 240, house: 24, places: [54] }]);
  w.sound();
});

test('a side of a report is all its players taken together; a lobby that waited in vain goes to the side somebody waited on', () => {
  const g = { a: '111111', b: '222222' };
  const sides = [['a1', 'a2'], ['b1', 'b2']];
  const row = (o, ...list) => JSON.stringify({ winner: 0, reason: 0, players: list.map(([account, kills, damage, stayed]) => ({ account, kills, damage, stayed })), ...o });
  const four = [['a1', 3, 500], ['a2', 4, 100], ['b1', 6, 900], ['b2', 0, 0]];
  assert.deepEqual(readReport(g, row({ scores: [5, 4] }, ...four), sides), { state: 'done', win: 0, ra: 5, rb: 4, oa: 7, ob: 6, why: 'played' });
  assert.equal(readReport(g, row({ winner: 255 }, ...four), sides).win, 0, 'more outs');
  assert.equal(readReport(g, row({ winner: 255 }, ['a1', 3, 100], ['b1', 1, 400], ['b2', 2, 200]), sides).win, 1, 'as many: more damage');
  assert.equal(readReport(g, row({}, ['a1', 3, 100]), sides).state, 'void', 'nobody of the other side had a seat: no match');
  const wait = (...list) => readReport(g, row({ reason: 2, winner: 255 }, ...list.map(([a, s]) => [a, 0, 0, s])), sides);
  assert.deepEqual([wait(['a1', false], ['a2', false], ['b1', false], ['b2', true])].map((r) => [r.win, r.why]), [[1, 'late']]);
  assert.equal(wait(['a1', true], ['b1', true]).state, 'void');
});

test('a team is one of those who play: where its members stand it stands', () => {
  const row = (pid, side, o = {}) => ({ pid, name: pid.toUpperCase(), side, st: 'in', seed: 2, ready: 0, ...o });
  const [x, y] = unitsOf({ team: 4 }, [row('a', '1'), row('b', '2', { st: 'out' }), row('c', '1', { ready: 7 }), row('d', '2'), row('e', '', { st: 'left' })]);
  assert.deepEqual([x.pid, x.name, x.st, x.ready, x.members.map((p) => p.pid)], ['1', 'A', 'in', 7, ['a', 'c']]);
  assert.deepEqual([y.pid, y.st], ['2', 'out']);
  assert.equal(nextStep({ c: { state: 'set', team: 4, start: 5, least: 2 }, players: [row('a', '1')], games: [] }, 5).why, 'few');
});

test('a cup is of 1 against 1 or of 4 against 4; in a cup of teams the places are teams', () => {
  const good = { name: 'NIGHT CUP', kind: 'knockout', start: T0 + 60 * MIN, entry: 0, house: 10, least: 2, most: 8, team: 4 };
  assert.deepEqual([TEAMS, cupOf(good, T0).err?.[0], cupOf({ ...good, team: undefined }, T0).team], [[1], 'team', 1]);
  assert.equal(cupOf(good, T0, [1, 4]).team, 4);
  assert.equal(cupOf({ ...good, kind: 'league', ends: T0 + 120 * MIN, most: 17 }, T0, [1, 4]).err?.[0], 'most');
  for (const team of [2, '4', 0]) assert.equal(cupOf({ ...good, team }, T0, [1, 4]).err?.[0], 'team');
});

test('a called match of teams waits while one of its eight is still in a match of another cup', async (t) => {
  const { w, all, cid, team } = await world(t, 9, { entry: 0 });
  const [eight, he, z] = [all.slice(0, 8), all[5], all[8]];
  const one = w.make({ start: START - 2 * MIN });
  await w.join(one, he, z);
  for (const i of [0, 1]) await w.team(cid, team(i));
  clock.set(START - 14 * MIN);
  await w.check(one, he, z);
  await w.check(cid, ...eight);
  clock.set(START - 2 * MIN);
  await w.tick(one);
  const [long] = w.games(one);
  await w.door(he, long.gid);
  clock.add(2 * SEC);
  assert.equal((await w.door(z, long.gid)).status, 200);
  clock.set(START);
  await w.tick(cid);
  const [g] = w.games(cid);
  for (let i = 1; i <= 5; i++) {
    clock.set(START + i * MIN);
    for (const p of eight) if (p !== he) assert.equal((await w.door(p, g.gid)).wait, true);
    await w.tick(cid);
    assert.equal(w.games(cid)[0].state, 'call', `${i} minutes after the call his team does not begin without him`);
  }
  await w.report(long.gid, { win: 0 });
  clock.add(2 * SEC);
  const r = await w.door(he, g.gid);
  assert.deepEqual([r.status, r.mode, w.games(cid)[0].state], [200, MODE.SQUAD, 'play'], 'he comes, and all eight are there');
});
