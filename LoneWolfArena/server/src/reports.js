// REPORT A PLAYER (README.txt REPORTS; migration 0014_reports.sql). Two calls, signed like every
// /v1 call but hello:
//   POST /v1/reports/send  a player reports another one -> {again, id}
//   GET  /v1/reports       the caller's own reports of the last REPORTS_SHOWN_D days and what became of them
// The server settles a CHEATING or QUITTING report by itself only with the data of matches its own
// referee played, and only when the REPORT_RULES secret says so (src/reportcheck.js); everything
// else waits for the owner on the admin panel's REPORTS page. A reported player is never told who
// reported him; a reporter never learns who else reported, the ban, its length or the check's numbers.
//
// What the server decides by itself (each new report, in the request that brings it; every change
// in one batch, each statement gated on the report's own row):
//   CHEATING, weight 1: the pooled check of the target's refereed matches (reportcheck.js) after his
//     newest ban and the AIM breaker's last window. ban: an automatic ban (match_actions, reason AIM,
//     the ladder of match.js: 1 day, 7 days, for good) when trigger weighted reporters stand behind
//     it, no ban holds now, he has no live paid entry and the AIM breaker is off; his seen cheat
//     reports that wait then read ACTION TAKEN after reveal_h. clear: NO VIOLATION FOUND after
//     reveal_h, while fewer than trigger weighted reporters stand behind the reports. Else the owner.
//   QUITTING, weight 1: clear when his last refereed matches show no quitting; never a ban.
//   Under shadow, and for everything else, the owner decides (why says which rule sent it there).
import { authenticate } from './auth.js';
import { DAY } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { breakerOn, checkBreaker, earlierBans } from './match.js';
import { matchesOf, parseRules, poolOf, sumOf, verdictOf } from './reportcheck.js';
import { acOf } from './limits.js';
import { nextBan } from '../match/src/core/anticheat.js';
import { ID_RE, TID_RE, cleanText, isInt, istDate, istDay, randomHex } from './util.js';

export const REPORTS_SEND_PATH = '/v1/reports/send';
export const REPORTS_PATH = '/v1/reports';
// bytes of one report: 200 + 5 x 120 characters of any script sent as UTF-8 (as the game sends
// them: at most 4 bytes each), or of the Basic Multilingual Plane written as JSON \u escapes (6
// bytes each); 800 emoji each written as two \u escapes (12 bytes) would not fit (413 "big")
export const REPORTS_BODY = 8192;
export const REPORTS_PER_DAY = 10;      // reports of one reporter per IST day (429 "reports")
export const REPORTS_SHOWN_D = 30;      // GET /v1/reports: the reports of these days...
export const REPORTS_SHOWN_MAX = 20;    // ... at most this many, the newest first
export const REPORT_REASONS = ['cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other'];
export const REPORT_CTXS = ['match', 'room', 'history', 'card', 'chat'];
// (no "_": a room's pass follows one in the referee's socket address, and never gets in here)
const CTX_ID_RE = /^[0-9A-Za-z-]{1,64}$/;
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

// THE RESERVE: the last RESERVE_PART of the day's cap is kept for reporters who have played, so a
// few new accounts cannot take every slot of the day (and every player's REPORT A PLAYER with it).
// A reporter whose account is younger than RESERVE_AGE_H hours or who has fewer than
// RESERVE_MATCHES refereed matches fills the rest only; with REPORT_RULES on, the bar is its
// min_age_h and min_matches (what a report needs to count).
export const RESERVE_PART = 0.2;
export const RESERVE_AGE_H = 24;
export const RESERVE_MATCHES = 1;

/** The slots of the day this reporter may fill (x: his account's created and refereed matches). */
export function capOf(rules, x, now) {
  const [ageH, matches] = rules.auto ? [rules.min_age_h, rules.min_matches] : [RESERVE_AGE_H, RESERVE_MATCHES];
  const played = typeof x?.created === 'number' && now - x.created >= ageH * HOUR && (x.matches ?? 0) >= matches;
  return played ? rules.day_max : rules.day_max - Math.floor(rules.day_max * RESERVE_PART);
}

// Whether the target exists (any account row: a blocked or moved one is reported like any other),
// the reporter's reports of the day, whether this one was taken before, the day's counter and what
// the reserve asks of the reporter (his account's age, his refereed matches): one read. It answers
// the plain cases early; the caps themselves are decided in the write (INSERT_SQL).
const BEFORE_SQL = `SELECT
  (SELECT 1 FROM accounts WHERE id = ?1) AS known,
  (SELECT COUNT(*) FROM reports WHERE reporter = ?2 AND day = ?3) AS today,
  (SELECT 1 FROM reports WHERE reporter = ?2 AND target = ?1 AND ctx = ?4 AND ctx_id = ?5) AS taken,
  COALESCE((SELECT n FROM report_days WHERE day = ?6), 0) AS n,
  (SELECT created FROM accounts WHERE id = ?2) AS created,
  COALESCE((SELECT matches FROM match_trust WHERE account = ?2), 0) AS matches`;

// The report's row, only while both caps of the day hold in this very statement: the reporter's
// REPORTS_PER_DAY (?19) of the IST day ?13, and the game's counter of the IST day ?20 under ?21
// (day_max, or less for a reporter the reserve holds back: capOf).
// Calls of one reporter that overlap cannot get past either: D1 runs one batch at a time, and the
// counter goes up in the same batch (DAY_TAKE_SQL).
const INSERT_SQL = `INSERT INTO reports (reporter, target, ctx, ctx_id, op, at, reason, ctx_t, seen, words, lines, weight, day, state, why,
    decider, decided, shown)
  SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14, ?15, ?16, ?17, ?18
  WHERE (SELECT COUNT(*) FROM reports WHERE reporter = ?1 AND day = ?13) < ?19
    AND COALESCE((SELECT n FROM report_days WHERE day = ?20), 0) < ?21
  ON CONFLICT DO NOTHING RETURNING id`;

// The day's counter: its row, then one more only for a report whose own row went in (DAY_TAKE_SQL,
// gated on this request's op): a refused or repeated report takes no slot of the day.
const DAY_ROW_SQL = 'INSERT INTO report_days (day, n) VALUES (?1, 0) ON CONFLICT (day) DO NOTHING';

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

// The report's weight; a read that fails weighs nothing (the report then waits for the owner).
async function reporterWeight(env, rules, reporter, seen, now) {
  if (!rules.auto || !seen) return 0;
  try {
    const x = await env.DB.prepare(WEIGHT_SQL).bind(reporter, Math.floor(now / 1000), istDate(now - REP_DAYS * DAY)).first();
    return weightOf(rules, seen, x, now);
  } catch (e) {
    console.error('wa-api: reports: the weight read failed:', errText(e));
    return 0;
  }
}

// ------------------------------------------------------------ the decision

// What the automatic decision on a target needs, in one read: the stored check, the cut (the
// newest ban of any kind, lifted or not, and the end of the AIM breaker's last window: matches
// before it never count), a ban that holds now, a live paid entry (a ban would keep him out of a
// match he paid for), and the other distinct weighted reporters of this reason since the cut
// within window_d days.
const CONTEXT_SQL = `WITH cut AS (SELECT MAX(0,
    COALESCE((SELECT MAX(at) FROM match_actions WHERE account = ?1 AND level > 0), 0),
    COALESCE((SELECT MAX(at) FROM player_bans WHERE account = ?1), 0),
    COALESCE((SELECT until FROM match_breaker WHERE reason = 'AIM'), 0)) AS t)
SELECT (SELECT t FROM cut) AS since,
  (SELECT at FROM report_checks WHERE target = ?1) AS check_at,
  (SELECT verdict FROM report_checks WHERE target = ?1) AS check_verdict,
  (SELECT matches FROM report_checks WHERE target = ?1) AS check_matches,
  EXISTS (SELECT 1 FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2)) AS auto_ban,
  EXISTS (SELECT 1 FROM player_bans WHERE account = ?1 AND lifted = 0 AND (until = 0 OR until > ?2)) AS owner_ban,
  EXISTS (SELECT 1 FROM entries WHERE pid = ?1 AND st IN ('paid', 'in')) AS paid,
  (SELECT COUNT(DISTINCT reporter) FROM reports WHERE target = ?1 AND reason = ?3 AND weight = 1 AND reporter <> ?4
    AND at > MAX(?5, (SELECT t FROM cut))) AS others`;

const owner = (why, check = null) => ({ state: 'owner', why, check, ban: null, clear: false, shown: 0 });
const revealAt = (rules, now) => now + Math.round(rules.reveal_h * HOUR);

/**
 * What becomes of a new report: {state, why, check, ban, clear}. state 'owner': why is the rule
 * that sent it to the owner (admin panel only): kind (not a kind the data can settle), off (no
 * rules), weight, shadow, breaker, nodata, unsure, reporters (a ban verdict, too few reporters),
 * many (a clear verdict, trigger or more reporters), banned (a ban holds), paid (a live paid
 * entry), leave (QUITTING not cleared), held (the ban was held back at the last moment), error.
 * check: a new report_checks row; ban: {level, until, evidence} (this report is inserted as
 * 'owner', 'held' and moves to 'action' with the others once the ban is written); clear: this
 * report is cleared; shown: when the reporters read the outcome.
 */
async function decide(env, rules, r, reporter, weight, now) {
  if (r.reason !== 'cheat' && r.reason !== 'leaving') return owner('kind');
  if (!rules.auto) return owner('off');
  if (!weight) return owner('weight');
  try {
    if (r.reason === 'leaving') return await decideLeaving(env, rules, r, reporter, now);
    return await decideCheat(env, rules, r, reporter, now);
  } catch (e) {
    console.error('wa-api: reports: the automatic check failed:', errText(e));
    return owner('error');
  }
}

const contextOf = (env, rules, r, reporter, now) =>
  env.DB.prepare(CONTEXT_SQL).bind(r.target, Math.floor(now / 1000), r.reason, reporter, now - rules.window_d * DAY).first();

const cleared = (rules, now, check = null) => ({ state: 'clear', why: '', check, ban: null, clear: true, shown: revealAt(rules, now) });

async function decideCheat(env, rules, r, reporter, now) {
  if (await breakerOn(env, 'AIM', now)) return owner('breaker');
  const x = await contextOf(env, rules, r, reporter, now);
  const reporters = x.others + 1;
  let verdict;
  let matches;
  let check = null;
  if (x.check_at !== null && x.check_at > Math.max(now - rules.recheck_h * HOUR, x.since)) {
    verdict = x.check_verdict;
    matches = x.check_matches;
  } else {
    const pool = await poolOf(env.DB, r.target, rules, now, x.since);
    const v = verdictOf(pool, rules);
    verdict = v.verdict;
    matches = pool.matches;
    check = { verdict, matches, detail: JSON.stringify({ ...pool, flags: v.flags, since: x.since }) };
  }
  if (rules.shadow) return owner('shadow', check);
  if (verdict === 'ban') {
    if (reporters < rules.trigger) return owner('reporters', check);
    if (x.auto_ban || x.owner_ban) return owner('banned', check);
    if (x.paid) return owner('paid', check);
    const ban = { ...nextBan(await earlierBans(env, r.target), now / 1000), evidence: `report re-check: ${reporters} reporters, ${matches} matches` };
    return { state: 'owner', why: 'held', check, ban, clear: false, shown: revealAt(rules, now) };
  }
  if (verdict === 'clear') {
    if (reporters >= rules.trigger) return owner('many', check);
    return cleared(rules, now, check);
  }
  return owner(verdict, check);
}

async function decideLeaving(env, rules, r, reporter, now) {
  if (rules.shadow) return owner('shadow');
  const x = await contextOf(env, rules, r, reporter, now);
  if (x.others + 1 >= rules.trigger) return owner('many');
  const l = rules.leave;
  const pool = sumOf(await matchesOf(env.DB, r.target, l.last_n, rules.days, now));
  if (pool.matches >= l.min && pool.left <= l.clear_max) return cleared(rules, now);
  return owner('leave');
}

// The batch's statements are gated on the report's own row (this request's op): a report taken
// before (the same reporter, target and place) changes nothing.
const MINE = 'reporter = ?1 AND target = ?2 AND ctx = ?3 AND ctx_id = ?4 AND op = ?5';
const DAY_TAKE_SQL = `UPDATE report_days SET n = n + 1 WHERE day = ?6 AND EXISTS (SELECT 1 FROM reports WHERE ${MINE})`;
const CHECK_SQL = `INSERT INTO report_checks (target, at, verdict, matches, detail) SELECT ?2, ?6, ?7, ?8, ?9
  WHERE EXISTS (SELECT 1 FROM reports WHERE ${MINE})
  ON CONFLICT (target) DO UPDATE SET at = excluded.at, verdict = excluded.verdict, matches = excluded.matches, detail = excluded.detail`;
// written the way match.js applyResult writes an AIM ban; the rules checked again in the statement
// (a ban, a paid entry or the breaker that came since the reads holds it back)
const BAN_SQL = `INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room)
  SELECT 'rc:' || r.id || ':' || r.target, r.target, ?6, 'AIM', ?7, ?8, ?9, '' FROM reports r
  WHERE r.reporter = ?1 AND r.target = ?2 AND r.ctx = ?3 AND r.ctx_id = ?4 AND r.op = ?5
    AND NOT EXISTS (SELECT 1 FROM match_actions WHERE account = ?2 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?10))
    AND NOT EXISTS (SELECT 1 FROM player_bans WHERE account = ?2 AND lifted = 0 AND (until = 0 OR until > ?10))
    AND NOT EXISTS (SELECT 1 FROM entries WHERE pid = ?2 AND st IN ('paid', 'in'))
    AND NOT EXISTS (SELECT 1 FROM match_breaker WHERE reason = 'AIM' AND until > ?6)
  ON CONFLICT (report) DO NOTHING`;
// the target's seen cheat reports that wait (this one too) -> 'action', only once the ban is written
// (by this batch: its at; after a restore the reports, which no backup copies, start again at id 1,
// and an old ban with the same key holds the new one back: the reports then wait for the owner)
const ACTION_SQL = `UPDATE reports SET state = 'action', why = '', decider = 'auto', decided = ?6, shown = ?7
  WHERE target = ?2 AND reason = 'cheat' AND state IN ('open', 'owner') AND seen <> ''
    AND EXISTS (SELECT 1 FROM match_actions WHERE report = 'rc:' || (SELECT id FROM reports WHERE ${MINE}) || ':' || ?2 AND at = ?6)
  RETURNING id`;
// (a clear decides this report only: the others of the target wait as they are)

/** NOTIFY's hook (a later wave): the reports decided automatically by a request. Nothing yet. */
export async function reportsDecided(env, ids) {}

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
// Both caps of the day are decided in the write itself (INSERT_SQL), and a slot of the day is
// taken only with the report's row; the read before it answers the plain cases without the rest.
export async function sendReport(cx) {
  const r = reportOfBody(parseJson(cx.raw), cx.now);
  if (!r) throw bad();
  const env = cx.env;
  const now = cx.now;
  // a pooled flag is never looser than one match's flag as the referee counts it (AC_RULES' FLAG)
  const rules = parseRules(env.REPORT_RULES, acOf(env).FLAG);
  const dayN = istDay(now);
  if (isFull(env, dayN, rules.day_max)) throw new HttpError(503, 'busy');
  const acct = await authenticate(cx);
  if (r.target === acct.id) throw new HttpError(409, 'self');
  const db = env.DB;
  const day = istDate(now);
  const before = () => db.prepare(BEFORE_SQL).bind(r.target, acct.id, day, r.ctx, r.ctxId, dayN).first();
  let cap = rules.day_max;
  // what keeps a report out, in this order: taken before (again), the reporter's day, the game's
  // (the whole cap: no later report of the day gets in; the reserve: only reporters who played)
  const refused = (x) => {
    if (x.taken) return ok({ again: true }, now);
    if (x.today >= REPORTS_PER_DAY) throw new HttpError(429, 'reports');
    if (x.n >= rules.day_max) fullDays.set(db, `${dayN}|${rules.day_max}`);
    if (x.n >= cap) throw new HttpError(503, 'busy');
    return null;
  };
  const pre = await before();
  if (!pre?.known) throw new HttpError(404, 'player');
  cap = capOf(rules, pre, now);
  const early = refused(pre);
  if (early) return early;
  const seen = await seenOf(db, acct.id, r.target, r);
  const weight = await reporterWeight(env, rules, acct.id, seen, now);
  const d = await decide(env, rules, r, acct.id, weight, now);
  const op = randomHex(16);
  const key = [acct.id, r.target, r.ctx, r.ctxId, op, now];
  const decided = d.state === 'clear';
  const list = [
    db.prepare(DAY_ROW_SQL).bind(dayN),
    db
      .prepare(INSERT_SQL)
      .bind(
        ...key, r.reason, r.ctxT, seen, r.words, r.lines, weight, day, d.state, d.why, decided ? 'auto' : '', decided ? now : 0, decided ? d.shown : 0,
        REPORTS_PER_DAY, dayN, cap,
      ),
    db.prepare(DAY_TAKE_SQL).bind(...key.slice(0, 5), dayN),
  ];
  if (d.check) list.push(db.prepare(CHECK_SQL).bind(...key, d.check.verdict, d.check.matches, d.check.detail));
  const banAt = d.ban ? list.push(db.prepare(BAN_SQL).bind(...key, d.ban.level, d.ban.until, d.ban.evidence, Math.floor(now / 1000))) - 1 : -1;
  const movedAt = d.ban ? list.push(db.prepare(ACTION_SQL).bind(...key, d.shown)) - 1 : -1;
  const res = await db.batch(list);
  const id = res[1].results[0]?.id;
  if (!id) {
    // not in: the same report a moment ago from another call of this reporter, or a cap of the
    // day reached meanwhile (calls that overlapped): one read tells which
    const out = refused(await before());
    if (out) return out;
    throw new HttpError(503, 'busy');
  }
  if (banAt >= 0 && res[banAt].meta.changes === 1) await checkBreaker(env, 'AIM', now);
  const moved = movedAt >= 0 ? res[movedAt].results.map((x) => x.id) : [];
  if (decided) moved.push(id);
  if (moved.length) await reportsDecided(env, [...new Set(moved)]);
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

// ------------------------------------------------------------ the cron (once an hour)

export const REPORTS_CLOSE_D = 30;      // a report still waiting after 30 days is closed (the reporter reads CLOSED)
export const REPORTS_KEEP_D = 90;       // reports and stored checks are deleted after 90 days...
export const REPORT_DAYS_KEEP = 7;      // ... the day counters after 7
export const SWEEP_ROWS = 100;          // rows per statement and run at most (the rest goes at the next run)

/**
 * The reports' upkeep, from the cron once an hour (src/index.js): deletes the reports and the stored
 * checks older than REPORTS_KEEP_D days and the day counters older than REPORT_DAYS_KEEP days, and
 * closes the reports that waited for the owner REPORTS_CLOSE_D days; each statement reads through an
 * index and touches SWEEP_ROWS rows at most. The owner's bans (player_bans) are kept: the account's
 * ban history. -> {deleted, closed, checks, days}: the rows each statement changed.
 */
export async function sweepReports(env, now) {
  const db = env.DB;
  const old = now - REPORTS_KEEP_D * DAY;
  const res = await db.batch([
    db
      .prepare(`DELETE FROM reports WHERE rowid IN (SELECT rowid FROM reports
        WHERE state IN ('open', 'owner', 'action', 'clear', 'closed') AND at < ?1 LIMIT ?2)`)
      .bind(old, SWEEP_ROWS),
    db
      .prepare(`UPDATE reports SET state = 'closed', decided = ?1, shown = ?1
        WHERE rowid IN (SELECT rowid FROM reports WHERE state IN ('open', 'owner') AND at < ?2 LIMIT ?3)`)
      .bind(now, now - REPORTS_CLOSE_D * DAY, SWEEP_ROWS),
    db.prepare('DELETE FROM report_checks WHERE rowid IN (SELECT rowid FROM report_checks WHERE at < ?1 LIMIT ?2)').bind(old, SWEEP_ROWS),
    db.prepare('DELETE FROM report_days WHERE day IN (SELECT day FROM report_days WHERE day < ?1 LIMIT ?2)').bind(istDay(now) - REPORT_DAYS_KEEP, SWEEP_ROWS),
  ]);
  const [deleted, closed, checks, days] = res.map((x) => x.meta.changes);
  return { deleted, closed, checks, days };
}
