// A NETWORK whose new accounts are used up for today. The accounts server makes only so many a day from one address, and
// a mobile company puts thousands of phones behind one: the next new player there is refused until midnight. The table
// keeps no address, only a sealed word for it and how many it had. The look-ups after a reinstall and the words to SUPPORT
// have rows of their own in it, with a name before their token (../../../src/iphash.js, WHOSE ROW IT IS): not counted here.
import { bad, off, ok } from '../say.js';
import { NEW_ACCOUNTS_PER_IP } from '../../../src/config.js';
import { istDay } from '../../../src/util.js';

export default {
  id: 'networks',
  every: 60,
  again: 24,
  says: {
    used_up: ['From {n} networks no new account can be made today.', 'A mobile company puts many phones behind one address: new players there are refused until midnight.', 'Nothing: the agent raises how many one address may make.'],
  },
  over: 'New accounts can be made from every network again.',
  async look(cx) {
    // (the number in force is a secret of the accounts server when it is not the code's own: PER_ADDRESS says it here)
    const most = Number(cx.set.PER_ADDRESS) || NEW_ACCOUNTS_PER_IP;
    const [[r]] = await cx.money.ask(["SELECT COALESCE(SUM(n >= ?2), 0) AS n, COALESCE(MAX(n), 0) AS top FROM ip_days WHERE day = ?1 AND instr(op, ' ') = 0", istDay(cx.now), most]);
    if (r.top > most) return off('number_not_known');                   // (more than the number: it is a higher one)
    return r.n > 0 ? bad('used_up', { n: r.n }) : ok({ top: r.top });
  },
};
