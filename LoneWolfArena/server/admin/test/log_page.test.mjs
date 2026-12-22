// The AUDIT LOG as its reader sees it (page.mjs: ui/panel.js against the Worker's own API): every
// action the server writes down has its words, its picture and its place in the filter, and every row
// about real money says in plain words what was done, to whom, with which payment.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { after, before, test } from 'node:test';
import { MIN, Player, T0, audit, clock, fakePay, give, hello, makeKeys, post, q, q1, sweep } from '../../test/helpers.mjs';
import { DAY, ORDERS_WATCHED_FROM } from '../../src/config.js';
import worker from '../../src/index.js';
import { adminEnv, loggedIn, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const at = (f) => readFileSync(new URL(f, import.meta.url), 'utf8');
const panel = at('../ui/panel.js');
// the keys of one of the panel's tables: `const NAME = [` ['key', ...] or `const NAME = {` key: ...
const keysOf = (name) => {
  const text = new RegExp(`\\n {2}const ${name} = [[{]\\n([\\s\\S]*?)\\n {2}[\\]}];`).exec(panel)[1];
  return [...text.matchAll(/^ {4}(?:\['([a-z_]+)'|([a-z_]+):)/gm)].map((m) => m[1] ?? m[2]);
};

test('every action the server writes into the audit log has its words, its picture and its filter', () => {
  const src = readdirSync(new URL('../src/', import.meta.url)).map((f) => at(`../src/${f}`)).join('\n');
  const written = new Set([
    ...[...src.matchAll(/\bop, tok, '([a-z_]+)'/g)].map((m) => m[1]),
    ...[...src.matchAll(/SELECT \?\d, \?\d, '([a-z_]+)', /g)].map((m) => m[1]),
    ...[...src.matchAll(/logRow\(db, [^,]+, [^,]+, '([a-z_]+)'/g)].map((m) => m[1]),
    ...[...src.matchAll(/'(coins_(?:add|minus)|withdrawal_(?:paid|rejected))'/g)].map((m) => m[1]),
  ]);
  assert.ok(written.size > 25, `the actions were read (${written.size})`);
  // (and what wa-api writes into it by itself, with the user SERVER)
  const api = readdirSync(new URL('../../src/', import.meta.url)).filter((f) => f.endsWith('.js')).map((f) => at(`../../src/${f}`)).join('\n');
  for (const m of api.matchAll(/INTO admin_log [^;]*?'SERVER', '([a-z_]+)'/g)) written.add(m[1]);
  const missing = (name) => [...written].filter((a) => !keysOf(name).includes(a)).sort();
  assert.deepEqual(missing('ACTIONS'), [], 'without words, and not in the filter');
  assert.deepEqual(missing('ACTION_LOOK'), [], 'without a picture');
});

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  assert.equal((await hello(env, p)).status, 200);
  return p;
}

test('the rows about orders and payouts say in plain words what was done', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, withdraw_min_bought: 0 });
  env.TRANZUPI_KEY = 'k-test';
  const gw = fakePay();
  try {
    const [asha, bina, chand, dev] = [await player(env, 'Asha'), await player(env, 'Bina'), await player(env, 'Chand'), await player(env, 'Dev')];
    // two orders from before the automatic checks, one of them settled with an ADD; one that is paid
    // after its player was deleted
    const buy = async (p) => (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
    const [o1, o2, o3] = [await buy(asha), await buy(bina), await buy(chand)];
    const made = ORDERS_WATCHED_FROM - DAY;
    q(env, "UPDATE pay_orders SET created = ?1, expires = ?1 + 180000, state = 'failed', failed_at = ?1 + 60000, next_check = 0 WHERE oid IN (?2, ?3)", made, o1, o2);
    q(env, 'UPDATE accounts SET created = ? WHERE id IN (?, ?)', made - DAY, asha.id, bina.id);
    clock.add(DAY + MIN);
    await sweep(env); // (the last check of the third order: closed unpaid)
    const b = await loggedIn(env);
    const ok = async (call, body) => {
      const r = await b.post(call, { ...body, op: newOp() });
      assert.equal(r.status, 200, `${call}: ${JSON.stringify(r.body)}`);
      return r.body;
    };
    await ok('orders/credit', { oid: o1, note: 'seen in the bank', utr: 'UTR987654' });
    await ok('user/coins', { id: bina.id, action: 'add', wallet: 'deposit', amount: 10, reason: 'her old order' });
    await ok('orders/settled', { oid: o2, note: 'the ADD above' });
    await ok('user/delete', { id: chand.id, reason: 'asked to', confirm: 'Chand' });
    clock.add(MIN);
    const paidAt = Date.now();
    gw.status[o3] = 'SUCCESS';
    await worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ order_id: o3, amount: gw.amounts[o3], verify_key: gw.vkey[o3], status: 'SUCCESS' }).toString(),
    }), env);
    await ok('orders/upi_refunded', { oid: o3, note: '' });
    // a payout: claimed, paid, sent back by the bank
    give(env, dev, 0, 150);
    const { wid } = (await post(env, dev, '/v1/withdraw', { upi: 'dev.player@testbank', amount: 100 })).body;
    await ok('withdrawals/claim', { wid });
    clock.add(MIN);
    const doneAt = Date.now();
    await ok('withdrawals/answer', { wid, action: 'paid', note: 'ref 12' });
    clock.add(MIN);
    await ok('withdrawals/bounced', { wid, note: 'account closed' });

    const page = await openPage(env, b, '#/log');
    const rows = [...page.doc.querySelectorAll('.logrow')];
    const row = (title) => {
      const list = rows.filter((r) => page.text(r.querySelector('.log-title')).startsWith(title));
      assert.equal(list.length, 1, `one row "${title}" (there are: ${rows.map((r) => page.text(r.querySelector('.log-title'))).join(' | ')})`);
      return list[0];
    };
    const facts = (r) => [...r.querySelectorAll('li')].map((x) => page.text(x));
    const link = (r) => r.querySelector('.log-title').querySelector('a')?.getAttribute('href');
    const time = (ms) => new Intl.DateTimeFormat('en-IN', { timeZone: 'Asia/Kolkata', hour: 'numeric', minute: '2-digit', hour12: true }).format(new Date(ms)).toUpperCase();

    const credit = row('Order CREDITED');
    assert.deepEqual(facts(credit), ['Player Asha', 'Paid ₹10', 'COINS 10', 'UTR UTR987654', 'State FAILED → PAID']);
    assert.equal(link(credit), `#/tx?tab=orders&q=${o1}`);
    assert.match(page.text(credit), new RegExp(`${o1}.*by owner.*Reason: seen in the bank`));
    const settled = row('Order SETTLED WITH ADD');
    assert.equal(link(settled), `#/tx?tab=orders&q=${o2}`);
    assert.deepEqual(facts(settled).slice(1), ['Paid ₹10', 'COINS 10', 'ADDs of this amount since the order 1', 'State FAILED → PAID']);
    const refunded = row('Order REFUNDED BY UPI');
    assert.deepEqual(facts(refunded).filter((x) => !x.startsWith('UTR')), ['Player Chand', 'Paid ₹10', 'COINS 10', facts(refunded).find((x) => x.startsWith('Payment came')), 'State TO REFUND → REFUNDED']);
    assert.ok(facts(refunded).find((x) => x.startsWith('Payment came')).toUpperCase().includes(time(paidAt)), facts(refunded).join(' | '));

    const claimed = row('I AM PAYING THIS NOW');
    assert.equal(link(claimed), `#/tx?ref=${wid}`);
    assert.deepEqual(facts(claimed).slice(0, 1), ['Player Dev']);
    assert.ok(facts(claimed).includes('Amount 100'));
    assert.ok(!facts(claimed).some((x) => /\d{13}|before|after/.test(x)), `no raw number of milliseconds: ${facts(claimed).join(' | ')}`);
    const bounced = row('Withdrawal BOUNCED');
    const paid = facts(bounced).find((x) => x.startsWith('Was paid'));
    assert.match(paid, /^Was paid by owner, .*: ref 12$/);
    assert.ok(paid.toUpperCase().includes(time(doneAt)), paid);
    assert.ok(facts(bounced).includes('DIAMONDS 50 → 150'), facts(bounced).join(' | '));
    assert.ok(facts(bounced).includes('State PAID → BOUNCED'), facts(bounced).join(' | '));

    // no key of any row of the log is shown as the server calls it
    const shown = new Set(keysOf('DETAIL_KEYS'));
    const own = ['gift_back', 'gift_block', 'setting', 'setting_reset']; // (these have a view of their own)
    for (const l of q(env, 'SELECT action, detail FROM admin_log')) {
      if (own.includes(l.action)) continue;
      assert.deepEqual(Object.keys(JSON.parse(l.detail)).filter((k) => !shown.has(k)), [], `keys of ${l.action} without a word`);
    }

    // the filter finds them
    const only = await openPage(env, b, '#/log?action=order_credit');
    assert.deepEqual([...only.doc.querySelectorAll('.logrow')].length, 1);
    assert.equal(only.doc.querySelector('select').value, 'order_credit');
    assert.ok(q1(env, 'SELECT 1 AS x FROM admin_log'));
    audit(env);
  } finally {
    gw.restore();
  }
});

test("the server's own row, one bank reference on two orders: which orders, which players, how much", async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0 });
  const [asha, bina] = [await player(env, 'Asha'), await player(env, 'Bina')];
  // (as wa-api writes it when it credits the second order)
  q(env, `INSERT INTO admin_log (at, user, action, target, detail, op) VALUES (?1, 'SERVER', 'order_same_utr', 'WA00000000000000000002', ?2, 'utr:WA00000000000000000002')`,
    Date.now(), JSON.stringify({ utr: '412345678901', other: 'WA00000000000000000001', player: asha.id, other_player: bina.id, inr: '10.00' }));
  const b = await loggedIn(env);
  const page = await openPage(env, b, '#/log?action=order_same_utr');
  assert.equal(page.doc.querySelector('select').value, 'order_same_utr', 'the filter knows it');
  const [row, ...more] = page.doc.querySelectorAll('.logrow');
  assert.ok(row && more.length === 0);
  assert.match(page.text(row.querySelector('.log-title')), /^ONE BANK REFERENCE ON TWO ORDERS WA00000000000000000002$/);
  assert.match(page.text(row), /by SERVER/);
  assert.deepEqual([...row.querySelectorAll('li')].map((x) => page.text(x)), [
    'UTR 412345678901',
    'Other order WA00000000000000000001',
    `Player player ${asha.id.slice(0, 8)}`,
    `Other player player ${bina.id.slice(0, 8)}`,
    'Paid ₹10',
  ]);
  // each of the four can be opened from the row
  assert.deepEqual([...row.querySelectorAll('a')].map((a) => a.getAttribute('href')), [
    '#/tx?tab=orders&q=WA00000000000000000002',
    '#/tx?tab=orders&q=WA00000000000000000001',
    `#/user/${asha.id}`,
    `#/user/${bina.id}`,
  ]);
});

test('HOME says what BONUS TO ALL gives: COINS', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  const page = await openPage(env, await loggedIn(env), '#/home');
  assert.match(page.text(), /Give COINS to every player at once\./);
  assert.doesNotMatch(page.text(), /COINS or DIAMONDS to every player/);
});
