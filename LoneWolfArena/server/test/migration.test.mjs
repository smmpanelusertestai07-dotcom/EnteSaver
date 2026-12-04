// MIGRATION 0006 on a database that has lived (0001-0005 with data, as the live one has): every
// row kept, the new tables and columns there, and the server working on it at once.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { IST_OFFSET } from '../src/config.js';
import { D1Shim, MIGRATION_FILES, Player, T0, audit, clock, get, hello, makeKeys, migrationSql, post, q, q1 } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(3);
});
after(() => clock.restore());

const DAY_MS = 24 * 3600 * 1000;
const OLD = MIGRATION_FILES.filter((f) => f < '0006');
const NEW = MIGRATION_FILES.filter((f) => f >= '0006');

// What the live database could hold after 0005: three accounts (one closed by a recovery), a
// finished paid challenge, an open one, a bought pack, two withdrawals, the old kinds of rows.
function lived(a, b, c) {
  const DB = new D1Shim();
  for (const f of OLD) DB.db.exec(migrationSql(f));
  const t = T0 - 3 * DAY_MS;
  const day = Math.floor((t + IST_OFFSET) / DAY_MS);
  const acct = DB.db.prepare(`INSERT INTO accounts (id, pk, name, ver, coins, paid_coins, win_coins, last_ts, created, seen, daily_day, rec_hash, closed, closed_at, moved_to)
    VALUES (?, ?, ?, '1.13.0', ?, 0, ?, ?, ?, ?, ?, ?, ?, ?, ?)`);
  acct.run(a.id, a.pk, 'ALPHA', 315, 10, t + 9, t, t, day, 'a'.repeat(64), 0, 0, '');
  acct.run(b.id, b.pk, 'BRAVO', 0, 0, t + 5, t, t, day, null, 1, t + 6, a.id);
  acct.run(c.id, c.pk, 'CHARLIE', 240, 0, t + 9, t, t, day, 'c'.repeat(64), 0, 0, '');
  const X = '0123456789abcdef';
  const Y = 'fedcba9876543210';
  DB.db.exec(`INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, state, started, ended, deadline, pot, outcome)
    VALUES ('${X}', '${a.id}', 'ALPHA', 'OLD ROOM', '111111', 30, 1, 2, ${t}, 'done', ${t + 1}, ${t + 2}, ${t + 1800000}, 60,
      '{"win_team":0,"prize_each":60,"winners":["${a.id}"],"why":"votes"}')`);
  DB.db.exec(`INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, state, deadline)
    VALUES ('${Y}', '${c.id}', 'CHARLIE', 'OPEN ROOM', '222222', 10, 1, 2, ${T0 - 60000}, 'open', ${T0 + 600000})`);
  const ent = DB.db.prepare('INSERT INTO entries (tid, pid, name, amt, st, team, joined, prize, held, win_amt) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
  ent.run(X, a.id, 'ALPHA', 30, 'won', 0, t, 60, 1, 0);
  ent.run(X, c.id, 'CHARLIE', 30, 'lost', 1, t, 0, 1, 0);
  ent.run(Y, c.id, 'CHARLIE', 10, 'paid', -1, T0 - 60000, 0, 0, 0);
  ent.run(Y, a.id, 'ALPHA', 10, 'paid', -1, T0 - 50000, 0, 1, 0);
  const led = DB.db.prepare('INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) VALUES (?, ?, 0, ?, ?, ?, ?, ?)');
  for (const r of [
    [a.id, 200, 0, 'start', '', t, 200],
    [b.id, 40, 0, 'start', '', t, 40],
    [c.id, 200, 0, 'start', '', t, 200],
    [c.id, 50, 0, 'daily', '', t, 250],
    [c.id, 20, 0, 'test', '', t, 270],
    [a.id, -30, 0, 'fee', X, t + 1, 170],
    [c.id, -30, 0, 'fee', X, t + 1, 240],
    [a.id, 60, 60, 'prize', X, t + 2, 230],
    [a.id, 100, 0, 'buy', 'WA00000000000000000000000A', t + 3, 330],
    [a.id, -30, -30, 'withdraw', 'WD0000000000000001', t + 4, 300],
    [a.id, -20, -20, 'withdraw', 'WD0000000000000002', t + 4, 280],
    [b.id, -40, 0, 'recover_out', a.id, t + 6, 0],
    [a.id, 40, 0, 'recover_in', b.id, t + 6, 320],
    [a.id, -10, 0, 'fee', Y, T0 - 50000, 310],
    [a.id, 5, 0, 'admin', '', T0 - 40000, 315],
  ]) {
    led.run(...r);
  }
  DB.db.exec(`INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr)
    VALUES ('WA00000000000000000000000A', '${a.id}', 'c100', 100, '10.00', 'vk', 'https://tranzupi.com/pay/x', 'paid', ${t + 3}, ${t + 183000}, ${t + 3}, '412233445566')`);
  DB.db.exec(`INSERT INTO withdrawals (wid, pid, upi, amount, state, created, done_at) VALUES
    ('WD0000000000000001', '${a.id}', 'alpha@ybl', 30, 'requested', ${t + 4}, 0),
    ('WD0000000000000002', '${a.id}', 'alpha@ybl', 20, 'paid', ${t + 4}, ${t + 5})`);
  DB.db.exec(`INSERT INTO ip_days (h, day, n, op) VALUES ('${'9'.repeat(64)}', ${day}, 2, 'x')`);
  return DB;
}

test('0006 on a lived database: every row kept, the new tables and columns there, the server works on it', async () => {
  clock.set(T0);
  assert.deepEqual(NEW, ['0006_settings_restore.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const DB = lived(a, b, c);
  const env = { DB, TEST_MODE: 'false' };
  const before = {
    ledger: q(env, 'SELECT n, pid, d, pd, w, kind, ref, at, bal FROM ledger ORDER BY n'),
    accounts: q(env, 'SELECT * FROM accounts ORDER BY id'),
    entries: q(env, 'SELECT * FROM entries ORDER BY tid, pid'),
    challenges: q(env, 'SELECT * FROM challenges ORDER BY tid'),
    orders: q(env, 'SELECT * FROM pay_orders'),
    withdrawals: q(env, 'SELECT * FROM withdrawals ORDER BY wid'),
    ip: q(env, 'SELECT * FROM ip_days'),
  };

  for (const f of NEW) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  assert.deepEqual(q(env, 'SELECT n, pid, d, pd, w, kind, ref, at, bal FROM ledger ORDER BY n'), before.ledger, 'the ledger, row by row, n kept');
  assert.deepEqual(q(env, "SELECT DISTINCT note FROM ledger"), [{ note: '' }]);
  assert.deepEqual(q(env, 'SELECT * FROM accounts ORDER BY id'), before.accounts);
  assert.deepEqual(q(env, 'SELECT * FROM entries ORDER BY tid, pid'), before.entries);
  assert.deepEqual(q(env, 'SELECT * FROM challenges ORDER BY tid'), before.challenges);
  assert.deepEqual(q(env, 'SELECT * FROM pay_orders'), before.orders);
  assert.deepEqual(q(env, 'SELECT * FROM ip_days'), before.ip);
  assert.deepEqual(
    q(env, 'SELECT * FROM withdrawals ORDER BY wid'),
    before.withdrawals.map((w) => ({ ...w, note: '', by: '' })),
  );
  for (const t of ['config', 'restores', 'gifts']) assert.equal(q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n, 0, t);
  const idx = q(env, "SELECT name, tbl_name FROM sqlite_master WHERE type = 'index' AND name NOT LIKE 'sqlite_%' ORDER BY name").map((r) => `${r.tbl_name}.${r.name}`);
  for (const want of ['ledger.ledger_pid', 'ledger.ledger_kind', 'restores.restores_pid', 'withdrawals.withdrawals_pid', 'withdrawals.withdrawals_state']) {
    assert.ok(idx.includes(want), want);
  }
  // the ledger's new kinds are in, anything else still out
  assert.throws(() => DB.db.exec(`INSERT INTO ledger (pid, d, kind, at, bal) VALUES ('${a.id}', 0, 'magic', 0, 0)`), /CHECK/);
  // the same schema as a database made from nothing
  const fresh = new D1Shim();
  for (const f of MIGRATION_FILES) fresh.db.exec(migrationSql(f));
  const schema = (db) => db.prepare("SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all();
  assert.deepEqual(schema(DB.db), schema(fresh.db));
  audit(env); // (the made-up history is a consistent one)

  // the server on it
  const me = await get(env, a, '/v1/me');
  assert.deepEqual([me.status, me.body.coins, me.body.win_coins, me.body.active], [200, 315, 10, 'fedcba9876543210']);
  const tx = (await get(env, a, '/v1/tx')).body.rows;
  const reason = (kind, ref) => tx.find((r) => r.kind === kind && (ref === undefined || r.ref === ref)).reason;
  assert.equal(reason('withdraw', 'WD0000000000000001'), 'Withdrawal to alpha@ybl (requested)');
  assert.equal(reason('withdraw', 'WD0000000000000002'), 'Withdrawal to alpha@ybl (paid)');
  assert.equal(reason('admin'), 'Adjusted by admin');
  assert.equal(reason('buy'), 'Coins bought (UPI ₹10.00)');
  assert.equal((await hello(env, b)).body.err, 'closed');
  const h = await hello(env, c);
  assert.deepEqual([h.status, h.body.coins, h.body.bonus], [200, 240, 0], 'an old account gets no welcome bonus');
  assert.equal((await post(env, c, '/v1/gift', { to: a.id, amount: 10, op: 'first-gift-after-0006' })).status, 200);
  assert.deepEqual((await post(env, a, '/v1/t/fedcba9876543210/leave')).body.coins, 335);
  const s = await post(env, a, '/v1/restore/save', { dev: 'ab'.repeat(32), blob: 'QUJDRA==' });
  assert.equal(s.status, 200);
  audit(env);
});
