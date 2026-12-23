// THE HOST'S KICK (SERVER.txt POST /v1/t/<tid>/kick): the host of an open paid room takes a player
// out of it. His fee comes back once, each part to the wallet it came from, his place is free, and he
// does not come back into this room.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { OPEN_MAX } from '../src/config.js';
import { KINDS } from '../src/notify.js';
import { MIN, NOTES_GONE, SEC, T0, audit, challenge, clock, get, give, makeEnv, makeKeys, players, post, q, q1, setCfg, startWith, sweep, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const kick = (env, host, tid, id) => post(env, host, `/v1/t/${tid}/kick`, { id });
const join = (env, p, tid) => post(env, p, `/v1/t/${tid}/join`, {});
const leave = (env, p, tid) => post(env, p, `/v1/t/${tid}/leave`, {});
const entry = (env, tid, p) => q1(env, 'SELECT st FROM entries WHERE tid = ? AND pid = ?', tid, p.id)?.st;
const rows = (env, tid, p) => q(env, 'SELECT kind, d, w FROM ledger WHERE pid = ? AND ref = ? ORDER BY n', p.id, tid);
const says = (r) => [r.status, r.body.err];

// `call`, with `first` done whole between that call's reads and its (first) batch.
async function overtaken(env, call, first) {
  const batch = env.DB.batch.bind(env.DB);
  env.DB.batch = async (list) => {
    env.DB.batch = batch;
    await first();
    return batch(list);
  };
  try {
    return await call();
  } finally {
    env.DB.batch = batch;
  }
}

describe('the host takes a player out of an open room', () => {
  test('the fee comes back once, each part to its wallet; the place is free; he does not join this room again, any other he may', async () => {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' });
    const [host, other, friend, third] = await players(env, 4);
    for (const p of [host, friend, third]) give(env, p, 100, 0);
    give(env, other, 4, 50);
    const tid = await challenge(env, host, [other], { fee: 10 });
    assert.deepEqual(wallet(env, other), { ...wallet(env, other), coins: 44, win_coins: 44 }, 'paid with 4 deposit coins and 6 winnings');
    assert.deepEqual(says(await join(env, friend, tid)), [409, 'full']);

    const r = await kick(env, host, tid, other.id);
    const { now, ...body } = r.body;
    assert.deepEqual([r.status, body], [200, { ok: true }]);
    assert.deepEqual([wallet(env, other).coins, wallet(env, other).win_coins], [54, 50]);
    assert.deepEqual(rows(env, tid, other), [{ kind: 'fee', d: -10, w: -6 }, { kind: 'refund', d: 10, w: 6 }]);
    audit(env);
    // the pages say it: his own (no active room, his entry refunded) and the room's (his place free)
    assert.equal((await get(env, other, '/v1/lobby?since=0')).body.active, '');
    const page = (await get(env, other, `/v1/t/${tid}`)).body;
    assert.deepEqual([page.t.state, page.t.paid, page.me.st], ['open', 1, 'refunded']);
    assert.deepEqual(Object.fromEntries(page.players.map((p) => [p.id, p.st])), { [host.id]: 'paid', [other.id]: 'refunded' });

    // sent again, whatever happened to the answer: nothing more is given back
    for (let i = 0; i < 2; i++) assert.equal((await kick(env, host, tid, other.id)).status, 200);
    // he does not come back: before the room is full again and after; his own leave changes nothing
    const refused = await join(env, other, tid);
    assert.deepEqual([refused.status, refused.body], [403, { ok: false, err: 'kicked', now: refused.body.now }]);
    assert.equal((await leave(env, other, tid)).body.coins, 54);
    assert.deepEqual(says(await join(env, other, tid)), [403, 'kicked']);
    assert.equal((await join(env, friend, tid)).status, 200, 'the place he had');
    assert.deepEqual(says(await join(env, other, tid)), [403, 'kicked']);
    assert.deepEqual([wallet(env, other).coins, wallet(env, other).win_coins, rows(env, tid, other).length], [54, 50, 2]);

    // his history says who took him out, whenever he reads it (a leave of his own says "you left")
    const told = async () => (await get(env, other, '/v1/tx')).body.rows.filter((x) => x.ref === tid && x.kind === 'refund').map((x) => x.reason);
    assert.deepEqual(await told(), ['Refund: TEST ROOM (removed by the host)']);

    // the match is played without him, and any other room is open to him
    await startWith(env, host, tid, [[host, 0], [friend, 1]]);
    assert.deepEqual(says(await kick(env, host, tid, friend.id)), [409, 'state'], 'not a player of a started match');
    assert.deepEqual(says(await kick(env, host, tid, other.id)), [409, 'state']);
    assert.deepEqual(says(await join(env, other, tid)), [409, 'state']);
    assert.deepEqual(await told(), ['Refund: TEST ROOM (removed by the host)']);
    const next = await challenge(env, third, [other], { fee: 10, code: '222222' });
    assert.equal(entry(env, next, other), 'paid');
    audit(env);
  });

  test('one who left already is kept out too, and nothing is given back twice', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, a, b] = await players(env, 3);
    const tid = await challenge(env, host, [a, b], { fee: 10, size: 2 });
    assert.equal((await leave(env, a, tid)).status, 200);
    assert.equal((await join(env, a, tid)).status, 200, 'who left by himself may join again');
    assert.equal((await leave(env, a, tid)).status, 200);
    assert.equal((await kick(env, host, tid, a.id)).status, 200);
    assert.deepEqual([wallet(env, a).coins, rows(env, tid, a).length], [200, 4]);
    assert.deepEqual(says(await join(env, a, tid)), [403, 'kicked']);
    // the cancel gives back the fees that are still in, and only those
    assert.equal((await post(env, host, `/v1/t/${tid}/cancel`, {})).status, 200);
    assert.deepEqual([wallet(env, a).coins, wallet(env, b).coins, wallet(env, host).coins], [200, 200, 200]);
    assert.deepEqual([rows(env, tid, a).length, rows(env, tid, b).length], [4, 2]);
    audit(env);
  });

  test('however many players he took out, one who comes after them is in the room: his page says so, START takes him, a cancel gives his fee back', async () => {
    for (const end of ['start', 'cancel']) {
      clock.set(T0);
      const env = makeEnv();
      const [host, out, guest] = await players(env, 3);
      const tid = await challenge(env, host, [out], { fee: 10 });
      assert.equal((await kick(env, host, tid, out.id)).status, 200);
      // 69 more like him, each another player's row
      const cols = q(env, "SELECT name FROM pragma_table_info('entries') WHERE name <> 'pid'").map((c) => c.name).join(', ');
      env.DB.db
        .prepare(`INSERT INTO entries (pid, ${cols}) WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 69)
          SELECT printf('%032x', i), ${cols} FROM n, entries WHERE tid = ? AND pid = ?`)
        .run(tid, out.id);
      clock.add(SEC);
      assert.equal((await join(env, guest, tid)).status, 200);
      const page = (await get(env, guest, `/v1/t/${tid}`)).body;
      assert.deepEqual([page.t.paid, page.me?.st], [2, 'paid']);
      assert.deepEqual(page.players.slice(0, 2).map((p) => [p.id, p.st]), [[host.id, 'paid'], [guest.id, 'paid']]);
      if (end === 'start') {
        await startWith(env, host, tid, [[host, 0], [guest, 1]]);
        assert.deepEqual([host, guest].map((p) => [entry(env, tid, p), wallet(env, p).coins]), [['in', 190], ['in', 190]]);
      } else {
        assert.equal((await post(env, host, `/v1/t/${tid}/cancel`, {})).status, 200);
        assert.deepEqual([host, guest].map((p) => [entry(env, tid, p), wallet(env, p).coins]), [['refunded', 200], ['refunded', 200]]);
      }
      audit(env);
    }
  });

  test('the host only, his open room only, a player who was in it only; the switches that close the paid rooms do not stop it', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [host, a, b, stranger] = await players(env, 4);
    const tid = await challenge(env, host, [a, b], { fee: 10, size: 2 });
    const was = () => JSON.stringify([q(env, 'SELECT * FROM entries ORDER BY tid, pid'), q(env, 'SELECT id, coins FROM accounts ORDER BY id'), q1(env, 'SELECT COUNT(*) AS n FROM ledger').n]);
    const before = was();
    for (const p of [a, stranger]) assert.deepEqual(says(await kick(env, p, tid, b.id)), [403, 'host']);
    assert.deepEqual(says(await kick(env, a, tid, a.id)), [400, 'bad'], 'his own id (he leaves)');
    assert.deepEqual(says(await kick(env, host, tid, host.id)), [400, 'bad'], 'the host cancels');
    assert.deepEqual(says(await kick(env, host, tid, stranger.id)), [404, 'none'], 'never in it');
    assert.deepEqual(says(await kick(env, host, '0123456789abcdef', a.id)), [404, 'none']);
    for (const id of [undefined, null, 7, '', 'x', a.id.toUpperCase(), `${a.id}0`, [a.id]]) assert.deepEqual(says(await kick(env, host, tid, id)), [400, 'bad'], String(id));
    assert.equal((await get(env, host, `/v1/t/${tid}/kick`)).status, 405);
    assert.equal(was(), before, 'nothing changed');
    // it gives a fee back, as a leave: never closed
    setCfg(env, 'maintenance', 'back at 5');
    setCfg(env, 'features', { paid: false, buy: true, withdraw: true, gift: true });
    clock.add(MIN); // (the settings are read again)
    assert.deepEqual(says(await join(env, stranger, tid)), [503, 'maintenance']);
    assert.equal((await kick(env, host, tid, a.id)).status, 200);
    assert.deepEqual([entry(env, tid, a), wallet(env, a).coins], ['refunded', 200]);
    // a room that ended: its fees are back already
    assert.equal((await post(env, host, `/v1/t/${tid}/cancel`, {})).status, 200);
    assert.deepEqual(says(await kick(env, host, tid, b.id)), [409, 'state']);
    audit(env);
  });

  test('at the same moment as a leave, a join, another kick, a START, a cancel or the timeout: each fee comes back once', async () => {
    // each pair both ways: the one overtakes the other between its reads and its batch
    const pairs = {
      leave: (env, h, tid, a) => leave(env, a, tid),
      kick: (env, h, tid, a) => kick(env, h, tid, a.id),
      join: (env, h, tid, a) => join(env, a, tid), // (one who left, and comes again)
      start: (env, h, tid, a, b) => post(env, h, `/v1/t/${tid}/start`, { roster: [{ id: h.id, team: 0 }, { id: a.id, team: 1 }, { id: b.id, team: 1 }] }),
      cancel: (env, h, tid) => post(env, h, `/v1/t/${tid}/cancel`, {}),
      timeout: (env) => sweep(env),
    };
    // the kick's answer and the other call's (none for the cron), by which of the two came first
    const answers = {
      leave: [[200, 200], [200, 200]],
      kick: [[200, 200], [200, 200]],
      join: [[200, 403], [200, 200]],
      start: [[200, 409], [409, 200]],
      cancel: [[200, 200], [409, 200]],
      timeout: [[200, undefined], [409, undefined]],
    };
    for (const [name, other] of Object.entries(pairs)) {
      for (const kickFirst of [true, false]) {
        clock.set(T0);
        const env = makeEnv();
        const [h, a, b] = await players(env, 3);
        const tid = await challenge(env, h, [a, b], { fee: 10, size: 2 });
        if (name === 'timeout') clock.add(OPEN_MAX + SEC);
        if (name === 'join') await leave(env, a, tid);
        const k = () => kick(env, h, tid, a.id);
        const o = () => other(env, h, tid, a, b);
        let rk;
        let ro;
        if (kickFirst) ro = await overtaken(env, o, async () => (rk = await k()));
        else rk = await overtaken(env, k, async () => (ro = await o()));
        const where = `${name}, ${kickFirst ? 'the kick' : 'that'} first`;
        assert.deepEqual([rk.status, ro?.status], answers[name][kickFirst ? 0 : 1], `${where}: ${JSON.stringify([rk.body, ro?.body])}`);
        audit(env);
        const state = q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state;
        const [fees, backs] = ['fee', 'refund'].map((kind) => rows(env, tid, a).filter((x) => x.kind === kind).length);
        if (name === 'start' && !kickFirst) {
          assert.deepEqual([state, entry(env, tid, a), wallet(env, a).coins, backs], ['started', 'in', 190, 0], where);
          continue;
        }
        assert.deepEqual([entry(env, tid, a), wallet(env, a).coins, backs], ['refunded', 200, fees], where);
        assert.equal(state, ['cancel', 'timeout'].includes(name) ? 'refunded' : 'open', where);
        if (name === 'start') assert.deepEqual([ro.body.err, ro.body.ids], ['unpaid', [a.id]], where);
        if (state === 'open') assert.deepEqual(says(await join(env, a, tid)), [403, 'kicked'], where);
      }
    }
  });

  test('the INBOX tells the player, once, and only when a fee came back', { skip: NOTES_GONE }, async () => {
    clock.set(T0);
    const env = makeEnv();
    setCfg(env, 'notes', true);
    const [host, a, b] = await players(env, 3);
    const tid = await challenge(env, host, [a, b], { fee: 10, size: 2 });
    await leave(env, b, tid);
    for (let i = 0; i < 2; i++) for (const p of [a, b]) assert.equal((await kick(env, host, tid, p.id)).status, 200);
    assert.deepEqual(q(env, 'SELECT pid, kind, ref, num, body FROM notes ORDER BY n'), [{ pid: a.id, kind: 'room_kicked', ref: tid, num: 10, body: KINDS.room_kicked[1] }]);
    assert.equal((await get(env, a, '/v1/notes')).body.notes[0].body, 'The host removed you from a room: your fee of 10 coins is back in your wallet.');
    audit(env);
  });
});
