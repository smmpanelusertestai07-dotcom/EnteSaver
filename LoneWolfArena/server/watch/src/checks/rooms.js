// PAID ROOMS WITHOUT AN END. A room with an entry is over by its deadline at the latest: the accounts server decides it
// or gives every entry back, and looks every five minutes. One that is still there a quarter of an hour later is stuck,
// and with it the coins of everybody in it.
import { AGENT, bad, ok } from '../say.js';
import { minutes } from '../look.js';

const STUCK = 15;                                 // minutes

export default {
  id: 'rooms',
  every: 5,
  must: true,
  night: true,
  after: ['api', 'login'],
  says: {
    stuck: ['{n} rooms with an entry do not end.', 'The entries of their players are held, and these players can join no other room.', AGENT],
  },
  over: 'All rooms with an entry have ended.',
  async look(cx) {
    const [[r]] = await cx.money.ask(
      [`SELECT COUNT(*) AS n FROM challenges WHERE state IN ('open', 'started') AND deadline < ?1`, cx.now - minutes(STUCK)],
    );
    return r.n > 0 ? bad('stuck', { n: r.n }) : ok();
  },
};
