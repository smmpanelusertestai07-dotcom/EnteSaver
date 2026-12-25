// ALL COINS TOGETHER, once an hour, by the rule of the server's own check (server/test/helpers.mjs audit): what all
// players hold, the entries of the rooms under way, and what the cups hold or the game kept of them (their own book,
// cup_book), is what the book says was ever given out or taken back. Every
// other row of the book only moves coins from one place to another.
//
// The book only grows, so its sum is kept with the number of the row it goes up to, and an hour later only the new rows
// are added. When that does not fit, the next look (five minutes later) adds up the whole book from its first row, and a
// trouble is told only after that. Once that is sure, only the new rows again: a long trouble must not cost the game's
// database the whole book every hour.
import { AGENT, bad, ok } from '../say.js';
import { istDay } from '../../../src/util.js';
import { DAY, IST_OFFSET } from '../../../src/config.js';

/** The kinds of rows that make coins or take them out of the game (the server's own list, held equal by a test). */
export const MADE = ['start', 'daily', 'bonus', 'admin', 'admin_bonus', 'buy', 'test', 'withdraw', 'withdraw_back', 'writeoff'];

/** What the cups hold or the game kept of them, by their book (0 while the database has no cups yet). */
export const CUPS = `SELECT COALESCE(SUM(CASE WHEN kind = 'in' THEN amount WHEN kind = 'house' THEN 0 ELSE -amount END), 0) AS coins FROM cup_book`;
const NO_CUPS = 'SELECT 0 AS coins';
const NO_BOOK = /no such table: cup_book/i;

export default {
  id: 'ledger',
  every: 60,
  must: true,
  night: true,
  says: {
    more: ['The players hold more coins than were ever given out.', 'Coins came from nowhere.', 'Pay out no withdrawal until this is over. The agent looks for the cause.'],
    less: ['Coins are missing: the players hold fewer than were given out.', 'Somebody lost coins.', 'Nothing by hand: the agent looks for the cause and says who gets them back.'],
  },
  over: 'All coins together fit the book again.',
  async look(cx) {
    const was = cx.kept('ledger');
    const from = was.row ?? 0;
    const sums = (cups) => cx.money.ask(
      ['SELECT COUNT(*) AS n, COALESCE(MAX(rowid), 0) AS top, COALESCE(SUM(coins), 0) AS coins, COALESCE(SUM(seen >= ?1), 0) AS today FROM accounts',
        istDay(cx.now) * DAY - IST_OFFSET],
      [`SELECT COALESCE(SUM(amt * held), 0) AS coins FROM entries WHERE st IN ('paid', 'in')`],
      ['SELECT COALESCE(MAX(n), 0) AS n FROM ledger'],
      [`SELECT COALESCE(SUM(d), 0) AS coins FROM ledger WHERE n > ?1 AND kind IN (${MADE.map((k) => `'${k}'`).join(', ')})`, from],
      [cups],
    );
    const [[a], [e], [top], [m], [c]] = await sums(CUPS).catch((x) => {
      if (NO_BOOK.test(String(x?.message))) return sums(NO_CUPS);
      throw x;
    });
    const made = (was.made ?? 0) + m.coins;
    const diff = a.coins + e.coins + c.coins - made;
    const other = top.n < from;                                         // (another database: the sum kept is of no use)
    const fits = diff === 0 && !other;
    const sum = !other && (fits || from === 0 || was.sure) ? { row: top.n, made, sure: fits ? 0 : 1 } : { row: 0, made: 0, sure: 0 };
    // accounts, top: accounts.js counts on from here; today: the players of the day so far, for crashes.js
    const keep = { accounts: a.n, top: a.top, today: a.today, at: cx.now, ...sum };
    return fits
      ? { ...ok({ accounts: a.n, today: a.today, coins: a.coins, held: e.coins + c.coins }), keep }
      : { ...bad(diff > 0 ? 'more' : 'less', { diff }), keep };
  },
};
