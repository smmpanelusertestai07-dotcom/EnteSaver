// Logging in, sessions and the login guard (SERVER.txt ADMIN PANEL, SECURITY).
//
// - A session is 32 random bytes in the cookie "__Host-wa_admin" (Secure, HttpOnly,
//   SameSite=Strict, Path=/); only its SHA-256 is stored. It ends 12 h after the login, after 2 h
//   without a call, at LOG OUT / LOG OUT EVERYWHERE, and when the password changes (a session made
//   before the password's last change is void, so the make_admin tool's reset ends them too).
// - THE GUARD. Every password check (a login, step 1 of a password change) is written down BEFORE
//   the password is checked, as a row of admin_fails (the IP as a keyed hash), by one batch that
//   writes it only while no lock is set, the IP has fewer than 5 rows within 15 minutes and fewer
//   than 30 rows exist within the hour. D1 runs one batch at a time, so however many requests come
//   at once, no more checks than that ever run; a request that finds no room is answered 429
//   without the password being checked. A wrong password leaves its row (a failure, kept an hour):
//   the 5th from one IP within 15 minutes locks that IP for 15 minutes, the 30th within the hour
//   locks every login for 15 minutes, and logins stay refused while 30 are within the hour. A right
//   password deletes its row and the IP's other failures and lock.
// - The guard belongs to the secret path: its rows and locks carry a tag of ADMIN_PATH, so a new
//   ADMIN_PATH (the answer to a leaked one) starts it afresh and ends a lockout at once.
// - "No such user" and "wrong password" get the same answer after the same work (a derivation with
//   a stand-in salt, the same writes).
import { HttpError, ok } from './http.js';
import { stmt } from './db.js';
import { ITER, NAME_RE, PW_MAX, derive, makeHash, passwordProblem, sameHex, usable } from './password.js';
import { MINUTE } from '../../src/config.js';
import { sha256Hex, toHex, utf8 } from '../../src/util.js';

const HOUR = 60 * MINUTE;
export const COOKIE = '__Host-wa_admin';
export const SESSION_MAX = 12 * HOUR;
export const IDLE_MAX = 2 * HOUR;
export const SEEN_STEP = MINUTE; // a session's `seen` is written at most once a minute
export const REAUTH_MAX = 5 * MINUTE; // a password change: the old password typed within this
export const SESSIONS_PER_USER = 10;
export const FAIL_IP_MAX = 5;
export const FAIL_IP_WINDOW = 15 * MINUTE;
export const FAIL_ALL_MAX = 30;
export const FAIL_ALL_WINDOW = HOUR;
export const LOCK = 15 * MINUTE;

const TOKEN_RE = /^[A-Za-z0-9_-]{43}$/;
const STAND_IN_SALT = '00000000000000000000000000000000';
const STAND_IN_HASH = '0'.repeat(64);

function newToken() {
  const b = new Uint8Array(32);
  crypto.getRandomValues(b);
  let s = '';
  for (const x of b) s += String.fromCharCode(x);
  return btoa(s).replaceAll('+', '-').replaceAll('/', '_').replace(/=+$/, '');
}

export const setCookie = (token) => `${COOKIE}=${token}; Path=/; Secure; HttpOnly; SameSite=Strict; Max-Age=${SESSION_MAX / 1000}`;
export const clearCookie = () => `${COOKIE}=; Path=/; Secure; HttpOnly; SameSite=Strict; Max-Age=0`;

function tokenOf(req) {
  const c = req.headers.get('cookie');
  if (!c || c.length > 8192) return null;
  for (const part of c.split(';')) {
    const eq = part.indexOf('=');
    if (eq > 0 && part.slice(0, eq).trim() === COOKIE) {
      const v = part.slice(eq + 1).trim();
      return TOKEN_RE.test(v) ? v : null;
    }
  }
  return null;
}

// The guard's keys for this request, all HMAC-SHA256 under the secret path (not reversible by
// trying every IP, and telling nothing about the path): ip = the IP as a keyed hash (sessions keep
// it); ep = the tag of the path itself; key = ep + ip, the IP's rows and lock under this path. A
// path's rows sort together (ep <= key < ep + "g": the keys are hex), so its count is a range of
// the index.
const pathKeys = new Map();

async function guardOf(cx) {
  const secret = cx.secret;
  let p = pathKeys.get(secret);
  if (!p) {
    const key = await crypto.subtle.importKey('raw', utf8(secret), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    p = { key, ep: toHex(await crypto.subtle.sign('HMAC', key, utf8('wa-admin/guard/v1'))).slice(0, 16) };
    pathKeys.clear();
    pathKeys.set(secret, p);
  }
  const ip = cx.req.headers.get('cf-connecting-ip') || 'none';
  const hash = toHex(await crypto.subtle.sign('HMAC', p.key, utf8(`wa-admin/ip/v1|${ip}`))).slice(0, 32);
  return { ip: hash, ep: p.ep, key: p.ep + hash };
}

// The browser and system in a few words (the sessions list), never the whole user agent.
export function agentOf(ua) {
  const s = String(ua || '').slice(0, 512);
  const os = /Android/.test(s) ? 'Android' : /iPhone|iPad|iPod/.test(s) ? 'iPhone' : /Windows/.test(s) ? 'Windows'
    : /Mac OS X|Macintosh/.test(s) ? 'Mac' : /CrOS/.test(s) ? 'ChromeOS' : /Linux/.test(s) ? 'Linux' : 'another system';
  const br = /Edg\//.test(s) ? 'Edge' : /OPR\/|Opera/.test(s) ? 'Opera' : /SamsungBrowser/.test(s) ? 'Samsung Internet'
    : /Firefox\//.test(s) ? 'Firefox' : /Chrome\//.test(s) ? 'Chrome' : /Safari\//.test(s) ? 'Safari' : 'A browser';
  return `${br} on ${os}`;
}

// The parameters of the guard's statements: ?1 now, ?2 key, ?3 ep, ?4 the end of ep's range, ?5 the
// global window, ?6 the IP's window, ?7 the IP's limit, ?8 the global limit, ?9 the lock, ?10 and
// ?11 the IP's and the global limit less one (the offset of the row whose age frees a place).
const guardParams = (now, g) => [now, g.key, g.ep, `${g.ep}g`, FAIL_ALL_WINDOW, FAIL_IP_WINDOW, FAIL_IP_MAX, FAIL_ALL_MAX, LOCK, FAIL_IP_MAX - 1, FAIL_ALL_MAX - 1];
const IP_ROWS = 'FROM admin_fails WHERE ip = ?2 AND at > ?1 - ?6';
const PATH_ROWS = 'FROM admin_fails WHERE ip >= ?3 AND ip < ?4 AND at > ?1 - ?5';
const LOCKS = "FROM admin_locks WHERE k IN ('ip:' || ?2, 'all:' || ?3) AND until > ?1";
// When a refused check could run: the end of a lock, or when the row that fills the IP's or the
// path's limit leaves its window, whichever is last.
const FREE_AT = `SELECT MAX(t) AS until FROM (SELECT until AS t ${LOCKS}
  UNION ALL SELECT at + ?6 FROM (SELECT at ${IP_ROWS} ORDER BY at DESC LIMIT 1 OFFSET ?10)
  UNION ALL SELECT at + ?5 FROM (SELECT at ${PATH_ROWS} ORDER BY at DESC LIMIT 1 OFFSET ?11))`;

// Reserves one password check: writes its admin_fails row (the rows older than an hour and the
// ended locks dropped first) only where the guard has room, all in one batch. Throws 429 "slow"
// {wait: the seconds until a check could run} when there is none: then nothing is checked.
async function reserve(cx, g) {
  const db = cx.env.DB;
  const P = guardParams(cx.now, g);
  const r = await db.batch([
    stmt(db, 'DELETE FROM admin_fails WHERE at <= ?1 - ?5', P),
    stmt(db, 'DELETE FROM admin_locks WHERE until <= ?1', P),
    stmt(db, `INSERT INTO admin_fails (at, ip) SELECT ?1, ?2
      WHERE NOT EXISTS (SELECT 1 ${LOCKS}) AND (SELECT COUNT(*) ${IP_ROWS}) < ?7 AND (SELECT COUNT(*) ${PATH_ROWS}) < ?8
      RETURNING n`, P),
    stmt(db, FREE_AT, P),
  ]);
  if (r[2].results.length === 1) return;
  const until = r[3].results[0]?.until ?? cx.now + LOCK;
  throw new HttpError(429, 'slow', { wait: Math.max(1, Math.ceil((until - cx.now) / 1000)) });
}

// A wrong password: its row stays (a failure); the locks are set where a limit is reached.
async function failed(cx, g) {
  const db = cx.env.DB;
  const P = guardParams(cx.now, g);
  await db.batch([
    stmt(db, `INSERT INTO admin_locks (k, until) SELECT 'ip:' || ?2, ?1 + ?9 WHERE (SELECT COUNT(*) ${IP_ROWS}) >= ?7
      ON CONFLICT (k) DO UPDATE SET until = MAX(until, excluded.until)`, P),
    stmt(db, `INSERT INTO admin_locks (k, until) SELECT 'all:' || ?3, ?1 + ?9 WHERE (SELECT COUNT(*) ${PATH_ROWS}) >= ?8
      ON CONFLICT (k) DO UPDATE SET until = MAX(until, excluded.until)`, P),
  ]);
}

// A right password: the statements that delete its row and the IP's other failures and lock.
const cleared = (db, g) => [
  db.prepare('DELETE FROM admin_fails WHERE ip = ?1').bind(g.key),
  db.prepare("DELETE FROM admin_locks WHERE k = 'ip:' || ?1").bind(g.key),
];

// Checks a password for a user name: true or false after the same work either way.
async function check(cx, name, password) {
  const u = await cx.env.DB.prepare('SELECT name, salt, hash, iter FROM admin_users WHERE name = ?1').bind(name).first();
  const real = usable(u) && NAME_RE.test(name);
  const got = await derive(password, real ? u.salt : STAND_IN_SALT, real ? u.iter : ITER);
  const same = sameHex(got, real ? u.hash : STAND_IN_HASH);
  return real && same;
}

// One guarded password check: the reservation, then the check; a wrong password is counted and
// thrown as `wrong`. Returns the guard's keys when the password is right (`cleared` them).
async function guarded(cx, name, password, wrong) {
  const g = await guardOf(cx);
  await reserve(cx, g);
  if (!(await check(cx, name, password))) {
    await failed(cx, g);
    throw wrong;
  }
  return g;
}

const passwordShape = (v) => typeof v === 'string' && v.length > 0 && v.length <= PW_MAX * 2;

// A new session's statements and its cookie. ?1 id, ?2 user, ?3 now, ?4 expires, ?5 ip, ?6 agent,
// ?7 the sessions a user keeps, ?8 the idle limit
async function opened(cx, user, ip) {
  const token = newToken();
  const db = cx.env.DB;
  const P = [await sha256Hex(token), user, cx.now, cx.now + SESSION_MAX, ip, agentOf(cx.req.headers.get('user-agent')), SESSIONS_PER_USER, IDLE_MAX];
  return {
    cookie: setCookie(token),
    statements: [
      stmt(db, 'DELETE FROM admin_sessions WHERE expires <= ?3 OR seen <= ?3 - ?8', P),
      stmt(db, 'INSERT INTO admin_sessions (id, user, created, seen, expires, reauth, ip, agent) VALUES (?1, ?2, ?3, ?3, ?4, 0, ?5, ?6)', P),
      stmt(db, `DELETE FROM admin_sessions WHERE user = ?2 AND id NOT IN
        (SELECT id FROM admin_sessions WHERE user = ?2 ORDER BY created DESC, id LIMIT ?7)`, P),
    ],
    agent: P[5],
  };
}

const logRow = (db, now, user, action, target, detail) =>
  db.prepare('INSERT INTO admin_log (at, user, action, target, detail) VALUES (?1, ?2, ?3, ?4, ?5)').bind(now, user, action, target, JSON.stringify(detail));

// POST login {name, password} -> {user} and the cookie. 401 "login" (no such user or a wrong
// password, alike), 429 "slow" {wait}, 400 "bad".
export async function login(cx) {
  const b = cx.body;
  if (typeof b.name !== 'string' || b.name.length > 64 || !passwordShape(b.password)) throw new HttpError(400, 'bad');
  const name = b.name.trim().toLowerCase();
  const g = await guarded(cx, name, b.password, new HttpError(401, 'login'));
  const db = cx.env.DB;
  const s = await opened(cx, name, g.ip);
  await db.batch([...s.statements, ...cleared(db, g), logRow(db, cx.now, name, 'login', name, { agent: s.agent })]);
  return ok({ user: name }, { 'set-cookie': s.cookie });
}

// The caller's session ({id, user, created, seen, expires, reauth}) or null.
export async function sessionOf(cx) {
  const token = tokenOf(cx.req);
  if (!token) return null;
  const id = await sha256Hex(token);
  const db = cx.env.DB;
  const s = await db
    .prepare(`SELECT s.id, s.user, s.created, s.seen, s.expires, s.reauth FROM admin_sessions s JOIN admin_users u ON u.name = s.user
      WHERE s.id = ?1 AND s.expires > ?2 AND s.seen > ?2 - ?3 AND s.created >= u.changed`)
    .bind(id, cx.now, IDLE_MAX)
    .first();
  if (!s) return null;
  if (cx.now - s.seen >= SEEN_STEP) await db.prepare('UPDATE admin_sessions SET seen = ?2 WHERE id = ?1').bind(id, cx.now).run();
  return s;
}

// GET me -> {user, expires}
export const me = (cx) => ok({ user: cx.session.user, expires: cx.session.expires });

// POST logout: this session ends.
export async function logout(cx) {
  const db = cx.env.DB;
  await db.batch([db.prepare('DELETE FROM admin_sessions WHERE id = ?1').bind(cx.session.id), logRow(db, cx.now, cx.session.user, 'logout', cx.session.user, {})]);
  return ok({}, { 'set-cookie': clearCookie() });
}

// POST logout_all: every session of this admin ends (this one too).
export async function logoutAll(cx) {
  const db = cx.env.DB;
  const r = await db.batch([
    db.prepare('DELETE FROM admin_sessions WHERE user = ?1').bind(cx.session.user),
    logRow(db, cx.now, cx.session.user, 'logout_all', cx.session.user, {}),
  ]);
  return ok({ ended: r[0].meta.changes }, { 'set-cookie': clearCookie() });
}

// GET sessions -> {list: [{sid, created, seen, expires, agent, current}], fails, locked}: this admin's
// open sessions (sid: the first 16 hex of the stored hash, enough to end one), the password checks
// counted in the last hour under this path (all IPs; failures, and checks under way) and the time
// until which every login is refused (0: none is): the global lock, or the hour still holding the
// limit's worth of failures.
export async function sessions(cx) {
  const db = cx.env.DB;
  const g = await guardOf(cx);
  const P = guardParams(cx.now, g);
  const [l, f] = await db.batch([
    db
      .prepare(`SELECT substr(id, 1, 16) AS sid, created, seen, expires, agent, id = ?2 AS current FROM admin_sessions
        WHERE user = ?1 AND expires > ?3 AND seen > ?3 - ?4 ORDER BY seen DESC, id LIMIT 20`)
      .bind(cx.session.user, cx.session.id, cx.now, IDLE_MAX),
    stmt(db, `SELECT (SELECT COUNT(*) ${PATH_ROWS}) AS fails, (SELECT COALESCE(MAX(t), 0) FROM (
        SELECT until AS t FROM admin_locks WHERE k = 'all:' || ?3 AND until > ?1
        UNION ALL SELECT at + ?5 FROM (SELECT at ${PATH_ROWS} ORDER BY at DESC LIMIT 1 OFFSET ?11))) AS locked`, P),
  ]);
  return ok({ list: l.results.map((s) => ({ ...s, current: s.current === 1 })), fails: f.results[0].fails, locked: f.results[0].locked });
}

const SID_RE = /^[0-9a-f]{16}$/;

// POST sessions/end {sid}: ends one of this admin's sessions (not the current one: LOG OUT does).
export async function endSession(cx) {
  const sid = cx.body.sid;
  if (typeof sid !== 'string' || !SID_RE.test(sid)) throw new HttpError(400, 'bad');
  if (cx.session.id.startsWith(sid)) throw new HttpError(409, 'current', { msg: 'This is the session you are using: use LOG OUT.' });
  const db = cx.env.DB;
  const r = await db.batch([
    db
      .prepare(`INSERT INTO admin_log (at, user, action, target, detail) SELECT ?3, ?1, 'session_end', ?1, json_object('sid', ?2)
        WHERE EXISTS (SELECT 1 FROM admin_sessions WHERE user = ?1 AND substr(id, 1, 16) = ?2)`)
      .bind(cx.session.user, sid, cx.now),
    db.prepare('DELETE FROM admin_sessions WHERE user = ?1 AND substr(id, 1, 16) = ?2').bind(cx.session.user, sid),
  ]);
  return ok({ ended: r[1].meta.changes });
}

// POST password/check {password}: the current password typed again (step 1 of a change). Guarded
// like a login: a stolen session cannot try passwords any faster than a login can.
export async function passwordCheck(cx) {
  const pw = cx.body.password;
  if (!passwordShape(pw)) throw new HttpError(400, 'bad');
  const g = await guarded(cx, cx.session.user, pw, new HttpError(401, 'password', { msg: 'The current password is not right.' }));
  const db = cx.env.DB;
  await db.batch([db.prepare('UPDATE admin_sessions SET reauth = ?2 WHERE id = ?1').bind(cx.session.id, cx.now), ...cleared(db, g)]);
  return ok({});
}

// POST password {password} -> a new cookie: the new password (step 2, within REAUTH_MAX of step 1;
// the login itself does not count: a stolen session cannot change the password without it).
// Every session of this admin ends; this browser gets a new one.
export async function passwordSet(cx) {
  const pw = cx.body.password;
  if (cx.session.reauth < cx.now - REAUTH_MAX) throw new HttpError(403, 'reauth', { msg: 'Type the current password again.' });
  const problem = passwordProblem(pw, cx.session.user);
  if (problem) throw new HttpError(400, 'bad', { field: 'password', msg: problem });
  const h = await makeHash(pw);
  const db = cx.env.DB;
  const g = await guardOf(cx);
  const s = await opened(cx, cx.session.user, g.ip);
  await db.batch([
    db.prepare('UPDATE admin_users SET salt = ?2, hash = ?3, iter = ?4, changed = ?5 WHERE name = ?1').bind(cx.session.user, h.salt, h.hash, h.iter, cx.now),
    db.prepare('DELETE FROM admin_sessions WHERE user = ?1').bind(cx.session.user),
    ...s.statements,
    logRow(db, cx.now, cx.session.user, 'password', cx.session.user, { agent: s.agent }),
  ]);
  return ok({}, { 'set-cookie': s.cookie });
}
