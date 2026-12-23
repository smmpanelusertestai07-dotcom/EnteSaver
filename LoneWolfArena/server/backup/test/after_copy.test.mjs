// WHAT HAPPENED AFTER THE COPY (README.txt RESTORE DRILL, steps 6 and 7), with the game's own code:
// wa-backup's copy, then two payouts and two coin orders after it, then the copy in a new database.
// Entered by hand in the panel before wa-api uses the new database, everybody has what he had; the
// other way round wa-api's cron gives the DIAMONDS of a payout that was sent back to the player. And
// the paid rooms that were under way at the copy's time: every fee goes back.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { D1Shim, MIN, SEC, T0, audit, buyCoins, challenge, clock, fakePay, get, give, hello, makeKeys, players, post, q, q1, startWith, sweep, wallet } from '../../test/helpers.mjs';
import { DAY } from '../../src/config.js';
import { adminEnv, loggedIn, newOp } from '../../admin/test/helpers.mjs';
import { restoreSql } from '../src/restore.js';
import { backup } from '../src/snapshot.js';
import { MONEY_MIGRATIONS, PAY_MIGRATIONS, backupDb, rowsOf } from './helpers.mjs';

const SERVER = new URL('../../', import.meta.url);
const README = readFileSync(new URL('backup/README.txt', SERVER), 'utf8');
const DRILL = README.slice(README.indexOf('RESTORE DRILL ('), README.indexOf('DEPLOY ('));

let gw;
before(async () => {
  clock.set(T0);
  await makeKeys(4);
  gw = fakePay();
});
after(() => {
  gw.restore();
  clock.restore();
});

// The money database as `wrangler d1 migrations apply` leaves it: with its two lists of migrations.
function withMigrations(db) {
  for (const [t, files] of [['d1_migrations', MONEY_MIGRATIONS], ['d1_migrations_pay', PAY_MIGRATIONS]]) {
    db.exec(`CREATE TABLE IF NOT EXISTS ${t} (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE, applied_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP NOT NULL)`);
    for (const f of files) db.prepare(`INSERT OR IGNORE INTO ${t} (name) VALUES (?)`).run(f);
  }
}

// The newest copy in a new database (steps 1 to 4).
function restored(copies) {
  const runs = rowsOf(copies, "SELECT run, started, state, manifest FROM backup_runs WHERE state IN ('ok', 'partial') ORDER BY run");
  const parts = rowsOf(copies, 'SELECT run, part, tbl, kind, lo, rows, data FROM backup_parts ORDER BY run, part');
  const db = new D1Shim();
  for (const f of MONEY_MIGRATIONS) db.db.exec(readFileSync(new URL(`migrations/${f}`, SERVER), 'utf8'));
  for (const f of PAY_MIGRATIONS) db.db.exec(readFileSync(new URL(`pay/migrations/${f}`, SERVER), 'utf8'));
  for (const s of restoreSql(runs, parts, runs.at(-1).run).statements) db.db.exec(s);
  return db;
}

describe('a copy that is some days old', () => {
  test('the payouts and payments after it, entered in the panel before wa-api uses it: nobody is paid twice, no payment is lost', async () => {
    const env = adminEnv({ TEST_MODE: 'false', TRANZUPI_KEY: 'k-test', WITHDRAW_AUTO_RETURN: 'true' }, { withdraw_min_bought: 0, withdraw_amounts: [100] });
    withMigrations(env.DB.db);
    const [winner, buyer] = await players(env, 2);
    give(env, winner, 0, 300);
    const ask = async () => {
      const r = await post(env, winner, '/v1/withdraw', { amount: 100, upi: 'winner@testbank' });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      return r.body.wid;
    };
    const first = await ask();
    const early = (await buyCoins(env, buyer, 'p10', gw)).oid; // (made before the copy, paid after it)
    const copies = backupDb();
    assert.equal((await backup({ DB: env.DB, BACKUP: copies }, clock.t)).state, 'ok');

    // two days later: both payouts are sent and marked, both payments arrive
    clock.add(2 * DAY);
    const owner = await loggedIn(env, 'owner');
    const pay = async (b, wid, utr) => {
      assert.equal((await b.post('withdrawals/claim', { wid, op: newOp() })).status, 200);
      const r = await b.post('withdrawals/answer', { wid, action: 'paid', note: utr, op: newOp() });
      assert.equal(r.status, 200, JSON.stringify(r.body));
    };
    await pay(owner, first, 'UTR 1');
    const second = await ask();
    await pay(owner, second, 'UTR 2');
    const late = (await buyCoins(env, buyer, 'p10', gw)).oid;
    for (const oid of [early, late]) {
      gw.status[oid] = 'SUCCESS';
      assert.equal((await get(env, buyer, `/v1/buy/${oid}`)).body.state, 'paid');
    }
    const truth = { winner: wallet(env, winner), buyer: wallet(env, buyer) };
    const bought = q1(env, 'SELECT coins FROM pay_orders WHERE oid = ?', late).coins;
    clock.add(2 * DAY);

    // wa-api first: its cron finds a request of four days that nobody answered
    const wrong = { ...env, DB: restored(copies) };
    await sweep(wrong);
    assert.equal(q1(wrong, 'SELECT state FROM withdrawals WHERE wid = ?', first).state, 'rejected', 'the money was sent, and the DIAMONDS are back too');
    assert.equal(wallet(wrong, winner).win_coins, 300);

    // step 6: only wa-admin has the new database
    const next = { ...env, DB: restored(copies) };
    const b = await loggedIn(next, 'owner');
    const waiting = (await b.get('withdrawals', { state: 'requested' })).body.list.map((x) => x.wid);
    assert.deepEqual(waiting, [first], 'the first payout waits again, the second one is not there');
    await pay(b, first, 'UTR 1');
    let r = await b.post('user/coins', { id: winner.id, action: 'minus', wallet: 'winning', amount: 100, reason: `paid ${second}, UTR 2`, op: newOp() });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    r = await b.get('orders', {});
    assert.deepEqual(r.body.list.map((o) => [o.oid, o.state]), [[early, 'expired']], 'the first order is there, the second one is not');
    r = await b.post('orders/credit', { oid: early, note: 'seen paid', op: newOp() });
    assert.deepEqual([r.status, r.body.why], [409, 'open'], 'the panel does not take it either: the server asks about it again by itself');
    r = await b.post('user/coins', { id: buyer.id, action: 'add', wallet: 'deposit', amount: bought, reason: `order ${late}`, op: newOp() });
    assert.equal(r.status, 200, JSON.stringify(r.body));

    // step 7: then wa-api
    for (let i = 0; i < 3; i++) {
      await sweep(next);
      clock.add(5 * MIN);
    }
    assert.equal(q1(next, 'SELECT state FROM withdrawals WHERE wid = ?', first).state, 'paid');
    assert.equal(q1(next, 'SELECT state FROM pay_orders WHERE oid = ?', early).state, 'paid', 'its coins came by themselves');
    assert.deepEqual({ winner: wallet(next, winner), buyer: wallet(next, buyer) }, truth);
    audit(next);
  });

  test('a player who came after it is not there until his game has started once more', async () => {
    const env = adminEnv({ TEST_MODE: 'false' });
    withMigrations(env.DB.db);
    const copies = backupDb();
    assert.equal((await backup({ DB: env.DB, BACKUP: copies }, clock.t)).state, 'ok');
    clock.add(DAY);
    const [late] = await players(env, 1);
    const next = { ...env, DB: restored(copies) };
    const b = await loggedIn(next, 'owner');
    const add = () => b.post('user/coins', { id: late.id, action: 'add', wallet: 'deposit', amount: 10, reason: 'order WA1', op: newOp() });
    assert.equal((await add()).status, 404);
    assert.equal((await hello(next, late)).status, 200);
    assert.equal((await add()).status, 200);
    audit(next);
  });
});

describe('the paid rooms that were under way at the copy\'s time', () => {
  test('step 7\'s statement, before wa-api\'s cron runs on the copy: every fee goes back, also when one player had reported', async () => {
    const sql = /--command "(UPDATE entries SET beat = [^"]+)"/.exec(DRILL)?.[1];
    assert.ok(sql, 'the statement is in the guide');
    const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 100 });
    withMigrations(env.DB.db);
    const ps = await players(env, 6);
    const rooms = [];
    for (const [a, b] of [[ps[0], ps[1]], [ps[2], ps[3]], [ps[4], ps[5]]]) {
      const tid = await challenge(env, a, [b], { size: 1, fee: 50 });
      await startWith(env, a, tid, [[a, 0], [b, 1]]);
      rooms.push(tid);
    }
    for (let i = 0; i < 4; i++) {
      clock.add(30 * SEC);
      for (const [n, tid] of rooms.entries()) for (const p of ps.slice(2 * n, 2 * n + 2)) assert.equal((await post(env, p, `/v1/t/${tid}/beat`, {})).status, 200);
    }
    // the copy is made in the middle of them: nobody of the first room has reported, one player of the
    // second; the third is over (both said the same)
    assert.equal((await post(env, ps[2], `/v1/t/${rooms[1]}/result`, { win_team: 0 })).status, 200);
    for (const p of [ps[4], ps[5]]) assert.equal((await post(env, p, `/v1/t/${rooms[2]}/result`, { win_team: 0 })).status, 200);
    const copies = backupDb();
    assert.equal((await backup({ DB: env.DB, BACKUP: copies }, clock.t)).state, 'ok');

    clock.add(2 * DAY);
    const next = { ...env, DB: restored(copies) };
    const others = "SELECT * FROM entries WHERE tid NOT IN (SELECT tid FROM challenges WHERE state = 'started') OR vote IS NOT NULL ORDER BY tid, pid";
    const before = q(next, others);
    next.DB.db.exec(sql.replace('unixepoch()', String(Math.floor(clock.t / 1000)))); // (the tests' clock)
    assert.deepEqual(q(next, others), before, 'no other row is touched');
    for (let i = 0; i < 2; i++) {
      clock.add(4 * MIN);
      await sweep(next);
    }
    assert.deepEqual(rooms.map((tid) => q1(next, 'SELECT state FROM challenges WHERE tid = ?', tid).state), ['refunded', 'refunded', 'done']);
    assert.deepEqual(ps.slice(0, 4).map((p) => wallet(next, p).coins), [100, 100, 100, 100]);
    audit(next);
  });
});

describe('README.txt RESTORE DRILL', () => {
  test('step 6 comes before any Worker but wa-admin uses the new database; step 7 names every Worker that has the money database', () => {
    const [six, seven] = [DRILL.indexOf('\n  6. '), DRILL.indexOf('\n  7. ')];
    assert.ok(six > 0 && seven > six, 'both steps are there');
    for (const w of ['MAINTENANCE', 'WITHDRAWALS', 'PAID', 'MINUS', 'COIN ORDERS', 'ADD', 'AUDIT LOG', 'TranzUPI', 'wa-admin']) assert.ok(DRILL.slice(six, seven).includes(w), w);
    assert.doesNotMatch(DRILL.slice(0, seven), /point wa-api at it/);
    const users = readdirSync(SERVER, { withFileTypes: true })
      .filter((d) => d.isDirectory() && d.name !== 'node_modules')
      .map((d) => `${d.name}/wrangler.toml`)
      .concat('wrangler.toml')
      .flatMap((f) => {
        try {
          return [readFileSync(new URL(f, SERVER), 'utf8')];
        } catch {
          return []; // (a folder that is no Worker)
        }
      })
      .filter((toml) => /^database_name = "wolf-arena"$/m.test(toml))
      .map((toml) => /^name = "([^"]+)"$/m.exec(toml)[1]);
    assert.ok(users.length >= 6 && users.includes('wa-api') && users.includes('wa-pay'), users.join());
    for (const name of users.filter((n) => n !== 'wa-admin')) assert.match(DRILL.slice(seven), new RegExp(`\\b${name}\\b`), `${name} would go on with the old database`);
  });
});
