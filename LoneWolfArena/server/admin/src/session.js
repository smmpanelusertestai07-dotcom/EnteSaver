// Logging in, sessions and the login guard (SERVER.txt ADMIN PANEL, SECURITY).
//
// - A session is 32 random bytes in the cookie "__Host-wa_admin" (Secure, HttpOnly,
//   SameSite=Strict, Path=/); only its SHA-256 is stored. It ends 12 h after the login, after 2 h
//   without a call, at LOG OUT / LOG OUT EVERYWHERE, and when the password changes (a session made
//   before the password's last change is void, so the make_admin tool's reset ends them too).
// - Failed password checks are kept an hour, under a keyed hash of the IP: 5 from one IP within
//   15 minutes lock that IP for 15 minutes; 30 in an hour lock every login for 15 minutes. A locked
//   login is answered 429 without the password being checked.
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

// The IP as a keyed hash (HMAC-SHA256 under the secret path: not reversible by trying every IP).
const hmacKeys = new Map();

async function ipKey(cx) {
  const secret = cx.secret;
  let key = hmacKeys.get(secret);
  if (!key) {
    key = await crypto.subtle.importKey('raw', utf8(secret), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    hmacKeys.clear();
    hmacKeys.set(secret, key);
  }
  const ip = cx.req.headers.get('cf-connecting-ip') || 'none';
  return toHex(await crypto.subtle.sign('HMAC', key, utf8(`wa-admin/ip/v1|${ip}`))).slice(0, 32);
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

// 429 "slow" {wait: seconds} while the IP or every login is locked.
async function locked(cx, ip) {
  const r = await cx.env.DB.prepare("SELECT MAX(until) AS until FROM admin_locks WHERE k IN (?1, 'all') AND until > ?2").bind(`ip:${ip}`, cx.now).first();
  if (r && r.until) throw new HttpError(429, 'slow', { wait: Math.ceil((r.until - cx.now) / 1000) });
}

// A failed password check: kept, the old ones dropped, the locks set when a limit is reached.
async function failed(cx, ip) {
  const db = cx.env.DB;
  // ?1 now, ?2 ip, ?3 the global window, ?4 the lock, ?5 the IP's window, ?6 the IP's limit, ?7 the global limit
  const P = [cx.now, ip, FAIL_ALL_WINDOW, LOCK, FAIL_IP_WINDOW, FAIL_IP_MAX, FAIL_ALL_MAX];
  await db.batch([
    stmt(db, 'INSERT INTO admin_fails (at, ip) VALUES (?1, ?2)', P),
    stmt(db, 'DELETE FROM admin_fails WHERE at <= ?1 - ?3', P),
    stmt(db, `INSERT INTO admin_locks (k, until) SELECT 'ip:' || ?2, ?1 + ?4
      WHERE (SELECT COUNT(*) FROM admin_fails WHERE ip = ?2 AND at > ?1 - ?5) >= ?6
      ON CONFLICT (k) DO UPDATE SET until = MAX(until, excluded.until)`, P),
    stmt(db, `INSERT INTO admin_locks (k, until) SELECT 'all', ?1 + ?4
      WHERE (SELECT COUNT(*) FROM admin_fails WHERE at > ?1 - ?3) >= ?7
      ON CONFLICT (k) DO UPDATE SET until = MAX(until, excluded.until)`, P),
    stmt(db, 'DELETE FROM admin_locks WHERE until <= ?1', P),
  ]);
}

// Checks a password for a user name: true or false after the same work either way.
async function check(cx, name, password) {
  const u = await cx.env.DB.prepare('SELECT name, salt, hash, iter FROM admin_users WHERE name = ?1').bind(name).first();
  const real = usable(u) && NAME_RE.test(name);
  const got = await derive(password, real ? u.salt : STAND_IN_SALT, real ? u.iter : ITER);
  const same = sameHex(got, real ? u.hash : STAND_IN_HASH);
  return real && same;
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
  const ip = await ipKey(cx);
  await locked(cx, ip);
  if (!(await check(cx, name, b.password))) {
    await failed(cx, ip);
    throw new HttpError(401, 'login');
  }
  const db = cx.env.DB;
  const s = await opened(cx, name, ip);
  await db.batch([
    ...s.statements,
    db.prepare('DELETE FROM admin_fails WHERE ip = ?1').bind(ip),
    logRow(db, cx.now, name, 'login', name, { agent: s.agent }),
  ]);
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
// open sessions (sid: the first 16 hex of the stored hash, enough to end one), the failed password
// checks of the last hour (all IPs) and the time every login is locked until (0: not locked).
export async function sessions(cx) {
  const db = cx.env.DB;
  const [l, f] = await db.batch([
    db
      .prepare(`SELECT substr(id, 1, 16) AS sid, created, seen, expires, agent, id = ?2 AS current FROM admin_sessions
        WHERE user = ?1 AND expires > ?3 AND seen > ?3 - ?4 ORDER BY seen DESC, id LIMIT 20`)
      .bind(cx.session.user, cx.session.id, cx.now, IDLE_MAX),
    db
      .prepare(`SELECT (SELECT COUNT(*) FROM admin_fails WHERE at > ?1 - ?2) AS fails,
        (SELECT COALESCE(MAX(until), 0) FROM admin_locks WHERE k = 'all' AND until > ?1) AS locked`)
      .bind(cx.now, FAIL_ALL_WINDOW),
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

// POST password/check {password}: the current password typed again (step 1 of a change). Counted
// with the failed logins: a stolen session cannot try passwords any faster than a login can.
export async function passwordCheck(cx) {
  const pw = cx.body.password;
  if (!passwordShape(pw)) throw new HttpError(400, 'bad');
  const ip = await ipKey(cx);
  await locked(cx, ip);
  if (!(await check(cx, cx.session.user, pw))) {
    await failed(cx, ip);
    throw new HttpError(401, 'password', { msg: 'The current password is not right.' });
  }
  await cx.env.DB.prepare('UPDATE admin_sessions SET reauth = ?2 WHERE id = ?1').bind(cx.session.id, cx.now).run();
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
  const ip = await ipKey(cx);
  const s = await opened(cx, cx.session.user, ip);
  await db.batch([
    db.prepare('UPDATE admin_users SET salt = ?2, hash = ?3, iter = ?4, changed = ?5 WHERE name = ?1').bind(cx.session.user, h.salt, h.hash, h.iter, cx.now),
    db.prepare('DELETE FROM admin_sessions WHERE user = ?1').bind(cx.session.user),
    ...s.statements,
    logRow(db, cx.now, cx.session.user, 'password', cx.session.user, { agent: s.agent }),
  ]);
  return ok({}, { 'set-cookie': s.cookie });
}

