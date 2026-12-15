// GIFTS (the page #/gifts): the coins players sent each other as gifts (src/gift.js), by player
// and by days, newest first, and the players who sent and got the most coins in a few days.
import { ok } from './http.js';
import { ID_RE, PAGE, bad, cursorOf, page } from './db.js';
import { dayStart } from './books.js';
import { DAY, IST_OFFSET } from '../../src/config.js';
import { NEVER } from '../../src/giftrules.js';
import { istDay } from '../../src/util.js';

// The longest stretch GET gifts/top reads, in days.
export const TOP_DAYS = 31;
// How many players each list of GET gifts/top has.
export const TOP_N = 20;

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
  const pid = s.get('pid') || '';
  if (pid && !ID_RE.test(pid)) throw bad('pid', 'A player id: 32 characters 0-9 a-f.');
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
