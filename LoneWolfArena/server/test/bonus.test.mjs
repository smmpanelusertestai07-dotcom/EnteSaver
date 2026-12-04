// THE WELCOME BONUS (SERVER.txt, WELCOME BONUS; the contract's part E): a new account gets
// signup_bonus DEPOSIT coins in the batch that makes it ('bonus' ledger row, "Welcome bonus"),
// exactly once; an account the server refuses gets nothing.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { NEW_ACCOUNTS_PER_IP } from '../src/config.js';
import { Player, T0, audit, challenge, clock, get, hello, makeEnv, makeKeys, players, post, q, q1, setCfg, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

// the real defaults (signup_bonus 10), no start coins
const realEnv = () => makeEnv({ TEST_MODE: 'false' }, {});
const bonusRows = (env, p) => q(env, "SELECT d, w, ref, bal, note FROM ledger WHERE pid = ? AND kind = 'bonus'", p.id);

test('a new account: 10 DEPOSIT coins with its ledger row and reason; hello says so once', async () => {
  clock.set(T0);
  const env = realEnv();
  const p = new Player('NEW');
  const first = await hello(env, p);
  assert.equal(first.status, 200, JSON.stringify(first.body));
  assert.deepEqual([first.body.fresh, first.body.coins, first.body.win_coins, first.body.bonus, first.body.daily], [true, 10, 0, 10, 0]);
  assert.deepEqual(wallet(env, p), { coins: 10, win_coins: 0, deposit: 10 });
  assert.deepEqual(bonusRows(env, p), [{ d: 10, w: 0, ref: '', bal: 10, note: '' }]);
  const again = await hello(env, p);
  assert.deepEqual([again.body.fresh, again.body.coins, again.body.bonus], [false, 10, 0]);
  assert.equal(bonusRows(env, p).length, 1);
  const t = (await get(env, p, '/v1/tx')).body.rows;
  assert.deepEqual(t.map((r) => [r.kind, r.d, r.w, r.reason]), [['bonus', 10, 0, 'Welcome bonus']]);
  const me = (await get(env, p, '/v1/me')).body;
  assert.deepEqual([me.coins, me.win_coins, me.ledger], [10, 0, [{ d: 10, w: 0, kind: 'bonus', ref: '', at: T0, bal: 10 }]]);
  audit(env);
});

test('in test mode: the start coins, then the bonus on top (two rows, in that order)', async () => {
  clock.set(T0);
  const env = makeEnv({}, {});
  const [p] = await players(env, 1, 'T');
  assert.deepEqual(wallet(env, p), { coins: 210, win_coins: 0, deposit: 210 });
  assert.deepEqual(q(env, 'SELECT kind, d, bal FROM ledger WHERE pid = ? ORDER BY n', p.id), [
    { kind: 'start', d: 200, bal: 200 },
    { kind: 'bonus', d: 10, bal: 210 },
  ]);
  audit(env);
});

test('the same new key saying hello twice at once: one account, one bonus', async () => {
  for (let round = 0; round < 4; round++) {
    clock.set(T0);
    const env = realEnv();
    const p = new Player('TWICE');
    const out = await Promise.all([hello(env, p), hello(env, p)]);
    assert.deepEqual(out.map((r) => r.status), [200, 200]);
    assert.deepEqual(out.map((r) => r.body.bonus).sort(), [0, 10], 'only the call that made the account says bonus');
    assert.deepEqual([wallet(env, p).coins, bonusRows(env, p).length, q1(env, 'SELECT COUNT(*) AS n FROM accounts').n], [10, 1, 1]);
    audit(env);
  }
});

test('no account, no bonus: server_full, the IP limit; signup_bonus 0 turns it off; a change counts for new accounts only', async () => {
  clock.set(T0);
  const env = realEnv();
  setCfg(env, 'max_accounts', 1);
  const [a] = await players(env, 1, 'F');
  const full = await hello(env, new Player('F2', { ip: '198.51.100.2' }));
  assert.deepEqual([full.status, full.body.err], [403, 'server_full']);
  setCfg(env, 'max_accounts', 100);
  for (let i = 0; i < NEW_ACCOUNTS_PER_IP; i++) assert.equal((await hello(env, new Player(`I${i}`, { ip: '203.0.113.50' }))).status, 200);
  const limited = await hello(env, new Player('IX', { ip: '203.0.113.50' }));
  assert.deepEqual([limited.status, limited.body.err], [429, 'accounts']);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'bonus'").n, 1 + NEW_ACCOUNTS_PER_IP);
  setCfg(env, 'signup_bonus', 0);
  const none = await hello(env, new Player('Z0', { ip: '203.0.113.60' }));
  assert.deepEqual([none.body.coins, none.body.bonus], [0, 0]);
  setCfg(env, 'signup_bonus', 25);
  const more = await hello(env, new Player('Z1', { ip: '203.0.113.60' }));
  assert.deepEqual([more.body.coins, more.body.bonus], [25, 25]);
  assert.equal(wallet(env, a).coins, 10, 'an old account keeps what it got');
  assert.equal((await hello(env, a)).body.bonus, 0);
  audit(env);
});

test('the bonus is DEPOSIT: it pays an entry fee, it is never withdrawable; a recovery moves it, never repeats it', async () => {
  clock.set(T0);
  const env = realEnv();
  const [a, b, c] = await players(env, 3, 'U');
  const tid = await challenge(env, a, [b], { fee: 10 });
  assert.deepEqual([wallet(env, b), q1(env, 'SELECT win_amt FROM entries WHERE tid = ? AND pid = ?', tid, b.id).win_amt], [{ coins: 0, win_coins: 0, deposit: 0 }, 0]);
  const w = await post(env, c, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
  assert.deepEqual([w.status, w.body.err], [402, 'coins']);
  const old = new Player('U4', { ip: '198.51.100.44' });
  const code = (await hello(env, old)).body.recovery;
  assert.deepEqual((await post(env, c, '/v1/recover', { code })).body.coins, 20);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'bonus'").n, 4);
  audit(env);
});
