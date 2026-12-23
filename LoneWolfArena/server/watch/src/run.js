// ONE RUN of the watch, every five minutes: which checks are due, their looks all at once, what they said kept, and then
// the call (call.js). The night count (night.js) has its first part before all that, at midnight, and its second after it.
import { LONGEST, call } from './call.js';
import { CHECKS } from './checks/all.js';
import { lookAt, lookout } from './look.js';
import { countMidnight, countOneDay, doneSoFar } from './night.js';
import { forget, keepMark, keepRows, keepSpeeds, next, takeTurn } from './state.js';
import { MINUTE } from '../../src/config.js';

const OFTEN = 5;                                  // minutes: the checks of every run
// Of the ones that look more rarely, so many in one run at most: the free plan gives a run 10 ms of its processor, so
// their work is spread over the runs of an hour.
const RARE_AT_ONCE = 3;
const BLIND = 60;                                 // minutes: one that could not tell looks again after so long at most,
const BLIND_MUST = 15;                            // ... and one of the most important sooner
const LATE = 4 * MINUTE;                          // a run that begins so long after its time goes by the clock; and two
                                                  // whose moments are less apart are one (state.js takeTurn)

/**
 * The moment of a run: the time it was planned for, so that the looks stay five minutes apart and midnight is midnight; but
 * the real one when it comes late: what it sees then is not of its planned time (night.js marks what is counted too late).
 */
export const momentOf = (planned, real) => (real - planned < LATE ? planned : real);

/** The checks this run looks at, of before (Map id -> the row of the last look). */
export function due(checks, before, now) {
  // how late a check is, in its own turns (1: it is its turn now)
  const late = (c) => {
    const was = before.get(c.id);
    if (!was) return Infinity;
    const min = (now - was.at) / MINUTE;
    if (min < OFTEN - 1) return 0;                                      // (this very run began twice)
    // (a table that is not there yet: asking for it costs the others a second ask, only_read.js)
    if (was.state === 'off' && was.kind === 'not_there') return min / BLIND;
    if (c.every <= OFTEN) return 1;
    // the first bad look, and the first good one after a trouble, are not sure yet: once more in the next run
    if (was.bad_n === 1 || (was.ok_n === 1 && was.state !== 'unknown')) return Infinity;
    return min / (was.state === 'unknown' ? Math.min(c.every, c.must ? BLIND_MUST : BLIND) : c.every);
  };
  const turn = checks.filter((c) => !c.last).map((c) => [c, late(c)]).filter(([, w]) => w >= 1);
  const rare = turn.filter(([c]) => c.every > OFTEN).sort((a, b) => (a[1] === b[1] ? 0 : b[1] - a[1])).slice(0, RARE_AT_ONCE);
  return [...turn.filter(([c]) => c.every <= OFTEN), ...rare].map(([c]) => c);
}

/**
 * The run of the moment now. Returns what it saw: { rows: Map id -> row, looked: the ids of this run }; both are empty when
 * another run has this moment.
 * o: what the tests set (look.js lookout; checks: other checks than all).
 */
export async function run(env, now, o = {}) {
  const { checks = CHECKS, clock = Date.now } = o;
  const from = clock();
  const own = env.WATCH;
  const [turn, checked, troubles, marks] = (await own.batch([
    takeTurn(own, now, LATE), own.prepare('SELECT * FROM checks'), own.prepare('SELECT * FROM troubles WHERE over = 0 OR over > ?1').bind(now - LONGEST), own.prepare('SELECT k, v FROM marks'),
  ])).map((r) => r.results);
  if (!turn.length) return { rows: new Map(), looked: [] };
  const before = new Map(checked.map((r) => [r.id, r]));
  const kept = new Map(marks.map((m) => [m.k, JSON.parse(m.v)]));
  const cx = lookout(env, now, before, o);

  let night = doneSoFar(kept.get('night'), now);
  const count = async (part) => {
    try {
      night = await part(own, cx, night, now);
    } catch (e) {
      console.error(`wa-watch: the night count: ${String(e?.message ?? e).slice(0, 200)}`);         // (the next run tries again)
    }
  };
  await count(countMidnight);

  const rows = new Map(before);
  const gone = [...rows.keys()].filter((id) => !checks.some((c) => c.id === id));          // (checks there are no more)
  for (const id of gone) rows.delete(id);
  const look = async (c) => {
    const r = await lookAt(c, cx);
    rows.set(c.id, next(c.id, before.get(c.id), r, now));
    return c.id;
  };
  const looked = await Promise.all(due(checks, before, now).map(look));
  Object.assign(cx, { rows, must: new Set(checks.filter((c) => c.must).map((c) => c.id)) });
  for (const c of checks) if (c.last) looked.push(await look(c));

  const seen = looked.map((id) => rows.get(id));
  const asks = new Set(checks.filter((c) => c.asks).map((c) => c.id));
  const readers = [cx.money, cx.crashes, cx.copies, cx.own];
  await own.batch([
    keepRows(own, seen),
    keepSpeeds(own, seen.filter((r) => asks.has(r.id) && (r.ms !== null || r.state === 'bad')), now),
    keepMark(own, 'run', {
      at: now, took: clock() - from, looks: looked.length, asked: cx.calls,
      calls: readers.reduce((n, r) => n + r.calls, 0) + 2, rows: readers.reduce((n, r) => n + r.rows, 0),
    }, now),
    ...(kept.has('night') ? [] : [keepMark(own, 'night', night, now)]),
    ...(gone.length ? forget(own, gone, now) : []),
  ]);
  const { changes, keep } = await call(env, cx, checks, rows, { troubles, hello: kept.has('hello') }, now);
  if (changes.length || keep.length) await own.batch([...changes, ...keep.map(([k, v]) => keepMark(own, k, v, now))]);
  await count(countOneDay);
  return { rows, looked };
}
