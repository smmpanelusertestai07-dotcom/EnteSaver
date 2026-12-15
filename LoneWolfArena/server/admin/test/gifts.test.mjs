// GIFTS (admin/src/gifts.js, the page #/gifts): the gifts players sent each other, by player and by
// India days, newest first, a page at a time (gifts of the same moment included), each side's state
// now, and who got and who sent the most coins in a few days; REVERSE (a gift given back, all or
// part of it, between the accounts both sides' coins are in now) and GIFT SWITCHES.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { DAY } from '../../src/config.js';
import { MIN, Player, T0, audit, bought, clock, get, give, giftsWithinBought, hello, legacyGift, makeKeys, post, q, q1, wallet } from '../../test/helpers.mjs';
import { PAGE } from '../src/db.js';
import { TOP_DAYS, TOP_N } from '../src/gifts.js';
import { Browser, adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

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

// REVERSE: the sheet's preview and the change (b: a logged-in admin).
const preview = (b, pid, gop) => b.get('gifts/back', { pid, gop });
const reverse = (b, pid, gop, amount, confirm, o = {}) =>
  b.post('gifts/back', { pid, gop, amount, reason: o.reason ?? 'sent by mistake', confirm, op: o.op ?? newOp() });
const rows = (env, p) => q(env, "SELECT d, w, ref, note FROM ledger WHERE pid = ? AND kind = 'admin' ORDER BY n", p.id);
const backs = (env) => q(env, 'SELECT pid, op, rid, amount, gat, at, log FROM gift_backs ORDER BY n');

describe('REVERSE', () => {
  test("a whole gift back: from the receiver's COINS to the sender, both read the reason, and the sender may send it again", async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 10);
    clock.set(T0 + MIN);
    const gop = await gift(env, a, b, 10);
    const no = await post(env, a, '/v1/gift', { to: b.id, amount: 1, op: 'gift_op_before_back_0123' });
    assert.equal(no.status, 402, 'nothing left to send');
    const br = await loggedIn(env);
    clock.set(T0 + 2 * MIN);
    const pv = await preview(br, a.id, gop);
    assert.equal(pv.status, 200, JSON.stringify(pv.body));
    assert.deepEqual(pv.body, {
      ok: true,
      gift: { pid: a.id, op: gop, rid: b.id, name_then: 'Bilal', amount: 10, at: T0 + MIN },
      backs: [],
      left: 10,
      from: { id: b.id, name: 'Bilal', deposit: 10, state: 'open' },
      to: { id: a.id, name: 'Asha', deposit: 0, state: 'open' },
    });
    const op = newOp();
    const r = await reverse(br, a.id, gop, 10, 'bilal', { op });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(r.body, { ok: true, again: false, left: 0, from: { id: b.id, deposit: 0 }, to: { id: a.id, deposit: 10 } });
    assert.deepEqual([wallet(env, a).deposit, wallet(env, b).deposit], [10, 0]);
    const [log] = logRows(env, 'gift_back');
    assert.deepEqual([log.target, log.reason, log.user], [b.id, 'sent by mistake', 'owner']);
    assert.deepEqual(log.detail, {
      gift: { from: a.id, to: b.id, op: gop, amount: 10, at: T0 + MIN },
      amount: 10,
      taken_from: { id: b.id, name: 'Bilal', before: 10, after: 0 },
      given_to: { id: a.id, name: 'Asha', before: 0, after: 10 },
    });
    assert.deepEqual(rows(env, b), [{ d: -10, w: 0, ref: `L${log.n}`, note: 'sent by mistake' }]);
    assert.deepEqual(rows(env, a), [{ d: 10, w: 0, ref: `L${log.n}`, note: 'sent by mistake' }]);
    assert.deepEqual(backs(env), [{ pid: a.id, op: gop, rid: b.id, amount: 10, gat: T0 + MIN, at: T0 + 2 * MIN, log: log.n }]);
    const read = async (p) => (await get(env, p, '/v1/tx')).body.rows[0];
    assert.deepEqual([(await read(b)).reason, (await read(a)).reason], ['Removed by admin: sent by mistake', 'Added by admin: sent by mistake']);
    const again = await reverse(br, a.id, gop, 10, 'bilal', { op });
    assert.deepEqual(again.body, { ok: true, again: true, left: 0, from: { id: b.id, deposit: 0 }, to: { id: a.id, deposit: 10 } });
    assert.equal(logRows(env, 'gift_back').length, 1, 'the same op again: nothing more');
    const listed = (await br.get('gifts', { pid: a.id })).body.list[0];
    assert.deepEqual([listed.back, listed.left], [10, 0]);
    assert.equal((await post(env, a, '/v1/gift', { to: b.id, amount: 10, op: 'gift_op_after_back_0123' })).status, 200, 'what came back may be sent again');
    audit(env);
    giftsWithinBought(env);
  });

  test('part of a gift, twice; then 409 left', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 20);
    const gop = await gift(env, a, b, 10);
    const br = await loggedIn(env);
    assert.deepEqual((await reverse(br, a.id, gop, 4, 'Bilal')).body.left, 6);
    const over = await reverse(br, a.id, gop, 7, 'Bilal');
    assert.deepEqual([over.status, over.body.err, over.body.left], [409, 'left', 6]);
    assert.deepEqual((await reverse(br, a.id, gop, 6, 'Bilal')).body.left, 0);
    const none = await reverse(br, a.id, gop, 1, 'Bilal');
    assert.deepEqual([none.status, none.body.err, none.body.left], [409, 'left', 0]);
    assert.deepEqual((await preview(br, a.id, gop)).body.backs.map((x) => x.amount), [4, 6]);
    assert.deepEqual([wallet(env, a).deposit, wallet(env, b).deposit], [20, 0]);
    audit(env);
    giftsWithinBought(env);
  });

  test('409 low: never below zero and never from DIAMONDS; a blocked receiver can be taken from', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 10);
    const gop = await gift(env, a, b, 10);
    give(env, b, 0, 50);
    const br = await loggedIn(env);
    const minus = await br.post('user/coins', { id: b.id, action: 'minus', wallet: 'deposit', amount: 8, reason: 'test', op: newOp() });
    assert.equal(minus.status, 200, JSON.stringify(minus.body));
    const low = await reverse(br, a.id, gop, 5, 'Bilal');
    assert.deepEqual([low.status, low.body.err, low.body.have], [409, 'low', 2]);
    assert.deepEqual(wallet(env, b), { coins: 52, win_coins: 50, deposit: 2 }, 'nothing moved; DIAMONDS stay');
    assert.equal((await br.post('user/block', { id: b.id, reason: 'r', confirm: 'Bilal', op: newOp() })).status, 200);
    const r = await reverse(br, a.id, gop, 2, 'Bilal');
    assert.deepEqual([r.status, r.body.from, r.body.left], [200, { id: b.id, deposit: 0 }, 8]);
    assert.deepEqual(wallet(env, b), { coins: 50, win_coins: 50, deposit: 0 });
    audit(env);
  });

  test('409 gone: the receiver was deleted and the same phone came back; nothing moved', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 10);
    const gop = await gift(env, a, b, 10);
    const br = await loggedIn(env);
    clock.add(MIN);
    assert.equal((await br.post('user/delete', { id: b.id, reason: 'asked to', confirm: 'Bilal', op: newOp() })).status, 200);
    clock.add(MIN);
    assert.equal((await hello(env, b)).body.fresh, true);
    give(env, b, 30);
    assert.deepEqual([(await preview(br, a.id, gop)).body.from, (await preview(br, a.id, gop)).body.to.id], [null, a.id]);
    const r = await reverse(br, a.id, gop, 10, 'Bilal');
    assert.deepEqual([r.status, r.body.err], [409, 'gone']);
    assert.deepEqual([wallet(env, a).deposit, wallet(env, b).deposit], [0, 30]);
    assert.deepEqual([logRows(env, 'gift_back'), backs(env)], [[], []]);
    audit(env);
  });

  test('409 gone: the sender was deleted and the same phone came back', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 10);
    const gop = await gift(env, a, b, 10);
    const br = await loggedIn(env);
    clock.add(MIN);
    assert.equal((await br.post('user/delete', { id: a.id, reason: 'asked to', confirm: 'Asha', op: newOp() })).status, 200);
    clock.add(MIN);
    assert.equal((await hello(env, a)).body.fresh, true);
    assert.equal((await preview(br, a.id, gop)).body.to, null);
    const r = await reverse(br, a.id, gop, 10, 'Bilal');
    assert.deepEqual([r.status, r.body.err], [409, 'gone']);
    assert.deepEqual([wallet(env, a).deposit, wallet(env, b).deposit], [0, 10]);
    audit(env);
  });

  test('RESTORE COINS: taken from the account the receiver restored into, given to the one the sender restored into', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 10);
    const gop = await gift(env, a, b, 10);
    clock.add(MIN);
    const [a2, b2] = await players(env, 'Asha2', 'Bilal2');
    assert.equal((await post(env, b2, '/v1/recover', { code: b.recovery })).status, 200);
    assert.equal((await post(env, a2, '/v1/recover', { code: a.recovery })).status, 200);
    const br = await loggedIn(env);
    const pv = (await preview(br, a.id, gop)).body;
    assert.deepEqual([pv.from.id, pv.to.id], [b2.id, a2.id]);
    const wrong = await reverse(br, a.id, gop, 10, 'Bilal');
    assert.deepEqual([wrong.status, wrong.body.field], [400, 'confirm'], 'the name of the account it is taken from');
    const r = await reverse(br, a.id, gop, 10, 'Bilal2');
    assert.deepEqual(r.body, { ok: true, again: false, left: 0, from: { id: b2.id, deposit: 0 }, to: { id: a2.id, deposit: 10 } });
    assert.deepEqual([wallet(env, b).coins, wallet(env, a).coins], [0, 0], 'the closed accounts keep nothing');
    assert.equal(logRows(env, 'gift_back')[0].target, b2.id);
    assert.deepEqual(backs(env).map((x) => [x.pid, x.rid]), [[a.id, b.id]], 'the gift as it was sent');
    audit(env);
  });

  test('409 same: both sides are one account now', async () => {
    const env = freshEnv();
    const [a, b] = await players(env, 'Asha', 'Bilal');
    bought(env, a, 10);
    const gop = await gift(env, a, b, 10);
    clock.add(MIN);
    assert.equal((await post(env, a, '/v1/recover', { code: b.recovery })).status, 200);
    const br = await loggedIn(env);
    const r = await reverse(br, a.id, gop, 10, 'Asha');
    assert.deepEqual([r.status, r.body.err], [409, 'same']);
    assert.equal(wallet(env, a).deposit, 10);
    audit(env);
  });

  test('the confirm field, the checks of what is sent, 404 none, and an op used for another gift', async () => {
    const env = freshEnv();
    const [a, b, c] = await players(env, 'Asha', 'Bilal', 'Chitra');
    bought(env, a, 20);
    const g1 = await gift(env, a, b, 10);
    const g2 = await gift(env, a, c, 10);
    const br = await loggedIn(env);
    const missing = await br.post('gifts/back', { pid: a.id, gop: g1, amount: 5, reason: 'r', op: newOp() });
    assert.deepEqual([missing.status, missing.body.field, missing.body.msg], [400, 'confirm', "Type the player's name or the first 8 characters of the id."]);
    const sender = await reverse(br, a.id, g1, 5, 'Asha');
    assert.deepEqual([sender.status, sender.body.field, sender.body.msg], [400, 'confirm', "That is not this player's name or the first 8 characters of the id."]);
    for (const [body, field] of [
      [{ pid: 'x', gop: g1, amount: 5 }, 'pid'],
      [{ pid: a.id, gop: 'short', amount: 5 }, 'gop'],
      [{ pid: a.id, gop: g1, amount: 0 }, 'amount'],
      [{ pid: a.id, gop: g1, amount: 1.5 }, 'amount'],
      [{ pid: a.id, gop: g1, amount: 5, reason: '' }, 'reason'],
    ]) {
      const r = await br.post('gifts/back', { reason: 'r', confirm: 'Bilal', op: newOp(), ...body });
      assert.deepEqual([r.status, r.body.field], [400, field], JSON.stringify(body));
    }
    const none = await reverse(br, a.id, 'no_such_gift_0123456789', 5, 'Bilal');
    assert.deepEqual([none.status, none.body.err], [404, 'none']);
    assert.equal((await preview(br, a.id, 'no_such_gift_0123456789')).status, 404);
    const op = newOp();
    assert.equal((await reverse(br, a.id, g1, 5, b.id.slice(0, 8).toUpperCase(), { op })).status, 200, 'the start of the id, any case');
    const clash = await reverse(br, a.id, g2, 5, 'Chitra', { op });
    assert.deepEqual([clash.status, clash.body.err], [409, 'op']);
    assert.deepEqual([wallet(env, b).deposit, wallet(env, c).deposit], [5, 10]);
    assert.equal((await new Browser(env).post('gifts/back', { pid: a.id, gop: g2, amount: 5, reason: 'r', confirm: 'Chitra', op: newOp() })).status, 401);
    audit(env);
    giftsWithinBought(env);
  });
});

describe('GIFT SWITCHES', () => {
  const switches = (b, id, send, receive, op = newOp(), reason = 'asked by the owner') =>
    b.post('user/gift_block', { id, block_send: send, block_receive: receive, reason, op });

  test('on and off; the game refuses what they stop; 409 state, 404 none, 409 moved; each change in the audit log', async () => {
    const env = freshEnv();
    const [a, b, c] = await players(env, 'Asha', 'Bilal', 'Chitra');
    bought(env, a, 30);
    bought(env, c, 30);
    const br = await loggedIn(env);
    const op = newOp();
    const on = await switches(br, a.id, true, false, op);
    assert.deepEqual(on.body, { ok: true, again: false, gift_block: { send: true, receive: false } });
    assert.deepEqual((await switches(br, a.id, true, false, op)).body, { ok: true, again: true, gift_block: { send: true, receive: false } });
    const st = await switches(br, a.id, true, false);
    assert.deepEqual([st.status, st.body.err], [409, 'state']);
    const nosend = await post(env, a, '/v1/gift', { to: b.id, amount: 5, op: 'gift_op_nosend_0123456789' });
    assert.deepEqual([nosend.status, nosend.body.err], [403, 'nosend']);
    assert.equal((await switches(br, b.id, false, true)).status, 200);
    const noget = await post(env, c, '/v1/gift', { to: b.id, amount: 5, op: 'gift_op_noget_01234567890' });
    assert.deepEqual([noget.status, noget.body.err], [404, 'to']);
    assert.deepEqual(q(env, 'SELECT id, gift_block FROM accounts WHERE id IN (?, ?) ORDER BY name', a.id, b.id), [
      { id: a.id, gift_block: 1 },
      { id: b.id, gift_block: 2 },
    ]);
    const off = await switches(br, a.id, false, false);
    assert.deepEqual(off.body.gift_block, { send: false, receive: false });
    assert.equal((await post(env, a, '/v1/gift', { to: c.id, amount: 5, op: 'gift_op_sends_again_0123' })).status, 200);
    assert.deepEqual(
      logRows(env, 'gift_block').map((l) => [l.target, l.detail, l.reason]),
      [
        [a.id, { name: 'Asha', before: 0, after: 1 }, 'asked by the owner'],
        [b.id, { name: 'Bilal', before: 0, after: 2 }, 'asked by the owner'],
        [a.id, { name: 'Asha', before: 1, after: 0 }, 'asked by the owner'],
      ],
    );
    const nobody = await switches(br, 'f'.repeat(32), true, true);
    assert.deepEqual([nobody.status, nobody.body.err], [404, 'none']);
    const c2 = await player(env, 'Chitra2');
    assert.equal((await post(env, c2, '/v1/recover', { code: c.recovery })).status, 200);
    const moved = await switches(br, c.id, true, true);
    assert.deepEqual([moved.status, moved.body.err], [409, 'moved']);
    assert.equal((await br.post('user/block', { id: b.id, reason: 'r', confirm: 'Bilal', op: newOp() })).status, 200);
    assert.deepEqual((await switches(br, b.id, true, true)).body.gift_block, { send: true, receive: true }, 'a blocked account too');
    for (const [body, field] of [
      [{ block_send: 'yes' }, 'block_send'],
      [{ block_receive: 1 }, 'block_receive'],
      [{ reason: '' }, 'reason'],
      [{ id: 'nope' }, 'id'],
    ]) {
      const r = await br.post('user/gift_block', { id: a.id, block_send: true, block_receive: false, reason: 'r', op: newOp(), ...body });
      assert.deepEqual([r.status, r.body.field], [400, field], JSON.stringify(body));
    }
    assert.equal(q1(env, 'SELECT gift_block FROM accounts WHERE id = ?', a.id).gift_block, 0, 'nothing changed by a refused call');
    audit(env);
  });
});
