// PLAYERS WHO WROTE TO US and wait for an answer (the support tickets): how many, the oldest for how long, and whether
// many of them write about the same thing, which mostly means that something is broken for everybody.
import { bad, ok } from '../say.js';
import { minutes } from '../look.js';
import { DAY } from '../../../src/config.js';

const LONG = 24;                                  // hours
const MANY = 5;                                   // tickets of a day about one topic

export default {
  id: 'tickets',
  every: 15,
  again: 24,
  says: {
    many: ['{same} players wrote about the same thing since yesterday.', 'Mostly that means that something is broken for all of them.', 'Nothing: the agent reads them first.'],
    old: ['{n} players wait for an answer, the oldest for {h} hours.', 'We say that we answer within 7 days.', 'In the panel: SUPPORT: read what the agent wrote and send it.'],
  },
  over: 'Every player who wrote has an answer.',
  async look(cx) {
    const [[t], [s]] = await cx.money.ask(
      [`SELECT COUNT(*) AS n, COALESCE(MIN(since), 0) AS oldest FROM support_tickets WHERE state = 'open'`],
      [`SELECT COALESCE(MAX(n), 0) AS same FROM (SELECT COUNT(DISTINCT pid) AS n FROM support_tickets WHERE state = 'open' AND since >= ?1 GROUP BY topic)`, cx.now - DAY],
    );
    const seen = { n: t.n, h: t.n ? Math.floor((cx.now - t.oldest) / minutes(60)) : 0, same: s.same };
    if (s.same >= MANY) return bad('many', seen);
    return seen.h >= LONG ? bad('old', seen) : ok(seen);
  },
};
