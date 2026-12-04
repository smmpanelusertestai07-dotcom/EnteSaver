// The result rule (SERVER.txt, DECIDING A CHALLENGE): first as a pure function, then through the
// API with real money moving.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { BEAT_GAP, MATCH_MAX, OPEN_MAX, REPORT_WAIT } from '../src/config.js';
import { decide } from '../src/settle.js';
import {
  MIN,
  SEC,
  T0,
  audit,
  challenge,
  clock,
  coins,
  get,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  startWith,
  sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(60);
});
after(() => clock.restore());

// ---- the rule as a function ----------------------------------------------------------------------
const S = T0; // the match started at S
const ch = (o = {}) => ({ state: 'started', deadline: S + MATCH_MAX, first_report: 0, ...o });
const e = (pid, team, o = {}) => ({ pid, team, st: 'in', beat: S, vote: null, voted: 0, cheat: 0, ...o });
const v = (vote, at, o = {}) => ({ vote, voted: at, beat: at, ...o });
const t = S + 5 * MIN; // the match ended here

describe('decide()', () => {
  test('nothing reported: wait, then refund at the deadline', () => {
    const es = [e('a', 0), e('b', 1)];
    assert.equal(decide(ch(), es, t), null);
    assert.deepEqual(decide(ch(), es, S + MATCH_MAX), { win: -1, why: 'noreport' });
  });

  test('1v1: agree -> that side; disagree -> refund', () => {
    assert.deepEqual(decide(ch({ first_report: t }), [e('a', 0, v(0, t)), e('b', 1, v(0, t + SEC))], t + SEC), { win: 0, why: 'votes' });
    assert.deepEqual(decide(ch({ first_report: t }), [e('a', 0, v(1, t)), e('b', 1, v(1, t))], t), { win: 1, why: 'votes' });
    assert.deepEqual(decide(ch({ first_report: t }), [e('a', 0, v(0, t)), e('b', 1, v(1, t))], t), { win: -1, why: 'split' });
  });

  test('1v1: the loser left the match (no beat near the first report): the winner is paid at once', () => {
    const es = [e('a', 0, v(0, t)), e('b', 1, { beat: t - BEAT_GAP - SEC })];
    assert.deepEqual(decide(ch({ first_report: t }), es, t), { win: 0, why: 'votes' });
  });

  test('a player who never reports loses its vote REPORT_WAIT after the first report', () => {
    const es = [e('a', 0, v(0, t)), e('b', 1, { beat: t - 10 * SEC })];
    const c = ch({ first_report: t });
    assert.equal(decide(c, es, t), null);
    assert.equal(decide(c, es, t + REPORT_WAIT - 1), null);
    assert.deepEqual(decide(c, es, t + REPORT_WAIT), { win: 0, why: 'votes' });
  });

  test('one early report does not take the vote of a player who is still playing (still beating)', () => {
    const early = S + MIN;
    const c = ch({ first_report: early });
    const beating = (now) => [e('a', 0, v(0, early)), e('b', 1, { beat: now - 20 * SEC })];
    for (const now of [early + REPORT_WAIT, early + 10 * MIN, S + MATCH_MAX - 1]) assert.equal(decide(c, beating(now), now), null);
    // still beating at the deadline and never agreeing: refund, not the early reporter's win
    assert.deepEqual(decide(c, beating(S + MATCH_MAX), S + MATCH_MAX), { win: -1, why: 'split' });
    // once it stops beating, the usual rule applies
    const gone = [e('a', 0, v(0, early)), e('b', 1, { beat: early + 3 * MIN })];
    assert.equal(decide(c, gone, early + 3 * MIN + BEAT_GAP), null);
    assert.deepEqual(decide(c, gone, early + 3 * MIN + BEAT_GAP + 1), { win: 0, why: 'votes' });
  });

  test('2v2: a split refunds, 3 of 4 wins, a majority does not wait for the last report', () => {
    const c = ch({ first_report: t });
    const two = (a1, a2, b1, b2) => [e('a1', 0, a1), e('a2', 0, a2), e('b1', 1, b1), e('b2', 1, b2)];
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), v(1, t)), t), { win: -1, why: 'split' });
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(0, t), v(1, t)), t), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(0, t), { beat: t }), t), { win: 0, why: 'votes' });
    assert.equal(decide(c, two(v(0, t), v(0, t), { beat: t }, { beat: t }), t), null);
    // more than half reported and the last one keeps beating without a report: it loses its vote
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), { beat: t + REPORT_WAIT }), t + REPORT_WAIT), { win: 0, why: 'votes' });
  });

  test('a draw (or a majority for -1) refunds', () => {
    const c = ch({ first_report: t });
    assert.deepEqual(decide(c, [e('a', 0, v(-1, t)), e('b', 1, v(-1, t))], t), { win: -1, why: 'draw' });
    assert.deepEqual(
      decide(c, [e('a1', 0, v(-1, t)), e('a2', 0, v(-1, t)), e('b1', 1, v(-1, t)), e('b2', 1, v(1, t))], t),
      { win: -1, why: 'draw' },
    );
  });

  test('a cheat report drops that vote', () => {
    const c = ch({ first_report: t });
    assert.deepEqual(decide(c, [e('a', 0, v(0, t)), e('b', 1, v(1, t, { cheat: 1 }))], t), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c, [e('a', 0, v(0, t, { cheat: 1 })), e('b', 1, v(0, t, { cheat: 1 }))], t), { win: -1, why: 'novotes' });
    // a cheater reporting first does not decide for the others: they are waited for
    assert.equal(decide(c, [e('a', 0, v(0, t, { cheat: 1 })), e('b', 1, { beat: t })], t), null);
  });

  test('past the deadline: decided from the reports there are (after a fresh report had its REPORT_WAIT)', () => {
    const d = S + MATCH_MAX;
    const c = ch({ first_report: d - 10 * SEC });
    const es = [e('a', 0, v(0, d - 10 * SEC)), e('b', 1, { beat: d - 15 * SEC })];
    assert.equal(decide(c, es, d + SEC), null);
    assert.deepEqual(decide(c, es, d - 10 * SEC + REPORT_WAIT), { win: 0, why: 'votes' });
  });

  test('open: refund at OPEN_MAX; settled challenges are left alone', () => {
    const c = { state: 'open', deadline: S + OPEN_MAX };
    assert.equal(decide(c, [], S + OPEN_MAX - 1), null);
    assert.deepEqual(decide(c, [], S + OPEN_MAX), { win: -1, why: 'timeout' });
    assert.equal(decide({ state: 'done', deadline: 0 }, [], S), null);
    assert.equal(decide({ state: 'refunded', deadline: 0 }, [], S), null);
  });
});

// ---- the rule through the API --------------------------------------------------------------------
const report = (env, p, tid, win_team, cheat) => post(env, p, `/v1/t/${tid}/result`, cheat ? { win_team, cheat } : { win_team });
const beat = (env, p, tid) => post(env, p, `/v1/t/${tid}/beat`);
const state = (env, tid) => q1(env, 'SELECT state, outcome FROM challenges WHERE tid = ?', tid);
const prizes = (env, tid) => Object.fromEntries(q(env, 'SELECT pid, prize FROM entries WHERE tid = ?', tid).map((r) => [r.pid, r.prize]));

describe('settling through the API', () => {
  test('1v1 agree: the winner gets the pot (+ a prize ledger row); the reply says so', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 20 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    for (let i = 0; i < 6; i++) {
      clock.add(30 * SEC); // both phones beat through the match
      assert.equal((await beat(env, a, tid)).body.state, 'started');
      assert.equal((await beat(env, b, tid)).body.state, 'started');
    }
    const r1 = await report(env, a, tid, 0);
    assert.deepEqual([r1.body.settled, r1.body.coins], [false, 180]);
    const r2 = await report(env, b, tid, 0);
    assert.deepEqual(r2.body.outcome, { win_team: 0, prize_each: 40, winners: [a.id], why: 'votes' });
    assert.deepEqual([r2.body.settled, r2.body.coins], [true, 180]);
    assert.deepEqual([coins(env, a), coins(env, b)], [220, 180]);
    const page = await get(env, a, `/v1/t/${tid}`);
    assert.deepEqual([page.body.t.state, page.body.me.st, page.body.me.prize, page.body.t.ended], ['done', 'won', 40, T0 + 3 * MIN]);
    assert.deepEqual(q(env, "SELECT pid, d, bal FROM ledger WHERE kind = 'prize'"), [{ pid: a.id, d: 40, bal: 220 }]);
    // a late report after the settle: the outcome, nothing paid again
    const late = await report(env, a, tid, 1);
    assert.deepEqual([late.status, late.body.settled, late.body.outcome.win_team, late.body.coins], [200, true, 0, 220]);
    audit(env);
  });

  test('1v1 disagree: both refunded', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 50 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    await report(env, a, tid, 0);
    const r = await report(env, b, tid, 1);
    assert.deepEqual([r.body.settled, r.body.outcome.win_team, r.body.outcome.why, r.body.coins], [true, -1, 'split', 200]);
    assert.deepEqual([coins(env, a), coins(env, b), state(env, tid).state], [200, 200, 'refunded']);
    audit(env);
  });

  test('the loser left mid-match (stopped beating): the winner is paid on its own report', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 10 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    for (let i = 0; i < 6; i++) {
      clock.add(30 * SEC);
      await beat(env, a, tid);
      if (i < 2) await beat(env, b, tid); // b stops beating after a minute
    }
    const r = await report(env, a, tid, 0);
    assert.deepEqual([r.body.settled, r.body.outcome.winners, r.body.coins], [true, [a.id], 210]);
    audit(env);
  });

  test('a non-reporter loses its vote after REPORT_WAIT (settled by a read, or by the sweep)', async () => {
    for (const how of ['read', 'sweep', 'beat']) {
      clock.set(T0);
      const env = makeEnv();
      const [a, b, c] = await players(env, 3);
      const tid = await challenge(env, a, [b], { fee: 10 });
      await startWith(env, a, tid, [[a, 0], [b, 1]]);
      clock.add(4 * MIN);
      await beat(env, b, tid); // b was there at the end...
      await report(env, a, tid, 1); // a says b won
      clock.add(REPORT_WAIT - SEC);
      assert.equal((await get(env, c, `/v1/t/${tid}`)).body.t.state, 'started');
      await sweep(env);
      assert.equal(state(env, tid).state, 'started');
      clock.add(SEC); // ...but never reported
      if (how === 'read') assert.equal((await get(env, c, `/v1/t/${tid}`)).body.t.state, 'done');
      else if (how === 'sweep') await sweep(env);
      else assert.equal((await beat(env, a, tid)).body.state, 'done');
      assert.deepEqual([state(env, tid).state, coins(env, a), coins(env, b)], ['done', 190, 210], how);
      audit(env);
    }
  });

  test('2v2: a split refunds everybody; 3 of 4 pays the two winners', async () => {
    clock.set(T0);
    const env = makeEnv();
    const ps = await players(env, 4);
    const [a1, a2, b1, b2] = ps;
    const tid = await challenge(env, a1, [a2, b1, b2], { fee: 30, size: 2 });
    assert.equal((await startWith(env, a1, tid, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]])).pot, 120);
    for (const [p, w] of [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]) await report(env, p, tid, w);
    assert.deepEqual([state(env, tid).state, ...ps.map((p) => coins(env, p))], ['refunded', 200, 200, 200, 200]);

    const tid2 = await challenge(env, b2, [a1, a2, b1], { fee: 30, size: 2, code: '222222' });
    await startWith(env, b2, tid2, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
    for (const [p, w] of [[a1, 0], [a2, 0], [b1, 0]]) await report(env, p, tid2, w);
    assert.equal(state(env, tid2).state, 'done');
    assert.deepEqual(ps.map((p) => coins(env, p)), [230, 230, 170, 170]);
    const lateVote = await report(env, b2, tid2, 1);
    assert.deepEqual([lateVote.body.settled, lateVote.body.outcome.win_team], [true, 0]);
    audit(env);
  });

  test('a draw refunds', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 5 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    await report(env, a, tid, -1);
    const r = await report(env, b, tid, -1);
    assert.deepEqual([r.body.outcome.why, coins(env, a), coins(env, b)], ['draw', 200, 200]);
    audit(env);
  });

  test('floor(pot / winners) each, the remainder to the winner with the lowest id', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c] = await players(env, 3);
    const tid = await challenge(env, a, [b, c], { fee: 5, size: 2 });
    assert.equal((await startWith(env, a, tid, [[a, 0], [b, 0], [c, 1]])).pot, 15);
    for (const p of [a, b, c]) await report(env, p, tid, 0);
    const [low, high] = [a.id, b.id].sort();
    assert.deepEqual(prizes(env, tid), { [low]: 8, [high]: 7, [c.id]: 0 });
    assert.deepEqual(JSON.parse(state(env, tid).outcome), { win_team: 0, prize_each: 7, winners: [low, high], why: 'votes' });
    assert.equal(coins(env, low === a.id ? a : b), 203);
    // the single winner of a 1 v 2 takes it all
    const tid2 = await challenge(env, c, [a, b], { fee: 5, size: 2, code: '333333' });
    await startWith(env, c, tid2, [[a, 0], [b, 0], [c, 1]]);
    for (const p of [a, b, c]) await report(env, p, tid2, 1);
    assert.deepEqual(prizes(env, tid2), { [a.id]: 0, [b.id]: 0, [c.id]: 15 });
    audit(env);
  });

  test('4v4 with the whole roster: every winner gets twice the fee', async () => {
    clock.set(T0);
    const env = makeEnv();
    const ps = await players(env, 8);
    const tid = await challenge(env, ps[0], ps.slice(1), { fee: 40, size: 4 });
    const roster = ps.map((p, i) => [p, i % 2]);
    assert.equal((await startWith(env, ps[0], tid, roster)).pot, 320);
    for (const p of ps) await report(env, p, tid, 1);
    assert.deepEqual(ps.map((p) => coins(env, p)), [160, 240, 160, 240, 160, 240, 160, 240]);
    audit(env);
  });

  test('cheat = true drops that vote: the other side decides', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 10 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    const r1 = await report(env, b, tid, 1, true);
    assert.equal(r1.body.settled, false);
    const r2 = await report(env, a, tid, 0);
    assert.deepEqual([r2.body.settled, r2.body.outcome.winners, coins(env, a), coins(env, b)], [true, [a.id], 210, 190]);
    audit(env);
  });

  test('timeouts: open past OPEN_MAX is refunded (by the sweep, a read, or a member\'s lobby)', async () => {
    for (const how of ['sweep', 'read', 'lobby', 'create']) {
      clock.set(T0);
      const env = makeEnv();
      const [a, b, c] = await players(env, 3);
      const tid = await challenge(env, a, [b], { fee: 20 });
      clock.add(OPEN_MAX - SEC);
      await sweep(env);
      assert.equal(state(env, tid).state, 'open');
      assert.equal((await post(env, a, `/v1/t/${tid}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] })).status, 200);
      // (started now: put it back to an open challenge that times out, through a second one)
      const tid2 = await challenge(env, c, [], { fee: 20, code: '444444' });
      clock.add(OPEN_MAX);
      if (how === 'sweep') await sweep(env);
      else if (how === 'read') assert.equal((await get(env, a, `/v1/t/${tid2}`)).body.t.state, 'refunded');
      else if (how === 'lobby') assert.deepEqual([(await get(env, c, '/v1/lobby')).body.active, (await get(env, c, '/v1/lobby')).body.coins], ['', 200]);
      else assert.equal((await post(env, c, '/v1/t/create', { code: '555555', name: 'AGAIN', size: 1, fee: 5 })).status, 200);
      assert.equal(state(env, tid2).state, 'refunded', how);
      assert.equal(JSON.parse(state(env, tid2).outcome).why, 'timeout');
      audit(env);
    }
  });

  test('timeouts: started past MATCH_MAX with no report: everybody refunded', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 30 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    clock.add(MATCH_MAX - SEC);
    await sweep(env);
    assert.equal(state(env, tid).state, 'started');
    clock.add(SEC);
    await sweep(env);
    assert.deepEqual([state(env, tid).state, JSON.parse(state(env, tid).outcome).why, coins(env, a), coins(env, b)], ['refunded', 'noreport', 200, 200]);
    audit(env);
  });

  test('timeouts: started past MATCH_MAX with one report and nobody else around: that report decides', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 30 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    clock.add(MATCH_MAX - 30 * SEC);
    await beat(env, b, tid);
    await report(env, b, tid, 1); // a is gone (no beat since the start)
    assert.equal(state(env, tid).state, 'done');
    assert.deepEqual([coins(env, a), coins(env, b)], [170, 230]);
    audit(env);
  });
});
