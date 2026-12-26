// The checks of the money: the coins against the book, payments, withdrawals, rooms with an entry; and whether a new
// player can still come in.
import assert from 'node:assert/strict';
import { afterEach, before, describe, test } from 'node:test';
import { NEW_ACCOUNTS_PER_IP, RESTORE_FINDS_PER_IP } from '../../src/config.js';
import { DAY_ADDRESS } from '../../src/support.js';
import { MADE as SERVERS_MADE, T0, audit, buyCoins, challenge, clock, coins, makeEnv, makeKeys, players, post, setCfg, startWith, sweep } from '../../test/helpers.mjs';
import { byId, cupWorld } from '../../test/cup_kit.mjs';
import { MADE } from '../src/checks/ledger.js';
import { DAY, HOUR, MIN, accounts, at, dayOf, insertRow, readOnly, room, rowsOf, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());
const say = (r) => (r.kind ? `${r.state} ${r.kind}` : r.state);
const looks = async (w, id, now = NOW) => { clock.set(now); return say(await w.look(id, now)); };
const sql = (w, text, ...a) => w.db.db.prepare(text).run(...a);

describe('the coins fit the book', () => {
  test('the kinds that make coins are the ones the server names', () => {
    assert.deepEqual(MADE, SERVERS_MADE);
  });

  test('after everything the real server does with coins, both checks say ok, look after look', async () => {
    await makeKeys(4);
    clock.set(T0);
    const env = makeEnv({}, { signup_bonus: 25, withdraw_min_bought: 0, daily_bonus: 5 });
    const w = world();
    w.env.DB = readOnly(env.DB);
    const five = async () => {
      clock.add(5 * MIN);
      audit(env);
      await w.run(clock.t, 'coins', 'ledger');
      assert.equal(w.says('coins'), 'ok');
      if (w.row('ledger')) assert.equal(w.says('ledger'), 'ok');
    };
    const [a, b, c, d] = await players(env, 4);
    await five();
    await buyCoins(env, a, 'p50');
    await buyCoins(env, b, 'p10');
    await five();
    const tid = await challenge(env, a, [b], { fee: 10 });
    await five();
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    for (const p of [a, b]) await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 });
    await five();
    const left = await challenge(env, c, [d], { fee: 10 });
    clock.add(3 * HOUR);                          // nobody starts it: every entry goes back
    await sweep(env);
    await five();
    assert.ok(rowsOf(env.DB, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'prize'")[0].n > 0, 'a prize was paid');
    assert.ok(rowsOf(env.DB, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'refund' AND ref = ?", left)[0].n > 0, 'an entry went back');
    clock.add(HOUR);
    await five();
    assert.equal(JSON.parse(w.row('ledger').n).accounts, 4);

    // and now somebody's coins change without a row in the book
    env.DB.db.prepare('UPDATE accounts SET coins = coins + 7 WHERE id = ?').run(b.id);
    clock.add(HOUR);
    await w.run(clock.t, 'coins', 'ledger');
    assert.equal(w.says('ledger'), 'bad more');
    clock.add(5 * MIN);
    await w.run(clock.t, 'coins', 'ledger');
    assert.deepEqual([w.says('ledger'), w.row('ledger').bad_n], ['bad more', 2], 'and it is sure after the whole book');
    assert.ok(coins(env, b) > 0);
  });

  test('a cup with an entry: what it holds and what the game kept of it is no coin that is missing', async () => {
    await makeKeys(4);
    clock.set(T0);
    const c = cupWorld();
    const w = world();
    w.env.DB = readOnly(c.env.DB);
    const fits = async (what) => {
      for (const i of [1, 2]) {
        clock.add(i === 1 ? HOUR : 5 * MIN);
        c.sound();
        assert.equal(await looks(w, 'ledger', clock.t), 'ok', what);
      }
    };
    const [a, b] = await players(c.env, 2);
    for (const p of [a, b]) await buyCoins(c.env, p, 'p50');
    await fits('before');
    const cid = c.make({ entry: 50, start: clock.t + 4 * HOUR });
    await c.join(cid, a, b);
    await fits('two entries are in');
    const { start } = c.cup(cid);
    clock.set(start - 10 * MIN);
    await c.check(cid, a, b);
    clock.set(start);
    await c.tick(cid);
    const by = byId([a, b]);
    for (let i = 0; i < 5 && c.cup(cid).state !== 'done'; i++) {
      for (const g of c.games(cid).filter((x) => x.state === 'call')) await c.play(g.gid, by, { winner: a });
      await c.tick(cid);
    }
    await fits('played, and the prizes wait for a person');
    await c.pay(cid);
    assert.deepEqual([c.cup(cid).state, c.book(cid)], ['paid', { in: 100, prize: 90, house: 10 }]);
    await fits('paid out');
    // coins that are really missing are seen all the same
    c.env.DB.db.prepare('UPDATE accounts SET coins = coins - 3 WHERE id = ?').run(a.id);
    assert.equal(await looks(w, 'ledger', clock.t + HOUR), 'bad less');
  });

  test('a database without the cups yet is looked at as before', async () => {
    const w = world();
    const [a] = accounts(w, 1, { created: NOW - DAY });
    insertRow(w.db, 'ledger', { pid: a, d: 5, kind: 'start', ref: '', at: NOW, bal: 5 });
    sql(w, 'UPDATE accounts SET coins = 5 WHERE id = ?', a);
    w.db.db.exec('DROP TABLE IF EXISTS cup_book');
    assert.equal(await looks(w, 'ledger'), 'ok');
    sql(w, 'UPDATE accounts SET coins = 6 WHERE id = ?', a);
    assert.equal(await looks(w, 'ledger'), 'bad more');
  });

  test('a player whose coins are not the balance of the last row; one whose balance jumped', async () => {
    const w = world();
    const [a, b] = accounts(w, 2, { created: NOW - DAY, coins: 100 });
    await w.run(NOW, 'coins');
    assert.equal(w.says('coins'), 'ok');
    // a row in the book, but the account got more
    insertRow(w.db, 'ledger', { pid: a, d: 50, kind: 'admin', ref: '', at: NOW + MIN, bal: 150 });
    sql(w, 'UPDATE accounts SET coins = 160 WHERE id = ?', a);
    await w.run(NOW + 5 * MIN, 'coins');
    assert.deepEqual([w.says('coins'), JSON.parse(w.row('coins').n).n], ['bad off', 1]);
    await w.run(NOW + 10 * MIN, 'coins');
    assert.deepEqual([w.says('coins'), w.row('coins').bad_n], ['bad off', 2], 'it stays until it is put right');
    sql(w, 'UPDATE accounts SET coins = 150 WHERE id = ?', a);
    await w.run(NOW + 15 * MIN, 'coins');
    assert.equal(w.says('coins'), 'ok');
    // a row whose balance is more than the row adds
    insertRow(w.db, 'ledger', { pid: b, d: 5, kind: 'prize', ref: 'x', at: NOW + 16 * MIN, bal: 500 });
    sql(w, 'UPDATE accounts SET coins = 500 WHERE id = ?', b);
    await w.run(NOW + 20 * MIN, 'coins');
    assert.equal(w.says('coins'), 'bad off');
    // (the row that puts the book right: what was missing in it, the balance as it is)
    insertRow(w.db, 'ledger', { pid: b, d: 395, kind: 'admin', ref: '', at: NOW + 21 * MIN, bal: 500 });
    await w.run(NOW + 25 * MIN, 'coins');
    assert.equal(w.says('coins'), 'ok');
  });

  test('only the new rows are read; with very many at once only the newest', async () => {
    const w = world();
    const [a] = accounts(w, 1, { created: NOW - DAY });
    const add = w.db.db.prepare("INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, 1, 'admin', '', ?, ?)");
    for (let i = 1; i <= 6000; i++) add.run(a, NOW, i);
    sql(w, 'UPDATE accounts SET coins = 6000 WHERE id = ?', a);
    await w.run(NOW, 'coins');
    assert.equal(w.says('coins'), 'ok');
    assert.equal(JSON.parse(w.row('coins').keep).n, 6000);
    await w.run(NOW + 5 * MIN, 'coins');
    assert.equal(JSON.parse(w.row('coins').n).moved, 0);
  });

  test('a trouble that is too long ago to see again is over only when everything together fits', async () => {
    const w = world();
    const [a, b] = accounts(w, 2, { created: NOW - DAY, coins: 100 });
    await w.run(NOW, 'coins', 'ledger');
    insertRow(w.db, 'ledger', { pid: a, d: 1, kind: 'admin', ref: '', at: NOW, bal: 101 });
    for (const i of [1, 2]) await w.run(NOW + i * 5 * MIN, 'coins', 'ledger');
    assert.deepEqual([w.says('coins'), w.row('coins').bad_n], ['bad off', 2]);
    const add = w.db.db.prepare("INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, 1, 'admin', '', ?, ?)");
    for (let i = 1; i <= 1500; i++) add.run(b, NOW, 100 + i);
    sql(w, 'UPDATE accounts SET coins = 1600 WHERE id = ?', b);
    await w.run(NOW + 65 * MIN, 'coins', 'ledger');
    assert.deepEqual([w.says('coins'), w.row('coins').bad_n, w.says('ledger')], ['unknown too_many', 2, 'bad less']);
    sql(w, 'UPDATE accounts SET coins = 101 WHERE id = ?', a);
    for (const m of [70, 75]) await w.run(NOW + m * MIN, 'coins', 'ledger');
    assert.deepEqual([w.says('coins'), w.says('ledger')], ['ok', 'ok']);
  });

  test('all together: too many, too few; what an entry holds counts', async () => {
    const w = world();
    const [a, b] = accounts(w, 2, { created: NOW - DAY, coins: 100 });
    const tid = room(w, { state: 'open', deadline: NOW + HOUR });
    insertRow(w.db, 'entries', { tid, pid: a, name: 'A', st: 'paid', amt: 10, held: 1, joined: NOW });
    insertRow(w.db, 'ledger', { pid: a, d: -10, kind: 'fee', ref: tid, at: NOW, bal: 90 });
    sql(w, 'UPDATE accounts SET coins = 90 WHERE id = ?', a);
    await w.run(NOW, 'ledger');
    assert.deepEqual([w.says('ledger'), JSON.parse(w.row('ledger').n)], ['ok', { accounts: 2, today: 0, coins: 190, held: 10 }]);
    // an hour later only what is new is added
    insertRow(w.db, 'ledger', { pid: b, d: 30, kind: 'buy', ref: 'WA1', at: NOW, bal: 130 });
    sql(w, 'UPDATE accounts SET coins = 130 WHERE id = ?', b);
    await w.run(NOW + HOUR, 'ledger');
    assert.equal(w.says('ledger'), 'ok');
    assert.equal(JSON.parse(w.row('ledger').keep).made, 230);
    sql(w, 'UPDATE accounts SET coins = 120 WHERE id = ?', b);
    await w.run(NOW + 2 * HOUR, 'ledger');
    assert.deepEqual([w.says('ledger'), JSON.parse(w.row('ledger').n).diff], ['bad less', -10]);
    const kept = () => (({ row, made, sure }) => ({ row, made, sure }))(JSON.parse(w.row('ledger').keep));
    assert.deepEqual(kept(), { row: 0, made: 0, sure: 0 }, 'the next look adds up the whole book');
    await w.run(NOW + 2 * HOUR + 5 * MIN, 'ledger');
    assert.deepEqual([w.says('ledger'), w.row('ledger').bad_n], ['bad less', 2]);
    assert.deepEqual(kept(), { row: 4, made: 230, sure: 1 }, 'now it is sure, and the whole book is not read again and again');
    await w.run(NOW + 2 * HOUR + 10 * MIN, 'ledger');
    assert.equal(w.row('ledger').at, NOW + 2 * HOUR + 5 * MIN, 'known: an hour until the next look');
    sql(w, 'UPDATE accounts SET coins = 131 WHERE id = ?', b);
    await w.run(NOW + 3 * HOUR + 5 * MIN, 'ledger');
    assert.equal(w.says('ledger'), 'bad more');
    assert.deepEqual(kept(), { row: 4, made: 230, sure: 1 });
    sql(w, 'UPDATE accounts SET coins = 130 WHERE id = ?', b);
    await w.run(NOW + 5 * HOUR, 'ledger');
    assert.equal(w.says('ledger'), 'ok');
    assert.deepEqual(kept(), { row: 4, made: 230, sure: 0 });
  });

  test('a database put back from a copy: the sums kept are thrown away, and it is well again one look later', async () => {
    const w = world();
    accounts(w, 3, { created: NOW - DAY, coins: 100 });
    await w.run(NOW, 'ledger', 'coins');
    sql(w, 'DELETE FROM ledger WHERE n = 3');
    sql(w, 'UPDATE accounts SET coins = 0 WHERE rowid = 3');
    await w.run(NOW + HOUR, 'ledger', 'coins');
    assert.deepEqual([w.says('coins'), w.row('ledger').bad_n], ['ok new_book', 1]);
    await w.run(NOW + HOUR + 5 * MIN, 'ledger', 'coins');
    assert.equal(w.says('ledger'), 'ok');
    assert.equal(w.says('coins'), 'ok');
  });
});

describe('a new player can come in', () => {
  const cap = (w, n) => { setCfg({ DB: w.db }, 'max_accounts', n); w.set('max_accounts', n); };
  test('the real limit of the real server: near at 80 of 100, full at 100, closed at 0', async () => {
    const w = world();
    accounts(w, 79, { created: NOW - DAY });
    assert.equal(await looks(w, 'accounts'), 'ok');
    accounts(w, 1, { created: NOW - DAY });
    clock.set(NOW);
    assert.deepEqual((({ state, kind, n }) => ({ state, kind, n }))(await w.look('accounts', NOW)), { state: 'bad', kind: 'near', n: { n: 80, cap: 100, pct: 80 } });
    accounts(w, 20, { created: NOW - DAY });
    assert.equal(await looks(w, 'accounts'), 'bad full');
    cap(w, 500);
    assert.equal(await looks(w, 'accounts'), 'ok', 'the panel raised it');
    cap(w, 0);
    assert.equal(await looks(w, 'accounts'), 'off closed');
  });
  test('between two full looks it counts on from the last one', async () => {
    const w = world();
    accounts(w, 60, { created: NOW - DAY });
    sql(w, 'DELETE FROM accounts WHERE rowid IN (3, 4, 5)');
    clock.set(NOW);
    await w.run(NOW, 'ledger', 'accounts');
    assert.equal(JSON.parse(w.row('accounts').n).n, 57);
    accounts(w, 10, { created: NOW });
    sql(w, 'DELETE FROM accounts WHERE rowid = 70');
    await w.run(NOW + 5 * MIN, 'ledger', 'accounts');
    assert.equal(JSON.parse(w.row('accounts').n).n, 66);
    assert.equal(w.db.asked.filter((s) => /COUNT\(\*\).*FROM accounts/.test(s)).length, 2, 'the whole table is read once an hour');
  });
  test('it cannot tell without the server’s settings', async () => {
    const w = world();
    w.answers.API = () => { throw new TypeError('no answer'); };
    assert.equal(await looks(w, 'accounts'), 'unknown no_answer');
  });
  test('networks: one that used up its new accounts of today', async () => {
    const w = world();
    const put = (h, n, day = dayOf(NOW)) => insertRow(w.db, 'ip_days', { h, day, n });
    put('a', 19);
    put('b', 20, dayOf(NOW) - 1);
    assert.equal(await looks(w, 'networks'), 'ok');
    put('c', 20);
    put('d', 20);
    clock.set(NOW);
    assert.deepEqual((await w.look('networks', NOW)).n, { n: 2 });
    put('e', 33);
    assert.equal(await looks(w, 'networks'), 'off number_not_known', 'more than the number: the server has a higher one');
    w.env.PER_ADDRESS = '500';
    assert.equal(await looks(w, 'networks'), 'ok');
  });
  test('networks: only new accounts count, not the look-ups after a reinstall nor the words to SUPPORT from that address', async () => {
    clock.set(NOW);
    const env = makeEnv({}, { support: true });
    const w = world({ DB: readOnly(env.DB) });
    const [a, b] = await players(env, 2);
    const o = { ip: a.ip };
    const seen = async () => { const r = await w.look('networks', NOW); return [say(r), r.n]; };
    for (let i = 0; i < 3; i++) assert.equal((await post(env, a, '/v1/restore/find', { dev: 'd'.repeat(64) }, o)).status, 404);
    for (const p of [a, b]) assert.equal((await post(env, p, '/v1/support/send', { topic: 'other', words: 'Where do I see my coins?' }, o)).status, 200);
    // (the rows: a new account from each of two addresses; two messages and three look-ups from the first one)
    assert.deepEqual(rowsOf(env.DB, 'SELECT n FROM ip_days ORDER BY n').map((r) => r.n), [1, 1, 2, 3]);
    for (const n of [NEW_ACCOUNTS_PER_IP, RESTORE_FINDS_PER_IP - 1]) {
      env.DB.db.prepare('UPDATE ip_days SET n = ? WHERE n > 1').run(n);
      assert.deepEqual(await seen(), ['ok', { top: 1 }], `${n} of each`);
    }
    env.DB.db.prepare('UPDATE ip_days SET n = ? WHERE n = 1').run(NEW_ACCOUNTS_PER_IP);
    assert.deepEqual(await seen(), ['bad used_up', { n: 2 }]);
  });
  test('networks: the server counts three things by address in that table, and each is held to its own number', async () => {
    await makeKeys(3);
    clock.set(T0);
    const env = makeEnv({}, { support: true });
    const w = world();
    w.env.DB = readOnly(env.DB);
    const list = await players(env, 3);
    // (the addresses of the three accounts, one of a phone with a fresh install and one of a player who writes to us)
    assert.equal((await post(env, list[0], '/v1/restore/find', { dev: 'd'.repeat(64) }, { ip: '203.0.113.5' })).body.err, 'none');
    assert.equal((await post(env, list[1], '/v1/support/send', { topic: 'bug', words: 'The door is stuck.', ver: 40, device: 'Test phone' }, { ip: '203.0.113.6' })).status, 200);
    const all = rowsOf(env.DB, 'SELECT h, n, op FROM ip_days ORDER BY rowid');
    assert.deepEqual(all.map((r) => [r.n, r.op.replace(/[0-9a-f]{32}$/, '#')]), [[1, '#'], [1, '#'], [1, '#'], [1, 'restore #'], [1, 'support #']], 'whose count a row is stands in it');
    const [account, , , asked, wrote] = all.map((r) => r.h);
    const say3 = async (a, r, s) => {
      for (const [h, n] of [[account, a], [asked, r], [wrote, s]]) env.DB.db.prepare('UPDATE ip_days SET n = ? WHERE h = ?').run(n, h);
      const { state, kind, n } = await w.look('networks', T0);
      return [`${state} ${kind}`.trim(), n];
    };
    const [A, R, S] = [NEW_ACCOUNTS_PER_IP, RESTORE_FINDS_PER_IP, DAY_ADDRESS];
    assert.ok(R > 10 * A && S > A, 'so the numbers of one are nothing out of the way for another');
    assert.deepEqual(await say3(3, R - 1, S), ['ok', { top: 3 }], 'thousands of look-ups and a full day of messages are no trouble of the new accounts');
    assert.deepEqual(await say3(3, A, A), ['ok', { top: 3 }], 'nor is a look-up or a message whose count is just there');
    assert.deepEqual(await say3(A, R - 1, S), ['bad used_up', { n: 1 }]);
    assert.deepEqual(await say3(3, R, S), ['bad look_ups', { n: 1 }]);
    assert.deepEqual(await say3(A, R, S), ['bad used_up', { n: 1 }], 'who cannot come in at all comes first');
    assert.deepEqual(await say3(A + 1, R, S), ['bad look_ups', { n: 1 }], 'also while the number of the new accounts is not known here');
    assert.deepEqual(await say3(A + 1, R - 1, S), ['off number_not_known', {}]);
    w.env.PER_ADDRESS = '300';
    assert.deepEqual(await say3(A + 1, R - 1, S), ['ok', { top: A + 1 }]);
    assert.deepEqual(await say3(299, 300, S), ['ok', { top: 299 }]);
    assert.deepEqual(await say3(300, 300, S), ['bad used_up', { n: 1 }]);
    env.DB.db.prepare('UPDATE ip_days SET day = day - 1').run();
    assert.deepEqual(await say3(300, R, S), ['ok', { top: 0 }], 'the day before is over');
  });
});

describe('payments', () => {
  let n = 0;
  const order = (w, o) => insertRow(w.db, 'pay_orders', {
    oid: `WA${String(++n).padStart(24, '0')}`, pid: 'p', pack: 'p10', coins: 10, inr: '10.00', vkey: 'v', url: 'u', state: 'pending', created: NOW - 20 * MIN, expires: NOW, next_check: NOW + MIN, ...o,
  });
  test('open orders that are asked about on time are nothing', async () => {
    const w = world();
    order(w, {});
    order(w, { state: 'failed', next_check: NOW - 10 * MIN });
    order(w, { next_check: 0 });                                       // (an older server's: it is asked about after the others)
    order(w, { state: 'paid', paid_at: NOW - 10 * MIN, next_check: 0 });
    clock.set(NOW);
    const r = await w.look('payments', NOW);
    assert.deepEqual([r.state, r.n], ['ok', { open: 3, paid: 1 }]);
  });
  test('orders nobody asks about; ones closed or settled by hand are not looked at', async () => {
    const w = world();
    order(w, { created: NOW - 3 * HOUR, next_check: NOW - 40 * MIN, closed_at: NOW });
    order(w, { created: Date.UTC(2026, 10, 1), next_check: NOW - 40 * MIN });
    assert.equal(await looks(w, 'payments'), 'ok');
    order(w, { created: NOW - 3 * HOUR, next_check: NOW - 47 * MIN });
    clock.set(NOW);
    const r = await w.look('payments', NOW);
    assert.deepEqual([say(r), r.n], ['bad late', { open: 1, paid: 0, n: 1, min: 47 }]);
  });
  test('the payment company does not answer: several orders, and nobody else is paid', async () => {
    const w = world();
    order(w, { misses: 4 });
    assert.equal(await looks(w, 'payments'), 'ok', 'one alone says nothing');
    order(w, { misses: 3 });
    assert.equal(await looks(w, 'payments'), 'bad silent');
    order(w, { state: 'paid', paid_at: NOW - MIN, next_check: 0 });
    assert.equal(await looks(w, 'payments'), 'ok', 'it does answer');
  });
  test('money for an account that is gone waits for the owner', async () => {
    const w = world();
    assert.equal(await looks(w, 'orphans'), 'ok');
    order(w, { state: 'orphan', orphan_at: NOW - DAY, next_check: 0 });
    order(w, { state: 'upi_refunded', refunded_at: NOW, next_check: 0 });
    clock.set(NOW);
    assert.deepEqual((await w.look('orphans', NOW)).n, { n: 1 });
  });
});

describe('withdrawals', () => {
  test('are told of when the oldest waits a day', async () => {
    const w = world();
    let n = 0;
    const ask = (created, state = 'requested') => insertRow(w.db, 'withdrawals', { wid: `W${++n}`, pid: 'p', amount: 100, upi: 'x', state, created });
    ask(NOW - 40 * HOUR, 'paid');
    ask(NOW - 23 * HOUR);
    clock.set(NOW);
    const r = await w.look('withdrawals', NOW);
    assert.deepEqual([say(r), r.n], ['ok', { n: 1, h: 23 }]);
    ask(NOW - 25 * HOUR);
    const s = await w.look('withdrawals', NOW);
    assert.deepEqual([say(s), s.n], ['bad waiting', { n: 2, h: 25 }]);
  });
});

describe('rooms with an entry', () => {
  test('one that is a quarter of an hour past its end is stuck', async () => {
    const w = world();
    room(w, { state: 'started', deadline: NOW - 14 * MIN });
    room(w, { state: 'open', deadline: NOW + MIN });
    room(w, { state: 'done', deadline: NOW - DAY });
    room(w, { state: 'refunded', deadline: NOW - DAY });
    assert.equal(await looks(w, 'rooms'), 'ok');
    room(w, { state: 'started', deadline: NOW - 16 * MIN });
    room(w, { state: 'open', deadline: NOW - 3 * HOUR });
    clock.set(NOW);
    assert.deepEqual((await w.look('rooms', NOW)).n, { n: 2 });
  });
});
