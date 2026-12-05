// MIGRATIONS 0006 to 0009 on a database that has lived (0001-0005 with data, as the live one had;
// then 0006, 0007 and 0008 with data of their own): every row kept, the new tables and columns
// there, and the server working on it once the later migrations are in too (wa-api of now reads
// accounts.bought_paise, 0009: the database is migrated before wa-api is deployed, README DEPLOY).
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { IST_OFFSET } from '../src/config.js';
import { D1Shim, MIGRATION_FILES, Player, T0, audit, clock, get, hello, makeKeys, migrationSql, post, q, q1 } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(6);
});
after(() => clock.restore());

const DAY_MS = 24 * 3600 * 1000;
const OLD = MIGRATION_FILES.filter((f) => f < '0006');
const NEW = MIGRATION_FILES.filter((f) => f >= '0006' && f < '0007');
const SEVEN = MIGRATION_FILES.filter((f) => f >= '0007' && f < '0008');
const EIGHT = MIGRATION_FILES.filter((f) => f >= '0008' && f < '0009');
const NINE = MIGRATION_FILES.filter((f) => f >= '0009' && f < '0010');
// The migrations after `last`, as the deploy applies whatever is not applied yet before wa-api.
const migrateAfter = (DB, last) => {
  for (const f of MIGRATION_FILES.filter((x) => x > last)) DB.db.exec(migrationSql(f));
};
const schema = (db) => db.prepare("SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all();
const freshUpTo = (last) => {
  const fresh = new D1Shim();
  for (const f of MIGRATION_FILES.filter((x) => x <= last)) fresh.db.exec(migrationSql(f));
  return fresh;
};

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

test('0006 on a lived database: every row kept, the new tables and columns there, the server works on it (with the later migrations)', async () => {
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
  // the same schema as a database made from nothing up to 0006
  assert.deepEqual(schema(DB.db), schema(freshUpTo(NEW[0]).db));
  audit(env); // (the made-up history is a consistent one)

  // the server on it, once the later migrations are in too (0009: a's Rs 10 order counts as bought)
  migrateAfter(DB, NEW.at(-1));
  const me = await get(env, a, '/v1/me');
  assert.deepEqual([me.status, me.body.coins, me.body.win_coins, me.body.active, me.body.bought], [200, 315, 10, 'fedcba9876543210', 10]);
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

// What 0006 added that 0007 must keep: settings, a restore blob, a gift with both of its ledger
// rows, a ledger note, a withdrawal answered with a note.
function lived6(a, b, c) {
  const DB = lived(a, b, c);
  for (const f of NEW) DB.db.exec(migrationSql(f));
  const t = T0 - DAY_MS;
  DB.db.exec(`INSERT INTO config (k, v, at, by) VALUES ('notice', '"Hello"', ${t}, 'owner'), ('withdraw_amounts', '[100]', ${t}, 'owner')`);
  DB.db.exec(`INSERT INTO restores (dev, pid, blob, at) VALUES ('${'ab'.repeat(32)}', '${c.id}', 'QUJDRA==', ${t})`);
  DB.db.exec(`INSERT INTO gifts (pid, op, rid, amount, name, at, coins, win_coins) VALUES ('${c.id}', 'gift-op-0123456789', '${a.id}', 5, 'ALPHA', ${t}, 235, 0)`);
  const led = DB.db.prepare('INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal, note) VALUES (?, ?, 0, 0, ?, ?, ?, ?, ?)');
  led.run(c.id, -5, 'gift', a.id, t, 235, 'ALPHA');
  led.run(a.id, 5, 'gift', c.id, t, 320, 'CHARLIE');
  led.run(c.id, 10, 'bonus', '', t + 1, 245, '');
  DB.db.exec(`UPDATE accounts SET coins = 245 WHERE id = '${c.id}'`);
  DB.db.exec(`UPDATE accounts SET coins = 320 WHERE id = '${a.id}'`);
  DB.db.exec(`UPDATE withdrawals SET note = 'UTR 998877', by = 'owner' WHERE wid = 'WD0000000000000002'`);
  return DB;
}

test('0007 on a lived database (0001-0006 with data): every row kept, accounts.blocked and the admin tables there, the server works on it', async () => {
  clock.set(T0);
  assert.deepEqual(SEVEN, ['0007_admin.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const DB = lived6(a, b, c);
  const env = { DB, TEST_MODE: 'false' };
  const tables = ['accounts', 'challenges', 'entries', 'ledger', 'ip_days', 'pay_orders', 'withdrawals', 'config', 'restores', 'gifts'];
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  audit(env);

  for (const f of SEVEN) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) {
    const want = t === 'accounts' ? before[t].map((r) => ({ ...r, blocked: 0 })) : before[t];
    assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), want, `${t}: every row kept`);
  }
  for (const t of ['admin_users', 'admin_sessions', 'admin_fails', 'admin_locks', 'admin_log']) assert.equal(q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n, 0, t);
  const idx = q(env, "SELECT name, tbl_name FROM sqlite_master WHERE type = 'index' AND name NOT LIKE 'sqlite_%' ORDER BY name").map((r) => `${r.tbl_name}.${r.name}`);
  for (const want of ['ledger.ledger_kind_n', 'ledger.ledger_ref', 'pay_orders.pay_orders_created', 'admin_log.admin_log_target', 'admin_sessions.admin_sessions_user']) {
    assert.ok(idx.includes(want), want);
  }
  assert.throws(() => DB.db.exec(`UPDATE accounts SET blocked = 2 WHERE id = '${a.id}'`), /CHECK/);
  assert.throws(() => DB.db.exec("INSERT INTO admin_users (name, salt, hash, iter, created, changed) VALUES ('x', 's', 'h', 500, 0, 0)"), /CHECK/, 'iter in range');
  assert.throws(() => DB.db.exec("INSERT INTO admin_log (at, user, action, op) VALUES (1, 'x', 'y', 'same'), (2, 'x', 'y', 'same')"), /UNIQUE/, 'an op once');
  // the same schema as a database made from nothing
  assert.deepEqual(schema(DB.db), schema(freshUpTo(SEVEN[0]).db));
  audit(env);

  // the server on it (with the later migrations): the old rows read as before; a recovered account
  // is "closed", a blocked one "blocked"
  migrateAfter(DB, SEVEN.at(-1));
  const tx = (await get(env, c, '/v1/tx')).body.rows;
  assert.deepEqual(tx.slice(0, 2).map((r) => r.reason), ['Welcome bonus', 'Gift to ALPHA']);
  assert.equal((await hello(env, b)).body.err, 'closed');
  q(env, `UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?`, c.id);
  assert.deepEqual([(await hello(env, c)).status, (await get(env, c, '/v1/me')).body.err], [403, 'blocked']);
  q(env, `UPDATE accounts SET closed = 0, blocked = 0 WHERE id = ?`, c.id);
  const h = await hello(env, c);
  assert.deepEqual([h.status, h.body.coins, h.body.bonus], [200, 245, 0]);
  assert.equal((await post(env, a, '/v1/t/fedcba9876543210/leave')).status, 200);
  audit(env);
});

// What 0007 added that 0008 must keep, and an order in every state: a paid one (from lived()), one
// pending now, one pending since two days, one failed; an admin user, session and audit row.
function lived7(a, b, c) {
  const DB = lived6(a, b, c);
  for (const f of SEVEN) DB.db.exec(migrationSql(f));
  const order = DB.db.prepare(`INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
    VALUES (?, ?, 'c10', 10, '1.00', ?, 'https://tranzupi.com/pay/y', ?, ?, ?)`);
  order.run('WA00000000000000000000000B', c.id, 'vk-b', 'pending', T0 - 60000, T0 + 120000);
  order.run('WA00000000000000000000000C', c.id, 'vk-c', 'pending', T0 - 2 * DAY_MS, T0 - 2 * DAY_MS + 180000);
  order.run('WA00000000000000000000000D', a.id, 'vk-d', 'failed', T0 - 3600000, T0 - 3600000 + 180000);
  DB.db.exec(`INSERT INTO admin_users (name, salt, hash, iter, created, changed) VALUES ('owner', 's', 'h', 40000, ${T0 - DAY_MS}, ${T0 - DAY_MS})`);
  DB.db.exec(`INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (${T0 - 1000}, 'owner', 'login', 'owner', '{}', '', 'op-login-1', '')`);
  return DB;
}

test('0008 on a lived database (0001-0007 with data): every row and order kept, the state orphan allowed, the server works on it', async () => {
  clock.set(T0);
  assert.deepEqual(EIGHT, ['0008_orphan_orders.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const DB = lived7(a, b, c);
  const env = { DB, TEST_MODE: 'false' };
  const tables = ['accounts', 'challenges', 'entries', 'ledger', 'ip_days', 'pay_orders', 'withdrawals', 'config', 'restores', 'gifts',
    'admin_users', 'admin_log'];
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  assert.equal(before.pay_orders.length, 4);
  // the old CHECK: an order could not be 'orphan' before 0008
  assert.throws(() => DB.db.exec("UPDATE pay_orders SET state = 'orphan' WHERE oid = 'WA00000000000000000000000D'"), /CHECK/);
  audit(env);

  for (const f of EIGHT) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables.filter((x) => x !== 'pay_orders')) assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), before[t], `${t}: every row kept`);
  // pay_orders is a new table now (new rowids): the same rows, every column
  const byOid = (rows) => [...rows].sort((x, y) => (x.oid < y.oid ? -1 : 1));
  assert.deepEqual(byOid(q(env, 'SELECT * FROM pay_orders')), byOid(before.pay_orders), 'pay_orders: every order kept, every column');
  const idx = q(env, "SELECT name, tbl_name FROM sqlite_master WHERE type = 'index' AND tbl_name = 'pay_orders' AND name NOT LIKE 'sqlite_%' ORDER BY name");
  assert.deepEqual(idx.map((r) => r.name), ['pay_orders_created', 'pay_orders_pid'], 'both indexes again');
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM sqlite_master WHERE name = 'pay_orders_v2'").n, 0, 'no table left behind');
  DB.db.exec("UPDATE pay_orders SET state = 'orphan' WHERE oid = 'WA00000000000000000000000D'");
  DB.db.exec("UPDATE pay_orders SET state = 'failed' WHERE oid = 'WA00000000000000000000000D'");
  assert.throws(() => DB.db.exec("UPDATE pay_orders SET state = 'refunded' WHERE oid = 'WA00000000000000000000000D'"), /CHECK/, 'still no other state');
  assert.throws(() => DB.db.exec("UPDATE pay_orders SET coins = 0 WHERE oid = 'WA00000000000000000000000D'"), /CHECK/, 'coins > 0 kept');
  assert.throws(() => DB.db.exec("INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires) SELECT oid, pid, pack, coins, inr, vkey, url, state, created, expires FROM pay_orders LIMIT 1"), /UNIQUE|PRIMARY/, 'oid the key');
  // the same schema as a database made from nothing
  assert.deepEqual(schema(DB.db), schema(freshUpTo(EIGHT[0]).db));
  audit(env);

  // the server on it (with the later migrations): the orders read as before
  migrateAfter(DB, EIGHT.at(-1));
  const orders = (await get(env, c, '/v1/tx')).body.orders;
  assert.deepEqual(orders.map((o) => [o.oid.slice(-1), o.state]), [['B', 'pending'], ['C', 'expired']]);
  assert.equal((await get(env, a, '/v1/tx')).body.rows.find((r) => r.kind === 'buy').order.state, 'paid');
  audit(env);
});
