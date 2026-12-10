// WITHDRAW: a request for WINNING coins only, recorded for the owner to pay by hand; its state and
// the owner's note show in /v1/tx (while it waits: when it comes back by itself, MONEY_AUTO W2;
// test/withdraw_auto.test.mjs has the rules around it). The amounts come from the runtime setting
// withdraw_amounts.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { WITHDRAWS_PER_DAY } from '../src/config.js';
import { WITHDRAW_NOTE } from '../src/withdraw.js';
import { T0, audit, clock, get, give, makeEnv, makeKeys, players, post, q, setCfg, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

test('a request takes WINNING coins only, is "requested", and shows in /v1/tx with its state and note', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'W');
  give(env, a, 30, 250); // 30 deposit, 250 winning
  const r = await post(env, a, '/v1/withdraw', { upi: ' me@okaxis ', amount: 100 });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.match(r.body.wid, /^WD[0-9A-F]{16}$/);
  // (the automatic return is off, the default: the request waits for the owner's answer, until 0 and
  // no CANCEL; with it on, test/withdraw_auto.test.mjs)
  assert.deepEqual({ ...r.body, wid: 'x', now: 0 }, {
    ok: true, wid: 'x', amount: 100, state: 'requested', note: WITHDRAW_NOTE, coins: 180, win_coins: 150, bought: 0, until: 0, now: 0,
  });
  assert.doesNotMatch(r.body.note, /test|no money/i);
  assert.deepEqual(wallet(env, a), { coins: 180, win_coins: 150, deposit: 30 }, 'the deposit is untouched');
  assert.deepEqual(q(env, 'SELECT pid, upi, amount, state, note, by, done_at FROM withdrawals'), [
    { pid: a.id, upi: 'me@okaxis', amount: 100, state: 'requested', note: '', by: '', done_at: 0 },
  ]);
  assert.deepEqual(q(env, "SELECT d, w, ref, bal FROM ledger WHERE kind = 'withdraw'"), [{ d: -100, w: -100, ref: r.body.wid, bal: 180 }]);
  const t = (await get(env, a, '/v1/tx')).body.rows[0];
  assert.deepEqual(t, {
    at: T0, kind: 'withdraw', d: -100, pd: 0, w: -100, ref: r.body.wid, reason: 'Withdrawal to me@okaxis (requested)',
    withdrawal: { upi: 'me@okaxis', state: 'requested', note: 'Waiting to be paid.', until: 0, cancel: false }, order: null,
  });
  // the owner pays it (the admin panel's write) and the note shows
  q(env, "UPDATE withdrawals SET state = 'paid', note = 'UTR 412233445566', by = 'owner', done_at = ? WHERE wid = ?", T0 + 1, r.body.wid);
  const paid = (await get(env, a, '/v1/tx')).body.rows[0];
  assert.deepEqual([paid.reason, paid.withdrawal], ['Withdrawal to me@okaxis (paid)', { upi: 'me@okaxis', state: 'paid', note: 'UTR 412233445566' }]);
  audit(env);
});

test('a rejected request: its state and reason, and the coins-back row the admin panel writes', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'R');
  give(env, a, 0, 100);
  const { wid } = (await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).body;
  // what the admin panel's REJECT does, in one batch: the state, the note, the coins back to WINNING
  q(env, "UPDATE withdrawals SET state = 'rejected', note = 'UPI ID not found', done_at = ? WHERE wid = ?", T0 + 1, wid);
  q(env, "UPDATE accounts SET coins = coins + 100, win_coins = win_coins + 100 WHERE id = ?", a.id);
  q(env, "INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note) SELECT id, 100, 100, 'withdraw_back', ?, ?, coins, 'UPI ID not found' FROM accounts WHERE id = ?", wid, T0 + 1, a.id);
  const rows = (await get(env, a, '/v1/tx')).body.rows;
  const answered = { upi: 'me@ybl', state: 'rejected', note: 'UPI ID not found' };
  assert.deepEqual(rows.slice(0, 2).map((x) => [x.kind, x.d, x.w, x.reason, x.withdrawal]), [
    ['withdraw_back', 100, 100, 'Withdrawal rejected: UPI ID not found', answered],
    ['withdraw', -100, -100, 'Withdrawal to me@ybl (rejected)', answered],
  ]);
  assert.deepEqual(wallet(env, a), { coins: 100, win_coins: 100, deposit: 0 });
  audit(env);
});

test('402 "win" when the coins are there but not as WINNING coins; 402 "coins" when they are not there at all', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a, b, c] = await players(env, 3, 'N');
  assert.deepEqual(wallet(env, a), { coins: 0, win_coins: 0, deposit: 0 });
  const none = await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
  assert.deepEqual([none.status, none.body.err], [402, 'coins']);
  give(env, b, 500, 99); // plenty of coins, 99 winning
  const win = await post(env, b, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
  assert.deepEqual([win.status, win.body.err], [402, 'win']);
  give(env, c, 0, 60); // 60 winning: short of 100 in every way
  assert.equal((await post(env, c, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).body.err, 'coins');
  assert.deepEqual([wallet(env, b), wallet(env, c)], [{ coins: 599, win_coins: 99, deposit: 500 }, { coins: 60, win_coins: 60, deposit: 0 }]);
  assert.equal(q(env, 'SELECT * FROM withdrawals').length, 0);
  audit(env);
});

test('the amounts are the runtime setting withdraw_amounts (now only 100); the UPI id is checked; 3 a day', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'A');
  give(env, a, 0, 1000);
  for (const body of [
    { upi: 'bad upi', amount: 100 },
    { upi: 'me@ok1', amount: 100 },
    { upi: 'x@y', amount: 100 },
    { upi: 'me@okaxis', amount: 50 },
    { upi: 'me@okaxis', amount: 99 },
    { upi: 'me@okaxis', amount: '100' },
    { upi: 'me@okaxis' },
    { amount: 100 },
  ]) {
    const r = await post(env, a, '/v1/withdraw', body);
    assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(body));
  }
  setCfg(env, 'withdraw_amounts', [50, 100, 200]);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 50 })).status, 200);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 200 })).status, 200);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 100 })).status, 200);
  assert.equal(WITHDRAWS_PER_DAY, 3);
  const slow = await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 100 });
  assert.deepEqual([slow.status, slow.body.err], [429, 'slow']);
  assert.deepEqual(wallet(env, a), { coins: 650, win_coins: 650, deposit: 0 });
  clock.add(24 * 3600 * 1000 + 1);
  assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@okaxis', amount: 100 })).status, 200, 'the next day');
  audit(env);
});

test('two requests at once for the last winning coins: one is taken, never both', async () => {
  for (let round = 0; round < 6; round++) {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' });
    const [a] = await players(env, 1, 'D');
    give(env, a, 40, 150);
    const out = await Promise.all([1, 2].map(() => post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })));
    assert.deepEqual(out.map((o) => o.status).sort(), [200, 402]);
    assert.deepEqual(wallet(env, a), { coins: 90, win_coins: 50, deposit: 40 });
    assert.equal(q(env, 'SELECT * FROM withdrawals').length, 1);
    audit(env);
  }
});

test('the team code route is gone', async () => {
  const env = makeEnv({ TEST_TEAM_CODE: 'C' });
  const [a] = await players(env, 1, 'Z');
  assert.equal((await post(env, a, '/v1/testcoins', { code: 'C' })).status, 404);
});
