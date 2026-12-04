// THE TWO WALLETS (SERVER.txt, WALLETS; the contract's part A). coins is the whole balance,
// win_coins its WINNING part (prizes: the only coins that can be withdrawn), DEPOSIT = coins -
// win_coins (bought coins, the welcome bonus, gifts). A fee takes DEPOSIT first and WINNING for the
// rest (entries.win_amt); every refund gives each part back to the wallet it came from; a prize
// goes to WINNING; a recovery moves both; every answer that carries coins carries win_coins.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { MATCH_MAX, OPEN_MAX } from '../src/config.js';
import {
  MIN,
  Player,
  SEC,
  T0,
  audit,
  challenge,
  clock,
  get,
  give,
  hello,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  startWith,
  sweep,
  wallet,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

// No start coins, no bonus: every coin in these tests is one the test gave, in the wallet it chose.
const realEnv = () => makeEnv({ TEST_MODE: 'false' });
const report = (env, p, tid, win_team) => post(env, p, `/v1/t/${tid}/result`, { win_team });
const W = (coins, win_coins) => ({ coins, win_coins, deposit: coins - win_coins });
const lastRow = (env, p, tid, kind) =>
  q1(env, 'SELECT d, w, bal FROM ledger WHERE pid = ? AND ref = ? AND kind = ? ORDER BY n DESC LIMIT 1', p.id, tid, kind);
const entry = (env, p, tid) => q1(env, 'SELECT amt, win_amt, held, st FROM entries WHERE tid = ? AND pid = ?', tid, p.id);

describe('fees', () => {
  test('a join takes DEPOSIT first and WINNING only for the rest; the answer says both', async () => {
    clock.set(T0);
    const env = realEnv();
    const [host, b, c, d, e] = await players(env, 5, 'J');
    give(env, host, 50);
    give(env, b, 7, 20); // 7 deposit: 3 of the fee from WINNING
    give(env, c, 30, 5); // enough deposit: WINNING untouched
    give(env, d, 0, 40); // no deposit: all of it from WINNING
    give(env, e, 4, 5); // 9 coins: short
    const tid = await challenge(env, host, [], { fee: 10, size: 4 });
    const joins = {};
    for (const [p, name] of [[b, 'b'], [c, 'c'], [d, 'd']]) {
      const r = await post(env, p, `/v1/t/${tid}/join`);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      joins[name] = [r.body.coins, r.body.win_coins];
    }
    assert.deepEqual(joins, { b: [17, 17], c: [25, 5], d: [30, 30] });
    assert.deepEqual([wallet(env, b), wallet(env, c), wallet(env, d)], [W(17, 17), W(25, 5), W(30, 30)]);
    assert.deepEqual([entry(env, b, tid).win_amt, entry(env, c, tid).win_amt, entry(env, d, tid).win_amt], [3, 0, 10]);
    assert.deepEqual(lastRow(env, b, tid, 'fee'), { d: -10, w: -3, bal: 17 });
    const short = await post(env, e, `/v1/t/${tid}/join`);
    assert.deepEqual([short.status, short.body.err], [402, 'coins']);
    assert.deepEqual(wallet(env, e), W(9, 5));
    // joining again changes nothing and says the same
    const again = await post(env, b, `/v1/t/${tid}/join`);
    assert.deepEqual([again.status, again.body.coins, again.body.win_coins], [200, 17, 17]);
    audit(env);
  });

  test('the host pays nothing at create and its fee at START, with the same split', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b] = await players(env, 2, 'H');
    give(env, a, 4, 30);
    give(env, b, 10);
    const made = await post(env, a, '/v1/t/create', { code: '424242', name: 'SPLIT', size: 1, fee: 10 });
    assert.deepEqual([made.status, made.body.coins, made.body.win_coins], [200, 34, 30]);
    const tid = made.body.tid;
    assert.deepEqual(entry(env, a, tid), { amt: 10, win_amt: 0, held: 0, st: 'paid' });
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE pid = ? AND kind = 'fee'", a.id).n, 0);
    await post(env, b, `/v1/t/${tid}/join`);
    const s = await startWith(env, a, tid, [[a, 0], [b, 1]]);
    assert.deepEqual(s, { ok: true, pot: 20, coins: 24, win_coins: 24, now: T0 });
    assert.deepEqual(entry(env, a, tid), { amt: 10, win_amt: 6, held: 1, st: 'in' });
    assert.deepEqual(lastRow(env, a, tid, 'fee'), { d: -10, w: -6, bal: 24 });
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(24, 24), W(0, 0)]);
    audit(env);
  });
});

describe('prizes', () => {
  test('a prize goes to WINNING; result, /v1/me and /v1/lobby carry win_coins; WINNING pays a fee once DEPOSIT is gone', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, c] = await players(env, 3, 'P');
    give(env, a, 50);
    give(env, b, 50);
    give(env, c, 100);
    const tid = await challenge(env, a, [b], { fee: 10 });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    const first = await report(env, a, tid, 0);
    assert.deepEqual([first.body.settled, first.body.coins, first.body.win_coins], [false, 40, 0]);
    const last = await report(env, b, tid, 0); // b agrees it lost: settled, b's own balances
    assert.deepEqual([last.body.settled, last.body.outcome.winners, last.body.coins, last.body.win_coins], [true, [a.id], 40, 0]);
    const late = await report(env, a, tid, 0);
    assert.deepEqual([late.body.settled, late.body.coins, late.body.win_coins], [true, 60, 20]);
    assert.deepEqual([wallet(env, a), wallet(env, b)], [W(60, 20), W(40, 0)]);
    assert.deepEqual(lastRow(env, a, tid, 'prize'), { d: 20, w: 20, bal: 60 });
    const me = (await get(env, a, '/v1/me')).body;
    assert.deepEqual([me.coins, me.win_coins, me.ledger[0]], [60, 20, { d: 20, w: 20, kind: 'prize', ref: tid, at: T0, bal: 60 }]);
    const lobby = (await get(env, a, '/v1/lobby?since=0')).body;
    assert.deepEqual([lobby.coins, lobby.win_coins], [60, 20]);
    // a's 40 DEPOSIT and 20 WINNING: a fee of 50 takes all the deposit and 10 of the winning
    const t2 = await challenge(env, c, [a], { fee: 50 });
    assert.deepEqual([wallet(env, a), entry(env, a, t2).win_amt], [W(10, 10), 10]);
    audit(env);
  });

  test('a 2v2 prize is split between the winners, all of it into WINNING; the losers lose each part they paid', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a1, a2, b1, b2] = await players(env, 4, 'Q');
    give(env, a1, 30);
    give(env, a2, 0, 30);
    give(env, b1, 10, 20);
    give(env, b2, 30, 30);
    const tid = await challenge(env, a1, [a2, b1, b2], { fee: 30, size: 2 });
    assert.equal((await startWith(env, a1, tid, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]])).pot, 120);
    for (const p of [a1, a2, b1, b2]) await report(env, p, tid, 1);
    // b1: 10 deposit + 20 winning paid, b2: 30 deposit paid; each wins 60 WINNING
    assert.deepEqual([wallet(env, a1), wallet(env, a2), wallet(env, b1), wallet(env, b2)], [W(0, 0), W(0, 0), W(60, 60), W(90, 90)]);
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'done');
    audit(env);
  });
});

describe('refunds: each part back to the wallet it came from', () => {
  // b: 3 of a 10 fee from WINNING; c: all of it; d: none of it
  async function four(env, prefix) {
    const ps = await players(env, 4, prefix);
    const [a, b, c, d] = ps;
    give(env, a, 10);
    give(env, b, 3, 20);
    give(env, c, 0, 10);
    give(env, d, 15);
    return ps;
  }
  const before4 = [W(10, 0), W(23, 20), W(10, 10), W(15, 0)];
  const wallets = (env, ps) => ps.map((p) => wallet(env, p));

  test('leave, a join again with another split, then the host\'s cancel', async () => {
    clock.set(T0);
    const env = realEnv();
    const ps = await four(env, 'L');
    const [a, b, c, d] = ps;
    const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
    assert.deepEqual(wallets(env, ps), [W(10, 0), W(13, 13), W(0, 0), W(5, 0)]);
    const left = await post(env, b, `/v1/t/${tid}/leave`);
    assert.deepEqual([left.body.coins, left.body.win_coins], [23, 20]);
    assert.deepEqual(lastRow(env, b, tid, 'refund'), { d: 10, w: 7, bal: 23 });
    give(env, b, 5); // now 8 deposit: the next fee takes 2 from WINNING
    await post(env, b, `/v1/t/${tid}/join`);
    assert.deepEqual([wallet(env, b), entry(env, b, tid).win_amt], [W(18, 18), 2]);
    const cancel = await post(env, a, `/v1/t/${tid}/cancel`);
    assert.deepEqual([cancel.status, cancel.body.coins, cancel.body.win_coins], [200, 10, 0]);
    assert.deepEqual(wallets(env, ps), [W(10, 0), W(28, 20), W(10, 10), W(15, 0)]);
    assert.deepEqual(lastRow(env, b, tid, 'refund'), { d: 10, w: 2, bal: 28 });
    audit(env);
  });

  test('an open challenge that times out (the sweep, or a read)', async () => {
    for (const how of ['sweep', 'read']) {
      clock.set(T0);
      const env = realEnv();
      const ps = await four(env, 'T');
      const [a, b, c, d] = ps;
      const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
      clock.add(OPEN_MAX + SEC);
      if (how === 'sweep') await sweep(env);
      else assert.equal((await get(env, c, `/v1/t/${tid}`)).body.t.state, 'refunded');
      assert.deepEqual(wallets(env, ps), before4, how);
      audit(env);
    }
  });

  test('START: the paid players left out get each part back; then "no agreement" refunds the roster the same way', async () => {
    clock.set(T0);
    const env = realEnv();
    const ps = await four(env, 'S');
    const [a, b, c, d] = ps;
    const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
    await startWith(env, a, tid, [[a, 0], [c, 1]]);
    assert.deepEqual(wallets(env, ps), [W(0, 0), W(23, 20), W(0, 0), W(15, 0)], 'b and d left out: refunded');
    await report(env, a, tid, 0);
    const split = await report(env, c, tid, 1);
    assert.deepEqual([split.body.outcome.why, split.body.coins, split.body.win_coins], ['split', 10, 10]);
    assert.deepEqual(wallets(env, ps), before4);
    audit(env);
  });

  test('the coin history says why each refund came: a leave, left out at the start, how it ended', async () => {
    clock.set(T0);
    const env = realEnv();
    const ps = await four(env, 'Y');
    const [a, b, c, d] = ps;
    const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
    clock.add(MIN);
    assert.equal((await post(env, d, `/v1/t/${tid}/leave`)).status, 200);
    clock.add(MIN);
    assert.equal((await post(env, d, `/v1/t/${tid}/join`)).status, 200);
    clock.add(MIN);
    await startWith(env, a, tid, [[a, 0], [c, 1]]);
    clock.add(MIN);
    await report(env, a, tid, 0);
    assert.equal((await report(env, c, tid, 1)).body.outcome.why, 'split');
    clock.add(MIN);
    const t2 = await challenge(env, b, [d], { fee: 5, name: 'SECOND ROOM' });
    clock.add(MIN);
    assert.equal((await post(env, b, `/v1/t/${t2}/cancel`)).status, 200);
    const refunds = async (p) => (await get(env, p, '/v1/tx')).body.rows.filter((r) => r.kind === 'refund').map((r) => r.reason);
    assert.deepEqual(await refunds(d), [
      'Refund: SECOND ROOM (host closed the room)',
      'Refund: TEST ROOM (left out of the match)',
      'Refund: TEST ROOM (you left)',
    ]);
    assert.deepEqual(await refunds(b), ['Refund: TEST ROOM (left out of the match)'], 'the host of SECOND ROOM paid nothing: no refund');
    assert.deepEqual(await refunds(a), ['Refund: TEST ROOM (players did not agree on the result)']);
    assert.deepEqual(await refunds(c), ['Refund: TEST ROOM (players did not agree on the result)']);
    // a refund whose challenge is not there any more: no reason made up
    q(env, 'DELETE FROM entries WHERE tid = ?', t2);
    q(env, 'DELETE FROM challenges WHERE tid = ?', t2);
    assert.equal((await refunds(d))[0], 'Refund');
    audit(env);
  });

  test('a started match nobody reports: refunded at its deadline, each part to its wallet', async () => {
    clock.set(T0);
    const env = realEnv();
    const ps = await four(env, 'N');
    const [a, b, c, d] = ps;
    const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
    await startWith(env, a, tid, [[a, 0], [b, 0], [c, 1], [d, 1]]);
    assert.deepEqual(wallets(env, ps), [W(0, 0), W(13, 13), W(0, 0), W(5, 0)]);
    clock.add(MATCH_MAX + MIN);
    await sweep(env);
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'refunded');
    assert.deepEqual(wallets(env, ps), before4);
    audit(env);
  });
});

describe('recovery and the other answers', () => {
  test('a recovery moves both wallets, with both parts in its ledger rows', async () => {
    clock.set(T0);
    const env = realEnv();
    const old = new Player('OLD', { ip: '203.0.113.9' });
    const code = (await hello(env, old)).body.recovery;
    const [n] = await players(env, 1, 'R');
    give(env, old, 5, 40);
    give(env, n, 2, 1);
    const r = await post(env, n, '/v1/recover', { code });
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins], [200, 48, 41]);
    assert.deepEqual([wallet(env, n), wallet(env, old)], [W(48, 41), W(0, 0)]);
    assert.deepEqual(q(env, "SELECT pid, d, w, kind FROM ledger WHERE kind LIKE 'recover%' ORDER BY n"), [
      { pid: n.id, d: 45, w: 40, kind: 'recover_in' },
      { pid: old.id, d: -45, w: -40, kind: 'recover_out' },
    ]);
    audit(env);
  });

  test('hello, /v1/me, /v1/lobby and an order\'s state carry win_coins', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a] = await players(env, 1, 'A');
    give(env, a, 3, 8);
    const h = await hello(env, a);
    assert.deepEqual([h.body.coins, h.body.win_coins, h.body.fresh, h.body.bonus], [11, 8, false, 0]);
    assert.deepEqual([(await get(env, a, '/v1/me')).body.win_coins, (await get(env, a, '/v1/lobby')).body.win_coins], [8, 8]);
    // an order (made directly: the gateway is not called for a paid order)
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires) VALUES ('WA0123456789ABCDEF01234567', ?, 'c10', 10, '1.00', 'k', 'u', 'paid', ?, ?)", a.id, T0, T0 + MIN);
    const o = (await get(env, a, '/v1/buy/WA0123456789ABCDEF01234567')).body;
    assert.deepEqual([o.state, o.balance, o.win_coins], ['paid', 11, 8]);
  });
});
