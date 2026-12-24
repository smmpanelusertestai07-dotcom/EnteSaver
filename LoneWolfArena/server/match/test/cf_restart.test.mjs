// A RESTART IN THE MIDDLE OF A MATCH, on the runtime itself (cf_local.mjs: workerd, on this machine), with phones that
// play over real sockets at the real rates. A room's object can start again at any moment: a new version of the host that
// did not wait for it, the runtime's own update, a move to another machine. What it stored (at least every 5 s and as each
// round begins) is what it goes on from: the score, the round from its start, every place kept for 30 s.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { PHASE } from '../src/core/codec.js';
import { RESULT_REASON } from '../src/core/rules.js';
import { Player, addressOf, configOf, playing, search, startMatch, ticketOf, until } from './cf_local.mjs';

/** A room of n whose players all play: {config, players, stop}. */
async function match(h, id, n) {
  const config = configOf(id, n);
  assert.equal(await h.make(config), true);
  const url = await addressOf(h, id);
  const players = [];
  for (const { slot } of config.players) players.push(new Player({ url, ticket: await ticketOf(config, slot), slot }));
  return { config, players, stop: playing(players) };
}

/** Plays round 1 (side 1 falls in its fight) and on into the fight of round 2. */
async function intoRound2(h, id, players) {
  await until('round 1 is fought', () => players.every((p) => p.plays && p.phone.phase === PHASE.FIGHT), 90000);
  await h.fall(id, 1);
  await until('round 2 is fought', () => players.every((p) => p.plays && p.phone.phase === PHASE.FIGHT && p.phone.round.round === 2), 90000);
  assert.deepEqual((await h.look(id)).scores, [1, 0]);
}

/** All of them back on a line and in round 2 from its start, at the score it began with; then they fight it. */
async function backInRound2(h, id, players, t) {
  await until('all are back', () => players.every((p) => p.plays && p.away.length === 1), 60000);
  const now = await h.look(id);
  assert.deepEqual([now.phase, now.round, now.scores, now.restarts, now.lines], [PHASE.PREP, 2, [1, 0], 1, players.length]);
  for (const p of players) {
    assert.ok(p.away[0] < 30000, `player ${p.slot} is back within the 30 s his place is kept: ${p.away[0]} ms`);
    assert.equal(p.phone.D, p.lines[0].D, 'his clock goes on as it was');
    assert.ok(p.lines.slice(0, -1).every((l) => l.kick === null), 'nobody was put out');
  }
  t.diagnostic(`${players.length} players without a line for ${Math.round(Math.min(...players.map((p) => p.away[0])))} to ${Math.round(Math.max(...players.map((p) => p.away[0])))} ms`);
  await until('round 2 is fought', () => players.every((p) => p.plays && p.phone.phase === PHASE.FIGHT), 60000);
  const from = players.map((p) => p.phone.c.snaps);
  await until('they all see it go on', () => players.every((p, i) => p.phone.c.snaps > from[i] + 30), 30000);
  assert.ok(players.every((p) => p.away.length === 1 && p.phone.round.scores[0] === 1), 'nobody lost his line again');
}

/** Side 1 leaves: side 0 wins, once, for all who are there and for wa-api. */
async function sideOneLeaves(h, players, reports) {
  for (const p of players) if (p.slot % 2 === 1) p.leave();
  await until('the result', () => players.every((p) => p.slot % 2 === 1 || p.phone.result), 30000);
  for (const p of players) if (p.slot % 2 === 0) assert.deepEqual([p.phone.result.winner, p.phone.result.reason], [0, RESULT_REASON.LEFT]);
  await until('the report', () => reports.length > 0, 30000);
  const got = reports.map((r) => JSON.parse(r.body)).filter((r) => r.kind === 'result');
  assert.deepEqual(got.map((r) => [r.row.winner, r.row.reason]), [[0, RESULT_REASON.LEFT]]);
  for (const p of got[0].row.players) if (p.team === 1) assert.ok(p.deaths >= 1, 'round 1 is in the result');
}

describe('a restart of the host', { timeout: 900000 }, () => {
  test('1 v 1, the room\'s object falls over: both are back within the 30 s, at the same score, the round from its start', async (t) => {
    const h = await startMatch();
    let m = null;
    try {
      m = await match(h, 'r-fell', 2);
      await intoRound2(h, 'r-fell', m.players);
      await h.crash('r-fell');
      await backInRound2(h, 'r-fell', m.players, t);
      await sideOneLeaves(h, m.players, h.reports);
      await until('the room is over', async () => (await h.count()).now === 0, 60000);
    } finally {
      m?.stop();
      await h.stop();
    }
  });

  test('4 v 4, the whole host starts again on what it stored: all eight are back, at the same score, the round from its start', async (t) => {
    const h = await startMatch();
    let m = null;
    try {
      m = await match(h, 'r-anew', 8);
      await intoRound2(h, 'r-anew', m.players);
      await h.restart();
      await backInRound2(h, 'r-anew', m.players, t);
      await sideOneLeaves(h, m.players, h.reports);
    } finally {
      m?.stop();
      await h.stop();
    }
  });

  test('nobody plays yet: who waits in a room is back in it and it begins once the other comes; who searches is paired as ever', async (t) => {
    const h = await startMatch();
    let m = null;
    const stops = [];
    try {
      m = await match(h, 'r-early', 2);
      const [first, second] = m.players.splice(0);
      stops.push(playing([first]));
      await until('one waits in his room', () => first.plays && first.phone.phase === PHASE.LOBBY);
      assert.equal((await h.ask(search(1))).body.wait, true);
      await h.restart();
      assert.equal((await h.ask(search(1))).body.wait, true, 'his next ask, 2 s after the last, waits again');
      const seat = (i) => until(`${i} has a seat`, async () => (await h.ask(search(i))).body.room, 60000, 500);     // (as the app asks)
      const [one, other] = await Promise.all([1, 2].map(seat));
      assert.equal(one, other);
      await until('he is back in his room', () => first.plays && first.away.length === 1, 60000);
      stops.push(playing([second]));
      await until('it begins', () => first.phone.phase === PHASE.PREP && second.phone?.phase === PHASE.PREP, 60000);
      assert.deepEqual([first.away.length, (await h.look('r-early')).restarts], [1, 1]);
    } finally {
      for (const stop of stops) stop();
      m?.stop();
      await h.stop();
    }
  });
});
