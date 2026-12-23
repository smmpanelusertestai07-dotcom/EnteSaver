// GIFTS (SERVER.txt, GIFTS; the contract's part E): the spectator's SEND COINS. DEPOSIT coins only,
// to an open account that is not the sender, one batch with both ledger rows, idempotent by op,
// at most gift_daily_max coins given an IST day, and only coins the account bought (src/giftrules.js);
// the gift rules' waits (coins just bought, a new account, after RESTORE COINS), the most coins a
// player gets a day as gifts, and the admin panel's gift switches.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, IST_OFFSET } from '../src/config.js';
import { MIN, NOTES_GONE, Player, T0, audit, bought, buyCoins, challenge, clock, fakePay, get, giftsWithinBought, give, hello, makeEnv, makeKeys, players, post, postOfMany, q, q1, setCfg, startWith, wallet } from './helpers.mjs';
import worker from '../src/index.js';

before(async () => {
  clock.set(T0);
  await makeKeys(30);
});
after(() => clock.restore());

const realEnv = (cfg) => makeEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, ...cfg });
let ops = 0;
const newOp = () => `op_${String(++ops).padStart(4, '0')}_0123456789ab`;
const gift = (env, from, to, amount, op = newOp()) => postOfMany(env, from, '/v1/gift', { to: typeof to === 'string' ? to : to.id, amount, op });
const W = (coins, win_coins) => ({ coins, win_coins, deposit: coins - win_coins });
const giftRows = (env) => q(env, "SELECT pid, d, w, ref, note FROM ledger WHERE kind = 'gift' ORDER BY n");

// The admin panel's DELETE as it leaves the database (admin/src/users.js): the audit row, what is
// left written off, the account row gone (the same phone's hello makes the same id again).
function deleteAccount(env, p, at = Date.now()) {
  const a = q1(env, 'SELECT coins, win_coins, paid_coins FROM accounts WHERE id = ?', p.id);
  q(env, "INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (?, 'owner', 'delete', ?, '{}', 'asked to', ?, '')", at, p.id, `op-delete-${p.id}-${at}`);
  if (a.coins > 0 || a.paid_coins > 0) {
    q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal, note) VALUES (?, ?, ?, ?, 'writeoff', 'L1', ?, 0, 'asked to')", p.id, -a.coins, -a.paid_coins, -a.win_coins, at);
  }
  q(env, 'DELETE FROM restores WHERE pid = ?', p.id);
  q(env, 'DELETE FROM accounts WHERE id = ?', p.id);
}

describe('a gift', () => {
  test('moves DEPOSIT coins: both ledger rows with the other player\'s name, and a reason on both sides', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'G');
    bought(env, a, 30);
    give(env, a, 0, 50);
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
    giftsWithinBought(env);
  });

  test('gifted coins are DEPOSIT for the receiver: they pay a paid room\'s fee from DEPOSIT, and a withdrawal still needs a purchase', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, host] = await players(env, 3, 'D');
    bought(env, a, 50);
    for (let i = 0; i < 5; i++) assert.equal((await gift(env, a, b, 10)).status, 200);
    give(env, host, 30); // (a fee-30 room needs 30 coins to make)
    const tid = await challenge(env, host, [b], { fee: 30 }); // b pays the fee with the gifted coins
    assert.deepEqual(q1(env, 'SELECT amt, win_amt FROM entries WHERE tid = ? AND pid = ?', tid, b.id), { amt: 30, win_amt: 0 }, 'all of it from DEPOSIT');
    assert.deepEqual(q(env, "SELECT d, w FROM ledger WHERE pid = ? AND kind = 'fee'", b.id), [{ d: -30, w: 0 }]);
    assert.deepEqual(wallet(env, b), W(20, 0));
    give(env, b, 80); // 100 DEPOSIT
    const w = await post(env, b, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
    assert.deepEqual([w.status, w.body.err, w.body.need, w.body.bought], [402, 'buy', 10, 0], "gifts are no purchase (the owner's withdraw rule)");
    await buyCoins(env, b, 'p10'); // a purchase now: the gifted coins are still DEPOSIT
    const again = await post(env, b, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
    assert.deepEqual([again.status, again.body.err], [402, 'win']);
    assert.deepEqual(wallet(env, b), W(110, 0));
    audit(env);
    giftsWithinBought(env);
  });

  test('402 "deposit" when the DEPOSIT is short, even when the WINNING coins would cover it', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'P');
    bought(env, a, 10);
    give(env, a, -7); // an admin's MINUS: what it bought still counts 10
    give(env, a, 0, 100);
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
    bought(env, a, 50);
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
    bought(env, a, 100);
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
    bought(env, a, 30);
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
    bought(env, c, 10);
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
      bought(env, a, 30);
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
      bought(env, a, 50); // enough bought for both gifts ...
      give(env, a, -38); // ... but 12 DEPOSIT: one 10 gift fits, not two
      give(env, a, 0, 40);
      const out = await Promise.all([gift(env, a, b, 10), gift(env, a, c, 10), gift(env, a, b, 10)]);
      assert.deepEqual(out.map((r) => r.status).sort(), [200, 402, 402]);
      assert.ok(out.filter((r) => r.status === 402).every((r) => r.body.err === 'deposit' && r.body.deposit === 2));
      assert.deepEqual(wallet(env, a), W(42, 40));
      assert.equal(wallet(env, b).coins + wallet(env, c).coins, 10);
      audit(env);
    }
  });
});

describe('the op first; one life of the account', () => {
  test('a retry of a used op to the sender itself answers 409 op', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'R');
    bought(env, a, 30);
    const op = newOp();
    assert.equal((await gift(env, a, b, 10, op)).status, 200);
    const self = await gift(env, a, a, 10, op);
    assert.deepEqual([self.status, self.body.err], [409, 'op']);
    const fresh = await gift(env, a, a, 10);
    assert.deepEqual([fresh.status, fresh.body.err], [404, 'to'], 'a new op to itself: as before');
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(20, 0), W(10, 0)]);
    audit(env);
  });

  test('a retry of a used op with an amount not offered answers 409 op', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'N');
    bought(env, a, 30);
    const op = newOp();
    assert.equal((await gift(env, a, b, 10, op)).status, 200);
    for (const amount of [2, 0, -10, 1.5, '10', null]) {
      const r = await gift(env, a, b, amount, op);
      assert.deepEqual([r.status, r.body.err], [409, 'op'], String(amount));
    }
    const fresh = await gift(env, a, b, 2);
    assert.deepEqual([fresh.status, fresh.body.err, fresh.body.amounts], [400, 'amount', [1, 5, 10]], 'a new op: as before');
    // the gift's own amount, no longer offered: still that gift's answer
    setCfg(env, 'gift_amounts', [1, 5]);
    const again = await gift(env, a, b, 10, op);
    assert.deepEqual([again.status, again.body.gift], [200, { to: b.id, name: 'N2', amount: 10 }]);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(20, 0), W(10, 0)]);
    audit(env);
  });

  test('a sender removed during the gift gets 401 hello', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'X');
    bought(env, a, 30);
    // the admin panel's DELETE lands between the call's checks and its batch
    const realBatch = env.DB.batch;
    env.DB.batch = async (list) => {
      if (list.some((st) => st.sql.includes('INSERT INTO gifts'))) deleteAccount(env, a);
      return realBatch.call(env.DB, list);
    };
    let r;
    try {
      r = await gift(env, a, b, 10);
    } finally {
      env.DB.batch = realBatch;
    }
    assert.deepEqual([r.status, r.body.err], [401, 'hello']);
    assert.deepEqual(wallet(env, b), W(0, 0), 'nothing moved');
    assert.equal(giftRows(env).length + q(env, 'SELECT * FROM gifts').length, 0);
    audit(env);
  });

  test('an op from before an admin DELETE answers 409 op on the new account', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'K');
    bought(env, a, 30);
    const op = newOp();
    assert.equal((await gift(env, a, b, 10, op)).status, 200);
    deleteAccount(env, a);
    clock.add(MIN);
    assert.equal((await hello(env, a)).body.fresh, true, 'the same phone: the same id, a new account');
    bought(env, a, 30);
    for (const [to, amount] of [[b, 10], [b, 5], [a, 10], [b, 2]]) {
      const r = await gift(env, a, to, amount, op);
      assert.deepEqual([r.status, r.body.err], [409, 'op'], `${to === a ? 'self' : 'b'} ${amount}`);
    }
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(30, 0), W(10, 0)], 'nothing moved');
    assert.equal((await gift(env, a, b, 10)).status, 200, 'a new op goes through');
    audit(env);
  });
});

describe('the daily cap', () => {
  test('gift_daily_max coins an IST day (429 "cap" with what is left); received gifts do not count; the next IST day it starts again', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'C');
    bought(env, a, 500);
    bought(env, b, 500);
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
    bought(env, a, 500);
    const out = await Promise.all(Array.from({ length: 12 }, (_, i) => gift(env, a, ps[1 + (i % 3)], 10)));
    assert.equal(out.filter((r) => r.status === 200).length, 5);
    assert.ok(out.filter((r) => r.status !== 200).every((r) => r.status === 429 && r.body.err === 'cap'));
    assert.deepEqual(wallet(env, a), W(450, 0));
    audit(env);
  });
});

test('a closed sender: 403 "closed"', async () => {
  clock.set(T0);
  const env = makeEnv({ TEST_MODE: 'false' }, {});
  const [a, b] = await players(env, 2, 'B');
  const old = new Player('B3', { ip: '198.51.100.33' });
  const code = (await hello(env, old)).body.recovery;
  bought(env, old, 10);
  assert.equal((await post(env, b, '/v1/recover', { code })).status, 200);
  const r = await gift(env, old, a, 5);
  assert.deepEqual([r.status, r.body.err], [403, 'closed']);
  audit(env);
});

// TranzUPI's webhook for an order, as TranzUPI sends it (form fields with the order's verify_key).
async function webhook(env, gw, oid) {
  const res = await worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
  }), env);
  return [res.status, await res.text()];
}

// A paid room of host's that p joins and loses (both say the host's team won): p's fee is spent.
async function lose(env, host, p, fee) {
  const tid = await challenge(env, host, [p], { fee });
  await startWith(env, host, tid, [[host, 0], [p, 1]]);
  await post(env, host, `/v1/t/${tid}/result`, { win_team: 0 });
  assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 })).body.settled, true);
  return tid;
}

const refused = (r, sendable) => assert.deepEqual([r.status, r.body.err, r.body.sendable], [402, 'bought', sendable], JSON.stringify(r.body));

describe('only bought coins can be sent', () => {
  test('the welcome bonus alone: 402 "bought" {sendable: 0}, nothing moved', async () => {
    clock.set(T0);
    const env = realEnv({ signup_bonus: 10 });
    const [a, b] = await players(env, 2, 'W');
    assert.deepEqual(wallet(env, a), W(10, 0), 'the welcome bonus');
    for (const amount of [10, 5, 1]) refused(await gift(env, a, b, amount), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(10, 0), W(10, 0)]);
    assert.equal(giftRows(env).length + q(env, 'SELECT * FROM gifts').length, 0);
    audit(env);
    giftsWithinBought(env);
  });

  test('coins bought: 5 and 5 go, then 1 more is 402 "bought" {sendable: 0}', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'Y');
    await buyCoins(env, a, 'p10');
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    refused(await gift(env, a, b, 1), 0);
    give(env, a, 30); // admin coins: DEPOSIT, but nothing more to send
    refused(await gift(env, a, b, 1), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(30, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('10 bought and a welcome bonus of 10: 10 in all can go, never 20', async () => {
    clock.set(T0);
    const env = realEnv({ signup_bonus: 10 });
    const [a, b] = await players(env, 2, 'Z');
    await buyCoins(env, a, 'p10');
    assert.deepEqual(wallet(env, a), W(20, 0));
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    refused(await gift(env, a, b, 10), 0);
    refused(await gift(env, a, b, 1), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(10, 0), W(20, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('coins bought, then paid as a room fee: 402 "deposit" (no more than the DEPOSIT held)', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, host] = await players(env, 3, 'F');
    await buyCoins(env, a, 'p10');
    give(env, host, 10); // (a fee-10 room needs 10 coins to make)
    await challenge(env, host, [a], { fee: 10 });
    const r = await gift(env, a, b, 5);
    assert.deepEqual([r.status, r.body.err, r.body.deposit], [402, 'deposit', 0]);
    give(env, a, 5); // DEPOSIT again (an admin's coins): what it bought still allows 5
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(0, 0), W(5, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('a receiver cannot pass a gift on until it buys; then up to what it bought', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, c] = await players(env, 3, 'H');
    bought(env, a, 30);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    refused(await gift(env, b, c, 5), 0);
    await buyCoins(env, b, 'p10');
    assert.equal((await gift(env, b, c, 10)).status, 200);
    refused(await gift(env, b, c, 5), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b), wallet(env, c)], [W(20, 0), W(10, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('coins RESTORE COINS moved in are not bought: only what the account bought itself counts', async () => {
    clock.set(T0);
    const env = realEnv();
    const [y, b] = await players(env, 2, 'V');
    const x = new Player('V3', { ip: '198.51.100.43' });
    const code = (await hello(env, x)).body.recovery;
    await buyCoins(env, x, 'p10');
    bought(env, y, 5);
    assert.equal((await post(env, y, '/v1/recover', { code })).status, 200);
    assert.deepEqual(wallet(env, y), W(15, 0));
    refused(await gift(env, y, b, 10), 5);
    assert.equal((await gift(env, y, b, 5)).status, 200);
    refused(await gift(env, y, b, 5), 0);
    await buyCoins(env, y, 'p10');
    assert.equal((await gift(env, y, b, 10)).status, 200);
    refused(await gift(env, y, b, 1), 0);
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(10, 0), W(15, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('after an admin DELETE the old account\'s purchases do not count; an order credited on the return counts', async () => {
    clock.set(T0);
    const env = realEnv();
    env.CREDIT_ON_RETURN = 'true';
    env.TRANZUPI_KEY = 'k-test';
    const [a, b] = await players(env, 2, 'E');
    bought(env, a, 10);
    const gw = fakePay();
    try {
      const oid = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
      deleteAccount(env, a);
      clock.add(MIN);
      gw.status[oid] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state, 'orphan', 'paid while its account was gone');
      clock.add(MIN);
      const back = await hello(env, a);
      assert.deepEqual([back.body.fresh, back.body.coins], [true, 10], 'credited to the new account');
      give(env, a, 10);
      assert.equal((await gift(env, a, b, 10)).status, 200);
      refused(await gift(env, a, b, 1), 0);
    } finally {
      gw.restore();
    }
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(10, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('a purchase from before coin rows had coins (d 0) adds nothing; a purchase taken back counts at once', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'O');
    give(env, a, 20);
    q(env, 'UPDATE accounts SET paid_coins = paid_coins + 10 WHERE id = ?', a.id);
    q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) VALUES (?, 0, 10, 0, 'buy', 'WA00000000000000000000AB01', ?, 20)", a.id, Date.now());
    refused(await gift(env, a, b, 1), 0);
    bought(env, a, 10);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    bought(env, a, -5); // 5 of it taken back
    refused(await gift(env, a, b, 1), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(20, 0), W(5, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('a gift given back (REVERSE) can be sent again', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, c] = await players(env, 3, 'U');
    bought(env, a, 10);
    const op = newOp();
    assert.equal((await gift(env, a, b, 10, op)).status, 200);
    refused(await gift(env, a, c, 10), 0);
    // the admin panel gives the gift back: its log row, the coins from b to a, the gift_backs row
    clock.add(MIN);
    const at = Date.now();
    const g = q1(env, 'SELECT at FROM gifts WHERE pid = ? AND op = ?', a.id, op);
    q(env, "INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (?, 'owner', 'gift_back', ?, '{}', 'sent by mistake', 'op-back-1', '')", at, a.id);
    const log = q1(env, "SELECT n FROM admin_log WHERE op = 'op-back-1'").n;
    for (const [p, d] of [[b, -10], [a, 10]]) {
      q(env, 'UPDATE accounts SET coins = coins + ? WHERE id = ?', d, p.id);
      q(env, "INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note) SELECT id, ?, 0, 'admin', ?, ?, coins, 'gift back' FROM accounts WHERE id = ?", d, `L${log}`, at, p.id);
    }
    q(env, 'INSERT INTO gift_backs (pid, op, rid, amount, gat, at, log) VALUES (?, ?, ?, 10, ?, ?, ?)', a.id, op, b.id, g.at, at, log);
    assert.equal((await gift(env, a, c, 10)).status, 200);
    refused(await gift(env, a, c, 1), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b), wallet(env, c)], [W(0, 0), W(0, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('two gifts racing for the last coins it bought: one goes, the other is 402 "bought"', async () => {
    for (let round = 0; round < 5; round++) {
      clock.set(T0);
      const env = realEnv();
      const [a, b, c] = await players(env, 3, 'Q');
      bought(env, a, 10);
      give(env, a, 20);
      const out = await Promise.all([gift(env, a, b, 10), gift(env, a, c, 10)]);
      assert.deepEqual(out.map((r) => r.status).sort(), [200, 402]);
      refused(out.find((r) => r.status === 402), 0);
      assert.deepEqual(wallet(env, a), W(20, 0));
      assert.equal(wallet(env, b).coins + wallet(env, c).coins, 10);
      audit(env);
      giftsWithinBought(env);
    }
  });

  test('a welcome bonus of 10 and 10 bought, 10 lost as a room fee: 10 can still be sent (it counts coins, not which ones went)', async () => {
    clock.set(T0);
    const env = realEnv({ signup_bonus: 10 });
    const [a, b, host] = await players(env, 3, 'J');
    await buyCoins(env, a, 'p10');
    await lose(env, host, a, 10);
    assert.deepEqual(wallet(env, a), W(10, 0));
    assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(0, 0), W(20, 0)]);
    audit(env);
    giftsWithinBought(env);
  });
});

const HOUR = 60 * MIN;
const made = (env, p) => q1(env, 'SELECT created FROM accounts WHERE id = ?', p.id).created;
const waiting = (r, err, until, sendable) =>
  assert.deepEqual([r.status, r.body.err, r.body.until, r.body.sendable], [403, err, until, sendable], JSON.stringify(r.body));
// the first moment of the IST day after T0's (the IST day ends at 18:30 UTC)
const nextIstDay = (Math.floor((T0 + IST_OFFSET) / DAY) + 1) * DAY - IST_OFFSET;
const blockGifts = (env, p, bits) => q(env, 'UPDATE accounts SET gift_block = ? WHERE id = ?', bits, p.id);

describe('waits: coins just bought, a new account', () => {
  test('coins just bought wait gift_hold_h hours: 403 "held" {until: the purchase + the wait}; then they go', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2 });
    const [a, b] = await players(env, 2, 'HA');
    await buyCoins(env, a, 'p10');
    const at = q1(env, "SELECT at FROM ledger WHERE pid = ? AND kind = 'buy'", a.id).at;
    waiting(await gift(env, a, b, 10), 'held', at + 2 * HOUR, 0);
    waiting(await gift(env, a, b, 1), 'held', at + 2 * HOUR, 0);
    clock.set(at + 2 * HOUR - 1);
    waiting(await gift(env, a, b, 10), 'held', at + 2 * HOUR, 0);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(10, 0), W(0, 0)], 'nothing moved');
    clock.set(at + 2 * HOUR);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(0, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('coins bought earlier and coins just bought: no more than the DEPOSIT less the coins still waiting', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2 });
    const [a, b] = await players(env, 2, 'HB');
    bought(env, a, 10);
    clock.add(3 * HOUR);
    give(env, a, -5); // 5 of its DEPOSIT taken off (the admin's MINUS)
    const t = Date.now();
    bought(env, a, 10); // DEPOSIT 15, 10 of it still waiting
    waiting(await gift(env, a, b, 10), 'held', t + 2 * HOUR, 5);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    waiting(await gift(env, a, b, 5), 'held', t + 2 * HOUR, 0);
    clock.set(t + 2 * HOUR);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    const r = await gift(env, a, b, 1);
    assert.deepEqual([r.status, r.body.err, r.body.deposit], [402, 'deposit', 0]);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(0, 0), W(15, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('purchases at different times: until is when enough of them have waited', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2 });
    const [a, b] = await players(env, 2, 'HC');
    bought(env, a, 5);
    clock.set(T0 + 30 * MIN);
    bought(env, a, 5);
    clock.set(T0 + HOUR);
    bought(env, a, 10);
    waiting(await gift(env, a, b, 5), 'held', T0 + 2 * HOUR, 0);
    waiting(await gift(env, a, b, 10), 'held', T0 + 30 * MIN + 2 * HOUR, 0);
    clock.set(T0 + 2 * HOUR);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    waiting(await gift(env, a, b, 10), 'held', T0 + 3 * HOUR, 0); // the first 5 went: it needs the third purchase
    clock.set(T0 + 3 * HOUR);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    refused(await gift(env, a, b, 1), 0);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(0, 0), W(20, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('an account sends gift_min_age_d days after it was made: 403 "new" {until}; after an admin DELETE the new account waits again', async () => {
    clock.set(T0);
    const env = realEnv({ gift_min_age_d: 1 });
    const [a, b] = await players(env, 2, 'HD');
    const first = made(env, a);
    bought(env, a, 10);
    waiting(await gift(env, a, b, 5), 'new', first + DAY, 0);
    clock.set(first + DAY - 1);
    waiting(await gift(env, a, b, 5), 'new', first + DAY, 0);
    clock.set(first + DAY);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    deleteAccount(env, a);
    clock.add(MIN);
    assert.equal((await hello(env, a)).body.fresh, true, 'the same phone: the same id, a new account');
    bought(env, a, 10);
    waiting(await gift(env, a, b, 5), 'new', made(env, a) + DAY, 0);
    clock.set(made(env, a) + DAY);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(5, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('gift_hold_h and gift_min_age_d at 0: no wait', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2, gift_min_age_d: 1 });
    const [a, b] = await players(env, 2, 'HE');
    await buyCoins(env, a, 'p10');
    assert.equal((await gift(env, a, b, 5)).body.err, 'new');
    setCfg(env, 'gift_min_age_d', 0);
    assert.equal((await gift(env, a, b, 5)).body.err, 'held');
    setCfg(env, 'gift_hold_h', 0);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(5, 0), W(5, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('two waits at once: until is when the later one ends, and the error names that one', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2, gift_min_age_d: 1 });
    const [a, b, c] = await players(env, 3, 'HF');
    const t = made(env, a) + 23 * HOUR; // the new-account waits end in 1 h
    clock.set(t);
    bought(env, a, 10); // a's purchase waits 2 h: after its new-account wait
    bought(env, c, 10, t - 90 * MIN); // c's waits 30 min more: before its new-account wait ends
    waiting(await gift(env, a, b, 10), 'held', t + 2 * HOUR, 0);
    waiting(await gift(env, c, b, 10), 'new', made(env, c) + DAY, 0);
    clock.set(made(env, c) + DAY);
    assert.equal((await gift(env, c, b, 10)).status, 200);
    waiting(await gift(env, a, b, 10), 'held', t + 2 * HOUR, 0);
    clock.set(t + 2 * HOUR);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b), wallet(env, c)], [W(0, 0), W(20, 0), W(0, 0)]);
    audit(env);
    giftsWithinBought(env);
  });
});

describe('the most coins a player gets a day as gifts', () => {
  test('gift_receive_max coins an IST day from all senders: 429 "to_full" (no numbers); the next IST day it starts again', async () => {
    clock.set(T0);
    const env = realEnv({ gift_receive_max: 15 });
    const [a, b, c, r] = await players(env, 4, 'RA');
    for (const p of [a, b, c]) bought(env, p, 50);
    assert.equal((await gift(env, a, r, 10)).status, 200);
    assert.equal((await gift(env, b, r, 5)).status, 200);
    const full = await gift(env, c, r, 1);
    assert.deepEqual([full.status, full.body.err, Object.keys(full.body).sort()], [429, 'to_full', ['err', 'now', 'ok']]);
    assert.equal((await gift(env, c, a, 10)).status, 200, 'another player still gets gifts');
    clock.set(nextIstDay - 1);
    assert.equal((await gift(env, c, r, 1)).body.err, 'to_full');
    clock.set(nextIstDay);
    assert.equal((await gift(env, c, r, 10)).status, 200);
    assert.equal((await gift(env, a, r, 5)).status, 200);
    assert.equal((await gift(env, b, r, 1)).body.err, 'to_full');
    assert.deepEqual(wallet(env, r), W(30, 0));
    audit(env);
    giftsWithinBought(env);
  });

  test('12 senders at once to one player: it gets no more than gift_receive_max', async () => {
    clock.set(T0);
    const env = realEnv({ gift_receive_max: 15 });
    const [r, ...senders] = await players(env, 13, 'RB');
    for (const p of senders) bought(env, p, 10);
    const out = await Promise.all(senders.map((p) => gift(env, p, r, 5)));
    assert.equal(out.filter((x) => x.status === 200).length, 3);
    assert.ok(out.filter((x) => x.status !== 200).every((x) => x.status === 429 && x.body.err === 'to_full'), JSON.stringify(out.map((x) => x.body.err)));
    assert.deepEqual(wallet(env, r), W(15, 0));
    audit(env);
    giftsWithinBought(env);
  });

  test('after an admin DELETE the player\'s new account starts its day again', async () => {
    clock.set(T0);
    const env = realEnv({ gift_receive_max: 15 });
    const [a, b, r] = await players(env, 3, 'RC');
    bought(env, a, 50);
    bought(env, b, 50);
    assert.equal((await gift(env, a, r, 10)).status, 200);
    assert.equal((await gift(env, a, r, 5)).status, 200);
    assert.equal((await gift(env, b, r, 1)).body.err, 'to_full');
    deleteAccount(env, r);
    clock.add(MIN);
    assert.equal((await hello(env, r)).body.fresh, true);
    assert.equal((await gift(env, b, r, 10)).status, 200);
    assert.equal((await gift(env, b, r, 5)).status, 200);
    assert.equal((await gift(env, a, r, 1)).body.err, 'to_full');
    assert.deepEqual(wallet(env, r), W(15, 0));
    audit(env);
    giftsWithinBought(env);
  });

  test('gift_receive_max 0: no limit', async () => {
    clock.set(T0);
    const env = realEnv({ gift_receive_max: 15 });
    const [a, b, r] = await players(env, 3, 'RD');
    bought(env, a, 50);
    bought(env, b, 50);
    assert.equal((await gift(env, a, r, 10)).status, 200);
    assert.equal((await gift(env, b, r, 10)).body.err, 'to_full');
    setCfg(env, 'gift_receive_max', 0);
    for (const p of [b, a, b, a]) assert.equal((await gift(env, p, r, 10)).status, 200);
    assert.deepEqual(wallet(env, r), W(50, 0));
    audit(env);
    giftsWithinBought(env);
  });

  test('the sender\'s day cap and the receiver\'s both reached: 429 "cap" comes first', async () => {
    clock.set(T0);
    const env = realEnv({ gift_receive_max: 15, gift_daily_max: 10 });
    const [a, b, r] = await players(env, 3, 'RE');
    bought(env, a, 50);
    bought(env, b, 50);
    assert.equal((await gift(env, a, r, 10)).status, 200);
    assert.equal((await gift(env, b, r, 5)).status, 200);
    const both = await gift(env, a, r, 5);
    assert.deepEqual([both.status, both.body.err, both.body.left], [429, 'cap', 0]);
    assert.equal((await gift(env, b, r, 5)).body.err, 'to_full');
    assert.deepEqual(wallet(env, r), W(15, 0));
    audit(env);
    giftsWithinBought(env);
  });
});

describe('a wait after RESTORE COINS', () => {
  // An old account (its recovery code) holding `deposit` DEPOSIT and `win` WINNING coins.
  async function oldAccount(env, name, ip, deposit, win = 0) {
    const x = new Player(name, { ip });
    const code = (await hello(env, x)).body.recovery;
    if (deposit > 0 || win > 0) give(env, x, deposit, win);
    return code;
  }

  test('RESTORE COINS moved DEPOSIT coins in: 403 "restored" {until: the restore + gift_restore_wait_h}; then it sends', async () => {
    clock.set(T0);
    const env = realEnv({ gift_restore_wait_h: 3 });
    const [y, b] = await players(env, 2, 'TA');
    const code = await oldAccount(env, 'TX1', '198.51.100.41', 10);
    bought(env, y, 10);
    clock.add(HOUR);
    const t = Date.now();
    assert.equal((await post(env, y, '/v1/recover', { code })).status, 200);
    waiting(await gift(env, y, b, 10), 'restored', t + 3 * HOUR, 0);
    clock.set(t + 3 * HOUR - 1);
    waiting(await gift(env, y, b, 5), 'restored', t + 3 * HOUR, 0);
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(20, 0), W(0, 0)], 'nothing moved');
    clock.set(t + 3 * HOUR);
    assert.equal((await gift(env, y, b, 10)).status, 200);
    refused(await gift(env, y, b, 1), 0); // the coins moved in were not bought by y
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(10, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('the wait belongs to one life of the account: after an admin DELETE the new account has none', async () => {
    clock.set(T0);
    const env = realEnv({ gift_restore_wait_h: 3 });
    const [y, b] = await players(env, 2, 'TB');
    const code = await oldAccount(env, 'TX2', '198.51.100.42', 10);
    assert.equal((await post(env, y, '/v1/recover', { code })).status, 200);
    bought(env, y, 10);
    assert.equal((await gift(env, y, b, 10)).body.err, 'restored');
    deleteAccount(env, y);
    clock.add(MIN);
    assert.equal((await hello(env, y)).body.fresh, true);
    bought(env, y, 10);
    assert.equal((await gift(env, y, b, 10)).status, 200);
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(0, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('gift_restore_wait_h 0: no wait', async () => {
    clock.set(T0);
    const env = realEnv({ gift_restore_wait_h: 3 });
    const [y, b] = await players(env, 2, 'TC');
    const code = await oldAccount(env, 'TX3', '198.51.100.43', 10);
    bought(env, y, 10);
    assert.equal((await post(env, y, '/v1/recover', { code })).status, 200);
    assert.equal((await gift(env, y, b, 10)).body.err, 'restored');
    setCfg(env, 'gift_restore_wait_h', 0);
    assert.equal((await gift(env, y, b, 10)).status, 200);
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(10, 0), W(10, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('RESTORE COINS that moved no DEPOSIT coins (none at all, or WINNING only) starts no wait', async () => {
    clock.set(T0);
    const env = realEnv({ gift_restore_wait_h: 3 });
    const [y, b] = await players(env, 2, 'TD');
    const none = await oldAccount(env, 'TX4', '198.51.100.44', 0);
    const winning = await oldAccount(env, 'TX5', '198.51.100.45', 0, 10);
    bought(env, y, 20);
    assert.equal((await post(env, y, '/v1/recover', { code: none })).status, 200);
    assert.equal((await gift(env, y, b, 10)).status, 200);
    assert.equal((await post(env, y, '/v1/recover', { code: winning })).status, 200);
    assert.deepEqual(wallet(env, y), W(20, 10));
    assert.equal((await gift(env, y, b, 10)).status, 200);
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(10, 10), W(20, 0)]);
    audit(env);
    giftsWithinBought(env);
  });
});

describe('gift switches (admin panel)', () => {
  test('sending switched off: 403 "nosend", nothing moved; the account still gets gifts', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'SA');
    bought(env, a, 10);
    bought(env, b, 10);
    blockGifts(env, a, 1);
    for (const amount of [10, 1]) {
      const r = await gift(env, a, b, amount);
      assert.deepEqual([r.status, r.body.err], [403, 'nosend']);
    }
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(10, 0), W(10, 0)], 'nothing moved');
    assert.equal((await gift(env, b, a, 5)).status, 200);
    blockGifts(env, a, 0);
    assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(5, 0), W(15, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('getting switched off: 404 "to", like a closed account; the account still sends', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'SB');
    bought(env, a, 10);
    bought(env, b, 10);
    blockGifts(env, b, 2);
    const r = await gift(env, a, b, 5);
    assert.deepEqual([r.status, r.body.err], [404, 'to']);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(10, 0), W(10, 0)], 'nothing moved');
    assert.equal((await gift(env, b, a, 5)).status, 200);
    blockGifts(env, b, 3);
    assert.deepEqual([(await gift(env, a, b, 5)).body.err, (await gift(env, b, a, 5)).body.err], ['to', 'nosend']);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(15, 0), W(5, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('the switches are checked inside the gate', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'SC');
    bought(env, a, 30);
    // the admin panel's switch lands between the call's checks and its batch
    let block = null;
    const realBatch = env.DB.batch;
    env.DB.batch = async (list) => {
      if (block && list.some((st) => st.sql.includes('INSERT INTO gifts'))) blockGifts(env, ...block);
      return realBatch.call(env.DB, list);
    };
    try {
      block = [a, 1];
      const r1 = await gift(env, a, b, 10);
      assert.deepEqual([r1.status, r1.body.err], [403, 'nosend']);
      blockGifts(env, a, 0);
      block = [b, 2];
      const r2 = await gift(env, a, b, 10);
      assert.deepEqual([r2.status, r2.body.err], [404, 'to']);
    } finally {
      env.DB.batch = realBatch;
    }
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(30, 0), W(0, 0)], 'nothing moved');
    assert.equal(giftRows(env).length + q(env, 'SELECT * FROM gifts').length, 0);
    audit(env);
  });

  test('RESTORE COINS keeps the switches: the account restored into gets the old account\'s too', async () => {
    clock.set(T0);
    const env = realEnv();
    const [y, b] = await players(env, 2, 'SD');
    const x = new Player('SX1', { ip: '198.51.100.46' });
    const code = (await hello(env, x)).body.recovery;
    blockGifts(env, x, 1);
    blockGifts(env, y, 2);
    bought(env, y, 10);
    bought(env, b, 10);
    assert.equal((await post(env, y, '/v1/recover', { code })).status, 200);
    assert.equal(q1(env, 'SELECT gift_block FROM accounts WHERE id = ?', y.id).gift_block, 3);
    assert.deepEqual([(await gift(env, y, b, 5)).body.err, (await gift(env, b, y, 5)).body.err], ['nosend', 'to']);
    assert.deepEqual([wallet(env, y), wallet(env, b)], [W(10, 0), W(10, 0)], 'nothing moved');
    audit(env);
    giftsWithinBought(env);
  });
});

describe('GET /v1/gift/limits', () => {
  async function limits(env, p) {
    const r = await get(env, p, '/v1/gift/limits');
    assert.equal(r.status, 200, JSON.stringify(r.body));
    return { sendable: r.body.sendable, left: r.body.left, why: r.body.why, until: r.body.until };
  }

  test('what it can send now: sending exactly that goes; one more of the smallest amount is refused', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2 });
    const [a, b] = await players(env, 2, 'LA');
    assert.deepEqual(await limits(env, a), { sendable: 0, left: 50, why: 'bought', until: 0 });
    bought(env, a, 20);
    clock.add(3 * HOUR);
    give(env, a, -5);
    const t = Date.now();
    bought(env, a, 10); // DEPOSIT 25, 10 of it still waiting
    assert.deepEqual(await limits(env, a), { sendable: 15, left: 50, why: '', until: 0 });
    assert.equal((await gift(env, a, b, 10)).status, 200);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.deepEqual(await limits(env, a), { sendable: 0, left: 35, why: 'held', until: t + 2 * HOUR });
    waiting(await gift(env, a, b, 1), 'held', t + 2 * HOUR, 0);
    clock.set(t + 2 * HOUR);
    assert.deepEqual(await limits(env, a), { sendable: 10, left: 35, why: '', until: 0 });
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.deepEqual(await limits(env, a), { sendable: 5, left: 30, why: '', until: 0 }, 'why is about the smallest amount');
    assert.deepEqual([(await gift(env, a, b, 10)).body.err], ['deposit']);
    assert.equal((await gift(env, a, b, 5)).status, 200);
    assert.deepEqual(await limits(env, a), { sendable: 0, left: 25, why: 'deposit', until: 0 });
    assert.deepEqual([(await gift(env, a, b, 1)).body.err], ['deposit']);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(0, 0), W(25, 0)]);
    audit(env);
    giftsWithinBought(env);
  });

  test('why is what POST /v1/gift answers for the smallest amount', async () => {
    clock.set(T0);
    const env = realEnv({ gift_hold_h: 2, gift_min_age_d: 1, gift_restore_wait_h: 3 });
    const [to, noSend, never, spent, restored, held, capped, free] = await players(env, 8, 'LB');
    for (const p of [noSend, spent, restored, free]) bought(env, p, 10);
    bought(env, capped, 60);
    const x = new Player('LX1', { ip: '198.51.100.47' });
    const code = (await hello(env, x)).body.recovery;
    give(env, x, 10);
    clock.set(T0 + DAY + HOUR); // the new-account waits are over, the purchases have waited
    const fresh = new Player('LX2', { ip: '198.51.100.48' });
    assert.equal((await hello(env, fresh)).body.fresh, true);
    bought(env, fresh, 10);
    blockGifts(env, noSend, 1);
    give(env, spent, -10);
    assert.equal((await post(env, restored, '/v1/recover', { code })).status, 200);
    bought(env, held, 10);
    for (let i = 0; i < 5; i++) assert.equal((await gift(env, capped, to, 10)).status, 200);
    const whys = [];
    for (const p of [noSend, never, spent, fresh, restored, held, capped, free]) {
      const l = await limits(env, p);
      const r = await gift(env, p, to, 1);
      assert.deepEqual([l.why, l.until], [r.body.err ?? '', r.body.until ?? 0], `${p.name}: ${JSON.stringify(r.body)}`);
      if (r.body.sendable !== undefined) assert.equal(l.sendable, r.body.sendable, p.name);
      if (r.body.left !== undefined) assert.equal(l.left, r.body.left, p.name);
      whys.push(l.why);
    }
    assert.deepEqual(whys, ['nosend', 'bought', 'deposit', 'new', 'restored', 'held', 'cap', '']);
    audit(env);
    giftsWithinBought(env);
  });

  test('closed with gifts: 403 "off" when gifts are off, 503 "maintenance" in maintenance', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'LC');
    bought(env, a, 10);
    assert.deepEqual(await limits(env, a), { sendable: 10, left: 50, why: '', until: 0 });
    setCfg(env, 'features', { gift: false });
    const off = await get(env, a, '/v1/gift/limits');
    assert.deepEqual([off.status, off.body.err, off.body.what], [403, 'off', 'gift']);
    setCfg(env, 'features', { gift: true });
    setCfg(env, 'maintenance', 'Back soon');
    const shut = await get(env, a, '/v1/gift/limits');
    assert.deepEqual([shut.status, shut.body.err, shut.body.msg], [503, 'maintenance', 'Back soon']);
  });
});

describe('the seam after a gift', () => {
  test('a gift\'s batch keeps READ at index 5, and nothing after it while the seam is empty (the INBOX off)', async () => {
    clock.set(T0);
    const env = realEnv({ notes: false });
    const [a, b] = await players(env, 2, 'NA');
    bought(env, a, 10);
    const seen = [];
    const realBatch = env.DB.batch;
    env.DB.batch = async (list) => {
      if (list.some((st) => st.sql.includes('INSERT INTO gifts'))) seen.push(list.map((st) => st.sql.trim()));
      return realBatch.call(env.DB, list);
    };
    try {
      assert.equal((await gift(env, a, b, 10)).status, 200);
      refused(await gift(env, a, b, 1), 0);
    } finally {
      env.DB.batch = realBatch;
    }
    assert.equal(seen.length, 2, 'a gift that goes and one that is refused');
    for (const sqls of seen) {
      assert.equal(sqls.length, 6);
      assert.match(sqls[0], /^UPDATE accounts SET coins = coins - \?3, op = \?2/);
      assert.match(sqls[4], /^INSERT INTO gifts /);
      assert.match(sqls[5], /^SELECT s\.coins, s\.win_coins, s\.closed/);
      assert.ok(sqls[5].includes('AS old_op'), 'READ');
    }
    audit(env);
    giftsWithinBought(env);
  });

  test('with the INBOX on, the seam holds the receiver\'s note, after READ: one note for a gift that goes, none for one refused', { skip: NOTES_GONE }, async () => {
    clock.set(T0);
    const env = realEnv({ notes: true });
    const [a, b] = await players(env, 2, 'NB');
    bought(env, a, 10);
    const seen = [];
    const realBatch = env.DB.batch;
    env.DB.batch = async (list) => {
      if (list.some((st) => st.sql.includes('INSERT INTO gifts'))) seen.push(list.map((st) => st.sql.trim()));
      return realBatch.call(env.DB, list);
    };
    try {
      assert.equal((await gift(env, a, b, 10)).status, 200);
      refused(await gift(env, a, b, 1), 0);
    } finally {
      env.DB.batch = realBatch;
    }
    assert.equal(seen.length, 2);
    for (const sqls of seen) {
      assert.equal(sqls.length, 7);
      assert.ok(sqls[5].includes('AS old_op'), 'READ stays at 5');
      assert.match(sqls[6], /^INSERT INTO notes /);
    }
    assert.deepEqual(q(env, 'SELECT pid, kind, num FROM notes'), [{ pid: b.id, kind: 'gift', num: 10 }]);
    audit(env);
  });
});
