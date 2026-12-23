// A match that is over, its report still in the outbox (wa-api did not take it yet): the next ask
// for the same room id makes no second match. The ask gets its seat, as on the Cloudflare host
// (cf/room_do.js make), and the phone hears at its socket what it hears for every match that is
// over: KICK ROOM_CLOSED.
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join as pathJoin } from 'node:path';
import { after, test } from 'node:test';
import { NODE } from '../src/node/server.js';
import { C as CT, KICK, MODE, PHASE, S } from '../src/core/codec.js';
import { Phone, acc, ask, askOf, config, fakeApi, join, paidId, paidOf, startHost, ticket, until } from './node_kit.mjs';

const dir = mkdtempSync(pathJoin(tmpdir(), 'wa-match-over-'));
after(() => rmSync(dir, { recursive: true, force: true }));

const ROOM = paidId(7);
const rows = (h, table) => h.store.db.prepare(`SELECT id FROM ${table}`).all().map((r) => r.id);

/** Account 1 wins the room: account 2 leaves its first round. */
async function playOut(h) {
  const { phones: [a, b] } = await join(h, ROOM, 1);
  for (const p of [a, b]) p.send({ type: CT.READY, ready: 1 });
  await until(() => a.last(S.ROUND)?.phase === PHASE.PREP, 'the round began');
  b.send({ type: CT.LEAVE });
  await until(() => a.last(S.RESULT), 'the match is over');
  assert.deepEqual([a.last(S.RESULT).winner, a.last(S.RESULT).reason], [0, 1]);
}

/** A phone that comes to the room with a fresh ticket: it is told that the match is over. */
async function toldClosed(h) {
  const p = new Phone(h.ws(ROOM));
  await p.opened;
  assert.equal(await p.closed, 4000 + KICK.ROOM_CLOSED);
  assert.deepEqual(p.got, [{ type: S.KICK, reason: KICK.ROOM_CLOSED }]);
}

test('a match that is over is not made again while its report waits: the ask gets its seat, the phone hears ROOM_CLOSED, the first result goes', async () => {
  let status = 503;
  const api = await fakeApi(() => status);
  const post = (path, headers, body) => fetch(api.url + path, { method: 'POST', headers, body });
  const file = pathJoin(dir, 'over.db');
  const want = { ok: true, room: ROOM, slot: 0, team: 0, mode: MODE.SOLO };
  const h1 = await startHost({ file, post });
  try {
    assert.deepEqual(await ask(h1.url, askOf(1, { paid: paidOf(ROOM, 1) })), { status: 200, body: want });
    await playOut(h1);
    await until(() => h1.store.outbox.entries.get(`${ROOM}:r`)?.tries === 1 && !h1.store.outbox.sending, 'tried once, and waiting');
  } finally {
    await h1.host.stop();
  }

  // a new process on the file: no room (the result took its save), the report still waits
  const h2 = await startHost({ file, post });
  try {
    assert.deepEqual([h2.host.rooms.size, rows(h2, 'outbox')], [0, [`${ROOM}:r`]]);
    for (const i of [1, 2, 1]) {
      const r = await ask(h2.url, askOf(i, { q: `again-${i}`, paid: paidOf(ROOM, 1) }));
      assert.deepEqual(r, { status: 200, body: { ...want, slot: i - 1, team: i - 1 } }, 'its seat, never a wait');
    }
    assert.deepEqual([h2.host.rooms.size, h2.host.timers.size, rows(h2, 'rooms')], [0, 0, []], 'no second match');
    await toldClosed(h2);
    status = 200;
    h2.store.outbox.entries.get(`${ROOM}:r`).next = 0;
    await h2.store.send();
    const last = api.got.at(-1);
    assert.deepEqual([last.signed, last.report.id, last.report.row.winner, last.report.row.reason], [true, `${ROOM}:r`, 0, 1]);
    assert.deepEqual(last.report.row.players.map((p) => [p.account, p.left]), [[acc(1), false], [acc(2), true]]);
    assert.deepEqual([h2.store.outbox.size, rows(h2, 'outbox')], [0, []]);
  } finally {
    await h2.host.stop();
    await api.close();
  }
});

test('the same in the process the match ended in, once its room is forgotten', async () => {
  const h = await startHost({ limits: { ...NODE, LINGER_MS: 20 } });      // (no way to wa-api: every report waits)
  try {
    assert.equal(h.host.make(config(ROOM)), true);
    const room = h.host.rooms.get(ROOM);
    await playOut(h);
    assert.equal(h.host.make(config(ROOM)), true);
    assert.equal(h.host.rooms.get(ROOM), room, 'still there: it keeps its first');
    room._close();
    await until(() => h.host.rooms.size === 0, 'forgotten');
    assert.deepEqual(rows(h, 'outbox'), [`${ROOM}:r`]);
    assert.equal(h.host.make(config(ROOM)), true, 'answered as made');
    assert.deepEqual([h.host.rooms.size, h.host.timers.size, rows(h, 'rooms')], [0, 0, []]);
    await toldClosed(h);
    assert.equal(h.host.make(config('q-other')), true);
    assert.ok(h.host.rooms.has('q-other'), 'another room is made as ever');
  } finally {
    await h.host.stop();
  }
});

test('a disk without space: a match that is over is forgotten after its time all the same', async () => {
  const h = await startHost({ limits: { ...NODE, LINGER_MS: 20 } });
  try {
    assert.equal(h.host.make(config(ROOM)), true);
    await playOut(h);
    h.store.drop = () => { throw new Error('database or disk is full'); };
    const room = h.host.rooms.get(ROOM);
    room.endAt = 0;                                                       // (its last seconds are over)
    room.wake();
    assert.ok(h.logged.some((l) => l.startsWith('wa-match: a room failed: Error: database or disk is full')), h.logged.join('\n'));
    await until(() => h.host.rooms.size === 0, 'forgotten', 5000);
  } finally {
    await h.host.stop();
  }
});
