// TRANSACTIONS, the AUDIT LOG and HOME (SERVER.txt ADMIN PANEL): the ledger of every account with its
// filters (player, kind - gifts on both sides -, IST dates, reference), the coin orders, the audit
// log (read only), and the numbers at a glance.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, FAILED_CHECKS, ORDER_CHECKS } from '../../src/config.js';
import { MIN, Player, T0, audit, challenge, clock, fakePay, get, give, hello, makeKeys, post, q, q1, startWith, sweep } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(20);
});
after(() => clock.restore());

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  assert.equal((await hello(env, p)).status, 200);
  return p;
}
const freshEnv = () => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' });
};
const order = (env, oid, p, state, created, o = {}) =>
  q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr)
    VALUES (?, ?, 'c100', 100, ?, 'secret-verify-key', 'https://pay.example/x', ?, ?, ?, ?, ?)`,
  oid, p.id, o.inr ?? '10.00', state, created, created + 15 * MIN, o.paid_at ?? 0, o.utr ?? '');

// T0 is 2026-12-17 11:30 IST: day 1 is 2026-12-17, day 2 the next day.
async function books() {
  const env = freshEnv();
  const a = await player(env, 'Asha');
  const z = await player(env, 'Zed');
  give(env, a, 100, 150);
  // (a paid order before the gift: only coins an account bought can be sent)
  order(env, 'WA0000000000000000000000D1', a, 'paid', T0, { paid_at: T0, utr: 'UTR777' });
  q(env, "UPDATE accounts SET coins = coins + 100 WHERE id = ?", a.id);
  q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, 100, 'buy', 'WA0000000000000000000000D1', ?, coins FROM accounts WHERE id = ?", T0, a.id);
  assert.equal((await post(env, a, '/v1/gift', { to: z.id, amount: 5, op: 'gift_op_books_000001' })).status, 200);
  const w = (await post(env, a, '/v1/withdraw', { upi: 'asha@ybl', amount: 100 })).body.wid;
  clock.set(T0 + DAY);
  const b = await loggedIn(env);
  await b.post('user/coins', { id: z.id, action: 'add', wallet: 'deposit', amount: 20, reason: 'goodwill', op: newOp() });
  const [log] = logRows(env, 'coins_add');
  const tid = await challenge(env, z, [a], { name: 'BOOK ROOM' });
  return { env, b, a, z, w, tid, ref: `L${log.n}` };
}

describe('the ledger', () => {
  test('every account, newest first, each row with both wallet changes and the reason the player reads', async () => {
    const { b, a, z, w, tid, ref } = await books();
    const r = await b.get('ledger');
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.list.map((x) => [x.name, x.kind, x.deposit, x.w, x.reason]), [
      ['Asha', 'fee', -10, 0, 'Entry fee: BOOK ROOM'],
      ['Zed', 'admin', 20, 0, 'Added by admin: goodwill'],
      ['Asha', 'withdraw', 0, -100, 'Withdrawal to asha@ybl (requested)'],
      ['Zed', 'gift', 5, 0, 'Gift from Asha'],
      ['Asha', 'gift', -5, 0, 'Gift to Zed'],
      ['Asha', 'buy', 100, 0, 'Coins bought (UPI ₹10.00)'],
      ['Asha', 'admin', 100, 150, 'Added by admin: test'],
    ]);
    const row = r.body.list[1];
    assert.deepEqual(Object.keys(row).sort(), ['at', 'bal', 'd', 'deposit', 'kind', 'n', 'name', 'note', 'pd', 'pid', 'reason', 'ref', 'w']);
    assert.deepEqual([row.pid, row.ref, row.d, row.bal, row.note, row.at], [z.id, ref, 20, 25, 'goodwill', T0 + DAY]);
    const kinds = async (params) => (await b.get('ledger', params)).body.list.map((x) => `${x.name}:${x.kind}`);
    assert.deepEqual(await kinds({ kind: 'gift' }), ['Zed:gift', 'Asha:gift'], 'a gift shows on both sides');
    assert.deepEqual(await kinds({ q: 'zed' }), ['Zed:admin', 'Zed:gift'], 'a name');
    assert.deepEqual(await kinds({ q: a.id.slice(0, 6) }), ['Asha:fee', 'Asha:withdraw', 'Asha:gift', 'Asha:buy', 'Asha:admin'], 'the start of an id');
    assert.deepEqual(await kinds({ pid: z.id }), ['Zed:admin', 'Zed:gift']);
    assert.deepEqual(await kinds({ from: '2026-12-18' }), ['Asha:fee', 'Zed:admin'], 'from a date (IST)');
    assert.deepEqual(await kinds({ to: '2026-12-17' }), ['Asha:withdraw', 'Zed:gift', 'Asha:gift', 'Asha:buy', 'Asha:admin'], 'up to a date (IST), the whole day');
    assert.deepEqual(await kinds({ from: '2026-12-17', to: '2026-12-17', kind: 'gift', q: 'asha' }), ['Asha:gift']);
    assert.deepEqual(await kinds({ ref: w }), ['Asha:withdraw'], 'a withdrawal id');
    assert.deepEqual(await kinds({ ref: tid }), ['Asha:fee'], 'a room id');
    assert.deepEqual(await kinds({ ref }), ['Zed:admin'], "an admin action's L<n>");
    assert.deepEqual(await kinds({ ref: 'WA0000000000000000000000D1' }), ['Asha:buy'], 'an order id');
    for (const [params, field] of [
      [{ kind: 'nope' }, 'kind'], [{ from: '2026-13-01' }, 'from'], [{ to: '03-12-2026' }, 'to'], [{ from: '2026-02-30' }, 'from'],
      [{ ref: 'a b' }, 'ref'], [{ before: 'x' }, 'cursor'], [{ pid: 'xyz' }, 'pid'], [{ q: 'x'.repeat(41) }, 'q'],
    ]) {
      const res = await b.get('ledger', params);
      assert.deepEqual([res.status, res.body.field], [400, field], JSON.stringify(params));
    }
  });

  test("a deleted player's rows stay, found by the start of its id", async () => {
    const { b, z } = await books();
    await post(b.env, z, `/v1/t/${(await b.get('rooms', { state: 'open' })).body.list[0].tid}/cancel`);
    assert.equal((await b.post('user/delete', { id: z.id, reason: 'left', confirm: 'Zed', op: newOp() })).status, 200);
    const rows = (await b.get('ledger', { q: z.id.slice(0, 8) })).body.list;
    assert.deepEqual(rows.map((x) => [x.name, x.kind, x.reason]), [
      [null, 'writeoff', 'Removed (account deleted): left'], [null, 'admin', 'Added by admin: goodwill'], [null, 'gift', 'Gift from Asha'],
    ]);
  });

  test('50 a page; the cursor goes on below the last row', async () => {
    const env = freshEnv();
    const a = await player(env, 'Many');
    for (let i = 0; i < 120; i++) q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, 1, 'admin', '', ?, ?)", a.id, T0 + i, i + 1);
    const b = await loggedIn(env);
    const seen = [];
    let before;
    for (let i = 0; i < 4; i++) {
      const r = await b.get('ledger', before ? { before } : undefined);
      seen.push(...r.body.list.map((x) => x.n));
      before = r.body.next;
      if (!before) break;
    }
    assert.equal(seen.length, 120);
    assert.deepEqual(seen, [...seen].sort((x, y) => y - x));
  });
});

describe('the orders', () => {
  test('by state (pending, paid, failed, expired, orphan, upi_refunded), by order id, UTR or player; never the order secrets', async () => {
    const env = freshEnv();
    const [a, z] = [await player(env, 'Asha'), await player(env, 'Zed')];
    clock.set(T0 + 2 * DAY);
    const now = Date.now();
    order(env, 'WA00000000000000000000000A', a, 'pending', now - 2 * MIN);
    order(env, 'WA00000000000000000000000B', a, 'pending', now - 60 * MIN);
    order(env, 'WA00000000000000000000000C', z, 'paid', now - 90 * MIN, { paid_at: now - 89 * MIN, utr: 'UTR123', inr: '50.00' });
    order(env, 'WA00000000000000000000000D', z, 'failed', now - 120 * MIN);
    order(env, 'WA00000000000000000000000E', { id: 'de1e7ed0'.repeat(4) }, 'orphan', now - 150 * MIN, { paid_at: now - 30 * MIN, utr: 'UTR999' });
    order(env, 'WA00000000000000000000000F', { id: 'de1e7ed0'.repeat(4) }, 'orphan', now - 180 * MIN, { paid_at: now - 40 * MIN, utr: 'UTR888' });
    q(env, "UPDATE pay_orders SET state = 'upi_refunded', refunded_at = ?, refunded_by = 'owner' WHERE oid = 'WA00000000000000000000000F'", now - 20 * MIN);
    const b = await loggedIn(env);
    const r = await b.get('orders');
    assert.deepEqual(r.body.list.map((x) => [x.oid.slice(-1), x.name, x.state]), [
      ['A', 'Asha', 'pending'], ['B', 'Asha', 'expired'], ['C', 'Zed', 'paid'], ['D', 'Zed', 'failed'], ['E', null, 'orphan'], ['F', null, 'upi_refunded'],
    ]);
    assert.deepEqual(r.body.list[2], {
      oid: 'WA00000000000000000000000C', pid: z.id, name: 'Zed', pack: 'c100', coins: 100, inr: '50.00', utr: 'UTR123', created: now - 90 * MIN, paid_at: now - 89 * MIN,
      state: 'paid', refunded_at: 0, refunded_by: '', orphan_at: 0, return_credit: 0,
      asked_inr: '', asked_coins: 0, open: false, next_check: 0, by_hand: false, closed_at: 0, reason: 'Payment received: 100 coins added.',
      credited_by: '', settled: false, can_credit: false, adds: null, can_settle: false,
    });
    assert.deepEqual([r.body.list[5].refunded_at, r.body.list[5].refunded_by], [now - 20 * MIN, 'owner'], 'REFUNDED BY UPI: when and by whom');
    assert.ok(!r.text.includes('secret-verify-key') && !r.text.includes('pay.example'), 'never the verify key or the payment page');
    const oids = async (params) => (await b.get('orders', params)).body.list.map((x) => x.oid.slice(-1));
    assert.deepEqual(await oids({ state: 'pending' }), ['A']);
    assert.deepEqual(await oids({ state: 'expired' }), ['B']);
    assert.deepEqual(await oids({ state: 'paid' }), ['C']);
    assert.deepEqual(await oids({ state: 'failed' }), ['D']);
    assert.deepEqual(await oids({ state: 'orphan' }), ['E'], 'paid after its account was deleted');
    assert.deepEqual(await oids({ state: 'upi_refunded' }), ['F'], 'one the owner refunded by UPI');
    assert.deepEqual(await oids({ q: 'UTR999' }), ['E']);
    assert.deepEqual(await oids({ q: 'wa00000000000000000000000c' }), ['C'], 'an order id, any case');
    assert.deepEqual(await oids({ q: 'UTR123' }), ['C'], 'a UTR');
    assert.deepEqual(await oids({ q: 'ash' }), ['A', 'B'], 'a name');
    assert.deepEqual(await oids({ q: z.id.slice(0, 5) }), ['C', 'D'], 'the start of an id');
    assert.equal((await b.get('orders', { state: 'done' })).status, 400);
  });

  test("each order says where it stands as its player reads it, whether the cron still checks it and when next, the price asked when another amount was paid, when it closed", async () => {
    const env = freshEnv();
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakePay();
    try {
      const p = await player(env, 'Payer');
      const b = await loggedIn(env);
      const course = async (oid) => {
        const r = (await b.get('orders', { q: oid })).body.list;
        assert.equal(r.length, 1, oid);
        const { state, inr, coins, asked_inr, asked_coins, open, next_check, closed_at, reason } = r[0];
        return { state, inr, coins, asked_inr, asked_coins, open, next_check, closed_at, reason };
      };
      const buy = async (pack) => (await post(env, p, '/v1/buy', { pack })).body.oid;
      const FAILED = 'Payment failed. If money left your bank, your bank returns it.';
      // waiting for its payment, its QR on the screen
      const live = await buy('p10');
      assert.deepEqual(await course(live), {
        state: 'pending', inr: '10.00', coins: 10, asked_inr: '', asked_coins: 0, open: true, next_check: T0 + ORDER_CHECKS[0], closed_at: 0,
        reason: 'Waiting for your payment.',
      });
      // TranzUPI says Rs 50 was paid for a Rs 100 QR: credited for what was paid, the price asked kept
      const half = await buy('p100');
      gw.status[half] = 'SUCCESS';
      gw.amounts[half] = '50.00';
      assert.equal((await get(env, p, `/v1/buy/${half}`)).body.state, 'paid');
      assert.deepEqual(await course(half), {
        state: 'paid', inr: '50.00', coins: 50, asked_inr: '100.00', asked_coins: 100, open: false, next_check: 0, closed_at: 0,
        reason: 'You paid ₹50.00 instead of ₹100.00: 50 coins added for what you paid.',
      });
      // TranzUPI says FAILURE: still watched (a bank debit may complete after all)
      const failed = await buy('p50');
      gw.status[failed] = 'FAILURE';
      assert.equal((await get(env, p, `/v1/buy/${failed}`)).body.state, 'failed');
      assert.deepEqual(await course(failed), {
        state: 'failed', inr: '50.00', coins: 50, asked_inr: '', asked_coins: 0, open: true, next_check: T0 + FAILED_CHECKS[0], closed_at: 0,
        reason: `${FAILED} If the payment goes through after all, your coins are added by themselves.`,
      });
      // its QR could not be read from the payment page: closed at once, nothing charged
      const pay = globalThis.fetch;
      globalThis.fetch = async (url, init) => (String(url).startsWith('https://tranzupi.com/pay/') ? new Response('<p>busy</p>') : pay(url, init));
      try {
        assert.equal((await post(env, p, '/v1/buy', { pack: 'p10' })).status, 502);
      } finally {
        globalThis.fetch = pay;
      }
      const none = q1(env, 'SELECT oid FROM pay_orders WHERE closed_at = created').oid;
      // ten minutes on: the cron has asked about the open ones (no word yet), their QRs ran out
      clock.add(10 * MIN);
      await sweep(env);
      assert.deepEqual(await course(live), {
        state: 'expired', inr: '10.00', coins: 10, asked_inr: '', asked_coins: 0, open: true, next_check: T0 + ORDER_CHECKS[3], closed_at: 0,
        reason: 'QR expired. If you paid, your coins are added by themselves within a day.',
      });
      assert.equal((await course(failed)).next_check, T0 + FAILED_CHECKS[1]);
      assert.deepEqual(await course(none), {
        state: 'expired', inr: '10.00', coins: 10, asked_inr: '', asked_coins: 0, open: false, next_check: 0, closed_at: T0,
        reason: 'No QR could be shown, so nothing was charged.',
      });
      // a day on: no payment by the last check of the first, closed; the failed one still watched
      clock.set(T0 + DAY + MIN);
      await sweep(env);
      await b.login(); // (a panel session ends after 2 idle hours)
      assert.deepEqual(await course(live), {
        state: 'expired', inr: '10.00', coins: 10, asked_inr: '', asked_coins: 0, open: false, next_check: 0, closed_at: T0 + DAY + MIN,
        reason: 'No payment came for this QR.',
      });
      assert.deepEqual([(await course(failed)).open, (await course(failed)).next_check], [true, T0 + FAILED_CHECKS.at(-1)]);
      // 72 hours after the failure: its last check, final
      clock.set(T0 + FAILED_CHECKS.at(-1) + MIN);
      await sweep(env);
      await b.login();
      assert.deepEqual(await course(failed), {
        state: 'failed', inr: '50.00', coins: 50, asked_inr: '', asked_coins: 0, open: false, next_check: 0, closed_at: T0 + FAILED_CHECKS.at(-1) + MIN,
        reason: FAILED,
      });
      // the player's page lists the same rows
      assert.deepEqual((await b.get('user', { id: p.id })).body.orders, (await b.get('orders', { q: p.id })).body.list);
      audit(env);
    } finally {
      gw.restore();
    }
  });
});

describe('the audit log', () => {
  test('every change, newest first, with the player it was about; by action or target; paged; nothing deletes it', async () => {
    const env = freshEnv();
    const a = await player(env, 'Asha');
    const b = await loggedIn(env);
    await b.post('user/coins', { id: a.id, action: 'add', wallet: 'deposit', amount: 5, reason: 'r1', op: newOp() });
    await b.post('settings', { key: 'notice', value: 'hi', op: newOp() });
    await b.post('user/block', { id: a.id, reason: 'spam', confirm: 'Asha', op: newOp() });
    const r = await b.get('log');
    assert.deepEqual(r.body.list.map((x) => [x.action, x.target === a.id ? 'A' : x.target, x.name, x.user]), [
      ['block', 'A', 'Asha', 'owner'], ['setting', 'notice', null, 'owner'], ['coins_add', 'A', 'Asha', 'owner'], ['login', 'owner', null, 'owner'],
    ]);
    assert.deepEqual(r.body.list[0].detail.state, { before: 'open', after: 'blocked' });
    assert.deepEqual((await b.get('log', { action: 'setting' })).body.list.map((x) => x.detail), [{ before: '', after: 'hi' }]);
    assert.deepEqual((await b.get('log', { target: a.id })).body.list.map((x) => x.action), ['block', 'coins_add']);
    for (let i = 0; i < 60; i++) await b.post('settings', { key: 'notice', value: `n${i}`, op: newOp() });
    const p1 = await b.get('log');
    const p2 = await b.get('log', { before: p1.body.next });
    assert.deepEqual([p1.body.list.length, p2.body.list.length, p2.body.next], [50, 14, null]);
    assert.equal((await b.get('log', { action: 'DROP TABLE' })).status, 400);
    for (const name of ['log', 'log/delete', 'log/clear']) assert.equal((await b.post(name, {})).status, 404, `no ${name} to change it`);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM admin_log').n, 64);
  });
});

test('HOME: the numbers at a glance', async () => {
  const env = freshEnv();
  const [a, z, c] = [await player(env, 'Asha'), await player(env, 'Zed'), await player(env, 'Cid')];
  give(env, a, 40, 200);
  give(env, z, 30, 0);
  await post(env, a, '/v1/withdraw', { upi: 'asha@ybl', amount: 100 });
  const open = await challenge(env, z, [a]);
  const [x, y] = [await player(env, 'X'), await player(env, 'Y')];
  give(env, x, 10);
  give(env, y, 10);
  const running = await challenge(env, x, [y]);
  await startWith(env, x, running, [[x, 0], [y, 1]]);
  q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', c.id);
  order(env, 'WA0000000000000000000000E1', a, 'paid', T0, { paid_at: T0, inr: '10.00' });
  order(env, 'WA0000000000000000000000E2', a, 'paid', T0, { paid_at: T0, inr: '55.50' });
  order(env, 'WA0000000000000000000000E3', a, 'paid', T0 - DAY, { paid_at: T0 - DAY });
  // paid today after its account was deleted: to refund, never in PAID TODAY
  order(env, 'WA0000000000000000000000E4', { id: 'de1e7ed0'.repeat(4) }, 'orphan', T0 - DAY, { paid_at: T0, inr: '100.00', utr: 'UTR555' });
  q(env, 'UPDATE accounts SET seen = ? WHERE id = ?', T0 - 2 * DAY, c.id);
  const b = await loggedIn(env);
  const r = await b.get('home');
  assert.deepEqual(r.body, {
    ok: true, accounts: 5, open: 4, blocked: 1, moved: 0, limit: 100, seen5m: 4, seen24h: 4, new_today: 5,
    // DEPOSIT: Asha 40 - her 10 fee, Zed 30 (a host pays at START); WINNING: Asha 200 - 100 asked for;
    // escrow: Asha's fee in the open room and the running room's pot
    deposit: 30 + 30, winning: 100, escrow: 10 + 20, withdrawals: { n: 1, coins: 100 }, orders_today: { n: 2, inr: '65.50' },
    by_hand_today: { n: 0, inr: '0.00' }, // (admin/test/credit_order.test.mjs)
    orphans: { n: 1, inr: '100.00' }, rooms: { open: 1, running: 1 }, maintenance: '', notice: '', features: { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true }, match_open: true, packs_cheap: false,
    // the download site's counter (admin/test/home.test.mjs): nothing downloaded here
    downloads: { today: { started: 0, done: 0 }, week: { started: 0, done: 0 }, all: { started: 0, done: 0 }, builds: [] },
    // the backup and crash databases (admin/test/home_backup.test.mjs): not bound here
    backup: null, crashes: null,
    // the players who wait for an answer (admin/test/support.test.mjs): nobody wrote here
    support: { n: 0, since: 0 },
    // what the watch saw (admin/test/home_watch.test.mjs): its database is not bound here
    watch: null,
  });
  assert.ok(open && running);
});
