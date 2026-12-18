// GIFTS between players (SERVER.txt; the contract's part E): the spectator's SEND COINS.
//   POST /v1/gift {to, amount, op} -> {coins, win_coins, gift: {to, name, amount}}
//   GET /v1/gift/limits -> {sendable, left, why, until} (giftLimits below: the screen's line)
// Moves DEPOSIT coins only: the sender's deposit (coins - win_coins) must cover the amount, so a
// gift never touches winning coins on either side, and the receiver gets them as DEPOSIT (which
// cannot be withdrawn). Only coins an account bought can be sent: it never sends more than it
// bought on this account, less what it sent, plus its gifts the admin gave back (src/giftrules.js).
// The gift rules' settings (0: that rule is off): coins bought less than gift_hold_h hours ago are
// not sent yet; an account sends nothing until gift_min_age_d days after it was made, nor until
// gift_restore_wait_h hours after RESTORE COINS moved DEPOSIT coins into it; a player gets at most
// gift_receive_max coins a day as gifts. The admin panel can switch sending and/or getting gifts
// off for one account (accounts.gift_block: 1 sending, 2 getting); RESTORE COINS keeps them.
// Atomic: one D1 batch whose first statement is the gate (the sender's deposit and what it bought,
// its waits and switch, the day's caps, an open receiver that is not the sender and may get gifts,
// an op not used before) and stamps a fresh token on the sender; the receiver's credit, both
// ledger rows (kind 'gift', note = the other player's name) and the gift's own row run only where
// that token is stamped.
// Idempotent: op is the phone's token for this gift; the same op again answers what the first
// call answered and moves nothing (409 "op" if it comes with another receiver or amount). The op
// is looked up first, so a retry of a used op answers that way whatever else it carries (an amount
// not offered, the sender itself as the receiver). An op belongs to one life of the account: after
// an admin DELETE the same phone's new account has the same id (the old rows stay for the books),
// and an op the old account used answers 409 "op" there.
// Errors: 400 "amount" {amounts} (not one of cfg.gift_amounts); 401 "hello" (the sender's account
// was removed while the gift was on its way: nothing moved); 403 "nosend" (its sending is switched
// off); 404 "to" (no such open account, the sender, or one whose getting is switched off); 402
// "bought" {sendable} (more than the account bought; sendable: what it can send now); 402 "deposit"
// {deposit}; 403 "new" | "restored" | "held" {until, sendable} (a wait: until, unix ms, is when the
// last of its waits ends, and the error names that one); 429 "cap" {left} (cfg.gift_daily_max for
// this IST day, counted from the sender's 'gift' ledger rows of this life); 429 "to_full" (the
// receiver got gift_receive_max today); 403 "off" / 503 "maintenance" (index.js).
import { authenticate, closedError } from './auth.js';
import { DAY, IST_OFFSET } from './config.js';
import { HOUR, NEVER, allowSql, giftEdges, heldSql, movedSql, sendableOf } from './giftrules.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { noteRows } from './notify.js';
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

// coins the receiver (?4) got as gifts this IST day (?5), in this life of its account
const GOT = `(SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE l.pid = ?4 AND l.kind = 'gift' AND l.d > 0
    AND l.at >= MAX(?5, (SELECT x.created FROM accounts x WHERE x.id = ?4)))`;

// The batch's last statement (r[5]): the sender, the receiver, and the gift of this op in this life
// of the account (old_op: one of an earlier life has it).
const READ = `SELECT ${SENDER(SKIP)}, r.closed AS rclosed, r.gift_block AS rblock,
    CASE WHEN ${SKIP} OR ?12 = 0 THEN 0 ELSE ${GOT} END AS got,
    g.rid, g.amount, g.name, g.coins AS g_coins, g.win_coins AS g_win,
    EXISTS (SELECT 1 FROM gifts o WHERE o.pid = ?1 AND o.op = ?7 AND o.at < s.created) AS old_op
  FROM accounts s LEFT JOIN accounts r ON r.id = ?4
    LEFT JOIN gifts g ON g.pid = s.id AND g.op = ?7 AND g.at >= s.created
  WHERE s.id = ?1`;

// A seam for statements that ride a gift's batch after READ (none yet; say, a note to the receiver
// that a gift came), so READ stays r[5]. Each must be an INSERT ... SELECT with exactly the
// FROM/WHERE of the receiver's ledger row (statement [3]: FROM accounts s JOIN accounts r ON r.id =
// ?4 WHERE s.id = ?1 AND s.op = ?2), so it writes only when the gift went through; that ledger row
// is n = (SELECT MAX(n) FROM ledger WHERE pid = ?4). It must never fail (no CHECK or UNIQUE it
// could break): a failing statement rolls the whole gift back. In P, ?1..?8 keep their meaning;
// ?9..?12 are the gift rules' own.
const after = (db, cfg, P) =>
  noteRows(db, cfg, { kind: 'gift', from: 'accounts s JOIN accounts r ON r.id = ?4', where: 's.id = ?1 AND s.op = ?2', params: P, pid: 'r.id', ref: '?7', num: '?3', at: P[7] });

// The sender alone (GET /v1/gift/limits): ?1, ?5 and ?10 as in a gift's P.
const LIMITS = `SELECT ${SENDER('0')} FROM accounts s WHERE s.id = ?1`;

export async function gift(cx) {
  const b = parseJson(cx.raw);
  if (typeof b.to !== 'string' || !ID_RE.test(b.to) || typeof b.op !== 'string' || !OP_RE.test(b.op)) throw bad();
  const acct = await authenticate(cx);
  const cfg = await cfgOf(cx);
  const db = cx.env.DB;
  const e = giftEdges(cfg, cx.now);
  // ?1 the sender, ?2 the token, ?3 amount, ?4 the receiver, ?5 the day's start, ?6 the day's cap,
  // ?7 op, ?8 now; the gift rules' own: ?9 the account age's edge, ?10 the hold's edge, ?11 the
  // restore wait's edge, ?12 the receiver's day limit (0: none)
  const P = [acct.id, randomHex(16), b.amount, b.to, istDayStart(cx.now), cfg.gift_daily_max, b.op, cx.now, e.age, e.hold, e.restore, cfg.gift_receive_max];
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
  const money = [
    // the gate (the gift rules: src/giftrules.js)
    statement(
      db,
      `UPDATE accounts SET coins = coins - ?3, op = ?2
        WHERE id = ?1 AND closed = 0 AND ?4 != ?1
          AND (gift_block & 1) = 0
          AND created <= ?9
          AND coins - win_coins - ${heldSql('accounts', '?1', '?10')} >= ?3
          AND EXISTS (SELECT 1 FROM accounts r WHERE r.id = ?4 AND r.closed = 0 AND (r.gift_block & 2) = 0)
          AND NOT EXISTS (SELECT 1 FROM gifts WHERE pid = ?1 AND op = ?7)
          AND (SELECT COALESCE(SUM(-d), 0) FROM ledger WHERE pid = ?1 AND kind = 'gift' AND d < 0 AND at >= MAX(?5, accounts.created)) + ?3 <= ?6
          AND ${allowSql('accounts', '?1', '?10')} >= ?3
          AND NOT EXISTS (SELECT 1 FROM ledger WHERE pid = ?1 AND kind = 'recover_in' AND d - w > 0 AND at > ?11 AND at >= accounts.created)
          AND (?12 = 0 OR ${GOT} + ?3 <= ?12)`,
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
  ];
  const r = await db.batch([...money, statement(db, READ, P), ...after(db, cfg, P)]);
  const g = r[5].results[0]; // READ
  if (!g) throw new HttpError(401, 'hello'); // the sender's row went (an admin DELETE) since the auth
  if (r[0].meta.changes === 1) return answer(g, cx.now);
  if (g.rid !== null) return replay(g);
  if (g.old_op) throw new HttpError(409, 'op');
  if (g.closed) throw await closedError(cx.env, acct.id);
  const why = await refusal(db, g, { pid: acct.id, amount: b.amount, cfg, now: cx.now, e, to: true });
  if (why) throw why;
  throw new HttpError(409, 'state');
}

// GET /v1/gift/limits -> {sendable, left, why, until}: what the SEND COINS screen shows before a
// gift. sendable: the coins the account can send now by the gift rules (its switch, its waits, what
// it bought, its DEPOSIT; not the day's cap, nor anything of a receiver); left: what is left of
// gift_daily_max this IST day; why: '' when the smallest of gift_amounts can go now, else the err
// POST /v1/gift answers for it ("nosend" | "bought" | "deposit" | "new" | "restored" | "held" |
// "cap"; what depends on the receiver comes with the POST); until: when that wait ends (unix ms),
// else 0. Closed with gifts (index.js: 403 "off", 503 "maintenance"). Errors: 401 "hello", 403
// "closed" / "blocked" (as every signed call).
export async function giftLimits(cx) {
  const acct = await authenticate(cx);
  const cfg = await cfgOf(cx);
  const db = cx.env.DB;
  const e = giftEdges(cfg, cx.now);
  // a gift's P without the gift: no token, amount, receiver or op
  const P = [acct.id, '', 0, '', istDayStart(cx.now), cfg.gift_daily_max, '', cx.now, e.age, e.hold, e.restore, cfg.gift_receive_max];
  const g = await statement(db, LIMITS, P).first();
  if (!g) throw new HttpError(401, 'hello'); // removed since the auth
  if (g.closed) throw await closedError(cx.env, acct.id);
  const why = await refusal(db, g, { pid: acct.id, amount: Math.min(...cfg.gift_amounts), cfg, now: cx.now, e, to: false });
  const left = Math.max(0, cfg.gift_daily_max - g.sent);
  return ok({ sendable: sendableOf(g, e), left, why: why ? why.code : '', until: why?.extra?.until ?? 0 }, cx.now);
}

// Why a gift of x.amount cannot go now (an HttpError), or null. g: the sender as SENDER reads it
// and, with x.to, the receiver (rclosed, rblock, got); x: {pid, amount, cfg, now, e (giftEdges),
// to}. The first that applies: sending switched off; the receiver (x.to); what it bought; its
// DEPOSIT; its waits (all of them: until is when the last one ends, and the error names that one;
// a tie keeps the order new, restored, held); the day's cap; the receiver's day (x.to).
async function refusal(db, g, x) {
  const { amount, cfg, e } = x;
  if ((g.block & 1) !== 0) return new HttpError(403, 'nosend');
  if (x.to && (g.rclosed === null || g.rclosed !== 0 || (g.rblock & 2) !== 0)) return new HttpError(404, 'to');
  const sendable = sendableOf(g, e);
  if (g.may < amount) return new HttpError(402, 'bought', { sendable });
  const deposit = g.coins - g.win_coins;
  if (deposit < amount) return new HttpError(402, 'deposit', { deposit });
  const waits = [];
  if (g.created > e.age) waits.push(['new', g.created + cfg.gift_min_age_d * DAY]);
  if (g.moved_at !== null && g.moved_at > e.restore) waits.push(['restored', g.moved_at + cfg.gift_restore_wait_h * HOUR]);
  if (g.may_now < amount || deposit - g.held < amount) waits.push(['held', await heldUntil(db, g, x)]);
  if (waits.length > 0) {
    const [err, until] = waits.reduce((last, w) => (w[1] > last[1] ? w : last));
    return new HttpError(403, err, { until, sendable });
  }
  const left = Math.max(0, cfg.gift_daily_max - g.sent);
  if (amount > left) return new HttpError(429, 'cap', { left });
  if (x.to && cfg.gift_receive_max > 0 && g.got + amount > cfg.gift_receive_max) return new HttpError(429, 'to_full');
  return null;
}

// When the hold lets x.amount go: the held purchases oldest first, each adding its coins to what
// may be sent and leaving the held ones; the first after which both the count and the DEPOSIT less
// what is still held cover the amount ends the wait gift_hold_h hours after it. One more read, on
// this answer only (it words the answer; the gate decides).
async function heldUntil(db, g, x) {
  const HELD = "SELECT at, d FROM ledger WHERE pid = ?1 AND kind = 'buy' AND d > 0 AND at > ?2 AND at >= ?3 ORDER BY at, n";
  const rows = (await statement(db, HELD, [x.pid, x.e.hold, g.created]).all()).results;
  const deposit = g.coins - g.win_coins;
  let may = g.may_now;
  let held = g.held;
  let at = x.now;
  for (const row of rows) {
    may += row.d;
    held -= row.d;
    at = row.at;
    if (may >= x.amount && deposit - held >= x.amount) break;
  }
  return at + x.cfg.gift_hold_h * HOUR;
}
