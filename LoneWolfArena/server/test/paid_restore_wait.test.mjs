// AFTER RESTORE COINS (src/challenges.js; the runtime setting paid_restore_wait_h): for that many hours after
// RESTORE COINS moved an account into this one it makes and joins no paid room, 403 "moved_wait" {until, msg};
// nothing is written, and what it is in already goes on. 0 (the default): no wait.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { MIN, T0, audit, challenge, clock, get, give, hello, makeEnv, makeKeys, players, post, q, q1, setCfg, startWith, sweep, wallet } from './helpers.mjs';

const HOUR = 60 * MIN;

before(async () => {
  clock.set(T0);
  await makeKeys(64);
});
after(() => clock.restore());

let code = 200000;
const create = (env, p, o = {}) => post(env, p, '/v1/t/create', { code: String(++code), name: 'ROOM', size: 1, fee: 10, ...o });
const join = (env, p, tid) => post(env, p, `/v1/t/${tid}/join`, {});
const books = (env) => JSON.stringify([q(env, 'SELECT id, coins, win_coins FROM accounts ORDER BY id'), q(env, 'SELECT tid, state FROM challenges ORDER BY tid'),
  q(env, 'SELECT tid, pid, st, op FROM entries ORDER BY tid, pid'), q1(env, 'SELECT COUNT(*) AS n FROM ledger').n]);
// `to` restores `from`'s coins with a new code of it
async function restored(env, from, to) {
  const c = (await post(env, from, '/v1/recovery/new', {})).body.recovery;
  const r = await post(env, to, '/v1/recover', { code: c });
  assert.equal(r.status, 200, JSON.stringify(r.body));
}

test('create and join wait after RESTORE COINS, to the millisecond, and write nothing', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 72 });
  const [old, me, host, other] = await players(env, 4);
  give(env, old, 100, 50);
  const tid = await challenge(env, host);
  await restored(env, old, me);
  for (const call of [() => create(env, me), () => join(env, me, tid)]) {
    const was = books(env);
    const r = await call();
    assert.deepEqual([r.status, r.body.err, r.body.until], [403, 'moved_wait', q1(env, "SELECT at FROM ledger WHERE pid = ? AND kind = 'recover_in'", me.id).at + 72 * HOUR]);
    assert.match(r.body.msg, /^RESTORE COINS was used on this phone: paid rooms open on \d+ [A-Z][a-z]{2}, \d\d:\d\d IST\. Free matches are open\.$/);
    assert.ok(r.body.msg.length <= 120, 'one line of the game');
    assert.equal(books(env), was, 'nothing written');
  }
  assert.equal((await join(env, other, tid)).status, 200, 'nobody else waits');
  clock.add(72 * HOUR + 1);
  const mine = await create(env, me);
  assert.equal(mine.status, 200, JSON.stringify(mine.body));
  audit(env);
});

test('0: no wait; switched on later it counts from the restore that was made before', async () => {
  clock.set(T0);
  const env = makeEnv({}, {});
  const [a, b, c, d] = await players(env, 4);
  await restored(env, a, b);
  assert.equal((await create(env, b)).status, 200, '0: no wait');
  await restored(env, c, d);
  clock.add(HOUR);
  setCfg(env, 'paid_restore_wait_h', 72);
  const r = await create(env, d);
  assert.deepEqual([r.status, r.body.err, r.body.until], [403, 'moved_wait', T0 + 72 * HOUR]);
  audit(env);
});

test('a restore that brought no coins counts too, as for a withdrawal: what the old account still gets comes to this wallet', async () => {
  clock.set(T0);
  const env = makeEnv({ WITHDRAW_AUTO_RETURN: 'true', TEST_MODE: 'false' }, { paid_restore_wait_h: 72, withdraw_min_bought: 0, signup_bonus: 0 });
  const [old, me, host] = await players(env, 3);
  give(env, old, 0, 100);
  give(env, host, 100);
  assert.equal((await post(env, old, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).status, 200);
  clock.add(70 * HOUR);
  await restored(env, old, me); // (0 coins: they wait in the withdrawal)
  const until = Date.now() + 72 * HOUR;
  clock.add(3 * HOUR);
  await sweep(env); // (nobody paid it in 3 days: its diamonds go to the account the player uses now)
  assert.deepEqual(wallet(env, me), { coins: 100, win_coins: 100, deposit: 0 });
  const tid = await challenge(env, host);
  for (const r of [await create(env, me), await join(env, me, tid)]) assert.deepEqual([r.status, r.body.err, r.body.until], [403, 'moved_wait', until]);
  assert.deepEqual(wallet(env, me), { coins: 100, win_coins: 100, deposit: 0 });
  audit(env);
});

test('a second move starts the wait again, for the account the coins are in now', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 72 });
  const [a, b, c] = await players(env, 3);
  await restored(env, a, b);
  clock.add(71 * HOUR);
  await restored(env, b, c);
  const until = Date.now() + 72 * HOUR;
  clock.add(2 * HOUR);
  const r = await create(env, c);
  assert.deepEqual([r.status, r.body.err, r.body.until], [403, 'moved_wait', until]);
  clock.set(until - 1);
  assert.equal((await create(env, c)).body.err, 'moved_wait', 'the last millisecond');
  clock.set(until);
  assert.equal((await create(env, c)).status, 200, 'the moment it names');
  audit(env);
});

test('a room comes first or the restore does: an open room keeps RESTORE COINS out, and one that is left is not joined again before the time', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 72 });
  const [old, me, host] = await players(env, 3);
  const { recovery } = (await post(env, old, '/v1/recovery/new', {})).body;
  const mine = (await create(env, me)).body.tid;
  const busy = await post(env, me, '/v1/recover', { code: recovery });
  assert.deepEqual([busy.status, busy.body.err, busy.body.mine], [409, 'busy', true]);
  assert.equal((await post(env, me, `/v1/t/${mine}/cancel`, {})).status, 200);
  const tid = await challenge(env, host);
  assert.equal((await join(env, me, tid)).status, 200);
  assert.equal((await post(env, me, `/v1/t/${tid}/leave`, {})).status, 200);
  assert.equal((await post(env, me, '/v1/recover', { code: recovery })).status, 200);
  const was = books(env);
  for (const r of [await join(env, me, tid), await create(env, me)]) assert.deepEqual([r.status, r.body.err], [403, 'moved_wait']);
  assert.equal(books(env), was);
  audit(env);
});

test('RESTORE COINS and a room at the same moment: one of the two, never both', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 72, max_accounts: 1000 });
  for (let i = 0; i < 8; i++) {
    const [old, me, h] = await players(env, 3, `S${i}`);
    const { recovery } = (await post(env, old, '/v1/recovery/new', {})).body;
    const tid = i % 2 ? await challenge(env, h) : '';
    const room = () => (tid ? join(env, me, tid) : create(env, me));
    const back = () => post(env, me, '/v1/recover', { code: recovery });
    const [r, b] = await Promise.all(i % 4 < 2 ? [room(), back()] : [back(), room()].reverse());
    if (r.status === 200) assert.deepEqual([b.status, b.body.err, b.body.mine], [409, 'busy', true]);
    else assert.deepEqual([r.status, r.body.err, b.status], [403, 'moved_wait', 200]);
    audit(env);
  }
});

test('a room that was open before the wait was switched on goes on: its host invites and starts it', async () => {
  clock.set(T0);
  const env = makeEnv({}, {});
  const [old, host, guest] = await players(env, 3);
  await restored(env, old, host);
  const tid = await challenge(env, host, [guest]);
  setCfg(env, 'paid_restore_wait_h', 72);
  clock.add(MIN);
  assert.equal((await post(env, host, `/v1/t/${tid}/invite`, {})).status, 200);
  await startWith(env, host, tid, [[host, 0], [guest, 1]]);
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'started');
  audit(env);
});

test('a restore into an earlier life of the same id does not count: the account made again is a new one', async () => {
  clock.set(T0);
  const env = makeEnv({}, { paid_restore_wait_h: 72, signup_bonus: 0 });
  const [old, me] = await players(env, 2);
  await restored(env, old, me);
  assert.equal((await create(env, me)).body.err, 'moved_wait');
  clock.add(MIN);
  q(env, 'DELETE FROM accounts WHERE id = ?', me.id); // (the panel's DELETE: its ledger rows stay)
  clock.add(MIN);
  assert.equal((await hello(env, me)).status, 200);
  give(env, me, 20);
  const r = await create(env, me);
  assert.equal(r.status, 200, JSON.stringify(r.body));
});

test('who is in a room already stays in it: a second JOIN answers ok, the leave pays back', async () => {
  clock.set(T0);
  const env = makeEnv({}, {});
  const [old, me, host] = await players(env, 3);
  await restored(env, old, me);
  const tid = await challenge(env, host);
  assert.equal((await join(env, me, tid)).status, 200);
  setCfg(env, 'paid_restore_wait_h', 72); // (switched on while he is in)
  clock.add(MIN);
  assert.equal((await join(env, me, tid)).status, 200, 'the same JOIN again');
  const w = wallet(env, me).coins;
  assert.equal((await post(env, me, `/v1/t/${tid}/leave`, {})).status, 200);
  assert.ok(wallet(env, me).coins > w, 'the fee came back');
  assert.equal((await join(env, me, tid)).body.err, 'moved_wait', 'a new one waits');
  assert.ok(!('paid_restore_wait_h' in (await get(env, me, '/v1/status')).body.cfg), 'not in what the game is told');
  audit(env);
});
