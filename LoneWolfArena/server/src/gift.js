// GIFTS between players (SERVER.txt; the contract's part E): the spectator's SEND COINS.
//   POST /v1/gift {to, amount, op} -> {coins, win_coins, gift: {to, name, amount}}
// Moves DEPOSIT coins only: the sender's deposit (coins - win_coins) must cover the amount, so a
// gift never touches winning coins on either side, and the receiver gets them as DEPOSIT (which
// cannot be withdrawn). Only coins an account bought can be sent: it never sends more than it
// bought on this account, less what it sent, plus its gifts the admin gave back (src/giftrules.js).
// Atomic: one D1 batch whose first statement is the gate (the sender's deposit and what it bought,
// the day's cap, an open receiver that is not the sender, an op not used before) and stamps a fresh
// token on the sender; the receiver's credit, both ledger rows (kind 'gift', note = the other
// player's name) and the gift's own row run only where that token is stamped.
// Idempotent: op is the phone's token for this gift; the same op again answers what the first
// call answered and moves nothing (409 "op" if it comes with another receiver or amount). The op
// is looked up first, so a retry of a used op answers that way whatever else it carries (an amount
// not offered, the sender itself as the receiver). An op belongs to one life of the account: after
// an admin DELETE the same phone's new account has the same id (the old rows stay for the books),
// and an op the old account used answers 409 "op" there.
// Errors: 400 "amount" {amounts} (not one of cfg.gift_amounts); 401 "hello" (the sender's account
// was removed while the gift was on its way: nothing moved); 402 "bought" {sendable} (more than the
// account bought; sendable: what it can send now); 402 "deposit" {deposit}; 404 "to" (no such open
// account, or the sender); 429 "cap" {left} (cfg.gift_daily_max for this IST day, counted from the
// sender's 'gift' ledger rows of this life); 403 "off" / 503 "maintenance" (index.js).
import { authenticate, closedError } from './auth.js';
import { DAY, IST_OFFSET } from './config.js';
import { NEVER, allowSql, heldSql, movedSql, sendableOf } from './giftrules.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { cfgOf } from './settings.js';
import { ID_RE, istDay, randomHex, statement } from './util.js';

const OP_RE = /^[A-Za-z0-9_-]{16,64}$/;

// The gift of op (?2) the sender (?1) made, if any; old_op: in an earlier life of the account.
const OP_READ = `SELECT g.rid, g.amount, g.name, g.coins AS g_coins, g.win_coins AS g_win, g.at < s.created AS old_op
  FROM accounts s JOIN gifts g ON g.pid = s.id AND g.op = ?2 WHERE s.id = ?1`;

const answer = (g, now) => ok({ coins: g.g_coins, win_coins: g.g_win, gift: { to: g.rid, name: g.name, amount: g.amount } }, now);

// The day's first moment (unix ms) of the IST day `now` falls on.
const istDayStart = (now) => istDay(now) * DAY - IST_OFFSET;

// The sender as the gift rules read it (s: its row; ?1 its id, ?5 the day's start, ?10 the hold's
// edge). skip: SQL that is true when the sums of src/giftrules.js are not needed (they read 0).
//   sent      coins it sent as gifts this IST day (this life)
//   may       what it may send by the count, held coins included
//   may_now   what it may send by the count now (held coins left out)
//   held      coins it bought that are still held
//   moved_at  its latest RESTORE COINS that moved DEPOSIT coins in (NULL: none)
const SENDER = (skip) => `s.coins, s.win_coins, s.closed, s.created, s.gift_block AS block,
    (SELECT COALESCE(SUM(-d), 0) FROM ledger WHERE pid = ?1 AND kind = 'gift' AND d < 0 AND at >= MAX(?5, s.created)) AS sent,
    CASE WHEN ${skip} THEN 0 ELSE ${allowSql('s', '?1', NEVER)} END AS may,
    CASE WHEN ${skip} THEN 0 ELSE ${allowSql('s', '?1', '?10')} END AS may_now,
    CASE WHEN ${skip} THEN 0 ELSE ${heldSql('s', '?1', '?10')} END AS held,
    ${movedSql('s', '?1')} AS moved_at`;

// the gift went through (the gate stamped the token), or it is a retry of one: nothing more to read
const SKIP = '(s.op = ?2 OR g.rid IS NOT NULL)';

// The batch's last statement (r[5]): the sender, the receiver, and the gift of this op in this life
// of the account (old_op: one of an earlier life has it).
const READ = `SELECT ${SENDER(SKIP)}, r.closed AS rclosed,
    g.rid, g.amount, g.name, g.coins AS g_coins, g.win_coins AS g_win,
    EXISTS (SELECT 1 FROM gifts o WHERE o.pid = ?1 AND o.op = ?7 AND o.at < s.created) AS old_op
  FROM accounts s LEFT JOIN accounts r ON r.id = ?4
    LEFT JOIN gifts g ON g.pid = s.id AND g.op = ?7 AND g.at >= s.created
  WHERE s.id = ?1`;

export async function gift(cx) {
  const b = parseJson(cx.raw);
  if (typeof b.to !== 'string' || !ID_RE.test(b.to) || typeof b.op !== 'string' || !OP_RE.test(b.op)) throw bad();
  const acct = await authenticate(cx);
  const cfg = await cfgOf(cx);
  const db = cx.env.DB;
  // the edges of the gift waits (giftrules.js giftEdges): none of them runs
  const e = { age: NEVER, hold: NEVER, restore: NEVER };
  // ?1 the sender, ?2 the token, ?3 amount, ?4 the receiver, ?5 the day's start, ?6 the day's cap,
  // ?7 op, ?8 now; the gift rules' own: ?9 the account age's edge, ?10 the hold's edge, ?11 the
  // restore wait's edge, ?12 the receiver's day limit (0: none)
  const P = [acct.id, randomHex(16), b.amount, b.to, istDayStart(cx.now), cfg.gift_daily_max, b.op, cx.now, e.age, e.hold, e.restore, 0];
  const replay = (g) => {
    if (g.rid === b.to && g.amount === b.amount) return answer(g, cx.now);
    throw new HttpError(409, 'op');
  };
  const offered = Number.isSafeInteger(b.amount) && cfg.gift_amounts.includes(b.amount);
  if (!offered || b.to === acct.id) {
    // a gift that cannot be made: first the op (a retry of a gift made gets that gift's answer, or
    // 409 "op"), then what is wrong with it
    const g = await statement(db, OP_READ, [acct.id, b.op]).first();
    if (g && g.old_op) throw new HttpError(409, 'op');
    if (g) return replay(g);
    if (!offered) throw new HttpError(400, 'amount', { amounts: cfg.gift_amounts });
    throw new HttpError(404, 'to');
  }
  const stamped = 'EXISTS (SELECT 1 FROM accounts WHERE id = ?1 AND op = ?2)';
  const r = await db.batch([
    // the gate (the gift rules: src/giftrules.js)
    statement(
      db,
      `UPDATE accounts SET coins = coins - ?3, op = ?2
        WHERE id = ?1 AND closed = 0 AND ?4 != ?1
          AND coins - win_coins - ${heldSql('accounts', '?1', '?10')} >= ?3
          AND EXISTS (SELECT 1 FROM accounts r WHERE r.id = ?4 AND r.closed = 0)
          AND NOT EXISTS (SELECT 1 FROM gifts WHERE pid = ?1 AND op = ?7)
          AND (SELECT COALESCE(SUM(-d), 0) FROM ledger WHERE pid = ?1 AND kind = 'gift' AND d < 0 AND at >= MAX(?5, accounts.created)) + ?3 <= ?6
          AND ${allowSql('accounts', '?1', '?10')} >= ?3`,
      P,
    ),
    statement(db, `UPDATE accounts SET coins = coins + ?3 WHERE id = ?4 AND ${stamped}`, P),
    statement(
      db,
      `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT s.id, -?3, 0, 'gift', r.id, ?8, s.coins, r.name FROM accounts s JOIN accounts r ON r.id = ?4
        WHERE s.id = ?1 AND s.op = ?2`,
      P,
    ),
    statement(
      db,
      `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT r.id, ?3, 0, 'gift', s.id, ?8, r.coins, s.name FROM accounts s JOIN accounts r ON r.id = ?4
        WHERE s.id = ?1 AND s.op = ?2`,
      P,
    ),
    statement(
      db,
      `INSERT INTO gifts (pid, op, rid, amount, name, at, coins, win_coins)
        SELECT s.id, ?7, r.id, ?3, r.name, ?8, s.coins, s.win_coins FROM accounts s JOIN accounts r ON r.id = ?4
        WHERE s.id = ?1 AND s.op = ?2`,
      P,
    ),
    statement(db, READ, P),
  ]);
  const g = r[5].results[0];
  if (!g) throw new HttpError(401, 'hello'); // the sender's row went (an admin DELETE) since the auth
  if (r[0].meta.changes === 1) return answer(g, cx.now);
  if (g.rid !== null) return replay(g);
  if (g.old_op) throw new HttpError(409, 'op');
  if (g.closed) throw await closedError(cx.env, acct.id);
  if (g.rclosed === null || g.rclosed !== 0) throw new HttpError(404, 'to');
  if (g.may < b.amount) throw new HttpError(402, 'bought', { sendable: sendableOf(g, e) });
  const deposit = g.coins - g.win_coins;
  if (deposit < b.amount) throw new HttpError(402, 'deposit', { deposit });
  const left = Math.max(0, cfg.gift_daily_max - g.sent);
  if (b.amount > left) throw new HttpError(429, 'cap', { left });
  throw new HttpError(409, 'state');
}
