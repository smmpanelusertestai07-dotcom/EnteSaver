// THE PAY PAGE (wa-pay: where the payment company says that somebody paid) answers.
import { AGENT, bad, inTime } from '../say.js';

export default {
  id: 'pay',
  every: 5,
  asks: true,
  must: true,
  night: true,
  says: {
    down: ['The pay page does not answer.', 'Coins that are paid for come late: the payment company cannot tell us of a payment.', AGENT],
    slow: ['The pay page takes {s} seconds to answer.', 'Coins that are paid for may come late.', AGENT],
  },
  over: 'The pay page answers again.',
  look: (cx) => cx.twice(async () => {
    const a = await cx.ask('PAY', '/');
    return a.status === 200 && a.json?.ok === true ? inTime(a) : bad('down');
  }),
};
