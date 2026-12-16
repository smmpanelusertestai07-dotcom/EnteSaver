// The automatic anti-cheat's account rules (design/MATCH_SERVER.txt, ANTI-CHEAT b and c): a match's
// aim flags from its measures (measures.js), the account's two scores, the ban ladder and the
// breaker. Pure functions: wa-api applies them when a host reports (it keeps the tables), and
// both hosts and the tests read the same numbers. Nobody clicks anything.

export const FLAG = {
  // a flag needs at least n events of its kind in the match and this share of them (n x share,
  // compared in whole numbers so the edge is exact)
  R: { n: 5, share: [3, 5] },      // encounters with a hit: 60 % under 150 ms
  S: { n: 10, share: [1, 2] },     // hits: 50 % snaps
  H: { n: 15, share: [7, 10] },    // hits: 70 % headshots without the drag headshot
  A: { n: 20, share: [17, 20] },   // shots at more than 40 m: 85 % hits
};

export const SCORE = {
  DECAY: 0.8,
  LOW: 3,                          // trust t at or above: the low-trust pool
  BAN: 9,                          // strong k at or above: a ban, and k starts again from 0
};

export const BAN = {
  DAYS: [1, 7],                    // the first automatic ban, the second; any later one is for good
  // the breaker: more than ACCOUNTS accounts banned for one reason within WINDOW_S seconds lifts
  // those bans and makes that reason kick only for OFF_S seconds (a broken build, not cheaters)
  ACCOUNTS: 20,
  WINDOW_S: 3600,
  OFF_S: 86400,
};

// the reasons an automatic ban can have: the kicks of ANTI-CHEAT b, and AIM (c)
export const REASONS = ['BAD_MESSAGE', 'TOO_BIG', 'FLOOD', 'IMPOSSIBLE', 'AIM'];

const share = (pair, rule) => {
  const [n, k] = Array.isArray(pair) ? pair : [0, 0];
  const [a, b] = rule.share;
  return Number.isInteger(n) && Number.isInteger(k) && n >= rule.n && k * b >= n * a ? 1 : 0;
};

/** The match's flags (0 / 1 each) from its measures {r, s, h, a: [events, of them]}; missing: 0. */
export function flagsOf(m) {
  return {
    R: share(m?.r, FLAG.R),
    S: share(m?.s, FLAG.S),
    H: share(m?.h, FLAG.H),
    A: share(m?.a, FLAG.A),
  };
}

export const pointsOf = (f) => 3 * f.R + 3 * f.S + f.H + f.A;
export const strongOf = (f) => 3 * f.R + 3 * f.S;
const round6 = (x) => Math.round(x * 1e6) / 1e6;

/**
 * The account's scores after one match: prev {t, k} (a new account: 0, 0), flags of that match,
 * played = the match ended (not VOID) with the account still in it. A match without a flag that
 * was not played changes nothing (quitting or voided matches do not wash a score clean); a
 * flagged one always counts. -> {t, k, low, ban, changed}: ban = this match gives a ban (k had
 * reached BAN; it starts again from 0); low = the account plays in the low-trust pool now.
 */
export function scoreMatch(prev, flags, played) {
  const t0 = Number.isFinite(prev?.t) ? prev.t : 0;
  const k0 = Number.isFinite(prev?.k) ? prev.k : 0;
  const points = pointsOf(flags);
  if (!played && points === 0) return { t: t0, k: k0, low: t0 >= SCORE.LOW, ban: false, changed: false };
  const t = round6(SCORE.DECAY * t0 + points);
  let k = round6(SCORE.DECAY * k0 + strongOf(flags));
  const ban = k >= SCORE.BAN;
  if (ban) k = 0;
  return { t, k, low: t >= SCORE.LOW, ban, changed: true };
}

/**
 * The next automatic ban of an account that has `earlier` bans already (bans the breaker lifted
 * do not count), at unix second now: {level (1, 2, 3...), until (unix s; 0: for good)}.
 */
export function nextBan(earlier, now) {
  const level = Math.max(0, earlier | 0) + 1;
  const days = BAN.DAYS[level - 1];
  return { level, until: days ? Math.floor(now) + days * 86400 : 0 };
}

/** True when `accounts` different accounts banned for one reason within WINDOW_S trip the breaker. */
export const breakerTrips = (accounts) => accounts > BAN.ACCOUNTS;

/** Whether a ban {level, until} still holds at unix second now (until 0: for good). */
export const banHolds = (b, now) => !!b && b.level > 0 && (b.until === 0 || b.until > now);
