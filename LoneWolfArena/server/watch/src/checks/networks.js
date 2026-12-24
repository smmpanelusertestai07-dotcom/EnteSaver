// A NETWORK whose share of today is used up. A mobile company puts thousands of phones behind one address, and the accounts
// server counts by address and day: how many new accounts are made there, and how often a game that was installed again
// asks for its level (each game that is new on its phone asks once). At its number the next one is refused until midnight.
// The table keeps no address, only a sealed word for it, how many it had and whose count that is (src/iphash.js of the
// accounts server: the row's op is a bare token for a new account, "restore <token>" for a look-up, "support <token>" for a
// message to us, which is no trouble here). A count stops exactly at its number, so that is what is looked for.
import { bad, off, ok } from '../say.js';
import { NEW_ACCOUNTS_PER_IP, RESTORE_FINDS_PER_IP } from '../../../src/config.js';
import { istDay } from '../../../src/util.js';

const NEW = "instr(op, ' ') = 0";
const LOOK_UP = "op LIKE 'restore %'";

export default {
  id: 'networks',
  every: 60,
  again: 24,
  says: {
    used_up: ['From {n} networks no new account can be made today.', 'A mobile company puts many phones behind one address: new players there are refused until midnight.', 'Nothing: the agent raises how many one address may make.'],
    look_ups: ['From {n} networks a game that is installed again does not get its level back today.', 'A mobile company puts many phones behind one address: those players begin at level 1 and get it back another day.', 'Nothing: the agent raises how often one address may ask.'],
  },
  over: 'From every network new accounts can be made and levels come back again.',
  async look(cx) {
    // (the number of new accounts in force is a secret of the accounts server when it is not the code's own: PER_ADDRESS says it here)
    const most = Number(cx.set.PER_ADDRESS) || NEW_ACCOUNTS_PER_IP;
    const [[r]] = await cx.money.ask([`SELECT COALESCE(SUM(${NEW} AND n = ?2), 0) AS n, COALESCE(MAX(CASE WHEN ${NEW} THEN n END), 0) AS top,
      COALESCE(SUM(${LOOK_UP} AND n = ?3), 0) AS asked FROM ip_days WHERE day = ?1`, istDay(cx.now), most, RESTORE_FINDS_PER_IP]);
    const known = r.top <= most;                                        // (more than the number: it is a higher one)
    if (known && r.n > 0) return bad('used_up', { n: r.n });
    if (r.asked > 0) return bad('look_ups', { n: r.asked });
    return known ? ok({ top: r.top }) : off('number_not_known');
  },
};
