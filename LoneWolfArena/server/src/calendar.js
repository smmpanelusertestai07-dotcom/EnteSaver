// THE CALENDAR: the free cup of every evening, which the server makes by itself (the runtime setting `calendar`, off at
// first; `calendar_skip`: the dates without one). A cup with an entry is made by a person, in the admin panel.
//
// Every run of the cron adds what is missing of the next three days. A cup's id comes from its date in India and its
// place in the evening, so it is made once, whoever runs and however often; one that was called off stays off, and one
// that is there already is never changed (cups.js: a row is never deleted).
import { DAY, MINUTE } from './config.js';
import { cupOf } from './cups.js';
import { settings } from './settings.js';
import { sha256Hex } from './util.js';

const INDIA = 330 * MINUTE;       // ahead of UTC, the whole year
export const AHEAD = 3 * DAY;     // a cup is made at most so long before it begins
const LEAST = 4;

// The cup of each evening by the day of the week in India, 0 Sunday: when it begins (hours after midnight there), how many
// minutes a league goes on, how many places it has.
export const WEEK = Object.freeze([
  { name: 'SUNDAY LEAGUE', kind: 'league', at: 21, long: 90, most: 64 },
  { name: 'MONDAY CUP', kind: 'knockout', at: 22, long: 0, most: 8 },
  { name: 'TUESDAY LEAGUE', kind: 'league', at: 22, long: 60, most: 32 },
  { name: 'WEDNESDAY CUP', kind: 'knockout', at: 22, long: 0, most: 8 },
  { name: 'THURSDAY LEAGUE', kind: 'league', at: 22, long: 60, most: 32 },
  { name: 'FRIDAY CUP', kind: 'knockout', at: 22, long: 0, most: 8 },
  { name: 'SATURDAY CUP', kind: 'knockout', at: 22, long: 0, most: 16 },
].map(Object.freeze));

/** The cups of the calendar that begin from `now` on within AHEAD, the first first: [{cid, name, kind, start, ..}] as cupOf checks
 *  them. skip: the dates without one, "2026-12-31, 2027-01-01". */
export async function evenings(now, skip = '', house = 0) {
  const out = [];
  const today = Math.floor((now + INDIA) / DAY) * DAY;       // midnight in India, read as if it were UTC
  for (let day = today; day <= today + AHEAD; day += DAY) {
    const date = new Date(day).toISOString().slice(0, 10);
    const e = WEEK[new Date(day).getUTCDay()];
    const start = day - INDIA + e.at * 60 * MINUTE;
    if (start > now + AHEAD || skip.includes(date)) continue;
    const c = cupOf({ name: e.name, kind: e.kind, start, ends: start + e.long * MINUTE, entry: 0, house, least: LEAST, most: e.most }, now);
    if (!c.err) out.push({ cid: (await sha256Hex(`cal:${date}:1`)).slice(0, 16), ...c });      // (an error: it is too late for today's)
  }
  return out;
}

/** The cron, before the cups are pushed: makes what is missing. How many it made. */
export async function fillCalendar(env, now) {
  const cfg = await settings(env, now);
  if (!cfg.cups || !cfg.calendar) return 0;
  const list = await evenings(now, cfg.calendar_skip, cfg.cup_house);
  if (!list.length) return 0;
  try {
    const made = await env.DB.batch(list.map((c) => env.DB
      .prepare(`INSERT INTO cups (cid, name, kind, start, ends, entry, house, least, most, award, made)
        SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11 WHERE NOT EXISTS (SELECT 1 FROM cups WHERE cid = ?1)`)
      .bind(c.cid, c.name, c.kind, c.start, c.ends, c.entry, c.house, c.least, c.most, c.award, now)));
    return made.reduce((n, r) => n + r.meta.changes, 0);
  } catch (e) {
    if (/no such table: cup/.test(e?.message ?? '')) return 0;      // (the tables come with migration 0026)
    throw e;
  }
}
