// The panel's database helpers: statements, the guarded change, input checks, paging cursors.
//
// A GUARDED CHANGE is one D1 batch (one transaction). Its first statement writes the audit row
// (admin_log) only when the change may happen (the money is there, the withdrawal is still waiting,
// ...) and its op is new; it stamps the row with a token of this batch. Every other statement runs
// only where that row with that token exists (GATED). So the change, its ledger rows and its audit
// row are written together or not at all, and the same op sent again (a double tap, a retry, a
// second admin's stale form) finds its row and changes nothing.
// Parameters of every guarded batch: ?1 op, ?2 tok, ?3 now, ?4 the admin; the rest per action.
import { HttpError } from './http.js';
import { cleanText, randomHex } from '../../src/util.js';

export const GATED = 'EXISTS (SELECT 1 FROM admin_log WHERE op = ?1 AND tok = ?2)';
export const NEW_OP = 'NOT EXISTS (SELECT 1 FROM admin_log WHERE op = ?1)';

// The account a player's coins are in now, as SQL (pid: a parameter or a subquery of parameters,
// never a column of an outer query): the account itself, or for an account a recovery closed
// (closed = 1, moved_to set) the end of its moved_to chain (a phone that recovered onto another
// one, and that one again: at most 8 hops). NULL when the chain ends at an account that is gone.
// A blocked account (closed = 1, moved_to '') is its own home. A rejected withdrawal's coins go here.
export const HOME = (pid) => `(WITH RECURSIVE hop(id, nxt, n) AS (
    SELECT id, CASE WHEN closed = 1 AND moved_to != '' THEN moved_to END, 0 FROM accounts WHERE id = ${pid}
    UNION ALL
    SELECT a.id, CASE WHEN a.closed = 1 AND a.moved_to != '' THEN a.moved_to END, hop.n + 1 FROM hop JOIN accounts a ON a.id = hop.nxt
      WHERE hop.n < 8)
  SELECT id FROM hop WHERE nxt IS NULL)`;

// A typed start of an account id (2 to 32 hex) as an index range [lo, hi) on an id column: LIKE
// cannot use the index (it ignores case), a range can.
export const HEX_RE = /^[0-9a-fA-F]{2,32}$/;
export const idRange = (t) => [t.toLowerCase(), `${t.toLowerCase()}g`];

export const bad = (field, msg) => new HttpError(400, 'bad', { field, msg });

// Paise as rupees the way the panel shows prices: 1050 -> "10.50".
export const inrOf = (paise) => `${Math.floor(paise / 100)}.${String(paise % 100).padStart(2, '0')}`;

// A statement bound to the first N of `params`, N being the highest ?N its SQL uses (D1 wants
// exactly as many as it uses).
export function stmt(db, sql, params) {
  let n = 0;
  for (const m of sql.matchAll(/\?(\d+)/g)) n = Math.max(n, Number(m[1]));
  return db.prepare(sql).bind(...params.slice(0, n));
}

const OP_RE = /^[A-Za-z0-9_-]{16,64}$/;

// The panel's token for one change (the page makes a new one for each form it shows).
export function opOf(b) {
  if (typeof b.op !== 'string' || !OP_RE.test(b.op)) throw bad('op', 'Reload the page and try again.');
  return b.op;
}

// Runs a guarded change: statements (the first one the audit gate), then reads the op's row.
// Returns {state: 'done' | 'again' | 'no', r}: done = this call made it; again = the same op made
// it before (nothing happened now); no = the gate refused (nothing happened).
export async function change(db, statements, op, tok, action, target) {
  const r = await db.batch([...statements, db.prepare('SELECT tok, action, target FROM admin_log WHERE op = ?1').bind(op)]);
  const row = r.at(-1).results[0];
  if (!row) return { state: 'no', r };
  if (row.tok === tok) return { state: 'done', r };
  if (row.action !== action || row.target !== target) throw new HttpError(409, 'op', { msg: 'Reload the page and try again.' });
  return { state: 'again', r };
}

export const newTok = () => randomHex(16);

// A reason or note typed in the panel: one line, trimmed, min..max characters.
export function textOf(v, field, min, max) {
  if (v === undefined && min === 0) return '';
  const t = cleanText(v, min, max);
  if (t === null) {
    throw bad(field, min > 0 ? `Write the ${field}: 1 to ${max} characters, one line.` : `The ${field}: at most ${max} characters, one line.`);
  }
  return t;
}

export function amountOf(v, max) {
  if (!Number.isSafeInteger(v) || v < 1 || v > max) throw bad('amount', `The amount: a whole number from 1 to ${max}.`);
  return v;
}

// Paging: a list asks for LIMIT + 1 rows; the extra one says there is more.
export const PAGE = 50;

export function page(rows, cursorOf) {
  const more = rows.length > PAGE;
  const list = more ? rows.slice(0, PAGE) : rows;
  return { list, next: more ? cursorOf(list.at(-1)) : null };
}

// Cursors: "<number>" or "<number>.<key>" (key: hex or an id of ours).
const CURSOR_RE = /^(-?[0-9]{1,16})(?:\.([0-9A-Za-z]{1,40}))?$/;

export function cursorOf(v, withKey) {
  if (v === null || v === undefined || v === '') return null;
  const m = CURSOR_RE.exec(v);
  if (!m || (withKey && m[2] === undefined) || (!withKey && m[2] !== undefined) || !Number.isSafeInteger(Number(m[1]))) {
    throw bad('cursor', 'Reload the page.');
  }
  return { n: Number(m[1]), key: m[2] ?? '' };
}

export const ID_RE = /^[0-9a-f]{32}$/;
export const TID_RE = /^[0-9a-f]{16}$/;
export const WID_RE = /^WD[0-9A-F]{16}$/;
// A withdrawal's UPI ID as the panel shows it (w: the SQL name of a withdrawals row): NULL while a
// request made with the automatic return on (auto_return 1) waits unclaimed. Its player can still
// cancel it and the cron can still return it, so it must not be paid: the panel shows where to pay
// only once an admin CLAIMed it (withdrawals.js claim, whose answer carries it).
export const UPI_SHOWN = (w) => `CASE WHEN ${w}.state = 'requested' AND ${w}.auto_return = 1 AND ${w}.claimed_at = 0 THEN NULL ELSE ${w}.upi END`;
export const OID_RE = /^WA[0-9A-F]{24}$/;
// A UPI ID as the AUDIT LOG keeps it (money v3 B8; x: its SQL): the first 2 characters, "***@" and
// the bank's handle ("pl***@okaxis"), so the log is no second copy of where a player is paid. The
// withdrawal keeps the whole ID (the owner pays to it); '' stays ''.
export const UPI_MASKED = (x) => `CASE WHEN ${x} = '' THEN '' WHEN instr(${x}, '@') > 0
  THEN substr(${x}, 1, 2) || '***@' || substr(${x}, instr(${x}, '@') + 1) ELSE substr(${x}, 1, 2) || '***' END`;
