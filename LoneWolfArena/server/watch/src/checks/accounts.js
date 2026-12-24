// A NEW PLAYER can still make an account: how many there are and how many the owner's setting max_accounts lets in, worked
// out as the accounts server does (every row counts, closed ones too) without making one.
//
// Counting every row at every look would read the whole table 288 times a day, so the count is that of the last full look
// (ledger.js, once an hour) and what came in since, from the highest row number: one row read.
import { bad, blind, off, ok } from '../say.js';
import { status } from './api.js';

const NEAR = 0.8;

export default {
  id: 'accounts',
  every: 5,
  must: ['full'],
  night: ['full'],
  after: ['api', 'login'],
  again: 24,
  says: {
    full: ['No new player can come in: all {cap} accounts are taken.', 'Everybody who installs the game now is refused. Players who have an account play on.', 'In the panel: SETTINGS, PLAYER LIMIT, a higher number.'],
    near: ['{n} of {cap} accounts are taken.', 'When they are all taken, new players are refused.', 'In the panel: SETTINGS, PLAYER LIMIT, a higher number.'],
  },
  over: 'There is room for new players again.',
  async look(cx) {
    const full = cx.kept('ledger');
    const [{ cfg }, [[r]]] = await Promise.all([
      status(cx),
      cx.money.ask([full.at ? 'SELECT COALESCE(MAX(rowid), 0) AS n FROM accounts' : 'SELECT COUNT(*) AS n FROM accounts']),
    ]);
    if (!Number.isSafeInteger(cfg?.max_accounts)) return blind('no_answer');
    const n = full.at ? Math.max(0, full.accounts + r.n - full.top) : r.n;
    const cap = cfg.max_accounts;
    const seen = { n, cap, pct: cap ? Math.floor((n * 100) / cap) : 100 };
    if (cap === 0) return off('closed', seen);                         // (the owner's own way to let nobody new in)
    if (n >= cap) return bad('full', seen);
    return n >= cap * NEAR ? bad('near', seen) : ok(seen);
  },
};
