// THE WELCOME BONUS (SERVER.txt, WELCOME BONUS; the contract's part E): a new account gets
// signup_bonus DEPOSIT coins in the batch that makes it ('bonus' ledger row, "Welcome bonus"),
// exactly once; an account the server refuses gets nothing. ONE WELCOME BONUS PER PLAYER (the
// owner's rule, 5 Dec 2026): RESTORE COINS (POST /v1/recover) from an old account that ever had a
// welcome bonus takes the caller's own bonus back, from DEPOSIT only, once; it waits while the
// caller is in a live challenge (409 "busy" {mine: true}), so no fee held there escapes it.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { NEW_ACCOUNTS_PER_IP, OPEN_MAX } from '../src/config.js';
import { MIN, Player, T0, audit, challenge, clock, get, give, hello, makeEnv, makeKeys, players, post, q, q1, setCfg, startWith, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(80);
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

test('the bonus is DEPOSIT: it pays an entry fee, it is never withdrawable; a recovery moves it, never repeats it (one per player)', async () => {
  clock.set(T0);
  const env = realEnv();
  const [a, b, c] = await players(env, 3, 'U');
  const tid = await challenge(env, a, [b], { fee: 10 });
  assert.deepEqual([wallet(env, b), q1(env, 'SELECT win_amt FROM entries WHERE tid = ? AND pid = ?', tid, b.id).win_amt], [{ coins: 0, win_coins: 0, deposit: 0 }, 0]);
  const w = await post(env, c, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
  assert.deepEqual([w.status, w.body.err, w.body.need, w.body.bought], [402, 'buy', 10, 0], "the bonus is no purchase (the owner's withdraw rule)");
  setCfg(env, 'withdraw_min_bought', 0); // without that rule it is still not withdrawable
  const w0 = await post(env, c, '/v1/withdraw', { upi: 'me@ybl', amount: 100 });
  assert.deepEqual([w0.status, w0.body.err], [402, 'coins']);
  const old = new Player('U4', { ip: '198.51.100.44' });
  const code = (await hello(env, old)).body.recovery;
  assert.deepEqual((await post(env, c, '/v1/recover', { code })).body.coins, 10, "the old account's bonus moved; c's own went back");
  assert.deepEqual(q(env, "SELECT d FROM ledger WHERE kind = 'bonus' ORDER BY n").map((r) => r.d), [10, 10, 10, 10, -10], 'four given (none for the recovery), one taken back');
  audit(env);
});

// ONE WELCOME BONUS PER PLAYER. Each player has its own IP (20 new accounts an IP a day) and
// keeps its recovery code.
let ips = 0;
async function join(env, name) {
  const p = new Player(name, { ip: `203.0.113.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.code = h.body.recovery;
  return p;
}
const recover = (env, p, from) => post(env, p, '/v1/recover', { code: from.code });
// a player's ledger, oldest first; its coin history (/v1/tx), newest first
const rows = (env, p) => q(env, 'SELECT d, w, kind, ref, bal, note FROM ledger WHERE pid = ? ORDER BY n', p.id);
const tx = async (env, p) => (await get(env, p, '/v1/tx')).body.rows.map((r) => [r.kind, r.d, r.w, r.ref, r.reason]);
const takeBacks = (env) => q(env, "SELECT pid, d, ref FROM ledger WHERE kind = 'bonus' AND d < 0 ORDER BY n");
const BACK = 'Welcome bonus taken back (one per player)';
// A paid room of host's that p joins and loses (both say the host's team won): p's fee is spent.
async function lose(env, host, p, fee) {
  const tid = await challenge(env, host, [p], { fee });
  await startWith(env, host, tid, [[host, 0], [p, 1]]);
  await post(env, host, `/v1/t/${tid}/result`, { win_team: 0 });
  assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 })).body.settled, true);
  return tid;
}
// a gift of welcome bonus coins: refused (only coins an account bought can be sent)
async function unsent(env, from, to, amount, op) {
  const r = await post(env, from, '/v1/gift', { to: to.id, amount, op });
  assert.deepEqual([r.status, r.body.err, r.body.sendable], [402, 'bought', 0]);
}
const MOVED_IN = 'Coins moved from your old phone';
const bonusRow = { d: 10, w: 0, kind: 'bonus', ref: '', bal: 10, note: '' };

describe('ONE WELCOME BONUS PER PLAYER: RESTORE COINS gives the caller\'s own welcome bonus back', () => {
  test('a) both accounts had the welcome bonus: the old coins move, the caller\'s own 10 go back (10 + 10 -> 10)', async () => {
    clock.set(T0);
    const env = realEnv();
    const old = await join(env, 'OLDPHONE');
    const p = await join(env, 'NEWPHONE');
    clock.add(MIN);
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 10, 0, 10], 'the answer says what went back');
    assert.deepEqual([wallet(env, p), wallet(env, old)], [{ coins: 10, win_coins: 0, deposit: 10 }, { coins: 0, win_coins: 0, deposit: 0 }]);
    assert.deepEqual(rows(env, p), [
      bonusRow,
      { d: 10, w: 0, kind: 'recover_in', ref: old.id, bal: 20, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: old.id, bal: 10, note: 'one per player' },
    ]);
    assert.deepEqual(rows(env, old), [bonusRow, { d: -10, w: 0, kind: 'recover_out', ref: p.id, bal: 0, note: '' }]);
    assert.deepEqual(await tx(env, p), [
      ['bonus', -10, 0, old.id, BACK],
      ['recover_in', 10, 0, old.id, MOVED_IN],
      ['bonus', 10, 0, '', 'Welcome bonus'],
    ]);
    const me = (await get(env, p, '/v1/me')).body;
    assert.deepEqual([me.coins, me.win_coins, me.ledger[0]], [10, 0, { d: -10, w: 0, kind: 'bonus', ref: old.id, at: T0 + MIN, bal: 10 }]);
    assert.deepEqual(audit(env), { made: 10, balances: 10, escrow: 0 }, 'one welcome bonus left in the game');
  });

  test('c) the old account never had a welcome bonus (made while signup_bonus was 0; an admin ADD is none): nothing is taken', async () => {
    clock.set(T0);
    const env = realEnv();
    setCfg(env, 'signup_bonus', 0);
    const plain = await join(env, 'NOBONUS');
    give(env, plain, 15, 5);
    setCfg(env, 'signup_bonus', 10);
    const withBonus = await join(env, 'HADONE');
    const [p, other] = [await join(env, 'CALLER'), await join(env, 'CONTROL')];
    const r = await recover(env, p, plain);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 30, 5, 0], 'its own 10 + the 20 moved');
    assert.deepEqual(wallet(env, p), { coins: 30, win_coins: 5, deposit: 25 });
    assert.deepEqual(rows(env, p), [bonusRow, { d: 20, w: 5, kind: 'recover_in', ref: plain.id, bal: 30, note: '' }]);
    assert.deepEqual(await tx(env, p), [
      ['recover_in', 20, 5, plain.id, MOVED_IN],
      ['bonus', 10, 0, '', 'Welcome bonus'],
    ]);
    // (the same server takes it back where the old account had one)
    assert.deepEqual((await recover(env, other, withBonus)).body.coins, 10);
    assert.deepEqual(takeBacks(env), [{ pid: other.id, d: -10, ref: withBonus.id }]);
    audit(env);
  });

  test('d) the caller spent part of its bonus: only the DEPOSIT it holds after the move goes, the rest at a later recovery; WINNING never changes', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old, old2, p, friend] = [await join(env, 'SPENT'), await join(env, 'SECOND'), await join(env, 'CALLER'), await join(env, 'FRIEND')];
    await unsent(env, old, friend, 10, 'bonus_gift_op_1_0123456789'); // (a gift of it is refused)
    await lose(env, friend, old, 10); // the old account spent its bonus ...
    give(env, old, 0, 30); // ... and holds only WINNING coins
    await unsent(env, p, friend, 5, 'bonus_gift_op_2_0123456789');
    const tid = await lose(env, friend, p, 5); // the caller spent 5 of its 10
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 30, 30, 5], 'DEPOSIT 5 after the move: 5 go back, the 30 WINNING stay');
    assert.deepEqual(wallet(env, p), { coins: 30, win_coins: 30, deposit: 0 });
    assert.deepEqual(rows(env, p), [
      bonusRow,
      { d: -5, w: 0, kind: 'fee', ref: tid, bal: 5, note: '' },
      { d: 30, w: 30, kind: 'recover_in', ref: old.id, bal: 35, note: '' },
      { d: -5, w: 0, kind: 'bonus', ref: old.id, bal: 30, note: 'one per player' },
    ]);
    assert.deepEqual((await tx(env, p))[0], ['bonus', -5, 0, old.id, BACK]);
    audit(env);
    // the 5 left of its bonus go at the next recovery from an account that had one; never more
    clock.add(MIN);
    const r2 = await recover(env, p, old2);
    assert.deepEqual([r2.status, r2.body.coins, r2.body.win_coins, r2.body.bonus_back], [200, 35, 30, 5]);
    assert.deepEqual(rows(env, p).slice(4), [
      { d: 10, w: 0, kind: 'recover_in', ref: old2.id, bal: 40, note: '' },
      { d: -5, w: 0, kind: 'bonus', ref: old2.id, bal: 35, note: 'one per player' },
    ]);
    assert.equal(q1(env, "SELECT SUM(d) AS s FROM ledger WHERE pid = ? AND kind = 'bonus'", p.id).s, 0, 'its 10 went back, not one coin more');
    assert.deepEqual(wallet(env, p), { coins: 35, win_coins: 30, deposit: 5 });
    audit(env);
  });

  test('e) a second recovery into the same caller takes nothing more', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old1, old2, p] = [await join(env, 'FIRST'), await join(env, 'SECOND'), await join(env, 'CALLER')];
    assert.deepEqual((await recover(env, p, old1)).body.coins, 10);
    clock.add(MIN);
    const r = await recover(env, p, old2);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 20, 0, 0]);
    assert.deepEqual(rows(env, p), [
      bonusRow,
      { d: 10, w: 0, kind: 'recover_in', ref: old1.id, bal: 20, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: old1.id, bal: 10, note: 'one per player' },
      { d: 10, w: 0, kind: 'recover_in', ref: old2.id, bal: 20, note: '' },
    ]);
    assert.deepEqual((await tx(env, p)).slice(0, 2), [['recover_in', 10, 0, old2.id, MOVED_IN], ['bonus', -10, 0, old1.id, BACK]]);
    assert.deepEqual(takeBacks(env), [{ pid: p.id, d: -10, ref: old1.id }]);
    audit(env);
  });

  test('f) a chain: B restored A (B\'s bonus went back), then C restores B: C\'s bonus goes back, once', async () => {
    clock.set(T0);
    const env = realEnv();
    const [a, b, c] = [await join(env, 'A'), await join(env, 'B'), await join(env, 'C')];
    assert.deepEqual((await recover(env, b, a)).body.coins, 10);
    clock.add(MIN);
    const r = await recover(env, c, b);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 10, 0, 10]);
    assert.deepEqual(rows(env, b), [
      bonusRow,
      { d: 10, w: 0, kind: 'recover_in', ref: a.id, bal: 20, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: a.id, bal: 10, note: 'one per player' },
      { d: -10, w: 0, kind: 'recover_out', ref: c.id, bal: 0, note: '' },
    ]);
    assert.deepEqual(rows(env, c), [
      bonusRow,
      { d: 10, w: 0, kind: 'recover_in', ref: b.id, bal: 20, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: b.id, bal: 10, note: 'one per player' },
    ]);
    assert.deepEqual((await tx(env, c)).slice(0, 2), [['bonus', -10, 0, b.id, BACK], ['recover_in', 10, 0, b.id, MOVED_IN]]);
    assert.deepEqual(takeBacks(env), [{ pid: b.id, d: -10, ref: a.id }, { pid: c.id, d: -10, ref: b.id }]);
    assert.deepEqual(audit(env), { made: 10, balances: 10, escrow: 0 }, 'three accounts, one welcome bonus');
  });

  test('g) a caller that never had a welcome bonus of its own: nothing is taken', async () => {
    clock.set(T0);
    const env = realEnv();
    setCfg(env, 'signup_bonus', 0);
    const p = await join(env, 'NOBONUS');
    give(env, p, 7);
    setCfg(env, 'signup_bonus', 10);
    const [old, old2, other] = [await join(env, 'OLD'), await join(env, 'OLD2'), await join(env, 'CONTROL')];
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 17, 0, 0], "the old account's bonus is the one it keeps");
    assert.deepEqual(rows(env, p), [
      { d: 7, w: 0, kind: 'admin', ref: '', bal: 7, note: 'test' },
      { d: 10, w: 0, kind: 'recover_in', ref: old.id, bal: 17, note: '' },
    ]);
    assert.deepEqual(await tx(env, p), [['recover_in', 10, 0, old.id, MOVED_IN], ['admin', 7, 0, '', 'Added by admin: test']]);
    // (a caller with a bonus of its own gives it back)
    assert.deepEqual((await recover(env, other, old2)).body.coins, 10);
    assert.deepEqual(takeBacks(env), [{ pid: other.id, d: -10, ref: old2.id }]);
    audit(env);
  });

  test('h) the refused recoveries (409 self, 409 busy, 404 code, a used code, a lost race) take nothing', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old, p, x] = [await join(env, 'OLD'), await join(env, 'CALLER'), await join(env, 'LATE')];
    const refused = async (who, from, want) => {
      const r = await recover(env, who, from);
      assert.deepEqual([r.status, r.body.err, r.body.mine], [...want, undefined], "(only the caller's own challenge says mine)");
    };
    await refused(p, p, [409, 'self']);
    const tid = await challenge(env, old, [], { fee: 5 });
    await refused(p, old, [409, 'busy']);
    await refused(p, { code: 'ABCD-EFGH-JKLM' }, [404, 'code']);
    assert.deepEqual([takeBacks(env), wallet(env, p).coins], [[], 10]);
    assert.equal((await post(env, old, `/v1/t/${tid}/cancel`)).status, 200);
    assert.deepEqual((await recover(env, p, old)).body.coins, 10, 'now it moves, and the bonus goes back once');
    await refused(x, old, [404, 'code']);
    await refused(p, old, [404, 'code']);
    assert.deepEqual(takeBacks(env), [{ pid: p.id, d: -10, ref: old.id }]);
    assert.deepEqual([wallet(env, p).coins, wallet(env, x).coins], [10, 10]);
    assert.deepEqual(await tx(env, x), [['bonus', 10, 0, '', 'Welcome bonus']]);
    audit(env);
    // two phones send one code at once: one moves the coins and gives its own bonus back; the
    // other is refused and keeps its bonus
    for (let round = 0; round < 4; round++) {
      clock.set(T0);
      const e = realEnv();
      const [o, b, c] = [await join(e, 'O'), await join(e, 'B'), await join(e, 'C')];
      const out = await Promise.all([b, c].map((who) => recover(e, who, o)));
      assert.deepEqual(out.map((r) => r.status).sort(), [200, 404]);
      const won = out[0].status === 200 ? b : c;
      const lost = won === b ? c : b;
      assert.deepEqual(takeBacks(e), [{ pid: won.id, d: -10, ref: o.id }]);
      assert.deepEqual([wallet(e, won).coins, wallet(e, lost).coins], [10, 10]);
      assert.deepEqual(rows(e, lost), [bonusRow]);
      audit(e);
    }
  });
  // The take-back comes from the DEPOSIT the caller holds: a fee held by a live challenge is not
  // in it. So the caller may not be in one either (409 "busy" {mine: true}): else a player could
  // park the DEPOSIT in a room, restore, and leave the room with all of it back.
  test('i) the caller\'s DEPOSIT parked in a room cannot keep the bonus: RESTORE COINS waits (409 "busy", mine) and moves nothing; out of the room: 10 + 10 -> 10', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old, p, host] = [await join(env, 'OLDPHONE'), await join(env, 'NEWPHONE'), await join(env, 'HOST')];
    // the old phone's 10 cannot go to the new one as a gift; the new one's own 10 DEPOSIT pay a fee of 10
    await unsent(env, old, p, 10, 'park_gift_op_0123456789');
    const tid = await challenge(env, host, [p], { fee: 10 });
    assert.deepEqual([wallet(env, p), wallet(env, old)], [{ coins: 0, win_coins: 0, deposit: 0 }, { coins: 10, win_coins: 0, deposit: 10 }]);
    const busy = await recover(env, p, old);
    assert.deepEqual([busy.status, busy.body.err, busy.body.mine], [409, 'busy', true]);
    // nothing moved or taken; the old account and its code are as they were
    assert.deepEqual(q1(env, 'SELECT closed, moved_to FROM accounts WHERE id = ?', old.id), { closed: 0, moved_to: '' });
    assert.deepEqual([rows(env, p).map((x) => x.kind), takeBacks(env)], [['bonus', 'fee'], []]);
    audit(env);
    // out of the room (its fee back), the same code: the caller's own bonus goes back
    assert.equal((await post(env, p, `/v1/t/${tid}/leave`)).body.coins, 10);
    clock.add(MIN);
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 10, 0, 10]);
    assert.deepEqual(rows(env, p), [
      bonusRow,
      { d: -10, w: 0, kind: 'fee', ref: tid, bal: 0, note: '' },
      { d: 10, w: 0, kind: 'refund', ref: tid, bal: 10, note: '' },
      { d: 10, w: 0, kind: 'recover_in', ref: old.id, bal: 20, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: old.id, bal: 10, note: 'one per player' },
    ]);
    assert.deepEqual((await tx(env, p))[0], ['bonus', -10, 0, old.id, BACK]);
    assert.deepEqual(audit(env), { made: 20, balances: 20, escrow: 0 }, 'two welcome bonuses left: the host\'s and one of this player\'s');
  });

  test('j) the same restore, the same result whatever the timing: a room of the caller\'s that timed out is settled first (its fee back), then the bonus goes back', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old, p, host, friend] = [await join(env, 'LOST'), await join(env, 'NEWPHONE'), await join(env, 'HOST'), await join(env, 'FRIEND')];
    // a lost phone that holds its bonus (a gift of it is refused) and 40 WINNING
    await unsent(env, old, friend, 10, 'lost_gift_op_0123456789');
    give(env, old, 0, 40);
    const tid = await challenge(env, host, [p], { fee: 10 });
    const busy = await recover(env, p, old);
    assert.deepEqual([busy.status, busy.body.err, busy.body.mine], [409, 'busy', true]);
    // nobody leaves; the room times out and no sweep has run yet: the restore settles it first
    clock.add(OPEN_MAX);
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 50, 40, 10], 'as when restored outside a room');
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'refunded');
    assert.deepEqual(wallet(env, p), { coins: 50, win_coins: 40, deposit: 10 });
    assert.deepEqual(rows(env, p).slice(1), [
      { d: -10, w: 0, kind: 'fee', ref: tid, bal: 0, note: '' },
      { d: 10, w: 0, kind: 'refund', ref: tid, bal: 10, note: '' },
      { d: 50, w: 40, kind: 'recover_in', ref: old.id, bal: 60, note: '' },
      { d: -10, w: 0, kind: 'bonus', ref: old.id, bal: 50, note: 'one per player' },
    ]);
    audit(env);
  });

  test('k) a started match holds the caller\'s fee: busy until it is decided, then the bonus goes back', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old, p, host] = [await join(env, 'OLDPHONE'), await join(env, 'NEWPHONE'), await join(env, 'HOST')];
    const tid = await challenge(env, host, [p], { fee: 10 });
    await startWith(env, host, tid, [[host, 0], [p, 1]]);
    const busy = await recover(env, p, old);
    assert.deepEqual([busy.status, busy.body.err, busy.body.mine], [409, 'busy', true]);
    assert.deepEqual([takeBacks(env), q1(env, 'SELECT closed FROM accounts WHERE id = ?', old.id).closed], [[], 0]);
    // a draw: every fee back
    assert.equal((await post(env, host, `/v1/t/${tid}/result`, { win_team: -1 })).status, 200);
    assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: -1 })).body.settled, true);
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.win_coins, r.body.bonus_back], [200, 10, 0, 10]);
    assert.deepEqual(takeBacks(env), [{ pid: p.id, d: -10, ref: old.id }]);
    audit(env);
  });

  test('l) a join that lands between the restore\'s checks and its batch is caught by the batch: 409 "busy" (mine), nothing moved', async () => {
    clock.set(T0);
    const env = realEnv();
    const [old, p, host] = [await join(env, 'OLDPHONE'), await join(env, 'NEWPHONE'), await join(env, 'HOST')];
    await unsent(env, old, p, 10, 'race_gift_op_0123456789');
    const tid = await challenge(env, host, [], { fee: 10 });
    // the caller's own join runs just before the restore's batch (two calls of one phone at once)
    const realBatch = env.DB.batch;
    let armed = true;
    let joined = null;
    env.DB.batch = async (list) => {
      if (armed && list.some((st) => st.sql.includes("'recover_in'"))) {
        armed = false;
        joined = await post(env, p, `/v1/t/${tid}/join`);
      }
      return realBatch.call(env.DB, list);
    };
    let raced;
    try {
      raced = await recover(env, p, old);
    } finally {
      env.DB.batch = realBatch;
    }
    assert.deepEqual([joined.status, joined.body.coins], [200, 0], 'the join went first');
    assert.deepEqual([raced.status, raced.body.err, raced.body.mine], [409, 'busy', true]);
    assert.deepEqual(q1(env, 'SELECT closed, moved_to FROM accounts WHERE id = ?', old.id), { closed: 0, moved_to: '' });
    assert.deepEqual([rows(env, p).map((x) => x.kind), takeBacks(env)], [['bonus', 'fee'], []]);
    audit(env);
    // once out of the room the restore goes through, and the bonus goes back once
    assert.equal((await post(env, p, `/v1/t/${tid}/leave`)).body.coins, 10);
    const r = await recover(env, p, old);
    assert.deepEqual([r.status, r.body.coins, r.body.bonus_back], [200, 10, 10]);
    assert.deepEqual(takeBacks(env), [{ pid: p.id, d: -10, ref: old.id }]);
    audit(env);
  });
});
