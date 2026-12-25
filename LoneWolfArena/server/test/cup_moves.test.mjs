// A CUP AND THE REST OF A PLAYER'S ACCOUNT: RESTORE COINS waits while the old account is checked in to a cup (nobody could
// play that place any more, and its entry would be lost), and TRANSACTIONS names the cup of a fee, a refund and a prize.
// Both also on a database from before the cups.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MIN, clock, coins, get, give, makeEnv, players, post, q1, wallet } from './helpers.mjs';
import { byId, cupWorld } from './cup_kit.mjs';

const codeOf = async (env, p) => (await post(env, p, '/v1/recovery/new', {})).body.recovery;
const recover = async (env, p, code) => {
  const { status, body } = await post(env, p, '/v1/recover', { code });
  return status === 200 ? 200 : [status, body.err, body.mine];
};
const reasons = async (env, p) => (await get(env, p, '/v1/tx')).body.rows.filter((r) => ['fee', 'refund', 'prize'].includes(r.kind)).map((r) => r.reason);

test('RESTORE COINS answers "busy" while the old account is checked in to a cup that is not over, and moves nothing', async () => {
  clock.set();
  const w = cupWorld();
  const [a, b, c, to] = await players(w.env, 4);
  for (const p of [a, b, c]) give(w.env, p, 20, 0);
  const by = byId([a, b, c]);
  const cid = w.make({ entry: 10, start: Date.now() + 60 * MIN });
  await w.join(cid, a, b, c);
  const code = await codeOf(w.env, a);

  // (a place that is not checked in stops nothing: c moves, and his entry comes back to where his coins are)
  const [there] = await players(w.env, 1);
  assert.equal(await recover(w.env, there, await codeOf(w.env, c)), 200);
  assert.equal(coins(w.env, there), 10);

  clock.set(w.cup(cid).start - 14 * MIN);
  await w.check(cid, a, b);
  const had = [a, to].map((p) => wallet(w.env, p));
  const busy = async (state) => {
    assert.equal(w.cup(cid).state, state);
    assert.deepEqual(await recover(w.env, to, code), [409, 'busy', undefined], state);
    assert.deepEqual([a, to].map((p) => wallet(w.env, p)), had, state);
  };
  await busy('open');
  clock.set(w.cup(cid).start - 4 * MIN);
  await w.push(cid);
  await busy('set');
  assert.equal(coins(w.env, there), 20, 'the one who was not there has his entry back');
  clock.set(w.cup(cid).start);
  await w.push(cid);
  await busy('run');

  // (the check-in comes between the look and the batch: the batch sees it)
  w.env.DB.db.prepare('UPDATE cup_players SET checked = 0 WHERE cid = ? AND pid = ?').run(cid, a.id);
  const batch = w.env.DB.batch;
  w.env.DB.batch = function (list) {
    w.env.DB.batch = batch;
    w.env.DB.db.prepare('UPDATE cup_players SET checked = 1 WHERE cid = ? AND pid = ?').run(cid, a.id);
    return batch.call(this, list);
  };
  await busy('run');
  w.env.DB.batch = batch;

  // once the places stand he may, and the prize finds him
  w.person = false;
  await w.play(w.games(cid)[0].gid, by, { winner: a });
  assert.equal(w.cup(cid).state, 'done');
  assert.equal(await recover(w.env, to, code), 200);
  await w.pay(cid);
  assert.deepEqual([coins(w.env, a), coins(w.env, to)], [0, had[0].coins + 18]);
  assert.deepEqual(await reasons(w.env, to), ['Prize won: NIGHT CUP']);
  w.sound();
});

test('a player who left the cup, or whose cup was called off, may restore at once', async () => {
  clock.set();
  const w = cupWorld();
  const [a, b, to, other] = await players(w.env, 4);
  for (const p of [a, b]) give(w.env, p, 20, 0);
  const cid = w.make({ entry: 10, start: Date.now() + 12 * MIN });
  await w.join(cid, a, b);
  const codes = [await codeOf(w.env, a), await codeOf(w.env, b)];
  assert.deepEqual(await recover(w.env, to, codes[0]), [409, 'busy', undefined]);
  assert.equal((await w.do(a, cid, 'leave')).status, 200);
  assert.equal(await recover(w.env, to, codes[0]), 200);
  assert.equal(await w.owner(cid, 'off'), true);
  assert.equal(await recover(w.env, other, codes[1]), 200);
  assert.deepEqual([to, other].map((p) => coins(w.env, p)), [20, 20]);
  w.sound();
});

test('TRANSACTIONS names the cup of an entry fee and of its refund, and a room of the same time by its own name', async () => {
  clock.set();
  const w = cupWorld();
  const [a] = await players(w.env, 1);
  give(w.env, a, 30, 0);
  const cid = w.make({ name: 'EVENING CUP', entry: 10 });
  await w.join(cid, a);
  assert.deepEqual(await reasons(w.env, a), ['Entry fee: EVENING CUP']);
  assert.equal((await w.do(a, cid, 'leave')).status, 200);
  assert.deepEqual(await reasons(w.env, a), ['Refund: EVENING CUP', 'Entry fee: EVENING CUP']);
  const [b] = await players(w.env, 1);
  give(w.env, b, 20, 0);
  const room = (await post(w.env, b, '/v1/t/create', { code: '123456', name: 'MY ROOM', size: 1, fee: 10, rules: '', public: true, pw: false })).body.tid;
  assert.equal((await post(w.env, a, `/v1/t/${room}/join`, {})).status, 200);
  assert.equal((await reasons(w.env, a))[0], 'Entry fee: MY ROOM');
});

test('a database from before the cups: both work as they did', async () => {
  clock.set();
  const env = makeEnv({ TEST_MODE: 'false' }, { signup_bonus: 0 });
  const [a, b, to] = await players(env, 3);
  for (const p of [a, b]) give(env, p, 20, 0);
  for (const t of ['cup_book', 'cup_games', 'cup_players', 'cups']) env.DB.db.exec(`DROP TABLE ${t}`);
  const room = (await post(env, b, '/v1/t/create', { code: '123456', name: 'OLD ROOM', size: 1, fee: 10, rules: '', public: true, pw: false })).body.tid;
  assert.equal((await post(env, a, `/v1/t/${room}/join`, {})).status, 200);
  assert.deepEqual(await reasons(env, a), ['Entry fee: OLD ROOM']);
  const code = await codeOf(env, a);
  assert.deepEqual(await recover(env, to, code), [409, 'busy', undefined]);
  assert.equal((await post(env, a, `/v1/t/${room}/leave`, {})).status, 200);
  assert.equal(await recover(env, to, code), 200);
  assert.equal(coins(env, to), 20);
  assert.equal(q1(env, 'SELECT closed FROM accounts WHERE id = ?', a.id).closed, 1);
});
