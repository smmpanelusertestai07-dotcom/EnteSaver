// TRANSACTIONS: the ledger of every account (search and filters), the coin orders, and REFUNDED BY
// UPI on an order paid after its account was deleted.
import { HttpError, ok } from './http.js';
import { GATED, HEX_RE, ID_RE, NEW_OP, OID_RE, PAGE, UPI_SHOWN, bad, change, cursorOf, idRange, newTok, opOf, page, stmt, textOf } from './db.js';
import { byHand, isOpen, orderReason, reasonOf } from '../../src/pay.js';
import { DAY, IST_OFFSET } from '../../src/config.js';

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

// The search box: a name (part of it, any case) or an id (its start, 2 to 32 hex). likeOf: the
// LIKE pattern of "contains this text" (with ESCAPE '\').
export const likeOf = (t) => `%${t.replace(/[\\%_]/g, (c) => `\\${c}`)}%`;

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
    w.add(`(${col} IN (SELECT id FROM accounts WHERE name LIKE $1 ESCAPE '\\') OR (${col} >= $2 AND ${col} < $3))`, likeOf(text), ...idRange(text));
  } else {
    w.add(`${col} IN (SELECT id FROM accounts WHERE name LIKE $1 ESCAPE '\\')`, likeOf(text));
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
// (src/pay.js orderReason).
const orderRow = (o, now) => ({
  oid: o.oid, pid: o.pid, name: o.name ?? null, pack: o.pack, coins: o.coins, inr: o.inr, utr: o.utr, created: o.created, paid_at: o.paid_at,
  state: listState(o, now), refunded_at: o.refunded_at, refunded_by: o.refunded_by, orphan_at: o.orphan_at, return_credit: o.return_credit,
  asked_inr: o.asked_inr, asked_coins: o.asked_coins, open: isOpen(o), next_check: isOpen(o) ? o.next_check : 0, by_hand: byHand(o), closed_at: o.closed_at,
  reason: orderReason(o, now),
});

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
      const named = `o.pid IN (SELECT id FROM accounts WHERE name LIKE $2 ESCAPE '\\')`;
      if (HEX_RE.test(t)) w.add(`(o.utr = $1 OR ${named} OR (o.pid >= $3 AND o.pid < $4))`, t, likeOf(t), ...idRange(t));
      else w.add(`(o.utr = $1 OR ${named})`, t, likeOf(t));
    }
  }
  if (f.after) w.add('(o.created < $1 OR (o.created = $1 AND o.oid < $2))', f.after.n, f.after.key);
  const r = await db
    .prepare(`SELECT o.oid, o.pid, a.name, o.pack, o.coins, o.inr, o.utr, o.state, o.created, o.expires, o.paid_at, o.refunded_at, o.refunded_by,
        o.orphan_at, o.return_credit, o.asked_inr, o.asked_coins, o.next_check, o.closed_at
        FROM pay_orders o LEFT JOIN accounts a ON a.id = o.pid WHERE ${w.sql} ORDER BY o.created DESC, o.oid DESC LIMIT ${PAGE + 1}`)
    .bind(...w.params)
    .all();
  return page(r.results.map((o) => orderRow(o, now)), (x) => `${x.created}.${x.oid}`);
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
