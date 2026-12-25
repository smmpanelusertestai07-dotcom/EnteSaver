// REPORTS (the pages #/reports and #/report/<id>): the players other players reported (REPORT A
// PLAYER, README.txt REPORTS: ../../src/reports.js), each with his reports, what the server saw in
// his refereed matches and his bans; and the owner's decisions: NO VIOLATION, BAN (1, 3, 7 or 30
// days, or for good: a player_bans row, which the ticket of an online match reads, ../../src/match.js
// standingOf) and LIFT of a ban (an automatic one of match_actions, or the owner's). Every decision
// is a guarded change (db.js) with its admin_log row (actions reports_clear, reports_ban,
// bans_lift; the target is the player's id). A ban here keeps him out of the new game's online
// matches only: the Godot versions (1.14.1 and older) ask for no ticket; BLOCK on PLAYERS (users.js)
// keeps their players out. It leaves the paid room he is in as it is: FORCE REFUND (rooms.js) ends it.
import { HttpError, ok } from './http.js';
import { GATED, ID_RE, NEW_OP, PAGE, bad, change, cursorOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { parseDetail } from './users.js';
import { POOL_DAYS, matchesOf, sumOf } from '../../src/reportcheck.js';
import { REPORT_REASONS } from '../../src/reports.js';
import { acRules, flagsOf } from '../../match/src/core/anticheat.js';

export const BAN_DAYS = [1, 3, 7, 30, 0];   // a ban's length in days; 0: for good
export const DETAIL_REPORTS = 100;          // one player's reports the page shows, the newest first
export const DETAIL_MATCHES = 30;           // ... and his refereed matches (of POOL_DAYS days)
const DETAIL_BANS = 20;
const DAY_S = 86400;
const ACTIONS = ['reports_clear', 'reports_ban', 'bans_lift'];

// the reports a view lists the players of (r: the reports row)
const VIEWS = {
  needs: "r.state IN ('open', 'owner')",                              // NEEDS YOU: waiting for the owner
  auto: "r.state IN ('action', 'clear') AND r.decider = 'auto'",      // AUTOMATIC: decided by the server
  all: '1',
};

// A ban that holds now (?1 now in unix s): the longest automatic one (as the ticket reads it) and
// the owner's longest.
const AUTO_HOLDS = (acct) => `(SELECT until FROM match_actions WHERE account = ${acct} AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?1)
  ORDER BY until = 0 DESC, until DESC LIMIT 1)`;
const OWNER_HOLDS = (acct) => `(SELECT until FROM player_bans WHERE account = ${acct} AND lifted = 0 AND (until = 0 OR until > ?1)
  ORDER BY until = 0 DESC, until DESC LIMIT 1)`;

const stateOf = (a) => (a.closed ? (a.blocked ? 'blocked' : 'moved') : 'open');

function targetOf(v) {
  if (typeof v !== 'string' || !ID_RE.test(v)) throw bad('target', 'A player id: 32 characters 0-9 a-f.');
  return v;
}

// The chat lines a reporter copied (JSON text, src/reports.js): an array of strings, else none.
function linesOf(t) {
  if (!t) return [];
  try {
    const v = JSON.parse(t);
    return Array.isArray(v) ? v.filter((x) => typeof x === 'string') : [];
  } catch {
    return [];
  }
}

// GET reports?view=needs|auto|all&after= -> {list, next, needs}: one row per reported player, the
// newest report of the view first: {target, name, state (of his account; null when deleted), last,
// counts {reason: reports}, reporters, weighted (distinct reporters, of them with weight 1),
// waiting (reports waiting for the owner), verdict and check_at (the newest automatic check),
// auto_ban and owner_ban (the end, unix s, of a ban that holds now; 0 for good; null: none)}.
// needs: the players whose reports wait for the owner (the first page only).
export async function reports(cx) {
  const s = cx.url.searchParams;
  const view = s.get('view') || 'needs';
  if (!Object.hasOwn(VIEWS, view)) throw bad('view', 'No such view.');
  const after = cursorOf(s.get('after'), true);
  const db = cx.env.DB;
  // ?1 now (unix s), ?2 ?3 the cursor
  const params = [Math.floor(cx.now / 1000)];
  let more = '';
  if (after) {
    more = 'WHERE t.last < ?2 OR (t.last = ?2 AND t.target > ?3)';
    params.push(after.n, after.key);
  }
  const reads = [
    db
      .prepare(`WITH t AS (SELECT r.target, MAX(r.at) AS last FROM reports r WHERE ${VIEWS[view]} GROUP BY r.target)
        SELECT t.target, t.last, a.name, a.closed, a.blocked, c.verdict, c.at AS check_at,
          (SELECT json_group_object(reason, n) FROM (SELECT reason, COUNT(*) AS n FROM reports WHERE target = t.target GROUP BY reason)) AS counts,
          (SELECT COUNT(DISTINCT reporter) FROM reports WHERE target = t.target) AS reporters,
          (SELECT COUNT(DISTINCT reporter) FROM reports WHERE target = t.target AND weight = 1) AS weighted,
          (SELECT COUNT(*) FROM reports WHERE target = t.target AND state IN ('open', 'owner')) AS waiting,
          ${AUTO_HOLDS('t.target')} AS auto_ban, ${OWNER_HOLDS('t.target')} AS owner_ban
        FROM t LEFT JOIN accounts a ON a.id = t.target LEFT JOIN report_checks c ON c.target = t.target
        ${more} ORDER BY t.last DESC, t.target LIMIT ${PAGE + 1}`)
      .bind(...params),
  ];
  if (!after) reads.push(db.prepare("SELECT COUNT(DISTINCT target) AS n FROM reports WHERE state IN ('open', 'owner')"));
  const r = await db.batch(reads);
  const p = page(
    r[0].results.map((x) => ({
      target: x.target, name: x.name ?? '', state: x.name === null ? null : stateOf(x), last: x.last, counts: parseDetail(x.counts),
      reporters: x.reporters, weighted: x.weighted, waiting: x.waiting, verdict: x.verdict ?? null, check_at: x.check_at ?? 0,
      auto_ban: x.auto_ban, owner_ban: x.owner_ban,
    })),
    (x) => `${x.last}.${x.target}`,
  );
  return ok({ ...p, needs: after ? null : r[1].results[0].n });
}

// GET report?target= -> everything about one reported player: {target, account (null: deleted),
// reports (the DETAIL_REPORTS newest: reporter and his name, reason, words, lines (the chat lines
// he copied: the server cannot check them), ctx, ctx_id, ctx_t, seen (the referee's room where the
// server saw both; '': none), weight, at, state, why (the rule that sent it to the owner), decider,
// decided, shown), total (all his reports) and waiting (of them, those that wait for the owner),
// check (the newest automatic check: verdict, matches and its detail, the pooled sums and flags;
// null: none), shadow (a report waits only because the check runs in shadow: the page shows the
// verdict as WOULD BAN / WOULD CLEAR), matches (his DETAIL_MATCHES newest refereed matches of
// POOL_DAYS days with each one's flags as the referee counts them, anticheat.js flagsOf) and sums,
// bans {auto, owner} (newest first, holds: it holds now), paid (the tid of a paid room he is in
// now: a ban does not take him out of it, ../../src/match.js ticket), breaker (until when, unix ms, the AIM breaker
// only kicks: 0 when off), log (the decisions)}.
export async function report(cx) {
  const target = targetOf(cx.url.searchParams.get('target'));
  const db = cx.env.DB;
  const nowS = Math.floor(cx.now / 1000);
  const r = await db.batch([
    db.prepare('SELECT id, name, ver, created, seen, closed, blocked FROM accounts WHERE id = ?1').bind(target),
    db
      .prepare(`SELECT r.id, r.reporter, a.name AS reporter_name, r.reason, r.words, r.lines, r.ctx, r.ctx_id, r.ctx_t, r.seen, r.weight, r.at, r.state,
          r.why, r.decider, r.decided, r.shown
        FROM reports r LEFT JOIN accounts a ON a.id = r.reporter WHERE r.target = ?1 ORDER BY r.at DESC, r.id DESC LIMIT ?2`)
      .bind(target, DETAIL_REPORTS),
    db.prepare("SELECT COUNT(*) AS n, COALESCE(SUM(state IN ('open', 'owner')), 0) AS waiting FROM reports WHERE target = ?1").bind(target),
    db.prepare('SELECT at, verdict, matches, detail FROM report_checks WHERE target = ?1').bind(target),
    db
      .prepare(`SELECT id, at, reason, level, until, evidence, room, lifted, lifted = 0 AND (until = 0 OR until > ?2) AS holds
        FROM match_actions WHERE account = ?1 AND level > 0 ORDER BY id DESC LIMIT ?3`)
      .bind(target, nowS, DETAIL_BANS),
    db
      .prepare(`SELECT id, at, until, reason, note, admin, lifted, lifted_at, lifted_by, lifted = 0 AND (until = 0 OR until > ?2) AS holds
        FROM player_bans WHERE account = ?1 ORDER BY id DESC LIMIT ?3`)
      .bind(target, nowS, DETAIL_BANS),
    db.prepare("SELECT tid FROM entries WHERE pid = ?1 AND st IN ('paid', 'in')").bind(target),
    db.prepare("SELECT until FROM match_breaker WHERE reason = 'AIM'"),
    db
      .prepare(`SELECT n, at, user, action, detail, reason FROM admin_log WHERE target = ?1 AND action IN (SELECT value FROM json_each(?2))
        ORDER BY n DESC LIMIT 20`)
      .bind(target, JSON.stringify(ACTIONS)),
  ]);
  const a = r[0].results[0] ?? null;
  const { n: total, waiting } = r[2].results[0];
  if (!a && total === 0) throw new HttpError(404, 'none', { msg: 'Nobody reported this player.' });
  const list = await matchesOf(db, target, DETAIL_MATCHES, POOL_DAYS, cx.now);
  const c = r[3].results[0] ?? null;
  const rows = r[1].results.map((x) => ({ ...x, reporter_name: x.reporter_name ?? '', lines: linesOf(x.lines) }));
  const breaker = r[7].results[0]?.until ?? 0;
  return ok({
    target,
    account: a ? { id: a.id, name: a.name, ver: a.ver, created: a.created, seen: a.seen, state: stateOf(a) } : null,
    reports: rows,
    total,
    waiting,
    check: c ? { at: c.at, verdict: c.verdict, matches: c.matches, detail: parseDetail(c.detail) } : null,
    shadow: rows.some((x) => (x.state === 'owner' || x.state === 'open') && x.why === 'shadow'),
    // the flags as wa-api counts them: the secret AC_RULES (the same on wa-admin and wa-api) over FLAG
    matches: list.map((m) => ({ ...m, flags: flagsOf(m, acRules(cx.env.AC_RULES, (line) => console.error(`wa-admin: ${line}`)).FLAG) })),
    sums: sumOf(list),
    bans: {
      auto: r[4].results.map((x) => ({ ...x, holds: x.holds === 1 })),
      owner: r[5].results.map((x) => ({ ...x, holds: x.holds === 1 })),
    },
    paid: r[6].results[0]?.tid ?? null,
    breaker: breaker > cx.now ? breaker : 0,
    log: r[8].results.map((x) => ({ ...x, detail: parseDetail(x.detail) })),
  });
}

const NAME = (acct) => `(SELECT name FROM accounts WHERE id = ${acct})`;
const WAITING = "target = ?5 AND state IN ('open', 'owner')";

// POST reports/clear {target, note?, op} -> {again, reports}: NO VIOLATION: his reports that wait
// for the owner become 'clear' (decider: the admin; their reporters read NO VIOLATION FOUND).
// 409 "state": none waits (someone decided them meanwhile).
export async function clearReports(cx) {
  const b = cx.body;
  const target = targetOf(b.target);
  const op = opOf(b);
  const note = textOf(b.note, 'note', 0, 120);
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 target, ?6 note
  const P = [op, tok, cx.now, cx.session.user, target, note];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'reports_clear', ?5, json_object('name', ${NAME('?5')}, 'reports', (SELECT COUNT(*) FROM reports WHERE ${WAITING})), ?6, ?1, ?2
        WHERE EXISTS (SELECT 1 FROM reports WHERE ${WAITING}) AND ${NEW_OP}`, P),
      stmt(db, `UPDATE reports SET state = 'clear', decider = ?4, decided = ?3, shown = ?3 WHERE ${WAITING} AND ${GATED}`, P),
    ],
    op, tok, 'reports_clear', target,
  );
  if (res.state === 'no') throw new HttpError(409, 'state', { msg: 'No report of this player waits for you now.' });
  return ok({ again: res.state === 'again', reports: res.r[1].meta.changes });
}

// POST reports/ban {target, days: 1|3|7|30|0, reason, note, op} -> {again, until, reports, lifted?}: the
// owner's ban (a player_bans row; until: unix s, 0 for good): the ticket of an online match of the
// new game answers 403 "banned" with this reason while it holds. His reports that wait for the
// owner become 'action' (their reporters read ACTION TAKEN). Also for a player nobody reported, and
// for a deleted id that had reports (its phone would come back with the same id).
export async function banPlayer(cx) {
  const b = cx.body;
  const target = targetOf(b.target);
  const op = opOf(b);
  if (!BAN_DAYS.includes(b.days)) throw bad('days', '1, 3, 7 or 30 DAYS, or FOR GOOD.');
  if (!REPORT_REASONS.includes(b.reason)) throw bad('reason', 'Pick the reason of the ban.');
  const note = textOf(b.note, 'note', 1, 120);
  const until = b.days === 0 ? 0 : Math.floor(cx.now / 1000) + b.days * DAY_S;
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 target, ?6 until, ?7 reason, ?8 note, ?9 days
  const P = [op, tok, cx.now, cx.session.user, target, until, b.reason, note, b.days];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'reports_ban', ?5, json_object('name', ${NAME('?5')}, 'days', ?9, 'ends', ?6, 'ban_reason', ?7,
            'reports', (SELECT COUNT(*) FROM reports WHERE ${WAITING}),
            'in_room', (SELECT tid FROM entries WHERE pid = ?5 AND st IN ('paid', 'in'))), ?8, ?1, ?2
        WHERE (EXISTS (SELECT 1 FROM accounts WHERE id = ?5) OR EXISTS (SELECT 1 FROM reports WHERE target = ?5)) AND ${NEW_OP}`, P),
      stmt(db, `INSERT INTO player_bans (account, at, until, reason, note, admin, op) SELECT ?5, ?3, ?6, ?7, ?8, ?4, ?1 WHERE ${GATED}`, P),
      stmt(db, `UPDATE reports SET state = 'action', decider = ?4, decided = ?3, shown = ?3 WHERE ${WAITING} AND ${GATED}`, P),
    ],
    op, tok, 'reports_ban', target,
  );
  if (res.state === 'no') throw new HttpError(404, 'none', { msg: 'No such player.' });
  if (res.state === 'done') return ok({ again: false, until, reports: res.r[2].meta.changes });
  // (a retry of an old one did nothing: the ban as it stands now, which may be lifted since)
  const ban = await db.prepare('SELECT until, lifted FROM player_bans WHERE op = ?1').bind(op).first();
  return ok({ again: true, until: ban.until, reports: 0, ...(ban.lifted ? { lifted: true } : {}) });
}

// POST bans/lift {target, kind: auto | owner, id, tell, note?, op} -> {again, told}: lifts one of
// his bans (an automatic one, match_actions: lifted = 1, it then counts for nothing, as the
// breaker's lifts; the owner's, player_bans: lifted, lifted_at, lifted_by), held now or ended. With an
// automatic ban for AIM the score behind it (match_trust) goes to zero, as with the breaker's lifts.
// tell: the reports THIS ban decided (they read ACTION TAKEN) become 'clear' (their reporters read
// NO VIOLATION FOUND); a report another ban decided stays as it is. A ban writes its reports'
// decider and decided in the batch that gives it: the owner's ban its admin and its at (banPlayer),
// an automatic one from the reports 'auto' and its at (src/reports.js BAN_SQL, ACTION_SQL; its
// report key starts with "rc:"). The referee's own bans decide no report. 409 "state": lifted
// already, or no such ban of this player.
export async function liftBan(cx) {
  const b = cx.body;
  const target = targetOf(b.target);
  const op = opOf(b);
  if (b.kind !== 'auto' && b.kind !== 'owner') throw bad('kind', 'An automatic ban or one of yours.');
  if (!Number.isSafeInteger(b.id) || b.id < 1) throw bad('id', 'No such ban.');
  if (b.tell !== undefined && typeof b.tell !== 'boolean') throw bad('tell', 'Tell the reporters: yes or no.');
  const note = textOf(b.note, 'note', 0, 120);
  const tok = newTok();
  const db = cx.env.DB;
  const auto = b.kind === 'auto';
  // ?5 target, ?6 the ban's id, ?7 tell, ?8 note, ?9 kind
  const P = [op, tok, cx.now, cx.session.user, target, b.id, b.tell === true ? 1 : 0, note, b.kind];
  const ban = auto
    ? 'SELECT id, at, until, reason FROM match_actions WHERE id = ?6 AND account = ?5 AND level > 0 AND lifted = 0'
    : 'SELECT id, at, until, reason FROM player_bans WHERE id = ?6 AND account = ?5 AND lifted = 0';
  // the reports this ban decided (see above)
  const decided = auto
    ? "target = ?5 AND state = 'action' AND decider = 'auto' AND decided = (SELECT at FROM match_actions WHERE id = ?6 AND account = ?5 AND report LIKE 'rc:%')"
    : "target = ?5 AND state = 'action' AND EXISTS (SELECT 1 FROM player_bans WHERE id = ?6 AND account = ?5 AND admin = reports.decider AND at = reports.decided)";
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'bans_lift', ?5, json_object('name', ${NAME('?5')}, 'kind', ?9, 'ban', x.id, 'given', x.at, 'ends', x.until, 'ban_reason', x.reason,
            'told', CASE WHEN ?7 = 1 THEN (SELECT COUNT(*) FROM reports WHERE ${decided}) ELSE 0 END), ?8, ?1, ?2
        FROM (${ban}) x WHERE ${NEW_OP}`, P),
      auto
        ? stmt(db, `UPDATE match_actions SET lifted = 1 WHERE id = ?6 AND account = ?5 AND level > 0 AND lifted = 0 AND ${GATED}`, P)
        : stmt(db, `UPDATE player_bans SET lifted = 1, lifted_at = ?3, lifted_by = ?4 WHERE id = ?6 AND account = ?5 AND lifted = 0 AND ${GATED}`, P),
      stmt(db, `UPDATE reports SET state = 'clear', decider = ?4, decided = ?3, shown = ?3 WHERE ${decided} AND ?7 = 1 AND ${GATED}`, P),
      ...(auto
        ? [stmt(db, `UPDATE match_trust SET t = 0, k = 0, low = 0 WHERE account = ?5
            AND EXISTS (SELECT 1 FROM match_actions WHERE id = ?6 AND account = ?5 AND reason = 'AIM') AND ${GATED}`, P)]
        : []),
    ],
    op, tok, 'bans_lift', target,
  );
  if (res.state === 'no') throw new HttpError(409, 'state', { msg: 'This ban is lifted already, or it is not one of this player.' });
  return ok({ again: res.state === 'again', told: res.r[2].meta.changes });
}
