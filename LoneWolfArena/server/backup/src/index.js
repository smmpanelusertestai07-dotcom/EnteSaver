// Wolf Arena's weekly backup ("wa-backup", README.txt): a Worker with no route and one daily cron.
//   scheduled  first the backup of the game's money database (src/snapshot.js: it copies on Sundays,
//              IST, when the last good copy is 7 or more days old, and every night while a table that
//              only grows is not copied to its end), then the crash database's
//              retention (src/prune.js). The backup goes first and each part has its own try/catch:
//              a run over the CPU limit ends the whole invocation, so the money copy never waits
//              behind the crash prune.
//   fetch      404 always (no workers.dev address either: wrangler.toml).
// It imports nothing of ../src (wa-api's code). This main module exports only the handlers
// (../relay/test/entry.test.mjs checks it).
import { prune } from './prune.js';
import { backup } from './snapshot.js';

const NOT_FOUND = JSON.stringify({ ok: false, err: 'route' });
const HEADERS = { 'content-type': 'application/json; charset=utf-8', 'cache-control': 'no-store', 'x-content-type-options': 'nosniff' };
const errorOf = (e) => (e && e.message ? e.message : String(e));

export default {
  async fetch() {
    return new Response(NOT_FOUND, { status: 404, headers: HEADERS });
  },

  async scheduled(controller, env) {
    const now = controller?.scheduledTime ?? Date.now();
    try {
      const b = await backup(env, now);
      if (b.why) console.warn(`wa-backup: no backup: ${b.why}`);
      else if (b.due) {
        const why = [b.error, b.skipped_size?.length && `not whole: ${b.skipped_size.join(', ')}`, ...Object.entries(b.behind ?? {}).map(([t, n]) => `${t}: ${n} rows to go`)];
        console.log(`wa-backup: run ${b.run} ${b.state}${why.filter(Boolean).map((w) => `: ${w}`).join('')}`);
      }
    } catch (e) {
      console.error('wa-backup: the backup failed:', errorOf(e));
    }
    try {
      const p = await prune(env, now);
      if (p.why) console.warn(`wa-backup: no prune: ${p.why}`);
      else console.log(`wa-backup: pruned ${Object.entries(p.deleted).map(([t, n]) => `${t} ${n}`).join(', ')}`);
    } catch (e) {
      console.error('wa-backup: the prune failed:', errorOf(e));
    }
  },
};
