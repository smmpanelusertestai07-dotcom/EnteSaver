// THE WEBSITE answers, asked the way every visitor comes (its public name, its certificate).
import { AGENT, bad, inTime, off } from '../say.js';

/** The website's address without a path, or null. */
export const siteOf = (cx) => /^https:\/\/[A-Za-z0-9.-]+/.exec(String(cx.set.SITE_URL ?? '').trim())?.[0] ?? null;

export default {
  id: 'site',
  every: 5,
  asks: true,
  must: true,
  says: {
    down: ['The website does not open.', 'Nobody new can get the game. Players who have it play on.', AGENT],
    certificate: ['The website has no valid certificate.', 'Phones warn every visitor not to open it. Nobody new can get the game.', AGENT],
    slow: ['The website takes {s} seconds to open.', 'Visitors leave before they see it.', AGENT],
  },
  over: 'The website opens again.',
  async look(cx) {
    const at = siteOf(cx);
    if (!at) return off('no_address');
    return cx.twice(async () => {
      const a = await cx.ask(at, '/');
      if (a.status === 200 && /\bhtml\b/.test(a.type)) return inTime(a);
      return bad(a.status === 525 || a.status === 526 ? 'certificate' : 'down');       // (what Cloudflare says for one that is not good)
    });
  },
};
