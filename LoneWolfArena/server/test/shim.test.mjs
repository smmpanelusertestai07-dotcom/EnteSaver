// The D1 stand-in behaves like D1 where the money code relies on it (a batch is one transaction,
// changes are counted, bindings are checked), and the schema's own nets hold.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { makeEnv, q, q1 } from './helpers.mjs';

const acct = (env, id, coins) =>
  env.DB.db
    .prepare("INSERT INTO accounts (id, pk, name, coins, created) VALUES (?, 'pk', 'N', ?, 1)")
    .run(id, coins);

describe('D1 stand-in', () => {
  test('a batch is one transaction: any failing statement undoes the whole batch', async () => {
    const env = makeEnv();
    acct(env, 'a', 10);
    const db = env.DB;
    await assert.rejects(
      db.batch([
        db.prepare('UPDATE accounts SET coins = coins + 5 WHERE id = ?1').bind('a'),
        db.prepare("INSERT INTO ledger (pid, d, kind, at, bal) VALUES (?1, 5, 'admin', 1, 15)").bind('a'),
        db.prepare('UPDATE accounts SET coins = coins - 100 WHERE id = ?1').bind('a'), // CHECK (coins >= 0)
      ]),
      /CHECK constraint failed/,
    );
    assert.equal(q1(env, "SELECT coins FROM accounts WHERE id = 'a'").coins, 10);
    assert.equal(q(env, 'SELECT * FROM ledger').length, 0);
  });

  test('meta.changes counts the rows a statement changed (0 when its condition fails)', async () => {
    const env = makeEnv();
    acct(env, 'a', 10);
    const db = env.DB;
    const r = await db.batch([
      db.prepare('UPDATE accounts SET coins = coins - ?2 WHERE id = ?1 AND coins >= ?2').bind('a', 20),
      db.prepare('UPDATE accounts SET coins = coins - ?2 WHERE id = ?1 AND coins >= ?2').bind('a', 4),
      db.prepare("INSERT INTO ledger (pid, d, kind, at, bal) SELECT id, -4, 'admin', 1, coins FROM accounts WHERE id = ?1 AND 0").bind('a'),
      db.prepare('UPDATE accounts SET seen = 5 WHERE id = ?1 RETURNING coins').bind('a'),
      db.prepare('SELECT coins FROM accounts WHERE id = ?1').bind('a'),
    ]);
    assert.deepEqual(
      r.map((x) => x.meta.changes),
      [0, 1, 0, 1, 0],
    );
    assert.deepEqual(r[3].results, [{ coins: 6 }]);
    assert.deepEqual(r[4].results, [{ coins: 6 }]);
  });

  test('an upsert whose DO UPDATE condition fails changes nothing', async () => {
    const env = makeEnv();
    const db = env.DB;
    const up = (op) =>
      db
        .prepare(`INSERT INTO ip_days (h, day, n, op) VALUES (?1, 1, 1, ?2)
          ON CONFLICT (h) DO UPDATE SET n = n + 1, op = excluded.op WHERE ip_days.n < 2`)
        .bind('h', op)
        .run();
    assert.equal((await up('x')).meta.changes, 1);
    assert.equal((await up('y')).meta.changes, 1);
    assert.equal((await up('z')).meta.changes, 0);
    assert.deepEqual(q1(env, 'SELECT n, op FROM ip_days'), { n: 2, op: 'y' });
  });

  test('bindings are checked like D1 (count and types)', async () => {
    const env = makeEnv();
    const db = env.DB;
    await assert.rejects(db.prepare('SELECT ?1, ?2').bind(1).first(), /Wrong number of parameter bindings/);
    assert.throws(() => db.prepare('SELECT ?1').bind(undefined), /D1_TYPE_ERROR/);
    assert.throws(() => db.prepare('SELECT ?1').bind(true), /D1_TYPE_ERROR/);
    assert.deepEqual(await db.prepare('SELECT ?1 AS a, ?2 AS b').bind(7, 'x').first(), { a: 7, b: 'x' });
    assert.equal(await db.prepare('SELECT ?1 AS a').bind(7).first('a'), 7);
    assert.equal(await db.prepare('SELECT 1 AS a WHERE 0').first(), null);
  });
});

describe('schema nets', () => {
  test('no negative coins, paid_coins, bal or prize', () => {
    const env = makeEnv();
    acct(env, 'a', 0);
    assert.throws(() => env.DB.db.prepare("UPDATE accounts SET coins = -1 WHERE id = 'a'").run(), /CHECK/);
    assert.throws(() => env.DB.db.prepare("UPDATE accounts SET paid_coins = -1 WHERE id = 'a'").run(), /CHECK/);
    assert.throws(() => env.DB.db.prepare("INSERT INTO ledger (pid, d, kind, at, bal) VALUES ('a', -1, 'admin', 1, -1)").run(), /CHECK/);
  });

  test('one entry per (challenge, player) and one live entry per player', () => {
    const env = makeEnv();
    const ins = (tid, pid, st) =>
      env.DB.db.prepare("INSERT INTO entries (tid, pid, name, amt, st, joined) VALUES (?, ?, 'N', 5, ?, 1)").run(tid, pid, st);
    ins('t1', 'a', 'paid');
    assert.throws(() => ins('t1', 'a', 'left'), /UNIQUE/);
    assert.throws(() => ins('t2', 'a', 'paid'), /UNIQUE/);
    assert.throws(() => ins('t2', 'a', 'in'), /UNIQUE/);
    ins('t3', 'a', 'refunded'); // a finished entry is no obstacle
    env.DB.db.prepare("UPDATE entries SET st = 'left' WHERE tid = 't1'").run();
    ins('t4', 'a', 'paid');
  });

  test('ledger kinds and challenge states are closed lists', () => {
    const env = makeEnv();
    for (const kind of ['magic', 'GIFT', 'support', '']) {
      assert.throws(() => env.DB.db.prepare("INSERT INTO ledger (pid, d, kind, at, bal) VALUES ('a', 1, ?, 1, 1)").run(kind), /CHECK/, kind);
    }
    for (const kind of ['bonus', 'gift', 'admin_bonus', 'withdraw_back', 'writeoff']) {
      env.DB.db.prepare("INSERT INTO ledger (pid, d, kind, at, bal) VALUES ('a', 1, ?, 1, 1)").run(kind);
    }
    assert.throws(
      () =>
        env.DB.db
          .prepare(`INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, deadline, state)
            VALUES ('t', 'h', 'H', 'N', '123456', 5, 1, 2, 1, 2, 'paid')`)
          .run(),
      /CHECK/,
    );
  });
});
