// THE RELAY (wa-relay: friends, chat, rooms with friends) answers at its front door.
import { AGENT, bad, inTime } from '../say.js';

export default {
  id: 'relay',
  every: 5,
  asks: true,
  must: true,
  says: {
    down: ['The relay does not answer.', 'Friends, chat and rooms with friends do not work.', AGENT],
    slow: ['The relay takes {s} seconds to answer.', 'Friends and chat come late.', AGENT],
  },
  over: 'The relay answers again.',
  look: (cx) => cx.twice(async () => {
    const a = await cx.ask('RELAY', '/status');
    return a.status === 200 && a.json?.ok === true ? inTime(a) : bad('down');
  }),
};
