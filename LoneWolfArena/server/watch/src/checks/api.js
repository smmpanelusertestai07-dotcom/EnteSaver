// THE ACCOUNTS SERVER (wa-api) answers, and fast enough. GET /v1/status is the one call that needs no login: the game
// asks it before anything else.
import { AGENT, bad, inTime } from '../say.js';

/** The status of this run, asked once: { said: what this check says, cfg: the owner's settings in force, or null }. */
export const status = (cx) => cx.once('status', async () => {
  let cfg = null;
  const said = await cx.twice(async () => {
    const a = await cx.ask('API', '/v1/status');
    if (a.status !== 200 || a.json?.ok !== true) return bad('down');
    cfg = a.json.cfg ?? null;
    return inTime(a, {}, cfg?.maintenance ? 'closed' : '');
  });
  return { said, cfg };
});

export default {
  id: 'api',
  every: 5,
  asks: true,
  must: true,
  night: true,
  says: {
    down: ['The accounts server does not answer.', 'Nobody can log in, buy, withdraw or start an online match.', AGENT],
    slow: ['The accounts server takes {s} seconds to answer.', 'The game keeps every player waiting.', AGENT],
  },
  over: 'The accounts server answers again.',
  look: async (cx) => (await status(cx)).said,
};
