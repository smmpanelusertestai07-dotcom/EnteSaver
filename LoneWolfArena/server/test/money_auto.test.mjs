// MONEY_AUTO (design/MONEY_AUTO.txt): a reproduction test for each case that was a bug when the
// cases were written down. Each test says what the automatic rule of its case wants. Each was marked
// todo with the case's id (it failed for the reason MONEY_AUTO.txt gives) until the step that built
// the rule (step 2: deposits and the cron, step 3: rooms and withdrawals) took the todo away: every
// one of them passes now, and a new case's test starts the same way.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import * as C from '../src/config.js';
import worker from '../src/index.js';
import {
  MIN,
  Player,
  SEC,
  T0,
  audit,
  challenge,
  clock,
  fakePay,
  get,
  give,
  hello,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  startWith,
  sweep,
  wallet,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(16);
});
after(() => clock.restore());

const HOUR = 60 * MIN;

const orderState = (env, oid) => q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state;
const buyRows = (env, oid) => q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' AND ref = ?", oid);

// TranzUPI's webhook for an order, as wa-pay forwards it (form fields).
async function webhook(env, gw, oid) {
  const res = await worker.fetch(
    new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
    }),
    env,
  );
  return { status: res.status, text: await res.text() };
}

// A new phone with its own IP; p.recovery: its account's recovery code (for RESTORE COINS).
let ips = 0;
async function phone(env, name) {
  const p = new Player(name, { ip: `203.0.113.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

test('D4: the cron asks every open order, oldest due first: a paid order behind five newer unpaid ones is credited', async () => {
  clock.set(T0);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a, b] = await players(env, 2, 'D4');
    // a pays; the webhook is lost and a's app is closed: nothing asks GET /v1/buy/<oid> any more
    const paid = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
    gw.status[paid] = 'SUCCESS';
    // b opens BUY five times and goes BACK each time: five newer orders, never paid
    for (let i = 0; i < 5; i++) {
      clock.add(10 * SEC);
      assert.equal((await post(env, b, '/v1/buy', { pack: 'p10' })).status, 200);
    }
    // the cron, every 5 minutes for an hour
    for (let i = 0; i < 12; i++) {
      clock.add(5 * MIN);
      await sweep(env);
    }
    assert.equal(orderState(env, paid), 'paid', 'the paid order was asked and credited, though five newer orders wait');
    assert.deepEqual(buyRows(env, paid), [{ pid: a.id, d: 10 }]);
    audit(env);
  } finally {
    gw.restore();
  }
});

test('D5: a payment not confirmed in its first 24 hours (the cron down, or the gateway down, for a day) is still credited', async () => {
  for (const down of ['cron', 'gateway']) {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const gw = fakePay();
    try {
      const [a] = await players(env, 1, `D5${down}`);
      const { oid } = (await post(env, a, '/v1/buy', { pack: 'p50' })).body;
      gw.status[oid] = 'SUCCESS'; // paid at once; the webhook is lost, the app closed
      if (down === 'cron') {
        clock.add(C.DAY + 30 * MIN); // no cron run for a day
      } else {
        // the cron runs, but TranzUPI does not answer for a day
        const answering = globalThis.fetch;
        globalThis.fetch = async () => {
          throw new TypeError('fetch failed');
        };
        for (let t = 0; t < C.DAY + 30 * MIN; t += 30 * MIN) {
          clock.add(30 * MIN);
          await sweep(env);
        }
        globalThis.fetch = answering;
      }
      // everything works again: the cron, every 5 minutes for an hour
      for (let i = 0; i < 12; i++) {
        clock.add(5 * MIN);
        await sweep(env);
      }
      assert.equal(orderState(env, oid), 'paid', `the ${down} was down for a day: the payment is credited all the same`);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 50 }]);
      audit(env);
    } finally {
      gw.restore();
    }
  }
});

test('D6: a payment the gateway called failed, then completed, is credited by the cron without a second webhook', async () => {
  clock.set(T0);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a] = await players(env, 1, 'D6');
    const { oid } = (await post(env, a, '/v1/buy', { pack: 'p100' })).body;
    gw.status[oid] = 'FAILURE';
    clock.add(MIN);
    // the PAY page reads it: PAYMENT FAILED, and the game asks no more ('failed' is final for it)
    assert.equal((await get(env, a, `/v1/buy/${oid}`)).body.state, 'failed');
    // the bank completes the debit after all; no webhook comes
    gw.status[oid] = 'SUCCESS';
    for (let t = 0; t < C.DAY; t += 30 * MIN) {
      clock.add(30 * MIN);
      await sweep(env);
    }
    assert.equal(orderState(env, oid), 'paid', 'the failed order was watched, asked again and credited');
    assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 100 }]);
    audit(env);
  } finally {
    gw.restore();
  }
});

test('D7: a payment of another amount is credited for what was paid, once, and the order records what was paid', async () => {
  clock.set(T0);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a] = await players(env, 1, 'D7');
    const start = wallet(env, a).coins;
    const under = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
    const over = (await post(env, a, '/v1/buy', { pack: 'p50' })).body.oid;
    // TranzUPI says SUCCESS, for another amount than the order's price
    gw.status[under] = 'SUCCESS';
    gw.amounts[under] = '9.00';
    gw.status[over] = 'SUCCESS';
    gw.amounts[over] = '100.00';
    assert.equal((await get(env, a, `/v1/buy/${under}`)).body.state, 'paid', 'a payment came: the order is paid, for what was paid');
    assert.equal((await webhook(env, gw, over)).status, 200, 'answered, so the gateway stops sending it');
    // the same payments again (the webhook, the poll, the cron): nothing more
    await webhook(env, gw, under);
    await get(env, a, `/v1/buy/${over}`);
    clock.add(5 * MIN);
    await sweep(env);
    assert.deepEqual([buyRows(env, under), buyRows(env, over)], [[{ pid: a.id, d: 9 }], [{ pid: a.id, d: 100 }]], 'Rs 9: 9 coins; Rs 100: 100 coins');
    assert.equal(wallet(env, a).coins, start + 109);
    const order = (oid) => q1(env, 'SELECT state, inr, coins FROM pay_orders WHERE oid = ?', oid);
    assert.deepEqual([order(under), order(over)], [
      { state: 'paid', inr: '9.00', coins: 9 },
      { state: 'paid', inr: '100.00', coins: 100 },
    ], 'each order says what was paid and what was credited');
    assert.equal(q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', a.id).bought_paise, 10900, 'BOUGHT: what was paid');
    audit(env);
  } finally {
    gw.restore();
  }
});

test('D14: an order of an account RESTORE COINS moved away, paid after the restore, credits the account the player uses now', async () => {
  clock.set(T0);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const old = await phone(env, 'Old');
    const { oid } = (await post(env, old, '/v1/buy', { pack: 'p100' })).body; // paid only after the restore
    clock.add(MIN);
    const now = await phone(env, 'New');
    const moved = await post(env, now, '/v1/recover', { code: old.recovery });
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    const start = wallet(env, now).coins;
    // the payment comes now, by TranzUPI's webhook (the old phone cannot call any more)
    clock.add(MIN);
    gw.status[oid] = 'SUCCESS';
    assert.equal((await webhook(env, gw, oid)).status, 200);
    assert.equal(orderState(env, oid), 'paid');
    assert.deepEqual(buyRows(env, oid), [{ pid: now.id, d: 100 }], 'the buy row is on the account the player uses now');
    assert.equal(wallet(env, now).coins, start + 100, 'the coins are where the player can use them');
    assert.equal(wallet(env, old).coins, 0, 'nothing on the closed account');
    audit(env);
  } finally {
    gw.restore();
  }
});

test('E2: a gateway that never answers does not stop the cron from settling paid rooms', async (t) => {
  clock.set(T0);
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const gw = fakePay();
  try {
    const [a, b] = await players(env, 2, 'E2');
    const order = await post(env, a, '/v1/buy', { pack: 'p10' }); // an open order the cron asks about
    assert.equal(order.status, 200);
    const tid = await challenge(env, a, [b], { fee: 10 }); // a paid room nobody starts
    clock.add(C.OPEN_MAX + MIN); // its time is up: the cron refunds it
    // from now on TranzUPI takes every call and never answers (it gives up only when the caller does);
    // the timers are node's mock ones, so the call's time limit passes without real waiting
    t.mock.timers.enable({ apis: ['setTimeout'] });
    let called;
    const asked = new Promise((ok) => (called = ok));
    globalThis.fetch = (url, init = {}) => {
      called();
      return new Promise((_, fail) => init.signal?.addEventListener('abort', () => fail(init.signal.reason)));
    };
    let ended = false;
    const run = sweep(env).then(() => (ended = true));
    await asked;
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'refunded', 'the room is refunded before the run asks the gateway');
    assert.equal(ended, false, 'the run waits on the gateway');
    t.mock.timers.tick(C.PAY_WAIT);
    await run;
    assert.equal(q1(env, 'SELECT misses FROM pay_orders WHERE oid = ?', order.body.oid).misses, 1, 'the call gave up at PAY_WAIT: asked again later');
    audit(env);
  } finally {
    gw.restore();
  }
});

test('R7: START sent again after its answer was lost gets the first answer, and nothing is taken twice', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [h, p] = await players(env, 2, 'R7');
  const tid = await challenge(env, h, [p], { fee: 20 });
  // the server started the room; the host's game never got this answer
  const first = await startWith(env, h, tid, [[h, 0], [p, 1]]);
  clock.add(5 * SEC);
  const again = await post(env, h, `/v1/t/${tid}/start`, { roster: [{ id: h.id, team: 0 }, { id: p.id, team: 1 }] });
  assert.equal(again.status, 200, `the same START again: the first answer (got ${JSON.stringify(again.body)})`);
  assert.deepEqual([again.body.pot, again.body.coins, again.body.win_coins], [first.pot, first.coins, first.win_coins]);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE pid = ? AND kind = 'fee' AND ref = ?", h.id, tid).n, 1, 'the host fee once');
  // another roster is still refused
  const other = await post(env, h, `/v1/t/${tid}/start`, { roster: [{ id: h.id, team: 1 }, { id: p.id, team: 0 }] });
  assert.deepEqual([other.status, other.body.err], [409, 'state']);
  audit(env);
});

test('W2: a withdrawal nobody answers is returned by the cron after WITHDRAW_WAIT, with its reason, once', async () => {
  const WAIT = C.WITHDRAW_WAIT; // (the rule's limit: MONEY_AUTO W2)
  clock.set(T0);
  // (with the Worker variable WITHDRAW_AUTO_RETURN on, as it will be once the admin panel has CLAIM;
  // while it is off a request waits for the owner's answer: test/withdraw_auto.test.mjs, the switch)
  const env = makeEnv({ WITHDRAW_AUTO_RETURN: 'true' });
  const [a] = await players(env, 1, 'W2');
  give(env, a, 0, 100); // 100 diamonds (WINNING)
  const start = wallet(env, a);
  const w = await post(env, a, '/v1/withdraw', { upi: 'player@ybl', amount: 100 });
  assert.equal(w.status, 200, JSON.stringify(w.body));
  const request = () => q1(env, 'SELECT state, note FROM withdrawals WHERE wid = ?', w.body.wid);
  const backs = () => q(env, "SELECT pid, d, w FROM ledger WHERE kind = 'withdraw_back' AND ref = ?", w.body.wid);
  // the cron, every hour up to the limit: the request waits for the owner
  for (let t = HOUR; t < WAIT; t += HOUR) {
    clock.set(T0 + t);
    await sweep(env);
  }
  assert.equal(request().state, 'requested', 'still waiting before the limit');
  // past the limit: returned by itself, with the reason
  clock.set(T0 + WAIT + 5 * MIN);
  await sweep(env);
  assert.equal(request().state, 'rejected', 'returned by itself, never REQUESTED for good');
  assert.ok(request().note.length > 0, 'with its reason');
  assert.deepEqual(backs(), [{ pid: a.id, d: 100, w: 100 }], 'the diamonds back to WINNING, one row');
  assert.deepEqual(wallet(env, a), start);
  // the cron again: nothing more
  clock.add(5 * MIN);
  await sweep(env);
  assert.equal(backs().length, 1);
  audit(env);
});
