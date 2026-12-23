// THE WEEKLY COPY of the game's database (server/backup): the newest good one is not older than eight days.
import { AGENT, bad, ok } from '../say.js';
import { DAY } from '../../../src/config.js';

const OLD = 8;                                    // days: one a week, and a day for a night that failed

export default {
  id: 'backup',
  every: 360,
  again: 24,
  says: {
    old: ['The last good copy of the database is {days} days old.', 'Should the database be lost, everything since then would be lost with it.', AGENT],
    none: ['There is no good copy of the database yet.', 'Should the database be lost, everything would be lost.', AGENT],
  },
  over: 'There is a fresh copy of the database again.',
  async look(cx) {
    const [[good]] = await cx.copies.ask([`SELECT started FROM backup_runs WHERE state IN ('ok', 'partial') ORDER BY run DESC LIMIT 1`]);
    if (!good) return bad('none');
    const days = Math.floor((cx.now - good.started) / DAY);
    return days >= OLD ? bad('old', { days }) : ok({ days });
  },
};
