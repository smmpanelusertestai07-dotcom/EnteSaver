// THE WATCH ("wa-watch", README.txt): looks every five minutes whether the accounts server, the match server, the relay,
// the pay page and the website answer, whether the coins fit the book and whether anything waits too long, and remembers
// it in a database of its own. It writes to nobody else's and switches nothing.
//
//   scheduled   one run (run.js)
//   fetch       404
//
// This main module exports only the handlers (../../relay/test/entry.test.mjs says why).
import { run } from './run.js';

const nothing = () => new Response('Not found\n', { status: 404, headers: { 'content-type': 'text/plain; charset=utf-8', 'cache-control': 'no-store', 'x-content-type-options': 'nosniff' } });

export default {
  async fetch() {
    return nothing();
  },

  async scheduled(controller, env) {
    try {
      const { rows } = await run(env, controller?.scheduledTime ?? Date.now());
      const bad = [...rows.values()].filter((r) => r.state === 'bad' || r.state === 'unknown').map((r) => `${r.id} ${r.kind}`);
      if (bad.length) console.warn(`wa-watch: not well: ${bad.join(', ')}`);
    } catch (e) {
      console.error(`wa-watch: the run failed: ${String(e?.message ?? e).slice(0, 200)}`);
    }
  },
};
