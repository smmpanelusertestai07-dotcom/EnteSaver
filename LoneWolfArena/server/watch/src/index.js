// THE WATCH ("wa-watch", README.txt): looks every five minutes whether the accounts server, the match server, the relay,
// the pay page and the website answer, whether the coins fit the book and whether anything waits too long, remembers it
// in a database of its own and tells the owner. It writes to nobody else's and switches nothing.
//
//   scheduled                one run (run.js)
//   GET, HEAD /ok/<word>     for an alarm outside (ok.js)
//   GET /numbers             for the agent (numbers.js)
//   everything else          404
//
// This main module exports only the handlers (../../relay/test/entry.test.mjs says why).
import { CHECKS } from './checks/all.js';
import { isSecret, nothing } from './http.js';
import { numbersPage } from './numbers.js';
import { okPage } from './ok.js';
import { momentOf, run } from './run.js';

export default {
  async fetch(req, env) {
    const { pathname } = new URL(req.url);
    const [, page, word, more] = pathname.split('/');
    if (req.method !== 'GET' && req.method !== 'HEAD') return nothing();
    if (page === 'ok' && more === undefined && isSecret(word, env.OK_WORD)) return okPage(CHECKS, env, Date.now());
    if (pathname === '/numbers' && req.method === 'GET' && isSecret(req.headers.get('x-watch-key'), env.NUMBERS_KEY, 32)) return numbersPage(env, Date.now());
    return nothing();
  },

  async scheduled(controller, env) {
    try {
      const { rows } = await run(env, momentOf(controller?.scheduledTime, Date.now()));
      const bad = [...rows.values()].filter((r) => r.state === 'bad' || r.state === 'unknown').map((r) => `${r.id} ${r.kind}`);
      if (bad.length) console.warn(`wa-watch: not well: ${bad.join(', ')}`);
    } catch (e) {
      console.error(`wa-watch: the run failed: ${String(e?.message ?? e).slice(0, 200)}`);
    }
  },
};
