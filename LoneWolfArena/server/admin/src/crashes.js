// CRASHES: the crash reports of the Unity game, which wa-diag keeps in a database of its own (D1
// wa-diag, the binding DIAG; ../../diag/README.txt): the groups (one kind of crash each), the most
// reported in the last 7 days first; one group's samples and counts; and a group's state (NEW, FIXED
// in a versionCode, IGNORED), each change in the audit log. Without the binding, or while that
// database has no tables yet, the reads answer {off: true}: CRASH SERVER NOT SET UP.
// Every crash field comes from an unsigned public endpoint: the panel puts it in as text only. The
// counts are lower bounds: wa-diag keeps a few reports a day from one address, and many phones can
// share one address.
import { HttpError, ok } from './http.js';
import { NEW_OP, PAGE, bad, change, newTok, opOf, stmt, textOf } from './db.js';
import { parseDetail } from './users.js';
import { DAY } from '../../src/config.js';
import { istDate } from '../../src/util.js';

const VIEWS = ['new', 'all', 'fixed', 'ignored'];
const STATES = ['new', 'fixed', 'ignored'];
const HASH_RE = /^[0-9a-f]{16}$/;
export const CODE_MAX = 1000000; // a versionCode, as wa-diag takes one
export const NOTE_MAX = 200;
export const COUNT_MAX = 10000; // a tab counts this many and says "10,000+" past it
const SAMPLES_SHOWN = 50;
const DAYS_SHOWN = 30;
const CODES_SHOWN = 50;

const COLS = 'g.hash, g.kind, g.type, g.top, g.first_at, g.last_at, g.total, g.first_code, g.last_code, g.state, g.fixed_in, g.back, g.note';
// the versionCodes a group came from (crash_hits keeps 90 days), the newest first
const CODES = `(SELECT json_group_array(code) FROM (SELECT DISTINCT code FROM crash_hits WHERE hash = g.hash ORDER BY code DESC LIMIT 8)) AS codes`;

// The list comes in two parts, so that no read grows with the whole table: first the groups with
// reports in the last 7 days (crash_hits through its day index), the most first; then every other
// one, the last seen first (one state at a time, through the index on state and last_at). Its
// cursor: "w<n>" (n groups of the first part shown), "b" (the second part from its start) or
// "t<last_at>.<hash>" (the last group of the second part shown).
const CURSOR_RE = /^(?:w([0-9]{1,6})|(b)|t([0-9]{1,16})\.([0-9a-f]{16}))$/;

function cursorOf(v) {
  if (v === null || v === undefined || v === '') return { w: 0 };
  const m = CURSOR_RE.exec(v);
  if (!m) throw bad('cursor', 'Reload the page.');
  if (m[1] !== undefined) return { w: Number(m[1]) };
  if (m[2] !== undefined) return { t: Number.MAX_SAFE_INTEGER, hash: '' };
  return { t: Number(m[3]), hash: m[4] };
}

// ?1 the first day of the 7, ?2 how many to skip, ?3 the state
const WEEK = (view) => `SELECT ${COLS}, w.n AS week, ${CODES}
  FROM (SELECT hash, SUM(n) AS n FROM crash_hits WHERE day >= ?1 GROUP BY hash) w JOIN crash_groups g ON g.hash = w.hash
  WHERE ${view === 'all' ? '1' : 'g.state = ?3'} ORDER BY w.n DESC, g.last_at DESC, g.hash LIMIT ?4 OFFSET ?2`;

// ?1 the first day of the 7, ?2 last_at and ?3 hash of the last group shown, ?4 how many
const ONE_STATE = (state) => `SELECT * FROM (SELECT ${COLS}, 0 AS week, ${CODES} FROM crash_groups g
  WHERE g.state = '${state}' AND (g.last_at < ?2 OR (g.last_at = ?2 AND g.hash < ?3))
    AND NOT EXISTS (SELECT 1 FROM crash_hits h WHERE h.hash = g.hash AND h.day >= ?1)
  ORDER BY g.last_at DESC, g.hash DESC LIMIT ?4)`;
const OLDER = (view) => `${(view === 'all' ? STATES : [view]).map(ONE_STATE).join(' UNION ALL ')} ORDER BY last_at DESC, hash DESC LIMIT ?4`;

const COUNTS = `SELECT ${STATES.map((s) => `(SELECT COUNT(*) FROM (SELECT 1 FROM crash_groups WHERE state = '${s}' LIMIT ${COUNT_MAX + 1})) AS n_${s}`).join(', ')}`;

function codesOf(t) {
  try {
    const v = JSON.parse(t);
    return Array.isArray(v) ? v.filter((x) => Number.isSafeInteger(x)) : [];
  } catch {
    return [];
  }
}

const groupOf = (g) => ({ ...g, back: g.back === 1, codes: codesOf(g.codes) });

function hashOf(v) {
  if (typeof v !== 'string' || !HASH_RE.test(v)) throw bad('hash', 'No such crash.');
  return v;
}

const none = () => new HttpError(404, 'none', { msg: 'No such crash: a group goes 180 days after its last report.' });
const isOff = (e) => /no such table: crash_/i.test(String(e && e.message ? e.message : e));
const off = () => new HttpError(503, 'off', { msg: 'The crash server is not set up yet.' });
const reads = (read) => async (cx) => {
  if (!cx.env.DIAG) return ok({ off: true });
  try {
    return await read(cx, cx.env.DIAG);
  } catch (e) {
    if (isOff(e)) return ok({ off: true });
    throw e;
  }
};

// GET crashes?view=new|all|fixed|ignored&after= -> {list: [{hash, kind, type, top, first_at, last_at,
//   total, first_code, last_code, state, fixed_in, back, note, week, codes}], next, counts (on the
//   first page: {new, fixed, ignored}, each at most COUNT_MAX + 1)} or {off: true}
export const crashes = reads(async (cx, db) => {
  const s = cx.url.searchParams;
  const view = s.get('view') || 'new';
  if (!VIEWS.includes(view)) throw bad('view', 'No such list.');
  const cur = cursorOf(s.get('after'));
  const week = istDate(cx.now - 6 * DAY);
  let rows = [];
  let next = null;
  let counts;
  if (cur.w !== undefined) {
    const qs = [stmt(db, WEEK(view), [week, cur.w, view, PAGE + 1])];
    if (cur.w === 0) qs.push(db.prepare(COUNTS));
    const [a, c] = await db.batch(qs);
    if (c) counts = Object.fromEntries(STATES.map((k) => [k, c.results[0][`n_${k}`]]));
    rows = a.results.slice(0, PAGE);
    if (a.results.length > PAGE) next = `w${cur.w + PAGE}`;
  }
  if (next === null) {
    const room = PAGE - rows.length;
    const from = cur.t === undefined ? { t: Number.MAX_SAFE_INTEGER, hash: '' } : cur;
    const b = (await stmt(db, OLDER(view), [week, from.t, from.hash, room + 1]).all()).results;
    const shown = b.slice(0, room);
    rows = rows.concat(shown);
    if (b.length > room) next = shown.length ? `t${shown.at(-1).last_at}.${shown.at(-1).hash}` : 'b';
  }
  return ok({ list: rows.map(groupOf), next, ...(counts ? { counts } : {}) });
});

function linesOf(t) {
  try {
    const v = JSON.parse(t);
    return Array.isArray(v) ? v.filter((x) => typeof x === 'string') : [];
  } catch {
    return [];
  }
}

// GET crash?hash= -> {group, samples: [{id, at (the phone's clock), got, code, ver, os, api, model,
//   gfx, mem, scene, frames: [], log: [], reason}], days: [{day, n}] (the last 30 IST days with
//   reports, newest first), codes: [{code, n, first, last}] (90 days), log: [audit rows]} or {off: true}
export const crash = reads(async (cx, db) => {
  const hash = hashOf(cx.url.searchParams.get('hash'));
  const [g, samples, days, codes] = await db.batch([
    db.prepare(`SELECT ${COLS}, ${CODES} FROM crash_groups g WHERE g.hash = ?1`).bind(hash),
    db
      .prepare(`SELECT id, at, got, code, ver, os, api, model, gfx, mem, scene, frames, log, reason FROM crash_samples
        WHERE hash = ?1 ORDER BY got DESC, id DESC LIMIT ${SAMPLES_SHOWN}`)
      .bind(hash),
    db.prepare('SELECT day, SUM(n) AS n FROM crash_hits WHERE hash = ?1 AND day >= ?2 GROUP BY day ORDER BY day DESC').bind(hash, istDate(cx.now - (DAYS_SHOWN - 1) * DAY)),
    db.prepare(`SELECT code, SUM(n) AS n, MIN(day) AS first, MAX(day) AS last FROM crash_hits WHERE hash = ?1 GROUP BY code ORDER BY code DESC LIMIT ${CODES_SHOWN}`).bind(hash),
  ]);
  if (!g.results[0]) throw none();
  const log = await cx.env.DB.prepare(
    "SELECT n, at, user, action, target, detail, reason FROM admin_log WHERE target = ?1 AND action = 'crash_state' ORDER BY n DESC LIMIT 20",
  )
    .bind(hash)
    .all();
  return ok({
    group: groupOf(g.results[0]),
    samples: samples.results.map((x) => ({ ...x, frames: linesOf(x.frames), log: linesOf(x.log) })),
    days: days.results,
    codes: codes.results,
    log: log.results.map((x) => ({ ...x, detail: parseDetail(x.detail) })),
  });
});

// POST crash/state {hash, state: new|fixed|ignored, fixed_in (FIXED: the versionCode with the fix),
//   note (optional, at most 200; left out: the note stays), op} -> {again, state, fixed_in, note}
// Two databases, so no one transaction: the crash database's update first (setting the same values
// again changes nothing), then the audit row through change() (the op's gate, no other statement). An
// op already in the audit log is a retry of a change that was made: nothing is sent to DIAG again (a
// newer change by another admin stays). A retry after a lost answer between the two writes finds no
// audit row, updates again and writes it.
export async function setCrashState(cx) {
  const b = cx.body;
  const hash = hashOf(b.hash);
  if (!STATES.includes(b.state)) throw bad('state', 'NEW, FIXED or IGNORED.');
  const fixed = b.state === 'fixed';
  if (fixed && !(Number.isSafeInteger(b.fixed_in) && b.fixed_in >= 1 && b.fixed_in <= CODE_MAX)) {
    throw bad('fixed_in', 'The versionCode with the fix: a whole number from 1 to 10,00,000.');
  }
  const op = opOf(b);
  const typed = b.note === undefined ? undefined : textOf(b.note, 'note', 0, NOTE_MAX);
  const diag = cx.env.DIAG;
  if (!diag) throw off();
  const db = cx.env.DB;
  const seen = await db.prepare('SELECT action, target FROM admin_log WHERE op = ?1').bind(op).first();
  if (seen && (seen.action !== 'crash_state' || seen.target !== hash)) throw new HttpError(409, 'op', { msg: 'Reload the page and try again.' });
  const g = await diag
    .prepare('SELECT state, fixed_in, note, back, kind, type FROM crash_groups WHERE hash = ?1')
    .bind(hash)
    .first()
    .catch((e) => {
      throw isOff(e) ? off() : e;
    });
  if (!g) throw none();
  if (seen) return ok({ again: true, state: g.state, fixed_in: g.fixed_in, note: g.note });
  const note = typed === undefined ? g.note : typed;
  const fixedIn = fixed ? b.fixed_in : 0;
  await diag.prepare('UPDATE crash_groups SET state = ?2, fixed_in = ?3, note = ?4, back = 0 WHERE hash = ?1').bind(hash, b.state, fixedIn, note).run();
  const tok = newTok();
  // ?5 hash, ?6 detail
  const detail = JSON.stringify({
    crash: g.type || g.kind,
    state: { before: g.state, after: b.state },
    ...(fixed ? { fixed_in: fixedIn } : {}),
    ...(g.back === 1 ? { back_again: true } : {}),
    ...(note !== g.note ? { note: { before: g.note, after: note } } : {}),
  });
  const P = [op, tok, cx.now, cx.session.user, hash, detail];
  const res = await change(
    db,
    [stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) SELECT ?3, ?4, 'crash_state', ?5, ?6, '', ?1, ?2 WHERE ${NEW_OP}`, P)],
    op, tok, 'crash_state', hash,
  );
  if (res.state === 'no') throw new HttpError(409, 'op', { msg: 'Reload the page and try again.' });
  return ok({ again: res.state === 'again', state: b.state, fixed_in: fixedIn, note });
}
