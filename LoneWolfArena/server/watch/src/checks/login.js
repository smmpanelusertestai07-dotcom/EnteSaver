// A LOGIN gets as far as the accounts. The status above answers even when the database does not, so this one asks as a
// phone nobody knows: the accounts server has to look its id up, does not find it and says so ("hello": say hello
// first). Any other answer means that it could not look anybody up. Nothing is made and nothing is written.
import { AGENT, bad, inTime } from '../say.js';

const NOBODY = '0'.repeat(32);                    // (an id is the hash of a key: no phone has this one)

export default {
  id: 'login',
  every: 5,
  asks: true,
  must: true,
  night: true,
  after: ['api'],
  says: {
    down: ['Players cannot log in.', 'The accounts server is there, but it does not reach its database: no login, no coins, no rooms.', AGENT],
    slow: ['A login takes {s} seconds.', 'The game keeps every player waiting.', AGENT],
  },
  over: 'Players can log in again.',
  look: (cx) => cx.twice(async () => {
    const a = await cx.ask('API', '/v1/me', { headers: { 'x-wa-id': NOBODY, 'x-wa-ts': String(cx.now), 'x-wa-sig': 'none' } });
    return a.status === 401 && a.json?.err === 'hello' ? inTime(a) : bad('down');
  }),
};
