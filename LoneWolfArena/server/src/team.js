// Withdrawals.
// - POST /v1/withdraw {upi, amount}: takes WINNING coins only (accounts.win_coins, from paid match
//   prizes) and records a request (state 'requested'). There is no payout code: the owner pays by
//   hand and may mark it 'paid' or 'rejected' in the database.
import { authenticate } from './auth.js';
import { DAY } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { randomHex } from './util.js';

export const WITHDRAW_AMOUNTS = Object.freeze([50, 100]);
export const WITHDRAWS_PER_DAY = 3;
const UPI_RE = /^[a-zA-Z0-9._-]{2,64}@[a-zA-Z]{2,32}$/;



export async function withdraw(cx) {
  const b = parseJson(cx.raw);
  const acct = await authenticate(cx);
  const upi = typeof b.upi === 'string' ? b.upi.trim() : '';
  if (!UPI_RE.test(upi) || !WITHDRAW_AMOUNTS.includes(b.amount)) throw bad();
  const db = cx.env.DB;
  const n = await db.prepare('SELECT COUNT(*) AS n FROM withdrawals WHERE pid = ?1 AND created > ?2').bind(acct.id, cx.now - DAY).first();
  if (Number(n.n) >= WITHDRAWS_PER_DAY) throw new HttpError(429, 'slow');
  const wid = 'WD' + randomHex(8).toUpperCase();
  const op = randomHex(16);
  const r = await db.batch([
    // only winning coins can be withdrawn
    db.prepare('UPDATE accounts SET coins = coins - ?3, win_coins = win_coins - ?3, op = ?2 WHERE id = ?1 AND win_coins >= ?3 AND coins >= ?3')
      .bind(acct.id, op, b.amount),
    db.prepare(`INSERT INTO withdrawals (wid, pid, upi, amount, state, created, op)
        SELECT ?4, id, ?5, ?3, 'requested', ?6, ?2 FROM accounts WHERE id = ?1 AND op = ?2`).bind(acct.id, op, b.amount, wid, upi, cx.now),
    db.prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal) SELECT id, -?3, -?3, 'withdraw', ?4, ?5, coins
        FROM accounts WHERE id = ?1 AND op = ?2`).bind(acct.id, op, b.amount, wid, cx.now),
    db.prepare('SELECT coins, win_coins FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  const a = r[3].results[0];
  if (r[0].meta.changes !== 1) throw new HttpError(402, a && a.coins >= b.amount ? 'win' : 'coins');
  return ok({ wid, amount: b.amount, state: 'requested', note: 'Withdrawal request received. It is paid to your UPI ID after the owner checks it.', coins: a.coins, win_coins: a.win_coins }, cx.now);
}
