import assert from 'node:assert/strict';
import { afterEach, before, test } from 'node:test';
import worker from '../src/index.js';
import { T0, audit, challenge, clock, get, makeEnv, makeKeys, players, post, q, q1 } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(10);
});

// A stand-in for TranzUPI: create-order, check-order-status and the hosted payment page.
const realFetch = globalThis.fetch;
let gw;
function fakeGateway() {
  gw = { status: 'PENDING', amount: null, calls: [] };
  globalThis.fetch = async (url, init = {}) => {
    const u = String(url);
    const f = init.body ? new URLSearchParams(String(init.body)) : new URLSearchParams();
    gw.calls.push({ u, f: Object.fromEntries(f) });
    if (u.endsWith('/api/create-order')) {
      gw.order = Object.fromEntries(f);
      return Response.json({ status: true, result: { orderId: f.get('order_id'), payment_url: 'https://tranzupi.com/pay/TOKEN1' } });
    }
    if (u === 'https://tranzupi.com/pay/TOKEN1') {
      return new Response('<img id="qr-image" src="data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=" alt="">\n var ttl     = 178;');
    }
    if (u.endsWith('/api/check-order-status')) {
      return Response.json({
        status: 'COMPLETED',
        result: { orderId: f.get('order_id'), status: gw.status, amount: gw.amount ?? gw.order.amount, utr: '454525454245' },
      });
    }
    throw new Error('unexpected fetch ' + u);
  };
}
afterEach(() => {
  globalThis.fetch = realFetch;
});

// coins bought so far (they land in coins; paid_coins stays 0)
const paidCoins = (env, p) => {
  assert.equal(q1(env, 'SELECT paid_coins FROM accounts WHERE id = ?', p.id).paid_coins, 0);
  return q1(env, "SELECT COALESCE(SUM(d), 0) AS s FROM ledger WHERE pid = ? AND kind = 'buy'", p.id).s;
};

function hook(env, fields) {
  const body = new URLSearchParams(fields).toString();
  return worker.fetch(
    new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
      method: 'POST',
      body,
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
    }),
    env
  );
}

test('buy: order made with the key on the server; QR, ttl and pay_url come back', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
  const [a] = await players(env, 1, 'B');
  const r = await post(env, a, '/v1/buy', { pack: 'p100' });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.match(r.body.oid, /^WA[0-9A-F]{24}$/);
  assert.equal(r.body.coins, 100);
  assert.equal(r.body.inr, '100.00', '1 coin = Rs 1');
  assert.equal(r.body.qr_svg, 'PHN2Zz48L3N2Zz4=');
  assert.equal(r.body.ttl, 178);
  assert.equal(r.body.pay_url, 'https://tranzupi.com/pay/TOKEN1');
  assert.equal(gw.order.user_token, 'k-test');
  assert.equal(gw.order.amount, '100.00');
  assert.equal(gw.order.remark2, 'p100');
  assert.equal(gw.order.remark1, a.id);
  assert.ok(!JSON.stringify(r.body).includes(gw.order.verify_key), 'verify_key stays on the server');
  assert.equal((await post(env, a, '/v1/buy', { pack: 'c7' })).status, 400);
});

test('status: pending, then expired after the QR ends, then SUCCESS adds paid coins once; another amount counts for what was paid', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'C');
  const free = q1(env, 'SELECT coins FROM accounts WHERE id = ?', a.id).coins;
  const made = await post(env, a, '/v1/buy', { pack: 'p10' });
  assert.deepEqual([made.status, made.body.coins, made.body.inr], [200, 10, '10.00']);
  const { oid } = made.body;
  assert.equal((await get(env, a, `/v1/buy/${oid}`)).body.state, 'pending');
  clock.add(200 * 1000);
  assert.equal((await get(env, a, `/v1/buy/${oid}`)).body.state, 'expired');
  gw.status = 'SUCCESS';
  const r = await get(env, a, `/v1/buy/${oid}`);
  assert.equal(r.body.state, 'paid');
  assert.equal(paidCoins(env, a), 10);
  const bal = r.body.balance;
  assert.equal((await get(env, a, `/v1/buy/${oid}`)).body.balance, bal, 'no second credit');
  assert.equal(paidCoins(env, a), 10);
  assert.equal(q1(env, 'SELECT coins FROM accounts WHERE id = ?', a.id).coins, free + 10, 'bought coins land in coins');
  const rows = q(env, "SELECT d, pd, kind, ref FROM ledger WHERE pid = ? AND kind = 'buy'", a.id);
  assert.deepEqual(rows, [{ d: 10, pd: 0, kind: 'buy', ref: oid }]);
  // another order, for which TranzUPI says Rs 1 was paid instead of its Rs 10 (MONEY_AUTO D7): what
  // was paid counts, at the order's own price per coin, never the price asked (Rs 1: 1 coin, not 10)
  gw.status = 'PENDING';
  const other = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
  gw.status = 'SUCCESS';
  gw.amount = '1.00';
  const o = await get(env, a, `/v1/buy/${other}`);
  assert.deepEqual([o.body.state, o.body.coins, o.body.balance], ['paid', 1, bal + 1]);
  assert.equal(o.body.reason, 'You paid ₹1.00 instead of ₹10.00: 1 coin added for what you paid.');
  gw.amount = '10.00'; // TranzUPI saying another amount later changes nothing: credited once
  assert.equal((await get(env, a, `/v1/buy/${other}`)).body.balance, bal + 1);
  assert.deepEqual(q(env, "SELECT d FROM ledger WHERE pid = ? AND kind = 'buy' ORDER BY n", a.id), [{ d: 10 }, { d: 1 }]);
  audit(env);
});

test('another player cannot read my order', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a, b] = await players(env, 2, 'D');
  const { oid } = (await post(env, a, '/v1/buy', { pack: 'p10' })).body;
  assert.match(oid, /^WA[0-9A-F]{24}$/, 'the order was made');
  assert.equal((await get(env, a, `/v1/buy/${oid}`)).status, 200);
  assert.equal((await get(env, b, `/v1/buy/${oid}`)).status, 404);
});

test('webhook: wrong verify_key refused; right one + SUCCESS credits once; unknown order ignored', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'E');
  const { oid } = (await post(env, a, '/v1/buy', { pack: 'p500' })).body;
  assert.equal(gw.order.amount, '500.00');
  const vk = gw.order.verify_key;
  assert.equal((await hook(env, { order_id: oid, amount: '500.00', verify_key: 'nope' })).status, 401);
  assert.equal((await hook(env, { order_id: oid, amount: '500.00', verify_key: vk })).status, 503, 'not SUCCESS yet: retry');
  assert.equal(paidCoins(env, a), 0);
  gw.status = 'SUCCESS';
  for (let i = 0; i < 3; i++) assert.equal((await hook(env, { order_id: oid, amount: '500.00', verify_key: vk })).status, 200);
  assert.equal(paidCoins(env, a), 500);
  assert.equal((await hook(env, { order_id: 'ORD1001', amount: '499.00' })).status, 200);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'buy'").n, 1);
  audit(env);
});

test('at most 10 orders a day per player; no key: 501 soon', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'F');
  for (let i = 0; i < 10; i++) assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).status, 200);
  assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).body.err, 'slow');
  const env2 = makeEnv();
  const [b] = await players(env2, 1, 'G');
  assert.equal((await post(env2, b, '/v1/buy', { pack: 'p10' })).status, 501);
});

test('bought coins are ordinary coins (usable for entry fees) for every account', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'H');
  const before = q1(env, 'SELECT coins FROM accounts WHERE id = ?', a.id).coins;
  const { oid } = (await post(env, a, '/v1/buy', { pack: 'p100' })).body;
  gw.status = 'SUCCESS';
  assert.equal((await get(env, a, `/v1/buy/${oid}`)).body.state, 'paid');
  assert.equal(q1(env, 'SELECT coins FROM accounts WHERE id = ?', a.id).coins, before + 100);
  assert.equal(paidCoins(env, a), 100);
  const tid = await challenge(env, a, [], { fee: 50 });
  assert.ok(tid, 'a room made with bought coins');
  audit(env);
});

test('GET /v1/tx: rows with reasons and the buy order; orders list shows expired ones', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'T');
  const first = (await post(env, a, '/v1/buy', { pack: 'p100' })).body.oid;
  gw.status = 'SUCCESS';
  await get(env, a, `/v1/buy/${first}`);
  gw.status = 'PENDING';
  const second = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
  clock.add(300 * 1000);
  const r = await get(env, a, '/v1/tx');
  assert.equal(r.status, 200, JSON.stringify(r.body));
  const buyRow = r.body.rows.find((x) => x.kind === 'buy');
  assert.equal(buyRow.reason, 'Coins bought (UPI ₹100.00)');
  assert.deepEqual([buyRow.d, buyRow.order.inr, buyRow.order.pack], [100, '100.00', 'p100']);
  assert.equal(buyRow.order.oid, first);
  assert.equal(buyRow.order.utr, '454525454245');
  assert.equal(buyRow.order.state, 'paid');
  assert.equal(r.body.rows.find((x) => x.kind === 'start').reason, 'Welcome coins');
  const o2 = r.body.orders.find((x) => x.oid === second);
  assert.deepEqual([o2.state, o2.coins, o2.inr, o2.pack], ['expired', 10, '10.00', 'p10']);
});

test('the cron credits a paid order whose webhook never came', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'S');
  assert.equal((await post(env, a, '/v1/buy', { pack: 'p100' })).status, 200);
  gw.status = 'SUCCESS';
  clock.add(2 * 60 * 1000);
  await worker.scheduled({}, env);
  assert.equal(paidCoins(env, a), 100);
  await worker.scheduled({}, env);
  assert.equal(paidCoins(env, a), 100, 'once');
});
