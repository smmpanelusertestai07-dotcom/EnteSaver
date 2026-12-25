// DEPOSITS (design/MONEY_AUTO.txt D1-D17, E1-E3; SERVER.txt BUY COINS, THE ORDER CHECKS): every
// coin order ends by itself, at its first answered check after its last time, in a final state the
// player can read with its reason; a payment is credited exactly once whatever asks about it (the
// webhook, the PAY page's read, the cron) in whatever order; a gateway that is slow, down or odd
// delays a credit but never loses one. Every test ends with the money audit (helpers.mjs audit:
// the ledger, the balances, BOUGHT).
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import * as C from '../src/config.js';
import worker from '../src/index.js';
import { DUE_SQL } from '../src/pay.js';
import { DUE_ROOMS_SQL } from '../src/settle.js';
import { MIN, Player, QR_PAGE, SEC, T0, audit, challenge, clock, get, hello, makeEnv, makeKeys, players, post, q, q1, sweep, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const LATE = 'QR expired. The payment service has not confirmed it yet: if you paid, your coins are added by themselves as soon as it does.';

// A stand-in for TranzUPI in place of fetch until restore(). g.mode says how it takes a call:
// 'up' (answers), 'silent' (takes the call and never answers: the caller gives up), 'down' (the
// call fails at once), 'odd' (answers JSON that says nothing about the order), 'html' (answers a
// page that is no JSON, as a proxy in front of a broken service does), or a function (kind, oid)
// -> one of those. check-order-status says g.status[oid] ('PENDING' by default; a
// function: asked at each check) for g.paid[oid] (by default the order's price; null: no amount).
// g.onCall(kind, oid) runs at each call; g.calls: [{kind: create | page | check, oid}].
function tranz() {
  const g = { mode: 'up', status: {}, paid: {}, price: {}, vkey: {}, calls: [], page: QR_PAGE, onCall: null, waiters: [], real: globalThis.fetch };
  globalThis.fetch = async (url, init = {}) => {
    const u = String(url);
    const f = new URLSearchParams(init.body === undefined ? '' : String(init.body));
    const kind = u.endsWith('/api/create-order') ? 'create' : u.endsWith('/api/check-order-status') ? 'check' : 'page';
    const oid = f.get('order_id') || '';
    g.calls.push({ kind, oid });
    for (const w of g.waiters.splice(0)) w();
    if (g.onCall) g.onCall(kind, oid);
    const mode = typeof g.mode === 'function' ? g.mode(kind, oid) : g.mode;
    if (mode === 'silent') return new Promise((_, fail) => init.signal?.addEventListener('abort', () => fail(init.signal.reason)));
    if (mode === 'down') throw new TypeError('fetch failed');
    if (mode === 'odd') return Response.json({ status: false, message: 'Something went wrong' });
    if (mode === 'html') return new Response('<html><body>503 Service Unavailable</body></html>', { status: 503, headers: { 'content-type': 'text/html' } });
    if (kind === 'create') {
      g.price[oid] = f.get('amount');
      g.vkey[oid] = f.get('verify_key');
      return Response.json({ status: true, result: { orderId: oid, payment_url: 'https://tranzupi.com/pay/TOKEN9' } });
    }
    if (kind === 'page') return new Response(g.page);
    const st = typeof g.status[oid] === 'function' ? g.status[oid]() : (g.status[oid] ?? 'PENDING');
    const amount = Object.hasOwn(g.paid, oid) ? g.paid[oid] : g.price[oid];
    const result = { orderId: oid, status: st, utr: `UTR${oid.slice(-6)}` };
    if (amount !== null && amount !== undefined) result.amount = amount;
    return Response.json({ status: 'COMPLETED', result });
  };
  g.checks = (oid) => g.calls.filter((c) => c.kind === 'check' && (oid === undefined || c.oid === oid)).length;
  // resolves once TranzUPI has had n calls in all
  g.called = (n) =>
    new Promise((ok) => {
      const look = () => (g.calls.length >= n ? ok() : g.waiters.push(look));
      look();
    });
  g.restore = () => {
    globalThis.fetch = g.real;
  };
  return g;
}

const order = (env, oid) => q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid);
const buyRows = (env, oid) => q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' AND ref = ?", oid);
const boughtOf = (env, p) => q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id).bought_paise;
// lets every pending query and call of the server go as far as it can
const flush = async (n = 40) => {
  for (let i = 0; i < n; i++) await new Promise((r) => setImmediate(r));
};

async function buy(env, p, pack = 'p10') {
  const r = await post(env, p, '/v1/buy', { pack });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body.oid;
}

// GET /v1/buy/<oid> as the game reads it: [state, reason]
async function read(env, p, oid) {
  const r = await get(env, p, `/v1/buy/${oid}`);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return [r.body.state, r.body.reason];
}

// TranzUPI's webhook for an order (form fields, as wa-pay passes it on): [status, text]
async function hook(env, g, oid, o = {}) {
  const fields = { order_id: oid, verify_key: o.vkey ?? g.vkey[oid], status: 'SUCCESS', amount: g.price[oid] ?? '' };
  const res = await worker.fetch(
    new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams(fields).toString(),
    }),
    env,
  );
  return [res.status, await res.text()];
}

// A new phone with its own IP; p.recovery: its account's recovery code (RESTORE COINS).
let ips = 0;
async function phone(env, name) {
  const p = new Player(name, { ip: `203.0.113.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

// The admin panel's DELETE as it leaves the database (admin/src/users.js): the audit row, what is
// left written off, the account row gone.
function deleteAccount(env, p, at = Date.now()) {
  const a = q1(env, 'SELECT coins, win_coins, paid_coins FROM accounts WHERE id = ?', p.id);
  q(env, "INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (?, 'owner', 'delete', ?, '{}', 'asked to', ?, '')", at, p.id, `op-delete-${p.id}-${at}`);
  if (a.coins > 0 || a.paid_coins > 0) {
    q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal, note) VALUES (?, ?, ?, ?, 'writeoff', 'L1', ?, 0, 'asked to')", p.id, -a.coins, -a.paid_coins, -a.win_coins, at);
  }
  q(env, 'DELETE FROM restores WHERE pid = ?', p.id);
  q(env, 'DELETE FROM accounts WHERE id = ?', p.id);
}

// The cron every `step` from `from` to `to` (both after T0, in ms); returns nothing.
async function cronEvery(env, from, to, step = 5 * MIN, each = null) {
  for (let t = from; t <= to; t += step) {
    clock.set(T0 + t);
    if (each) each(t);
    await sweep(env);
  }
}

describe('the order checks (the cron)', () => {
  test('an order nobody pays: asked on its schedule (whatever other word TranzUPI says), closed by its last answered check, its reason at each step; a payment TranzUPI confirms after that still counts', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'SA');
      const oid = await buy(env, a);
      assert.deepEqual(await read(env, a, oid), ['pending', 'Waiting for your payment.']);
      clock.set(T0 + 3 * MIN + SEC); // the QR ran out
      assert.deepEqual(await read(env, a, oid), ['expired', 'QR expired. If you paid, your coins are added by themselves within a day.']);
      // TranzUPI's other words (D16) are no payment and no failure: the schedule goes on
      g.status[oid] = () => (Date.now() - T0 < 12 * HOUR ? 'EXPIRED' : 'cancelled');
      // the cron every 5 minutes for 25 hours: it asks at its schedule's times (1 and 3 minutes
      // after the order both fall in the first run), never between them, and closes the order with
      // the check of 24 hours
      const asked = [];
      g.onCall = (kind) => kind === 'check' && asked.push((Date.now() - T0) / MIN);
      await cronEvery(env, 5 * MIN, 25 * HOUR);
      assert.deepEqual(asked, [5, 10, 30, 60, 180, 360, 720, 1440]);
      const o = order(env, oid);
      assert.deepEqual([o.state, o.closed_at, o.paid_at], ['pending', T0 + 24 * HOUR, 0]);
      assert.deepEqual(await read(env, a, oid), ['expired', 'No payment came for this QR.'], 'the same word for the game, the reason says it is over');
      assert.equal(asked.length, 8, 'a closed order is not asked any more, not even by its read');
      const listed = (await get(env, a, '/v1/tx')).body.orders.find((x) => x.oid === oid);
      assert.deepEqual([listed.state, listed.reason], ['expired', 'No payment came for this QR.']);
      // TranzUPI rechecks late payments: its webhook says paid after the order was closed
      clock.add(HOUR);
      g.status[oid] = 'SUCCESS';
      assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }]);
      assert.deepEqual(await read(env, a, oid), ['paid', 'Payment received: 10 coins added.']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('a closed order still hears its webhook: no word yet answers 503 (TranzUPI sends it again), FAILURE watches it again for 72 hours, SUCCESS credits it', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'SJ');
      const oid = await buy(env, a);
      await cronEvery(env, 5 * MIN, 25 * HOUR, 5 * MIN);
      assert.equal(order(env, oid).closed_at, T0 + 24 * HOUR);
      // two days later someone tries to pay the old QR: TranzUPI's webhook comes before its status moves
      clock.set(T0 + 72 * HOUR);
      assert.deepEqual(await hook(env, g, oid), [503, 'not confirmed yet']);
      assert.equal(order(env, oid).closed_at, T0 + 24 * HOUR, 'still closed');
      // the bank fails the debit: TranzUPI sends the webhook again
      g.status[oid] = 'FAILURE';
      assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
      const o = order(env, oid);
      assert.deepEqual([o.state, o.closed_at, o.failed_at, o.next_check], ['failed', 0, T0 + 72 * HOUR, T0 + 72 * HOUR + 10 * MIN]);
      assert.deepEqual(await read(env, a, oid), [
        'failed',
        'Payment failed. If money left your bank, your bank returns it. If the payment goes through after all, your coins are added by themselves.',
      ]);
      // the debit completes 5 hours later, with no webhook: the cron's check of 6 hours credits it
      const asked = [];
      g.onCall = (kind) => kind === 'check' && asked.push((Date.now() - T0) / MIN - 72 * 60);
      await cronEvery(env, 72 * HOUR + 5 * MIN, 80 * HOUR, 5 * MIN, (t) => {
        if (t === 77 * HOUR) g.status[oid] = 'SUCCESS';
      });
      assert.deepEqual(asked, [10, 60, 360]);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }]);
      assert.deepEqual(await read(env, a, oid), ['paid', 'Payment received: 10 coins added.']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('FAILURE: the order is watched 10 min, 1, 6, 24 and 72 h after it, then closed; a SUCCESS at any of those checks credits it', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'SB');
      const stays = await buy(env, a, 'p50');
      const turns = await buy(env, a, 'p100');
      g.status[stays] = 'FAILURE';
      g.status[turns] = 'FAILURE';
      clock.set(T0 + MIN);
      const watched = 'Payment failed. If money left your bank, your bank returns it. If the payment goes through after all, your coins are added by themselves.';
      assert.deepEqual(await read(env, a, stays), ['failed', watched], 'PAYMENT FAILED on the PAY page, and what happens next');
      assert.deepEqual(await read(env, a, turns), ['failed', watched]);
      assert.deepEqual([order(env, stays).failed_at, order(env, turns).failed_at], [T0 + MIN, T0 + MIN]);
      // the cron every 5 minutes for 4 days; the bank completes `turns` 5 hours after the failure
      const asked = { [stays]: [], [turns]: [] };
      g.onCall = (kind, oid) => kind === 'check' && asked[oid].push((Date.now() - T0) / MIN);
      await cronEvery(env, 5 * MIN, 4 * 24 * HOUR + HOUR, 5 * MIN, (t) => {
        if (t === 5 * HOUR) g.status[turns] = 'SUCCESS';
      });
      // checks due at T0 + 1 min + 10, 60, 360, 1440 and 4320 minutes: each in the run after it
      assert.deepEqual(asked[stays], [15, 65, 365, 1445, 4325]);
      assert.deepEqual(asked[turns], [15, 65, 365], 'credited at the first check after the bank completed it');
      assert.deepEqual(buyRows(env, turns), [{ pid: a.id, d: 100 }]);
      assert.deepEqual(buyRows(env, stays), []);
      assert.equal(order(env, stays).closed_at, T0 + 4325 * MIN);
      assert.deepEqual(await read(env, a, stays), ['failed', 'Payment failed. If money left your bank, your bank returns it.']);
      assert.deepEqual(await read(env, a, turns), ['paid', 'Payment received: 100 coins added.']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('TranzUPI down: no check counts; the order is asked again after 5, 10, 20, 30, 30 minutes; after two days it is still open, and the first answered check after the outage closes it', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'SC');
      const oid = await buy(env, a);
      g.mode = 'down';
      const waits = [];
      for (let i = 0; i < 5; i++) {
        const o = order(env, oid);
        clock.set(Math.max(o.next_check, Date.now()));
        await sweep(env);
        const after = order(env, oid);
        waits.push((after.next_check - Date.now()) / MIN);
        assert.equal(after.misses, i + 1);
      }
      assert.deepEqual(waits, [5, 10, 20, 30, 30], 'the wait doubles up to MISS_WAIT_MAX');
      await cronEvery(env, 3 * HOUR, 48 * HOUR);
      const o = order(env, oid);
      assert.deepEqual([o.state, o.closed_at], ['pending', 0], 'an outage never closes an order');
      assert.deepEqual(await read(env, a, oid), ['expired', LATE], 'past its day: no promise of a time');
      // TranzUPI answers again: the next check is the order's last (its schedule's times are past)
      g.mode = 'up';
      clock.set(order(env, oid).next_check);
      await sweep(env);
      assert.deepEqual([order(env, oid).closed_at, order(env, oid).misses], [Date.now(), 0]);
      assert.deepEqual(await read(env, a, oid), ['expired', 'No payment came for this QR.']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('TranzUPI up but saying nothing usable about an order (one it does not know any more): no check counts, asked again after 5, 10, 20 ... minutes up to 6 hours; credited once TranzUPI says it was paid', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    t.mock.method(console, 'warn', () => {});
    try {
      const [a] = await players(env, 1, 'SK');
      const oid = await buy(env, a);
      g.mode = 'odd';
      const waits = [];
      for (let i = 0; i < 11; i++) {
        clock.set(Math.max(order(env, oid).next_check, Date.now()));
        await sweep(env);
        waits.push((order(env, oid).next_check - Date.now()) / MIN);
      }
      assert.deepEqual(waits, [5, 10, 20, 40, 80, 160, 320, 360, 360, 360, 360], 'the wait doubles up to ODD_WAIT_MAX');
      assert.equal(C.ODD_WAIT_MAX, 6 * HOUR);
      const o = order(env, oid);
      assert.deepEqual([o.state, o.closed_at, o.misses, Date.now() - T0 > 24 * HOUR], ['pending', 0, 11, true]);
      assert.deepEqual(await read(env, a, oid), ['expired', LATE]);
      // TranzUPI says it was paid after all
      g.mode = 'up';
      g.status[oid] = 'SUCCESS';
      clock.set(order(env, oid).next_check);
      await sweep(env);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }]);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('no usable answer ORDER_GIVE_UP after its last check (TranzUPI down, saying nothing usable, or answering no JSON): the next check closes the order with words that say so; asked no more; its webhook still credits a payment confirmed later', async (t) => {
    t.mock.method(console, 'warn', () => {});
    const NEVER = 'The payment service never confirmed a payment for this QR, so no coins were added. If it confirms one later, your coins are added by themselves.';
    for (const mode of ['down', 'odd', 'html']) {
      clock.set(T0);
      const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
      const g = tranz();
      try {
        const [a] = await players(env, 1, `SG${mode}`);
        const oid = await buy(env, a);
        const end = order(env, oid).created + C.ORDER_CHECKS.at(-1) + C.ORDER_GIVE_UP;
        assert.equal(C.ORDER_GIVE_UP, 7 * 24 * HOUR);
        g.mode = mode;
        let n = 0;
        let seen = false;
        while (order(env, oid).closed_at === 0 && n < 1000) {
          clock.set(Math.max(order(env, oid).next_check, Date.now()));
          await sweep(env);
          n++;
          const o = order(env, oid);
          if (o.closed_at === 0) {
            assert.ok(o.next_check <= end, `${mode}: never asked later than the end`);
            if (!seen && Date.now() > T0 + 2 * C.DAY) {
              assert.deepEqual(await read(env, a, oid), ['expired', LATE], `${mode}: open, past its day`);
              seen = true;
            }
          }
        }
        assert.ok(seen);
        const o = order(env, oid);
        assert.deepEqual([o.state, o.closed_at, o.next_check, o.misses, o.paid_at], ['pending', end, 0, n, 0], `${mode}: closed at the end, by its ${n}th check`);
        assert.ok(n > 30, `${mode}: asked all the while (${n} checks)`);
        assert.deepEqual(await read(env, a, oid), ['expired', NEVER], mode);
        // closed: the cron asks no more
        const asked = g.checks(oid);
        clock.add(C.DAY);
        await sweep(env);
        assert.equal(g.checks(oid), asked, `${mode}: not asked again`);
        // TranzUPI confirms the payment after all: its webhook credits it, once
        g.mode = 'up';
        g.status[oid] = 'SUCCESS';
        assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
        assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }], mode);
        assert.deepEqual(await read(env, a, oid), ['paid', 'Payment received: 10 coins added.'], mode);
        assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
        assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }], `${mode}: once`);
        audit(env);
      } finally {
        g.restore();
      }
    }
  });

  test('a failed order without a usable answer ORDER_GIVE_UP after its watch (72 hours after the FAILURE): closed, as failed', async (t) => {
    t.mock.method(console, 'warn', () => {});
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'SF');
      const oid = await buy(env, a);
      g.status[oid] = 'FAILURE';
      clock.set(T0 + 2 * MIN);
      assert.equal((await read(env, a, oid))[0], 'failed');
      const end = order(env, oid).failed_at + C.FAILED_CHECKS.at(-1) + C.ORDER_GIVE_UP;
      g.mode = 'odd';
      let n = 0;
      while (order(env, oid).closed_at === 0 && n < 200) {
        clock.set(Math.max(order(env, oid).next_check, Date.now()));
        await sweep(env);
        n++;
      }
      assert.deepEqual([order(env, oid).state, order(env, oid).closed_at], ['failed', end]);
      assert.deepEqual(await read(env, a, oid), ['failed', 'Payment failed. If money left your bank, your bank returns it.']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('orders an older wa-api left (next_check 0, migration 0012) come after the others due: a backlog never holds back a new order\'s check', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a, b] = await players(env, 2, 'SB');
      // orders as the wa-api before 0012 left them, more than two runs ask about: open, never asked by it, next_check 0
      const old = [];
      for (let i = 0; i < 2 * C.ORDER_SWEEP_N + 2; i++) {
        const oid = `WA${String(i + 1).padStart(24, '0')}`;
        q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
          VALUES (?, ?, 'p10', 10, '10.00', 'vk', 'https://tranzupi.com/pay/old', 'pending', ?, ?)`, oid, a.id, T0 - 3 * C.DAY + i * MIN, T0 - 3 * C.DAY + i * MIN + 180000);
        old.push(oid);
      }
      // a new order, paid; its webhook never comes
      const oid = await buy(env, b);
      g.status[oid] = 'SUCCESS';
      clock.set(T0 + C.ORDER_CHECKS[0]);
      g.calls.length = 0;
      await sweep(env);
      const asked = g.calls.filter((x) => x.kind === 'check').map((x) => x.oid);
      assert.deepEqual(asked, [oid, ...old.slice(0, C.ORDER_SWEEP_N - 1)], 'the new order first, then the oldest of the backlog');
      assert.deepEqual(buyRows(env, oid), [{ pid: b.id, d: 10 }], 'credited at its first check');
      // the backlog drains, the oldest first, ORDER_SWEEP_N a run
      clock.add(5 * MIN);
      g.calls.length = 0;
      await sweep(env);
      assert.deepEqual(g.calls.filter((x) => x.kind === 'check').map((x) => x.oid), old.slice(C.ORDER_SWEEP_N - 1, 2 * C.ORDER_SWEEP_N - 1));
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('a run stops after two calls without a reply (TranzUPI down); a reply that is no usable word does not stop it: every due order is asked, each again later, and it is logged', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    const warn = t.mock.method(console, 'warn', () => {});
    try {
      const [a] = await players(env, 1, 'SD');
      const oids = [];
      for (let i = 0; i < 4; i++) {
        oids.push(await buy(env, a));
        clock.add(SEC);
      }
      g.mode = 'down';
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      assert.deepEqual(g.calls.filter((c) => c.kind === 'check').map((c) => oids.indexOf(c.oid)), [0, 1], 'two calls, then the run stops');
      assert.deepEqual(oids.map((oid) => order(env, oid).misses), [1, 1, 0, 0]);
      // TranzUPI answers, but not about the orders (an error, a wrong key...): the run asks them all
      g.mode = 'odd';
      g.calls.length = 0;
      clock.set(T0 + 15 * MIN);
      await sweep(env);
      assert.deepEqual(g.calls.map((c) => oids.indexOf(c.oid)), [2, 3, 0, 1]);
      assert.deepEqual(oids.map((oid) => order(env, oid).misses), [2, 2, 1, 1]);
      assert.equal(warn.mock.callCount(), 4);
      assert.match(String(warn.mock.calls[0].arguments[0]), /TranzUPI's reply has no usable word \(status false, message "Something went wrong"\); asked again later$/);
      assert.ok(oids.every((oid) => order(env, oid).closed_at === 0), 'never closed by such a reply');
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('SUCCESS without a usable amount (none, or more than INR_MAX) is never credited by a guess; it is logged and asked again until TranzUPI says what was paid', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    const warn = t.mock.method(console, 'warn', () => {});
    try {
      const [a] = await players(env, 1, 'SE');
      const oid = await buy(env, a, 'p50');
      g.status[oid] = 'SUCCESS';
      g.paid[oid] = null;
      assert.deepEqual(await read(env, a, oid), ['pending', 'Waiting for your payment.']);
      g.paid[oid] = '100001.00';
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      assert.deepEqual([order(env, oid).state, order(env, oid).misses, buyRows(env, oid)], ['pending', 1, []]);
      assert.equal(warn.mock.callCount(), 2);
      assert.match(String(warn.mock.calls[1].arguments[0]), /SUCCESS without a usable amount/);
      g.paid[oid] = '50.00';
      clock.set(order(env, oid).next_check);
      await sweep(env);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 50 }]);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('at most ORDER_SWEEP_N orders a run, the one due first first: none is passed over, whatever newer orders come', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const ps = await players(env, 15, 'SF');
      const oids = [];
      for (let i = 0; i < 96; i++) {
        oids.push(await buy(env, ps[i % 15])); // made 2 s apart: due 1 minute later
        clock.add(2 * SEC);
      }
      const runs = [];
      const run = async (at) => {
        clock.set(at);
        const n = g.calls.length;
        await sweep(env);
        runs.push(g.calls.slice(n).map((c) => oids.indexOf(c.oid)));
      };
      await run(T0 + 5 * MIN);
      // 24 more are made at minute 6 (due at minute 7): they wait behind the ones due before them
      clock.set(T0 + 6 * MIN);
      for (let i = 0; i < 24; i++) oids.push(await buy(env, ps[i % 15]));
      const of = (from, to) => Array.from({ length: to - from + 1 }, (_, i) => from + i);
      for (const m of [10, 15, 20, 25, 30]) await run(T0 + m * MIN);
      assert.deepEqual(runs, [
        of(0, 39), // due at 1:00 to 2:18
        of(40, 79), // due at 2:20 to 3:38 (and 0 to 39 again at 10:00 to 11:18)
        of(80, 119), // due at 3:40 to 4:10, then the new ones at 7:00
        of(0, 39), // due at 10:00 to 11:18 (their check of 10 minutes)
        of(40, 79), // 11:20 to 12:38
        [...of(96, 119), 0], // 16:00, then 0 at 30:00 (1 to 39 are due at 30:02 to 31:18, after this run)
      ]);
      assert.equal(C.ORDER_SWEEP_N, 40);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('a run asks for at most ORDER_SWEEP_MS: a slow TranzUPI leaves the rest to the next run', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'SG');
      for (let i = 0; i < 5; i++) await buy(env, a);
      g.onCall = (kind) => kind === 'check' && clock.add(9 * SEC); // each answer takes 9 s
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      assert.equal(g.checks(), 3, '9 s, 18 s, 27 s: no fourth call after 20 s');
      clock.set(T0 + 10 * MIN);
      await sweep(env);
      assert.equal(g.checks(), 6);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('an error with one order (D1) is logged, that order is asked again after MISS_WAIT_MAX, and the others are checked meanwhile', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    const error = t.mock.method(console, 'error', () => {});
    try {
      const [a, b] = await players(env, 2, 'SH');
      const bad = await buy(env, a);
      clock.add(SEC);
      const good = await buy(env, b);
      g.status[bad] = 'SUCCESS';
      g.status[good] = 'SUCCESS';
      const batch = env.DB.batch.bind(env.DB);
      let broken = true;
      env.DB.batch = async (list) => {
        if (broken && list.some((st) => st.params.includes(bad))) throw new Error('D1_ERROR: storage busy');
        return batch(list);
      };
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      assert.deepEqual([buyRows(env, good), buyRows(env, bad)], [[{ pid: b.id, d: 10 }], []], 'the other order is credited');
      assert.deepEqual([order(env, bad).state, order(env, bad).misses, order(env, bad).next_check], ['pending', 1, T0 + 5 * MIN + C.MISS_WAIT_MAX]);
      assert.match(String(error.mock.calls.map((c) => c.arguments.join(' ')).join('\n')), new RegExp(`order ${bad} failed: D1_ERROR: storage busy`));
      broken = false;
      clock.set(T0 + 5 * MIN + C.MISS_WAIT_MAX);
      await sweep(env);
      assert.deepEqual(buyRows(env, bad), [{ pid: a.id, d: 10 }]);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('the cron: the rooms part and the orders part each run whatever the other does (a failure is logged)', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    const error = t.mock.method(console, 'error', () => {});
    try {
      const [a, b, c] = await players(env, 3, 'SI');
      const oid = await buy(env, a);
      g.status[oid] = 'SUCCESS';
      const tid = await challenge(env, b, [c], { fee: 10 });
      const prepare = env.DB.prepare.bind(env.DB);
      // the rooms part fails: the paid order is credited all the same
      env.DB.prepare = (sql) => {
        if (sql === DUE_ROOMS_SQL) throw new Error('D1_ERROR: rooms broken');
        return prepare(sql);
      };
      clock.set(T0 + C.OPEN_MAX + MIN);
      await sweep(env);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }]);
      assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'open');
      // the orders part fails: the room is refunded all the same
      env.DB.prepare = (sql) => {
        if (sql === DUE_SQL) throw new Error('D1_ERROR: orders broken');
        return prepare(sql);
      };
      clock.add(5 * MIN);
      await sweep(env);
      assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'refunded');
      const logged = error.mock.calls.map((x) => x.arguments.join(' '));
      assert.ok(logged.some((l) => l.includes('the rooms part failed: D1_ERROR: rooms broken')), logged.join('\n'));
      assert.ok(logged.some((l) => l.includes('the orders part failed: D1_ERROR: orders broken')), logged.join('\n'));
      env.DB.prepare = prepare;
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('a gateway that never answers (MONEY_AUTO D9, E2): every call gives up in time', () => {
  test('POST /v1/buy: 502 "pay" at BUY_WAIT when create-order does not answer, and no order is kept', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'TA');
      t.mock.timers.enable({ apis: ['setTimeout'] });
      g.mode = 'silent';
      let done = false;
      const call = post(env, a, '/v1/buy', { pack: 'p10' }).then((r) => ((done = true), r));
      await g.called(1);
      t.mock.timers.tick(C.BUY_WAIT - 1);
      await flush();
      assert.equal(done, false, 'still waiting just before BUY_WAIT');
      t.mock.timers.tick(1);
      const r = await call;
      assert.deepEqual([r.status, r.body.err], [502, 'pay']);
      assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM pay_orders').n, 0, 'TranzUPI never said it made one: nothing kept');
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('POST /v1/buy: the payment page gets what is left of BUY_WAIT; without its QR, 502 "pay" and the order is closed at once', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'TB');
      t.mock.timers.enable({ apis: ['setTimeout'] });
      g.mode = (kind) => (kind === 'page' ? 'silent' : 'up');
      g.onCall = (kind) => kind === 'create' && clock.add(4 * SEC); // create-order takes 4 s
      let done = false;
      const call = post(env, a, '/v1/buy', { pack: 'p10' }).then((r) => ((done = true), r));
      await g.called(2);
      t.mock.timers.tick(C.BUY_WAIT - 4 * SEC - 1);
      await flush();
      assert.equal(done, false);
      t.mock.timers.tick(1);
      const r = await call;
      assert.deepEqual([r.status, r.body.err], [502, 'pay']);
      const [o] = q(env, 'SELECT * FROM pay_orders');
      assert.deepEqual([o.state, o.closed_at, o.expires, o.next_check], ['pending', T0, T0, 0], 'kept for the books, closed at once');
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('POST /v1/buy without a QR to read: the game 1.12 (its OPEN PAYMENT PAGE) still gets its order and the payment page, open and checked; 1.13 and later 502 "pay"', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      g.page = '<html><body>Pay with any UPI app</body></html>'; // (a payment page without the QR)
      const old = new Player('Old', { ip: '198.51.100.91' });
      assert.equal((await hello(env, old, { ver: '1.12.0' })).status, 200);
      const r = await post(env, old, '/v1/buy', { pack: 'p10' });
      assert.deepEqual([r.status, r.body.qr_svg, r.body.pay_url, r.body.ttl], [200, '', 'https://tranzupi.com/pay/TOKEN9', C.ORDER_TTL_S], JSON.stringify(r.body));
      const o = order(env, r.body.oid);
      assert.deepEqual([o.state, o.closed_at, o.expires, o.next_check], ['pending', 0, T0 + C.ORDER_TTL_S * 1000, T0 + C.ORDER_CHECKS[0]]);
      assert.deepEqual(await read(env, old, r.body.oid), ['pending', 'Waiting for your payment.']);
      // paid on that page: credited like any order
      g.status[r.body.oid] = 'SUCCESS';
      clock.set(T0 + C.ORDER_CHECKS[0]);
      await sweep(env);
      assert.deepEqual(buyRows(env, r.body.oid), [{ pid: old.id, d: 10 }]);
      // the games without that button: 502, the order closed at once
      for (const [i, ver] of ['1.13.0', '1.14.0', '1.11.1', ''].entries()) {
        const p = new Player(`New${i}`, { ip: `198.51.100.${92 + i}` });
        assert.equal((await hello(env, p, { ver })).status, 200);
        const x = await post(env, p, '/v1/buy', { pack: 'p10' });
        assert.deepEqual([x.status, x.body.err], [502, 'pay'], ver);
        assert.deepEqual(q(env, 'SELECT closed_at = created AS shut FROM pay_orders WHERE pid = ?', p.id), [{ shut: 1 }], ver);
      }
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('GET /v1/buy/<oid> answers the stored state at POLL_WAIT; the webhook answers 503 (send again) at PAY_WAIT', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'TC');
      const oid = await buy(env, a);
      t.mock.timers.enable({ apis: ['setTimeout'] });
      g.mode = 'silent';
      let done = false;
      const n = g.calls.length;
      const poll = get(env, a, `/v1/buy/${oid}`).then((r) => ((done = true), r));
      await g.called(n + 1);
      t.mock.timers.tick(C.POLL_WAIT - 1);
      await flush();
      assert.equal(done, false);
      t.mock.timers.tick(1);
      const r = await poll;
      assert.deepEqual([r.status, r.body.state, r.body.reason], [200, 'pending', 'Waiting for your payment.']);
      done = false;
      const webhook = hook(env, g, oid).then((x) => ((done = true), x));
      await g.called(n + 2);
      t.mock.timers.tick(C.PAY_WAIT - 1);
      await flush();
      assert.equal(done, false);
      t.mock.timers.tick(1);
      assert.deepEqual(await webhook, [503, 'not confirmed yet']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('the cron: each call gives up at PAY_WAIT, and a run stops after two of them', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'TD');
      const oids = [];
      for (let i = 0; i < 3; i++) {
        oids.push(await buy(env, a));
        clock.add(SEC);
      }
      t.mock.timers.enable({ apis: ['setTimeout'] });
      g.mode = 'silent';
      clock.set(T0 + 5 * MIN);
      let done = false;
      const n = g.calls.length;
      const run = sweep(env).then(() => (done = true));
      await g.called(n + 1);
      t.mock.timers.tick(C.PAY_WAIT);
      await g.called(n + 2);
      t.mock.timers.tick(C.PAY_WAIT - 1);
      await flush();
      assert.equal(done, false);
      t.mock.timers.tick(1);
      await run;
      assert.deepEqual(g.calls.slice(n).map((c) => oids.indexOf(c.oid)), [0, 1], 'the third order waits for the next run');
      assert.deepEqual(oids.map((oid) => order(env, oid).misses), [1, 1, 0]);
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('the QR (MONEY_AUTO D9)', () => {
  test('a payment page without a QR: 502 "pay", the order closed at once, never asked, never listed, not one of the day\'s 10', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'QA');
      g.page = '<html><body>Please try again later</body></html>';
      for (let i = 0; i < 3; i++) {
        const r = await post(env, a, '/v1/buy', { pack: 'p10' });
        assert.deepEqual([r.status, r.body.err], [502, 'pay']);
      }
      const noQr = q(env, 'SELECT oid FROM pay_orders').map((x) => x.oid);
      assert.equal(noQr.length, 3);
      assert.deepEqual(await read(env, a, noQr[0]), ['expired', 'No QR could be shown, so nothing was charged.']);
      g.page = QR_PAGE;
      const shown = [];
      for (let i = 0; i < C.ORDERS_PER_DAY; i++) shown.push(await buy(env, a));
      const r = await post(env, a, '/v1/buy', { pack: 'p10' });
      assert.deepEqual([r.status, r.body.err], [429, 'slow'], 'ten orders shown a QR: the eleventh waits');
      const listed = (await get(env, a, '/v1/tx')).body.orders.map((x) => x.oid);
      assert.deepEqual([...listed].sort(), [...shown].sort(), 'only the orders shown a QR are listed');
      await cronEvery(env, 5 * MIN, 2 * HOUR);
      assert.deepEqual(noQr.map((oid) => g.checks(oid)), [0, 0, 0], 'never asked about');
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('the amount paid (MONEY_AUTO D7)', () => {
  test('another amount is credited for what was paid at the order\'s own price per coin, rounded down; the order, its reason, the buy row and BOUGHT say what was paid', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' }, { signup_bonus: 0, withdraw_min_bought: 0, packs: [{ id: 'odd', coins: 10, inr: '10.50' }, { id: 'p10', coins: 10, inr: '10.00' }] });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'AA');
      const start = wallet(env, a).coins;
      const more = await buy(env, a, 'odd');
      const less = await buy(env, a, 'p10');
      g.status[more] = 'SUCCESS';
      g.paid[more] = '21.00'; // twice the price: 20 coins
      g.status[less] = 'SUCCESS';
      g.paid[less] = '9.99'; // 9 coins (the 99 paise do not make a coin)
      assert.deepEqual(await read(env, a, more), ['paid', 'You paid ₹21.00 instead of ₹10.50: 20 coins added for what you paid.']);
      assert.deepEqual(await read(env, a, less), ['paid', 'You paid ₹9.99 instead of ₹10.00: 9 coins added for what you paid.']);
      const cols = (oid) => {
        const o = order(env, oid);
        return [o.state, o.inr, o.coins, o.asked_inr, o.asked_coins];
      };
      assert.deepEqual(cols(more), ['paid', '21.00', 20, '10.50', 10]);
      assert.deepEqual(cols(less), ['paid', '9.99', 9, '10.00', 10]);
      assert.deepEqual([buyRows(env, more), buyRows(env, less)], [[{ pid: a.id, d: 20 }], [{ pid: a.id, d: 9 }]]);
      assert.equal(wallet(env, a).coins, start + 29);
      assert.equal(boughtOf(env, a), 2100 + 999, 'BOUGHT: the rupees paid, to the paisa');
      const rows = (await get(env, a, '/v1/tx')).body.rows.filter((r) => r.kind === 'buy').map((r) => r.reason);
      assert.deepEqual(rows.sort(), ['Coins bought (UPI ₹21.00)', 'Coins bought (UPI ₹9.99)']);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('less than one coin\'s price paid: nothing can be credited; the order is closed with what was paid and says so; nothing is asked again', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'AB');
      const start = wallet(env, a).coins;
      const oid = await buy(env, a); // found by the cron
      const hooked = await buy(env, a); // found by its webhook
      for (const x of [oid, hooked]) {
        g.status[x] = 'SUCCESS';
        g.paid[x] = '0.50';
      }
      assert.deepEqual(await hook(env, g, hooked), [200, 'OK'], 'settled: TranzUPI need not send it again');
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      const o = order(env, oid);
      assert.deepEqual([o.state, o.closed_at, o.paid_at, o.inr, o.asked_inr, o.coins], ['pending', T0 + 5 * MIN, T0 + 5 * MIN, '0.50', '10.00', 10]);
      assert.deepEqual(await read(env, a, oid), ['expired', 'You paid ₹0.50 for a ₹10.00 QR: less than one coin, so no coins were added.']);
      assert.deepEqual(await read(env, a, hooked), ['expired', 'You paid ₹0.50 for a ₹10.00 QR: less than one coin, so no coins were added.']);
      await cronEvery(env, 10 * MIN, 2 * HOUR);
      assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
      assert.deepEqual(await hook(env, g, hooked), [200, 'OK']);
      assert.deepEqual([g.checks(oid), g.checks(hooked)], [1, 1], 'never asked again');
      assert.deepEqual([wallet(env, a).coins, boughtOf(env, a), buyRows(env, oid), buyRows(env, hooked)], [start, 0, [], []]);
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('where the coins go (MONEY_AUTO D12, D14)', () => {
  test('after two restores the coins go to the phone the player uses now; with that account deleted, the order is an orphan (no coins anywhere) and says so', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const first = await phone(env, 'First');
      const late = await buy(env, first, 'p100'); // paid after both restores
      const later = await buy(env, first, 'p50'); // paid after the last account was deleted
      clock.add(MIN);
      const second = await phone(env, 'Second');
      assert.equal((await post(env, second, '/v1/recover', { code: first.recovery })).status, 200);
      clock.add(MIN);
      const third = await phone(env, 'Third');
      assert.equal((await post(env, third, '/v1/recover', { code: second.recovery })).status, 200);
      const start = wallet(env, third).coins;
      clock.add(MIN);
      g.status[late] = 'SUCCESS';
      assert.deepEqual(await hook(env, g, late), [200, 'OK']);
      assert.deepEqual(buyRows(env, late), [{ pid: third.id, d: 100 }]);
      assert.deepEqual([wallet(env, first).coins, wallet(env, second).coins, wallet(env, third).coins], [0, 0, start + 100]);
      assert.deepEqual([boughtOf(env, first), boughtOf(env, second), boughtOf(env, third)], [10000, 10000, 10000], 'BOUGHT along the same chain');
      const row = (await get(env, third, '/v1/tx')).body.rows.find((r) => r.kind === 'buy');
      assert.deepEqual([row.reason, row.order.oid, row.order.state], ['Coins bought (UPI ₹100.00)', late, 'paid']);
      // the owner deletes the third account; then the other order is paid: no account to take it
      clock.add(MIN);
      deleteAccount(env, third);
      clock.add(MIN);
      g.status[later] = 'SUCCESS';
      assert.deepEqual(await hook(env, g, later), [200, 'OK']);
      const o = order(env, later);
      assert.deepEqual([o.state, o.paid_at > 0, buyRows(env, later)], ['orphan', true, []]);
      assert.equal(
        (await import('../src/pay.js')).orderReason(o, Date.now()),
        'Paid after this account was deleted, so no coins were added. Wolf Arena sends the money back to the UPI account that paid.',
      );
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('a blocked account is its own home: the coins of an order restored into it go there (as the admin panel\'s REJECT does)', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const old = await phone(env, 'Old');
      const oid = await buy(env, old);
      clock.add(MIN);
      const now = await phone(env, 'Now');
      assert.equal((await post(env, now, '/v1/recover', { code: old.recovery })).status, 200);
      q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', now.id); // the admin panel's BLOCK
      const start = wallet(env, now).coins;
      g.status[oid] = 'SUCCESS';
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      assert.deepEqual([order(env, oid).state, buyRows(env, oid), wallet(env, now).coins], ['paid', [{ pid: now.id, d: 10 }], start + 10]);
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('at the same moment (MONEY_AUTO D2)', () => {
  // a fixed order of the jobs for each round (no randomness: a failure can be run again)
  const shuffled = (list, seed) => {
    const out = [...list];
    let s = seed * 7919 + 17;
    for (let i = out.length - 1; i > 0; i--) {
      s = (s * 1103515245 + 12345) % 2147483648;
      const j = s % (i + 1);
      [out[i], out[j]] = [out[j], out[i]];
    }
    return out;
  };

  test('three webhooks, two PAY page reads and the cron at once, in 20 different orders: each payment is credited once', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const ps = await players(env, 4, 'XA');
      const start = ps.map((p) => wallet(env, p).coins);
      let round = 0;
      for (const p of ps) {
        for (let i = 0; i < 5; i++) {
          const oid = await buy(env, p, 'p50');
          g.status[oid] = 'SUCCESS';
          clock.add(2 * MIN); // due for the cron too
          const jobs = [
            () => hook(env, g, oid),
            () => hook(env, g, oid),
            () => hook(env, g, oid),
            () => get(env, p, `/v1/buy/${oid}`),
            () => get(env, p, `/v1/buy/${oid}`),
            () => sweep(env),
          ];
          await Promise.all(shuffled(jobs, round).map((f) => f()));
          assert.deepEqual(buyRows(env, oid), [{ pid: p.id, d: 50 }], `round ${round}`);
          assert.equal(order(env, oid).state, 'paid', `round ${round}`);
          round++;
        }
      }
      assert.deepEqual(ps.map((p, i) => wallet(env, p).coins - start[i]), [250, 250, 250, 250]);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('TranzUPI says FAILURE to the first one that asks and SUCCESS to the others, all at once: paid, once', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const ps = await players(env, 2, 'XB');
      for (let round = 0; round < 10; round++) {
        const p = ps[round % 2];
        const oid = await buy(env, p);
        let first = true;
        g.status[oid] = () => (first ? ((first = false), 'FAILURE') : 'SUCCESS');
        clock.add(2 * MIN);
        const jobs = [() => hook(env, g, oid), () => get(env, p, `/v1/buy/${oid}`), () => hook(env, g, oid), () => sweep(env)];
        await Promise.all(shuffled(jobs, round).map((f) => f()));
        assert.deepEqual(buyRows(env, oid), [{ pid: p.id, d: 10 }], `round ${round}`);
        assert.equal(order(env, oid).state, 'paid', `round ${round}`);
      }
      audit(env);
    } finally {
      g.restore();
    }
  });
  test('TranzUPI says two different amounts at once (Rs 0.50 to one asker and Rs 10 to the others, or the other way round): the first answer to land decides, never both', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const ps = await players(env, 2, 'XC');
      const seen = { paid: 0, closed: 0 };
      for (let round = 0; round < 10; round++) {
        const p = ps[round % 2];
        const oid = await buy(env, p);
        g.status[oid] = 'SUCCESS';
        let first = true;
        const [one, others] = round % 2 ? ['10.00', '0.50'] : ['0.50', '10.00'];
        Object.defineProperty(g.paid, oid, { enumerable: true, configurable: true, get: () => (first ? ((first = false), one) : others) });
        clock.add(2 * MIN);
        const jobs = [() => hook(env, g, oid), () => get(env, p, `/v1/buy/${oid}`), () => hook(env, g, oid), () => sweep(env)];
        await Promise.all(shuffled(jobs, round + 50).map((f) => f()));
        const o = order(env, oid);
        const rows = buyRows(env, oid);
        if (o.state === 'paid') {
          seen.paid++;
          assert.deepEqual([rows, o.inr, o.coins, o.closed_at], [[{ pid: p.id, d: 10 }], '10.00', 10, 0], `round ${round}`);
        } else {
          seen.closed++;
          assert.deepEqual([o.state, rows, o.inr, o.paid_at > 0, o.closed_at > 0], ['pending', [], '0.50', true, true], `round ${round}`);
        }
      }
      assert.equal(seen.paid + seen.closed, 10);
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('the webhook\'s form (MONEY_AUTO D15)', () => {
  test('form, JSON, JSON with data or result, multipart, camelCase names: each credits its order once', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'WA');
      const oids = [];
      for (let i = 0; i < 5; i++) oids.push(await buy(env, a));
      for (const oid of oids) g.status[oid] = 'SUCCESS';
      const send = (body, type) =>
        worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', { method: 'POST', body, headers: type ? { 'content-type': type } : {} }), env);
      const [o1, o2, o3, o4, o5] = oids;
      const parts = new FormData();
      parts.append('order_id', o5);
      parts.append('verify_key', g.vkey[o5]);
      const answers = [
        await send(new URLSearchParams({ order_id: o1, verify_key: g.vkey[o1] }).toString()), // (no type: a form, as before)
        await send(JSON.stringify({ order_id: o2, verify_key: g.vkey[o2], status: 'SUCCESS', amount: 10 }), 'application/json'),
        await send(JSON.stringify({ event: 'payment.success', data: { order_id: o3, verify_key: g.vkey[o3] } }), 'application/json; charset=utf-8'),
        await send(JSON.stringify({ status: true, result: { orderId: o4, verifyKey: g.vkey[o4] } }), 'application/json'),
        await worker.fetch(new Request('https://wa-api.example/api/payment-webhook', { method: 'POST', body: parts }), env),
      ];
      assert.deepEqual(answers.map((r) => r.status), [200, 200, 200, 200, 200]);
      assert.deepEqual(oids.map((oid) => buyRows(env, oid).length), [1, 1, 1, 1, 1]);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('the webhook answers 200 only when TranzUPI\'s word settles the order (SUCCESS, FAILURE) or it was settled before; else 503, so TranzUPI sends it again', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'WC');
      const oid = await buy(env, a);
      const words = async () => {
        g.mode = 'down';
        const none = await hook(env, g, oid);
        g.mode = 'up';
        g.status[oid] = 'PENDING';
        return [none, await hook(env, g, oid)];
      };
      assert.deepEqual(await words(), [[503, 'not confirmed yet'], [503, 'not confirmed yet']], 'pending: no answer, or not paid yet');
      g.status[oid] = 'FAILURE';
      assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
      assert.equal(order(env, oid).state, 'failed');
      assert.deepEqual(await words(), [[503, 'not confirmed yet'], [503, 'not confirmed yet']], 'failed: the same (its status can lag its webhook)');
      g.status[oid] = 'SUCCESS';
      assert.deepEqual(await hook(env, g, oid), [200, 'OK']);
      const n = g.checks(oid);
      assert.deepEqual(await hook(env, g, oid), [200, 'OK'], 'paid: settled');
      assert.equal(g.checks(oid), n, 'and not asked again');
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }]);
      audit(env);
    } finally {
      g.restore();
    }
  });

  test('a body that cannot be read, or a wrong verify_key, is refused and logged (the cron credits the payment all the same)', async (t) => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    const warn = t.mock.method(console, 'warn', () => {});
    try {
      const [a] = await players(env, 1, 'WB');
      const oid = await buy(env, a);
      g.status[oid] = 'SUCCESS';
      const send = (body, type) =>
        worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', { method: 'POST', body, headers: { 'content-type': type } }), env);
      assert.equal((await send('not json', 'application/json')).status, 400);
      assert.equal((await send('[1, 2]', 'application/json')).status, 400);
      assert.equal((await send(JSON.stringify({ order_id: oid, verify_key: 'not-the-key' }), 'application/json')).status, 401);
      const logged = warn.mock.calls.map((c) => String(c.arguments[0]));
      assert.equal(logged.length, 3);
      assert.ok(logged.every((l) => l.startsWith('wa-api webhook: refused, ')), logged.join('\n'));
      assert.deepEqual(buyRows(env, oid), []);
      clock.set(T0 + 5 * MIN);
      await sweep(env);
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 10 }]);
      audit(env);
    } finally {
      g.restore();
    }
  });
});

describe('what the player reads (GET /v1/tx orders)', () => {
  test('every order with its state (the words of 1.12-1.14) and its reason, newest first', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' });
    const g = tranz();
    try {
      const [a] = await players(env, 1, 'RA');
      const made = {};
      for (const k of ['closed', 'watched', 'failed', 'paid', 'other']) {
        made[k] = await buy(env, a);
        clock.add(MIN);
      }
      // TranzUPI's words at the first check (the cron's run at minute 10)
      g.status[made.failed] = 'FAILURE';
      g.status[made.paid] = 'SUCCESS';
      g.status[made.other] = 'SUCCESS';
      g.paid[made.other] = '12.00';
      // the cron every 15 minutes for 80 hours; `watched` fails at its check of 24 hours (its watch
      // runs to hour 96), `failed` at minute 10 (its watch ends at hour 72), `closed` is never paid
      await cronEvery(env, 10 * MIN, 80 * HOUR, 15 * MIN, (t) => {
        if (t >= 22 * HOUR) g.status[made.watched] = 'FAILURE';
      });
      // two new ones: one QR ran out a minute ago, one waits for its payment
      made.expired = await buy(env, a);
      clock.add(4 * MIN);
      made.waiting = await buy(env, a);
      const orders = (await get(env, a, '/v1/tx')).body.orders;
      assert.deepEqual(orders.map((o) => o.oid), Object.values(made).reverse(), 'newest first');
      const by = Object.fromEntries(orders.map((o) => [o.oid, [o.state, o.reason]]));
      assert.deepEqual(Object.fromEntries(Object.entries(made).map(([k, oid]) => [k, by[oid]])), {
        closed: ['expired', 'No payment came for this QR.'],
        watched: ['failed', 'Payment failed. If money left your bank, your bank returns it. If the payment goes through after all, your coins are added by themselves.'],
        failed: ['failed', 'Payment failed. If money left your bank, your bank returns it.'],
        paid: ['paid', 'Payment received: 10 coins added.'],
        other: ['paid', 'You paid ₹12.00 instead of ₹10.00: 12 coins added for what you paid.'],
        expired: ['expired', 'QR expired. If you paid, your coins are added by themselves within a day.'],
        waiting: ['pending', 'Waiting for your payment.'],
      });
      const other = orders.find((o) => o.oid === made.other);
      assert.deepEqual([other.inr, other.coins], ['12.00', 12], 'what was paid and credited');
      for (const o of orders) assert.deepEqual(Object.keys(o).sort(), ['coins', 'created', 'inr', 'oid', 'pack', 'reason', 'state', 'utr'], 'only `reason` is new');
      // the same words on the PAY page's read (GET /v1/buy/<oid>), which asks TranzUPI only about an open order
      const n = g.checks();
      for (const [k, oid] of Object.entries(made)) assert.deepEqual(await read(env, a, oid), by[oid], k);
      assert.equal(g.checks(), n + 3, 'watched, expired and waiting are open: asked; the others are not');
      audit(env);
    } finally {
      g.restore();
    }
  });
});
