// GIFTS (SERVER.txt, GIFTS; the contract's part E): the spectator's SEND COINS. DEPOSIT coins only,
// to an open account that is not the sender, one batch with both ledger rows, idempotent by op,
// at most gift_daily_max coins given an IST day.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, IST_OFFSET } from '../src/config.js';
import { Player, T0, audit, buyCoins, clock, get, give, hello, makeEnv, makeKeys, players, post, q, q1, setCfg, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(30);
});
after(() => clock.restore());

const realEnv = (cfg) => makeEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, ...cfg });
let ops = 0;
const newOp = () => `op_${String(++ops).padStart(4, '0')}_0123456789ab`;
const gift = (env, from, to, amount, op = newOp()) => post(env, from, '/v1/gift', { to: typeof to === 'string' ? to : to.id, amount, op });
const W = (coins, win_coins) => ({ coins, win_coins, deposit: coins - win_coins });
const giftRows = (env) => q(env, "SELECT pid, d, w, ref, note FROM ledger WHERE kind = 'gift' ORDER BY n");

describe('a gift', () => {
  test('moves DEPOSIT coins: both ledger rows with the other player\'s name, and a reason on both sides', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'G');
    give(env, a, 30, 50);
    const r = await gift(env, a, b, 10);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(r.body, { ok: true, coins: 70, win_coins: 50, gift: { to: b.id, name: 'G2', amount: 10 }, now: T0 });
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(70, 50), W(10, 0)], 'WINNING untouched on both sides');
    assert.deepEqual(giftRows(env), [
      { pid: a.id, d: -10, w: 0, ref: b.id, note: 'G2' },
      { pid: b.id, d: 10, w: 0, ref: a.id, note: 'G1' },
    ]);
    const mine = (await get(env, a, '/v1/tx')).body.rows[0];
    const theirs = (await get(env, b, '/v1/tx')).body.rows[0];
    assert.deepEqual([mine.kind, mine.d, mine.w, mine.ref, mine.reason], ['gift', -10, 0, b.id, 'Gift to G2']);
    assert.deepEqual([theirs.kind, theirs.d, theirs.reason], ['gift', 10, 'Gift from G1']);
    assert.deepEqual(q(env, 'SELECT pid, rid, amount, name, coins, win_coins FROM gifts'), [{ pid: a.id, rid: b.id, amount: 10, name: 'G2', coins: 70, win_coins: 50 }]);
    audit(env);
  });

  test('gifted coins are DEPOSIT for the receiver: they pay a fee, they never become withdrawable', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'D');
    give(env, a, 200);
    for (let i = 0; i < 5; i++) assert.equal((await gift(env, a, b, 10)).status, 200);
    give(env, b, 60); // 110 deposit
    const w = await post(env, b, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
    assert.deepEqual([w.status, w.body.err, w.body.need, w.body.bought], [402, 'buy', 10, 0], "gifts are no purchase (the owner's withdraw rule)");
    await buyCoins(env, b, 'p10'); // a purchase now: the gifted coins are still DEPOSIT
    const again = await post(env, b, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
    assert.deepEqual([again.status, again.body.err], [402, 'win']);
    assert.deepEqual(wallet(env, b), W(120, 0));
    audit(env);
  });

  test('402 "deposit" when the DEPOSIT is short, even when the WINNING coins would cover it', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'P');
    give(env, a, 3, 100);
    const r = await gift(env, a, b, 5);
    assert.deepEqual([r.status, r.body.err, r.body.deposit], [402, 'deposit', 3]);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(103, 100), W(0, 0)]);
    assert.equal(giftRows(env).length + q(env, 'SELECT * FROM gifts').length, 0);
    audit(env);
  });

  test('the receiver: not the sender (404 "to"), an open account (404 "to"), a real id (400 "bad")', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, c] = await players(env, 3, 'T');
    give(env, a, 50);
    for (const to of [a.id, 'f'.repeat(32)]) assert.deepEqual([(await gift(env, a, to, 5)).status, (await gift(env, a, to, 5)).body.err], [404, 'to']);
    q(env, 'UPDATE accounts SET closed = 1 WHERE id = ?', b.id);
    assert.deepEqual([(await gift(env, a, b, 5)).status, (await gift(env, a, b, 5)).body.err], [404, 'to']);
    for (const to of ['F'.repeat(32), 'f'.repeat(31), '', 7, null]) {
      const r = await post(env, a, '/v1/gift', { to, amount: 5, op: newOp() });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], String(to));
    }
    for (const op of ['short', 'x'.repeat(65), 'has space 0123456789', '', 12345678901234567, null]) {
      const r = await post(env, a, '/v1/gift', { to: c.id, amount: 5, op });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], String(op));
    }
    assert.deepEqual(wallet(env, a), W(50, 0), 'nothing moved');
    audit(env);
  });

  test('the amount: one of gift_amounts (400 "amount" with the list)', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'A');
    give(env, a, 100);
    for (const amount of [0, 2, -5, 1.5, '5', 11, 50, null, undefined, [5]]) {
      const r = await gift(env, a, b, amount);
      assert.deepEqual([r.status, r.body.err, r.body.amounts], [400, 'amount', [1, 5, 10]], String(amount));
    }
    setCfg(env, 'gift_amounts', [2, 25]);
    assert.equal((await gift(env, a, b, 25)).status, 200);
    assert.deepEqual((await gift(env, a, b, 10)).body.amounts, [2, 25]);
    audit(env);
  });
});

describe('idempotent and atomic', () => {
  test('the same op again: the first answer, nothing moved again; with another receiver or amount: 409 "op"', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, c] = await players(env, 3, 'I');
    give(env, a, 30);
    const op = newOp();
    const first = await gift(env, a, b, 10, op);
    give(env, a, 5); // the balance changed since: the repeat still says what the first call said
    const again = await gift(env, a, b, 10, op);
    assert.deepEqual({ ...again.body, now: 0 }, { ...first.body, now: 0 });
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(25, 0), W(10, 0)]);
    assert.deepEqual([(await gift(env, a, c, 10, op)).body.err, (await gift(env, a, b, 5, op)).body.err], ['op', 'op']);
    // the settings changed: the repeat of a gift made still answers what it answered
    setCfg(env, 'gift_amounts', [1]);
    assert.deepEqual((await gift(env, a, b, 10, op)).body.gift, { to: b.id, name: 'I2', amount: 10 });
    // another sender may use the same op
    give(env, c, 10);
    setCfg(env, 'gift_amounts', [10]);
    assert.equal((await gift(env, c, b, 10, op)).status, 200);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM gifts').n, 2);
    audit(env);
  });

  test('the same op sent twice at once: one gift, both calls get its answer', async () => {
    for (let round = 0; round < 5; round++) {
      clock.set(T0);
      const env = realEnv();
      const [a, b] = await players(env, 2, 'S');
      give(env, a, 30);
      const op = newOp();
      const out = await Promise.all([gift(env, a, b, 10, op), gift(env, a, b, 10, op)]);
      assert.deepEqual(out.map((r) => [r.status, r.body.coins]), [[200, 20], [200, 20]]);
      assert.deepEqual([wallet(env, a), wallet(env, b), giftRows(env).length], [W(20, 0), W(10, 0), 2]);
      audit(env);
    }
  });

  test('two ops racing for the last coins: exactly one gift, never a negative balance', async () => {
    for (let round = 0; round < 6; round++) {
      clock.set(T0);
      const env = realEnv();
      const [a, b, c] = await players(env, 3, 'L');
      give(env, a, 12, 40); // 12 deposit: one 10 gift fits, not two
      const out = await Promise.all([gift(env, a, b, 10), gift(env, a, c, 10), gift(env, a, b, 10)]);
      assert.deepEqual(out.map((r) => r.status).sort(), [200, 402, 402]);
      assert.ok(out.filter((r) => r.status === 402).every((r) => r.body.err === 'deposit' && r.body.deposit === 2));
      assert.deepEqual(wallet(env, a), W(42, 40));
      assert.equal(wallet(env, b).coins + wallet(env, c).coins, 10);
      audit(env);
    }
  });
});

describe('the daily cap', () => {
  test('gift_daily_max coins an IST day (429 "cap" with what is left); received gifts do not count; the next IST day it starts again', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'C');
    give(env, a, 500);
    give(env, b, 500);
    for (let i = 0; i < 4; i++) assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.equal((await gift(env, a, b, 5)).status, 200); // 45 given
    const over = await gift(env, a, b, 10);
    assert.deepEqual([over.status, over.body.err, over.body.left], [429, 'cap', 5]);
    assert.equal((await gift(env, a, b, 5)).status, 200); // 50
    assert.deepEqual([(await gift(env, a, b, 1)).body.err, (await gift(env, a, b, 1)).body.left], ['cap', 0]);
    for (let i = 0; i < 5; i++) assert.equal((await gift(env, b, a, 10)).status, 200, 'b gives its own 50');
    assert.equal((await gift(env, b, a, 1)).body.err, 'cap');
    // the IST day ends at 18:30 UTC
    const nextIstDay = (Math.floor((T0 + IST_OFFSET) / DAY) + 1) * DAY - IST_OFFSET;
    clock.set(nextIstDay - 1);
    assert.equal((await gift(env, a, b, 1)).body.err, 'cap');
    clock.set(nextIstDay);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    setCfg(env, 'gift_daily_max', 15);
    assert.deepEqual([(await gift(env, a, b, 10)).body.err, (await gift(env, a, b, 10)).body.left], ['cap', 5]);
    assert.deepEqual(wallet(env, a), W(500 - 50 + 50 - 10, 0));
    audit(env);
  });

  test('many gifts at once never pass the cap', async () => {
    clock.set(T0);
    const env = realEnv();
    const ps = await players(env, 4, 'M');
    const [a] = ps;
    give(env, a, 500);
    const out = await Promise.all(Array.from({ length: 12 }, (_, i) => gift(env, a, ps[1 + (i % 3)], 10)));
    assert.equal(out.filter((r) => r.status === 200).length, 5);
    assert.ok(out.filter((r) => r.status !== 200).every((r) => r.status === 429 && r.body.err === 'cap'));
    assert.deepEqual(wallet(env, a), W(450, 0));
    audit(env);
  });
});

test('a closed sender: 403 "closed"; a new account can give its welcome bonus', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' }, {});
  const [a, b] = await players(env, 2, 'B');
  assert.deepEqual(wallet(env, a), W(10, 0), 'the welcome bonus');
  assert.equal((await gift(env, a, b, 10)).status, 200);
  const old = new Player('B3', { ip: '198.51.100.33' });
  const code = (await hello(env, old)).body.recovery;
  assert.equal((await post(env, b, '/v1/recover', { code })).status, 200);
  const r = await gift(env, old, a, 5);
  assert.deepEqual([r.status, r.body.err], [403, 'closed']);
  audit(env);
});
