// WITHDRAWALS that wait. The owner pays them by hand, so this is a reminder, by day only: how many wait, and the oldest
// for how long.
import { bad, ok } from '../say.js';
import { minutes } from '../look.js';

const LONG = 24;                                  // hours

export default {
  id: 'withdrawals',
  every: 5,
  again: 12,
  says: {
    waiting: ['{n} withdrawals wait, the oldest for {h} hours.', 'These players won and wait for their money.', 'In the panel: WITHDRAWALS, the oldest first: I AM PAYING THIS NOW, pay it, then PAID.'],
  },
  over: 'No withdrawal waits longer than a day.',
  async look(cx) {
    const [[r]] = await cx.money.ask([`SELECT COUNT(*) AS n, COALESCE(MIN(created), 0) AS oldest FROM withdrawals WHERE state = 'requested'`]);
    const h = r.n ? Math.floor((cx.now - r.oldest) / minutes(60)) : 0;
    return h >= LONG ? bad('waiting', { n: r.n, h }) : ok({ n: r.n, h });
  },
};
