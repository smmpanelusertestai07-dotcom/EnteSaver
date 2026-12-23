// WITHDRAW NEEDS A PURCHASE (the owner's rule, 5 Dec 2026; SERVER.txt WITHDRAW): POST /v1/withdraw
// answers 402 "buy" {need, bought} (nothing moves, no request is made) until the account's BOUGHT
// total reaches the runtime setting withdraw_min_bought (whole rupees; default 10; 0 = no such
// rule). BOUGHT is the price of the account's coin orders that were really paid, plus the BOUGHT
// total of every account RESTORE COINS moved into it, however deep. Nothing else counts: not a
// pending, expired, failed (or orphan: admin/test/users.test.mjs) order, not admin coins (ADD coins
// and BONUS TO ALL: admin/test), the welcome bonus, start or daily coins, gifts or prizes. The game
// can show it before the player tries: `bought` in hello, /v1/me, /v1/lobby, an order's state,
// recover and withdraw; `withdraw_min_bought` in cfg.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { DAY, SETTINGS_TTL, WITHDRAWS_PER_DAY } from '../src/config.js';
import worker from '../src/index.js';
import {
  MIN,
  Player,
  T0,
  audit,
  buyCoins,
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
  send,
  setCfg,
  startWith,
  wallet,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(60);
});
after(() => clock.restore());

// The owner's defaults (the rule on: Rs 10), without the welcome bonus unless a test asks.
const realEnv = (cfg = {}) => makeEnv({ TEST_MODE: 'false', TRANZUPI_KEY: 'k-test' }, { signup_bonus: 0, ...cfg });
const withdraw = (env, p, amount = 100) => post(env, p, '/v1/withdraw', { upi: 'player@ybl', amount });
const cfgOf = async (env) => (await send(env, new Request('http://wa.test/v1/status'))).body.cfg;
const boughtOf = (env, p) => q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id).bought_paise;
const refused = (r, need, bought, what) => assert.deepEqual([r.status, r.body.err, r.body.need, r.body.bought], [402, 'buy', need, bought], what);
const requests = (env) => q(env, 'SELECT pid, amount, state FROM withdrawals ORDER BY created, wid');
// TranzUPI's webhook for an order (the way a payment for an account that cannot call any more comes in)
async function webhook(env, gw, oid) {
  const res = await worker.fetch(
    new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
      method: 'POST',
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
    }),
    env,
  );
  return [res.status, await res.text()];
}
let ips = 0;
async function phone(env, name) {
  const p = new Player(name, { ip: `203.0.113.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

describe('the rule', () => {
  test('no purchase: 402 "buy" {need: 10, bought: 0}, nothing moves, no request; one Rs 10 order paid: allowed; every answer says bought', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'A');
    give(env, a, 5, 250); // 5 DEPOSIT, 250 WINNING (an admin's coins: no purchase)
    // what the game reads before it tries
    assert.equal((await cfgOf(env)).withdraw_min_bought, 10);
    assert.equal((await hello(env, a)).body.bought, 0);
    assert.equal((await get(env, a, '/v1/me')).body.bought, 0);
    assert.equal((await get(env, a, '/v1/lobby')).body.bought, 0);
    const ledger = q(env, 'SELECT * FROM ledger ORDER BY n');
    for (let i = 0; i <= WITHDRAWS_PER_DAY; i++) {
      refused(await withdraw(env, a), 10, 0, `try ${i + 1}`);
    }
    assert.deepEqual(wallet(env, a), { coins: 255, win_coins: 250, deposit: 5 }, 'nothing moved');
    assert.deepEqual([requests(env), q(env, 'SELECT * FROM ledger ORDER BY n')], [[], ledger], 'no request, no ledger row');
    // the smallest pack: Rs 10 paid
    const o = await buyCoins(env, a, 'p10');
    assert.deepEqual([o.state, o.coins, o.balance, o.win_coins, o.bought], ['paid', 10, 265, 250, 10]);
    assert.equal(boughtOf(env, a), 1000, 'kept in paise');
    for (const r of [(await hello(env, a)).body, (await get(env, a, '/v1/me')).body, (await get(env, a, '/v1/lobby')).body]) assert.equal(r.bought, 10);
    const w = await withdraw(env, a);
    assert.equal(w.status, 200, JSON.stringify(w.body));
    assert.deepEqual([w.body.state, w.body.coins, w.body.win_coins, w.body.bought], ['requested', 165, 150, 10]);
    // the refused tries did not use up the day's requests: two more go through, then 429
    assert.equal((await withdraw(env, a)).status, 200);
    assert.equal((await withdraw(env, a, 100)).status, 402, 'only 50 WINNING left');
    give(env, a, 0, 100);
    assert.equal((await withdraw(env, a)).status, 200);
    assert.deepEqual([(await withdraw(env, a)).body.err, requests(env).length], ['slow', WITHDRAWS_PER_DAY]);
    audit(env);
  });

  test('what a game can say before its player tries: cfg.withdraw_min_bought and bought, both whole rupees, tell exactly what the withdrawal would answer', async () => {
    clock.set(T0);
    // (SERVER.txt CLIENT, WITHDRAW NEEDS A PURCHASE: a game that knows neither number says nothing)
    const line = (need, bought) => (need > 0 && bought < need ? [need, bought] : null);
    const env = realEnv({ packs: [{ id: 'p10', coins: 10, inr: '10.00' }, { id: 'odd', coins: 5, inr: '5.50' }] });
    const [a] = await players(env, 1, 'B');
    give(env, a, 0, 900);
    const said = [];
    const step = async (what) => {
      const need = (await cfgOf(env)).withdraw_min_bought;
      const all = [(await hello(env, a)).body, (await get(env, a, '/v1/me')).body, (await get(env, a, '/v1/lobby')).body].map((r) => r.bought);
      assert.ok(Number.isInteger(need) && Number.isInteger(all[0]), what);
      assert.deepEqual(new Set(all), new Set([all[0]]), what);
      const before = line(need, all[0]);
      const w = await withdraw(env, a);
      if (before) refused(w, ...before, what);
      else assert.equal(w.status, 200, what);
      said.push(before);
    };
    await step('nothing bought');
    await buyCoins(env, a, 'odd');
    await step('Rs 5.50 bought: Rs 5 told, Rs 5 to go');
    await buyCoins(env, a, 'odd');
    await step('Rs 11 bought');
    setCfg(env, 'withdraw_min_bought', 12);
    await step('Rs 12 needed');
    setCfg(env, 'withdraw_min_bought', 0);
    await step('no such rule');
    assert.deepEqual(said, [[10, 0], [10, 5], null, [12, 11], null]);
    audit(env);
  });

  test('a bought total under the need is "buy" before "win" and "coins"; with enough bought, those come as before', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'O');
    give(env, a, 300, 0); // DEPOSIT only
    refused(await withdraw(env, a), 10, 0, 'not "win"');
    refused(await withdraw(env, b), 10, 0, 'not "coins"');
    await buyCoins(env, a, 'p10');
    await buyCoins(env, b, 'p10');
    assert.deepEqual([(await withdraw(env, a)).body.err, (await withdraw(env, b)).body.err], ['win', 'coins']);
    assert.deepEqual(requests(env), []);
    audit(env);
  });
});

describe('what counts', () => {
  test('only what was really paid: pending, expired and failed orders do not count; a payment of another amount counts for what was paid; a failed one paid later counts', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'P');
    give(env, a, 0, 200);
    const gw = fakePay();
    try {
      const pending = await buyCoins(env, a, 'p10', gw);
      const expired = await buyCoins(env, a, 'p50', gw);
      const failed = await buyCoins(env, a, 'p100', gw);
      const short = await buyCoins(env, a, 'p500', gw);
      gw.status[failed.oid] = 'FAILURE';
      gw.status[short.oid] = 'SUCCESS';
      gw.amounts[short.oid] = '5.00'; // TranzUPI says Rs 5 was paid for this Rs 500 QR (MONEY_AUTO D7)
      clock.add(10 * MIN); // past every QR's end
      const state = async (o) => (await get(env, a, `/v1/buy/${o.oid}`)).body;
      gw.status[pending.oid] = 'PENDING';
      const seen = [];
      for (const o of [pending, expired, failed, short]) seen.push(await state(o));
      assert.deepEqual(seen.map((s) => [s.state, s.coins, s.bought]), [
        ['expired', 10, 0],
        ['expired', 50, 0],
        ['failed', 100, 0],
        ['paid', 5, 5], // Rs 5 paid: 5 coins, Rs 5 bought, never the Rs 500 asked
      ]);
      assert.deepEqual(q(env, 'SELECT state FROM pay_orders ORDER BY created, oid').map((x) => x.state).sort(), ['failed', 'paid', 'pending', 'pending']);
      assert.equal(boughtOf(env, a), 500);
      refused(await withdraw(env, a), 10, 5, 'Rs 5 paid is not Rs 10');
      // TranzUPI turns the failed one to SUCCESS later (its webhook): paid, Rs 100 more bought
      gw.status[failed.oid] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, failed.oid), [200, 'OK']);
      const now = await state(failed);
      assert.deepEqual([now.state, now.bought], ['paid', 105]);
      assert.equal((await withdraw(env, a)).status, 200);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('no purchase: the welcome bonus, start and daily coins, admin coins, gifts and prizes', async () => {
    clock.set(T0);
    // test mode: 200 start coins and 50 daily coins; the welcome bonus on
    const env = makeEnv({ TRANZUPI_KEY: 'k-test' }, { signup_bonus: 10 });
    const [a, b, c] = await players(env, 3, 'N');
    clock.add(DAY);
    assert.equal((await hello(env, a)).body.daily, 50);
    give(env, a, 20, 100); // an admin's coins, WINNING too
    await buyCoins(env, b, 'p10'); // (only coins an account bought can be sent: b's purchase, not a's)
    assert.equal((await post(env, b, '/v1/gift', { to: a.id, amount: 10, op: 'gift-to-a-0123456789' })).status, 200);
    // a paid room a wins: the prize goes to WINNING
    const tid = await challenge(env, a, [c], { fee: 50 });
    await startWith(env, a, tid, [[a, 0], [c, 1]]);
    for (const p of [a, c]) await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 });
    assert.equal((await post(env, a, `/v1/t/${tid}/result`, { win_team: 0 })).body.settled, true);
    const w = wallet(env, a);
    assert.equal(w.win_coins, 200, '100 from the admin and the 100 prize');
    assert.ok(w.coins >= 400);
    assert.deepEqual(q(env, "SELECT DISTINCT kind FROM ledger WHERE pid = ? ORDER BY kind", a.id).map((x) => x.kind), ['admin', 'bonus', 'daily', 'fee', 'gift', 'prize', 'start']);
    assert.equal(boughtOf(env, a), 0);
    assert.equal((await get(env, a, '/v1/me')).body.bought, 0);
    refused(await withdraw(env, a), 10, 0, 'none of it is a purchase');
    assert.deepEqual(wallet(env, a), w);
    audit(env);
  });

  test('the rupees paid, to the paisa: a Rs 10.50 pack is bought 10 for the game, enough for 10, not for 11', async () => {
    clock.set(T0);
    const env = realEnv({ packs: [{ id: 'odd', coins: 10, inr: '10.50' }], withdraw_min_bought: 11 });
    const [a] = await players(env, 1, 'Q');
    give(env, a, 0, 100);
    const o = await buyCoins(env, a, 'odd');
    assert.deepEqual([o.state, o.bought, boughtOf(env, a)], ['paid', 10, 1050]);
    refused(await withdraw(env, a), 11, 10, 'Rs 10.50 < Rs 11');
    setCfg(env, 'withdraw_min_bought', 10);
    assert.equal((await withdraw(env, a)).status, 200, 'Rs 10.50 >= Rs 10');
    audit(env);
  });
});

describe('RESTORE COINS', () => {
  test('carries the bought total, 1 and 2 levels deep; an order of an old account paid after its restore counts for the phone the player uses now', async () => {
    clock.set(T0);
    const env = realEnv();
    const gw = fakePay();
    try {
      const first = await phone(env, 'First');
      await buyCoins(env, first, 'p10');
      const late = await buyCoins(env, first, 'p100', gw); // paid only after both restores
      // a new phone: RESTORE COINS with the first one's code
      clock.add(MIN);
      const second = await phone(env, 'Second');
      give(env, second, 0, 300);
      refused(await withdraw(env, second), 10, 0, 'its own: nothing bought yet');
      const r1 = await post(env, second, '/v1/recover', { code: first.recovery });
      assert.equal(r1.status, 200, JSON.stringify(r1.body));
      assert.deepEqual([r1.body.coins, r1.body.bought], [310, 10], "the first phone's coins and its Rs 10");
      assert.equal((await get(env, second, '/v1/me')).body.bought, 10);
      assert.equal((await withdraw(env, second)).status, 200, 'the right to withdraw came along');
      await buyCoins(env, second, 'p50');
      assert.equal((await get(env, second, '/v1/lobby')).body.bought, 60, 'its own Rs 50 on top');
      // the next phone: a restore of a restore
      clock.add(MIN);
      const third = await phone(env, 'Third');
      const r2 = await post(env, third, '/v1/recover', { code: second.recovery });
      assert.deepEqual([r2.status, r2.body.bought], [200, 60], 'Rs 10 of the first phone and Rs 50 of the second');
      assert.deepEqual([boughtOf(env, first), boughtOf(env, second), boughtOf(env, third)], [1000, 6000, 6000], 'each old account keeps its own');
      // the first phone's Rs 100 order is paid now (TranzUPI's webhook: that account cannot call any more)
      clock.add(MIN);
      gw.status[late.oid] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, late.oid), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', late.oid).state, 'paid');
      assert.deepEqual([boughtOf(env, first), boughtOf(env, second), boughtOf(env, third)], [11000, 16000, 16000], 'counted along the chain once');
      assert.deepEqual(await webhook(env, gw, late.oid), [200, 'OK']);
      assert.equal(boughtOf(env, third), 16000, 'the same payment again adds nothing');
      setCfg(env, 'withdraw_min_bought', 150);
      give(env, third, 0, 100);
      const w = await withdraw(env, third);
      assert.deepEqual([w.status, w.body.bought], [200, 160]);
      const other = await phone(env, 'Other');
      give(env, other, 0, 100);
      refused(await withdraw(env, other), 150, 0, 'a phone that never bought');
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('an account that bought nothing adds nothing; a code used once adds nothing again', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = [await phone(env, 'Ax'), await phone(env, 'Bx')];
    const r = await post(env, b, '/v1/recover', { code: a.recovery });
    assert.deepEqual([r.status, r.body.bought], [200, 0]);
    assert.deepEqual([boughtOf(env, a), boughtOf(env, b)], [0, 0]);
    // the code works once: a second recovery changes nothing
    const c = await phone(env, 'Cx');
    assert.equal((await post(env, c, '/v1/recover', { code: a.recovery })).status, 404);
    audit(env);
  });
});

describe('the setting withdraw_min_bought', () => {
  test('0 turns the rule off; 50 needs Rs 50 (Rs 10 + Rs 50 is enough); a request made while it was off stays as it is', async () => {
    clock.set(T0);
    const env = realEnv({ withdraw_min_bought: 0 });
    const [a, b] = await players(env, 2, 'S');
    give(env, a, 0, 300);
    give(env, b, 0, 300);
    assert.equal((await cfgOf(env)).withdraw_min_bought, 0);
    const w0 = await withdraw(env, a);
    assert.deepEqual([w0.status, w0.body.bought], [200, 0], 'no purchase needed');
    setCfg(env, 'withdraw_min_bought', 50);
    assert.equal((await cfgOf(env)).withdraw_min_bought, 50);
    refused(await withdraw(env, a), 50, 0);
    assert.deepEqual(requests(env), [{ pid: a.id, amount: 100, state: 'requested' }], 'the request made while it was off stays');
    await buyCoins(env, b, 'p10');
    refused(await withdraw(env, b), 50, 10, 'Rs 10 is not Rs 50');
    await buyCoins(env, b, 'p50');
    const w = await withdraw(env, b);
    assert.deepEqual([w.status, w.body.bought], [200, 60]);
    setCfg(env, 'withdraw_min_bought', 100000);
    refused(await withdraw(env, b), 100000, 60, 'the highest it can be');
    audit(env);
  });

  test('a stored value that is not a whole number from 0 to 100000 is not in force: the default Rs 10 is', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'V');
    give(env, a, 0, 300);
    for (const v of [-1, 100001, 1.5, '0', null, true, [0], 'RAW:not json']) {
      setCfg(env, 'withdraw_min_bought', v);
      assert.equal((await cfgOf(env)).withdraw_min_bought, 10, JSON.stringify(v));
      refused(await withdraw(env, a), 10, 0, JSON.stringify(v));
    }
    assert.deepEqual(requests(env), []);
    audit(env);
  });

  test("README DEPLOY's switch until the new wa-admin is deployed (SQL on the table config): wa-api takes 0 within SETTINGS_TTL; the row gone, the default again", async () => {
    const readme = readFileSync(new URL('../README.txt', import.meta.url), 'utf8');
    const off = /--command "(INSERT INTO config [^"]*'withdraw_min_bought'[^"]*)"/.exec(readme)?.[1];
    const on = /--command "(DELETE FROM config WHERE k = 'withdraw_min_bought')"/.exec(readme)?.[1];
    assert.ok(off && on, 'README DEPLOY step 3 has both commands');
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'Y');
    give(env, a, 0, 300);
    refused(await withdraw(env, a), 10, 0, 'the default: on');
    env.DB.db.exec(off);
    env.DB.db.exec(off); // twice: still one row
    assert.deepEqual(q(env, "SELECT v, by FROM config WHERE k = 'withdraw_min_bought'"), [{ v: '0', by: 'deploy' }]);
    clock.add(SETTINGS_TTL);
    assert.equal((await cfgOf(env)).withdraw_min_bought, 0);
    const w = await withdraw(env, a);
    assert.deepEqual([w.status, w.body.bought], [200, 0], 'off');
    env.DB.db.exec(on);
    clock.add(SETTINGS_TTL);
    assert.equal((await cfgOf(env)).withdraw_min_bought, 10);
    refused(await withdraw(env, a), 10, 0, 'on again');
    audit(env);
  });
});

describe('at the same moment', () => {
  // Runs `first` (once) just before the next D1 batch whose SQL has `part`: so the two calls meet
  // exactly where it matters, whatever the timing of the rest.
  function before(env, part, first) {
    const batch = env.DB.batch.bind(env.DB);
    let pending = first;
    env.DB.batch = async (list) => {
      if (pending && list.some((st) => st.sql.includes(part))) {
        const f = pending;
        pending = null;
        await f();
      }
      return batch(list);
    };
  }
  async function scene(name) {
    clock.set(T0);
    const env = realEnv();
    const [p] = await players(env, 1, name);
    give(env, p, 0, 100);
    const gw = fakePay();
    const o = await buyCoins(env, p, 'p10', gw);
    gw.status[o.oid] = 'SUCCESS';
    return { env, p, gw, oid: o.oid };
  }
  const n = (env, kind) => q1(env, 'SELECT n FROM ledger WHERE kind = ?', kind)?.n ?? null;

  test('the payment lands after the withdraw call read the account and before its batch: the gate in the batch sees it, the request is made', async () => {
    const { env, p, gw, oid } = await scene('RA');
    try {
      before(env, 'bought_paise >= ?4', async () => {
        assert.equal((await get(env, p, '/v1/me')).body.bought, 0, 'not paid yet when the call started');
        assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      });
      const w = await withdraw(env, p);
      assert.deepEqual([w.status, w.body.bought, w.body.win_coins], [200, 10, 0]);
      assert.ok(n(env, 'buy') < n(env, 'withdraw'), "the payment's batch, then the request's");
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('the withdraw batch runs while the payment is on its way (TranzUPI asked, its batch not run yet): 402 "buy", nothing taken; then the payment counts', async () => {
    const { env, p, gw, oid } = await scene('RB');
    try {
      let w;
      before(env, "UPDATE pay_orders SET state = CASE", async () => {
        w = await withdraw(env, p);
      });
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      refused(w, 10, 0, 'the gate ran before the payment');
      assert.deepEqual([n(env, 'withdraw'), requests(env), wallet(env, p)], [null, [], { coins: 110, win_coins: 100, deposit: 10 }]);
      assert.ok(n(env, 'buy') !== null, 'the payment counted right after');
      const again = await withdraw(env, p);
      assert.deepEqual([again.status, again.body.bought], [200, 10]);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('both at once, many times: whichever batch D1 ran first, a request exists only after the payment', async () => {
    const seen = new Set();
    for (let i = 0; i < 12; i++) {
      const { env, p, gw, oid } = await scene(`RC${i}`);
      try {
        const [paid, w] = await Promise.all([webhook(env, gw, oid), withdraw(env, p)]);
        assert.deepEqual(paid, [200, 'OK']);
        if (w.status === 200) {
          assert.ok(n(env, 'buy') < n(env, 'withdraw'), `run ${i}`);
          seen.add(200);
        } else {
          refused(w, 10, 0, `run ${i}`);
          assert.deepEqual([n(env, 'withdraw'), requests(env)], [null, []], `run ${i}`);
          seen.add(402);
        }
        audit(env);
      } finally {
        gw.restore();
      }
    }
    assert.ok(seen.size >= 1);
  });
});

// The gap SERVER.txt names (POST /v1/withdraw, What it does not stop; hello, What the rule does not
// catch): the owner left it while the server has at most 100 accounts. A rule against it changes this.
describe('what the rule does not stop', () => {
  test('it looks only at the account that withdraws: one Rs 10 purchase unlocks what 9 accounts that never paid lost to it in paid rooms; without the purchase nothing comes out', async () => {
    for (const buys of [false, true]) {
      clock.set(T0);
      const env = realEnv({ signup_bonus: 10 }); // the owner's defaults: the welcome bonus 10, a withdrawal needs Rs 10 bought
      const [collector, ...others] = await players(env, 10, buys ? 'K' : 'U');
      if (buys) await buyCoins(env, collector, 'p10');
      for (const host of others) {
        const tid = await challenge(env, host, [collector], { fee: 10 }); // 1 v 1: each puts in its welcome bonus
        await startWith(env, host, tid, [[host, 0], [collector, 1]]);
        await post(env, host, `/v1/t/${tid}/result`, { win_team: 1 });
        assert.equal((await post(env, collector, `/v1/t/${tid}/result`, { win_team: 1 })).body.settled, true);
      }
      assert.deepEqual(others.map((p) => boughtOf(env, p)), Array(9).fill(0), 'none of the 9 ever paid');
      assert.deepEqual(wallet(env, collector), buys ? { coins: 110, win_coins: 110, deposit: 0 } : { coins: 100, win_coins: 100, deposit: 0 });
      const w = await withdraw(env, collector);
      if (buys) assert.deepEqual([w.status, w.body.state, w.body.bought, w.body.coins], [200, 'requested', 10, 10], 'Rs 10 in, Rs 100 asked out');
      else refused(w, 10, 0, 'nobody paid: nothing comes out');
      audit(env);
    }
  });
});

describe('old games', () => {
  test('1.12.0 / 1.13.0 send the same withdraw call and read the 402 like any error; GET /v1/me and the lobby keep their fields', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'G');
    give(env, a, 0, 150);
    const r = await post(env, a, '/v1/withdraw', { upi: 'old@ybl', amount: 100 });
    assert.deepEqual([r.status, r.body.ok, r.body.err], [402, false, 'buy']);
    const me = (await get(env, a, '/v1/me')).body;
    for (const k of ['id', 'coins', 'win_coins', 'paid_coins', 'active', 'ledger']) assert.ok(k in me, k);
    const lobby = (await get(env, a, '/v1/lobby')).body;
    for (const k of ['coins', 'win_coins', 'active', 'invites']) assert.ok(k in lobby, k);
    audit(env);
  });
});
