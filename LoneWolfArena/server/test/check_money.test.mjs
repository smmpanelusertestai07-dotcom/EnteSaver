// tools/check_money.sql: the statement that says on the live database that every coin has its place
// (DEPLOY_MONEY_V3.txt steps 0, 5 and 9). That it finds nothing wrong where nothing is, every test that calls
// audit() shows (test/helpers.mjs). Here: a day of play, and what it says once a row is not as it should be.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { afterEach, test } from 'node:test';
import { CHECK_MONEY, T0, audit, buyCoins, challenge, clock, give, makeEnv, moneyOff, players, post, q, q1, startWith } from './helpers.mjs';

afterEach(() => clock.restore?.());

// coins bought and won, a room played to its end, one called off, one open and one under way, a gift, a payout refused
async function day() {
  clock.set(T0);
  const env = makeEnv();
  const [a, b, c, d, e, f] = await players(env, 6);
  await buyCoins(env, a, 'p50');
  give(env, b, 50);
  give(env, c, 30, 100);
  give(env, d, 30);
  give(env, e, 30);
  give(env, f, 30);
  const played = await challenge(env, a, [b], { fee: 10 });
  await startWith(env, a, played, [[a, 0], [b, 1]]);
  for (const p of [a, b]) assert.equal((await post(env, p, `/v1/t/${played}/result`, { win_team: 0 })).status, 200);
  const off = await challenge(env, c, [d], { fee: 5, code: '222222' });
  assert.equal((await post(env, c, `/v1/t/${off}/cancel`)).status, 200);
  await challenge(env, c, [d], { fee: 10, code: '333333' });
  const going = await challenge(env, e, [f], { fee: 20, code: '444444' });
  await startWith(env, e, going, [[e, 0], [f, 1]]);
  return { env, a, b, c, d, played, going };
}

test('a day of play: every coin has its place, and the statement only reads', async () => {
  const { env } = await day();
  const before = JSON.stringify([q(env, 'SELECT * FROM accounts ORDER BY id'), q(env, 'SELECT * FROM ledger ORDER BY n')]);
  const row = q1(env, CHECK_MONEY);
  assert.deepEqual(moneyOff(env), {});
  const { balances, escrow } = audit(env);
  assert.deepEqual([row.players, row.coins, row.in_rooms], [6, balances, escrow]);
  assert.equal(escrow, 10 + 40, 'the fee of who joined the open room, and both of the room under way');
  assert.equal(JSON.stringify([q(env, 'SELECT * FROM accounts ORDER BY id'), q(env, 'SELECT * FROM ledger ORDER BY n')]), before);
  // one SELECT, sent with --command= (its first line is a comment: wrangler would take "--" for an option)
  assert.equal(CHECK_MONEY.replace(/--.*$/gm, '').split(';').filter((s) => s.trim()).length, 1);
  assert.doesNotMatch(CHECK_MONEY.replace(/--.*$/gm, ''), /\b(INSERT|UPDATE|DELETE|REPLACE|CREATE|DROP|ALTER)\b/i);
  const list = readFileSync(new URL('../DEPLOY_MONEY_V3.txt', import.meta.url), 'utf8');
  assert.ok(CHECK_MONEY.startsWith('--') && list.includes('--remote --command="$(cat tools/check_money.sql)"'));
});

test('a coin too many, a prize that is missing, an order paid without its coins, a payout twice: each shows under its own name', async () => {
  const { env, a, b, c, played, going } = await day();
  const names = (o) => Object.keys(o).sort();
  const broken = (sql, ...args) => { // what the check says with this one row wrong; then the row is right again
    env.DB.db.exec('SAVEPOINT s');
    q(env, sql, ...args);
    const said = moneyOff(env);
    env.DB.db.exec('ROLLBACK TO s; RELEASE s');
    assert.deepEqual(moneyOff(env), {});
    return said;
  };
  assert.deepEqual(broken('UPDATE accounts SET coins = coins + 1 WHERE id = ?', b.id), { coins_off: 1, players_off: 1 });
  assert.deepEqual(broken('UPDATE accounts SET win_coins = win_coins - 1 WHERE id = ?', a.id), { players_off: 1 });
  assert.deepEqual(names(broken("DELETE FROM ledger WHERE kind = 'prize' AND ref = ?", played)), ['players_off', 'rooms_off']);
  assert.deepEqual(names(broken('UPDATE entries SET held = 0 WHERE tid = ? AND pid = (SELECT host FROM challenges WHERE tid = ?)', going, going)), ['coins_off', 'rooms_off']);
  assert.deepEqual(broken("UPDATE pay_orders SET state = 'pending'"), { orders_off: 1 });
  // closed with SETTLED WITH ADD (migration 0017): paid, and its coins came with the ADD, not through the order
  q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, settled) VALUES ('o1', ?, 'p10', 10, '10.00', 'k', 'u', 'paid', ?, ?, ?, 1)", b.id, T0, T0, T0);
  assert.deepEqual(broken('UPDATE pay_orders SET settled = 0'), { orders_off: 1 });
  q(env, "DELETE FROM pay_orders WHERE oid = 'o1'");
  assert.deepEqual(names(broken("DELETE FROM ledger WHERE kind = 'buy'")), ['coins_off', 'orders_off', 'players_off']);
  q(env, "INSERT INTO withdrawals (wid, pid, upi, amount, state, created) VALUES ('w1', ?, 'test1@example', 100, 'requested', ?)", c.id, T0);
  assert.deepEqual(moneyOff(env), { payouts_off: 1 }, 'a payout whose diamonds were never taken');
  // step 0 asks it before the migrations: a database that has no such column yet
  q(env, 'ALTER TABLE pay_orders DROP COLUMN settled');
  assert.deepEqual(moneyOff(env), { payouts_off: 1 });
});

test('coins bought on the first day were written to paid_coins and moved to the balance: such an order has its coins, a later one has not', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1);
  const buy = (oid, at) => {
    const { coins } = q1(env, 'SELECT coins FROM accounts WHERE id = ?', a.id);
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at) VALUES (?, ?, 'p10', 10, '10.00', 'k', 'u', 'paid', ?, ?, ?)", oid, a.id, at, at, at);
    q(env, "INSERT INTO ledger (pid, d, pd, kind, ref, at, bal) VALUES (?, 0, 10, 'buy', ?, ?, ?), (?, 10, -10, 'admin', 'moved', ?, ?)", a.id, oid, at, coins, a.id, at, coins + 10);
    q(env, 'UPDATE accounts SET coins = coins + 10 WHERE id = ?', a.id);
  };
  buy('o1', Date.UTC(2026, 11, 5) - 1);
  assert.deepEqual(moneyOff(env), {});
  buy('o2', Date.UTC(2026, 11, 5));
  assert.deepEqual(moneyOff(env), { orders_off: 1 });
});
