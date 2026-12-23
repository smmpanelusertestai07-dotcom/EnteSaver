// Money safety: fees, refunds, prizes and recovery, alone and racing each other.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { ALLOW_PAID_STAKES, FEES, MATCH_MAX, OPEN_MAX, QUIT_WAIT } from '../src/config.js';
import { loadSnap, settleSnap, settleTid } from '../src/settle.js';
import {
  MIN,
  Player,
  SEC,
  T0,
  audit,
  challenge,
  clock,
  coins,
  get,
  hello,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  startWith,
  sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(90);
});
after(() => clock.restore());

// gives (or takes) coins the way an operator would: a balance change with its 'admin' ledger row
function setCoins(env, p, n, paid = null) {
  const a = q1(env, 'SELECT coins, paid_coins FROM accounts WHERE id = ?', p.id);
  const pd = paid === null ? 0 : paid - a.paid_coins;
  env.DB.db
    .prepare("INSERT INTO ledger (pid, d, pd, kind, ref, at, bal) VALUES (?, ?, ?, 'admin', 'test', ?, ?)")
    .run(p.id, n - a.coins, pd, Date.now(), n);
  env.DB.db.prepare('UPDATE accounts SET coins = ?, paid_coins = paid_coins + ? WHERE id = ?').run(n, pd, p.id);
}

const live = (env, p) => q(env, "SELECT tid FROM entries WHERE pid = ? AND st IN ('paid', 'in')", p.id);
const st = (env, tid) => q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state;
const roster = (...pairs) => ({ roster: pairs.map(([p, team]) => ({ id: p.id, team })) });

// a small seeded random source (the same run every time)
function rng(seed) {
  let s = seed >>> 0;
  const next = () => {
    s = (s + 0x6d2b79f5) >>> 0;
    let x = s;
    x = Math.imul(x ^ (x >>> 15), x | 1);
    x ^= x + Math.imul(x ^ (x >>> 7), x | 61);
    return ((x ^ (x >>> 14)) >>> 0) / 4294967296;
  };
  next.int = (n) => Math.floor(next() * n);
  next.pick = (a) => a[next.int(a.length)];
  next.shuffle = (a) => {
    const out = [...a];
    for (let i = out.length - 1; i > 0; i--) {
      const j = next.int(i + 1);
      [out[i], out[j]] = [out[j], out[i]];
    }
    return out;
  };
  return next;
}

describe('fees and refunds', () => {
  test('create: the host needs the fee but pays nothing yet (no ledger row); 402 "coins"; 409 "busy"', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const r = await post(env, a, '/v1/t/create', { code: '000001', name: 'ROOM', size: 2, fee: 50, rules: '[3]', public: true, pw: true });
    assert.equal(r.status, 200);
    assert.equal(r.body.coins, 200);
    assert.deepEqual(q(env, "SELECT d FROM ledger WHERE pid = ? AND kind = 'fee'", a.id), []);
    const busy = await post(env, a, '/v1/t/create', { code: '000002', name: 'ROOM', size: 1, fee: 5 });
    assert.deepEqual([busy.status, busy.body.err], [409, 'busy']);
    setCoins(env, b, 19);
    const poor = await post(env, b, '/v1/t/create', { code: '000003', name: 'ROOM', size: 1, fee: 20 });
    assert.deepEqual([poor.status, poor.body.err, coins(env, b)], [402, 'coins', 19]);
    const page = await get(env, b, `/v1/t/${r.body.tid}`);
    assert.deepEqual(
      { ...page.body.t, now: 0 },
      {
        tid: r.body.tid, host: a.id, host_name: 'P1', name: 'ROOM', code: '000001', fee: 50, size: 2, paid: 1, total: 4, pw: true,
        rules: '[3]', created: T0, invited: 0, app: 'godot', state: 'open', started: 0, ended: 0, pot: 0, outcome: null, deadline: T0 + OPEN_MAX, now: 0,
      },
    );
    assert.deepEqual(page.body.players, [{ id: a.id, name: 'P1', team: -1, st: 'paid', prize: 0 }]);
    assert.equal(page.body.me, null);
    audit(env);
  });

  test('join: pays the fee; repeating it changes nothing; 409 "full", "busy", "state"; 402 "coins"', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c, d] = await players(env, 4);
    const tid = await challenge(env, a, [], { fee: 30 });
    const j = await post(env, b, `/v1/t/${tid}/join`);
    assert.deepEqual([j.status, j.body.coins], [200, 170]);
    assert.equal((await post(env, b, `/v1/t/${tid}/join`)).body.coins, 170, 'a repeated join is free');
    assert.equal((await post(env, a, `/v1/t/${tid}/join`)).body.coins, 200, 'the host is in already (and pays at the start)');
    const full = await post(env, c, `/v1/t/${tid}/join`);
    assert.deepEqual([full.status, full.body.err], [409, 'full']);
    const other = await challenge(env, c, [], { fee: 30, code: '999999' });
    const busy = await post(env, b, `/v1/t/${other}/join`);
    assert.deepEqual([busy.status, busy.body.err], [409, 'busy']);
    setCoins(env, d, 29);
    const poor = await post(env, d, `/v1/t/${other}/join`);
    assert.deepEqual([poor.status, poor.body.err], [402, 'coins']);
    assert.equal((await post(env, a, `/v1/t/0123456789abcdef/join`)).body.err, 'none');
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    setCoins(env, d, 100);
    assert.equal((await post(env, d, `/v1/t/${tid}/join`)).body.err, 'state');
    audit(env);
  });

  test('leave: the fee comes back (once); the host\'s leave cancels; no leaving a started match', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c] = await players(env, 3);
    const tid = await challenge(env, a, [b, c], { fee: 10, size: 2 });
    const l = await post(env, b, `/v1/t/${tid}/leave`);
    assert.deepEqual([l.status, l.body.coins], [200, 200]);
    assert.equal((await post(env, b, `/v1/t/${tid}/leave`)).body.coins, 200, 'a repeated leave gives nothing more');
    assert.equal((await post(env, b, `/v1/t/${tid}/join`)).body.coins, 190, 'and one can join again');
    const h = await post(env, a, `/v1/t/${tid}/leave`);
    assert.deepEqual([h.status, h.body.coins, st(env, tid)], [200, 200, 'refunded']);
    assert.deepEqual([coins(env, b), coins(env, c)], [200, 200]);
    const tid2 = await challenge(env, a, [b], { fee: 10, code: '121212' });
    await startWith(env, a, tid2, [[a, 0], [b, 1]]);
    for (const p of [a, b]) assert.deepEqual([(await post(env, p, `/v1/t/${tid2}/leave`)).status], [409]);
    audit(env);
  });

  test('cancel: the host only, open only; everybody\'s fee back, once', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c] = await players(env, 3);
    const tid = await challenge(env, a, [b, c], { fee: 20, size: 2 });
    assert.deepEqual([(await post(env, b, `/v1/t/${tid}/cancel`)).body.err], ['host']);
    const r = await post(env, a, `/v1/t/${tid}/cancel`);
    assert.deepEqual([r.status, r.body.coins], [200, 200]);
    assert.equal((await post(env, a, `/v1/t/${tid}/cancel`)).status, 200);
    assert.deepEqual([coins(env, a), coins(env, b), coins(env, c)], [200, 200, 200]);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'refund'").n, 2, 'the host paid nothing, so gets no refund row');
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM ledger WHERE pid = ?', a.id).n, 1, 'a cancel cuts nothing from the host');
    assert.equal((await post(env, b, `/v1/t/${tid}/join`)).body.err, 'state');
    audit(env);
  });

  test('start: host only, open only, every roster player paid (409 "unpaid" + ids), size limits; the rest refunded', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c, d, e] = await players(env, 5);
    const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
    assert.equal((await post(env, b, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]))).body.err, 'host');
    const unpaid = await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [e, 1], [b, 1]));
    assert.deepEqual([unpaid.status, unpaid.body.err, unpaid.body.ids], [409, 'unpaid', [e.id]]);
    assert.equal((await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 0], [c, 0], [d, 1]))).body.err, 'bad', 'at most size a team');
    await post(env, d, `/v1/t/${tid}/leave`);
    assert.deepEqual((await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [d, 1]))).body.ids, [d.id], 'left: unpaid');
    await post(env, d, `/v1/t/${tid}/join`);
    // a 1 v 1 out of four who paid: c and d get their fee back
    const s = await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]));
    assert.deepEqual([s.status, s.body.pot], [200, 20]);
    assert.deepEqual([a, b, c, d].map((p) => coins(env, p)), [190, 190, 200, 200]);
    const page = (await get(env, c, `/v1/t/${tid}`)).body;
    assert.deepEqual([page.t.state, page.t.pot, page.t.paid, page.t.started, page.t.deadline, page.me.st], ['started', 20, 2, T0, T0 + MATCH_MAX, 'refunded']);
    // started: the same START again gets its answer and changes nothing (MONEY_AUTO R7); another roster is 409 "state"
    const again = await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]));
    assert.deepEqual([again.status, again.body.pot, again.body.coins], [200, 20, 190]);
    assert.equal((await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [c, 1]))).body.err, 'state');
    assert.deepEqual([a, b, c, d].map((p) => coins(env, p)), [190, 190, 200, 200]);
    // c and d are free again
    assert.equal((await post(env, c, '/v1/t/create', { code: '777777', name: 'NEXT', size: 1, fee: 5 })).status, 200);
    audit(env);
  });

  test('start: the host pays the fee now, once; 402 "coins" (nothing changed) when the host is short', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await challenge(env, a, [b], { fee: 50 });
    setCoins(env, a, 49);
    const short = await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]));
    assert.deepEqual([short.status, short.body.err, st(env, tid), coins(env, a), coins(env, b)], [402, 'coins', 'open', 49, 150]);
    setCoins(env, a, 120);
    const s = await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]));
    assert.deepEqual([s.status, s.body.pot, s.body.coins, coins(env, a)], [200, 100, 70, 70]);
    assert.deepEqual(q(env, "SELECT d, kind, bal FROM ledger WHERE pid = ? AND kind = 'fee'", a.id), [{ d: -50, kind: 'fee', bal: 70 }]);
    const again = await post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]));
    assert.deepEqual([again.status, again.body.pot, again.body.coins], [200, 100, 70], 'START again: its answer (MONEY_AUTO R7)');
    assert.equal(coins(env, a), 70, 'charged once');
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE pid = ? AND kind = 'fee'", a.id)[0].n, 1);
    audit(env);
  });

  test('beat and result: roster players only, started only', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c] = await players(env, 3);
    const tid = await challenge(env, a, [b, c], { fee: 5, size: 2 });
    assert.equal((await post(env, b, `/v1/t/${tid}/beat`)).body.err, 'state');
    assert.equal((await post(env, b, `/v1/t/${tid}/result`, { win_team: 0 })).body.err, 'state');
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    assert.deepEqual([(await post(env, c, `/v1/t/${tid}/beat`)).body.err, (await post(env, c, `/v1/t/${tid}/result`, { win_team: 1 })).body.err], ['player', 'player']);
    assert.equal((await post(env, b, `/v1/t/${tid}/beat`)).body.state, 'started');
    audit(env);
  });
});

describe('races', () => {
  test('no double pay: every result, read, beat and sweep at once, in many orders', async () => {
    for (let round = 0; round < 12; round++) {
      clock.set(T0);
      const r = rng(round + 1);
      const env = makeEnv();
      const ps = await players(env, 5);
      const [a1, a2, b1, b2, x] = ps;
      const tid = await challenge(env, a1, [a2, b1, b2], { fee: 20, size: 2 });
      await startWith(env, a1, tid, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
      clock.add(2 * MIN);
      for (const p of [a1, a2, b1, b2]) await post(env, p, `/v1/t/${tid}/beat`); // all four still playing
      clock.add(20 * SEC);
      const calls = [
        () => post(env, a1, `/v1/t/${tid}/result`, { win_team: 0 }),
        () => post(env, a2, `/v1/t/${tid}/result`, { win_team: 0 }),
        () => post(env, b1, `/v1/t/${tid}/result`, { win_team: 0 }),
        () => post(env, b2, `/v1/t/${tid}/result`, { win_team: 1 }),
        () => get(env, x, `/v1/t/${tid}`),
        () => get(env, a1, `/v1/t/${tid}`),
        () => post(env, b2, `/v1/t/${tid}/beat`),
        () => sweep(env),
        () => settleTid(env, tid, Date.now()),
        () => get(env, b1, '/v1/me'),
      ];
      await Promise.all(r.shuffle(calls).map((f) => f()));
      await sweep(env);
      assert.equal(st(env, tid), 'done');
      assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'prize'").n, 2);
      assert.deepEqual([a1, a2, b1, b2].map((p) => coins(env, p)), [220, 220, 180, 180]);
      audit(env);
    }
  });

  test('no double pay: a settle working from an old read changes nothing', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a1, a2, b1, b2] = await players(env, 4);
    const tid = await challenge(env, a1, [a2, b1, b2], { fee: 10, size: 2 });
    await startWith(env, a1, tid, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
    // three votes stored directly (no settle yet): team 0 has 3 of 4; b2 is in the match (a beat
    // since START: while a roster player has not entered it, every vote waits until NOSTART after
    // START, MONEY_AUTO R9)
    const at = T0 + 30 * SEC;
    env.DB.db.prepare('UPDATE entries SET vote = 0, voted = ?, beat = ? WHERE tid = ? AND pid IN (?, ?, ?)').run(at, at, tid, a1.id, a2.id, b1.id);
    env.DB.db.prepare('UPDATE entries SET beat = ? WHERE tid = ? AND pid = ?').run(at, tid, b2.id);
    env.DB.db.prepare('UPDATE challenges SET first_report = ? WHERE tid = ?').run(at, tid);
    const s1 = await loadSnap(env, tid);
    const s2 = await loadSnap(env, tid);
    assert.equal((await settleSnap(env, s1, at)).done, true);
    assert.deepEqual(await settleSnap(env, s2, at), { done: false, raced: true });
    assert.deepEqual(await settleSnap(env, s1, at), { done: false, raced: true });
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind IN ('prize', 'refund')").n, 2);
    audit(env);

    // a vote that arrives between the read and the write voids that write (decided again later)
    const tid2 = await challenge(env, b2, [a1, a2, b1], { fee: 10, size: 2, code: '424242' });
    await startWith(env, b2, tid2, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
    env.DB.db.prepare('UPDATE entries SET vote = 1, voted = ?, beat = ? WHERE tid = ? AND pid IN (?, ?, ?)').run(at, at, tid2, a1.id, b1.id, b2.id);
    env.DB.db.prepare('UPDATE entries SET beat = ? WHERE tid = ? AND pid = ?').run(at, tid2, a2.id);
    env.DB.db.prepare('UPDATE challenges SET first_report = ? WHERE tid = ?').run(at, tid2);
    const old = await loadSnap(env, tid2);
    env.DB.db.prepare('UPDATE entries SET vote = 0, voted = ? WHERE tid = ? AND pid = ?').run(at, tid2, a2.id);
    assert.deepEqual(await settleSnap(env, old, at), { done: false, raced: true });
    assert.equal(st(env, tid2), 'started');
    assert.equal((await settleTid(env, tid2, at)).done, true); // 3 of 4 for team 1 all the same
    assert.equal(st(env, tid2), 'done');
    audit(env);
  });

  test('no double refund: cancel, leaves, reads, lobbies and the sweep at once on a timed-out challenge', async () => {
    for (let round = 0; round < 12; round++) {
      clock.set(T0);
      const r = rng(100 + round);
      const env = makeEnv();
      const [a, b, c] = await players(env, 3);
      const tid = await challenge(env, a, [b, c], { fee: 40, size: 2 });
      clock.add(OPEN_MAX + (round % 2) * MIN);
      const calls = [
        () => post(env, a, `/v1/t/${tid}/cancel`),
        () => post(env, a, `/v1/t/${tid}/leave`),
        () => post(env, b, `/v1/t/${tid}/leave`),
        () => post(env, c, `/v1/t/${tid}/leave`),
        () => get(env, c, `/v1/t/${tid}`),
        () => get(env, b, '/v1/lobby?since=0'),
        () => get(env, a, '/v1/me'),
        () => sweep(env),
        () => sweep(env),
        () => post(env, b, `/v1/t/${tid}/start`, roster([a, 0], [b, 1])),
      ];
      const out = await Promise.all(r.shuffle(calls).map((f) => f()));
      for (const o of out) if (o && o.status) assert.ok([200, 403, 409].includes(o.status), JSON.stringify(o.body));
      assert.deepEqual([st(env, tid), coins(env, a), coins(env, b), coins(env, c)], ['refunded', 200, 200, 200]);
      assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'refund'").n, 2);
      audit(env);
    }
  });

  test('a start racing a leave: the leaver is refunded once and is not in the pot', async () => {
    for (let round = 0; round < 8; round++) {
      clock.set(T0);
      const env = makeEnv();
      const [a, b, c] = await players(env, 3);
      const tid = await challenge(env, a, [b, c], { fee: 10, size: 2 });
      const calls = [() => post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1], [c, 1])), () => post(env, c, `/v1/t/${tid}/leave`)];
      const [s, l] = await Promise.all(round % 2 ? calls.map((f) => f()) : calls.reverse().map((f) => f()).reverse());
      const state = st(env, tid);
      if (state === 'started') {
        assert.equal(q1(env, 'SELECT pot FROM challenges WHERE tid = ?', tid).pot, 30);
        assert.equal(l.status, 409);
      } else {
        assert.deepEqual([s.body.err, s.body.ids], ['unpaid', [c.id]]);
        assert.equal(coins(env, c), 200);
      }
      audit(env);
    }
  });

  test('no negative balance and one active challenge, even for joins and creates at once', async () => {
    for (let round = 0; round < 10; round++) {
      clock.set(T0);
      const r = rng(200 + round);
      const env = makeEnv();
      const [a, b, c, d] = await players(env, 4);
      const t1 = await challenge(env, b, [], { fee: 10 });
      const t2 = await challenge(env, c, [], { fee: 10, code: '200002' });
      const t3 = await challenge(env, d, [], { fee: 10, code: '300003' });
      setCoins(env, a, 15);
      const calls = [
        () => post(env, a, `/v1/t/${t1}/join`),
        () => post(env, a, `/v1/t/${t2}/join`),
        () => post(env, a, `/v1/t/${t3}/join`),
        () => post(env, a, '/v1/t/create', { code: '400004', name: 'MINE', size: 1, fee: 10 }),
        () => post(env, a, '/v1/t/create', { code: '500005', name: 'MINE', size: 1, fee: 5 }),
      ];
      const out = await Promise.all(r.shuffle(calls).map((f) => f()));
      assert.equal(out.filter((o) => o.status === 200).length, 1, JSON.stringify(out.map((o) => o.body.err)));
      assert.equal(live(env, a).length, 1);
      // a join pays now (15 - 10); a create pays nothing until the start
      assert.ok([5, 15].includes(coins(env, a)), String(coins(env, a)));
      audit(env);
    }
  });
});

describe('conservation', () => {
  test('random play (seeded): balances + escrow = coins given, after every step', async () => {
    clock.set(T0);
    const r = rng(7);
    const env = makeEnv();
    const ps = await players(env, 7);
    const tids = [];
    let n = 0;
    let kicked = 0;
    // Every pick goes by the order things were made (rowid), never by an id: the ids are random
    // (the players' keys, the rooms' tids), so the same seed plays the same game every run.
    // Most calls go to a room that is still alive; a few to any room ever made (refused calls).
    const live = () => q(env, "SELECT tid FROM challenges WHERE state IN ('open', 'started') ORDER BY rowid").map((x) => x.tid);
    const pickTid = () => {
      const l = live();
      return l.length && r() < 0.8 ? r.pick(l) : tids.length ? r.pick(tids) : '0123456789abcdef';
    };
    // The phones of the matches in progress (started before now) beat and report, but for the one
    // player of a match whose app never got it (the first match and a quarter of the others: from
    // NOSTART after START the match is decided without it, void when it was the only one of its
    // side, MONEY_AUTO R9, unless a stray call of that player brings it in). The phones of a match
    // mostly agree on who won, as real ones do;
    // any player's stray beat or report on any room is noise.
    const away = new Map();
    const truth = new Map();
    const inMatch = () => q(env, "SELECT tid FROM challenges WHERE state = 'started' AND started < ? ORDER BY rowid", Date.now()).map((x) => x.tid);
    const phones = (t) => {
      const roster = q(env, "SELECT pid FROM entries WHERE tid = ? AND st = 'in' ORDER BY rowid", t).map((x) => ps.find((y) => y.id === x.pid));
      if (!away.has(t)) away.set(t, away.size === 0 || r() < 0.25 ? r.pick(roster).id : '');
      return roster.filter((x) => x.id !== away.get(t));
    };
    const stray = () => (r() < 0.15 ? { win_team: r.pick([0, 1]), cheat: true } : { win_team: r.pick([0, 0, 1, 1, -1]) });
    const played = (t) => {
      if (!truth.has(t)) truth.set(t, r.pick([0, 1]));
      const x = r();
      return x < 0.1 ? { win_team: r.pick([0, 1]), cheat: true } : x < 0.8 ? { win_team: truth.get(t) } : { win_team: r.pick([0, 1, -1]) };
    };
    const one = () => {
      const p = r.pick(ps);
      const tid = pickTid();
      const k = r.int(16);
      if (k === 0) return post(env, p, '/v1/t/create', { code: String(100000 + r.int(900000)), name: `R${n++}`, size: r.pick([1, 2, 4]), fee: r.pick(FEES), public: r() < 0.8 }).then((x) => {
        if (x.body.tid) tids.push(x.body.tid);
        return x;
      });
      if (k <= 2) return post(env, p, `/v1/t/${tid}/join`);
      if (k === 3) return post(env, p, `/v1/t/${tid}/leave`);
      if (k === 4) return post(env, p, `/v1/t/${tid}/cancel`);
      if (k === 5) {
        const ent = q(env, "SELECT pid FROM entries WHERE tid = ? AND st = 'paid' ORDER BY rowid", tid).map((x) => x.pid);
        const host = ps.find((x) => x.id === q1(env, 'SELECT host FROM challenges WHERE tid = ?', tid)?.host) || p;
        const pick = r.shuffle(ent).slice(0, 2 + r.int(Math.max(1, ent.length - 1)));
        return post(env, host, `/v1/t/${tid}/start`, { roster: pick.map((id, i) => ({ id, team: i % 2 })) });
      }
      if (k === 6) return Promise.all(inMatch().flatMap((t) => phones(t).map((x) => post(env, x, `/v1/t/${t}/beat`))));
      if (k === 7) return post(env, p, `/v1/t/${tid}/beat`);
      if (k === 8) return post(env, p, `/v1/t/${tid}/result`, stray());
      if (k === 9) {
        // a match ends on a phone that played it
        const on = inMatch();
        if (!on.length) return post(env, p, `/v1/t/${tid}/result`, stray());
        const t = r.pick(on);
        return post(env, r.pick(phones(t)), `/v1/t/${t}/result`, played(t));
      }
      if (k === 10) return get(env, p, `/v1/t/${tid}`);
      if (k === 11) return get(env, p, r() < 0.5 ? '/v1/me' : '/v1/lobby?since=0');
      if (k === 12) return post(env, p, `/v1/t/${tid}/invite`);
      if (k === 13) return sweep(env);
      if (k === 14) {
        const host = ps.find((x) => x.id === q1(env, 'SELECT host FROM challenges WHERE tid = ?', tid)?.host) || p;
        return post(env, host, `/v1/t/${tid}/kick`, { id: r.pick(ps).id }).then((x) => {
          kicked += x.status === 200 ? 1 : 0;
          return x;
        });
      }
      return hello(env, p);
    };
    for (let step = 0; step < 400; step++) {
      const many = r() < 0.3 ? 2 + r.int(4) : 1;
      await Promise.all(Array.from({ length: many }, one));
      if (r() < 0.25) clock.add(r() < 0.1 ? (5 + r.int(30)) * MIN : r.int(90) * SEC);
      audit(env);
    }
    const ends = Object.fromEntries(q(env, 'SELECT state, COUNT(*) AS n FROM challenges GROUP BY state').map((x) => [x.state, x.n]));
    assert.ok(ends.done > 0 && ends.refunded > 0 && kicked > 0, JSON.stringify([ends, kicked]));
    // Each ended match against who was in it (a roster player's beat and vote stay as they were at
    // the end): 'nostart' exactly when nobody of one side came (R8, R9). Any other match is decided
    // by the votes of those who came: a player's absence never makes it void while another one of
    // his side is in it (there is no 'noshow' any more), and a side is paid only with more than half
    // of the reports (cheats dropped) for it and one of them from the other side, or when nobody of
    // the other side was there any more (no report, no beat for QUIT_WAIT).
    const ended = q(
      env,
      `SELECT c.tid, json_extract(c.outcome, '$.why') AS why, json_extract(c.outcome, '$.win_team') AS win,
         COUNT(*) AS roster, SUM(e.vote IS NULL AND e.beat <= c.started) AS away,
         COUNT(DISTINCT CASE WHEN e.vote IS NOT NULL OR e.beat > c.started THEN e.team END) AS sides,
         SUM(e.vote IS NOT NULL AND e.cheat = 0) AS reports,
         SUM(e.vote IS NOT NULL AND e.cheat = 0 AND e.vote = json_extract(c.outcome, '$.win_team')) AS forWin,
         SUM(e.vote IS NOT NULL AND e.cheat = 0 AND e.team <> e.vote AND e.vote = json_extract(c.outcome, '$.win_team')) AS agreed,
         SUM(e.team <> json_extract(c.outcome, '$.win_team')
           AND CASE WHEN e.vote IS NULL THEN e.beat > c.started AND e.beat >= c.ended - ${QUIT_WAIT} ELSE e.cheat = 0 END) AS there
       FROM challenges c JOIN entries e ON e.tid = c.tid AND e.team >= 0
       WHERE c.started > 0 AND c.state IN ('done', 'refunded') GROUP BY c.tid`,
    );
    for (const x of ended) {
      assert.equal(x.why === 'nostart', x.sides < 2, JSON.stringify(x));
      assert.notEqual(x.why, 'noshow', JSON.stringify(x));
      if (x.why === 'votes') assert.ok(2 * x.forWin > x.reports && (x.agreed > 0 || x.there === 0), JSON.stringify(x));
    }
    const whys = new Set(ended.map((x) => x.why));
    const partly = ended.filter((x) => x.away > 0 && x.away < x.roster).map((x) => x.why);
    assert.ok(whys.has('votes') && partly.length > 0, `a match paid out by the votes and one a roster player never entered: ${[...whys]}; ${partly}`);
  });
});

describe('legal guard', () => {
  test('ALLOW_PAID_STAKES is on; leftover paid_coins (from before) still never pay an entry fee', async () => {
    assert.equal(ALLOW_PAID_STAKES, true);
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    setCoins(env, a, 5, 500);
    const tid = await challenge(env, b, [], { fee: 10 });
    const join = await post(env, a, `/v1/t/${tid}/join`);
    const make = await post(env, a, '/v1/t/create', { code: '654321', name: 'PAID?', size: 1, fee: 10 });
    assert.deepEqual([join.body.err, make.body.err], ['coins', 'coins']);
    setCoins(env, a, 10);
    assert.equal((await post(env, a, `/v1/t/${tid}/join`)).status, 200);
    assert.deepEqual(q1(env, 'SELECT coins, paid_coins FROM accounts WHERE id = ?', a.id), { coins: 0, paid_coins: 500 });
    assert.equal((await get(env, a, '/v1/me')).body.paid_coins, 500);
    audit(env);
  });
});

describe('recovery', () => {
  test('moves the coins once (both kinds, with ledger rows) and closes the old account', async () => {
    clock.set(T0);
    const env = makeEnv();
    const old = new Player('OLD', { ip: '192.0.2.1' });
    const code = (await hello(env, old)).body.recovery;
    const [b, c] = await players(env, 2);
    setCoins(env, old, 260, 7);
    const r = await post(env, b, '/v1/recover', { code: code.toLowerCase().replaceAll('-', ' ') });
    assert.deepEqual([r.status, r.body.coins], [200, 460]);
    assert.deepEqual(q1(env, 'SELECT coins, paid_coins, closed, moved_to, rec_hash FROM accounts WHERE id = ?', old.id), {
      coins: 0, paid_coins: 0, closed: 1, moved_to: b.id, rec_hash: null,
    });
    assert.equal(q1(env, 'SELECT paid_coins FROM accounts WHERE id = ?', b.id).paid_coins, 7);
    assert.deepEqual(q(env, "SELECT pid, d, pd, kind, ref, bal FROM ledger WHERE kind LIKE 'recover%' ORDER BY n"), [
      { pid: b.id, d: 260, pd: 7, kind: 'recover_in', ref: old.id, bal: 460 },
      { pid: old.id, d: -260, pd: -7, kind: 'recover_out', ref: b.id, bal: 0 },
    ]);
    for (const p of [b, c]) assert.deepEqual([(await post(env, p, '/v1/recover', { code })).body.err], ['code']);
    assert.equal((await get(env, old, '/v1/me')).body.err, 'closed');
    assert.deepEqual((await get(env, b, '/v1/me')).body.ledger[0], { d: 260, w: 0, kind: 'recover_in', ref: old.id, at: T0, bal: 460 });
    audit(env);
  });

  test('own code: 409 "self"; no such code: 404 "code"; old account in a live challenge: 409 "busy"', async () => {
    clock.set(T0);
    const env = makeEnv();
    const a = new Player('A', { ip: '192.0.2.10' });
    const code = (await hello(env, a)).body.recovery;
    const [b] = await players(env, 1);
    assert.equal((await post(env, a, '/v1/recover', { code })).body.err, 'self');
    assert.equal((await post(env, b, '/v1/recover', { code: 'ABCD-EFGH-JKLM' })).body.err, 'code');
    const tid = await challenge(env, a, [], { fee: 20 });
    assert.equal((await post(env, b, '/v1/recover', { code })).body.err, 'busy');
    // once the challenge timed out, the recovery settles it first and moves everything
    clock.add(OPEN_MAX);
    const r = await post(env, b, '/v1/recover', { code });
    assert.deepEqual([r.status, r.body.coins, st(env, tid)], [200, 400, 'refunded']);
    audit(env);
  });

  test('two recoveries of one code at once: exactly one moves the coins', async () => {
    for (let round = 0; round < 6; round++) {
      clock.set(T0);
      const env = makeEnv();
      const a = new Player('A', { ip: '192.0.2.20' });
      const code = (await hello(env, a)).body.recovery;
      const [b, c, d] = await players(env, 3);
      const out = await Promise.all([b, c, d].map((p) => post(env, p, '/v1/recover', { code })));
      assert.deepEqual(out.map((o) => o.status).sort(), [200, 404, 404]);
      assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'recover_in'").n, 1);
      assert.deepEqual([b, c, d].map((p) => coins(env, p)).sort(), [200, 200, 400]);
      audit(env);
    }
  });
});

describe('D1 budget (free plan)', () => {
  test('each call is a handful of D1 round trips', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const count = async (f) => {
      const before = env.DB.calls;
      const r = await f();
      assert.equal(r.status, 200, JSON.stringify(r.body));
      return env.DB.calls - before;
    };
    const tid = (await post(env, a, '/v1/t/create', { code: '101010', name: 'Q', size: 1, fee: 5 })).body.tid;
    const used = {
      hello: await count(() => hello(env, a)),
      lobby: await count(() => get(env, b, '/v1/lobby?since=0')),
      me: await count(() => get(env, b, '/v1/me')),
      open: await count(() => get(env, b, '/v1/t/open')),
      join: await count(() => post(env, b, `/v1/t/${tid}/join`)),
      start: await count(() => post(env, a, `/v1/t/${tid}/start`, roster([a, 0], [b, 1]))),
      beat: await count(() => post(env, a, `/v1/t/${tid}/beat`)),
      read: await count(() => get(env, b, `/v1/t/${tid}`)),
      result1: await count(() => post(env, a, `/v1/t/${tid}/result`, { win_team: 0 })),
      result2: await count(() => post(env, b, `/v1/t/${tid}/result`, { win_team: 0 })),
    };
    for (const [k, n] of Object.entries(used)) assert.ok(n <= 6, `${k}: ${n} round trips`);
    assert.ok(used.lobby <= 3 && used.me <= 3, JSON.stringify(used));
    void SEC;
  });
});
