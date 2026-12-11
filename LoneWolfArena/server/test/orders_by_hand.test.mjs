// ORDERS THE OWNER SETTLES BY HAND (design/MONEY_AUTO.txt E1 "Owner:", his decision of 11 Dec 2026;
// src/config.js ORDERS_WATCHED_FROM): an order made before ORDERS_WATCHED_FROM (11 Dec 2026, 00:00
// IST) that is not finished (pending or failed, not closed: as the live database has those of 3 and
// 4 Dec, next_check 0 after migration 0012) is the owner's to settle by hand. No automatic check asks
// TranzUPI about it, neither the cron nor the PAY page's poll (the fake TranzUPI's gw.asked shows no
// request about it), and it never holds back the checks of a newer order; its reason promises no
// coins; TranzUPI's own webhook still decides it. Its account's admin DELETE: admin/test/users.test.mjs.
// Every test ends with the money audit.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import * as C from '../src/config.js';
import worker from '../src/index.js';
import { byHand, isOpen, orderReason } from '../src/pay.js';
import { istDate } from '../src/util.js';
import { MIN, T0, audit, clock, coins, fakePay, get, makeEnv, makeKeys, players, post, q, q1, sweep } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(6);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const CUT = C.ORDERS_WATCHED_FROM;
// the players' accounts are made a few days before ORDERS_WATCHED_FROM, as the live ones were
const EARLY = Date.UTC(2026, 11, 2, 6); // 2 Dec 2026, 11:30 IST
const FAILED = 'Payment failed. If money left your bank, your bank returns it.';
const UNCONFIRMED = 'The payment service never confirmed a payment for this QR, so no coins were added.';

// An open order of p made at `created`, as the wa-api before the automatic checks made it (its
// statement names its columns) and migration 0012 left it: next_check 0 (or `next`), misses 0,
// failed_at 0, closed_at 0. Returns its oid.
let made = 0;
function order(env, p, created, state = 'failed', next = 0) {
  const oid = `WA${(++made).toString(16).toUpperCase().padStart(24, '0')}`;
  q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, next_check)
    VALUES (?, ?, 'p10', 10, '10.00', ?, 'https://tranzupi.com/pay/old', ?, ?, ?, ?)`, oid, p.id, `vk${made}`, state, created, created + 3 * MIN, next);
  return oid;
}
const rows = (env, oids) => oids.map((oid) => q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid));
const buys = (env) => q(env, "SELECT ref, pid, d FROM ledger WHERE kind = 'buy' ORDER BY n");

// TranzUPI's webhook for oid, with its verify_key, as wa-pay forwards it: [status, text].
async function hook(env, oid) {
  const { vkey } = q1(env, 'SELECT vkey FROM pay_orders WHERE oid = ?', oid);
  const res = await worker.fetch(
    new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ order_id: oid, verify_key: vkey, status: 'SUCCESS' }).toString(),
    }),
    env
  );
  return [res.status, await res.text()];
}

test('the cron never asks TranzUPI about an open order made before ORDERS_WATCHED_FROM (failed or pending, next_check 0 as 0012 leaves it, or due long ago), however many: it asks the newer ones in the same run, and later', async () => {
  clock.set(EARLY);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a, b] = await players(env, 2, 'CR');
    // failed and pending orders of 3 Dec, more than a run asks about (ORDER_SWEEP_N): next_check 0
    // as 0012 leaves them, or due long ago (the cron would ask those first if it chose them); and
    // one made a moment before ORDERS_WATCHED_FROM
    const old = [];
    for (let i = 0; i < C.ORDER_SWEEP_N + 2; i++) {
      old.push(order(env, a, Date.UTC(2026, 11, 3, 4) + i * HOUR, i % 2 ? 'pending' : 'failed', i < 3 ? 0 : Date.UTC(2026, 11, 4)));
    }
    old.push(order(env, a, CUT - 1));
    // one made at ORDERS_WATCHED_FROM itself, and one made now (POST /v1/buy): both watched
    const at = order(env, b, CUT);
    clock.set(T0);
    const fresh = (await post(env, b, '/v1/buy', { pack: 'p10' })).body.oid;
    // TranzUPI would say each of them was paid
    for (const oid of [...old, at, fresh]) {
      gw.status[oid] = 'SUCCESS';
      gw.amounts[oid] = '10.00';
    }
    const before = rows(env, old);
    clock.set(T0 + C.ORDER_CHECKS[0]);
    await sweep(env);
    assert.deepEqual(gw.asked, [fresh, at], 'only the orders made from ORDERS_WATCHED_FROM on, both in this run (next_check 0 after the others due)');
    assert.deepEqual(buys(env), [{ ref: fresh, pid: b.id, d: 10 }, { ref: at, pid: b.id, d: 10 }], 'both credited');
    assert.deepEqual(rows(env, old), before, 'the older ones as they were');
    // the runs after it, up to past every check time and ORDER_GIVE_UP: the older orders are never
    // asked, closed or credited; a new order of their player is asked as any other
    clock.set(T0 + C.DAY);
    const later = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
    for (const t of [T0 + C.DAY + C.ORDER_CHECKS[0], T0 + 4 * C.DAY, T0 + 12 * C.DAY]) {
      clock.set(t);
      await sweep(env);
    }
    assert.deepEqual(gw.asked, [fresh, at, later, later], 'the new order at its first check, then at the check that closed it');
    assert.ok(q1(env, 'SELECT closed_at FROM pay_orders WHERE oid = ?', later).closed_at > 0, 'no payment came for it: closed');
    assert.deepEqual(rows(env, old), before, 'the older ones still as they were: the owner settles them');
    assert.equal(buys(env).length, 2);
    audit(env);
  } finally {
    gw.restore();
  }
});

test("the PAY page's poll (GET /v1/buy/<oid>) asks TranzUPI nothing about an order made before ORDERS_WATCHED_FROM, and it promises no coins; the same player's new order is asked and credited", async () => {
  clock.set(EARLY);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a] = await players(env, 1, 'PO');
    const failed = order(env, a, Date.UTC(2026, 11, 3, 9), 'failed');
    const pending = order(env, a, Date.UTC(2026, 11, 4, 9), 'pending');
    for (const oid of [failed, pending]) {
      gw.status[oid] = 'SUCCESS'; // (TranzUPI would say paid)
      gw.amounts[oid] = '10.00';
    }
    const before = rows(env, [failed, pending]);
    clock.set(T0);
    const c0 = coins(env, a);
    const read = async (oid) => {
      const r = await get(env, a, `/v1/buy/${oid}`);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      return [r.body.state, r.body.reason, r.body.balance];
    };
    assert.deepEqual(await read(failed), ['failed', FAILED, c0]);
    assert.deepEqual(await read(pending), ['expired', UNCONFIRMED, c0]);
    assert.deepEqual(gw.asked, [], 'no request about either');
    assert.deepEqual(rows(env, [failed, pending]), before, 'both as they were');
    // /v1/tx lists them with the same words
    const told = Object.fromEntries((await get(env, a, '/v1/tx')).body.orders.map((o) => [o.oid, [o.state, o.reason]]));
    assert.deepEqual([told[failed], told[pending]], [['failed', FAILED], ['expired', UNCONFIRMED]]);
    // they hold nothing back: the same player buys again, and the PAY page's poll asks about that one
    const r = await post(env, a, '/v1/buy', { pack: 'p10' });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    gw.status[r.body.oid] = 'SUCCESS';
    assert.deepEqual(await read(r.body.oid), ['paid', 'Payment received: 10 coins added.', c0 + 10]);
    assert.deepEqual(await read(failed), ['failed', FAILED, c0 + 10]);
    assert.deepEqual(gw.asked, [r.body.oid], 'only the new order was asked about');
    assert.deepEqual(buys(env), [{ ref: r.body.oid, pid: a.id, d: 10 }]);
    audit(env);
  } finally {
    gw.restore();
  }
});

test("TranzUPI's webhook still decides an order made before ORDERS_WATCHED_FROM: a payment it confirms is credited once; after a FAILURE the order stays the owner's", async () => {
  clock.set(EARLY);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a] = await players(env, 1, 'WH');
    const paid = order(env, a, Date.UTC(2026, 11, 3, 9), 'failed');
    const failing = order(env, a, Date.UTC(2026, 11, 4, 9), 'pending');
    clock.set(T0);
    const c0 = coins(env, a);
    gw.status[paid] = 'SUCCESS';
    gw.amounts[paid] = '10.00';
    assert.deepEqual(await hook(env, paid), [200, 'OK']);
    assert.deepEqual(gw.asked, [paid], 'the webhook asks check-order-status, as for any order');
    assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', paid).state, 'paid');
    assert.deepEqual(buys(env), [{ ref: paid, pid: a.id, d: 10 }]);
    assert.equal(coins(env, a), c0 + 10);
    assert.deepEqual(await hook(env, paid), [200, 'OK'], 'sent again: nothing asked, nothing added');
    assert.deepEqual([gw.asked, coins(env, a)], [[paid], c0 + 10]);
    // TranzUPI says FAILURE for the pending one: failed now, and still no check asks about it
    gw.status[failing] = 'FAILURE';
    assert.deepEqual(await hook(env, failing), [200, 'OK']);
    assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', failing).state, 'failed');
    const r = (await get(env, a, `/v1/buy/${failing}`)).body;
    assert.deepEqual([r.state, r.reason], ['failed', FAILED]);
    for (const t of [T0 + C.FAILED_CHECKS[0], T0 + C.DAY, T0 + 4 * C.DAY]) {
      clock.set(t);
      await sweep(env);
    }
    assert.deepEqual(gw.asked, [paid, failing], 'nothing asked since the webhook');
    audit(env);
  } finally {
    gw.restore();
  }
});

test('the words: an order made before ORDERS_WATCHED_FROM promises no coins, as no check asks about it; one made from then on keeps its promise; a finished one reads the same either way', () => {
  assert.deepEqual([istDate(CUT - 1), istDate(CUT), new Date(CUT).toISOString()], ['2026-12-10', '2026-12-11', '2026-12-10T18:30:00.000Z'], '11 Dec 2026, 00:00 IST');
  const now = T0;
  const o = (x) => ({ oid: 'WA' + '0'.repeat(24), state: 'failed', coins: 10, inr: '10.00', asked_inr: '', created: CUT - 1, expires: CUT - 1 + 3 * MIN,
    paid_at: 0, closed_at: 0, misses: 0, failed_at: 0, next_check: 0, ...x });
  // made before it: the owner's
  for (const x of [o({}), o({ state: 'pending' }), o({ created: Date.UTC(2026, 11, 3, 9) })]) assert.deepEqual([isOpen(x), byHand(x)], [false, true]);
  assert.equal(orderReason(o({}), now), FAILED);
  assert.equal(orderReason(o({ failed_at: CUT - 1, next_check: now }), now), FAILED, 'whatever its columns say about checks');
  assert.equal(orderReason(o({ state: 'pending' }), now), UNCONFIRMED);
  assert.equal(orderReason(o({ state: 'pending', misses: 3 }), now), UNCONFIRMED);
  // made from it on: watched, and its words promise the coins as before
  for (const x of [o({ created: CUT }), o({ state: 'pending', created: CUT })]) assert.deepEqual([isOpen(x), byHand(x)], [true, false]);
  assert.equal(orderReason(o({ created: CUT }), now), `${FAILED} If the payment goes through after all, your coins are added by themselves.`);
  assert.equal(orderReason(o({ state: 'pending', created: CUT, expires: CUT + 3 * MIN }), now),
    'QR expired. The payment service has not confirmed it yet: if you paid, your coins are added by themselves as soon as it does.');
  assert.equal(orderReason(o({ state: 'pending', created: now - MIN, expires: now + 2 * MIN }), now), 'Waiting for your payment.');
  // finished (paid, closed): nobody's to settle, the same words whenever it was made
  for (const created of [CUT - 1, CUT]) {
    for (const x of [o({ created, state: 'paid' }), o({ created, closed_at: CUT + C.DAY }), o({ created, state: 'pending', closed_at: CUT + C.DAY })]) {
      assert.deepEqual([isOpen(x), byHand(x)], [false, false]);
    }
    assert.equal(orderReason(o({ created, state: 'paid' }), now), 'Payment received: 10 coins added.');
    assert.equal(orderReason(o({ created, closed_at: CUT + C.DAY }), now), FAILED);
    assert.equal(orderReason(o({ created, state: 'pending', closed_at: CUT + C.DAY }), now), 'No payment came for this QR.');
  }
});
