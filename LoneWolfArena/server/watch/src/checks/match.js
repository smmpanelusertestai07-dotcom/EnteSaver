// THE MATCH SERVER takes new matches: the one the owner's setting sends them to (match_host: Cloudflare, or a machine of
// our own), chosen as the accounts server chooses it. It is asked for a seat without a signature. One that plays refuses
// that at its door (401 "sig") and nothing comes of it; one that lacks a key or a setting says "match_off".
import { AGENT, bad, inTime, off, ok } from '../say.js';
import { DAY, IST_OFFSET, MINUTE } from '../../../src/config.js';

/** The owner's settings this Worker looks at, as the table holds them: { name: value }. Only what is stored is in it. */
export const settings = (cx) => cx.once('settings', async () => {
  const [rows] = await cx.money.ask([`SELECT k, v FROM config WHERE k IN ('maintenance', 'match_open', 'match_host', 'match_cf_rooms', 'match_cf_day')`]);
  const out = {};
  for (const { k, v } of rows) {
    try {
      out[k] = JSON.parse(v);
    } catch {
      // no value anybody can read: as if it was not there, as the servers take it
    }
  }
  return out;
});

/** The machine's address without a path, or null. */
export const machineOf = (cx) => /^https:\/\/[A-Za-z0-9.-]+(?::[0-9]{1,5})?/.exec(String(cx.set.MATCH_NODE_URL ?? '').trim())?.[0] ?? null;

/** Where new matches are made: { name: 'cf' | 'node', to }, or null when there is no match server at all. */
export function hostOf(cx, set) {
  const cf = cx.set.MATCH ? { name: 'cf', to: 'MATCH' } : null;
  const at = machineOf(cx);
  const node = at ? { name: 'node', to: at } : null;
  return set.match_host === 'node' ? node ?? cf : cf ?? node;
}

/** The machine may start itself again between 03:50 and 05:30 in India, when nobody plays (server/house). */
export const mayRestart = (now) => {
  const m = Math.floor(((now + IST_OFFSET) % DAY) / MINUTE);
  return m >= 230 && m < 330;
};

export default {
  id: 'match',
  every: 5,
  asks: true,
  must: true,
  night: true,
  says: {
    down: ['The match server does not answer.', 'Nobody can start an online match. Matches with bots go on.', AGENT],
    off: ['The match server is there but takes no matches.', 'It lacks a key or a setting. Nobody can start an online match.', AGENT],
    slow: ['The match server takes {s} seconds to answer.', 'A search for a match takes long.', AGENT],
  },
  over: 'The match server takes matches again.',
  async look(cx, was) {
    const set = await settings(cx).catch(() => ({}));       // (no answer from the database: the match server is asked all the same)
    if (set.maintenance || set.match_open === false) return ok({}, 'closed');
    const host = hostOf(cx, set);
    if (!host) return off('no_host');
    const r = await cx.twice(async () => {
      const a = await cx.ask(host.to, '/v1/mm', { method: 'POST' });
      if (a.status === 401) return inTime(a);
      return bad(a.json?.err === 'match_off' ? 'off' : 'down');
    });
    const first = !(was?.bad_n > 0) && was?.kind !== 'restart';
    return r.kind === 'down' && host.name === 'node' && first && mayRestart(cx.now) ? ok({}, 'restart') : r;
  },
};
