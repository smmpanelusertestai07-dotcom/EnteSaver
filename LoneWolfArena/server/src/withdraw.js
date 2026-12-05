// WITHDRAW (SERVER.txt; the contract's part A). POST /v1/withdraw {upi, amount} -> {wid, amount,
// state: "requested", note, coins, win_coins, bought}: takes WINNING coins only (accounts.win_coins,
// from paid match prizes) and records a request. There is no payout code: the owner pays it by hand
// and answers it in the admin panel ('paid' with a note such as the bank reference, or 'rejected'
// with the reason, the coins going back to WINNING); the player sees the state and the note in /v1/tx.
// amount: one of the runtime setting withdraw_amounts (400 "bad" else, as before); 402 "buy" {need,
// bought}: the account has not bought coins for at least the runtime setting withdraw_min_bought
// rupees (the owner's rule, 5 Dec 2026: the welcome bonus of an account that never paid can never
// be taken out, even after it was won as DIAMONDS; 0 = no such rule); 402 "win": enough coins but
// not enough WINNING coins; 402 "coins": not enough coins at all; 429 "slow": more than
// WITHDRAWS_PER_DAY requests in 24 hours; 403 "off" / 503 "maintenance" (index.js).
//
// BOUGHT (accounts.bought_paise, migration 0009): the price of the account's coin orders that were
// really paid, plus the BOUGHT total of every account RESTORE COINS moved into it, however deep.
// It is kept in step by the batches that change it (src/pay.js credit, src/accounts.js recover) and
// only ever grows, so this call reads one column: the gate below checks it in the same batch that
// takes the coins (D1 runs one batch at a time: an order paid at the same moment is either before
// the gate, and counts, or after it). `bought` in the answers is it in whole rupees (rounded down).
// A request made before the rule, or while it was off, stays as it is.
import { authenticate } from './auth.js';
import { DAY, WITHDRAWS_PER_DAY } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { cfgOf } from './settings.js';
import { randomHex, rupeesOf } from './util.js';

const UPI_RE = /^[a-zA-Z0-9._-]{2,64}@[a-zA-Z]{2,32}$/;
export const WITHDRAW_NOTE = 'Withdrawal request received. It is paid to your UPI ID after the owner checks it.';

export async function withdraw(cx) {
  const b = parseJson(cx.raw);
  const upi = typeof b.upi === 'string' ? b.upi.trim() : '';
  const cfg = await cfgOf(cx);
  if (!UPI_RE.test(upi) || !cfg.withdraw_amounts.includes(b.amount)) throw bad();
  const need = cfg.withdraw_min_bought; // rupees
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  // (only this account's own requests: after an admin DELETE the same phone's new account has the
  // same id, and the old one's rows stay for the books)
  const n = await db
    .prepare('SELECT COUNT(*) AS n FROM withdrawals WHERE pid = ?1 AND created > ?2 AND created >= (SELECT created FROM accounts WHERE id = ?1)')
    .bind(acct.id, cx.now - DAY)
    .first();
  if (Number(n.n) >= WITHDRAWS_PER_DAY) throw new HttpError(429, 'slow');
  const wid = 'WD' + randomHex(8).toUpperCase();
  const op = randomHex(16);
  const r = await db.batch([
    // the gate: only winning coins can be withdrawn, and only by an account that bought coins
    db
      .prepare(`UPDATE accounts SET coins = coins - ?3, win_coins = win_coins - ?3, op = ?2
        WHERE id = ?1 AND closed = 0 AND win_coins >= ?3 AND coins >= ?3 AND bought_paise >= ?4`)
      .bind(acct.id, op, b.amount, need * 100),
    db
      .prepare(`INSERT INTO withdrawals (wid, pid, upi, amount, state, created, op)
        SELECT ?4, id, ?5, ?3, 'requested', ?6, ?2 FROM accounts WHERE id = ?1 AND op = ?2`)
      .bind(acct.id, op, b.amount, wid, upi, cx.now),
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal) SELECT id, -?3, -?3, 'withdraw', ?4, ?5, coins
        FROM accounts WHERE id = ?1 AND op = ?2`)
      .bind(acct.id, op, b.amount, wid, cx.now),
    db.prepare('SELECT coins, win_coins, bought_paise FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  const a = r[3].results[0];
  if (r[0].meta.changes !== 1) {
    if (a && a.bought_paise < need * 100) throw new HttpError(402, 'buy', { need, bought: rupeesOf(a.bought_paise) });
    throw new HttpError(402, a && a.coins >= b.amount ? 'win' : 'coins');
  }
  return ok({ wid, amount: b.amount, state: 'requested', note: WITHDRAW_NOTE, coins: a.coins, win_coins: a.win_coins, bought: rupeesOf(a.bought_paise) }, cx.now);
}
