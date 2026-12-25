// Logging in, the login guard and the sessions (SERVER.txt ADMIN PANEL, SECURITY): the cookie and
// its flags, wrong passwords and unknown users alike, the per-IP and global locks (requests sent one
// by one and all at once), a new secret path, the 12 h and 2 h limits, LOG OUT, LOG OUT EVERYWHERE,
// the sessions list, the password change, and nothing secret in any answer.
import assert from 'node:assert/strict';
import { createHash, randomBytes } from 'node:crypto';
import { after, before, beforeEach, describe, test } from 'node:test';
import { ITER, derive } from '../src/password.js';
import { FAIL_ALL_MAX, FAIL_ALL_WINDOW, FAIL_IP_MAX, IDLE_MAX, LOCK, REAUTH_MAX, SESSION_MAX, SESSIONS_PER_USER, agentOf } from '../src/session.js';
import { MIN, SEC, T0, clock, q, q1 } from '../../test/helpers.mjs';
import { openPage } from './page.mjs';
import { Browser, ORIGIN, PASSWORD, addAdmin, adminEnv, loggedIn } from './helpers.mjs';

before(() => clock.set(T0));
beforeEach(() => clock.set(T0));
after(() => clock.restore());

const HOUR = 60 * MIN;
const sha = (s) => createHash('sha256').update(s).digest('hex');

// Counts the PBKDF2 derivations (and their rounds) while fn runs.
async function derivations(fn) {
  const orig = crypto.subtle.deriveBits;
  const seen = [];
  crypto.subtle.deriveBits = function (alg, ...rest) {
    seen.push(alg.iterations);
    return orig.call(this, alg, ...rest);
  };
  try {
    return { result: await fn(), seen };
  } finally {
    delete crypto.subtle.deriveBits;
  }
}

// Sends every request at once (as a script would). Every password derivation is held until
// `refused` requests have been answered (or 3 s have passed), so the order in which the requests
// reach the database, not the speed of a derivation, decides which passwords are checked.
// -> {answers, derived (how many passwords were checked), by (how many got each status)}
async function atOnce(sends, refused) {
  const orig = crypto.subtle.deriveBits;
  let open;
  const gate = new Promise((r) => (open = r));
  const timer = setTimeout(() => open(), 3000);
  let derived = 0;
  let answered = 0;
  crypto.subtle.deriveBits = async function (...args) {
    derived++;
    await gate;
    return orig.apply(this, args);
  };
  try {
    const answers = await Promise.all(
      sends.map((send) =>
        send().then((r) => {
          if (++answered >= refused) open();
          return r;
        }),
      ),
    );
    const by = {};
    for (const r of answers) by[r.status] = (by[r.status] ?? 0) + 1;
    return { answers, derived, by };
  } finally {
    clearTimeout(timer);
    delete crypto.subtle.deriveBits;
  }
}

const wrong = (i) => ({ name: 'owner', password: `wrong password ${i}` });

describe('login', () => {
  test('the right name and password: a session cookie with every flag; only its hash is stored, and the IP only as a keyed hash', async () => {
    const env = adminEnv();
    await addAdmin(env);
    const b = new Browser(env, { ip: '203.0.113.77' });
    const r = await b.post('login', { name: ' Owner ', password: PASSWORD });
    assert.deepEqual([r.status, r.body], [200, { ok: true, user: 'owner' }]);
    const set = r.headers.get('set-cookie');
    assert.match(set, /^__Host-wa_admin=[A-Za-z0-9_-]{43}; Path=\/; Secure; HttpOnly; SameSite=Strict; Max-Age=43200$/);
    const token = set.split(';')[0].split('=')[1];
    const rows = q(env, 'SELECT id, user, created, seen, expires, ip, agent FROM admin_sessions');
    assert.equal(rows.length, 1);
    assert.deepEqual(rows[0], { id: sha(token), user: 'owner', created: T0, seen: T0, expires: T0 + SESSION_MAX, ip: rows[0].ip, agent: 'Chrome on Android' });
    assert.match(rows[0].ip, /^[0-9a-f]{32}$/);
    assert.ok(!JSON.stringify(q(env, 'SELECT * FROM admin_sessions')).includes(token), 'the token itself is stored nowhere');
    assert.ok(!JSON.stringify(q(env, 'SELECT * FROM admin_log')).includes('203.0.113.77'), 'nor the IP');
    assert.deepEqual((await b.get('me')).body, { ok: true, user: 'owner', expires: T0 + SESSION_MAX });
    assert.deepEqual(q(env, 'SELECT user, action, target, detail FROM admin_log'), [{ user: 'owner', action: 'login', target: 'owner', detail: '{"agent":"Chrome on Android"}' }]);
  });

  test('a wrong password and an unknown user get the same answer after the same work', async () => {
    const env = adminEnv();
    await addAdmin(env);
    const answers = [];
    for (const [name, password] of [['owner', 'not the password at all'], ['nobody', 'not the password at all'], ['no such user!', PASSWORD], ['', PASSWORD]]) {
      const b = new Browser(env, { ip: `198.51.100.${answers.length + 1}` });
      const calls = env.DB.calls;
      const { result: r, seen } = await derivations(() => b.post('login', { name, password }));
      answers.push({ status: r.status, text: r.text, headers: [...r.headers].sort(), derived: seen, calls: env.DB.calls - calls, cookie: r.headers.get('set-cookie') });
    }
    for (const a of answers) assert.deepEqual(a, { ...answers[0] });
    assert.deepEqual([answers[0].status, answers[0].text, answers[0].derived, answers[0].cookie], [401, '{"ok":false,"err":"login"}', [ITER], null]);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_sessions')[0].n, 0);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_fails')[0].n, 4, 'each one counted');
  });

  test('bad shapes are refused without a password check', async () => {
    const env = adminEnv();
    await addAdmin(env);
    const b = new Browser(env);
    for (const body of [{}, { name: 'owner' }, { password: PASSWORD }, { name: 1, password: PASSWORD }, { name: 'owner', password: 7 }, { name: 'owner', password: '' }, { name: 'x'.repeat(65), password: PASSWORD }, { name: 'owner', password: 'x'.repeat(513) }]) {
      const { result: r, seen } = await derivations(() => b.post('login', body));
      assert.deepEqual([r.status, r.body, seen], [400, { ok: false, err: 'bad' }, []], JSON.stringify(body));
    }
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 0, 'nor counted');
  });

  test('a password is checked as typed (any case of the name, the password exactly), and an unusable stored row never lets anyone in', async () => {
    const env = adminEnv();
    await addAdmin(env);
    assert.equal((await new Browser(env).post('login', { name: 'OWNER', password: PASSWORD })).status, 200);
    assert.equal((await new Browser(env, { ip: '198.51.100.9' }).post('login', { name: 'owner', password: PASSWORD.toUpperCase() })).status, 401);
    assert.equal((await new Browser(env, { ip: '198.51.100.9' }).post('login', { name: 'owner', password: ` ${PASSWORD}` })).status, 401);
    // a hand-made row with no real hash: refused like a wrong password
    q(env, "INSERT INTO admin_users (name, salt, hash, iter, created, changed) VALUES ('blank', '00000000000000000000000000000000', ?, 50000, 0, 0)", '0'.repeat(64));
    assert.equal((await new Browser(env, { ip: '198.51.100.10' }).post('login', { name: 'blank', password: PASSWORD })).status, 401);
  });

  test('a password stored with other rounds (an older ITER) is checked with its own rounds; a new one gets ITER', async () => {
    const env = adminEnv();
    const salt = '0123456789abcdef0123456789abcdef';
    const OTHER = ITER === 50000 ? 25000 : 50000;
    q(env, "INSERT INTO admin_users (name, salt, hash, iter, created, changed) VALUES ('older', ?, ?, ?, 0, 0)", salt, await derive(PASSWORD, salt, OTHER), OTHER);
    const b = new Browser(env);
    const { result: r, seen } = await derivations(() => b.post('login', { name: 'older', password: PASSWORD }));
    assert.deepEqual([r.status, seen], [200, [OTHER]]);
    assert.equal((await b.post('password/check', { password: PASSWORD })).status, 200);
    assert.equal((await b.post('password', { password: 'the newer passphrase 77' })).status, 200);
    assert.equal(q1(env, "SELECT iter FROM admin_users WHERE name = 'older'").iter, ITER);
  });
});

describe('the login guard', () => {
  test(`${FAIL_IP_MAX} failures from one IP within 15 minutes lock that IP for 15 minutes (the right password too, without a check); other IPs still log in`, async () => {
    const env = adminEnv();
    await addAdmin(env);
    const bad = new Browser(env, { ip: '192.0.2.1' });
    for (let i = 0; i < FAIL_IP_MAX; i++) {
      clock.add(MIN);
      assert.equal((await bad.post('login', { name: 'owner', password: `wrong password ${i}` })).status, 401, `failure ${i + 1}`);
    }
    const lockedAt = Date.now();
    const { result: r, seen } = await derivations(() => bad.post('login', { name: 'owner', password: PASSWORD }));
    assert.deepEqual([r.status, r.body, seen], [429, { ok: false, err: 'slow', wait: LOCK / 1000 }, []]);
    assert.equal(r.headers.get('set-cookie'), null);
    assert.equal(r.headers.get('retry-after'), String(LOCK / 1000));
    assert.equal((await new Browser(env, { ip: '192.0.2.2' }).post('login', { name: 'owner', password: PASSWORD })).status, 200, 'another IP');
    clock.set(lockedAt + LOCK - SEC);
    assert.deepEqual((await bad.post('login', { name: 'owner', password: PASSWORD })).body, { ok: false, err: 'slow', wait: 1 });
    clock.set(lockedAt + LOCK);
    assert.equal((await bad.post('login', { name: 'owner', password: PASSWORD })).status, 200, 'the lock is over');
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_fails')[0].n, 0, "a good login clears its IP's failures");
  });

  test('failures spread over more than 15 minutes do not lock an IP', async () => {
    const env = adminEnv();
    await addAdmin(env);
    const b = new Browser(env, { ip: '192.0.2.3' });
    for (let i = 0; i < 12; i++) {
      clock.add(4 * MIN);
      assert.equal((await b.post('login', { name: 'owner', password: 'wrong password!' })).status, 401, `failure ${i + 1}`);
    }
    assert.equal((await b.post('login', { name: 'owner', password: PASSWORD })).status, 200);
  });

  test(`${FAIL_ALL_MAX} failures within an hour from anywhere refuse every login while ${FAIL_ALL_MAX} are within the hour (the lock's 15 minutes at least)`, async () => {
    const env = adminEnv();
    await addAdmin(env);
    const admin = await loggedIn(env, 'owner', { make: false, ip: '203.0.113.30' }); // logged in before
    for (let i = 0; i < FAIL_ALL_MAX; i++) {
      clock.add(MIN);
      const r = await new Browser(env, { ip: `198.18.${i}.1` }).post('login', { name: i % 2 ? 'owner' : 'admin', password: 'wrong password!' });
      assert.equal(r.status, 401, `failure ${i + 1}`);
    }
    // the failures came at T0 + 1, 2, ... 30 minutes: logins are refused until the first is an hour old
    const freeAt = T0 + MIN + HOUR;
    const fresh = new Browser(env, { ip: '198.19.0.1' });
    const { result: r1, seen } = await derivations(() => fresh.post('login', { name: 'owner', password: PASSWORD }));
    assert.deepEqual([r1.status, r1.body, seen], [429, { ok: false, err: 'slow', wait: (freeAt - Date.now()) / 1000 }, []]);
    assert.equal(r1.headers.get('retry-after'), String((freeAt - Date.now()) / 1000));
    const s1 = await admin.get('sessions');
    assert.deepEqual([s1.body.fails, s1.body.locked], [FAIL_ALL_MAX, freeAt], 'the ADMIN page shows the failures of the last hour and until when logins are refused');
    clock.set(T0 + FAIL_ALL_MAX * MIN + LOCK);
    assert.deepEqual((await fresh.post('login', { name: 'owner', password: PASSWORD })).body, { ok: false, err: 'slow', wait: (freeAt - Date.now()) / 1000 }, 'the lock is over, the hour is still full');
    clock.set(freeAt - SEC);
    assert.deepEqual((await fresh.post('login', { name: 'owner', password: PASSWORD })).body, { ok: false, err: 'slow', wait: 1 });
    clock.set(freeAt);
    assert.equal((await fresh.post('login', { name: 'owner', password: PASSWORD })).status, 200, 'the first failure is out of the hour');
    const s2 = await fresh.get('sessions');
    assert.deepEqual([s2.body.fails, s2.body.locked], [FAIL_ALL_MAX - 1, 0]);
  });

  test(`${FAIL_ALL_MAX} failures spread over the hour: every login waits the lock's 15 minutes`, async () => {
    const env = adminEnv();
    await addAdmin(env);
    for (let i = 0; i < FAIL_ALL_MAX; i++) {
      clock.add(2 * MIN);
      assert.equal((await new Browser(env, { ip: `198.18.${i}.2` }).post('login', wrong(i))).status, 401, `failure ${i + 1}`);
    }
    const lockedAt = Date.now(); // the first failure leaves the hour 2 minutes from now; the lock lasts longer
    const fresh = new Browser(env, { ip: '198.19.0.2' });
    assert.deepEqual((await fresh.post('login', { name: 'owner', password: PASSWORD })).body, { ok: false, err: 'slow', wait: LOCK / 1000 });
    clock.set(lockedAt + LOCK - SEC);
    assert.deepEqual((await fresh.post('login', { name: 'owner', password: PASSWORD })).body, { ok: false, err: 'slow', wait: 1 });
    clock.set(lockedAt + LOCK);
    assert.equal((await fresh.post('login', { name: 'owner', password: PASSWORD })).status, 200);
  });

  test('a session cannot try passwords faster than a login: the password change\'s check counts as a failure', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    for (let i = 0; i < FAIL_IP_MAX; i++) {
      const r = await b.post('password/check', { password: `guess number ${i}` });
      assert.deepEqual([r.status, r.body.err], [401, 'password']);
    }
    assert.deepEqual([(await b.post('password/check', { password: PASSWORD })).status], [429]);
    assert.equal((await b.get('me')).status, 200, 'the session itself goes on');
  });

  test(`50 logins at once from one IP: ${FAIL_IP_MAX} passwords are checked, the other 45 are refused without a check; then the IP is locked`, async () => {
    const env = adminEnv();
    await addAdmin(env);
    const N = 50;
    const { answers, derived, by } = await atOnce(
      Array.from({ length: N }, (_, i) => () => new Browser(env, { ip: '192.0.2.50' }).post('login', wrong(i))),
      N - FAIL_IP_MAX,
    );
    assert.deepEqual([derived, by], [FAIL_IP_MAX, { 401: FAIL_IP_MAX, 429: N - FAIL_IP_MAX }]);
    for (const r of answers.filter((x) => x.status === 429)) assert.deepEqual(r.body, { ok: false, err: 'slow', wait: LOCK / 1000 });
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, FAIL_IP_MAX, 'the five failures');
    const { result: r, seen } = await derivations(() => new Browser(env, { ip: '192.0.2.50' }).post('login', { name: 'owner', password: PASSWORD }));
    assert.deepEqual([r.status, r.body.wait, seen], [429, LOCK / 1000, []], 'the right password from that IP is not checked');
    assert.equal((await new Browser(env, { ip: '192.0.2.51' }).post('login', { name: 'owner', password: PASSWORD })).status, 200, 'another IP');
  });

  test(`the right password among 60 wrong ones, all at once from one IP: only ${FAIL_IP_MAX} are checked, and it gets in only as one of them`, async () => {
    const env = adminEnv();
    await addAdmin(env);
    const ip = '192.0.2.60';
    const sends = Array.from({ length: 60 }, (_, i) => () => new Browser(env, { ip }).post('login', wrong(i)));
    sends.push(() => new Browser(env, { ip }).post('login', { name: 'owner', password: PASSWORD }));
    const { answers, derived, by } = await atOnce(sends, sends.length - FAIL_IP_MAX);
    assert.deepEqual([derived, by[429]], [FAIL_IP_MAX, sends.length - FAIL_IP_MAX], 'five passwords checked, no more');
    const right = answers.at(-1);
    if (right.status === 200) {
      assert.equal(by[401], FAIL_IP_MAX - 1, 'the right one was one of the five checked');
    } else {
      assert.deepEqual([right.status, by[401]], [429, FAIL_IP_MAX], 'the right one came too late: refused without a check');
      assert.equal((await new Browser(env, { ip }).post('login', { name: 'owner', password: PASSWORD })).status, 429, 'and that IP stays locked');
    }
  });

  test(`100 logins at once from 100 IPs: ${FAIL_ALL_MAX} passwords are checked, then every login is refused for the hour, the right one too`, async () => {
    const env = adminEnv();
    await addAdmin(env);
    const admin = await loggedIn(env, 'owner', { make: false, ip: '203.0.113.31' });
    const N = 100;
    const { derived, by } = await atOnce(
      Array.from({ length: N }, (_, i) => () => new Browser(env, { ip: `198.18.${i}.7` }).post('login', wrong(i))),
      N - FAIL_ALL_MAX,
    );
    assert.deepEqual([derived, by], [FAIL_ALL_MAX, { 401: FAIL_ALL_MAX, 429: N - FAIL_ALL_MAX }]);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, FAIL_ALL_MAX);
    const { result: r, seen } = await derivations(() => new Browser(env, { ip: '198.19.0.7' }).post('login', { name: 'owner', password: PASSWORD }));
    assert.deepEqual([r.status, r.body.wait, seen], [429, FAIL_ALL_WINDOW / 1000, []], 'refused, unchecked, until the burst is an hour old');
    const s = await admin.get('sessions');
    assert.deepEqual([s.body.fails, s.body.locked], [FAIL_ALL_MAX, T0 + FAIL_ALL_WINDOW]);
    clock.set(T0 + FAIL_ALL_WINDOW);
    assert.equal((await new Browser(env, { ip: '198.19.0.7' }).post('login', { name: 'owner', password: PASSWORD })).status, 200);
  });

  test('a stolen session cannot try passwords at once either: the password change\'s check is guarded the same way', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const N = 20;
    const { answers, derived, by } = await atOnce(
      Array.from({ length: N }, (_, i) => () => b.post('password/check', { password: `guess number ${i}` })),
      N - FAIL_IP_MAX,
    );
    assert.deepEqual([derived, by], [FAIL_IP_MAX, { 401: FAIL_IP_MAX, 429: N - FAIL_IP_MAX }]);
    assert.ok(answers.filter((r) => r.status === 401).every((r) => r.body.err === 'password'));
    assert.equal((await b.post('password/check', { password: PASSWORD })).status, 429, 'that IP is locked now');
    assert.equal(q1(env, 'SELECT reauth FROM admin_sessions').reauth, 0, 'no check passed');
  });

  test('a new ADMIN_PATH starts the guard afresh: a lockout ends at once, and the old path is a bare 404', async () => {
    const env = adminEnv();
    await addAdmin(env);
    for (let i = 0; i < FAIL_ALL_MAX; i++) assert.equal((await new Browser(env, { ip: `198.18.${i}.3` }).post('login', wrong(i))).status, 401);
    const ip = '198.18.0.3'; // one of them (its own count is 1)
    assert.equal((await new Browser(env, { ip }).post('login', { name: 'owner', password: PASSWORD })).status, 429, 'every login is refused');
    const NEW = randomBytes(32).toString('base64url');
    env.ADMIN_PATH = NEW;
    assert.equal((await new Browser(env, { ip }).post('login', { name: 'owner', password: PASSWORD })).status, 404, 'the old path is gone');
    const b = new Browser(env, { ip, base: `${ORIGIN}/${NEW}/` });
    assert.equal((await b.post('login', { name: 'owner', password: PASSWORD })).status, 200, 'the new path is not locked');
    const s = await b.get('sessions');
    assert.deepEqual([s.body.fails, s.body.locked], [0, 0], "the old path's failures do not count");
  });
});

describe('sessions', () => {
  test('a session ends 12 hours after its login, however busy', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    for (let t = HOUR; t < SESSION_MAX; t += HOUR) {
      clock.set(T0 + t);
      assert.equal((await b.get('me')).status, 200, `${t / HOUR} h`);
    }
    clock.set(T0 + SESSION_MAX - SEC);
    assert.equal((await b.get('me')).status, 200);
    clock.set(T0 + SESSION_MAX);
    assert.deepEqual((await b.get('me')).body, { ok: false, err: 'auth' });
  });

  test('a session ends after 2 hours without a call; its last call is written at most once a minute', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const seen = () => q1(env, 'SELECT seen FROM admin_sessions').seen;
    clock.set(T0 + 30 * SEC);
    await b.get('me');
    assert.equal(seen(), T0, 'not written within the minute');
    clock.set(T0 + 90 * SEC);
    await b.get('me');
    assert.equal(seen(), T0 + 90 * SEC);
    clock.set(T0 + 90 * SEC + IDLE_MAX - SEC);
    assert.equal((await b.get('me')).status, 200, 'one second before the idle end');
    const last = Date.now();
    clock.set(last + IDLE_MAX);
    assert.equal((await b.get('me')).status, 401, '2 hours idle');
    clock.add(MIN);
    assert.equal((await b.get('me')).status, 401, 'ended for good');
  });

  test('a cookie that is not a live session is refused: made up, changed, of a removed admin, of a session ended', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const token = b.cookie;
    for (const c of ['x', `${token}x`, token.slice(1), `${token.slice(0, -1)}${token.endsWith('A') ? 'B' : 'A'}`, 'A'.repeat(43)]) {
      b.cookie = c;
      assert.equal((await b.get('me')).status, 401, c);
    }
    b.cookie = token;
    assert.equal((await b.get('me')).status, 200);
    q(env, "DELETE FROM admin_users WHERE name = 'owner'");
    assert.equal((await b.get('me')).status, 401, 'the admin was removed');
  });

  test('LOG OUT ends this session and clears the cookie', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const other = await loggedIn(env, 'owner', { make: false, ip: '198.51.100.20' });
    const r = await b.post('logout', {});
    assert.equal(r.status, 200);
    assert.equal(r.headers.get('set-cookie'), '__Host-wa_admin=; Path=/; Secure; HttpOnly; SameSite=Strict; Max-Age=0');
    assert.equal((await b.get('me')).status, 401);
    assert.equal((await other.get('me')).status, 200, 'the other session goes on');
    assert.deepEqual(q(env, "SELECT action FROM admin_log WHERE action LIKE 'log%' ORDER BY n").map((x) => x.action), ['login', 'login', 'logout']);
  });

  test('LOG OUT that got no answer says so and stays in the panel: only the server ends a login', async (t) => {
    t.mock.method(console, 'error', () => {});
    const env = adminEnv();
    const b = await loggedIn(env);
    const page = await openPage(env, b, '#/admin');
    const out = async () => {
      page.buttons().find((x) => page.text(x) === 'LOG OUT').click();
      for (let i = 0; i < 3; i++) await new Promise((r) => setTimeout(r, 20));
    };
    const { prepare } = env.DB;
    env.DB.prepare = () => { throw new Error('no database'); };
    await out();
    env.DB.prepare = prepare;
    assert.equal(page.toast(), 'NOT logged out: no answer from the server. Press LOG OUT again.');
    assert.doesNotMatch(page.text(), /You are logged out/);
    assert.ok(!page.doc.getElementById('login-pw'), 'no login page');
    assert.equal((await b.get('me')).status, 200, 'the login still works');
    await out();
    assert.ok(page.doc.getElementById('login-pw'));
    assert.match(page.text(), /You are logged out\./);
    assert.equal((await b.get('me')).status, 401);
  });

  test('LOG OUT EVERYWHERE ends every session of this admin, not those of another admin', async () => {
    const env = adminEnv();
    const phone = await loggedIn(env);
    const desk = await loggedIn(env, 'owner', { make: false, ua: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36' });
    const helper = await loggedIn(env, 'helper');
    const r = await desk.post('logout_all', {});
    assert.deepEqual([r.status, r.body], [200, { ok: true, ended: 2 }]);
    assert.equal((await phone.get('me')).status, 401);
    assert.equal((await desk.get('me')).status, 401);
    assert.equal((await helper.get('me')).status, 200);
  });

  test('the sessions list, and ending one of them (never the current one: LOG OUT does that)', async () => {
    const env = adminEnv();
    const phone = await loggedIn(env);
    clock.add(MIN);
    const desk = await loggedIn(env, 'owner', { make: false, ua: 'Mozilla/5.0 (Macintosh; Intel Mac OS X 14_0) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Safari/605.1.15' });
    clock.add(MIN);
    const s = await phone.get('sessions');
    assert.equal(s.status, 200);
    assert.deepEqual(s.body.list.map((x) => [x.agent, x.current, x.seen]), [['Chrome on Android', true, T0 + 2 * MIN], ['Safari on Mac', false, T0 + MIN]], 'the last used first');
    for (const x of s.body.list) assert.deepEqual(Object.keys(x).sort(), ['agent', 'created', 'current', 'expires', 'seen', 'sid']);
    const deskSid = s.body.list[1].sid;
    assert.match(deskSid, /^[0-9a-f]{16}$/);
    assert.deepEqual((await phone.post('sessions/end', { sid: s.body.list[0].sid })).body, { ok: false, err: 'current', msg: 'This is the login you are using: use LOG OUT.' });
    assert.deepEqual((await phone.post('sessions/end', { sid: deskSid })).body, { ok: true, ended: 1 });
    assert.equal((await desk.get('me')).status, 401);
    assert.deepEqual((await phone.post('sessions/end', { sid: deskSid })).body, { ok: true, ended: 0 });
    assert.equal((await phone.post('sessions/end', { sid: 'zz' })).status, 400);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM admin_log WHERE action = 'session_end'")[0].n, 1, 'one row for the one ended');
  });

  test(`an admin keeps at most ${SESSIONS_PER_USER} sessions: the oldest goes`, async () => {
    const env = adminEnv();
    const first = await loggedIn(env);
    const later = [];
    for (let i = 0; i < SESSIONS_PER_USER; i++) {
      clock.add(SEC);
      later.push(await loggedIn(env, 'owner', { make: false, ip: `198.51.100.${30 + i}` }));
    }
    assert.equal((await first.get('me')).status, 401);
    for (const b of later) assert.equal((await b.get('me')).status, 200);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_sessions')[0].n, SESSIONS_PER_USER);
  });

  test('the browser and system are kept in a few words, never the whole user agent', () => {
    assert.equal(agentOf('Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/25.0 Chrome/121.0.0.0 Mobile Safari/537.36'), 'Samsung Internet on Android');
    assert.equal(agentOf('Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1'), 'Safari on iPhone');
    assert.equal(agentOf('Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0'), 'Firefox on Windows');
    assert.equal(agentOf('Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0'), 'Edge on Windows');
    assert.equal(agentOf(''), 'A browser on another system');
    assert.equal(agentOf('<script>alert(1)</script>'), 'A browser on another system');
  });
});

describe('the password change', () => {
  test('the current password first, then the new one within 5 minutes: every other session ends, this browser gets a new cookie', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    const other = await loggedIn(env, 'owner', { make: false, ip: '198.51.100.40' });
    const oldCookie = b.cookie;
    const NEW = 'a much better passphrase 2026';
    assert.deepEqual((await b.post('password', { password: NEW })).body.err, 'reauth', 'not without the current password');
    assert.deepEqual((await b.post('password/check', { password: 'not it at all' })).body, { ok: false, err: 'password', msg: 'The current password is not right.' });
    assert.deepEqual((await b.post('password/check', { password: PASSWORD })).body, { ok: true });
    for (const [pw, why] of [
      ['short pass1', 'Use at least 12 characters.'],
      ['aaaaaaaaaaaaaaaa', 'Too simple: use more different characters.'],
      ['abababababababab', 'Too simple: use more different characters.'],
      ['my owner password', 'Do not put the user name in the password.'],
      ['tab\there inside it', 'Use letters, numbers, spaces and signs only.'],
      [12345678901234, 'Type a password.'],
    ]) {
      assert.deepEqual((await b.post('password', { password: pw })).body, { ok: false, err: 'bad', field: 'password', msg: why }, String(pw));
    }
    clock.add(MIN);
    const { result: r, seen } = await derivations(() => b.post('password', { password: NEW }));
    assert.deepEqual([r.status, seen], [200, [ITER]], 'one derivation per call');
    assert.notEqual(b.cookie, oldCookie);
    assert.equal((await b.get('me')).status, 200, 'this browser goes on with its new session');
    assert.equal((await other.get('me')).status, 401, 'the other session ended');
    const stale = new Browser(env);
    stale.cookie = oldCookie;
    assert.equal((await stale.get('me')).status, 401, "this browser's old cookie ended too");
    const u = q1(env, 'SELECT salt, hash, iter, changed FROM admin_users');
    assert.equal(u.hash, await derive(NEW, u.salt, u.iter));
    assert.equal(u.changed, Date.now());
    assert.equal((await new Browser(env, { ip: '198.51.100.41' }).post('login', { name: 'owner', password: PASSWORD })).status, 401);
    assert.equal((await new Browser(env, { ip: '198.51.100.42' }).post('login', { name: 'owner', password: NEW })).status, 200);
    const row = q1(env, "SELECT detail FROM admin_log WHERE action = 'password'");
    assert.deepEqual(JSON.parse(row.detail), { agent: 'Chrome on Android' });
  });

  test('more than 5 minutes after the check, the current password is asked again', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    clock.add(10 * MIN);
    assert.deepEqual((await b.post('password', { password: 'a much better passphrase' })).body.err, 'reauth', 'the login itself is no check after 5 minutes');
    assert.equal((await b.post('password/check', { password: PASSWORD })).status, 200);
    clock.add(REAUTH_MAX + SEC);
    assert.deepEqual((await b.post('password', { password: 'a much better passphrase' })).body.err, 'reauth');
  });

  test('a password set from outside (make_admin.mjs run again) ends the sessions made before it', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    clock.add(MIN);
    q(env, 'UPDATE admin_users SET changed = ? WHERE name = ?', Date.now(), 'owner');
    assert.equal((await b.get('me')).status, 401);
  });
});

test('nothing secret in any answer: no password, hash, salt, token, session id or IP', async () => {
  const env = adminEnv();
  const b = await loggedIn(env, 'owner', { ip: '203.0.113.200' });
  await b.post('password/check', { password: PASSWORD });
  await b.post('password', { password: 'another long passphrase 7' });
  const u = q1(env, 'SELECT salt, hash FROM admin_users');
  const s = q(env, 'SELECT id, ip FROM admin_sessions');
  const answers = [];
  for (const name of ['me', 'sessions', 'log', 'home', 'settings', 'users']) answers.push((await b.get(name)).text);
  const all = answers.join('\n');
  for (const secret of [PASSWORD, 'another long passphrase 7', u.salt, u.hash, b.cookie, '203.0.113.200', ...s.map((x) => x.id), ...s.map((x) => x.ip)]) {
    assert.ok(!all.includes(secret), `an answer shows ${secret.slice(0, 6)}...`);
  }
  assert.ok(!JSON.stringify(q(env, 'SELECT * FROM admin_log')).includes('passphrase'), 'the audit log keeps no password');
});
