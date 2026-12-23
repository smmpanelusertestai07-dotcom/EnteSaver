// STANDSTILLS (design/MATCH_SERVER.txt TIMING): the machine a room runs on stands still for a moment, and no player pays
// for it. The phones know nothing of it (standstill_harness.mjs): their clocks go on, what they send waits in the machine,
// and once it moves again the room's timer or the waiting messages come first. What the room skipped itself is not held
// against anybody, and a phone that keeps other ticks than the room is taken off its line all the same (it may come back).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { LIMITS } from '../src/core/room.js';
import { C as CT, KICK, NONE, PHASE, S, decodeServer } from '../src/core/codec.js';
import { roomLimitsOf } from '../src/core/limits.js';
import { TICK_MS, join, makeRoom, play, restart, tickOf } from './room_harness.mjs';
import { EARLY, FreePhone, ORDERS, fightOn, onMachine } from './standstill_harness.mjs';

// THE HIDDEN NUMBERS at the strictest a host may set them (core/limits.js)
const STRICT = roomLimitsOf(JSON.stringify({ BUCKET_RATE: 40, BUCKET_DEPTH: 340, FLOOD: 20, WINDOW_S: 5, BAD_TICKS: 60, BAD_VALUES: 5 }));
assert.deepEqual(STRICT.ignored, []);

/** Nobody was put out, reported or sent away, and nothing failed. */
function nobodyPaid({ m, room, phones }, what) {
  assert.deepEqual(m.tampered, [], `${what}: reported`);
  assert.deepEqual(phones.map((p) => p.kicks), phones.map(() => []), `${what}: put out`);
  assert.ok(room.slots.every((p) => p.joined && !p.left), `${what}: out of the match`);
  assert.ok(room.slots.every((p) => p.counts.dropped === 0), `${what}: a message of his thrown away`);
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
        const w = fightOn(first, { limits, each: [{ way: 40, lead: 8 }, { way: 150 }] });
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
        assert.ok(w.room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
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
        const w = fightOn(first, { limits, each: [{ way: 40 }, { way: 150 }] });
        for (let i = 0; i < 3; i++) {
          w.m.stand(ms);
          w.m.advance(gap);
        }
        w.m.advance(12000);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
        assert.ok(w.room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
      }
    }
  }
});

test('a machine at its limit, that stands still for a moment again and again for a minute: nobody pays', () => {
  for (const first of ORDERS) {
    for (const [ms, gap] of [[200, 450], [200, 500], [250, 500], [400, 700], [1000, 1000]]) {
      const what = `${ms} ms every ${gap} ms, the ${first} first`;
      const w = fightOn(first, { limits: STRICT, each: [{ way: 40 }, { way: 200 }] });
      for (const end = w.m.t + 60000; w.m.t < end;) {
        w.m.stand(ms);
        w.m.advance(gap);
      }
      nobodyPaid(w, what);
      assert.ok(w.room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
      w.m.advance(3000);
      everybodyPlays(w, what);
    }
  }
});

test('longer than a phone waits on a silent line: both come back, and the match goes on from where it stood', () => {
  for (const paid of [false, true]) {
    for (const first of ORDERS) {
      for (const ms of [7000, 12000, 20000, 28000]) {
        const what = `${ms} ms, the ${first} first${paid ? ', a paid room' : ''}`;
        const w = fightOn(first, { paid }), tick = w.room.tick;
        w.m.stand(ms);
        assert.ok(w.room.tick <= tick + 2 * LIMITS.CATCH_UP, `${what}: the match stood still too`);
        w.m.advance(5000);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
        assert.equal(w.room.match.phase, PHASE.FIGHT, what);
      }
    }
  }
});

test('told by the room that it is early, a phone goes back over ticks still on the line: those that come twice are its fault neither', () => {
  // (short standstills one after the other: many come twice then)
  const w = fightOn('messages', { limits: STRICT, each: [{ way: 80 }, { way: 100 }] });
  const twice = w.phones.map(() => []), most = [0, 0], { WINDOW_S, BAD_TICKS } = w.room.lim;
  for (const end = w.m.t + 20000; w.m.t < end;) {
    w.m.stand(180);
    w.m.advance(150);
    for (const { slot, counts } of w.room.slots) {
      twice[slot].push([w.m.t, counts.duplicate]);
      while (w.m.t - twice[slot][0][0] > WINDOW_S * 1000) twice[slot].shift();
      most[slot] = Math.max(most[slot], counts.duplicate - twice[slot][0][1]);
    }
  }
  assert.ok(Math.max(...most) > BAD_TICKS, `${most} came twice within a few seconds`);
  nobodyPaid(w, 'gone back again and again');
  assert.ok(w.room.slots.every((p) => p.bad.sum === 0), 'not one of them is held against them');
});

test('a phone that stood still itself while the machine did takes the room for further on than it is: that is no fault of its either', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ORDERS) {
      for (const [ms, at, nap] of [[1000, 700, 200], [2200, 1800, 300], [4300, 3900, 200], [4300, 4200, 900], [2200, 2250, 400]]) {
        const what = `${ms} ms, the phone ${nap} ms from ${at} on, the ${first} first${limits ? ', the strictest numbers' : ''}`;
        const w = fightOn(first, { limits, each: [{ way: 40 }, { way: 150 }] });
        for (const p of w.phones) w.m.later(at, () => p.nap(nap));
        w.m.stand(ms);
        w.m.advance(12000);
        assert.ok(w.room.slots.some((p) => p.counts.early > (ms * 60) / 1000), `${what}: early for longer than the room stood`);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
        assert.ok(w.room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
      }
    }
  }
});

/**
 * Slow phones that stand still themselves for a moment every second: each time their clocks start again further on than
 * the room is, and what they read before the room is there tells them nothing.
 */
function hiccups({ m, phones }, times) {
  for (let i = 0; i < times; i++) {
    for (const p of phones) p.nap(150);
    m.advance(1000);
  }
}

test('a slow phone that stands still itself again and again after the machine did, so it hears late that it is early: nobody pays', () => {
  for (const first of ORDERS) {
    for (const heard of [false, true]) {
      const w = fightOn(first, { limits: STRICT, each: [{ way: 40 }, { way: 100 }] }), { m, room, phones } = w;
      const what = `the ${first} first${heard ? ', it had heard and waited for the room' : ''}`;
      if (heard) {
        m.stand(2200);
        m.advance(500);                          // (it went back ...)
        m.stand(1100);
        m.advance(600);                          // (... and the room has ticks of its from before that: it waits)
      } else {
        m.later(1300, () => { for (const p of phones) p.nap(150); });
        m.stand(1500);
        m.advance(100);
      }
      hiccups(w, heard ? 1 : 6);
      m.stand(4300);
      m.advance(100);
      hiccups(w, heard ? 10 : 5);
      m.advance(12000);
      nobodyPaid(w, what);
      everybodyPlays(w, what);
      assert.ok(room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
    }
  }
});

test('a phone that heard it is early and waits for the room, and stumbles before the room is there: it is as far on as all the room lost meanwhile', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ORDERS) {
      for (const last of [200, 1000]) {
        const what = `${last} ms at last, the ${first} first${limits ? ', the strictest numbers' : ''}`;
        const w = fightOn(first, { limits, each: [{ way: 40 }, { way: 100 }] }), { m, room } = w;
        m.stand(2200);
        m.advance(300);                          // (it went back ...)
        m.stand(4300);
        m.advance(400);                          // (... and the room has ticks of its from before that: it waits)
        m.stand(last);
        m.advance(100);
        hiccups(w, 12);                          // (its clock starts again from there, and it hears nothing new for long)
        m.advance(12000);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
        assert.ok(room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
      }
    }
  }
});

test('the PING that went out just before does not say that a phone heard: it is asked by one with a time of its own', () => {
  // the machine moves again a moment before the room's next tick. Its first wake sends the PING that was due, and the next
  // one, in the same millisecond, the snapshot that says "early" and a PING behind it; a packet lost on the way holds up
  // that snapshot and all behind it, and meanwhile the phone goes on as before
  let both = 0;
  for (const first of ORDERS) {
    for (const ticks of [130, 131]) {
      for (const hold of [100, 700, 1200]) {
        const w = fightOn(first, { limits: STRICT, each: [{ way: 40 }, { way: 60 }] }), { m, room } = w, p = w.phones[0];
        // (the PING is due with the first wake, PING_MS after the last one; the tick after that wake's has a snapshot, and
        // does not fall on a whole ms, as every third does: so 0.3 ms before it is the same ms)
        const next = () => room.tick + LIMITS.CATCH_UP + 1;
        while (m.t - room.slots[0].conn.pingAt < LIMITS.PING_MS - 60 || next() % room.snapEvery !== 0 || next() % 3 === 0) m.advance(5);
        const ms = m.timer.at - m.t + ticks * TICK_MS - 0.3, what = `${Math.round(ms)} ms, held up ${hold} ms, the ${first} first`;
        const send = m.send.bind(m), pings = [], from = m.t + ms - 0.01;
        let until = 0;
        m.send = (sock, bytes) => {
          if (sock.phone !== p || m.t < from || m.t > from + 2000) return send(sock, bytes);
          const s = decodeServer(bytes), b = bytes.slice();
          if (s.type === S.SNAPSHOT && s.queue & EARLY && !until) until = m.t + p.way + hold;
          if (s.type === S.PING) pings.push({ time: s.time, held: until > 0 });
          m.later(Math.max(p.way, until - m.t), () => p.receive(sock, b));
        };
        m.stand(ms);
        m.advance(12000);
        if (pings.some((x) => !x.held)) both++;                 // (one went out before the snapshot)
        assert.ok(pings.some((x) => x.held), what);
        const before = pings.filter((x) => !x.held).map((x) => x.time), after = pings.filter((x) => x.held).map((x) => x.time);
        assert.ok(after.every((t) => !before.includes(t)), `${what}: PINGs at ${before} before, at ${after} behind it`);
        nobodyPaid(w, what);
        everybodyPlays(w, what);
        assert.ok(room.slots.every((q) => q.bad.sum === 0), `${what}: ${room.slots.map((q) => q.bad.sum)} of their ticks held against them`);
      }
    }
  }
  assert.ok(both >= 3, `${both} times a PING just before the snapshot`);
});

test('a phone just back on a new line when the machine stands still: none of its first ticks is held against it', () => {
  for (const first of ORDERS) {
    for (const ms of [420, 437]) {                         // (its new line goes on with the very next tick after its old one's last)
      const w = fightOn(first, { limits: STRICT, each: [{ way: 40 }, { way: 80 }] }), what = `${ms} ms, the ${first} first`;
      w.m.stand(ms);
      w.m.advance(60);
      w.phones[1].cut();
      w.m.advance(250);
      assert.ok(w.room.players[1].conn, `${what}: let in again`);
      w.m.stand(2200);
      w.m.advance(12000);
      nobodyPaid(w, what);
      everybodyPlays(w, what);
      assert.ok(w.room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
    }
  }
});

test('a phone back after a long time when the machine stands still: none of its first ticks is held against it', () => {
  for (const first of ORDERS) {
    for (const way of [80, 85, 90]) {
      const what = `the ${first} first, its line ${way} ms`, { m, room, phones: [a, b] } = fightOn(first, { limits: STRICT });
      m.reach(() => room.closed(b.sock));                 // (his app was closed; started again it comes back, late)
      b.sock.shut = true;
      b.sock = null;
      m.advance(LIMITS.IDLE_MS + 5000);
      const again = new FreePhone(m, room, 1, { way });
      again.connect();
      while (!room.players[1].conn) m.advance(1);
      m.stand(2200);                                      // (let in, and not one PING of the room on this line yet)
      m.advance(12000);
      nobodyPaid({ m, room, phones: [a, again] }, what);
      everybodyPlays({ phones: [a, again] }, what);
      assert.ok(room.slots.every((p) => p.bad.sum === 0), `${what}: not one of their ticks is held against them`);
    }
  }
});

test('the same ticks again and again are no way back: off its line after a standstill as without one', () => {
  for (const stood of [0, 300]) {
    const { m, room, phones: [a] } = fightOn('timer', { limits: STRICT });
    m.stand(stood);
    const p = room.players[0], on = [...p.queue.keys()].sort((x, y) => x - y);
    assert.ok(on.length >= 2);
    for (let i = 0; i < 60; i++) {
      a.send(a.sock, { type: CT.INPUT, count: 2, seq: on[on.length - 2], viewTick: 0, viewFrac: 0, ticks: [tickOf({}), tickOf({})] });
    }
    m.advance(200);
    assert.deepEqual([a.kicks, m.tampered], [[KICK.IDLE], []], `after ${stood} ms: ${p.counts.duplicate} came twice`);
  }
});

/** Ticks of its own from now on: `ahead` ticks on, `pace` times as many as the time has, whatever the room says. */
function ownTicks(a, ahead, pace) {
  const { m, sock } = a;
  let seq = a.next + ahead;
  const next = () => {
    if (a.sock !== sock) return;
    a.send(sock, { type: CT.INPUT, count: 2, seq, viewTick: 0, viewFrac: 0, ticks: [tickOf({}), tickOf({})] });
    seq += 2;
    m.later((2 * TICK_MS) / pace, next);
  };
  a._frame = () => {};
  next();
}

/** It says no word to the PINGs that `which` picks. */
function silent(a, which) {
  const send = a.send.bind(a);
  a.send = (sock, msg) => {
    if (msg.type !== CT.PONG || !which(msg)) send(sock, msg);
  };
}

/** Ticks as no honest phone sends them. */
const DISHONEST = {
  'every tick twice': (a) => {
    const send = a.send.bind(a);
    a.send = (sock, msg) => {
      send(sock, msg);
      if (msg.type === CT.INPUT) send(sock, msg);
    };
  },
  'every tick twice, and one from long ago whenever the room says that it is early': (a) => {
    DISHONEST['every tick twice'](a);
    const steer = a._steer;
    a._steer = (ack, waiting, flags) => {
      if (flags & EARLY) a.send(a.sock, { type: CT.INPUT, count: 1, seq: 0, viewTick: 0, viewFrac: 0, ticks: [tickOf({})] });
      steer.call(a, ack, waiting, flags);
    };
  },
  'far ahead of the room all the time': (a) => ownTicks(a, 40, 1),
  'far ahead of what the room says all the time': (a) => {
    a._steer = (ack) => {
      const next = ack + 1 + a.trip + 40;
      if (Math.abs(a.next - next) > 3) a._run(next, a.m.t);
    };
  },
  'far ahead of what the room says from one moment on, and for long before it no word to its PINGs': (a) => {
    silent(a, () => true);
    a.m.advance(LIMITS.IDLE_MS);
    a.m.later(600, () => DISHONEST['far ahead of what the room says all the time'](a));     // (while the machine stands still)
  },
  'a clock that runs half again as fast': (a) => ownTicks(a, 0, 1.5),
  'a clock that runs a little fast': (a) => ownTicks(a, 0, 1.05),
};

test('ticks as no honest phone sends them: off its line as soon as on a machine that never stands still, but for what it stood', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ['timer', 'messages']) {
      for (const [cheat, starts] of Object.entries(DISHONEST)) {
        /** The ms until his line is closed, and how often the machine stood still in them: for ms once, or again and again. */
        const out = (ms, again = 0) => {
          const w = fightOn(first, { limits, each: [{ way: 40 }, { way: 150 }] }), { m, phones: [a, b] } = w, from = m.t;
          const until = (t) => { while (a.kicks.length === 0 && m.t < Math.min(t, from + 40000)) m.advance(10); };
          let times = 0;
          starts(a);
          until(m.t + 500);
          for (; ms > 0 && a.kicks.length === 0 && m.t < from + 40000; until(m.t + (again || 40000))) {
            m.stand(ms);
            times++;
          }
          until(Infinity);
          const what = `${cheat}, ${ms} ms${again ? ' again and again' : ''}, the ${first} first${limits ? ', the strictest numbers' : ''}`;
          assert.deepEqual([a.kicks, b.kicks, m.tampered], [[KICK.IDLE], [], []], what);
          // (each time his phone hears of it a round trip after the machine goes on)
          return { what, ms: m.t - from, stood: times * (ms + 2 * a.way) };
        };
        const never = out(0).ms;
        for (const x of [out(200), out(1000), out(4300), out(200, 1000), out(500, 1000)]) {
          assert.ok(x.ms <= never + x.stood + 100, `${x.what}: after ${x.ms} ms, else after ${never}; for the standstills ${x.stood}`);
        }
      }
    }
  }
});

test('who heard that he is early and goes on as before is off his line from then on as ever', () => {
  for (const at of [100, 400, 700, 1000]) {                // (whenever the room's PING of every second is due)
    for (const later of [0, LIMITS.PING_MS]) {             // (his answer to the next PING of every second says it too)
      const { m, room, phones: [a, b] } = fightOn('timer');
      ownTicks(a, 0, 1);                                   // (in time as long as the room never stands still)
      if (later) silent(a, (msg) => msg.time === room.players[0].told);
      m.advance(at);
      assert.deepEqual(a.kicks, []);
      m.stand(1000);
      const from = m.t;
      while (a.kicks.length === 0 && m.t - from < 20000) m.advance(10);
      assert.deepEqual([a.kicks, b.kicks, m.tampered], [[KICK.IDLE], [], []]);
      assert.ok(m.t - from <= (LIMITS.BAD_TICKS + 1) * TICK_MS + 3 * a.way + 60 + later, `${m.t - from} ms after the machine went on`);
    }
  }
});

test('further ahead than the room fell behind: off its line after a standstill as without one', () => {
  for (const [stood, before] of [[0, 0], [1000, 0], [200, 3]]) {
    const { m, room, phones: [a] } = fightOn('messages');
    for (let i = 0; i < before; i++) {           // (longer ones, that everybody heard of long ago)
      m.stand(3000);
      m.advance(LIMITS.WINDOW_S * 1000);
    }
    m.stand(stood);
    m.advance(before ? 0 : 500);                 // (found back by now)
    const p = room.players[0], from = p.nextSeq + LIMITS.QUEUE + LIMITS.CATCH_UP + Math.ceil((stood * 60) / 1000);
    const sent = p.counts.early + p.counts.duplicate;
    for (let i = 0; i < 40 && a.kicks.length === 0; i++) {
      a.send(a.sock, { type: CT.INPUT, count: 8, seq: from + i * 8, viewTick: 0, viewFrac: 0, ticks: new Array(8).fill(tickOf({})) });
      m.advance(20);
    }
    assert.deepEqual([a.kicks, m.tampered], [[KICK.IDLE], []], `after ${stood} ms`);
    assert.ok(p.counts.early + p.counts.duplicate - sent <= LIMITS.BAD_TICKS + 10, `after ${stood} ms: as soon as ever`);
  }
});

test('how far ahead a tick may be, to the tick: as far as the queue goes, and after a standstill also by all the room fell behind', () => {
  /**
   * The machine stands still for `stood` ticks, and then a tick comes that is `ahead` ticks after the one the room was to step
   * next when it stopped: how many are held against the phone, and how many ticks the room lost.
   */
  const held = (first, stood, ahead) => {
    const { host, room } = makeRoom(), phones = join(room, 2), p = room.slots[0];
    for (const a of phones) {
      a.answers = true;
      a.send({ type: CT.READY, ready: 1 });
    }
    play(host, room, phones, 600);
    const seq = p.nextSeq + ahead, before = p.bad.sum, { fn } = host.timer;
    host.t += stood * TICK_MS;
    if (first === 'timer') {
      host.timer = null;
      fn();
    }
    phones[0].input(seq, [tickOf({}, phones[0])]);
    return [p.bad.sum - before, room.lateTicks];
  };
  const { QUEUE, CATCH_UP } = LIMITS, last = QUEUE - 1;     // (so far ahead is the newest tick of a phone in time, at most)
  assert.deepEqual([last, last + 1, last + 2].map((n) => held('messages', 0, n)), [[0, 0], [1, 0], [1, 0]], 'it runs');
  for (const more of [1, 2, 24, 594]) {
    // what waited is read before the room steps anything: the phone went on for as long as the machine stood, and no further
    const stood = CATCH_UP + more, at = last + stood;
    assert.deepEqual([at - 1, at, at + 1, at + 2].map((n) => held('messages', stood, n)), [[0, more], [0, more], [1, more], [1, more]], `${stood} ticks`);
    assert.deepEqual(held('timer', stood, at), [0, more], `${stood} ticks, the timer first`);
  }
});

test('a phone that was early once and found back: after a standstill it is waited for as every other', () => {
  for (const first of ORDERS) {
    const w = fightOn(first, { limits: STRICT }), { m, room, phones: [a] } = w, what = `the ${first} first`;
    a._run(a.next + 30, m.t);                    // (it took the room for further on)
    m.advance(10000);
    const held = room.slots[0].bad.sum;
    assert.ok(held > LIMITS.QUEUE, `${what}: early for a while (${held})`);
    m.stand(1500);
    m.advance(5000);
    nobodyPaid(w, what);
    everybodyPlays(w, what);
    assert.equal(room.slots[0].bad.sum, held, `${what}: not one more of its ticks is held against it`);
  }
});

test('ticks numbered by the newest snapshot, far ahead: found out on a machine that stood still too', () => {
  for (const stood of [0, 1000]) {
    const { m, phones: [a, b] } = fightOn('timer');
    let n = 0;
    const next = () => {
      if (!a.sock) return;
      const seq = a.snap.ackSeq + 1 + a.trip + 40 + (n++ % 5 ? 0 : 1);
      a.send(a.sock, { type: CT.INPUT, count: 2, seq, viewTick: 0, viewFrac: 0, ticks: [tickOf({}), tickOf({})] });
      m.later(2 * TICK_MS, next);
    };
    m.later(1, () => {                           // (as the machine stands still)
      a._frame = a._steer = () => {};
      next();
    });
    m.stand(stood);
    const from = m.t, most = (LIMITS.BAD_TICKS + 1) * TICK_MS + (stood ? LIMITS.WINDOW_S * 1000 + stood : 0) + 200;
    while (a.kicks.length === 0 && m.t - from < 40000) m.advance(10);
    assert.deepEqual([a.kicks, b.kicks, m.tampered], [[KICK.IDLE], [], []], `after ${stood} ms`);
    assert.ok(m.t - from <= most, `after ${stood} ms: ${m.t - from} ms after the machine went on`);
  }
});

test('a phone whose clock runs ahead of the real time is off its line on a machine that stood still too', () => {
  for (const stood of [0, 2200]) {
    const { m, room, phones: [a, b] } = fightOn('messages');
    m.stand(stood);
    m.advance(1000);
    // from here on twice as many ticks as the time has
    const t0 = m.t, send = a.send.bind(a);
    let seq = a.next;
    while (a.kicks.length === 0 && m.t - t0 < 20000) {
      send(a.sock, { type: CT.INPUT, count: 4, seq, viewTick: 0, viewFrac: 0, ticks: new Array(4).fill(tickOf({})) });
      seq += 4;
      m.advance(33);
    }
    assert.deepEqual([a.kicks, b.kicks, m.tampered], [[KICK.IDLE], [], []], `after ${stood} ms: ${room.players[0].counts.early} early ticks`);
    assert.ok(m.t - t0 < 15000, `after ${stood} ms: found out after ${Math.round(m.t - t0)} ms`);
  }
});

// ---------------------------------------------------------------- its clock stood still too

test('a machine that stood still together with its clock cannot tell: a phone too far ahead of it comes back in, and the match goes on', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ORDERS) {
      for (const ms of [700, 2200, 4300, 4900, 7000, 12000, 20000]) {
        for (const paid of [false, true]) {
          const what = `${ms} ms, the ${first} first${paid ? ', a paid room' : ''}${limits ? ', the strictest numbers' : ''}`;
          const w = fightOn(first, { limits, paid, each: [{ way: 40, lead: 8 }, { way: 150 }] }), { m, room, phones } = w;
          m.pause(ms);
          m.advance(6000);
          assert.equal(room.lateTicks, 0, `${what}: it knows nothing of it`);
          everybodyPlays(w, what);
          m.advance(12000);
          everybodyPlays(w, what);
          assert.deepEqual([m.tampered, m.results, m.faults], [[], [], []], what);
          assert.ok(room.slots.every((p) => !p.left && p.conn), `${what}: both are in the match`);
          for (const p of phones) assert.ok(p.kicks.length <= 1 && p.kicks.every((k) => k === KICK.IDLE), `${what}: ${p.kicks}`);
        }
      }
    }
  }
});

test('its clock stands still with it again and again: nobody is reported, and both are there at the end', () => {
  for (const limits of [undefined, STRICT]) {
    for (const first of ORDERS) {
      for (const [ms, gap] of [[1200, 300], [4300, 1500], [4900, 300], [8000, 2500]]) {
        const what = `${ms} ms five times, ${gap} ms between, the ${first} first${limits ? ', the strictest numbers' : ''}`;
        const w = fightOn(first, { limits, each: [{ way: 40 }, { way: 150 }] }), { m, room, phones } = w;
        for (let i = 0; i < 5; i++) {
          m.pause(ms);
          m.advance(gap);
        }
        m.advance(8000);
        everybodyPlays(w, what);
        assert.deepEqual([m.tampered, m.results, m.faults], [[], [], []], what);
        assert.ok(room.slots.every((p) => !p.left && p.conn), `${what}: both are in the match`);
        assert.ok(phones.every((p) => p.kicks.every((k) => k === KICK.IDLE)), `${what}: ${phones.map((p) => p.kicks)}`);
      }
    }
  }
});

test('its clock stood still with it for longer than the phones wait to come back: the match is called off, nobody lost it', () => {
  for (const first of ORDERS) {
    for (const paid of [false, true]) {
      const { m, phones } = fightOn(first, { paid, each: [{ way: 40 }, { way: 150 }] }), what = `the ${first} first${paid ? ', a paid room' : ''}`;
      m.pause(60000);
      m.advance(LIMITS.HOLD_MS + LIMITS.IDLE_MS + 1000);
      assert.ok(phones.every((p) => p.gaveUp), what);
      assert.deepEqual(m.results.map((r) => [r.reason, r.winner]), [[2, NONE]], what);
      assert.deepEqual([m.tampered, m.faults], [[], []], what);
    }
  }
});

// ---------------------------------------------------------------- what goes by the clock

/** The standstill comes as the phone's HELLO is on the line: its socket is open, the room has not read it yet. */
function standsBeforeHello(m, phone, ms) {
  phone.connect();
  m.advance(2.5 * phone.way);
  m.stand(ms);
}

test('a HELLO that came in time is read, however long the machine stood before it was', () => {
  for (const paid of [false, true]) {
    for (const first of ORDERS) {
      for (const ms of [4000, 5000, 7000, 11000]) {
        const what = `${ms} ms, the ${first} first${paid ? ', a paid room' : ''}`;
        const w = onMachine(first, { paid });
        w.phones[0].connect();
        w.m.advance(3000);
        standsBeforeHello(w.m, w.phones[1], ms);
        w.m.advance(2000);
        nobodyPaid(w, what);
        assert.equal(w.phones[1].backs, 0, `${what}: on the line it asked on`);
        while (w.room.match.phase !== PHASE.FIGHT && w.m.t < 1e8) w.m.advance(1000);
        everybodyPlays(w, what);
      }
    }
  }
});

test('a lobby waits as long as ever for its players: the time the machine stood is none of it', () => {
  for (const paid of [false, true]) {
    for (const first of ORDERS) {
      const what = `the ${first} first${paid ? ', a paid room' : ''}`;
      const w = onMachine(first, { paid });
      w.phones[0].connect();
      w.m.advance(45000);
      standsBeforeHello(w.m, w.phones[1], 11000);
      w.m.advance(2000);
      nobodyPaid(w, what);
      assert.equal(w.room.match.phase, PHASE.PREP, `${what}: it starts with both`);
      // one nobody comes to is void as ever, by its own clock
      const e = onMachine(first, { paid });
      e.m.advance(30000);
      e.m.stand(10000);
      e.m.advance(LIMITS.VOID_MS - 30000 - 500);
      assert.equal(e.room.match.phase, PHASE.LOBBY, what);
      e.m.advance(1000);
      assert.equal(e.room.match.phase, PHASE.VOID, what);
    }
  }
});

test('a ticket that was good when it came lets its player in, though it ran out while the machine stood', () => {
  for (const first of ORDERS) {
    const w = onMachine(first);
    w.phones[0].connect();
    w.m.advance(3000);
    w.m.tickets.t1 = { ...w.m.tickets.t1, expires: Math.ceil(w.m.t / 1000) + 2 };
    standsBeforeHello(w.m, w.phones[1], 4000);
    w.m.advance(1000);
    nobodyPaid(w, `the ${first} first`);
    // one that had run out before it came is refused as ever
    const old = onMachine(first);
    old.m.tickets.t0 = { ...old.m.tickets.t0, expires: Math.floor(old.m.t / 1000) - 1 };
    standsBeforeHello(old.m, old.phones[0], 4000);
    old.m.advance(1000);
    assert.deepEqual(old.phones[0].kicks, [KICK.TICKET_EXPIRED]);
  }
});

test('a paid room that measures a line first does not take its own standstill for the line', () => {
  for (const first of ORDERS) {
    for (const ms of [500, 4300, 7000]) {
      for (const at of [130, 170, 250, 400]) {            // (its HELLO is read after 120 ms; three PINGs, 200 ms apart)
        const what = `${ms} ms, ${at} ms after it came, the ${first} first`;
        const w = onMachine(first, { paid: true, cap: 150, each: [{ way: 40 }, { way: 40 }] });
        w.phones[0].connect();
        w.m.advance(3000);
        w.phones[1].connect();
        w.m.advance(at);
        w.m.stand(ms);
        w.m.advance(3000);
        nobodyPaid(w, what);
      }
    }
    // a line over the cap is refused on such a machine as on any other, also when a PING was on its way
    for (const way of [90, 250]) {
      for (let at = 3 * way + 10; at < 3 * way + 700; at += 60) {
        const slow = onMachine(first, { paid: true, cap: 150, each: [{ way: 40 }, { way }] });
        slow.phones[1].connect();
        slow.m.advance(at);
        slow.m.stand(1000);
        slow.m.advance(5000);
        assert.deepEqual(slow.phones[1].kicks, [KICK.SLOW_LINE], `a round trip of ${2 * way} ms, ${at} ms after it came`);
      }
    }
  }
});

test('one who is away has his whole time to come back: what the machine stood is none of it', () => {
  for (const paid of [false, true]) {
    for (const first of ORDERS) {
      const what = `the ${first} first${paid ? ', a paid room' : ''}`;
      const { m, room, phones: [a, b] } = fightOn(first, { paid });
      m.reach(() => room.closed(b.sock));                 // (his app was closed; started again it comes back, late)
      b.sock.shut = true;
      b.sock = null;
      m.advance(LIMITS.HOLD_MS - 2000);
      const again = new FreePhone(m, room, 1);
      standsBeforeHello(m, again, 4900);
      m.advance(1000);
      nobodyPaid({ m, room, phones: [a, again] }, what);
      everybodyPlays({ phones: [a, again] }, what);
      assert.equal(room.match.phase, PHASE.FIGHT, what);
      // nobody waits for longer than that by the room's own clock: he left, and the other one wins, as ever
      m.reach(() => room.closed(again.sock));
      again.sock.shut = true;
      again.sock = null;
      m.advance(10000);
      m.stand(4900);
      m.advance(LIMITS.HOLD_MS - 10000 - 500);
      assert.equal(room.match.phase, PHASE.FIGHT, what);
      m.advance(1000);
      assert.deepEqual([a.result.winner, a.result.reason], [0, 1], what);
    }
  }
});

test('the match is over and one of its players is on his way back: he hears how it ended, though the machine stood', () => {
  for (const first of ORDERS) {
    const { m, room, phones: [a, b] } = fightOn(first);
    b.cut();
    m.advance(10);
    room.match._conclude(0, 0);
    m.advance(2.5 * b.way - 10);
    m.stand(11000);
    m.advance(2000);
    assert.deepEqual([a, b].map((p) => p.result && p.result.winner), [0, 0], `the ${first} first`);
    assert.deepEqual([a.kicks, b.kicks], [[], []]);
    m.advance(10000);
    assert.ok(room.finished, 'and then the room closes, as ever');
  }
});

test('the room\'s measure of a line is the line\'s: a standstill is none of it, whatever waited in the machine', () => {
  for (const first of ORDERS) {
    for (const ms of [500, 2200, 4900]) {
      const w = fightOn(first, { each: [{ way: 40 }, { way: 100 }] });
      w.m.advance(5000);
      const was = w.room.slots.map((p) => p.rtt);
      for (let i = 0; i < 3; i++) {                       // (a PING on its way, or its answer)
        w.m.stand(ms);
        w.m.advance(1370);
      }
      w.room.slots.forEach((p, i) => assert.ok(Math.abs(p.rtt - was[i]) < 40, `${ms} ms, the ${first} first: ${Math.round(was[i])} -> ${Math.round(p.rtt)} ms`));
    }
  }
});

test('as long as the room holds a place: the phones gave up, so the match is called off; nobody lost it, left it or cheated', () => {
  for (const paid of [false, true]) {
    for (const first of ORDERS) {
      for (const ms of [LIMITS.HOLD_MS + 1000, 61000]) {
        for (const phase of [PHASE.PREP, PHASE.FIGHT]) {
          const what = `${ms} ms, phase ${phase}, the ${first} first${paid ? ', a paid room' : ''}`;
          const { m, room, phones } = onMachine(first, { paid });
          for (const p of phones) p.connect();
          while (room.match.phase !== phase) m.advance(100);
          m.advance(1000);
          phones[1].cut();                                 // (his line was just lost: he gives up before the other does)
          m.advance(100);
          m.stand(ms);
          m.advance(2000);
          assert.deepEqual(m.results.map((r) => [r.winner, r.reason]), [[NONE, 2]], `${what}: void, a paid room's fees go back`);
          assert.deepEqual(m.results[0].players.map((p) => [p.joined, p.left]), [[true, false], [true, false]], what);
          assert.deepEqual(m.tampered, [], what);
          for (const p of phones) assert.ok(p.gaveUp || String(p.kicks) === String(KICK.RESTARTED), `${what}: told ${p.kicks}`);
          m.advance(20000);
          assert.ok(room.finished, what);
          assert.deepEqual(m.faults, [], what);
        }
      }
    }
  }
  // one that was decided keeps its result
  for (const first of ORDERS) {
    const { m, room, phones } = fightOn(first);
    room.match._conclude(0, 0);
    m.advance(100);
    m.stand(61000);
    m.advance(2000);
    assert.deepEqual(m.results.map((r) => [r.winner, r.reason]), [[0, 0]]);
    assert.deepEqual(phones.map((p) => p.result && p.result.winner), [0, 0], `the ${first} first`);
    assert.deepEqual(phones.map((p) => p.kicks), [[], []]);
  }
});

test('one long standstill after the other, and only the faster line is back in between: if the other does not come either, nobody lost', () => {
  for (const paid of [false, true]) {
    for (const first of ORDERS) {
      for (const [ms, gap, times] of [[20000, 150, 2], [12000, 100, 3]]) {
        const what = `${times} times ${ms} ms, the ${first} first${paid ? ', a paid room' : ''}`;
        const { m, phones } = fightOn(first, { paid, each: [{ way: 30 }, { way: 200 }] });
        for (let i = 0; i < times; i++) {
          m.stand(ms);
          m.advance(gap);
        }
        m.advance(60000);
        assert.deepEqual(m.results.map((r) => [r.winner, r.reason]), [[NONE, 2]], `${what}: void, a paid room's fees go back`);
        assert.deepEqual(m.results[0].players.map((p) => [p.joined, p.left]), [[true, false], [true, false]], what);
        assert.deepEqual(m.tampered, [], what);
        for (const p of phones) assert.ok(p.gaveUp || p.result || String(p.kicks) === String(KICK.RESTARTED), `${what}: told ${p.kicks}`);
        assert.deepEqual(m.faults, [], what);
      }
    }
  }
  // both back in the end: the match goes on, and who loses his line for good later is out as ever
  for (const first of ORDERS) {
    for (const [ms, gap, times] of [[15500, 200, 2], [18000, 2000, 2], [12000, 1500, 3], [4000, 1000, 12]]) {
      const w = fightOn(first, { limits: STRICT, each: [{ way: 30 }, { way: 200 }] }), what = `${times} times ${ms} ms, the ${first} first`;
      for (let i = 0; i < times; i++) {
        w.m.stand(ms);
        w.m.advance(gap);
      }
      w.m.advance(45000);
      nobodyPaid(w, what);
      everybodyPlays(w, what);
      w.phones[1].dead = true;
      w.m.advance(45000);
      assert.deepEqual(w.m.results.map((r) => [r.winner, r.reason]), [[0, 1]], what);
    }
  }
});

test('a machine whose clock is set back: the match goes on without a pause', () => {
  const { host, room } = makeRoom();
  const phones = join(room, 2);
  play(host, room, phones, 120);
  const tick = room.tick, sent = phones[0].all(S.PING).length;
  host.t -= 20000;
  host.timer.at -= 20000;                                  // (a timer counts the time that passes)
  play(host, room, phones, 120);
  assert.ok(room.tick >= tick + 119, `${room.tick - tick} ticks in 2 s`);
  assert.equal(room.lateTicks, 0);
  assert.equal(phones[0].all(S.PING).length, sent + 2, 'its PINGs too');
  play(host, room, phones, 600);
  assert.ok(phones.every((p) => p.code === null), 'nobody is put out');
  assert.deepEqual(room.slots.map((p) => [p.counts.early, p.counts.dropped]), [[0, 0], [0, 0]], 'every message is read');
});

test('how late the room is, as the load test asks from outside: a standstill is over once it goes on', () => {
  const { host, room } = makeRoom();
  join(room, 2);
  /** How long after its time the timer comes for the tick after the last one (load/node_host.mjs), ms. */
  const late = (h, r) => h.timer.at - (r.t0 + ((r.tick + 1) * 1000) / 60);
  assert.equal(room.t0, host.t);
  for (const ms of [0, 1000, 250, 9000]) {
    host.t += ms;
    host.advance(500);
    assert.ok(Math.abs(late(host, room)) < 0.01, `${late(host, room)} ms, ${ms} ms after a standstill`);
  }
  host.t -= 20000;                                         // (its clock is set back)
  host.timer.at -= 20000;
  host.advance(500);
  assert.ok(Math.abs(late(host, room)) < 0.01, `${late(host, room)} ms`);
  room.saveNow();
  const { host: h, room: r } = restart(host, { down: 2000 });
  h.advance(500);
  assert.ok(Math.abs(late(h, r)) < 0.01, `${late(h, r)} ms, made again from its save`);
});

test('a room that stood still and is made again from its save goes on from its own clock', () => {
  const { host, room } = makeRoom();
  join(room, 1);
  play(host, room, [], 60 * 30);
  host.t += 20000;                                         // the machine stands still for 20 s
  play(host, room, [], 60 * 10);
  room.saveNow();
  assert.equal(host.saved.savedAt, host.t, 'the save has the host\'s time: how old it is counts by that');
  const { host: h, room: r } = restart(host, { down: 2000 });
  const left = LIMITS.VOID_MS - 40000;                     // 40 s of the lobby's minute are over
  play(h, r, [], Math.floor((left - 300) / TICK_MS));
  assert.equal(r.match.phase, PHASE.LOBBY);
  play(h, r, [], Math.ceil(600 / TICK_MS));
  assert.equal(r.match.phase, PHASE.VOID);
});
