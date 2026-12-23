// WHO MAY MAKE AND JOIN A PAID ROOM (SERVER.txt /v1/t/create and join), each checked before any coin
// moves: the sizes the owner offers (the runtime setting paid_sizes), how many rooms one player makes
// and joins in 24 hours (paid_rooms_day_max), and a banned player (the ticket's two bans). A room
// that is open already goes on whatever changes after it was made, and what a player paid for he
// gets: none of these ever refuses a leave, a cancel, a START, or a seat already paid.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY, PAID_ROOMS_DAY, SIZES } from '../src/config.js';
import { defaults } from '../src/settings.js';
import { MIN, SEC, T0, audit, challenge, clock, coins, get, makeEnv, makeKeys, players, post, q, q1, send, setCfg, startWith } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

let code = 100000;
const create = (env, p, o = {}) => post(env, p, '/v1/t/create', { code: String(++code), name: 'ROOM', size: 1, fee: 10, ...o });
const join = (env, p, tid, body = {}) => post(env, p, `/v1/t/${tid}/join`, body);
const cancel = (env, p, tid) => post(env, p, `/v1/t/${tid}/cancel`, {});
const leave = (env, p, tid) => post(env, p, `/v1/t/${tid}/leave`, {});

// Everything a refused call must leave as it was.
const money = (env) => ({
  accounts: q(env, 'SELECT id, coins, win_coins FROM accounts ORDER BY id'),
  challenges: q(env, 'SELECT tid, state FROM challenges ORDER BY tid'),
  entries: q(env, 'SELECT tid, pid, st, amt, held, op FROM entries ORDER BY tid, pid'),
  ledger: q1(env, 'SELECT COUNT(*) AS n FROM ledger').n,
});

async function refused(env, call, status, want) {
  const was = money(env);
  const r = await call();
  const { ok: ok_, now, ...body } = r.body;
  assert.deepEqual([r.status, ok_, body], [status, false, want], JSON.stringify(r.body));
  assert.deepEqual(money(env), was, 'nothing made, no entry, no coin moved');
}

describe('the sizes a paid room can have (paid_sizes)', () => {
  test('all of them by default; one that is not offered is 403 "off" {what: "paid_size"} and makes nothing', async () => {
    clock.set(T0);
    const env = makeEnv();
    assert.deepEqual(defaults({}).paid_sizes, [...SIZES], 'the default: every size');
    const hosts = await players(env, 3);
    for (const [i, size] of SIZES.entries()) {
      const r = await create(env, hosts[i], { size });
      assert.equal(r.status, 200, `${size} a side`);
      await cancel(env, hosts[i], r.body.tid);
    }
    setCfg(env, 'paid_sizes', [1]);
    for (const size of [2, 4]) await refused(env, () => create(env, hosts[0], { size }), 403, { err: 'off', what: 'paid_size' });
    await refused(env, () => create(env, hosts[0], { size: 3 }), 400, { err: 'bad' });
    assert.equal((await create(env, hosts[0], { size: 1 })).status, 200, 'the one that is offered');
    setCfg(env, 'paid_sizes', [4, 2]);
    await refused(env, () => create(env, hosts[1], { size: 1 }), 403, { err: 'off', what: 'paid_size' });
    assert.equal((await create(env, hosts[1], { size: 2 })).status, 200);
    // a row that is no such list: the default
    setCfg(env, 'paid_sizes', [3]);
    assert.equal((await create(env, hosts[2], { size: 4 })).status, 200);
    audit(env);
  });

  test('the phones read it in cfg.paid_sizes', async () => {
    clock.set(T0);
    const env = makeEnv();
    const cfg = async () => (await send(env, new Request('http://wa.test/v1/status'))).body.cfg;
    assert.deepEqual((await cfg()).paid_sizes, [1, 2, 4]);
    setCfg(env, 'paid_sizes', [1]);
    assert.deepEqual((await cfg()).paid_sizes, [1]);
  });

  test('a room that is open already goes on: joined, started and paid', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, a2, b, b2] = await players(env, 4);
    const tid = await challenge(env, a, [a2, b], { size: 2, fee: 10 });
    setCfg(env, 'paid_sizes', [1]);
    assert.equal((await join(env, b2, tid)).status, 200, 'its last place');
    await startWith(env, a, tid, [[a, 0], [a2, 0], [b, 1], [b2, 1]]);
    for (const p of [a, a2, b, b2]) {
      clock.add(SEC);
      assert.equal((await post(env, p, `/v1/t/${tid}/beat`, {})).status, 200);
    }
    clock.add(5 * MIN);
    for (const p of [a, a2, b, b2]) await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 });
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'done');
    assert.equal(coins(env, a), 200 + 10);
    audit(env);
  });
});

describe('rooms a day (paid_rooms_day_max)', () => {
  test('a player makes so many rooms in 24 hours; the next is 429 "slow" and makes nothing; other players go on; a day after the first, one more', async () => {
    clock.set(T0);
    const env = makeEnv();
    setCfg(env, 'paid_rooms_day_max', 3);
    const [a, b] = await players(env, 2);
    for (let i = 0; i < 3; i++) {
      const r = await create(env, a);
      assert.equal(r.status, 200, `room ${i + 1}: ${JSON.stringify(r.body)}`);
      await cancel(env, a, r.body.tid);
      clock.add(MIN);
    }
    await refused(env, () => create(env, a), 429, { err: 'slow', what: 'paid_rooms' });
    assert.equal((await create(env, b)).status, 200, 'another player');
    clock.set(T0 + DAY - 1);
    await refused(env, () => create(env, a), 429, { err: 'slow', what: 'paid_rooms' });
    clock.set(T0 + DAY);
    const r = await create(env, a);
    assert.equal(r.status, 200, '24 hours after the first room');
    await cancel(env, a, r.body.tid);
    await refused(env, () => create(env, a), 429, { err: 'slow', what: 'paid_rooms' });
    assert.equal(coins(env, a), 200, 'a cancelled room costs nothing');
    audit(env);
  });

  test('two calls at the same moment never make one room too many', async () => {
    clock.set(T0);
    const env = makeEnv();
    setCfg(env, 'paid_rooms_day_max', 2);
    const [a] = await players(env, 1);
    const first = await create(env, a);
    await cancel(env, a, first.body.tid);
    // the one room left: both calls have passed every read before either writes
    const batch = env.DB.batch.bind(env.DB);
    const makes = (list) => list.some((s) => /INSERT INTO challenges/.test(s.sql ?? ''));
    const held = [];
    env.DB.batch = (list) => (makes(list)
      ? new Promise((resolve, reject) => {
          held.push(() => batch(list).then(resolve, reject));
          if (held.length === 2) for (const go of held.splice(0)) go();
        })
      : batch(list));
    const two = await Promise.all([create(env, a), create(env, a)]);
    env.DB.batch = batch;
    assert.deepEqual(two.map((r) => r.status).sort(), [200, 409], JSON.stringify(two.map((r) => r.body)));
    assert.equal(two.find((r) => r.status === 409).body.err, 'busy', 'he is in the room the other call made');
    await cancel(env, a, two.find((r) => r.status === 200).body.tid);
    await refused(env, () => create(env, a), 429, { err: 'slow', what: 'paid_rooms' });
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM challenges WHERE host = ?', a.id).n, 2);
    audit(env);
  });

  test('a player joins twice as many; the next join is 429 "slow" and pays nothing; a member\'s repeated join still answers, and leaving is never refused', async () => {
    clock.set(T0);
    const env = makeEnv();
    setCfg(env, 'paid_rooms_day_max', 2);
    const [host, a, b] = await players(env, 3);
    const tid = await challenge(env, host, [], { size: 2 });
    for (let i = 0; i < 4; i++) {
      assert.equal((await join(env, a, tid)).status, 200, `join ${i + 1}`);
      if (i < 3) assert.equal((await leave(env, a, tid)).status, 200);
      clock.add(SEC);
    }
    const again = await join(env, a, tid);
    assert.deepEqual([again.status, again.body.coins], [200, 190], 'he is in it: a repeated join answers as before');
    assert.equal((await leave(env, a, tid)).status, 200, 'leaving is never refused');
    assert.equal(coins(env, a), 200);
    await refused(env, () => join(env, a, tid), 429, { err: 'slow', what: 'paid_rooms' });
    assert.equal((await join(env, b, tid)).status, 200, 'another player takes the place');
    // what he does not come to by it stays as it was: a room that is full, one that is no more
    assert.equal((await join(env, a, 'f'.repeat(16))).body.err, 'none');
    await cancel(env, host, tid);
    assert.equal((await join(env, a, tid)).body.err, 'state');
    clock.set(T0 + DAY + MIN);
    const next = await challenge(env, host, [], { size: 1 });
    assert.equal((await join(env, a, next)).status, 200, 'the next day');
    audit(env);
  });

  test('0: no limit; the default is far above what a player plays in a day', async () => {
    clock.set(T0);
    const env = makeEnv();
    assert.equal(defaults({}).paid_rooms_day_max, PAID_ROOMS_DAY);
    assert.ok(PAID_ROOMS_DAY >= 60, 'a room every 10 minutes for 10 hours');
    const [a, host] = await players(env, 2);
    const make = env.DB.db.prepare(`INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, state, deadline)
      VALUES (?, ?, 'A', 'OLD', '111111', 10, 1, 2, ?, 'refunded', 0)`);
    for (let i = 0; i < PAID_ROOMS_DAY - 1; i++) make.run(`0e${String(i).padStart(14, '0')}`, a.id, T0 - 1000);
    const last = await create(env, a);
    assert.equal(last.status, 200, `room ${PAID_ROOMS_DAY} of the day`);
    await cancel(env, a, last.body.tid);
    await refused(env, () => create(env, a), 429, { err: 'slow', what: 'paid_rooms' });
    setCfg(env, 'paid_rooms_day_max', 0);
    assert.equal((await create(env, a)).status, 200, '0: no limit');
    assert.equal((await create(env, host)).status, 200);
    audit(env);
  });

  test('the counts read only that player\'s rows of the day (an index each)', () => {
    clock.set(T0);
    const env = makeEnv();
    const plan = (sql, ...p) => env.DB.db.prepare(`EXPLAIN QUERY PLAN ${sql}`).all(...p).map((r) => r.detail).join(' | ');
    assert.match(plan('SELECT COUNT(*) FROM challenges d WHERE d.host = ? AND d.created > ?', 'x', 0), /challenges_host_day \(host=\? AND created>\?\)/);
    assert.match(plan("SELECT COUNT(*) FROM ledger l WHERE l.pid = ? AND l.kind = 'fee' AND l.at > ?", 'x', 0), /ledger_kind \(pid=\? AND kind=\? AND at>\?\)/);
  });
});

describe('a banned player', () => {
  const nowS = () => Math.floor(Date.now() / 1000);
  let n = 0;
  // the anti-cheat's ban (match_actions) and the owner's (player_bans), as src/match.js reads them
  const auto = (env, p, o) =>
    env.DB.db
      .prepare('INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room, lifted) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)')
      .run(`r-${++n}`, p.id, Date.now(), o.reason ?? 'AIM', o.level ?? 1, o.until, '', '', o.lifted ?? 0);
  const owner = (env, p, o) =>
    env.DB.db
      .prepare("INSERT INTO player_bans (account, at, until, reason, admin, op, lifted) VALUES (?, ?, ?, ?, 'owner', ?, ?)")
      .run(p.id, Date.now(), o.until, o.reason ?? 'cheat', `op-${++n}`, o.lifted ?? 0);

  test('makes no paid room and joins none: 403 "banned" with until, level and reason, before any coin moves', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, a, b, c] = await players(env, 4);
    const tid = await challenge(env, host, [], { size: 2, fee: 50 });
    auto(env, a, { reason: 'FLOOD', level: 1, until: nowS() + 86400 });
    owner(env, b, { until: 0, reason: 'cheat' });
    auto(env, c, { level: 1, until: nowS() + 60 });
    owner(env, c, { until: nowS() + 3600, reason: 'abuse_chat' });
    for (const app of [undefined, 'unity']) {
      const with_ = app ? { app } : {};
      for (const [p, ban] of [
        [a, { until: nowS() + 86400, level: 1, reason: 'tamper' }],
        [b, { until: 0, level: 0, reason: 'cheat' }],
        [c, { until: nowS() + 3600, level: 0, reason: 'abuse_chat' }],
      ]) {
        await refused(env, () => join(env, p, tid, with_), 403, { err: 'banned', ...ban });
        await refused(env, () => create(env, p, with_), 403, { err: 'banned', ...ban });
      }
    }
    audit(env);
    // it ends by itself, and a lifted one counts for nothing
    clock.add(3600 * SEC);
    env.DB.db.prepare('UPDATE player_bans SET lifted = 1 WHERE account = ?').run(b.id);
    const next = await challenge(env, host, [], { size: 2, fee: 50 });
    assert.equal((await join(env, c, next)).status, 200, 'the ban is over');
    assert.equal((await join(env, b, next)).status, 200, 'the ban was lifted');
    await refused(env, () => join(env, a, next), 403, { err: 'banned', until: Math.floor(T0 / 1000) + 86400, level: 1, reason: 'tamper' });
    audit(env);
  });

  test('a ban that comes after he paid takes nothing from him: he is in it, may leave with his fee, and is started with it', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, a, b, c] = await players(env, 4);
    const tid = await challenge(env, host, [a, b], { size: 2, fee: 50 });
    for (const p of [host, a, b]) auto(env, p, { until: 0, level: 3 });
    const again = await join(env, a, tid);
    assert.deepEqual([again.status, again.body.coins], [200, 150], 'a repeated join: he is in it');
    assert.equal((await get(env, a, `/v1/t/${tid}`)).status, 200);
    assert.deepEqual([(await leave(env, b, tid)).status, coins(env, b)], [200, 200], 'out of it with his fee');
    await refused(env, () => join(env, b, tid), 403, { err: 'banned', until: 0, level: 3, reason: 'aim' });
    assert.equal((await join(env, c, tid)).status, 200);
    await startWith(env, host, tid, [[host, 0], [a, 1], [c, 1]]);
    for (const p of [host, a, c]) assert.equal((await post(env, p, `/v1/t/${tid}/beat`, {})).status, 200, 'he plays what he paid for');
    clock.add(MIN);
    for (const p of [host, a, c]) await post(env, p, `/v1/t/${tid}/result`, { win_team: 1 });
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'done');
    assert.equal(coins(env, a), 150 + 75, 'and wins it');
    audit(env);
  });
});
