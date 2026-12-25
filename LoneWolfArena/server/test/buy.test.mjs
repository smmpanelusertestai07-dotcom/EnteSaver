import assert from 'node:assert/strict';
import { afterEach, before, test } from 'node:test';
import { ORDERS_PER_DAY, POLLS_A_MINUTE, POLL_GAP, SAME_UTR_WITHIN } from '../src/config.js';
import worker from '../src/index.js';
import { WEBHOOK_MAX } from '../src/pay.js';
import { MIN, T0, audit, challenge, clock, get, makeEnv, makeKeys, players, post, q, q1, sweep } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(13);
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
        result: { orderId: f.get('order_id'), status: gw.status, amount: gw.amount ?? gw.order.amount, utr: 'utr' in gw ? gw.utr : '454525454245' },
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
  // (money v3 B8: a random word of this order alone; TranzUPI is never told the account id)
  assert.match(gw.order.remark1, /^[0-9a-f]{32}$/);
  assert.notEqual(gw.order.remark1, a.id);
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
  clock.add(POLL_GAP); // (the page's next poll)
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

test('status: an open order is asked about at most once in POLL_GAP, however often it is polled, and all of a player\'s orders POLLS_A_MINUTE times a minute; the webhook and the cron ask all the same', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a, b] = await players(env, 2, 'P');
  const asked = (oid) => gw.calls.filter((c) => c.u.endsWith('/api/check-order-status') && (!oid || c.f.order_id === oid)).length;
  const orders = [];
  for (let i = 0; i < 4; i++) orders.push((await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid);
  const [one, two] = orders;
  const poll = (p, oid) => get(env, p, `/v1/buy/${oid}`);
  assert.equal((await poll(a, one)).body.state, 'pending');
  gw.status = 'SUCCESS';
  for (let i = 0; i < 5; i++) {
    clock.add(POLL_GAP / 5 - 1);
    const r = await poll(a, one);
    assert.deepEqual([r.status, r.body.state, r.body.balance], [200, 'pending', 200], 'its row answers');
  }
  assert.equal(asked(one), 1);
  assert.equal((await poll(a, two)).body.state, 'paid', 'another order is asked at once');
  clock.add(5);
  assert.equal((await poll(a, one)).body.state, 'paid', 'POLL_GAP after the last question');
  assert.deepEqual([asked(one), asked(two)], [2, 1]);
  await poll(a, one);
  assert.equal(asked(one), 2, 'a paid order is asked no more');
  // many polls of several orders: POLLS_A_MINUTE questions a minute, and none of another player's
  gw.status = 'PENDING';
  clock.add(MIN);
  const before = asked();
  const other = (await post(env, b, '/v1/buy', { pack: 'p10' })).body.oid;
  for (let i = 0; i < 24; i++) {
    for (const oid of orders.slice(2)) assert.equal((await poll(a, oid)).status, 200);
    clock.add(i < 23 ? POLL_GAP : 0);
  }
  assert.equal(asked() - before, POLLS_A_MINUTE, '48 polls of two orders within a minute');
  assert.equal((await poll(b, other)).status, 200);
  assert.equal(asked(other), 1);
  // the webhook asks whatever the polls did; so does the cron once an order is due
  gw.status = 'SUCCESS';
  const vkey = q1(env, 'SELECT vkey FROM pay_orders WHERE oid = ?', orders[2]).vkey;
  assert.equal((await hook(env, { order_id: orders[2], verify_key: vkey })).status, 200);
  await sweep(env);
  assert.deepEqual(q(env, 'SELECT state FROM pay_orders WHERE pid = ?', a.id).map((x) => x.state), Array(4).fill('paid'));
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

test('webhook of an order that is not in the database: 200, nothing changes, and its id in the log, five lines a minute at most', async (t) => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'U');
  const said = t.mock.method(console, 'error', () => {});
  const lines = () => said.mock.calls.map((c) => c.arguments.join(' '));
  const id = (i) => `WA${String(i).padStart(24, '0')}`;
  assert.equal((await hook(env, { order_id: id(1), verify_key: 'x' })).status, 200);
  assert.deepEqual(lines(), [`wa-api webhook: ${id(1)} is not in the database: a payment for it cannot be credited`]);
  for (let i = 2; i <= 9; i++) assert.equal((await hook(env, { order_id: id(i), verify_key: 'x' })).status, 200);
  assert.equal(lines().length, 5);
  clock.add(MIN);
  assert.equal((await hook(env, { order_id: id(10), verify_key: 'x' })).status, 200);
  assert.deepEqual([lines().length, lines().at(-1).includes(id(10))], [6, true]);
  // an id of another form is none of ours: no line, and nothing of it in the log
  assert.equal((await hook(env, { order_id: 'ORD1001 <b>', verify_key: 'x' })).status, 200);
  assert.equal(lines().length, 6);
  assert.equal(gw.calls.length, 0, 'TranzUPI is not asked');
  assert.equal(paidCoins(env, a), 0);
  audit(env);
});

test('one bank reference on two orders: both credited, the owner gets one line to look at them; an order without a real reference and one of long ago count for nothing; a mark that fails holds no payment back', async (t) => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a, b] = await players(env, 2, 'V');
  const warned = t.mock.method(console, 'warn', () => {});
  const marks = () => q(env, 'SELECT at, user, action, target, detail, reason, op FROM admin_log ORDER BY n').map((r) => ({ ...r, detail: JSON.parse(r.detail) }));
  const buy = async (p) => (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
  const pay = async (p, oid, utr) => {
    gw.utr = utr;
    gw.status = 'SUCCESS';
    const r = await get(env, p, `/v1/buy/${oid}`);
    gw.status = 'PENDING';
    return r.body.state;
  };
  const first = await buy(a);
  assert.equal(await pay(a, first, '634512345678'), 'paid');
  const own = await buy(b);
  assert.equal(await pay(b, own, '634512345679'), 'paid');
  assert.deepEqual(marks(), [], 'a reference of its own');
  // the same reference on another player's order: credited, and marked once
  clock.add(MIN);
  const second = await buy(b);
  assert.equal(await pay(b, second, '634512345678'), 'paid');
  assert.deepEqual([paidCoins(env, a), paidCoins(env, b)], [10, 20]);
  const mark = { at: Date.now(), user: 'SERVER', action: 'order_same_utr', target: second, reason: '', op: `utr:${second}` };
  assert.deepEqual(marks(), [{ ...mark, detail: { utr: '634512345678', other: first, player: b.id, other_player: a.id, inr: '10.00' } }]);
  assert.deepEqual(warned.mock.calls.map((c) => c.arguments[0]), [`wa-api pay: ${second}: credited; its bank reference is on ${first} too: for the owner to look at`]);
  // asked again, by the webhook too: nothing more
  const vkey = q1(env, 'SELECT vkey FROM pay_orders WHERE oid = ?', second).vkey;
  assert.equal((await hook(env, { order_id: second, verify_key: vkey })).status, 200);
  assert.equal(marks().length, 1);
  // no reference, or a word in its place, is no reference
  for (const utr of ['', 'NA', 'none', 'NOT AVAILABLE', undefined]) for (const p of [a, b]) assert.equal(await pay(p, await buy(p), utr), 'paid');
  assert.equal(marks().length, 1, 'no mark');
  // a reference that comes again after SAME_UTR_WITHIN is another transfer's
  clock.add(SAME_UTR_WITHIN + MIN);
  assert.equal(await pay(a, await buy(a), '634512345678'), 'paid');
  assert.equal(marks().length, 1);
  // the webhook's credit is marked too
  const third = await buy(b);
  gw.status = 'SUCCESS';
  gw.utr = '634512345678';
  assert.equal((await hook(env, { order_id: third, verify_key: q1(env, 'SELECT vkey FROM pay_orders WHERE oid = ?', third).vkey })).status, 200);
  assert.deepEqual(marks().map((m) => m.target), [second, third]);
  gw.status = 'PENDING';
  // the mark cannot be written: the payment is credited all the same, and the log says so
  const failed = t.mock.method(console, 'error', () => {});
  env.DB.db.exec("CREATE TRIGGER no_marks BEFORE INSERT ON admin_log BEGIN SELECT RAISE(ABORT, 'no room'); END");
  const was = paidCoins(env, a);
  assert.equal(await pay(a, await buy(a), '634512345678'), 'paid');
  assert.equal(paidCoins(env, a), was + 10);
  assert.equal(failed.mock.calls.length, 1);
  assert.match(failed.mock.calls[0].arguments[0], /credited; looking for its bank reference on other orders failed/);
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

test('no order made: one line in the log with its id and what TranzUPI said, short and never the key; the key is used without the blanks around it', async (t) => {
  fakeGateway();
  const made = globalThis.fetch;
  const env = makeEnv({ TRANZUPI_KEY: ' a-key-of-the-test\r\n' });
  const [a] = await players(env, 1, 'NOKEY');
  assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).status, 200);
  assert.equal(gw.order.user_token, 'a-key-of-the-test');
  const warn = t.mock.method(console, 'warn', () => {});
  let sent;
  const answers = [
    [() => Response.json({ status: false, message: 'The token a-key-of-the-test is not known\n' }), 'status false, "The token (the key) is not known"'],
    [() => Response.json({ status: 'ERROR', msg: 'x'.repeat(500) }), `status ERROR, "${'x'.repeat(120)}"`],
    [() => Response.json({ status: true, result: { payment_url: 'https://elsewhere.example/pay/1' } }), 'status true, ""'],
    [() => Response.json(['what']), 'status undefined, ""'],
    [() => new Response('<html>busy</html>', { status: 502 }), 'no answer'],
    [() => Promise.reject(new Error('gone')), 'no answer'],
  ];
  for (const [answer, said] of answers) {
    globalThis.fetch = async (url, init) => ((sent = new URLSearchParams(String(init?.body ?? '')).get('order_id')), String(url).endsWith('/api/create-order') ? answer() : made(url, init));
    warn.mock.resetCalls();
    const r = await post(env, a, '/v1/buy', { pack: 'p10' });
    assert.deepEqual([r.status, r.body.err], [502, 'pay']);
    assert.deepEqual(warn.mock.calls.map((c) => c.arguments), [[`wa-api pay: ${sent}: TranzUPI made no order: ${said}`]]);
  }
  const none = makeEnv({ TRANZUPI_KEY: ' \n' });
  const [b] = await players(none, 1, 'BLANK');
  assert.equal((await post(none, b, '/v1/buy', { pack: 'p10' })).status, 501);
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

// ---- the day's ORDERS_PER_DAY inside the order's INSERT

// Two orders of a at once: both pass the first count, TranzUPI makes both, then both are stored.
async function twoAtOnce(env, a) {
  const made = globalThis.fetch;
  const held = [];
  globalThis.fetch = (url, init) => {
    if (!String(url).endsWith('/api/create-order')) return made(url, init);
    return new Promise((go) => {
      held.push(go);
      if (held.length === 2) for (const f of held.splice(0)) f();
    }).then(() => made(url, init));
  };
  try {
    return await Promise.all([1, 2].map(() => post(env, a, '/v1/buy', { pack: 'p10' })));
  } finally {
    globalThis.fetch = made;
  }
}

const orders = (env, p) => q(env, 'SELECT oid, created, expires, next_check, closed_at FROM pay_orders WHERE pid = ? ORDER BY rowid', p.id);

test('the day cap holds inside the order insert (no QR, 429)', async (t) => {
  clock.set(T0);
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'CAP');
  for (let i = 1; i < ORDERS_PER_DAY; i++) assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).status, 200);
  const warn = t.mock.method(console, 'warn', () => {});
  const out = await twoAtOnce(env, a);
  out.sort((x, y) => x.status - y.status);
  assert.deepEqual(out.map((o) => [o.status, o.body.err ?? 'ok']), [[200, 'ok'], [429, 'slow']]);
  assert.equal(out[0].body.qr_svg, 'PHN2Zz48L3N2Zz4=');
  assert.ok(!('qr_svg' in out[1].body) && !('oid' in out[1].body), 'no QR and no order for the refused call');
  // both orders TranzUPI made are kept; the refused one closed at once, never checked
  const rows = orders(env, a);
  assert.equal(rows.length, ORDERS_PER_DAY + 1);
  const closed = rows.filter((o) => o.closed_at !== 0);
  assert.equal(closed.length, 1);
  assert.deepEqual(closed[0], { oid: closed[0].oid, created: T0, expires: T0, next_check: 0, closed_at: T0 });
  assert.notEqual(closed[0].oid, out[0].body.oid);
  assert.deepEqual(warn.mock.calls.map((c) => c.arguments.join(' ')), [`wa-api pay: ${closed[0].oid}: order closed at once: daily cap`]);
  const listed = (await get(env, a, '/v1/tx')).body.orders.map((o) => o.oid);
  assert.equal(listed.length, ORDERS_PER_DAY);
  assert.ok(!listed.includes(closed[0].oid), 'never in the player\'s orders');
  assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).body.err, 'slow', 'the day is full');
});

test('an order refused by the day cap is stored closed and a later SUCCESS webhook still credits it', async (t) => {
  clock.set(T0);
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'CAPW');
  for (let i = 1; i < ORDERS_PER_DAY; i++) assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).status, 200);
  t.mock.method(console, 'warn', () => {});
  assert.deepEqual((await twoAtOnce(env, a)).map((o) => o.status).sort(), [200, 429]);
  const { oid, vkey } = q1(env, 'SELECT oid, vkey FROM pay_orders WHERE pid = ? AND closed_at = created', a.id);
  clock.add(60 * 60 * 1000);
  gw.status = 'SUCCESS';
  assert.equal((await hook(env, { order_id: oid, amount: '10.00', verify_key: vkey })).status, 200);
  assert.equal(paidCoins(env, a), 10);
  assert.deepEqual(q(env, "SELECT d, ref FROM ledger WHERE pid = ? AND kind = 'buy'", a.id), [{ d: 10, ref: oid }]);
  assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state, 'paid');
  assert.equal((await hook(env, { order_id: oid, amount: '10.00', verify_key: vkey })).status, 200);
  assert.equal(paidCoins(env, a), 10, 'once');
  audit(env);
});

test('a no-QR order is stored closed as before (502)', async (t) => {
  clock.set(T0);
  fakeGateway();
  const made = globalThis.fetch;
  globalThis.fetch = (url, init) => (String(url) === 'https://tranzupi.com/pay/TOKEN1' ? Promise.resolve(new Response('<p>no QR here</p>')) : made(url, init));
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'NOQR');
  const warn = t.mock.method(console, 'warn', () => {});
  const r = await post(env, a, '/v1/buy', { pack: 'p10' });
  assert.deepEqual([r.status, r.body.err], [502, 'pay']);
  const rows = orders(env, a);
  assert.deepEqual(rows, [{ oid: rows[0].oid, created: T0, expires: T0, next_check: 0, closed_at: T0 }]);
  assert.equal(warn.mock.calls.length, 0, 'not the day cap');
  assert.deepEqual((await get(env, a, '/v1/tx')).body.orders, []);
});

// ---- the webhook's limits

const HOOK_URL = 'https://wa-api.example/ntoaa/api/payment-webhook';
const FORM = { 'content-type': 'application/x-www-form-urlencoded' };

// A form body of exactly n bytes with these fields (a padding field fills it up).
function formOf(fields, n) {
  const base = `${new URLSearchParams(fields)}&pad=`;
  return base + 'x'.repeat(n - base.length);
}

test('webhook: a body over 8192 bytes is 413 and no order is read', async () => {
  fakeGateway();
  const env = makeEnv({ TRANZUPI_KEY: 'k' });
  const [a] = await players(env, 1, 'BIG');
  const { oid } = (await post(env, a, '/v1/buy', { pack: 'p10' })).body;
  const fields = { order_id: oid, verify_key: gw.order.verify_key };
  gw.status = 'SUCCESS';
  const calls = env.DB.calls;
  const asked = gw.calls.length;
  // too big by its Content-Length, or by what it sends (no length given)
  for (const headers of [{ ...FORM, 'content-length': String(WEBHOOK_MAX + 1) }, FORM]) {
    const r = await worker.fetch(new Request(HOOK_URL, { method: 'POST', body: formOf(fields, WEBHOOK_MAX + 1), headers }), env);
    assert.equal(r.status, 413);
    assert.equal((await r.json()).err, 'big');
  }
  assert.equal(env.DB.calls, calls, 'no D1 call');
  assert.equal(gw.calls.length, asked, 'TranzUPI not asked');
  assert.equal(paidCoins(env, a), 0);
  // a body of exactly the limit is read as before
  const r = await worker.fetch(new Request(HOOK_URL, { method: 'POST', body: formOf(fields, WEBHOOK_MAX), headers: FORM }), env);
  assert.equal(r.status, 200);
  assert.equal(paidCoins(env, a), 10);
  audit(env);
});

// ---- the webhook token (TRANZUPI_HOOK_TOKEN, the same value on wa-pay)

const HOOK_TOKEN = 'Tk_' + 'a1B2-c3D4'.repeat(5); // 48 of A-Z a-z 0-9 _ -
const hookAt = (env, path, fields) =>
  worker.fetch(new Request(`https://wa-api.example${path}`, { method: 'POST', body: new URLSearchParams(fields).toString(), headers: FORM }), env);

test('with TRANZUPI_HOOK_TOKEN the plain webhook path is 404 and the token path is taken', async (t) => {
  fakeGateway();
  const err = t.mock.method(console, 'error', () => {});
  const env = makeEnv({ TRANZUPI_KEY: 'k', TRANZUPI_HOOK_TOKEN: HOOK_TOKEN });
  const [a] = await players(env, 1, 'TOK');
  const { oid } = (await post(env, a, '/v1/buy', { pack: 'p10' })).body;
  const fields = { order_id: oid, verify_key: gw.order.verify_key };
  gw.status = 'SUCCESS';
  const asked = gw.calls.length;
  const off = HOOK_TOKEN.slice(0, -1) + (HOOK_TOKEN.at(-1) === 'a' ? 'b' : 'a');
  for (const p of ['/ntoaa/api/payment-webhook', '/api/payment-webhook', `/ntoaa/api/payment-webhook/${off}`, `/api/payment-webhook/${HOOK_TOKEN}x`, `/${HOOK_TOKEN}`]) {
    const r = await hookAt(env, p, fields);
    assert.deepEqual([r.status, (await r.json()).err], [404, 'route'], p);
  }
  assert.equal(gw.calls.length, asked, 'TranzUPI not asked');
  assert.equal(paidCoins(env, a), 0);
  assert.equal((await hookAt(env, `/api/payment-webhook/${HOOK_TOKEN}`, fields)).status, 200);
  assert.equal(paidCoins(env, a), 10);
  assert.equal((await hookAt(env, `/ntoaa/api/payment-webhook/${HOOK_TOKEN}`, fields)).status, 200, 'either path');
  assert.equal(paidCoins(env, a), 10, 'once');
  assert.equal(err.mock.calls.length, 0);
  audit(env);
});

test('without it the plain paths are taken as today', async () => {
  for (const token of [undefined, '']) {
    fakeGateway();
    const env = makeEnv({ TRANZUPI_KEY: 'k', ...(token === undefined ? {} : { TRANZUPI_HOOK_TOKEN: token }) });
    const [a] = await players(env, 1, `NOTOK${token ?? ''}`);
    const { oid } = (await post(env, a, '/v1/buy', { pack: 'p10' })).body;
    const fields = { order_id: oid, verify_key: gw.order.verify_key };
    const r = await hookAt(env, `/ntoaa/api/payment-webhook/${HOOK_TOKEN}`, fields);
    assert.deepEqual([r.status, (await r.json()).err], [404, 'route'], 'a token path is no address without the token');
    assert.equal((await hookAt(env, '/api/payment-webhook', fields)).status, 503, 'taken: not confirmed yet');
    gw.status = 'SUCCESS';
    assert.equal((await hookAt(env, '/ntoaa/api/payment-webhook', fields)).status, 200);
    assert.equal(paidCoins(env, a), 10);
  }
});

test('a webhook token of the wrong form closes every webhook path (one log line, never the value)', async (t) => {
  fakeGateway();
  const err = t.mock.method(console, 'error', () => {});
  const bad = 'short-token';
  const env = makeEnv({ TRANZUPI_KEY: 'k', TRANZUPI_HOOK_TOKEN: bad });
  const [a] = await players(env, 1, 'BADTOK');
  const { oid } = (await post(env, a, '/v1/buy', { pack: 'p10' })).body;
  const fields = { order_id: oid, verify_key: gw.order.verify_key };
  gw.status = 'SUCCESS';
  for (const p of ['/ntoaa/api/payment-webhook', '/api/payment-webhook', `/api/payment-webhook/${bad}`]) {
    const r = await hookAt(env, p, fields);
    assert.deepEqual([r.status, (await r.json()).err], [404, 'route'], p);
  }
  assert.equal(paidCoins(env, a), 0);
  assert.equal((await get(env, a, `/v1/buy/${oid}`)).body.state, 'paid', 'the rest of the API works (the order is credited by its own check)');
  const lines = err.mock.calls.map((c) => c.arguments.join(' '));
  assert.equal(lines.length, 1);
  assert.match(lines[0], /webhook token has the wrong form/);
  assert.ok(!lines[0].includes(bad));
});

test('pay/done: CSP, nosniff and referrer headers, no frame headers', async () => {
  const env = makeEnv();
  const r = await worker.fetch(new Request('https://wa-api.example/v1/pay/done'), env);
  assert.equal(r.status, 200);
  const h = Object.fromEntries(r.headers);
  assert.equal(h['content-type'], 'text/html; charset=utf-8');
  assert.equal(h['cache-control'], 'no-store');
  assert.equal(h['content-security-policy'], "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'");
  assert.equal(h['x-content-type-options'], 'nosniff');
  assert.equal(h['referrer-policy'], 'no-referrer');
  assert.equal(h['strict-transport-security'], 'max-age=63072000; includeSubDomains');
  assert.ok(!('x-frame-options' in h) && !h['content-security-policy'].includes('frame-ancestors'), 'no frame headers');
  const html = await r.text();
  assert.match(html, /<h2>Payment sent<\/h2>/);
  assert.ok(!/<script|<link|<img|<form|\ssrc=|\shref=/i.test(html), 'nothing on the page that the policy would block');
});
