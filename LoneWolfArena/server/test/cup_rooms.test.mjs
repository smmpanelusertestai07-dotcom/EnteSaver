// What a cup reads from a real match room (match/src/core/room.js): the row the room itself makes at its end, not one a test wrote.
// The rounds each side won, and a lobby that waited in vain: who was there to its end has the match (design/CUPS.txt).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { CUP, nextStep, placesOf, readReport, tableOf, treeOf } from '../src/cups.js';
import { C as CT, PHASE, S } from '../match/src/core/codec.js';
import { CAUSE } from '../match/src/core/combat.js';
import { LIMITS } from '../match/src/core/room.js';
import { TICK_MS, join, makeRoom, play, restart } from '../match/test/room_harness.mjs';

const G = { a: 'acct-0', b: 'acct-1' };
const LOBBY = Math.ceil(LIMITS.VOID_MS / TICK_MS) + 2;
const ticks = (s) => Math.ceil((s * 1000) / TICK_MS);
const closed = (p) => p.room.closed(p);
const read = (host) => {
  assert.equal(host.results.length, 1, 'one row for a room');
  return readReport(G, JSON.stringify(host.results[0]));
};
/** A lobby that ends without a match. `what(phones, step)`: step(seconds) lets the room go on. */
function lobby(what, n = 2) {
  let { host, room } = makeRoom();
  const phones = join(room, n);
  const step = (s) => play(host, room, phones, ticks(s));
  const o = what(phones, step, () => {
    ({ host, room } = restart(host));
    for (const p of phones) p.room = room;
    return { host, room };
  }) ?? {};
  play(host, room, o.phones ?? phones, LOBBY);
  assert.equal(room.match.phase, PHASE.VOID);
  return read(host);
}

test('a round won counts, also one that ended without an out: the room\'s own row, as the table of a league reads it', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  for (const p of [a, b]) p.send({ type: CT.READY, ready: 1 });
  // no shot is fired. The first round ends with its time, player two has less health; the others when he is out by the zone
  const two = room.match.fighters[1];
  for (let i = 0; i < 400 && !room.match.result; i++) {
    play(host, room, [a, b], 60);
    if (room.match.phase !== PHASE.FIGHT) continue;
    if (room.match.round === 1) two.hp = Math.min(two.hp, 60);
    else room.match.down(two, null, false, CAUSE.ZONE);
  }
  assert.ok(room.match.result, 'the match came to its end');
  const row = host.results[0];
  assert.deepEqual([row.players.map((p) => p.kills), row.winner], [[0, 0], 0]);
  const r = read(host);
  assert.deepEqual([r.state, r.win, r.ra, r.rb, r.oa, r.ob], ['done', 0, room.match.scores[0], room.match.scores[1], 0, 0]);
  assert.ok(r.ra >= 5);
  const table = tableOf([G.a, G.b].map((pid) => ({ pid, name: pid, st: 'in', seed: 1 })), [{ ...G, ...r }]);
  assert.deepEqual([table[0].pid, table[0].pts], [G.a, CUP.WIN + CUP.ROUND * r.ra]);
});

test('a match of teams (rules.short): one of the eight never comes in, the others play it as every team match, and a side is all its players', () => {
  const { host, room } = makeRoom({ perTeam: 4, rules: { short: true } });
  const phones = join(room, 7);
  const two = room.match.fighters.filter((f) => f.team === 1);
  for (let i = 0; i < 400 && !room.match.result; i++) {
    play(host, room, phones, 60);
    if (room.match.phase === PHASE.FIGHT) for (const f of two) if (f.alive && !f.knocked) room.match.down(f, null, false, CAUSE.ZONE);
  }
  assert.equal(host.results.length, 1, 'one row for a room');
  const row = host.results[0];
  assert.deepEqual([row.players.length, row.players.filter((p) => !p.joined).map((p) => p.account)], [8, ['acct-7']]);
  const sides = [0, 1].map((team) => row.players.filter((p) => p.team === team).map((p) => p.account));
  const r = readReport({ a: '111111', b: '222222' }, JSON.stringify(row), sides);
  assert.deepEqual([r.state, r.win, r.ra, r.rb, r.why], ['done', 0, makeRoom({ perTeam: 4 }).room.match.goal, 0, 'played']);
});

test('a lobby that waited in vain: who was there to its end has the match, whoever left it has lost it', () => {
  const of = (r) => [r.state, r.win, r.why];
  const [A, B, AGAIN] = [['done', 0, 'late'], ['done', 1, 'late'], ['void', undefined, 'broken']];
  assert.deepEqual(of(lobby(([, b], step) => { step(5); b.send({ type: CT.LEAVE }); })), A, 'EXIT');
  assert.deepEqual(of(lobby(([a], step) => { step(5); a.send({ type: CT.LEAVE }); })), B);
  assert.deepEqual(of(lobby(([, b], step) => { step(5); closed(b); })), A, 'the game was closed');
  assert.deepEqual(of(lobby(() => {}, 1)), A, 'the other one never came in');
  // the one who waited goes too, after a while: he was there, the first to go was not
  assert.deepEqual(of(lobby(([a, b], step) => { step(5); b.send({ type: CT.LEAVE }); step(1); a.send({ type: CT.LEAVE }); })), A);
  assert.deepEqual(of(lobby(([a, b], step) => { step(5); closed(a); step(10); closed(b); })), B);
  // both lines lost in the same moment, or the room itself went down: no player's doing, it is played again
  assert.deepEqual(of(lobby(([a, b], step) => { step(5); closed(a); closed(b); })), AGAIN);
  assert.deepEqual(of(lobby((ph, step, down) => { step(5); down(); return { phones: [] }; })), AGAIN);
});

test('a match that broke in the middle is nobody\'s: also when only one of the two had come back', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  for (const p of [a, b]) p.send({ type: CT.READY, ready: 1 });
  play(host, room, [a, b], 60);
  room._tooLate();
  play(host, room, [a, b], 2);
  assert.equal(a.last(S.RESULT).reason, 2);
  assert.deepEqual(read(host), { state: 'void', why: 'broken' });
});

test('the match for place 3 that broke too often ends without a winner, and the cup goes on; the final that did calls it off', () => {
  const names = ['p1', 'p2', 'p3', 'p4'];
  const c = { cid: 'c'.repeat(16), kind: 'knockout', state: 'run', entry: 0, start: 0, ends: 0, least: 4, most: 4, house: 10 };
  const players = names.map((pid, i) => ({ pid, name: pid, st: 'in', seed: i + 1, amt: 0, held: 0, place: 0, joined: i }));
  const game = (round, spot, again, a, b, x) => ({ gid: `${round}${spot}${again}`, round, spot, again, a, b, at: 0, da: 1, db: 1, ra: 0, rb: 0, oa: 0, ob: 0, ...x });
  const semis = [game(1, 1, 0, 'p1', 'p4', { state: 'done', win: 0 }), game(1, 2, 0, 'p2', 'p3', { state: 'done', win: 0 })];
  const final = game(2, 1, 0, 'p1', 'p2', { state: 'done', win: 0 });
  const broke = (spot, a, b) => [0, 1, 2].map((again) => game(2, spot, again, a, b, { state: 'void', win: null }));
  const third = [...semis, final, ...broke(0, 'p4', 'p3')];
  assert.equal(nextStep({ c, players, games: third.slice(0, -1) }, 1e9).do, 'call', 'it is played again first');
  assert.equal(nextStep({ c, players, games: third }, 1e9).do, 'finish');
  assert.deepEqual(placesOf(players, treeOf(players, third)).map((p) => [p.pid, p.place]), [['p1', 1], ['p2', 2], ['p4', 3], ['p3', 3]]);
  assert.deepEqual(nextStep({ c, players, games: [...semis, ...broke(1, 'p1', 'p2')] }, 1e9), { do: 'off', why: 'broken' });
});
