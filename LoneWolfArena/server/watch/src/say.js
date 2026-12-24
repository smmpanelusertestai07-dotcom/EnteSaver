// WHAT A LOOK CAN SAY. Every check answers with one of these four and nothing else:
//
//   ok(n)          all is well
//   bad(kind, n)   it is not: kind names the trouble, and the check's `says` has a sentence for it
//   blind(why)     it cannot tell (no answer from a database, a table that is not there): never counted as good, and
//                  never as bad
//   off(why)       what it looks at is not set up here (an address nobody gave), or the owner closed it: nothing to see,
//                  nothing wrong, and nothing that could be said to be well again
//
// n holds numbers only, and totals only: never a player, an order, an address or what one person paid. They are what the
// messages fill in and what GET /numbers shows.
export const ok = (n = {}, why = '') => ({ state: 'ok', kind: why, n });
export const bad = (kind, n = {}) => ({ state: 'bad', kind, n });
export const blind = (why, n = {}) => ({ state: 'unknown', kind: why, n });
export const off = (why, n = {}) => ({ state: 'off', kind: why, n });

/** What there is to do when nobody has to do anything by hand. */
export const AGENT = 'Nothing: the agent is on it.';

/** An answer slower than this keeps a player waiting. */
export const SLOW_MS = 3000;

/** A good answer, judged by how long it took (a: look.js ask). */
export const inTime = (a, n = {}, why = '') =>
  ({ ...(a.ms > SLOW_MS ? bad('slow', { ...n, s: Math.round(a.ms / 1000) }) : ok(n, why)), ms: a.ms });
