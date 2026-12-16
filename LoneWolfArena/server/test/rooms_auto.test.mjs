// MONEY_AUTO R (design/MONEY_AUTO.txt, PAID CUSTOM ROOMS) as STEP 3 builds it: every way a paid room
// ends without a winner gives every fee back by rule (the host's too once START took it), each part
// to the wallet it came from, with the reason the player reads in TRANSACTIONS; START sent again
// gets START's answer and takes nothing again (R7); a match nobody entered is refunded NOSTART after
// START, not at MATCH_MAX (R8); as STEP 4 builds it, a match a roster player never entered is void
// NOSTART after START, everybody refunded, and a report waits until then (R9).
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { BEAT_GAP, CRON_BATCH, MATCH_MAX, NOSTART, NOSTART_DUE, OPEN_MAX, REPORT_WAIT } from '../src/config.js';
import { DUE_ROOMS_SQL, isDue, loadSnap, settleSnap } from '../src/settle.js';
import {
  MIN,
  Player,
  SEC,
  T0,
  audit,
  challenge,
  clock,
  get,
  give,
  hello,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  startWith,
  sweep,
  wallet,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(220);
});
after(() => clock.restore());

const roster = (pairs) => ({ roster: pairs.map(([p, team]) => ({ id: p.id, team })) });
const beat = (env, p, tid) => post(env, p, `/v1/t/${tid}/beat`);
const report = (env, p, tid, win_team, cheat) => post(env, p, `/v1/t/${tid}/result`, cheat ? { win_team, cheat } : { win_team });
const room = (env, tid) => {
  const c = q1(env, 'SELECT state, outcome FROM challenges WHERE tid = ?', tid);
  return { state: c.state, why: c.outcome ? JSON.parse(c.outcome).why : null };
};
const moves = (env, p, tid) => q(env, "SELECT kind, d, w FROM ledger WHERE pid = ? AND ref = ? AND kind IN ('fee', 'refund', 'prize') ORDER BY n", p.id, tid);
const refunds = (env, tid) => q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE ref = ? AND kind = 'refund'", tid).n;
// a beat (or a report) written straight into the table: one that lands between a settle's read and
// its batch, before the call that wrote it has run its own settle
const setBeat = (env, tid, p) => env.DB.db.prepare('UPDATE entries SET beat = ? WHERE tid = ? AND pid = ?').run(Date.now(), tid, p.id);
const setVote = (env, tid, p, vote) =>
  env.DB.db.prepare('UPDATE entries SET vote = ?, voted = ? WHERE tid = ? AND pid = ? AND vote IS NULL').run(vote, Date.now(), tid, p.id);
// the newest TRANSACTIONS line of this player about this room, as the game shows it
const lastLine = async (env, p, tid) => (await get(env, p, '/v1/tx')).body.rows.find((r) => r.ref === tid) ?? null;
// a match played 3 minutes: both beat (so each one's vote counts), then h's report and p1's
async function play(env, r, hVote, pVote, cheat) {
  clock.add(150 * SEC);
  await beat(env, r.h, r.tid);
  await beat(env, r.p1, r.tid);
  clock.add(30 * SEC);
  await report(env, r.h, r.tid, hVote, cheat);
  await report(env, r.p1, r.tid, pVote, cheat);
}

describe('every way a room ends without a winner', () => {
  // Each way, from the moment the host made the room (fee 20, 2 a side; p1 and p2 joined):
  // started: START with [h, 0], [p1, 1] first (p2 left out: its fee back at START).
  const WAYS = [
    { way: 'the host cancels', started: false, why: 'cancel', text: 'host closed the room', run: (env, r) => post(env, r.h, `/v1/t/${r.tid}/cancel`) },
    { way: 'the host leaves', started: false, why: 'cancel', text: 'host closed the room', run: (env, r) => post(env, r.h, `/v1/t/${r.tid}/leave`) },
    {
      way: 'nobody starts it in time',
      started: false,
      why: 'timeout',
      text: 'match did not start in time',
      run: async (env) => {
        clock.add(OPEN_MAX);
        await sweep(env);
      },
    },
    {
      way: 'nobody enters the match',
      started: true,
      why: 'nostart',
      text: 'match did not start',
      run: async (env) => {
        clock.add(NOSTART);
        await sweep(env);
      },
    },
    {
      way: 'a player never enters the match (the host plays, p1\'s app never got it)',
      started: true,
      why: 'noshow',
      text: 'a player did not join the match',
      run: async (env, r) => {
        clock.add(40 * SEC);
        await beat(env, r.h, r.tid);
        clock.add(NOSTART - 40 * SEC);
        await sweep(env);
      },
    },
    {
      way: 'nobody reports',
      started: true,
      why: 'noreport',
      text: 'no result was reported',
      run: async (env, r) => {
        clock.add(40 * SEC);
        await beat(env, r.h, r.tid);
        await beat(env, r.p1, r.tid);
        clock.add(MATCH_MAX);
        await sweep(env);
      },
    },
    {
      way: 'the players disagree',
      started: true,
      why: 'split',
      text: 'players did not agree on the result',
      run: (env, r) => play(env, r, 0, 1),
    },
    {
      way: 'a draw',
      started: true,
      why: 'draw',
      text: 'draw',
      run: (env, r) => play(env, r, -1, -1),
    },
    {
      way: 'every vote dropped (cheat reports)',
      started: true,
      why: 'novotes',
      text: 'no result was agreed',
      run: (env, r) => play(env, r, 0, 1, true),
    },
  ];

  for (const w of WAYS) {
    test(`${w.way}: every fee back (the host's ${w.started ? 'too' : 'was never taken'}), each part to its wallet, with the reason`, async () => {
      clock.set(T0);
      const env = makeEnv();
      const [h, p1, p2] = await players(env, 3, 'W');
      // mixed wallets: a fee takes DEPOSIT first, then WINNING (h: 5 + 40, p1: 3 + 30, p2: 200 DEPOSIT)
      give(env, h, -195, 40);
      give(env, p1, -197, 30);
      const before = [h, p1, p2].map((p) => wallet(env, p));
      const tid = await challenge(env, h, [p1, p2], { fee: 20, size: 2 });
      if (w.started) await startWith(env, h, tid, [[h, 0], [p1, 1]]);
      await w.run(env, { h, p1, p2, tid });

      assert.deepEqual(room(env, tid), { state: 'refunded', why: w.why });
      assert.deepEqual([h, p1, p2].map((p) => wallet(env, p)), before, 'every wallet as before the room, DEPOSIT and WINNING');
      // the parts: the host 5 DEPOSIT + 15 WINNING (taken at START only), p1 3 + 17, p2 20 + 0
      const fee = (w_) => ({ kind: 'fee', d: -20, w: -w_ || 0 });
      const back = (w_) => ({ kind: 'refund', d: 20, w: w_ });
      assert.deepEqual(moves(env, h, tid), w.started ? [fee(15), back(15)] : []);
      assert.deepEqual(moves(env, p1, tid), [fee(17), back(17)]);
      assert.deepEqual(moves(env, p2, tid), [fee(0), back(0)]);
      // what each player reads (the game's TRANSACTIONS: the server's reason)
      const reason = (why) => `Refund: TEST ROOM (${why})`;
      if (w.started) assert.equal((await lastLine(env, h, tid)).reason, reason(w.text));
      else assert.equal(await lastLine(env, h, tid), null, 'the host paid nothing, so no line');
      assert.equal((await lastLine(env, p1, tid)).reason, reason(w.text));
      assert.equal((await lastLine(env, p2, tid)).reason, reason(w.started ? 'left out of the match' : w.text));
      // and the room's own outcome (the game's result line: REFUND for any refunded why)
      assert.deepEqual((await get(env, p1, `/v1/t/${tid}`)).body.t.outcome, { win_team: -1, prize_each: 0, winners: [], why: w.why });
      // nobody is held: each can make or join another room at once
      assert.equal((await get(env, p1, '/v1/lobby')).body.active, '');
      audit(env);
    });
  }
});

describe('R8: a match nobody entered', () => {
  test('refunded by the cron NOSTART after START, not before; the reason says so', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'N');
    const tid = await challenge(env, h, [p], { fee: 30 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.add(NOSTART - SEC);
    await sweep(env);
    assert.equal(room(env, tid).state, 'started', 'a slow phone has NOSTART to load the match');
    clock.add(SEC);
    await sweep(env);
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'nostart' });
    assert.deepEqual([wallet(env, h).coins, wallet(env, p).coins], [200, 200]);
    assert.equal((await lastLine(env, p, tid)).reason, 'Refund: TEST ROOM (match did not start)');
    // the cron again: nothing more
    clock.add(5 * MIN);
    await sweep(env);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE ref = ? AND kind = 'refund'", tid).n, 2);
    audit(env);
  });

  test('a member\'s own read settles it at once, without the cron (the lobby, the wallet, a new room)', async () => {
    for (const how of ['lobby', 'me', 'create']) {
      clock.set(T0);
      const env = makeEnv();
      const [h, p] = await players(env, 2, `R${how}`);
      const tid = await challenge(env, h, [p], { fee: 10 });
      await startWith(env, h, tid, [[h, 0], [p, 1]]);
      clock.add(NOSTART);
      if (how === 'lobby') assert.deepEqual((await get(env, p, '/v1/lobby')).body.active, '');
      else if (how === 'me') assert.deepEqual([(await get(env, p, '/v1/me')).body.active, (await get(env, p, '/v1/me')).body.coins], ['', 200]);
      else assert.equal((await post(env, p, '/v1/t/create', { code: '654321', name: 'NEXT', size: 1, fee: 5 })).status, 200);
      assert.deepEqual(room(env, tid), { state: 'refunded', why: 'nostart' }, how);
      audit(env);
    }
  });

  test('a beat from every roster player keeps the match on: then the other rules decide (here: nobody reports, refunded at MATCH_MAX)', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'B');
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.add(40 * SEC);
    assert.deepEqual((await beat(env, p, tid)).body.state, 'started');
    clock.add(10 * SEC);
    assert.deepEqual((await beat(env, h, tid)).body.state, 'started');
    clock.add(NOSTART);
    await sweep(env);
    assert.equal((await get(env, h, '/v1/lobby')).body.active, tid);
    assert.equal(room(env, tid).state, 'started', 'both entered: neither "nostart" nor "noshow" (one beat alone: R9 below)');
    clock.set(T0 + MATCH_MAX);
    await sweep(env);
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'noreport' });
    audit(env);
  });

  test('a report that comes after NOSTART, before any settle, from the last player who had not entered: the match was played, the votes decide', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'V');
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.add(40 * SEC);
    await beat(env, h, tid); // h entered the match (and left it: no beat after this one, R11)
    clock.set(T0 + NOSTART + 10 * SEC);
    const r = await report(env, p, tid, 1);
    assert.deepEqual([r.body.settled, r.body.outcome.why, r.body.coins], [true, 'votes', 220]);
    assert.deepEqual([room(env, tid).state, wallet(env, h).coins, wallet(env, p).coins], ['done', 180, 220]);
    audit(env);
  });

  test('a beat written after the settle read the room: the "nostart" it read is not written (the refund\'s guard); the next settle decides on what is there', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'G');
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.add(NOSTART + SEC);
    const seen = await loadSnap(env, tid); // the cron's read: nobody beat
    // h's first beat lands between that read and the cron's refund (before its own settle runs)
    setBeat(env, tid, h);
    assert.deepEqual(await settleSnap(env, seen, Date.now()), { done: false, raced: true });
    assert.deepEqual([room(env, tid).state, refunds(env, tid)], ['started', 0]);
    // h's beat's own settle: p never came, so the match is void all the same (MONEY_AUTO R9)
    assert.equal((await beat(env, h, tid)).body.state, 'refunded');
    assert.deepEqual([room(env, tid), refunds(env, tid)], [{ state: 'refunded', why: 'noshow' }, 2]);
    audit(env);
  });

  test('a beat and the cron at the same moment: refunded exactly once ("nostart" when the cron came first, else "noshow": the other one never came)', async () => {
    for (let i = 0; i < 6; i++) {
      clock.set(T0);
      const env = makeEnv();
      const [h, p] = await players(env, 2, `C${i}`);
      const tid = await challenge(env, h, [p], { fee: 20 });
      await startWith(env, h, tid, [[h, 0], [p, 1]]);
      clock.add(NOSTART + i * SEC);
      const [b] = await Promise.all([beat(env, p, tid), sweep(env)]);
      const r = room(env, tid);
      assert.deepEqual([r.state, refunds(env, tid)], ['refunded', 2]);
      if (r.why === 'nostart') assert.deepEqual([b.status, b.body.err], [409, 'state'], 'the refund came first: the beat is too late');
      else assert.deepEqual([r.why, b.status, b.body.state], ['noshow', 200, 'refunded'], 'the beat came first: h is still missing');
      audit(env);
    }
  });

  test('the cron finds it among rooms that are on: one run refunds it (they take no place in its batch)', async () => {
    clock.set(T0);
    const env = makeEnv();
    const ps = await players(env, 2 * (CRON_BATCH + 1), 'K');
    const on = [];
    for (let i = 0; i < CRON_BATCH; i++) {
      const [h, p] = [ps[2 * i], ps[2 * i + 1]];
      const tid = await challenge(env, h, [p], { fee: 5, code: String(100000 + i) });
      await startWith(env, h, tid, [[h, 0], [p, 1]]);
      on.push({ h, p, tid });
    }
    clock.add(MIN);
    const [h, p] = ps.slice(-2);
    const late = await challenge(env, h, [p], { fee: 5, code: '999999' });
    await startWith(env, h, late, [[h, 0], [p, 1]]);
    // the earlier rooms are played: their players beat every 30 seconds
    for (let t = 30 * SEC; t <= NOSTART; t += 30 * SEC) {
      clock.set(T0 + MIN + t);
      for (const r of on) {
        await beat(env, r.h, r.tid);
        await beat(env, r.p, r.tid);
      }
    }
    const now = Date.now();
    assert.deepEqual(q(env, DUE_ROOMS_SQL, now, now - REPORT_WAIT, 100, now - NOSTART), [{ tid: late }], 'only the room nobody entered is due');
    await sweep(env);
    assert.deepEqual(room(env, late), { state: 'refunded', why: 'nostart' });
    for (const r of on) assert.equal(room(env, r.tid).state, 'started');
    audit(env);
  });

  test('RESTORE COINS from a phone whose old account sits in a match nobody entered: the room is refunded first, then the coins move', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h] = await players(env, 1, 'H');
    const old = new Player('OLD', { ip: '203.0.113.9' });
    old.recovery = (await hello(env, old)).body.recovery;
    const tid = await challenge(env, h, [old], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [old, 1]]);
    // the old phone is lost in the middle of it; the new phone restores its coins
    clock.add(NOSTART);
    const fresh = new Player('NEW', { ip: '203.0.113.10' });
    assert.equal((await hello(env, fresh)).status, 200);
    const moved = await post(env, fresh, '/v1/recover', { code: old.recovery });
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'nostart' });
    assert.equal(moved.body.coins, 400, 'its 200 (the fee back first) and the new phone\'s own 200');
    audit(env);
  });

  test('isDue(): a started room with a roster player who has not entered is due NOSTART after START and not before (a report waits), for NOSTART_DUE, then as any match; without one, no START time or another state, as before', () => {
    const S = T0;
    const D = S + MATCH_MAX;
    assert.equal(isDue('started', D, 0, S + NOSTART - 1, S, 1), false);
    assert.equal(isDue('started', D, 0, S + NOSTART, S, 1), true);
    assert.equal(isDue('started', D, 0, S + NOSTART + NOSTART_DUE - 1, S, 1), true);
    // past the NOSTART moment (R9: the others play on), time alone decides only by a report
    // REPORT_WAIT old or the deadline, as in any match
    assert.equal(isDue('started', D, 0, S + NOSTART + NOSTART_DUE, S, 1), false, 'no report: wait');
    assert.equal(isDue('started', D, S + 14 * MIN, S + 15 * MIN, S, 1), false, 'a fresh report: wait');
    assert.equal(isDue('started', D, S + 14 * MIN, S + 14 * MIN + REPORT_WAIT, S, 1), true);
    assert.equal(isDue('started', D, S + 2 * MIN, S + NOSTART + NOSTART_DUE, S, 1), true, 'an old report');
    assert.equal(isDue('started', D, 0, D, S, 1), true, 'the deadline');
    assert.equal(isDue('started', D, 0, S + NOSTART, S, 0), false, 'every roster player entered');
    // a report REPORT_WAIT old: due when every roster player entered; with one missing, at NOSTART
    assert.equal(isDue('started', D, S + MIN, S + MIN + REPORT_WAIT, S, 0), true);
    assert.equal(isDue('started', D, S + MIN, S + MIN + REPORT_WAIT, S, 1), false, 'the report waits for the one missing');
    assert.equal(isDue('started', D, S + 4 * MIN, S + NOSTART, S, 1), true, 'NOSTART, however fresh the report');
    assert.equal(isDue('started', D, 0, S + NOSTART, 0, 1), false, 'no START time');
    assert.equal(isDue('started', D, 0, S + NOSTART), false, 'the old call without them: as before');
    assert.equal(isDue('open', S + OPEN_MAX, 0, S + NOSTART, 0, 0), false);
    assert.equal(isDue('done', D, 0, D + 1, S, 1), false);
    assert.equal(isDue('started', D, 0, D, S, 0), true, 'the deadline as before');
    assert.equal(isDue('started', D, S + MIN, S + MIN + REPORT_WAIT, S, null), true, 'a missing flag read as NULL is no player missing');
  });
});

describe('the cron\'s query is isDue() in SQL', () => {
  test('random rooms at random moments (seeded): DUE_ROOMS_SQL finds exactly the rooms isDue() calls due', async () => {
    clock.set(T0);
    const env = makeEnv();
    const ps = await players(env, 24, 'U');
    const tids = [];
    for (let i = 0; i < 12; i++) {
      const [h, p] = [ps[2 * i], ps[2 * i + 1]];
      const tid = await challenge(env, h, [p], { fee: 5, code: String(200000 + i) });
      await startWith(env, h, tid, [[h, 0], [p, 1]]);
      tids.push(tid);
    }
    let x = 5;
    const r = () => {
      x = (Math.imul(x, 1103515245) + 12345) >>> 0;
      return x / 4294967296;
    };
    const pick = (a) => a[Math.floor(r() * a.length)];
    const S = T0;
    const times = [0, 1, NOSTART - 1, NOSTART, NOSTART + 1, NOSTART + NOSTART_DUE - 1, NOSTART + NOSTART_DUE, 3 * MIN, 9 * MIN, 17 * MIN, MATCH_MAX - 1, MATCH_MAX];
    let seen = 0;
    for (let round = 0; round < 300; round++) {
      const now = S + pick(times) + pick([0, REPORT_WAIT, 2 * REPORT_WAIT]);
      const want = [];
      for (const tid of tids) {
        const state = pick(['open', 'started', 'started', 'started', 'done', 'refunded']);
        const started = pick([0, S]);
        const deadline = S + pick([MATCH_MAX, OPEN_MAX, 10 * MIN]);
        const first = pick([0, 0, S + pick(times)]);
        const beats = [pick([started, S + 30 * SEC]), pick([started, S + 40 * SEC])];
        env.DB.db.prepare('UPDATE challenges SET state = ?, started = ?, deadline = ?, first_report = ? WHERE tid = ?').run(state, started, deadline, first, tid);
        const es = q(env, "SELECT pid FROM entries WHERE tid = ? AND st = 'in' ORDER BY pid", tid);
        es.forEach((en, k) => env.DB.db.prepare('UPDATE entries SET beat = ?, vote = NULL WHERE tid = ? AND pid = ?').run(beats[k], tid, en.pid));
        const missing = started > 0 && beats.some((b) => b <= started);
        if (isDue(state, deadline, first, now, started, missing)) want.push(tid);
      }
      const got = q(env, DUE_ROOMS_SQL, now, now - REPORT_WAIT, 100, now - NOSTART).map((y) => y.tid);
      assert.deepEqual([...got].sort(), [...want].sort(), `round ${round} at ${now - S}`);
      seen += want.length;
    }
    assert.ok(seen > 300, `${seen} due rooms found`);
  });
});

describe('R9: a roster player who never enters the match', () => {
  // A 1v1 (fee 20): h hosts it and plays (its first beat 30 s after START) and reports its win a
  // minute in; p's app never got the match (no beat since START, no report).
  async function hWaits(env, tag, o = {}) {
    const [h, p] = await players(env, 2, tag);
    const tid = await challenge(env, h, [p], { fee: 20, ...o });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.set(T0 + 30 * SEC);
    assert.equal((await beat(env, h, tid)).body.state, 'started');
    clock.set(T0 + MIN);
    const r = await report(env, h, tid, 0);
    assert.deepEqual([r.status, r.body.settled], [200, false], 'the report waits for p');
    return { h, p, tid };
  }
  // the rooms the cron finds due now
  const due = (env) => {
    const now = Date.now();
    return q(env, DUE_ROOMS_SQL, now, now - REPORT_WAIT, 100, now - NOSTART).map((x) => x.tid);
  };
  const VOID = { win_team: -1, prize_each: 0, winners: [], why: 'noshow' };
  const LINE = 'Refund: TEST ROOM (a player did not join the match)';

  test('a win reported while the other player has not entered is not paid: NOSTART after START the cron voids the match, every fee back to its wallet (the host fee too)', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'Y');
    // mixed wallets: a fee takes DEPOSIT first, then WINNING (h: 5 + 40, p: 3 + 30)
    give(env, h, -195, 40);
    give(env, p, -197, 30);
    const before = [h, p].map((x) => wallet(env, x));
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.set(T0 + 30 * SEC);
    await beat(env, h, tid);
    clock.set(T0 + MIN);
    assert.equal((await report(env, h, tid, 0)).body.settled, false);
    // REPORT_WAIT after the report, where the rule before R9 paid h: neither the cron nor a read
    clock.set(T0 + MIN + REPORT_WAIT);
    assert.deepEqual(due(env), [], 'not due: the report waits for p up to NOSTART');
    await sweep(env);
    assert.equal((await get(env, h, `/v1/t/${tid}`)).body.t.state, 'started');
    assert.equal((await get(env, h, '/v1/lobby')).body.active, tid);
    clock.set(T0 + NOSTART - SEC);
    await sweep(env);
    assert.equal(room(env, tid).state, 'started', "p's phone has NOSTART to load the match");
    clock.set(T0 + NOSTART);
    assert.deepEqual(due(env), [tid]);
    await sweep(env);
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'noshow' });
    assert.deepEqual([h, p].map((x) => wallet(env, x)), before, 'every wallet as before the room, DEPOSIT and WINNING');
    assert.deepEqual(moves(env, h, tid), [{ kind: 'fee', d: -20, w: -15 }, { kind: 'refund', d: 20, w: 15 }]);
    assert.deepEqual(moves(env, p, tid), [{ kind: 'fee', d: -20, w: -17 }, { kind: 'refund', d: 20, w: 17 }]);
    // what each one reads: the TRANSACTIONS line, the room page, the answer to a report sent now
    for (const x of [h, p]) assert.equal((await lastLine(env, x, tid)).reason, LINE);
    assert.deepEqual((await get(env, p, `/v1/t/${tid}`)).body.t.outcome, VOID);
    const late = await report(env, p, tid, 1);
    assert.deepEqual([late.status, late.body.settled, late.body.outcome, late.body.coins, late.body.win_coins], [200, true, VOID, 33, 30]);
    // the cron again: nothing more
    clock.add(5 * MIN);
    await sweep(env);
    assert.equal(refunds(env, tid), 2);
    audit(env);
  });

  test("a member's own call voids it at NOSTART without the cron, whoever calls (the one who played or the one who never came): the lobby, the wallet, the room page, a new room, START sent again", async () => {
    for (const how of ['lobby', 'me', 'page', 'create', 'start']) {
      for (const who of how === 'start' ? ['h'] : ['h', 'p']) {
        clock.set(T0);
        const env = makeEnv();
        const { h, p, tid } = await hWaits(env, `M${how}${who}`);
        const x = who === 'h' ? h : p;
        clock.set(T0 + NOSTART - SEC);
        assert.equal((await get(env, x, '/v1/lobby')).body.active, tid, 'before NOSTART a read decides nothing');
        clock.set(T0 + NOSTART);
        if (how === 'lobby') assert.equal((await get(env, x, '/v1/lobby')).body.active, '');
        else if (how === 'me') {
          const me = (await get(env, x, '/v1/me')).body;
          assert.deepEqual([me.active, me.coins], ['', 200]);
        } else if (how === 'page') assert.equal((await get(env, x, `/v1/t/${tid}`)).body.t.state, 'refunded');
        else if (how === 'create') assert.equal((await post(env, x, '/v1/t/create', { code: '654321', name: 'NEXT', size: 1, fee: 5 })).status, 200);
        else {
          // START sent again (its answer was lost, R7): the room is settled first, then refused
          const r = await post(env, h, `/v1/t/${tid}/start`, roster([[h, 0], [p, 1]]));
          assert.deepEqual([r.status, r.body.err], [409, 'state']);
        }
        assert.deepEqual(room(env, tid), { state: 'refunded', why: 'noshow' }, `${how} by ${who}`);
        audit(env);
      }
    }
  });

  test('the player who had not entered comes before NOSTART: from then on the usual votes decide, and the report that waited counts', async () => {
    const at = (m) => clock.set(T0 + m);
    // a late beat, then a report that agrees: h wins
    at(0);
    let env = makeEnv();
    let r = await hWaits(env, 'La');
    at(2 * MIN);
    assert.equal((await beat(env, r.p, r.tid)).body.state, 'started', 'p is in the match: its vote is waited for');
    at(3 * MIN);
    let x = await report(env, r.p, r.tid, 0);
    assert.deepEqual([x.body.settled, x.body.outcome.why, x.body.outcome.winners], [true, 'votes', [r.h.id]]);
    assert.deepEqual([wallet(env, r.h).coins, wallet(env, r.p).coins], [220, 180]);
    audit(env);
    // a late beat, then a report that does not agree: refunded, the players did not agree
    at(0);
    env = makeEnv();
    r = await hWaits(env, 'Lb');
    at(2 * MIN);
    await beat(env, r.p, r.tid);
    at(3 * MIN);
    x = await report(env, r.p, r.tid, 1);
    assert.deepEqual([x.body.settled, x.body.outcome.why], [true, 'split']);
    assert.deepEqual([wallet(env, r.h).coins, wallet(env, r.p).coins], [200, 200]);
    audit(env);
    // a late report with no beat at all (its match ended within 30 s): decided at once
    at(0);
    env = makeEnv();
    r = await hWaits(env, 'Lc');
    at(2 * MIN);
    x = await report(env, r.p, r.tid, 0);
    assert.deepEqual([x.body.settled, x.body.outcome.why, x.body.coins], [true, 'votes', 180]);
    audit(env);
    // a late beat, then gone (no beat after it, no report): it loses by the votes once its last
    // beat is BEAT_GAP old and h's report REPORT_WAIT old (R11), by the cron
    at(0);
    env = makeEnv();
    r = await hWaits(env, 'Ld');
    at(2 * MIN);
    await beat(env, r.p, r.tid);
    at(2 * MIN + BEAT_GAP);
    await sweep(env);
    assert.equal(room(env, r.tid).state, 'started', 'p may still be playing');
    clock.add(SEC);
    await sweep(env);
    assert.deepEqual(room(env, r.tid), { state: 'done', why: 'votes' });
    assert.deepEqual([wallet(env, r.h).coins, wallet(env, r.p).coins], [220, 180]);
    audit(env);
  });

  test('a player who beat once and then left loses by the votes (R11), also when the report comes after NOSTART', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'E');
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.set(T0 + 30 * SEC);
    await beat(env, h, tid);
    await beat(env, p, tid); // p entered the match, then left it: no beat after this one
    for (let t = MIN; t <= NOSTART + MIN; t += 30 * SEC) {
      clock.set(T0 + t);
      assert.equal((await beat(env, h, tid)).body.state, 'started');
    }
    await sweep(env);
    assert.equal(room(env, tid).state, 'started', 'past NOSTART with nobody missing: nothing is void');
    const r = await report(env, h, tid, 0);
    assert.deepEqual([r.body.settled, r.body.outcome.why, r.body.coins], [true, 'votes', 220]);
    assert.equal(wallet(env, p).coins, 180, 'p lost its fee');
    audit(env);
  });

  // A 2v2 (fee 20) whose roster players in `came` beat 30 s after START; the others never come.
  async function team2(env, tag, came) {
    const ps = await players(env, 4, tag);
    const [a1, a2, b1, b2] = ps;
    const tid = await challenge(env, a1, [a2, b1, b2], { fee: 20, size: 2 });
    await startWith(env, a1, tid, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
    clock.set(T0 + 30 * SEC);
    for (const x of came(ps)) assert.equal((await beat(env, x, tid)).body.state, 'started');
    return { a1, a2, b1, b2, ps, tid };
  }

  test('2v2, mixed wallets: three agree that team 0 won and b2 never came: b2 could not have changed it (3 to 1 with its report), so team 0 is paid at NOSTART, the prize into WINNING; b2 loses its fee as b1 does', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a1, a2, b1, b2] = await players(env, 4, 'Q');
    give(env, a1, -195, 40); // the host: 5 DEPOSIT + 40 WINNING (its fee at START: 5 + 15)
    give(env, b1, -190, 12); // 10 + 12 (its fee at join: 10 + 10)
    const ps = [a1, a2, b1, b2];
    const tid = await challenge(env, a1, [a2, b1, b2], { fee: 20, size: 2 });
    await startWith(env, a1, tid, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
    clock.set(T0 + 30 * SEC);
    for (const x of [a1, a2, b1]) await beat(env, x, tid);
    clock.set(T0 + 2 * MIN);
    for (const x of [a1, a2, b1]) assert.equal((await report(env, x, tid, 0)).body.settled, false, 'three votes of four wait for b2 up to NOSTART');
    clock.set(T0 + NOSTART - SEC);
    await sweep(env);
    assert.equal(room(env, tid).state, 'started');
    clock.set(T0 + NOSTART);
    await sweep(env);
    assert.deepEqual(room(env, tid), { state: 'done', why: 'votes' });
    assert.deepEqual(JSON.parse(q1(env, 'SELECT outcome FROM challenges WHERE tid = ?', tid).outcome).winners, [a1.id, a2.id].sort());
    assert.deepEqual(
      ps.map((x) => wallet(env, x)),
      [
        { coins: 65, win_coins: 65, deposit: 0 },
        { coins: 220, win_coins: 40, deposit: 180 },
        { coins: 2, win_coins: 2, deposit: 0 },
        { coins: 180, win_coins: 0, deposit: 180 },
      ],
    );
    assert.deepEqual(moves(env, a1, tid), [{ kind: 'fee', d: -20, w: -15 }, { kind: 'prize', d: 40, w: 40 }]);
    assert.deepEqual(moves(env, b2, tid), [{ kind: 'fee', d: -20, w: 0 }]);
    assert.equal(refunds(env, tid), 0);
    audit(env);
  });

  test("2v2: b2 never came and b1 says team 1 won, or a draw: with b2's report for team 1 that is 2 to 2, so the match is void at NOSTART, every fee back", async () => {
    for (const b1vote of [1, -1]) {
      clock.set(T0);
      const env = makeEnv();
      const r = await team2(env, `S${b1vote + 1}`, ([a1, a2, b1]) => [a1, a2, b1]);
      clock.set(T0 + 2 * MIN);
      for (const [x, w] of [[r.a1, 0], [r.a2, 0], [r.b1, b1vote]]) assert.equal((await report(env, x, r.tid, w)).body.settled, false);
      clock.set(T0 + NOSTART);
      await sweep(env);
      assert.deepEqual(room(env, r.tid), { state: 'refunded', why: 'noshow' }, `b1 reports ${b1vote}`);
      assert.deepEqual(r.ps.map((x) => wallet(env, x).coins), [200, 200, 200, 200]);
      for (const x of r.ps) assert.equal((await lastLine(env, x, r.tid)).reason, LINE);
      audit(env);
    }
  });

  test('2v2: a whole team never came: void at NOSTART with no report (no report can make a side win), or with the reports of the two who came', async () => {
    for (const reported of [false, true]) {
      clock.set(T0);
      const env = makeEnv();
      const r = await team2(env, `W${reported ? 1 : 0}`, ([a1, a2]) => [a1, a2]);
      if (reported) {
        clock.set(T0 + 2 * MIN);
        for (const x of [r.a1, r.a2]) assert.equal((await report(env, x, r.tid, 0)).body.settled, false);
      }
      clock.set(T0 + NOSTART);
      await sweep(env);
      assert.deepEqual(room(env, r.tid), { state: 'refunded', why: 'noshow' });
      assert.deepEqual(r.ps.map((x) => wallet(env, x).coins), [200, 200, 200, 200]);
      audit(env);
    }
  });

  test('2v2: one player of each team never came: the two who did play on past NOSTART (the cron leaves the room after NOSTART_DUE), and their reports decide with each missing one counting against the other team', async () => {
    for (const [a1vote, b1vote, want] of [
      [0, 0, { state: 'done', why: 'votes' }],
      [1, 1, { state: 'done', why: 'votes' }],
      [0, 1, { state: 'refunded', why: 'split' }],
    ]) {
      clock.set(T0);
      const env = makeEnv();
      const r = await team2(env, `H${a1vote}${b1vote}`, ([a1, , b1]) => [a1, b1]);
      clock.set(T0 + NOSTART);
      assert.deepEqual(due(env), [r.tid], 'NOSTART: due');
      await sweep(env);
      assert.equal(room(env, r.tid).state, 'started', 'either team can still win: the match is on');
      clock.set(T0 + NOSTART + NOSTART_DUE - SEC);
      assert.deepEqual(due(env), [r.tid]);
      clock.set(T0 + NOSTART + NOSTART_DUE);
      assert.deepEqual(due(env), [], 'past the NOSTART moment the room takes no place in the cron\'s batch');
      assert.equal((await get(env, r.a1, '/v1/lobby')).body.active, r.tid);
      // the two play on, beating, and report at the end
      for (let t = NOSTART + NOSTART_DUE; t <= 20 * MIN; t += 30 * SEC) {
        clock.set(T0 + t);
        for (const x of [r.a1, r.b1]) assert.equal((await beat(env, x, r.tid)).body.state, 'started');
      }
      assert.equal((await report(env, r.a1, r.tid, a1vote)).body.settled, false, "b1 is still in the match: its vote is waited for");
      const last = await report(env, r.b1, r.tid, b1vote);
      assert.equal(last.body.settled, true);
      assert.deepEqual(room(env, r.tid), want, `${a1vote} ${b1vote}`);
      const coins = r.ps.map((x) => wallet(env, x).coins);
      if (want.state === 'refunded') assert.deepEqual(coins, [200, 200, 200, 200]);
      else if (a1vote === 0) assert.deepEqual(coins, [220, 220, 180, 180], 'the prize to both players of team 0, a2 too');
      else assert.deepEqual(coins, [180, 180, 220, 220]);
      audit(env);
    }
  });

  test("the void's read saw b2 missing; b2's report or beat lands before the void's batch: the void is not written; the next settle decides on what is there (b2 in the match)", async () => {
    for (const late of ['report', 'beat']) {
      clock.set(T0);
      const env = makeEnv();
      const r = await team2(env, `GV${late}`, ([a1, a2, b1]) => [a1, a2, b1]);
      clock.set(T0 + 2 * MIN);
      for (const [x, w] of [[r.a1, 0], [r.a2, 0], [r.b1, 1]]) await report(env, x, r.tid, w);
      clock.set(T0 + NOSTART + SEC);
      const seen = await loadSnap(env, r.tid); // b2 missing: 2 to 2 with it, so 'noshow'
      if (late === 'report') setVote(env, r.tid, r.b2, 0);
      else setBeat(env, r.tid, r.b2);
      assert.deepEqual(await settleSnap(env, seen, Date.now()), { done: false, raced: true });
      assert.deepEqual([room(env, r.tid).state, refunds(env, r.tid)], ['started', 0]);
      // b2's report: 3 to 1. b2's beat alone: b2 is in the match, but with 3 of 4 reported and the
      // first report REPORT_WAIT old, a player who has not reported holds nothing back (the votes
      // rule): 2 to 1 of those present
      await sweep(env);
      assert.deepEqual(room(env, r.tid), { state: 'done', why: 'votes' }, late);
      assert.deepEqual(r.ps.map((p) => wallet(env, p).coins), [220, 220, 180, 180]);
      assert.equal(refunds(env, r.tid), 0);
      audit(env);
    }
  });

  test("the payout's read saw b2 missing; b2's beat or report lands before its batch: not written; the next settle decides on what is there, once", async () => {
    for (const late of ['beat', 'report']) {
      clock.set(T0);
      const env = makeEnv();
      const r = await team2(env, `GP${late}`, ([a1, a2, b1]) => [a1, a2, b1]);
      clock.set(T0 + 2 * MIN);
      for (const x of [r.a1, r.a2, r.b1]) await report(env, x, r.tid, 0);
      clock.set(T0 + NOSTART + SEC);
      const seen = await loadSnap(env, r.tid); // 3 to 1 with b2 counted for team 1: team 0 is paid
      if (late === 'beat') setBeat(env, r.tid, r.b2);
      else setVote(env, r.tid, r.b2, 1);
      assert.deepEqual(await settleSnap(env, seen, Date.now()), { done: false, raced: true });
      assert.deepEqual(room(env, r.tid).state, 'started');
      await sweep(env);
      assert.deepEqual(room(env, r.tid), { state: 'done', why: 'votes' }, late);
      assert.deepEqual(r.ps.map((p) => wallet(env, p).coins), [220, 220, 180, 180]);
      assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE ref = ? AND kind = 'prize'", r.tid).n, 2);
      audit(env);
    }
  });

  test("b2's beat and the cron at the same moment, where b2 missing makes it void: void once or paid once, never both", async () => {
    // (the cron a little later each round, so the two interleave in many ways: either can win)
    for (let i = 0; i < 10; i++) {
      clock.set(T0);
      const env = makeEnv();
      const r = await team2(env, `CC${i}`, ([a1, a2, b1]) => [a1, a2, b1]);
      clock.set(T0 + 2 * MIN);
      for (const [x, w] of [[r.a1, 0], [r.a2, 0], [r.b1, 1]]) await report(env, x, r.tid, w);
      clock.set(T0 + NOSTART + SEC);
      const call = beat(env, r.b2, r.tid);
      for (let k = 0; k < i; k++) await new Promise((res) => setImmediate(res));
      await Promise.all([call, sweep(env)]);
      const st = room(env, r.tid);
      const prizes = q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE ref = ? AND kind = 'prize'", r.tid).n;
      if (st.state === 'refunded') {
        // the void came first: b2's beat changes nothing
        assert.deepEqual([st.why, refunds(env, r.tid), prizes], ['noshow', 4, 0]);
      } else {
        // b2's beat came first: b2 is in the match, the votes of those present decide (2 to 1)
        assert.deepEqual([st, refunds(env, r.tid), prizes], [{ state: 'done', why: 'votes' }, 0, 2]);
      }
      audit(env);
    }
  });

  test("the host is the one who never came (its app went to the background at START): void, its fee back to its wallets too; the other player's own beat does it", async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'Z');
    give(env, h, -195, 40);
    const before = [h, p].map((x) => wallet(env, x));
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.set(T0 + 30 * SEC);
    await beat(env, p, tid);
    clock.set(T0 + MIN);
    assert.equal((await report(env, p, tid, 1)).body.settled, false);
    clock.set(T0 + NOSTART);
    assert.equal((await beat(env, p, tid)).body.state, 'refunded');
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'noshow' });
    assert.deepEqual([h, p].map((x) => wallet(env, x)), before);
    assert.deepEqual(moves(env, h, tid), [{ kind: 'fee', d: -20, w: -15 }, { kind: 'refund', d: 20, w: 15 }]);
    audit(env);
  });

  test("the missing player's beat or report lands between the void's read and its batch: the void is not written, the match goes on, the votes decide", async () => {
    for (const late of ['beat', 'report']) {
      clock.set(T0);
      const env = makeEnv();
      const { h, p, tid } = await hWaits(env, `G${late}`);
      clock.set(T0 + NOSTART + SEC);
      const seen = await loadSnap(env, tid); // the cron's read: p missing, so 'noshow'
      if (late === 'beat') setBeat(env, tid, p);
      else setVote(env, tid, p, 0);
      assert.deepEqual(await settleSnap(env, seen, Date.now()), { done: false, raced: true });
      assert.deepEqual([room(env, tid).state, refunds(env, tid)], ['started', 0], late);
      // what comes next decides on what is there: p is in the match
      await sweep(env);
      if (late === 'beat') {
        assert.equal(room(env, tid).state, 'started', "p is in: its vote is waited for");
        assert.equal((await report(env, p, tid, 0)).body.outcome.why, 'votes');
      }
      assert.deepEqual(room(env, tid), { state: 'done', why: 'votes' }, late);
      assert.deepEqual([wallet(env, h).coins, wallet(env, p).coins], [220, 180]);
      audit(env);
    }
  });

  test("the missing player's beat or report and the cron at the same moment: void once or on, never both", async () => {
    // (the cron a little later each round, so the two interleave in many ways: either can win)
    for (const late of ['beat', 'report']) {
      for (let i = 0; i < 12; i++) {
        clock.set(T0);
        const env = makeEnv();
        const { p, tid } = await hWaits(env, `C${late}${i}`);
        clock.set(T0 + NOSTART + SEC);
        const call = late === 'beat' ? beat(env, p, tid) : report(env, p, tid, 0);
        for (let k = 0; k < i; k++) await new Promise((r) => setImmediate(r));
        const [b] = await Promise.all([call, sweep(env)]);
        const r = room(env, tid);
        if (r.state === 'refunded') {
          // the void came first: the late call changes nothing
          assert.deepEqual([r.why, refunds(env, tid)], ['noshow', 2]);
          if (late === 'beat') assert.deepEqual([b.status, b.body.err], [409, 'state']);
          else assert.deepEqual([b.status, b.body.settled, b.body.outcome], [200, true, VOID]);
        } else {
          // p came first: nothing refunded, the match goes on (a report decides it at once)
          assert.equal(refunds(env, tid), 0);
          if (late === 'beat') assert.deepEqual([r.state, b.body.state], ['started', 'started']);
          else assert.deepEqual([r, b.body.outcome.why], [{ state: 'done', why: 'votes' }, 'votes']);
        }
        audit(env);
      }
    }
  });

  test('RESTORE COINS from a phone whose old account never entered a match the host played: busy until NOSTART, then the room is void first and the coins move with its fee back', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h] = await players(env, 1, 'RH');
    const old = new Player('OLDP', { ip: '203.0.113.19' });
    old.recovery = (await hello(env, old)).body.recovery;
    const tid = await challenge(env, h, [old], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [old, 1]]);
    clock.set(T0 + 30 * SEC);
    await beat(env, h, tid);
    // the old phone was lost at START; the new phone restores its coins
    const fresh = new Player('NEWP', { ip: '203.0.113.20' });
    assert.equal((await hello(env, fresh)).status, 200);
    clock.set(T0 + NOSTART - SEC);
    const early = await post(env, fresh, '/v1/recover', { code: old.recovery });
    assert.deepEqual([early.status, early.body.err], [409, 'busy']);
    clock.set(T0 + NOSTART);
    const moved = await post(env, fresh, '/v1/recover', { code: old.recovery });
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'noshow' });
    assert.equal(moved.body.coins, 400, "its 200 (the fee back first) and the new phone's own 200");
    assert.equal(wallet(env, h).coins, 200);
    audit(env);
  });

  test("what every live app shows: 1.12 the refund's kind and the results line of a refund (win_team -1), 1.13 and 1.14 the reason, which with any default room name fits the 64 characters 1.13 keeps", async () => {
    clock.set(T0);
    const env = makeEnv();
    const name = "ABCDEFGHIJKLMN'S ROOM"; // the game's name for a room left unnamed by a host with the longest player name (14)
    const { h, p, tid } = await hWaits(env, 'D', { name });
    clock.set(T0 + NOSTART);
    await sweep(env);
    const line = await lastLine(env, p, tid);
    assert.equal(line.reason, `Refund: ${name} (a player did not join the match)`);
    assert.ok(line.reason.length <= 64, `${line.reason.length} characters`);
    assert.equal(line.kind, 'refund');
    const page = (await get(env, h, `/v1/t/${tid}`)).body;
    assert.deepEqual([page.t.state, page.t.outcome.win_team, page.me.st], ['refunded', -1, 'refunded']);
    audit(env);
  });
});

describe('R7: START sent again', () => {
  test('the same roster, in any order: START\'s answer again; nothing is taken or refunded twice', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p1, p2] = await players(env, 3, 'S');
    give(env, h, -190, 25); // the host's fee: 10 DEPOSIT + 10 WINNING
    const tid = await challenge(env, h, [p1, p2], { fee: 20, size: 2 });
    const first = await startWith(env, h, tid, [[h, 0], [p1, 1]]);
    assert.deepEqual([first.pot, first.coins, first.win_coins], [40, 15, 15]);
    clock.add(3 * SEC);
    const again = await post(env, h, `/v1/t/${tid}/start`, roster([[p1, 1], [h, 0]]));
    assert.equal(again.status, 200, JSON.stringify(again.body));
    assert.deepEqual([again.body.pot, again.body.coins, again.body.win_coins], [40, 15, 15]);
    assert.deepEqual(moves(env, h, tid), [{ kind: 'fee', d: -20, w: -10 }], 'the host fee once');
    assert.deepEqual(moves(env, p2, tid), [{ kind: 'fee', d: -20, w: 0 }, { kind: 'refund', d: 20, w: 0 }], 'the left-out player refunded once');
    assert.equal(q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid).started, T0, 'the match keeps its START time');
    audit(env);
  });

  test('two STARTs at the same moment (in every order the requests interleave): both get the same answer; the room started once', async () => {
    for (let round = 0; round < 6; round++) {
      clock.set(T0);
      const env = makeEnv();
      const [h, p1, p2] = await players(env, 3, `T${round}`);
      const tid = await challenge(env, h, [p1, p2], { fee: 20, size: 2 });
      const body = roster([[h, 0], [p1, 1]]);
      const first = post(env, h, `/v1/t/${tid}/start`, body);
      for (let i = 0; i < round; i++) await new Promise((r) => setImmediate(r)); // the second one comes a little later each round
      const [a, b] = await Promise.all([first, post(env, h, `/v1/t/${tid}/start`, body)]);
      assert.deepEqual([a.status, b.status], [200, 200], JSON.stringify([a.body, b.body]));
      for (const x of [a, b]) assert.deepEqual([x.body.pot, x.body.coins, x.body.win_coins], [40, 180, 0], `round ${round}`);
      assert.equal(moves(env, h, tid).length, 1, 'the host fee once');
      assert.equal(moves(env, p2, tid).length, 2, 'p2 refunded once');
      audit(env);
    }
  });

  test('another roster or other teams, another room\'s host, or a room that ended: refused as before', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p1, p2] = await players(env, 3, 'U');
    const tid = await challenge(env, h, [p1, p2], { fee: 20, size: 2 });
    await startWith(env, h, tid, [[h, 0], [p1, 1]]);
    const refused = async (p, pairs) => {
      const r = await post(env, p, `/v1/t/${tid}/start`, roster(pairs));
      return [r.status, r.body.err];
    };
    assert.deepEqual(await refused(h, [[h, 1], [p1, 0]]), [409, 'state'], 'other teams');
    assert.deepEqual(await refused(h, [[h, 0], [p2, 1]]), [409, 'state'], 'a player who was left out');
    assert.deepEqual(await refused(h, [[h, 0], [p1, 1], [p2, 1]]), [409, 'state'], 'one more');
    assert.deepEqual(await refused(p1, [[h, 0], [p1, 1]]), [403, 'host']);
    clock.add(MIN);
    await report(env, h, tid, 0);
    await report(env, p1, tid, 0);
    assert.equal(room(env, tid).state, 'done');
    assert.deepEqual(await refused(h, [[h, 0], [p1, 1]]), [409, 'state'], 'the match ended');
    assert.equal(moves(env, h, tid).length, 2, 'the host fee once, the prize once');
    audit(env);
  });

  test('sent again once nobody entered within NOSTART: the room is refunded then, and START gets 409 "state"', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [h, p] = await players(env, 2, 'L');
    const tid = await challenge(env, h, [p], { fee: 20 });
    await startWith(env, h, tid, [[h, 0], [p, 1]]);
    clock.add(NOSTART);
    const r = await post(env, h, `/v1/t/${tid}/start`, roster([[h, 0], [p, 1]]));
    assert.deepEqual([r.status, r.body.err], [409, 'state']);
    assert.deepEqual(room(env, tid), { state: 'refunded', why: 'nostart' });
    assert.deepEqual([wallet(env, h).coins, wallet(env, p).coins], [200, 200]);
    audit(env);
  });
});
