// THE HIDDEN NUMBERS of wa-api's request limits (README.txt THE HIDDEN NUMBERS): the optional Worker
// secret API_LIMITS, JSON. Each key is optional: a key that is missing, not a whole number or out of
// its range keeps config.js's own value (the numbers in the public repository, which a wa-api
// without the secret uses). Never in wrangler.toml [vars]: the repository is public.
//
// API_LIMITS {                                                          range        (config.js)
//   RATE                  signed calls per account in RATE_WINDOW_S      20 .. 6000   (RATE 60)
//   RATE_WINDOW_S         seconds                                       10 .. 3600   (RATE_WINDOW 60)
//   NEW_ACCOUNTS_PER_IP   new accounts per IP and IST day                5 .. 100000  (20)
// }
// The Godot game calls this wa-api too: a value under the public one is stricter for every phone,
// so check the games' busiest minute (and carrier NAT: many phones share one IP) before setting one.
import { acRules } from '../match/src/core/anticheat.js';
import { NEW_ACCOUNTS_PER_IP, RATE, RATE_WINDOW } from './config.js';

const KEYS = [['RATE', 20, 6000], ['RATE_WINDOW_S', 10, 3600], ['NEW_ACCOUNTS_PER_IP', 5, 100000]];

/** config.js's own numbers (RATE_WINDOW in ms). */
export const API_DEFAULTS = Object.freeze({ RATE, RATE_WINDOW, NEW_ACCOUNTS_PER_IP, ignored: Object.freeze([]) });

/** API_LIMITS as wa-api uses it: {RATE, RATE_WINDOW (ms), NEW_ACCOUNTS_PER_IP, ignored: names}. Never throws. */
export function apiLimitsOf(text) {
  if (text === undefined || text === null || text === '') return API_DEFAULTS;
  let j = null;
  if (typeof text === 'string' && text.length <= 1024) {
    try {
      j = JSON.parse(text);
    } catch {
      j = null;
    }
  }
  if (j === null || typeof j !== 'object' || Array.isArray(j)) return Object.freeze({ ...API_DEFAULTS, ignored: Object.freeze(['json']) });
  const ignored = [];
  const v = {};
  for (const [k, lo, hi] of KEYS) {
    if (j[k] === undefined) continue;
    if (Number.isInteger(j[k]) && j[k] >= lo && j[k] <= hi) v[k] = j[k];
    else ignored.push(k);
  }
  for (const k of Object.keys(j)) if (!KEYS.some(([x]) => x === k)) ignored.push(k);
  return Object.freeze({
    RATE: v.RATE ?? RATE,
    RATE_WINDOW: v.RATE_WINDOW_S !== undefined ? v.RATE_WINDOW_S * 1000 : RATE_WINDOW,
    NEW_ACCOUNTS_PER_IP: v.NEW_ACCOUNTS_PER_IP ?? NEW_ACCOUNTS_PER_IP,
    ignored: Object.freeze(ignored),
  });
}

let memo = null; // [text, limits]: a secret does not change while an isolate lives

/** The limits of env.API_LIMITS, worked out once per text (keys not used: logged once, by name only). */
export function apiLimits(env) {
  const text = env?.API_LIMITS;
  if (memo && memo[0] === text) return memo[1];
  const l = apiLimitsOf(text);
  if (l.ignored.length) console.error(`wa-api: API_LIMITS: ${l.ignored.join(', ')} not used (the code's own values instead)`);
  memo = [text, l];
  return l;
}

/** The secret AC_RULES as wa-api reads it (match/src/core/anticheat.js acRules), logged as wa-api's. */
export const acOf = (env) => acRules(env?.AC_RULES, (line) => console.error(`wa-api: ${line}`));
