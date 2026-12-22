// TWO-STEP LOGIN (admin/src/totp.js, session.js): the codes against RFC 6238's own test values, the
// setup key's base32, the sealed secret (another key, another admin, a damaged value), and on a fixed
// clock the whole course: the panel without ADMIN_TOTP_KEY, TURN ON (the password again first, the
// key shown once, the first code), the login with a code (missing, wrong, taken before, two at once),
// wrong codes locking like wrong passwords, TURN OFF, and the owner's reset by a new ADMIN_TOTP_KEY.
import assert from 'node:assert/strict';
import { createHmac, randomBytes } from 'node:crypto';
import { after, before, beforeEach, describe, test } from 'node:test';
import { DIGITS, SETUP_MAX, STEP_S, base32, codeAt, codeOf, matchStep, otpauthUri, seal, totpKey, unseal } from '../src/totp.js';
import { FAIL_IP_MAX, LOCK, REAUTH_MAX } from '../src/session.js';
import { MIN, SEC, T0, clock, q, q1 } from '../../test/helpers.mjs';
import { Browser, PASSWORD, addAdmin, adminEnv, loggedIn, logRows } from './helpers.mjs';
import { openPage } from './page.mjs';

before(() => clock.set(T0));
beforeEach(() => clock.set(T0));
after(() => clock.restore());

const KEY = () => randomBytes(32).toString('base64');

// A code worked out here with node:crypto (not the server's code): RFC 4226 / 6238.
function totpOf(secret, ms, digits = DIGITS) {
  const msg = Buffer.alloc(8);
  msg.writeBigUInt64BE(BigInt(Math.floor(ms / 1000 / STEP_S)));
  const mac = createHmac('sha1', secret).update(msg).digest();
  const off = mac[mac.length - 1] & 15;
  return String((mac.readUInt32BE(off) & 0x7fffffff) % 10 ** digits).padStart(digits, '0');
}

function fromBase32(text) {
  const A = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  let bits = '';
  for (const c of text.replace(/ /g, '')) bits += A.indexOf(c).toString(2).padStart(5, '0');
  const out = [];
  for (let i = 0; i + 8 <= bits.length; i += 8) out.push(parseInt(bits.slice(i, i + 8), 2));
  return Buffer.from(out);
}

describe('the codes and the secret', () => {
  test("RFC 6238's test values (SHA-1, 8 digits) and their last 6 digits", async () => {
    const secret = new TextEncoder().encode('12345678901234567890');
    const want = [[59, '94287082'], [1111111109, '07081804'], [1111111111, '14050471'], [1234567890, '89005924'], [2000000000, '69279037'], [20000000000, '65353130']];
    for (const [t, code] of want) {
      const step = Math.floor(t / STEP_S);
      assert.equal(await codeAt(secret, step, 8), code, `T = ${t}`);
      assert.equal(await codeAt(secret, step), code.slice(2), `T = ${t}, 6 digits`);
      assert.equal(totpOf(Buffer.from(secret), t * 1000, 8), code, 'the test helper agrees');
    }
  });

  test("base32 as RFC 4648 has it (no padding); the otpauth link an app opens", () => {
    const e = (s) => base32(new TextEncoder().encode(s));
    assert.deepEqual(['', 'f', 'fo', 'foo', 'foob', 'fooba', 'foobar'].map(e), ['', 'MY', 'MZXQ', 'MZXW6', 'MZXW6YQ', 'MZXW6YTB', 'MZXW6YTBOI']);
    const b = randomBytes(20);
    assert.deepEqual(fromBase32(base32(b)), b);
    assert.equal(
      otpauthUri('owner', 'ABCD'),
      'otpauth://totp/Wolf%20Arena%20Admin:owner?secret=ABCD&issuer=Wolf%20Arena%20Admin&algorithm=SHA1&digits=6&period=30',
    );
  });

  test('a typed code: 6 digits, spaces and dashes do not matter; anything else is not a code', () => {
    assert.deepEqual(['123456', ' 123 456 ', '123-456'].map(codeOf), ['123456', '123456', '123456']);
    for (const v of ['12345', '1234567', 'abcdef', '', 123456, null, '1'.repeat(40)]) assert.equal(codeOf(v), null, String(v));
  });

  test("a code is taken for the step before, its own step and the step after, never further, and only after the last one taken", async () => {
    const secret = randomBytes(20);
    const now = T0 + 7 * SEC;
    const step = Math.floor(now / 1000 / STEP_S);
    for (const d of [-1, 0, 1]) assert.equal(await matchStep(secret, totpOf(secret, now + d * STEP_S * 1000), now), step + d, `drift ${d}`);
    for (const d of [-3, -2, 2, 3]) assert.equal(await matchStep(secret, totpOf(secret, now + d * STEP_S * 1000), now), null, `drift ${d}`);
    assert.equal(await matchStep(secret, totpOf(secret, now), now, step), null, 'the step taken last is not taken again');
    assert.equal(await matchStep(secret, totpOf(secret, now), now, step - 1), step);
  });

  test('the sealed secret opens only with its key and for its admin; a damaged value or no key opens nothing', async () => {
    const env = { ADMIN_TOTP_KEY: KEY() };
    const key = await totpKey(env);
    const secret = randomBytes(20);
    const sealed = await seal(key, 'owner', secret);
    assert.match(sealed, /^v1:[A-Za-z0-9+/=]+:[A-Za-z0-9+/=]+$/);
    assert.ok(!sealed.includes(base32(secret)) && !sealed.includes(secret.toString('base64')), 'nothing of the secret in the clear');
    assert.deepEqual(Buffer.from(await unseal(key, 'owner', sealed)), secret);
    assert.equal(await unseal(key, 'second', sealed), null, 'copied to another admin');
    assert.equal(await unseal(await totpKey({ ADMIN_TOTP_KEY: KEY() }), 'owner', sealed), null, 'another key');
    assert.equal(await unseal(null, 'owner', sealed), null, 'no key');
    const ct = sealed.split(':')[2];
    const flipped = `${sealed.slice(0, sealed.length - ct.length)}${ct[0] === 'A' ? 'B' : 'A'}${ct.slice(1)}`;
    assert.equal(await unseal(key, 'owner', flipped), null, 'damaged');
    for (const k of [undefined, '', 'short', randomBytes(16).toString('base64'), randomBytes(32).toString('hex')]) {
      assert.equal(await totpKey({ ADMIN_TOTP_KEY: k }), null, `ADMIN_TOTP_KEY ${String(k).slice(0, 8)}`);
    }
  });
});

// An admin with two-step login on: the browser logged in, the secret (from the setup key shown).
async function withTotp(env, name = 'owner', o = {}) {
  const b = await loggedIn(env, name, o);
  assert.equal((await b.post('password/check', { password: PASSWORD })).status, 200);
  const s = await b.post('totp/start', {});
  assert.equal(s.status, 200, JSON.stringify(s.body));
  const secret = fromBase32(s.body.key);
  const on = await b.post('totp/on', { code: totpOf(secret, Date.now()) });
  assert.equal(on.status, 200, JSON.stringify(on.body));
  return { b, secret, shown: s.body };
}

const login = (env, body, ip = '198.51.100.7') => new Browser(env, { ip }).post('login', body);

describe('turning it on', () => {
  test('without ADMIN_TOTP_KEY: GET totp says not ready, TURN ON is refused (503), and the login is the password alone', async () => {
    const env = adminEnv();
    const b = await loggedIn(env);
    assert.deepEqual((await b.get('totp')).body, { ok: true, on: false, at: 0, ready: false, setup: 0 });
    await b.post('password/check', { password: PASSWORD });
    const r = await b.post('totp/start', {});
    assert.deepEqual([r.status, r.body.err], [503, 'totp_key']);
    assert.equal((await login(env, { name: 'owner', password: PASSWORD })).status, 200);
  });

  test('TURN ON needs the password typed again within 5 minutes; the key is shown once and the database keeps it only sealed', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const b = await loggedIn(env);
    assert.deepEqual((await b.get('totp')).body, { ok: true, on: false, at: 0, ready: true, setup: 0 });
    let r = await b.post('totp/start', {});
    assert.deepEqual([r.status, r.body.err], [403, 'reauth'], 'a session alone cannot turn it on');
    await b.post('password/check', { password: PASSWORD });
    clock.add(REAUTH_MAX + SEC);
    assert.equal((await b.post('totp/start', {})).status, 403, 'the password typed more than 5 minutes ago');
    await b.post('password/check', { password: PASSWORD });
    r = await b.post('totp/start', {});
    assert.equal(r.status, 200);
    assert.match(r.body.key, /^([A-Z2-7]{4} ){7}[A-Z2-7]{4}$/, 'the setup key: 32 characters of base32 in groups of 4');
    const b32 = r.body.key.replace(/ /g, '');
    assert.equal(r.body.uri, otpauthUri('owner', b32));
    assert.equal(r.body.until, Date.now() + SETUP_MAX);
    const kept = JSON.stringify(q(env, 'SELECT * FROM admin_users')) + JSON.stringify(q(env, 'SELECT * FROM admin_log'));
    assert.ok(!kept.includes(b32) && !kept.includes(fromBase32(b32).toString('base64')), 'the secret is in no row in the clear');
    assert.equal(logRows(env, 'totp_setup').length, 1);
    assert.equal((await b.get('totp')).body.setup, Date.now() + SETUP_MAX, 'a secret waits for its first code');
    assert.ok(!(await b.get('totp')).text.includes(b32), 'GET totp never shows it');
    // still off: the login is the password alone until a code turned it on
    assert.equal((await login(env, { name: 'owner', password: PASSWORD })).status, 200);
  });

  test('the first code turns it on (a wrong one is counted as a wrong password); a setup older than 10 minutes must start again', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const b = await loggedIn(env);
    await b.post('password/check', { password: PASSWORD });
    const s = await b.post('totp/start', {});
    const secret = fromBase32(s.body.key);
    const wrong = await b.post('totp/on', { code: totpOf(secret, Date.now() + 5 * STEP_S * SEC) });
    assert.deepEqual([wrong.status, wrong.body.err, wrong.body.wrong], [401, 'code', true]);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 1, 'the wrong code stays a failure');
    assert.equal((await b.post('totp/on', { code: 'abc' })).status, 400);
    const r = await b.post('totp/on', { code: totpOf(secret, Date.now()) });
    assert.deepEqual(r.body, { ok: true, on: true, at: T0, ended: 0 });
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 0, 'a right code clears the failures, as a right password does');
    assert.deepEqual((await b.get('totp')).body, { ok: true, on: true, at: T0, ready: true, setup: 0 });
    assert.equal(logRows(env, 'totp_on').length, 1);
    const again = await b.post('totp/start', {});
    assert.deepEqual([again.status, again.body.err], [409, 'on']);

    const env2 = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const c = await loggedIn(env2);
    await c.post('password/check', { password: PASSWORD });
    const s2 = await c.post('totp/start', {});
    clock.add(SETUP_MAX + SEC);
    await c.post('password/check', { password: PASSWORD });
    const late = await c.post('totp/on', { code: totpOf(fromBase32(s2.body.key), Date.now()) });
    assert.deepEqual([late.status, late.body.err], [409, 'setup']);
    assert.equal((await c.get('totp')).body.on, false);
  });

  test("TURN ON ends this admin's other logins, which never gave a code; this one goes on, and so do the other admins'", async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const b = await loggedIn(env);
    const other = new Browser(env, { ip: '203.0.113.8' });
    const third = new Browser(env, { ip: '203.0.113.9' });
    for (const x of [other, third]) assert.equal((await x.post('login', { name: 'owner', password: PASSWORD })).status, 200);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.10' });
    await b.post('password/check', { password: PASSWORD });
    const s = await b.post('totp/start', {});
    const secret = fromBase32(s.body.key);
    assert.equal((await b.post('totp/on', { code: totpOf(secret, Date.now() + 5 * STEP_S * SEC) })).status, 401);
    for (const x of [other, third]) assert.equal((await x.get('me')).status, 200, 'a wrong code, or a setup alone, ends no login');
    const on = await b.post('totp/on', { code: totpOf(secret, Date.now()) });
    assert.deepEqual(on.body, { ok: true, on: true, at: T0, ended: 2 });
    for (const x of [other, third]) {
      assert.equal((await x.get('me')).status, 401, 'logged in with the password alone: over');
      assert.equal((await x.post('user/coins', { id: 'a'.repeat(32), action: 'add', wallet: 'deposit', amount: 1, reason: 'x', op: 'o'.repeat(16) })).status, 401);
    }
    assert.equal((await b.get('me')).status, 200, 'the login that turned it on');
    assert.equal((await helper.get('me')).status, 200, 'another admin');
    assert.deepEqual((await b.get('sessions')).body.list.map((x) => x.current), [true]);
  });

  test('in the panel: TURN ON says that the other logins end, and then how many did', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const b = await loggedIn(env);
    const other = new Browser(env, { ip: '203.0.113.12' });
    assert.equal((await other.post('login', { name: 'owner', password: PASSWORD })).status, 200);
    const page = await openPage(env, b, '#/admin');
    assert.match(page.text(), /LOGINS/);
    await page.press('TURN ON');
    page.type('YOUR PASSWORD', PASSWORD);
    await page.press('NEXT');
    assert.match(page.text(page.sheet()), /ends your logins on other phones and computers/);
    const key = page.texts(page.sheet()).find((t) => /^([A-Z2-7]{4} ){7}[A-Z2-7]{4}$/.test(t));
    assert.ok(key, 'the setup key is shown');
    page.type('CODE FROM THE APP', totpOf(fromBase32(key), Date.now()));
    await page.press('TURN ON');
    assert.ok(!page.sheet(), 'the sheet closes');
    assert.equal(page.toast(), 'Two-step login is on: every login asks for a code. 1 other login ended.');
    assert.match(page.text(), /ON since/);
    assert.equal((await other.get('me')).status, 401);
  });

  test('a setup never replaces the secret in use: a start that races TURN ON writes nothing, and a setup left next to it is refused', async () => {
    // (1) a start that read "off" just before the admin's own TURN ON landed: its write needs the
    // state it read, so it changes nothing and answers 409 "on"
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const b = await loggedIn(env);
    await b.post('password/check', { password: PASSWORD });
    const mine = await b.post('totp/start', {});
    const secret = fromBase32(mine.body.key);
    const realBatch = env.DB.batch.bind(env.DB);
    let raced = false;
    env.DB.batch = async (list) => {
      if (!raced && list.some((st) => /SET totp_new = \?2/.test(st.sql))) {
        raced = true; // the admin's TURN ON commits between this start's read and its write
        q(env, "UPDATE admin_users SET totp = totp_new, totp_at = ?, totp_step = 1, totp_new = '', totp_new_at = 0 WHERE name = 'owner'", Date.now());
      }
      return realBatch(list);
    };
    const on = q1(env, "SELECT totp_new FROM admin_users WHERE name = 'owner'").totp_new;
    const r = await b.post('totp/start', {});
    env.DB.batch = realBatch;
    assert.equal(raced, true);
    assert.deepEqual([r.status, r.body.err, r.body.key], [409, 'on', undefined]);
    assert.deepEqual(q1(env, "SELECT totp, totp_new, totp_new_at FROM admin_users WHERE name = 'owner'"), { totp: on, totp_new: '', totp_new_at: 0 }, 'no setup next to the secret in use');
    assert.equal(logRows(env, 'totp_setup').length, 1, 'only the first start wrote its audit row');
    clock.add(STEP_S * SEC);
    assert.equal((await login(env, { name: 'owner', password: PASSWORD, code: totpOf(secret, Date.now()) })).status, 200);

    // (2) a setup somehow left next to the secret in use: its code is refused (409 "on"), the secret
    // in use stays, and only a code of the secret in use logs in or turns it off
    const env2 = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { b: c, secret: inUse } = await withTotp(env2);
    const other = randomBytes(20);
    const sealedOther = await seal(await totpKey(env2), 'owner', other);
    const kept = q1(env2, "SELECT totp FROM admin_users WHERE name = 'owner'").totp;
    q(env2, "UPDATE admin_users SET totp_new = ?, totp_new_at = ? WHERE name = 'owner'", sealedOther, Date.now());
    clock.add(STEP_S * SEC);
    const beside = new Browser(env2, { ip: '203.0.113.11' });
    assert.equal((await beside.post('login', { name: 'owner', password: PASSWORD, code: totpOf(inUse, Date.now()) })).status, 200);
    await c.post('password/check', { password: PASSWORD });
    const swap = await c.post('totp/on', { code: totpOf(other, Date.now()) });
    assert.deepEqual([swap.status, swap.body.err], [409, 'on']);
    assert.equal((await beside.get('me')).status, 200, 'a TURN ON that was refused ends no login');
    assert.equal(q1(env2, "SELECT totp FROM admin_users WHERE name = 'owner'").totp, kept, 'the secret in use is not replaced');
    assert.equal(logRows(env2, 'totp_on').length, 1);
    assert.equal((await login(env2, { name: 'owner', password: PASSWORD, code: totpOf(other, Date.now()) })).status, 401);
    clock.add(STEP_S * SEC);
    assert.equal((await login(env2, { name: 'owner', password: PASSWORD, code: totpOf(inUse, Date.now()) })).status, 200);
  });
});

describe('the login with two-step login on', () => {
  test('the password alone: 401 "code", nothing counted; a wrong code: counted, with the audit row; the right code logs in, once', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { secret } = await withTotp(env);
    clock.add(STEP_S * SEC);
    let r = await login(env, { name: 'owner', password: PASSWORD });
    assert.deepEqual([r.status, r.body.err, r.body.wrong], [401, 'code', undefined]);
    assert.equal(r.headers.get('set-cookie'), null, 'no session without the code');
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 0, 'a right password without its code is no failure');
    r = await login(env, { name: 'owner', password: 'not the password', code: totpOf(secret, Date.now()) });
    assert.deepEqual([r.status, r.body.err], [401, 'login'], 'a wrong password with a right code: the password decides first');
    r = await login(env, { name: 'owner', password: PASSWORD, code: totpOf(secret, Date.now() + 9 * STEP_S * SEC) });
    assert.deepEqual([r.status, r.body.err, r.body.wrong], [401, 'code', true]);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 2, 'the wrong password and the wrong code are both failures');
    assert.equal(logRows(env, 'code_wrong').length, 1, 'the owner sees that somebody had the password');
    const code = totpOf(secret, Date.now());
    r = await login(env, { name: 'owner', password: PASSWORD, code });
    assert.equal(r.status, 200);
    assert.ok(r.headers.get('set-cookie'));
    assert.equal(logRows(env, 'login').at(-1).detail.code, true);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 0, "the right login clears the IP's failures");
    r = await login(env, { name: 'owner', password: PASSWORD, code });
    assert.deepEqual([r.status, r.body.wrong], [401, true], 'the same code again (seen over a shoulder): refused');
    clock.add(STEP_S * SEC);
    assert.equal((await login(env, { name: 'owner', password: PASSWORD, code: totpOf(secret, Date.now()) })).status, 200, "the next step's code");
  });

  test('two logins at once with the same code: one gets in', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { secret } = await withTotp(env);
    clock.add(STEP_S * SEC);
    const code = totpOf(secret, Date.now());
    const rs = await Promise.all([1, 2, 3, 4].map((i) => login(env, { name: 'owner', password: PASSWORD, code }, `198.51.100.${i}`)));
    assert.deepEqual(rs.map((r) => r.status).sort(), [200, 401, 401, 401]);
  });

  test(`${FAIL_IP_MAX} wrong codes from one IP lock it as wrong passwords do: the right password and code wait too`, async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { secret } = await withTotp(env);
    clock.add(STEP_S * SEC);
    for (let i = 0; i < FAIL_IP_MAX; i++) {
      const r = await login(env, { name: 'owner', password: PASSWORD, code: String(100000 + i) });
      assert.equal(r.status, 401);
    }
    const r = await login(env, { name: 'owner', password: PASSWORD, code: totpOf(secret, Date.now()) });
    assert.deepEqual([r.status, r.body.err, r.body.wait], [429, 'slow', LOCK / 1000]);
    assert.equal((await login(env, { name: 'owner', password: PASSWORD, code: totpOf(secret, Date.now()) }, '192.0.2.9')).status, 200, 'another IP');
  });

  test('a code of another shape: 400 before anything is checked', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    await withTotp(env);
    for (const code of ['12345', 'abcdef', 123456, '1'.repeat(17)]) {
      const r = await login(env, { name: 'owner', password: PASSWORD, code });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], String(code));
    }
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 0);
  });

  test("an admin without two-step login logs in as before, also with a code sent (it is not looked at)", async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    await withTotp(env, 'owner');
    await addAdmin(env, 'second');
    assert.equal((await login(env, { name: 'second', password: PASSWORD })).status, 200);
    assert.equal((await login(env, { name: 'second', password: PASSWORD, code: '123456' })).status, 200);
  });
});

describe('turning it off, and the reset', () => {
  test('TURN OFF needs the password again and a right code (a wrong one counted); then the password alone logs in', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { b, secret } = await withTotp(env);
    clock.add(REAUTH_MAX + SEC);
    let r = await b.post('totp/off', { code: totpOf(secret, Date.now()) });
    assert.deepEqual([r.status, r.body.err], [403, 'reauth']);
    await b.post('password/check', { password: PASSWORD });
    r = await b.post('totp/off', { code: totpOf(secret, Date.now() + 4 * STEP_S * SEC) });
    assert.deepEqual([r.status, r.body.wrong], [401, true]);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 1);
    r = await b.post('totp/off', { code: totpOf(secret, Date.now()) });
    assert.deepEqual(r.body, { ok: true, on: false });
    assert.deepEqual(q1(env, "SELECT totp, totp_at, totp_step FROM admin_users WHERE name = 'owner'"), { totp: '', totp_at: 0, totp_step: 0 });
    assert.equal(logRows(env, 'totp_off').length, 1);
    assert.equal((await login(env, { name: 'owner', password: PASSWORD })).status, 200);
    r = await b.post('totp/off', { code: totpOf(secret, Date.now()) });
    assert.deepEqual([r.status, r.body.err], [409, 'off']);
  });

  test("the owner's reset: a new ADMIN_TOTP_KEY; the next right password logs in alone, turns it off for that admin and writes totp_void", async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    await withTotp(env);
    env.ADMIN_TOTP_KEY = KEY();
    let r = await login(env, { name: 'owner', password: 'not the password' });
    assert.equal(r.status, 401, 'a wrong password changes nothing');
    assert.notEqual(q1(env, "SELECT totp FROM admin_users WHERE name = 'owner'").totp, '');
    r = await login(env, { name: 'owner', password: PASSWORD });
    assert.equal(r.status, 200);
    assert.equal(q1(env, "SELECT totp FROM admin_users WHERE name = 'owner'").totp, '');
    assert.equal(logRows(env, 'totp_void').length, 1);
    const b = new Browser(env);
    await b.login();
    assert.deepEqual((await b.get('totp')).body, { ok: true, on: false, at: 0, ready: true, setup: 0 });
    assert.equal(logRows(env, 'totp_void').length, 1, 'written once');
  });

  test('a deleted or damaged ADMIN_TOTP_KEY is no reset: an admin with it on is refused (503), nothing is cleared; a new usable key then resets', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { b, secret } = await withTotp(env);
    await addAdmin(env, 'second');
    const sealed = q1(env, "SELECT totp FROM admin_users WHERE name = 'owner'").totp;
    for (const k of [undefined, '', 'not base64 at all', randomBytes(16).toString('base64')]) {
      if (k === undefined) delete env.ADMIN_TOTP_KEY;
      else env.ADMIN_TOTP_KEY = k;
      clock.set(Date.now() + STEP_S * SEC);
      for (const body of [{ name: 'owner', password: PASSWORD }, { name: 'owner', password: PASSWORD, code: totpOf(secret, Date.now()) }]) {
        const r = await login(env, body);
        assert.deepEqual([r.status, r.body.err, r.headers.get('set-cookie')], [503, 'totp_key', null], `key ${String(k).slice(0, 8)}`);
      }
      assert.equal((await login(env, { name: 'second', password: PASSWORD })).status, 200, 'an admin without it logs in as before');
      assert.equal(q1(env, "SELECT totp FROM admin_users WHERE name = 'owner'").totp, sealed, 'still on');
      assert.deepEqual((await b.get('totp')).body, { ok: true, on: true, at: T0, ready: false, setup: 0 });
      await b.post('password/check', { password: PASSWORD });
      const off = await b.post('totp/off', { code: totpOf(secret, Date.now()) });
      assert.deepEqual([off.status, off.body.err], [503, 'totp_key']);
    }
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_fails').n, 0, 'a right password is no failure');
    assert.equal(logRows(env, 'totp_void').length, 0);
    env.ADMIN_TOTP_KEY = KEY();
    const r = await login(env, { name: 'owner', password: PASSWORD });
    assert.equal(r.status, 200);
    assert.equal(logRows(env, 'totp_void').length, 1);
  });

  test('a sealed secret copied into another admin\'s row does not open there: no code of the first admin logs the second in', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    await withTotp(env, 'owner');
    await addAdmin(env, 'second');
    env.DB.db.exec("UPDATE admin_users SET totp = (SELECT totp FROM admin_users WHERE name = 'owner'), totp_at = 1 WHERE name = 'second'");
    const r = await login(env, { name: 'second', password: PASSWORD });
    assert.equal(r.status, 200, 'it is no secret of this admin: void, as after a reset');
    assert.equal(logRows(env, 'totp_void').length, 1);
  });

  test('nothing secret in any answer after TURN ON but the setup key itself, shown once', async () => {
    const env = adminEnv({ ADMIN_TOTP_KEY: KEY() });
    const { b, shown } = await withTotp(env);
    const b32 = shown.key.replace(/ /g, '');
    const answers = [];
    for (const name of ['me', 'totp', 'sessions', 'log', 'home']) answers.push((await b.get(name)).text);
    const all = answers.join('\n');
    for (const secret of [b32, env.ADMIN_TOTP_KEY, q1(env, "SELECT totp FROM admin_users WHERE name = 'owner'").totp]) {
      assert.ok(!all.includes(secret), `an answer shows ${secret.slice(0, 6)}...`);
    }
  });
});
