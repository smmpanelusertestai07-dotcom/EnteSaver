import assert from 'node:assert/strict';
import { before, test } from 'node:test';
import { T0, audit, clock, get, makeEnv, makeKeys, players, post, q, q1 } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(6);
});
const coins = (env, p) => q1(env, 'SELECT coins FROM accounts WHERE id = ?', p.id).coins;

test('withdraw: TEST MODE records the request, takes coins, shows in /v1/tx; checks', async () => {
  const env = makeEnv();
  const [a] = await players(env, 1, 'W');
  q(env, 'UPDATE accounts SET coins = coins + 1000 WHERE id = ?', a.id);
  q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, 1000, 'admin', '', 0, coins FROM accounts WHERE id = ?", a.id);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'bad upi', amount: 50 })).status, 400);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 70 })).status, 400);
  const r = await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 100 });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal(r.body.state, 'test');
  assert.match(r.body.note, /no money/);
  assert.equal(coins(env, a), 1100);
  const w = q(env, 'SELECT upi, amount, state FROM withdrawals');
  assert.deepEqual(w, [{ upi: 'me@okaxis', amount: 100, state: 'test' }]);
  const t = await get(env, a, '/v1/tx');
  assert.equal(t.body.rows[0].reason, 'Withdrawal to me@okaxis (TEST - no money sent)');
  assert.equal(t.body.rows[0].d, -100);
  await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 50 });
  await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 50 });
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 50 })).body.err, 'slow');
  audit(env);
});

test('withdraw needs enough coins', async () => {
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'N');
  assert.equal(coins(env, a), 0);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 50 })).body.err, 'coins');
});

test('the team code route is gone', async () => {
  const env = makeEnv({ TEST_TEAM_CODE: 'C' });
  const [a] = await players(env, 1, 'Z');
  assert.equal((await post(env, a, '/v1/testcoins', { code: 'C' })).status, 404);
});
