// BONUS TO ALL (SERVER.txt ADMIN PANEL, HOME): the preview (who gets it, the total), then ONE
// set-based batch for every open account with a ledger row each and one audit row, paid once per op,
// refused when the number of players changed since the confirm; "once" leaves out who already got a
// bonus with that reason, which is how the integrator's one-time welcome bonus runs (ADDED ON 4 DEC, j).
// A BONUS TO ALL with the reason "Welcome bonus" is a welcome bonus for RESTORE COINS too (one per
// player: SERVER.txt hello, WELCOME BONUS).
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { MIN, Player, T0, audit, clock, get, hello, makeKeys, post, q, q1, setCfg, wallet } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(30);
});
after(() => clock.restore());

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

// Four open accounts (A, B, C and F, onto which E recovered), one blocked (D), one moved (E).
async function town(cfg = {}) {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, ...cfg });
  const [a, b, c, d, e, f] = [await player(env, 'A'), await player(env, 'B'), await player(env, 'C'), await player(env, 'D'), await player(env, 'E'), await player(env, 'F')];
  assert.equal((await post(env, f, '/v1/recover', { code: e.recovery })).status, 200);
  q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', d.id);
  return { env, open: [a, b, c, f], d, e };
}

const preview = (b, amount, reason, o = {}) => b.get('bonus/preview', { amount: String(amount), wallet: o.wallet ?? 'deposit', reason, once: o.once ? '1' : '0' });
const pay = (b, amount, reason, expect, o = {}) =>
  b.post('bonus', { amount, wallet: o.wallet ?? 'deposit', reason, once: !!o.once, expect, op: o.op ?? newOp() });

describe('the preview', () => {
  test('counts every open account (not blocked, not moved) and the total; it changes nothing', async () => {
    const { env } = await town();
    const b = await loggedIn(env);
    const rows = () => q1(env, 'SELECT (SELECT COUNT(*) FROM ledger) AS l, (SELECT COUNT(*) FROM admin_log) AS a');
    const was = rows();
    const r = await preview(b, 10, '  Diwali bonus ');
    assert.deepEqual(r.body, { ok: true, count: 4, total: 40, amount: 10, wallet: 'deposit', reason: 'Diwali bonus', once: 0, mint_left: null });
    assert.deepEqual(rows(), was);
    for (const [params, field] of [
      [{ amount: '0', reason: 'x' }, 'amount'],
      [{ amount: '10001', reason: 'x' }, 'amount'],
      [{ amount: 'ten', reason: 'x' }, 'amount'],
      [{ amount: '5', reason: '' }, 'reason'],
      [{ amount: '5', reason: 'x'.repeat(81) }, 'reason'],
      [{ amount: '5', reason: 'x', wallet: 'gems' }, 'wallet'],
    ]) {
      const res = await b.get('bonus/preview', params);
      assert.deepEqual([res.status, res.body.field], [400, field], JSON.stringify(params));
    }
  });
});

describe('the bonus', () => {
  test('one batch pays every open account a DEPOSIT bonus: a ledger row each, one audit row, "Bonus: <reason>" for the player', async () => {
    const { env, open, d, e } = await town();
    const b = await loggedIn(env);
    clock.add(MIN);
    const r = await pay(b, 10, 'Diwali bonus', 4);
    assert.deepEqual(r.body, { ok: true, again: false, count: 4, total: 40 });
    for (const p of open) assert.deepEqual(wallet(env, p), { coins: 10, win_coins: 0, deposit: 10 }, p.name);
    for (const p of [d, e]) assert.deepEqual(wallet(env, p), { coins: 0, win_coins: 0, deposit: 0 }, `${p.name} gets nothing`);
    const [log] = logRows(env, 'bonus_all');
    assert.deepEqual([log.user, log.target, log.reason, log.at], ['owner', '', 'Diwali bonus', T0 + MIN]);
    assert.deepEqual(log.detail, { wallet: 'deposit', amount: 10, once: 0, accounts: 4, total: 40 });
    const rows = q(env, "SELECT pid, d, w, ref, bal, note, at FROM ledger WHERE kind = 'admin_bonus' ORDER BY pid");
    assert.deepEqual(rows, open.map((p) => p.id).sort().map((pid) => ({ pid, d: 10, w: 0, ref: `L${log.n}`, bal: 10, note: 'Diwali bonus', at: T0 + MIN })));
    const tx = (await get(env, open[0], '/v1/tx')).body.rows[0];
    assert.deepEqual([tx.kind, tx.d, tx.w, tx.reason], ['admin_bonus', 10, 0, 'Bonus: Diwali bonus']);
    audit(env);
  });

  test('WINNING: refused (money v3 B5: DIAMONDS come only from prizes); nothing is paid, nothing logged', async () => {
    const { env, open } = await town();
    const b = await loggedIn(env);
    const before = q1(env, 'SELECT (SELECT COUNT(*) FROM ledger) AS l, (SELECT COUNT(*) FROM admin_log) AS a');
    for (const r of [await pay(b, 5, 'season prize', 4, { wallet: 'winning' }), await b.get('bonus/preview', { amount: 5, wallet: 'winning', reason: 'season prize' })]) {
      assert.deepEqual([r.status, r.body.err, r.body.field, r.body.why], [400, 'bad', 'wallet', 'diamonds']);
      assert.match(r.body.msg, /COINS \(DEPOSIT\) only/);
    }
    for (const p of open) assert.deepEqual(wallet(env, p), { coins: 0, win_coins: 0, deposit: 0 });
    assert.deepEqual(q1(env, 'SELECT (SELECT COUNT(*) FROM ledger) AS l, (SELECT COUNT(*) FROM admin_log) AS a'), before);
    assert.equal((await pay(b, 5, 'season prize', 4)).status, 200, 'the same bonus as COINS is given');
    for (const p of open) assert.deepEqual(wallet(env, p), { coins: 5, win_coins: 0, deposit: 5 });
    audit(env);
  });

  test("no purchase: COINS from a BONUS TO ALL never make a withdrawal possible (the owner's withdraw rule)", async () => {
    const { env, open } = await town(); // (the owner's defaults: a withdrawal needs Rs 10 bought)
    const b = await loggedIn(env);
    assert.equal((await pay(b, 100, 'season prize', 4)).status, 200);
    for (const p of open) {
      const r = await post(env, p, '/v1/withdraw', { upi: 'player@ybl', amount: 100 });
      assert.equal(r.status >= 400, true, p.name);
      assert.equal(wallet(env, p).win_coins, 0, 'no DIAMONDS to withdraw');
    }
    assert.deepEqual(q(env, 'SELECT DISTINCT bought_paise FROM accounts'), [{ bought_paise: 0 }]);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM withdrawals').n, 0);
    audit(env);
  });

  test('a set-based write: the database round trips do not grow with the number of players', async () => {
    const calls = async (extra) => {
      const { env } = await town();
      for (let i = 0; i < extra; i++) {
        q(env, "INSERT INTO accounts (id, pk, name, created, seen) VALUES (?, 'pk', ?, ?, ?)", (1000 + i).toString(16).padStart(32, 'c'), `X${i}`, T0, T0);
      }
      const b = await loggedIn(env);
      const count = (await preview(b, 1, 'mass')).body.count;
      const before = env.DB.calls;
      assert.equal((await pay(b, 1, 'mass', count)).status, 200);
      assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'admin_bonus'")[0].n, count);
      return env.DB.calls - before;
    };
    const small = await calls(0);
    const big = await calls(150);
    assert.equal(big, small, `the same number of round trips for 4 and 154 accounts (${small})`);
    assert.ok(small <= 4, `a few round trips: ${small}`);
  });

  test('the number of players changed since the confirm: 409 with the new number, nothing paid; then it goes through', async () => {
    const { env, open } = await town();
    const b = await loggedIn(env);
    assert.equal((await preview(b, 10, 'late')).body.count, 4);
    const newcomer = await player(env, 'Late');
    const r = await pay(b, 10, 'late', 4);
    assert.deepEqual([r.status, r.body.err, r.body.count, r.body.total], [409, 'count', 5, 50]);
    assert.match(r.body.msg, /changed: 5 now/);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'admin_bonus'")[0].n, 0, 'nothing paid');
    assert.equal(logRows(env, 'bonus_all').length, 0);
    assert.equal((await pay(b, 10, 'late', 5)).status, 200);
    for (const p of [...open, newcomer]) assert.equal(wallet(env, p).coins, 10);
    for (const expect of [undefined, 0, -1, 1.5, '5']) {
      const res = await b.post('bonus', { amount: 1, wallet: 'deposit', reason: 'x', expect, op: newOp() });
      assert.deepEqual([res.status, res.body.field, res.body.msg], [400, 'expect', 'Press REVIEW first.'], String(expect));
    }
    audit(env);
  });

  test('a double tap, a retry, two taps at once: paid once per op', async () => {
    const { env, open } = await town();
    const b = await loggedIn(env);
    const op = newOp();
    assert.deepEqual((await pay(b, 10, 'tap', 4, { op })).body, { ok: true, again: false, count: 4, total: 40 });
    assert.deepEqual((await pay(b, 10, 'tap', 4, { op })).body, { ok: true, again: true, count: 4, total: 40 });
    const op2 = newOp();
    const both = await Promise.all([pay(b, 3, 'twice', 4, { op: op2 }), pay(b, 3, 'twice', 4, { op: op2 })]);
    assert.deepEqual(both.map((x) => x.body.again).sort(), [false, true]);
    for (const p of open) assert.equal(wallet(env, p).coins, 13);
    assert.equal(logRows(env, 'bonus_all').length, 2);
    audit(env);
  });

  test('once: nobody gets a bonus with the same reason (any case) twice; a newcomer still does', async () => {
    const { env, open } = await town();
    const b = await loggedIn(env);
    assert.equal((await pay(b, 10, 'Diwali bonus', 4, { once: true })).status, 200);
    assert.deepEqual((await preview(b, 10, 'DIWALI BONUS', { once: true })).body.count, 0);
    assert.deepEqual((await preview(b, 10, 'DIWALI BONUS')).body.count, 4, 'without once: everybody again');
    const newcomer = await player(env, 'New');
    assert.deepEqual((await preview(b, 10, 'diwali bonus', { once: true })).body.count, 1);
    const stale = await pay(b, 10, 'diwali bonus', 4, { once: true });
    assert.deepEqual([stale.status, stale.body.count], [409, 1]);
    assert.equal((await pay(b, 10, 'diwali bonus', 1, { once: true })).status, 200);
    for (const p of [...open, newcomer]) assert.equal(wallet(env, p).coins, 10, p.name);
    audit(env);
  });

  test("j: the integrator's one-time welcome bonus: 10 DEPOSIT coins to every open account that has had none", async () => {
    // the live server before the deploy: accounts made without a welcome bonus, one of them blocked
    const { env, open, d } = await town({ signup_bonus: 0 });
    // the deploy: new accounts get the welcome bonus (10) when they are made
    setCfg(env, 'signup_bonus', 10);
    const late = await player(env, 'AfterDeploy');
    assert.deepEqual(wallet(env, late), { coins: 10, win_coins: 0, deposit: 10 });
    const b = await loggedIn(env);
    clock.add(MIN);
    const pre = await preview(b, 10, 'Welcome bonus', { once: true });
    assert.deepEqual(pre.body, { ok: true, count: 4, total: 40, amount: 10, wallet: 'deposit', reason: 'Welcome bonus', once: 1, mint_left: null }, 'not the one that got it at its first hello, not the blocked one');
    const r = await pay(b, 10, 'Welcome bonus', 4, { once: true });
    assert.deepEqual(r.body, { ok: true, again: false, count: 4, total: 40 });
    for (const p of [...open, late]) assert.deepEqual(wallet(env, p), { coins: 10, win_coins: 0, deposit: 10 }, `${p.name}: exactly one welcome bonus`);
    assert.deepEqual(wallet(env, d), { coins: 0, win_coins: 0, deposit: 0 });
    assert.equal((await get(env, open[0], '/v1/tx')).body.rows[0].reason, 'Bonus: Welcome bonus');
    assert.equal((await get(env, late, '/v1/tx')).body.rows[0].reason, 'Welcome bonus');
    // run again by mistake (another op): nobody is paid twice
    assert.equal((await preview(b, 10, 'welcome BONUS', { once: true })).body.count, 0);
    // unblocked later, the blocked account is the only one still owed it
    assert.equal((await b.post('user/unblock', { id: d.id, op: newOp() })).status, 200);
    assert.equal((await preview(b, 10, 'Welcome bonus', { once: true })).body.count, 1);
    assert.deepEqual(logRows(env, 'bonus_all').map((x) => [x.reason, x.detail]), [['Welcome bonus', { wallet: 'deposit', amount: 10, once: 1, accounts: 4, total: 40 }]]);
    audit(env);
  });

  test('RESTORE COINS: an old account that had only the admin\'s "Welcome bonus" (any case) takes the new phone\'s own bonus back; another reason does not', async () => {
    clock.set(T0);
    // the live server before the deploy: accounts made without a welcome bonus
    const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0 });
    const welcomed = await player(env, 'Welcomed');
    const b = await loggedIn(env);
    clock.add(MIN);
    assert.deepEqual((await pay(b, 10, 'WELCOME bonus', 1, { once: true })).body, { ok: true, again: false, count: 1, total: 10 });
    const festive = await player(env, 'Festive');
    clock.add(MIN);
    assert.deepEqual((await pay(b, 10, 'Diwali', 2)).body, { ok: true, again: false, count: 2, total: 20 });
    // new phones: accounts made with the welcome bonus
    setCfg(env, 'signup_bonus', 10);
    const [p1, p2] = [await player(env, 'NewPhone1'), await player(env, 'NewPhone2')];
    clock.add(MIN);
    const r1 = await post(env, p1, '/v1/recover', { code: welcomed.recovery });
    assert.deepEqual([r1.status, r1.body.coins, r1.body.win_coins], [200, 20, 0], 'the 20 of Welcomed moved; the 10 of NewPhone1 went back');
    const r2 = await post(env, p2, '/v1/recover', { code: festive.recovery });
    assert.deepEqual([r2.status, r2.body.coins, r2.body.win_coins], [200, 20, 0], 'Festive had only "Diwali": NewPhone2 keeps its own 10');
    const [l1, l2] = logRows(env, 'bonus_all');
    const rows = (p) => q(env, 'SELECT d, w, kind, ref, bal, note FROM ledger WHERE pid = ? ORDER BY n', p.id);
    const joined = { d: 10, w: 0, kind: 'bonus', ref: '', bal: 10, note: '' };
    assert.deepEqual(rows(welcomed), [
      { d: 10, w: 0, kind: 'admin_bonus', ref: `L${l1.n}`, bal: 10, note: 'WELCOME bonus' },
      { d: 10, w: 0, kind: 'admin_bonus', ref: `L${l2.n}`, bal: 20, note: 'Diwali' },
      { d: -20, w: 0, kind: 'recover_out', ref: p1.id, bal: 0, note: '' },
    ]);
    assert.deepEqual(rows(p1), [
      joined,
      { d: 20, w: 0, kind: 'recover_in', ref: welcomed.id, bal: 30, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: welcomed.id, bal: 20, note: 'one per player' },
    ]);
    assert.deepEqual(rows(p2), [joined, { d: 10, w: 0, kind: 'recover_in', ref: festive.id, bal: 20, note: '' }]);
    const reasons = async (p) => (await get(env, p, '/v1/tx')).body.rows.map((x) => [x.kind, x.d, x.reason]);
    assert.deepEqual(await reasons(p1), [
      ['bonus', -10, 'Welcome bonus taken back (one per player)'],
      ['recover_in', 20, 'Coins moved from your old phone'],
      ['bonus', 10, 'Welcome bonus'],
    ]);
    assert.deepEqual(await reasons(p2), [['recover_in', 10, 'Coins moved from your old phone'], ['bonus', 10, 'Welcome bonus']]);
    // the panel's page of that player shows the row as the game does, as a DEPOSIT change
    const page = (await b.get('user', { id: p1.id })).body.ledger.list[0];
    assert.deepEqual(
      [page.kind, page.d, page.deposit, page.w, page.bal, page.ref, page.note, page.reason],
      ['bonus', -10, -10, 0, 20, welcomed.id, 'one per player', 'Welcome bonus taken back (one per player)'],
    );
    assert.deepEqual((await b.get('user', { id: welcomed.id })).body.ledger.list.map((x) => x.reason), [
      'Coins moved to your new phone', 'Bonus: Diwali', 'Bonus: WELCOME bonus',
    ]);
    audit(env);
  });
});
