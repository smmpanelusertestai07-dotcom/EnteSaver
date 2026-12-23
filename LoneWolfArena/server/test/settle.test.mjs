// The result rule (SERVER.txt, DECIDING A CHALLENGE): first as a pure function, then through the
// API with real money moving.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { BEAT_GAP, MATCH_MAX, NOSTART, OPEN_MAX, QUIT_WAIT, REPORT_WAIT } from '../src/config.js';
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

  test('1v1: the loser left the match (no beat near the first report): the winner is paid once that last beat is more than QUIT_WAIT old', () => {
    const last = t - BEAT_GAP - SEC;
    const es = [e('a', 0, v(0, t)), e('b', 1, { beat: last })];
    const c = ch({ first_report: t });
    for (const now of [t, t + REPORT_WAIT, last + QUIT_WAIT]) assert.equal(decide(c, es, now), null, `${now - t} ms after the report`);
    assert.deepEqual(decide(c, es, last + QUIT_WAIT + 1), { win: 0, why: 'votes' });
    // away for that long when the report comes: at once
    assert.deepEqual(decide(c, [e('a', 0, v(0, t)), e('b', 1, { beat: t - QUIT_WAIT - 1 })], t), { win: 0, why: 'votes' });
  });

  test('a player who never reports is waited for while he may come back: a report for the other side pays QUIT_WAIT after his last beat, one for his side REPORT_WAIT after it', () => {
    const last = t - 10 * SEC;
    const c = ch({ first_report: t });
    const own = [e('a', 0, v(0, t)), e('b', 1, { beat: last })];
    for (const now of [t, t + REPORT_WAIT - 1, t + REPORT_WAIT, last + QUIT_WAIT]) assert.equal(decide(c, own, now), null);
    assert.deepEqual(decide(c, own, last + QUIT_WAIT + 1), { win: 0, why: 'votes' });
    const his = [e('a', 0, v(1, t)), e('b', 1, { beat: last })];
    for (const now of [t, t + REPORT_WAIT - 1]) assert.equal(decide(c, his, now), null);
    assert.deepEqual(decide(c, his, t + REPORT_WAIT), { win: 1, why: 'votes' });
  });

  test('one early report does not take the vote of a player who is still playing (still beating)', () => {
    const early = S + MIN;
    const c = ch({ first_report: early });
    const beating = (now) => [e('a', 0, v(0, early)), e('b', 1, { beat: now - 20 * SEC })];
    for (const now of [early + REPORT_WAIT, early + 10 * MIN, S + MATCH_MAX - 1]) assert.equal(decide(c, beating(now), now), null);
    // still beating at the deadline and never reporting: refund, not the early reporter's win; the
    // why says the result was never confirmed ('unconfirmed'), not that the players disagreed
    assert.deepEqual(decide(c, beating(S + MATCH_MAX), S + MATCH_MAX), { win: -1, why: 'unconfirmed' });
    // (both reported and disagree: 'split', at the deadline too)
    const both = [e('a', 0, v(0, early)), e('b', 1, v(1, early + MIN))];
    assert.deepEqual(decide(c, both, S + MATCH_MAX), { win: -1, why: 'split' });
    // once it stops beating he may come back for QUIT_WAIT; then the one report decides
    const last = early + 3 * MIN;
    const gone = [e('a', 0, v(0, early)), e('b', 1, { beat: last })];
    for (const now of [last + BEAT_GAP, last + BEAT_GAP + 1, last + QUIT_WAIT]) assert.equal(decide(c, gone, now), null);
    assert.deepEqual(decide(c, gone, last + QUIT_WAIT + 1), { win: 0, why: 'votes' });
  });

  test('2v2: a split refunds, 3 of 4 wins, a majority with a vote of each side does not wait for the last report; however many have reported, a player who is still playing is waited for', () => {
    const c = ch({ first_report: t });
    const two = (a1, a2, b1, b2) => [e('a1', 0, a1), e('a2', 0, a2), e('b1', 1, b1), e('b2', 1, b2)];
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), v(1, t)), t), { win: -1, why: 'split' });
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(0, t), v(1, t)), t), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(0, t), { beat: t }), t), { win: 0, why: 'votes' });
    assert.equal(decide(c, two(v(0, t), v(0, t), { beat: t }, { beat: t }), t), null);
    // three reported, two against one, and the last one keeps beating: his vote decides
    const last = t + REPORT_WAIT;
    assert.equal(decide(c, two(v(0, t), v(0, t), v(1, t), { beat: last }), last), null);
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), v(0, last)), last), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), v(1, last)), last), { win: -1, why: 'split' });
    // ... he keeps beating to the deadline without a report, or leaves: two votes of one side and
    // one against them never pay it
    const D = S + MATCH_MAX;
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), { beat: D }), D), { win: -1, why: 'unconfirmed' });
    assert.equal(decide(c, two(v(0, t), v(0, t), v(1, t), { beat: last }), last + BEAT_GAP), null);
    assert.deepEqual(decide(c, two(v(0, t), v(0, t), v(1, t), { beat: last }), last + BEAT_GAP + 1), { win: -1, why: 'split' });
    // two of one side reported, nobody of the other: paid QUIT_WAIT after the last beat of that side
    const none = two(v(0, t), v(0, t), { beat: t - MIN }, { beat: t });
    assert.equal(decide(c, none, t + QUIT_WAIT), null);
    assert.deepEqual(decide(c, none, t + QUIT_WAIT + 1), { win: 0, why: 'votes' });
  });

  test('a result needs both sides: a majority that no present player of the other side confirms pays nobody, in every room shape', () => {
    const c = ch({ first_report: t });
    const D = S + MATCH_MAX;
    for (const [n0, n1] of [[1, 1], [2, 1], [4, 1], [2, 2], [4, 4], [4, 3]]) {
      for (const win of [0, 1]) {
        const side = (team, n, o) => Array.from({ length: n }, (_, i) => e(`${team}${i}`, team, o(i)));
        const all = (own, other) => [...side(0, n0, win === 0 ? own : other), ...side(1, n1, win === 0 ? other : own)];
        const info = `${n0}v${n1}, side ${win} says it won`;
        const n = [n0, n1][win];
        const m = [n0, n1][1 - win];
        // every one of the other side says that his own side won
        assert.deepEqual(decide(c, all(() => v(win, t), () => v(1 - win, t)), t), { win: -1, why: 'split' }, info);
        // one of the other side is there and says nothing, the rest of it left long ago
        const silent = (now) => all(() => v(win, t), (i) => (i === 0 ? { beat: now } : { beat: S }));
        for (const now of [t, t + REPORT_WAIT, t + QUIT_WAIT + MIN, D - 1]) assert.equal(decide(c, silent(now), now), null, info);
        assert.deepEqual(decide(c, silent(D), D), { win: -1, why: 'unconfirmed' }, info);
        // one of the other side confirms it, the rest of it left: paid when they are more than half
        const agrees = decide(c, all(() => v(win, t), (i) => (i === 0 ? v(win, t) : { beat: S })), t);
        assert.deepEqual(agrees, { win, why: 'votes' }, info);
        // ... or the rest of it says otherwise
        const some = decide(c, all(() => v(win, t), (i) => v(i === 0 ? win : 1 - win, t)), t);
        assert.deepEqual(some, 2 * (n + 1) > n + m ? { win, why: 'votes' } : { win: -1, why: 'split' }, info);
        // nobody of the other side is there any more
        const last = t - 20 * SEC;
        const left = all(() => v(win, t), () => ({ beat: last }));
        assert.equal(decide(c, left, last + QUIT_WAIT), null, info);
        assert.deepEqual(decide(c, left, last + QUIT_WAIT + 1), { win, why: 'votes' }, info);
      }
    }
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

  test('past the deadline: a fresh report has its REPORT_WAIT, a player who left his QUIT_WAIT; a beat after it is a result nobody confirmed', () => {
    const d = S + MATCH_MAX;
    const c = ch({ first_report: d - 10 * SEC });
    const last = d - 15 * SEC;
    const es = [e('a', 0, v(0, d - 10 * SEC)), e('b', 1, { beat: last })];
    for (const now of [d, d + SEC, d - 10 * SEC + REPORT_WAIT, last + QUIT_WAIT]) assert.equal(decide(c, es, now), null);
    assert.deepEqual(decide(c, es, last + QUIT_WAIT + 1), { win: 0, why: 'votes' });
    const back = [es[0], e('b', 1, { beat: d + 3 * MIN })];
    assert.deepEqual(decide(c, back, d + 3 * MIN), { win: -1, why: 'unconfirmed' });
    // the report is for the side of the player who left: nobody is waited for
    const his = [e('a', 0, v(1, d - 10 * SEC)), e('b', 1, { beat: last })];
    assert.equal(decide(c, his, d - 10 * SEC + REPORT_WAIT - 1), null);
    assert.deepEqual(decide(c, his, d - 10 * SEC + REPORT_WAIT), { win: 1, why: 'votes' });
  });

  test('open: refund at OPEN_MAX; settled challenges are left alone', () => {
    const c = { state: 'open', deadline: S + OPEN_MAX };
    assert.equal(decide(c, [], S + OPEN_MAX - 1), null);
    assert.deepEqual(decide(c, [], S + OPEN_MAX), { win: -1, why: 'timeout' });
    assert.equal(decide({ state: 'done', deadline: 0 }, [], S), null);
    assert.equal(decide({ state: 'refunded', deadline: 0 }, [], S), null);
  });

  test('nobody entered the match (no beat since START, no report): refund NOSTART after START (MONEY_AUTO R8)', () => {
    const c = ch({ started: S }); // START set every roster beat to S
    const es = [e('a', 0), e('b', 1)];
    assert.equal(decide(c, es, S + NOSTART - 1), null);
    assert.deepEqual(decide(c, es, S + NOSTART), { win: -1, why: 'nostart' });
    // one side came, the other did not: 'nostart' all the same (R9 below)
    const one = [e('a', 0), e('b', 1, { beat: S + 30 * SEC })];
    assert.equal(decide(c, one, S + NOSTART - 1), null);
    assert.deepEqual(decide(c, one, S + NOSTART), { win: -1, why: 'nostart' });
    // a beat of each side since START: the match is on, the votes decide
    const both = [e('a', 0, { beat: S + 40 * SEC }), e('b', 1, { beat: S + 30 * SEC })];
    assert.equal(decide(c, both, S + NOSTART), null);
    assert.deepEqual(decide(c, both, S + MATCH_MAX), { win: -1, why: 'noreport' });
    // a report (without a beat) is a played match: here a entered and left it (R11), the votes decide
    const reported = [e('a', 0, { beat: S + 30 * SEC }), e('b', 1, v(1, S + NOSTART, { beat: S }))];
    assert.equal(decide(ch({ started: S, first_report: S + NOSTART }), reported, S + 30 * SEC + QUIT_WAIT), null);
    assert.deepEqual(decide(ch({ started: S, first_report: S + NOSTART }), reported, S + 30 * SEC + QUIT_WAIT + 1), { win: 1, why: 'votes' });
    // a challenge without a START time (as decide() is given one by older callers): no NOSTART rule
    assert.equal(decide(ch(), es, S + NOSTART), null);
  });

  test('a roster player who never entered the match (no beat since START, no report): reports wait until NOSTART after START; then a match nobody of one side entered is void, and in any other the votes of the players who entered decide, the missing one has no vote (MONEY_AUTO R9)', () => {
    const c = (o = {}) => ch({ started: S, ...o });
    const early = S + MIN;
    // 1v1: a played and reports a minute in; b never entered the match (no beat of it reached the
    // server, no report): whatever a reports, at NOSTART every fee comes back
    for (const vote of [v(0, early), v(1, early), v(-1, early), v(0, early, { cheat: 1 }), { beat: S + 30 * SEC }, { beat: S + NOSTART - SEC }]) {
      for (const [a, b] of [[0, 1], [1, 0]]) {
        const lone = [e('a', a, vote), e('b', b)];
        const cc = c({ first_report: vote.voted ?? 0 });
        const info = JSON.stringify({ a, vote });
        for (const now of [early, early + REPORT_WAIT, S + NOSTART - 1]) assert.equal(decide(cc, lone, now), null, `${info}: b has NOSTART to load the match`);
        for (const now of [S + NOSTART, S + NOSTART + REPORT_WAIT, S + MATCH_MAX]) assert.deepEqual(decide(cc, lone, now), { win: -1, why: 'nostart' }, info);
      }
    }
    // ... a report a moment before NOSTART changes nothing
    const late = S + NOSTART - 10 * SEC;
    assert.deepEqual(decide(c({ first_report: late }), [e('a', 0, v(0, late)), e('b', 1)], S + NOSTART), { win: -1, why: 'nostart' });
    // neither entered: void at NOSTART, everybody refunded, 'nostart' (R8)
    assert.equal(decide(c(), [e('a', 0), e('b', 1)], S + NOSTART - 1), null);
    assert.deepEqual(decide(c(), [e('a', 0), e('b', 1)], S + NOSTART), { win: -1, why: 'nostart' });
    // b comes before NOSTART: a beat (b is still playing: its vote is waited for) ...
    const came = (bo) => [e('a', 0, v(0, early)), e('b', 1, { beat: early + 30 * SEC, ...bo })];
    assert.equal(decide(c({ first_report: early }), came(), early + 30 * SEC), null);
    assert.deepEqual(decide(c({ first_report: early }), came(v(0, early + MIN)), early + MIN), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), came(v(1, early + MIN)), early + MIN), { win: -1, why: 'split' });
    // ... its first beat a second before NOSTART: b is in the match all the same; its vote is
    // waited for while it beats, and once its last beat is QUIT_WAIT old a's report decides (R11)
    const justIn = [e('a', 0, v(0, early)), e('b', 1, { beat: S + NOSTART - SEC })];
    for (const now of [S + NOSTART, S + NOSTART - SEC + BEAT_GAP + 1, S + NOSTART - SEC + QUIT_WAIT]) assert.equal(decide(c({ first_report: early }), justIn, now), null);
    assert.deepEqual(decide(c({ first_report: early }), justIn, S + NOSTART - SEC + QUIT_WAIT + 1), { win: 0, why: 'votes' });
    // ... or a report with no beat at all: the usual votes decide at once
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early)), e('b', 1, v(0, early + MIN, { beat: S }))], early + MIN), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early)), e('b', 1, v(1, early + MIN, { beat: S }))], early + MIN), { win: -1, why: 'split' });
    // a cheat report is a report too: that player entered the match (its vote is dropped)
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early)), e('b', 1, v(1, early, { beat: S, cheat: 1 }))], early), { win: 0, why: 'votes' });
    // a player who beat once and left the match entered it: it loses by the votes (R11), QUIT_WAIT
    // after that beat, and at once when the first report comes later than that
    const gone = S + 30 * SEC + QUIT_WAIT;
    const left = [e('a', 0, v(0, S + 3 * MIN)), e('b', 1, { beat: S + 30 * SEC })];
    for (const now of [S + 3 * MIN, S + NOSTART, gone]) assert.equal(decide(c({ first_report: S + 3 * MIN }), left, now), null);
    assert.deepEqual(decide(c({ first_report: S + 3 * MIN }), left, gone + 1), { win: 0, why: 'votes' });
    const lateLeft = [e('a', 0, v(0, S + NOSTART + MIN)), e('b', 1, { beat: S + 30 * SEC })];
    assert.deepEqual(decide(c({ first_report: S + NOSTART + MIN }), lateLeft, S + NOSTART + MIN), { win: 0, why: 'votes' });
    // 2v2: three agree that team 0 won (b1 of team 1 too), b2 never came. Before NOSTART the votes
    // wait for b2; at NOSTART team 0 is paid
    const three = [e('a1', 0, v(0, early)), e('a2', 0, v(0, early)), e('b1', 1, v(0, early)), e('b2', 1)];
    assert.equal(decide(c({ first_report: early }), three, early + REPORT_WAIT), null);
    assert.deepEqual(decide(c({ first_report: early }), three, S + NOSTART), { win: 0, why: 'votes' });
    // ... b1 says team 1 won, or a draw: b2 has no vote, and nobody of team 1 confirms team 0's
    // win: 2 to 1, and every fee comes back
    for (const b1 of [1, -1]) {
      const split = [e('a1', 0, v(0, early)), e('a2', 0, v(0, early)), e('b1', 1, v(b1, early)), e('b2', 1)];
      assert.deepEqual(decide(c({ first_report: early }), split, S + NOSTART), { win: -1, why: 'split' }, `b1 reports ${b1}`);
    }
    // ... and a missing player never counts for anyone: a2 missing, a1 and b1 say team 0 won, b2
    // says team 1: 2 to 1, one of them of team 1; a 3v3 with a2 and a3 missing: 2 to 2 of those who
    // entered, 'split'
    const own = [e('a1', 0, v(0, early)), e('a2', 0), e('b1', 1, v(0, early)), e('b2', 1, v(1, early))];
    assert.deepEqual(decide(c({ first_report: early }), own, S + NOSTART), { win: 0, why: 'votes' });
    const ownTwo = [e('a1', 0, v(0, early)), e('a2', 0), e('a3', 0), e('b1', 1, v(1, early)), e('b2', 1, v(1, early)), e('b3', 1, v(0, early))];
    assert.deepEqual(decide(c({ first_report: early }), ownTwo, S + NOSTART), { win: -1, why: 'split' }, '2 to 2 of those who entered; a2 and a3 do not make it 4 to 2');
    // a whole team never came: void at NOSTART, whether the two who came reported their win or not
    const nobody = [e('a1', 0, { beat: S + 30 * SEC }), e('a2', 0, { beat: S + 30 * SEC }), e('b1', 1), e('b2', 1)];
    const voted = nobody.map((x) => (x.team === 0 ? { ...x, ...v(0, early) } : x));
    for (const [cc, es] of [[c(), nobody], [c({ first_report: early }), voted]]) {
      assert.equal(decide(cc, es, S + NOSTART - 1), null);
      assert.deepEqual(decide(cc, es, S + NOSTART), { win: -1, why: 'nostart' });
      assert.deepEqual(decide(cc, es, S + MATCH_MAX), { win: -1, why: 'nostart' });
    }
    // two against one (the host may set uneven teams) whose one player never came: the same
    const lone2 = [e('a1', 0, v(0, early)), e('a2', 0, v(0, early)), e('b1', 1)];
    assert.deepEqual(decide(c({ first_report: early }), lone2, S + NOSTART), { win: -1, why: 'nostart' });
    // one of each team never came: the two who did play on past NOSTART and decide: agree ->
    // paid; not -> their own why ('split', 'draw'); nobody reports -> 'noreport' at the deadline;
    // one report and the other gone (no beat for QUIT_WAIT) -> that report decides (R11)
    const half = [e('a1', 0, { beat: S + 30 * SEC }), e('a2', 0), e('b1', 1, { beat: S + 30 * SEC }), e('b2', 1)];
    assert.equal(decide(c(), half, S + NOSTART), null);
    assert.equal(decide(c(), half, S + MATCH_MAX - 1), null);
    assert.deepEqual(decide(c(), half, S + MATCH_MAX), { win: -1, why: 'noreport' });
    const end = S + 12 * MIN;
    const ended = (a1, b1) => [e('a1', 0, v(a1, end)), half[1], e('b1', 1, v(b1, end)), half[3]];
    assert.deepEqual(decide(c({ first_report: end }), ended(0, 0), end), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: end }), ended(1, 1), end), { win: 1, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: end }), ended(0, 1), end), { win: -1, why: 'split' });
    assert.deepEqual(decide(c({ first_report: end }), ended(-1, -1), end), { win: -1, why: 'draw' });
    const oneGone = [e('a1', 0, v(0, end)), half[1], e('b1', 1, { beat: S + 30 * SEC }), half[3]];
    assert.deepEqual(decide(c({ first_report: end }), oneGone, end), { win: 0, why: 'votes' });
    // ... while b1 is still beating, its vote is waited for
    const oneOn = [e('a1', 0, v(0, end)), half[1], e('b1', 1, { beat: end - 10 * SEC }), half[3]];
    assert.equal(decide(c({ first_report: end }), oneOn, end), null);
    // all four never came: 'nostart' (R8)
    assert.deepEqual(decide(c(), [e('a1', 0), e('a2', 0), e('b1', 1), e('b2', 1)], S + NOSTART), { win: -1, why: 'nostart' });
    // 4v4: one missing of the losing team. One or two of his mates report their team's win, the last
    // one the truth: 6 to 1, 5 to 2 of those who entered, team 0 is paid all the same; when all
    // three report their team's win nobody of it confirms the result: every fee comes back
    const team = (lies) => [
      ...[1, 2, 3, 4].map((i) => e(`a${i}`, 0, v(0, early))),
      ...[1, 2, 3].map((i) => e(`b${i}`, 1, v(i <= lies ? 1 : 0, early))),
      e('b4', 1),
    ];
    for (const lies of [0, 1, 2]) assert.deepEqual(decide(c({ first_report: early }), team(lies), S + NOSTART), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), team(3), S + NOSTART), { win: -1, why: 'split' });
    // only the roster counts: a paid player left out at START is no no-show
    const four = [0, 0, 1, 1].map((team, i) => e(`p${i}`, team, { beat: S + (30 + i) * SEC }));
    assert.equal(decide(c(), [...four, e('x', -1, { st: 'refunded', beat: 0 })], S + NOSTART), null);
  });

  test('the online referee: a player who sits in its room has no vote until it reports, or the deadline: the match waits for it unless the votes of the others are enough; its report ends every wait for a player it seated, and in a room of the Unity game for everybody', () => {
    const c = (o = {}) => ch({ started: S, app: 'godot', verdict: null, ...o });
    const D = S + MATCH_MAX;
    const early = S + 10 * SEC;
    const seat = (o = {}) => ({ seat: 1, beat: S + 5 * SEC, ...o });
    // 1v1: b's phone reported its own win before b took his seat; a sits in the room
    const both = [e('a', 0, seat()), e('b', 1, seat(v(1, early)))];
    for (const now of [early, S + NOSTART, D - 1]) assert.equal(decide(c({ first_report: early }), both, now), null);
    // (at the deadline the room is as one whose host never reports: a is there without a report)
    assert.deepEqual(decide(c({ first_report: early }), both, D), { win: -1, why: 'unconfirmed' });
    // ... nor do phone votes that would decide it: two that differ, two that agree, or a draw said by
    // two of the three who came
    for (const [x, y] of [[0, 1], [1, 1], [-1, -1]]) {
      const phones = [e('a', 0, seat(v(x, early))), e('b', 1, seat(v(y, early)))];
      for (const now of [early, S + NOSTART, D - 1]) assert.equal(decide(c({ first_report: early }), phones, now), null, `${x} ${y}`);
    }
    const draw = [e('a1', 0, seat()), e('a2', 0), e('b1', 1, seat(v(-1, early))), e('b2', 1, seat(v(-1, early)))];
    for (const now of [S + NOSTART, D - 1]) assert.equal(decide(c({ first_report: early }), draw, now), null);
    // 2v2, two of side 1 reported early and sit in the room, one of side 0 does, the other never came
    const duo = [e('a1', 0, seat()), e('a2', 0), e('b1', 1, seat(v(1, early))), e('b2', 1, seat(v(1, early)))];
    for (const now of [S + NOSTART, S + NOSTART + MIN, D - 1]) assert.equal(decide(c({ first_report: early }), duo, now), null);
    // ... but the votes of the players who do not sit there decide when they are enough with him
    // counted: more than half of all who are there, one of the other side among them, or a draw
    const off = (side) => v(side, early);
    const fourth = (votes, o = {}) => [e('a1', 0, off(votes[0])), e('a2', 0, off(votes[1])), e('b1', 1, off(votes[2])), e('b2', 1, seat(o))];
    for (const now of [early, S + NOSTART, D - 1]) {
      const says = (es) => decide(c({ first_report: early }), es, now);
      assert.deepEqual(says(fourth([0, 0, 0])), { win: 0, why: 'votes' });
      assert.deepEqual(says(fourth([1, 1, 1])), { win: 1, why: 'votes' });
      assert.deepEqual(says(fourth([-1, -1, -1])), { win: -1, why: 'draw' });
      assert.equal(says(fourth([0, 0, 1])), null, 'two of four');
      assert.equal(says(fourth([0, 1, 1])), null, 'two of four, his own side');
      // (what his phone said before he took the seat is no vote of his any more)
      assert.equal(says(fourth([0, 1, 0], v(0, early))), null, 'the third vote is the seated player\'s');
      assert.equal(says([e('a', 0, off(0)), e('b', 1, seat(v(0, early)))]), null, '1v1: one of two');
      // more than half, all of one side: he is the other side's player who is there
      assert.equal(says([e('a1', 0, off(0)), e('a2', 0, off(0)), e('b', 1, seat())]), null, 'two against one');
      // three mates report, the fourth sits there; the other side came and is gone, or is there
      const four = [1, 2, 3].map((i) => e(`a${i}`, 0, off(0))).concat(e('a4', 0, seat()));
      assert.equal(says([...four, e('b1', 1, { beat: now })]), null);
    }
    const gone = [1, 2, 3].map((i) => e(`a${i}`, 0, off(0))).concat(e('a4', 0, seat()), e('b1', 1, { beat: S + SEC }));
    assert.equal(decide(c({ first_report: early }), gone, S + SEC + QUIT_WAIT), null);
    assert.deepEqual(decide(c({ first_report: early }), gone, S + SEC + QUIT_WAIT + 1), { win: 0, why: 'votes' });
    // the report is in: every seated player's vote is the room's; a2 may still report from his phone,
    // but in a room of the Unity game no phone reports: decided at once
    const done = duo.map((x) => (x.seat ? { ...x, ...v(0, S + 3 * MIN) } : x));
    const at = S + 3 * MIN;
    assert.equal(decide(c({ first_report: early, verdict: 0 }), done, at), null);
    assert.deepEqual(decide(c({ first_report: early, verdict: 0 }), done, S + NOSTART), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early, verdict: 0, app: 'unity' }), done, at), { win: 0, why: 'votes' });
    // a seat taken after the report brings no vote, and nobody waits for one
    const lateSeat = [e('a1', 0, seat(v(0, at))), e('a2', 0, seat(v(0, at))), e('b1', 1, seat(v(0, at))), e('b2', 1, seat({ beat: at }))];
    for (const app of ['godot', 'unity']) assert.deepEqual(decide(c({ first_report: at, verdict: 0, app }), lateSeat, at), { win: 0, why: 'votes' });
    // one side never took a seat: the room of the Unity game is void with its report, whatever it
    // says; in the other the phones of that side may still report, until NOSTART
    for (const verdict of [0, 1, -1]) {
      const alone = [e('a', 0, seat(v(verdict, at))), e('b', 1)];
      assert.deepEqual(decide(c({ first_report: at, verdict, app: 'unity' }), alone, at), { win: -1, why: 'nostart' });
      assert.equal(decide(c({ first_report: at, verdict }), alone, at), null);
      assert.deepEqual(decide(c({ first_report: at, verdict }), alone, S + NOSTART), { win: -1, why: 'nostart' });
    }
    // no result (-1): every fee comes back
    const none = [e('a', 0, seat(v(-1, at))), e('b', 1, seat(v(-1, at)))];
    assert.deepEqual(decide(c({ first_report: at, verdict: -1, app: 'unity' }), none, at), { win: -1, why: 'draw' });
  });
});

// ---- the rule by property -------------------------------------------------------------------------
// The rule of SERVER.txt DECIDING A CHALLENGE for a started match, written a second time from that
// text (not from the code), to hold decide() to it in rooms nobody thought of.
function written(c, entries, now) {
  const reported = (x) => x.vote !== null;
  const roster = entries.filter((x) => x.st === 'in');
  const came = (x) => reported(x) || x.beat > c.started;
  if (now < c.started + NOSTART && !roster.every(came)) return null;
  const sides = [0, 1].map((team) => roster.filter((x) => x.team === team && came(x)));
  if (sides[0].length === 0 || sides[1].length === 0) return { win: -1, why: 'nostart' };
  const inIt = [...sides[0], ...sides[1]];
  const votes = inIt.filter(reported);
  if (votes.length === 0) return now < c.deadline ? null : { win: -1, why: 'noreport' };
  const first = Math.min(...votes.map((x) => x.voted));
  const old = now >= first + REPORT_WAIT;
  const there = (x) => (reported(x) ? !x.cheat : first - x.beat <= BEAT_GAP && (!old || now - x.beat <= BEAT_GAP));
  const present = inIt.filter(there);
  for (const said of [-1, 0, 1]) {
    if (present.filter((x) => x.vote === said).length <= present.length / 2) continue;
    if (said === -1) return { win: -1, why: 'draw' };
    const others = sides[1 - said];
    if (others.some((x) => there(x) && x.vote === said)) return { win: said, why: 'votes' };
    if (others.some(there)) break;
    return others.some((x) => !reported(x) && now - x.beat <= QUIT_WAIT) ? null : { win: said, why: 'votes' };
  }
  if (!present.some((x) => !reported(x))) return { win: -1, why: present.length ? 'split' : 'novotes' };
  return now >= c.deadline && old ? { win: -1, why: 'unconfirmed' } : null;
}

describe('decide() by property (random rooms, seeded)', () => {
  function rnd(seed) {
    let x = seed >>> 0;
    const r = () => {
      x = (x + 0x6d2b79f5) >>> 0;
      let y = x;
      y = Math.imul(y ^ (y >>> 15), y | 1);
      y ^= y + Math.imul(y ^ (y >>> 7), y | 61);
      return ((y ^ (y >>> 14)) >>> 0) / 4294967296;
    };
    r.int = (n) => Math.floor(r() * n);
    r.pick = (a) => a[r.int(a.length)];
    return r;
  }
  const SHAPES = [[1, 1], [2, 2], [4, 4], [2, 1], [1, 2], [3, 3], [4, 3]];
  const D = S + MATCH_MAX;
  // A room of a random shape whose players each entered the match (a beat since START, a report or
  // not, a report with no beat) or, with chance `away`, never came; every time in (S, until].
  function roomAt(r, until, away) {
    const [n0, n1] = r.pick(SHAPES);
    const at = () => S + 1 + r.int(until - S);
    return Array.from({ length: n0 + n1 }, (_, i) => {
      const team = i < n0 ? 0 : 1;
      if (r() < away) return e(`p${i}`, team);
      if (r() < 0.45) return e(`p${i}`, team, { beat: at() });
      const voted = at();
      return e(`p${i}`, team, { beat: r() < 0.2 ? S : Math.max(at(), voted), vote: r.pick([0, 1, -1]), voted, cheat: r() < 0.1 ? 1 : 0 });
    });
  }
  const hasV = (x) => x.vote !== null;
  const firstOf = (es) => {
    const times = es.filter(hasV).map((x) => x.voted);
    return times.length ? Math.min(...times) : 0;
  };
  const roomOf = (es) => ch({ started: S, first_report: firstOf(es) });
  const pay = (d, team) => (d.win === team ? 1 : d.win === -1 ? 0 : -1);
  const swap = (es, x, o) => es.map((y) => (y === x ? { ...y, ...o } : y));

  test('a match every roster player entered is decided exactly as SERVER.txt says, at any moment', () => {
    const r = rnd(9);
    const seen = {};
    for (let i = 0; i < 6000; i++) {
      const until = S + 1 + r.int(MATCH_MAX + 10 * MIN);
      const es = roomAt(r, until, 0);
      const now = until + r.int(r.pick([3, 8]) * MIN);
      const got = decide(roomOf(es), es, now);
      assert.deepEqual(got, written(roomOf(es), es, now), JSON.stringify({ es, now }));
      const k = got === null ? 'wait' : got.win === -1 ? got.why : 'paid';
      seen[k] = (seen[k] ?? 0) + 1;
    }
    for (const k of ['wait', 'paid', 'draw', 'split', 'novotes', 'noreport', 'unconfirmed']) assert.ok(seen[k] > 5, `${k}: ${JSON.stringify(seen)}`);
  });

  test("a match some roster player never entered waits until NOSTART after START; from then on it is void, 'nostart', when nobody of one side entered it, and else decided exactly as SERVER.txt says by the players who entered (the absent have no vote and never void it)", () => {
    const r = rnd(19);
    const seen = { wait: 0, nostart: 0, votes: 0, paid: 0 };
    for (let i = 0; i < 6000; i++) {
      const until = S + 1 + r.int(MATCH_MAX + 10 * MIN);
      const es = roomAt(r, until, r.pick([0.35, 0.7, 1]));
      const now = until + r.int(8 * MIN);
      const away = (x) => !hasV(x) && x.beat <= S;
      if (!es.some(away)) continue;
      const got = decide(roomOf(es), es, now);
      const info = JSON.stringify({ es, now });
      assert.deepEqual(got, written(roomOf(es), es, now), info);
      if (now < S + NOSTART) {
        assert.equal(got, null, info);
        seen.wait++;
      } else if ([0, 1].some((team) => es.every((x) => x.team !== team || away(x)))) {
        assert.deepEqual(got, { win: -1, why: 'nostart' }, info);
        seen.nostart++;
      } else {
        // the same without the absent players: they change nothing
        const came = es.filter((x) => !away(x));
        assert.deepEqual(got, decide(roomOf(came), came, now), info);
        seen.votes++;
        if (got && got.win !== -1) seen.paid++;
      }
    }
    assert.ok(seen.wait > 100 && seen.nostart > 1000 && seen.votes > 500 && seen.paid > 40, JSON.stringify(seen));
  });

  test('players of the losing side who never enter the match cannot void it while a mate of theirs did and the others report truly, in every room shape: the reports wait until NOSTART, then the winners are paid; a side nobody of which came is void', () => {
    const r = rnd(11);
    let whole = 0;
    for (let i = 0; i < 2000; i++) {
      const [n0, n1] = r.pick(SHAPES);
      const truth = r.pick([0, 1]);
      const losers = Array.from({ length: n0 + n1 }, (_, k) => k).filter((k) => (k < n0 ? 0 : 1) !== truth);
      const away = new Set(r() < 0.3 ? losers : losers.filter(() => r() < 0.5));
      if (away.size === 0) away.add(r.pick(losers));
      const es = Array.from({ length: n0 + n1 }, (_, k) => {
        const team = k < n0 ? 0 : 1;
        return away.has(k) ? e(`p${k}`, team) : e(`p${k}`, team, v(truth, S + 1 + r.int(NOSTART - 1)));
      });
      const info = JSON.stringify({ n0, n1, es });
      assert.equal(decide(roomOf(es), es, S + NOSTART - 1), null, info);
      const now = S + NOSTART + r.int(MATCH_MAX);
      const want = away.size === losers.length ? { win: -1, why: 'nostart' } : { win: truth, why: 'votes' };
      assert.deepEqual(decide(roomOf(es), es, now), want, `${info} at ${now - S}`);
      if (away.size === losers.length) whole++;
    }
    assert.ok(whole > 300 && whole < 1700, `${whole} rooms without a whole side`);
  });

  test('no side is ever paid without a vote of the other side while a player of it is there or may come back, nor when nobody of it came; and every room is decided QUIT_WAIT after the deadline', () => {
    const r = rnd(23);
    const seen = { agreed: 0, alone: 0, back: 0 };
    for (let i = 0; i < 12000; i++) {
      const until = S + 1 + r.int(MATCH_MAX + 10 * MIN);
      let es = roomAt(r, until, r.pick([0, 0, 0.3]));
      // two rooms in three: one side says it won, or says nothing at all
      const own = r.int(3);
      if (own < 2) es = es.map((x) => (x.team === own && hasV(x) ? { ...x, vote: own } : x));
      const now = until + r.int(8 * MIN);
      const d = decide(roomOf(es), es, now);
      const info = JSON.stringify({ es, now, d });
      const last = Math.max(S + MATCH_MAX, ...es.map((x) => x.beat)) + QUIT_WAIT + 1;
      assert.notEqual(decide(roomOf(es), es, last), null, info);
      if (d === null) continue;
      if (d.win === -1) {
        seen.back++;
        continue;
      }
      const other = es.filter((x) => x.team !== d.win);
      assert.ok(other.some((x) => hasV(x) || x.beat > S), info);
      if (other.some((x) => x.vote === d.win && !x.cheat)) seen.agreed++;
      else {
        assert.ok(other.every((x) => (hasV(x) ? x.cheat : x.beat < now - QUIT_WAIT)), info);
        seen.alone++;
      }
    }
    assert.ok(seen.agreed > 500 && seen.alone > 100 && seen.back > 1000, JSON.stringify(seen));
  });

  test('a player seated in the online referee\'s room that has not reported is decided as one who is there without a report; from the deadline on what his phone said before counts', () => {
    const r = rnd(29);
    const seen = { wait: 0, paid: 0, back: 0, late: 0 };
    for (let i = 0; i < 12000; i++) {
      const until = S + 1 + r.int(MATCH_MAX + 4 * MIN);
      const truth = r.pick([0, 1, -1]);
      const es = roomAt(r, until, r.pick([0, 0.2])).map((x) => {
        const y = hasV(x) && r() < 0.6 ? { ...x, vote: truth } : x; // (rooms that agree more often than by chance)
        return r() < 0.3 ? { ...y, seat: 1, beat: Math.max(y.beat, S + 1 + r.int(until - S)) } : y;
      });
      if (!es.some((x) => x.seat)) continue;
      const now = until + r.int(4 * MIN);
      const c = roomOf(es);
      const there = es.map((x) => (x.seat && (now < D || !hasV(x)) ? { ...x, seat: 0, vote: null, voted: 0, cheat: 0, beat: now } : { ...x, seat: 0 }));
      const got = decide(c, es, now);
      assert.deepEqual(got, decide(c, there, now), JSON.stringify({ es, now }));
      if (now >= D) seen.late++;
      else seen[got === null ? 'wait' : got.win === -1 ? 'back' : 'paid']++;
    }
    for (const k of Object.keys(seen)) assert.ok(seen[k] > 100, JSON.stringify(seen));
  });

  test('hiding never pays a player more than playing on would have: at the end, than his report for his own team or staying in the match without a report', () => {
    const r = rnd(13);
    let n = 0;
    for (let i = 0; i < 6000; i++) {
      const es = roomAt(r, D, 0.35);
      const away = es.filter((x) => !hasV(x) && x.beat <= S);
      if (away.length === 0) continue;
      const x = r.pick(away);
      const end = D + QUIT_WAIT + 1 + r.int(5 * MIN);
      const tv = S + 1 + r.int(MATCH_MAX);
      const worlds = [es, swap(es, x, { beat: tv, vote: x.team, voted: tv }), swap(es, x, { beat: end })];
      const [hide, vote, stay] = worlds.map((w) => decide(roomOf(w), w, end));
      for (const d of [hide, vote, stay]) assert.notEqual(d, null, 'at the end every room is decided');
      assert.ok(pay(hide, x.team) <= Math.max(pay(vote, x.team), pay(stay, x.team)), JSON.stringify({ es, x, tv, end, hide, vote, stay }));
      n++;
    }
    assert.ok(n > 3000, `${n} rooms with a missing player`);
  });

  test('...and whenever it decides earlier: a win for his team only where his report for it wins too; a refund only where playing on could not make his team lose', () => {
    const r = rnd(17);
    let decided = 0;
    for (let i = 0; i < 6000; i++) {
      const now = S + NOSTART + r.int(MATCH_MAX - NOSTART);
      const es = roomAt(r, now, 0.35);
      const away = es.filter((x) => !hasV(x) && x.beat <= S);
      if (away.length === 0) continue;
      const x = r.pick(away);
      const hide = decide(roomOf(es), es, now);
      if (hide === null) continue;
      decided++;
      const first = firstOf(es);
      const tv = first > 0 ? first + r.int(now - first + 1) : now;
      const voteW = swap(es, x, { beat: tv, vote: x.team, voted: tv });
      const stayW = swap(es, x, { beat: now });
      const vote = decide(roomOf(voteW), voteW, now);
      const stay = decide(roomOf(stayW), stayW, now);
      const loss = (d) => d !== null && pay(d, x.team) < 0;
      const info = JSON.stringify({ es, x, now, tv, hide, vote, stay });
      if (pay(hide, x.team) > 0) assert.ok(vote !== null && pay(vote, x.team) > 0, info);
      if (pay(hide, x.team) === 0) assert.ok(!(loss(vote) && loss(stay)), info);
    }
    assert.ok(decided > 1000, `${decided} rooms decided early`);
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

  test('the loser left mid-match (stopped beating): the winner is paid on its own report, once the loser\'s last beat is more than QUIT_WAIT old', async () => {
    for (const wait of [false, true]) {
      clock.set(T0);
      const env = makeEnv();
      const [a, b] = await players(env, 2);
      const tid = await challenge(env, a, [b], { fee: 10 });
      await startWith(env, a, tid, [[a, 0], [b, 1]]);
      for (let i = 0; i < (wait ? 6 : 14); i++) {
        clock.add(30 * SEC);
        await beat(env, a, tid);
        if (i < 2) await beat(env, b, tid); // b stops beating after a minute
      }
      const r = await report(env, a, tid, 0);
      if (wait) {
        // three minutes in: b may still come back
        assert.deepEqual([r.body.settled, r.body.coins], [false, 190]);
        clock.set(T0 + MIN + QUIT_WAIT);
        assert.equal((await get(env, a, `/v1/t/${tid}`)).body.t.state, 'started');
        clock.add(1);
        assert.deepEqual((await get(env, a, `/v1/t/${tid}`)).body.t.outcome.winners, [a.id]);
      } else {
        // seven minutes in: he is gone, the report pays at once
        assert.deepEqual([r.body.settled, r.body.outcome.winners, r.body.coins], [true, [a.id], 210]);
      }
      assert.deepEqual([coins(env, a), coins(env, b)], [210, 190]);
      audit(env);
    }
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
    // all four entered the match (a report waits for a roster player who has not: MONEY_AUTO R9)
    clock.add(30 * SEC);
    for (const p of ps) await beat(env, p, tid2);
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
    // they entered the match (a match nobody entered ends sooner: rooms_auto.test.mjs R8)
    clock.add(30 * SEC);
    await beat(env, a, tid);
    await beat(env, b, tid);
    clock.set(T0 + MATCH_MAX - SEC);
    await sweep(env);
    assert.equal(state(env, tid).state, 'started');
    clock.add(SEC);
    await sweep(env);
    assert.deepEqual([state(env, tid).state, JSON.parse(state(env, tid).outcome).why, coins(env, a), coins(env, b)], ['refunded', 'noreport', 200, 200]);
    audit(env);
  });

  test('timeouts: started past MATCH_MAX with one report and nobody else around: that report decides (the other entered the match and left it: R11)', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 30 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    clock.add(30 * SEC);
    await beat(env, a, tid); // a entered the match, then left it (no beat after this one)
    await beat(env, b, tid);
    clock.set(T0 + MATCH_MAX - 30 * SEC);
    await beat(env, b, tid);
    await report(env, b, tid, 1);
    assert.equal(state(env, tid).state, 'done');
    assert.deepEqual([coins(env, a), coins(env, b)], [170, 230]);
    audit(env);
  });

  test('a roster player who never entered the match (no beat since START, no report) and the other one plays and reports: nobody of one side came, every fee comes back (MONEY_AUTO R9)', async () => {
    for (const first of ['beat', 'report']) {
      clock.set(T0);
      const env = makeEnv();
      const [a, b] = await players(env, 2);
      const tid = await challenge(env, a, [b], { fee: 30 });
      await startWith(env, a, tid, [[a, 0], [b, 1]]);
      clock.add(MATCH_MAX - 30 * SEC);
      // b's first call comes long after NOSTART (nothing read the room meanwhile); a never came:
      // that call itself ends the match
      if (first === 'beat') assert.equal((await beat(env, b, tid)).body.state, 'refunded');
      const r = await report(env, b, tid, 1);
      assert.deepEqual([r.status, r.body.settled, r.body.outcome.win_team, r.body.outcome.why, r.body.coins], [200, true, -1, 'nostart', 200], first);
      assert.deepEqual([state(env, tid).state, coins(env, a), coins(env, b)], ['refunded', 200, 200]);
      audit(env);
    }
  });
});
