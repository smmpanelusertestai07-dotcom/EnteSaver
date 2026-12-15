// GIFTS (admin/src/gifts.js, the page #/gifts): the gifts players sent each other, by player and by
// India days, newest first, a page at a time (gifts of the same moment included), each side's state
// now, and who got and who sent the most coins in a few days.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY } from '../../src/config.js';
import { MIN, Player, T0, audit, bought, clock, give, hello, legacyGift, makeKeys, post } from '../../test/helpers.mjs';
import { PAGE } from '../src/db.js';
import { TOP_DAYS, TOP_N } from '../src/gifts.js';
import { Browser, adminEnv, loggedIn, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(30);
});
after(() => clock.restore());

const freshEnv = (cfg) => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' }, cfg);
};

// 17 Dec 2026, 00:00 in India (T0 is 11:30 that day)
const IST17 = Date.UTC(2026, 11, 16, 18, 30);

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  return p;
}

const players = async (env, ...names) => {
  const out = [];
  for (const n of names) out.push(await player(env, n));
  return out;
};

// A gift sent from the game (POST /v1/gift): its op.
let giftOps = 0;
async function gift(env, from, to, amount) {
  const op = `gift_op_${++giftOps}_0123456789`;
  const r = await post(env, from, '/v1/gift', { to: to.id, amount, op });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return op;
}

describe('the list', () => {
  test("a player's gifts: the ones it sent and the ones it got, newest first, with its totals", async () => {
    const env = freshEnv();
    const [a, b, c] = await players(env, 'Asha', 'Bilal', 'Chitra');
    bought(env, a, 50);
    bought(env, b, 20);
    clock.set(T0 + MIN);
    const ab = await gift(env, a, b, 10);
    clock.set(T0 + 2 * MIN);
    const ac = await gift(env, a, c, 5);
    clock.set(T0 + 3 * MIN);
    const ba = await gift(env, b, a, 1);
    clock.set(T0 + 4 * MIN);
    const bc = await gift(env, b, c, 5);
    const br = await loggedIn(env);
    const r = await br.get('gifts', { pid: a.id });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(r.body.list.map((g) => g.op), [ba, ac, ab], 'what it sent and what it got, newest first');
    assert.deepEqual(r.body.list[2], {
      pid: a.id, name: 'Asha', op: ab, rid: b.id, rname: 'Bilal', name_then: 'Bilal', amount: 10, at: T0 + MIN,
      back: 0, left: 10, from_state: 'open', to_state: 'open',
    });
    assert.deepEqual(r.body.totals, { sent: 15, sent_n: 2, receivers: 2, got: 1, got_n: 1, senders: 1 });
    assert.equal(r.body.next, null);
    const all = await br.get('gifts');
    assert.deepEqual(all.body.list.map((g) => g.op), [bc, ba, ac, ab], 'every gift');
    assert.equal(all.body.totals, null, 'totals only for one player');
    const cs = await br.get('gifts', { pid: c.id });
    assert.deepEqual(cs.body.list.map((g) => [g.pid, g.amount]), [[b.id, 5], [a.id, 5]]);
    assert.deepEqual(cs.body.totals, { sent: 0, sent_n: 0, receivers: 0, got: 10, got_n: 2, senders: 2 });
    for (const pid of ['nope', a.id.toUpperCase(), a.id.slice(0, 31)]) {
      const bad = await br.get('gifts', { pid });
      assert.deepEqual([bad.status, bad.body.field], [400, 'pid'], pid);
    }
    assert.equal((await new Browser(env).get('gifts')).status, 401, 'for admins who logged in');
    audit(env);
  });

  test('by days: India days, FROM and TO both included', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    give(env, a, 100);
    const at = { late16: IST17 - 1, early17: IST17, noon17: T0, on18: IST17 + DAY };
    for (const [k, t] of Object.entries(at)) legacyGift(env, a, b, 1, `old_${k}_0123456789`, t);
    const br = await loggedIn(env);
    const days = async (params) => (await br.get('gifts', params)).body.list.map((g) => g.op.split('_')[1]);
    assert.deepEqual(await days({ from: '2026-12-17', to: '2026-12-17' }), ['noon17', 'early17']);
    assert.deepEqual(await days({ pid: a.id, from: '2026-12-17' }), ['on18', 'noon17', 'early17']);
    assert.deepEqual(await days({ pid: b.id, to: '2026-12-16' }), ['late16']);
    assert.deepEqual(await days({}), ['on18', 'noon17', 'early17', 'late16']);
    const t = (await br.get('gifts', { pid: a.id, from: '2026-12-17', to: '2026-12-17' })).body.totals;
    assert.deepEqual(t, { sent: 2, sent_n: 2, receivers: 1, got: 0, got_n: 0, senders: 0 }, 'the totals of the days asked');
    for (const [k, v] of [['from', '2026-13-01'], ['to', '17-12-2026'], ['from', '2026-02-30']]) {
      const r = await br.get('gifts', { [k]: v });
      assert.deepEqual([r.status, r.body.field], [400, k], v);
    }
    audit(env);
  });

  test('a page at a time: gifts of the same moment are each shown once', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    give(env, a, 200);
    give(env, b, 200);
    const made = [];
    let got = 0;
    for (let i = 0; i < PAGE + 3; i++) {
      const op = `same_ms_${i}_0123456789`;
      if (i % 10 === 4) {
        legacyGift(env, b, a, 1, op, T0);
        got++;
      } else legacyGift(env, a, b, 1, op, T0);
      made.push(op);
    }
    legacyGift(env, a, b, 2, 'older_one_0123456789', T0 - MIN);
    const br = await loggedIn(env);
    const want = [...made].reverse().concat('older_one_0123456789');
    for (const params of [{ pid: a.id }, { pid: b.id }, {}]) {
      const first = await br.get('gifts', params);
      assert.equal(first.body.list.length, PAGE);
      assert.match(first.body.next, new RegExp(`^${T0}\\.\\d+$`), 'the cursor: the moment and the row');
      const second = await br.get('gifts', { ...params, after: first.body.next });
      assert.equal(second.status, 200, JSON.stringify(second.body));
      assert.equal(second.body.next, null);
      assert.equal(second.body.totals, null, 'the totals come with the first page');
      assert.deepEqual([...first.body.list, ...second.body.list].map((g) => g.op), want, JSON.stringify(params));
    }
    const sent = PAGE + 3 - got;
    assert.deepEqual((await br.get('gifts', { pid: a.id })).body.totals, { sent: sent + 2, sent_n: sent + 1, receivers: 1, got, got_n: got, senders: 1 });
    for (const after of ['abc', String(T0), `${T0}.zz`, `${T0}.1.2`]) {
      const r = await br.get('gifts', { after });
      assert.deepEqual([r.status, r.body.field], [400, 'cursor'], after);
    }
    audit(env);
  });

  test("each side as it is now: a later life of the id reads deleted, RESTORE COINS moved, BLOCK blocked", async () => {
    const env = freshEnv();
    const [a, b, c, d, e] = await players(env, 'Asha', 'Bilal', 'Chitra', 'Dev', 'Esha');
    bought(env, a, 40);
    const ops = {};
    for (const [k, p] of Object.entries({ b, c, d, e })) {
      clock.add(MIN);
      ops[k] = await gift(env, a, p, 5);
    }
    const br = await loggedIn(env);
    clock.add(MIN);
    const del = (p, confirm) => br.post('user/delete', { id: p.id, reason: 'asked to', confirm, op: newOp() });
    assert.equal((await del(b, 'Bilal')).status, 200);
    clock.add(MIN);
    assert.equal((await hello(env, b, { name: 'Bilal2' })).body.fresh, true, 'the same phone: the same id, a new account');
    const c2 = await player(env, 'Chitra2');
    assert.equal((await post(env, c2, '/v1/recover', { code: c.recovery })).status, 200);
    assert.equal((await br.post('user/block', { id: d.id, reason: 'r', confirm: 'Dev', op: newOp() })).status, 200);
    assert.equal((await del(e, 'Esha')).status, 200);
    const r = await br.get('gifts', { pid: a.id });
    assert.deepEqual(
      r.body.list.map((g) => [g.op, g.rname, g.name_then, g.to_state, g.from_state]),
      [
        [ops.e, null, 'Esha', 'deleted', 'open'],
        [ops.d, 'Dev', 'Dev', 'blocked', 'open'],
        [ops.c, 'Chitra', 'Chitra', 'moved', 'open'],
        [ops.b, 'Bilal2', 'Bilal', 'deleted', 'open'],
      ],
    );
    clock.add(MIN);
    assert.equal((await del(a, 'Asha')).status, 200);
    clock.add(MIN);
    assert.equal((await hello(env, a)).body.fresh, true);
    const later = await br.get('gifts', { pid: a.id });
    assert.deepEqual(later.body.list.map((g) => [g.name, g.from_state]), Array(4).fill(['Asha', 'deleted']), "an old life's gifts stay under its id");
    assert.deepEqual(later.body.totals, { sent: 20, sent_n: 4, receivers: 4, got: 0, got_n: 0, senders: 0 });
    audit(env);
  });
});

describe('TOP', () => {
  test('who got and who sent the most coins in the days asked (today in India by default)', async () => {
    const env = freshEnv();
    const [a, b, c] = await players(env, 'Asha', 'Bilal', 'Chitra');
    bought(env, a, 50);
    bought(env, c, 10);
    await gift(env, a, b, 10);
    await gift(env, a, b, 5);
    await gift(env, c, b, 1);
    await gift(env, a, c, 1);
    give(env, b, 20);
    legacyGift(env, b, a, 7, 'old_gift_yesterday_0123', T0 - DAY);
    const br = await loggedIn(env);
    const r = await br.get('gifts/top');
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual([r.body.from, r.body.to], [IST17, IST17 + DAY], 'today in India');
    assert.deepEqual(r.body.receivers, [
      { rid: b.id, name: 'Bilal', coins: 16, gifts: 3, senders: 2 },
      { rid: c.id, name: 'Chitra', coins: 1, gifts: 1, senders: 1 },
    ]);
    assert.deepEqual(r.body.senders, [
      { pid: a.id, name: 'Asha', coins: 16, gifts: 3, receivers: 2 },
      { pid: c.id, name: 'Chitra', coins: 1, gifts: 1, receivers: 1 },
    ]);
    const two = await br.get('gifts/top', { from: '2026-12-16' });
    assert.deepEqual([two.body.from, two.body.to], [IST17 - DAY, IST17 + DAY], 'from that day until today');
    assert.deepEqual(two.body.receivers.map((x) => [x.name, x.coins]), [['Bilal', 16], ['Asha', 7], ['Chitra', 1]]);
    assert.deepEqual(two.body.senders.map((x) => [x.name, x.coins]), [['Asha', 16], ['Bilal', 7], ['Chitra', 1]]);
    const y = await br.get('gifts/top', { to: '2026-12-16' });
    assert.deepEqual(y.body.receivers.map((x) => [x.name, x.coins]), [['Asha', 7]], 'only TO: that day');
    const most = await br.get('gifts/top', { from: '2026-11-17', to: '2026-12-17' });
    assert.equal(most.status, 200, JSON.stringify(most.body));
    assert.equal(most.body.to - most.body.from, TOP_DAYS * DAY, `at most ${TOP_DAYS} days`);
    for (const params of [{ from: '2026-11-16', to: '2026-12-17' }, { from: '2026-11-01' }, { from: '2026-12-17', to: '2026-12-16' }]) {
      const bad = await br.get('gifts/top', params);
      assert.deepEqual([bad.status, bad.body.field], [400, 'to'], JSON.stringify(params));
    }
    const badDay = await br.get('gifts/top', { from: 'yesterday' });
    assert.deepEqual([badDay.status, badDay.body.field], [400, 'from']);
    audit(env);
  });

  test(`each list holds the ${TOP_N} players with the most coins`, async () => {
    const env = freshEnv();
    const [a] = await players(env, 'Asha');
    const add = env.DB.db.prepare('INSERT INTO gifts (pid, op, rid, amount, name, at, coins, win_coins) VALUES (?, ?, ?, ?, ?, ?, 0, 0)');
    for (let i = 1; i <= TOP_N + 5; i++) add.run(a.id, `many_${i}_0123456789`, i.toString(16).padStart(32, '0'), i, 'Gone', T0);
    const br = await loggedIn(env);
    const r = await br.get('gifts/top');
    assert.equal(r.body.receivers.length, TOP_N);
    assert.deepEqual(r.body.receivers[0], { rid: (TOP_N + 5).toString(16).padStart(32, '0'), name: null, coins: TOP_N + 5, gifts: 1, senders: 1 });
    assert.equal(r.body.receivers.at(-1).coins, 6);
    assert.deepEqual(r.body.senders, [{ pid: a.id, name: 'Asha', coins: ((TOP_N + 5) * (TOP_N + 6)) / 2, gifts: TOP_N + 5, receivers: TOP_N + 5 }]);
  });
});
