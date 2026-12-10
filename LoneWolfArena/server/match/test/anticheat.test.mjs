// The automatic anti-cheat's account rules (src/core/anticheat.js, design ANTI-CHEAT b and c): each
// flag's edge, the two scores and their edges, the ban ladder, the breaker, and profiles over many
// matches: a very good honest player is never banned (at worst it plays in the low-trust pool), a
// program is banned within a few matches, and its bans escalate to for good.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { FLAG, SCORE, BAN, flagsOf, pointsOf, scoreMatch, nextBan, breakerTrips, banHolds } from '../src/core/anticheat.js';

test('flags: each one at its edge (enough events, and the share reached exactly)', () => {
  const R = (n, k) => flagsOf({ r: [n, k] }).R;
  assert.equal(R(5, 3), 1, '3 of 5 is 60 %');
  assert.equal(R(5, 2), 0);
  assert.equal(R(4, 4), 0, 'fewer than 5 encounters with a hit');
  assert.equal(R(10, 6), 1);
  assert.equal(R(10, 5), 0);
  const S = (n, k) => flagsOf({ s: [n, k] }).S;
  assert.equal(S(10, 5), 1);
  assert.equal(S(10, 4), 0);
  assert.equal(S(9, 9), 0);
  const H = (n, k) => flagsOf({ h: [n, k] }).H;
  assert.equal(H(20, 14), 1, '70 %');
  assert.equal(H(20, 13), 0);
  assert.equal(H(15, 11), 1);
  assert.equal(H(15, 10), 0);
  assert.equal(H(14, 14), 0);
  const A = (n, k) => flagsOf({ a: [n, k] }).A;
  assert.equal(A(20, 17), 1, '85 %');
  assert.equal(A(20, 16), 0);
  assert.equal(A(19, 19), 0);
  assert.equal(A(40, 34), 1);
  assert.equal(A(40, 33), 0);
  // missing or malformed measures: no flag
  assert.deepEqual(flagsOf(undefined), { R: 0, S: 0, H: 0, A: 0 });
  assert.deepEqual(flagsOf({ r: [5.5, 5], s: 'x', h: [null, 1], a: [] }), { R: 0, S: 0, H: 0, A: 0 });
  assert.equal(FLAG.R.n, 5);
});

test('points: R and S weigh 3, H and A 1', () => {
  assert.equal(pointsOf({ R: 1, S: 1, H: 1, A: 1 }), 8);
  assert.equal(pointsOf({ R: 0, S: 0, H: 1, A: 1 }), 2);
});

const NONE = { R: 0, S: 0, H: 0, A: 0 };
const F = (o) => ({ ...NONE, ...o });

test('trust t: the low-trust pool at 3 and over, and back under 3', () => {
  let s = scoreMatch({ t: 0, k: 0 }, F({ R: 1 }), true);
  assert.deepEqual([s.t, s.low, s.ban], [3, true, false], 'one R flag: 3, low trust at once');
  s = scoreMatch(s, NONE, true);
  assert.deepEqual([s.t, s.low], [2.4, false], 'one clean match after it');
  s = scoreMatch({ t: 0, k: 0 }, F({ H: 1, A: 1 }), true);
  assert.deepEqual([s.t, s.low], [2, false], 'headshots and range alone in one match: not yet');
  s = scoreMatch(s, F({ H: 1 }), true);
  assert.deepEqual([s.t, s.low], [2.6, false]);
  s = scoreMatch(s, F({ H: 1 }), true);
  assert.deepEqual([s.t, s.low], [3.08, true]);
  // the edge exactly: 3.75 x 0.8 = 3 (kept to 6 places, so no float rounding decides it)
  assert.equal(scoreMatch({ t: 3.75, k: 0 }, NONE, true).low, true);
  assert.equal(scoreMatch({ t: 3.749999, k: 0 }, NONE, true).low, false);
  // two R flags, then 3 clean matches to get under 3 (5.4, 4.32, 3.456, 2.7648)
  let t = { t: 0, k: 0 };
  t = scoreMatch(t, F({ R: 1 }), true);
  t = scoreMatch(t, F({ R: 1 }), true);
  const seen = [];
  for (let i = 0; i < 3; i++) { t = scoreMatch(t, NONE, true); seen.push(t.low); }
  assert.deepEqual(seen, [true, true, false]);
});

test('strong k: a ban at 9 and over (R or S in 5 matches in a row, or both in 2), then k from 0', () => {
  let s = { t: 0, k: 0 };
  const ks = [];
  for (let i = 0; i < 5; i++) {
    s = scoreMatch(s, F({ R: 1 }), true);
    ks.push(s.ban ? 'BAN' : s.k);
  }
  assert.deepEqual(ks, [3, 5.4, 7.32, 8.856, 'BAN']);
  assert.equal(s.k, 0);
  assert.ok(s.low, 'still in the low-trust pool after the ban');
  s = { t: 0, k: 0 };
  s = scoreMatch(s, F({ R: 1, S: 1 }), true);
  assert.equal(s.k, 6);
  s = scoreMatch(s, F({ R: 1, S: 1 }), true);
  assert.equal(s.ban, true);
  // just under: R in 4 matches, one clean, then R again: 8.856 -> 7.0848 -> 8.66784, no ban
  s = { t: 0, k: 0 };
  for (let i = 0; i < 4; i++) s = scoreMatch(s, F({ S: 1 }), true);
  s = scoreMatch(s, NONE, true);
  s = scoreMatch(s, F({ S: 1 }), true);
  assert.equal(s.ban, false);
  assert.ok(s.k > 8.6 && s.k < 9);
  // the edge exactly: k 7.5 then R: 9 -> a ban
  assert.equal(scoreMatch({ t: 0, k: 7.5 }, F({ R: 1 }), true).ban, true);
  assert.equal(scoreMatch({ t: 0, k: 7.499999 }, F({ R: 1 }), true).ban, false);
  // headshots and range never move k
  s = { t: 0, k: 0 };
  for (let i = 0; i < 50; i++) s = scoreMatch(s, F({ H: 1, A: 1 }), true);
  assert.equal(s.k, 0);
  assert.ok(Math.abs(s.t - 10) < 1e-3 && s.low, 't settles at 10');
});

test('a match not played (VOID, or left) washes nothing clean, but a flag in it still counts', () => {
  const s = { t: 5, k: 7.5 };
  assert.deepEqual(scoreMatch(s, NONE, false), { t: 5, k: 7.5, low: true, ban: false, changed: false });
  const f = scoreMatch(s, F({ S: 1 }), false);
  assert.equal(f.ban, true);
  assert.equal(scoreMatch(undefined, NONE, true).t, 0, 'a new account');
});

test('the ban ladder: 1 day, 7 days, then for good; bans of both kinds count together', () => {
  const now = 1_800_000_000;
  assert.deepEqual(nextBan(0, now), { level: 1, until: now + 86400 });
  assert.deepEqual(nextBan(1, now), { level: 2, until: now + 7 * 86400 });
  assert.deepEqual(nextBan(2, now), { level: 3, until: 0 });
  assert.deepEqual(nextBan(9, now), { level: 10, until: 0 });
  assert.equal(banHolds({ level: 1, until: now + 1 }, now), true);
  assert.equal(banHolds({ level: 1, until: now }, now), false, 'over at its second');
  assert.equal(banHolds({ level: 3, until: 0 }, now), true);
  assert.equal(banHolds({ level: 0, until: 0 }, now), false, 'a kick the breaker let through is no ban');
  assert.deepEqual(BAN.DAYS, [1, 7]);
});

test('the breaker: more than 20 accounts banned for one reason within an hour', () => {
  assert.equal(breakerTrips(20), false);
  assert.equal(breakerTrips(21), true);
  assert.equal(BAN.WINDOW_S, 3600);
  assert.equal(BAN.OFF_S, 86400);
});

/** A seeded random source (the profiles are the same on every run). */
function rng(seed) {
  let s = seed >>> 0;
  return () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let t = s;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const binom = (r, n, p) => { let k = 0; for (let i = 0; i < n; i++) if (r() < p) k++; return k; };
const between = (r, a, b) => a + Math.floor(r() * (b - a + 1));

/**
 * One match of a profile: its measures. pFast: the share of its reactions under 150 ms; pSnap: of
 * its hits, snaps; pHead: free headshots; pRange: hits at range.
 */
function match(r, p) {
  const enc = between(r, 2, 14), hits = between(r, 6, 60), range = between(r, 0, 40);
  return {
    r: [enc, binom(r, enc, p.pFast)], s: [hits, binom(r, hits, p.pSnap)],
    h: [hits, binom(r, hits, p.pHead)], a: [range, binom(r, range, p.pRange)],
  };
}

function career(p, matches, seed, played = () => true) {
  const r = rng(seed);
  let s = { t: 0, k: 0 }, bans = 0, low = 0, firstBan = -1;
  for (let i = 0; i < matches; i++) {
    s = scoreMatch(s, flagsOf(match(r, p)), played(i, r));
    if (s.low) low++;
    if (s.ban) { bans++; if (firstBan < 0) firstBan = i + 1; }
  }
  return { bans, low, firstBan, last: s };
}

// The very good honest player, made worse than any we measured on purpose (the room's scripted
// human, measures_room.test.mjs, has no reaction under 150 ms and no snap at all): 1 in 5 of its
// encounters "under 150 ms" (an enemy running into a spray), 1 in 10 of its hits snaps (lucky
// flicks), 80 % headshots, 95 % at range.
const HONEST = { pFast: 0.2, pSnap: 0.1, pHead: 0.8, pRange: 0.95 };

test('a very good honest player over 200 matches (and 20 other careers of it): never banned', () => {
  for (let seed = 1; seed <= 21; seed++) {
    const c = career(HONEST, 200, seed);
    assert.equal(c.bans, 0, `career ${seed}: banned`);
    assert.ok(c.last.k < SCORE.BAN);
  }
  // headshots and range accuracy like that do put it in the low-trust pool (as the design says)
  assert.ok(career(HONEST, 200, 1).low > 100);
  // an ordinary good player is not even that
  assert.equal(career({ pFast: 0.05, pSnap: 0.02, pHead: 0.45, pRange: 0.7 }, 200, 3).low, 0);
});

test('a laggy honest phone (late ticks, stalls) measures the same: its view time is its own screen', () => {
  // the stalls change none of the counts (measures_room.test.mjs plays one); its profile is HONEST's
  for (let seed = 30; seed < 35; seed++) assert.equal(career(HONEST, 200, seed).bans, 0);
});

test('a program (an aimbot: fast reactions and snaps) is banned within a few matches, and for good soon after', () => {
  const BOT = { pFast: 0.9, pSnap: 0.8, pHead: 0.9, pRange: 0.99 };
  const c = career(BOT, 10, 7);
  assert.ok(c.firstBan > 0 && c.firstBan <= 3, `first ban after ${c.firstBan} matches`);
  // the bans' levels: the ladder (each ban the account's next level)
  const r = rng(8);
  let s = { t: 0, k: 0 }, earlier = 0;
  const levels = [];
  for (let i = 0; i < 12 && levels.length < 3; i++) {
    s = scoreMatch(s, flagsOf(match(r, BOT)), true);
    if (s.ban) levels.push(nextBan(earlier++, 1_800_000_000));
  }
  assert.deepEqual(levels.map((b) => b.level), [1, 2, 3]);
  assert.equal(levels[2].until, 0);
  // a quieter program (reactions only, and some matches with too few encounters to flag) still
  // gets there: a match without the flag only slows k down
  for (let seed = 9; seed < 19; seed++) {
    const slow = career({ pFast: 0.8, pSnap: 0, pHead: 0.3, pRange: 0.5 }, 25, seed);
    assert.ok(slow.firstBan > 0 && slow.firstBan <= 25, `seed ${seed}: first ban after ${slow.firstBan}`);
    assert.ok(slow.low >= 20, `seed ${seed}: in the low-trust pool ${slow.low} of 25 matches`);
  }
  // quitting its matches does not clean a program's score
  const quitter = career(BOT, 10, 7, () => false);
  assert.ok(quitter.firstBan > 0 && quitter.firstBan <= 3);
});
