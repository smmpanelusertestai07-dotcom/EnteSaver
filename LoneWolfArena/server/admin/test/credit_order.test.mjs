// CREDIT THIS ORDER (money v3 B4, admin/src/books.js creditOrder): the owner credits a coin order he
// saw paid that no automatic check will credit (one made before ORDERS_WATCHED_FROM, which he settles
// by hand, or one whose checks ended unpaid). It credits exactly once and closes the order: a SUCCESS
// webhook that comes later adds nothing, an order a webhook credited first makes the button refuse,
// and a double click (the same op, or two admins at once) credits once. Each refusal says why in plain
// words. Every test ends with the money audit (balances = ledger, BOUGHT = tools/fill_bought.sql).
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, ORDERS_WATCHED_FROM } from '../../src/config.js';
import worker from '../../src/index.js';
import { BOUGHT_SQL, MIN, Player, T0, audit, clock, fakePay, hello, legacyGift, makeKeys, post, q, q1, wallet } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());

let ips = 0;
async function setup(name) {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, withdraw_min_bought: 0 });
  env.TRANZUPI_KEY = 'k-test';
  const gw = fakePay();
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  assert.equal((await hello(env, p)).status, 200);
  const owner = await loggedIn(env, 'owner');
  return { env, gw, p, owner };
}

// A coin order of p (pack p10: 10 coins for Rs 10) made with BUY, then made one the owner settles by
// hand: made before ORDERS_WATCHED_FROM, failed (as TranzUPI said for the old orders).
async function oldOrder(env, p, pack = 'p10') {
  const r = await post(env, p, '/v1/buy', { pack });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  const made = ORDERS_WATCHED_FROM - DAY;
  q(env, "UPDATE pay_orders SET created = ?, expires = ?, state = 'failed', failed_at = ?, next_check = 0 WHERE oid = ?", made, made + 3 * MIN, made + MIN, r.body.oid);
  q(env, 'UPDATE accounts SET created = ? WHERE id = ?', made - DAY, p.id);
  return r.body.oid;
}

// TranzUPI's webhook for an order, as TranzUPI sends it.
async function webhook(env, gw, oid) {
  gw.status[oid] = 'SUCCESS';
  const res = await worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
  }), env);
  return res.status;
}

const order = (env, oid) => q1(env, 'SELECT state, paid_at, closed_at, credited_by, utr, next_check FROM pay_orders WHERE oid = ?', oid);
const addOf = (owner, p, amount, reason = 'goodwill') => owner.post('user/coins', { id: p.id, action: 'add', wallet: 'deposit', amount, reason, op: newOp() });
const bought = (env, p) => q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id).bought_paise;
const buyRows = (env, oid) => q(env, "SELECT pid, d, pd, kind, ref FROM ledger WHERE kind = 'buy' AND ref = ?", oid);
const boughtDrift = (env) => q(env, BOUGHT_SQL).filter((r) => r.have !== r.want);

describe('CREDIT THIS ORDER', () => {
  test('credits an old order once and closes it; a SUCCESS webhook after it adds nothing', async () => {
    const { env, gw, p, owner } = await setup('Asha');
    try {
      const oid = await oldOrder(env, p);
      let list = (await owner.get('orders', { q: oid })).body.list;
      assert.deepEqual([list[0].by_hand, list[0].can_credit, list[0].credited_by], [true, true, '']);
      clock.add(MIN);
      const op = newOp();
      const r = await owner.post('orders/credit', { oid, note: 'Paid: seen in the payment dashboard', utr: 'UTR987654', op });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.deepEqual(r.body, { ok: true, again: false, state: 'paid', coins: 10, to: p.id, to_name: q1(env, 'SELECT name FROM accounts WHERE id = ?', p.id).name, credited_by: 'owner' });
      const now = Date.now();
      assert.deepEqual(order(env, oid), { state: 'paid', paid_at: now, closed_at: now, credited_by: 'owner', utr: 'UTR987654', next_check: 0 });
      assert.equal(wallet(env, p).deposit, 10);
      assert.equal(bought(env, p), 1000, 'its price counts toward BOUGHT');
      assert.deepEqual(buyRows(env, oid), [{ pid: p.id, d: 10, pd: 0, kind: 'buy', ref: oid }]);
      const log = logRows(env, 'order_credit');
      assert.equal(log.length, 1);
      assert.deepEqual([log[0].user, log[0].target, log[0].reason], ['owner', oid, 'Paid: seen in the payment dashboard']);
      assert.deepEqual([log[0].detail.to, log[0].detail.coins, log[0].detail.utr, log[0].detail.state], [p.id, 10, 'UTR987654', { before: 'failed', after: 'paid' }]);
      list = (await owner.get('orders', { q: oid })).body.list;
      assert.deepEqual([list[0].state, list[0].by_hand, list[0].can_credit, list[0].credited_by], ['paid', false, false, 'owner']);
      // the late webhook: taken, nothing added
      assert.equal(await webhook(env, gw, oid), 200);
      assert.equal(wallet(env, p).deposit, 10, 'credited once');
      assert.equal(bought(env, p), 1000);
      assert.equal(buyRows(env, oid).length, 1);
      assert.equal(order(env, oid).credited_by, 'owner');
      // the same op again (a double tap): nothing more
      const again = await owner.post('orders/credit', { oid, note: 'Paid: seen in the payment dashboard', utr: 'UTR987654', op });
      assert.deepEqual([again.status, again.body.again, again.body.state], [200, true, 'paid']);
      assert.equal(wallet(env, p).deposit, 10);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('an order a webhook credited first: the button refuses (409 "state", why "paid"), nothing added', async () => {
    const { env, gw, p, owner } = await setup('Zed');
    try {
      const oid = await oldOrder(env, p);
      assert.equal(await webhook(env, gw, oid), 200);
      assert.equal(wallet(env, p).deposit, 10);
      const r = await owner.post('orders/credit', { oid, note: 'The player sent his bank message', op: newOp() });
      assert.deepEqual([r.status, r.body.err, r.body.why, r.body.state], [409, 'state', 'paid', 'paid']);
      assert.match(r.body.msg, /added already/);
      assert.equal(wallet(env, p).deposit, 10, 'credited once');
      assert.deepEqual(logRows(env, 'order_credit'), []);
      assert.equal(order(env, oid).credited_by, '');
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('a double click by two admins at once credits once; the other gets why "paid" with who did it', async () => {
    const { env, gw, p, owner } = await setup('Ravi');
    try {
      const oid = await oldOrder(env, p);
      const helper = await loggedIn(env, 'helper');
      const out = await Promise.all([owner, helper].map((b) => b.post('orders/credit', { oid, note: 'Paid, checked', op: newOp() })));
      const won = out.filter((r) => r.status === 200);
      const lost = out.filter((r) => r.status === 409);
      assert.equal(won.length, 1);
      assert.equal(lost.length, 1);
      assert.deepEqual([lost[0].body.why, lost[0].body.by], ['paid', won[0].body.credited_by]);
      assert.match(lost[0].body.msg, /Credited by hand already/);
      assert.equal(wallet(env, p).deposit, 10);
      assert.equal(logRows(env, 'order_credit').length, 1);
      // and a webhook racing a click: whichever is first, once
      const oid2 = await oldOrder(env, p);
      const [click, hook] = await Promise.all([owner.post('orders/credit', { oid: oid2, note: 'Paid', op: newOp() }), webhook(env, gw, oid2)]);
      assert.equal(hook, 200);
      assert.ok([200, 409].includes(click.status));
      assert.equal(wallet(env, p).deposit, 20, 'each order credited once');
      assert.equal(buyRows(env, oid2).length, 1);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('the refusals say why: still checked (open), orphan, less than a coin, the account gone; a closed watched order can be credited', async () => {
    const { env, gw, p, owner } = await setup('Mira');
    try {
      const credit = (oid) => owner.post('orders/credit', { oid, note: 'Paid', op: newOp() });
      // made now: the cron still checks it
      const open = (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
      let r = await credit(open);
      assert.deepEqual([r.status, r.body.why, r.body.state], [409, 'open', 'pending']);
      assert.ok(r.body.until > Date.now());
      assert.match(r.body.msg, /still checks this order/);
      assert.equal((await owner.get('orders', { q: open })).body.list[0].can_credit, false);
      // its checks ended unpaid (closed): now the owner may credit it
      q(env, 'UPDATE pay_orders SET closed_at = ?, next_check = 0 WHERE oid = ?', Date.now(), open);
      assert.equal((await owner.get('orders', { q: open })).body.list[0].can_credit, true);
      r = await credit(open);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.equal(order(env, open).closed_at < Date.now() + 1, true);
      // an orphan: paid after its player was deleted
      const orphan = await oldOrder(env, p);
      q(env, "UPDATE pay_orders SET state = 'orphan', paid_at = ? WHERE oid = ?", Date.now(), orphan);
      r = await credit(orphan);
      assert.deepEqual([r.status, r.body.why], [409, 'orphan']);
      // less than one coin's price was paid: closed without coins, paid_at kept
      const less = await oldOrder(env, p);
      q(env, 'UPDATE pay_orders SET paid_at = ?, closed_at = ? WHERE oid = ?', Date.now(), Date.now(), less);
      r = await credit(less);
      assert.deepEqual([r.status, r.body.why], [409, 'less']);
      // the player's account is gone
      const gone = await oldOrder(env, p);
      q(env, 'UPDATE pay_orders SET pid = ? WHERE oid = ?', 'f'.repeat(32), gone);
      r = await credit(gone);
      assert.deepEqual([r.status, r.body.why], [409, 'gone']);
      // no such order; a note is needed; a bad UTR
      assert.equal((await owner.post('orders/credit', { oid: 'WA' + '0'.repeat(24), note: 'x', op: newOp() })).status, 404);
      assert.equal((await owner.post('orders/credit', { oid: gone, note: '', op: newOp() })).body.field, 'note');
      assert.equal((await owner.post('orders/credit', { oid: gone, note: 'x', utr: 'no spaces!', op: newOp() })).body.field, 'utr');
      assert.equal(wallet(env, p).deposit, 10, 'only the closed watched order was credited');
      assert.equal(logRows(env, 'order_credit').length, 1);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test("its coins count toward the panel's daily limit of added COINS (ADMIN_MINT_DAY_MAX, admin/src/mint.js)", async () => {
    const { env, gw, p, owner } = await setup('Dev');
    try {
      env.ADMIN_MINT_DAY_MAX = '15';
      const [one, two] = [await oldOrder(env, p), await oldOrder(env, p)];
      const credit = (oid) => owner.post('orders/credit', { oid, note: 'Paid: seen in the payment dashboard', op: newOp() });
      assert.equal((await credit(one)).status, 200);
      const r = await credit(two);
      assert.deepEqual([r.status, r.body.err, r.body.why, r.body.limit, r.body.used, r.body.left], [409, 'mint', 'mint', 15, 10, 5]);
      assert.deepEqual([order(env, two).state, order(env, two).credited_by], ['failed', ''], 'nothing changed');
      assert.equal(wallet(env, p).deposit, 10);
      // ... and so do ADDs: 5 left
      const add = (amount) => owner.post('user/coins', { id: p.id, action: 'add', wallet: 'deposit', amount, reason: 'goodwill', op: newOp() });
      assert.equal((await add(6)).status, 409);
      assert.equal((await add(5)).status, 200);
      // a day later the order can be credited (the ADD since it was made seen: it was not for it)
      clock.add(DAY);
      await owner.login();
      const seenAdd = await owner.post('orders/credit', { oid: two, note: 'Paid: seen in the payment dashboard', adds: 1, op: newOp() });
      assert.equal(seenAdd.status, 200, JSON.stringify(seenAdd.body));
      assert.equal(wallet(env, p).deposit, 25);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });
});

describe('an order settled with an ADD before CREDIT THIS ORDER (review: never credited a second time)', () => {
  test('the list shows the ADD; CREDIT refuses until it is seen (409 "adds"); SETTLED WITH ADD closes it with no coins; a late webhook and CREDIT then add nothing', async () => {
    const { env, gw, p, owner } = await setup('Kiran');
    try {
      const oid = await oldOrder(env, p);
      clock.add(MIN);
      // the owner settles it the money v2 way: an ADD of the pack's coins
      assert.equal((await addOf(owner, p, 10, 'Order paid on 3 Dec, QR failed')).status, 200);
      const before = wallet(env, p).deposit;
      assert.equal(before, 10);
      let row = (await owner.get('orders', { q: oid })).body.list[0];
      assert.deepEqual([row.can_credit, row.can_settle, row.settled, row.adds.n], [true, true, false, 1]);
      assert.deepEqual(row.adds.list, [{ at: Date.now(), coins: 10, note: 'Order paid on 3 Dec, QR failed', by: 'owner' }]);
      // CREDIT THIS ORDER as the page offered it before the ADD: refused, the ADD listed
      clock.add(MIN);
      let r = await owner.post('orders/credit', { oid, note: 'Seen paid in the dashboard', op: newOp() });
      assert.deepEqual([r.status, r.body.err, r.body.why, r.body.adds.n], [409, 'adds', 'adds', 1]);
      assert.match(r.body.msg, /settled already: close it with SETTLED WITH ADD, never credit it/);
      assert.deepEqual([order(env, oid).state, wallet(env, p).deposit, logRows(env, 'order_credit').length], ['failed', before, 0], 'nothing changed');
      // SETTLED WITH ADD: paid and closed, no coins, no buy row; its price counts toward BOUGHT
      const op = newOp();
      r = await owner.post('orders/settled', { oid, note: 'The ADD of 3 Dec', op });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.deepEqual(r.body, { ok: true, again: false, state: 'paid', settled: true, by: 'owner' });
      const now = Date.now();
      assert.deepEqual(order(env, oid), { state: 'paid', paid_at: now, closed_at: now, credited_by: 'owner', utr: '', next_check: 0 });
      assert.equal(q1(env, 'SELECT settled FROM pay_orders WHERE oid = ?', oid).settled, 1);
      assert.equal(wallet(env, p).deposit, before, 'no coins now: the ADD gave them');
      assert.deepEqual(buyRows(env, oid), []);
      assert.equal(bought(env, p), 1000, 'the player did pay: BOUGHT counts it');
      const log = logRows(env, 'order_settled');
      assert.deepEqual([log.length, log[0].target, log[0].reason, log[0].detail.adds, log[0].detail.state], [1, oid, 'The ADD of 3 Dec', 1, { before: 'failed', after: 'paid' }]);
      row = (await owner.get('orders', { q: oid })).body.list[0];
      assert.deepEqual([row.state, row.settled, row.credited_by, row.can_credit, row.can_settle, row.adds], ['paid', true, 'owner', false, false, null]);
      // the same op again: nothing more
      const again = await owner.post('orders/settled', { oid, note: 'The ADD of 3 Dec', op });
      assert.deepEqual([again.status, again.body.again], [200, true]);
      // a late SUCCESS webhook: taken, nothing added
      assert.equal(await webhook(env, gw, oid), 200);
      assert.equal(wallet(env, p).deposit, before);
      assert.deepEqual(buyRows(env, oid), []);
      // CREDIT THIS ORDER now: refused, why "paid", in words that say how it was closed
      r = await owner.post('orders/credit', { oid, note: 'Seen paid', adds: 1, op: newOp() });
      assert.deepEqual([r.status, r.body.why, r.body.by], [409, 'paid', 'owner']);
      assert.match(r.body.msg, /settled with an ADD already/);
      assert.equal(wallet(env, p).deposit, before);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('an ADD not for this order: CREDIT goes through once it is seen (adds = 1); an ADD made after the page loaded refuses again; an ADD on the account it moved to counts', async () => {
    const { env, gw, p, owner } = await setup('Leela');
    try {
      const oid = await oldOrder(env, p);
      clock.add(MIN);
      assert.equal((await addOf(owner, p, 3, 'Goodwill for a lost match')).status, 200);
      const seen = (await owner.get('orders', { q: oid })).body.list[0].adds;
      assert.equal(seen.n, 1);
      // another ADD lands before the click: the count the admin saw is old
      clock.add(MIN);
      assert.equal((await addOf(owner, p, 2, 'Goodwill again')).status, 200);
      let r = await owner.post('orders/credit', { oid, note: 'Paid: the dashboard says SUCCESS', adds: seen.n, op: newOp() });
      assert.deepEqual([r.status, r.body.err, r.body.adds.n, r.body.adds.list.map((a) => a.coins)], [409, 'adds', 2, [2, 3]]);
      assert.equal(order(env, oid).state, 'failed');
      r = await owner.post('orders/credit', { oid, note: 'Paid: the dashboard says SUCCESS', adds: 2, op: newOp() });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.equal(wallet(env, p).deposit, 15, '3 + 2 by hand, 10 for the order');
      assert.equal(logRows(env, 'order_credit')[0].detail.adds, 2, 'the audit row keeps how many ADDs the admin saw');
      // an ADD on the account the player moved to (RESTORE COINS) counts for the old account's order
      const oid2 = await oldOrder(env, p);
      const next = 'e'.repeat(32);
      q(env, "INSERT INTO accounts (id, name, pk, created, coins, op) SELECT ?, 'Leela2', 'pk2', ?, 0, 'opx' FROM accounts WHERE id = ?", next, Date.now(), p.id);
      q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, 0, 'recover_in', ?, ?, 0)", next, p.id, Date.now());
      // (its BOUGHT as a restore leaves it: the paid orders of the account it came from)
      q(env, 'UPDATE accounts SET bought_paise = ? WHERE id = ?', q(env, BOUGHT_SQL).find((x) => x.id === next).want, next);
      clock.add(MIN);
      q(env, 'UPDATE accounts SET coins = coins + 10 WHERE id = ?', next);
      q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal, note) VALUES (?, 10, 'admin', '', ?, 10, 'Old order paid')", next, Date.now());
      const row = (await owner.get('orders', { q: oid2 })).body.list[0];
      // (its order is as old as the first one: the two goodwill ADDs count for it too, newest first)
      assert.deepEqual(row.adds.list.map((a) => [a.coins, a.note, a.by]), [[10, 'Old order paid', ''], [2, 'Goodwill again', 'owner'], [3, 'Goodwill for a lost match', 'owner']]);
      assert.equal(row.adds.n, 3);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('a gift given back to the player since the order is no ADD: the list shows none, SETTLED WITH ADD refuses, CREDIT goes through', async () => {
    const { env, gw, p, owner } = await setup('Nisha');
    try {
      const oid = await oldOrder(env, p);
      const friend = new Player('Bala', { ip: '198.51.100.201' });
      assert.equal((await hello(env, friend)).status, 200);
      assert.equal((await addOf(owner, p, 6, 'an ADD from before the order')).status, 200);
      q(env, "UPDATE ledger SET at = ? WHERE pid = ? AND kind = 'admin'", ORDERS_WATCHED_FROM - 2 * DAY, p.id);
      const gop = newOp();
      legacyGift(env, p, friend, 6, gop);
      clock.add(MIN);
      const back = await owner.post('gifts/back', { pid: p.id, gop, amount: 6, reason: 'sent to the wrong friend', confirm: 'Bala', op: newOp() });
      assert.equal(back.status, 200, JSON.stringify(back.body));
      assert.deepEqual(q(env, "SELECT d, note FROM ledger WHERE pid = ? AND kind = 'admin' ORDER BY n DESC LIMIT 1", p.id), [{ d: 6, note: 'sent to the wrong friend' }]);
      const row = (await owner.get('orders', { q: oid })).body.list[0];
      assert.deepEqual([row.can_credit, row.can_settle, row.adds], [true, false, { n: 0, list: [] }], 'his own coins came back: nothing was added');
      let r = await owner.post('orders/settled', { oid, note: 'Settled with an ADD', op: newOp() });
      assert.deepEqual([r.status, r.body.err, r.body.why], [409, 'state', 'no_adds']);
      assert.equal(order(env, oid).state, 'failed', 'still an order that can be credited');
      r = await owner.post('orders/credit', { oid, note: 'Paid: the dashboard says SUCCESS', op: newOp() });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.equal(wallet(env, p).deposit, 16, 'his 6 coins and the 10 he paid for');
      // a real ADD beside a gift given back counts alone
      const oid2 = await oldOrder(env, p);
      assert.equal((await addOf(owner, p, 3, 'for the old order')).status, 200);
      const two = (await owner.get('orders', { q: oid2 })).body.list[0];
      assert.deepEqual([two.can_settle, two.adds.n, two.adds.list.map((a) => a.note)], [true, 1, ['for the old order']]);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('a UTR already on another order: refused (409 "utr" naming that order), nothing credited; one payment credits one order', async () => {
    const { env, gw, p, owner } = await setup('Omar');
    try {
      const [one, two] = [await oldOrder(env, p), await oldOrder(env, p)];
      const credit = (oid, utr, by = owner) => by.post('orders/credit', { oid, note: 'The player sent his bank message', utr, op: newOp() });
      assert.equal((await credit(one, 'UTR4455667788')).status, 200);
      // the next day another admin types the same UTR for the second order
      clock.add(DAY);
      const helper = await loggedIn(env, 'helper');
      let r = await credit(two, 'UTR4455667788', helper);
      assert.deepEqual([r.status, r.body.err, r.body.why, r.body.field, r.body.oid], [409, 'utr', 'utr', 'utr', one]);
      assert.match(r.body.msg, new RegExp(`on order ${one} already`));
      assert.deepEqual([order(env, two).state, order(env, two).utr, wallet(env, p).deposit], ['failed', '', 10], 'nothing changed');
      // a UTR the payment service stored on an order it credited counts too
      const three = await oldOrder(env, p);
      assert.equal(await webhook(env, gw, three), 200);
      const stored = order(env, three).utr;
      assert.ok(stored.length >= 6, 'the webhook stored a UTR');
      r = await credit(two, stored, helper);
      assert.deepEqual([r.status, r.body.err, r.body.oid], [409, 'utr', three]);
      // with a UTR of its own (or none), the second order is credited
      r = await credit(two, 'UTR9988776655', helper);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.equal(logRows(env, 'order_credit').length, 2);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });

  test('SETTLED WITH ADD refuses an order with no ADD since it was made (why "no_adds"), one still checked (why "open"), and one already credited (why "paid")', async () => {
    const { env, gw, p, owner } = await setup('Tara');
    try {
      const settle = (oid) => owner.post('orders/settled', { oid, note: 'Settled with an ADD', op: newOp() });
      const old = await oldOrder(env, p);
      let r = await settle(old);
      assert.deepEqual([r.status, r.body.err, r.body.why], [409, 'state', 'no_adds']);
      assert.equal((await owner.get('orders', { q: old })).body.list[0].can_settle, false);
      const open = (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
      clock.add(MIN);
      assert.equal((await addOf(owner, p, 1, 'goodwill')).status, 200);
      r = await settle(open);
      assert.deepEqual([r.status, r.body.why], [409, 'open']);
      assert.equal(await webhook(env, gw, old), 200);
      r = await settle(old);
      assert.deepEqual([r.status, r.body.why], [409, 'paid']);
      assert.equal((await owner.post('orders/settled', { oid: old, note: '', op: newOp() })).body.field, 'note');
      assert.equal((await owner.post('orders/settled', { oid: 'WA' + '0'.repeat(24), note: 'x', op: newOp() })).status, 404);
      assert.deepEqual(logRows(env, 'order_settled'), []);
      audit(env);
      assert.deepEqual(boughtDrift(env), []);
    } finally {
      gw.restore();
    }
  });
});

test("HOME: PAID TODAY is the money that came in today; an old order closed by hand today is named beside it", async () => {
  const { env, gw, p, owner } = await setup('Income');
  try {
    // one order paid today, one of long ago credited by hand today and one settled with an ADD
    const [today, old1, old2] = [(await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid, await oldOrder(env, p), await oldOrder(env, p)];
    clock.add(MIN);
    assert.equal(await webhook(env, gw, today), 200);
    assert.equal((await owner.post('orders/credit', { oid: old1, note: 'seen paid in October', utr: 'UTR111111', adds: 0, op: newOp() })).status, 200);
    let home = (await owner.get('home')).body;
    assert.deepEqual([home.orders_today, home.by_hand_today], [{ n: 1, inr: '10.00' }, { n: 1, inr: '10.00' }]);
    assert.equal((await addOf(owner, p, 10, 'his old order')).status, 200);
    assert.equal((await owner.post('orders/settled', { oid: old2, note: 'the ADD of today', op: newOp() })).status, 200);
    home = (await owner.get('home')).body;
    assert.deepEqual([home.orders_today, home.by_hand_today], [{ n: 1, inr: '10.00' }, { n: 2, inr: '20.00' }]);
    const tile = (page) => page.text([...page.doc.querySelectorAll('.stat')].find((x) => page.text(x).startsWith('PAID TODAY')));
    assert.equal(tile(await openPage(env, owner, '#/home')), 'PAID TODAY ₹10 1 coin order. Not counted: 2 old ones closed by hand (₹20)');
    // the next day neither counts
    clock.add(DAY);
    await owner.login();
    home = (await owner.get('home')).body;
    assert.deepEqual([home.orders_today, home.by_hand_today], [{ n: 0, inr: '0.00' }, { n: 0, inr: '0.00' }]);
    assert.equal(tile(await openPage(env, owner, '#/home')), 'PAID TODAY ₹0 0 coin orders');
    audit(env);
  } finally {
    gw.restore();
  }
});
