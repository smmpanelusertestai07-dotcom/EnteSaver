// The answers about real money, given in the panel itself (page.mjs: ui/panel.js in the document
// stand-in against the Worker's own API): I AM PAYING THIS NOW before a payout, BOUNCED when the
// bank sent one back, REFUNDED BY UPI on a payment that came after its player was deleted. Every
// answer the API can give has a button, and every row says how it ended.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { MIN, Player, T0, audit, clock, fakePay, give, hello, makeKeys, post, q1, sweep, wallet } from '../../test/helpers.mjs';
import { CLAIM_WAIT, DAY, WITHDRAW_WAIT } from '../../src/config.js';
import worker from '../../src/index.js';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(16);
});
after(() => clock.restore());

const freshEnv = (vars = {}) => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false', ...vars });
  env.TRANZUPI_KEY = 'k-test';
  return env;
};

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  return p;
}

// A player with 150 DIAMONDS who asked for 100 of them to `upi`.
async function requester(env, name, upi = 'player@testbank') {
  const p = await player(env, name);
  give(env, p, 0, 150);
  const r = await post(env, p, '/v1/withdraw', { upi, amount: 100 });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return { p, wid: r.body.wid };
}

const stateOf = (env, wid) => q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', wid).state;
// the first request of a page, and what its lines say
const wd = (page) => page.doc.querySelector('.wd');

test('every answer and every list of the API is asked for somewhere in the panel', () => {
  const at = (f) => readFileSync(new URL(f, import.meta.url), 'utf8');
  const routes = [...at('../src/app.js').matchAll(/\n {2}\['(?:GET|POST) ([a-z_/]+)'/g)].map((m) => m[1]);
  assert.ok(routes.length > 40, `the routes were read (${routes.length})`);
  const panel = at('../ui/panel.js');
  assert.deepEqual(routes.filter((r) => !panel.includes(`'${r}'`)), [], 'an API route without a button or a page');
});

describe('BOUNCED: the bank sent a payout back', () => {
  test('on a PAID request: the diamonds go back once, and the row, the lists and the player page say BOUNCED', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'BOUNCE');
    const b = await loggedIn(env);
    const page = await openPage(env, b, '#/withdrawals');
    await page.press('PAID', wd(page));
    await page.press('YES, I PAID IT');
    assert.equal(stateOf(env, wid), 'paid');
    assert.match(page.text(wd(page)), /PAID by owner/);
    assert.deepEqual(wallet(env, p), { coins: 50, win_coins: 50, deposit: 0 });
    clock.add(2 * 60 * MIN);
    await b.login(); // (a session ends after two hours without a request)

    // what happens is said before it is done; the note is the owner's own, not the player's
    await page.press('BOUNCED', wd(page));
    const says = page.text(page.sheet());
    assert.match(says, /₹100/);
    assert.match(says, /only when the bank has sent this payment back to you/);
    assert.match(says, /100 DIAMONDS go back to the player/);
    page.type('NOTE', 'account closed');
    await page.press('YES, IT CAME BACK');
    assert.ok(!page.sheet(), 'the sheet closes');
    assert.match(page.toast(), /^100 DIAMONDS went back to BOUNCE\b/);
    assert.deepEqual(wallet(env, p), { coins: 150, win_coins: 150, deposit: 0 }, 'back to DIAMONDS, once');
    assert.deepEqual(logRows(env, 'withdrawal_bounced').map((r) => [r.user, r.target, r.reason]), [['owner', wid, 'account closed']]);
    const row = page.text(wd(page));
    assert.match(row, /BOUNCED by owner/);
    assert.doesNotMatch(row, /REJECTED/, 'the owner rejected nothing');
    assert.deepEqual(page.names(wd(page)), [], 'nothing more to answer');

    // read again, by the page and on the player's own page
    for (const hash of ['#/withdrawals?state=rejected', '#/withdrawals?state=all', `#/user/${p.id}`]) {
      const again = await openPage(env, b, hash);
      if (hash.startsWith('#/user')) await again.press('WITHDRAWALS 1');
      const text = again.text(wd(again));
      assert.match(text, /BOUNCED by owner/, hash);
      assert.match(text, /Paid by owner/, hash);
      assert.doesNotMatch(text, /REJECTED/, hash);
      assert.deepEqual(again.names(wd(again)), [], hash);
    }
    audit(env);
  });

  test('another admin was first: nothing moves twice, and the row says who did it', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'TWICE');
    const b = await loggedIn(env);
    assert.equal((await b.post('withdrawals/answer', { wid, action: 'paid', note: '', op: newOp() })).status, 200);
    const page = await openPage(env, b, '#/withdrawals?state=paid');
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    assert.equal((await helper.post('withdrawals/bounced', { wid, note: '', op: newOp() })).status, 200);
    await page.press('BOUNCED', wd(page));
    await page.press('YES, IT CAME BACK');
    assert.ok(!page.sheet(), 'the sheet closes');
    assert.match(page.toast(), /BOUNCED by helper/);
    assert.match(page.text(wd(page)), /BOUNCED by helper/);
    assert.deepEqual(wallet(env, p), { coins: 150, win_coins: 150, deposit: 0 });
    audit(env);
  });

  test('a player deleted since: the sheet says why nothing can go back, and nothing changes', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'GONE');
    const b = await loggedIn(env);
    await b.post('withdrawals/answer', { wid, action: 'paid', note: '', op: newOp() });
    assert.equal((await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'GONE', op: newOp() })).status, 200);
    const page = await openPage(env, b, '#/withdrawals?state=paid');
    await page.press('BOUNCED', wd(page));
    await page.press('YES, IT CAME BACK');
    assert.match(page.text(page.sheet()), /account is gone/);
    assert.equal(stateOf(env, wid), 'paid');
  });

  test('the words that refuse an ADD of DIAMONDS name every way they do go back', async () => {
    const env = freshEnv();
    const p = await player(env, 'WORDS');
    const b = await loggedIn(env);
    const no = await b.post('user/coins', { id: p.id, action: 'add', wallet: 'winning', amount: 5, reason: 'x', op: newOp() });
    assert.equal(no.status, 400);
    for (const w of ['REJECT', 'BOUNCED', 'FORCE REFUND']) assert.ok(no.body.msg.includes(w), `${w}: ${no.body.msg}`);
    const page = await openPage(env, b, `#/user/${p.id}`);
    await page.press('ADD');
    page.choose('winning');
    page.type('AMOUNT', '5');
    page.type('REASON', 'x');
    await page.press('REVIEW');
    const said = page.text(page.sheet());
    for (const w of ['REJECT', 'BOUNCED', 'FORCE REFUND']) assert.ok(said.includes(w), `${w}: ${said}`);
  });
});

describe('I AM PAYING THIS NOW', () => {
  test('with the automatic return on: no UPI id and no PAID before it, both after it; then PAID', async () => {
    const env = freshEnv({ WITHDRAW_AUTO_RETURN: 'true' });
    const { wid } = await requester(env, 'AUTO', 'auto@testbank');
    const b = await loggedIn(env);
    const page = await openPage(env, b, '#/withdrawals');
    const before = page.text(wd(page));
    assert.doesNotMatch(before, /null|undefined|testbank/);
    assert.deepEqual(page.names(wd(page)), ['REJECT', 'I AM PAYING THIS NOW']);

    await page.press('I AM PAYING THIS NOW', wd(page));
    const says = page.text(page.sheet());
    assert.match(says, /₹100/);
    assert.match(says, /Press YES before you pay/);
    assert.doesNotMatch(says, /null|undefined/);
    await page.press('YES, I AM PAYING IT');
    assert.ok(!page.sheet(), 'the sheet closes');
    assert.match(page.toast(), /auto@testbank/);
    assert.deepEqual(q1(env, 'SELECT claimed_by, claimed_at FROM withdrawals WHERE wid = ?', wid), { claimed_by: 'owner', claimed_at: T0 });
    const held = page.text(wd(page));
    assert.match(held, /auto@ testbank/); // (drawn in two pieces: a long one breaks after its "@")
    assert.match(held, /You are paying this/);
    assert.deepEqual(page.names(wd(page)), ['REJECT', 'PAID']);

    // the page loaded again says the same, and PAID ends it
    const again = await openPage(env, b, '#/withdrawals');
    assert.match(again.text(wd(again)), /You are paying this/);
    await again.press('PAID', wd(again));
    await again.press('YES, I PAID IT');
    assert.equal(stateOf(env, wid), 'paid');
    assert.match(again.text(wd(again)), /PAID by owner/);
  });

  test('the other admins see who is paying and have nothing to press, until the claim is a day old', async () => {
    const env = freshEnv();
    const { wid } = await requester(env, 'SHARED');
    const b = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    const stale = await openPage(env, b, '#/withdrawals');
    assert.deepEqual(stale.names(wd(stale)), ['REJECT', 'PAID', 'I AM PAYING THIS NOW']);
    assert.equal((await helper.post('withdrawals/claim', { wid, op: newOp() })).status, 200);

    // a page from before the claim: the answer says who is paying, and so does the row then
    await stale.press('PAID', wd(stale));
    await stale.press('YES, I PAID IT');
    assert.ok(!stale.sheet(), 'the sheet closes');
    assert.match(stale.toast(), /helper is paying this request/);
    assert.match(stale.text(wd(stale)), /helper is paying this/);
    assert.deepEqual(stale.names(wd(stale)), []);
    assert.equal(stateOf(env, wid), 'requested');

    const page = await openPage(env, b, '#/withdrawals');
    assert.match(page.text(wd(page)), /helper is paying this/);
    assert.deepEqual(page.names(wd(page)), []);
    clock.add(CLAIM_WAIT - MIN);
    await b.login();
    const still = await openPage(env, b, '#/withdrawals');
    assert.match(still.text(wd(still)), /helper is paying this/, 'a minute before the day is over');
    assert.deepEqual(still.names(wd(still)), []);
    clock.add(2 * MIN);
    const later = await openPage(env, b, '#/withdrawals');
    assert.doesNotMatch(later.text(wd(later)), /helper is paying this/);
    assert.deepEqual(later.names(wd(later)), ['REJECT', 'PAID', 'I AM PAYING THIS NOW']);
  });

  test('a request that ended by itself says so, and never "REJECTED by SERVER"', async () => {
    const env = freshEnv({ WITHDRAW_AUTO_RETURN: 'true' });
    const one = await requester(env, 'LATE');
    clock.add(MIN);
    const two = await requester(env, 'CANCEL');
    assert.equal((await post(env, two.p, '/v1/withdraw/cancel', { wid: two.wid })).status, 200);
    const b = await loggedIn(env);
    const stale = await openPage(env, b, '#/withdrawals'); // (LATE still waits here)
    clock.set(T0 + WITHDRAW_WAIT + MIN);
    await sweep(env);
    await b.login();
    await stale.press('I AM PAYING THIS NOW', wd(stale));
    await stale.press('YES, I AM PAYING IT');
    assert.match(stale.toast(), /Do not pay it/);
    assert.match(stale.text(wd(stale)), /NOT PAID IN TIME/);
    assert.deepEqual(stale.names(wd(stale)), []);

    const page = await openPage(env, b, '#/withdrawals?state=rejected');
    const rows = Object.fromEntries(page.doc.querySelectorAll('.wd').map((el) => [page.text(el).includes('LATE') ? 'late' : 'cancel', page.text(el)]));
    assert.match(rows.late, /NOT PAID IN TIME/);
    assert.match(rows.cancel, /CANCELLED/);
    for (const t of Object.values(rows)) assert.doesNotMatch(t, /REJECTED|SERVER|PLAYER/);
    assert.equal(stateOf(env, one.wid), 'rejected');
  });
});

// TranzUPI's webhook for an order, as TranzUPI sends it.
async function webhook(env, gw, oid) {
  const res = await worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
  }), env);
  assert.equal(res.status, 200);
}

describe('REFUNDED BY UPI', () => {
  test('a payment for a deleted player: marked before it is sent back, then gone from HOME and never asked for again', async () => {
    const env = freshEnv();
    const gw = fakePay();
    try {
      const p = await player(env, 'Deva');
      const { oid } = (await post(env, p, '/v1/buy', { pack: 'p10' })).body;
      clock.add(DAY + MIN);
      await sweep(env);
      const b = await loggedIn(env);
      assert.equal((await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'Deva', op: newOp() })).status, 200);
      gw.status[oid] = 'SUCCESS';
      await webhook(env, gw, oid);
      assert.match((await openPage(env, b, '#/home')).text(), /PAYMENTS TO REFUND/);

      const page = await openPage(env, b, '#/tx?tab=orders&state=orphan');
      const stale = await openPage(env, b, '#/tx?tab=orders&state=orphan');
      await page.press('REFUNDED BY UPI');
      const says = page.text(page.sheet());
      assert.match(says, /₹10/);
      assert.match(says, new RegExp(oid));
      assert.match(says, /Press YES first, then send the money back/);
      assert.match(says, /cannot be undone/);
      page.type('NOTE', 'from my UPI app');
      await page.press('YES, I WILL SEND IT BACK');
      assert.ok(!page.sheet(), 'the sheet closes');
      assert.match(page.toast(), /Now send ₹10 back by UPI/);
      assert.deepEqual(q1(env, 'SELECT state, refunded_by FROM pay_orders WHERE oid = ?', oid), { state: 'upi_refunded', refunded_by: 'owner' });
      assert.deepEqual(logRows(env, 'order_upi_refunded').map((r) => [r.target, r.reason]), [[oid, 'from my UPI app']]);
      assert.match(page.text(), /NOTHING TO REFUND/, 'the list is read again');
      assert.doesNotMatch((await openPage(env, b, '#/home')).text(), /PAYMENTS TO REFUND/);

      // a page from before: told who marked it, and nothing is marked twice
      await stale.press('REFUNDED BY UPI');
      await stale.press('YES, I WILL SEND IT BACK');
      assert.match(stale.toast(), /REFUNDED BY UPI already/);
      assert.equal(logRows(env, 'order_upi_refunded').length, 1);

      // the orders say so, with who and when; it has its own filter
      for (const hash of ['#/tx?tab=orders', '#/tx?tab=orders&state=upi_refunded']) {
        const list = await openPage(env, b, hash);
        assert.match(list.text(list.doc.querySelector('.orow')), /REFUNDED BY UPI by owner/i, hash);
        assert.ok(!list.names().includes('REFUNDED BY UPI'), hash);
      }
    } finally {
      gw.restore();
    }
  });
});
