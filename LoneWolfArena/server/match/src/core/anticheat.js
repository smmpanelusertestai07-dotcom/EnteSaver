// The automatic anti-cheat's account rules (design/MATCH_SERVER.txt, ANTI-CHEAT b and c): a match's
// aim flags from its measures (measures.js), the account's two scores, the ban ladder and the
// breaker. Pure functions: wa-api applies them when a host reports (it keeps the tables), and
// both hosts and the tests read the same numbers. Nobody clicks anything.
//
// THE HIDDEN NUMBERS (server README.txt): FLAG, SCORE and the breaker's numbers below are only the
// code's own. wa-api (and wa-admin, which shows the flags) take them from the optional Worker secret
// AC_RULES (JSON; never in wrangler.toml [vars]: the repository is public) where it has them: each
// key optional; a key missing, not a number or out of its range keeps the code's value (acRulesOf).
//
// AC_RULES {                                                     range           (the code's own)
//   FLAG {R, S, H, A: {n, share: [a, b]}}   n: at least half the code's n, at most 1000; share:
//                                           whole a of b, b <= 1000, a / b from 1/2 to 1
//   SCORE {DECAY, LOW, BAN}                 DECAY 0.5 .. 0.95 (0.8), LOW 1 .. 30 (3),
//                                           BAN 7 .. 30 (9: one match, 6 strong points at most,
//                                           never bans alone)
//   BREAKER {ACCOUNTS, ANY_ACCOUNTS, WINDOW_S, OFF_S, MIN_AGE_D, MIN_MATCHES}
//                                           ACCOUNTS 5 .. 1000 (20), ANY_ACCOUNTS 50 .. 100000
//                                           (100), WINDOW_S 600 .. 86400 (3600), OFF_S 3600 ..
//                                           604800 (86400), MIN_AGE_D 0 .. 60 (3), MIN_MATCHES
//                                           0 .. 1000 (1)
// }
// BAN.DAYS (the ban ladder) is public on purpose: the Privacy Notice states it.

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
  // the breaker: more than ACCOUNTS established accounts (made MIN_AGE_D days ago or more, with
  // MIN_MATCHES refereed matches or more), or more than ANY_ACCOUNTS accounts of any age, banned for
  // one reason within WINDOW_S seconds lift those bans and make that reason kick only for OFF_S
  // seconds (a broken build, not cheaters). Accounts made to trip it (a burst of new accounts, each
  // banned for one bad message) count only past ANY_ACCOUNTS; a broken build at a launch, when every
  // account is new, still trips it there.
  ACCOUNTS: 20,
  ANY_ACCOUNTS: 100,
  WINDOW_S: 3600,
  OFF_S: 86400,
  MIN_AGE_D: 3,
  MIN_MATCHES: 1,
};

// the reasons an automatic ban can have: the kicks of ANTI-CHEAT b, and AIM (c)
export const REASONS = ['BAD_MESSAGE', 'TOO_BIG', 'FLOOD', 'IMPOSSIBLE', 'AIM'];

const share = (pair, rule) => {
  const [n, k] = Array.isArray(pair) ? pair : [0, 0];
  const [a, b] = rule.share;
  return Number.isInteger(n) && Number.isInteger(k) && n >= rule.n && k * b >= n * a ? 1 : 0;
};

/** The match's flags (0 / 1 each) from its measures {r, s, h, a: [events, of them]}; missing: 0. flag: FLAG or AC_RULES'. */
export function flagsOf(m, flag = FLAG) {
  return {
    R: share(m?.r, flag.R),
    S: share(m?.s, flag.S),
    H: share(m?.h, flag.H),
    A: share(m?.a, flag.A),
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
export function scoreMatch(prev, flags, played, score = SCORE) {
  const t0 = Number.isFinite(prev?.t) ? prev.t : 0;
  const k0 = Number.isFinite(prev?.k) ? prev.k : 0;
  const points = pointsOf(flags);
  if (!played && points === 0) return { t: t0, k: k0, low: t0 >= score.LOW, ban: false, changed: false };
  const t = round6(score.DECAY * t0 + points);
  let k = round6(score.DECAY * k0 + strongOf(flags));
  const ban = k >= score.BAN;
  if (ban) k = 0;
  return { t, k, low: t >= score.LOW, ban, changed: true };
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

/**
 * True when the accounts banned for one reason within WINDOW_S trip the breaker: `established`
 * of them established (MIN_AGE_D, MIN_MATCHES), `any` of them in all. b: BAN or AC_RULES' BREAKER.
 */
export const breakerTrips = (established, any = established, b = BAN) => established > b.ACCOUNTS || any > b.ANY_ACCOUNTS;

// ------------------------------------------------------------ AC_RULES (THE HIDDEN NUMBERS)

const num = (v, lo, hi, whole) => typeof v === 'number' && Number.isFinite(v) && v >= lo && v <= hi && (!whole || Number.isInteger(v));
const isObj = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const SCORE_KEYS = [['DECAY', 0.5, 0.95, false], ['LOW', 1, 30, false], ['BAN', 7, 30, false]];
const BREAKER_KEYS = [
  ['ACCOUNTS', 5, 1000, true], ['ANY_ACCOUNTS', 50, 100000, true], ['WINDOW_S', 600, 86400, true],
  ['OFF_S', 3600, 604800, true], ['MIN_AGE_D', 0, 60, false], ['MIN_MATCHES', 0, 1000, true],
];
const BREAKER = Object.freeze(Object.fromEntries(BREAKER_KEYS.map(([k]) => [k, BAN[k]])));

/** The code's own numbers (wa-api and wa-admin without AC_RULES). */
export const AC_DEFAULTS = Object.freeze({ FLAG, SCORE, BREAKER, ignored: Object.freeze([]) });

function flagOf(v, kind, ignored) {
  const d = FLAG[kind];
  if (v === undefined) return d;
  if (!isObj(v)) {
    ignored.push(`FLAG.${kind}`);
    return d;
  }
  let n = d.n;
  if (v.n !== undefined) {
    if (num(v.n, Math.ceil(d.n / 2), 1000, true)) n = v.n;
    else ignored.push(`FLAG.${kind}.n`);
  }
  let sh = d.share;
  if (v.share !== undefined) {
    const p = v.share;
    if (Array.isArray(p) && p.length === 2 && num(p[1], 1, 1000, true) && num(p[0], 1, p[1], true) && 2 * p[0] >= p[1]) sh = [p[0], p[1]];
    else ignored.push(`FLAG.${kind}.share`);
  }
  for (const k of Object.keys(v)) if (k !== 'n' && k !== 'share') ignored.push(`FLAG.${kind}.${k}`);
  return Object.freeze({ n, share: Object.freeze(sh) });
}

function numbersOf(v, name, keys, dflt, ignored) {
  if (v === undefined) return dflt;
  if (!isObj(v)) {
    ignored.push(name);
    return dflt;
  }
  const out = { ...dflt };
  for (const [k, lo, hi, whole] of keys) {
    if (v[k] === undefined) continue;
    if (num(v[k], lo, hi, whole)) out[k] = v[k];
    else ignored.push(`${name}.${k}`);
  }
  for (const k of Object.keys(v)) if (!keys.some(([x]) => x === k)) ignored.push(`${name}.${k}`);
  return Object.freeze(out);
}

/**
 * AC_RULES as wa-api and wa-admin use it: {FLAG, SCORE, BREAKER, ignored: the names of the keys not
 * used ('json' when the text is not a JSON object)}. Never throws; missing text: the defaults.
 */
export function acRulesOf(text) {
  if (text === undefined || text === null || text === '') return AC_DEFAULTS;
  let j = null;
  if (typeof text === 'string' && text.length <= 4096) {
    try {
      j = JSON.parse(text);
    } catch {
      j = null;
    }
  }
  if (!isObj(j)) return Object.freeze({ ...AC_DEFAULTS, ignored: Object.freeze(['json']) });
  const ignored = [];
  let flag = FLAG;
  if (j.FLAG !== undefined && !isObj(j.FLAG)) ignored.push('FLAG');
  else if (isObj(j.FLAG)) {
    flag = Object.freeze(Object.fromEntries(['R', 'S', 'H', 'A'].map((k) => [k, flagOf(j.FLAG[k], k, ignored)])));
    for (const k of Object.keys(j.FLAG)) if (!['R', 'S', 'H', 'A'].includes(k)) ignored.push(`FLAG.${k}`);
  }
  const score = numbersOf(j.SCORE, 'SCORE', SCORE_KEYS, SCORE, ignored);
  const breaker = numbersOf(j.BREAKER, 'BREAKER', BREAKER_KEYS, BREAKER, ignored);
  for (const k of Object.keys(j)) if (!['FLAG', 'SCORE', 'BREAKER'].includes(k)) ignored.push(k);
  return Object.freeze({ FLAG: flag, SCORE: score, BREAKER: breaker, ignored: Object.freeze(ignored) });
}

let memo = null; // [text, rules]: a secret does not change while an isolate lives

/**
 * acRulesOf, worked out once per text; the keys not used are logged once, by name only (never a
 * value), with the host's log (src/core has no console of its own).
 */
export function acRules(text, log = () => {}) {
  if (memo && memo[0] === text) return memo[1];
  const r = acRulesOf(text);
  if (r.ignored.length) log(`AC_RULES: ${r.ignored.join(', ')} not used (the code's own values instead)`);
  memo = [text, r];
  return r;
}

/** Whether a ban {level, until} still holds at unix second now (until 0: for good). */
export const banHolds = (b, now) => !!b && b.level > 0 && (b.until === 0 || b.until > now);
