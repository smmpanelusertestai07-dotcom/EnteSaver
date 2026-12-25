// SUPPORT (README.txt SUPPORT; migration 0022_support.sql; the runtime setting `support`, off by
// default): a player writes to the team from the game, and the team answers on the admin panel's
// SUPPORT page (admin/src/support.js). Only the player and the team ever see a ticket, and the
// player never learns who of the team answered. (The website's mail address is another way to the
// team: site/pages/help.mjs.)
//
// Three calls, signed like every /v1 call; each answers 404 "off" while the setting is off:
//   GET  /v1/support            the caller's own tickets with their talk
//   POST /v1/support/send       a new ticket, or one more message in one of his
//   POST /v1/support/read       the answers of a ticket are read -> {unread}
// and GET /v1/lobby adds support {unread} while it is on (unreadStatement: a bounded read, as the
// lobby polls every 20 s). A ticket is
//   open      the player wrote last and waits for the team
//   answered  the team wrote last
//   closed    the team closed it, or it closed by itself AUTO_CLOSE_D days after an answer; KEEP_D
//             days later it is deleted (sweepSupport, once an hour)
//
// Every write is one batch gated on its own row: the first statement makes or moves the ticket, only
// while every limit holds in that very statement, and stamps it with this call's op; the others run
// only with that op. So calls that overlap cannot get past a limit together (D1 runs one batch at a
// time), and a call that is refused leaves nothing behind.
import { authenticate } from './auth.js';
import { DAY, IST_OFFSET } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { ipDayHash, netOf } from './iphash.js';
import { CLEAN_HOUR_IST, istHour } from './notify.js';
import { VERSION_MAX, cfgOf } from './settings.js';
import { TID_RE, isInt, istDay, randomHex, statement } from './util.js';

export const SUPPORT_TABLES = Object.freeze(['support_tickets', 'support_msgs', 'support_days']);
export const SUPPORT_PATH = '/v1/support';
export const SUPPORT_SEND_PATH = '/v1/support/send';
export const SUPPORT_READ_PATH = '/v1/support/read';
// bytes of one message: WORDS_MAX characters of any script, sent as UTF-8 (at most 4 bytes each) or
// as JSON \u escapes (6 bytes, 12 for an emoji), and the short fields beside them
export const SUPPORT_BODY = 8192;
export const TOPICS = Object.freeze(['payment', 'withdraw', 'room', 'account', 'bug', 'privacy', 'idea', 'other']);
export const WORDS_MIN = 10;
export const WORDS_MAX = 500;
export const DEVICE_MAX = 60;
export const OPEN_MAX = 2;              // tickets of one player that wait for the team at once (409 "support_open")
export const DAY_PLAYER = 5;            // messages of one player per IST day (429 "support_day")
// ... from one address (counted as a keyed hash, src/iphash.js), and for the whole server: 503
// "support_full". The last part of the server's day is kept for players who bought coins or whose
// account is a day old, so that new accounts alone cannot fill it.
export const DAY_ADDRESS = 50;
export const DAY_SERVER = 500;
export const DAY_SERVER_NEW = 400;
export const NEW_ACCOUNT = DAY;
export const TICKETS_SHOWN = 10;        // GET /v1/support: his newest tickets...
export const MSGS_SHOWN = 20;           // ... with the newest messages of each
export const UNREAD_MAX = 10;           // the unread count stops here
export const AUTO_CLOSE_D = 7;
export const KEEP_D = 90;
export const DAYS_KEPT = 7;             // the day counters
export const SWEEP_ROWS = 100;          // tickets one statement of the upkeep changes at most

export const supportOn = (cfg) => cfg?.support === true;

async function needOn(cx) {
  if (!supportOn(await cfgOf(cx))) throw new HttpError(404, 'off');
}

// ------------------------------------------------------------ the words

// What cannot be seen: control and direction characters, zero-width marks, fillers, private use,
// halves of a character. Kept: the line break, the joiners U+200C and U+200D (Indian scripts and
// emoji are written with them) and the two emoji marks U+FE0E and U+FE0F.
const UNSEEN = /(?![\n\t\u200c\u200d\ufe0e\ufe0f])[\p{Cc}\p{Cf}\p{Cs}\p{Co}\p{Default_Ignorable_Code_Point}]/gu;
// ... but only where they join something: one at the start or after a space goes, and in a row the
// third and what follows, so that words nobody can see are no message. (U+2800, the blank of Braille,
// is a space.)
const LOOSE = /(^|[\s\u2800]|[\u200c\u200d\ufe0e\ufe0f]{2})[\u200c\u200d\ufe0e\ufe0f]+/g;

/**
 * Typed text as a ticket keeps it, the player's and the team's (admin/src/support.js): plain text,
 * its line breaks as "\n" with one empty line in a row at most, single spaces, nothing unseen.
 * null when that is not min..max characters (code points) long, or not a text at all.
 */
export function cleanWords(v, min, max) {
  if (typeof v !== 'string') return null;
  const t = v
    .replace(/\r\n?|[\v\f\u0085\u2028\u2029]/g, '\n')
    .replace(UNSEEN, '')
    .replace(LOOSE, '$1')
    .replace(/(?:[^\S\n]|\u2800)+/g, ' ')
    .replace(/ ?\n ?/g, '\n')
    .replace(/\n{3,}/g, '\n\n')
    .trim();
  const n = [...t].length;
  return n < min || n > max ? null : t;
}

// The phone as one line, cut at DEVICE_MAX: what the game says beside the words is never a reason to
// refuse them.
const deviceOf = (v) => [...(cleanWords(v, 0, Infinity) ?? '').replace(/\n+/g, ' ')].slice(0, DEVICE_MAX).join('').trim();

const REF_RE = /^(?:WA[0-9A-F]{24}|WD[0-9A-F]{16}|[0-9a-f]{16})$/;

/** The message a body asks to send, checked (null: 400 "bad"). id 0: a new ticket. */
export function messageOf(b) {
  const id = b.id ?? 0;
  if (!isInt(id, 0, Number.MAX_SAFE_INTEGER)) return null;
  // (a ticket keeps the topic and the ref it was made with: beside an id neither is read)
  if (id === 0 && !TOPICS.includes(b.topic)) return null;
  const words = cleanWords(b.words, WORDS_MIN, WORDS_MAX);
  if (words === null) return null;
  return {
    id,
    topic: id === 0 ? b.topic : '',
    ref: id === 0 && typeof b.ref === 'string' && REF_RE.test(b.ref) ? b.ref : '',
    words,
    ver: isInt(b.ver, 1, VERSION_MAX) ? b.ver : 0,
    device: deviceOf(b.device),
  };
}

// ------------------------------------------------------------ POST /v1/support/send

// The statements share one list of parameters (util.js statement):
//   ?1 the player, ?2 this call's op, ?3 now, ?4 the first moment of the IST day, ?5 the IST day,
//   ?6 the address's row in ip_days, ?7 the words, ?8 the version code, ?9 the phone,
//   ?10 the ticket's id (0: a new one), ?11 the topic, ?12 the ref asked for, ?13 1: that is a cup of his (hisCup)
// his messages of the day (a ticket he wrote in today changed today)
const TODAY = `(SELECT COUNT(*) FROM support_tickets t JOIN support_msgs m ON m.ticket = t.id
  WHERE t.pid = ?1 AND t.upd >= ?4 AND m.who = 'me' AND m.at >= ?4)`;
// (+state here and in SAME: found through the index of his own tickets, never the one of every
// ticket that waits)
const WAITING = "(SELECT COUNT(*) FROM support_tickets WHERE pid = ?1 AND +state = 'open')";
// the ref, only when it is his own: an order, a withdrawal, a room he hosted or joined, a cup he signed up to
const HIS_REF = `CASE WHEN ?13 = 1 OR EXISTS (SELECT 1 FROM pay_orders WHERE oid = ?12 AND pid = ?1)
  OR EXISTS (SELECT 1 FROM withdrawals WHERE wid = ?12 AND pid = ?1)
  OR EXISTS (SELECT 1 FROM entries WHERE tid = ?12 AND pid = ?1) THEN ?12 ELSE '' END`;
// The same message a second time (its answer was lost and the game sends it again, or two calls at the
// same moment): the newest words of a ticket of his that still waits, in that ticket, or for a new
// one with that topic and ref. Nothing new is written; the answer is the first one's.
const SAME = `t.pid = ?1 AND +t.state = 'open' AND CASE WHEN ?10 > 0 THEN t.id = ?10 ELSE t.topic = ?11 AND t.ref = ${HIS_REF} END
  AND (SELECT words FROM support_msgs WHERE ticket = t.id ORDER BY n DESC LIMIT 1) = ?7`;
// Room in the day of his address and of the whole server.
const ROOM = `(COALESCE((SELECT n FROM ip_days WHERE h = ?6), 0) < ${DAY_ADDRESS}
  AND COALESCE((SELECT n FROM support_days WHERE day = ?5), 0) < CASE WHEN EXISTS (SELECT 1 FROM accounts
    WHERE id = ?1 AND (bought_paise > 0 OR created <= ?3 - ${NEW_ACCOUNT})) THEN ${DAY_SERVER} ELSE ${DAY_SERVER_NEW} END)`;
const FITS = `${TODAY} < ${DAY_PLAYER} AND ${ROOM} AND NOT EXISTS (SELECT 1 FROM support_tickets t WHERE ${SAME})`;

// The gates. (An account deleted since it signed this call makes no ticket.)
const NEW_SQL = `INSERT INTO support_tickets (pid, topic, ref, at, upd, since, ver, device, op)
  SELECT ?1, ?11, ${HIS_REF}, ?3, ?3, ?3, ?8, ?9, ?2
  WHERE EXISTS (SELECT 1 FROM accounts WHERE id = ?1) AND ${WAITING} < ${OPEN_MAX} AND ${FITS}
  RETURNING id`;
const MORE_SQL = `UPDATE support_tickets SET since = CASE WHEN state = 'open' THEN since ELSE ?3 END, state = 'open', upd = ?3,
    ver = CASE WHEN ?8 > 0 THEN ?8 ELSE ver END, device = CASE WHEN ?9 <> '' THEN ?9 ELSE device END, op = ?2
  WHERE id = ?10 AND pid = ?1 AND state <> 'closed' AND ${FITS}
  RETURNING id`;
// What goes with it, only once the gate wrote this call's op.
const MINE = 'pid = ?1 AND op = ?2';
const WORDS_SQL = `INSERT INTO support_msgs (ticket, who, at, words) SELECT id, 'me', ?3, ?7 FROM support_tickets WHERE ${MINE}`;
const TAKEN = `WHERE EXISTS (SELECT 1 FROM support_tickets WHERE ${MINE})`;
const DAY_SQL = `INSERT INTO support_days (day, n) SELECT ?5, 1 ${TAKEN} ON CONFLICT (day) DO UPDATE SET n = n + 1`;
// (whose count it is stands before the token: src/iphash.js)
const ADDRESS_SQL = `INSERT INTO ip_days (h, day, n, op) SELECT ?6, ?5, 1, 'support ' || ?2 ${TAKEN}
  ON CONFLICT (h) DO UPDATE SET n = n + 1, op = excluded.op`;
const TODAY_SQL = `SELECT ${TODAY} AS today`;
// Why the gate wrote nothing.
const WHY_SQL = `SELECT (SELECT t.id FROM support_tickets t WHERE ${SAME} LIMIT 1) AS again,
  EXISTS (SELECT 1 FROM support_tickets WHERE id = ?10 AND pid = ?1 AND state <> 'closed') AS his,
  ${TODAY} AS today, ${WAITING} AS waiting, ${ROOM} AS room, EXISTS (SELECT 1 FROM accounts WHERE id = ?1) AS known`;

const leftOf = (today) => Math.max(0, DAY_PLAYER - today);
const dayStart = (now) => istDay(now) * DAY - IST_OFFSET;

// POST /v1/support/send {id?, topic, ref?, words, ver, device} -> {id, left_today}
//   without id: a new ticket; with the id of one of his that is not closed: one more message in it
//     (it waits for the team again)
//   topic   TOPICS; words: WORDS_MIN to WORDS_MAX characters as cleanWords leaves them
//   ref     an order, a withdrawal, a room or a cup of his (one that is not his is left out, without a word)
//   ver     the game's version code; device: the phone, one line
//   400 "bad"; 429 "support_day" (DAY_PLAYER today); 409 "support_open" (OPEN_MAX of his wait
//   already); 409 "support_closed" (that ticket is closed, gone, or not his); 503 "support_full" (the
//   day's messages of the whole server, or of his address, are in)
// (asked by itself: a message goes through also on a server that has no table of the cups yet)
async function hisCup(db, pid, ref) {
  if (!TID_RE.test(ref)) return 0;
  try {
    return (await db.prepare('SELECT 1 AS n FROM cup_players WHERE cid = ?1 AND pid = ?2').bind(ref, pid).first()) ? 1 : 0;
  } catch (e) {
    if (/no such table/i.test(String(e?.message ?? e))) return 0;
    throw e;
  }
}

export async function supportSend(cx) {
  await needOn(cx);
  const m = messageOf(parseJson(cx.raw));
  if (!m) throw bad();
  const acct = await authenticate(cx);
  const { env, now } = cx;
  const db = env.DB;
  const day = istDay(now);
  // the address in a row of its own (no address begins with "support ", so it shares no count with
  // the restore look-ups of that address)
  const h = await ipDayHash(env, 'restore', `support ${netOf(cx.req.headers.get('cf-connecting-ip') || 'none')}`, now);
  const P = [acct.id, randomHex(16), now, dayStart(now), day, h, m.words, m.ver, m.device, m.id, m.topic, m.ref, await hisCup(db, acct.id, m.ref)];
  const s = (sql) => statement(db, sql, P);
  const list = () => [s(m.id ? MORE_SQL : NEW_SQL), s(WORDS_SQL), s(DAY_SQL), s(ADDRESS_SQL), s(TODAY_SQL)];
  // (once more only when the reason was gone by the time it was read: the team answered one of his
  // waiting tickets in between)
  for (let i = 0; i < 2; i++) {
    const r = await db.batch(list());
    const id = r[0].results[0]?.id;
    if (id) return ok({ id, left_today: leftOf(r.at(-1).results[0].today) }, now);
    const why = await s(WHY_SQL).first();
    if (!why.known) throw new HttpError(401, 'hello');
    if (why.again) return ok({ id: why.again, left_today: leftOf(why.today) }, now);
    if (m.id && !why.his) throw new HttpError(409, 'support_closed');
    if (why.today >= DAY_PLAYER) throw new HttpError(429, 'support_day');
    if (!m.id && why.waiting >= OPEN_MAX) throw new HttpError(409, 'support_open');
    if (!why.room) break;
  }
  throw new HttpError(503, 'support_full');
}

// ------------------------------------------------------------ GET /v1/support

// A recovery code moves a player from one account to another (accounts.js recover): his tickets go
// along in that same batch (from, op: the old account, closed with that op; to: the new one).
export const moveTickets = (db, from, op, to) =>
  db.prepare('UPDATE support_tickets SET pid = ?3 WHERE pid = ?1 AND EXISTS (SELECT 1 FROM accounts WHERE id = ?1 AND op = ?2)').bind(from, op, to);

// Those of a move made while `support` was off come at his first look: the recover_in row in his
// ledger names the account he came from, followed while that one says itself that it moved to his, and
// so on back from it. An id that began again (the panel deleted its account, the phone came back) is
// another player's: neither its rows from before nor where it moves to since are followed. (CROSS JOIN:
// in this order, so only his own rows of the ledger are read.) His own id is the first. (restore.js
// DELETE MY DATA too.)
export const WAS = (pid) => `(WITH RECURSIVE was (id) AS (SELECT ${pid} UNION SELECT o.id FROM was CROSS JOIN accounts a ON a.id = was.id
      CROSS JOIN ledger l ON l.pid = a.id AND l.kind = 'recover_in' AND l.at >= a.created
      CROSS JOIN accounts o ON o.id = l.ref AND o.moved_to = a.id LIMIT 20)
    SELECT id FROM was)`;
const MOVED_SQL = `UPDATE support_tickets SET pid = ?1 WHERE pid <> ?1 AND pid IN ${WAS('?1')}`;
const TICKETS = `SELECT id, topic, ref, state, at, upd, unread FROM support_tickets WHERE pid = ?1 ORDER BY upd DESC, id DESC LIMIT ${TICKETS_SHOWN}`;
const TALK_SQL = `SELECT m.ticket, m.who, m.at, m.words FROM (${TICKETS}) t JOIN support_msgs m ON m.ticket = t.id
  AND m.n > COALESCE((SELECT n FROM support_msgs WHERE ticket = t.id ORDER BY n DESC LIMIT 1 OFFSET ${MSGS_SHOWN}), 0)
  ORDER BY m.n`;

// GET /v1/support -> {open_max, left_today, keep_days, tickets: [{id, topic, ref ('' none), state, at,
// upd, unread, msgs: [{who: "me" | "team", at, words}]}]}: his newest TICKETS_SHOWN tickets by their
// newest change; in each the newest MSGS_SHOWN messages, the oldest of them first.
export async function supportList(cx) {
  await needOn(cx);
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const [, mine, talk, day] = await db.batch([
    db.prepare(MOVED_SQL).bind(acct.id),
    db.prepare(TICKETS).bind(acct.id),
    db.prepare(TALK_SQL).bind(acct.id),
    statement(db, TODAY_SQL, [acct.id, '', cx.now, dayStart(cx.now)]),
  ]);
  const msgs = new Map(mine.results.map((t) => [t.id, []]));
  for (const { ticket, who, at, words } of talk.results) msgs.get(ticket).push({ who, at, words });
  return ok(
    {
      open_max: OPEN_MAX,
      left_today: leftOf(day.results[0].today),
      keep_days: KEEP_D,
      tickets: mine.results.map((t) => ({ id: t.id, topic: t.topic, ref: t.ref, state: t.state, at: t.at, upd: t.upd, unread: t.unread > 0, msgs: msgs.get(t.id) })),
    },
    cx.now,
  );
}

// ------------------------------------------------------------ the answers not read yet

export const UNREAD_SQL = `SELECT MIN(${UNREAD_MAX}, COALESCE(SUM(unread), 0)) AS unread
  FROM (SELECT unread FROM support_tickets WHERE pid = ?1 AND unread > 0 LIMIT ${UNREAD_MAX})`;
export const unreadStatement = (db, pid) => db.prepare(UNREAD_SQL).bind(pid);
export const unreadOf = (row) => ({ unread: row?.unread ?? 0 });

// POST /v1/support/read {id, at?} -> {unread}: the answers of that ticket are read, all of them, or
// those up to the time `at` (the newest one his game shows: one that came since stays unread).
// unread: what is left in all his tickets. An id that is not his changes nothing.
export async function supportRead(cx) {
  await needOn(cx);
  const b = parseJson(cx.raw);
  const at = b.at ?? Number.MAX_SAFE_INTEGER;
  if (!isInt(b.id, 1, Number.MAX_SAFE_INTEGER) || !isInt(at, 0, Number.MAX_SAFE_INTEGER)) throw bad();
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const r = await db.batch([
    db
      .prepare(`UPDATE support_tickets SET unread = MIN(unread, (SELECT COUNT(*) FROM support_msgs WHERE ticket = ?2 AND who = 'team' AND at > ?3))
        WHERE id = ?2 AND pid = ?1 AND unread > 0`)
      .bind(acct.id, b.id, at),
    unreadStatement(db, acct.id),
  ]);
  return ok(unreadOf(r[1].results[0]), cx.now);
}

// ------------------------------------------------------------ an account the panel deletes

/**
 * The statements that take a player's tickets along, for the batch that deletes his account
 * (admin/src/users.js remove), before its row goes. pid, home, gate: SQL (the account; the one its
 * player uses now, itself unless a recovery code moved him; what must hold). On to `home` when that
 * is another account, else gone, with all their words.
 */
export function dropTickets(pid, home, gate) {
  const his = `(SELECT id FROM support_tickets WHERE pid IN ${WAS(pid)})`;
  return [
    `UPDATE support_tickets SET pid = ${home} WHERE id IN ${his} AND ${home} <> ${pid} AND ${gate}`,
    `DELETE FROM support_msgs WHERE ticket IN ${his} AND ${gate}`,
    `DELETE FROM support_tickets WHERE id IN ${his} AND ${gate}`,
  ];
}

// ------------------------------------------------------------ the upkeep (once an hour)

/**
 * From the cron once an hour (src/index.js), whatever the setting says: closes the tickets answered
 * AUTO_CLOSE_D days ago without a word from the player since, deletes the ones closed KEEP_D days ago
 * with their messages, and old day counters; once a day (04:00 IST) also the tickets of a player who
 * has no account any more (the panel's DELETE takes them along: this is for an account that went in
 * any other way). Each statement reads through an index and changes SWEEP_ROWS tickets at most; the rest goes at
 * the next run. Without migration 0022 it does nothing. -> {closed, deleted, orphans}: tickets.
 */
export async function sweepSupport(env, now) {
  const db = env.DB;
  const old = `SELECT id FROM support_tickets WHERE state = 'closed' AND since < ?1 ORDER BY since LIMIT ${SWEEP_ROWS}`;
  const gone = `SELECT id FROM support_tickets t WHERE NOT EXISTS (SELECT 1 FROM accounts a WHERE a.id = t.pid) ORDER BY id LIMIT ${SWEEP_ROWS}`;
  const drop = (ids, ...params) => [
    db.prepare(`DELETE FROM support_msgs WHERE ticket IN (${ids})`).bind(...params),
    db.prepare(`DELETE FROM support_tickets WHERE id IN (${ids})`).bind(...params),
  ];
  const list = [
    db
      .prepare(`UPDATE support_tickets SET state = 'closed', upd = ?1, since = ?1 WHERE id IN (SELECT id FROM support_tickets
        WHERE state = 'answered' AND since < ?2 ORDER BY since LIMIT ${SWEEP_ROWS})`)
      .bind(now, now - AUTO_CLOSE_D * DAY),
    db.prepare('DELETE FROM support_days WHERE day < ?1').bind(istDay(now) - DAYS_KEPT),
    ...drop(old, now - KEEP_D * DAY),
    ...(istHour(now) === CLEAN_HOUR_IST ? drop(gone) : []),
  ];
  try {
    const n = (await db.batch(list)).map((r) => r.meta.changes ?? 0);
    return { closed: n[0], deleted: n[3], orphans: n[5] ?? 0 };
  } catch (e) {
    if (/no such table/i.test(String(e?.message ?? e))) return { closed: 0, deleted: 0, orphans: 0 };
    throw e;
  }
}
