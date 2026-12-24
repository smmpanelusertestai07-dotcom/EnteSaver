// PAYMENTS on their way. An order somebody paid for becomes coins when the payment company says so; the accounts server
// asks it again and again on a plan of its own (src/pay.js sweepOrders). Something is wrong when orders are due to be
// asked about and nobody asks, or when nobody answers. Orders from before the plan are settled by hand and not looked at.
import { AGENT, bad, ok } from '../say.js';
import { minutes } from '../look.js';
import { MINUTE, ORDERS_WATCHED_FROM } from '../../../src/config.js';

const LATE = 30;                                  // minutes an order may be due and not asked about (it is asked every 5)
const SILENT = 3;                                 // times in a row without an answer: about half an hour
const FRESH = 6;                                  // hours

export default {
  id: 'payments',
  every: 5,
  night: true,
  after: ['api', 'login'],
  says: {
    late: ['{n} payments are not looked at.', 'Who paid may wait for the coins: the oldest is due for {min} minutes.', AGENT],
    silent: ['The payment company does not answer.', '{n} payments of the last hours are not confirmed. Who paid waits for the coins; nothing is lost.', 'Nothing: the coins come by themselves once it answers.'],
  },
  over: 'Payments are confirmed again.',
  async look(cx) {
    const { now } = cx;
    const [[r], [p]] = await cx.money.ask(
      // (the + keeps SQLite at the index of the open orders: it reads no order that is over)
      [`SELECT COUNT(*) AS open, COALESCE(SUM(next_check > 0 AND next_check < ?1), 0) AS late,
          COALESCE(MIN(CASE WHEN next_check > 0 THEN next_check END), 0) AS due,
          COALESCE(SUM(misses >= ?2 AND created >= ?3), 0) AS silent
        FROM pay_orders WHERE state IN ('pending', 'failed') AND closed_at = 0 AND +created >= ?4`,
      now - minutes(LATE), SILENT, now - FRESH * minutes(60), ORDERS_WATCHED_FROM],
      ['SELECT COUNT(*) AS n FROM pay_orders WHERE created >= ?1 AND paid_at > 0', now - minutes(60)],
    );
    const seen = { open: r.open, paid: p.n };
    if (r.late > 0) return bad('late', { ...seen, n: r.late, min: Math.floor((now - r.due) / MINUTE) });
    // (one order alone can be one the company knows nothing about; and while others are paid, it does answer)
    return r.silent >= 2 && p.n === 0 ? bad('silent', { ...seen, n: r.silent }) : ok(seen);
  },
};
