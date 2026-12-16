// GIFTS (the page #/gifts): the coins players sent each other as gifts (src/gift.js), by player
// and by days, newest first, and the players who sent and got the most coins in a few days; the
// actions REVERSE (a gift given back, all or part of it) and GIFT SWITCHES (an account that may not
// send gifts, or get them). Every action is a guarded change (db.js).
import { HttpError, ok } from './http.js';
import { GATED, ID_RE, NEW_OP, PAGE, amountOf, bad, change, cursorOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { dayStart } from './books.js';
import { COINS_MAX, confirmOf } from './users.js';
import { DAY, IST_OFFSET } from '../../src/config.js';
import { NEVER } from '../../src/giftrules.js';
import { istDay } from '../../src/util.js';

// The longest stretch GET gifts/top reads, in days.
export const TOP_DAYS = 31;
// How many players each list of GET gifts/top has.
export const TOP_N = 20;

// A gift's op as the game makes it (src/gift.js).
const GOP_RE = /^[A-Za-z0-9_-]{16,64}$/;

function pidOf(v) {
  if (typeof v !== 'string' || !ID_RE.test(v)) throw bad('pid', 'A player id: 32 characters 0-9 a-f.');
  return v;
}

function gopOf(v) {
  if (typeof v !== 'string' || !GOP_RE.test(v)) throw bad('gop', 'Reload the page and try again.');
  return v;
}

// A side of a gift as the lists show it (a: the alias of its account row, LEFT JOINed; at: the
// gift's moment): 'deleted' when the row is gone or is of a later life (made after the gift: an
// admin DELETE, and the same phone came back), else what it is now: 'moved' (RESTORE COINS moved
// its coins to another account), 'blocked' or 'open'.
const stateSql = (a, at) =>
  `CASE WHEN ${a}.id IS NULL OR ${a}.created > ${at} THEN 'deleted' WHEN ${a}.closed = 0 THEN 'open' WHEN ${a}.blocked = 1 THEN 'blocked' ELSE 'moved' END`;

// The gifts of one branch of the list (where: its own filter), in the days [?2, ?3) and after the
// cursor (?4 the gift's at, ?5 its rowid; ?4 NULL: from the newest).
const branch = (where) => `SELECT g.rowid AS k, g.pid, g.op, g.rid, g.amount, g.name AS name_then, g.at FROM gifts g
  WHERE ${where} AND g.at >= ?2 AND g.at < ?3 AND (?4 IS NULL OR g.at < ?4 OR (g.at = ?4 AND g.rowid < ?5))`;

// GET gifts?pid=&from=&to=&after= -> {list, next, totals}: the gifts, newest first, PAGE at a time
// (after: "<at>.<rowid>" of the last one shown). pid: only the gifts this player sent or got (a
// full id; every life of the account: a deleted account's gifts stay). from, to: IST days
// (YYYY-MM-DD), both included. A gift: {pid, name, op, rid, rname, name_then (the receiver's name
// when it was sent), amount, at, back (coins of it given back: REVERSE), left (amount - back),
// from_state, to_state (its sender and its receiver: stateSql)}; name, rname: the names the
// accounts have now (null: deleted). totals, on the first page of a player's list: {sent, sent_n,
// receivers, got, got_n, senders}: the coins it sent, in how many gifts, to how many players, and
// the same for the coins it got (in the days asked); null otherwise.
export async function gifts(cx) {
  const s = cx.url.searchParams;
  const pid = s.get('pid') ? pidOf(s.get('pid')) : '';
  const from = s.get('from') ? dayStart(s.get('from'), 'from') : 0;
  const to = s.get('to') ? dayStart(s.get('to'), 'to') + DAY : NEVER;
  const after = cursorOf(s.get('after'), true);
  if (after && !/^[0-9]{1,16}$/.test(after.key)) throw bad('cursor', 'Reload the page.');
  const x = pid ? `${branch('g.pid = ?1')} UNION ALL ${branch('g.rid = ?1 AND g.pid != ?1')}` : branch('1');
  const db = cx.env.DB;
  const P = [pid, from, to, after ? after.n : null, after ? Number(after.key) : 0];
  const reads = [
    db
      .prepare(`SELECT x.k, x.pid, x.op, x.rid, x.amount, x.name_then, x.at, s.name, r.name AS rname,
          ${stateSql('s', 'x.at')} AS from_state, ${stateSql('r', 'x.at')} AS to_state,
          (SELECT COALESCE(SUM(b.amount), 0) FROM gift_backs b WHERE b.pid = x.pid AND b.op = x.op) AS back
        FROM (${x}) x LEFT JOIN accounts s ON s.id = x.pid LEFT JOIN accounts r ON r.id = x.rid
        ORDER BY x.at DESC, x.k DESC LIMIT ${PAGE + 1}`)
      .bind(...P),
  ];
  if (pid && !after) {
    reads.push(
      db
        .prepare(`SELECT o.sent, o.sent_n, o.receivers, i.got, i.got_n, i.senders FROM
          (SELECT COALESCE(SUM(amount), 0) AS sent, COUNT(*) AS sent_n, COUNT(DISTINCT rid) AS receivers FROM gifts
            WHERE pid = ?1 AND at >= ?2 AND at < ?3) o,
          (SELECT COALESCE(SUM(amount), 0) AS got, COUNT(*) AS got_n, COUNT(DISTINCT pid) AS senders FROM gifts
            WHERE rid = ?1 AND pid != ?1 AND at >= ?2 AND at < ?3) i`)
        .bind(pid, from, to),
    );
  }
  const r = await db.batch(reads);
  const p = page(
    r[0].results.map((g) => ({
      pid: g.pid, name: g.name ?? null, op: g.op, rid: g.rid, rname: g.rname ?? null, name_then: g.name_then, amount: g.amount, at: g.at,
      back: g.back, left: g.amount - g.back, from_state: g.from_state, to_state: g.to_state, k: g.k,
    })),
    (g) => `${g.at}.${g.k}`,
  );
  for (const g of p.list) delete g.k;
  return ok({ ...p, totals: r[1] ? r[1].results[0] : null });
}

// GET gifts/top?from=&to= -> {from, to, receivers: [{rid, name, coins, gifts, senders}], senders:
// [{pid, name, coins, gifts, receivers}]}: the TOP_N players who got the most coins as gifts in
// those IST days (from, to: YYYY-MM-DD, both included; none: today; only from: from then until
// today; only to: that day), with how many gifts and from how many players, and the TOP_N who sent
// the most. At most TOP_DAYS days (400 "bad" field to). from, to in the answer: the moments read,
// [from, to).
export async function giftsTop(cx) {
  const s = cx.url.searchParams;
  const today = istDay(cx.now) * DAY - IST_OFFSET;
  const to = s.get('to') ? dayStart(s.get('to'), 'to') + DAY : today + DAY;
  const from = s.get('from') ? dayStart(s.get('from'), 'from') : to - DAY;
  if (to <= from) throw bad('to', 'TO must not be before FROM.');
  if (to - from > TOP_DAYS * DAY) throw bad('to', `At most ${TOP_DAYS} days.`);
  const db = cx.env.DB;
  const [rec, snd] = await db.batch([
    db
      .prepare(`SELECT g.rid, a.name, SUM(g.amount) AS coins, COUNT(*) AS gifts, COUNT(DISTINCT g.pid) AS senders
        FROM gifts g LEFT JOIN accounts a ON a.id = g.rid WHERE g.at >= ?1 AND g.at < ?2
        GROUP BY g.rid ORDER BY coins DESC, gifts DESC, g.rid LIMIT ${TOP_N}`)
      .bind(from, to),
    db
      .prepare(`SELECT g.pid, a.name, SUM(g.amount) AS coins, COUNT(*) AS gifts, COUNT(DISTINCT g.rid) AS receivers
        FROM gifts g LEFT JOIN accounts a ON a.id = g.pid WHERE g.at >= ?1 AND g.at < ?2
        GROUP BY g.pid ORDER BY coins DESC, gifts DESC, g.pid LIMIT ${TOP_N}`)
      .bind(from, to),
  ]);
  const named = (x) => ({ ...x, name: x.name ?? null });
  return ok({ from, to, receivers: rec.results.map(named), senders: snd.results.map(named) });
}

// Where one side of a gift is now, as SQL (pid: the account that side had at the gift's moment,
// at: that moment; parameters or subqueries of parameters, never columns of an outer query): its
// RESTORE COINS moves since (recover_in rows: ref the account moved from, pid the one moved to),
// never across an admin DELETE of an account (a new account with the same id is another player),
// at most 32 of them; the last account of that chain still of that life (its row made no later
// than the move into it). NULL when there is none, or when that account moved on to one that is
// gone. A blocked account is its own end: REVERSE may take from it.
export const HOME_AT = (pid, at) => `(WITH RECURSIVE hop(id, at, n) AS (
    SELECT ${pid}, ${at}, 0
    UNION ALL
    SELECT l.pid, l.at, hop.n + 1 FROM hop JOIN ledger l ON l.ref = hop.id AND l.kind = 'recover_in' AND l.at >= hop.at
      WHERE hop.n < 32 AND NOT EXISTS (SELECT 1 FROM admin_log d WHERE d.action = 'delete' AND d.target = hop.id
        AND d.at > hop.at AND d.at < l.at))
  SELECT id FROM (SELECT a.id, a.closed, a.moved_to FROM hop JOIN accounts a ON a.id = hop.id AND a.created <= hop.at
      ORDER BY hop.n DESC LIMIT 1)
  WHERE NOT (closed = 1 AND moved_to != ''))`;

// A column of the gift whose sender is p and whose op is o (parameters), as a subquery.
const GIFT = (c, p, o) => `(SELECT ${c} FROM gifts WHERE pid = ${p} AND op = ${o})`;

// REVERSE's two accounts: from, where the receiver's coins are now (they are taken from it), and
// to, where the sender's are (they go back to it).
const sidesOf = (p, o) => ({ from: HOME_AT(GIFT('rid', p, o), GIFT('at', p, o)), to: HOME_AT(p, GIFT('at', p, o)) });

const SIDE = (x) => `SELECT a.id, a.name, a.coins - a.win_coins AS deposit,
    CASE WHEN a.closed = 0 THEN 'open' WHEN a.blocked = 1 THEN 'blocked' ELSE 'moved' END AS state
  FROM accounts a WHERE a.id = ${x}`;

// A gift as REVERSE sees it now (null: no such gift): {gift: {pid, op, rid, name_then, amount, at},
// backs: [{amount, at, log}] (REVERSEs before; log: the audit row), left (amount - backs), from, to:
// {id, name, deposit, state} | null (gone: deleted, or moved on to an account that is)}.
async function giftNow(db, pid, gop) {
  const s = sidesOf('?1', '?2');
  const [g, backs, from, to] = await db.batch([
    db.prepare('SELECT pid, op, rid, name AS name_then, amount, at FROM gifts WHERE pid = ?1 AND op = ?2').bind(pid, gop),
    db.prepare('SELECT amount, at, log FROM gift_backs WHERE pid = ?1 AND op = ?2 ORDER BY n').bind(pid, gop),
    db.prepare(SIDE(s.from)).bind(pid, gop),
    db.prepare(SIDE(s.to)).bind(pid, gop),
  ]);
  const gift = g.results[0];
  if (!gift) return null;
  const left = gift.amount - backs.results.reduce((n, b) => n + b.amount, 0);
  return { gift, backs: backs.results, left, from: from.results[0] ?? null, to: to.results[0] ?? null };
}

const noGift = () => new HttpError(404, 'none', { msg: 'No such gift.' });

// GET gifts/back?pid=&gop= -> giftNow(): what the REVERSE sheet shows (pid: the gift's sender, gop:
// its op).
export async function giftBackPreview(cx) {
  const s = cx.url.searchParams;
  const now = await giftNow(cx.env.DB, pidOf(s.get('pid')), gopOf(s.get('gop')));
  if (!now) throw noGift();
  return ok(now);
}

// POST gifts/back {pid, gop, amount, reason, confirm, op} -> {again, left, from: {id, deposit},
// to: {id, deposit}}: REVERSE, all or part of one gift (pid: its sender, gop: its op). Takes amount
// from the COINS (DEPOSIT, never WINNING, never below zero) of the account the receiver's coins are
// in now and gives it to the one the sender's coins are in now (giftNow from, to), with a ledger row
// of kind 'admin' on each side (note: the reason; ref: L<the audit row>), which the players read as
// "Removed by admin: <reason>" and "Added by admin: <reason>", and a gift_backs row: the coins of
// this gift given back, which the sender may send again (src/giftrules.js). confirm: the from
// player's name or the first 8 characters of its id. Refusals, the first that fits: 404 none (no
// such gift); 409 left {left} (not that much of it left); 409 gone (a side is gone); 409 same (both
// sides are one account now); 409 low {have} (from has fewer COINS); 400 bad confirm; 409 state.
export async function giftBack(cx) {
  const b = cx.body;
  const pid = pidOf(b.pid);
  const gop = gopOf(b.gop);
  const op = opOf(b);
  const amount = amountOf(b.amount, COINS_MAX);
  const reason = textOf(b.reason, 'reason', 1, 120);
  const confirm = confirmOf(b);
  const db = cx.env.DB;
  const was = await giftNow(db, pid, gop);
  if (!was) throw noGift();
  const tok = newTok();
  // ?5 the gift's sender, ?6 its op, ?7 amount, ?8 reason, ?9 confirm
  const P = [op, tok, cx.now, cx.session.user, pid, gop, amount, reason, confirm];
  const { from, to } = sidesOf('?5', '?6');
  const LOG = '(SELECT n FROM admin_log WHERE op = ?1)';
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'gift_back', f.id, json_object(
            'gift', json_object('from', g.pid, 'to', g.rid, 'op', g.op, 'amount', g.amount, 'at', g.at),
            'amount', ?7,
            'taken_from', json_object('id', f.id, 'name', f.name, 'before', f.coins - f.win_coins, 'after', f.coins - f.win_coins - ?7),
            'given_to', json_object('id', t.id, 'name', t.name, 'before', t.coins - t.win_coins, 'after', t.coins - t.win_coins + ?7)),
          ?8, ?1, ?2
        FROM gifts g JOIN accounts f ON f.id = ${from} JOIN accounts t ON t.id = ${to}
        WHERE g.pid = ?5 AND g.op = ?6 AND f.id != t.id AND f.coins - f.win_coins >= ?7
          AND (f.name = ?9 COLLATE NOCASE OR substr(f.id, 1, 8) = lower(?9))
          AND g.amount - (SELECT COALESCE(SUM(b.amount), 0) FROM gift_backs b WHERE b.pid = ?5 AND b.op = ?6) >= ?7
          AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET coins = coins - ?7 WHERE id = ${from} AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + ?7 WHERE id = ${to} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT x.id, -?7, 0, 'admin', 'L' || ${LOG}, ?3, x.coins, ?8 FROM accounts x WHERE x.id = ${from} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT x.id, ?7, 0, 'admin', 'L' || ${LOG}, ?3, x.coins, ?8 FROM accounts x WHERE x.id = ${to} AND ${GATED}`, P),
      stmt(db, `INSERT INTO gift_backs (pid, op, rid, amount, gat, at, log)
        SELECT g.pid, g.op, g.rid, ?7, g.at, ?3, ${LOG} FROM gifts g WHERE g.pid = ?5 AND g.op = ?6 AND ${GATED}`, P),
    ],
    op, tok, 'gift_back', was.from ? was.from.id : '',
  );
  const now = await giftNow(db, pid, gop);
  if (res.state === 'no') {
    if (now.left < amount) {
      throw new HttpError(409, 'left', { left: now.left, msg: now.left > 0 ? `Only ${now.left} of this gift is left to give back.` : 'All of this gift was given back already.' });
    }
    if (!now.from || !now.to) throw new HttpError(409, 'gone', { msg: 'A player of this gift is gone (deleted, or moved to an account that is): nothing can be given back.' });
    if (now.from.id === now.to.id) throw new HttpError(409, 'same', { msg: 'Both sides of this gift are one account now: there is nothing to give back.' });
    if (now.from.deposit < amount) throw new HttpError(409, 'low', { have: now.from.deposit, msg: `The player it is taken from has only ${now.from.deposit} COINS.` });
    const typed = await db.prepare('SELECT (name = ?2 COLLATE NOCASE OR substr(id, 1, 8) = lower(?2)) AS yes FROM accounts WHERE id = ?1').bind(now.from.id, confirm).first();
    if (!typed || !typed.yes) throw bad('confirm', "That is not this player's name or the first 8 characters of the id.");
    throw new HttpError(409, 'state', { msg: 'Something changed meanwhile: reload the page and try again.' });
  }
  const side = (x) => (x ? { id: x.id, deposit: x.deposit } : null);
  return ok({ again: res.state === 'again', left: now.left, from: side(now.from), to: side(now.to) });
}

// POST user/gift_block {id, block_send, block_receive, reason, op} -> {again, gift_block: {send,
// receive}}: GIFT SWITCHES, the account's gift_block (1: it cannot send gifts, POST /v1/gift
// answers 403 nosend; 2: nobody can send it one, 404 to). RESTORE COINS carries them to the account
// the coins move to. Not on an account RESTORE COINS closed (409 moved: switch the account it moved
// to); 409 state: they are so already.
export async function giftBlock(cx) {
  const b = cx.body;
  if (typeof b.id !== 'string' || !ID_RE.test(b.id)) throw bad('id', 'A player id: 32 characters 0-9 a-f.');
  const id = b.id;
  const op = opOf(b);
  if (typeof b.block_send !== 'boolean') throw bad('block_send', 'On or off.');
  if (typeof b.block_receive !== 'boolean') throw bad('block_receive', 'On or off.');
  const bits = (b.block_send ? 1 : 0) | (b.block_receive ? 2 : 0);
  const reason = textOf(b.reason, 'reason', 1, 120);
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 id, ?6 the switches, ?7 reason
  const P = [op, tok, cx.now, cx.session.user, id, bits, reason];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'gift_block', a.id, json_object('name', a.name, 'before', a.gift_block, 'after', ?6), ?7, ?1, ?2
        FROM accounts a WHERE a.id = ?5 AND (a.closed = 0 OR a.blocked = 1) AND a.gift_block != ?6 AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET gift_block = ?6 WHERE id = ?5 AND ${GATED}`, P),
    ],
    op, tok, 'gift_block', id,
  );
  const a = await db.prepare('SELECT closed, blocked, gift_block FROM accounts WHERE id = ?1').bind(id).first();
  if (res.state === 'no') {
    if (!a) throw new HttpError(404, 'none', { msg: 'No such player (deleted?).' });
    if (a.closed && !a.blocked) throw new HttpError(409, 'moved', { msg: 'This player moved to a new phone: change the switches of the new account.' });
    throw new HttpError(409, 'state', { msg: 'The switches are like that already.' });
  }
  return ok({ again: res.state === 'again', gift_block: a ? { send: (a.gift_block & 1) !== 0, receive: (a.gift_block & 2) !== 0 } : null });
}
