// PAID CUSTOM challenges: the list, create, the challenge page, join, leave, kick, cancel, invite,
// start, beat and result.
//
// Every coin change is one D1 batch (one transaction) that starts with a conditional statement
// (the gate: it changes a row only if everything still allows it - enough coins, not busy, still
// open, not full... - and stamps a fresh random token on it); every other statement of the batch
// runs only where that token is stamped, so the balance change, its ledger row and the entry
// change happen together or not at all. The schema adds a second net (balances never negative,
// one entry per player and challenge, one live entry per player).
import { DAY, INVITE_GAP, INVITE_TTL, LOBBY_INVITES, MATCH_MAX, MINUTE, OPEN_LIST, OPEN_MAX, SIZES } from './config.js';
import { authenticate, present } from './auth.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { cfgOf } from './settings.js';
import { integrityOf, matchesShut, refereeThere, refuseBanned, refuseIntegrity, votesInRoom } from './match.js';
import { loadSnap, refereed, refereedSql, refund, refundTail, settleActive, settleSnap, snapStatements, toSnap } from './settle.js';
import { noteRows } from './notify.js';
import { KICKED } from './pay.js';
import { ID_RE, cleanText, istTime, randomHex } from './util.js';

const PAID = new Set(['paid', 'in', 'won', 'lost']);

// CARD (SERVER.txt): one challenge as a list row. paid = players who paid (and were not refunded).
export const CARD_COLS = `c.tid, c.host, c.host_name, c.name, c.code, c.fee, c.size, c.total, c.pw, c.rules, c.created, c.invited, c.app,
  (SELECT COUNT(*) FROM entries p WHERE p.tid = c.tid AND p.st IN ('paid', 'in', 'won', 'lost')) AS paid`;

export function card(c, paid = c.paid) {
  return {
    tid: c.tid,
    host: c.host,
    host_name: c.host_name,
    name: c.name,
    code: c.code,
    fee: c.fee,
    size: c.size,
    paid,
    total: c.total,
    pw: !!c.pw,
    rules: c.rules,
    created: c.created,
    invited: c.invited,
    app: c.app,
  };
}

// The open public challenges the caller's lobby shows as invites: invited within INVITE_TTL and
// after `since`, not the caller's, not one the caller has an entry in, not full.
export const invitesStatement = (db, me, since, now) =>
  db
    .prepare(`SELECT ${CARD_COLS} FROM challenges c
      WHERE c.state = 'open' AND c.public = 1 AND c.invited > ?1 AND c.deadline > ?2 AND c.host != ?3
        AND NOT EXISTS (SELECT 1 FROM entries x WHERE x.tid = c.tid AND x.pid = ?3)
        AND (SELECT COUNT(*) FROM entries y WHERE y.tid = c.tid AND y.st = 'paid') < c.total
      ORDER BY c.invited DESC, c.tid LIMIT ?4`)
    .bind(Math.max(since, now - INVITE_TTL), now, me, LOBBY_INVITES);

const CODE_RE = /^[0-9]{6}$/;

// GET /v1/t/open[?code=NNNNNN]: open public challenges, newest first; with code: the open
// challenges of that room ID, public or not (a player who types a room's code may join it).
export async function openList(cx) {
  const code = cx.url.searchParams.get('code');
  if (code !== null && !CODE_RE.test(code)) throw bad();
  await authenticate(cx);
  const db = cx.env.DB;
  const r = await (code === null
    ? db
        .prepare(`SELECT ${CARD_COLS} FROM challenges c WHERE c.state = 'open' AND c.public = 1 AND c.deadline > ?1
          ORDER BY c.created DESC, c.tid LIMIT ?2`)
        .bind(cx.now, OPEN_LIST)
    : db
        .prepare(`SELECT ${CARD_COLS} FROM challenges c WHERE c.code = ?3 AND c.state = 'open' AND c.deadline > ?1
          ORDER BY c.created DESC, c.tid LIMIT ?2`)
        .bind(cx.now, OPEN_LIST, code)
  ).all();
  return ok({ list: r.results.map((c) => card(c)) }, cx.now);
}

const flag = (v, dflt) => (v === undefined ? dflt : typeof v === 'boolean' ? v : null);

// The app a create or join comes from (PAID ROOMS ACROSS APPS): "unity" from the Unity game; none
// (the Godot game, every version) or "godot": 'godot'; anything else: null (400).
const APPS = new Set(['godot', 'unity']);
export const appOf = (v) => (v === undefined || v === null ? 'godot' : APPS.has(v) ? v : null);

// THE INTEGRITY REPORT (src/match.js integrityOf, refuseIntegrity; design MATCH_SERVER.txt TICKETS):
// a create or join may carry "integrity" as a match ticket does. While match_integrity_refuse is
// on, one whose game says sig=mismatch is 403 "integrity" before any coin moves (before the account's
// own challenge is settled, before the gate): such a game never pays into a paid room, and the seat
// of a paid room is never refused for it (its player paid). Only the sig is read; the report is never
// stored or logged.

// A BANNED PLAYER (src/match.js refuseBanned: the bans a match ticket refuses) neither makes nor joins a
// paid room: 403 "banned" {until, level, reason} at the same place, before any coin moves. A ban that
// comes after he paid takes nothing from him: the room goes on with him, and its seat is his.

// ONLINE MATCHES CLOSED (src/match.js matchesShut): while the owner's switch match_open is off, a room
// of the Unity game, whose match needs the match server, is neither made nor joined nor invited to nor
// started: 403 "off" {what: "match", msg}, before any coin moves. Who paid can leave, the host can
// cancel, and one that was started is played to its end. The Godot game's rooms go on (phone to phone).

// ROOMS A DAY (the runtime setting paid_rooms_day_max, 0: no limit): how many rooms an account makes in
// 24 hours, and pays into, twice as many, counted inside each gate, so two calls at once never pass it
// together: 429 "slow" {what: "paid_rooms"}, nothing written. Nothing else is ever refused for it: a
// leave, a cancel and a START always go. (Every room and every fee is a row that is kept for good.)
const overDay = () => new HttpError(429, 'slow', { what: 'paid_rooms' });
const madeSql = (host, since) => `(SELECT COUNT(*) FROM challenges d WHERE d.host = ${host} AND d.created > ${since})`;
const feesSql = (pid, since) => `(SELECT COUNT(*) FROM ledger l WHERE l.pid = ${pid} AND l.kind = 'fee' AND l.at > ${since})`;

// AFTER RESTORE COINS (the runtime setting paid_restore_wait_h, 0: no wait): an account that RESTORE COINS
// moved another one into makes and joins no paid room for so many hours, checked inside each gate: 403
// "moved_wait" {until, msg}, nothing written. Every restore counts, whatever it brought, as for a
// withdrawal (src/withdraw.js): what the old account still gets comes to the same wallets later. Free
// matches, a leave, a cancel and a START always go.
const HOUR = 60 * MINUTE;
const movedSql = (pid, a) => `(SELECT COALESCE(MAX(l.at), 0) FROM ledger l WHERE l.pid = ${pid} AND l.kind = 'recover_in' AND l.at >= ${a}.created)`;
const movedWait = (until) =>
  new HttpError(403, 'moved_wait', { until, msg: `RESTORE COINS was used on this phone: paid rooms open on ${istTime(until)}. Free matches are open.` });

// POST /v1/t/create {code, name, size, fee, rules, public, pw, app?, integrity?} -> {tid, coins,
// win_coins}. The host needs the fee in coins but pays nothing now: the fee is taken at the start (a
// cancel before that costs nothing). fee: one of the runtime setting `fees`; size: one of `paid_sizes`
// (one of SIZES that is not offered now: 403 "off" {what: "paid_size"}). app: "unity" from the Unity
// game (none: the Godot game), kept on the challenge. 403 "off" {what: "match"} (ONLINE MATCHES
// CLOSED), 403 "integrity" (THE INTEGRITY REPORT), 403 "banned" (A BANNED PLAYER), 409 "busy" (an
// active challenge already), 403 "moved_wait" (AFTER RESTORE COINS), 402 "coins", 429 "slow" (ROOMS A
// DAY).
export async function create(cx) {
  const b = parseJson(cx.raw);
  const cfg = await cfgOf(cx);
  const code = typeof b.code === 'string' && CODE_RE.test(b.code) ? b.code : null;
  const name = cleanText(b.name, 1, 24);
  const size = SIZES.includes(b.size) ? b.size : null;
  const fee = cfg.fees.includes(b.fee) ? b.fee : null;
  const rules = b.rules === undefined ? '' : cleanText(b.rules, 0, 300);
  const pub = flag(b.public, true);
  const pw = flag(b.pw, false);
  const app = appOf(b.app);
  if (code === null || name === null || size === null || fee === null || rules === null || pub === null || pw === null || app === null) throw bad();
  const me = await authenticate(cx);
  if (!cfg.paid_sizes.includes(size)) throw new HttpError(403, 'off', { what: 'paid_size' });
  const shut = refereed({ app }) ? matchesShut(cfg) : null;
  if (shut) throw shut;
  refuseIntegrity(cfg, integrityOf(b.integrity));
  await refuseBanned(cx.env, me.id, cx.now);
  const acct = await settleActive(cx.env, me, cx.now);
  if (acct.active) throw new HttpError(409, 'busy');
  if (acct.coins < fee) throw new HttpError(402, 'coins');
  const db = cx.env.DB;
  const tid = randomHex(8);
  const op = randomHex(16);
  const now = cx.now;
  const most = cfg.paid_rooms_day_max;
  const wait = cfg.paid_restore_wait_h * HOUR;
  const r = await db.batch([
    db
      .prepare(`INSERT INTO challenges (tid, op, host, host_name, name, code, fee, size, total, public, pw, rules, created, deadline, app)
        SELECT ?1, ?2, a.id, a.name, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14 FROM accounts a
        WHERE a.id = ?3 AND a.closed = 0 AND a.coins >= ?6
          AND NOT EXISTS (SELECT 1 FROM entries e WHERE e.pid = ?3 AND e.st IN ('paid', 'in'))
          AND (?15 = 0 OR ${madeSql('?3', '?16')} < ?15)
          AND (?17 = 0 OR ${movedSql('?3', 'a')} <= ?12 - ?17)`)
      .bind(tid, op, acct.id, name, code, fee, size, 2 * size, pub ? 1 : 0, pw ? 1 : 0, rules, now, now + OPEN_MAX, app, most, now - DAY, wait),
    db
      .prepare(`INSERT INTO entries (tid, pid, name, amt, st, joined, op, held)
        SELECT tid, host, host_name, fee, 'paid', created, op, 0 FROM challenges WHERE tid = ?1 AND op = ?2`)
      .bind(tid, op),
    db
      .prepare(`SELECT coins, win_coins, (SELECT tid FROM entries WHERE pid = ?1 AND st IN ('paid', 'in')) AS active,
          ${madeSql('?1', '?2')} AS made, ${movedSql('?1', 'accounts')} AS moved_at FROM accounts WHERE id = ?1`)
      .bind(acct.id, now - DAY),
  ]);
  const after = present(r[2].results[0]);
  if (r[0].meta.changes !== 1) {
    if (after.active) throw new HttpError(409, 'busy');
    if (wait > 0 && after.moved_at > now - wait) throw movedWait(after.moved_at + wait);
    if (after.coins < fee) throw new HttpError(402, 'coins');
    if (most > 0 && after.made >= most) throw overDay();
    throw new HttpError(409, 'state');
  }
  return ok({ tid, coins: after.coins, win_coins: after.win_coins }, now);
}

function view(snap, me) {
  const c = snap.c;
  const mine = snap.entries.find((e) => e.pid === me);
  return {
    t: {
      ...card(c, snap.entries.filter((e) => PAID.has(e.st)).length),
      state: c.state,
      started: c.started,
      ended: c.ended,
      pot: c.pot,
      outcome: c.outcome ? JSON.parse(c.outcome) : null,
      deadline: c.deadline,
    },
    players: snap.entries.map((e) => ({ id: e.pid, name: e.name, team: e.team, st: e.st, prize: e.prize })),
    me: mine ? { st: mine.st, team: mine.team, prize: mine.prize } : null,
  };
}

// GET /v1/t/<tid>: the challenge page (a read settles it when the rule decides).
export async function getOne(cx, tid) {
  const acct = await authenticate(cx);
  let snap = await loadSnap(cx.env, tid);
  if (!snap) throw new HttpError(404, 'none');
  if (snap.c.state === 'open' || snap.c.state === 'started') {
    const s = await settleSnap(cx.env, snap, cx.now);
    if (s.done || s.raced) snap = await loadSnap(cx.env, tid);
  }
  return ok(view(snap, acct.id), cx.now);
}

// POST /v1/t/<tid>/join {app?, integrity?} -> {coins, win_coins}: pays the fee (DEPOSIT coins first,
// WINNING coins for the rest: entries.win_amt). 409 "state" (not open), "full", "busy"; 402 "coins";
// 403 "integrity" (THE INTEGRITY REPORT) and "banned" (A BANNED PLAYER), before anything else of the
// challenge is read; 403 "off" {what: "match"} (ONLINE MATCHES CLOSED); 403 "kicked" (kick); 403
// "moved_wait" (AFTER RESTORE COINS); 429 "slow" (ROOMS A DAY).
// THE SAME APP (the two games' matches never meet): a join from the Unity game (app: "unity") goes only
// into a challenge of the Unity game, whatever the settings say; one from the Godot game (no app) only
// into one of the Godot game while the runtime setting paid_same_app is on. Any other is 409
// "other_app" and pays nothing. Joining a challenge one is in already answers ok (a repeated call
// changes nothing, and is never refused for its integrity report or a ban: he paid).
export async function join(cx, tid) {
  const b = parseJson(cx.raw);
  const app = appOf(b.app);
  if (app === null) throw bad();
  const me = await authenticate(cx);
  const cfg = await cfgOf(cx);
  if (me.active !== tid) {
    refuseIntegrity(cfg, integrityOf(b.integrity));
    await refuseBanned(cx.env, me.id, cx.now);
  }
  const acct = await settleActive(cx.env, me, cx.now);
  if (acct.active === tid) return ok({ coins: acct.coins, win_coins: acct.win_coins }, cx.now);
  const sameApp = app === 'unity' || cfg.paid_same_app === true;
  const shut = matchesShut(cfg);
  const most = 2 * cfg.paid_rooms_day_max;
  const wait = cfg.paid_restore_wait_h * HOUR;
  const db = cx.env.DB;
  const op = randomHex(16);
  const now = cx.now;
  const mine = 'EXISTS (SELECT 1 FROM entries WHERE tid = ?1 AND pid = ?2 AND op = ?3)';
  const r = await db.batch([
    // the gate: a new entry, or the entry of one who left, paid again
    db
      .prepare(`INSERT INTO entries (tid, pid, name, amt, st, joined, op, win_amt)
        SELECT c.tid, a.id, a.name, c.fee, 'paid', ?4, ?3, MAX(0, c.fee - (a.coins - a.win_coins)) FROM challenges c, accounts a
        WHERE c.tid = ?1 AND a.id = ?2 AND c.state = 'open' AND c.deadline > ?4 AND a.closed = 0 AND a.coins >= c.fee
          AND (?5 = 0 OR c.app = ?6)
          AND (?9 = 0 OR NOT ${refereedSql('c')})
          AND (SELECT COUNT(*) FROM entries x WHERE x.tid = ?1 AND x.st = 'paid') < c.total
          AND NOT EXISTS (SELECT 1 FROM entries y WHERE y.pid = ?2 AND y.st IN ('paid', 'in'))
          AND (?7 = 0 OR ${feesSql('?2', '?8')} < ?7)
          AND (?10 = 0 OR ${movedSql('?2', 'a')} <= ?4 - ?10)
        ON CONFLICT (tid, pid) DO UPDATE SET st = 'paid', amt = excluded.amt, name = excluded.name,
          joined = excluded.joined, op = excluded.op, held = 1, win_amt = excluded.win_amt, team = -1, beat = 0, vote = NULL, voted = 0, cheat = 0, prize = 0
        WHERE entries.st = 'left'`)
      .bind(tid, acct.id, op, now, sameApp ? 1 : 0, app, most, now - DAY, shut ? 1 : 0, wait),
    db
      .prepare(`UPDATE accounts SET coins = coins - (SELECT amt FROM entries WHERE tid = ?1 AND pid = ?2),
          win_coins = win_coins - (SELECT win_amt FROM entries WHERE tid = ?1 AND pid = ?2) WHERE id = ?2 AND ${mine}`)
      .bind(tid, acct.id, op),
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal)
        SELECT e.pid, -e.amt, -e.win_amt, 'fee', e.tid, ?4, a.coins FROM entries e JOIN accounts a ON a.id = e.pid
        WHERE e.tid = ?1 AND e.pid = ?2 AND e.op = ?3`)
      .bind(tid, acct.id, op, now),
    db
      .prepare(`SELECT a.coins, a.win_coins, (SELECT tid FROM entries WHERE pid = ?2 AND st IN ('paid', 'in')) AS active,
          c.state, c.deadline, c.total, c.fee, c.app, (SELECT COUNT(*) FROM entries WHERE tid = ?1 AND st = 'paid') AS paid,
          (SELECT st FROM entries WHERE tid = ?1 AND pid = ?2) AS st, ${feesSql('?2', '?3')} AS fees, ${movedSql('?2', 'a')} AS moved_at
        FROM accounts a LEFT JOIN challenges c ON c.tid = ?1 WHERE a.id = ?2`)
      .bind(tid, acct.id, now - DAY),
  ]);
  const s = present(r[3].results[0]);
  if (r[0].meta.changes === 1 || s.active === tid) return ok({ coins: s.coins, win_coins: s.win_coins }, now);
  if (s.state === null) throw new HttpError(404, 'none');
  // ("error" besides "err": the field the Unity game's paid rooms were told to read)
  if (sameApp && s.app !== app) throw new HttpError(409, 'other_app', { error: 'other_app' });
  if (shut && refereed(s)) throw shut;
  if (s.active) throw new HttpError(409, 'busy');
  if (s.state !== 'open' || s.deadline <= now) throw new HttpError(409, 'state');
  if (s.st === 'refunded') throw new HttpError(403, 'kicked');
  if (s.paid >= s.total) throw new HttpError(409, 'full');
  if (wait > 0 && s.moved_at > now - wait) throw movedWait(s.moved_at + wait);
  if (s.coins < s.fee) throw new HttpError(402, 'coins');
  if (most > 0 && s.fees >= most) throw overDay();
  throw new HttpError(409, 'state');
}

// The host's leave or cancel: everybody's fee back (open only). Repeating it answers ok.
async function cancelOwn(cx, tid, host, state) {
  if (state === 'open') {
    const r = await refund(cx.env, tid, cx.now, 'cancel', { from: 'open', host, viewer: host });
    if (r.done) return ok({ coins: r.coins, win_coins: r.win_coins }, cx.now);
  }
  const s = await cx.env.DB.prepare('SELECT a.coins, a.win_coins, c.state FROM accounts a, challenges c WHERE a.id = ?1 AND c.tid = ?2')
    .bind(host, tid)
    .first();
  if (s && s.state === 'refunded') return ok({ coins: s.coins, win_coins: s.win_coins }, cx.now);
  throw new HttpError(409, 'state');
}

const coinsOf = (db, id) => db.prepare('SELECT coins, win_coins FROM accounts WHERE id = ?1').bind(id);

const hostAndState = (cx, tid) => cx.env.DB.prepare('SELECT host, state FROM challenges WHERE tid = ?1').bind(tid).first();

// POST /v1/t/<tid>/leave -> {coins, win_coins}: open only, the fee comes back (each part to the
// wallet it came from); the host's leave is a cancel.
export async function leave(cx, tid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const c = await hostAndState(cx, tid);
  if (!c) throw new HttpError(404, 'none');
  if (c.host === acct.id) return cancelOwn(cx, tid, acct.id, c.state);
  const db = cx.env.DB;
  const op = randomHex(16);
  const mine = 'EXISTS (SELECT 1 FROM entries WHERE tid = ?1 AND pid = ?2 AND op = ?3)';
  const r = await db.batch([
    db
      .prepare(`UPDATE entries SET st = 'left', op = ?3 WHERE tid = ?1 AND pid = ?2 AND st = 'paid'
        AND EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND state = 'open')`)
      .bind(tid, acct.id, op),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT amt FROM entries WHERE tid = ?1 AND pid = ?2),
          win_coins = win_coins + (SELECT win_amt FROM entries WHERE tid = ?1 AND pid = ?2) WHERE id = ?2 AND ${mine}`)
      .bind(tid, acct.id, op),
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal)
        SELECT e.pid, e.amt, e.win_amt, 'refund', e.tid, ?4, a.coins FROM entries e JOIN accounts a ON a.id = e.pid
        WHERE e.tid = ?1 AND e.pid = ?2 AND e.op = ?3`)
      .bind(tid, acct.id, op, cx.now),
    db.prepare('SELECT a.coins, a.win_coins, (SELECT st FROM entries WHERE tid = ?1 AND pid = ?2) AS st FROM accounts a WHERE a.id = ?2').bind(tid, acct.id),
  ]);
  const s = present(r[3].results[0]);
  // not in it, or out already (left, kicked, or refunded at start or by a timeout): nothing to give back
  if (r[0].meta.changes === 1 || s.st === null || s.st === 'left' || s.st === 'refunded') return ok({ coins: s.coins, win_coins: s.win_coins }, cx.now);
  throw new HttpError(409, 'state');
}

// POST /v1/t/<tid>/kick {id} -> {}: the host of an open challenge takes a player out of it. His fee
// comes back as at his own leave (its row says KICKED: src/pay.js refundWhy), his place is free, and he
// does not join this challenge again (403 "kicked"): his entry is 'refunded', which no join takes up,
// where a leave makes it 'left'. One who left already is kept out too (nothing is given back twice).
// Sent again: ok, nothing more happens.
// 400 "bad": the host's own id (he cancels); 403 "host"; 404 "none": no such challenge, or he was never
// in it; 409 "state": not open any more.
export async function kick(cx, tid) {
  const { id } = parseJson(cx.raw);
  if (typeof id !== 'string' || !ID_RE.test(id)) throw bad();
  const acct = await authenticate(cx);
  if (id === acct.id) throw bad();
  const c = await hostAndState(cx, tid);
  if (!c) throw new HttpError(404, 'none');
  if (c.host !== acct.id) throw new HttpError(403, 'host');
  const db = cx.env.DB;
  const op = randomHex(16);
  const now = cx.now;
  // the money statements and the note run while the entry still says 'paid'
  const PAID_ENTRY = "e.tid = ?1 AND e.pid = ?2 AND e.op = ?3 AND e.st = 'paid'";
  const r = await db.batch([
    db
      .prepare(`UPDATE entries SET op = ?3 WHERE tid = ?1 AND pid = ?2 AND st IN ('paid', 'left')
        AND EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND state = 'open')`)
      .bind(tid, id, op),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT amt FROM entries WHERE tid = ?1 AND pid = ?2),
          win_coins = win_coins + (SELECT win_amt FROM entries WHERE tid = ?1 AND pid = ?2)
        WHERE id = ?2 AND EXISTS (SELECT 1 FROM entries e WHERE ${PAID_ENTRY})`)
      .bind(tid, id, op),
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT e.pid, e.amt, e.win_amt, 'refund', e.tid, ?4, a.coins, '${KICKED}' FROM entries e JOIN accounts a ON a.id = e.pid WHERE ${PAID_ENTRY}`)
      .bind(tid, id, op, now),
    ...noteRows(db, await cfgOf(cx), {
      kind: 'room_kicked',
      from: 'entries e JOIN accounts a ON a.id = e.pid',
      where: PAID_ENTRY,
      params: [tid, id, op],
      pid: 'e.pid',
      ref: 'e.tid',
      num: 'e.amt',
      at: now,
    }),
    db.prepare("UPDATE entries SET st = 'refunded' WHERE tid = ?1 AND pid = ?2 AND op = ?3").bind(tid, id, op),
    db.prepare('SELECT c.state, (SELECT e.st FROM entries e WHERE e.tid = ?1 AND e.pid = ?2) AS st FROM challenges c WHERE c.tid = ?1').bind(tid, id),
  ]);
  const s = r.at(-1).results[0];
  if (r[0].meta.changes === 1 || (s.state === 'open' && s.st === 'refunded')) return ok({}, now);
  if (s.st === null) throw new HttpError(404, 'none');
  throw new HttpError(409, 'state');
}

// POST /v1/t/<tid>/cancel -> {coins, win_coins}: the host, open only: everybody's fee back.
export async function cancel(cx, tid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const c = await hostAndState(cx, tid);
  if (!c) throw new HttpError(404, 'none');
  if (c.host !== acct.id) throw new HttpError(403, 'host');
  return cancelOwn(cx, tid, acct.id, c.state);
}

// POST /v1/t/<tid>/invite: the host of an open public challenge invites everybody online, once a
// challenge and once every INVITE_GAP a host (429 "invited"). 403 "off" {what: "match"} (ONLINE MATCHES
// CLOSED): nobody could join now, and the invitation is not used up.
export async function invite(cx, tid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const now = cx.now;
  const shut = matchesShut(await cfgOf(cx));
  const r = await db.batch([
    db
      .prepare(`UPDATE challenges SET invited = ?3 WHERE tid = ?1 AND host = ?2 AND state = 'open' AND public = 1
        AND (?5 = 0 OR NOT ${refereedSql('challenges')})
        AND deadline > ?3 AND invited = 0 AND NOT EXISTS (SELECT 1 FROM challenges h WHERE h.host = ?2 AND h.invited > ?4)`)
      .bind(tid, acct.id, now, now - INVITE_GAP, shut ? 1 : 0),
    db.prepare('SELECT host, state, public, deadline, app FROM challenges WHERE tid = ?1').bind(tid),
  ]);
  if (r[0].meta.changes === 1) return ok({}, now);
  const c = r[1].results[0];
  if (!c) throw new HttpError(404, 'none');
  if (c.host !== acct.id) throw new HttpError(403, 'host');
  if (c.state !== 'open' || c.deadline <= now || !c.public) throw new HttpError(409, 'state');
  if (shut && refereed(c)) throw shut;
  throw new HttpError(429, 'invited');
}

// A start's roster: 2..8 distinct player ids, team 0 or 1, both teams used (size limits are
// checked against the challenge). null when malformed.
function parseRoster(v) {
  if (!Array.isArray(v) || v.length < 2 || v.length > 8) return null;
  const seen = new Set();
  const out = [];
  for (const p of v) {
    if (!p || typeof p !== 'object' || typeof p.id !== 'string' || !ID_RE.test(p.id) || seen.has(p.id)) return null;
    if (p.team !== 0 && p.team !== 1) return null;
    seen.add(p.id);
    out.push({ id: p.id, team: p.team });
  }
  return out.some((p) => p.team === 0) && out.some((p) => p.team === 1) ? out : null;
}

// True when the started room's roster is exactly these players on these teams.
function sameRoster(entries, roster) {
  const team = new Map(entries.filter((e) => e.st === 'in').map((e) => [e.pid, e.team]));
  return team.size === roster.length && roster.every((p) => team.get(p.id) === p.team);
}

// The room and the caller's wallets, read in one batch (so the wallets are those of that moment:
// a START that started the room took the host's fee in the same batch).
async function roomAndWallets(env, tid, id) {
  const [c, e, a] = await env.DB.batch([...snapStatements(env.DB, tid), coinsOf(env.DB, id)]);
  return { snap: toSnap(c, e), mine: a.results[0] };
}

// START sent again for a room it started (MONEY_AUTO R7: its answer was lost, and the host's game
// starts the match only on an ok answer): the same roster and teams get START's answer again (the
// pot, the host's wallets now: `mine`, read with `snap`) and nothing is taken again. A room that
// src/settle.js decide decides by now (nobody entered the match within NOSTART, the votes of those
// who did, or the deadline) is settled first; then, as for another roster, 409 "state".
async function startedAgain(cx, snap, roster, mine) {
  const s = await settleSnap(cx.env, snap, cx.now);
  if (s.done || s.raced || !sameRoster(snap.entries, roster)) throw new HttpError(409, 'state');
  const { coins, win_coins } = present(mine);
  return ok({ pot: snap.c.pot, coins, win_coins }, cx.now);
}

// POST /v1/t/<tid>/start {roster: [{id, team}]} -> {pot, coins, win_coins}: host only, open only. Every
// roster player must have paid (409 "unpaid" + ids); paid players left out get their fee back.
// The host, when in the roster, pays the fee now (402 "coins" when short). Sent again for a room it
// started, with the same roster: the same answer, nothing taken again (startedAgain). A room of the
// Unity game starts only while online matches are open (ONLINE MATCHES CLOSED: 403 "off" {what:
// "match"}) and its referee is there: 503 "match_off", and nothing was taken (src/match.js
// refereeThere).
export async function start(cx, tid) {
  const roster = parseRoster(parseJson(cx.raw).roster);
  if (!roster) throw bad();
  const acct = await authenticate(cx);
  const { snap, mine: wallets } = await roomAndWallets(cx.env, tid, acct.id);
  if (!snap) throw new HttpError(404, 'none');
  const c = snap.c;
  if (c.host !== acct.id) throw new HttpError(403, 'host');
  if (c.state === 'started') return startedAgain(cx, snap, roster, wallets);
  if (c.state === 'open' && cx.now >= c.deadline) await settleSnap(cx.env, snap, cx.now); // timed out: refund it
  if (c.state !== 'open' || cx.now >= c.deadline) throw new HttpError(409, 'state');
  if (roster.length > c.total || [0, 1].some((t) => roster.filter((p) => p.team === t).length > c.size)) throw bad();
  const paid = new Set(snap.entries.filter((e) => e.st === 'paid').map((e) => e.pid));
  const unpaid = roster.filter((p) => !paid.has(p.id)).map((p) => p.id);
  if (unpaid.length) throw new HttpError(409, 'unpaid', { ids: unpaid });
  const hostOwes = (e) => !!e && e.held === 0 && roster.some((p) => p.id === e.pid);
  if (hostOwes(snap.entries.find((e) => e.pid === acct.id)) && acct.coins < c.fee) throw new HttpError(402, 'coins');
  const cfg = await cfgOf(cx);
  if (refereed(c)) {
    const shut = matchesShut(cfg);
    if (shut) throw shut;
    await refereeThere(cx.env, acct.id, roster, cx.now);
  }

  const db = cx.env.DB;
  const op = randomHex(16);
  const now = cx.now;
  const n = roster.length;
  const pot = c.fee * n;
  // ?1 tid, ?2 op, ?3 now, ?4 host, ?5 deadline, ?6 pot, ?7 n, ?8.. the ids, then their teams
  const ids = roster.map((_, i) => `?${8 + i}`).join(', ');
  const teams = roster.map((_, i) => `WHEN ?${8 + i} THEN ?${8 + n + i}`).join(' ');
  const params = [tid, op, now, acct.id, now + MATCH_MAX, pot, n, ...roster.map((p) => p.id), ...roster.map((p) => p.team)];
  const gate = 'EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND op = ?2)';
  const r = await db.batch([
    db
      .prepare(`UPDATE challenges SET state = 'started', started = ?3, deadline = ?5, pot = ?6, op = ?2
        WHERE tid = ?1 AND state = 'open' AND host = ?4 AND deadline > ?3
          AND (SELECT COUNT(*) FROM entries WHERE tid = ?1 AND st = 'paid' AND pid IN (${ids})) = ?7
          AND (?4 NOT IN (${ids}) OR (SELECT held FROM entries WHERE tid = ?1 AND pid = ?4) = 1
            OR (SELECT coins FROM accounts WHERE id = ?4) >= fee)`)
      .bind(...params.slice(0, 7 + n)),
    db
      .prepare(`UPDATE entries SET st = 'in', beat = ?3, team = CASE pid ${teams} END
        WHERE tid = ?1 AND st = 'paid' AND pid IN (${ids}) AND ${gate}`)
      .bind(...params),
    // the host's own fee (not taken at create): stamped with this op so the charge runs once
    db
      .prepare(`UPDATE entries SET held = 1, op = ?2,
          win_amt = MAX(0, amt - (SELECT a.coins - a.win_coins FROM accounts a WHERE a.id = ?3))
        WHERE tid = ?1 AND pid = ?3 AND st = 'in' AND held = 0 AND ${gate}`)
      .bind(tid, op, acct.id),
    db
      .prepare(`UPDATE accounts SET coins = coins - (SELECT amt FROM entries WHERE tid = ?1 AND pid = ?3),
          win_coins = win_coins - (SELECT win_amt FROM entries WHERE tid = ?1 AND pid = ?3)
        WHERE id = ?3 AND EXISTS (SELECT 1 FROM entries WHERE tid = ?1 AND pid = ?3 AND op = ?2)`)
      .bind(tid, op, acct.id),
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal)
        SELECT e.pid, -e.amt, -e.win_amt, 'fee', e.tid, ?4, a.coins FROM entries e JOIN accounts a ON a.id = e.pid
        WHERE e.tid = ?1 AND e.pid = ?3 AND e.op = ?2`)
      .bind(tid, op, acct.id, now),
    // the paid players left out of the roster (still 'paid' now): their fee back
    ...refundTail(db, tid, op, now, "('paid')", { cfg, kind: 'room_out' }),
    // the INBOX: room_start to the roster but the host, as its entries UPDATE (before the last)
    ...noteRows(db, cfg, { kind: 'room_start', from: 'entries e', where: `e.tid = ?1 AND e.st = 'in' AND e.pid <> ?4 AND ${gate}`, params: params.slice(0, 4), pid: 'e.pid', ref: 'e.tid', at: now }),
    coinsOf(db, acct.id),
  ]);
  const mine = r[r.length - 1].results[0];
  const coins = mine?.coins ?? 0;
  if (r[0].meta.changes === 1) return ok({ pot, coins, win_coins: mine?.win_coins ?? 0 }, now);
  // something changed since the read (a player left, a cancel, a timeout): say what
  const { snap: again, mine: latest } = await roomAndWallets(cx.env, tid, acct.id);
  // the same START sent twice at once: the other one started the room
  if (again && again.c.state === 'started') return startedAgain(cx, again, roster, latest);
  if (again && again.c.state === 'open' && now < again.c.deadline) {
    const still = new Set(again.entries.filter((e) => e.st === 'paid').map((e) => e.pid));
    const ids2 = roster.filter((p) => !still.has(p.id)).map((p) => p.id);
    if (ids2.length) throw new HttpError(409, 'unpaid', { ids: ids2 });
    if (hostOwes(again.entries.find((e) => e.pid === acct.id)) && coins < again.c.fee) throw new HttpError(402, 'coins');
  }
  throw new HttpError(409, 'state');
}

// POST /v1/t/<tid>/beat -> {state}: a roster player, while started (every BEAT_EVERY). In a room of
// the Unity game only from his seat in the online referee's room on (src/match.js seat): before it
// 409 "referee", and he has not entered the match (src/settle.js refereed, decide).
export async function beat(cx, tid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const r = await db.batch([
    db
      .prepare(`UPDATE entries SET beat = ?3 WHERE tid = ?1 AND pid = ?2 AND st = 'in'
        AND EXISTS (SELECT 1 FROM challenges c WHERE c.tid = ?1 AND c.state = 'started'
          AND (NOT ${refereedSql('c')} OR EXISTS (SELECT 1 FROM match_seats WHERE tid = ?1 AND account = ?2)))`)
      .bind(tid, acct.id, cx.now),
    ...snapStatements(db, tid),
  ]);
  const snap = toSnap(r[1], r[2]);
  if (!snap) throw new HttpError(404, 'none');
  let state = snap.c.state;
  if (state === 'open' || state === 'started') {
    const s = await settleSnap(cx.env, snap, cx.now);
    if (s.done) state = s.state;
    else if (s.raced) state = (await loadSnap(cx.env, tid)).c.state;
  }
  if (r[0].meta.changes !== 1) {
    if (snap.c.state !== 'started') throw new HttpError(409, 'state');
    if (refereed(snap.c) && snap.entries.some((e) => e.pid === acct.id && e.st === 'in')) throw new HttpError(409, 'referee');
    throw new HttpError(403, 'player');
  }
  return ok({ state }, cx.now);
}

const outcomeOf = (snap) => (snap.c.outcome ? JSON.parse(snap.c.outcome) : null);

// POST /v1/t/<tid>/result {win_team, cheat?} -> {settled, outcome?, coins, win_coins}: a roster player's
// view of the end (0 | 1: the side that won; -1: a draw / no result). A player's first report
// counts; cheat = true (this phone's own Guard ended its match) drops its vote. While a roster
// player has not entered the match, reports wait (settled false) up to NOSTART after START: then a
// match nobody of one side entered is void, and in any other the votes of those who entered decide
// (src/settle.js decide, MONEY_AUTO R9). A side is paid with a vote of the other side, or once
// nobody of that is there any more (byVotes). A player who took a seat in the online referee's room
// of this challenge votes through that room, and so does every roster player of a room of the Unity
// game: 409 "referee" (src/match.js votesInRoom).
export async function result(cx, tid) {
  const b = parseJson(cx.raw);
  if (b.win_team !== 0 && b.win_team !== 1 && b.win_team !== -1) throw bad();
  if (b.cheat !== undefined && typeof b.cheat !== 'boolean') throw bad();
  const acct = await authenticate(cx);
  if (await votesInRoom(cx.env, tid, acct.id)) throw new HttpError(409, 'referee');
  const db = cx.env.DB;
  const op = randomHex(16);
  const now = cx.now;
  const r = await db.batch([
    db
      .prepare(`UPDATE entries SET vote = ?3, voted = ?4, cheat = ?5, op = ?6
        WHERE tid = ?1 AND pid = ?2 AND st = 'in' AND vote IS NULL
          AND EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND state = 'started')`)
      .bind(tid, acct.id, b.win_team, now, b.cheat === true ? 1 : 0, op),
    db
      .prepare(`UPDATE challenges SET first_report = ?3 WHERE tid = ?1 AND state = 'started' AND first_report = 0
        AND EXISTS (SELECT 1 FROM entries WHERE tid = ?1 AND pid = ?2 AND op = ?4)`)
      .bind(tid, acct.id, now, op),
    ...snapStatements(db, tid),
    coinsOf(db, acct.id),
  ]);
  let snap = toSnap(r[2], r[3]);
  if (!snap) throw new HttpError(404, 'none');
  if (snap.c.state === 'open') throw new HttpError(409, 'state');
  const me = snap.entries.find((e) => e.pid === acct.id);
  if (!me || me.team < 0) throw new HttpError(403, 'player');
  let { coins, win_coins } = present(r[4].results[0]);
  if (snap.c.state === 'started') {
    const s = await settleSnap(cx.env, snap, now, acct.id);
    if (s.done) ({ coins, win_coins } = s);
    if (s.done || s.raced) {
      const [c2, e2, a2] = await db.batch([...snapStatements(db, tid), coinsOf(db, acct.id)]);
      snap = toSnap(c2, e2);
      ({ coins, win_coins } = present(a2.results[0]));
    }
  }
  const settled = snap.c.state === 'done' || snap.c.state === 'refunded';
  return ok(settled ? { settled, outcome: outcomeOf(snap), coins, win_coins } : { settled, coins, win_coins }, now);
}
