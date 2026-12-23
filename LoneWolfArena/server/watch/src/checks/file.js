// THE FILE for download: /get leads to it, it is there and it is an Android app: its first bytes say so, the rest is not
// fetched. It is kept in parts of some megabytes, so each look also asks for one byte somewhere else in it, at another
// place each time: within four hours every part has been asked for once.
import { AGENT, bad, inTime, off, ok } from '../say.js';
import { minutes } from '../look.js';
import { siteOf } from './site.js';

const EVERY = 15;
const PLACES = 16;

const APP_MIN = 5 * 1024 * 1024;                  // no build of the game is smaller
const isZip = (b) => b?.length === 4 && b[0] === 0x50 && b[1] === 0x4b && b[2] === 3 && b[3] === 4;      // (every Android app is a ZIP)

export default {
  id: 'file',
  every: EVERY,
  asks: true,
  must: true,
  after: ['site'],
  says: {
    down: ['The game cannot be downloaded.', 'The website opens, but its download button leads nowhere.', AGENT],
    broken: ['The file for download is not whole.', 'Phones cannot install what they get.', AGENT],
    slow: ['The download takes {s} seconds to begin.', 'Visitors think that the button does nothing.', AGENT],
  },
  over: 'The game can be downloaded again.',
  async look(cx) {
    const at = siteOf(cx);
    if (!at) return off('no_address');
    return cx.twice(async () => {
      const to = await cx.ask(at, '/get');
      if (to.status !== 302) return bad('down');
      if (to.location === '/') return ok({}, 'not_out');               // (the site's own state: soon, or paused)
      if (!to.location.startsWith('/dl/')) return bad('down');
      const a = await cx.ask(at, to.location, { first: 4 });
      if (a.status !== 200) return bad('down');
      if (!isZip(a.first)) return bad('broken');
      const part = (n) => cx.ask(at, to.location, { first: 1, headers: { range: `bytes=${n}-${n}` } });
      const size = a.size || (await part(0)).size;                     // (an answer on its way here can lose its length)
      if (size > 0 && size < APP_MIN) return bad('broken');
      const b = await part(Math.floor((size * (Math.floor(cx.now / minutes(EVERY)) % PLACES)) / PLACES));
      return b.status === 206 && b.first?.length === 1 ? inTime(a, { mb: Math.round(size / 1048576) }) : bad('broken');
    });
  },
};
