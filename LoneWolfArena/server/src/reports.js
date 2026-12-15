// REPORT A PLAYER (README.txt REPORTS; migration 0099_reports.sql). Two calls, signed like every
// /v1 call but hello:
//   POST /v1/reports/send  a player reports another one -> {again, id}
//   GET  /v1/reports       the caller's own reports of the last REPORTS_SHOWN_D days and what became of them
// The server settles a CHEATING or QUITTING report by itself only with the data of matches its own
// referee played, and only when the REPORT_RULES secret says so (src/reportcheck.js); everything
// else waits for the owner on the admin panel's REPORTS page. A reported player is never told who
// reported him; a reporter never learns who else reported, the ban, its length or the check's numbers.
import { authenticate } from './auth.js';
import { DAY } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { parseRules } from './reportcheck.js';
import { ID_RE, TID_RE, cleanText, isInt, istDate, istDay, randomHex } from './util.js';

export const REPORTS_SEND_PATH = '/v1/reports/send';
export const REPORTS_PATH = '/v1/reports';
// bytes of one report: 200 + 5 x 120 characters of any script, even written as JSON \u escapes
export const REPORTS_BODY = 8192;
export const REPORTS_PER_DAY = 10;      // reports of one reporter per IST day (429 "reports")
export const REPORTS_SHOWN_D = 30;      // GET /v1/reports: the reports of these days...
export const REPORTS_SHOWN_MAX = 20;    // ... at most this many, the newest first
export const REPORT_REASONS = ['cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other'];
export const REPORT_CTXS = ['match', 'room', 'history', 'card', 'chat'];
const CTX_ID_RE = /^[0-9A-Za-z_-]{1,64}$/;
const CTX_T_PAST = 30 * DAY;            // ctx_t: a moment of the last 30 days...
const CTX_T_AHEAD = DAY / 24;           // ... or of the next hour (a phone's clock a little ahead)
const WORDS_MAX = 200;
const LINES_MAX = 5;
const LINE_MAX = 120;
const HOUR = DAY / 24;
const SEEN_ROWS = 200;                  // co-presence looks at the newest 200 match rows of its window at most
const SEEN_BEFORE = 3 * HOUR;           // the window: a match that ended from 3 h before ctx_t...
const SEEN_AFTER = HOUR;                // ... to 1 h after it
const REP_DAYS = 90;                    // a reporter's record: his reports decided in these days...
const REP_FROM = 3;                     // ... counted once he has this many of them
const errText = (e) => (e && e.message ? e.message : String(e));

// ------------------------------------------------------------ POST /v1/reports/send

/** The report a body asks for, checked (null: 400 "bad"). Fields not named here are ignored. */
export function reportOfBody(b, now) {
  if (typeof b.target !== 'string' || !ID_RE.test(b.target)) return null;
  if (!REPORT_REASONS.includes(b.reason) || !REPORT_CTXS.includes(b.ctx)) return null;
  const ctxId = b.ctx_id ?? '';
  if (typeof ctxId !== 'string' || (ctxId !== '' && !CTX_ID_RE.test(ctxId))) return null;
  const t = b.ctx_t ?? 0;
  if (!isInt(t, 0, now + CTX_T_AHEAD) || (t !== 0 && t < now - CTX_T_PAST)) return null;
  const words = b.words === undefined || b.words === null ? '' : cleanText(b.words, 0, WORDS_MAX);
  if (words === null) return null;
  let lines = '';
  const l = b.lines ?? [];
  if (!Array.isArray(l) || l.length > LINES_MAX) return null;
  if (l.length > 0) {
    // copied chat lines come with a chat report only (the server cannot check them: the owner reads
    // them as the reporter's copy)
    if (b.ctx !== 'chat') return null;
    const clean = l.map((x) => cleanText(x, 1, LINE_MAX));
    if (clean.includes(null)) return null;
    lines = JSON.stringify(clean);
  }
  return {
    target: b.target,
    reason: b.reason,
    ctx: b.ctx,
    // no id of the place: one report per reporter, player and place a day
    ctxId: ctxId === '' ? istDate(now) : ctxId,
    given: ctxId !== '',
    ctxT: t === 0 ? now : t,
    words,
    lines,
  };
}

// The day's cap for the whole game, per isolate: once the day's counter refused a report, every
// later one of that IST day is refused here without a query (the key holds the cap it was reached
// at: a new REPORT_RULES comes with a new isolate anyway).
const fullDays = new WeakMap();

const isFull = (env, day, max) => max === 0 || fullDays.get(env.DB) === `${day}|${max}`;

/** One of the day's report_days slots, or 503 "busy" when the day's day_max reports are in. */
async function takeSlot(env, day, max) {
  const db = env.DB;
  const [, upd] = await db.batch([
    db.prepare('INSERT INTO report_days (day, n) VALUES (?1, 0) ON CONFLICT (day) DO NOTHING').bind(day),
    db.prepare('UPDATE report_days SET n = n + 1 WHERE day = ?1 AND n < ?2 RETURNING n').bind(day, max),
  ]);
  if (upd.results.length === 1) return;
  fullDays.set(db, `${day}|${max}`);
  throw new HttpError(503, 'busy');
}

// Whether the target exists (any account row: a blocked or moved one is reported like any other),
// the reporter's reports of the day and whether this one was taken before: one read.
const BEFORE_SQL = `SELECT
  (SELECT 1 FROM accounts WHERE id = ?1) AS known,
  (SELECT COUNT(*) FROM reports WHERE reporter = ?2 AND day = ?3) AS today,
  (SELECT 1 FROM reports WHERE reporter = ?2 AND target = ?1 AND ctx = ?4 AND ctx_id = ?5) AS taken`;

const INSERT_SQL = `INSERT INTO reports (reporter, target, ctx, ctx_id, op, at, reason, ctx_t, seen, words, lines, weight, day, state, why,
    decider, decided, shown)
  VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14, ?15, ?16, ?17, ?18)
  ON CONFLICT DO NOTHING RETURNING id`;

// ------------------------------------------------------------ co-presence: where the server saw both

// Only the referee's matches leave data (match_results); relay, P2P and LAN matches leave none.
// Every query keeps only the rows that hold both ids as text (instr, in the outer query, on the
// rows its bounded subquery read) before json_each parses any of them: a row is up to 256 KB and
// the database runs one query at a time.
const BOTH = "instr(m.row, ?1) > 0 AND instr(m.row, ?2) > 0 AND json_extract(p.value, '$.account') IN (?1, ?2)";
const BOTH_IN = "GROUP BY m.room HAVING COUNT(DISTINCT json_extract(p.value, '$.account')) = 2";
const ROOM_SEEN_SQL = `SELECT m.room FROM match_results m, json_each(m.row, '$.players') p WHERE m.room = ?3 AND ${BOTH} ${BOTH_IN}`;
const PAID_SEEN_SQL = `SELECT m.room FROM match_results m, json_each(m.row, '$.players') p
WHERE m.room = (SELECT room FROM match_paid WHERE tid = ?3) AND ${BOTH} ${BOTH_IN}`;
export const WINDOW_SEEN_SQL = `SELECT m.room FROM (SELECT room, row, at FROM match_results WHERE at >= ?3 AND at <= ?4 ORDER BY at DESC LIMIT ?5) m,
  json_each(m.row, '$.players') p
WHERE ${BOTH} ${BOTH_IN} ORDER BY m.at DESC LIMIT 1`;

/**
 * The referee's room where the server saw both the reporter and the target ('' when none): the
 * match the report names (ctx match: its room id; ctx room: the paid challenge's room), else the
 * newest match of both that ended within [ctx_t - 3 h, ctx_t + 1 h], among the newest SEEN_ROWS of
 * that window. Any failure: '' (the report then waits for the owner).
 */
export async function seenOf(db, reporter, target, r) {
  try {
    let row;
    if (r.ctx === 'match' && r.given) row = await db.prepare(ROOM_SEEN_SQL).bind(reporter, target, r.ctxId).first();
    else if (r.ctx === 'room' && r.given && TID_RE.test(r.ctxId)) row = await db.prepare(PAID_SEEN_SQL).bind(reporter, target, r.ctxId).first();
    else row = await db.prepare(WINDOW_SEEN_SQL).bind(reporter, target, r.ctxT - SEEN_BEFORE, r.ctxT + SEEN_AFTER, SEEN_ROWS).first();
    return typeof row?.room === 'string' ? row.room : '';
  } catch (e) {
    console.error('wa-api: reports: the co-presence check failed:', errText(e));
    return '';
  }
}

// ------------------------------------------------------------ weight: whether a report counts

// What the reporter's weight needs, in one read: his account's age, his refereed matches, a ban
// that holds now (automatic or the owner's), and his record (REP_DAYS: 'action' reports, and
// 'clear' ones the owner decided; an automatic clear counts for nothing: the match data sees aim
// help only, and a reporter who rightly reported what it cannot see is not wrong).
const WEIGHT_SQL = `SELECT
  (SELECT created FROM accounts WHERE id = ?1) AS created,
  (SELECT matches FROM match_trust WHERE account = ?1) AS matches,
  EXISTS (SELECT 1 FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2)) AS auto_ban,
  EXISTS (SELECT 1 FROM player_bans WHERE account = ?1 AND lifted = 0 AND (until = 0 OR until > ?2)) AS owner_ban,
  (SELECT COUNT(*) FROM reports WHERE reporter = ?1 AND day >= ?3 AND state = 'action') AS a,
  (SELECT COUNT(*) FROM reports WHERE reporter = ?1 AND day >= ?3 AND state = 'clear' AND decider <> 'auto') AS c`;

/**
 * A report's weight (1: it counts toward an automatic decision) from the rules and the reporter's
 * row of WEIGHT_SQL: 1 only while the rules are on, for a report the server saw (seen), from an
 * account at least min_age_h old with min_matches refereed matches, not banned now, whose record
 * rep = (A + p0) / (A + C + p0 + p1) is at least rep_min once A + C reaches REP_FROM.
 */
export function weightOf(rules, seen, x, now) {
  if (!rules.auto || !seen || !x || x.created === null) return 0;
  if (now - x.created < rules.min_age_h * HOUR) return 0;
  if ((x.matches ?? 0) < rules.min_matches) return 0;
  if (x.auto_ban || x.owner_ban) return 0;
  const [p0, p1] = rules.rep_prior;
  if (x.a + x.c >= REP_FROM && (x.a + p0) / (x.a + x.c + p0 + p1) < rules.rep_min) return 0;
  return 1;
}

async function reporterWeight(env, rules, reporter, seen, now) {
  if (!rules.auto || !seen) return 0;
  const x = await env.DB.prepare(WEIGHT_SQL).bind(reporter, Math.floor(now / 1000), istDate(now - REP_DAYS * DAY)).first();
  return weightOf(rules, seen, x, now);
}

/**
 * What becomes of a new report: {state, why} (state 'owner': why is the rule that sent it to the
 * owner, for the admin panel).
 */
function decide(r, rules, weight) {
  if (r.reason !== 'cheat' && r.reason !== 'leaving') return { state: 'owner', why: 'kind' };
  if (!rules.auto) return { state: 'owner', why: 'off' };
  if (!weight) return { state: 'owner', why: 'weight' };
  return { state: 'owner', why: '' };
}

// POST /v1/reports/send {target, reason, ctx, ctx_id?, ctx_t?, words?, lines?} -> {again: false, id}
// | {again: true} (this reporter reported this player from this place before: nothing changes).
// 400 "bad"; 409 "self"; 404 "player" (no such account); 429 "reports" (REPORTS_PER_DAY today);
// 503 "busy" (the game's reports of the day are in, or reports are paused).
//   reason  cheat | abuse_chat | abuse_voice | name | leaving | other
//   ctx     where he reports from: match | room | history | card | chat
//   ctx_id  the referee's room id (match), a paid challenge's tid (room), or '' (then the IST day)
//   ctx_t   unix ms he saw it (a match's end); 0 or missing: now
//   words   his own words (at most 200 characters); lines: with ctx chat only, the chat lines he
//           copied (at most 5 x 120)
export async function sendReport(cx) {
  const r = reportOfBody(parseJson(cx.raw), cx.now);
  if (!r) throw bad();
  const env = cx.env;
  const now = cx.now;
  const rules = parseRules(env.REPORT_RULES);
  const dayN = istDay(now);
  if (isFull(env, dayN, rules.day_max)) throw new HttpError(503, 'busy');
  const acct = await authenticate(cx);
  if (r.target === acct.id) throw new HttpError(409, 'self');
  const db = env.DB;
  const day = istDate(now);
  const pre = await db.prepare(BEFORE_SQL).bind(r.target, acct.id, day, r.ctx, r.ctxId).first();
  if (!pre?.known) throw new HttpError(404, 'player');
  if (pre.taken) return ok({ again: true }, now);
  if (pre.today >= REPORTS_PER_DAY) throw new HttpError(429, 'reports');
  await takeSlot(env, dayN, rules.day_max);
  const seen = await seenOf(db, acct.id, r.target, r);
  const weight = await reporterWeight(env, rules, acct.id, seen, now);
  const d = decide(r, rules, weight);
  const op = randomHex(16);
  const res = await db
    .prepare(INSERT_SQL)
    .bind(acct.id, r.target, r.ctx, r.ctxId, op, now, r.reason, r.ctxT, seen, r.words, r.lines, weight, day, d.state, d.why, '', 0, 0)
    .all();
  const id = res.results[0]?.id;
  // (none: the same report a moment ago, from another call of this reporter)
  if (!id) return ok({ again: true }, now);
  return ok({ again: false, id }, now);
}

// ------------------------------------------------------------ GET /v1/reports

// The reporter's own reports through index reports_reporter (never a scan), with the reported
// player's current name ('' when his account is gone: the game says A PLAYER).
const MINE_SQL = `SELECT r.id, r.reason, r.at, r.state, r.shown, COALESCE(a.name, '') AS name
FROM reports r LEFT JOIN accounts a ON a.id = r.target
WHERE r.reporter = ?1 AND r.day >= ?2
ORDER BY r.day DESC, r.id DESC LIMIT ?3`;

/** What the reporter reads of a report's state at `now`: received | action | no_violation | closed. */
export function shownState(state, shown, now) {
  if (state === 'closed') return 'closed';
  if (state === 'action' && shown <= now) return 'action';
  if (state === 'clear' && shown <= now) return 'no_violation';
  return 'received';
}

// GET /v1/reports -> {reports: [{id, name, reason, at, state}]}: the newest first.
//   received      waiting, or decided but not shown yet
//   action        ACTION TAKEN
//   no_violation  NO VIOLATION FOUND
//   closed        CLOSED (nobody decided it within 30 days)
export async function myReports(cx) {
  const acct = await authenticate(cx);
  const now = cx.now;
  const rows = await cx.env.DB.prepare(MINE_SQL).bind(acct.id, istDate(now - REPORTS_SHOWN_D * DAY), REPORTS_SHOWN_MAX).all();
  const reports = rows.results.map((x) => ({ id: x.id, name: x.name, reason: x.reason, at: x.at, state: shownState(x.state, x.shown, now) }));
  return ok({ reports }, now);
}
