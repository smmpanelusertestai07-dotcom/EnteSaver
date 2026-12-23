// PLAYERS (SERVER.txt ADMIN PANEL): the list of every account (search, sort, paged), one account with
// everything about it, and the actions ADD / MINUS coins, BLOCK, UNBLOCK and DELETE: their effect on
// the wallets, the ledger, the API, restore and the relay, the audit log, double submits, and the
// money rules after each.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, FAILED_CHECKS, MISS_WAIT, ORDER_CHECKS, ORDER_GIVE_UP, ORDERS_PER_DAY, ORDERS_WATCHED_FROM, WITHDRAWS_PER_DAY } from '../../src/config.js';
import { istTime } from '../../src/util.js';
import { MIN, Player, T0, audit, bought, buyCoins, challenge, clock, fakePay, get, give, hello, legacyGift, makeKeys, post, q, q1, send, setCfg, wallet } from '../../test/helpers.mjs';
import { Client, makeHubFor } from '../../relay/test/fakes.mjs';
import worker from '../../src/index.js';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const freshEnv = (cfg) => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' }, cfg);
};

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

const DEV = 'ab'.repeat(32);
const BLOB = Buffer.from('an encrypted key').toString('base64');
function find(env, dev = DEV) {
  return send(env, new Request('http://wa.test/v1/restore/find', {
    method: 'POST', headers: { 'content-type': 'application/json', 'cf-connecting-ip': '203.0.113.50' }, body: JSON.stringify({ dev }),
  }));
}
let giftOps = 0;
const gift = (env, from, to, amount) => post(env, from, '/v1/gift', { to: to.id, amount, op: `gift_op_${++giftOps}_0123456789` });
const coinsCall = (b, id, action, wallet, amount, reason, op = newOp()) => b.post('user/coins', { id, action, wallet, amount, reason, op });

async function relayLogin(env, p) {
  const hub = await makeHubFor(env);
  const c = new Client(hub);
  const [r] = await c.login(p);
  return r.body[1]; // the CONNACK return code: 0 in, 5 refused
}

describe('the list', () => {
  test('every account, newest activity first, with both wallets, the last call, the version and the state; sorts and search', async () => {
    const env = freshEnv();
    const ps = [];
    for (const [i, name] of ['Alpha', 'bravo', 'Charlie_1', 'delta%'].entries()) {
      clock.set(T0 + i * MIN);
      ps.push(await player(env, name));
    }
    give(env, ps[0], 30, 5);
    give(env, ps[1], 10, 40);
    give(env, ps[2], 99, 0);
    clock.set(T0 + 10 * MIN);
    await get(env, ps[0], '/v1/me');
    const b = await loggedIn(env);
    const r = await b.get('users');
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.list.map((x) => x.name), ['Alpha', 'delta%', 'Charlie_1', 'bravo'], 'the last call first');
    assert.deepEqual(r.body.list[0], { id: ps[0].id, name: 'Alpha', ver: '1.11.1', deposit: 30, winning: 5, created: T0, seen: T0 + 10 * MIN, state: 'open' });
    assert.deepEqual([r.body.count, r.body.next], [4, null]);
    const names = async (params) => (await b.get('users', params)).body.list.map((x) => x.name);
    assert.deepEqual(await names({ sort: 'deposit' }), ['Charlie_1', 'Alpha', 'bravo', 'delta%']);
    assert.deepEqual((await names({ sort: 'winning' })).slice(0, 2), ['bravo', 'Alpha']);
    assert.deepEqual(await names({ sort: 'created' }), ['delta%', 'Charlie_1', 'bravo', 'Alpha']);
    assert.deepEqual(await names({ q: 'ALP' }), ['Alpha'], 'any case, any part of the name');
    assert.deepEqual(await names({ q: '%' }), ['delta%'], 'LIKE signs are only text');
    assert.deepEqual(await names({ q: '_' }), ['Charlie_1']);
    assert.deepEqual(await names({ q: ps[1].id.slice(0, 7).toUpperCase() }), ['bravo'], 'the start of an id');
    assert.deepEqual(await names({ q: ps[1].id.slice(3, 12) }), [], 'an id is searched by its start only');
    assert.deepEqual(await names({ q: 'nobody here' }), []);
    assert.equal((await b.get('users', { q: 'ALP' })).body.count, 1);
    assert.equal((await b.get('users', { sort: 'coins!' })).status, 400);
    assert.equal((await b.get('users', { q: 'x'.repeat(41) })).status, 400);
    q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', ps[3].id);
    assert.equal((await b.get('users', { q: 'delta' })).body.list[0].state, 'blocked');
  });

  test('50 a page in every order; the cursor goes on where a page ended, ties broken by id', async () => {
    const env = freshEnv();
    for (let i = 0; i < 123; i++) {
      const id = i.toString(16).padStart(32, '0');
      q(env, 'INSERT INTO accounts (id, pk, name, coins, win_coins, created, seen) VALUES (?, ?, ?, ?, ?, ?, ?)',
        id, 'pk', `P${i}`, (i % 9) * 10, (i % 4) * 5, T0 - i * MIN, T0 + (i % 10) * MIN);
    }
    const b = await loggedIn(env);
    for (const [sort, key] of [['seen', (a) => a.seen], ['deposit', (a) => a.deposit], ['winning', (a) => a.winning], ['created', (a) => a.created]]) {
      const seen = [];
      let after = null;
      let pages = 0;
      do {
        const r = await b.get('users', after ? { sort, after } : { sort });
        assert.equal(r.status, 200, JSON.stringify(r.body));
        assert.ok(r.body.list.length <= 50);
        assert.equal(r.body.count, after ? null : 123, 'the count on the first page');
        seen.push(...r.body.list);
        after = r.body.next;
        pages++;
      } while (after && pages < 10);
      assert.equal(pages, 3, sort);
      assert.equal(new Set(seen.map((x) => x.id)).size, 123, `${sort}: every account once`);
      const want = [...seen].sort((x, y) => key(y) - key(x) || (x.id < y.id ? -1 : 1));
      assert.deepEqual(seen.map((x) => x.id), want.map((x) => x.id), sort);
    }
  });
});

describe('one user', () => {
  test('everything about one account: wallets, history (with gifts on both sides), withdrawals, orders, rooms, admin actions', async () => {
    const env = freshEnv();
    const a = await player(env, 'Ann');
    const c = await player(env, 'Cid');
    bought(env, a, 5); // (only coins an account bought can be sent)
    give(env, a, 75, 150);
    assert.equal((await gift(env, a, c, 5)).status, 200);
    const w = await post(env, a, '/v1/withdraw', { upi: 'ann@ybl', amount: 100 });
    clock.add(MIN);
    const tid = await challenge(env, a, [], { name: 'ANN ROOM', fee: 10 });
    assert.equal((await post(env, a, '/v1/restore/save', { dev: DEV, blob: BLOB })).status, 200);
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires) VALUES ('WA0000000000000000000000AA', ?, 'c100', 100, '10.00', 'k', 'u', 'pending', ?, ?)", a.id, Date.now(), Date.now() + 15 * MIN);
    const b = await loggedIn(env);
    await coinsCall(b, a.id, 'add', 'deposit', 3, 'sorry for the lag');
    const r = await b.get('user', { id: a.id });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(r.body.account, {
      id: a.id, name: 'Ann', ver: '1.11.1', deposit: 78, winning: 50, coins: 128, paid_coins: 0, bought_inr: '0.00', created: T0, seen: T0 + MIN, state: 'open',
      closed_at: 0, moved_to: '', moved_to_name: null, has_code: true, restore_at: T0 + MIN, active: tid,
      waiting: { count: 1, amount: 100, to: a.id, to_name: 'Ann' }, claimed: 0, open_orders: { count: 1, until: T0 + MIN + DAY },
    });
    assert.deepEqual([r.body.block, r.body.deleted, r.body.moved_from], [null, null, []]);
    assert.deepEqual(r.body.withdrawals, [{
      wid: w.body.wid, upi: 'ann@ybl', amount: 100, state: 'requested', created: T0, done_at: 0, note: '', by: '',
      claimed_at: 0, claimed_by: '', until: 0, result: '', auto_return: 0, bounced_at: 0, bounced_by: '',
    }], '(made with the automatic return off, the default: it waits for the answer)');
    assert.deepEqual(r.body.rooms.map((x) => [x.tid, x.name, x.fee, x.state, x.host, x.st, x.held]), [[tid, 'ANN ROOM', 10, 'open', true, 'paid', 0]]);
    assert.deepEqual(r.body.orders.map((x) => [x.oid, x.state, x.inr]), [['WA0000000000000000000000AA', 'pending', '10.00']]);
    assert.deepEqual(r.body.log.map((x) => [x.action, x.user, x.reason, x.detail.amount]), [['coins_add', 'owner', 'sorry for the lag', 3]]);
    assert.deepEqual(r.body.ledger.list.map((x) => [x.kind, x.deposit, x.w, x.reason]), [
      ['admin', 3, 0, 'Added by admin: sorry for the lag'],
      ['withdraw', 0, -100, 'Withdrawal to ann@ybl (requested)'],
      ['gift', -5, 0, 'Gift to Cid'],
      ['admin', 75, 150, 'Added by admin: test'],
      ['buy', 5, 0, 'Coins bought (UPI ₹?)'],
    ]);
    const other = (await b.get('user', { id: c.id })).body.ledger.list;
    assert.deepEqual(other.map((x) => [x.kind, x.d, x.reason, x.name]), [['gift', 5, 'Gift from Ann', 'Cid']], "the gift on the receiver's page too");
    assert.ok(!JSON.stringify(r.body).includes(BLOB), 'never the restore blob');
    assert.ok(!r.text.includes('BEGIN PUBLIC KEY') && !r.text.includes('"vkey"'), 'never the key or the order secret');
    assert.deepEqual([(await b.get('user', { id: 'f'.repeat(32) })).status, (await b.get('user', { id: 'nope' })).status], [404, 400]);
    audit(env);
  });

  test('the GIFTS card: bought, what it may still send, what it can send now (bought coins wait out the hold), sent and got; none for a deleted player', async () => {
    const env = freshEnv();
    setCfg(env, 'gift_hold_h', 2);
    const HOUR = 60 * MIN;
    const [a, c, d] = [await player(env, 'Ann'), await player(env, 'Cid'), await player(env, 'Dev')];
    bought(env, a, 30);
    bought(env, d, 5);
    give(env, a, 7); // (coins an admin added: never sent as gifts)
    clock.add(3 * HOUR);
    assert.equal((await gift(env, a, c, 10)).status, 200);
    assert.equal((await gift(env, d, a, 5)).status, 200);
    bought(env, a, 20); // (bought now: held for 2 hours)
    let b = await loggedIn(env);
    const card = async (p) => {
      const r = await b.get('user', { id: p.id });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      return r.body.gift;
    };
    const game = async (p) => (await get(env, p, '/v1/gift/limits')).body.sendable;
    const ann = { block_send: false, block_receive: false, bought: 50, may: 40, can_send_now: 20, held: 20, sent: 10, got: 5 };
    assert.deepEqual(await card(a), ann);
    assert.equal(await game(a), 20, 'what the game lets it send');
    assert.deepEqual(await card(c), { block_send: false, block_receive: false, bought: 0, may: 0, can_send_now: 0, held: 0, sent: 0, got: 10 });
    clock.add(2 * HOUR);
    b = await loggedIn(env, 'owner', { make: false }); // (the panel's session ended while the clock moved)
    assert.deepEqual(await card(a), { ...ann, can_send_now: 40, held: 0 });
    assert.equal(await game(a), 40);
    // a MINUS leaves what it may send; what it can send now is at most its DEPOSIT (52 - 30)
    assert.equal((await coinsCall(b, a.id, 'minus', 'deposit', 30, 'a correction')).status, 200);
    assert.deepEqual(await card(a), { ...ann, can_send_now: 22, held: 0 });
    assert.equal(await game(a), 22);
    // nothing while it is blocked
    assert.equal((await b.post('user/block', { id: a.id, reason: 'a check', confirm: 'Ann', op: newOp() })).status, 200);
    assert.deepEqual(await card(a), { ...ann, can_send_now: 0, held: 0 });
    assert.equal((await b.post('user/unblock', { id: a.id, op: newOp() })).status, 200);
    assert.deepEqual(await card(a), { ...ann, can_send_now: 22, held: 0 });
    const off = await b.post('user/gift_block', { id: a.id, block_send: true, block_receive: true, reason: 'a check', op: newOp() });
    assert.equal(off.status, 200, JSON.stringify(off.body));
    assert.deepEqual(await card(a), { ...ann, block_send: true, block_receive: true, can_send_now: 0, held: 0 });
    assert.equal(await game(a), 0);
    // a gift made before only bought coins could be sent: below 0, nothing to send
    legacyGift(env, c, d, 3, 'legacy_gift_op_0123456789');
    assert.deepEqual(await card(c), { block_send: false, block_receive: false, bought: 0, may: -3, can_send_now: 0, held: 0, sent: 3, got: 10 });
    const del = await b.post('user/delete', { id: c.id, reason: 'asked to', confirm: 'Cid', op: newOp() });
    assert.equal(del.status, 200, JSON.stringify(del.body));
    const page = (await b.get('user', { id: c.id })).body;
    assert.deepEqual([page.account, page.gift], [null, null]);
    audit(env);
  });
});

describe('ADD and MINUS coins', () => {
  test('each wallet, with a reason the player reads; never below zero; once per op; the audit row says before and after', async () => {
    const env = freshEnv();
    const a = await player(env, 'Coins');
    const b = await loggedIn(env);
    clock.add(MIN);
    const add = await coinsCall(b, a.id, 'add', 'deposit', 50, 'Diwali gift');
    assert.deepEqual(add.body, { ok: true, again: false, deposit: 50, winning: 0 });
    const [l1] = q(env, "SELECT n, d, w, ref, bal, note, at FROM ledger WHERE kind = 'admin'");
    const [log1] = logRows(env, 'coins_add');
    assert.deepEqual(l1, { n: l1.n, d: 50, w: 0, ref: `L${log1.n}`, bal: 50, note: 'Diwali gift', at: T0 + MIN });
    assert.deepEqual(log1.detail, { name: 'Coins', wallet: 'deposit', amount: 50, deposit: { before: 0, after: 50 }, winning: { before: 0, after: 0 } });
    assert.deepEqual([log1.target, log1.reason, log1.user], [a.id, 'Diwali gift', 'owner']);
    // ADD to WINNING is refused (money v3 B5: DIAMONDS come only from prizes); nothing changes
    const gem = await coinsCall(b, a.id, 'add', 'winning', 30, 'tournament prize');
    assert.deepEqual([gem.status, gem.body.err, gem.body.field, gem.body.why], [400, 'bad', 'wallet', 'diamonds']);
    assert.match(gem.body.msg, /DIAMONDS come only from prizes/);
    assert.deepEqual(wallet(env, a), { coins: 50, win_coins: 0, deposit: 50 });
    assert.equal(logRows(env, 'coins_add').length, 1);
    give(env, a, 0, 30); // (30 DIAMONDS won as prizes)
    assert.deepEqual((await coinsCall(b, a.id, 'minus', 'winning', 10, 'prize by mistake')).body, { ok: true, again: false, deposit: 50, winning: 20 });
    assert.deepEqual(wallet(env, a), { coins: 70, win_coins: 20, deposit: 50 });
    const low = await coinsCall(b, a.id, 'minus', 'deposit', 51, 'too much');
    assert.deepEqual([low.status, low.body.err, low.body.have, low.body.msg], [409, 'low', 50, 'This player has only 50 COINS.']);
    const lowW = await coinsCall(b, a.id, 'minus', 'winning', 21, 'too much');
    assert.deepEqual([lowW.status, lowW.body.have, lowW.body.msg], [409, 20, 'This player has only 20 DIAMONDS.']);
    assert.deepEqual((await coinsCall(b, a.id, 'minus', 'deposit', 50, 'all of it')).body, { ok: true, again: false, deposit: 0, winning: 20 });
    const tx = (await get(env, a, '/v1/tx')).body.rows.map((x) => [x.d, x.w, x.reason]);
    assert.deepEqual(tx, [
      [-50, 0, 'Removed by admin: all of it'],
      [-10, -10, 'Removed by admin: prize by mistake'],
      [30, 30, 'Added by admin: test'],
      [50, 0, 'Added by admin: Diwali gift'],
    ]);
    // the same op again: answered, nothing moves twice
    const op = newOp();
    await coinsCall(b, a.id, 'add', 'deposit', 7, 'once', op);
    const again = await coinsCall(b, a.id, 'add', 'deposit', 7, 'once', op);
    assert.deepEqual(again.body, { ok: true, again: true, deposit: 7, winning: 20 });
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE note = 'once'")[0].n, 1);
    const twice = await Promise.all([1, 2].map(() => coinsCall(b, a.id, 'add', 'deposit', 4, 'race', 'same-op-for-a-race-01')));
    assert.deepEqual(twice.map((x) => x.body.again).sort(), [false, true]);
    assert.deepEqual(wallet(env, a), { coins: 31, win_coins: 20, deposit: 11 });
    audit(env);
  });

  test('bad input changes nothing; a moved account is refused; a blocked one can be corrected', async () => {
    const env = freshEnv();
    const a = await player(env, 'Input');
    const b = await loggedIn(env);
    for (const [body, field] of [
      [{ action: 'add', wallet: 'deposit', amount: 5, reason: '' }, 'reason'],
      [{ action: 'add', wallet: 'deposit', amount: 5 }, 'reason'],
      [{ action: 'add', wallet: 'deposit', amount: 0, reason: 'r' }, 'amount'],
      [{ action: 'add', wallet: 'deposit', amount: -5, reason: 'r' }, 'amount'],
      [{ action: 'add', wallet: 'deposit', amount: 1.5, reason: 'r' }, 'amount'],
      [{ action: 'add', wallet: 'deposit', amount: '10', reason: 'r' }, 'amount'],
      [{ action: 'add', wallet: 'deposit', amount: 100001, reason: 'r' }, 'amount'],
      [{ action: 'add', wallet: 'gems', amount: 5, reason: 'r' }, 'wallet'],
      [{ action: 'set', wallet: 'deposit', amount: 5, reason: 'r' }, 'action'],
    ]) {
      const r = await b.post('user/coins', { id: a.id, op: newOp(), ...body });
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], JSON.stringify(body));
    }
    assert.deepEqual(wallet(env, a), { coins: 0, win_coins: 0, deposit: 0 });
    assert.equal((await coinsCall(b, 'f'.repeat(32), 'add', 'deposit', 5, 'nobody')).status, 404);
    const n = await player(env, 'NewPhone');
    give(env, a, 9);
    assert.equal((await post(env, n, '/v1/recover', { code: a.recovery })).status, 200);
    const moved = await coinsCall(b, a.id, 'add', 'deposit', 5, 'to the old phone');
    assert.deepEqual([moved.status, moved.body.err, moved.body.msg], [409, 'moved', 'This player moved to a new phone: change the coins on the new account.']);
    q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', n.id);
    assert.deepEqual((await coinsCall(b, n.id, 'minus', 'deposit', 9, 'stolen coins')).body, { ok: true, again: false, deposit: 0, winning: 0 });
    assert.equal(logRows(env, 'coins_add').length + logRows(env, 'coins_minus').length, 1);
    audit(env);
  });
});

describe('BLOCK and UNBLOCK', () => {
  test("BLOCK (a reason and the player's name) shuts the API, the relay, restore and gifts; the coins stay; UNBLOCK opens all of it again", async () => {
    const env = freshEnv();
    const a = await player(env, 'Mallory');
    const friend = await player(env, 'Friend');
    give(env, a, 40, 60);
    bought(env, friend, 20);
    assert.equal((await post(env, a, '/v1/restore/save', { dev: DEV, blob: BLOB })).status, 200);
    assert.equal(await relayLogin(env, a), 0);
    const b = await loggedIn(env);
    const blockIt = (confirm, reason = 'cheating in paid rooms', op = newOp()) => b.post('user/block', { id: a.id, reason, confirm, op });
    for (const [confirm, field] of [[undefined, 'confirm'], ['', 'confirm'], ['Mallor', 'confirm'], ['someone else', 'confirm'], [a.id.slice(0, 7), 'confirm']]) {
      const r = await blockIt(confirm);
      assert.deepEqual([r.status, r.body.field], [400, field], String(confirm));
    }
    assert.deepEqual([(await blockIt('mallory', '')).body.field], ['reason']);
    assert.equal(q1(env, 'SELECT closed FROM accounts WHERE id = ?', a.id).closed, 0, 'nothing happened yet');
    clock.add(MIN);
    const r = await blockIt('  MALLORY ');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'blocked' });
    assert.deepEqual(q1(env, 'SELECT closed, blocked, closed_at, moved_to FROM accounts WHERE id = ?', a.id), { closed: 1, blocked: 1, closed_at: T0 + MIN, moved_to: '' });
    for (const res of [await get(env, a, '/v1/me'), await hello(env, a), await get(env, a, '/v1/lobby')]) assert.deepEqual([res.status, res.body.err], [403, 'blocked']);
    assert.deepEqual([(await find(env)).status, (await find(env)).body.err], [404, 'none'], 'its restore copy is not handed out');
    assert.deepEqual([(await gift(env, friend, a, 5)).body.err], ['to'], 'no gifts to it');
    assert.equal(await relayLogin(env, a), 5, 'the relay refuses it');
    assert.deepEqual(wallet(env, a), { coins: 100, win_coins: 60, deposit: 40 }, 'its coins stay');
    const page = (await b.get('user', { id: a.id })).body;
    assert.deepEqual([page.account.state, page.block], ['blocked', { at: T0 + MIN, by: 'owner', reason: 'cheating in paid rooms' }]);
    const [row] = logRows(env, 'block');
    assert.deepEqual(row.detail, { name: 'Mallory', state: { before: 'open', after: 'blocked' }, deposit: 40, winning: 60, in_room: null });
    const twice = await blockIt('Mallory');
    assert.deepEqual([twice.status, twice.body.err, twice.body.msg], [409, 'state', 'This player is blocked already.']);
    assert.equal((await b.get('home')).body.blocked, 1);
    // UNBLOCK
    const un = await b.post('user/unblock', { id: a.id, op: newOp() });
    assert.deepEqual(un.body, { ok: true, again: false, state: 'open' });
    assert.equal((await get(env, a, '/v1/me')).status, 200);
    assert.equal((await find(env)).body.blob, BLOB);
    assert.equal((await gift(env, friend, a, 5)).status, 200);
    assert.equal(await relayLogin(env, a), 0);
    assert.deepEqual(logRows(env, 'unblock').map((x) => [x.detail.state, x.reason]), [[{ before: 'blocked', after: 'open' }, '']]);
    const not = await b.post('user/unblock', { id: a.id, op: newOp() });
    assert.deepEqual([not.status, not.body.msg], [409, 'This player is not blocked.']);
    // by the first 8 characters of the id, too
    assert.equal((await blockIt(a.id.slice(0, 8).toUpperCase())).status, 200);
    audit(env);
  });

  test('an account a recovery closed can be neither blocked nor opened: RESTORE COINS keeps its meaning', async () => {
    const env = freshEnv();
    const old = await player(env, 'Old');
    const n = await player(env, 'New');
    assert.equal((await post(env, n, '/v1/recover', { code: old.recovery })).status, 200);
    const b = await loggedIn(env);
    const blk = await b.post('user/block', { id: old.id, reason: 'r', confirm: 'Old', op: newOp() });
    assert.deepEqual([blk.status, blk.body.msg], [409, 'This player moved to a new phone: block the new account.']);
    const un = await b.post('user/unblock', { id: old.id, op: newOp() });
    assert.deepEqual([un.status, un.body.msg], [409, 'This player moved to a new phone: this account cannot be opened again.']);
    assert.deepEqual(q1(env, 'SELECT closed, blocked, moved_to FROM accounts WHERE id = ?', old.id), { closed: 1, blocked: 0, moved_to: n.id });
    assert.deepEqual((await get(env, old, '/v1/me')).body.err, 'closed', 'the game still reads "coins moved to another phone"');
    const page = (await b.get('user', { id: old.id })).body.account;
    assert.deepEqual([page.state, page.moved_to, page.moved_to_name], ['moved', n.id, 'New']);
    assert.deepEqual((await b.get('user', { id: n.id })).body.moved_from.map((x) => [x.id, x.name]), [[old.id, 'Old']]);
  });
});

describe('DELETE', () => {
  test('refused while the player is in a paid room, hosts one, or may still get a payment; the confirm is checked', async () => {
    const env = freshEnv();
    const host = await player(env, 'Host');
    const guest = await player(env, 'Guest');
    give(env, host, 50);
    give(env, guest, 50);
    const tid = await challenge(env, host, [guest]);
    const b = await loggedIn(env);
    const del = (p, confirm, op = newOp()) => b.post('user/delete', { id: p.id, reason: 'asked to', confirm, op });
    for (const p of [host, guest]) {
      const r = await del(p, p.name);
      assert.deepEqual([r.status, r.body.err, r.body.msg], [409, 'busy', 'This player is in a paid room: FORCE REFUND it or wait for it to end.'], p.name);
    }
    assert.equal((await post(env, host, `/v1/t/${tid}/cancel`)).status, 200);
    clock.add(MIN);
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires) VALUES ('WA0000000000000000000000BB', ?, 'c100', 100, '10.00', 'k', 'u', 'pending', ?, ?)", guest.id, Date.now(), Date.now() + 15 * MIN);
    const pending = await del(guest, 'Guest');
    assert.deepEqual([pending.status, pending.body.err, pending.body.count, pending.body.until], [409, 'orders', 1, Date.now() + DAY]);
    assert.deepEqual([(await del(host, 'Hos')).body.field], ['confirm']);
    clock.add(DAY);
    assert.equal((await del(guest, 'GUEST')).status, 401, 'a day later the session has ended (12 h at most)');
    await b.login();
    const open = await del(guest, 'GUEST');
    assert.deepEqual([open.status, open.body.err], [409, 'orders'], 'a day later the order is open until its last check is answered');
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakeGateway();
    try {
      await worker.scheduled({}, env); // TranzUPI: no payment: closed
    } finally {
      gw.restore();
    }
    assert.equal((await del(guest, 'GUEST')).status, 200, 'then the delete goes ahead (a payment that still comes: the orphan tests below)');
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_log WHERE action = ?', 'delete')[0].n, 1);
    audit(env);
  });

  test('waits while a coin order of the player is open: a day after it was made, 72 hours after a FAILURE, while TranzUPI does not answer up to a time that does not move; the page says so', async () => {
    const env = freshEnv();
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakeGateway();
    try {
      const p = await player(env, 'Buyer');
      const b = await loggedIn(env);
      const del = () => b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'Buyer', op: newOp() });
      const page = async () => (await b.get('user', { id: p.id })).body.account.open_orders;
      const refused = async (count, until) => {
        const r = await del();
        assert.deepEqual([r.status, r.body.err, r.body.count, r.body.until], [409, 'orders', count, until], JSON.stringify(r.body));
        assert.deepEqual(await page(), { count, until }, 'the page says the same');
        return r.body.msg;
      };
      assert.deepEqual(await page(), { count: 0, until: 0 });
      // a paid order and one whose QR could not be shown (closed at once) hold nothing
      await buyCoins(env, p, 'p10');
      q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, closed_at) VALUES ('WA0000000000000000000000NQ', ?, 'p10', 10, '10.00', 'k', 'u', 'pending', ?, ?, ?)",
        p.id, Date.now(), Date.now(), Date.now());
      assert.deepEqual(await page(), { count: 0, until: 0 });
      // an order nobody paid yet: checked until a day after it was made
      const made = Date.now();
      const one = (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
      assert.equal(await refused(1, made + DAY), `A coin payment may still come in: the server checks it until about ${istTime(made + DAY)}. Delete after that.`);
      // two hours later TranzUPI says FAILURE for another: checked until 72 hours after that
      clock.add(120 * MIN);
      const two = (await post(env, p, '/v1/buy', { pack: 'p100' })).body.oid;
      gw.status[two] = 'FAILURE';
      assert.equal((await get(env, p, `/v1/buy/${two}`)).body.state, 'failed');
      const failedAt = Date.now();
      const last = failedAt + FAILED_CHECKS.at(-1);
      await b.login(); // (a panel session ends after 2 idle hours, 12 hours at most)
      assert.equal(await refused(2, last), `2 coin payments may still come in: the server checks them until about ${istTime(last)}. Delete after that.`);
      // the cron's checks: the first is closed after its last (no payment came), the failed one stays watched
      clock.set(made + DAY + MIN);
      await worker.scheduled({}, env);
      assert.ok(q1(env, 'SELECT closed_at FROM pay_orders WHERE oid = ?', one).closed_at > 0);
      await b.login();
      await refused(1, last);
      // TranzUPI does not answer at the failed one's last check: it stays open, asked again later;
      // the delete waits for TranzUPI's answer until ORDER_GIVE_UP after that last check at the
      // most, a time each further check leaves as it is
      clock.set(last + MIN);
      gw.down = true;
      await worker.scheduled({}, env);
      const again = q1(env, 'SELECT next_check FROM pay_orders WHERE oid = ?', two).next_check;
      assert.equal(again, last + MIN + MISS_WAIT);
      const end = last + ORDER_GIVE_UP;
      const waits = `A coin payment may still come in: the payment service has not answered about it since its last check, so the server waits for its answer until about ${istTime(end)} at the most. Delete after that.`;
      await b.login();
      assert.equal(await refused(1, end), waits);
      clock.set(again);
      await worker.scheduled({}, env);
      assert.ok(q1(env, 'SELECT next_check FROM pay_orders WHERE oid = ?', two).next_check > again, 'asked again later');
      assert.equal(await refused(1, end), waits, 'the same time');
      assert.equal(logRows(env, 'delete').length, 0, 'nothing deleted');
      // TranzUPI answers (still FAILURE): closed, final; the delete goes ahead
      gw.down = false;
      clock.set(q1(env, 'SELECT next_check FROM pay_orders WHERE oid = ?', two).next_check);
      await worker.scheduled({}, env);
      await b.login();
      assert.deepEqual(q(env, 'SELECT state, closed_at > 0 AS closed FROM pay_orders WHERE oid IN (?, ?) ORDER BY created', one, two), [
        { state: 'pending', closed: 1 }, { state: 'failed', closed: 1 },
      ]);
      assert.deepEqual(await page(), { count: 0, until: 0 });
      assert.deepEqual((await del()).body, { ok: true, again: false, deleted: true });
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('an order TranzUPI never answers usably holds the delete until ORDER_GIVE_UP after its last check at the most, a time that does not move; the cron closes it then and the delete goes ahead; a payment confirmed later is an orphan', async (t) => {
    t.mock.method(console, 'warn', () => {});
    const env = freshEnv();
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakeGateway();
    try {
      const p = await player(env, 'Stuck');
      const made = Date.now();
      const oid = (await post(env, p, '/v1/buy', { pack: 'p10' })).body.oid;
      gw.odd = true; // every check from now on: 'Order not found'
      const last = made + ORDER_CHECKS.at(-1);
      const end = last + ORDER_GIVE_UP;
      const o = () => q1(env, 'SELECT state, next_check, closed_at, misses FROM pay_orders WHERE oid = ?', oid);
      const b = await loggedIn(env);
      const tryDelete = async () => {
        await b.login(); // (a panel session ends after 2 idle hours, 12 hours at most)
        return b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'Stuck', op: newOp() });
      };
      const waits = `A coin payment may still come in: the payment service has not answered about it since its last check, so the server waits for its answer until about ${istTime(end)} at the most. Delete after that.`;
      let n = 0;
      let tries = 0;
      const told = new Set();
      while (o().next_check < end && n < 200) {
        clock.set(o().next_check);
        await worker.scheduled({}, env);
        n++;
        if (Date.now() > last && n % 5 === 0) {
          const r = await tryDelete();
          assert.deepEqual([r.status, r.body.err, r.body.count, r.body.until], [409, 'orders', 1, end], JSON.stringify(r.body));
          told.add(r.body.msg);
          tries++;
        }
      }
      assert.ok(tries >= 5, `${tries} tries over the week`);
      assert.deepEqual([...told], [waits], 'always the same words and time, each check');
      assert.deepEqual([o().state, o().next_check, o().closed_at], ['pending', end, 0], 'its last ask: at the end');
      // past the end, the cron not there yet: a few minutes
      clock.set(end + MIN);
      const soon = await tryDelete();
      assert.deepEqual([soon.status, soon.body.until, soon.body.msg], [409, end, 'A coin payment may still come in: the payment service has not answered about it yet. Try again in a few minutes.']);
      // the cron's check: no usable answer, closed; the delete goes ahead
      await worker.scheduled({}, env);
      assert.deepEqual([o().state, o().closed_at, o().next_check], ['pending', end + MIN, 0]);
      await b.login();
      assert.deepEqual((await b.get('user', { id: p.id })).body.account.open_orders, { count: 0, until: 0 });
      const del = await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'Stuck', op: newOp() });
      assert.deepEqual(del.body, { ok: true, again: false, deleted: true });
      // TranzUPI confirms a payment for it after all: no account to take it, an orphan to refund
      gw.odd = false;
      gw.status[oid] = 'SUCCESS';
      clock.add(MIN);
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state, 'orphan');
      assert.deepEqual((await b.get('home')).body.orphans, { n: 1, inr: '10.00' });
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('an open order made before ORDERS_WATCHED_FROM holds nothing: the owner settles it by hand and no check will end it; the page shows it as his; a payment its webhook still brings after the delete is an orphan', async () => {
    // an account of 2 Dec with two orders as an older wa-api left them: one TranzUPI said FAILURE
    // for, one nobody paid, both open (next_check 0)
    clock.set(ORDERS_WATCHED_FROM - 8 * DAY);
    const env = adminEnv({ TEST_MODE: 'false' });
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakePay(); // (gw.asked: every order TranzUPI was asked about)
    try {
      const p = await player(env, 'Early');
      const [failed, pending] = ['WA0000000000000000000000E1', 'WA0000000000000000000000E2'];
      const made = (oid, state, at) => q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
        VALUES (?, ?, 'p10', 10, '10.00', 'k', 'u', ?, ?, ?)`, oid, p.id, state, at, at + 3 * MIN);
      made(failed, 'failed', ORDERS_WATCHED_FROM - 7 * DAY);
      made(pending, 'pending', ORDERS_WATCHED_FROM - 6 * DAY);
      clock.set(T0);
      const later = await player(env, 'Later');
      const fresh = (await post(env, later, '/v1/buy', { pack: 'p10' })).body.oid;
      const b = await loggedIn(env);
      const page = (await b.get('user', { id: p.id })).body;
      assert.deepEqual(page.account.open_orders, { count: 0, until: 0 }, 'nothing to wait for');
      assert.deepEqual(page.orders.map((o) => [o.oid, o.state, o.open, o.next_check, o.by_hand, o.reason]), [
        [pending, 'expired', false, 0, true, 'The payment service never confirmed a payment for this QR, so no coins were added.'],
        [failed, 'failed', false, 0, true, 'Payment failed. If money left your bank, your bank returns it.'],
      ]);
      const listed = (await b.get('orders', { q: fresh })).body.list;
      assert.deepEqual(listed.map((o) => [o.oid, o.open, o.next_check, o.by_hand]), [[fresh, true, T0 + ORDER_CHECKS[0], false]]);
      // a new order still holds its account's delete; the older ones do not
      const held = await b.post('user/delete', { id: later.id, reason: 'asked to', confirm: 'Later', op: newOp() });
      assert.deepEqual([held.status, held.body.err, held.body.count, held.body.until], [409, 'orders', 1, T0 + DAY]);
      const del = await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'Early', op: newOp() });
      assert.deepEqual(del.body, { ok: true, again: false, deleted: true });
      // the cron asks only about the new order; TranzUPI's webhook still brings a payment for an
      // older one: no account to take it, an orphan to refund
      clock.add(MIN);
      await worker.scheduled({}, env);
      gw.status[failed] = 'SUCCESS';
      gw.amounts[failed] = '10.00';
      gw.vkey[failed] = 'k';
      assert.deepEqual(await webhook(env, gw, failed), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', failed).state, 'orphan');
      assert.deepEqual((await b.get('home')).body.orphans, { n: 1, inr: '10.00' });
      assert.deepEqual(gw.asked, [fresh, failed], 'the cron asked about the new order, the webhook about its own; nothing about the pending one');
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('rejects the waiting withdrawals (coins back), writes off the rest, deletes the restore copy and the account; the books stay; the phone can start again', async () => {
    const env = freshEnv({ signup_bonus: 10, withdraw_min_bought: 0 }); // (no purchase needed for its requests)
    const a = await player(env, 'Gone');
    const friend = await player(env, 'Friend');
    bought(env, a, 5);
    give(env, a, 15, 250);
    assert.equal((await gift(env, a, friend, 5)).status, 200);
    const w1 = await post(env, a, '/v1/withdraw', { upi: 'gone@ybl', amount: 100 });
    clock.add(MIN);
    const w2 = await post(env, a, '/v1/withdraw', { upi: 'gone@ybl', amount: 100 });
    assert.equal((await post(env, a, '/v1/restore/save', { dev: DEV, blob: BLOB })).status, 200);
    // (the same phone had the friend's account too: which accounts a phone has had, table phones)
    q(env, 'INSERT INTO phones (phone, pid, first, last) SELECT phone, ?, first, last FROM phones WHERE pid = ?', friend.id, a.id);
    assert.equal(q(env, 'SELECT * FROM phones').length, 2);
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr) VALUES ('WA0000000000000000000000CC', ?, 'c100', 100, '10.00', 'k', 'u', 'paid', ?, ?, ?, 'UTR1')", a.id, T0, T0 + MIN, T0);
    assert.deepEqual(wallet(env, a), { coins: 75, win_coins: 50, deposit: 25 }, '10 bonus + 5 bought + 15 - 5 deposit; 250 - 200 winning');
    const b = await loggedIn(env);
    clock.add(MIN);
    const op = newOp();
    const r = await b.post('user/delete', { id: a.id, reason: 'asked to be removed', confirm: 'gone', op });
    assert.deepEqual(r.body, { ok: true, again: false, deleted: true });
    assert.equal(q1(env, 'SELECT id FROM accounts WHERE id = ?', a.id), null, 'the account row is gone');
    assert.deepEqual(q(env, 'SELECT * FROM restores'), [], 'and its restore copy');
    assert.deepEqual(q(env, 'SELECT pid FROM phones'), [{ pid: friend.id }], 'and which phones it was on');
    assert.deepEqual(q(env, 'SELECT wid, state, note, by, done_at FROM withdrawals ORDER BY created'), [
      { wid: w1.body.wid, state: 'rejected', note: 'Account deleted: asked to be removed', by: 'owner', done_at: Date.now() },
      { wid: w2.body.wid, state: 'rejected', note: 'Account deleted: asked to be removed', by: 'owner', done_at: Date.now() },
    ]);
    const [log] = logRows(env, 'delete');
    assert.deepEqual(q(env, "SELECT kind, d, pd, w, ref, bal, note FROM ledger WHERE pid = ? AND kind IN ('withdraw_back', 'writeoff') ORDER BY n", a.id), [
      { kind: 'withdraw_back', d: 100, pd: 0, w: 100, ref: w1.body.wid, bal: 175, note: 'Account deleted: asked to be removed' },
      { kind: 'withdraw_back', d: 100, pd: 0, w: 100, ref: w2.body.wid, bal: 275, note: 'Account deleted: asked to be removed' },
      { kind: 'writeoff', d: -275, pd: 0, w: -250, ref: `L${log.n}`, bal: 0, note: 'asked to be removed' },
    ]);
    assert.deepEqual(log.detail, {
      name: 'Gone', created: T0, state: 'open', deposit: 25, winning: 50, paid_coins: 0, withdrawals_rejected: 2, back_to: null,
      written_off: { deposit: 25, winning: 250, paid_coins: 0 },
    });
    assert.deepEqual(q(env, 'SELECT kind FROM ledger WHERE pid = ? ORDER BY n', a.id).map((x) => x.kind), [
      'bonus', 'buy', 'admin', 'gift', 'withdraw', 'withdraw', 'withdraw_back', 'withdraw_back', 'writeoff',
    ], 'its history stays for the books');
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM pay_orders WHERE pid = ?', a.id)[0].n, 1, 'and its orders');
    assert.deepEqual((await b.get('withdrawals', { state: 'rejected' })).body.list.map((x) => [x.player, x.bought_inr]), [['deleted', null], ['deleted', null]]);
    assert.deepEqual((await get(env, friend, '/v1/tx')).body.rows.map((x) => x.reason), ['Gift from Gone', 'Welcome bonus'], "the other side's history keeps the name");
    audit(env);
    // the same op again: answered, nothing else happens
    assert.deepEqual((await b.post('user/delete', { id: a.id, reason: 'asked to be removed', confirm: 'gone', op })).body, { ok: true, again: true, deleted: true });
    // the panel still shows what happened
    const page = (await b.get('user', { id: a.id })).body;
    assert.deepEqual([page.account, page.deleted], [null, { at: Date.now(), by: 'owner', reason: 'asked to be removed', name: 'Gone' }]);
    assert.equal(page.ledger.list[0].reason, 'Removed (account deleted): asked to be removed');
    assert.deepEqual((await b.get('users', { q: 'Gone' })).body.list, []);
    assert.equal((await b.get('home')).body.accounts, 1);
    // that phone starts again as a new player
    const again = await hello(env, a);
    assert.deepEqual([again.status, again.body.fresh, again.body.bonus, again.body.coins], [200, true, 10, 10]);
    const gone = await b.post('user/delete', { id: friend.id, reason: 'x', confirm: 'nope', op: newOp() });
    assert.equal(gone.body.field, 'confirm');
    audit(env);
  });

  test('never a blocked player (its phone would be back at once as a new player): 409 "blocked"; UNBLOCK, then DELETE', async () => {
    const env = freshEnv({ signup_bonus: 10 });
    const x = await player(env, 'Cheater');
    give(env, x, 30);
    const b = await loggedIn(env);
    assert.equal((await b.post('user/block', { id: x.id, reason: 'cheating', confirm: 'Cheater', op: newOp() })).status, 200);
    const op = newOp();
    const r = await b.post('user/delete', { id: x.id, reason: 'cheating', confirm: 'Cheater', op });
    assert.deepEqual([r.status, r.body.err], [409, 'blocked']);
    // (the block is what keeps the player out: UNBLOCK, then DELETE, lets the same phone back in)
    assert.equal(
      r.body.msg,
      'No DELETE while blocked: the phone would come back at once as a new player, with the welcome bonus. ' +
        'To keep the player out, keep the block. To let the phone start fresh: UNBLOCK, then DELETE.',
    );
    assert.deepEqual(q1(env, 'SELECT closed, blocked, coins FROM accounts WHERE id = ?', x.id), { closed: 1, blocked: 1, coins: 40 }, 'still blocked, the coins kept');
    assert.deepEqual(logRows(env, 'delete'), [], 'no audit row');
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'writeoff'")[0].n, 0);
    // the phone stays out: no new account, no second welcome bonus
    assert.deepEqual([(await get(env, x, '/v1/me')).body.err, (await hello(env, x)).status], ['blocked', 403]);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE pid = ? AND kind = 'bonus'", x.id)[0].n, 1);
    // the same op after an UNBLOCK is a new try: it deletes
    assert.equal((await b.post('user/unblock', { id: x.id, reason: 'to delete', op: newOp() })).status, 200);
    assert.deepEqual((await b.post('user/delete', { id: x.id, reason: 'cheating', confirm: 'Cheater', op })).body, { ok: true, again: false, deleted: true });
    assert.equal(q1(env, 'SELECT id FROM accounts WHERE id = ?', x.id), null);
    audit(env);
  });

  test('deleting an account a recovery closed sends its waiting withdrawals back to the phone the player uses now', async () => {
    const env = freshEnv();
    const old = await player(env, 'OldOne');
    give(env, old, 0, 120);
    const w = await post(env, old, '/v1/withdraw', { upi: 'old@ybl', amount: 100 });
    const n = await player(env, 'NewOne');
    assert.equal((await post(env, n, '/v1/recover', { code: old.recovery })).status, 200);
    assert.deepEqual(wallet(env, n), { coins: 20, win_coins: 20, deposit: 0 });
    const b = await loggedIn(env);
    const r = await b.post('user/delete', { id: old.id, reason: 'old phone', confirm: 'OldOne', op: newOp() });
    assert.deepEqual(r.body, { ok: true, again: false, deleted: true });
    assert.deepEqual(wallet(env, n), { coins: 120, win_coins: 120, deposit: 0 });
    assert.deepEqual(q1(env, 'SELECT state, note FROM withdrawals WHERE wid = ?', w.body.wid), { state: 'rejected', note: 'Account deleted: old phone' });
    assert.equal((await get(env, n, '/v1/tx')).body.rows[0].reason, 'Withdrawal rejected: Account deleted: old phone');
    const [log] = logRows(env, 'delete');
    assert.deepEqual([log.detail.state, log.detail.back_to, log.detail.written_off], ['moved', n.id, { deposit: 0, winning: 0, paid_coins: 0 }]);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'writeoff'")[0].n, 0, 'nothing left to write off');
    assert.equal(await relayLogin(env, old), 5);
    audit(env);
  });

  test("the page tells the DELETE sheet what a delete writes off: the waiting withdrawals' diamonds too, or where they go", async () => {
    // 35 deposit coins and 3,000 diamonds won, 1,500 of them asked as a withdrawal
    const env = freshEnv({ signup_bonus: 0, withdraw_amounts: [100, 1500], withdraw_min_bought: 0 }); // (no purchase needed for its requests)
    const wally = await player(env, 'Wally');
    give(env, wally, 35, 3000);
    assert.equal((await post(env, wally, '/v1/withdraw', { upi: 'wally@ybl', amount: 1500 })).status, 200);
    const b = await loggedIn(env);
    let acc = (await b.get('user', { id: wally.id })).body.account;
    assert.deepEqual([acc.deposit, acc.winning, acc.waiting], [35, 1500, { count: 1, amount: 1500, to: wally.id, to_name: 'Wally' }]);
    // what the sheet shows (ui/panel.js writeOff): the waiting ones come back here, so they go with the rest
    const shown = { deposit: acc.deposit, winning: acc.winning + (acc.waiting.to === acc.id ? acc.waiting.amount : 0) };
    assert.deepEqual(shown, { deposit: 35, winning: 3000 });
    assert.equal((await b.post('user/delete', { id: wally.id, reason: 'asked to', confirm: 'Wally', op: newOp() })).status, 200);
    assert.deepEqual(logRows(env, 'delete')[0].detail.written_off, { ...shown, paid_coins: 0 });
    assert.deepEqual(q1(env, "SELECT d, w FROM ledger WHERE pid = ? AND kind = 'writeoff'", wally.id), { d: -3035, w: -3000 });

    // moved by a recovery: they go back to the account the player uses now (named), not written off
    const old = await player(env, 'OldOne');
    give(env, old, 0, 120);
    assert.equal((await post(env, old, '/v1/withdraw', { upi: 'old@ybl', amount: 100 })).status, 200);
    const n = await player(env, 'NewOne');
    assert.equal((await post(env, n, '/v1/recover', { code: old.recovery })).status, 200);
    acc = (await b.get('user', { id: old.id })).body.account;
    assert.deepEqual([acc.state, acc.deposit, acc.winning, acc.waiting], ['moved', 0, 0, { count: 1, amount: 100, to: n.id, to_name: 'NewOne' }]);

    // the account it moved to is gone: nowhere to go back to (to: null), and the delete is refused until they are answered
    assert.equal((await b.post('user/delete', { id: n.id, reason: 'start again', confirm: 'NewOne', op: newOp() })).status, 200);
    acc = (await b.get('user', { id: old.id })).body.account;
    assert.deepEqual(acc.waiting, { count: 1, amount: 100, to: null, to_name: null });
    const refused = await b.post('user/delete', { id: old.id, reason: 'old phone', confirm: 'OldOne', op: newOp() });
    assert.deepEqual([refused.status, refused.body.err, refused.body.msg], [409, 'gone', 'Answer the waiting withdrawals first: the new account is gone, so their diamonds have nowhere to go.']);

    // none waiting
    const calm = await player(env, 'Calm');
    assert.deepEqual((await b.get('user', { id: calm.id })).body.account.waiting, { count: 0, amount: 0, to: calm.id, to_name: 'Calm' });
    audit(env);
  });
});

// A payment that comes after a DELETE (TranzUPI's webhook for an order its checks had closed, pending
// or failed): a stand-in for TranzUPI that knows each order's amount (gw.down: it does not answer
// check-order-status), and its webhook.
function fakeGateway() {
  const gw = { status: {}, amounts: {}, real: globalThis.fetch };
  globalThis.fetch = async (url, init = {}) => {
    const u = String(url);
    const f = new URLSearchParams(String(init.body ?? ''));
    if (u.endsWith('/api/create-order')) {
      gw.amounts[f.get('order_id')] = f.get('amount');
      gw.vkey = { ...gw.vkey, [f.get('order_id')]: f.get('verify_key') };
      return Response.json({ status: true, result: { orderId: f.get('order_id'), payment_url: 'https://tranzupi.com/pay/TOKEN9' } });
    }
    if (u === 'https://tranzupi.com/pay/TOKEN9') return new Response('<img id="qr-image" src="data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=" alt="">');
    if (u.endsWith('/api/check-order-status')) {
      if (gw.down) throw new Error('TranzUPI does not answer');
      if (gw.odd) return Response.json({ status: false, message: 'Order not found' }); // (a reply that says nothing usable)
      const oid = f.get('order_id');
      return Response.json({ status: 'COMPLETED', result: { orderId: oid, status: gw.status[oid] ?? 'PENDING', amount: gw.amounts[oid], utr: `UTR${oid.slice(-6)}` } });
    }
    throw new Error(`unexpected fetch ${u}`);
  };
  gw.restore = () => {
    globalThis.fetch = gw.real;
  };
  return gw;
}
const webhook = async (env, gw, oid) => {
  const res = await worker.fetch(new Request('https://wa-api.example/ntoaa/api/payment-webhook', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ order_id: oid, amount: gw.amounts[oid], verify_key: gw.vkey[oid], status: 'SUCCESS' }).toString(),
  }), env);
  return [res.status, await res.text()];
};
const buyRows = (env, oid) => q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' AND ref = ?", oid);

describe('a payment after a DELETE', () => {
  test('adds no coins: the order becomes orphan (UTR and time kept), ORDERS and HOME show it to refund by UPI; when the phone comes back, its new account gets them', async () => {
    const env = freshEnv();
    env.TRANZUPI_KEY = 'k-test';
    env.CREDIT_ON_RETURN = 'true'; // (THE CREDIT ON RETURN, MONEY_AUTO D13: off unless the Worker variable is on)
    const gw = fakeGateway();
    try {
      const a = await player(env, 'Payer');
      const keep = await player(env, 'Keeper');
      // an order nobody paid, and one TranzUPI said FAILURE for a day later: the delete goes ahead
      // once the cron's last check of each closed it (no payment came by then)
      const old = (await post(env, a, '/v1/buy', { pack: 'p10' })).body.oid;
      clock.add(DAY);
      const failed = (await post(env, a, '/v1/buy', { pack: 'p100' })).body.oid;
      assert.deepEqual([gw.amounts[old], gw.amounts[failed]], ['10.00', '100.00']);
      gw.status[failed] = 'FAILURE';
      assert.equal((await get(env, a, `/v1/buy/${failed}`)).body.state, 'failed');
      clock.add(FAILED_CHECKS.at(-1) + MIN);
      await worker.scheduled({}, env);
      assert.deepEqual(q(env, 'SELECT state, closed_at FROM pay_orders ORDER BY created'), [
        { state: 'pending', closed_at: Date.now() }, { state: 'failed', closed_at: Date.now() },
      ]);
      const b = await loggedIn(env);
      const del = await b.post('user/delete', { id: a.id, reason: 'asked to', confirm: 'Payer', op: newOp() });
      assert.deepEqual(del.body, { ok: true, again: false, deleted: true }, 'no open order: the delete goes ahead');
      audit(env);

      // TranzUPI says SUCCESS for both after all
      clock.add(MIN);
      const at = Date.now();
      gw.status[failed] = 'SUCCESS';
      gw.status[old] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, failed), [200, 'OK']);
      assert.deepEqual(await webhook(env, gw, old), [200, 'OK']);
      const orders = q(env, 'SELECT oid, state, paid_at, utr FROM pay_orders ORDER BY created');
      assert.deepEqual(orders, [
        { oid: old, state: 'orphan', paid_at: at, utr: `UTR${old.slice(-6)}` },
        { oid: failed, state: 'orphan', paid_at: at, utr: `UTR${failed.slice(-6)}` },
      ]);
      assert.equal(q1(env, 'SELECT id FROM accounts WHERE id = ?', a.id), null, 'no account was made for the coins');
      assert.deepEqual([...buyRows(env, old), ...buyRows(env, failed)], [], 'no buy row anywhere');
      audit(env);
      // the same webhook again, and the cron: nothing changes
      clock.add(MIN);
      assert.deepEqual(await webhook(env, gw, failed), [200, 'OK'], 'answered, so TranzUPI stops sending it');
      await worker.scheduled({}, env);
      assert.deepEqual(q(env, 'SELECT oid, state, paid_at, utr FROM pay_orders ORDER BY created'), orders);
      audit(env);

      // the panel: HOME shows the money to send back, ORDERS the orders, apart from the paid ones
      const home = (await b.get('home')).body;
      assert.deepEqual([home.orphans, home.orders_today], [{ n: 2, inr: '110.00' }, { n: 0, inr: '0.00' }]);
      const list = (await b.get('orders', { state: 'orphan' })).body.list;
      assert.deepEqual(list.map((o) => [o.oid, o.state, o.name, o.inr, o.utr, o.paid_at]), [
        [failed, 'orphan', null, '100.00', `UTR${failed.slice(-6)}`, at],
        [old, 'orphan', null, '10.00', `UTR${old.slice(-6)}`, at],
      ]);
      assert.deepEqual((await b.get('orders', { state: 'paid' })).body.list, []);
      assert.deepEqual((await b.get('user', { id: a.id })).body.orders.map((o) => o.state), ['orphan', 'orphan']);

      // until its phone comes back, an orphan order is nobody's coins and no purchase
      assert.deepEqual(wallet(env, keep), { coins: 0, win_coins: 0, deposit: 0 }, 'nobody else got them');
      assert.deepEqual(q(env, 'SELECT bought_paise FROM accounts').map((x) => x.bought_paise), [0]);

      // the phone comes back later (the same id): the call that makes its new account credits both
      // orders to it (MONEY_AUTO D13, the credit on return): paid, one buy row each, BOUGHT; paid_at
      // is that moment (the new account's life), orphan_at keeps when the payment came
      clock.add(MIN);
      const back = await hello(env, a);
      const now = Date.now();
      assert.deepEqual([back.status, back.body.fresh, back.body.coins, back.body.bought], [200, true, 110, 110]);
      assert.deepEqual(q(env, 'SELECT oid, state, paid_at, orphan_at, utr FROM pay_orders ORDER BY created'), [
        { oid: old, state: 'paid', paid_at: now, orphan_at: at, utr: `UTR${old.slice(-6)}` },
        { oid: failed, state: 'paid', paid_at: now, orphan_at: at, utr: `UTR${failed.slice(-6)}` },
      ]);
      assert.deepEqual([...buyRows(env, old), ...buyRows(env, failed)], [{ pid: a.id, d: 10 }, { pid: a.id, d: 100 }], 'one buy row each');
      assert.deepEqual((await get(env, a, `/v1/buy/${failed}`)).body.state, 'paid');
      const tx = (await get(env, a, '/v1/tx')).body;
      assert.deepEqual(tx.orders.map((o) => o.state), ['paid', 'paid']);
      assert.deepEqual(tx.rows.map((x) => [x.d, x.reason]), [[100, 'Coins bought (UPI ₹100.00)'], [10, 'Coins bought (UPI ₹10.00)']]);
      assert.deepEqual(wallet(env, a), { coins: 110, win_coins: 0, deposit: 110 });
      assert.deepEqual(wallet(env, keep), { coins: 0, win_coins: 0, deposit: 0 }, 'nobody else got them');
      assert.equal((await get(env, a, '/v1/me')).body.bought, 110);
      assert.equal((await b.get('user', { id: a.id })).body.account.bought_inr, '110.00');
      // nothing left to refund
      assert.deepEqual((await b.get('home')).body.orphans, { n: 0, inr: '0.00' });
      assert.deepEqual((await b.get('orders', { state: 'orphan' })).body.list, []);
      audit(env);
    } finally {
      gw.restore();
    }
  });

  test('when the phone came back before the payment, the coins go to its new account, once', async () => {
    const env = freshEnv();
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakeGateway();
    try {
      const a = await player(env, 'Comeback');
      const oid = (await post(env, a, '/v1/buy', { pack: 'p100' })).body.oid;
      assert.equal(gw.amounts[oid], '100.00');
      clock.add(DAY + MIN);
      await worker.scheduled({}, env); // its last check: no payment yet, closed
      const b = await loggedIn(env);
      assert.equal((await b.post('user/delete', { id: a.id, reason: 'asked to', confirm: 'Comeback', op: newOp() })).status, 200);
      assert.equal((await hello(env, a)).status, 200, 'the same phone, a new account with the same id');
      gw.status[oid] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.deepEqual(await webhook(env, gw, oid), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', oid).state, 'paid');
      assert.deepEqual(buyRows(env, oid), [{ pid: a.id, d: 100 }], 'one buy row');
      assert.deepEqual(wallet(env, a), { coins: 100, win_coins: 0, deposit: 100 });
      assert.equal((await get(env, a, '/v1/me')).body.bought, 100, 'bought by its new account (once)');
      assert.deepEqual((await b.get('home')).body.orphans, { n: 0, inr: '0.00' });
      audit(env);
    } finally {
      gw.restore();
    }
  });
});

test("the phone a DELETE let start again has the day's limits of a new player (gifts, withdrawals, orders)", async () => {
  const env = freshEnv({ gift_daily_max: 20, withdraw_min_bought: 0 }); // (no purchase needed for its requests)
  env.TRANZUPI_KEY = 'k-test';
  const gw = fakeGateway();
  try {
    const a = await player(env, 'Again');
    const friend = await player(env, 'Pal');
    bought(env, a, 30); // (only coins an account bought can be sent)
    give(env, a, 0, 100 * WITHDRAWS_PER_DAY);
    // the old account used up today's limits
    for (let i = 0; i < 2; i++) assert.equal((await gift(env, a, friend, 10)).status, 200);
    assert.deepEqual([(await gift(env, a, friend, 1)).body.err], ['cap']);
    for (let i = 0; i < WITHDRAWS_PER_DAY; i++) assert.equal((await post(env, a, '/v1/withdraw', { upi: 'again@ybl', amount: 100 })).status, 200);
    assert.equal((await post(env, a, '/v1/withdraw', { upi: 'again@ybl', amount: 100 })).body.err, 'slow');
    clock.add(30 * MIN);
    // (paid at once: an open order would hold the delete)
    for (let i = 0; i < ORDERS_PER_DAY; i++) await buyCoins(env, a, 'p10');
    assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).body.err, 'slow');
    clock.add(MIN);
    const b = await loggedIn(env);
    assert.equal((await b.post('user/delete', { id: a.id, reason: 'start again', confirm: 'Again', op: newOp() })).status, 200);
    clock.add(MIN);
    // the same phone, the same day: a new account with the same id; only its own rows count
    const back = await hello(env, a);
    assert.equal(back.body.fresh, true);
    bought(env, a, 30);
    give(env, a, 0, 100);
    assert.equal((await gift(env, a, friend, 10)).status, 200, 'the gift cap counts only the new account');
    assert.equal((await gift(env, a, friend, 10)).status, 200);
    const capped = await gift(env, a, friend, 1);
    assert.deepEqual([capped.status, capped.body.err, capped.body.left], [429, 'cap', 0], 'and it still holds for the new account');
    assert.equal((await post(env, a, '/v1/withdraw', { upi: 'again@ybl', amount: 100 })).status, 200, 'its own first withdrawal request');
    const order = await post(env, a, '/v1/buy', { pack: 'p10' });
    assert.equal(order.status, 200, JSON.stringify(order.body));
    assert.deepEqual([order.body.coins, order.body.inr], [10, '10.00']);
    assert.deepEqual(wallet(env, a), { coins: back.body.coins + 10, win_coins: 0, deposit: back.body.coins + 10 }, 'its welcome coins + 30 bought - 20 gifted; 100 asked for');
    audit(env);
  } finally {
    gw.restore();
  }
});

test("RESTORE COINS after a DELETE: only each account's own rows count for the welcome bonus (one per player)", async () => {
  const env = freshEnv({ signup_bonus: 10 });
  const b = await loggedIn(env);
  const del = async (p) => assert.equal((await b.post('user/delete', { id: p.id, reason: 'start again', confirm: p.name, op: newOp() })).status, 200);
  const bonusRows = (p) => q(env, "SELECT d, ref, bal, note FROM ledger WHERE pid = ? AND kind = 'bonus' ORDER BY n", p.id);
  // a phone the panel deleted once came back: a new account with the same id and a welcome bonus
  // again (the deleted one's was written off with it)
  const back = await player(env, 'Back');
  clock.add(MIN);
  await del(back);
  clock.add(MIN);
  const again = await hello(env, back);
  assert.deepEqual([again.body.fresh, again.body.bonus, again.body.coins], [true, 10, 10]);
  give(env, back, 30);
  const old = await player(env, 'OldPhone');
  clock.add(MIN);
  const r = await post(env, back, '/v1/recover', { code: old.recovery });
  assert.deepEqual([r.status, r.body.coins, r.body.win_coins], [200, 40, 0], "10 + 30 + 10 moved - its own 10 (not the deleted account's 10 too)");
  assert.deepEqual(bonusRows(back), [
    { d: 10, ref: '', bal: 10, note: '' },
    { d: 10, ref: '', bal: 10, note: '' },
    { d: -10, ref: old.id, bal: 40, note: 'one per player' },
  ]);
  assert.deepEqual((await get(env, back, '/v1/tx')).body.rows[0].reason, 'Welcome bonus taken back (one per player)');
  // an old account whose phone came back without a welcome bonus (signup_bonus 0 then): the
  // deleted account's bonus is not its own, so the new phone keeps its bonus
  const twice = await player(env, 'Twice');
  clock.add(MIN);
  await del(twice);
  setCfg(env, 'signup_bonus', 0);
  clock.add(MIN);
  const twiceBack = await hello(env, twice);
  assert.deepEqual([twiceBack.body.fresh, twiceBack.body.bonus], [true, 0]);
  give(env, twice, 5);
  setCfg(env, 'signup_bonus', 10);
  const fresh = await player(env, 'Fresh');
  clock.add(MIN);
  const r2 = await post(env, fresh, '/v1/recover', { code: twiceBack.body.recovery });
  assert.deepEqual([r2.status, r2.body.coins, r2.body.win_coins], [200, 15, 0]);
  assert.deepEqual(bonusRows(fresh), [{ d: 10, ref: '', bal: 10, note: '' }]);
  assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'bonus' AND d < 0"), [{ pid: back.id, d: -10 }]);
  audit(env);
});

test('names that look like markup come back as plain data in the list and on the page', async () => {
  const env = freshEnv();
  const a = await player(env, 'X');
  const evil = '<img src=x onerror=alert(1)>';
  q(env, 'UPDATE accounts SET name = ? WHERE id = ?', evil, a.id);
  const b = await loggedIn(env);
  await coinsCall(b, a.id, 'add', 'deposit', 1, '<script>alert(3)</script>');
  assert.equal((await b.get('users')).body.list[0].name, evil);
  const page = await b.get('user', { id: a.id });
  assert.equal(page.headers.get('content-type'), 'application/json; charset=utf-8');
  assert.equal(page.body.account.name, evil);
  assert.equal(page.body.ledger.list[0].reason, 'Added by admin: <script>alert(3)</script>');
  assert.equal(page.body.log[0].detail.name, evil);
});

test('set to the default settings, a new account still gets its welcome bonus after a delete frees a place', async () => {
  const env = freshEnv({ signup_bonus: 10 });
  setCfg(env, 'max_accounts', 2);
  const [a] = [await player(env, 'One'), await player(env, 'Two')];
  const third = new Player('Three', { ip: '198.51.100.233' });
  assert.deepEqual((await hello(env, third)).body.err, 'server_full');
  const b = await loggedIn(env);
  assert.equal((await b.post('user/delete', { id: a.id, reason: 'make room', confirm: 'One', op: newOp() })).status, 200);
  const r = await hello(env, third);
  assert.deepEqual([r.status, r.body.bonus], [200, 10]);
  audit(env);
});

describe('BOUGHT (the withdraw rule)', () => {
  test('the user page and the queue show what the player bought; ADD coins (and prize DIAMONDS) are no purchase; a restore carries it; a phone a DELETE let start again has none', async () => {
    const env = freshEnv({ signup_bonus: 0 }); // otherwise the owner's defaults: a withdrawal needs Rs 10 bought
    env.TRANZUPI_KEY = 'k-test';
    const b = await loggedIn(env);
    const page = async (p) => (await b.get('user', { id: p.id })).body.account.bought_inr;
    const z = await player(env, 'Zed');
    give(env, z, 0, 200); // (DIAMONDS won as prizes: an admin cannot ADD them, money v3 B5)
    assert.equal((await coinsCall(b, z.id, 'add', 'deposit', 50, 'sorry')).status, 200);
    assert.equal(await page(z), '0.00');
    const zw = await post(env, z, '/v1/withdraw', { upi: 'zed@ybl', amount: 100 });
    assert.deepEqual([zw.status, zw.body.err, zw.body.need, zw.body.bought], [402, 'buy', 10, 0], "the admin's coins are no purchase");
    // Ann buys Rs 10 and Rs 50
    const a = await player(env, 'Ann');
    await buyCoins(env, a, 'p10');
    await buyCoins(env, a, 'p50');
    assert.equal(await page(a), '60.00');
    // Neo restores Ann's coins: both pages say it (Ann's own stays: the old phone's record)
    clock.add(MIN);
    const n = await player(env, 'Neo');
    assert.equal((await post(env, n, '/v1/recover', { code: a.recovery })).status, 200);
    assert.deepEqual([await page(n), await page(a)], ['60.00', '60.00']);
    give(env, n, 0, 100); // (DIAMONDS won as prizes)
    const nw = await post(env, n, '/v1/withdraw', { upi: 'neo@ybl', amount: 100 });
    assert.equal(nw.status, 200, JSON.stringify(nw.body));
    assert.deepEqual((await b.get('withdrawals')).body.list.map((x) => [x.name, x.bought_inr]), [['Neo', '60.00']]);
    // the panel answers the request and deletes Neo; the same phone starts again with nothing bought
    assert.equal((await b.post('withdrawals/answer', { wid: nw.body.wid, action: 'paid', note: 'UTR 1', op: newOp() })).status, 200);
    clock.add(MIN);
    assert.equal((await b.post('user/delete', { id: n.id, reason: 'start again', confirm: 'Neo', op: newOp() })).status, 200);
    assert.deepEqual((await b.get('withdrawals', { state: 'paid' })).body.list.map((x) => [x.player, x.bought_inr]), [['deleted', null]]);
    clock.add(MIN);
    assert.equal((await hello(env, n)).body.fresh, true);
    assert.deepEqual([await page(n), (await get(env, n, '/v1/me')).body.bought], ['0.00', 0]);
    give(env, n, 0, 100); // (DIAMONDS won as prizes)
    const again = await post(env, n, '/v1/withdraw', { upi: 'neo@ybl', amount: 100 });
    assert.deepEqual([again.status, again.body.err, again.body.bought], [402, 'buy', 0]);
    audit(env);
  });

  // The owner deletes moved accounts to free their places (max_accounts counts closed ones): the
  // chain of restores is followed through the ledger, which a DELETE leaves (src/pay.js credit).
  test('a DELETE of the account in the middle of a restore chain does not cut it: a later payment of the first account counts for the last, never for a new account with the deleted id or one restored from it', async () => {
    const env = freshEnv({ signup_bonus: 0 }); // the owner's defaults otherwise: a withdrawal needs Rs 10 bought
    env.TRANZUPI_KEY = 'k-test';
    const gw = fakeGateway();
    try {
      const boughtOf = (p) => q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id).bought_paise;
      // First pays Rs 50 at once; its Rs 10 order is still on its way through both restores
      const first = await player(env, 'First');
      await buyCoins(env, first, 'p50');
      const late = (await post(env, first, '/v1/buy', { pack: 'p10' })).body.oid;
      clock.add(MIN);
      const mid = await player(env, 'Mid');
      assert.equal((await post(env, mid, '/v1/recover', { code: first.recovery })).status, 200);
      clock.add(MIN);
      const last = await player(env, 'Last');
      assert.equal((await post(env, last, '/v1/recover', { code: mid.recovery })).status, 200);
      assert.deepEqual([boughtOf(first), boughtOf(mid), boughtOf(last)], [5000, 5000, 5000]);
      // two days later the owner deletes Mid (moved: nothing left on it) to free its place
      clock.add(2 * DAY);
      const b = await loggedIn(env);
      assert.deepEqual((await b.post('user/delete', { id: mid.id, reason: 'make room', confirm: 'Mid', op: newOp() })).body, { ok: true, again: false, deleted: true });
      // Mid's phone comes back as a new account with the same id, and is restored into Other
      clock.add(MIN);
      const back = await hello(env, mid);
      assert.deepEqual([back.status, back.body.fresh, back.body.bought], [200, true, 0]);
      const other = await player(env, 'Other');
      assert.equal((await post(env, other, '/v1/recover', { code: back.body.recovery })).status, 200);
      audit(env);
      // TranzUPI says SUCCESS for First's Rs 10 now
      clock.add(MIN);
      gw.status[late] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, late), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', late).state, 'paid');
      assert.deepEqual([boughtOf(first), boughtOf(last), boughtOf(mid), boughtOf(other)], [6000, 6000, 0, 0], 'First and the player of now (Last); not Mid\'s new account, not Other');
      assert.deepEqual(await webhook(env, gw, late), [200, 'OK']);
      assert.equal(boughtOf(last), 6000, 'the same payment again adds nothing');
      assert.equal((await get(env, last, '/v1/me')).body.bought, 60);
      assert.equal((await b.get('user', { id: last.id })).body.account.bought_inr, '60.00');
      // the rule at Rs 60: Last may withdraw, Other (Mid's new account restored into it) may not
      setCfg(env, 'withdraw_min_bought', 60);
      for (const p of [last, other]) give(env, p, 0, 100); // (DIAMONDS won as prizes)
      const lw = await post(env, last, '/v1/withdraw', { upi: 'last@ybl', amount: 100 });
      assert.deepEqual([lw.status, lw.body.bought], [200, 60], JSON.stringify(lw.body));
      const ow = await post(env, other, '/v1/withdraw', { upi: 'other@ybl', amount: 100 });
      assert.deepEqual([ow.status, ow.body.err, ow.body.need, ow.body.bought], [402, 'buy', 60, 0]);
      audit(env); // (the column = tools/fill_bought.sql's count, which follows the chain the same way)
    } finally {
      gw.restore();
    }
  });

  test('a DELETE of the account that bought does cut it: a payment after it is an orphan, nobody\'s purchase until its phone is back; then the new account\'s only', async () => {
    const env = freshEnv({ signup_bonus: 0 });
    env.TRANZUPI_KEY = 'k-test';
    env.CREDIT_ON_RETURN = 'true'; // (THE CREDIT ON RETURN, MONEY_AUTO D13)
    const gw = fakeGateway();
    try {
      const boughtOf = (p) => q1(env, 'SELECT bought_paise FROM accounts WHERE id = ?', p.id)?.bought_paise ?? null;
      const first = await player(env, 'Buyer');
      const one = (await post(env, first, '/v1/buy', { pack: 'p10' })).body.oid;
      const two = (await post(env, first, '/v1/buy', { pack: 'p50' })).body.oid;
      clock.add(MIN);
      const mid = await player(env, 'Middle');
      assert.equal((await post(env, mid, '/v1/recover', { code: first.recovery })).status, 200);
      clock.add(MIN);
      const last = await player(env, 'Final');
      assert.equal((await post(env, last, '/v1/recover', { code: mid.recovery })).status, 200);
      // a day later, once the cron's last check closed its orders (no payment yet), the owner
      // deletes the first account
      clock.add(DAY + MIN);
      await worker.scheduled({}, env);
      const b = await loggedIn(env);
      assert.equal((await b.post('user/delete', { id: first.id, reason: 'make room', confirm: 'Buyer', op: newOp() })).status, 200);
      clock.add(MIN);
      gw.status[one] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, one), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', one).state, 'orphan', 'to refund by UPI');
      assert.deepEqual([boughtOf(first), boughtOf(mid), boughtOf(last)], [null, 0, 0]);
      // the phone comes back as a new account with the same id: the orphan is credited to it then
      // (MONEY_AUTO D13), and the next payment is its own too; never the chain of its old life
      clock.add(MIN);
      const back = await hello(env, first);
      assert.deepEqual([back.body.fresh, back.body.coins, back.body.bought], [true, 10, 10]);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', one).state, 'paid');
      assert.deepEqual([boughtOf(first), boughtOf(mid), boughtOf(last)], [1000, 0, 0]);
      gw.status[two] = 'SUCCESS';
      assert.deepEqual(await webhook(env, gw, two), [200, 'OK']);
      assert.equal(q1(env, 'SELECT state FROM pay_orders WHERE oid = ?', two).state, 'paid');
      assert.deepEqual([boughtOf(first), boughtOf(mid), boughtOf(last)], [6000, 0, 0], 'not the chain of its old life');
      assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' ORDER BY n"), [{ pid: first.id, d: 10 }, { pid: first.id, d: 50 }]);
      audit(env);
    } finally {
      gw.restore();
    }
  });
});
