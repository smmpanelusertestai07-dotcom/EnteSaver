// NO REQUEST WAITS FOR GOOD (design/MONEY_AUTO.txt W2-W4, W6; SERVER.txt WITHDRAW): for a request made
// while the Worker variable WITHDRAW_AUTO_RETURN is "true", the cron returns it when nobody answered it
// (WITHDRAW_WAIT after it was made; after the owner's claim, no sooner than CLAIM_WAIT after it), its
// player cancels it while the owner has not claimed it, and the owner pays it only after his CLAIM;
// the same op answers the request it made, and of the owner's answer, the cron's return, the
// player's cancel and the owner's claim only the first changes a request. A request made while the
// variable is off (the default) waits for the owner, as before. The returned diamonds go to the
// account the player uses now. Every test that moves coins ends with audit().
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { HOME as ADMIN_HOME } from '../admin/src/db.js';
import { adminEnv, loggedIn, newOp } from '../admin/test/helpers.mjs';
import { CLAIM_WAIT, WITHDRAWS_PER_DAY, WITHDRAW_SWEEP_N, WITHDRAW_WAIT } from '../src/config.js';
import { DUE_ROOMS_SQL } from '../src/settle.js';
import { istTime } from '../src/util.js';
import { BACK_NOTES, HOME, WITHDRAW_NOTE, sweepWithdrawals } from '../src/withdraw.js';
import { MIN, Player, SEC, T0, audit, clock, get, give, hello, makeEnv, makeKeys, post, postOfMany, q, q1, setCfg, sweep, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const UPI = 'player@ybl';
// the Worker variables of these tests: the automatic return on (the admin panel has CLAIM)
const AUTO = { TEST_MODE: 'false', WITHDRAW_AUTO_RETURN: 'true' };
const freshEnv = () => makeEnv(AUTO);
const ownerEnv = () => adminEnv(AUTO);
const CLAIM = (owner, w) => owner.post('withdrawals/claim', { wid: w.wid, op: newOp() });

let ips = 0;
// A player with `win` diamonds (WINNING coins); p.recovery: the account's code for RESTORE COINS.
async function player(env, name, win = 300) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  p.recovery = h.body.recovery;
  if (win) give(env, p, 0, win);
  return p;
}

// A request of 100 diamonds to UPI (body: other fields); its answer's body.
async function ask(env, p, body = {}) {
  const r = await post(env, p, '/v1/withdraw', { upi: UPI, amount: 100, ...body });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body;
}

const cancel = (env, p, wid) => post(env, p, '/v1/withdraw/cancel', { wid });
const request = (env, wid) => q1(env, 'SELECT state, note, by, done_at, claimed_at FROM withdrawals WHERE wid = ?', wid);
const backRows = (env, wid) => q(env, "SELECT pid, d, w, note FROM ledger WHERE kind = 'withdraw_back' AND ref = ?", wid);
const run = (env, sql, ...a) => env.DB.db.prepare(sql).run(...a);
// The heart of the admin panel's CLAIM (admin/src/withdrawals.js claim, tested through its API in
// admin/test/withdrawals.test.mjs): a change on state 'requested' and claimed_at 0. Here it only
// sets up what the cancel and the cron must respect.
const CLAIM_SQL = "UPDATE withdrawals SET claimed_at = ?1 WHERE wid = ?2 AND state = 'requested' AND claimed_at = 0";
// Makes a request due now (as if made WITHDRAW_WAIT ago).
const makeDue = (env, wid) => run(env, 'UPDATE withdrawals SET created = ? WHERE wid = ?', Date.now() - WITHDRAW_WAIT, wid);
// The /v1/tx rows of a request: its withdraw row and its withdraw_back row (undefined when none).
async function linesOf(env, p, wid) {
  const r = await get(env, p, '/v1/tx');
  assert.equal(r.status, 200, JSON.stringify(r.body));
  const rows = r.body.rows.filter((x) => x.ref === wid);
  return { ask: rows.find((x) => x.kind === 'withdraw'), back: rows.find((x) => x.kind === 'withdraw_back') };
}
// n turns of the event loop (each D1 call of the stand-in yields one): to start one of two racing
// calls a little later.
async function turns(n) {
  for (let i = 0; i < n; i++) await new Promise((r) => setImmediate(r));
}
// The race that matters, made to happen: `first` runs until its batch whose SQL has `mark` is about
// to go to D1; there `cut` runs to its end; then that batch goes. So `cut`'s change lands after
// everything `first` read and before `first` changes anything. -> [first's result, cut's result]
async function cutIn(env, mark, first, cut) {
  const real = env.DB.batch;
  let cutOut;
  let cutRan = false;
  env.DB.batch = async function (list) {
    if (!cutRan && list.some((st) => st.sql.includes(mark))) {
      cutRan = true;
      cutOut = await cut();
    }
    return real.call(this, list);
  };
  try {
    const out = await first();
    assert.ok(cutRan, `a batch with ${mark} ran`);
    return [out, cutOut];
  } finally {
    delete env.DB.batch;
  }
}
// The marks of the batches that change a request: the owner's answer (admin/src/withdrawals.js),
// the player's cancel and the cron's return (src/withdraw.js giveBack).
const OWNER_ANSWER = "THEN 'withdrawal_paid'";
const PLAYER_CANCEL = "by = 'PLAYER'";
const CRON_RETURN = "by = 'SERVER'";
const omitNow = (b) => ({ ...b, now: 0 });

describe('the switch: the Worker variable WITHDRAW_AUTO_RETURN (off until the admin panel has CLAIM)', () => {
  test('off (the default): a request never comes back by itself and its player cannot cancel it; its note promises nothing; the owner answers it without a CLAIM, as before', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' });
    const a = await player(env, 'MANUAL', 500);
    const before = wallet(env, a);
    const w = await ask(env, a);
    assert.deepEqual([w.note, w.until], [WITHDRAW_NOTE, 0]);
    assert.equal(q1(env, 'SELECT auto_return FROM withdrawals WHERE wid = ?', w.wid).auto_return, 0);
    const line = (await linesOf(env, a, w.wid)).ask.withdrawal;
    assert.deepEqual(line, { upi: UPI, state: 'requested', note: 'Waiting to be paid.', until: 0, cancel: false });
    const c = await cancel(env, a, w.wid);
    assert.deepEqual([c.status, c.body.err, c.body.until], [409, 'claimed', 0]);
    // long past WITHDRAW_WAIT: the cron leaves it
    clock.set(T0 + 3 * WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual(await sweepWithdrawals(env, Date.now()), { due: 0, back: 0, failed: 0 });
    assert.deepEqual([request(env, w.wid).state, backRows(env, w.wid).length], ['requested', 0]);
    // the panel shows its UPI ID and takes DONE without a CLAIM
    const owner = await loggedIn(env);
    const listed = (await owner.get('withdrawals', { state: 'requested' })).body.list.find((x) => x.wid === w.wid);
    assert.deepEqual([listed.upi, listed.until, listed.auto_return], [UPI, 0, 0]);
    const done = await owner.post('withdrawals/answer', { wid: w.wid, action: 'paid', note: 'UTR 1212', op: newOp() });
    assert.deepEqual([done.status, done.body.state], [200, 'paid']);
    assert.equal(wallet(env, a).win_coins, before.win_coins - 100);
    audit(env);
  });

  test('turned on: only the requests made after come back by themselves; turned off again: those still do, as their players were told', async () => {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' });
    const a = await player(env, 'SWITCH', 500);
    const old = await ask(env, a);
    clock.set(T0 + HOUR);
    env.WITHDRAW_AUTO_RETURN = 'true'; // (a deploy with the variable)
    const auto = await ask(env, a, { upi: 'second@ybl' });
    assert.deepEqual([old.until, auto.until], [0, T0 + HOUR + WITHDRAW_WAIT]);
    clock.set(T0 + 2 * HOUR);
    delete env.WITHDRAW_AUTO_RETURN;
    const after = await ask(env, a, { upi: 'third@ybl' });
    assert.equal(after.until, 0);
    // the request made before the switch: not cancelled, not returned, whatever its age
    assert.deepEqual([(await cancel(env, a, old.wid)).body.err, (await cancel(env, a, after.wid)).body.err], ['claimed', 'claimed']);
    clock.set(T0 + HOUR + WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual(
      [old, auto, after].map((w) => [request(env, w.wid).state, request(env, w.wid).by]),
      [['requested', ''], ['rejected', 'SERVER'], ['requested', '']],
    );
    assert.equal(backRows(env, auto.wid).length, 1);
    audit(env);
  });

  test('the variable is on only when it says "true" (as TEST_MODE); anything else, or none, is off', async () => {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' });
    for (const v of [undefined, '', 'false', '1', 'on', 'yes', 'truee']) {
      if (v === undefined) delete env.WITHDRAW_AUTO_RETURN;
      else env.WITHDRAW_AUTO_RETURN = v;
      const w = await ask(env, await player(env, 'OFFVALUE'));
      assert.deepEqual([w.until, q1(env, 'SELECT auto_return FROM withdrawals WHERE wid = ?', w.wid).auto_return], [0, 0], String(v));
    }
    for (const v of ['true', ' TRUE ', 'True']) {
      env.WITHDRAW_AUTO_RETURN = v;
      const w = await ask(env, await player(env, 'ONVALUE'));
      assert.deepEqual([w.until, q1(env, 'SELECT auto_return FROM withdrawals WHERE wid = ?', w.wid).auto_return], [T0 + WITHDRAW_WAIT, 1], v);
    }
  });
});

describe('W2: a request nobody answers comes back by itself', () => {
  test('WITHDRAW_WAIT after it was made, not a moment before: rejected by SERVER with the reason, the diamonds back to WINNING once', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'LATE');
    const before = wallet(env, a);
    const w = await ask(env, a);
    const until = T0 + WITHDRAW_WAIT;
    assert.equal(w.until, until);
    // T0 is 17 Dec, 11:30 IST
    const back = 'If it is not paid by 20 Dec, 11:30 IST, your diamonds come back by themselves.';
    assert.equal(w.note, `${WITHDRAW_NOTE} ${back}`);
    clock.set(until - 1);
    await sweep(env);
    assert.equal(request(env, w.wid).state, 'requested', 'still waiting a moment before');
    const waiting = await linesOf(env, a, w.wid);
    assert.deepEqual(waiting.ask.withdrawal, { upi: UPI, state: 'requested', note: `Waiting to be paid. ${back}`, until, cancel: true });
    assert.equal(waiting.back, undefined);
    clock.set(until);
    await sweep(env);
    assert.deepEqual(request(env, w.wid), { state: 'rejected', note: BACK_NOTES.late, by: 'SERVER', done_at: until, claimed_at: 0 });
    assert.deepEqual(backRows(env, w.wid), [{ pid: a.id, d: 100, w: 100, note: BACK_NOTES.late }]);
    assert.deepEqual(wallet(env, a), before, 'every diamond back, to WINNING');
    const done = await linesOf(env, a, w.wid);
    assert.equal(done.back.reason, 'Withdrawal not paid within 3 days: diamonds returned');
    assert.equal(done.ask.reason, `Withdrawal to ${UPI} (not paid)`);
    assert.deepEqual(done.ask.withdrawal, { upi: UPI, state: 'rejected', note: BACK_NOTES.late });
    // later runs change nothing
    for (let i = 0; i < 3; i++) {
      clock.add(HOUR);
      await sweep(env);
    }
    assert.equal(backRows(env, w.wid).length, 1);
    assert.deepEqual(wallet(env, a), before);
    audit(env);
  });

  test('each reason fits the 64 characters the games 1.12 and 1.13 show of a row', () => {
    for (const note of Object.values(BACK_NOTES)) assert.ok(`Withdrawal ${note}`.length <= 64, note);
  });

  test('a claimed request: its player cannot cancel it; it comes back no sooner than CLAIM_WAIT after the claim (a claim never brings it closer)', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'CLAIMED');
    const before = wallet(env, a);
    const early = await ask(env, a); // claimed an hour later: back at WITHDRAW_WAIT all the same
    const late = await ask(env, a, { upi: 'second@ybl' }); // claimed near the end: back CLAIM_WAIT after the claim
    clock.set(T0 + HOUR);
    assert.equal(run(env, CLAIM_SQL, Date.now(), early.wid).changes, 1);
    clock.set(T0 + WITHDRAW_WAIT - 2 * HOUR);
    assert.equal(run(env, CLAIM_SQL, Date.now(), late.wid).changes, 1);
    const lateUntil = T0 + WITHDRAW_WAIT - 2 * HOUR + CLAIM_WAIT;
    // what the player reads while the owner pays
    const line = (await linesOf(env, a, late.wid)).ask.withdrawal;
    assert.deepEqual(line, {
      upi: 'second@ybl', state: 'requested', note: `Being paid now. If it is not paid by ${istTime(lateUntil)}, your diamonds come back by themselves.`,
      until: lateUntil, cancel: false,
    });
    assert.equal((await linesOf(env, a, early.wid)).ask.withdrawal.until, T0 + WITHDRAW_WAIT);
    for (const [w, until] of [[early, T0 + WITHDRAW_WAIT], [late, lateUntil]]) {
      const r = await cancel(env, a, w.wid);
      assert.deepEqual([r.status, r.body.err, r.body.until], [409, 'claimed', until]);
    }
    // the first at WITHDRAW_WAIT
    clock.set(T0 + WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual([request(env, early.wid).state, request(env, early.wid).note], ['rejected', BACK_NOTES.claimed]);
    assert.equal(request(env, late.wid).state, 'requested', 'the late claim keeps it');
    // the second CLAIM_WAIT after its claim
    clock.set(lateUntil - 1);
    await sweep(env);
    assert.equal(request(env, late.wid).state, 'requested');
    clock.set(lateUntil);
    await sweep(env);
    assert.deepEqual(request(env, late.wid), { state: 'rejected', note: BACK_NOTES.claimed, by: 'SERVER', done_at: lateUntil, claimed_at: T0 + WITHDRAW_WAIT - 2 * HOUR });
    assert.equal((await linesOf(env, a, late.wid)).back.reason, 'Withdrawal not paid in time: diamonds returned');
    assert.deepEqual(wallet(env, a), before);
    audit(env);
  });
});

describe('W3: the player cancels a request the owner has not claimed', () => {
  test('rejected by PLAYER, the diamonds back at once with the reason; sent again: the same answer and nothing more', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'CANCELS');
    const before = wallet(env, a);
    const w = await ask(env, a);
    clock.add(10 * MIN);
    const r = await cancel(env, a, w.wid);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    const want = {
      ok: true, coins: before.coins, win_coins: before.win_coins, now: 0,
      withdrawal: { wid: w.wid, amount: 100, upi: UPI, state: 'rejected', note: 'Cancelled by you: diamonds returned' },
    };
    assert.deepEqual(omitNow(r.body), want);
    assert.deepEqual(request(env, w.wid), { state: 'rejected', note: BACK_NOTES.cancel, by: 'PLAYER', done_at: T0 + 10 * MIN, claimed_at: 0 });
    assert.deepEqual(backRows(env, w.wid), [{ pid: a.id, d: 100, w: 100, note: BACK_NOTES.cancel }]);
    assert.deepEqual(wallet(env, a), before);
    const lines = await linesOf(env, a, w.wid);
    assert.deepEqual([lines.back.reason, lines.ask.reason], ['Withdrawal cancelled by you: diamonds returned', `Withdrawal to ${UPI} (cancelled)`]);
    assert.deepEqual(lines.ask.withdrawal, { upi: UPI, state: 'rejected', note: BACK_NOTES.cancel });
    // the answer was lost and the phone sends it again
    clock.add(SEC);
    const again = await cancel(env, a, w.wid);
    assert.deepEqual(omitNow(again.body), want);
    assert.equal(backRows(env, w.wid).length, 1, 'one coins-back row');
    assert.deepEqual(wallet(env, a), before);
    audit(env);
  });

  test("another player's request, no such request, a malformed id: refused, nothing changes", async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'OWNERW');
    const b = await player(env, 'OTHERW');
    const w = await ask(env, a);
    const r1 = await cancel(env, b, w.wid);
    assert.deepEqual([r1.status, r1.body.err], [404, 'none']);
    const r2 = await cancel(env, a, 'WD0123456789ABCDEF');
    assert.deepEqual([r2.status, r2.body.err], [404, 'none']);
    for (const wid of [w.wid.toLowerCase(), 'WD123', '', 7, null]) {
      const r = await post(env, a, '/v1/withdraw/cancel', { wid });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], String(wid));
    }
    assert.equal((await post(env, a, '/v1/withdraw/cancel', {})).status, 400);
    assert.equal(request(env, w.wid).state, 'requested');
    assert.deepEqual(backRows(env, w.wid), []);
    audit(env);
  });

  test('answered already (paid, rejected by the owner, returned by the cron): 409 "state", nothing changes', async () => {
    clock.set(T0);
    const env = ownerEnv();
    const a = await player(env, 'ANSWERED', 500);
    const owner = await loggedIn(env);
    const paid = await ask(env, a);
    const rejected = await ask(env, a, { upi: 'other@ybl' });
    const late = await ask(env, a, { upi: 'third@ybl' });
    assert.equal((await CLAIM(owner, paid)).status, 200);
    assert.equal((await owner.post('withdrawals/answer', { wid: paid.wid, action: 'paid', note: 'UTR 4455', op: newOp() })).status, 200);
    assert.equal((await owner.post('withdrawals/answer', { wid: rejected.wid, action: 'rejected', note: 'UPI ID not found', op: newOp() })).status, 200);
    makeDue(env, late.wid);
    await sweep(env);
    const before = wallet(env, a);
    for (const [w, state] of [[paid, 'paid'], [rejected, 'rejected'], [late, 'rejected']]) {
      const r = await cancel(env, a, w.wid);
      assert.deepEqual([r.status, r.body.err, r.body.state], [409, 'state', state], w.wid);
    }
    assert.deepEqual(q(env, 'SELECT wid, state, by FROM withdrawals ORDER BY created, wid').map((x) => [x.wid, x.state, x.by]).sort(), [
      [paid.wid, 'paid', 'owner'],
      [rejected.wid, 'rejected', 'owner'],
      [late.wid, 'rejected', 'SERVER'],
    ].sort());
    assert.deepEqual(wallet(env, a), before);
    audit(env);
  });

  test('works in maintenance and with withdrawals switched off (it gives diamonds back)', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'SHUT');
    const before = wallet(env, a);
    const one = await ask(env, a);
    const two = await ask(env, a, { upi: 'other@ybl' });
    setCfg(env, 'features', { withdraw: false });
    assert.deepEqual((await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100 })).body.err, 'off');
    assert.equal((await cancel(env, a, one.wid)).status, 200);
    setCfg(env, 'maintenance', 'Back at 6 pm');
    assert.deepEqual((await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100 })).body.err, 'maintenance');
    assert.equal((await cancel(env, a, two.wid)).status, 200);
    assert.deepEqual(wallet(env, a), before);
    audit(env);
  });
});

describe('W4: the same op again answers the request it made and takes nothing', () => {
  const OP = 'w-0123456789abcdef';

  test('sent again (its answer was lost): the same request; another UPI ID or amount with that op: 409 "op"', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'OPS');
    const first = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: OP });
    assert.equal(first.status, 200, JSON.stringify(first.body));
    clock.add(30 * SEC);
    const again = await post(env, a, '/v1/withdraw', { upi: ` ${UPI} `, amount: 100, op: OP });
    assert.equal(again.status, 200, JSON.stringify(again.body));
    assert.deepEqual(omitNow(again.body), omitNow(first.body), 'the first answer');
    for (const body of [{ upi: 'other@ybl', amount: 100, op: OP }, { upi: UPI, amount: 200, op: OP }, { upi: UPI, amount: 7, op: OP }]) {
      const r = await post(env, a, '/v1/withdraw', body);
      assert.deepEqual([r.status, r.body.err], [409, 'op'], JSON.stringify(body));
    }
    assert.deepEqual(q(env, 'SELECT wid, amount, req_op FROM withdrawals'), [{ wid: first.body.wid, amount: 100, req_op: OP }]);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'withdraw'")[0].n, 1, 'taken once');
    assert.equal(wallet(env, a).win_coins, 200);
    // a new op: a new request
    const second = await ask(env, a, { op: 'w-fedcba9876543210' });
    assert.notEqual(second.wid, first.body.wid);
    assert.equal(wallet(env, a).win_coins, 100);
    audit(env);
  });

  test('three at once with one op: one request, three times its answer', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'OPRACE');
    const rs = await Promise.all([0, 1, 2].map((i) => turns(i).then(() => postOfMany(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: OP }))));
    for (const r of rs) assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.equal(new Set(rs.map((r) => r.body.wid)).size, 1, 'one request');
    for (const r of rs) assert.deepEqual(omitNow(r.body), omitNow(rs[0].body));
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM withdrawals')[0].n, 1);
    assert.equal(wallet(env, a).win_coins, 200, 'taken once');
    audit(env);
  });

  test('past the day\'s limit, after an answer or a cancel, with its amount no longer offered: the op still answers its request', async () => {
    clock.set(T0);
    const env = freshEnv();
    const a = await player(env, 'OPLATER', 500);
    const ops = ['w-aaaaaaaaaaaaaaaa', 'w-bbbbbbbbbbbbbbbb', 'w-cccccccccccccccc'];
    assert.equal(ops.length, WITHDRAWS_PER_DAY);
    const made = [];
    for (const op of ops) made.push(await ask(env, a, { op }));
    const more = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: 'w-dddddddddddddddd' });
    assert.deepEqual([more.status, more.body.err], [429, 'slow'], 'a new request: the day is full');
    const first = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: ops[0] });
    assert.deepEqual([first.status, first.body.wid], [200, made[0].wid], 'its own op: its answer');
    // the owner pays the first, the player cancels the second
    run(env, "UPDATE withdrawals SET state = 'paid', note = 'UTR 9911', by = 'owner', done_at = ? WHERE wid = ?", Date.now(), made[0].wid);
    assert.equal((await cancel(env, a, made[1].wid)).status, 200);
    const paid = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: ops[0] });
    assert.deepEqual([paid.body.state, paid.body.note, paid.body.until], ['paid', 'UTR 9911', 0]);
    const cancelled = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: ops[1] });
    assert.deepEqual([cancelled.body.state, cancelled.body.note, cancelled.body.until], ['rejected', BACK_NOTES.cancel, 0]);
    // 100 is no longer offered: its op still answers; a new op with 100 is refused as before
    setCfg(env, 'withdraw_amounts', [200, 500]);
    const third = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: ops[2] });
    assert.deepEqual([third.status, third.body.wid, third.body.state], [200, made[2].wid, 'requested']);
    assert.equal((await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op: 'w-eeeeeeeeeeeeeeee' })).status, 400);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM withdrawals')[0].n, 3);
    audit(env);
  });

  test('a malformed op: 400; no op: each tap a request, as the games 1.12 to 1.14 send it; one op of two players: two requests', async () => {
    clock.set(T0);
    const env = freshEnv();
    const [a, b] = [await player(env, 'NOOP'), await player(env, 'NOOP2')];
    for (const op of ['short', 'x'.repeat(65), 'has spaces in it!!', 1234567890123456, null, '']) {
      const r = await post(env, a, '/v1/withdraw', { upi: UPI, amount: 100, op });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(op));
    }
    const one = await ask(env, a);
    const two = await ask(env, a);
    assert.notEqual(one.wid, two.wid);
    const x = await ask(env, a, { op: OP });
    const y = await ask(env, b, { op: OP });
    assert.notEqual(x.wid, y.wid);
    assert.deepEqual([wallet(env, a).win_coins, wallet(env, b).win_coins], [0, 200]);
    audit(env);
  });
});

describe('the owner, the cron, the player: only the first changes a request', () => {
  // Each pair both ways: the second's change lands after the first read the request (still waiting)
  // and before the first's batch, whose gate then finds it answered.
  const DONE = (owner, w) => owner.post('withdrawals/answer', { wid: w.wid, action: 'paid', note: 'UTR 7788', op: newOp() });
  const REJECT = (owner, w) => owner.post('withdrawals/answer', { wid: w.wid, action: 'rejected', note: 'name does not match', op: newOp() });

  test("the owner's DONE needs his CLAIM: without it DONE is refused and changes nothing; with it the player's CANCEL is refused, also one that lands inside DONE", async () => {
    clock.set(T0);
    const env = ownerEnv();
    const owner = await loggedIn(env);
    // DONE without a CLAIM: refused, the request waits on (its player may still cancel it)
    const p = await player(env, 'DONEFIRST');
    const before = wallet(env, p);
    const w = await ask(env, p);
    const early = await DONE(owner, w);
    assert.deepEqual([early.status, early.body.err, early.body.until], [409, 'claim', T0 + WITHDRAW_WAIT]);
    assert.match(early.body.msg, /^Press I AM PAYING THIS NOW before you pay this request/);
    assert.deepEqual([request(env, w.wid).state, backRows(env, w.wid).length], ['requested', 0]);
    // CLAIM, then the player's CANCEL lands inside DONE's batch: refused (claimed), DONE pays it
    assert.equal((await CLAIM(owner, w)).status, 200);
    const [done, back] = await cutIn(env, OWNER_ANSWER, () => DONE(owner, w), () => cancel(env, p, w.wid));
    assert.deepEqual([done.status, done.body.state], [200, 'paid']);
    assert.deepEqual([back.status, back.body.err], [409, 'claimed']);
    assert.deepEqual(backRows(env, w.wid), []);
    assert.equal(wallet(env, p).win_coins, before.win_coins - 100, 'paid: the diamonds stay out');
    // the player's CANCEL before any CLAIM: cancelled; the owner's CLAIM and DONE then find it answered
    const r = await player(env, 'CANCELFIRST');
    const rBefore = wallet(env, r);
    const x = await ask(env, r);
    assert.equal((await cancel(env, r, x.wid)).status, 200);
    const claimLate = await CLAIM(owner, x);
    assert.deepEqual([claimLate.status, claimLate.body.err, claimLate.body.result], [409, 'state', 'cancelled']);
    const doneLate = await DONE(owner, x);
    assert.deepEqual([doneLate.status, doneLate.body.err, doneLate.body.state, doneLate.body.by, doneLate.body.result], [409, 'state', 'rejected', 'PLAYER', 'cancelled']);
    assert.equal(
      doneLate.body.msg,
      "The player cancelled this request: its diamonds went back to the player. Do not pay it. If you paid it already, the player has the money and the diamonds: take the diamonds back with MINUS on the player's page.",
    );
    assert.deepEqual([request(env, x.wid).state, request(env, x.wid).by], ['rejected', 'PLAYER']);
    assert.equal(backRows(env, x.wid).length, 1);
    assert.deepEqual(wallet(env, r), rBefore);
    audit(env);
  });

  test("the owner's REJECT and the cron's return: the diamonds back once, with the first one's reason", async () => {
    clock.set(T0);
    const env = ownerEnv();
    const owner = await loggedIn(env);
    // the cron found it due; the owner's REJECT lands before the cron's batch
    const p = await player(env, 'REJFIRST');
    const before = wallet(env, p);
    const w = await ask(env, p);
    makeDue(env, w.wid);
    const [, rej] = await cutIn(env, CRON_RETURN, () => sweep(env), () => REJECT(owner, w));
    assert.equal(rej.status, 200, JSON.stringify(rej.body));
    assert.deepEqual([request(env, w.wid).by, request(env, w.wid).note], ['owner', 'name does not match']);
    assert.equal(backRows(env, w.wid).length, 1);
    assert.deepEqual(wallet(env, p), before);
    // the owner's REJECT reads as it always did
    const told = await linesOf(env, p, w.wid);
    assert.deepEqual([told.back.reason, told.ask.reason], ['Withdrawal rejected: name does not match', `Withdrawal to ${UPI} (rejected)`]);
    // the cron's return lands while the owner's REJECT is on its way
    const r = await player(env, 'CRONFIRST');
    const rBefore = wallet(env, r);
    const x = await ask(env, r);
    makeDue(env, x.wid);
    const [late] = await cutIn(env, OWNER_ANSWER, () => REJECT(owner, x), () => sweep(env));
    assert.deepEqual([late.status, late.body.err, late.body.state, late.body.by], [409, 'state', 'rejected', 'SERVER']);
    assert.deepEqual([request(env, x.wid).by, request(env, x.wid).note], ['SERVER', BACK_NOTES.late]);
    assert.equal(backRows(env, x.wid).length, 1);
    assert.deepEqual(wallet(env, r), rBefore);
    audit(env);
  });

  test("the player's CANCEL and the cron's return: the diamonds back once", async () => {
    clock.set(T0);
    const env = freshEnv();
    // the cron found it due; the cancel lands before the cron's batch
    const p = await player(env, 'CXFIRST');
    const before = wallet(env, p);
    const w = await ask(env, p);
    makeDue(env, w.wid);
    const [, back] = await cutIn(env, CRON_RETURN, () => sweep(env), () => cancel(env, p, w.wid));
    assert.equal(back.status, 200, JSON.stringify(back.body));
    assert.equal(request(env, w.wid).by, 'PLAYER');
    assert.equal(backRows(env, w.wid).length, 1);
    assert.deepEqual(wallet(env, p), before);
    // the cron's return lands while the cancel is on its way
    const r = await player(env, 'SWFIRST');
    const rBefore = wallet(env, r);
    const x = await ask(env, r);
    makeDue(env, x.wid);
    const [late] = await cutIn(env, PLAYER_CANCEL, () => cancel(env, r, x.wid), () => sweep(env));
    assert.deepEqual([late.status, late.body.err, late.body.state], [409, 'state', 'rejected']);
    assert.equal(request(env, x.wid).by, 'SERVER');
    assert.equal(backRows(env, x.wid).length, 1);
    assert.deepEqual(wallet(env, r), rBefore);
    audit(env);
  });

  test("the owner's CLAIM and the player's CANCEL: whichever is first", async () => {
    clock.set(T0);
    const env = freshEnv();
    // the claim lands while the cancel is on its way: claimed, the cancel is refused
    const p = await player(env, 'CLFIRST');
    const before = wallet(env, p);
    const w = await ask(env, p);
    const claim = (wid) => env.DB.prepare(CLAIM_SQL).bind(Date.now(), wid).run();
    const [back, claimed] = await cutIn(env, PLAYER_CANCEL, () => cancel(env, p, w.wid), () => claim(w.wid));
    assert.equal(claimed.meta.changes, 1);
    assert.deepEqual([back.status, back.body.err, back.body.until], [409, 'claimed', T0 + WITHDRAW_WAIT]);
    assert.deepEqual([request(env, w.wid).state, backRows(env, w.wid).length], ['requested', 0]);
    assert.equal(wallet(env, p).win_coins, before.win_coins - 100);
    // cancelled first: the claim changes nothing (the panel then shows it answered)
    const r = await player(env, 'CXCLAIM');
    const rBefore = wallet(env, r);
    const x = await ask(env, r);
    assert.equal((await cancel(env, r, x.wid)).status, 200);
    assert.equal((await claim(x.wid)).meta.changes, 0);
    assert.deepEqual([request(env, x.wid).claimed_at, request(env, x.wid).by], [0, 'PLAYER']);
    assert.deepEqual(wallet(env, r), rBefore);
    audit(env);
  });

  test('all four at once, again and again: one answer each, the diamonds out (paid) or back once', async () => {
    clock.set(T0);
    const env = ownerEnv();
    const owner = await loggedIn(env);
    for (let i = 0; i < 8; i++) {
      const p = await player(env, `ALL${i}`);
      const before = wallet(env, p);
      const w = await ask(env, p);
      makeDue(env, w.wid);
      const calls = [
        () => (i % 2 ? DONE(owner, w) : REJECT(owner, w)),
        () => cancel(env, p, w.wid),
        () => sweep(env),
        () => CLAIM(owner, w),
      ];
      await Promise.all(calls.map((f, k) => turns((i + k) % 4).then(f)));
      // (a DONE that came before the CLAIM was refused: the owner presses it again)
      if (request(env, w.wid).state === 'requested') assert.equal((await DONE(owner, w)).status, 200);
      const end = request(env, w.wid);
      const backs = backRows(env, w.wid).length;
      if (end.state === 'paid') {
        assert.equal(backs, 0);
        assert.equal(wallet(env, p).win_coins, before.win_coins - 100);
      } else {
        assert.equal(end.state, 'rejected', JSON.stringify(end));
        assert.equal(backs, 1);
        assert.deepEqual(wallet(env, p), before);
      }
      audit(env);
    }
  });
});

describe('W6: the diamonds go back to the account the player uses now', () => {
  test('after RESTORE COINS: to the new phone, with the reason in its list', async () => {
    clock.set(T0);
    const env = freshEnv();
    const old = await player(env, 'OLDPHONE');
    const w = await ask(env, old);
    clock.add(HOUR);
    const fresh = await player(env, 'NEWPHONE', 0);
    const moved = await post(env, fresh, '/v1/recover', { code: old.recovery });
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    const start = wallet(env, fresh);
    // (the request is the old account's: the new phone cannot cancel it; it comes back by itself)
    assert.deepEqual([(await cancel(env, fresh, w.wid)).status], [404]);
    clock.set(T0 + WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual([request(env, w.wid).state, request(env, w.wid).by], ['rejected', 'SERVER']);
    assert.deepEqual(backRows(env, w.wid), [{ pid: fresh.id, d: 100, w: 100, note: BACK_NOTES.late }]);
    assert.deepEqual(wallet(env, fresh), { coins: start.coins + 100, win_coins: start.win_coins + 100, deposit: start.deposit });
    assert.deepEqual(wallet(env, old), { coins: 0, win_coins: 0, deposit: 0 }, 'nothing on the closed account');
    const line = (await linesOf(env, fresh, w.wid)).back;
    assert.equal(line.reason, 'Withdrawal not paid within 3 days: diamonds returned');
    assert.deepEqual(line.withdrawal, { upi: UPI, state: 'rejected', note: BACK_NOTES.late });
    audit(env);
  });

  test('the account they moved to is deleted: the request is closed with the reason, nothing goes back, the books add up', async () => {
    clock.set(T0);
    const env = ownerEnv();
    const old = await player(env, 'GONEOLD');
    const w = await ask(env, old);
    const fresh = await player(env, 'GONENEW', 0);
    assert.equal((await post(env, fresh, '/v1/recover', { code: old.recovery })).status, 200);
    const owner = await loggedIn(env);
    const del = await owner.post('user/delete', { id: fresh.id, reason: 'asked to be removed', confirm: 'GONENEW', op: newOp() });
    assert.equal(del.status, 200, JSON.stringify(del.body));
    const made = audit(env).made;
    clock.set(T0 + WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual(request(env, w.wid), { state: 'rejected', note: BACK_NOTES.gone, by: 'SERVER', done_at: T0 + WITHDRAW_WAIT, claimed_at: 0 });
    assert.deepEqual(backRows(env, w.wid), [], 'no account to take them');
    assert.equal(audit(env).made, made, 'no coin made or lost');
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM withdrawals WHERE state = 'requested'").n, 0, 'nothing left waiting');
  });

  test("src/withdraw.js HOME is the admin panel's HOME on every kind of account", async () => {
    clock.set(T0);
    const env = freshEnv();
    const ps = {};
    for (const name of ['A', 'B', 'C', 'D', 'F', 'G']) ps[name] = await player(env, `HOME${name}`, 0);
    const restore = async (from, to) => assert.equal((await post(env, ps[to], '/v1/recover', { code: ps[from].recovery })).status, 200);
    await restore('A', 'B'); // A -> B -> C
    await restore('B', 'C');
    await restore('F', 'G'); // F -> G, then G is gone
    run(env, 'DELETE FROM accounts WHERE id = ?', ps.G.id);
    const homeOf = (sql, id) => q1(env, `SELECT ${sql('?1')} AS h`, id).h;
    const want = { A: ps.C.id, B: ps.C.id, C: ps.C.id, D: ps.D.id, F: null, G: null };
    for (const [k, h] of Object.entries(want)) {
      assert.equal(homeOf(HOME, ps[k].id), h, k);
      assert.equal(homeOf(ADMIN_HOME, ps[k].id), h, `${k} (admin)`);
    }
    assert.equal(homeOf(HOME, '0'.repeat(32)), null);
  });
});

describe("the cron's part", () => {
  test('at most WITHDRAW_SWEEP_N a run, the oldest first; the rest at the next run', async (t) => {
    clock.set(T0);
    const env = freshEnv();
    const made = [];
    for (let i = 0; i < WITHDRAW_SWEEP_N + 2; i++) {
      clock.set(T0 + (WITHDRAW_SWEEP_N + 2 - i) * MIN); // the later players asked first
      const p = await player(env, `SW${i}`);
      made.push({ p, at: Date.now(), wid: (await ask(env, p)).wid });
    }
    made.sort((x, y) => x.at - y.at);
    const logs = t.mock.method(console, 'log', () => {});
    clock.set(T0 + (WITHDRAW_SWEEP_N + 2) * MIN + WITHDRAW_WAIT);
    await sweep(env);
    assert.ok(logs.mock.calls.some((c) => c.arguments[0] === `wa-api sweep: ${WITHDRAW_SWEEP_N}/${WITHDRAW_SWEEP_N} withdrawals returned, 0 failed`));
    assert.deepEqual(made.map((m) => request(env, m.wid).state), [...Array(WITHDRAW_SWEEP_N).fill('rejected'), 'requested', 'requested']);
    clock.add(5 * MIN);
    assert.deepEqual(await sweepWithdrawals(env, Date.now()), { due: 2, back: 2, failed: 0 });
    assert.ok(made.every((m) => request(env, m.wid).state === 'rejected'));
    assert.deepEqual(await sweepWithdrawals(env, Date.now()), { due: 0, back: 0, failed: 0 });
    audit(env);
  });

  test('a return that fails is tried again at the next run, and the others still come back', async (t) => {
    clock.set(T0);
    const env = freshEnv();
    const ws = [];
    for (let i = 0; i < 3; i++) {
      clock.set(T0 + i * MIN);
      const p = await player(env, `FAIL${i}`);
      ws.push({ p, before: wallet(env, p), wid: (await ask(env, p)).wid });
    }
    const real = env.DB.batch.bind(env.DB);
    let broken = 0;
    env.DB.batch = async (list) => {
      if (broken === 0 && list[0].sql.includes("by = 'SERVER'")) {
        broken++;
        throw new Error('D1_ERROR: the network went away');
      }
      return real(list);
    };
    const errors = t.mock.method(console, 'error', () => {});
    clock.set(T0 + 2 * MIN + WITHDRAW_WAIT);
    assert.deepEqual(await sweepWithdrawals(env, Date.now()), { due: 3, back: 2, failed: 1 });
    assert.deepEqual(errors.mock.calls.map((c) => c.arguments), [['wa-api sweep: a withdrawal return failed:', 'D1_ERROR: the network went away']]);
    assert.deepEqual(ws.map((w) => request(env, w.wid).state), ['requested', 'rejected', 'rejected']);
    assert.equal(wallet(env, ws[0].p).win_coins, ws[0].before.win_coins - 100, 'nothing half done');
    clock.add(5 * MIN);
    assert.deepEqual(await sweepWithdrawals(env, Date.now()), { due: 1, back: 1, failed: 0 });
    for (const w of ws) {
      assert.equal(backRows(env, w.wid).length, 1);
      assert.deepEqual(wallet(env, w.p), w.before);
    }
    audit(env);
  });

  test('the withdrawals part runs when the rooms part fails', async (t) => {
    clock.set(T0);
    const env = freshEnv();
    const p = await player(env, 'ROOMSDOWN');
    const before = wallet(env, p);
    const w = await ask(env, p);
    const real = env.DB.prepare.bind(env.DB);
    env.DB.prepare = (sql) => {
      if (sql === DUE_ROOMS_SQL) throw new Error('D1_ERROR: rooms down');
      return real(sql);
    };
    const errors = t.mock.method(console, 'error', () => {});
    t.mock.method(console, 'log', () => {});
    clock.set(T0 + WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual(errors.mock.calls.map((c) => c.arguments), [['wa-api sweep: the rooms part failed:', 'D1_ERROR: rooms down']]);
    assert.equal(request(env, w.wid).state, 'rejected');
    assert.deepEqual(wallet(env, p), before);
    audit(env);
  });
});
