// REPORT A PLAYER's automatic part (README.txt REPORTS): the numbers it works with. They come from
// the wa-api secret REPORT_RULES (JSON) and from nowhere else: none of them is in the repo. Without
// the secret, or with anything in it missing, out of range or unreadable, nothing is automatic
// (auto false): every report waits for the owner. Only day_max, the day's cap for the whole game,
// is read on its own (its default below when missing).
//
// REPORT_RULES {
//   auto            true: the server may decide CHEATING and QUITTING reports with its match data
//   shadow          true (also when missing): the check runs and the admin panel shows what it would
//                   do, but every report waits for the owner
//   window_d        days in which a reported player's distinct weighted reporters are counted
//   trigger         weighted reporters needed before an automatic ban (at least 2)
//   min_age_h, min_matches, rep_min, rep_prior [p0, p1]
//                   what a reporter needs for weight 1: account age (hours), refereed matches, and
//                   his record (src/reports.js weightOf)
//   recheck_h       hours a reported player's stored check is used before a new one
//   days, last_n    the pool: his last last_n refereed matches within days (at most POOL_DAYS)
//   min_matches_t   fewer pooled matches: no data
//   min_events {r, s, h, a}, pool {R, S, H, A: [a, b]}
//                   per kind, the events a pooled flag needs and the share [a, b] of them; never
//                   looser than one match's flag (anticheat.js FLAG: smaller values are raised to it)
//   ban_points      strong points of the pooled flags at or above: the verdict is a ban. R and S
//                   are the strong flags, 3 points each: 3 bans on one of them, 6 only on both
//                   (more than 6 would never ban: refused, as anything over 0 to 6)
//   clear_points    points of the pooled flags (R and S 3 each, H and A 1 each: 8 at most) at or
//                   below: the verdict is clear; below ban_points and below 8 (else refused: a
//                   value that clears a pool a ban needs, or every pool, is a mistake)
//   leave {last_n, min, clear_max}
//                   QUITTING: his last last_n refereed matches, at least min of them, left at most
//                   clear_max times: clear (never a ban)
//   reveal_h        hours before a reporter reads the outcome
//   day_max         reports taken a day for the whole game (0: none, reports paused); its last
//                   fifth only from reporters who played (src/reports.js THE RESERVE)
// }
import { FLAG, pointsOf, strongOf } from '../match/src/core/anticheat.js';

export const DAY_MAX = 500;      // reports a day for the whole game when REPORT_RULES has none
export const POOL_DAYS = 14;     // the pool looks back this many days at most...
export const POOL_ROWS = 2000;   // ... over the newest 2,000 match rows of that window at most
const DAY = 24 * 3600 * 1000;

const num = (v, lo, hi) => typeof v === 'number' && Number.isFinite(v) && v >= lo && v <= hi;
const ALL = { R: 1, S: 1, H: 1, A: 1 };
const STRONG_MAX = strongOf(ALL);   // 6: both strong flags
const POINTS_MAX = pointsOf(ALL);   // 8: every flag
const int = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
const obj = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const KINDS = ['R', 'S', 'H', 'A'];

/**
 * A share [a, b] (a of b events), never below one match's flag: [a, b] when it is at least the flag's.
 * flag: the live one (FLAG, or the secret AC_RULES' over it: anticheat.js acRules).
 */
function poolShare(v, kind, flag = FLAG) {
  if (!Array.isArray(v) || v.length !== 2 || !int(v[1], 1, 1e6) || !int(v[0], 0, v[1])) return null;
  const [fa, fb] = flag[kind].share;
  return v[0] * fb >= fa * v[1] ? [v[0], v[1]] : [fa, fb];
}

/** The checked rules, or the name of the first field that is not usable. */
function checked(j, flag) {
  const r = {};
  const field = (name, ok) => {
    if (!ok) throw new Error(name);
  };
  field('shadow', j.shadow === undefined || typeof j.shadow === 'boolean');
  r.shadow = j.shadow !== false;
  for (const [k, lo, hi] of [['window_d', 1, 90], ['trigger', 2, 1000], ['min_matches', 0, 1e6], ['days', 1, POOL_DAYS], ['last_n', 1, 500], ['min_matches_t', 1, 500]]) {
    field(k, int(j[k], lo, hi));
    r[k] = j[k];
  }
  for (const [k, lo, hi] of [['min_age_h', 0, 8760], ['rep_min', 0, 1], ['recheck_h', 0, 720], ['reveal_h', 0, 720]]) {
    field(k, num(j[k], lo, hi));
    r[k] = j[k];
  }
  field('ban_points', num(j.ban_points, 0, STRONG_MAX) && j.ban_points > 0);
  r.ban_points = j.ban_points;
  field('clear_points', num(j.clear_points, 0, POINTS_MAX) && j.clear_points < Math.min(j.ban_points, POINTS_MAX));
  r.clear_points = j.clear_points;
  const p = j.rep_prior;
  field('rep_prior', Array.isArray(p) && p.length === 2 && num(p[0], 0, 1000) && num(p[1], 0, 1000) && p[0] + p[1] > 0);
  r.rep_prior = [p[0], p[1]];
  field('min_events', obj(j.min_events));
  r.min_events = {};
  for (const K of KINDS) {
    const k = K.toLowerCase();
    field('min_events', int(j.min_events[k], 0, 1e6));
    r.min_events[k] = Math.max(j.min_events[k], flag[K].n);
  }
  field('pool', obj(j.pool));
  r.pool = {};
  for (const K of KINDS) {
    r.pool[K] = poolShare(j.pool[K], K, flag);
    field('pool', r.pool[K] !== null);
  }
  const l = j.leave;
  field('leave', obj(l) && int(l.last_n, 1, 500) && int(l.min, 1, l.last_n) && int(l.clear_max, 0, 500));
  r.leave = { last_n: l.last_n, min: l.min, clear_max: l.clear_max };
  return r;
}

/**
 * REPORT_RULES as the server uses it: {auto, shadow, day_max, ...the numbers above}, or {auto:
 * false, shadow: true, day_max, bad} when nothing is automatic (bad: the first unusable field's
 * name; '' when the secret is missing or auto is not true). Never throws. flag: one match's flag as
 * the referee counts it (FLAG, or AC_RULES' over it), which a pooled flag is never looser than.
 */
export function rulesOf(text, flag = FLAG) {
  let j = null;
  if (typeof text === 'string' && text.length <= 5120) {
    try {
      j = JSON.parse(text);
    } catch {
      j = null;
    }
  }
  if (!obj(j)) return Object.freeze({ auto: false, shadow: true, day_max: DAY_MAX, bad: typeof text === 'string' && text !== '' ? 'json' : '' });
  const day_max = int(j.day_max, 0, 1e6) ? j.day_max : DAY_MAX;
  if (j.auto !== true) return Object.freeze({ auto: false, shadow: true, day_max, bad: j.auto === undefined || j.auto === false ? '' : 'auto' });
  try {
    return Object.freeze({ ...checked(j, flag), auto: true, day_max, bad: '' });
  } catch (e) {
    return Object.freeze({ auto: false, shadow: true, day_max, bad: e.message });
  }
}

let memo = null; // [text, flag, rules]: a secret does not change while an isolate lives

/** The rules of this text, worked out once per isolate (an unusable field is logged once, by name only). */
export function parseRules(text, flag = FLAG) {
  if (memo && memo[0] === text && memo[1] === flag) return memo[2];
  const rules = rulesOf(text, flag);
  if (rules.bad) console.error(`wa-api: REPORT_RULES is not used (${rules.bad}): every report waits for the owner`);
  memo = [text, flag, rules];
  return rules;
}

// ------------------------------------------------------------ the pooled check

// A player's own rows of his newest refereed matches (match_results): per match its aim measures
// and whether he left. ONE query: the subquery reads at most POOL_ROWS of the newest rows after
// ?2 (index match_results_at); the outer query keeps the rows that hold his id as text (instr)
// before json_each parses any of them (rows are up to 256 KB, and the database runs one query at
// a time). A row that holds his id and is not valid JSON fails the query: the check then fails.
export const POOL_SQL = `SELECT m.room, m.at,
  json_extract(p.value, '$.measures.r[0]') AS rn, json_extract(p.value, '$.measures.r[1]') AS rk,
  json_extract(p.value, '$.measures.s[0]') AS sn, json_extract(p.value, '$.measures.s[1]') AS sk,
  json_extract(p.value, '$.measures.h[0]') AS hn, json_extract(p.value, '$.measures.h[1]') AS hk,
  json_extract(p.value, '$.measures.a[0]') AS an, json_extract(p.value, '$.measures.a[1]') AS ak,
  json_extract(p.value, '$.joined') AS joined, json_extract(p.value, '$.left') AS quit
FROM (SELECT room, row, at FROM match_results WHERE at > ?2 ORDER BY at DESC LIMIT ?3) m, json_each(m.row, '$.players') p
WHERE instr(m.row, ?1) > 0 AND json_extract(p.value, '$.account') = ?1
ORDER BY m.at DESC LIMIT ?4`;

const count = (v) => (Number.isInteger(v) && v >= 0 ? v : 0);
const pair = (n, k) => [count(n), Math.min(count(k), count(n))];

/**
 * The player's last `lastN` refereed matches that ended after `sinceMs` and within `days` days of
 * nowMs (at most POOL_DAYS), newest first: [{room, at, r, s, h, a: [events, of them], left}]
 * (left: he left the match or never came into it). Needs no secret (the admin panel shows them).
 */
export async function matchesOf(db, account, lastN, days, nowMs, sinceMs = 0) {
  const from = Math.max(sinceMs, nowMs - Math.min(days, POOL_DAYS) * DAY);
  const rows = await db.prepare(POOL_SQL).bind(account, from, POOL_ROWS, lastN).all();
  return rows.results.map((x) => ({
    room: x.room, at: x.at, r: pair(x.rn, x.rk), s: pair(x.sn, x.sk), h: pair(x.hn, x.hk), a: pair(x.an, x.ak), left: x.quit === 1 || x.joined !== 1,
  }));
}

/** The sums of those matches: {matches, r, s, h, a: [events, of them], left: how many he left}. */
export function sumOf(list) {
  const out = { matches: list.length, r: [0, 0], s: [0, 0], h: [0, 0], a: [0, 0], left: 0 };
  for (const m of list) {
    for (const k of ['r', 's', 'h', 'a']) {
      out[k][0] += m[k][0];
      out[k][1] += m[k][1];
    }
    if (m.left) out.left++;
  }
  return out;
}

/** The pool of the check (rules.last_n matches within rules.days, after sinceMs: the cut). */
export async function poolOf(db, account, rules, nowMs, sinceMs = 0) {
  return sumOf(await matchesOf(db, account, rules.last_n, rules.days, nowMs, sinceMs));
}

/**
 * The verdict on a pool: {verdict, flags}. A pooled flag per kind: at least min_events of its
 * events and their share at least pool[KIND] (never looser than one match's flag: rulesOf).
 *   nodata  fewer than min_matches_t matches, or too few aim events (R, S) to clear anyone
 *   ban     strong points of the flags at or above ban_points
 *   clear   points of the flags at or below clear_points
 *   unsure  anything between
 */
export function verdictOf(pool, rules) {
  const flags = {};
  for (const K of ['R', 'S', 'H', 'A']) {
    const [n, k] = pool[K.toLowerCase()];
    const [a, b] = rules.pool[K];
    flags[K] = n >= rules.min_events[K.toLowerCase()] && k * b >= n * a ? 1 : 0;
  }
  if (pool.matches < rules.min_matches_t) return { verdict: 'nodata', flags };
  if (strongOf(flags) >= rules.ban_points) return { verdict: 'ban', flags };
  if (pool.r[0] < rules.min_events.r || pool.s[0] < rules.min_events.s) return { verdict: 'nodata', flags };
  if (pointsOf(flags) <= rules.clear_points) return { verdict: 'clear', flags };
  return { verdict: 'unsure', flags };
}
