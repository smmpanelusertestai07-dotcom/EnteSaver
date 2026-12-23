// SEARCHES FOR A MATCH THAT WERE GIVEN UP, of the last half hour. A match server knows who searches, but none counts it
// yet: this check reads the table search_slots once one does (README.txt, WHAT IT CANNOT SEE, has its columns: one row
// for ten minutes, a mode and a host). Until then it says "not there".
import { AGENT, bad, ok } from '../say.js';
import { minutes } from '../look.js';

export const SLOT = 10;                           // minutes
const LEAST = 6;                                  // searches; fewer say nothing

export default {
  id: 'searches',
  every: 5,
  after: ['match'],
  says: {
    given_up: ['{pct} % of the searches for a match were given up in the last half hour.', '{n} of {of} searches: too few players at this hour, or matches do not come together.', AGENT],
  },
  over: 'Searches find a match again.',
  async look(cx) {
    const slot = Math.floor(cx.now / minutes(SLOT));
    // (only searches that are over count: who still waits has not given up)
    const [[r]] = await cx.money.ask(['SELECT COALESCE(SUM(seated), 0) AS seated, COALESCE(SUM(gone), 0) AS gone FROM search_slots WHERE slot > ?1', slot - 30 / SLOT]);
    const of = r.seated + r.gone;
    const seen = { n: r.gone, of, pct: of ? Math.round((r.gone * 100) / of) : 0 };
    return of >= LEAST && r.gone > of / 2 ? bad('given_up', seen) : ok(seen);
  },
};
