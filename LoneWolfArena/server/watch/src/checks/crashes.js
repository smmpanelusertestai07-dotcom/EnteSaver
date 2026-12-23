// CRASHES above the usual. The crash reports are counted a day; the usual is what the last seven nights were counted at,
// for each player of the day (nights.js). Early in the life of the game there is no usual: then two for a hundred players
// is too much. And a crash nobody has seen before that comes again and again is told by itself.
import { AGENT, bad, ok } from '../say.js';
import { istDate, istDay } from '../../../src/util.js';
import { DAY } from '../../../src/config.js';

const LEAST = 5;                                  // crashes; fewer say nothing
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
  async look(cx) {
    const day = istDay(cx.now);
    const [[[c], [k]], usual] = await Promise.all([
      cx.crashes.ask(
        ['SELECT COALESCE(SUM(n), 0) AS n FROM crash_hits WHERE day = ?1', istDate(cx.now)],
        [`SELECT COUNT(*) AS n, COALESCE(MAX(total), 0) AS hits FROM crash_groups WHERE state = 'new' AND last_at >= ?1 AND first_at >= ?1`, cx.now - DAY],
      ),
      cx.own.ask([`SELECT COUNT(DISTINCT day) AS nights, COALESCE(SUM(CASE WHEN k = 'crashes' THEN v END), 0) AS crashes,
          COALESCE(SUM(CASE WHEN k = 'players' THEN v END), 0) AS players
        FROM nights WHERE day >= ?1 AND day < ?2 AND k IN ('crashes', 'players')`, day - 7, day]).then(([[u]]) => u, () => null),
    ]);
    // (the players of today so far: the last full look at the accounts, an hour old at most; of another day it says nothing)
    const full = cx.kept('ledger');
    const players = full.at && istDay(full.at) === day ? full.today : 0;
    const seen = { n: c.n, kinds: k.n, hits: k.hits, players, per100: players ? Math.round((c.n * 1000) / players) / 10 : 0 };
    const normal = usual && usual.nights >= NIGHTS && usual.players > 0 ? usual.crashes / usual.players : 0;
    if (c.n >= LEAST && players > 0 && c.n / players >= Math.max(RATE, TIMES * normal)) return bad('many', seen);
    return k.hits >= LEAST ? bad('kind', seen) : ok(seen);
  },
};
