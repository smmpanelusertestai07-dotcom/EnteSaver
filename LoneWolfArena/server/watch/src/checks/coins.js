// THE COINS fit the book, at every look, for the players whose coins moved since the last one. The book (table ledger)
// gets a row for every coin that comes or goes, with the balance after it, and no row of it is ever changed. So for each
// of these players: the coins held are the balance of the last row, and since the look before, the balance moved by exactly
// what the rows say. The sum over everybody is ledger.js, once an hour.
import { AGENT, bad, blind, ok } from '../say.js';

const MOST = 1000;                                // rows of the book one look reads at most

export default {
  id: 'coins',
  every: 5,
  must: true,
  night: true,
  after: ['ledger'],
  says: {
    off: ['The coins of {n} players do not fit the book.', 'Somebody may have too many coins or too few. The numbers in the panel may be wrong.', 'Pay out no withdrawal until this is over. The agent looks for the cause.'],
  },
  over: 'All coins fit the book again.',
  async look(cx, was) {
    const { n: from = 0 } = cx.kept('coins');
    // (?1: the last row the look before saw; of more than MOST new ones only the newest, and then only the balances.
    // NOT INDEXED: else SQLite takes the index by player for the groups, and reads the whole book)
    const low = '(SELECT MAX(?1, COALESCE(MAX(n), 0) - ?2) FROM ledger)';
    const [[{ top }], [r]] = await cx.money.ask(
      ['SELECT COALESCE(MAX(n), 0) AS top FROM ledger'],
      [`SELECT COUNT(*) AS moved, COALESCE(SUM(coins <> bal), 0) AS off, COALESCE(SUM(coins = bal AND bal - was <> d), 0) AS gap FROM (
          SELECT a.coins, t.d, (SELECT bal FROM ledger WHERE n = t.last) AS bal,
            COALESCE((SELECT bal FROM ledger WHERE pid = t.pid AND n <= ${low} ORDER BY n DESC LIMIT 1), 0) AS was
          FROM (SELECT pid, MAX(n) AS last, SUM(d) AS d FROM ledger NOT INDEXED WHERE n > ${low} GROUP BY pid) t JOIN accounts a ON a.id = t.pid)`, from, MOST],
    );
    if (top < from) return { ...ok({}, 'new_book'), keep: { n: top } };  // (another database, or one put back from a copy)
    const cut = top - from > MOST;
    const wrong = r.off + (cut ? 0 : r.gap);
    // While it is wrong the mark stays where it is: the next look has to see the same rows to be sure. When too many came
    // since then to read them all again, only the sum of everything can say that it is over (ledger.js).
    if (wrong > 0) return { ...bad('off', { n: wrong, moved: r.moved }), keep: { n: from } };
    const all = cx.before.get('ledger');
    if (cut && was?.bad_n > 0 && !(all?.state === 'ok' && all.at > was.bad_since)) return blind('too_many', { moved: r.moved });
    return { ...ok({ moved: r.moved }), keep: { n: top } };
  },
};
