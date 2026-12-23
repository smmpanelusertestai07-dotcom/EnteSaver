// PAID, BUT THE PLAYER IS GONE: money that came in for an account that was deleted before. No coins went anywhere, so the
// owner sends it back by hand; the panel lists it until then. (No index tells these orders apart: every three hours is
// often enough.)
import { bad, ok } from '../say.js';

export default {
  id: 'orphans',
  every: 180,
  again: 24,
  says: {
    waiting: ['{n} payments came in for accounts that are not there any more.', 'Somebody paid and got nothing.', 'In the panel: ORDERS, state ORPHAN: send the money back by UPI and press REFUNDED BY UPI.'],
  },
  over: 'No payment waits for a refund any more.',
  async look(cx) {
    const [[r]] = await cx.money.ask([`SELECT COUNT(*) AS n FROM pay_orders WHERE state = 'orphan'`]);
    return r.n > 0 ? bad('waiting', { n: r.n }) : ok();
  },
};
