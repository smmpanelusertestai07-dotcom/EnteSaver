// PLAYERS PUT OUT BY MISTAKE. The accounts server blocks by itself who tampers with a match. When one reason puts out
// unusually many players within an hour, it takes these blocks back and for a day only ends the match of whom it meets
// (the table match_breaker says so): then something of ours is wrong, not the players. Many put out at once, before it
// comes to that, can be the same.
import { AGENT, bad, ok } from '../say.js';
import { minutes } from '../look.js';
import { MOVED_BAN } from '../../../src/config.js';

/** What a player can be put out for (the table's own list, held equal by a test): the index begins with it. */
export const REASONS = ['BAD_MESSAGE', 'TOO_BIG', 'FLOOD', 'IMPOSSIBLE', 'AIM'];

const MANY = 5;                                   // different players in an hour ...
const SHARE = 0.05;                               // ... and at least this share of the seats of that hour

export default {
  id: 'matchouts',
  every: 15,
  again: 24,
  says: {
    mistake: ['Players were put out of matches by mistake.', 'The server noticed it, let them back in and blocks nobody for that reason for a day.', AGENT],
    many: ['{n} players were put out of matches in the last hour.', 'So many at once can be a mistake of ours.', AGENT],
  },
  over: 'Nobody is put out of matches by mistake any more.',
  async look(cx) {
    const hour = cx.now - minutes(60);
    const [[b], [a], [m]] = await cx.money.ask(
      ['SELECT COUNT(*) AS n FROM match_breaker WHERE until > ?1', cx.now],
      [`SELECT COUNT(DISTINCT account) AS n FROM match_actions WHERE reason IN (${REASONS.map((r) => `'${r}'`).join(', ')}) AND at >= ?1
        AND report NOT LIKE '${MOVED_BAN}%'`, hour],      // (a ban that came along with RESTORE COINS is no new one)
      ['SELECT COALESCE(SUM(players), 0) AS seats FROM match_results WHERE at >= ?1', hour],
    );
    const seen = { n: a.n, seats: m.seats };
    if (b.n > 0) return bad('mistake', { ...seen, reasons: b.n });
    return a.n >= MANY && a.n >= m.seats * SHARE ? bad('many', seen) : ok(seen);
  },
};
