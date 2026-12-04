// Small-team testing without real money.
// - POST /v1/testcoins {code}: the team code (Worker secret TEST_TEAM_CODE) gives TEST_COINS once
//   per account, so every tester's phone can play paid custom challenges.
// - POST /v1/withdraw {upi, amount}: TEST MODE only. The request is recorded and the coins are taken,
//   but NO money is ever sent (there is no payout code). Real cash-out stays off: buying coins,
//   staking them and cashing out winnings is an online money game (India, Online Gaming Act 2025).
import { authenticate } from './auth.js';
import { DAY } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { randomHex } from './util.js';

export const TEST_COINS = 1000;
export const WITHDRAW_AMOUNTS = Object.freeze([50, 100]);
export const WITHDRAWS_PER_DAY = 3;
const UPI_RE = /^[a-zA-Z0-9._-]{2,64}@[a-zA-Z]{2,32}$/;

function same(a, b) {
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

export async function testCoins(cx) {
  const b = parseJson(cx.raw);
  const acct = await authenticate(cx);
  const want = String(cx.env.TEST_TEAM_CODE || '');
  const code = typeof b.code === 'string' ? b.code.trim().toUpperCase() : '';
  if (!want || !same(code, want.toUpperCase())) throw new HttpError(403, 'code');
  const db = cx.env.DB;
  const op = randomHex(16);
  const r = await db.batch([
    db.prepare(`UPDATE accounts SET coins = coins + ?3, op = ?2 WHERE id = ?1
        AND NOT EXISTS (SELECT 1 FROM ledger WHERE pid = ?1 AND kind = 'test')`).bind(acct.id, op, TEST_COINS),
    db.prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, ?3, 'test', 'team', ?4, coins
        FROM accounts WHERE id = ?1 AND op = ?2`).bind(acct.id, op, TEST_COINS, cx.now),
    db.prepare('SELECT coins FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  if (r[0].meta.changes !== 1) throw new HttpError(409, 'used');
  return ok({ added: TEST_COINS, coins: r[2].results[0].coins }, cx.now);
}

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
    db.prepare('UPDATE accounts SET coins = coins - ?3, op = ?2 WHERE id = ?1 AND coins >= ?3').bind(acct.id, op, b.amount),
    db.prepare(`INSERT INTO withdrawals (wid, pid, upi, amount, state, created, op)
        SELECT ?4, id, ?5, ?3, 'test', ?6, ?2 FROM accounts WHERE id = ?1 AND op = ?2`).bind(acct.id, op, b.amount, wid, upi, cx.now),
    db.prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, -?3, 'withdraw', ?4, ?5, coins
        FROM accounts WHERE id = ?1 AND op = ?2`).bind(acct.id, op, b.amount, wid, cx.now),
    db.prepare('SELECT coins FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  if (r[0].meta.changes !== 1) throw new HttpError(402, 'coins');
  return ok({ wid, amount: b.amount, state: 'test', note: 'TEST MODE: no money is sent', coins: r[3].results[0].coins }, cx.now);
}
