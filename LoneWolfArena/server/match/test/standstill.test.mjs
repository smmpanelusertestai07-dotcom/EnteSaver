// STANDSTILLS (design/MATCH_SERVER.txt TIMING): the machine a room runs on stands still for a moment, and no player pays
// for it. The phones know nothing of it (standstill_harness.mjs): their clocks go on, what they send waits in the machine,
// and once it moves again the room's timer or the waiting messages come first. What the room skipped itself is not held
// against anybody, and a phone that is no honest one is found out all the same.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { LIMITS } from '../src/core/room.js';
import { KICK, PHASE } from '../src/core/codec.js';
import { roomLimitsOf } from '../src/core/limits.js';
import { tickOf } from './room_harness.mjs';
import { ORDERS, fightOn } from './standstill_harness.mjs';

// THE HIDDEN NUMBERS at the strictest a host may set them (core/limits.js)
const STRICT = roomLimitsOf(JSON.stringify({ BUCKET_RATE: 40, BUCKET_DEPTH: 340, FLOOD: 20, WINDOW_S: 5, BAD_TICKS: 60, BAD_VALUES: 5 }));
assert.deepEqual(STRICT.ignored, []);

/** Nobody was put out, reported or sent away, and nothing failed. */
function nobodyPaid({ m, room, phones }, what) {
  assert.deepEqual(m.tampered, [], `${what}: reported`);
  assert.deepEqual(phones.map((p) => p.kicks), phones.map(() => []), `${what}: put out`);
  assert.ok(room.slots.every((p) => p.joined && !p.left), `${what}: out of the match`);
  assert.deepEqual(m.faults, [], what);
}

/** Every player is in and his fighter obeys him (the look the room has of him is his newest: the line and the queue ago). */
function everybodyPlays({ phones }, what) {
  for (const p of phones) assert.ok(p.in && p.lag < p.way + 250, `${what}: player ${p.slot} ${p.in ? `is obeyed ${Math.round(p.lag)} ms late` : 'is not in'}`);
}

test('the machine stands still for as long as a phone waits for it: nobody is put out or reported, and both fight on', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ORDERS) {
      for (const ms of [300, 1000, 2200, 4300, 4900]) {
        const what = `${ms} ms, the ${first} first${limits ? ', the strictest numbers' : ''}`;
        const w = fightOn(first, { limits, ways: [40, 150] });
        const skipped = w.room.lateTicks, tick = w.room.tick;
        w.m.stand(ms);
        assert.ok(Math.abs(w.room.tick - tick - LIMITS.CATCH_UP) <= 1, `${what}: the room steps a few ticks at once ...`);
        assert.ok(Math.abs(w.room.lateTicks - skipped - ((ms * 60) / 1000 - LIMITS.CATCH_UP)) <= 1, `${what}: ... and says how many it skipped`);
        assert.ok(w.room.slots.every((p) => p.counts.early > 0), `${what}: the phones' ticks look early to it`);
        w.m.advance(1000);
        everybodyPlays(w, what);
        w.m.advance(12000);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
        assert.ok(w.phones.every((p) => p.backs === 0), `${what}: on the line it had`);
      }
    }
  }
});

test('a second standstill before the phones found back from the first, and a third: still nobody pays', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ORDERS) {
      for (const [ms, gap] of [[2200, 3000], [2200, 30], [4900, 500], [4900, 6000]]) {
        const what = `${ms} ms three times, ${gap} ms between, the ${first} first${limits ? ', the strictest numbers' : ''}`;
        const w = fightOn(first, { limits, ways: [40, 150] });
        for (let i = 0; i < 3; i++) {
          w.m.stand(ms);
          w.m.advance(gap);
        }
        w.m.advance(12000);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
      }
    }
  }
});

test('a machine at its limit, that stands still for a moment again and again for a minute: nobody pays', () => {
  for (const first of ORDERS) {
    for (const [ms, gap] of [[200, 500], [250, 500], [400, 700], [1000, 1000]]) {
      const what = `${ms} ms every ${gap} ms, the ${first} first`;
      const w = fightOn(first, { limits: STRICT, ways: [40, 200] });
      for (const end = w.m.t + 60000; w.m.t < end;) {
        w.m.stand(ms);
        w.m.advance(gap);
      }
      nobodyPaid(w, what);
      w.m.advance(3000);
      everybodyPlays(w, what);
    }
  }
});

test('further ahead than the room fell behind: put out and reported after a standstill as without one', () => {
  for (const stood of [0, 1000]) {
    const { m, room, phones: [a] } = fightOn('messages');
    m.stand(stood);
    m.advance(500);                              // (found back by now)
    const p = room.players[0], from = p.nextSeq + LIMITS.QUEUE + LIMITS.CATCH_UP + Math.ceil((stood * 60) / 1000);
    const sent = p.counts.early + p.counts.duplicate;
    for (let i = 0; i < 40 && a.kicks.length === 0; i++) {
      a.send(a.sock, { type: 2, count: 8, seq: from + i * 8, viewTick: 0, viewFrac: 0, ticks: new Array(8).fill(tickOf({})) });
      m.advance(20);
    }
    assert.deepEqual(a.kicks, [KICK.IMPOSSIBLE], `after ${stood} ms`);
    assert.deepEqual(m.tampered.map((x) => [x[0], x[1], x[3]]), [['acct-0', 'IMPOSSIBLE', 0]]);
    assert.ok(p.counts.early + p.counts.duplicate - sent <= LIMITS.BAD_TICKS + 10, `after ${stood} ms: as soon as ever`);
  }
});

test('a phone whose clock runs ahead of the real time is put out on a machine that stood still too', () => {
  for (const stood of [0, 2200]) {
    const { m, room, phones: [a, b] } = fightOn('messages');
    m.stand(stood);
    m.advance(1000);
    // from here on twice as many ticks as the time has
    const t0 = m.t, send = a.send.bind(a);
    let seq = a.next;
    while (a.kicks.length === 0 && m.t - t0 < 20000) {
      send(a.sock, { type: 2, count: 4, seq, viewTick: 0, viewFrac: 0, ticks: new Array(4).fill(tickOf({})) });
      seq += 4;
      m.advance(33);
    }
    assert.deepEqual(a.kicks, [KICK.IMPOSSIBLE], `after ${stood} ms: ${room.players[0].counts.early} early ticks`);
    assert.ok(m.t - t0 < 15000, `after ${stood} ms: found out after ${Math.round(m.t - t0)} ms`);
    assert.deepEqual(b.kicks, []);
  }
});
