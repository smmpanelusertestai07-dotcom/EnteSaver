// THE MINT LIMIT (money v3 M12, admin/src/mint.js): the wa-admin secret ADMIN_MINT_DAY_MAX caps the
// COINS the panel creates in any 24 hours, all admins together: ADD, BONUS TO ALL (its total) and
// CREDIT THIS ORDER (admin/test/credit_order.test.mjs). Each change checks it inside its own batch, so
// two at the same moment never pass it together. MINUS never counts and is never refused by it; each
// of those changes needs its reason. Without the secret there is no limit (as before); a secret that
// is not a whole number refuses those changes until the owner fixes it.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY } from '../../src/config.js';
import { MIN, Player, T0, audit, clock, hello, makeKeys, q1, wallet } from '../../test/helpers.mjs';
import { mintLimitOf } from '../src/mint.js';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());

let ips = 0;
// Two open accounts (no welcome bonus) and the owner logged in; limit: the secret's text (none: unset).
async function setup(limit) {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false', ...(limit === undefined ? {} : { ADMIN_MINT_DAY_MAX: limit }) }, { signup_bonus: 0 });
  const players = [];
  for (const name of ['Asha', 'Bala']) {
    const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
    assert.equal((await hello(env, p)).status, 200);
    players.push(p);
  }
  return { env, players, owner: await loggedIn(env, 'owner') };
}

const add = (b, p, amount, o = {}) =>
  b.post('user/coins', { id: p.id, action: o.action ?? 'add', wallet: o.wallet ?? 'deposit', amount, reason: o.reason ?? 'refund of a lost match', op: o.op ?? newOp() });
const preview = (b, amount) => b.get('bonus/preview', { amount: String(amount), wallet: 'deposit', reason: 'festival', once: '0' });
const bonus = (b, amount, expect) => b.post('bonus', { amount, wallet: 'deposit', reason: 'festival', once: false, expect, op: newOp() });
const rows = (env) => q1(env, 'SELECT (SELECT COUNT(*) FROM ledger) AS ledger, (SELECT COUNT(*) FROM admin_log) AS log, (SELECT SUM(coins) FROM accounts) AS coins');

describe('the mint limit', () => {
  test('the secret: a whole number of coins (0 or none: no limit); anything else is not one', () => {
    for (const [v, want] of [[undefined, 0], ['', 0], ['0', 0], ['500', 500], [' 500 ', 500], [500, 500], ['1000000000', 1e9]]) {
      assert.equal(mintLimitOf({ ADMIN_MINT_DAY_MAX: v }), want, String(v));
    }
    for (const v of ['5,000', '5000 coins', '-1', '1.5', '1e3', '10000000000', 'lots']) assert.equal(mintLimitOf({ ADMIN_MINT_DAY_MAX: v }), null, v);
  });

  test('none set: no limit, as before', async () => {
    const { env, players, owner } = await setup();
    const r = await add(owner, players[0], 9000);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.equal((await preview(owner, 5000)).body.mint_left, null);
    assert.equal((await bonus(owner, 5000, 2)).status, 200);
    assert.deepEqual(wallet(env, players[0]), { coins: 14000, win_coins: 0, deposit: 14000 });
    audit(env);
  });

  test('ADD and BONUS TO ALL count together over 24 hours; past the limit nothing changes and the answer says why; MINUS never counts', async () => {
    const { env, players, owner } = await setup('100');
    const [a, b] = players;
    assert.equal((await add(owner, a, 60)).status, 200);
    clock.add(10 * MIN);
    let was = rows(env);
    let r = await add(owner, b, 41);
    assert.deepEqual([r.status, r.body.err, r.body.why, r.body.limit, r.body.used, r.body.left], [409, 'mint', 'mint', 100, 60, 40]);
    assert.match(r.body.msg, /at most 100 COINS in 24 hours .*40 left/);
    assert.deepEqual(rows(env), was, 'nothing written');
    // a reason is required as always
    assert.equal((await add(owner, b, 10, { reason: '' })).body.field, 'reason');
    // MINUS is never refused by it, and gives nothing back to the limit
    assert.equal((await add(owner, a, 50, { action: 'minus' })).status, 200);
    // the bonus preview tells what is left; a bonus whose total passes it is refused
    let pre = await preview(owner, 25);
    assert.deepEqual([pre.body.count, pre.body.total, pre.body.mint_left], [2, 50, 40]);
    was = rows(env);
    r = await bonus(owner, 25, 2);
    assert.deepEqual([r.status, r.body.err, r.body.left], [409, 'mint', 40]);
    assert.deepEqual(rows(env), was);
    assert.equal((await bonus(owner, 20, 2)).status, 200, 'exactly up to the limit');
    pre = await preview(owner, 1);
    assert.equal(pre.body.mint_left, 0);
    r = await add(owner, a, 1);
    assert.deepEqual([r.status, r.body.left], [409, 0]);
    // another admin shares the same limit
    const second = await loggedIn(env, 'helper');
    assert.deepEqual([(await add(second, a, 1)).status], [409]);
    // 24 hours after the first ADD, its 60 no longer count (the bonus, 10 minutes later, still does)
    clock.set(T0 + DAY + MIN);
    await owner.login();
    assert.equal((await add(owner, b, 60)).status, 200);
    assert.equal((await add(owner, b, 1)).status, 409, 'the bonus (40) and this ADD (60) are in the last 24 hours');
    assert.deepEqual(logRows(env, 'coins_add').map((x) => x.detail.amount), [60, 60]);
    audit(env);
  });

  test('two ADDs at the same moment never pass it together', async () => {
    const { env, players, owner } = await setup('100');
    const second = await loggedIn(env, 'helper');
    const res = await Promise.all([add(owner, players[0], 60), add(second, players[1], 60), add(owner, players[1], 60)]);
    assert.deepEqual(res.map((r) => r.status).sort(), [200, 409, 409]);
    assert.equal(logRows(env, 'coins_add').length, 1);
    assert.equal(q1(env, 'SELECT SUM(coins) AS s FROM accounts').s, 60);
    audit(env);
  });

  test('a secret that is not a whole number: ADD, the bonus and its preview refuse until it is fixed; MINUS works', async () => {
    const { env, players, owner } = await setup('5,000');
    const was = rows(env);
    for (const r of [await add(owner, players[0], 10), await preview(owner, 10), await bonus(owner, 10, 2)]) {
      assert.deepEqual([r.status, r.body.err, r.body.why], [503, 'mint_cfg', 'mint_cfg']);
    }
    assert.deepEqual(rows(env), was);
    env.ADMIN_MINT_DAY_MAX = '5000';
    assert.equal((await add(owner, players[0], 10)).status, 200);
    env.ADMIN_MINT_DAY_MAX = 'lots';
    assert.equal((await add(owner, players[0], 10, { action: 'minus' })).status, 200);
    audit(env);
  });
});
