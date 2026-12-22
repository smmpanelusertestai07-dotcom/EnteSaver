// TRANSACTIONS: the ledger of every account (search and filters), the coin orders, REFUNDED BY UPI
// on an order paid after its account was deleted, and CREDIT THIS ORDER on an order the owner saw
// paid that no automatic check will credit.
import { HttpError, ok } from './http.js';
import { GATED, HEX_RE, ID_RE, NEW_OP, OID_RE, PAGE, UPI_SHOWN, bad, change, cursorOf, idRange, newTok, opOf, page, stmt, textOf } from './db.js';
import { boughtChainSql, byHand, isOpen, orderReason, payHomeSql, reasonOf, watchEnd } from '../../src/pay.js';
import { DAY, IST_OFFSET, ORDERS_WATCHED_FROM } from '../../src/config.js';
import { istTime } from '../../src/util.js';
import { mintLimit, mintOk, overMint } from './mint.js';
import { noteRows } from '../../src/notify.js';
import { settings } from '../../src/settings.js';

// A WHERE clause built from parts; a part writes $1, $2 ... for its own values.
export class Where {
  constructor() {
    this.parts = [];
    this.params = [];
  }

  add(sql, ...values) {
    const base = this.params.length;
    this.params.push(...values);
    this.parts.push(sql.replace(/\$(\d)/g, (_, i) => `?${base + Number(i)}`));
    return this;
  }

  get sql() {
    return this.parts.length ? this.parts.join(' AND ') : '1';
  }
}

// The search box: a name (part of it, any case) or an id (its start, 2 to 32 hex). hasText: "the
// column contains this text", as SQL (p: the text's parameter): what a LIKE with % around the text
// finds, but D1 refuses a LIKE pattern of more than 50 bytes, and thirteen letters of 4 bytes each
// (a fancy font, pictures) are more.
export const hasText = (col, p) => `instr(lower(${col}), lower(${p})) > 0`;

export function searchOf(v) {
  if (v === null || v === undefined) return '';
  if (typeof v !== 'string' || v.length > 64) throw bad('q', 'Search: at most 40 characters.');
  const t = v.trim();
  if ([...t].length > 40) throw bad('q', 'Search: at most 40 characters.');
  return t;
}

// The accounts a search text means, as SQL on the column `col` (an account id): the name of an
// account that exists, or the start of an id (a deleted account's too: its rows keep the id).
export function whoSql(w, col, text) {
  if (HEX_RE.test(text)) {
    w.add(`(${col} IN (SELECT id FROM accounts WHERE ${hasText('name', '$1')}) OR (${col} >= $2 AND ${col} < $3))`, text, ...idRange(text));
  } else {
    w.add(`${col} IN (SELECT id FROM accounts WHERE ${hasText('name', '$1')})`, text);
  }
}

export const KINDS = Object.freeze([
  'start', 'daily', 'bonus', 'fee', 'refund', 'prize', 'recover_out', 'recover_in', 'admin', 'buy', 'test', 'withdraw',
  'gift', 'admin_bonus', 'withdraw_back', 'writeoff',
]);

// An IST date (YYYY-MM-DD) as the unix ms its day starts at.
export function dayStart(v, field) {
  if (typeof v !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(v)) throw bad(field, 'A date: YYYY-MM-DD.');
  const ms = Date.parse(`${v}T00:00:00Z`);
  if (!Number.isFinite(ms) || new Date(ms).toISOString().slice(0, 10) !== v) throw bad(field, 'A date: YYYY-MM-DD.');
  return ms - IST_OFFSET;
}

// (w.by AS wby: a withdrawal the cron returned or its player cancelled reads as what happened, as
// the player reads it: src/pay.js REASONS; its UPI ID only as db.js UPI_SHOWN shows it)
const LEDGER_COLS = `l.n, l.pid, l.at, l.kind, l.d, l.pd, l.w, l.ref, l.bal, l.note, a.name AS pname,
  c.name AS cname, c.outcome AS cout, c.tid AS ctid, c.started AS cstart, c.ended AS cend,
  o.inr, ${UPI_SHOWN('w')} AS upi, w.state AS wstate, w.note AS wnote, w.by AS wby, w.bounced_at AS wbounced`;
const LEDGER_FROM = `ledger l
  LEFT JOIN accounts a ON a.id = l.pid
  LEFT JOIN challenges c ON l.kind IN ('fee', 'refund', 'prize') AND c.tid = l.ref
  LEFT JOIN pay_orders o ON l.kind = 'buy' AND o.oid = l.ref
  LEFT JOIN withdrawals w ON l.kind IN ('withdraw', 'withdraw_back') AND w.wid = l.ref`;

// One ledger row as the panel shows it: deposit = the DEPOSIT change (d - w), w = the WINNING
// change; reason = what the player reads in the game; name null for a deleted account.
const row = (r) => ({
  n: r.n, at: r.at, pid: r.pid, name: r.pname ?? null, kind: r.kind, d: r.d, w: r.w, deposit: r.d - r.w, pd: r.pd, bal: r.bal,
  ref: r.ref, note: r.note, reason: reasonOf(r),
});

// The ledger rows a filter picks, newest first, PAGE at a time (before: the n to go on below).
export async function ledgerPage(db, f) {
  const w = new Where();
  if (f.pid) w.add('l.pid = $1', f.pid);
  if (f.who) whoSql(w, 'l.pid', f.who);
  if (f.kind) w.add('l.kind = $1', f.kind);
  if (f.from !== undefined) w.add('l.at >= $1', f.from);
  if (f.to !== undefined) w.add('l.at < $1', f.to);
  if (f.ref) w.add('l.ref = $1', f.ref);
  if (f.before) w.add('l.n < $1', f.before);
  const r = await db.prepare(`SELECT ${LEDGER_COLS} FROM ${LEDGER_FROM} WHERE ${w.sql} ORDER BY l.n DESC LIMIT ${PAGE + 1}`).bind(...w.params).all();
  return page(r.results.map(row), (x) => String(x.n));
}

// GET ledger?pid=&q=&kind=&from=&to=&ref=&before= -> {list, next}
export async function ledger(cx) {
  const s = cx.url.searchParams;
  const f = {};
  const pid = s.get('pid');
  if (pid) {
    if (!ID_RE.test(pid)) throw bad('pid', 'A player id: 32 characters 0-9 a-f.');
    f.pid = pid;
  }
  f.who = searchOf(s.get('q'));
  const kind = s.get('kind');
  if (kind) {
    if (!KINDS.includes(kind)) throw bad('kind', 'No such kind.');
    f.kind = kind;
  }
  if (s.get('from')) f.from = dayStart(s.get('from'), 'from');
  if (s.get('to')) f.to = dayStart(s.get('to'), 'to') + DAY;
  const ref = s.get('ref');
  if (ref) {
    const t = ref.trim();
    if (!/^[0-9A-Za-z_-]{1,64}$/.test(t)) throw bad('ref', 'A reference: an order id (WA...), a room id, a withdrawal id (WD...) or L<number>.');
    f.ref = t;
  }
  const c = cursorOf(s.get('before'), false);
  if (c) f.before = c.n;
  return ok(await ledgerPage(cx.env.DB, f));
}

// orphan: paid after its account was deleted (no coins went anywhere: refund it by UPI);
// upi_refunded: an orphan the owner marked REFUNDED BY UPI (final: refundUpi below)
const ORDER_STATES = ['pending', 'paid', 'failed', 'expired', 'orphan', 'upi_refunded'];

// An order's state as the panel lists it (a pending one whose QR ran out: expired).
const listState = (o, now) => (o.state === 'pending' && now > o.expires ? 'expired' : o.state);

// refunded_at, refunded_by: when and by which admin it was marked REFUNDED BY UPI (0 and '' else).
// orphan_at: an order paid after its account was deleted and credited when the phone made that
// account again (MONEY_AUTO D13): when the payment came (paid_at: when it was credited); 0 else.
// return_credit: 1 for an orphan made while the Worker variable CREDIT_ON_RETURN was on: its coins
// go to the account the same phone makes again, unless it is marked REFUNDED BY UPI first; 0 for
// every other order (an orphan with 0 is never credited: it waits for the owner's refund).
// asked_inr, asked_coins: what its QR asked, when TranzUPI said another amount was paid (MONEY_AUTO
// D7: inr and coins are then what was paid and what was credited; '' and 0 when the price was
// paid). open: the cron still asks TranzUPI about it (src/pay.js isOpen: pending or failed, not
// closed, made from config ORDERS_WATCHED_FROM on; a payment may still come in), next_check: when
// it asks next (0 unless open). by_hand: the owner settles it by hand (src/pay.js byHand: pending
// or failed and not closed, but made before ORDERS_WATCHED_FROM: no automatic check asks about it,
// only its webhook still decides it; open is false). closed_at: when it was closed (its last
// check brought no payment, or less than one coin was paid; = created: its QR could not be shown,
// nothing was charged; 0: never): a payment TranzUPI's webhook still brings after that is credited
// all the same, and closed_at stays. reason: where it stands, in the words its player reads
// (src/pay.js orderReason). credited_by: the admin who credited it with CREDIT THIS ORDER, or who
// closed it with SETTLED WITH ADD ('' else); settled: closed with SETTLED WITH ADD (paid, its coins
// given by an earlier ADD, none through the order); can_credit: CREDIT THIS ORDER may take it
// (creditable below; the server checks again); adds (an order it may take, else null): {n, list}:
// the coins added to its player by hand since it was made (ADD, addsOf below: n of them, the newest
// ADDS_SHOWN listed {at, coins, note, by}), each maybe the way it was settled; can_settle: SETTLED
// WITH ADD may take it (it may be credited and there is an ADD).
const orderRow = (o, now) => ({
  oid: o.oid, pid: o.pid, name: o.name ?? null, pack: o.pack, coins: o.coins, inr: o.inr, utr: o.utr, created: o.created, paid_at: o.paid_at,
  state: listState(o, now), refunded_at: o.refunded_at, refunded_by: o.refunded_by, orphan_at: o.orphan_at, return_credit: o.return_credit,
  asked_inr: o.asked_inr, asked_coins: o.asked_coins, open: isOpen(o), next_check: isOpen(o) ? o.next_check : 0, by_hand: byHand(o), closed_at: o.closed_at,
  reason: orderReason(o, now), credited_by: o.credited_by ?? '', settled: o.settled === 1, can_credit: creditable(o), adds: null, can_settle: false,
});

// An order CREDIT THIS ORDER may take: pending or failed, never credited (paid_at 0: a payment of
// less than one coin's price keeps its paid_at), and not open (no check of the cron asks about it
// any more: made before ORDERS_WATCHED_FROM, src/pay.js byHand, or its checks ended unpaid).
const creditable = (o) => (o.state === 'pending' || o.state === 'failed') && !o.paid_at && !isOpen(o);

// THE ADDS SINCE AN ORDER: the coins added to its player by hand (ADD: an 'admin' ledger row of more
// than 0) since the order was made, on any account of its chain (src/pay.js boughtChainSql: the
// account it was made on and those restored from it). Before CREDIT THIS ORDER, the way to settle a
// paid order no check credits was an ADD (design/MONEY_AUTO.txt E1), and an ADD leaves the order
// pending or failed: such an order must never be credited again. So CREDIT THIS ORDER goes through
// only when the admin saw every ADD since the order (the count he saw is checked inside its batch),
// and SETTLED WITH ADD closes it without coins. A gift given back to the player (REVERSE, gifts.js
// giftBack) writes the same kind of row, but brings only his own coins back: it settles no order,
// so it is no ADD here (its row's ref names an audit row of that action). (pid, now, created: SQL)
const addsWhere = (pid, now, created) => `l.kind = 'admin' AND l.d > 0 AND l.at >= ${created} AND l.pid IN (${boughtChainSql(pid, now)})
  AND NOT EXISTS (SELECT 1 FROM admin_log r WHERE l.ref GLOB 'L[0-9]*' AND r.n = CAST(substr(l.ref, 2) AS INTEGER) AND r.action = 'gift_back')`;
export const ADDS_SHOWN = 5;
// ?1 the order's account, ?2 now, ?3 when the order was made: the newest ADDS_SHOWN with the count
// of all (total), each with the admin who made it (the audit row its ref names: 'L' || n)
const ADDS_SQL = `SELECT COUNT(*) OVER () AS total, l.at, l.d, l.note,
    (SELECT g.user FROM admin_log g WHERE l.ref GLOB 'L[0-9]*' AND g.n = CAST(substr(l.ref, 2) AS INTEGER)) AS by
  FROM ledger l WHERE ${addsWhere('?1', '?2', '?3')} ORDER BY l.n DESC LIMIT ${ADDS_SHOWN}`;

// The ADDs since each order (orders: {pid, created}), one read each in one batch -> [{n, list}].
export async function addsOf(db, now, orders) {
  if (!orders.length) return [];
  const r = await db.batch(orders.map((o) => db.prepare(ADDS_SQL).bind(o.pid, now, o.created)));
  return r.map((x) => ({
    n: x.results[0]?.total ?? 0,
    list: x.results.map((a) => ({ at: a.at, coins: a.d, note: a.note, by: a.by ?? '' })),
  }));
}

// The orders a filter picks, newest first (after: "<created>.<oid>" to go on).
export async function ordersPage(db, now, f) {
  const w = new Where();
  if (f.pid) w.add('o.pid = $1', f.pid);
  if (f.state === 'expired') w.add("o.state = 'pending' AND o.expires < $1", now);
  else if (f.state === 'pending') w.add("o.state = 'pending' AND o.expires >= $1", now);
  else if (f.state) w.add('o.state = $1', f.state);
  if (f.text) {
    const t = f.text;
    if (OID_RE.test(t.toUpperCase())) {
      w.add('o.oid = $1', t.toUpperCase());
    } else {
      // a UTR (the bank's reference), a player's name, or the start of a player's id
      const named = `o.pid IN (SELECT id FROM accounts WHERE ${hasText('name', '$1')})`;
      if (HEX_RE.test(t)) w.add(`(o.utr = $1 OR ${named} OR (o.pid >= $2 AND o.pid < $3))`, t, ...idRange(t));
      else w.add(`(o.utr = $1 OR ${named})`, t);
    }
  }
  if (f.after) w.add('(o.created < $1 OR (o.created = $1 AND o.oid < $2))', f.after.n, f.after.key);
  const r = await db
    .prepare(`SELECT o.oid, o.pid, a.name, o.pack, o.coins, o.inr, o.utr, o.state, o.created, o.expires, o.paid_at, o.refunded_at, o.refunded_by,
        o.orphan_at, o.return_credit, o.asked_inr, o.asked_coins, o.next_check, o.closed_at, o.failed_at, o.credited_by, o.settled
        FROM pay_orders o LEFT JOIN accounts a ON a.id = o.pid WHERE ${w.sql} ORDER BY o.created DESC, o.oid DESC LIMIT ${PAGE + 1}`)
    .bind(...w.params)
    .all();
  const out = page(r.results.map((o) => orderRow(o, now)), (x) => `${x.created}.${x.oid}`);
  const may = out.list.filter((x) => x.can_credit);
  const adds = await addsOf(db, now, may);
  may.forEach((x, i) => {
    x.adds = adds[i];
    x.can_settle = adds[i].n > 0;
  });
  return out;
}

// GET orders?state=&q=&after= -> {list, next}. q: an order id, a UTR, or a player (name or id).
export async function orders(cx) {
  const s = cx.url.searchParams;
  const state = s.get('state') || '';
  if (state && !ORDER_STATES.includes(state)) throw new HttpError(400, 'bad', { field: 'state' });
  return ok(await ordersPage(cx.env.DB, cx.now, { state, text: searchOf(s.get('q')), after: cursorOf(s.get('after'), true) }));
}

// REFUNDED BY UPI (MONEY_AUTO D13): POST orders/upi_refunded {oid, note?, op} -> {again, state,
// refunded_at, refunded_by}. An 'orphan' order (paid after its account was deleted: no coins went
// anywhere, the owner sends the money back by UPI himself: TranzUPI has no refund API) becomes
// 'upi_refunded', with the admin and the moment: final, never credited after that (a payment is
// credited only to a pending or failed order, src/pay.js credit, and the phone's return only an
// orphan, creditOnReturn), never changed back (nothing in the panel or the API does). The owner
// presses it BEFORE he sends the money back, so nothing can give that order's coins to anyone once
// he pays. A guarded change (db.js): the audit row is the gate and is written only while the order
// is still 'orphan', so two taps, two admins, or the mark and the phone's return (which credits the
// order to its new account) at the same moment: one wins, the other changes nothing. note: 0..120
// characters (the audit row's reason). 409 "state" {state, by, at}: the order is not an orphan (any
// more): marked already (by, at), credited (paid: its coins were added, on the phone's return or
// before), or not paid after a delete (state: pending, expired, failed); 404 "none".
export async function refundUpi(cx) {
  const b = cx.body;
  if (typeof b.oid !== 'string' || !OID_RE.test(b.oid)) throw bad('oid', 'No such order.');
  const op = opOf(b);
  const note = textOf(b.note ?? '', 'note', 0, 120);
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 oid, ?6 note
  const P = [op, tok, cx.now, cx.session.user, b.oid, note];
  // the player's name: of the account when there is one, else of the account the panel deleted
  const name = `COALESCE(a.name, (SELECT json_extract(d.detail, '$.name') FROM admin_log d WHERE d.action = 'delete' AND d.target = o.pid
    ORDER BY d.n DESC LIMIT 1))`;
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'order_upi_refunded', o.oid, json_object('player', o.pid, 'name', ${name}, 'inr', o.inr, 'coins', o.coins,
            'utr', o.utr, 'paid_at', o.paid_at, 'state', json_object('before', o.state, 'after', 'upi_refunded')), ?6, ?1, ?2
        FROM pay_orders o LEFT JOIN accounts a ON a.id = o.pid WHERE o.oid = ?5 AND o.state = 'orphan' AND ${NEW_OP}`, P),
      stmt(db, `UPDATE pay_orders SET state = 'upi_refunded', refunded_at = ?3, refunded_by = ?4 WHERE oid = ?5 AND state = 'orphan' AND ${GATED}`, P),
    ],
    op, tok, 'order_upi_refunded', b.oid,
  );
  const o = await db.prepare('SELECT state, expires, refunded_at, refunded_by, orphan_at FROM pay_orders WHERE oid = ?1').bind(b.oid).first();
  if (!o) throw new HttpError(404, 'none', { msg: 'No such order.' });
  if (res.state === 'no') {
    const state = listState(o, cx.now);
    if (state === 'upi_refunded') {
      throw new HttpError(409, 'state', { state, by: o.refunded_by, at: o.refunded_at, msg: `Marked REFUNDED BY UPI already (by ${o.refunded_by}).` });
    }
    throw new HttpError(409, 'state', {
      state,
      msg:
        state !== 'paid'
          ? 'Only a payment that came after its player was deleted (TO REFUND) can be marked REFUNDED BY UPI.'
          : o.orphan_at > 0
            ? "The player's phone came back, and this order's coins were added to its new account: do not send the money back."
            : "This order's coins were added to the player's account: do not send the money back.",
    });
  }
  return ok({ again: res.state === 'again', state: o.state, refunded_at: o.refunded_at, refunded_by: o.refunded_by });
}

const UTR_RE = /^[0-9A-Za-z]{6,30}$/;

// CREDIT THIS ORDER (money v3 B4): POST orders/credit {oid, note, utr?, adds?, op} -> {again, state,
// coins, to, to_name, credited_by}. For a coin order the owner saw paid (in TranzUPI's dashboard, or
// the player's bank message with its UTR) that no automatic check will credit (creditable above: the
// orders made before ORDERS_WATCHED_FROM that the owner settles by hand, and those whose checks
// ended unpaid). One guarded batch (db.js) credits it as a SUCCESS would at this moment
// (src/pay.js credit): the order becomes 'paid' and closed (paid_at and closed_at now, credited_by
// the admin, the UTR typed if any), its coins and a 'buy' ledger row go to the account it belongs
// to now (src/pay.js payHomeSql: the end of its recoveries; the player reads "Bought coins"), and
// its price is added to the BOUGHT total of that chain (boughtChainSql). Exactly once: this batch
// changes only an order still pending or failed with paid_at 0, and so does every SUCCESS
// (src/pay.js credit, from the webhook or the cron), so of a click and a webhook, two clicks or two
// admins, only the first credits; a webhook that comes later finds the order paid and adds nothing,
// and an order a webhook credited first makes this refuse. Its gate also needs:
// - adds: how many ADDs since the order the admin saw listed (THE ADDS SINCE AN ORDER above; 0 when
//   none was shown) = how many there are now, so an order the owner settled with an ADD is never
//   credited a second time unseen;
// - a UTR typed is on no other order: one bank payment credits one order.
// note: 1 to 120 characters (the audit row's reason: how the owner knows it was paid). Refused,
// nothing changed: 409 "state" {state, why, msg}: why "paid" (credited already: by the payment
// service, or by hand: by; or closed with SETTLED WITH ADD), "orphan" (paid after its player was
// deleted: refund by UPI), "less" (less than one coin's price was paid: it was closed without
// coins), "open" {until} (the server still checks it: its coins come by themselves if it was paid),
// "gone" (the player's account is gone); 409 "adds" {why, adds: {n, list}}: ADDs the admin did not
// see (made since the page was loaded); 409 "utr" {why, field, oid}: the UTR is on that order
// already; 409 "mint" {why, limit, used, left}: its coins would pass the panel's daily limit of
// added COINS (mint.js); 404 "none".
export async function creditOrder(cx) {
  const b = cx.body;
  if (typeof b.oid !== 'string' || !OID_RE.test(b.oid)) throw bad('oid', 'No such order.');
  const op = opOf(b);
  const note = textOf(b.note, 'note', 1, 120);
  const utr = b.utr === undefined || b.utr === '' ? '' : b.utr;
  if (typeof utr !== 'string' || (utr !== '' && !UTR_RE.test(utr))) throw bad('utr', 'The UTR: 6 to 30 letters and digits, or nothing.');
  const adds = b.adds === undefined ? 0 : b.adds;
  if (!Number.isSafeInteger(adds) || adds < 0 || adds > 1000000) throw bad('adds', 'Reload the page and try again.');
  const db = cx.env.DB;
  const o = await db.prepare('SELECT oid, pid, coins, inr FROM pay_orders WHERE oid = ?1').bind(b.oid).first();
  if (!o) throw new HttpError(404, 'none', { msg: 'No such order.' });
  const limit = mintLimit(cx.env);
  const tok = newTok();
  // ?5 oid, ?6 note, ?7 utr, ?8 config ORDERS_WATCHED_FROM, ?9 the order's account, ?10 its coins,
  // ?11 its price in paise (as tools/fill_bought.sql rounds it), ?12 the mint limit (0: none),
  // ?13 the ADDs since the order the admin saw
  const P = [op, tok, cx.now, cx.session.user, o.oid, note, utr, ORDERS_WATCHED_FROM, o.pid, o.coins, Math.round(Number(o.inr) * 100), limit, adds];
  const home = payHomeSql('?9', '?3');
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'order_credit', o.oid, json_object('player', o.pid, 'to', (${home}), 'name', (SELECT name FROM accounts WHERE id = (${home})),
            'inr', o.inr, 'coins', o.coins, 'utr', CASE WHEN ?7 != '' THEN ?7 ELSE o.utr END, 'adds', ?13,
            'state', json_object('before', o.state, 'after', 'paid')), ?6, ?1, ?2
        FROM pay_orders o WHERE o.oid = ?5 AND o.state IN ('pending', 'failed') AND o.paid_at = 0
          AND (o.created < ?8 OR o.closed_at > 0) AND EXISTS (${home}) AND ${mintOk('?12', 'o.coins')}
          AND NOT EXISTS (SELECT 1 FROM pay_orders u WHERE ?7 != '' AND u.utr = ?7 AND u.oid != ?5)
          AND (SELECT COUNT(*) FROM ledger l WHERE ${addsWhere('?9', '?3', 'o.created')}) = ?13 AND ${NEW_OP}`, P),
      stmt(db, `UPDATE pay_orders SET state = 'paid', paid_at = ?3, op = ?2, credited_by = ?4, next_check = 0, misses = 0,
          closed_at = CASE WHEN closed_at = 0 THEN ?3 ELSE closed_at END, utr = CASE WHEN ?7 != '' THEN ?7 ELSE utr END
        WHERE oid = ?5 AND state IN ('pending', 'failed') AND paid_at = 0 AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + ?10 WHERE id = (${home}) AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, pd, kind, ref, at, bal)
        SELECT id, ?10, 0, 'buy', ?5, ?3, coins FROM accounts WHERE id = (${home}) AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET bought_paise = bought_paise + ?11 WHERE id IN (${boughtChainSql('?9', '?3')}) AND ${GATED}`, P),
      // the INBOX: paid as the 'buy' ledger row
      ...noteRows(db, await settings(cx.env, cx.now), {
        kind: 'paid',
        from: 'accounts',
        where: `id = (${home}) AND ${GATED}`,
        params: P,
        pid: 'id',
        ref: '?5',
        num: '?10',
        at: cx.now,
      }),
    ],
    op, tok, 'order_credit', o.oid,
  );
  const x = await db
    .prepare('SELECT state, created, paid_at, closed_at, next_check, failed_at, credited_by, settled FROM pay_orders WHERE oid = ?1')
    .bind(o.oid)
    .first();
  if (res.state === 'no') {
    const why = creditRefused(x, cx.now);
    if (why) throw why;
    // (creditable as it stands: the UTR is taken, ADDs unseen, the account it would go to is gone, or
    // the limit is passed)
    if (utr) {
      const other = await db.prepare('SELECT oid FROM pay_orders WHERE utr = ?1 AND oid != ?2 LIMIT 1').bind(utr, o.oid).first();
      if (other) {
        throw new HttpError(409, 'utr', {
          why: 'utr', field: 'utr', oid: other.oid,
          msg: `This UTR is on order ${other.oid} already: one payment credits one order. Check the UTR with the player's bank message.`,
        });
      }
    }
    const [seen] = await addsOf(db, cx.now, [{ pid: o.pid, created: x.created }]);
    if (seen.n !== adds) throw addsUnseen(seen);
    const home = await stmt(db, `SELECT EXISTS (${payHomeSql('?1', '?2')}) AS ok`, [o.pid, cx.now]).first();
    const over = home.ok ? await overMint(db, cx.now, limit, o.coins) : null;
    throw over ?? gone(x);
  }
  // (where the coins went, as the audit row says)
  const to = (await db.prepare("SELECT json_extract(detail, '$.to') AS id, json_extract(detail, '$.name') AS name FROM admin_log WHERE op = ?1").bind(op).first()) ?? {};
  return ok({ again: res.state === 'again', state: x.state, coins: o.coins, to: to.id ?? null, to_name: to.name ?? null, credited_by: x.credited_by });
}

const timesWord = (n) => (n === 1 ? 'once' : `${n} times`);

// 409 "adds": the ADDs since the order are not the ones the admin was shown.
const addsUnseen = (seen) =>
  new HttpError(409, 'adds', {
    why: 'adds', adds: seen,
    msg: `Coins were added to this player by hand ${timesWord(seen.n)} since this order was made, which this page did not show. If one of those ADDs was for this order, it is settled already: close it with SETTLED WITH ADD, never credit it.`,
  });

// SETTLED WITH ADD (money v3 B4): POST orders/settled {oid, note, op} -> {again, state, settled, by}.
// For an order the owner settled with an ADD before CREDIT THIS ORDER existed (or by mistake since):
// it may be credited (creditable above) and coins were added to its player by hand since it was made
// (THE ADDS SINCE AN ORDER). One guarded batch closes it as paid, settled (paid_at and closed_at
// now, credited_by the admin, settled 1), with no coins and no 'buy' ledger row (the ADD gave
// them; its coins stay as they are, not giftable as bought coins are), and adds its price to the
// BOUGHT total of its chain, as any paid order counts (tools/fill_bought.sql): the player did pay
// it. From then on a SUCCESS webhook finds the order paid and adds nothing, and CREDIT THIS ORDER
// refuses it (why "paid"). note: 1 to 120 characters (the audit row's reason: which ADD settled
// it). Refused, nothing changed: 409 "state" {state, why, msg} as CREDIT THIS ORDER's, and why
// "no_adds": no coins were added by hand since the order was made (CREDIT THIS ORDER is the way);
// 404 "none".
export async function settleOrder(cx) {
  const b = cx.body;
  if (typeof b.oid !== 'string' || !OID_RE.test(b.oid)) throw bad('oid', 'No such order.');
  const op = opOf(b);
  const note = textOf(b.note, 'note', 1, 120);
  const db = cx.env.DB;
  const o = await db.prepare('SELECT oid, pid, inr FROM pay_orders WHERE oid = ?1').bind(b.oid).first();
  if (!o) throw new HttpError(404, 'none', { msg: 'No such order.' });
  const tok = newTok();
  // ?5 oid, ?6 note, ?7 config ORDERS_WATCHED_FROM, ?8 the order's account, ?9 its price in paise
  const P = [op, tok, cx.now, cx.session.user, o.oid, note, ORDERS_WATCHED_FROM, o.pid, Math.round(Number(o.inr) * 100)];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'order_settled', o.oid, json_object('player', o.pid, 'inr', o.inr, 'coins', o.coins, 'utr', o.utr,
            'adds', (SELECT COUNT(*) FROM ledger l WHERE ${addsWhere('?8', '?3', 'o.created')}),
            'state', json_object('before', o.state, 'after', 'paid')), ?6, ?1, ?2
        FROM pay_orders o WHERE o.oid = ?5 AND o.state IN ('pending', 'failed') AND o.paid_at = 0 AND (o.created < ?7 OR o.closed_at > 0)
          AND EXISTS (SELECT 1 FROM ledger l WHERE ${addsWhere('?8', '?3', 'o.created')}) AND ${NEW_OP}`, P),
      stmt(db, `UPDATE pay_orders SET state = 'paid', paid_at = ?3, op = ?2, credited_by = ?4, settled = 1, next_check = 0, misses = 0,
          closed_at = CASE WHEN closed_at = 0 THEN ?3 ELSE closed_at END
        WHERE oid = ?5 AND state IN ('pending', 'failed') AND paid_at = 0 AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET bought_paise = bought_paise + ?9 WHERE id IN (${boughtChainSql('?8', '?3')}) AND ${GATED}`, P),
    ],
    op, tok, 'order_settled', o.oid,
  );
  const x = await db
    .prepare('SELECT state, created, paid_at, closed_at, next_check, failed_at, credited_by, settled FROM pay_orders WHERE oid = ?1')
    .bind(o.oid)
    .first();
  if (res.state === 'no') {
    const why = creditRefused(x, cx.now);
    if (why) throw why;
    throw new HttpError(409, 'state', {
      state: x.state, why: 'no_adds',
      msg: 'No coins were added to this player by hand since this order was made, so nothing settled it: if it was paid, use CREDIT THIS ORDER.',
    });
  }
  return ok({ again: res.state === 'again', state: x.state, settled: x.settled === 1, by: x.credited_by });
}

// Why CREDIT THIS ORDER changed nothing, as far as the order itself tells (x: the order as it is
// now): 409 "state" {state, why, msg}; null when the order is still one it may take.
function creditRefused(x, now) {
  const no = (why, msg, more = {}) => new HttpError(409, 'state', { state: x.state, why, ...more, msg });
  if (x.state === 'paid') {
    if (x.settled === 1) return no('paid', `Closed as settled with an ADD already (by ${x.credited_by}): nothing more was added.`, { by: x.credited_by });
    return x.credited_by
      ? no('paid', `Credited by hand already (by ${x.credited_by}): nothing more was added.`, { by: x.credited_by })
      : no('paid', "The payment service confirmed this payment and its coins were added already: do not add them again.");
  }
  if (x.state === 'orphan' || x.state === 'upi_refunded') {
    return no('orphan', 'Paid after the player was deleted: there is no account to credit. Refund it by UPI.');
  }
  if (x.paid_at > 0) return no('less', "Less than one coin's price was paid for this order: it was closed without coins. Settle it with the player by UPI.");
  if (isOpen(x)) {
    const until = watchEnd(x);
    return no('open', `The server still checks this order with the payment service${until > now ? ` until about ${istTime(until)}` : ''}: if it was paid, its coins come by themselves. Try again after that.`, { until });
  }
  return null;
}

// ... and the account it would go to is gone (deleted, or moved into one deleted since).
const gone = (x) =>
  new HttpError(409, 'state', { state: x.state, why: 'gone', msg: "The player's account is gone (deleted): no coins can be added. Refund the payment by UPI." });
