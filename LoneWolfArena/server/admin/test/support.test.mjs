// SUPPORT in the panel (README.txt SUPPORT; admin/src/support.js, users.js remove): a player's
// tickets go with his account.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { SUPPORT_TABLES } from '../../src/support.js';
import { Player, T0, clock, get, hello, makeKeys, players, post, q } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const fresh = (cfg = {}) => {
  clock.set(T0);
  return adminEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, support: true, ...cfg });
};
const WORDS = 'My coins are not there yet.';
const write = async (env, p, o = {}) => {
  const r = await post(env, p, '/v1/support/send', { topic: 'payment', words: WORDS, ver: 40, device: 'Test phone', ...o });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body.id;
};
const tickets = (env) => q(env, 'SELECT id, pid FROM support_tickets ORDER BY id').map((t) => [t.id, t.pid]);
const talks = (env) => q(env, 'SELECT DISTINCT ticket FROM support_msgs ORDER BY ticket').map((m) => m.ticket);

describe('DELETE of an account', () => {
  const del = (b, p, o = {}) => b.post('user/delete', { id: p.id, reason: 'asked to', confirm: p.id.slice(0, 8), op: newOp(), ...o });
  // the old phone's player writes, then moves to the new one with his recovery code
  const moved = async (env) => {
    const [old, now] = [new Player('Old'), new Player('New')];
    const code = (await hello(env, old)).body.recovery;
    await hello(env, now);
    const id = await write(env, old);
    assert.equal((await post(env, now, '/v1/recover', { code })).status, 200);
    return { old, now, id };
  };

  test('takes his tickets and their words along, in the same step; nobody else\'s', async () => {
    const env = fresh();
    const [a, c] = await players(env, 2);
    await write(env, a);
    const kept = await write(env, c);
    await write(env, a, { topic: 'bug', words: 'Something else is wrong too.' });
    const b = await loggedIn(env);
    assert.equal((await del(b, a, { confirm: 'nobody' })).status, 400);
    assert.equal(tickets(env).length, 3, 'a refused delete takes nothing');
    assert.deepEqual((await del(b, a)).body, { ok: true, again: false, deleted: true });
    assert.deepEqual([tickets(env), talks(env)], [[[kept, c.id]], [kept]]);
  });

  test('also what he wrote on a phone before he moved here with his recovery code', async () => {
    const env = fresh();
    const { now } = await moved(env);
    await write(env, now, { topic: 'account', words: 'I am here with my new phone.' });
    const b = await loggedIn(env);
    assert.equal((await del(b, now)).status, 200);
    assert.deepEqual([tickets(env), talks(env)], [[], []]);
  });

  test('of the account he moved away from: his tickets go on to the one he uses now', async () => {
    const env = fresh();
    const { old, now, id } = await moved(env);
    const b = await loggedIn(env);
    assert.equal((await del(b, old)).status, 200);
    assert.deepEqual([tickets(env), talks(env)], [[[id, now.id]], [id]]);
    assert.deepEqual((await get(env, now, '/v1/support')).body.tickets.map((t) => [t.id, t.state, t.msgs[0].words]), [[id, 'open', WORDS]]);
  });

  test('works before migration 0022 as it did', async () => {
    const env = fresh({ support: false });
    const [a] = await players(env, 1);
    for (const t of SUPPORT_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
    const b = await loggedIn(env);
    assert.deepEqual((await del(b, a)).body, { ok: true, again: false, deleted: true });
  });
});
