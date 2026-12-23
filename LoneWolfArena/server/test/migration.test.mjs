// MIGRATIONS 0006 to 0009 and 0012 on a database that has lived (0001-0005 with data, as the live
// one had; then 0006, 0007 and 0008 with data of their own): every row kept, the new tables and
// columns there, and the server working on it once the later migrations are in too (wa-api of now
// reads accounts.bought_paise, 0009, and the order and withdrawal columns of 0012: the database is
// migrated before wa-api is deployed, README DEPLOY).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, test } from 'node:test';
import { IST_OFFSET, ORDERS_WATCHED_FROM, WITHDRAW_WAIT } from '../src/config.js';
import { DUE_SQL } from '../src/pay.js';
import { CHECK_BOUGHT, D1Shim, FILL_BOUGHT, IP_KEY, MIGRATION_FILES, Player, T0, audit, bought, clock, fakePay, get, give, hello, makeKeys, migrationSql, post, q, q1, sweep } from './helpers.mjs';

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
const TWELVE = MIGRATION_FILES.filter((f) => f >= '0012' && f < '0013');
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
  bought(env, c, 10); // (only coins an account bought can be sent)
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

// What 0009 must count, on top of lived7() with 0008 (from two days ago): an orphan order of a
// deleted account (Rs 50); D bought Rs 20, was restored into E, which bought Rs 5.50 and was restored
// into F, then an order of D was paid (Rs 1: its coins went to the closed D, as the server does); G
// bought Rs 30, was deleted, came back with the same id and bought Rs 2; I bought Rs 7, was restored
// into H, was deleted, came back and bought Rs 3; C bought an old pack (Rs 1); J bought Rs 4, was
// restored into K, K into L, then K (moved, in the middle) was deleted, an order of J was paid (Rs 6)
// and K came back with the same id and bought Rs 8. Every coin with its ledger row, so the audit
// holds.
function lived8(a, b, c) {
  const DB = lived7(a, b, c);
  for (const f of EIGHT) DB.db.exec(migrationSql(f));
  const env = { DB };
  const ids = {
    D: '1d'.repeat(16), E: '1e'.repeat(16), F: '1f'.repeat(16), G: '2a'.repeat(16), H: '3b'.repeat(16), I: '4c'.repeat(16), X: '5d'.repeat(16),
    J: '6e'.repeat(16), K: '7f'.repeat(16), L: '8a'.repeat(16),
  };
  const at = (m) => T0 - 2 * DAY_MS + m * 60000;
  const coinsOf = (id) => q1(env, 'SELECT coins FROM accounts WHERE id = ?', id)?.coins ?? null;
  const acct = (id, m) => q(env, "INSERT INTO accounts (id, pk, name, ver, created, seen, last_ts) VALUES (?, ?, ?, '1.13.0', ?, ?, ?)", id, `pk-${id}`, `P${id.slice(0, 2)}`, at(m), at(m), at(m));
  let orders = 0;
  const paid = (pid, coins, inr, m) => {
    const oid = `WA9${String(++orders).padStart(23, '0')}`;
    const there = coinsOf(pid) !== null;
    q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr)
      VALUES (?, ?, 'p10', ?, ?, 'vk', 'https://tranzupi.com/pay/z', ?, ?, ?, ?, 'UTR9')`, oid, pid, coins, inr, there ? 'paid' : 'orphan', at(m) - 1000, at(m) + 170000, at(m));
    if (there) {
      q(env, 'UPDATE accounts SET coins = coins + ? WHERE id = ?', coins, pid);
      q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, ?, 'buy', ?, ?, ?)", pid, coins, oid, at(m), coinsOf(pid));
    }
  };
  const recover = (old, neu, m) => {
    const moved = coinsOf(old);
    q(env, 'UPDATE accounts SET closed = 1, closed_at = ?, moved_to = ?, rec_hash = NULL, coins = 0 WHERE id = ?', at(m), neu, old);
    q(env, 'UPDATE accounts SET coins = coins + ? WHERE id = ?', moved, neu);
    q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, ?, 'recover_out', ?, ?, 0)", old, -moved, neu, at(m));
    q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal) VALUES (?, ?, 'recover_in', ?, ?, ?)", neu, moved, old, at(m), coinsOf(neu));
  };
  const remove = (id, m) => {
    const left = coinsOf(id);
    q(env, "INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok) VALUES (?, 'owner', 'delete', ?, '{}', 'asked to', ?, '')", at(m), id, `op-delete-${id}`);
    if (left > 0) q(env, "INSERT INTO ledger (pid, d, kind, ref, at, bal, note) VALUES (?, ?, 'writeoff', 'L9', ?, 0, 'asked to')", id, -left, at(m));
    q(env, 'DELETE FROM accounts WHERE id = ?', id);
  };
  acct(ids.X, 0);
  remove(ids.X, 1);
  paid(ids.X, 50, '50.00', 2); // orphan: no account
  acct(ids.D, 10);
  paid(ids.D, 20, '20.00', 11);
  acct(ids.E, 12);
  recover(ids.D, ids.E, 13);
  paid(ids.E, 5, '5.50', 14);
  acct(ids.F, 15);
  recover(ids.E, ids.F, 16);
  paid(ids.D, 1, '1.00', 17);
  acct(ids.G, 20);
  paid(ids.G, 30, '30.00', 21);
  remove(ids.G, 22);
  acct(ids.G, 23);
  paid(ids.G, 2, '2.00', 24);
  acct(ids.H, 30);
  acct(ids.I, 30);
  paid(ids.I, 7, '7.00', 31);
  recover(ids.I, ids.H, 32);
  remove(ids.I, 33);
  acct(ids.I, 34);
  paid(ids.I, 3, '3.00', 35);
  paid(c.id, 10, '1.00', 40);
  acct(ids.J, 50);
  paid(ids.J, 4, '4.00', 51);
  acct(ids.K, 52);
  recover(ids.J, ids.K, 53);
  acct(ids.L, 54);
  recover(ids.K, ids.L, 55);
  remove(ids.K, 56);
  paid(ids.J, 6, '6.00', 57);
  acct(ids.K, 58);
  paid(ids.K, 8, '8.00', 59);
  return { DB, ids };
}

test('0009 on a lived database (0001-0008 with data): every row kept, bought_paise there and filled from the paid orders, the restores and the deletes; the server works on it', async () => {
  clock.set(T0);
  assert.deepEqual(NINE, ['0009_withdraw_bought.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB, ids } = lived8(a, b, c);
  const env = { DB, TEST_MODE: 'false' };
  const tables = ['accounts', 'challenges', 'entries', 'ledger', 'ip_days', 'pay_orders', 'withdrawals', 'config', 'restores', 'gifts', 'admin_users', 'admin_log'];
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM pragma_table_info('accounts') WHERE name = 'bought_paise'").n, 0);
  audit(env);

  for (const f of NINE) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) {
    const now = q(env, `SELECT * FROM ${t} ORDER BY rowid`);
    const want = t === 'accounts' ? now.map(({ bought_paise, ...rest }) => rest) : now;
    assert.deepEqual(want, before[t], `${t}: every row kept`);
  }
  const boughtNow = () => Object.fromEntries(q(env, 'SELECT id, bought_paise FROM accounts ORDER BY id').map((r) => [r.id, r.bought_paise]));
  const bought = boughtNow();
  assert.deepEqual(bought, {
    [a.id]: 1000, // its Rs 10 order (B, restored into it, bought nothing; its failed order is no purchase)
    [b.id]: 0,
    [c.id]: 100, // an old pack: Rs 1 (its pending and expired orders are no purchase)
    [ids.D]: 2100, // Rs 20, and Rs 1 paid after its restore
    [ids.E]: 2650, // D's Rs 21 and its own Rs 5.50
    [ids.F]: 2650, // a restore of a restore
    [ids.G]: 200, // only what it bought since it came back (the Rs 30 before is the deleted account's)
    [ids.H]: 700, // I's Rs 7, from before I was deleted
    [ids.I]: 300, // I came back after its delete: only its own Rs 3
    [ids.J]: 1000, // Rs 4, and Rs 6 paid after its restores
    [ids.K]: 800, // K came back after its delete: only its own Rs 8 (none of J's)
    [ids.L]: 1000, // J's Rs 4 and Rs 6: the delete of K in the middle of the chain does not cut it
  });
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM pay_orders WHERE state = 'orphan' AND pid = ?", ids.X).n, 1, 'the orphan order counts for nobody');
  assert.throws(() => DB.db.exec(`UPDATE accounts SET bought_paise = -1 WHERE id = '${a.id}'`), /CHECK/);
  assert.deepEqual(schema(DB.db), schema(freshUpTo(NINE[0]).db), 'the same schema as a database made from nothing');
  audit(env);

  // tools/fill_bought.sql (run once more after wa-api is deployed) is the migration's fill and works
  // it out again from nothing, as often as it runs
  const statement = (sql) => sql.replace(/^--.*\n/gm, '').trim();
  assert.ok(statement(migrationSql(NINE[0])).endsWith(statement(FILL_BOUGHT)), 'the same statement as the migration');
  q(env, 'UPDATE accounts SET bought_paise = 0');
  DB.db.exec(FILL_BOUGHT);
  assert.deepEqual(boughtNow(), bought);
  DB.db.exec(FILL_BOUGHT);
  assert.deepEqual(boughtNow(), bought, 'again: the same numbers');

  // tools/check_bought.sql (README DEPLOY: the check after the fill) counts the same way and writes
  // nothing: off = 0 now, 1 with one account's column wrong, 0 again after the fill
  const withPart = (sql) => statement(sql).split(/\n(?=UPDATE accounts SET bought_paise|SELECT COUNT\(\*\) AS accounts)/)[0];
  assert.equal(withPart(CHECK_BOUGHT), withPart(FILL_BOUGHT), 'the same count as the fill');
  const n = q1(env, 'SELECT COUNT(*) AS n FROM accounts').n;
  assert.deepEqual(q1(env, CHECK_BOUGHT), { accounts: n, off: 0 });
  assert.deepEqual(boughtNow(), bought, 'the check wrote nothing');
  q(env, 'UPDATE accounts SET bought_paise = 0 WHERE id = ?', ids.L);
  assert.deepEqual(q1(env, CHECK_BOUGHT), { accounts: n, off: 1 }, 'a missed payment shows');
  DB.db.exec(FILL_BOUGHT);
  assert.deepEqual(q1(env, CHECK_BOUGHT), { accounts: n, off: 0 });
  // README DEPLOY sends it with --command=: wrangler would take a value that starts with "--" for
  // an option, and with --remote, --file prints no rows
  const readme = readFileSync(new URL('../README.txt', import.meta.url), 'utf8');
  assert.ok(CHECK_BOUGHT.startsWith('--') && readme.includes('--remote --command="$(cat tools/check_bought.sql)"'));

  // the server on it (with the later migrations, as the deploy applies them first): what the game
  // reads, and the rule
  migrateAfter(DB, NINE[0]);
  const me = await get(env, a, '/v1/me');
  assert.deepEqual([me.status, me.body.bought], [200, 10]);
  assert.equal((await get(env, c, '/v1/me')).body.bought, 1);
  give(env, c, 0, 100);
  const wc = await post(env, c, '/v1/withdraw', { upi: 'charlie@ybl', amount: 100 });
  assert.deepEqual([wc.status, wc.body.err, wc.body.need, wc.body.bought], [402, 'buy', 10, 1], 'Rs 1 is not Rs 10');
  const wa = await post(env, a, '/v1/withdraw', { upi: 'alpha@ybl', amount: 100 });
  assert.deepEqual([wa.status, wa.body.err], [402, 'win'], 'Rs 10 bought: only its 10 WINNING coins are short');
  audit(env);
});

// What 0012 must keep: lived8() with the migrations after 0008 and before 0012 (as the deploy applies
// them): orders in every state (paid, orphan, pending for a minute, pending since two days, failed
// an hour ago), and two more as the wa-api before 0012 makes them (its statement names its columns):
// one unpaid since three days, one made a moment before the deploy; an orphan of a phone that can
// come back; and one TranzUPI said FAILURE for, made before ORDERS_WATCHED_FROM (as an older
// wa-api left it: the owner settles those by hand). 0012 copies pay_orders into a new table (the
// state upi_refunded, D13: SQLite cannot change a CHECK in place) and adds columns to withdrawals.
test('0012 on a lived database: every row kept, the new order columns at their defaults, the old wa-api works on it; the first cron run asks every open order once, never one made before ORDERS_WATCHED_FROM', async () => {
  clock.set(T0);
  assert.deepEqual(TWELVE, ['0012_money_auto.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB } = lived8(a, b, c);
  for (const f of MIGRATION_FILES.filter((x) => x > '0008' && x < '0012')) DB.db.exec(migrationSql(f));
  const env = { DB, TEST_MODE: 'false', TRANZUPI_KEY: 'k-test', IP_KEY };
  const OLD_INSERT = `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
    VALUES (?, ?, 'c10', 10, '1.00', 'vk', 'https://tranzupi.com/pay/w', 'pending', ?, ?)`;
  const [B, C, D, E, F] = ['B', 'C', 'D', 'E', 'F'].map((x) => `WA${'0'.repeat(23)}${x}`); // (B, C, D: lived7's)
  const G = `WA${'0'.repeat(22)}1A`;
  const H = `WA${'0'.repeat(22)}1B`;
  q(env, OLD_INSERT, F, c.id, T0 - 3 * DAY_MS, T0 - 3 * DAY_MS + 180000);
  const early = ORDERS_WATCHED_FROM - 7 * DAY_MS;
  q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
    VALUES (?, ?, 'p10', 10, '10.00', 'vk', 'https://tranzupi.com/pay/w', 'failed', ?, ?)`, H, c.id, early, early + 180000);
  // an orphan of a phone that has no account now (deleted, paid after that), as the wa-api before
  // 0012 left it: the owner may have refunded it by UPI already (his panel had no REFUNDED BY UPI)
  const d = new Player('DELTA');
  q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr)
    VALUES (?, ?, 'p50', 50, '50.00', 'vk', 'https://tranzupi.com/pay/w', 'orphan', ?, ?, ?, 'UTRG')`, G, d.id, T0 - 2 * DAY_MS, T0 - 2 * DAY_MS + 180000, T0 - DAY_MS);
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_cf_%' ORDER BY name").map((r) => r.name);
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  assert.ok(before.pay_orders.length >= 14);
  const orphan = before.pay_orders.find((o) => o.state === 'orphan').oid;
  // the old CHECK: an order could not be 'upi_refunded' before 0012
  assert.throws(() => DB.db.exec(`UPDATE pay_orders SET state = 'upi_refunded' WHERE oid = '${orphan}'`), /CHECK/);
  audit(env);

  for (const f of TWELVE) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  const NEW_COLS = {
    pay_orders: { next_check: 0, misses: 0, failed_at: 0, closed_at: 0, asked_inr: '', asked_coins: 0, orphan_at: 0, refunded_at: 0, refunded_by: '', return_credit: 0 },
    withdrawals: { claimed_at: 0, claimed_by: '', req_op: '', auto_return: 0, bounced_at: 0, bounced_by: '' },
  };
  for (const t of tables) {
    const now = q(env, `SELECT * FROM ${t} ORDER BY rowid`);
    const cols = NEW_COLS[t];
    if (!cols) {
      assert.deepEqual(now, before[t], `${t}: every row kept`);
      continue;
    }
    assert.deepEqual(now.map((o) => Object.fromEntries(Object.keys(cols).map((k) => [k, o[k]]))), now.map(() => cols), `${t}: the new columns at their defaults`);
    assert.deepEqual(now.map((o) => Object.fromEntries(Object.entries(o).filter(([k]) => !(k in cols)))), before[t], `${t}: every row kept, every column`);
  }
  assert.ok(before.withdrawals.some((w) => w.state === 'requested'), 'a request waiting through the migration');
  assert.throws(() => DB.db.exec(`UPDATE pay_orders SET misses = -1 WHERE oid = '${F}'`), /CHECK/);
  assert.throws(() => DB.db.exec(`UPDATE pay_orders SET asked_coins = -1 WHERE oid = '${F}'`), /CHECK/);
  // the new table: the state upi_refunded allowed, no other new word; the old checks kept; its three
  // indexes; nothing left behind
  DB.db.exec('SAVEPOINT s');
  DB.db.exec(`UPDATE pay_orders SET state = 'upi_refunded', refunded_at = ${T0}, refunded_by = 'owner' WHERE oid = '${orphan}'`);
  DB.db.exec('ROLLBACK TO s');
  DB.db.exec('RELEASE s');
  assert.throws(() => DB.db.exec(`UPDATE pay_orders SET state = 'refunded' WHERE oid = '${orphan}'`), /CHECK/, 'still no other state');
  assert.throws(() => DB.db.exec(`UPDATE pay_orders SET coins = 0 WHERE oid = '${orphan}'`), /CHECK/, 'coins > 0 kept');
  assert.throws(() => DB.db.exec(`INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
    SELECT oid, pid, pack, coins, inr, vkey, url, state, created, expires FROM pay_orders LIMIT 1`), /UNIQUE|PRIMARY/, 'oid the key');
  const idx = q(env, "SELECT name FROM sqlite_master WHERE type = 'index' AND tbl_name = 'pay_orders' AND name NOT LIKE 'sqlite_%' ORDER BY name");
  assert.deepEqual(idx.map((r) => r.name), ['pay_orders_created', 'pay_orders_due', 'pay_orders_pid'], 'its indexes again, and the new one');
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM sqlite_master WHERE name LIKE 'pay_orders_v%'").n, 0, 'no table left behind');
  assert.deepEqual(schema(DB.db), schema(freshUpTo(TWELVE[0]).db), 'the same schema as a database made from nothing');
  // the cron's question reads the new index
  const plan = DB.db.prepare(`EXPLAIN QUERY PLAN ${DUE_SQL}`).all(T0, 5, ORDERS_WATCHED_FROM).map((r) => r.detail).join(' | ');
  assert.match(plan, /USING INDEX pay_orders_due/, plan);
  // the wa-api before 0012 (deployed after the migration) makes an order as it always did: due at once
  q(env, OLD_INSERT, E, a.id, T0 - 30000, T0 + 150000);
  assert.deepEqual(q1(env, 'SELECT next_check, closed_at FROM pay_orders WHERE oid = ?', E), { next_check: 0, closed_at: 0 });
  audit(env);

  // the new wa-api's first cron run: every order open before it is due, the oldest first. TranzUPI
  // says C (two days old, the webhook lost, never asked again by the old cron) was paid, D (failed an
  // hour ago) failed, the others are not paid yet; it would say H (made before ORDERS_WATCHED_FROM,
  // the oldest of all) was paid too, but nothing asks it: the owner settles H by hand.
  const gw = fakePay();
  try {
    gw.status[C] = 'SUCCESS';
    gw.amounts[C] = '1.00';
    gw.status[D] = 'FAILURE';
    gw.status[H] = 'SUCCESS';
    gw.amounts[H] = '10.00';
    const asked = [];
    const real = globalThis.fetch;
    globalThis.fetch = (url, init) => {
      asked.push(new URLSearchParams(String(init.body)).get('order_id'));
      return real(url, init);
    };
    await sweep(env);
    globalThis.fetch = real;
    assert.deepEqual(asked, [F, C, D, B, E], 'each open order once, the oldest first; never H');
    assert.ok(!gw.asked.includes(H), 'nothing asked TranzUPI about H');
    const row = (oid) => q1(env, 'SELECT state, next_check, closed_at FROM pay_orders WHERE oid = ?', oid);
    assert.deepEqual(row(F), { state: 'pending', next_check: 0, closed_at: T0 }, 'three days old, not paid: its last check is past, so this answered check closes it');
    assert.deepEqual(row(C), { state: 'paid', next_check: 0, closed_at: 0 }, 'paid: credited now');
    assert.deepEqual(row(D), { state: 'failed', next_check: T0 + 5 * 3600000, closed_at: 0 }, 'failed before 0012: watched from its creation (6 hours)');
    assert.deepEqual(row(B), { state: 'pending', next_check: T0 + 120000, closed_at: 0 }, 'its check of 3 minutes');
    assert.deepEqual(row(E), { state: 'pending', next_check: T0 + 30000, closed_at: 0 }, 'its check of 1 minute');
    assert.deepEqual(row(H), { state: 'failed', next_check: 0, closed_at: 0 }, 'made before ORDERS_WATCHED_FROM: as it was, for the owner');
    assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' AND ref = ?", C), [{ pid: c.id, d: 10 }]);
    assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy' AND ref = ?", H), []);
    const orders = (await get(env, c, '/v1/tx')).body.orders;
    const told = Object.fromEntries(orders.map((o) => [o.oid, [o.state, o.reason]]));
    assert.deepEqual([told[C], told[F], told[B], told[H]], [
      ['paid', 'Payment received: 10 coins added.'],
      ['expired', 'No payment came for this QR.'],
      ['pending', 'Waiting for your payment.'],
      ['failed', 'Payment failed. If money left your bank, your bank returns it.'],
    ]);
    assert.equal(gw.asked.filter((x) => x === H).length, 0, 'reading it asked nothing either');
    audit(env);

    // the request that waited through the migration (made three days ago): made before the automatic
    // return, it waits for the owner's answer as it did (the owner may be paying it with today's
    // panel, which has no CLAIM): no until, no CANCEL, never returned by the cron, even once the
    // Worker variable WITHDRAW_AUTO_RETURN is on
    const W1 = 'WD0000000000000001';
    const line = async () => (await get(env, a, '/v1/tx')).body.rows.find((r) => r.ref === W1 && r.kind === 'withdraw').withdrawal;
    const made = before.withdrawals.find((w) => w.wid === W1).created;
    const waiting = { upi: 'alpha@ybl', state: 'requested', until: 0, cancel: false, note: 'Waiting to be paid.' };
    assert.deepEqual(await line(), waiting);
    env.WITHDRAW_AUTO_RETURN = 'true';
    const winBefore = q1(env, 'SELECT win_coins FROM accounts WHERE id = ?', a.id).win_coins;
    clock.set(made + WITHDRAW_WAIT + 5 * 60000);
    await sweep(env);
    assert.deepEqual(q1(env, 'SELECT state, by, auto_return FROM withdrawals WHERE wid = ?', W1), { state: 'requested', by: '', auto_return: 0 });
    const cx = await post(env, a, '/v1/withdraw/cancel', { wid: W1 });
    assert.deepEqual([cx.status, cx.body.err, cx.body.until], [409, 'claimed', 0]);
    assert.equal(q1(env, 'SELECT win_coins FROM accounts WHERE id = ?', a.id).win_coins, winBefore);
    assert.deepEqual(await line(), waiting);
    audit(env);

    // the orphan from before 0012 (return_credit 0): when its phone makes the account again, it is
    // not credited, even with the Worker variable CREDIT_ON_RETURN on (MONEY_AUTO D13): it stays for
    // the owner, and the phone reads it as failed (a word every game takes as final)
    env.CREDIT_ON_RETURN = 'true';
    const orphanG = q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', G);
    const back = await hello(env, d);
    assert.deepEqual([back.status, back.body.fresh, back.body.bought], [200, true, 0], JSON.stringify(back.body));
    assert.deepEqual(q1(env, 'SELECT * FROM pay_orders WHERE oid = ?', G), orphanG, 'still an orphan, untouched');
    assert.deepEqual(q(env, "SELECT * FROM ledger WHERE kind = 'buy' AND ref = ?", G), []);
    const g = (await get(env, d, `/v1/buy/${G}`)).body;
    assert.deepEqual([g.state, g.reason, g.bought], ['failed', 'Paid after this account was deleted, so no coins were added. Wolf Arena sends the money back to the UPI account that paid.', 0]);
    audit(env);
  } finally {
    gw.restore();
  }
});

// GIFT RULES (0015): a new column (accounts.gift_block, the gift switches), a new table
// (gift_backs) and three indexes, on lived8() with every migration before it, as the deploy applies
// them. Every row is kept (each account's gift_block 0), the old gift reads as before.
const GIFT_RULES = MIGRATION_FILES.filter((f) => f >= '0015' && f < '0016');

test('gift rules: old rows get gift_block 0; 4 is refused; gift_backs refuses amount 0; the three indexes exist; gifts rows untouched', async () => {
  clock.set(T0);
  assert.deepEqual(GIFT_RULES, ['0015_gift_rules.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB } = lived8(a, b, c);
  for (const f of MIGRATION_FILES.filter((x) => x > '0008' && x < GIFT_RULES[0])) DB.db.exec(migrationSql(f));
  const env = { DB, TEST_MODE: 'false', IP_KEY };
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_cf_%' ORDER BY name").map((r) => r.name);
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  const objects = (db) => db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  const objectsBefore = objects(DB.db);
  assert.deepEqual(before.gifts.map((g) => [g.pid, g.rid, g.amount]), [[c.id, a.id, 5]], 'a gift from before');
  audit(env);

  for (const f of GIFT_RULES) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) {
    const want = t === 'accounts' ? before[t].map((r) => ({ ...r, gift_block: 0 })) : before[t];
    assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), want, `${t}: every row kept`);
  }
  // the switches: 0 to 3, nothing else
  for (const v of [1, 2, 3, 0]) DB.db.exec(`UPDATE accounts SET gift_block = ${v} WHERE id = '${a.id}'`);
  for (const v of [4, -1]) assert.throws(() => DB.db.exec(`UPDATE accounts SET gift_block = ${v} WHERE id = '${a.id}'`), /CHECK/, String(v));
  // gift_backs: empty; never an amount of 0 (a negative one, a later correction, goes in)
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM gift_backs').n, 0);
  const back = DB.db.prepare('INSERT INTO gift_backs (pid, op, rid, amount, gat, at, log) VALUES (?, ?, ?, ?, ?, ?, ?)');
  const g = before.gifts[0];
  assert.throws(() => back.run(g.pid, g.op, g.rid, 0, g.at, T0, 1), /CHECK/);
  DB.db.exec('SAVEPOINT s');
  back.run(g.pid, g.op, g.rid, 5, g.at, T0, 1);
  back.run(g.pid, g.op, g.rid, -5, g.at, T0, 2);
  DB.db.exec('ROLLBACK TO s');
  DB.db.exec('RELEASE s');
  // every object from before as it was, but the accounts table (its new column); the new ones
  const objectsAfter = objects(DB.db);
  for (const o of objectsBefore.filter((x) => x.name !== 'accounts')) assert.deepEqual(objectsAfter.find((x) => x.name === o.name), o, o.name);
  assert.match(objectsAfter.find((x) => x.name === 'accounts').sql, /gift_block INTEGER NOT NULL DEFAULT 0 CHECK \(gift_block IN \(0, 1, 2, 3\)\)/);
  assert.deepEqual(
    objectsAfter.filter((o) => !objectsBefore.some((x) => x.name === o.name)).map((o) => [o.type, o.name]),
    [['table', 'gift_backs'], ['index', 'gift_backs_gift'], ['index', 'gifts_at'], ['index', 'gifts_rid']],
  );
  const plan = (sql, ...a) => DB.db.prepare(`EXPLAIN QUERY PLAN ${sql}`).all(...a).map((r) => r.detail).join(' | ');
  assert.match(plan('SELECT * FROM gifts WHERE rid = ? AND at >= ? ORDER BY at DESC', a.id, 0), /USING INDEX gifts_rid/);
  assert.match(plan('SELECT * FROM gifts WHERE at >= ? AND at < ? ORDER BY at DESC', 0, T0), /USING INDEX gifts_at/);
  assert.match(plan('SELECT SUM(amount) FROM gift_backs WHERE pid = ? AND op = ?', g.pid, g.op), /USING INDEX gift_backs_gift/);
  assert.deepEqual(schema(DB.db), schema(freshUpTo(GIFT_RULES[0]).db), 'the same schema as a database made from nothing');
  audit(env);

  // the server on it: the old gift is in the sender's history as before
  const tx = (await get(env, c, '/v1/tx')).body.rows;
  assert.deepEqual(tx.filter((r) => r.kind === 'gift').map((r) => [r.d, r.reason]), [[-5, 'Gift to ALPHA']]);
  audit(env);
});

// SETTLED WITH ADD (0017): one new column, pay_orders.settled (0 or 1, default 0), on lived8() with
// every migration before it, as the deploy applies them. Every row is kept (each order settled 0),
// nothing else changes, and the schema is the one a database made from nothing has.
const SETTLED = MIGRATION_FILES.filter((f) => f >= '0017' && f < '0018');

test('settled orders (0017): every old order gets settled 0; only 0 and 1 are taken; nothing else changes', () => {
  clock.set(T0);
  assert.deepEqual(SETTLED, ['0017_order_settled.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB } = lived8(a, b, c);
  for (const f of MIGRATION_FILES.filter((x) => x > '0008' && x < SETTLED[0])) DB.db.exec(migrationSql(f));
  const env = { DB, TEST_MODE: 'false', IP_KEY };
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_cf_%' ORDER BY name").map((r) => r.name);
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  const objects = (db) => db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  const objectsBefore = objects(DB.db);
  assert.ok(before.pay_orders.length > 0, 'orders from before');

  for (const f of SETTLED) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) {
    const want = t === 'pay_orders' ? before[t].map((r) => ({ ...r, settled: 0 })) : before[t];
    assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), want, `${t}: every row kept`);
  }
  const oid = before.pay_orders[0].oid;
  DB.db.exec('SAVEPOINT s');
  DB.db.prepare('UPDATE pay_orders SET settled = 1 WHERE oid = ?').run(oid);
  DB.db.exec('ROLLBACK TO s');
  DB.db.exec('RELEASE s');
  for (const v of [2, -1]) assert.throws(() => DB.db.prepare('UPDATE pay_orders SET settled = ? WHERE oid = ?').run(v, oid), /CHECK/, String(v));
  const objectsAfter = objects(DB.db);
  for (const o of objectsBefore.filter((x) => x.name !== 'pay_orders')) assert.deepEqual(objectsAfter.find((x) => x.name === o.name), o, o.name);
  assert.match(objectsAfter.find((x) => x.name === 'pay_orders').sql, /settled INTEGER NOT NULL DEFAULT 0 CHECK \(settled IN \(0, 1\)\)/);
  assert.deepEqual(objectsAfter.filter((o) => !objectsBefore.some((x) => x.name === o.name)), [], 'no new table or index');
  assert.deepEqual(schema(DB.db), schema(freshUpTo(SETTLED[0]).db), 'the same schema as a database made from nothing');
  audit(env);
});

// THE INBOX (0018): five new tables (notes, push_devices, note_prefs, note_casts, push_runs with its
// one row), on lived8() with every migration before it, as the deploy applies them. Every row is
// kept, no old table or index changes, the schema is the one a database made from nothing has, and
// the server works on it with the runtime setting `notes` off (its default).
const INBOX = MIGRATION_FILES.filter((f) => f >= '0018' && f < '0019');

test('the INBOX (0018): five new tables, push_runs with one row; every old row and object kept; the server works with notes off', async () => {
  clock.set(T0);
  assert.deepEqual(INBOX, ['0018_notify.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB } = lived8(a, b, c);
  for (const f of MIGRATION_FILES.filter((x) => x > '0008' && x < INBOX[0])) DB.db.exec(migrationSql(f));
  const env = { DB, TEST_MODE: 'false', IP_KEY };
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_cf_%' ORDER BY name").map((r) => r.name);
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  const objects = (db) => db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  const objectsBefore = objects(DB.db);

  for (const f of INBOX) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), before[t], `${t}: every row kept`);
  const objectsAfter = objects(DB.db);
  for (const o of objectsBefore) assert.deepEqual(objectsAfter.find((x) => x.name === o.name), o, o.name);
  assert.deepEqual(
    objectsAfter.filter((o) => !objectsBefore.some((x) => x.name === o.name)).map((o) => `${o.type} ${o.name}`).sort(),
    ['index note_casts_live', 'index notes_due', 'index notes_pid', 'index push_devices_pid', 'index push_devices_seen', 'table note_casts', 'table note_prefs', 'table notes', 'table push_devices', 'table push_runs'],
  );
  assert.deepEqual(q(env, 'SELECT k, state, cleaned_day FROM push_runs'), [{ k: 1, state: 'never', cleaned_day: '' }]);
  for (const t of ['notes', 'push_devices', 'note_prefs', 'note_casts']) assert.equal(q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n, 0, t);
  assert.throws(() => DB.db.prepare("INSERT INTO notes (pid, kind, title, body, at, push) VALUES ('x', 'paid', 't', 'b', 1, 5)").run(), /CHECK/);
  assert.throws(() => DB.db.prepare("INSERT INTO push_devices (fid, pid, app, ver, created, seen) VALUES ('f', 'x', 'z', 1, 1, 1)").run(), /CHECK/);
  assert.deepEqual(schema(DB.db), schema(freshUpTo(INBOX[0]).db), 'the same schema as a database made from nothing');
  // the server on it, `notes` off, after the migrations that follow (the deploy applies every one
  // before the Worker goes out): a hello and a lobby poll answer as before, no INBOX row written
  for (const f of MIGRATION_FILES.filter((x) => x > INBOX[0])) DB.db.exec(migrationSql(f));
  const d = new Player('DELTA');
  assert.equal((await hello(env, d)).status, 200);
  const l = await get(env, d, '/v1/lobby');
  assert.equal(l.status, 200);
  assert.ok(!('inbox' in l.body), 'no inbox while notes is off');
  for (const t of ['notes', 'note_prefs']) assert.equal(q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n, 0, t);
  audit(env);
});

// PAID ROOMS ACROSS APPS (0019): a new column (challenges.app), on lived8() with every migration
// before it, as the deploy applies them. Every row is kept, each challenge made before it reads as
// the Godot game's ('godot': every create before it came from a Godot version), the column takes
// 'godot' and 'unity' only, and the server reads the old rooms with it.
const CHALLENGE_APP = MIGRATION_FILES.filter((f) => f >= '0019' && f < '0020');

test('challenge app: old challenges get app godot; other values are refused; every other row and object as it was; the server reads the old rooms', async () => {
  clock.set(T0);
  assert.deepEqual(CHALLENGE_APP, ['0019_challenge_app.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB } = lived8(a, b, c);
  for (const f of MIGRATION_FILES.filter((x) => x > '0008' && x < CHALLENGE_APP[0])) DB.db.exec(migrationSql(f));
  const env = { DB, TEST_MODE: 'false', IP_KEY };
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_cf_%' ORDER BY name").map((r) => r.name);
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  const objects = (db) => db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  const objectsBefore = objects(DB.db);
  assert.ok(before.challenges.length >= 2, 'challenges from before');
  audit(env);

  for (const f of CHALLENGE_APP) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) {
    const want = t === 'challenges' ? before[t].map((r) => ({ ...r, app: 'godot' })) : before[t];
    assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), want, `${t}: every row kept`);
  }
  const tid = before.challenges[0].tid;
  DB.db.exec('SAVEPOINT s');
  for (const v of ['unity', 'godot']) DB.db.exec(`UPDATE challenges SET app = '${v}' WHERE tid = '${tid}'`);
  for (const v of ["'web'", "'Unity'", "''", 'NULL', '1']) {
    assert.throws(() => DB.db.exec(`UPDATE challenges SET app = ${v} WHERE tid = '${tid}'`), /CHECK|NOT NULL/, v);
  }
  DB.db.exec('ROLLBACK TO s');
  DB.db.exec('RELEASE s');
  const objectsAfter = objects(DB.db);
  for (const o of objectsBefore.filter((x) => x.name !== 'challenges')) assert.deepEqual(objectsAfter.find((x) => x.name === o.name), o, o.name);
  assert.match(objectsAfter.find((x) => x.name === 'challenges').sql, /app TEXT NOT NULL DEFAULT 'godot' CHECK \(app IN \('godot', 'unity'\)\)/);
  assert.deepEqual(objectsAfter.map((o) => o.name), objectsBefore.map((o) => o.name), 'no new table or index');
  assert.deepEqual(schema(DB.db), schema(freshUpTo(CHALLENGE_APP[0]).db), 'the same schema as a database made from nothing');
  audit(env);

  // the server on it: an old room's page says app godot
  for (const t of before.challenges) {
    const page = await get(env, c, `/v1/t/${t.tid}`);
    assert.equal(page.status, 200, JSON.stringify(page.body));
    assert.equal(page.body.t.app, 'godot', t.tid);
  }
  audit(env);
});

// A NEW RECOVERY CODE, AND ROOMS A DAY (0021): two columns of accounts (rec_old, rec_old_until) and two
// indexes, on lived8() with every migration before it, as the deploy applies them. Every row is kept, no
// account has an old code yet, nothing else changes, and the server works on it: an account from before
// gets a new code, and the one it had still restores it for a day.
const RECOVERY = MIGRATION_FILES.filter((f) => f >= '0021' && f < '0022');

test('recovery codes and rooms a day (0021): two new columns and two indexes only; every row as it was; a code from before the change restores beside the new one', async () => {
  clock.set(T0);
  assert.deepEqual(RECOVERY, ['0021_recovery_rooms.sql'], 'the migration this test is about');
  const [a, b, c] = [new Player('ALPHA'), new Player('BRAVO'), new Player('CHARLIE')];
  const { DB } = lived8(a, b, c);
  for (const f of MIGRATION_FILES.filter((x) => x > '0008' && x < RECOVERY[0])) DB.db.exec(migrationSql(f));
  const env = { DB, TEST_MODE: 'false', IP_KEY };
  // an account of the time before, with the code its hello gave, and a room it made
  const old = new Player('DELTA');
  const code = (await hello(env, old)).body.recovery;
  give(env, old, 40);
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '_cf_%' ORDER BY name").map((r) => r.name);
  const before = Object.fromEntries(tables.map((t) => [t, q(env, `SELECT * FROM ${t} ORDER BY rowid`)]));
  const objects = (db) => db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  const objectsBefore = objects(DB.db);

  for (const f of RECOVERY) DB.db.exec(migrationSql(f));

  assert.equal(q1(env, 'PRAGMA integrity_check').integrity_check, 'ok');
  for (const t of tables) {
    const want = t === 'accounts' ? before[t].map((r) => ({ ...r, rec_old: null, rec_old_until: 0 })) : before[t];
    assert.deepEqual(q(env, `SELECT * FROM ${t} ORDER BY rowid`), want, `${t}: every row kept`);
  }
  const objectsAfter = objects(DB.db);
  for (const o of objectsBefore.filter((x) => x.name !== 'accounts')) assert.deepEqual(objectsAfter.find((x) => x.name === o.name), o, o.name);
  assert.deepEqual(
    objectsAfter.filter((o) => !objectsBefore.some((x) => x.name === o.name)).map((o) => `${o.type} ${o.name}`).sort(),
    ['index accounts_rec_old', 'index challenges_host_day'],
  );
  assert.deepEqual(schema(DB.db), schema(freshUpTo(RECOVERY[0]).db), 'the same schema as a database made from nothing');
  audit(env);

  // the server on it, with whatever comes later
  migrateAfter(DB, RECOVERY[0]);
  const next = new Player('ECHO');
  await hello(env, next);
  const had = q1(env, 'SELECT coins FROM accounts WHERE id = ?', old.id).coins;
  assert.equal((await post(env, old, '/v1/recovery/new', {})).status, 200);
  const r = await post(env, next, '/v1/recover', { code });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal(q1(env, "SELECT d FROM ledger WHERE pid = ? AND kind = 'recover_in'", next.id).d, had);
  audit(env);
});
