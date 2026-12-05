// TRANSACTIONS: the ledger of every account (search and filters) and the coin orders.
import { HttpError, ok } from './http.js';
import { HEX_RE, ID_RE, OID_RE, PAGE, bad, cursorOf, idRange, page } from './db.js';
import { reasonOf } from '../../src/pay.js';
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
function dayStart(v, field) {
  if (typeof v !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(v)) throw bad(field, 'A date: YYYY-MM-DD.');
  const ms = Date.parse(`${v}T00:00:00Z`);
  if (!Number.isFinite(ms) || new Date(ms).toISOString().slice(0, 10) !== v) throw bad(field, 'A date: YYYY-MM-DD.');
  return ms - IST_OFFSET;
}

const LEDGER_COLS = `l.n, l.pid, l.at, l.kind, l.d, l.pd, l.w, l.ref, l.bal, l.note, a.name AS pname,
  c.name AS cname, c.outcome AS cout, c.tid AS ctid, c.started AS cstart, c.ended AS cend,
  o.inr, w.upi, w.state AS wstate, w.note AS wnote`;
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

// orphan: paid after its account was deleted (no coins went anywhere: refund it by UPI)
const ORDER_STATES = ['pending', 'paid', 'failed', 'expired', 'orphan'];

const orderRow = (o, now) => ({
  oid: o.oid, pid: o.pid, name: o.name ?? null, pack: o.pack, coins: o.coins, inr: o.inr, utr: o.utr, created: o.created, paid_at: o.paid_at,
  state: o.state === 'pending' && now > o.expires ? 'expired' : o.state,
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
    .prepare(`SELECT o.oid, o.pid, a.name, o.pack, o.coins, o.inr, o.utr, o.state, o.created, o.expires, o.paid_at FROM pay_orders o
      LEFT JOIN accounts a ON a.id = o.pid WHERE ${w.sql} ORDER BY o.created DESC, o.oid DESC LIMIT ${PAGE + 1}`)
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
