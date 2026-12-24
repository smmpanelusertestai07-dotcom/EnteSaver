// CRASHES above the usual. The crash reports are counted a day; the usual is what the last seven nights were counted at,
// for each player of the day (night.js). Early in the life of the game there is no usual: then two for a hundred players
// is too much. And a crash nobody has seen before that comes again and again is told by itself.
//
// At midnight the count begins anew. That is no end of a trouble: it is over once so many players came in the new day that
// as many crashes as before would show; or with that day, when too few came to tell.
import { AGENT, bad, blind, ok } from '../say.js';
import { minutes } from '../look.js';
import { istDate, istDay } from '../../../src/util.js';
import { DAY, IST_OFFSET } from '../../../src/config.js';

const LEAST = 5;                                  // crashes; fewer say nothing
const FIRST = 3 * 60;                             // minutes of a day that say nothing: its players are counted once an hour, and
                                                  // at first they double from one count to the next
const RATE = 0.02;                                // for each player of the day
const TIMES = 2;                                  // times the usual
const NIGHTS = 3;                                 // so many nights make a usual

export default {
  id: 'crashes',
  every: 15,
  again: 24,
  says: {
    many: ['The game crashes more than usual: {n} times today, {per100} for each 100 players.', 'These players fell out of the game.', AGENT],
    kind: ['A new crash: {hits} times since yesterday.', 'It was never seen before, so a new version of the game or of a phone can be the cause.', AGENT],
  },
  over: 'Crashes are as few as usual again.',
  async look(cx, was) {
    const day = istDay(cx.now);
    const [[[c], [k]], usual] = await Promise.all([
      cx.crashes.ask(
        ['SELECT COALESCE(SUM(n), 0) AS n FROM crash_hits WHERE day = ?1', istDate(cx.now)],
        [`SELECT COUNT(*) AS n, COALESCE(MAX(total), 0) AS hits FROM crash_groups WHERE state = 'new' AND last_at >= ?1 AND first_at >= ?1`, cx.now - DAY],
      ),
      // (of the nights that have both numbers)
      cx.own.ask([`SELECT COUNT(*) AS nights, COALESCE(SUM(c.v), 0) AS crashes, COALESCE(SUM(p.v), 0) AS players
        FROM nights c JOIN nights p ON p.day = c.day AND p.k = 'players' AND p.v > 0
        WHERE c.k = 'crashes' AND c.v IS NOT NULL AND c.day IN (?1, ?1 + 1, ?1 + 2, ?1 + 3, ?1 + 4, ?1 + 5, ?1 + 6)`, day - 7]).then(([[u]]) => u),
    ]);
    // (the players of today so far: the last full look at the accounts, an hour old at most)
    const full = cx.kept('ledger');
    const players = full.at >= day * DAY - IST_OFFSET + minutes(FIRST) ? full.today : 0;
    const seen = { n: c.n, kinds: k.n, hits: k.hits, players, per100: players ? Math.round((c.n * 1000) / players) / 10 : 0 };
    const normal = usual.nights >= NIGHTS ? usual.crashes / usual.players : 0;
    if (c.n >= LEAST && players > 0 && c.n / players >= Math.max(RATE, TIMES * normal)) return { ...bad('many', seen), keep: { share: c.n / players } };
    const { share = RATE } = cx.kept('crashes');
    const lately = !was?.dark || cx.now - was.dark < DAY - minutes(60);
    if (was?.bad_n > 0 && was.bad_kind === 'many' && players * share < LEAST && lately) return blind('new_day', seen);
    return k.hits >= LEAST ? bad('kind', seen) : ok(seen);
  },
};
