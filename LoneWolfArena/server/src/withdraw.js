// WITHDRAW (SERVER.txt; the contract's part A). POST /v1/withdraw {upi, amount, op?} -> {wid, amount,
// state: "requested", note, coins, win_coins, bought, until} (the same op again: that request as it
// is now): takes WINNING coins only (accounts.win_coins, from paid match prizes) and records a
// request. There is no payout code: the owner pays it by hand
// and answers it in the admin panel ('paid' with a note such as the bank reference, or 'rejected'
// with the reason, the coins going back to WINNING); the player sees the state and the note in /v1/tx.
// amount: one of the runtime setting withdraw_amounts (400 "bad" else, as before); 402 "buy" {need,
// bought}: the account has not bought coins for at least the runtime setting withdraw_min_bought
// rupees (the owner's rule, 5 Dec 2026: the welcome bonus of an account that never paid can never
// be taken out, even after it was won as DIAMONDS; 0 = no such rule); 402 "win": enough coins but
// not enough WINNING coins; 402 "coins": not enough coins at all; 429 "slow": more than
// WITHDRAWS_PER_DAY requests in 24 hours; 403 "off" / 503 "maintenance" (index.js).
// AFTER RESTORE COINS: for the runtime setting withdraw_restore_wait_h hours after RESTORE COINS
// moved coins into this account (a 'recover_in' row of this account since it was made), a request
// is refused: 403 "off" {what: "withdraw", why: "restored", until} (until: when it opens; a game
// that does not know `why` says withdrawals are off for now). 0 = no wait. That wait and the day's
// count are checked in the batch that takes the coins, so two requests at once cannot pass them.
// When the settings could not be read at all (settings.js isFallback), 503 "maintenance": no
// request is taken on defaults.
//
// BOUGHT (accounts.bought_paise, migration 0009): the price of the account's coin orders that were
// really paid, plus the BOUGHT total of every account RESTORE COINS moved into it, however deep.
// It is kept in step by the batches that change it (src/pay.js credit, src/accounts.js recover) and
// only ever grows, so this call reads one column: the gate below checks it in the same batch that
// takes the coins (D1 runs one batch at a time: an order paid at the same moment is either before
// the gate, and counts, or after it). `bought` in the answers is it in whole rupees (rounded down).
// A request made before the rule, or while it was off, stays as it is.
//
// NO REQUEST WAITS FOR GOOD (design/MONEY_AUTO.txt W2-W4; migration 0012 claimed_at, req_op,
// auto_return). Paying stays the owner's one action; everything around it is automatic:
// - a request made while the Worker variable WITHDRAW_AUTO_RETURN was "true" (config.js autoReturn;
//   auto_return 1) is returned by the cron when nobody answered it (sweepWithdrawals): WITHDRAW_WAIT
//   after it was made, and, once the owner claimed it (the admin panel's CLAIM, "I am paying this one
//   now", which sets claimed_at), no sooner than CLAIM_WAIT after the claim: state 'rejected', by
//   'SERVER', a note that says why, its diamonds back to WINNING with a withdraw_back row;
// - its player cancels such a request while the owner has not claimed it (POST
//   /v1/withdraw/cancel): the same, by 'PLAYER';
// - op (optional: the phone's token for one request): the same op again answers that request and
//   takes nothing (409 "op" when it comes with another UPI ID or amount).
// The return and the cancel are safe only while the owner CLAIMs a request before he pays it: the
// admin panel shows the UPI ID of such a request only once it is claimed, and takes PAID only from
// the admin who claimed it (admin/src/withdrawals.js). So the variable stays off until the panel
// has CLAIM. A request made while it is off (auto_return 0; every request made before migration
// 0012 too) never comes back by itself and cannot be cancelled: the owner answers it, as before.
// Turning it on or off changes only the requests made after.
// The owner's answer (PAID, REJECT), the cron's return and the player's cancel each need state
// 'requested' in the first statement of their batch: of any two, only the first changes anything.
// Returned diamonds go to the account the player uses now (HOME: after RESTORE COINS, the account
// the coins moved to), as the panel's REJECT does; when that account is gone (deleted), nothing goes
// back (its coins were written off with it) and the note says so.
// While a request waits, /v1/tx shows in its note when it comes back by itself, that moment in
// `until`, and in `cancel` whether the player may cancel it now (withdrawalView; an answered request
// keeps the three fields it always had).
import { authenticate, present } from './auth.js';
import { CLAIM_WAIT, DAY, MINUTE, WITHDRAWS_PER_DAY, WITHDRAW_SWEEP_N, WITHDRAW_WAIT, autoReturn } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { noteRows } from './notify.js';
import { cfgOf, isFallback, settings } from './settings.js';
import { istTime, randomHex, rupeesOf, statement } from './util.js';

const UPI_RE = /^[a-zA-Z0-9._-]{2,64}@[a-zA-Z]{2,32}$/;
const OP_RE = /^[A-Za-z0-9_-]{16,64}$/;
const WID_RE = /^WD[0-9A-F]{16}$/;
export const WITHDRAW_NOTE = 'Withdrawal request received. It is paid to your UPI ID after the owner checks it.';

const span = (ms) => (ms % DAY === 0 ? `${ms / DAY} day${ms === DAY ? '' : 's'}` : `${Math.round(ms / (60 * MINUTE))} hours`);

// The notes of a request returned without the owner's answer. The player reads each as the request's
// note (1.14 on) and, its first letter small, after "Withdrawal " as its coins-back row's reason
// ("Withdrawal not paid within 3 days: diamonds returned": src/pay.js REASONS, which the games 1.12
// and 1.13 cut at 64 characters); its request row reads "(not paid)" or "(cancelled)". bounced:
// the note of a paid request whose payment the bank returned (the admin panel's BOUNCED, MONEY_AUTO
// W5: admin/src/withdrawals.js bounced), read the same way, its request row "(returned by bank)".
export const BACK_NOTES = Object.freeze({
  late: `Not paid within ${span(WITHDRAW_WAIT)}: diamonds returned`,
  claimed: 'Not paid in time: diamonds returned',
  cancel: 'Cancelled by you: diamonds returned',
  gone: 'Not paid: the account was deleted',
  bounced: 'Returned by the bank: diamonds returned',
});

// When a waiting request comes back by itself: WITHDRAW_WAIT after it was made, and no sooner than
// CLAIM_WAIT after the owner claimed it (a claim never brings it closer); 0 once it was answered,
// and for a request made while the automatic return was off (it never comes back by itself).
export const untilOf = (w) =>
  w.state !== 'requested' || w.auto_return !== 1 ? 0 : Math.max(w.created + WITHDRAW_WAIT, w.claimed_at > 0 ? w.claimed_at + CLAIM_WAIT : 0);

const backBy = (w) => (w.auto_return === 1 ? ` If it is not paid by ${istTime(untilOf(w))}, your diamonds come back by themselves.` : '');

// A request as the player sees it (/v1/tx rows' withdrawal, the cancel's answer; w: pid, upi, state,
// note, created, claimed_at, auto_return; me: the caller): {upi, state, note}, and while it waits its
// note is what happens next, with until (when it comes back by itself; 0: it does not) and cancel
// (whether `me` may cancel it now).
export function withdrawalView(w, me) {
  if (w.state !== 'requested') return { upi: w.upi, state: w.state, note: w.note || '' };
  return {
    upi: w.upi,
    state: w.state,
    note: `${w.claimed_at > 0 ? 'Being paid now' : 'Waiting to be paid'}.${backBy(w)}`,
    until: untilOf(w),
    cancel: w.auto_return === 1 && w.claimed_at === 0 && w.pid === me,
  };
}

// The account a request's diamonds go back to (pid: SQL for the request's account, never a column
// of an outer query): the account itself, or for an account RESTORE COINS closed (closed = 1,
// moved_to set) the end of its moved_to chain (at most 8 hops); NULL when the chain ends at an
// account that is gone. The admin panel's REJECT follows the same chain (admin/src/db.js HOME;
// test/withdraw_auto.test.mjs holds the two equal).
export const HOME = (pid) => `(WITH RECURSIVE hop(id, nxt, n) AS (
    SELECT id, CASE WHEN closed = 1 AND moved_to != '' THEN moved_to END, 0 FROM accounts WHERE id = ${pid}
    UNION ALL
    SELECT a.id, CASE WHEN a.closed = 1 AND a.moved_to != '' THEN a.moved_to END, hop.n + 1 FROM hop JOIN accounts a ON a.id = hop.nxt
      WHERE hop.n < 8)
  SELECT id FROM hop WHERE nxt IS NULL)`;

const REQUEST_SQL = 'SELECT wid, pid, upi, amount, state, note, by, created, claimed_at, auto_return FROM withdrawals WHERE wid = ?1';

// Returns a waiting request without the owner: how 'late' (the cron: its time ran out) or 'cancel'
// (its own player `pid`, while the owner has not claimed it). Only a request made with the automatic
// return on (auto_return 1). One batch: the gate (still 'requested', and the rule holds) sets state
// 'rejected', the note, by, done_at and a fresh token;
// the diamonds go back to WINNING of HOME with a withdraw_back row only where that token is set.
// Returns {done, w: the request after, a: pid's wallets after}.
async function giveBack(env, wid, now, how, pid = '') {
  const db = env.DB;
  const home = HOME('(SELECT pid FROM withdrawals WHERE wid = ?1)');
  // ?1 wid, ?2 the token, ?3 now; cancel: ?4 the note, ?5 the player; late: ?4..?6 the notes, ?7, ?8 the limits
  const P =
    how === 'cancel'
      ? [wid, randomHex(16), now, BACK_NOTES.cancel, pid]
      : [wid, randomHex(16), now, BACK_NOTES.late, BACK_NOTES.claimed, BACK_NOTES.gone, WITHDRAW_WAIT, CLAIM_WAIT];
  const gate =
    how === 'cancel'
      ? `UPDATE withdrawals SET state = 'rejected', note = ?4, by = 'PLAYER', done_at = ?3, op = ?2
          WHERE wid = ?1 AND state = 'requested' AND auto_return = 1 AND claimed_at = 0 AND pid = ?5`
      : `UPDATE withdrawals SET state = 'rejected', by = 'SERVER', done_at = ?3, op = ?2,
            note = CASE WHEN ${home} IS NULL THEN ?6 WHEN claimed_at > 0 THEN ?5 ELSE ?4 END
          WHERE wid = ?1 AND state = 'requested' AND auto_return = 1 AND created <= ?3 - ?7
            AND (claimed_at = 0 OR claimed_at <= ?3 - ?8)`;
  const r = await db.batch([
    statement(db, gate, P),
    statement(
      db,
      `UPDATE accounts SET coins = coins + (SELECT amount FROM withdrawals WHERE wid = ?1),
          win_coins = win_coins + (SELECT amount FROM withdrawals WHERE wid = ?1)
        WHERE id = ${home} AND EXISTS (SELECT 1 FROM withdrawals WHERE wid = ?1 AND op = ?2)`,
      P,
    ),
    statement(
      db,
      `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT h.id, w.amount, w.amount, 'withdraw_back', w.wid, ?3, h.coins, w.note FROM withdrawals w JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?1 AND w.op = ?2`,
      P,
    ),
    db.prepare(REQUEST_SQL).bind(wid),
    db.prepare('SELECT coins, win_coins FROM accounts WHERE id = ?1').bind(pid),
    // the INBOX: wd_late to the HOME, as its ledger row (r[3] and r[4] are read: appended last);
    // nothing for a cancel, the player's own act
    ...(how === 'late'
      ? noteRows(db, await settings(env, now), {
          kind: 'wd_late',
          from: `withdrawals w JOIN accounts h ON h.id = ${home}`,
          where: 'w.wid = ?1 AND w.op = ?2',
          params: P,
          pid: 'h.id',
          ref: 'w.wid',
          num: 'w.amount',
          at: now,
        })
      : []),
  ]);
  return { done: r[0].meta.changes === 1, w: r[3].results[0] ?? null, a: r[4].results[0] ?? null };
}

// The cron's part for withdrawals: returns the requests whose time ran out (made with the automatic
// return on), the oldest first, WITHDRAW_SWEEP_N a run (the rest wait for the next run). A failure
// is logged and that request is tried again next run.
export async function sweepWithdrawals(env, now) {
  const due = await env.DB.prepare(
    `SELECT wid FROM withdrawals WHERE state = 'requested' AND auto_return = 1 AND created <= ?1
        AND (claimed_at = 0 OR claimed_at <= ?2)
      ORDER BY created, wid LIMIT ?3`,
  )
    .bind(now - WITHDRAW_WAIT, now - CLAIM_WAIT, WITHDRAW_SWEEP_N)
    .all();
  let back = 0;
  let failed = 0;
  for (const { wid } of due.results) {
    try {
      if ((await giveBack(env, wid, now, 'late')).done) back++;
    } catch (e) {
      failed++;
      console.error('wa-api sweep: a withdrawal return failed:', e && e.message ? e.message : String(e));
    }
  }
  return { due: due.results.length, back, failed };
}

// POST /v1/withdraw/cancel {wid} -> {coins, win_coins, withdrawal: {wid, amount, upi, state, note}}:
// the player takes back a request the owner has not claimed (a wrong UPI ID, a
// change of mind): state 'rejected', the note "Cancelled by you: diamonds returned", the diamonds
// back to WINNING at once. Sent again: the same answer. 404 "none": no such request of this
// account; 409 "claimed" {until}: the owner is paying it now (it is paid, or comes back by itself
// at until), or it was made while the automatic return was off (until 0: the owner answers it);
// 409 "state" {state}: answered already (paid; rejected by the owner; returned by the cron). Never
// closed by the settings: it gives diamonds back (index.js).
export async function cancelWithdrawal(cx) {
  const b = parseJson(cx.raw);
  if (typeof b.wid !== 'string' || !WID_RE.test(b.wid)) throw bad();
  const acct = await authenticate(cx);
  const r = await giveBack(cx.env, b.wid, cx.now, 'cancel', acct.id);
  const w = r.w;
  if (!w || w.pid !== acct.id) throw new HttpError(404, 'none');
  if (r.done || (w.state === 'rejected' && w.by === 'PLAYER')) {
    return ok({ coins: r.a.coins, win_coins: r.a.win_coins, withdrawal: { wid: w.wid, amount: w.amount, ...withdrawalView(w, acct.id) } }, cx.now);
  }
  if (w.state === 'requested') throw new HttpError(409, 'claimed', { until: untilOf(w) });
  throw new HttpError(409, 'state', { state: w.state });
}

// The account's wallets with the request its phone made with `op` (w* null when there is none).
const BY_OP_SQL = `SELECT a.coins, a.win_coins, a.bought_paise, w.wid, w.pid, w.upi, w.amount, w.state, w.note, w.created, w.claimed_at,
    w.auto_return
  FROM accounts a LEFT JOIN withdrawals w ON w.pid = a.id AND w.req_op = ?2 AND ?2 != '' WHERE a.id = ?1`;

// Why the gate refused, read in the same batch after it: the last RESTORE COINS into this account
// (since it was made) and its requests of the last DAY (?7 now, ?11 DAY).
const READ_WHY = `SELECT (SELECT MAX(l.at) FROM ledger l WHERE l.pid = a.id AND l.kind = 'recover_in' AND l.at >= a.created) AS restored,
    (SELECT COUNT(*) FROM withdrawals x WHERE x.pid = a.id AND x.created > ?7 - ?11 AND x.created >= a.created) AS today
  FROM accounts a WHERE a.id = ?1`;

// A request's answer: the first one's, or the same op's again (its state and note as they are now).
function answer(x, now) {
  const note = x.state === 'requested' ? `${WITHDRAW_NOTE}${backBy(x)}` : x.note;
  const out = { wid: x.wid, amount: x.amount, state: x.state, note, coins: x.coins, win_coins: x.win_coins, bought: rupeesOf(x.bought_paise) };
  return ok({ ...out, until: untilOf(x) }, now);
}

export async function withdraw(cx) {
  const b = parseJson(cx.raw);
  const upi = typeof b.upi === 'string' ? b.upi.trim() : '';
  if (!UPI_RE.test(upi) || (b.op !== undefined && (typeof b.op !== 'string' || !OP_RE.test(b.op)))) throw bad();
  const op = b.op ?? '';
  const cfg = await cfgOf(cx);
  if (isFallback(cfg)) throw new HttpError(503, 'maintenance', { msg: 'Please try again in a minute.' });
  const offered = cfg.withdraw_amounts.includes(b.amount);
  if (!offered && op === '') throw bad();
  const need = cfg.withdraw_min_bought; // rupees
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  // the same op again: the request it made (another UPI ID or amount: 409 "op")
  const replay = (x) => {
    if (x.upi !== upi || x.amount !== b.amount) throw new HttpError(409, 'op');
    return answer(x, cx.now);
  };
  if (op !== '') {
    const x = await db.prepare(BY_OP_SQL).bind(acct.id, op).first();
    if (x && x.wid !== null) return replay(x);
    if (!offered) throw bad();
  }
  // (only this account's own requests: after an admin DELETE the same phone's new account has the
  // same id, and the old one's rows stay for the books)
  const n = await db
    .prepare('SELECT COUNT(*) AS n FROM withdrawals WHERE pid = ?1 AND created > ?2 AND created >= (SELECT created FROM accounts WHERE id = ?1)')
    .bind(acct.id, cx.now - DAY)
    .first();
  if (Number(n.n) >= WITHDRAWS_PER_DAY) throw new HttpError(429, 'slow');
  const wid = 'WD' + randomHex(8).toUpperCase();
  const auto = autoReturn(cx.env) ? 1 : 0;
  const wait = cfg.withdraw_restore_wait_h * 60 * MINUTE;
  // ?1 the account, ?2 this batch's token, ?3 amount, ?4 the BOUGHT it needs (paise), ?5 wid, ?6 upi, ?7 now, ?8 op,
  // ?9 auto_return, ?10 the wait after RESTORE COINS (ms), ?11 DAY, ?12 WITHDRAWS_PER_DAY
  const P = [acct.id, randomHex(16), b.amount, need * 100, wid, upi, cx.now, op, auto, wait, DAY, WITHDRAWS_PER_DAY];
  const r = await db.batch([
    // the gate: only winning coins can be withdrawn, only by an account that bought coins, one
    // request per op, none while the wait after RESTORE COINS runs, at most WITHDRAWS_PER_DAY a DAY
    statement(
      db,
      `UPDATE accounts SET coins = coins - ?3, win_coins = win_coins - ?3, op = ?2
        WHERE id = ?1 AND closed = 0 AND win_coins >= ?3 AND coins >= ?3 AND bought_paise >= ?4
          AND (?8 = '' OR NOT EXISTS (SELECT 1 FROM withdrawals WHERE pid = ?1 AND req_op = ?8))
          AND (?10 = 0 OR NOT EXISTS (SELECT 1 FROM ledger l WHERE l.pid = ?1 AND l.kind = 'recover_in'
            AND l.at > ?7 - ?10 AND l.at >= accounts.created))
          AND (SELECT COUNT(*) FROM withdrawals x WHERE x.pid = ?1 AND x.created > ?7 - ?11
            AND x.created >= accounts.created) < ?12`,
      P,
    ),
    statement(
      db,
      `INSERT INTO withdrawals (wid, pid, upi, amount, state, created, op, req_op, auto_return)
        SELECT ?5, id, ?6, ?3, 'requested', ?7, ?2, ?8, ?9 FROM accounts WHERE id = ?1 AND op = ?2`,
      P,
    ),
    statement(
      db,
      `INSERT INTO ledger (pid, d, w, kind, ref, at, bal) SELECT id, -?3, -?3, 'withdraw', ?5, ?7, coins
        FROM accounts WHERE id = ?1 AND op = ?2`,
      P,
    ),
    db.prepare(BY_OP_SQL).bind(acct.id, op),
    statement(db, READ_WHY, P),
  ]);
  const a = present(r[3].results[0]);
  if (r[0].meta.changes === 1) {
    return answer({ ...a, wid, pid: acct.id, upi, amount: b.amount, state: 'requested', note: '', created: cx.now, claimed_at: 0, auto_return: auto }, cx.now);
  }
  if (op !== '' && a.wid !== null) return replay(a); // the same op at the same moment: that one made it
  const why = r.at(-1).results[0];
  if (why && wait > 0 && why.restored !== null && why.restored + wait > cx.now) {
    throw new HttpError(403, 'off', { what: 'withdraw', why: 'restored', until: why.restored + wait });
  }
  if (why && Number(why.today) >= WITHDRAWS_PER_DAY) throw new HttpError(429, 'slow');
  if (a.bought_paise < need * 100) throw new HttpError(402, 'buy', { need, bought: rupeesOf(a.bought_paise) });
  throw new HttpError(402, a.coins >= b.amount ? 'win' : 'coins');
}
