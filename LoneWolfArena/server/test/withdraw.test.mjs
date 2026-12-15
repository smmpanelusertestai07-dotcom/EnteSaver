// WITHDRAW: a request for WINNING coins only, recorded for the owner to pay by hand; its state and
// the owner's note show in /v1/tx (while it waits: when it comes back by itself, MONEY_AUTO W2;
// test/withdraw_auto.test.mjs has the rules around it). The amounts come from the runtime setting
// withdraw_amounts.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { MINUTE, WITHDRAWS_PER_DAY } from '../src/config.js';
import { forgetSettings } from '../src/settings.js';
import { WITHDRAW_NOTE } from '../src/withdraw.js';
import { Player, T0, audit, clock, get, give, hello, makeEnv, makeKeys, players, post, q, q1, setCfg, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(20);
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

// ---- the wait after RESTORE COINS and the day's count: both inside the batch that takes the coins

const HOUR = 60 * MINUTE;
const WAIT_H = 6; // the setting withdraw_restore_wait_h in these tests (any number of hours)
const ask = (env, p, body = {}) => post(env, p, '/v1/withdraw', { upi: 'me@ybl', amount: 100, ...body });

// RESTORE COINS into p from a new account (its own address) that holds `win` WINNING coins; the
// account the code was of is returned (closed by the move).
async function restoreInto(env, p, name, ip, win) {
  const old = new Player(name, { ip });
  const h = await hello(env, old);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  give(env, old, 0, win);
  const r = await post(env, p, '/v1/recover', { code: h.body.recovery });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return old;
}

// The admin panel's DELETE as it leaves the database (admin/src/users.js): the audit row, what is
// left written off, the account row gone (its ledger and withdrawal rows stay for the books).
function deleteAccount(env, p, at = Date.now()) {
  const a = q1(env, 'SELECT coins, win_coins, paid_coins FROM accounts WHERE id = ?', p.id);
  q(env, "INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (?, 'owner', 'delete', ?, '{}', 'asked to', ?, '')", at, p.id, `op-delete-${p.id}-${at}`);
  if (a.coins > 0 || a.paid_coins > 0) {
    q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal, note) VALUES (?, ?, ?, ?, 'writeoff', 'L1', ?, 0, 'asked to')", p.id, -a.coins, -a.paid_coins, -a.win_coins, at);
  }
  q(env, 'DELETE FROM restores WHERE pid = ?', p.id);
  q(env, 'DELETE FROM accounts WHERE id = ?', p.id);
}

test('withdraw: refused while the restore wait runs (403 off, why restored, until)', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  setCfg(env, 'withdraw_restore_wait_h', WAIT_H);
  const [b] = await players(env, 1, 'RW');
  clock.add(MINUTE);
  await restoreInto(env, b, 'RW-OLD', '192.0.2.31', 300);
  const at = Date.now();
  assert.deepEqual(q(env, "SELECT pid, at FROM ledger WHERE kind = 'recover_in'"), [{ pid: b.id, at }]);
  const want = { ok: false, err: 'off', what: 'withdraw', why: 'restored', until: at + WAIT_H * HOUR, now: 0 };
  for (const [later, body] of [[0, {}], [HOUR, {}], [2 * HOUR, { op: 'restore-wait-op-0001' }]]) {
    clock.set(at + later);
    const r = await ask(env, b, body);
    assert.equal(r.status, 403, JSON.stringify(r.body));
    assert.deepEqual({ ...r.body, now: 0 }, want, JSON.stringify(body));
  }
  assert.deepEqual(wallet(env, b), { coins: 300, win_coins: 300, deposit: 0 }, 'nothing taken');
  assert.equal(q(env, 'SELECT * FROM withdrawals').length, 0);
  assert.equal(q(env, "SELECT * FROM ledger WHERE kind = 'withdraw'").length, 0);
  audit(env);
});

test('withdraw: allowed after it (the restore wait is over)', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  setCfg(env, 'withdraw_restore_wait_h', WAIT_H);
  const [b] = await players(env, 1, 'RA');
  await restoreInto(env, b, 'RA-OLD', '192.0.2.32', 300);
  const until = Date.now() + WAIT_H * HOUR;
  clock.set(until - 1);
  const early = await ask(env, b);
  assert.deepEqual([early.status, early.body.why, early.body.until], [403, 'restored', until], 'until the last moment');
  clock.set(until);
  const r = await ask(env, b);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.deepEqual([r.body.state, r.body.coins, r.body.win_coins], ['requested', 200, 200]);
  assert.equal(q(env, 'SELECT * FROM withdrawals').length, 1);
  audit(env);
});

test('withdraw: no wait when the setting is 0', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [b] = await players(env, 1, 'RZ');
  await restoreInto(env, b, 'RZ-OLD', '192.0.2.33', 300);
  assert.equal((await ask(env, b)).status, 200, 'no row: the default, no wait');
  setCfg(env, 'withdraw_restore_wait_h', 0);
  assert.equal((await ask(env, b)).status, 200, 'a row with 0');
  assert.deepEqual(wallet(env, b), { coins: 100, win_coins: 100, deposit: 0 });
  audit(env);
});

test('withdraw: only the account restored into waits', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  setCfg(env, 'withdraw_restore_wait_h', WAIT_H);
  const [b, c] = await players(env, 2, 'RO');
  const old = await restoreInto(env, b, 'RO-OLD', '192.0.2.34', 300);
  give(env, c, 0, 300);
  clock.add(HOUR);
  assert.equal((await ask(env, c)).status, 200, 'an account nothing was restored into');
  assert.equal((await ask(env, b)).body.why, 'restored');
  assert.equal((await ask(env, old)).body.err, 'closed', 'the account the code was of is closed');
  assert.deepEqual([wallet(env, b), wallet(env, c)], [{ coins: 300, win_coins: 300, deposit: 0 }, { coins: 200, win_coins: 200, deposit: 0 }]);
  assert.deepEqual(q(env, 'SELECT pid FROM withdrawals'), [{ pid: c.id }]);
  audit(env);
});

test('withdraw: a restore into an earlier life of the same id does not count (nor its requests of the day)', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const p = new Player('LIFE', { ip: '192.0.2.35' });
  assert.equal((await hello(env, p)).status, 200);
  await restoreInto(env, p, 'LIFE-OLD', '192.0.2.36', 300);
  for (let i = 0; i < WITHDRAWS_PER_DAY; i++) assert.equal((await ask(env, p)).status, 200, 'no wait yet');
  // the wait goes on; the account is deleted and the same phone makes it again, the same id
  setCfg(env, 'withdraw_restore_wait_h', WAIT_H);
  clock.add(MINUTE);
  deleteAccount(env, p);
  clock.add(MINUTE);
  p.ip = '192.0.2.37';
  assert.equal((await hello(env, p)).status, 200);
  assert.equal(q1(env, 'SELECT created FROM accounts WHERE id = ?', p.id).created, T0 + 2 * MINUTE);
  give(env, p, 0, 200);
  clock.add(MINUTE);
  const r = await ask(env, p);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.deepEqual(wallet(env, p), { coins: 100, win_coins: 100, deposit: 0 });
  assert.equal(q(env, 'SELECT * FROM withdrawals WHERE pid = ?', p.id).length, WITHDRAWS_PER_DAY + 1);
  audit(env);
});

test("withdraw: the day's requests are counted inside the batch", async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'DB');
  give(env, a, 0, 1000);
  // the day's other requests land after this request's first count and before its batch
  const batch = env.DB.batch.bind(env.DB);
  let first = true;
  env.DB.batch = async (list) => {
    if (first) {
      first = false;
      for (let i = 0; i < WITHDRAWS_PER_DAY; i++) assert.equal((await ask(env, a)).status, 200);
    }
    return batch(list);
  };
  const r = await ask(env, a);
  env.DB.batch = batch;
  assert.equal(first, false, 'the batch ran');
  assert.deepEqual([r.status, r.body.err], [429, 'slow']);
  assert.equal(q(env, 'SELECT * FROM withdrawals').length, WITHDRAWS_PER_DAY);
  assert.deepEqual(wallet(env, a), { coins: 700, win_coins: 700, deposit: 0 });
  audit(env);
});

test('withdraw: the day cap holds for two requests in one moment', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'DM');
  give(env, a, 0, 1000);
  for (let i = 1; i < WITHDRAWS_PER_DAY; i++) assert.equal((await ask(env, a)).status, 200);
  // both pass the first count: their batches run only once both are there
  const batch = env.DB.batch.bind(env.DB);
  const held = [];
  env.DB.batch = (list) =>
    new Promise((resolve, reject) => {
      held.push(() => batch(list).then(resolve, reject));
      if (held.length === 2) for (const go of held.splice(0)) go();
    });
  const out = await Promise.all([1, 2].map(() => ask(env, a)));
  env.DB.batch = batch;
  assert.deepEqual(out.map((o) => `${o.status} ${o.body.err ?? o.body.state}`).sort(), ['200 requested', '429 slow']);
  assert.equal(q(env, 'SELECT * FROM withdrawals').length, WITHDRAWS_PER_DAY);
  assert.deepEqual(wallet(env, a), { coins: 700, win_coins: 700, deposit: 0 });
  audit(env);
});

test('withdraw: answers 503 when the settings could not be read', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' });
  const [a] = await players(env, 1, 'FB');
  give(env, a, 0, 300);
  const prepare = env.DB.prepare.bind(env.DB);
  env.DB.prepare = (sql) => {
    if (/\bFROM config\b/.test(sql)) throw new Error('D1 down');
    return prepare(sql);
  };
  forgetSettings(env);
  const r = await ask(env, a);
  assert.deepEqual([r.status, r.body.err, r.body.msg], [503, 'maintenance', 'Please try again in a minute.']);
  assert.deepEqual(wallet(env, a), { coins: 300, win_coins: 300, deposit: 0 });
  assert.equal(q(env, 'SELECT * FROM withdrawals').length, 0);
  env.DB.prepare = prepare;
  forgetSettings(env);
  assert.equal((await ask(env, a)).status, 200, 'once the settings are read again');
  audit(env);
});
