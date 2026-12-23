// WHAT THE WATCH REMEMBERS of a check from one look to the next (the table checks), in its own database WATCH, the only
// one it ever writes.
import { istDay } from '../../src/util.js';

// (ok_n counts the good looks since the last bad one; before the first look there was none)
const START = { state: '', kind: '', since: 0, bad_n: 0, bad_kind: '', bad_since: 0, ok_n: 1, dark: 0, keep: '{}' };

/**
 * The row of a check after a look (r: say.js; was: its row before, or nothing). A look that could not tell leaves the
 * count of bad ones as it is: bad, cannot tell, bad is twice in a row; and what the check kept stays kept.
 */
export function next(id, was, r, now) {
  const p = was ?? START;
  const row = { id, state: r.state, kind: r.kind, at: now, since: p.state === r.state && p.kind === r.kind ? p.since : now, ms: r.ms ?? null, n: JSON.stringify(r.n), keep: r.keep ? JSON.stringify(r.keep) : p.keep };
  if (r.state === 'unknown') return { ...row, bad_n: p.bad_n, bad_kind: p.bad_kind, bad_since: p.bad_since, ok_n: p.ok_n, dark: p.dark || now };
  if (r.state !== 'bad') return { ...row, bad_n: 0, bad_kind: '', bad_since: 0, ok_n: p.ok_n + 1, dark: 0 };
  const same = p.bad_n > 0 && p.bad_kind === r.kind;
  return { ...row, bad_n: p.bad_n + 1, bad_kind: r.kind, bad_since: same ? p.bad_since : now, ok_n: 0, dark: 0 };
}

const COLUMNS = ['id', 'state', 'kind', 'at', 'since', 'bad_n', 'bad_kind', 'bad_since', 'ok_n', 'dark', 'ms', 'n', 'keep'];
const from = (columns) => columns.map((c) => `json_extract(value, '$.${c}')`).join(', ');
const over = (columns) => columns.map((c) => `${c} = excluded.${c}`).join(', ');

/** The statement that keeps these rows (one for all of them: D1 counts calls). */
export const keepRows = (db, rows) => db.prepare(`INSERT INTO checks (${COLUMNS.join(', ')}) SELECT ${from(COLUMNS)} FROM json_each(?1) WHERE true
  ON CONFLICT (id) DO UPDATE SET ${over(COLUMNS.slice(1))}`).bind(JSON.stringify(rows));

/** ... and the one that adds what the addresses answered to the day's sums (only looks that asked one). */
export const keepSpeeds = (db, rows, now) => db.prepare(`INSERT INTO speeds (day, id, looks, bad, ms_n, ms_sum, ms_max)
  SELECT ?2, json_extract(value, '$.id'), 1, json_extract(value, '$.bad'), json_extract(value, '$.ms') IS NOT NULL,
    COALESCE(json_extract(value, '$.ms'), 0), COALESCE(json_extract(value, '$.ms'), 0) FROM json_each(?1) WHERE true
  ON CONFLICT (day, id) DO UPDATE SET looks = looks + 1, bad = bad + excluded.bad, ms_n = ms_n + excluded.ms_n,
    ms_sum = ms_sum + excluded.ms_sum, ms_max = MAX(ms_max, excluded.ms_max)`)
  .bind(JSON.stringify(rows.map((r) => ({ id: r.id, bad: r.state === 'bad' ? 1 : 0, ms: r.ms }))), istDay(now));

/**
 * The statement a run takes its turn with: one row; none when a run less than `apart` ms away has it. Cloudflare can begin
 * a run twice, and after a silence all that waited at once: only the first of them looks, counts and writes to the owner.
 */
export const takeTurn = (db, now, apart) => db.prepare(`INSERT INTO marks (k, v, at) VALUES ('turn', '1', ?1)
  ON CONFLICT (k) DO UPDATE SET at = excluded.at WHERE ABS(marks.at - excluded.at) >= ?2 RETURNING at`).bind(now, apart);

/** The statements that forget checks a new version no longer has: whoever reads their rows would see them as they were for good. */
export const forget = (db, ids, now) => [
  db.prepare('DELETE FROM checks WHERE id IN (SELECT value FROM json_each(?1))').bind(JSON.stringify(ids)),
  db.prepare('UPDATE troubles SET over = ?2, heard = 0 WHERE over = 0 AND id IN (SELECT value FROM json_each(?1))').bind(JSON.stringify(ids), now),
];

/** A single fact (the table marks). */
export const keepMark = (db, k, v, now) => db.prepare('INSERT INTO marks (k, v, at) VALUES (?1, ?2, ?3) ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at')
  .bind(k, JSON.stringify(v), now);
