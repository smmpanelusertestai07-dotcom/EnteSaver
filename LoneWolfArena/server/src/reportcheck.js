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
//   ban_points      strong points of the pooled flags at or above: the verdict is a ban
//   clear_points    points of the pooled flags at or below: the verdict is clear
//   leave {last_n, min, clear_max}
//                   QUITTING: his last last_n refereed matches, at least min of them, left at most
//                   clear_max times: clear (never a ban)
//   reveal_h        hours before a reporter reads the outcome
//   day_max         reports taken a day for the whole game (0: none, reports paused)
// }
import { FLAG } from '../match/src/core/anticheat.js';

export const DAY_MAX = 500;      // reports a day for the whole game when REPORT_RULES has none
export const POOL_DAYS = 14;     // the pool looks back this many days at most

const num = (v, lo, hi) => typeof v === 'number' && Number.isFinite(v) && v >= lo && v <= hi;
const int = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
const obj = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);
const KINDS = ['R', 'S', 'H', 'A'];

/** A share [a, b] (a of b events), never below one match's flag: [a, b] when it is at least the FLAG's. */
function poolShare(v, kind) {
  if (!Array.isArray(v) || v.length !== 2 || !int(v[1], 1, 1e6) || !int(v[0], 0, v[1])) return null;
  const [fa, fb] = FLAG[kind].share;
  return v[0] * fb >= fa * v[1] ? [v[0], v[1]] : [fa, fb];
}

/** The checked rules, or the name of the first field that is not usable. */
function checked(j) {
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
  for (const [k, lo, hi] of [['min_age_h', 0, 8760], ['rep_min', 0, 1], ['recheck_h', 0, 720], ['clear_points', 0, 100], ['reveal_h', 0, 720]]) {
    field(k, num(j[k], lo, hi));
    r[k] = j[k];
  }
  field('ban_points', num(j.ban_points, 0, 100) && j.ban_points > 0);
  r.ban_points = j.ban_points;
  const p = j.rep_prior;
  field('rep_prior', Array.isArray(p) && p.length === 2 && num(p[0], 0, 1000) && num(p[1], 0, 1000) && p[0] + p[1] > 0);
  r.rep_prior = [p[0], p[1]];
  field('min_events', obj(j.min_events));
  r.min_events = {};
  for (const K of KINDS) {
    const k = K.toLowerCase();
    field('min_events', int(j.min_events[k], 0, 1e6));
    r.min_events[k] = Math.max(j.min_events[k], FLAG[K].n);
  }
  field('pool', obj(j.pool));
  r.pool = {};
  for (const K of KINDS) {
    r.pool[K] = poolShare(j.pool[K], K);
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
 * name; '' when the secret is missing or auto is not true). Never throws.
 */
export function rulesOf(text) {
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
    return Object.freeze({ ...checked(j), auto: true, day_max, bad: '' });
  } catch (e) {
    return Object.freeze({ auto: false, shadow: true, day_max, bad: e.message });
  }
}

let memo = null; // [text, rules]: a secret does not change while an isolate lives

/** The rules of this text, worked out once per isolate (an unusable field is logged once, by name only). */
export function parseRules(text) {
  if (memo && memo[0] === text) return memo[1];
  const rules = rulesOf(text);
  if (rules.bad) console.error(`wa-api: REPORT_RULES is not used (${rules.bad}): every report waits for the owner`);
  memo = [text, rules];
  return rules;
}
