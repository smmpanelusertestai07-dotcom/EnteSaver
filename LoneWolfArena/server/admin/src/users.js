// PLAYERS (the page #/users): the list of every account (search, sort, paged), one account with everything about it, and
// the actions: ADD / MINUS coins, BLOCK, UNBLOCK, DELETE. Every action is a guarded change (db.js).
import { HttpError, ok } from './http.js';
import { GATED, HEX_RE, HOME, ID_RE, NEW_OP, PAGE, UPI_SHOWN, amountOf, bad, change, cursorOf, idRange, inrOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { mintLimit, mintOk, overMint } from './mint.js';
import { notTwice, seenOf, twiceBefore } from './twice.js';
import { Where, hasText, ledgerPage, ordersPage, searchOf } from './books.js';
import { courseOf } from './withdrawals.js';
import { waitsForAnswer, watchEnd } from '../../src/pay.js';
import { settings } from '../../src/settings.js';
import { ADMIN_WAIT_MS, noteRows } from '../../src/notify.js';
import { dropTickets } from '../../src/support.js';
import { cupTables, notesTables, supportTables } from './runtime.js';
import { NEVER, allowSql, boughtSql, giftEdges, heldSql, movedSql, sendableOf, sentSql } from '../../src/giftrules.js';
import { ORDERS_WATCHED_FROM } from '../../src/config.js';
import { istTime } from '../../src/util.js';

export const COINS_MAX = 100000; // coins one ADD or MINUS may move

// Why an admin cannot add DIAMONDS (money v3 B5; the BONUS TO ALL of home.js says the same).
export const NO_DIAMONDS =
  'ADD gives COINS (DEPOSIT) only. DIAMONDS come only from prizes: to give back a withdrawal, REJECT it, or press BOUNCED on it when it was PAID and the bank sent it back; to give back a room\'s fees, FORCE REFUND it.';

const stateOf = (a) => (a.closed ? (a.blocked ? 'blocked' : 'moved') : 'open');

const SORTS = {
  seen: 'a.seen', // newest activity first (the default)
  deposit: '(a.coins - a.win_coins)',
  winning: 'a.win_coins',
  created: 'a.created',
};

// GET users?q=&sort=seen|deposit|winning|created&after= -> {list, next, count (the first page only)}
export async function users(cx) {
  const s = cx.url.searchParams;
  const sort = s.get('sort') || 'seen';
  if (!Object.hasOwn(SORTS, sort)) throw bad('sort', 'No such order.');
  const key = SORTS[sort];
  const text = searchOf(s.get('q'));
  const after = cursorOf(s.get('after'), true);
  const w = new Where();
  if (text) {
    // a name (any part of it, any case) or the start of an id
    if (HEX_RE.test(text)) w.add(`(${hasText('a.name', '$1')} OR (a.id >= $2 AND a.id < $3))`, text, ...idRange(text));
    else w.add(hasText('a.name', '$1'), text);
  }
  const searched = [w.sql, [...w.params]];
  if (after) w.add(`(${key} < $1 OR (${key} = $1 AND a.id > $2))`, after.n, after.key);
  const db = cx.env.DB;
  const list = db
    .prepare(`SELECT a.id, a.name, a.ver, a.coins, a.win_coins, a.created, a.seen, a.closed, a.blocked, ${key} AS k FROM accounts a
      WHERE ${w.sql} ORDER BY k DESC, a.id LIMIT ${PAGE + 1}`)
    .bind(...w.params);
  const reads = [list];
  if (!after) reads.push(db.prepare(`SELECT COUNT(*) AS n FROM accounts a WHERE ${searched[0]}`).bind(...searched[1]));
  const r = await db.batch(reads);
  const p = page(
    r[0].results.map((a) => ({
      id: a.id, name: a.name, ver: a.ver, deposit: a.coins - a.win_coins, winning: a.win_coins, created: a.created, seen: a.seen,
      state: stateOf(a), k: a.k,
    })),
    (x) => `${x.k}.${x.id}`,
  );
  for (const x of p.list) delete x.k;
  return ok({ ...p, count: after ? null : r[1].results[0].n });
}

function idOf(v) {
  if (typeof v !== 'string' || !ID_RE.test(v)) throw bad('id', 'A player id: 32 characters 0-9 a-f.');
  return v;
}

// GET user?id= -> everything about one account: {account, gift, moved_from, withdrawals, orders,
// rooms, log, ledger: {list, next}}; account null for a deleted one ({deleted} says when and why).
// account.bought_inr: its BOUGHT total ("10.00": the price of its paid coin orders and of those of
// the accounts restored into it), which a withdrawal needs to reach the setting withdraw_min_bought.
// account.waiting = {count, amount, to, to_name}: its withdrawals still waiting (every one, not only
// the 20 listed), and where their diamonds go when it is deleted (remove below): to = this account
// (then written off with the rest), the account a recovery moved it to, or null (that one is gone:
// the delete is refused until they are answered). The DELETE sheet shows it. account.claimed: how
// many of them an admin is paying now (withdrawals.js claim): the delete waits for their answer.
// account.open_orders = {count, until}: its open coin orders, which the delete waits for too
// (openOf below). Its withdrawals (the 20 newest) each with their course (withdrawals.js courseOf).
// gift (null for a deleted one): its GIFTS card, by the gift rules (src/giftrules.js) of this life:
// {block_send, block_receive (its GIFT SWITCHES), bought (its 'buy' rows), may (what it may still
// send: bought - sent + given back; below 0 after gifts made before the rule), can_send_now (what
// the game lets it send now, sendableOf: the waits and its DEPOSIT too, never the day's limit; 0
// while it is blocked or moved), held (coins bought less than gift_hold_h ago), sent, got}.
export async function user(cx) {
  const id = idOf(cx.url.searchParams.get('id'));
  const db = cx.env.DB;
  const e = giftEdges(await settings(cx.env, cx.now), cx.now);
  const r = await db.batch([
    db
      .prepare(`SELECT a.id, a.name, a.ver, a.coins, a.win_coins, a.paid_coins, a.bought_paise, a.created, a.seen, a.closed, a.closed_at, a.blocked,
          a.moved_to, a.rec_hash IS NOT NULL AS has_code, (SELECT at FROM restores WHERE pid = a.id) AS restore_at,
          (SELECT tid FROM entries WHERE pid = a.id AND st IN ('paid', 'in')) AS active,
          (SELECT name FROM accounts m WHERE m.id = a.moved_to) AS moved_to_name,
          (SELECT COUNT(*) FROM withdrawals WHERE pid = a.id AND state = 'requested') AS waiting_n,
          (SELECT COALESCE(SUM(amount), 0) FROM withdrawals WHERE pid = a.id AND state = 'requested') AS waiting_amt,
          (SELECT COUNT(*) FROM withdrawals WHERE pid = a.id AND state = 'requested' AND claimed_at > 0) AS claimed_n,
          ${HOME('?1')} AS home, (SELECT name FROM accounts h WHERE h.id = ${HOME('?1')}) AS home_name
        FROM accounts a WHERE a.id = ?1`)
      .bind(id),
    db
      .prepare(`SELECT l.ref AS id, l.at, l.d, l.w, o.name FROM ledger l LEFT JOIN accounts o ON o.id = l.ref
        WHERE l.pid = ?1 AND l.kind = 'recover_in' ORDER BY l.n DESC LIMIT 20`)
      .bind(id),
    db
      .prepare(`SELECT wid, ${UPI_SHOWN('withdrawals')} AS upi, amount, state, created, done_at, note, by, claimed_at, claimed_by, auto_return,
          bounced_at, bounced_by
        FROM withdrawals WHERE pid = ?1 ORDER BY created DESC, wid DESC LIMIT 20`)
      .bind(id),
    db
      .prepare(`SELECT c.tid, c.name, c.code, c.fee, c.size, c.state, c.created, c.started, c.ended, c.host = ?1 AS host,
          e.st, e.team, e.amt, e.win_amt, e.held, e.prize
        FROM entries e JOIN challenges c ON c.tid = e.tid WHERE e.pid = ?1 ORDER BY c.created DESC, c.tid LIMIT 20`)
      .bind(id),
    db.prepare('SELECT n, at, user, action, detail, reason FROM admin_log WHERE target = ?1 ORDER BY n DESC LIMIT 20').bind(id),
    db.prepare(OPEN_ORDERS).bind(id, ORDERS_WATCHED_FROM),
    // (the names sendableOf reads, then the card's numbers)
    db
      .prepare(`SELECT a.gift_block AS block, a.coins, a.win_coins, a.created,
          ${boughtSql('a', '?1', NEVER)} AS bought, ${allowSql('a', '?1', NEVER)} AS may,
          ${allowSql('a', '?1', '?2')} AS may_now, ${heldSql('a', '?1', '?2')} AS held,
          ${movedSql('a', '?1')} AS moved_at, ${sentSql('a', '?1')} AS sent,
          (SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE l.pid = ?1 AND l.kind = 'gift' AND l.d > 0 AND l.at >= a.created) AS got
        FROM accounts a WHERE a.id = ?1`)
      .bind(id, e.hold),
  ]);
  const a = r[0].results[0];
  const g = r[6].results[0];
  const log = r[4].results.map((x) => ({ ...x, detail: parseDetail(x.detail) }));
  const [ledger, orders] = await Promise.all([ledgerPage(db, { pid: id }), ordersPage(db, cx.now, { pid: id })]);
  const account = a
    ? {
        id: a.id, name: a.name, ver: a.ver, deposit: a.coins - a.win_coins, winning: a.win_coins, coins: a.coins, paid_coins: a.paid_coins,
        bought_inr: inrOf(a.bought_paise), created: a.created, seen: a.seen, state: stateOf(a), closed_at: a.closed_at, moved_to: a.moved_to, moved_to_name: a.moved_to_name,
        has_code: a.has_code === 1, restore_at: a.restore_at, active: a.active,
        waiting: { count: a.waiting_n, amount: a.waiting_amt, to: a.home, to_name: a.home_name }, claimed: a.claimed_n,
        open_orders: openOf(r[5].results),
      }
    : null;
  if (!account && ledger.list.length === 0 && log.length === 0) throw new HttpError(404, 'none', { msg: 'No such player.' });
  const blockRow = account && account.state === 'blocked' ? log.find((x) => x.action === 'block') : null;
  const deletedRow = account ? null : log.find((x) => x.action === 'delete');
  return ok({
    account,
    block: blockRow ? { at: blockRow.at, by: blockRow.user, reason: blockRow.reason } : null,
    deleted: deletedRow ? { at: deletedRow.at, by: deletedRow.user, reason: deletedRow.reason, name: deletedRow.detail.name ?? '' } : null,
    gift: g
      ? {
          block_send: (g.block & 1) !== 0, block_receive: (g.block & 2) !== 0, bought: g.bought, may: g.may,
          can_send_now: a.closed ? 0 : sendableOf(g, e), held: g.held, sent: g.sent, got: g.got,
        }
      : null,
    moved_from: r[1].results,
    withdrawals: r[2].results.map((x) => ({ ...x, ...courseOf(x) })),
    rooms: r[3].results.map((x) => ({ ...x, host: x.host === 1 })),
    orders: orders.list.slice(0, 20),
    log,
    ledger,
  });
}

export function parseDetail(t) {
  try {
    const v = JSON.parse(t);
    return v && typeof v === 'object' && !Array.isArray(v) ? v : {};
  } catch {
    return {};
  }
}

// Why a refused change was refused, read after it.
async function whyNot(db, id) {
  const a = await db
    .prepare(`SELECT name, coins, win_coins, closed, blocked, (SELECT tid FROM entries WHERE pid = ?1 AND st IN ('paid', 'in')) AS active,
        (SELECT tid FROM challenges WHERE host = ?1 AND state IN ('open', 'started')) AS hosting,
        (SELECT COUNT(*) FROM withdrawals WHERE pid = ?1 AND state = 'requested') AS waiting, ${HOME('?1')} AS home,
        (SELECT COUNT(*) FROM withdrawals WHERE pid = ?1 AND state = 'requested' AND claimed_at > 0) AS claimed
      FROM accounts WHERE id = ?1`)
    .bind(id)
    .first();
  if (!a) throw new HttpError(404, 'none', { msg: 'No such player (deleted?).' });
  return a;
}

// The OPEN coin orders of an account (src/pay.js isOpen: pending or failed, not closed, made from
// config ORDERS_WATCHED_FROM on, ?2): the cron still asks TranzUPI about them, so a payment may still
// come in and is then credited to this account. Any of this id's, also those of a life before a
// DELETE: their payment would come here too. An older one is not one: the owner settles it by hand
// (src/pay.js byHand) and no check will ever end it, so it holds nothing, as a closed order holds
// nothing (a payment its webhook still brings after a DELETE makes it an orphan, as for a closed
// order). openOf(rows) -> {count, until}: how many, and until when they are checked at the most
// (src/pay.js watchEnd: a day after an order was made, 72 hours after a FAILURE; when TranzUPI did
// not answer a check, ORDER_GIVE_UP after that: a time that does not move; 0 when none). A DELETE
// waits for them (remove below).
const OPEN_ORDERS = `SELECT state, created, failed_at, next_check FROM pay_orders
  WHERE pid = ?1 AND state IN ('pending', 'failed') AND closed_at = 0 AND created >= ?2`;
const openOf = (rows) => ({ count: rows.length, until: rows.reduce((m, o) => Math.max(m, watchEnd(o)), 0) });

const answered = (res, extra) => ok({ again: res.state === 'again', ...extra });

// What a BLOCK or an UNBLOCK answers as the player's state: the one it made, or for a retry of an old
// one (which did nothing: somebody may have done the opposite since) how the player stands now.
const stateNow = async (res, db, id, made) => (res.state === 'again' ? stateOf(await whyNot(db, id)) : made);

export const confirmOf = (b) => {
  if (typeof b.confirm !== 'string' || b.confirm.length > 80 || b.confirm.trim() === '') {
    throw bad('confirm', "Type the player's name or the first 8 characters of the id.");
  }
  return b.confirm.trim();
};
// the typed name (any case) or the first 8 characters of the id, checked in the gate itself
const CONFIRMED = '(a.name = ?6 COLLATE NOCASE OR substr(a.id, 1, 8) = lower(?6))';

// POST user/coins {id, action: add | minus, wallet: deposit | winning, amount, reason, op, seen?}
//   -> {again, deposit, winning}. A ledger row (kind 'admin', note = the reason) the player reads as
//   "Added by admin: <reason>" / "Removed by admin: <reason>". Never below zero in either wallet;
//   not on an account a recovery closed (409 "moved"); 409 "low" {have}: not that many to take.
//   ADD goes to DEPOSIT only (money v3 B5): WINNING (DIAMONDS, what a withdrawal pays out in
//   rupees) comes only from prizes, so ADD to WINNING is refused, 400 "bad" {field: "wallet", why:
//   "diamonds"}: a withdrawal's diamonds go back with its REJECT, a room's fees with FORCE REFUND.
//   MINUS takes from either. An ADD counts toward the panel's daily limit of added COINS (mint.js:
//   409 "mint" {why, limit, used, left} past it; MINUS never does). seen (the panel sends it): the
//   newest row of the audit log with the same change that the admin was shown (0: none); one made
//   since refuses this one, 409 "twice" {n, at, by, reason} (twice.js).
export async function coins(cx) {
  const b = cx.body;
  const id = idOf(b.id);
  const op = opOf(b);
  if (b.action !== 'add' && b.action !== 'minus') throw bad('action', 'ADD or MINUS.');
  if (b.wallet !== 'deposit' && b.wallet !== 'winning') throw bad('wallet', 'DEPOSIT (COINS) or WINNING (DIAMONDS).');
  if (b.action === 'add' && b.wallet === 'winning') throw new HttpError(400, 'bad', { field: 'wallet', why: 'diamonds', msg: NO_DIAMONDS });
  const amount = amountOf(b.amount, COINS_MAX);
  const reason = textOf(b.reason, 'reason', 1, 120);
  const d = b.action === 'add' ? amount : -amount;
  const w = b.wallet === 'winning' ? d : 0;
  const action = b.action === 'add' ? 'coins_add' : 'coins_minus';
  const made = b.action === 'add' ? amount : 0; // (the coins this change creates)
  const limit = made ? mintLimit(cx.env) : 0;
  const seen = seenOf(b);
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 id, ?6 d, ?7 w, ?8 reason, ?9 wallet, ?10 action, ?11 the mint limit (0: none), ?12 made,
  // ?13 seen
  const P = [op, tok, cx.now, cx.session.user, id, d, w, reason, b.wallet, action, limit, made, seen];
  const same = { of: 'target = ?5 AND +action = ?10', wallet: '?9', amount: 'abs(?6)', seen: '?13' };
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, ?10, a.id, json_object('name', a.name, 'wallet', ?9, 'amount', abs(?6),
            'deposit', json_object('before', a.coins - a.win_coins, 'after', a.coins - a.win_coins + ?6 - ?7),
            'winning', json_object('before', a.win_coins, 'after', a.win_coins + ?7)), ?8, ?1, ?2
        FROM accounts a WHERE a.id = ?5 AND (a.closed = 0 OR a.blocked = 1)
          AND a.win_coins + ?7 >= 0 AND (a.coins + ?6) - (a.win_coins + ?7) >= 0 AND ${mintOk('?11', '?12')}
          AND ${notTwice(same)} AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + ?6, win_coins = win_coins + ?7 WHERE id = ?5 AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT id, ?6, ?7, 'admin', 'L' || (SELECT n FROM admin_log WHERE op = ?1), ?3, coins, ?8 FROM accounts WHERE id = ?5 AND ${GATED}`, P),
      // the INBOX (src/notify.js): as the ledger row (last, before change()'s own read)
      ...noteRows(db, await settings(cx.env, cx.now), {
        kind: b.action === 'add' ? 'coins_add' : b.wallet === 'winning' ? 'diamonds_minus' : 'coins_minus',
        from: 'accounts',
        where: `id = ?5 AND ${GATED}`,
        params: P,
        pid: 'id',
        ref: "'L' || (SELECT n FROM admin_log WHERE op = ?1)",
        num: 'abs(?6)',
        at: cx.now,
        wait: ADMIN_WAIT_MS,
      }),
    ],
    op, tok, action, id,
  );
  const a = await whyNot(db, id);
  if (res.state === 'no') {
    if (a.closed && !a.blocked) throw new HttpError(409, 'moved', { msg: 'This player moved to a new phone: change the coins on the new account.' });
    const refused = (await twiceBefore(db, same, P)) ?? (await overMint(db, cx.now, limit, made));
    if (refused) throw refused;
    const have = b.wallet === 'winning' ? a.win_coins : a.coins - a.win_coins;
    throw new HttpError(409, 'low', { have, msg: `This player has only ${have} ${b.wallet === 'winning' ? 'DIAMONDS' : 'COINS'}.` });
  }
  return answered(res, { deposit: a.coins - a.win_coins, winning: a.win_coins });
}

// POST user/block {id, reason, confirm, op}: closes the account (closed = 1, blocked = 1): the API
// answers it 403 "blocked", the relay refuses its login (its open sockets close within about 5
// minutes, at the relay's re-check, and its retained messages go at the next hourly retention run),
// restore and recovery do not serve it. Its coins stay.
export async function block(cx) {
  const b = cx.body;
  const id = idOf(b.id);
  const op = opOf(b);
  const reason = textOf(b.reason, 'reason', 1, 120);
  const confirm = confirmOf(b);
  const tok = newTok();
  const db = cx.env.DB;
  const P = [op, tok, cx.now, cx.session.user, id, confirm, reason];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'block', a.id, json_object('name', a.name, 'state', json_object('before', 'open', 'after', 'blocked'),
            'deposit', a.coins - a.win_coins, 'winning', a.win_coins,
            'in_room', (SELECT tid FROM entries WHERE pid = a.id AND st IN ('paid', 'in'))), ?7, ?1, ?2
        FROM accounts a WHERE a.id = ?5 AND a.closed = 0 AND ${CONFIRMED} AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET closed = 1, blocked = 1, closed_at = ?3 WHERE id = ?5 AND closed = 0 AND ${GATED}`, P),
    ],
    op, tok, 'block', id,
  );
  if (res.state === 'no') {
    const a = await whyNot(db, id);
    if (a.closed) throw new HttpError(409, 'state', { msg: a.blocked ? 'This player is blocked already.' : 'This player moved to a new phone: block the new account.' });
    throw bad('confirm', "That is not this player's name or the first 8 characters of the id.");
  }
  return answered(res, { state: await stateNow(res, db, id, 'blocked') });
}

// POST user/unblock {id, reason?, op}: opens a blocked account again (never one a recovery closed).
export async function unblock(cx) {
  const b = cx.body;
  const id = idOf(b.id);
  const op = opOf(b);
  const reason = textOf(b.reason, 'reason', 0, 120);
  const tok = newTok();
  const db = cx.env.DB;
  const P = [op, tok, cx.now, cx.session.user, id, reason];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'unblock', a.id, json_object('name', a.name, 'state', json_object('before', 'blocked', 'after', 'open')), ?6, ?1, ?2
        FROM accounts a WHERE a.id = ?5 AND a.blocked = 1 AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET closed = 0, blocked = 0, closed_at = 0 WHERE id = ?5 AND blocked = 1 AND ${GATED}`, P),
    ],
    op, tok, 'unblock', id,
  );
  if (res.state === 'no') {
    const a = await whyNot(db, id);
    throw new HttpError(409, 'state', { msg: a.closed ? 'This player moved to a new phone: this account cannot be opened again.' : 'This player is not blocked.' });
  }
  return answered(res, { state: await stateNow(res, db, id, 'open') });
}

// POST user/delete {id, reason, confirm, op}: removes the account so its phone can start again as a
// new player. Never while it is blocked: the phone keeps its key, so its next hello would make the
// same id again at once as a new open account (with the welcome bonus); BLOCK is what keeps a player
// out, and UNBLOCK then DELETE is the way to let the phone start again. Only when it is in no open or
// running challenge, while no cup holds an entry of it, while no coin order of it is open (openOf: a payment may still come in; 409
// "orders" {count, until}: until is when the last of them is checked at the most, a time that does
// not move; the delete can go ahead once that check ends it, answered or not: src/pay.js
// ORDER_GIVE_UP; one the owner settles by hand holds nothing: OPEN_ORDERS), and
// while no withdrawal of it is being paid (claimed with withdrawals.js claim:
// 409 "claimed", answer it first; the delete would reject it while the money
// is on its way, and the diamonds could go back to the player's new phone). In one batch: its waiting
// withdrawals are rejected (the coins back to WINNING, a withdraw_back row each), its remaining coins
// are written off (a writeoff row), its restore blob, which phones it was on (table phones) and its
// SUPPORT tickets go, then the account row. The ledger, orders, withdrawals, entries and gifts stay
// for the books. A payment that still comes after the delete (TranzUPI's webhook for an order its
// checks had closed: a late payment) adds no coins: its order becomes 'orphan', which ORDERS and HOME
// show for a refund by UPI (src/pay.js credit). If the same phone has come back by then (the same id),
// the coins go to its new account; if it comes back later, the hello that makes its new account
// credits them while the Worker variable CREDIT_ON_RETURN is on, unless the owner marked the order
// REFUNDED BY UPI first (src/pay.js creditOnReturn, books.js refundUpi).
export async function remove(cx) {
  const b = cx.body;
  const id = idOf(b.id);
  const op = opOf(b);
  const reason = textOf(b.reason, 'reason', 1, 120);
  const confirm = confirmOf(b);
  const tok = newTok();
  const db = cx.env.DB;
  const back = `Account deleted: ${reason}`.slice(0, 160);
  // ?5 id, ?6 confirm, ?7 reason, ?8 the rejected withdrawals' note, ?9 config ORDERS_WATCHED_FROM
  const P = [op, tok, cx.now, cx.session.user, id, confirm, reason, back, ORDERS_WATCHED_FROM];
  const WAITING = "(SELECT COALESCE(SUM(amount), 0) FROM withdrawals WHERE pid = ?5 AND state = 'requested')";
  // where the waiting withdrawals' coins go: this account (then written off with the rest), or the
  // account a recovery moved this one to (the player's coins live there now)
  const home = HOME('?5');
  // (an entry that a cup holds goes to this account when the cup gives it back or pays: src/cups.js)
  const inCup = (await cupTables(db)) ? '\n          AND NOT EXISTS (SELECT 1 FROM cup_players WHERE pid = ?5 AND held = 1)' : '';
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'delete', a.id, json_object('name', a.name, 'created', a.created,
            'state', CASE WHEN a.closed = 0 THEN 'open' WHEN a.blocked = 1 THEN 'blocked' ELSE 'moved' END,
            'deposit', a.coins - a.win_coins, 'winning', a.win_coins, 'paid_coins', a.paid_coins,
            'withdrawals_rejected', (SELECT COUNT(*) FROM withdrawals WHERE pid = ?5 AND state = 'requested'),
            'back_to', CASE WHEN ${WAITING} > 0 AND ${home} != ?5 THEN ${home} END,
            'written_off', json_object('deposit', a.coins - a.win_coins,
              'winning', a.win_coins + CASE WHEN ${home} = ?5 THEN ${WAITING} ELSE 0 END, 'paid_coins', a.paid_coins)), ?7, ?1, ?2
        FROM accounts a WHERE a.id = ?5 AND ${CONFIRMED} AND a.blocked = 0
          AND NOT EXISTS (SELECT 1 FROM entries WHERE pid = ?5 AND st IN ('paid', 'in'))
          AND NOT EXISTS (SELECT 1 FROM challenges WHERE host = ?5 AND state IN ('open', 'started'))
          AND NOT EXISTS (SELECT 1 FROM pay_orders WHERE pid = ?5 AND state IN ('pending', 'failed') AND closed_at = 0 AND created >= ?9)
          AND NOT EXISTS (SELECT 1 FROM withdrawals WHERE pid = ?5 AND state = 'requested' AND claimed_at > 0)
          AND (${WAITING} = 0 OR ${home} IS NOT NULL)${inCup}
          AND ${NEW_OP}`, P),
      // the waiting withdrawals back to WINNING, one row each, oldest first, with the balance after each
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT h.id, w.amount, w.amount, 'withdraw_back', w.wid, ?3,
            h.coins + SUM(w.amount) OVER (ORDER BY w.created, w.wid ROWS UNBOUNDED PRECEDING), ?8
        FROM withdrawals w JOIN accounts h ON h.id = ${home}
        WHERE w.pid = ?5 AND w.state = 'requested' AND ${GATED} ORDER BY w.created, w.wid`, P),
      // the INBOX: wd_back as each ledger row above, to the account the player uses now (before the
      // withdrawals change state and before the account row goes)
      ...noteRows(db, await settings(cx.env, cx.now), {
        kind: 'wd_back',
        from: `withdrawals w JOIN accounts h ON h.id = ${home}`,
        where: `w.pid = ?5 AND w.state = 'requested' AND ${GATED}`,
        params: P,
        pid: 'h.id',
        ref: 'w.wid',
        num: 'w.amount',
        at: cx.now,
        wait: ADMIN_WAIT_MS,
      }),
      stmt(db, `UPDATE accounts SET coins = coins + ${WAITING}, win_coins = win_coins + ${WAITING} WHERE id = ${home} AND ${GATED}`, P),
      stmt(db, `UPDATE withdrawals SET state = 'rejected', note = ?8, by = ?4, done_at = ?3 WHERE pid = ?5 AND state = 'requested' AND ${GATED}`, P),
      // what is left on this account, written off
      stmt(db, `INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal, note)
        SELECT id, -coins, -paid_coins, -win_coins, 'writeoff', 'L' || (SELECT n FROM admin_log WHERE op = ?1), ?3, 0, ?7
        FROM accounts WHERE id = ?5 AND (coins > 0 OR paid_coins > 0) AND ${GATED}`, P),
      stmt(db, `DELETE FROM restores WHERE pid = ?5 AND ${GATED}`, P),
      stmt(db, `DELETE FROM phones WHERE pid = ?5 AND ${GATED}`, P),
      ...((await supportTables(db)) ? dropTickets('?5', home, GATED).map((sql) => stmt(db, sql, P)) : []),
      stmt(db, `DELETE FROM accounts WHERE id = ?5 AND ${GATED}`, P),
    ],
    op, tok, 'delete', id,
  );
  // the deleted id's INBOX rows, once the delete is in (a batch of its own; nothing to do without the tables)
  if (res.state !== 'no' && (await notesTables(db))) {
    await db.batch(['notes', 'push_devices', 'note_prefs'].map((t) => db.prepare(`DELETE FROM ${t} WHERE pid = ?1`).bind(id)));
  }
  if (res.state === 'no') {
    const a = await whyNot(db, id);
    if (a.blocked) {
      throw new HttpError(409, 'blocked', {
        msg: 'No DELETE while blocked: the phone would come back at once as a new player, with the welcome bonus. To keep the player out, keep the block. To let the phone start fresh: UNBLOCK, then DELETE.',
      });
    }
    if (a.active || a.hosting) throw new HttpError(409, 'busy', { msg: 'This player is in a paid room: FORCE REFUND it or wait for it to end.' });
    if (inCup && (await db.prepare('SELECT 1 FROM cup_players WHERE pid = ?1 AND held = 1').bind(id).first())) {
      throw new HttpError(409, 'busy', { msg: 'A cup holds an entry of this player: wait for its end, or CALL OFF the cup.' });
    }
    const rows = (await db.prepare(OPEN_ORDERS).bind(id, ORDERS_WATCHED_FROM).all()).results;
    const open = openOf(rows);
    if (open.count > 0) {
      const [what, it] = open.count === 1 ? ['A coin payment', 'it'] : [`${open.count} coin payments`, 'them'];
      throw new HttpError(409, 'orders', {
        count: open.count,
        until: open.until,
        msg: open.until <= cx.now
          ? `${what} may still come in: the payment service has not answered about ${it} yet. Try again in a few minutes.`
          : rows.some(waitsForAnswer)
            ? `${what} may still come in: the payment service has not answered about ${it} since ${it === 'it' ? 'its' : 'their'} last check, so the server waits for its answer until about ${istTime(open.until)} at the most. Delete after that.`
            : `${what} may still come in: the server checks ${it} until about ${istTime(open.until)}. Delete after that.`,
      });
    }
    if (a.claimed > 0) {
      throw new HttpError(409, 'claimed', { msg: 'A withdrawal of this player is being paid now: answer it first (PAID or REJECT), then DELETE.' });
    }
    if (a.waiting > 0 && a.home === null) {
      throw new HttpError(409, 'gone', { msg: 'Answer the waiting withdrawals first: the new account is gone, so their diamonds have nowhere to go.' });
    }
    throw bad('confirm', "That is not this player's name or the first 8 characters of the id.");
  }
  return answered(res, { deleted: true });
}
