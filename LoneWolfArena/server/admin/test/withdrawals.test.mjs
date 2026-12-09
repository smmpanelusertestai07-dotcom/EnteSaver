// WITHDRAWALS (SERVER.txt ADMIN PANEL): the list, PAID (an optional note) and REJECT (a reason;
// the coins back to WINNING in the same batch), answered once whoever taps first, the coins of a
// player who moved to a new phone going back to that phone, and what the player reads in /v1/tx.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { MIN, Player, T0, audit, buyCoins, clock, get, give, hello, makeKeys, post, q, q1, wallet } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(20);
});
after(() => clock.restore());

const freshEnv = () => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' });
};

let ips = 0;
// A player with `win` WINNING (and `deposit` DEPOSIT) coins who asks to withdraw `amount` to `upi`
// (after buying the pack `buy` first, when given).
async function requester(env, name, { win = 150, deposit = 0, upi = 'player@okaxis', amount = 100, buy = '' } = {}) {
  const p = new Player(name, { ip: `198.51.100.${++ips % 200}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  give(env, p, deposit, win);
  if (buy) await buyCoins(env, p, buy);
  const r = await post(env, p, '/v1/withdraw', { upi, amount });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return { p, wid: r.body.wid, recovery: h.body.recovery };
}

const answer = (b, wid, action, note, op = newOp()) => b.post('withdrawals/answer', { wid, action, note, op });

describe('the list', () => {
  test('waiting requests oldest first, with the player, the UPI id, the coins, what the player bought and the counts; the others newest first', async () => {
    const env = freshEnv();
    const made = [];
    for (const [i, upi] of ['first@ybl', 'second@okicici', 'third@paytm'].entries()) {
      clock.set(T0 + i * MIN);
      made.push(await requester(env, `W${i + 1}`, { upi, buy: ['', 'p50', 'p10'][i] }));
    }
    const b = await loggedIn(env);
    const r = await b.get('withdrawals');
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.list, made.map(({ p, wid }, i) => ({
      wid, pid: p.id, name: `W${i + 1}`, player: 'open', upi: ['first@ybl', 'second@okicici', 'third@paytm'][i], amount: 100,
      state: 'requested', created: T0 + i * MIN, done_at: 0, note: '', by: '', bought_inr: ['0.00', '50.00', '10.00'][i],
    })));
    assert.equal(r.body.next, null);
    assert.deepEqual(r.body.counts, { requested: { n: 3, coins: 300 }, paid: { n: 0, coins: 0 }, rejected: { n: 0, coins: 0 } });
    await answer(b, made[0].wid, 'paid', 'UTR 1');
    const all = await b.get('withdrawals', { state: 'all' });
    assert.deepEqual(all.body.list.map((x) => [x.wid, x.state]), [[made[2].wid, 'requested'], [made[1].wid, 'requested'], [made[0].wid, 'paid']]);
    assert.deepEqual((await b.get('withdrawals', { state: 'paid' })).body.list.map((x) => x.wid), [made[0].wid]);
    assert.deepEqual((await b.get('withdrawals', { state: 'rejected' })).body.list, []);
    assert.deepEqual((await b.get('withdrawals', { state: 'done' })).body, { ok: false, err: 'bad', field: 'state', msg: 'No such state.' });
  });

  test('50 a page; the cursor goes on exactly where a page ended', async () => {
    const env = freshEnv();
    const { p } = await requester(env, 'MANY');
    // (more requests than one player may make: written straight into the table, for the paging alone)
    for (let i = 0; i < 119; i++) {
      q(env, "INSERT INTO withdrawals (wid, pid, upi, amount, state, created) VALUES (?, ?, 'many@ybl', 100, 'requested', ?)",
        `WD${i.toString(16).toUpperCase().padStart(16, '0')}`, p.id, T0 + (i % 7) * MIN);
    }
    const b = await loggedIn(env);
    const seen = [];
    let after;
    for (let n = 0; n < 5; n++) {
      const r = await b.get('withdrawals', after ? { after } : undefined);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      seen.push(...r.body.list);
      assert.ok(r.body.list.length <= 50);
      after = r.body.next;
      if (!after) break;
    }
    assert.equal(seen.length, 120);
    assert.equal(new Set(seen.map((x) => x.wid)).size, 120, 'no request twice');
    const order = seen.map((x) => [x.created, x.wid]);
    const sorted = [...order].sort((x, y) => x[0] - y[0] || (x[1] < y[1] ? -1 : 1));
    assert.deepEqual(order, sorted, 'oldest first, then by id');
    assert.equal((await b.get('withdrawals', { after: 'nonsense' })).status, 400);
  });
});

describe('PAID and REJECT', () => {
  test('PAID marks it paid with an optional note; no coins move; the player reads the state and the note', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'PAYME');
    const before = wallet(env, p);
    const b = await loggedIn(env);
    clock.add(MIN);
    const r = await answer(b, wid, 'paid', '  UTR 412233445566 ');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'paid', back_to: null });
    assert.deepEqual(q1(env, 'SELECT state, note, by, done_at FROM withdrawals WHERE wid = ?', wid), { state: 'paid', note: 'UTR 412233445566', by: 'owner', done_at: T0 + MIN });
    assert.deepEqual(wallet(env, p), before, 'paying by hand moves no coins');
    const tx = (await get(env, p, '/v1/tx')).body.rows[0];
    assert.deepEqual([tx.kind, tx.reason, tx.withdrawal], ['withdraw', 'Withdrawal to player@okaxis (paid)', { upi: 'player@okaxis', state: 'paid', note: 'UTR 412233445566' }]);
    const [row] = logRows(env, 'withdrawal_paid');
    assert.deepEqual([row.user, row.target, row.reason, row.at], ['owner', wid, 'UTR 412233445566', T0 + MIN]);
    assert.deepEqual(row.detail, {
      player: p.id, name: 'PAYME', upi: 'player@okaxis', amount: 100, state: { before: 'requested', after: 'paid' }, back_to: null, winning: null,
    });
    const without = await requester(env, 'NONOTE');
    assert.equal((await answer(b, without.wid, 'paid')).body.state, 'paid', 'the note may be left out');
    audit(env);
  });

  test('REJECT needs a reason; the coins go back to WINNING in the same batch and the player reads why', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'REJECTME', { win: 150, deposit: 7 });
    assert.deepEqual(wallet(env, p), { coins: 57, win_coins: 50, deposit: 7 });
    const b = await loggedIn(env);
    for (const note of [undefined, '', '   ', 'two\nlines', 'x'.repeat(121)]) {
      const r = await answer(b, wid, 'rejected', note);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', 'reason'], JSON.stringify(note));
    }
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', wid).state, 'requested', 'nothing happened');
    clock.add(2 * MIN);
    const r = await answer(b, wid, 'rejected', 'UPI ID not found');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'rejected', back_to: p.id });
    assert.deepEqual(wallet(env, p), { coins: 157, win_coins: 150, deposit: 7 }, 'back to WINNING, DEPOSIT untouched');
    assert.deepEqual(q(env, "SELECT pid, d, w, ref, bal, note, at FROM ledger WHERE kind = 'withdraw_back'"), [
      { pid: p.id, d: 100, w: 100, ref: wid, bal: 157, note: 'UPI ID not found', at: T0 + 2 * MIN },
    ]);
    const rows = (await get(env, p, '/v1/tx')).body.rows;
    assert.deepEqual(rows.slice(0, 2).map((x) => [x.kind, x.d, x.w, x.reason, x.withdrawal]), [
      ['withdraw_back', 100, 100, 'Withdrawal rejected: UPI ID not found', { upi: 'player@okaxis', state: 'rejected', note: 'UPI ID not found' }],
      ['withdraw', -100, -100, 'Withdrawal to player@okaxis (rejected)', { upi: 'player@okaxis', state: 'rejected', note: 'UPI ID not found' }],
    ]);
    const [row] = logRows(env, 'withdrawal_rejected');
    assert.deepEqual(row.detail, {
      player: p.id, name: 'REJECTME', upi: 'player@okaxis', amount: 100, state: { before: 'requested', after: 'rejected' },
      back_to: p.id, winning: { before: 50, after: 150 },
    });
    assert.equal(row.reason, 'UPI ID not found');
    // the coins are WINNING again: the player may ask again
    assert.equal((await post(env, p, '/v1/withdraw', { upi: 'player@okaxis', amount: 100 })).status, 200);
    audit(env);
  });

  test('a double tap, a retry and a second admin: each request is answered once', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'ONCE');
    const owner = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    const op = newOp();
    const first = await answer(owner, wid, 'rejected', 'wrong UPI', op);
    const again = await answer(owner, wid, 'rejected', 'wrong UPI', op);
    assert.deepEqual([first.body.again, again.body.again, again.body.state], [false, true, 'rejected']);
    const late = await answer(helper, wid, 'paid', 'UTR 9');
    assert.deepEqual([late.status, late.body.err, late.body.state, late.body.by], [409, 'state', 'rejected', 'owner']);
    assert.match(late.body.msg, /answered already \(REJECTED by owner\)/);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'withdraw_back'")[0].n, 1, 'one refund');
    assert.equal(logRows(env, 'withdrawal_rejected').length, 1);
    assert.equal(logRows(env, 'withdrawal_paid').length, 0);
    assert.equal(wallet(env, p).win_coins, 150);
    // the same token sent for another request is refused, not taken as that one's answer
    const other = await requester(env, 'OTHER');
    const misuse = await answer(owner, other.wid, 'rejected', 'wrong UPI', op);
    assert.deepEqual([misuse.status, misuse.body.err], [409, 'op']);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', other.wid).state, 'requested');
    // two admins at the same moment, PAID against REJECT: exactly one wins, the coins follow it; the
    // other is told who answered, and how (in the panel's words)
    const [x, y] = await Promise.all([answer(owner, other.wid, 'paid', 'UTR 7'), answer(helper, other.wid, 'rejected', 'duplicate')]);
    assert.deepEqual([x.status, y.status].sort(), [200, 409]);
    const won = x.status === 200 ? 'paid' : 'rejected';
    assert.equal((x.status === 409 ? x : y).body.msg, `This request was answered already (${won === 'paid' ? 'PAID by owner' : 'REJECTED by helper'}).`);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', other.wid).state, won);
    assert.equal(wallet(env, other.p).win_coins, won === 'rejected' ? 150 : 50);
    audit(env);
  });

  test('a player who moved to a new phone since the request gets the coins back there; with that account gone, only PAID is left', async () => {
    const env = freshEnv();
    const a = await requester(env, 'OLDPHONE', { win: 250 });
    const second = await post(env, a.p, '/v1/withdraw', { upi: 'player@okaxis', amount: 100 });
    assert.equal(second.status, 200);
    const fresh = new Player('NEWPHONE', { ip: '198.51.100.250' });
    await hello(env, fresh);
    const moved = await post(env, fresh, '/v1/recover', { code: a.recovery });
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    assert.deepEqual([wallet(env, a.p), wallet(env, fresh)], [{ coins: 0, win_coins: 0, deposit: 0 }, { coins: 50, win_coins: 50, deposit: 0 }]);
    const b = await loggedIn(env);
    const list = (await b.get('withdrawals')).body.list;
    assert.deepEqual(list.map((x) => [x.name, x.player]), [['OLDPHONE', 'moved'], ['OLDPHONE', 'moved']]);
    const r = await answer(b, a.wid, 'rejected', 'name does not match');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'rejected', back_to: fresh.id });
    assert.deepEqual(wallet(env, fresh), { coins: 150, win_coins: 150, deposit: 0 }, 'on the phone the player uses now');
    assert.deepEqual(wallet(env, a.p), { coins: 0, win_coins: 0, deposit: 0 }, 'not on the closed account');
    const tx = (await get(env, fresh, '/v1/tx')).body.rows[0];
    assert.deepEqual([tx.kind, tx.reason], ['withdraw_back', 'Withdrawal rejected: name does not match']);
    assert.equal(logRows(env, 'withdrawal_rejected')[0].detail.back_to, fresh.id);
    audit(env);
    // the new account is deleted: the second request has nowhere to go back to
    const del = await b.post('user/delete', { id: fresh.id, reason: 'test', confirm: 'NEWPHONE', op: newOp() });
    assert.equal(del.status, 200, JSON.stringify(del.body));
    const gone = await answer(b, second.body.wid, 'rejected', 'too late');
    assert.deepEqual([gone.status, gone.body.err, gone.body.msg], [409, 'gone', "The player's account is gone, so the diamonds cannot go back: mark it PAID if you paid it, or leave it."]);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', second.body.wid).state, 'requested');
    assert.equal((await answer(b, second.body.wid, 'paid', 'paid by hand')).body.state, 'paid');
    audit(env);
  });

  test('bad input is refused before anything changes', async () => {
    const env = freshEnv();
    const { wid } = await requester(env, 'INPUT');
    const b = await loggedIn(env);
    const cases = [
      [{ wid: 'WD123', action: 'paid', op: newOp() }, 'wid'],
      [{ wid: wid.toLowerCase(), action: 'paid', op: newOp() }, 'wid'],
      [{ wid, action: 'done', op: newOp() }, 'action'],
      [{ wid, action: 'paid' }, 'op'],
      [{ wid, action: 'paid', op: 'short' }, 'op'],
      [{ wid, action: 'paid', op: newOp(), note: 'x'.repeat(121) }, 'note'],
      [{ wid, action: 'paid', op: newOp(), note: 7 }, 'note'],
    ];
    for (const [body, field] of cases) {
      const r = await b.post('withdrawals/answer', body);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], JSON.stringify(body));
    }
    const none = await answer(b, 'WD0000000000000000', 'paid');
    assert.deepEqual([none.status, none.body.err], [404, 'none']);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_log WHERE action LIKE ?', 'withdrawal%')[0].n, 0);
  });

  test('a name and a UPI id that look like markup come back as plain data', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'X');
    const evil = '<img src=x onerror=alert(1)>';
    q(env, 'UPDATE accounts SET name = ? WHERE id = ?', evil, p.id);
    q(env, 'UPDATE withdrawals SET upi = ? WHERE wid = ?', '"><script>alert(2)</script>@x', wid);
    const b = await loggedIn(env);
    const r = await b.get('withdrawals');
    assert.equal(r.headers.get('content-type'), 'application/json; charset=utf-8');
    assert.deepEqual([r.body.list[0].name, r.body.list[0].upi], [evil, '"><script>alert(2)</script>@x']);
    await answer(b, wid, 'rejected', '<b>no</b>');
    assert.equal(logRows(env, 'withdrawal_rejected')[0].detail.name, evil);
    assert.equal((await get(env, p, '/v1/tx')).body.rows[0].reason, 'Withdrawal rejected: <b>no</b>');
  });
});
