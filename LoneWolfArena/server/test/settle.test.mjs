// The result rule (SERVER.txt, DECIDING A CHALLENGE): first as a pure function, then through the
// API with real money moving.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { BEAT_GAP, MATCH_MAX, NOSTART, OPEN_MAX, REPORT_WAIT } from '../src/config.js';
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
    // still beating at the deadline and never reporting: refund, not the early reporter's win; the
    // why says the result was never confirmed ('unconfirmed'), not that the players disagreed
    assert.deepEqual(decide(c, beating(S + MATCH_MAX), S + MATCH_MAX), { win: -1, why: 'unconfirmed' });
    // (both reported and disagree: 'split', at the deadline too)
    const both = [e('a', 0, v(0, early)), e('b', 1, v(1, early + MIN))];
    assert.deepEqual(decide(c, both, S + MATCH_MAX), { win: -1, why: 'split' });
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

  test('nobody entered the match (no beat since START, no report): refund NOSTART after START (MONEY_AUTO R8)', () => {
    const c = ch({ started: S }); // START set every roster beat to S
    const es = [e('a', 0), e('b', 1)];
    assert.equal(decide(c, es, S + NOSTART - 1), null);
    assert.deepEqual(decide(c, es, S + NOSTART), { win: -1, why: 'nostart' });
    // one beat since START: not 'nostart' any more (b entered the match: the votes of those who
    // entered decide, R9 below, and there is none yet), as with a beat from every roster player
    const one = [e('a', 0), e('b', 1, { beat: S + 30 * SEC })];
    assert.equal(decide(c, one, S + NOSTART), null);
    assert.deepEqual(decide(c, one, S + MATCH_MAX), { win: -1, why: 'noreport' });
    const both = [e('a', 0, { beat: S + 40 * SEC }), e('b', 1, { beat: S + 30 * SEC })];
    assert.equal(decide(c, both, S + NOSTART), null);
    assert.deepEqual(decide(c, both, S + MATCH_MAX), { win: -1, why: 'noreport' });
    // a report (without a beat) is a played match: here a entered and left it (R11), the votes decide
    assert.deepEqual(
      decide(ch({ started: S, first_report: S + NOSTART }), [e('a', 0, { beat: S + 30 * SEC }), e('b', 1, v(1, S + NOSTART, { beat: S }))], S + NOSTART),
      { win: 1, why: 'votes' },
    );
    // a challenge without a START time (as decide() is given one by older callers): no NOSTART rule
    assert.equal(decide(ch(), es, S + NOSTART), null);
  });

  test('a roster player who never entered the match (no beat since START, no report): reports wait until NOSTART after START; then the votes of the players who entered decide, the missing one has no vote, and only a match nobody entered is void (MONEY_AUTO R9 as the owner decided it, Option A)', () => {
    const c = (o = {}) => ch({ started: S, ...o });
    const early = S + MIN;
    // 1v1: a played and reports its win a minute in; b never entered the match (no beat of it
    // reached the server, no report)
    const lone = [e('a', 0, v(0, early)), e('b', 1)];
    for (const now of [early, early + REPORT_WAIT, S + NOSTART - 1]) {
      assert.equal(decide(c({ first_report: early }), lone, now), null, 'the report waits: b has NOSTART to load the match');
    }
    assert.deepEqual(decide(c({ first_report: early }), lone, S + NOSTART), { win: 0, why: 'votes' }, 'the one who entered wins: no refund for b');
    assert.deepEqual(decide(c({ first_report: early }), lone, S + MATCH_MAX), { win: 0, why: 'votes' }, 'and so on, to the deadline');
    // the same whichever side entered, and however fresh the report is at NOSTART
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0), e('b', 1, v(1, early))], S + NOSTART), { win: 1, why: 'votes' });
    const late = S + NOSTART - 10 * SEC;
    assert.deepEqual(decide(c({ first_report: late }), [e('a', 0, v(0, late)), e('b', 1)], S + NOSTART), { win: 0, why: 'votes' });
    // the report of the one who entered decides alone, whatever it says: the other side's win, a
    // draw, or no vote at all (its own Guard ended its match: a cheat report)
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(1, early)), e('b', 1)], S + NOSTART), { win: 1, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(-1, early)), e('b', 1)], S + NOSTART), { win: -1, why: 'draw' });
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early, { cheat: 1 })), e('b', 1)], S + NOSTART), { win: -1, why: 'novotes' });
    // the one who entered never reports: nothing at NOSTART; 'noreport' at the deadline, as in a
    // match both entered and nobody reported (R12)
    const silent = [e('a', 0, { beat: S + 30 * SEC }), e('b', 1)];
    assert.equal(decide(c(), silent, S + NOSTART), null);
    assert.equal(decide(c(), silent, S + MATCH_MAX - 1), null);
    assert.deepEqual(decide(c(), silent, S + MATCH_MAX), { win: -1, why: 'noreport' });
    // neither entered: void at NOSTART, everybody refunded, 'nostart' (R8)
    assert.equal(decide(c(), [e('a', 0), e('b', 1)], S + NOSTART - 1), null);
    assert.deepEqual(decide(c(), [e('a', 0), e('b', 1)], S + NOSTART), { win: -1, why: 'nostart' });
    // b comes before NOSTART: a beat (b is still playing: its vote is waited for) ...
    const came = (bo) => [e('a', 0, v(0, early)), e('b', 1, { beat: early + 30 * SEC, ...bo })];
    assert.equal(decide(c({ first_report: early }), came(), early + 30 * SEC), null);
    assert.deepEqual(decide(c({ first_report: early }), came(v(0, early + MIN)), early + MIN), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), came(v(1, early + MIN)), early + MIN), { win: -1, why: 'split' });
    // ... its first beat a second before NOSTART: b is in the match all the same; its vote is
    // waited for while it beats, and once its last beat is BEAT_GAP old a's report decides (R11)
    const justIn = [e('a', 0, v(0, early)), e('b', 1, { beat: S + NOSTART - SEC })];
    assert.equal(decide(c({ first_report: early }), justIn, S + NOSTART), null);
    assert.equal(decide(c({ first_report: early }), justIn, S + NOSTART - SEC + BEAT_GAP), null);
    assert.deepEqual(decide(c({ first_report: early }), justIn, S + NOSTART - SEC + BEAT_GAP + 1), { win: 0, why: 'votes' });
    // ... or a report with no beat at all: the usual votes decide at once
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early)), e('b', 1, v(0, early + MIN, { beat: S }))], early + MIN), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early)), e('b', 1, v(1, early + MIN, { beat: S }))], early + MIN), { win: -1, why: 'split' });
    // a cheat report is a report too: that player entered the match (its vote is dropped)
    assert.deepEqual(decide(c({ first_report: early }), [e('a', 0, v(0, early)), e('b', 1, v(1, early, { beat: S, cheat: 1 }))], early), { win: 0, why: 'votes' });
    // a player who beat once and left the match entered it: it loses by the votes (R11), also
    // when the first report comes after NOSTART
    const left = [e('a', 0, v(0, S + 3 * MIN)), e('b', 1, { beat: S + 30 * SEC })];
    assert.deepEqual(decide(c({ first_report: S + 3 * MIN }), left, S + 3 * MIN), { win: 0, why: 'votes' });
    const lateLeft = [e('a', 0, v(0, S + NOSTART + MIN)), e('b', 1, { beat: S + 30 * SEC })];
    assert.deepEqual(decide(c({ first_report: S + NOSTART + MIN }), lateLeft, S + NOSTART + MIN), { win: 0, why: 'votes' });
    // 2v2: three agree that team 0 won (b1 of team 1 too), b2 never came. Before NOSTART the votes
    // wait for b2; at NOSTART team 0 is paid
    const three = [e('a1', 0, v(0, early)), e('a2', 0, v(0, early)), e('b1', 1, v(0, early)), e('b2', 1)];
    assert.equal(decide(c({ first_report: early }), three, early + REPORT_WAIT), null);
    assert.deepEqual(decide(c({ first_report: early }), three, S + NOSTART), { win: 0, why: 'votes' });
    // ... b1 says team 1 won, or a draw: b2 has no vote, so 2 to 1 of those who entered and team 0
    // is paid (the rule before the owner's decision counted b2 for team 1: 2 to 2, void)
    for (const b1 of [1, -1]) {
      const split = [e('a1', 0, v(0, early)), e('a2', 0, v(0, early)), e('b1', 1, v(b1, early)), e('b2', 1)];
      assert.deepEqual(decide(c({ first_report: early }), split, S + NOSTART), { win: 0, why: 'votes' }, `b1 reports ${b1}`);
    }
    // ... and a missing player never counts for anyone: a2 missing, a1 and b1 say team 0 won, b2
    // says team 1: 2 to 1; a 3v3 with a2 and a3 missing: 2 to 2 of those who entered, 'split'
    const own = [e('a1', 0, v(0, early)), e('a2', 0), e('b1', 1, v(0, early)), e('b2', 1, v(1, early))];
    assert.deepEqual(decide(c({ first_report: early }), own, S + NOSTART), { win: 0, why: 'votes' });
    const ownTwo = [e('a1', 0, v(0, early)), e('a2', 0), e('a3', 0), e('b1', 1, v(1, early)), e('b2', 1, v(1, early)), e('b3', 1, v(0, early))];
    assert.deepEqual(decide(c({ first_report: early }), ownTwo, S + NOSTART), { win: -1, why: 'split' }, '2 to 2 of those who entered; a2 and a3 do not make it 4 to 2');
    // a whole team never came: the reports of the two who came decide (their team's win at
    // NOSTART: the absent team's fees are not refunded); with no report, nothing at NOSTART and
    // 'noreport' at the deadline, as in 1v1
    const gone = [e('a1', 0, { beat: S + 30 * SEC }), e('a2', 0, { beat: S + 30 * SEC }), e('b1', 1), e('b2', 1)];
    assert.equal(decide(c(), gone, S + NOSTART), null);
    assert.deepEqual(decide(c(), gone, S + MATCH_MAX), { win: -1, why: 'noreport' });
    const goneVoted = gone.map((x) => (x.team === 0 ? { ...x, ...v(0, early) } : x));
    assert.equal(decide(c({ first_report: early }), goneVoted, S + NOSTART - 1), null);
    assert.deepEqual(decide(c({ first_report: early }), goneVoted, S + NOSTART), { win: 0, why: 'votes' });
    // two against one (the host may set uneven teams) whose one player never came: the two who
    // played decide
    const lone2 = [e('a1', 0, v(0, early)), e('a2', 0, v(0, early)), e('b1', 1)];
    assert.deepEqual(decide(c({ first_report: early }), lone2, S + NOSTART), { win: 0, why: 'votes' });
    // one of each team never came: the two who did play on past NOSTART and decide: agree ->
    // paid; not -> their own why ('split', 'draw'); nobody reports -> 'noreport' at the deadline;
    // one report and the other gone (no beat near it) -> that report decides (R11)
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
    // 4v4: one missing of the losing team, two or three of his teammates report their team's win:
    // 5 to 2, 4 to 3 of those who entered, team 0 is paid all the same
    const team = (lies) => [
      ...[1, 2, 3, 4].map((i) => e(`a${i}`, 0, v(0, early))),
      ...[1, 2, 3].map((i) => e(`b${i}`, 1, v(i <= lies ? 1 : 0, early))),
      e('b4', 1),
    ];
    assert.deepEqual(decide(c({ first_report: early }), team(2), S + NOSTART), { win: 0, why: 'votes' });
    assert.deepEqual(decide(c({ first_report: early }), team(3), S + NOSTART), { win: 0, why: 'votes' });
    // only the roster counts: a paid player left out at START is no no-show
    const four = [0, 0, 1, 1].map((team, i) => e(`p${i}`, team, { beat: S + (30 + i) * SEC }));
    assert.equal(decide(c(), [...four, e('x', -1, { st: 'refunded', beat: 0 })], S + NOSTART), null);
  });
});

// ---- R9 by property -------------------------------------------------------------------------------
// The rule as it is live: src/settle.js decide as it was before MONEY_AUTO R8 and R9 (at the start of
// the money2 lane), kept to show what the owner's Option A is. A match every roster player entered
// is decided exactly as by it at any moment, and from NOSTART after START so is every match some
// roster player entered (one who never entered has no vote there either). One why has a new name,
// the decision is the same (review, 11 Dec 2026): the refund at the deadline while a present player
// never reported, 'split' in the live rule ("players did not agree on the result", which is not what
// happened), is 'unconfirmed' ("the result was not confirmed"). `named` false: the live names.
function liveRule(c, entries, now, named = true) {
  if (c.state === 'open') return now >= c.deadline ? { win: -1, why: 'timeout' } : null;
  if (c.state !== 'started') return null;
  const has = (x) => x.vote !== null && x.vote !== undefined;
  const roster = entries.filter((x) => x.st === 'in');
  const reports = roster.filter(has);
  if (reports.length === 0) return now >= c.deadline ? { win: -1, why: 'noreport' } : null;
  const first = c.first_report > 0 ? c.first_report : Math.min(...reports.map((x) => x.voted));
  const fresh = now - first < REPORT_WAIT;
  const fewReported = 2 * reports.length <= roster.length;
  const present = [];
  for (const x of roster) {
    if (has(x)) {
      if (!x.cheat) present.push(x);
    } else if (x.beat >= first - BEAT_GAP && (fresh || (fewReported && x.beat >= now - BEAT_GAP))) {
      present.push(x);
    }
  }
  const votes = new Map([[0, 0], [1, 0], [-1, 0]]);
  for (const x of present) if (has(x)) votes.set(x.vote, votes.get(x.vote) + 1);
  for (const [side, n] of votes) {
    if (2 * n > present.length) return side === -1 ? { win: -1, why: 'draw' } : { win: side, why: 'votes' };
  }
  if (present.every(has) || (now >= c.deadline && !fresh)) {
    if (named && !present.every(has)) return { win: -1, why: 'unconfirmed' };
    return { win: -1, why: present.length > 0 ? 'split' : 'novotes' };
  }
  return null;
}

describe('decide(): R9 by property (random rooms, seeded)', () => {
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

  test('a match every roster player entered is decided exactly as by the live rule, at any moment; only the why of its deadline refund with a present player who never reported is renamed', () => {
    const r = rnd(9);
    let renamed = 0;
    for (let i = 0; i < 4000; i++) {
      const until = S + 1 + r.int(MATCH_MAX + 10 * MIN);
      const es = roomAt(r, until, 0);
      const now = until + r.int(3 * MIN);
      const got = decide(roomOf(es), es, now);
      const info = JSON.stringify({ es, now });
      assert.deepEqual(got, liveRule(roomOf(es), es, now), info);
      // against the live names: the same decision, and 'unconfirmed' only where the live rule said 'split'
      const live = liveRule(roomOf(es), es, now, false);
      if (got && got.why === 'unconfirmed') {
        assert.deepEqual(live, { win: -1, why: 'split' }, info);
        assert.ok(now >= S + MATCH_MAX, info);
        renamed++;
      } else {
        assert.deepEqual(got, live, info);
      }
    }
    assert.ok(renamed > 5, `${renamed} deadline refunds with a present player who never reported`);
  });

  test("Option A: a match some roster player never entered waits until NOSTART after START; from then on it is decided exactly as by the live rule when anybody entered (the absent have no vote and never void it), and it is void, 'nostart', when nobody did", () => {
    const r = rnd(19);
    const seen = { wait: 0, nostart: 0, live: 0, paid: 0 };
    for (let i = 0; i < 6000; i++) {
      const until = S + 1 + r.int(MATCH_MAX + 10 * MIN);
      const es = roomAt(r, until, r.pick([0.35, 0.7, 1]));
      const now = until + r.int(3 * MIN);
      const away = es.filter((x) => !hasV(x) && x.beat <= S).length;
      if (away === 0) continue;
      const got = decide(roomOf(es), es, now);
      const info = JSON.stringify({ es, now });
      if (now < S + NOSTART) {
        assert.equal(got, null, info);
        seen.wait++;
      } else if (away === es.length) {
        assert.deepEqual(got, { win: -1, why: 'nostart' }, info);
        seen.nostart++;
      } else {
        assert.deepEqual(got, liveRule(roomOf(es), es, now), info);
        seen.live++;
        if (got && got.win !== -1) seen.paid++;
      }
    }
    assert.ok(seen.wait > 100 && seen.nostart > 300 && seen.live > 1000 && seen.paid > 300, JSON.stringify(seen));
  });

  test('players of the losing side who never enter the match (one of them, some, or a whole team) cannot void it when the others report truly, in every room shape, 1v1 too: their reports wait until NOSTART, then the winners are paid', () => {
    const r = rnd(11);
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
      assert.deepEqual(decide(roomOf(es), es, now), { win: truth, why: 'votes' }, `${info} at ${now - S}`);
    }
  });

  test('hiding never pays a player more than playing on would have: at the end, than his report for his own team or staying in the match without a report', () => {
    const r = rnd(13);
    let n = 0;
    for (let i = 0; i < 6000; i++) {
      const es = roomAt(r, D, 0.35);
      const away = es.filter((x) => !hasV(x) && x.beat <= S);
      if (away.length === 0) continue;
      const x = r.pick(away);
      const end = D + REPORT_WAIT + r.int(5 * MIN);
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

  test('a roster player who never entered the match (no beat since START, no report) and the other one reports: that report decides (MONEY_AUTO R9 as the owner decided it, Option A: the live rule this test held before STEP 4 made such a match void)', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 30 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    clock.add(MATCH_MAX - 30 * SEC);
    // b's first beat comes long after NOSTART (b entered the match then); a never came, and has
    // no vote: nothing to decide before b's report, then b's report alone
    assert.equal((await beat(env, b, tid)).body.state, 'started');
    const r = await report(env, b, tid, 1);
    assert.deepEqual([r.status, r.body.settled, r.body.outcome.win_team, r.body.outcome.why, r.body.coins], [200, true, 1, 'votes', 230]);
    assert.deepEqual([state(env, tid).state, coins(env, a), coins(env, b)], ['done', 170, 230]);
    audit(env);
  });
});
