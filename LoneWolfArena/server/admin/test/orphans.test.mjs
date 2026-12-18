// ORPHAN ORDERS (design/MONEY_AUTO.txt D12, D13; SERVER.txt BUY COINS, ADMIN PANEL TRANSACTIONS): a
// coin order paid after the admin panel deleted its account is 'orphan' (no coins went anywhere).
// REFUNDED BY UPI, the owner's mark, pressed before he sends the money back by UPI, makes it
// 'upi_refunded': final, with who and when, never credited after that and never changed back; the
// phone of that account, when it comes back, reads it as failed with the reason. THE CREDIT ON
// RETURN (on while the Worker variable CREDIT_ON_RETURN is "true", as in these tests but the last
// ones): when that phone makes its account again first, the hello that makes it credits it every
// orphan of its id made while the variable was on, once whatever races; an orphan made while it was
// off (and every orphan from before migration 0012) never. Each test ends with the money audit
// (balances = ledger, BOUGHT = tools/fill_bought.sql).
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, NEW_ACCOUNTS_PER_IP, returnCredit } from '../../src/config.js';
import { istDay } from '../../src/util.js';
import { MIN, Player, T0, audit, clock, fakePay, get, hello, ipDayOf, makeKeys, post, q, q1, setCfg, sweep, wallet } from '../../test/helpers.mjs';
import worker from '../../src/index.js';
import { Browser, adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());

const freshEnv = (cfg, vars = { CREDIT_ON_RETURN: 'true' }) => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false', ...vars }, cfg);
  env.TRANZUPI_KEY = 'k-test';
  return env;
};

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

// TranzUPI's webhook for an order, as TranzUPI sends it (form fields with the order's verify_key).
async function webhook(env, gw, oid) {
  const res = await worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
  }), env);
  return [res.status, await res.text()];
}

// The owner's browser, logged in now (a panel session lasts 12 hours at most).
const owner = (env) => loggedIn(env, 'owner', { make: !q1(env, "SELECT 1 AS x FROM admin_users WHERE name = 'owner'") });

// A player who made coin orders (packs, a second apart), whose account the owner deleted a day later,
// once the cron's last check of each had closed it (no payment yet: a DELETE waits while an order is
// open), and whose payments came after that, all at one moment (paidAt): every order an orphan.
// paid: another amount TranzUPI says was paid, by the order's place in packs. Returns the owner's
// browser too (logged in at the delete), and when the orders were closed (closedAt).
async function orphans(env, gw, name, packs, paid = {}) {
  const p = await player(env, name);
  const oids = [];
  for (const pack of packs) {
    oids.push((await post(env, p, '/v1/buy', { pack })).body.oid);
    clock.add(1000);
  }
  clock.add(DAY + MIN);
  const closedAt = Date.now();
  await sweep(env);
  assert.deepEqual(oids.map((oid) => q1(env, 'SELECT closed_at FROM pay_orders WHERE oid = ?', oid).closed_at), oids.map(() => closedAt));
  const b = await owner(env);
  const del = await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: name, op: newOp() });
  assert.deepEqual(del.body, { ok: true, again: false, deleted: true });
  clock.add(MIN);
  const paidAt = Date.now();
  for (const [i, oid] of oids.entries()) {
    gw.status[oid] = 'SUCCESS';
    if (paid[i]) gw.amounts[oid] = paid[i];
    assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
    assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state, 'orphan');
  }
  return { p, oids, paidAt, b, closedAt };
}

const mark = (b, oid, o = {}) => b.post('orders/upi_refunded', { oid, op: o.op ?? newOp(), ...(o.note === undefined ? {} : { note: o.note }) });
const utrOf = (oid) => `UTR${oid.slice(-6)}`;
const TOLD = 'Paid after this account was deleted, so no coins were added. The money is refunded to the UPI account that paid.';
const ORPHAN_TOLD = 'Paid after this account was deleted, so no coins were added. Wolf Arena sends the money back to the UPI account that paid.';

describe('REFUNDED BY UPI', () => {
  test('makes an orphan upi_refunded with who and when; HOME and ORDERS stop asking for it; the audit row; no coin moves', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      await player(env, 'Keeper');
      const { p, oids: [oid], paidAt, b, closedAt } = await orphans(env, gw, 'Gone', ['p100']);
      assert.deepEqual((await b.get('home')).body.orphans, { n: 1, inr: '100.00' });
      const ledger = q(env, 'SELECT * FROM ledger ORDER BY n');
      const accounts = q(env, 'SELECT * FROM accounts ORDER BY id');
      audit(env);

      clock.add(5 * MIN);
      const at = Date.now();
      const r = await mark(b, oid, { note: 'sent back from my UPI app' });
      assert.deepEqual([r.status, r.body], [200, { ok: true, again: false, state: 'upi_refunded', refunded_at: at, refunded_by: 'owner' }]);
      assert.deepEqual(q1(env, 'SELECT state, paid_at, utr, coins, inr, refunded_at, refunded_by FROM pay_orders WHERE oid = ?', oid), {
        state: 'upi_refunded', paid_at: paidAt, utr: utrOf(oid), coins: 100, inr: '100.00', refunded_at: at, refunded_by: 'owner',
      }, 'the payment as it came (time, UTR, amount), and who marked it when');
      // the audit row: the admin, the moment, the order, the player it was for (the name the
      // deleted account had) and the note as its reason
      assert.deepEqual(logRows(env, 'order_upi_refunded').map((x) => [x.at, x.user, x.target, x.reason, x.detail]), [[at, 'owner', oid, 'sent back from my UPI app', {
        player: p.id, name: 'Gone', inr: '100.00', coins: 100, utr: utrOf(oid), paid_at: paidAt, state: { before: 'orphan', after: 'upi_refunded' },
      }]]);
      const log = (await b.get('log', { action: 'order_upi_refunded' })).body.list;
      assert.deepEqual(log.map((x) => [x.target, x.user, x.reason, x.detail.name]), [[oid, 'owner', 'sent back from my UPI app', 'Gone']]);

      // the panel: HOME no longer asks for the money, ORDERS lists it apart, with who and when
      assert.deepEqual((await b.get('home')).body.orphans, { n: 0, inr: '0.00' });
      assert.deepEqual((await b.get('orders', { state: 'orphan' })).body.list, []);
      const row = {
        oid, pid: p.id, name: null, pack: 'p100', coins: 100, inr: '100.00', utr: utrOf(oid), created: T0, paid_at: paidAt,
        state: 'upi_refunded', refunded_at: at, refunded_by: 'owner', orphan_at: 0, return_credit: 1,
        asked_inr: '', asked_coins: 0, open: false, next_check: 0, by_hand: false, closed_at: closedAt, reason: TOLD,
        credited_by: '', settled: false, can_credit: false, adds: null, can_settle: false,
      };
      assert.deepEqual((await b.get('orders', { state: 'upi_refunded' })).body.list, [row]);
      assert.deepEqual((await b.get('orders')).body.list, [row]);
      assert.deepEqual((await b.get('orders', { q: utrOf(oid) })).body.list, [row], 'found by its UTR');
      assert.deepEqual((await b.get('user', { id: p.id })).body.orders, [row], "the deleted player's page");

      // no coin moved anywhere, and nothing counts as bought
      assert.deepEqual(q(env, 'SELECT * FROM ledger ORDER BY n'), ledger);
      assert.deepEqual(q(env, 'SELECT * FROM accounts ORDER BY id'), accounts);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('the same op again changes nothing; a later tap or another admin is told who marked it; two at once: one mark', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      const { oids: [o1, o2, o3], b } = await orphans(env, gw, 'Gone', ['p10', 'p50', 'p100']);
      const helper = await loggedIn(env, 'helper');
      const op = newOp();
      const first = await mark(b, o1, { op });
      assert.equal(first.status, 200);
      const row = q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', o1);
      clock.add(MIN);
      const again = await mark(b, o1, { op });
      assert.deepEqual([again.status, again.body], [200, { ...first.body, again: true }], 'a retry after a lost answer: the first answer, nothing done again');
      const later = await mark(helper, o1);
      assert.deepEqual([later.status, later.body], [409, {
        ok: false, err: 'state', state: 'upi_refunded', by: 'owner', at: first.body.refunded_at, msg: 'Marked REFUNDED BY UPI already (by owner).',
      }]);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', o1), row, 'marked once, by the first');
      const stale = await mark(b, o2, { op });
      assert.deepEqual([stale.status, stale.body.err], [409, 'op'], "one op is one change: another order's form must be new");
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', o2).state, 'orphan');

      // two admins at the same moment on one order: one marks it, the other is told
      const both = await Promise.all([mark(b, o2), mark(helper, o2)]);
      assert.deepEqual(both.map((x) => x.status).sort(), [200, 409]);
      const won = both.find((x) => x.status === 200).body.refunded_by;
      assert.equal(both.find((x) => x.status === 409).body.by, won);
      assert.equal(q1(env, 'SELECT refunded_by FROM pay_orders WHERE oid = ?', o2).refunded_by, won);
      // a double tap (the same op twice at once): one change, both answered
      const op3 = newOp();
      const taps = await Promise.all([mark(b, o3, { op: op3 }), mark(b, o3, { op: op3 })]);
      assert.deepEqual(taps.map((x) => x.status), [200, 200]);
      assert.deepEqual(taps.map((x) => x.body.again).sort(), [false, true]);
      assert.deepEqual(logRows(env, 'order_upi_refunded').map((x) => x.target), [o1, o2, o3], 'one audit row an order');
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('only an orphan: an order pending, expired, failed, paid or closed is refused and says why, and nothing is written', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      const b = await loggedIn(env);
      const p = await player(env, 'Here');
      const buy = async (pack = 'p10') => (await post(env, p, '/v1/buy', { pack })).body.oid;
      const old = await buy();
      const failed = await buy();
      gw.status[failed] = 'FAILURE';
      assert.equal((await get(env, p, `/v1/buy/${failed}`)).body.state, 'failed');
      const paid = await buy();
      gw.status[paid] = 'SUCCESS';
      assert.equal((await get(env, p, `/v1/buy/${paid}`)).body.state, 'paid');
      // paid less than one coin's price: closed with what was paid, no coins (MONEY_AUTO D7)
      const little = await buy();
      gw.status[little] = 'SUCCESS';
      gw.amounts[little] = '0.50';
      await get(env, p, `/v1/buy/${little}`);
      assert.ok(q1(env, 'SELECT paid_at FROM pay_orders WHERE oid = ?', little).paid_at > 0);
      clock.add(10 * MIN); // (the QRs ran out)
      const fresh = await buy();
      const orders = q(env, 'SELECT * FROM pay_orders ORDER BY oid');
      const ledger = q(env, 'SELECT * FROM ledger ORDER BY n');
      for (const [oid, state] of [[fresh, 'pending'], [old, 'expired'], [failed, 'failed'], [paid, 'paid'], [little, 'expired']]) {
        const r = await mark(b, oid);
        assert.deepEqual([r.status, r.body.err, r.body.state], [409, 'state', state], `${oid} (${state})`);
        assert.equal(r.body.msg, state === 'paid'
          ? "This order's coins were added to the player's account: do not send the money back."
          : 'Only a payment that came after its player was deleted (TO REFUND) can be marked REFUNDED BY UPI.');
      }
      assert.deepEqual(q(env, 'SELECT * FROM pay_orders ORDER BY oid'), orders, 'no order changed');
      assert.deepEqual(q(env, 'SELECT * FROM ledger ORDER BY n'), ledger);
      assert.deepEqual(logRows(env, 'order_upi_refunded'), [], 'no audit row');

      // no such order; a malformed id, op or note; not a GET; only for a logged-in admin
      const none = await mark(b, `WA${'0'.repeat(24)}`);
      assert.deepEqual([none.status, none.body], [404, { ok: false, err: 'none', msg: 'No such order.' }]);
      for (const [body, field] of [
        [{ oid: fresh.toLowerCase(), op: newOp() }, 'oid'],
        [{ oid: 42, op: newOp() }, 'oid'],
        [{ oid: fresh }, 'op'],
        [{ oid: fresh, op: 'short' }, 'op'],
        [{ oid: fresh, op: newOp(), note: 'x'.repeat(121) }, 'note'],
        [{ oid: fresh, op: newOp(), note: 'two\nlines' }, 'note'],
      ]) {
        const r = await b.post('orders/upi_refunded', body);
        assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], JSON.stringify(body));
      }
      assert.equal((await b.get('orders/upi_refunded', { oid: fresh })).status, 404, 'a GET changes nothing: no such page');
      const stranger = new Browser(env);
      assert.deepEqual([(await stranger.post('orders/upi_refunded', { oid: fresh, op: newOp() })).status], [401]);
      assert.deepEqual(q(env, 'SELECT * FROM pay_orders ORDER BY oid'), orders);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('final: the webhook, the cron and the PAY page change nothing; the phone that comes back reads it as failed, with the reason; never marked back', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      const { p, oids: [oid], b } = await orphans(env, gw, 'Gone', ['p50']);
      assert.equal((await mark(b, oid)).status, 200);
      const row = q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid);
      clock.add(MIN);
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK'], 'settled: TranzUPI stops sending it');
      await sweep(env);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid), row);

      // the same phone comes back (the same key: the same id): a new account, without those coins
      const back = await hello(env, p);
      assert.deepEqual([back.status, back.body.fresh, back.body.coins, back.body.bought], [200, true, 0, 0]);
      const s = (await get(env, p, `/v1/buy/${oid}`)).body;
      assert.deepEqual([s.state, s.reason, s.balance, s.bought], ['failed', TOLD, 0, 0], "a word every game takes as final (1.12-1.14 show an unknown one as PENDING for good)");
      assert.deepEqual((await get(env, p, '/v1/tx')).body.orders.map((o) => [o.oid, o.state, o.reason]), [[oid, 'failed', TOLD]]);
      assert.deepEqual(wallet(env, p), { coins: 0, win_coins: 0, deposit: 0 });
      assert.deepEqual(q(env, "SELECT * FROM ledger WHERE kind = 'buy'"), [], 'no buy row anywhere');
      assert.deepEqual((await b.get('home')).body.orphans, { n: 0, inr: '0.00' });

      // nothing in the panel changes it back or marks it again
      const again = await mark(b, oid);
      assert.deepEqual([again.status, again.body.state, again.body.by], [409, 'upi_refunded', 'owner']);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid), row, 'the order as the mark left it');
      audit(env);
    } finally {
      gw.restore();
    }
  });
});

describe('THE CREDIT ON RETURN', () => {
  test('the hello that makes the account again credits every orphan of its id: paid, a buy row each, BOUGHT, what was paid (D7); never one marked REFUNDED BY UPI', async () => {
    const env = freshEnv({ signup_bonus: 5, withdraw_min_bought: 0 });
    const gw = fakePay();
    try {
      const keep = await player(env, 'Keeper');
      // Rs 10 at the price, Rs 21 on the Rs 50 QR (21 coins, MONEY_AUTO D7), Rs 100 the owner refunded by UPI
      const { p, oids: [ten, fifty, hundred], paidAt, b } = await orphans(env, gw, 'Gone', ['p10', 'p50', 'p100'], { 1: '21.00' });
      assert.deepEqual(q1(env, 'SELECT coins, inr, asked_inr, asked_coins FROM pay_orders WHERE oid = ?', fifty), { coins: 21, inr: '21.00', asked_inr: '50.00', asked_coins: 50 });
      assert.equal((await mark(b, hundred)).status, 200);
      const refunded = q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', hundred);
      const n0 = q1(env, 'SELECT MAX(n) AS n FROM ledger').n;
      audit(env);

      clock.add(MIN);
      const back = await hello(env, p);
      const now = Date.now();
      assert.deepEqual([back.status, back.body.fresh, back.body.bonus, back.body.coins, back.body.bought], [200, true, 5, 36, 31], 'the welcome bonus and both orders, in the answer');
      assert.deepEqual(q(env, 'SELECT oid, state, coins, inr, paid_at, orphan_at, utr FROM pay_orders ORDER BY created'), [
        { oid: ten, state: 'paid', coins: 10, inr: '10.00', paid_at: now, orphan_at: paidAt, utr: utrOf(ten) },
        { oid: fifty, state: 'paid', coins: 21, inr: '21.00', paid_at: now, orphan_at: paidAt, utr: utrOf(fifty) },
        { oid: hundred, state: 'upi_refunded', coins: 100, inr: '100.00', paid_at: paidAt, orphan_at: 0, utr: utrOf(hundred) },
      ]);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', hundred), refunded, 'the refunded one untouched');
      // the new account's rows: its welcome bonus, then a buy row an order (the oldest first), each with the balance after it
      assert.deepEqual(q(env, 'SELECT pid, kind, d, w, ref, at, bal FROM ledger WHERE n > ? ORDER BY n', n0), [
        { pid: p.id, kind: 'bonus', d: 5, w: 0, ref: '', at: now, bal: 5 },
        { pid: p.id, kind: 'buy', d: 10, w: 0, ref: ten, at: now, bal: 15 },
        { pid: p.id, kind: 'buy', d: 21, w: 0, ref: fifty, at: now, bal: 36 },
      ]);
      assert.deepEqual(wallet(env, p), { coins: 36, win_coins: 0, deposit: 36 }, 'DEPOSIT, as any coins bought');
      assert.equal(q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id).bought_paise, 3100, 'BOUGHT: what was paid');
      assert.deepEqual(wallet(env, keep), { coins: 5, win_coins: 0, deposit: 5 }, 'nobody else got them');

      // the player: "Coins bought (UPI Rs ...)" in TRANSACTIONS; the orders paid, the refunded one failed with its reason
      const tx = (await get(env, p, '/v1/tx')).body;
      assert.deepEqual(tx.rows.slice(0, 3).map((x) => [x.d, x.reason, x.order?.state]), [
        [21, 'Coins bought (UPI ₹21.00)', 'paid'], [10, 'Coins bought (UPI ₹10.00)', 'paid'], [5, 'Welcome bonus', undefined],
      ]);
      assert.deepEqual(tx.orders.map((o) => [o.oid, o.state, o.reason]), [
        [hundred, 'failed', TOLD],
        [fifty, 'paid', 'You paid ₹21.00 instead of ₹50.00: 21 coins added for what you paid.'],
        [ten, 'paid', 'Payment received: 10 coins added.'],
      ]);
      const s = (await get(env, p, `/v1/buy/${fifty}`)).body;
      assert.deepEqual([s.state, s.coins, s.balance, s.bought], ['paid', 21, 36, 31]);
      assert.equal((await get(env, p, '/v1/me')).body.bought, 31);

      // the panel: nothing left to refund; HOME counts them on the day they were credited; ORDERS
      // shows when each payment came (orphan_at) and when it was credited (paid_at)
      const home = (await b.get('home')).body;
      assert.deepEqual([home.orphans, home.orders_today], [{ n: 0, inr: '0.00' }, { n: 2, inr: '31.00' }]);
      const rows = (await b.get('orders')).body.list;
      assert.deepEqual(rows.map((o) => [o.oid, o.name, o.state, o.paid_at, o.orphan_at]), [
        [hundred, 'Gone', 'upi_refunded', paidAt, 0], [fifty, 'Gone', 'paid', now, paidAt], [ten, 'Gone', 'paid', now, paidAt],
      ]);
      assert.equal((await b.get('user', { id: p.id })).body.account.bought_inr, '31.00');
      // too late for the mark: the panel says why
      const late = await mark(b, ten);
      assert.deepEqual([late.status, late.body.err, late.body.state, late.body.msg], [409, 'state', 'paid',
        "The player's phone came back, and this order's coins were added to its new account: do not send the money back."]);
      audit(env);

      // once: the account's next hello, TranzUPI's webhook again and the cron add nothing
      clock.add(MIN);
      const next = await hello(env, p);
      assert.deepEqual([next.body.fresh, next.body.coins, next.body.bought], [false, 36, 31]);
      assert.deepEqual(await webhook(env, gw, ten), [200, 'OK']);
      await sweep(env);
      assert.deepEqual(q(env, "SELECT ref FROM ledger WHERE kind = 'buy' ORDER BY n").map((x) => x.ref), [ten, fifty]);
      assert.deepEqual(wallet(env, p), { coins: 36, win_coins: 0, deposit: 36 });
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('once whatever races: two hellos at once make one account and credit once; the mark and the hello, in either order or at once: one wins, never both', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      // the same hello twice at the same moment (a retry, two taps): one makes the account and
      // credits; the other is refused (409 ts) and writes nothing; the game's repeat finds the account
      const t = await orphans(env, gw, 'Twice', ['p50', 'p10']);
      clock.add(MIN);
      const ts = Date.now();
      const two = await Promise.all([hello(env, t.p, { ts }), hello(env, t.p, { ts })]);
      assert.deepEqual(two.map((r) => r.status).sort(), [200, 409]);
      const made = two.find((r) => r.status === 200).body;
      assert.deepEqual([made.fresh, made.coins, made.bought], [true, 60, 60]);
      assert.equal(two.find((r) => r.status === 409).body.err, 'ts');
      const repeat = await hello(env, t.p);
      assert.deepEqual([repeat.status, repeat.body.fresh, repeat.body.coins], [200, false, 60]);
      assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' ORDER BY n"), [{ pid: t.p.id, d: 50 }, { pid: t.p.id, d: 10 }], 'one buy row an order');
      assert.equal(q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', t.p.id).bought_paise, 6000);
      audit(env);

      // the mark first, then the phone: the coins never come (the owner sends the money back)
      const m = await orphans(env, gw, 'MarkFirst', ['p10']);
      assert.equal((await mark(m.b, m.oids[0])).status, 200);
      clock.add(MIN);
      const mb = await hello(env, m.p);
      assert.deepEqual([mb.body.fresh, mb.body.coins, mb.body.bought], [true, 0, 0]);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', m.oids[0]).state, 'upi_refunded');
      // the phone first, then the mark: refused, as its coins were added
      const h = await orphans(env, gw, 'HelloFirst', ['p10']);
      clock.add(MIN);
      assert.equal((await hello(env, h.p)).body.coins, 10);
      const refused = await mark(h.b, h.oids[0]);
      assert.deepEqual([refused.status, refused.body.state], [409, 'paid']);
      assert.deepEqual(logRows(env, 'order_upi_refunded').map((x) => x.target), [m.oids[0]], 'no audit row for the refused one');
      audit(env);

      // the mark and the hello at the same moment: one of them, never both
      const x = await orphans(env, gw, 'AtOnce', ['p100']);
      clock.add(MIN);
      const [mr, hr] = await Promise.all([mark(x.b, x.oids[0]), hello(env, x.p)]);
      assert.deepEqual([hr.status, hr.body.fresh], [200, true]);
      const o = q1(env, 'SELECT state, refunded_by FROM pay_orders WHERE oid = ?', x.oids[0]);
      const buys = q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' AND ref = ?", x.oids[0]);
      if (mr.status === 200) {
        assert.deepEqual([o, hr.body.coins, buys], [{ state: 'upi_refunded', refunded_by: 'owner' }, 0, []]);
      } else {
        assert.deepEqual([mr.status, mr.body.state, o.state, hr.body.coins, buys], [409, 'paid', 'paid', 100, [{ pid: x.p.id, d: 100 }]]);
      }
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('a hello refused (the IP limit of the day, the server full) makes nothing and credits nothing; the one that makes the account does', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      const { p, oids: [oid] } = await orphans(env, gw, 'Waits', ['p10']);
      const orders = q(env, 'SELECT * FROM pay_orders ORDER BY oid');
      const ledger = q(env, 'SELECT * FROM ledger ORDER BY n');
      // its IP made the most new accounts of the day already: refused in the batch that would make it
      clock.add(MIN);
      const ipDay = ipDayOf('accounts', p.ip, Date.now());
      q(env, "INSERT INTO ip_days (h, day, n, op) VALUES (?, ?, ?, 'other') ON CONFLICT (h) DO UPDATE SET n = excluded.n", ipDay, istDay(Date.now()), NEW_ACCOUNTS_PER_IP);
      const capped = await hello(env, p);
      assert.deepEqual([capped.status, capped.body.err], [429, 'accounts']);
      // the next day, the server is full: refused before that batch
      clock.add(DAY);
      setCfg(env, 'max_accounts', q1(env, 'SELECT COUNT(*) AS n FROM accounts').n);
      const full = await hello(env, p);
      assert.deepEqual([full.status, full.body.err], [403, 'server_full']);
      assert.equal(q1(env, 'SELECT id FROM accounts WHERE id = ?', p.id), null, 'no account');
      assert.deepEqual(q(env, 'SELECT * FROM pay_orders ORDER BY oid'), orders, 'still an orphan, untouched');
      assert.deepEqual(q(env, 'SELECT * FROM ledger ORDER BY n'), ledger, 'no row');
      audit(env);
      // a place again: the hello that makes the account credits it
      setCfg(env, 'max_accounts', 1000);
      const r = await hello(env, p);
      assert.deepEqual([r.status, r.body.fresh, r.body.coins, r.body.bought], [200, true, 10, 10]);
      assert.deepEqual(q1(env, 'SELECT state, paid_at FROM pay_orders WHERE oid = ?', oid), { state: 'paid', paid_at: Date.now() });
      assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy'"), [{ pid: p.id, d: 10 }]);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('unchanged: an order of an account that had moved into the one deleted (RESTORE COINS, D14) stays an orphan when that phone comes back; one whose phone never comes back stays for the owner', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      // OldPhone orders Rs 50, then moves to NewPhone; a day later the owner deletes NewPhone; then the payment comes
      const old = await player(env, 'OldPhone');
      const oid = (await post(env, old, '/v1/buy', { pack: 'p50' })).body.oid;
      clock.add(MIN);
      const neo = await player(env, 'NewPhone');
      assert.equal((await post(env, neo, '/v1/recover', { code: old.recovery })).status, 200);
      clock.add(DAY + MIN);
      const b = await owner(env);
      assert.equal((await b.post('user/delete', { id: neo.id, reason: 'asked to', confirm: 'NewPhone', op: newOp() })).status, 200);
      clock.add(MIN);
      gw.status[oid] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state, 'orphan', 'the account it moved into is gone');
      const order = q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid);
      // NewPhone comes back: its new account is not OldPhone's, so the order is not its own
      clock.add(MIN);
      const back = await hello(env, neo);
      assert.deepEqual([back.status, back.body.fresh, back.body.coins, back.body.bought], [200, true, 0, 0]);
      // OldPhone's own account is there (moved): no account is made, nothing is credited
      assert.deepEqual([(await hello(env, old)).body.err], ['closed']);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid), order, 'still an orphan');
      assert.deepEqual(q(env, "SELECT * FROM ledger WHERE kind = 'buy'"), []);
      // the cron and the webhook leave it so: it stays for the owner to refund
      clock.add(DAY);
      await sweep(env);
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid), order);
      const b2 = await owner(env);
      assert.deepEqual((await b2.get('home')).body.orphans, { n: 1, inr: '50.00' });
      assert.equal((await mark(b2, oid)).status, 200, 'the owner refunds it');
      audit(env);
    } finally {
      gw.restore();
    }
  });
});

// The account a deleted player had: the owner deletes it once its orders are closed (a DELETE waits
// while one is open). Returns the owner's browser, logged in at the delete.
async function deleted(env, p) {
  clock.add(DAY + MIN);
  await sweep(env);
  const b = await owner(env);
  const del = await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: p.name, op: newOp() });
  assert.deepEqual(del.body, { ok: true, again: false, deleted: true });
  return b;
}

describe('THE CREDIT ON RETURN is held by the Worker variable CREDIT_ON_RETURN', () => {
  test('only "true" turns it on (any case, spaces around it); missing or any other word: off', () => {
    for (const v of ['true', 'TRUE', ' True ']) assert.equal(returnCredit({ CREDIT_ON_RETURN: v }), true, v);
    for (const v of [undefined, '', 'false', '1', 'yes', 'on', 'truee']) assert.equal(returnCredit({ CREDIT_ON_RETURN: v }), false, String(v));
    assert.equal(returnCredit(undefined), false);
  });

  test('off (the default): an orphan stays one when its phone comes back, which reads it as failed with its reason; it waits for the owner\'s refund', async () => {
    const env = freshEnv(undefined, {});
    const gw = fakePay();
    try {
      const { p, oids: [oid], b } = await orphans(env, gw, 'Gone', ['p50']);
      assert.deepEqual(q1(env, 'SELECT state, return_credit FROM pay_orders WHERE oid = ?', oid), { state: 'orphan', return_credit: 0 });
      assert.deepEqual((await b.get('orders', { state: 'orphan' })).body.list.map((o) => [o.oid, o.return_credit]), [[oid, 0]]);
      const order = q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid);
      clock.add(MIN);
      const back = await hello(env, p);
      assert.deepEqual([back.status, back.body.fresh, back.body.coins, back.body.bought], [200, true, 0, 0]);
      assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', oid), order, 'still an orphan, untouched');
      assert.deepEqual(q(env, "SELECT * FROM ledger WHERE kind = 'buy'"), []);
      const s = (await get(env, p, `/v1/buy/${oid}`)).body;
      assert.deepEqual([s.state, s.reason, s.balance, s.bought], ['failed', ORPHAN_TOLD, 0, 0], 'a word every game takes as final, never PENDING for good');
      assert.deepEqual((await get(env, p, '/v1/tx')).body.orders.map((o) => [o.oid, o.state, o.reason]), [[oid, 'failed', ORPHAN_TOLD]]);
      assert.deepEqual((await b.get('home')).body.orphans, { n: 1, inr: '50.00' }, 'still to refund');
      // the owner marks it and sends the money back
      assert.equal((await mark(b, oid)).status, 200);
      const after = (await get(env, p, `/v1/buy/${oid}`)).body;
      assert.deepEqual([after.state, after.reason], ['failed', TOLD]);
      assert.deepEqual(wallet(env, p), { coins: 0, win_coins: 0, deposit: 0 });
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('each orphan keeps the rule it was made under: one made while off never credited, even once it is on; one made while on credited by a return while it is on, not by one while it is off', async () => {
    const env = freshEnv(undefined, {});
    const gw = fakePay();
    try {
      const p = await player(env, 'Gone');
      const off = (await post(env, p, '/v1/buy', { pack: 'p50' })).body.oid;
      clock.add(1000);
      const on = (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
      const b = await deleted(env, p);
      // one payment comes while the variable is off, the other once it is on
      clock.add(MIN);
      gw.status[off] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, off), [200, 'OK']);
      env.CREDIT_ON_RETURN = 'true';
      clock.add(MIN);
      gw.status[on] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, on), [200, 'OK']);
      assert.deepEqual(q(env, 'SELECT oid, state, return_credit FROM pay_orders ORDER BY created'), [
        { oid: off, state: 'orphan', return_credit: 0 }, { oid: on, state: 'orphan', return_credit: 1 },
      ]);
      assert.deepEqual((await b.get('orders', { state: 'orphan' })).body.list.map((o) => [o.oid, o.return_credit]), [[on, 1], [off, 0]]);
      // the phone comes back while it is on: only the one made while on
      clock.add(MIN);
      const back = await hello(env, p);
      assert.deepEqual([back.status, back.body.fresh, back.body.coins, back.body.bought], [200, true, 10, 10]);
      assert.deepEqual(q(env, 'SELECT oid, state FROM pay_orders ORDER BY created'), [{ oid: off, state: 'orphan' }, { oid: on, state: 'paid' }]);
      assert.deepEqual(q(env, "SELECT pid, d, ref FROM ledger WHERE kind = 'buy'"), [{ pid: p.id, d: 10, ref: on }]);
      assert.deepEqual((await b.get('home')).body.orphans, { n: 1, inr: '50.00' }, 'the other still to refund');
      assert.deepEqual((await get(env, p, '/v1/tx')).body.orders.map((o) => [o.oid, o.state]), [[on, 'paid'], [off, 'failed']]);
      audit(env);

      // an orphan made while on, whose phone comes back once the variable is off again: not
      // credited (turning it off stops every credit on return at once); it waits for the owner
      const later = await player(env, 'Later');
      const oid = (await post(env, later, '/v1/buy', { pack: 'p100' })).body.oid;
      await deleted(env, later);
      clock.add(MIN);
      gw.status[oid] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.deepEqual(q1(env, 'SELECT state, return_credit FROM pay_orders WHERE oid = ?', oid), { state: 'orphan', return_credit: 1 });
      env.CREDIT_ON_RETURN = 'false';
      clock.add(MIN);
      const again = await hello(env, later);
      assert.deepEqual([again.status, again.body.fresh, again.body.coins, again.body.bought], [200, true, 0, 0]);
      assert.deepEqual(q1(env, 'SELECT state, return_credit FROM pay_orders WHERE oid = ?', oid), { state: 'orphan', return_credit: 1 });
      assert.deepEqual(q(env, "SELECT * FROM ledger WHERE kind = 'buy' AND ref = ?", oid), []);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('the phone makes the account again while TranzUPI is asked about the payment: the payment goes to that account (paid at the moment it was made), never left an orphan', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      const p = await player(env, 'Racer');
      const oid = (await post(env, p, '/v1/buy', { pack: 'p50' })).body.oid;
      await deleted(env, p);
      clock.add(MIN);
      const asked = Date.now();
      gw.status[oid] = 'SUCCESS';
      // TranzUPI's answer takes two seconds; meanwhile the hello makes the account (with nothing to
      // credit yet: the order is not paid when that batch runs)
      const pay = globalThis.fetch;
      let made = null;
      globalThis.fetch = async (url, init) => {
        if (String(url).endsWith('/api/check-order-status') && made === null) {
          clock.add(2000);
          const h = await hello(env, p);
          made = [h.status, h.body.fresh, h.body.coins, Date.now()];
        }
        return pay(url, init);
      };
      try {
        assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      } finally {
        globalThis.fetch = pay;
      }
      const at = asked + 2000;
      assert.deepEqual(made, [200, true, 0, at]);
      assert.deepEqual(q1(env, 'SELECT state, paid_at, orphan_at, return_credit FROM pay_orders WHERE oid = ?', oid), { state: 'paid', paid_at: at, orphan_at: 0, return_credit: 0 },
        'paid to the account there when the batch ran, in its life (paid_at: when it was made)');
      assert.deepEqual(q(env, "SELECT pid, d, at, bal FROM ledger WHERE kind = 'buy'"), [{ pid: p.id, d: 50, at, bal: 50 }]);
      assert.deepEqual(wallet(env, p), { coins: 50, win_coins: 0, deposit: 50 });
      assert.equal(q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id).bought_paise, 5000);
      assert.deepEqual((await get(env, p, `/v1/buy/${oid}`)).body.state, 'paid');
      audit(env);
    } finally {
      gw.restore();
    }
  });
});
