// ROOMS (SERVER.txt ADMIN PANEL): paid challenges by state with their entries, and FORCE REFUND for
// one that is open or running, through settle.js's own refund statements: every held fee back to
// the wallet it came from, once, never for a room that ended meanwhile.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { NOSTART, OPEN_MAX } from '../../src/config.js';
import { MIN, Player, SEC, T0, audit, challenge, clock, get, give, hello, makeKeys, post, q, q1, startWith, sweep, wallet } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(30);
});
after(() => clock.restore());

let ips = 0;
async function player(env, name, deposit = 0, win = 0) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  assert.equal((await hello(env, p)).status, 200);
  give(env, p, deposit, win);
  return p;
}
const freshEnv = () => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' });
};
const report = (env, p, tid, win_team) => post(env, p, `/v1/t/${tid}/result`, { win_team });
const refund = (b, tid, reason = 'stuck room', op = newOp()) => b.post('rooms/refund', { tid, reason, op });

describe('the list', () => {
  test('rooms by state with their entries, the coins they hold, and the ones stuck past their deadline', async () => {
    const env = freshEnv();
    const [h1, j1, h2, j2, h3, j3] = [
      await player(env, 'H1', 20), await player(env, 'J1', 4, 10), await player(env, 'H2', 20), await player(env, 'J2', 20),
      await player(env, 'H3', 20), await player(env, 'J3', 20),
    ];
    const open = await challenge(env, h1, [j1], { name: 'OPEN ONE' });
    clock.add(MIN);
    const running = await challenge(env, h2, [j2], { name: 'RUNNING ONE' });
    await startWith(env, h2, running, [[h2, 0], [j2, 1]]);
    clock.add(MIN);
    const done = await challenge(env, h3, [j3], { name: 'DONE ONE' });
    await startWith(env, h3, done, [[h3, 0], [j3, 1]]);
    await report(env, h3, done, 0);
    await report(env, j3, done, 0);
    const b = await loggedIn(env);
    const r = await b.get('rooms');
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.counts, { open: 1, running: 1, done: 1, refunded: 0 });
    assert.deepEqual(r.body.list.map((x) => [x.name, x.state, x.escrow, x.stuck, x.pot]), [
      ['DONE ONE', 'done', 0, false, 20], ['RUNNING ONE', 'running', 20, false, 20], ['OPEN ONE', 'open', 10, false, 0],
    ]);
    const o = r.body.list[2];
    assert.deepEqual([o.tid, o.host, o.host_name, o.fee, o.size, o.public, o.pw], [open, h1.id, 'H1', 10, 1, true, false]);
    assert.deepEqual(o.entries.map((e) => [e.name, e.st, e.amt, e.win_amt, e.held]), [['H1', 'paid', 10, 0, 0], ['J1', 'paid', 10, 6, 1]]);
    assert.deepEqual(r.body.list[0].outcome.winners, [h3.id]);
    assert.deepEqual((await b.get('rooms', { state: 'running' })).body.list.map((x) => x.tid), [running]);
    assert.deepEqual((await b.get('rooms', { state: 'open' })).body.list.map((x) => x.tid), [open]);
    clock.set(T0 + OPEN_MAX + MIN);
    assert.deepEqual((await b.get('rooms', { state: 'open' })).body.list.map((x) => x.stuck), [true], 'past its deadline and not settled yet');
    assert.equal((await b.get('rooms', { state: 'started' })).status, 400);
  });

  test("a match nobody entered and one that one side never came to: both refunded by the cron ('nostart'); one a roster player never entered while his mate did: paid by it as the players who came agree ('votes', MONEY_AUTO R9); listed with the players' reasons", async () => {
    const env = freshEnv();
    const ps = [];
    for (const n of ['H1', 'J1', 'H2', 'J2', 'A1', 'A2', 'B1', 'B2']) ps.push(await player(env, n, 20));
    const [h1, j1, h2, j2, a1, a2, b1, b2] = ps;
    const before = ps.map((p) => wallet(env, p));
    const nobody = await challenge(env, h1, [j1], { name: 'NOBODY CAME' });
    await startWith(env, h1, nobody, [[h1, 0], [j1, 1]]);
    clock.add(MIN);
    const one = await challenge(env, h2, [j2], { name: 'ONE SIDE CAME' });
    await startWith(env, h2, one, [[h2, 0], [j2, 1]]);
    const three = await challenge(env, a1, [a2, b1, b2], { name: 'THREE CAME', size: 2 });
    await startWith(env, a1, three, [[a1, 0], [a2, 0], [b1, 1], [b2, 1]]);
    clock.add(30 * SEC);
    assert.equal((await post(env, h2, `/v1/t/${one}/beat`)).body.state, 'started', 'H2 entered the match, J2 never did');
    assert.equal((await report(env, h2, one, 0)).body.settled, false, "H2's report waits for J2 up to NOSTART");
    for (const p of [a1, a2, b1]) assert.equal((await report(env, p, three, 0)).body.settled, false, 'the reports wait for B2 up to NOSTART');
    clock.set(T0 + MIN + NOSTART);
    await sweep(env);
    const b = await loggedIn(env);
    const r = (await b.get('rooms', { state: 'refunded' })).body;
    assert.deepEqual([r.counts.refunded, r.counts.done], [2, 1]);
    const back = { win_team: -1, prize_each: 0, winners: [], why: 'nostart' };
    assert.deepEqual(r.list.map((x) => [x.name, x.state, x.outcome, x.escrow, x.entries.map((e) => e.st)]), [
      ['ONE SIDE CAME', 'refunded', back, 0, ['refunded', 'refunded']],
      ['NOBODY CAME', 'refunded', back, 0, ['refunded', 'refunded']],
    ]);
    const d = (await b.get('rooms', { state: 'done' })).body;
    assert.deepEqual(d.list.map((x) => [x.name, x.state, x.outcome, x.escrow, x.entries.map((e) => [e.name, e.st])]), [
      ['THREE CAME', 'done', { win_team: 0, prize_each: 20, winners: [a1.id, a2.id].sort(), why: 'votes' }, 0, [['A1', 'won'], ...[['A2', 'won'], ['B1', 'lost'], ['B2', 'lost']].sort(([x], [y]) => (ps.find((p) => p.name === x).id < ps.find((p) => p.name === y).id ? -1 : 1))]],
    ]);
    assert.deepEqual([h1, j1, h2, j2].map((p) => wallet(env, p)), before.slice(0, 4), 'every fee back');
    assert.deepEqual([a1, a2, b1, b2].map((p, i) => wallet(env, p).coins - before[4 + i].coins), [10, 10, -10, -10], 'the pot to side 0; B2 lost his fee with his side');
    const reasons = async (tid, kind) => (await b.get('ledger', { ref: tid, kind })).body.list.map((x) => x.reason);
    for (const [tid, name] of [[nobody, 'NOBODY CAME'], [one, 'ONE SIDE CAME']]) {
      assert.deepEqual(await reasons(tid, 'refund'), Array(2).fill(`Refund: ${name} (no player was seen playing)`));
      assert.deepEqual(await reasons(tid, 'prize'), []);
    }
    assert.deepEqual(await reasons(three, 'refund'), []);
    assert.deepEqual(await reasons(three, 'prize'), Array(2).fill('Prize won: THREE CAME'));
    audit(env);
  });

  test('a room lists its host first, then the others as they joined, the ones who left last, whatever their ids', async () => {
    const env = freshEnv();
    const tid = '00000000000000aa';
    const id = (c) => c.repeat(32);
    // the host's id sorts last, and everybody joined at the same moment: only the rule decides
    q(env, `INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, deadline, state)
      VALUES (?, ?, 'HOST', 'ORDER', '123456', 10, 2, 4, ?, ?, 'open')`, tid, id('f'), T0, T0 + OPEN_MAX);
    for (const [c, name, st, joined] of [['0', 'A', 'paid', T0], ['f', 'HOST', 'paid', T0], ['7', 'LEFT', 'left', T0], ['3', 'B', 'paid', T0], ['1', 'LATE', 'paid', T0 + MIN]]) {
      q(env, 'INSERT INTO entries (tid, pid, name, amt, st, joined, held) VALUES (?, ?, ?, 10, ?, ?, 1)', tid, id(c), name, st, joined);
    }
    const b = await loggedIn(env);
    const r = await b.get('rooms', { state: 'open' });
    assert.deepEqual(r.body.list[0].entries.map((e) => e.name), ['HOST', 'A', 'B', 'LATE', 'LEFT']);
  });

  test('50 a page, newest first', async () => {
    const env = freshEnv();
    for (let i = 0; i < 60; i++) {
      q(env, `INSERT INTO challenges (tid, host, host_name, name, code, fee, size, total, created, deadline, state)
        VALUES (?, 'h', 'H', ?, '123456', 10, 1, 2, ?, ?, 'done')`, i.toString(16).padStart(16, '0'), `R${i}`, T0 + (i % 5) * MIN, T0 + OPEN_MAX);
    }
    const b = await loggedIn(env);
    const first = await b.get('rooms', { state: 'done' });
    const second = await b.get('rooms', { state: 'done', after: first.body.next });
    assert.deepEqual([first.body.list.length, second.body.list.length, second.body.next], [50, 10, null]);
    assert.equal(new Set([...first.body.list, ...second.body.list].map((x) => x.tid)).size, 60);
  });
});

describe('FORCE REFUND', () => {
  test('an open room: every held fee back to the wallet it came from (the host had paid nothing yet); the players read why', async () => {
    const env = freshEnv();
    const h = await player(env, 'Host', 20);
    const j = await player(env, 'Joiner', 4, 10);
    const tid = await challenge(env, h, [j], { name: 'STUCK ROOM' });
    assert.deepEqual(wallet(env, j), { coins: 4, win_coins: 4, deposit: 0 }, 'the fee took 4 DEPOSIT and 6 WINNING');
    const b = await loggedIn(env);
    clock.add(MIN);
    const r = await refund(b, tid, 'host left the game');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'refunded' });
    assert.deepEqual([wallet(env, j), wallet(env, h)], [{ coins: 14, win_coins: 10, deposit: 4 }, { coins: 20, win_coins: 0, deposit: 20 }]);
    const c = q1(env, 'SELECT state, ended, outcome FROM challenges WHERE tid = ?', tid);
    assert.deepEqual([c.state, c.ended, JSON.parse(c.outcome)], ['refunded', T0 + MIN, { win_team: -1, prize_each: 0, winners: [], why: 'admin' }]);
    assert.deepEqual(q(env, 'SELECT name, st FROM entries WHERE tid = ? ORDER BY name', tid), [{ name: 'Host', st: 'refunded' }, { name: 'Joiner', st: 'refunded' }]);
    assert.deepEqual(q(env, "SELECT pid, d, w FROM ledger WHERE kind = 'refund'"), [{ pid: j.id, d: 10, w: 6 }]);
    assert.equal((await get(env, j, '/v1/tx')).body.rows[0].reason, 'Refund: STUCK ROOM (refunded by admin)');
    const [log] = logRows(env, 'room_refund');
    assert.deepEqual([log.target, log.reason], [tid, 'host left the game']);
    assert.deepEqual(log.detail, { room: 'STUCK ROOM', code: '123456', fee: 10, state: { before: 'open', after: 'refunded' }, players: 1, coins_back: 10 });
    // both may play again at once
    assert.equal((await post(env, j, `/v1/t/${tid}/leave`)).status, 200);
    assert.ok(await challenge(env, j, [h]));
    audit(env);
  });

  test('a running room: the whole pot back, the result reports after it change nothing', async () => {
    const env = freshEnv();
    const [a, b2, c, d] = [await player(env, 'A', 10), await player(env, 'B', 10), await player(env, 'C', 0, 10), await player(env, 'D', 5, 5)];
    const tid = await challenge(env, a, [b2, c, d], { size: 2, name: 'SQUAD' });
    await startWith(env, a, tid, [[a, 0], [b2, 0], [c, 1], [d, 1]]);
    const b = await loggedIn(env);
    const r = await refund(b, tid, 'players reported a bug');
    assert.equal(r.body.state, 'refunded');
    for (const [p, want] of [[a, [10, 0]], [b2, [10, 0]], [c, [10, 10]], [d, [10, 5]]]) {
      assert.deepEqual([wallet(env, p).coins, wallet(env, p).win_coins], want, p.name);
    }
    assert.equal(logRows(env, 'room_refund')[0].detail.coins_back, 40);
    // a phone that reports after it is told how the room ended (the game shows the refund); nothing moves
    const late = await report(env, a, tid, 0);
    assert.deepEqual([late.status, late.body.settled, late.body.outcome.why, late.body.outcome.win_team, late.body.coins], [200, true, 'admin', -1, 10]);
    assert.equal(q1(env, 'SELECT vote FROM entries WHERE tid = ? AND pid = ?', tid, a.id).vote, null, 'the late vote is not counted');
    assert.equal(wallet(env, a).coins, 10);
    audit(env);
  });

  test('once: a double tap, a second admin, a room that ended meanwhile, bad input', async () => {
    const env = freshEnv();
    const [h, j] = [await player(env, 'H', 20), await player(env, 'J', 20)];
    const tid = await challenge(env, h, [j]);
    const b = await loggedIn(env);
    const op = newOp();
    assert.deepEqual((await refund(b, tid, 'r', op)).body, { ok: true, again: false, state: 'refunded' });
    assert.deepEqual((await refund(b, tid, 'r', op)).body, { ok: true, again: true, state: 'refunded' });
    const second = await refund(b, tid, 'r');
    assert.deepEqual([second.status, second.body.err, second.body.state], [409, 'state', 'refunded']);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'refund'")[0].n, 1);
    // a room the players settled while the admin looked at it
    const [x, y] = [await player(env, 'X', 20), await player(env, 'Y', 20)];
    const t2 = await challenge(env, x, [y]);
    await startWith(env, x, t2, [[x, 0], [y, 1]]);
    await report(env, x, t2, 1);
    await report(env, y, t2, 1);
    const late = await refund(b, t2, 'too late');
    assert.deepEqual([late.status, late.body.err, late.body.msg], [409, 'state', 'This room is not open or running any more (paid out).']);
    assert.deepEqual([wallet(env, x).coins, wallet(env, y).coins], [10, 30], 'the prize stays where it went');
    // the settle and the refund at the same moment: exactly one of them
    const [p1, p2] = [await player(env, 'P1', 20), await player(env, 'P2', 20)];
    const t3 = await challenge(env, p1, [p2]);
    await startWith(env, p1, t3, [[p1, 0], [p2, 1]]);
    await report(env, p1, t3, 0);
    const [res] = await Promise.all([refund(b, t3, 'race'), report(env, p2, t3, 0)]);
    const st = q1(env, 'SELECT state FROM challenges WHERE tid = ?', t3).state;
    assert.equal(res.status === 200 ? 'refunded' : 'done', st);
    for (const [body, field] of [[{ tid: 'nope', reason: 'r', op: newOp() }, 'tid'], [{ tid, reason: '', op: newOp() }, 'reason'], [{ tid, reason: 'r' }, 'op']]) {
      const res2 = await b.post('rooms/refund', body);
      assert.deepEqual([res2.status, res2.body.field], [400, field]);
    }
    assert.equal((await refund(b, '0'.repeat(16))).status, 404);
    audit(env);
  });
});
