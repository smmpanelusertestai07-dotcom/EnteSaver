// THE SAME COINS A SECOND TIME. A press whose answer got lost on the way was done all the same, and
// a page that was loaded again knows nothing of it: the same press there is a new change with a new
// op. So before ADD, MINUS and BONUS TO ALL the panel looks into the audit log for the same amount
// (ui/panel.js sameBefore, the last TWICE_MS), tells the admin what it found, and sends with his YES
// the newest row he was shown (seen: its n; 0: there was none). A row that came in after that one
// (the lost press itself, still on its way at that moment, or another admin's) refuses the change
// inside its own batch: 409 "twice" {n, at, by, reason}, and the panel asks once more. A call without
// seen is not checked (a script knows what it sends, and its op holds).
import { HttpError } from './http.js';
import { bad, stmt } from './db.js';

export const TWICE_MS = 12 * 3600 * 1000;

// The body's seen; -1: not given.
export function seenOf(b) {
  if (b.seen === undefined) return -1;
  if (!Number.isSafeInteger(b.seen) || b.seen < 0) throw bad('seen', 'Reload the page and try again.');
  return b.seen;
}

// The rows of the same change that came in after `seen`. same: SQL of the batch's parameters: {of:
// whose rows (action, target), wallet, amount, seen}; ?3: now.
const rowsOf = (same) => `FROM admin_log WHERE ${same.of} AND n > ${same.seen} AND at > ?3 - ${TWICE_MS}
  AND json_extract(detail, '$.wallet') = ${same.wallet} AND json_extract(detail, '$.amount') = ${same.amount}`;

// The gate's part: true without a seen, or while no such row is there.
export const notTwice = (same) => `(${same.seen} < 0 OR NOT EXISTS (SELECT 1 ${rowsOf(same)}))`;

// After a refused change: its 409 "twice" when such a row is there, else null (the refusal had
// another reason).
export async function twiceBefore(db, same, params) {
  const r = await stmt(db, `SELECT n, at, user, reason ${rowsOf(same)} AND ${same.seen} >= 0 ORDER BY n DESC LIMIT 1`, params).first();
  return r ? new HttpError(409, 'twice', { n: r.n, at: r.at, by: r.user, reason: r.reason, msg: 'The same was done meanwhile: look at the page, then do it once more if you want both.' }) : null;
}
