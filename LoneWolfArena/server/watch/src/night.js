// THE NIGHT COUNT: the totals of each day in India, one row a day and number (the table nights).
//
// The game's database keeps for each player only the day he began and the last time he was here; every visit writes over
// the last one. So "how many of those who began a week ago were here today" can be answered only at that day's end: the run
// at 00:00 in India asks it before anything else. A few minutes later it is still nearly right (a minute: 0.2 % too many,
// five: 0.8 %); once many have come back in the new day it is lost for good. Everything else is written down by day
// anywhere and is counted in peace from 00:35, when the last match of the day is over; also days later.
//
//   players     were here that day (the new ones too)       after    of these, seen after midnight: how wrong it can be
//   new         made their account that day                 accounts all there are at the end of the day
//   of1, back1  began the day before; of these, here again  (the same for 3, 7, 14 and 30 days)
//   matches.M   matches of mode M (1 solo, 2 duo, 3 squad, 4 battle royale), as their server told of them at their end
//   ended.M     ... played to the end; left.M: over because one side left; void.M: called off
//   rooms       rooms with an entry that started, rooms_sum: all entries together, rooms_back: given back
//   downloads, downloads_done         begun, finished
//   visits.S, downloads.S, done.S     the same by source S, a code of the website's own list
//   crashes, crash_kinds              reports, different ones
//   tickets, messages                 new tickets, messages from players
//   searches.M, given_up.M, waited.M  searches for a match, without one, and how many seconds the others waited
//
// A run that comes twice changes nothing: a number that is there stays, and only one that is missing is written again.
import { within } from './look.js';
import { MISSING, NotThere } from './only_read.js';
import { keepMark } from './state.js';
import { DAY, IST_OFFSET, MATCH_MAX, MINUTE } from '../../src/config.js';
import { istDate, istDay } from '../../src/util.js';

export const BACK = [1, 3, 7, 14, 30];            // days
const KEEP_TRYING = 7;                            // days: what is not counted by then is not counted any more
const REST_AT = 35 * MINUTE;                      // after midnight: a match lasts half an hour at most
const AGAIN = 60 * MINUTE;                        // when a database did not answer, so much later ...
const TRIES = 3;                                  // ... and so many times
const WAIT_MS = 30000;                            // one that says nothing in this time did not answer: the looks wait for it
// How many came back after midnight, of all: up to 1 in 100 the count is right, up to 1 in 10 it is marked "late", and past
// that nobody knows any more. A count within ten minutes is right anyway.
const RIGHT_WITHIN = 10 * MINUTE;
const RIGHT = 0.01;
const LATE = 0.1;
const MODES = [1, 2, 3, 4];
const SOURCES = 50;                               // the ones with most visits by their own names, the others together as "other"
const CODE = /^[a-z0-9_-]{1,16}$/i;

const begins = (day) => day * DAY - IST_OFFSET;
const onTime = (cx, asked) => within(asked, Math.min(WAIT_MS, cx.lookMs));

/** The numbers that hang on the last visit, of the days given (one look through all accounts a day): rows per day. */
export async function countPlayers(cx, days, now) {
  const sum = (c) => `COALESCE(SUM(${c}), 0)`;
  const asked = await onTime(cx, cx.money.ask(...days.map((day) => {
    const cohorts = BACK.map((n, i) => {
      const that = `created >= ?${i + 3} AND created < ?${i + 3} + ${DAY}`;
      return `${sum(that)} AS of${n}, ${sum(`${that} AND seen >= ?1`)} AS back${n}`;
    });
    return [`SELECT COUNT(*) AS accounts, ${sum('created >= ?1')} AS new, ${sum('seen >= ?1')} AS players, ${sum('seen >= ?2')} AS after, ${cohorts.join(', ')}
      FROM accounts WHERE created < ?2`, begins(day), begins(day + 1), ...BACK.map((n) => begins(day - n))];
  })));
  return days.map((day, i) => {
    const [r] = asked[i];
    const off = r.players ? r.after / r.players : 0;
    const mark = now - begins(day + 1) < RIGHT_WITHIN || off <= RIGHT ? 'ok' : off <= LATE ? 'late' : 'missing';
    const lasts = (k) => k === 'players' || k === 'after' || k.startsWith('back');
    return { day, rows: Object.entries(r).map(([k, v]) => (lasts(k) ? { k, v: mark === 'missing' ? null : v, mark } : { k, v, mark: 'ok' })) };
  });
}

/** The other numbers of a day, by what has to answer for them: [the names it stands for, what it gives as { name: value }]. */
const REST = [
  [['matches', 'ended', 'left', 'void'], async (cx, day, from, to) => {
    const [rows] = await cx.money.ask([`SELECT mode, COUNT(*) AS n, SUM(reason = 0) AS ended, SUM(reason = 1) AS gone, SUM(reason = 2) AS void
      FROM match_results WHERE at >= ?1 AND at < ?2 GROUP BY mode`, from, to]);
    const of = new Map(rows.map((r) => [r.mode, r]));
    return Object.assign({}, ...MODES.map((m) => {
      const r = of.get(m) ?? { n: 0, ended: 0, gone: 0, void: 0 };
      return { [`matches.${m}`]: r.n, [`ended.${m}`]: r.ended, [`left.${m}`]: r.gone, [`void.${m}`]: r.void };
    }));
  }],
  [['rooms', 'rooms_sum', 'rooms_back'], async (cx, day, from, to) => {
    // (a room's deadline is half an hour after its start: the index has the deadline)
    const [[r]] = await cx.money.ask([`SELECT COUNT(*) AS rooms, COALESCE(SUM(pot), 0) AS rooms_sum, COALESCE(SUM(state = 'refunded'), 0) AS rooms_back FROM challenges
      WHERE state IN ('started', 'done', 'refunded') AND deadline >= ?1 AND deadline < ?2 + ${2 * MATCH_MAX} AND started >= ?1 AND started < ?2`, from, to]);
    return r;
  }],
  [['downloads', 'downloads_done'], async (cx, day) => {
    const [[r]] = await cx.money.ask(['SELECT COALESCE(SUM(started), 0) AS downloads, COALESCE(SUM(done), 0) AS downloads_done FROM downloads WHERE day = ?1', day]);
    return r;
  }],
  [['visits'], async (cx, day) => {
    const [rows] = await cx.money.ask([`SELECT source, SUM(visits) AS visits, SUM(started) AS downloads, SUM(done) AS done FROM site_days WHERE day = ?1
      GROUP BY source ORDER BY SUM(visits) + SUM(started) DESC, source`, day]);
    const out = {};
    rows.forEach(({ source, ...counts }, i) => {
      const s = i < SOURCES && CODE.test(source) ? source : 'other';
      for (const [k, v] of Object.entries(counts)) out[`${k}.${s}`] = (out[`${k}.${s}`] ?? 0) + v;
    });
    return out;
  }],
  [['tickets', 'messages'], async (cx, day, from, to) => {
    const [[t], [m]] = await cx.money.ask(
      ['SELECT COUNT(*) AS n FROM support_tickets WHERE at >= ?1 AND at < ?2', from, to],
      ['SELECT COALESCE(SUM(n), 0) AS n FROM support_days WHERE day = ?1', day],
    );
    return { tickets: t.n, messages: m.n };
  }],
  [['searches', 'given_up', 'waited'], async (cx, day, from, to) => {
    const [rows] = await cx.money.ask(['SELECT mode, SUM(begun) AS begun, SUM(seated) AS seated, SUM(gone) AS gone, SUM(wait_s) AS wait_s FROM search_slots WHERE slot >= ?1 AND slot < ?2 GROUP BY mode',
      from / (10 * MINUTE), to / (10 * MINUTE)]);
    const of = new Map(rows.map((r) => [r.mode, r]));
    return Object.assign({}, ...MODES.map((m) => {
      const r = of.get(m) ?? { begun: 0, seated: 0, gone: 0, wait_s: 0 };
      return { [`searches.${m}`]: r.begun, [`given_up.${m}`]: r.gone, [`waited.${m}`]: r.seated ? Math.round(r.wait_s / r.seated) : null };
    }));
  }],
  [['crashes', 'crash_kinds'], async (cx, day, from) => {
    const [[r]] = await cx.crashes.ask(['SELECT COALESCE(SUM(n), 0) AS crashes, COUNT(DISTINCT hash) AS crash_kinds FROM crash_hits WHERE day = ?1', istDate(from)]);
    return r;
  }],
];

/** The rest of a day: { rows, whole: false when something did not answer }. What is not there yet has no row. */
export async function countRest(cx, day) {
  let whole = true;
  const parts = await Promise.all(REST.map(async ([names, count]) => {
    try {
      return Object.entries(await onTime(cx, count(cx, day, begins(day), begins(day + 1)))).filter(([, v]) => v !== null).map(([k, v]) => ({ k, v, mark: 'ok' }));
    } catch (e) {
      if (e instanceof NotThere || MISSING.test(String(e?.message))) return [];
      console.error(`wa-watch: the night count: ${names[0]}: ${String(e?.message ?? e).slice(0, 200)}`);
      whole = false;
      return names.map((k) => ({ k, v: null, mark: 'missing' }));
    }
  }));
  return { rows: parts.flat(), whole };
}

const keepNight = (db, day, rows, now) => db.prepare(`INSERT INTO nights (day, k, v, mark, at)
  SELECT ?1, json_extract(value, '$.k'), json_extract(value, '$.v'), json_extract(value, '$.mark'), ?3 FROM json_each(?2) WHERE true
  ON CONFLICT (day, k) DO UPDATE SET v = excluded.v, mark = excluded.mark, at = excluded.at WHERE nights.mark = 'missing'`).bind(day, JSON.stringify(rows), now);

/**
 * What the watch has counted so far (the mark "night"): first: its first day; players and rest: the last day of each; at,
 * tries: when the rest of the next one was tried last, and how often; read: how many rows it read since the last midnight.
 * A watch that begins today counts today as its first day.
 */
export const doneSoFar = (mark, now) => mark ?? { first: istDay(now), players: istDay(now) - 1, rest: istDay(now) - 1, at: 0, tries: 0, read: 0 };
const rowsRead = (cx) => cx.money.rows + cx.crashes.rows;

/** The first thing of a run: the numbers of every day that is over and that hang on the last visit. */
export async function countMidnight(own, cx, done, now) {
  const today = istDay(now);
  if (done.players >= today - 1) return done;
  const days = [];
  for (let d = Math.max(done.players + 1, today - KEEP_TRYING); d < today; d++) days.push(d);
  const before = rowsRead(cx);
  const counted = await countPlayers(cx, days, now);
  const next = { ...done, players: today - 1, read: rowsRead(cx) - before };
  await own.batch([...counted.map(({ day, rows }) => keepNight(own, day, rows, now)), keepMark(own, 'night', next, now)]);
  return next;
}

/** The last thing of a run: the rest of one day that is over. */
export async function countOneDay(own, cx, done, now) {
  const today = istDay(now);
  const day = Math.max(done.rest + 1, today - KEEP_TRYING);
  if (day >= today || (day === today - 1 && now < begins(today) + REST_AT) || (done.tries > 0 && now < done.at + AGAIN)) return done;
  const before = rowsRead(cx);
  const { rows, whole } = await countRest(cx, day);
  const over = whole || done.tries + 1 >= TRIES;
  const next = { ...done, at: now, read: done.read + rowsRead(cx) - before, ...(over ? { rest: day, tries: 0 } : { tries: done.tries + 1 }) };
  await own.batch([keepNight(own, day, rows, now), keepMark(own, 'night', next, now)]);
  return next;
}
