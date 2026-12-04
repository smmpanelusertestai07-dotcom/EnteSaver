// Accounts: status, hello (creates the account; daily coins), me, the lobby poll, recovery, buy.
import {
  API_VERSION,
  DAILY_COINS,
  FEES,
  IP_SALT,
  LEDGER_SHOWN,
  MAX_ACCOUNTS,
  NEW_ACCOUNTS_PER_IP,
  PK_MAX,
  START_COINS,
  testMode,
} from './config.js';
import { ACCOUNT_SQL, authHeaders, authenticate, keyFor, readAccount, signedText, take, verifySig } from './auth.js';
import { invitesStatement, card } from './challenges.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { isDue, settleActive, settleTid } from './settle.js';
import { cleanText, isInt, istDate, istDay, newRecoveryCode, randomHex, recoveryLetters, sha256Hex } from './util.js';

// GET /v1/status (no auth, no database).
export function status(cx) {
  return ok({ v: API_VERSION, test_mode: testMode(cx.env), fees: FEES }, cx.now);
}

// POST /v1/hello {pk, name, ver} -> {id, coins, fresh, recovery, daily}: signed with the key in
// the body (the id must be the start of its hash); creates the account on first sight.
export async function hello(cx) {
  const b = parseJson(cx.raw);
  const name = cleanText(b.name, 1, 16);
  // ver: the game's version name ("1.11.1") or code (28)
  const ver = b.ver === undefined ? '' : isInt(b.ver, 0, 1e9) ? String(b.ver) : cleanText(b.ver, 0, 24);
  if (typeof b.pk !== 'string' || b.pk.length > PK_MAX || name === null || ver === null) throw bad();
  const h = authHeaders(cx.req);
  const id = (await sha256Hex(b.pk)).slice(0, 32);
  if (id !== h.id) throw new HttpError(401, 'sig');
  const acct = await readAccount(cx.env, id);
  if (acct && acct.pk !== b.pk) throw new HttpError(401, 'sig'); // (a 128-bit id collision)
  const key = await keyFor(id, b.pk);
  if (!key) throw bad(); // not an RSA-2048 public key in the game's PEM form
  if (!(await verifySig(key, signedText(cx, h.tsText), h.sig))) throw new HttpError(401, 'sig');
  if (!acct) return createAccount(cx, h, b.pk, name, ver);

  await take(cx, h, acct);
  const db = cx.env.DB;
  const now = cx.now;
  const daily = testMode(cx.env) ? DAILY_COINS : 0;
  const op = randomHex(16);
  const r = await db.batch([
    db.prepare('UPDATE accounts SET name = ?2, ver = ?3 WHERE id = ?1').bind(id, name, ver),
    // the first hello of an IST day: the daily coins (guarded: once a day, even for two at once)
    db
      .prepare('UPDATE accounts SET coins = coins + ?2, daily_day = ?3, op = ?4 WHERE id = ?1 AND closed = 0 AND daily_day < ?3 AND ?2 > 0')
      .bind(id, daily, istDay(now), op),
    db
      .prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, ?2, 'daily', '', ?3, coins FROM accounts WHERE id = ?1 AND op = ?4`)
      .bind(id, daily, now, op),
    db.prepare('SELECT coins FROM accounts WHERE id = ?1').bind(id),
  ]);
  return ok({ id, coins: r[3].results[0].coins, fresh: false, recovery: '', daily: r[1].meta.changes === 1 ? daily : 0 }, now);
}

// The first hello of an id: START_COINS (test mode), a one-time recovery code (only its hash is
// kept), at most NEW_ACCOUNTS_PER_IP new accounts per IP and IST day (the IP is kept only as a
// salted hash with the day). The creation day's daily coins are the start coins.
function maxAccounts(env) {
  const v = Number(env.MAX_ACCOUNTS);
  return Number.isSafeInteger(v) && v > 0 ? v : MAX_ACCOUNTS;
}

async function createAccount(cx, h, pk, name, ver) {
  const db = cx.env.DB;
  const now = cx.now;
  const ip = cx.req.headers.get('cf-connecting-ip') || 'none';
  const ipHash = await sha256Hex(`${ip}|${istDate(now)}|${IP_SALT}`);
  const recovery = newRecoveryCode();
  const recHash = await sha256Hex(recovery.replaceAll('-', ''));
  const coins = testMode(cx.env) ? START_COINS : 0;
  const cap = maxAccounts(cx.env);
  const full = await db.prepare('SELECT COUNT(*) AS n FROM accounts').first();
  if (full.n >= cap) throw new HttpError(403, 'server_full');
  const op = randomHex(16);
  let r;
  try {
    r = await db.batch([
      db
        .prepare(`INSERT INTO ip_days (h, day, n, op) VALUES (?1, ?2, 1, ?3)
          ON CONFLICT (h) DO UPDATE SET n = n + 1, op = excluded.op WHERE ip_days.n < ?4`)
        .bind(ipHash, istDay(now), op, NEW_ACCOUNTS_PER_IP),
      db
        .prepare(`INSERT INTO accounts (id, pk, name, ver, coins, last_ts, rate_win, rate_n, created, seen, daily_day, rec_hash, op)
          SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7, 1, ?7, ?7, ?8, ?9, ?10 WHERE EXISTS (SELECT 1 FROM ip_days WHERE h = ?11 AND op = ?10)
            AND (SELECT COUNT(*) FROM accounts) < ?12`)
        .bind(h.id, pk, name, ver, coins, h.ts, now, istDay(now), recHash, op, ipHash, cap),
      db
        .prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, coins, 'start', '', created, coins FROM accounts
          WHERE id = ?1 AND op = ?2 AND coins > 0`)
        .bind(h.id, op),
    ]);
  } catch (e) {
    // the same new id said hello twice at once: the other call made the account (nothing of this
    // batch was written); the client repeats this call with a newer ts
    const again = await db.prepare('SELECT last_ts FROM accounts WHERE id = ?1').bind(h.id).first();
    if (again) throw new HttpError(409, 'ts', { last: again.last_ts });
    throw e;
  }
  if (r[1].meta.changes !== 1) {
    const n = await db.prepare('SELECT COUNT(*) AS n FROM accounts').first();
    throw n.n >= cap ? new HttpError(403, 'server_full') : new HttpError(429, 'accounts');
  }
  return ok({ id: h.id, coins, fresh: true, recovery, daily: 0 }, now);
}

const LEDGER_SQL = 'SELECT d, kind, ref, at, bal FROM ledger WHERE pid = ?1 ORDER BY n DESC LIMIT ?2';

// GET /v1/me -> {id, coins, paid_coins, active, ledger (newest 20)}
export async function me(cx) {
  const acct = await settleActive(cx.env, await authenticate(cx), cx.now);
  const db = cx.env.DB;
  const [a, l] = await db.batch([db.prepare(ACCOUNT_SQL).bind(acct.id), db.prepare(LEDGER_SQL).bind(acct.id, LEDGER_SHOWN)]);
  const s = a.results[0];
  return ok({ id: s.id, coins: s.coins, win_coins: s.win_coins, paid_coins: s.paid_coins, active: s.active || '', ledger: l.results }, cx.now);
}

const MS_RE = /^[0-9]{1,16}$/;

// GET /v1/lobby?since=<ms> -> {coins, active, invites (max 5, newest first)}: the lobby's poll.
export async function lobby(cx) {
  const s = cx.url.searchParams.get('since');
  if (s !== null && !(MS_RE.test(s) && Number.isSafeInteger(Number(s)))) throw bad();
  const since = s === null ? 0 : Number(s);
  const acct = await settleActive(cx.env, await authenticate(cx), cx.now);
  const db = cx.env.DB;
  const [a, inv] = await db.batch([db.prepare(ACCOUNT_SQL).bind(acct.id), invitesStatement(db, acct.id, since, cx.now)]);
  const mine = a.results[0];
  return ok({ coins: mine.coins, win_coins: mine.win_coins, active: mine.active || '', invites: inv.results.map((c) => card(c)) }, cx.now);
}

// POST /v1/recover {code} -> {coins}: moves the coins of the account the code belongs to onto
// the caller's account and closes that one; a code works once. 404 "code" (no such code),
// 409 "self" (the caller's own code), 409 "busy" (that account is in a live challenge).
export async function recover(cx) {
  const letters = recoveryLetters(parseJson(cx.raw).code);
  if (!letters) throw bad();
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const hash = await sha256Hex(letters);
  const OLD_SQL = `SELECT a.id, e.tid AS active, c.state, c.deadline, c.first_report FROM accounts a
    LEFT JOIN entries e ON e.pid = a.id AND e.st IN ('paid', 'in') LEFT JOIN challenges c ON c.tid = e.tid
    WHERE a.rec_hash = ?1 AND a.closed = 0`;
  let old = await db.prepare(OLD_SQL).bind(hash).first();
  if (!old) throw new HttpError(404, 'code');
  if (old.id === acct.id) throw new HttpError(409, 'self');
  if (old.active && isDue(old.state, old.deadline, old.first_report, cx.now)) {
    await settleTid(cx.env, old.active, cx.now);
    old = (await db.prepare(OLD_SQL).bind(hash).first()) || old;
  }
  if (old.active) throw new HttpError(409, 'busy');

  const op = randomHex(16);
  const now = cx.now;
  const moved = 'EXISTS (SELECT 1 FROM accounts WHERE id = ?1 AND op = ?2)';
  // ?1 the old account, ?2 op, ?3 the caller, ?4 now, ?5 the code's hash
  const r = await db.batch([
    db
      .prepare(`UPDATE accounts SET closed = 1, closed_at = ?4, moved_to = ?3, rec_hash = NULL, op = ?2
        WHERE id = ?1 AND rec_hash = ?5 AND closed = 0 AND id != ?3
          AND NOT EXISTS (SELECT 1 FROM entries WHERE pid = ?1 AND st IN ('paid', 'in'))
          AND EXISTS (SELECT 1 FROM accounts m WHERE m.id = ?3 AND m.closed = 0)`)
      .bind(old.id, op, acct.id, now, hash),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT o.coins FROM accounts o WHERE o.id = ?1),
          paid_coins = paid_coins + (SELECT o.paid_coins FROM accounts o WHERE o.id = ?1),
          win_coins = win_coins + (SELECT o.win_coins FROM accounts o WHERE o.id = ?1)
        WHERE id = ?3 AND ${moved}`)
      .bind(old.id, op, acct.id),
    db
      .prepare(`INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal)
        SELECT m.id, o.coins, o.paid_coins, o.win_coins, 'recover_in', o.id, ?4, m.coins FROM accounts o, accounts m
        WHERE o.id = ?1 AND o.op = ?2 AND m.id = ?3`)
      .bind(old.id, op, acct.id, now),
    db
      .prepare(`INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal)
        SELECT id, -coins, -paid_coins, -win_coins, 'recover_out', ?3, ?4, 0 FROM accounts WHERE id = ?1 AND op = ?2`)
      .bind(old.id, op, acct.id, now),
    db.prepare('UPDATE accounts SET coins = 0, paid_coins = 0, win_coins = 0 WHERE id = ?1 AND op = ?2').bind(old.id, op),
    db.prepare('SELECT coins FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  if (r[0].meta.changes !== 1) {
    const again = await db.prepare(OLD_SQL).bind(hash).first();
    if (!again) throw new HttpError(404, 'code'); // used meanwhile
    if (again.active) throw new HttpError(409, 'busy');
    throw new HttpError(409, 'state');
  }
  return ok({ coins: r[5].results[0].coins }, now);
}
