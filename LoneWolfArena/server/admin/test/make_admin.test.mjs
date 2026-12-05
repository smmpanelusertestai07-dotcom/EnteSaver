// tools/make_admin.mjs: the first admin user (or a new password for one) as ONE SQL statement made
// from the environment or stdin, never the command line; the password never shown or written; the
// statement works on the real schema and the panel's login takes the password.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { after, before, test } from 'node:test';
import { ITER } from '../src/password.js';
import { MIN, T0, clock, q } from '../../test/helpers.mjs';
import { Browser, adminEnv } from './helpers.mjs';

before(() => clock.set(T0));
after(() => clock.restore());

const TOOL = fileURLToPath(new URL('../tools/make_admin.mjs', import.meta.url));
const GOOD = 'a long and private passphrase 42';

function run({ env = {}, input = '', args = [] } = {}) {
  const r = spawnSync(process.execPath, [TOOL, ...args], {
    input,
    encoding: 'utf8',
    env: { PATH: process.env.PATH, ...env },
    timeout: 30000,
  });
  return { code: r.status, out: r.stdout, err: r.stderr };
}

const STATEMENT = /^INSERT INTO admin_users \(name, salt, hash, iter, created, changed\) VALUES \('([a-z0-9_.-]+)', '([0-9a-f]{32})', '([0-9a-f]{64})', (\d+), (\d+), (\d+)\) ON CONFLICT \(name\) DO UPDATE SET salt = excluded\.salt, hash = excluded\.hash, iter = excluded\.iter, changed = excluded\.changed;\n$/;

test('from the environment: one statement with a salt and a hash, never the password; the panel then logs in with it', async () => {
  const r = run({ env: { WA_ADMIN_NAME: ' Owner ', WA_ADMIN_PASSWORD: GOOD } });
  assert.equal(r.code, 0, r.err);
  const m = STATEMENT.exec(r.out);
  assert.ok(m, r.out);
  assert.deepEqual([m[1], Number(m[4])], ['owner', ITER]);
  assert.ok(!r.out.includes(GOOD) && !r.err.includes(GOOD), 'the password is shown nowhere');
  const env = adminEnv();
  env.DB.db.exec(r.out);
  assert.deepEqual(q(env, 'SELECT name, iter FROM admin_users'), [{ name: 'owner', iter: ITER }]);
  const b = new Browser(env);
  assert.equal((await b.post('login', { name: 'owner', password: GOOD })).status, 200);
  assert.equal((await new Browser(env, { ip: '198.51.100.3' }).post('login', { name: 'owner', password: `${GOOD}!` })).status, 401);
});

test('from a pipe: the name on the first line, then the password; two runs never share a salt', () => {
  const one = run({ input: `helper\n${GOOD}\n` });
  const two = run({ input: `helper\n${GOOD}\n` });
  assert.equal(one.code, 0, one.err);
  const [a, b] = [STATEMENT.exec(one.out), STATEMENT.exec(two.out)];
  assert.equal(a[1], 'helper');
  assert.notEqual(a[2], b[2], 'a fresh salt each time');
  assert.notEqual(a[3], b[3]);
  const named = run({ env: { WA_ADMIN_NAME: 'third' }, input: `${GOOD}\n` });
  assert.equal(STATEMENT.exec(named.out)[1], 'third', 'the name from the environment, the password from the pipe');
});

test('refused: anything on the command line, a weak password, a bad name; nothing is printed on stdout', () => {
  for (const [o, why] of [
    [{ args: ['owner', GOOD] }, /never on the command line/],
    [{ args: ['--help'] }, /never on the command line/],
    [{ env: { WA_ADMIN_NAME: 'owner', WA_ADMIN_PASSWORD: 'short pass' } }, /at least 12 characters/],
    [{ env: { WA_ADMIN_NAME: 'owner', WA_ADMIN_PASSWORD: 'aaaaaaaaaaaaaaaa' } }, /Too simple/],
    [{ env: { WA_ADMIN_NAME: 'owner', WA_ADMIN_PASSWORD: 'the owner is me, ok' } }, /user name/],
    [{ env: { WA_ADMIN_NAME: 'o', WA_ADMIN_PASSWORD: GOOD } }, /the name/],
    [{ env: { WA_ADMIN_NAME: "x'); DROP TABLE accounts; --", WA_ADMIN_PASSWORD: GOOD } }, /the name/],
    [{ input: '' }, /the name/],
    [{ input: 'owner\n' }, /Type a password|at least 12/],
  ]) {
    const r = run(o);
    assert.equal(r.code, 1, JSON.stringify(o));
    assert.equal(r.out, '', 'no statement');
    assert.match(r.err, why);
  }
});

test('the same name again sets a new password and ends the sessions made before it', async () => {
  const env = adminEnv();
  env.DB.db.exec(run({ env: { WA_ADMIN_NAME: 'owner', WA_ADMIN_PASSWORD: GOOD } }).out);
  const b = new Browser(env);
  assert.equal((await b.post('login', { name: 'owner', password: GOOD })).status, 200);
  clock.add(MIN);
  const NEW = 'another private passphrase 7';
  const r = run({ env: { WA_ADMIN_NAME: 'owner', WA_ADMIN_PASSWORD: NEW } });
  // (the tool stamps the real time; the panel here runs on the test clock)
  env.DB.db.exec(r.out.replace(/, (\d+), (\d+)\) ON CONFLICT/, `, ${Date.now()}, ${Date.now()}) ON CONFLICT`));
  assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_users')[0].n, 1);
  assert.equal((await b.get('me')).status, 401, 'the old session ended');
  assert.equal((await new Browser(env, { ip: '198.51.100.4' }).post('login', { name: 'owner', password: GOOD })).status, 401);
  assert.equal((await new Browser(env, { ip: '198.51.100.5' }).post('login', { name: 'owner', password: NEW })).status, 200);
});
