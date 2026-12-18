// THE INBOX's hooks in wa-api (src/notify.js noteRows; each hook's place in its batch is described
// there and at the hook): with the setting notes on, each coin move writes one note to each player
// it reached, in its own batch, and none when it is refused or repeated; with notes off, every batch
// is exactly the batch without the INBOX (the same statements, in the same order), whether the
// INBOX's tables are there or not. The admin's hooks are in admin/test/notify.test.mjs.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { WITHDRAW_WAIT } from '../src/config.js';
import { NOTES_TABLES } from '../src/notify.js';
import {
  MIN, Player, SEC, T0, audit, buyCoins, challenge, clock, fakePay, get, give, hello, makeEnv, makeKeys, post, q, q1, startWith, sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const BASE = { signup_bonus: 0, withdraw_min_bought: 0 };
const VARS = { TEST_MODE: 'false', WITHDRAW_AUTO_RETURN: 'true' };
const envOf = (notes, vars = {}) => makeEnv({ ...VARS, ...vars }, { ...BASE, notes });
const notesOf = (env) => q(env, 'SELECT pid, kind, ref, num, title, go, push FROM notes ORDER BY n');
const NOTE_SQL = /^\s*INSERT INTO notes\b/;
const INBOX_TABLE = new RegExp(`\\b(${NOTES_TABLES.join('|')})\\b`);

// Every batch the Worker sends: the SQL of each statement, in order.
function recordBatches(env) {
  const seen = [];
  const batch = env.DB.batch.bind(env.DB);
  env.DB.batch = async (list) => {
    seen.push(list.map((s) => s.sql));
    return batch(list);
  };
  return seen;
}

let ips = 0;
const player = (name) => new Player(name, { ip: `203.0.113.${(++ips % 200) + 1}` });

// One of each coin move a hook writes for, in wa-api: a coin order paid; a room the host cancels;
// a room started with one paid player left out, then won by its host; a gift; a withdrawal the cron
// returns late; a recovery. Returns the players and the rooms.
async function scenario(env) {
  const [h, b, c, d] = ['HOST', 'BRAVO', 'CHARLIE', 'DELTA'].map(player);
  const rec = {};
  for (const p of [h, b, c, d]) {
    const r = await hello(env, p);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    rec[p.name] = r.body.recovery;
  }
  give(env, h, 100, 300);
  give(env, b, 100, 0);
  give(env, c, 100, 0);
  const order = await buyCoins(env, h, 'p10');
  const cancelled = await challenge(env, h, [b], { size: 2, fee: 10 });
  assert.equal((await post(env, h, `/v1/t/${cancelled}/cancel`)).status, 200);
  const won = await challenge(env, h, [b, c], { size: 2, fee: 10 });
  await startWith(env, h, won, [[h, 0], [b, 1]]);
  clock.add(150 * SEC);
  for (const p of [h, b]) assert.equal((await post(env, p, `/v1/t/${won}/beat`)).status, 200);
  clock.add(30 * SEC);
  for (const p of [h, b]) await post(env, p, `/v1/t/${won}/result`, { win_team: 0 });
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', won).state, 'done');
  const g = await post(env, h, '/v1/gift', { to: b.id, amount: 1, op: 'gift-op-000000001' });
  assert.equal(g.status, 200, JSON.stringify(g.body));
  const w = await post(env, h, '/v1/withdraw', { upi: 'player@ybl', amount: 100 });
  assert.equal(w.status, 200, JSON.stringify(w.body));
  env.DB.db.prepare('UPDATE withdrawals SET created = ? WHERE wid = ?').run(Date.now() - WITHDRAW_WAIT, w.body.wid);
  await sweep(env);
  assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', w.body.wid).state, 'rejected');
  const r = await post(env, d, '/v1/recover', { code: rec.CHARLIE });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  audit(env);
  return { h, b, c, d, oid: order.oid, cancelled, won, wid: w.body.wid };
}

describe('notes on', () => {
  test('each coin move writes one note to each player it reached, with its kind, number and reference', async () => {
    clock.set(T0);
    const env = envOf(true);
    const { h, b, c, d, oid, cancelled, won, wid } = await scenario(env);
    const prize = q1(env, 'SELECT prize FROM entries WHERE tid = ? AND pid = ?', won, h.id).prize;
    const got = notesOf(env).map((x) => [x.pid, x.kind, x.ref, x.num, x.push]);
    assert.deepEqual(got, [
      [h.id, 'paid', oid, 10, 2],
      [b.id, 'room_refund', cancelled, 10, 2], // (the host cancelled his own room: none for him)
      [c.id, 'room_out', won, 10, 2],
      [b.id, 'room_start', won, 0, 2],
      [h.id, 'room_won', won, prize, 2],
      [b.id, 'room_lost', won, 0, 2],
      [b.id, 'gift', 'gift-op-000000001', 1, 2],
      [h.id, 'wd_late', wid, 100, 2],
      [c.id, 'moved_away', '', 0, 2],
    ]);
    // what the game shows of them
    const inbox = (await get(env, b, '/v1/notes')).body;
    assert.deepEqual(inbox.notes.map((x) => [x.kind, x.body, x.go]), [
      ['gift', 'A player sent you 1 coins.', 'coins'],
      ['room_lost', 'A room you played has ended. Its result is in your history.', 'tx'],
      ['room_start', 'A room you joined has started. Open the game to play.', `room:${won}`],
      ['room_refund', 'A room did not take place: its fee of 10 coins is back in your wallet.', 'tx'],
    ]);
    assert.equal((await get(env, b, '/v1/lobby')).body.inbox.unread, 4);
    void d;
  });

  test('a refused or repeated move writes no note: the same gift again, a gift over the limit, the same payment checked again', async () => {
    clock.set(T0 + 3600 * SEC);
    const env = envOf(true);
    const [h, b] = [player('ONE'), player('TWO')];
    await hello(env, h);
    await hello(env, b);
    const gw = fakePay();
    try {
      env.TRANZUPI_KEY = 'k-test';
      const o = (await post(env, h, '/v1/buy', { pack: 'p10' })).body;
      gw.status[o.oid] = 'SUCCESS';
      for (let i = 0; i < 2; i++) assert.equal((await get(env, h, `/v1/buy/${o.oid}`)).body.state, 'paid');
      await sweep(env);
    } finally {
      gw.restore();
    }
    const body = { to: b.id, amount: 1, op: 'gift-op-000000002' };
    assert.equal((await post(env, h, '/v1/gift', body)).status, 200);
    assert.equal((await post(env, h, '/v1/gift', body)).status, 200, 'the same op: answered again');
    assert.notEqual((await post(env, h, '/v1/gift', { ...body, amount: 10, op: 'gift-op-000000003' })).status, 200, 'refused');
    assert.deepEqual(notesOf(env).map((x) => [x.pid, x.kind]), [[h.id, 'paid'], [b.id, 'gift']]);
  });

  test('a payment of part of the price: the note says the coins credited; less than one coin: paid_short once', async () => {
    clock.set(T0 + 7200 * SEC);
    const env = envOf(true);
    const p = player('PART');
    await hello(env, p);
    const gw = fakePay();
    try {
      env.TRANZUPI_KEY = 'k-test';
      const o1 = (await post(env, p, '/v1/buy', { pack: 'p50' })).body;
      gw.status[o1.oid] = 'SUCCESS';
      gw.amounts[o1.oid] = '20.00';
      assert.equal((await get(env, p, `/v1/buy/${o1.oid}`)).body.state, 'paid');
      const o2 = (await post(env, p, '/v1/buy', { pack: 'p10' })).body;
      gw.status[o2.oid] = 'SUCCESS';
      gw.amounts[o2.oid] = '0.50';
      await get(env, p, `/v1/buy/${o2.oid}`);
      await get(env, p, `/v1/buy/${o2.oid}`);
      await sweep(env);
      const coins = q1(env, 'SELECT coins FROM pay_orders WHERE oid = ?', o1.oid).coins;
      assert.ok(coins > 0 && coins < 50);
      assert.deepEqual(notesOf(env).map((x) => [x.kind, x.ref, x.num]), [['paid', o1.oid, coins], ['paid_short', o2.oid, 0]]);
    } finally {
      gw.restore();
    }
  });

  test('credit on return: a hello with no order to credit writes no note (and never fails); with one, paid_back', async () => {
    clock.set(T0 + 3 * 3600 * SEC);
    const env = envOf(true, { CREDIT_ON_RETURN: 'true' });
    const p = player('BACK');
    assert.equal((await hello(env, p)).status, 200);
    assert.deepEqual(notesOf(env), []);
    // an orphan of that id (paid while its account was deleted), to be credited when it comes back
    env.DB.db.exec(`DELETE FROM accounts WHERE id = '${p.id}'`);
    env.DB.db
      .prepare(`INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr, return_credit)
        VALUES ('ORPHAN000000000000000001', ?, 'p10', 10, '10.00', 'vk', '', 'orphan', ?, ?, ?, 'UTR1', 1)`)
      .run(p.id, Date.now() - MIN, Date.now() + MIN, Date.now() - MIN);
    clock.add(SEC);
    assert.equal((await hello(env, p)).status, 200);
    assert.deepEqual(notesOf(env).map((x) => [x.pid, x.kind, x.num]), [[p.id, 'paid_back', 10]]);
  });
});

describe('notes off', () => {
  test('every batch is exactly the batch without the INBOX: the same statements in the same order, none on its tables; the same with its tables dropped', async () => {
    const runs = {};
    for (const mode of ['on', 'off', 'gone']) {
      clock.set(T0);
      ips = 0;
      const env = envOf(mode === 'on');
      if (mode === 'gone') for (const t of NOTES_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
      const seen = recordBatches(env);
      await scenario(env);
      runs[mode] = seen;
    }
    const withoutNotes = runs.on.map((b) => b.filter((sql) => !NOTE_SQL.test(sql)));
    assert.ok(runs.on.flat().filter((sql) => NOTE_SQL.test(sql)).length >= 9, 'the hooks wrote in "on"');
    assert.deepEqual(runs.off, withoutNotes, 'off = on without its note statements');
    assert.deepEqual(runs.gone, runs.off, 'the same without the tables');
    assert.deepEqual(runs.off.flat().filter((sql) => INBOX_TABLE.test(sql)), [], 'off: no statement on the INBOX tables');
  });
});
