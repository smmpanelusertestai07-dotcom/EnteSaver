// The lobby poll and its invites, the open list, and /v1/me.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { INVITE_GAP, INVITE_TTL, LEDGER_SHOWN, OPEN_MAX } from '../src/config.js';
import { MIN, SEC, T0, audit, challenge, clock, get, makeEnv, makeKeys, players, post, q1, startWith } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(30);
});
after(() => clock.restore());

const lobby = (env, p, since = 0) => get(env, p, `/v1/lobby?since=${since}`);
const inviteIds = async (env, p, since) => (await lobby(env, p, since)).body.invites.map((c) => c.tid);

describe('invites', () => {
  test('INVITE ALL shows the card in other lobbies, not the host\'s own, not to those who joined', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, joiner, other] = await players(env, 3);
    const tid = await challenge(env, host, [], { fee: 20, size: 2, name: 'FRIDAY CUP' });
    assert.deepEqual(await inviteIds(env, other), [], 'not invited yet');
    clock.add(10 * SEC);
    const inv = await post(env, host, `/v1/t/${tid}/invite`);
    assert.deepEqual([inv.status, inv.body.ok], [200, true]);
    const seen = (await lobby(env, other)).body;
    assert.deepEqual(seen.invites, [
      { tid, host: host.id, host_name: 'P1', name: 'FRIDAY CUP', code: '123456', fee: 20, size: 2, paid: 1, total: 4, pw: false, rules: '', created: T0, invited: T0 + 10 * SEC, app: 'godot' },
    ]);
    assert.deepEqual([seen.coins, seen.active], [200, '']);
    assert.deepEqual(await inviteIds(env, host), [], 'not the host\'s own');
    await post(env, joiner, `/v1/t/${tid}/join`);
    assert.deepEqual(await inviteIds(env, joiner), [], 'not one the caller joined');
    const mine = (await lobby(env, joiner)).body;
    assert.deepEqual([mine.coins, mine.active], [180, tid]);
    await post(env, joiner, `/v1/t/${tid}/leave`);
    assert.deepEqual(await inviteIds(env, joiner), [], 'nor one it left');
    assert.deepEqual(await inviteIds(env, other), [tid]);
  });

  test('since: only invites newer than the last poll; INVITE_TTL: gone after 10 minutes', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, other] = await players(env, 2);
    const tid = await challenge(env, host, [], { fee: 5 });
    await post(env, host, `/v1/t/${tid}/invite`);
    assert.deepEqual(await inviteIds(env, other, T0 - 1), [tid]);
    assert.deepEqual(await inviteIds(env, other, T0), [], 'not after since');
    clock.add(INVITE_TTL - 1);
    assert.deepEqual(await inviteIds(env, other), [tid]);
    clock.add(1);
    assert.deepEqual(await inviteIds(env, other), [], 'expired');
  });

  test('once a challenge, once every INVITE_GAP a host (429 "invited"); host, open and public only', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, b, c] = await players(env, 3);
    const tid = await challenge(env, host, [], { fee: 5 });
    assert.equal((await post(env, b, `/v1/t/${tid}/invite`)).body.err, 'host');
    assert.equal((await post(env, host, `/v1/t/${tid}/invite`)).status, 200);
    const twice = await post(env, host, `/v1/t/${tid}/invite`);
    assert.deepEqual([twice.status, twice.body.err], [429, 'invited']);
    await post(env, host, `/v1/t/${tid}/cancel`);
    const tid2 = await challenge(env, host, [], { fee: 5, code: '222222' });
    clock.add(INVITE_GAP - SEC);
    assert.equal((await post(env, host, `/v1/t/${tid2}/invite`)).body.err, 'invited', 'the host\'s gap');
    clock.add(SEC);
    assert.equal((await post(env, host, `/v1/t/${tid2}/invite`)).status, 200);
    const priv = await challenge(env, c, [], { fee: 5, code: '333333', public: false });
    assert.equal((await post(env, c, `/v1/t/${priv}/invite`)).body.err, 'state');
    const tid3 = await challenge(env, b, [], { fee: 5, code: '444444' });
    await post(env, b, `/v1/t/${tid3}/cancel`);
    assert.equal((await post(env, b, `/v1/t/${tid3}/invite`)).body.err, 'state');
    assert.equal((await post(env, b, '/v1/t/0123456789abcdef/invite')).body.err, 'none');
  });

  test('invites: newest first, at most 5; full or started or timed out challenges drop out', async () => {
    clock.set(T0);
    const env = makeEnv();
    const ps = await players(env, 9);
    const viewer = ps[8];
    const tids = [];
    for (let i = 0; i < 7; i++) {
      clock.add(SEC);
      const tid = await challenge(env, ps[i], [], { fee: 5, code: String(100000 + i) });
      await post(env, ps[i], `/v1/t/${tid}/invite`);
      tids.push(tid);
    }
    assert.deepEqual(await inviteIds(env, viewer), tids.slice(2).reverse());
    await post(env, ps[7], `/v1/t/${tids[6]}/join`); // full (1 v 1, two paid)
    assert.deepEqual(await inviteIds(env, viewer), tids.slice(1, 6).reverse());
    await startWith(env, ps[6], tids[6], [[ps[6], 0], [ps[7], 1]]);
    clock.set(T0 + OPEN_MAX + 3 * SEC); // the first three timed out
    assert.deepEqual(await inviteIds(env, viewer), [], 'invites last 10 minutes');
    audit(env);
  });
});

describe('the open list', () => {
  test('open public challenges, newest first; by room code also the private ones', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c, d] = await players(env, 4);
    const t1 = await challenge(env, a, [], { fee: 5, code: '111111' });
    clock.add(SEC);
    const t2 = await challenge(env, b, [], { fee: 10, code: '222222', public: false });
    clock.add(SEC);
    const t3 = await challenge(env, c, [], { fee: 20, code: '333333', size: 4 });
    const list = (await get(env, d, '/v1/t/open')).body.list;
    assert.deepEqual(list.map((x) => x.tid), [t3, t1]);
    assert.deepEqual([list[0].paid, list[0].total, list[0].fee, list[0].host], [1, 8, 20, c.id]);
    assert.deepEqual((await get(env, d, '/v1/t/open?code=222222')).body.list.map((x) => x.tid), [t2]);
    assert.deepEqual((await get(env, d, '/v1/t/open?code=999999')).body.list, []);
    await post(env, a, `/v1/t/${t1}/cancel`);
    assert.deepEqual((await get(env, d, '/v1/t/open')).body.list.map((x) => x.tid), [t3]);
    clock.add(OPEN_MAX);
    assert.deepEqual((await get(env, d, '/v1/t/open')).body.list, [], 'timed out (even before the sweep)');
  });

  test('at most 50', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [p] = await players(env, 1);
    for (let i = 0; i < 55; i++) {
      env.DB.db
        .prepare(`INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, deadline)
          VALUES (?, ?, 'H', 'N', '123456', 5, 1, 2, ?, ?)`)
        .run(i.toString(16).padStart(16, '0'), `h${i}`, T0 + i, T0 + i + OPEN_MAX);
    }
    const list = (await get(env, p, '/v1/t/open')).body.list;
    assert.equal(list.length, 50);
    assert.equal(list[0].created, T0 + 54);
  });
});

describe('/v1/me', () => {
  test('balance, paid coins, the active challenge and the newest 20 ledger rows', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    // b joins and leaves (a fee and a refund row each); the host pays nothing until a start
    for (let i = 0; i < 12; i++) {
      const tid = await challenge(env, a, [b], { fee: 5, code: String(200000 + i) });
      await post(env, b, `/v1/t/${tid}/leave`);
      await post(env, a, `/v1/t/${tid}/cancel`);
    }
    const tid = await challenge(env, a, [b], { fee: 10 });
    const me = (await get(env, b, '/v1/me')).body;
    assert.deepEqual([me.id, me.coins, me.paid_coins, me.active], [b.id, 190, 0, tid]);
    assert.equal(me.ledger.length, LEDGER_SHOWN);
    assert.deepEqual(me.ledger[0], { d: -10, w: 0, kind: 'fee', ref: tid, at: T0, bal: 190 });
    assert.deepEqual(me.ledger[1], { d: 5, w: 0, kind: 'refund', ref: me.ledger[1].ref, at: T0, bal: 200 });
    assert.equal(me.win_coins, 0);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM ledger WHERE pid = ?', b.id).n, 26);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM ledger WHERE pid = ?', a.id).n, 1, 'creates and cancels cost the host nothing');
    void MIN;
    audit(env);
  });
});
