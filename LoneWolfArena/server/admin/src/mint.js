// THE MINT LIMIT (money v3 M12; the wa-admin secret ADMIN_MINT_DAY_MAX, no limit without it): the
// most COINS the panel may create in any 24 hours, all admins together. Three changes create coins
// on an admin's word, and each needs a reason (its audit row's reason): ADD (users.js coins), BONUS
// TO ALL (home.js bonusAll: its total) and CREDIT THIS ORDER (books.js creditOrder: the order's
// coins, for a payment no automatic check confirmed). Each one checks the limit inside its own
// guarded batch (db.js: the gate statement), so two changes at the same moment never pass it
// together, whichever admins make them. Their audit rows of the last 24 hours are the count.
// MINUS, REJECT, BOUNCED, FORCE REFUND, a recovery and RESTORE COINS give back or move coins that
// were there: they never count and are never refused by it.
// The secret is a whole number of coins (0: no limit). Anything else is a mistake that must not
// pass for "no limit": those three changes are refused (503 "mint_cfg") until it is fixed.
import { HttpError } from './http.js';
import { DAY } from '../../src/config.js';

export const MINT_MAX = 1e9;
const MINT_RE = /^[0-9]{1,10}$/;

// The limit in coins (0: none), or null when the secret is not a whole number.
export function mintLimitOf(env) {
  const v = env.ADMIN_MINT_DAY_MAX;
  if (v === undefined || v === null || v === '') return 0;
  const t = String(v).trim();
  return MINT_RE.test(t) && Number(t) <= MINT_MAX ? Number(t) : null;
}

// The limit a change that creates coins works with; 503 "mint_cfg" when the secret is unusable.
export function mintLimit(env) {
  const limit = mintLimitOf(env);
  if (limit === null) {
    console.error('wa-admin: ADMIN_MINT_DAY_MAX is not a whole number of coins: ADD, BONUS TO ALL and CREDIT THIS ORDER are refused');
    throw new HttpError(503, 'mint_cfg', { why: 'mint_cfg', msg: 'The daily limit of added COINS is set wrong (ADMIN_MINT_DAY_MAX): the owner must fix it.' });
  }
  return limit;
}

// The COINS the panel created in the 24 hours before `now` (SQL of a parameter), from the audit rows.
export const mintUsedSql = (now) => `(SELECT COALESCE(SUM(CASE action WHEN 'coins_add' THEN json_extract(detail, '$.amount')
    WHEN 'bonus_all' THEN json_extract(detail, '$.total') ELSE json_extract(detail, '$.coins') END), 0)
  FROM admin_log WHERE action IN ('coins_add', 'bonus_all', 'order_credit') AND at > ${now} - ${DAY})`;

// The gate's part (?3: now): true with no limit (lim, SQL: 0), or while `amount` (SQL) more stays
// within it.
export const mintOk = (lim, amount) => `(${lim} = 0 OR ${mintUsedSql('?3')} + ${amount} <= ${lim})`;

// After a refused change that would have created `amount` coins: its 409 "mint" {why, limit, used,
// left} when the limit is what it passes now, else null (the refusal had another reason).
export async function overMint(db, now, limit, amount) {
  if (!limit || !(amount > 0)) return null;
  const { used } = await db.prepare(`SELECT ${mintUsedSql('?1')} AS used`).bind(now).first();
  if (used + amount <= limit) return null;
  const left = Math.max(0, limit - used);
  return new HttpError(409, 'mint', {
    why: 'mint', limit, used, left,
    msg: `The panel adds at most ${limit} COINS in 24 hours (ADD, BONUS, CREDIT): ${left} left now.`,
  });
}
