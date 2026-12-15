// GIFT RULES (src/gift.js): what an account may send as gifts, as SQL over its ledger, and the
// edges of the gift waits. Only constants are imported, so wa-admin can use it too without the
// API's own code.
//
//   An account never sends more coins than it bought on this account (since it was made), plus
//   coins the admin panel gave back to it from its gifts. The welcome bonus, admin coins, BONUS TO
//   ALL, refunds, prizes, coins moved in by RESTORE COINS and coins got as gifts do not add to it.
//
// bought: its 'buy' rows of this life (a negative one, a purchase taken back, counts at once);
// held: those bought less than the hold ago (settings gift_hold_h): they count once that time has
// passed, and until then they stay in DEPOSIT, not sent; sent: its 'gift' rows that gave coins in
// this life; back: its gifts of this life given back (gift_backs). The allowance is
// bought - sent + back. "This life": since accounts.created (an admin DELETE removes the row, and
// the same phone's new account starts again).
import { DAY, MINUTE } from './config.js';

export const NEVER = Number.MAX_SAFE_INTEGER; // an edge no time reaches: that wait is off
export const HOUR = 60 * MINUTE;

// The edges of the three waits at `now` (NEVER when the setting is 0 or not there):
//   age      an account made after it cannot send yet (gift_min_age_d)
//   hold     coins bought after it are held (gift_hold_h)
//   restore  an account RESTORE COINS moved DEPOSIT coins into after it cannot send yet
//            (gift_restore_wait_h)
export const giftEdges = (cfg, now) => ({
  age: cfg.gift_min_age_d ? now - cfg.gift_min_age_d * DAY : NEVER,
  hold: cfg.gift_hold_h ? now - cfg.gift_hold_h * HOUR : NEVER,
  restore: cfg.gift_restore_wait_h ? now - cfg.gift_restore_wait_h * HOUR : NEVER,
});

// The builders. a: the alias of the account's row (for its created); pid: the SQL of its id, always
// a parameter (?1, ?4); edge: the SQL of the hold's edge (a parameter, or NEVER: no hold).
export const boughtSql = (a, pid, edge) =>
  `(SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE l.pid = ${pid} AND l.kind = 'buy' AND l.at >= ${a}.created AND (l.at <= ${edge} OR l.d < 0))`;

export const heldSql = (a, pid, edge) =>
  `(SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE l.pid = ${pid} AND l.kind = 'buy' AND l.d > 0 AND l.at > ${edge} AND l.at >= ${a}.created)`;

export const sentSql = (a, pid) =>
  `(SELECT COALESCE(SUM(-l.d), 0) FROM ledger l WHERE l.pid = ${pid} AND l.kind = 'gift' AND l.d < 0 AND l.at >= ${a}.created)`;

export const backSql = (a, pid) => `(SELECT COALESCE(SUM(b.amount), 0) FROM gift_backs b WHERE b.pid = ${pid} AND b.gat >= ${a}.created)`;

// what it may send by the count (it can be below 0 for gifts made before this rule)
export const allowSql = (a, pid, edge) => `(${boughtSql(a, pid, edge)} - ${sentSql(a, pid)} + ${backSql(a, pid)})`;

// the latest RESTORE COINS of this life that moved DEPOSIT coins into it (NULL: none)
export const movedSql = (a, pid) =>
  `(SELECT MAX(l.at) FROM ledger l WHERE l.pid = ${pid} AND l.kind = 'recover_in' AND l.d - l.w > 0 AND l.at >= ${a}.created)`;

// What an account can send now. g: its row with coins, win_coins, created, block (gift_block),
// may_now (the allowance at the hold's edge), held and moved_at (the builders above); e: giftEdges.
// 0 while its sending is switched off or a wait of the account runs (a new account, a restore),
// else the allowance, at most its DEPOSIT less the coins still held. It never includes the day's
// limit (gift_daily_max) or anything about a receiver.
export function sendableOf(g, e) {
  if ((g.block & 1) !== 0 || g.created > e.age || (g.moved_at !== null && g.moved_at > e.restore)) return 0;
  return Math.max(0, Math.min(g.may_now, g.coins - g.win_coins - g.held));
}
