// THE MATCH SERVER KEEPS TIME. Every match that ended says how many of its steps (60 a second) came late, and whether it
// had to be called off. Of the matches of the last hour: too many late steps are felt as stutter, and a match called off
// is one nobody can win.
import { AGENT, bad, ok } from '../say.js';
import { minutes } from '../look.js';

const LEAST = 3;                                  // matches; fewer say nothing
const LATE = 0.02;
const VOID = 0.1;

export default {
  id: 'matchlate',
  every: 15,
  after: ['match'],
  says: {
    called_off: ['{n} of {of} matches of the last hour were called off.', 'The players of these matches played for nothing.', AGENT],
    late: ['The match server falls behind: {pct} % of its steps came late in the last hour.', 'Matches stutter.', AGENT],
  },
  over: 'The match server keeps time again.',
  async look(cx) {
    const [[r]] = await cx.money.ask(
      [`SELECT COUNT(*) AS n, COALESCE(SUM(reason = 2), 0) AS void, COALESCE(SUM(json_extract(row, '$.lateTicks')), 0) AS late,
          COALESCE(SUM(json_extract(row, '$.endTick')), 0) AS steps
        FROM match_results WHERE at >= ?1`, cx.now - minutes(60)],
    );
    const pct = r.steps ? Math.round((r.late * 1000) / r.steps) / 10 : 0;
    if (r.void >= LEAST && r.void >= r.n * VOID) return bad('called_off', { n: r.void, of: r.n, pct });
    return r.n >= LEAST && r.late >= r.steps * LATE && r.steps > 0 ? bad('late', { of: r.n, pct }) : ok({ of: r.n, n: r.void, pct });
  },
};
