// A paid match's result needs both sides (SERVER.txt DECIDING A CHALLENGE, MONEY_AUTO.txt R8, R9):
// whole matches played through the API by every kind of player, the order the cron reads the rooms
// in, then random matches by property. (The rule as a pure function: settle.test.mjs. The online
// referee's rooms: match.test.mjs.)
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { CRON_BATCH, MATCH_MAX, NOSTART, QUIT_WAIT, REPORT_WAIT } from '../src/config.js';
import { DUE_ROOMS_SQL, dueParams } from '../src/settle.js';
import { MIN, Player, SEC, T0, audit, challenge, clock, coins, get, hello, makeEnv, makeKeys, newKey, post, q, q1, startWith, sweep } from './helpers.mjs';

const FEE = 50;
const KEYS = []; // the same 12 keys in every database here
before(async () => {
  clock.set(T0);
  await makeKeys(12);
  for (let i = 0; i < 12; i++) KEYS.push(newKey());
});
after(() => clock.restore());

const at = (s) => clock.set(T0 + s * SEC);

// `n` players who said hello, with the keys from `from` on.
async function crowd(env, n, from = 0) {
  const out = [];
  for (let i = from; i < from + n; i++) {
    const p = new Player(`P${i + 1}`, { key: KEYS[i], ip: `198.51.100.${i + 1}` });
    assert.equal((await hello(env, p)).status, 200);
    out.push(p);
  }
  return out;
}

// A paid room started at T0 with n0 players on side 0 (the first of them hosts) and n1 on side 1.
async function started(n0, n1) {
  clock.set(T0);
  const env = makeEnv();
  const ps = await crowd(env, n0 + n1);
  const size = [1, 2, 4].find((s) => s >= Math.max(n0, n1));
  const tid = await challenge(env, ps[0], ps.slice(1), { size, fee: FEE });
  await startWith(env, ps[0], tid, ps.map((p, i) => [p, i < n0 ? 0 : 1]));
  return { env, ps, tid, sides: [ps.slice(0, n0), ps.slice(n0)] };
}
const beat = (m, ...ps) => Promise.all(ps.flat().map((p) => post(m.env, p, `/v1/t/${m.tid}/beat`)));
const say = async (m, p, win_team, cheat) => (await post(m.env, p, `/v1/t/${m.tid}/result`, cheat ? { win_team, cheat } : { win_team })).body;
const page = async (m, p = m.ps[0]) => (await get(m.env, p, `/v1/t/${m.tid}`)).body.t;
const net = (m, ps = m.ps) => ps.map((p) => coins(m.env, p) - 200);
// The room as the database has it: "started", or how it ended and how many seconds after START.
function room(m) {
  const c = q1(m.env, 'SELECT state, outcome, started, ended FROM challenges WHERE tid = ?', m.tid);
  if (c.state === 'started') return 'started';
  const o = JSON.parse(c.outcome);
  return `${c.state} ${o.why} ${o.win_team} at ${(c.ended - c.started) / SEC}`;
}
// Time alone settles: the cron, a player's own read, or both at the same moment.
const settlers = {
  cron: (m) => sweep(m.env),
  read: (m, p) => page(m, p),
  both: (m, p) => Promise.all([sweep(m.env), page(m, p)]),
};
// The room is over: the fee of each player on its roster (m.ps) came back once, or went once into
// the prize of the side that won.
function closed(m, how) {
  const rows = q(m.env, "SELECT pid, kind, COUNT(*) AS n FROM ledger WHERE ref = ? AND kind <> 'fee' GROUP BY pid, kind", m.tid)
    .filter((r) => m.ps.some((p) => p.id === r.pid));
  assert.deepEqual(rows.filter((r) => r.n !== 1), [], how);
  const c = q1(m.env, 'SELECT state, outcome FROM challenges WHERE tid = ?', m.tid);
  const want = c.state === 'done' ? JSON.parse(c.outcome).winners.map((id) => `${id} prize`) : m.ps.map((p) => `${p.id} refund`);
  assert.deepEqual(rows.map((r) => `${r.pid} ${r.kind}`).sort(), want.sort(), how);
  assert.equal(net(m).reduce((a, b) => a + b, 0), 0, how);
  audit(m.env);
}
const zeros = (m) => m.ps.map(() => 0);

describe('a side of which nobody came', () => {
  test('every fee comes back NOSTART after START, the host\'s too, whatever the other side reported: 1v1, 2v2, 4v4, either side, by the cron, a player\'s read and both at once', async () => {
    for (const [n0, n1] of [[1, 1], [2, 2], [4, 4], [2, 1]]) {
      for (const gone of [0, 1]) {
        const how = ['cron', 'read', 'both'][(n0 + gone) % 3];
        const label = `${n0}v${n1}, side ${gone} never came, settled by ${how}`;
        const m = await started(n0, n1);
        const [here, away] = [m.sides[1 - gone], m.sides[gone]];
        at(30);
        await beat(m, here);
        // (who is on the roster cannot leave a started room)
        assert.equal((await post(m.env, away.at(-1), `/v1/t/${m.tid}/leave`)).status, 409, label);
        at(60);
        for (const p of here) assert.equal((await say(m, p, 1 - gone)).settled, false, label);
        for (let s = 90; s < NOSTART / SEC; s += 30) {
          at(s);
          await beat(m, here);
          assert.equal((await page(m, away[0])).state, 'started', label);
        }
        clock.set(T0 + NOSTART - 1);
        await settlers[how](m, here[0]);
        assert.equal(room(m), 'started', label);
        clock.set(T0 + NOSTART);
        await settlers[how](m, here[0]);
        assert.equal(room(m), 'refunded nostart -1 at 300', label);
        assert.deepEqual(net(m), zeros(m), label);
        closed(m, label);
      }
    }
  });

  test('...and when the side that came has not reported yet, plays on or left again: nothing waits for a report', async () => {
    for (const last of [30, 270]) {
      const m = await started(2, 2);
      for (let s = 30; s <= last; s += 60) {
        at(s);
        await beat(m, m.sides[0]);
      }
      clock.set(T0 + NOSTART);
      await settlers.both(m, m.ps[1]);
      assert.equal(room(m), 'refunded nostart -1 at 300', `last beat at ${last} s`);
      closed(m);
    }
  });

  test('one player of that side is enough, his first beat a second before NOSTART too: the match is played and pays the winners', async () => {
    for (const [n0, n1] of [[1, 1], [2, 2], [4, 4]]) {
      for (const win of [0, 1]) {
        const label = `${n0}v${n1}, side ${win} wins`;
        const m = await started(n0, n1);
        const late = m.sides[1][0];
        for (let s = 30; s < 299; s += 60) {
          at(s);
          await beat(m, m.sides[0]);
        }
        at(299);
        await beat(m, late);
        for (let s = 300; s < 480; s += 60) {
          at(s);
          await beat(m, m.sides[0], late);
          await settlers.both(m, m.ps[0]);
          assert.equal(room(m), 'started', label);
        }
        at(480);
        for (const p of [...m.sides[0], late]) await say(m, p, win);
        assert.equal(room(m), `done votes ${win} at 480`, label);
        const prize = (FEE * (n0 + n1)) / m.sides[win].length - FEE;
        assert.deepEqual(net(m), m.ps.map((p) => (m.sides[win].includes(p) ? prize : -FEE)), label);
        closed(m, label);
      }
    }
  });
});

describe('a side is paid with a vote of the other side, or once nobody of the other side is there', () => {
  // the end of a match: at 6:00 everybody who is still there reports
  async function play(size, { early = [], left = [], win = 1, together = false }) {
    const m = await started(size, size);
    const stays = m.ps.filter((p, i) => !left.includes(i));
    at(5);
    for (const i of early) await say(m, m.ps[i], 1 - win);
    for (let s = 30; s < 360; s += 30) {
      at(s);
      await beat(m, s <= 60 ? m.ps : stays);
      if (s % 60 === 0) await settlers.both(m, m.ps[early[0] ?? 0]);
      assert.equal(room(m), 'started', `${s} s`);
    }
    at(360);
    const honest = stays.filter((p) => !early.includes(m.ps.indexOf(p)));
    if (together) {
      await Promise.all(honest.map((p) => say(m, p, win)));
    } else {
      for (const p of honest) {
        await say(m, p, win);
        clock.add(400);
      }
    }
    for (let i = 0; i < 8 && room(m) === 'started'; i++) {
      clock.add(MIN);
      await settlers.both(m, honest[0]);
    }
    return m;
  }

  test('a whole side that reports its own win from the start is not paid for it: DUO, SQUAD and 1v1, the others\' reports one after another or at the same moment', async () => {
    for (const together of [false, true]) {
      for (const [size, early] of [[1, [0]], [2, [0, 1]], [4, [0, 1, 2, 3]]]) {
        const label = `${size} a side, together ${together}`;
        const m = await play(size, { early, together });
        assert.match(room(m), /^refunded split -1 at 36[0-9.]+$/, label);
        assert.deepEqual(net(m), zeros(m), label);
        closed(m, label);
      }
    }
  });

  test('...but one report of that side for the winners is enough: 1 of 2 and 3 of 4 report their own win, the winners are paid', async () => {
    for (const together of [false, true]) {
      for (const [size, early] of [[2, [0]], [4, [0, 1]], [4, [0, 1, 2]]]) {
        const label = `${size} a side, ${early.length} against, together ${together}`;
        const m = await play(size, { early, together });
        assert.match(room(m), /^done votes 1 at 36[0-9.]+$/, label);
        assert.deepEqual(net(m), m.ps.map((p, i) => (i < size ? -FEE : FEE)), label);
        closed(m, label);
      }
    }
  });

  test('a mate who left the match has no vote: the reports of the players who stayed disagree, every fee comes back', async () => {
    // side 0 reports its own win from the start; of side 1, which wins, one player left after a minute
    let m = await play(2, { early: [0, 1], left: [3] });
    assert.match(room(m), /^refunded split -1/);
    closed(m);
    // the same with three of four, and the fourth gone: the four of side 1 against three
    m = await play(4, { early: [0, 1, 2], left: [3] });
    assert.match(room(m), /^refunded split -1/);
    closed(m);
    // of the side that lost one left and the other reports its own win
    m = await play(2, { early: [0], left: [1] });
    assert.match(room(m), /^refunded split -1/);
    assert.deepEqual(net(m), zeros(m));
    closed(m);
    // both of them left: the winners are paid, once
    m = await play(2, { early: [], left: [0, 1] });
    assert.match(room(m), /^done votes 1/);
    assert.deepEqual(net(m), [-FEE, -FEE, FEE, FEE]);
    closed(m);
  });

  test('an uneven room: the votes of the bigger side alone never pay it while the other side is there', async () => {
    for (const n of [2, 4]) {
      for (const lone of ['says he won', 'says he lost', 'says nothing', 'left']) {
        const label = `${n} against 1, who ${lone}`;
        const m = await started(n, 1);
        const [big, one] = [m.sides[0], m.sides[1][0]];
        at(30);
        await beat(m, m.ps);
        at(31);
        for (const p of big) assert.equal((await say(m, p, 0)).settled, false, label);
        for (let s = 60; s <= 240; s += 60) {
          at(s);
          if (lone !== 'left' || s === 60) await beat(m, one);
          await settlers.both(m, big[0]);
          assert.equal(room(m), 'started', `${label}, ${s} s`);
        }
        if (lone === 'says he won') await say(m, one, 1);
        if (lone === 'says he lost') await say(m, one, 0);
        for (let s = 300; s <= MATCH_MAX / SEC && room(m) === 'started'; s += 60) {
          at(s);
          if (lone === 'says nothing') await beat(m, one);
          await settlers.both(m, big[0]);
        }
        const want = {
          'says he won': 'refunded split -1 at 240',
          'says he lost': 'done votes 0 at 240',
          'says nothing': `refunded unconfirmed -1 at ${MATCH_MAX / SEC}`,
          left: `done votes 0 at ${60 + QUIT_WAIT / SEC + 60}`, // the first read past QUIT_WAIT after his last beat
        }[lone];
        assert.equal(room(m), want, label);
        const pot = FEE * (n + 1); // floor(pot / n) each, the rest to the winner with the lowest id
        const low = big.map((p) => p.id).sort()[0];
        const paid = [...big.map((p) => Math.floor(pot / n) + (p.id === low ? pot % n : 0) - FEE), -FEE];
        assert.deepEqual(net(m), want.startsWith('done') ? paid : zeros(m), label);
        closed(m, label);
      }
    }
  });

  test('a player left out at START has no vote: his fee came back, and the smaller side of the three who play counts as a side', async () => {
    clock.set(T0);
    const env = makeEnv();
    const ps = await crowd(env, 4);
    const tid = await challenge(env, ps[0], ps.slice(1), { size: 2, fee: FEE });
    await startWith(env, ps[0], tid, [[ps[0], 0], [ps[1], 0], [ps[2], 1]]);
    const m = { env, tid, ps: ps.slice(0, 3), sides: [ps.slice(0, 2), [ps[2]]] };
    assert.equal(coins(env, ps[3]), 200);
    at(30);
    await beat(m, m.ps);
    assert.equal((await post(env, ps[3], `/v1/t/${tid}/beat`)).status, 403);
    at(31);
    for (const p of m.sides[0]) await say(m, p, 0);
    assert.equal((await post(env, ps[3], `/v1/t/${tid}/result`, { win_team: 1 })).status, 403);
    assert.equal(room(m), 'started');
    at(90);
    await say(m, ps[2], 1);
    assert.equal(room(m), 'refunded split -1 at 90');
    assert.deepEqual(net(m), [0, 0, 0]);
    closed(m);
  });
});

describe('QUIT_WAIT: a player whose beats stop can still come back for that long', () => {
  test('beats that do not arrive for 1, 2 or 4 minutes take nobody\'s vote: 1v1, one report from the start, the other player reports at the end', async () => {
    for (const gap of [60, 120, 240]) {
      const label = `${gap} s without a beat`;
      const m = await started(1, 1);
      const [a, b] = m.ps;
      at(5);
      await say(m, a, 0);
      for (let s = 30; s < 600; s += 30) {
        at(s);
        // (a reads all the time: his read settles a due room before b's beat)
        await page(m, a);
        if (s % 60 === 0) await sweep(m.env);
        assert.equal(room(m), 'started', `${label}, ${s} s`);
        if (s <= 120 || s > 120 + gap) await beat(m, b);
      }
      at(600);
      await say(m, b, 1);
      assert.equal(room(m), 'refunded split -1 at 600', label);
      assert.deepEqual(net(m), [0, 0], label);
      closed(m, label);
    }
  });

  test('the other player left for good: the report pays QUIT_WAIT after his last beat, once, by the cron and a read at the same moment', async () => {
    for (const how of ['cron', 'read', 'both']) {
      const m = await started(1, 1);
      const [gone, winner] = m.ps;
      for (const s of [30, 60]) {
        at(s);
        await beat(m, m.ps);
      }
      at(90);
      assert.equal((await say(m, winner, 1)).settled, false, how);
      const end = T0 + 60 * SEC + QUIT_WAIT;
      for (const t of [T0 + 210 * SEC, end - SEC, end]) {
        clock.set(t);
        await settlers[how](m, winner);
        assert.equal(room(m), 'started', `${how}, ${(t - T0) / SEC} s`);
      }
      clock.set(end + 1);
      await settlers[how](m, winner);
      assert.equal(room(m), `done votes 1 at ${(end + 1 - T0) / SEC}`, how);
      assert.deepEqual(net(m), [-FEE, FEE], how);
      // his beat and his report come too late: nothing changes, nothing is paid again
      const [r] = await beat(m, gone);
      assert.deepEqual([r.status, r.body.err], [409, 'state'], how);
      assert.deepEqual([(await say(m, gone, 0)).outcome.win_team, net(m)], [1, [-FEE, FEE]], how);
      closed(m, how);
    }
  });

  test('the same at the deadline: beats missing just then are waited for, and a beat after it ends the match without a result', async () => {
    const D = MATCH_MAX / SEC;
    for (const back of [true, false]) {
      const m = await started(1, 1);
      const [a, b] = m.ps;
      at(60);
      await say(m, a, 0);
      for (let s = 60; s <= D - 120; s += 60) {
        at(s);
        await beat(m, b);
      }
      for (const s of [D - 1, D, D + 1, D + 60]) {
        at(s);
        await settlers.both(m, a);
        assert.equal(room(m), 'started', `back ${back}, ${s} s`);
      }
      if (back) {
        at(D + 90);
        await beat(m, b);
        assert.equal(room(m), `refunded unconfirmed -1 at ${D + 90}`);
      } else {
        clock.set(T0 + (D - 120) * SEC + QUIT_WAIT + 1);
        await settlers.both(m, a);
        assert.match(room(m), /^done votes 0 at /);
        assert.ok(QUIT_WAIT <= 5 * MIN, 'the end of the longest match: the deadline and QUIT_WAIT');
      }
      closed(m, `back ${back}`);
    }
  });
});

describe('the order the cron reads the due rooms in', () => {
  const state = (env, tid) => {
    const c = q1(env, 'SELECT state, outcome FROM challenges WHERE tid = ?', tid);
    return c.outcome ? `${c.state} ${JSON.parse(c.outcome).why}` : c.state;
  };
  // CRON_BATCH 1v1 rooms and one more, each with its own two players
  async function rooms() {
    clock.set(T0);
    const env = makeEnv();
    const ps = await crowd(env, 2 * (CRON_BATCH + 1));
    const go = async (i) => {
      const [a, b] = ps.slice(2 * i, 2 * i + 2);
      const tid = await challenge(env, a, [b], { fee: FEE });
      await startWith(env, a, tid, [[a, 0], [b, 1]]);
      return { env, tid, ps: [a, b] };
    };
    const full = [];
    for (let i = 0; i < CRON_BATCH; i++) full.push(await go(i));
    return { env, full, go };
  }

  test('a full batch of rooms that wait for a player who left (QUIT_WAIT) does not hold back a room time decides', async () => {
    const { env, full, go } = await rooms();
    at(30);
    for (const m of full) await beat(m, m.ps);
    at(600);
    const late = await go(CRON_BATCH);
    for (const s of [610, 640, 670, 700, 730]) {
      at(s);
      for (const m of full) await beat(m, m.ps);
    }
    at(620);
    await beat(late, late.ps[0]);
    await say(late, late.ps[0], 0);
    at(750);
    for (const m of full) await say(m, m.ps[0], 0);
    // the late room: nobody of side 1 came, NOSTART is over at 900 s; the others wait until 1030 s
    at(930);
    assert.ok(q(env, DUE_ROOMS_SQL, ...dueParams(Date.now(), 100)).length > CRON_BATCH);
    await sweep(env);
    assert.equal(state(env, late.tid), 'refunded nostart');
    assert.deepEqual(full.map((m) => state(env, m.tid)), full.map(() => 'started'));
    at(1230);
    await sweep(env);
    assert.deepEqual(full.map((m) => state(env, m.tid)), full.map(() => 'done votes'));
    audit(env);
  });

  test('...nor does a full batch of rooms a player holds open by playing on, at the very moment NOSTART ends; the side that came may have reported or not', async () => {
    for (const reports of [true, false]) {
      for (const extra of [0, 1, SEC]) {
        const label = `NOSTART + ${extra} ms, reported ${reports}`;
        const { env, full, go } = await rooms();
        at(30);
        for (const m of full) await beat(m, m.ps);
        at(60);
        for (const m of full) await say(m, m.ps[0], 0);
        const late = await go(CRON_BATCH);
        for (let s = 90; s <= 360; s += 30) {
          at(s);
          for (const m of full) await beat(m, m.ps[1]);
          if (s < 360) await beat(late, late.ps[0]); // (its own beat at 360 s would settle that room)
          if (s === 240 && reports) await say(late, late.ps[0], 0);
        }
        clock.set(T0 + MIN + NOSTART + extra);
        assert.equal(state(env, late.tid), 'started', label);
        const due = q(env, DUE_ROOMS_SQL, ...dueParams(Date.now(), 100)).map((r) => r.tid);
        assert.deepEqual([due.length, due[0]], [CRON_BATCH + 1, late.tid], label);
        await sweep(env);
        assert.equal(state(env, late.tid), 'refunded nostart', label);
        assert.deepEqual(full.map((m) => state(env, m.tid)), full.map(() => 'started'), label);
        audit(env);
      }
    }
  });
});

describe('random matches by property', () => {
  function rnd(seed) {
    let x = seed >>> 0;
    const r = () => {
      x = (x + 0x6d2b79f5) >>> 0;
      let y = x;
      y = Math.imul(y ^ (y >>> 15), y | 1);
      y ^= y + Math.imul(y ^ (y >>> 7), y | 61);
      return ((y ^ (y >>> 14)) >>> 0) / 4294967296;
    };
    r.int = (n) => Math.floor(r() * n);
    r.pick = (a) => a[r.int(a.length)];
    return r;
  }
  // What each kind of player does in a match that ends at `end` s with `win` (0, 1; -1 a draw):
  // [[second, 'beat' | 'vote', vote?], ...]. honest: there to the end, reports what happened;
  // gap: the same, some minutes of his beats do not arrive; late: the same, his first beat late;
  // own: reports his own side's win, early or at the end; silent: there, never reports;
  // quit: leaves in the middle; away: never comes.
  function acts(r, kind, side, end, win) {
    const out = [];
    const beats = (from, to, not = () => false) => {
      for (let s = from; s < to; s += 60) if (!not(s)) out.push([s, 'beat']);
    };
    const first = 20 + r.int(20);
    const done = end + r.int(9);
    if (kind === 'away') return out;
    if (kind === 'honest' || kind === 'gap' || kind === 'late') {
      const from = r.int(end);
      const long = 60 + r.int(180);
      beats(kind === 'late' ? 60 + r.int(230) : first, end, (s) => kind === 'gap' && s > from && s < from + long);
      out.push([done, 'vote', win]);
    } else if (kind === 'own') {
      const early = r() < 0.6 ? 3 + r.int(end - 3) : done;
      beats(first, end + r.int(300));
      out.push([early, 'vote', side]);
    } else if (kind === 'silent') {
      beats(first, end + r.int(900));
    } else {
      beats(first, first + r.int(end));
    }
    return out;
  }
  const KINDS = ['honest', 'honest', 'honest', 'gap', 'late', 'own', 'own', 'silent', 'quit', 'away'];

  test('no side is paid without a vote of the other side while one of it is there; a side nobody came of gives every fee back; matches with one honest loser pay the winner; nothing is settled twice and no coin is made or lost', async () => {
    const r = rnd(22);
    const seen = { agreed: 0, alone: 0, back: 0, nostart: 0, honest: 0 };
    for (let i = 0; i < 96; i++) {
      const size = r.pick([1, 1, 2, 2, 4]);
      const n1 = r() < 0.15 ? 1 + r.int(size) : size;
      const end = 100 + r.int(500);
      const win = r.pick([0, 1, 0, 1, 0, 1, -1]);
      const sides = [size, n1];
      // of four matches: one of honest players, with own reports of less than the whole losing side;
      // one with a whole side of one kind; two of any kinds
      const fair = i % 4 === 0 && win !== -1;
      const whole = i % 4 === 1 ? r.int(2) : -1;
      const one = r.pick(['away', 'quit', 'own', 'silent']);
      const kinds = [];
      for (const side of [0, 1]) {
        const own = fair && side !== win ? r.int(sides[side]) : 0;
        for (let k = 0; k < sides[side]; k++) {
          if (fair) kinds.push(k < own ? 'own' : r.pick(['honest', 'gap', 'late']));
          else if (whole >= 0) kinds.push(side === whole ? one : r.pick(['honest', 'own', 'gap']));
          else kinds.push(r.pick(KINDS));
        }
      }
      const m = await started(size, n1);
      const todo = m.ps.flatMap((p, k) => acts(r, kinds[k], k < size ? 0 : 1, end, win).map(([s, what, v]) => ({ s, p, what, v })));
      todo.sort((x, y) => x.s - y.s);
      const info = JSON.stringify({ i, size, n1, end, win, kinds });
      let next = 60 + r.int(60);
      const settle = async (s) => {
        clock.set(T0 + s * SEC);
        await settlers.both(m, r.pick(m.ps));
      };
      for (const x of todo) {
        for (; next < x.s && room(m) === 'started'; next += 60) await settle(next);
        if (room(m) !== 'started') break;
        clock.set(T0 + x.s * SEC + r.int(900));
        // (every act and the cron at the same moment)
        const act = () => (x.what === 'beat' ? beat(m, x.p) : say(m, x.p, x.v));
        await (r() < 0.3 ? Promise.all([act(), sweep(m.env)]) : act());
      }
      const over = (MATCH_MAX + REPORT_WAIT + QUIT_WAIT) / SEC;
      for (; next <= over + 60 && room(m) === 'started'; next += 60) await settle(next);
      const c = q1(m.env, 'SELECT state, outcome, started, ended FROM challenges WHERE tid = ?', m.tid);
      assert.notEqual(c.state, 'started', info);
      closed(m, info);
      const o = JSON.parse(c.outcome);
      const es = q(m.env, 'SELECT team, beat, vote, cheat FROM entries WHERE tid = ?', m.tid);
      const came = (e) => e.vote !== null || e.beat > c.started;
      const missing = [0, 1].filter((s) => !es.some((e) => e.team === s && came(e)));
      if (missing.length) {
        assert.deepEqual([c.state, o.why], ['refunded', 'nostart'], info);
        assert.ok(c.ended >= c.started + NOSTART, info);
        seen.nostart++;
      }
      if (c.state === 'done') {
        const other = es.filter((e) => e.team === 1 - o.win_team);
        const agreed = other.some((e) => e.vote === o.win_team);
        const alone = other.every((e) => e.vote === null && e.beat < c.ended - QUIT_WAIT);
        assert.ok(agreed || alone, `${info} paid ${o.win_team}: ${JSON.stringify(es)}`);
        if (agreed) seen.agreed++;
        else seen.alone++;
      } else {
        assert.deepEqual(net(m), zeros(m), info);
        seen.back++;
      }
      if (fair) {
        assert.deepEqual([c.state, o.win_team, o.why], ['done', win, 'votes'], info);
        assert.ok(c.ended <= c.started + (end + 9 + 1) * SEC, info);
        seen.honest++;
      }
    }
    assert.ok(seen.agreed > 20 && seen.alone > 5 && seen.back > 20 && seen.nostart > 5 && seen.honest > 15, JSON.stringify(seen));
  });
});
