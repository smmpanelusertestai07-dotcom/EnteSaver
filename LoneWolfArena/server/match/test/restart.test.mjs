// PERSISTENCE through the room (src/core/room.js): its saves through the host's store, and a
// restarted host making the room again from the last one (MatchRoom.restore). A restart in the
// lobby or in the middle of a round goes on, the players coming back with their tickets and the
// same D; a save too old, a restart loop or a save it cannot read is VOID; everyone away past the
// hold is VOID, whoever was heard last (a restart nobody comes back to, every line lost).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { PERSIST, LIMITS, MatchRoom } from '../src/core/room.js';
import { C as CT, S, KICK, PHASE, NONE } from '../src/core/codec.js';
import * as C from '../src/core/combat.js';
import { FakeHost, NUMBERS_V, Phone, TICK_MS, play, makeRoom, join, restart } from './room_harness.mjs';
import { fightOn } from './standstill_harness.mjs';

const ready = (phones) => phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
const ticksOf = (ms) => Math.ceil(ms / TICK_MS);

/** New sockets for these slots with their tickets (a phone coming back after a restart). */
function back(room, slots) {
  return slots.map((s) => {
    const ph = new Phone(room);
    ph.hello(`t${s}`);
    return ph;
  });
}

/** Plays until the match is in `phase`. */
function to(host, room, phones, phase, limit = ticksOf(120000)) {
  for (let i = 0; i < limit && room.match.phase !== phase; i++) play(host, room, phones, 1);
  assert.equal(room.match.phase, phase);
}

/** The fight of the round going on goes to side 0 (the room's own damage path), up to its BREAK or END. */
function winRound(host, room, phones) {
  to(host, room, phones, PHASE.FIGHT);
  const m = room.match;
  for (const f of m.fighters) if (f.team === 1 && f.alive) C.takeDamage(m, f, 9999, C.ZONE.BODY, m.fighters[0], C.CAUSE.GUN);
  for (let i = 0; i < ticksOf(5000) && m.phase === PHASE.FIGHT; i++) play(host, room, phones, 1);
}

test('saves: when made, at the first joins, every 5 s, as each round begins and at a leave; the result drops the save', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  assert.deepEqual(host.saves, [0]);
  assert.equal(host.saved.v, PERSIST.V);
  assert.equal(host.saved.room, 'room-1');
  assert.equal(host.saved.round, null);
  assert.deepEqual(host.saved.config.players.map((p) => p.account), ['acct-0', 'acct-1', 'acct-2', 'acct-3']);
  const ph = join(room, 4);
  play(host, room, ph, 1);
  assert.deepEqual(host.saves, [0, 1], 'the joins: their seqs and tickets, once');
  assert.deepEqual(host.saved.nonces.map(([, slot]) => slot), [0, 1, 2, 3]);
  assert.ok(host.saved.players.every((p) => p.joined && !p.left && p.nextSeq === 1));
  play(host, room, ph, PERSIST.SAVE_TICKS);
  assert.deepEqual(host.saves, [0, 1, 1 + PERSIST.SAVE_TICKS], 'every 5 s');
  ready(ph);
  const began = room.tick;
  assert.equal(room.match.phase, PHASE.PREP);
  play(host, room, ph, 1);
  assert.deepEqual(host.saves.at(-1), began + 1, 'as the round begins');
  assert.equal(host.saved.round.round, 1);
  assert.equal(host.saved.round.fighters.length, 4);
  winRound(host, room, ph);
  to(host, room, ph, PHASE.PREP);
  assert.equal(host.saves.at(-1), room.tick, 'round 2 began on this tick');
  assert.equal(host.saved.round.round, 2);
  assert.deepEqual(host.saved.round.scores, [1, 0]);
  const n = host.saves.length;
  ph[3].send({ type: CT.LEAVE });
  play(host, room, ph, 1);
  assert.equal(host.saves.length, n + 1, 'a leave');
  assert.equal(host.saved.players[3].left, true);
  // the last of side 1 leaves: side 0 wins; the result drops the save and nothing is saved after
  ph[1].send({ type: CT.LEAVE });
  assert.equal(host.results.length, 1);
  assert.equal(host.saved, null);
  play(host, room, ph, ticksOf(12000));
  assert.equal(host.saves.length, n + 1);
  assert.ok(room.finished);
});

test('saveNow (the host shutting down): a save at once, whatever is due; none after the result', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  play(host, room, [a, b], 10);
  const n = host.saves.length;
  host.t += 5;                                     // between two ticks
  room.saveNow();
  assert.equal(host.saves.length, n + 1);
  assert.deepEqual([host.saved.savedAt, host.saved.tick], [host.t, room.tick], 'a restart counts its downtime from here');
  play(host, room, [a, b], PERSIST.SAVE_TICKS - 1);
  assert.equal(host.saves.length, n + 1, 'the next one 5 s on');
  play(host, room, [a, b], 1);
  assert.equal(host.saves.length, n + 2);
  ready([a, b]);
  b.send({ type: CT.LEAVE });
  assert.equal(host.results.length, 1);
  room.saveNow();
  assert.equal(host.saves.length, n + 2);
  assert.equal(host.saved, null);
});

test('a restart in the middle of a round: it begins again as it began; the phones come back with their tickets and the same D', () => {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  // the tickets expire now: coming back needs the nonces the room let in
  for (const t of Object.values(host.tickets)) t.expires = Math.floor(host.t / 1000);
  ready([a, b]);
  room.measures.c[0] = 5;                          // aim measures of round 1 (kept) ...
  winRound(host, room, [a, b]);
  room.players[0].counts.late = 3;                 // (saved as round 2 begins)
  to(host, room, [a, b], PHASE.FIGHT);
  room.measures.c[1] = 9;                          // ... and of round 2 (played again: not kept)
  play(host, room, [a, b], 200);
  const m = room.match;
  assert.deepEqual([m.round, m.scores], [2, [1, 0]]);
  const saved = host.saved;
  assert.equal(saved.round.round, 2);
  assert.ok(saved.tick > m.roundSaveTick, 'the last save is a later one');

  const { host: h2, room: r2 } = restart(host, { down: 4000 });
  const m2 = r2.match;
  assert.equal(r2.tick, saved.tick, 'the tick goes on from the save');
  assert.deepEqual([m2.phase, m2.round, m2.scores, m2.gun], [PHASE.PREP, 2, [1, 0], m.gun]);
  assert.equal(m2.phaseStart, saved.tick);
  assert.deepEqual(m2.fighters.map((f) => f.gunId), m.fighters.map((f) => f.gunId));
  assert.deepEqual(m2.fighters.map((f) => f.stats.kills), [1, 0], 'round 1 counted once');
  assert.deepEqual([...m2.picks], [...m.picks]);
  assert.deepEqual(r2.measures.save(), saved.measures, 'the aim measures as the round began');
  assert.deepEqual([r2.measures.c[0], r2.measures.c[1]], [5, 0]);
  assert.equal(r2.players[0].counts.late, 3);
  assert.ok(r2.slots.every((p) => p.joined && !p.left && p.conn === null && p.awaySince === h2.t));
  assert.deepEqual(h2.results, []);
  const yaws = m2.fighters.map((f) => f.m.yaw);

  play(h2, r2, [], 30);
  assert.deepEqual(m2.fighters.map((f) => f.m.yaw), yaws, 'away: they stand as placed');
  assert.equal(h2.saved.restarts, 1);
  assert.equal(h2.saved.tick, saved.tick + 1, 'saved at its first wake');
  // its own save: a second restart goes on from the same round start
  const { host: h3, room: r3 } = restart(h2);
  assert.deepEqual([r3.match.phase, r3.match.round, r3.match.scores, r3.measures.c[0]], [PHASE.PREP, 2, [1, 0], 5]);
  play(h3, r3, [], 1);
  assert.equal(h3.saved.restarts, 2);
  const [a2, b2] = back(r2, [0, 1]);
  assert.ok(a2.open && b2.open, 'expired tickets let in before');
  assert.equal(a2.D, a.D);
  assert.equal(b2.D, b.D);
  const round = a2.last(S.ROUND);
  assert.deepEqual([round.phase, round.round, round.scores], [PHASE.PREP, 2, [1, 0]]);
  // the match goes on to its end on the new host; nobody is punished for the restart
  winRound(h2, r2, [a2, b2]);
  assert.deepEqual(r2.match.scores, [2, 0]);
  b2.send({ type: CT.LEAVE });
  const row = h2.results[0];
  assert.deepEqual([row.winner, row.reason], [0, 1]);
  assert.deepEqual(row.players.map((p) => p.kills), [2, 0]);
  assert.equal(a2.code, null);
  assert.deepEqual(h2.tampered, []);
  assert.deepEqual(row.players[0].counts.early + row.players[0].counts.duplicate, 0);
});

test('a restart in the lobby: who joined, who is ready and the tickets let in are kept; its clocks stood still while down', () => {
  const { host, room } = makeRoom();
  const [a] = join(room, 1);
  ready([a]);
  play(host, room, [a], 2 * PERSIST.SAVE_TICKS + 1);
  assert.equal(host.saves.at(-1), room.tick);
  // saved 10 s into the lobby: 50 s left before it is VOID (60 s from the start); 30 s down do not count
  const { host: h2, room: r2 } = restart(host, { down: 30000 });
  assert.equal(r2.match.phase, PHASE.LOBBY);
  const p0 = r2.players[0];
  assert.deepEqual([p0.joined, p0.ready, p0.conn, p0.awaySince], [true, true, null, -1]);
  play(h2, r2, [], ticksOf(49000));
  assert.equal(r2.match.phase, PHASE.LOBBY);
  play(h2, r2, [], ticksOf(1500));
  assert.equal(r2.match.phase, PHASE.VOID);
  assert.equal(h2.results[0].reason, 2);

  // again from the same save: a comes back with its ticket, b joins: both ready, it begins
  const { room: r3 } = restart(host, { down: 30000 });
  const [a3] = back(r3, [0]);
  assert.equal(a3.D, a.D);
  assert.equal(a3.last(S.ROSTER).players[0].flags & 2, 2, 'still ready');
  const [b3] = back(r3, [1]);
  assert.equal(r3.match.phase, PHASE.LOBBY);
  ready([b3]);
  assert.equal(r3.match.phase, PHASE.PREP);
  assert.ok(a3.open && b3.open);
});

test('a save too old, a fourth restart or a save it cannot read: VOID at once, the row reported, KICK RESTARTED', () => {
  const cases = [
    ['too old', PERSIST.RESUME_MS + 1, null, []],
    ['a fourth restart', 1000, (s) => { s.restarts = PERSIST.RESTARTS; }, []],
    ['another format', 1000, (s) => { s.v = PERSIST.V + 1; }, []],
    ['another room', 1000, (s) => { s.room = 'room-2'; }, []],
    ['other gun numbers', 1000, (s) => { s.config.numbers = NUMBERS_V - 1; }, []],
    ['no clock', 1000, (s) => { delete s.createdAt; }, ['a save without its clocks']],
    ['a bad round', 1000, (s) => { s.round.rng = [1, 2]; }, ['not a round start']],
    ['no players', 1000, (s) => { s.players = 7; }, ['s.players is not iterable']],
  ];
  for (const [what, down, change, logged] of cases) {
    const { host, room } = makeRoom();
    const ph = join(room, 2);
    ready(ph);
    play(host, room, ph, 400);
    const saved = structuredClone(host.saved);
    if (change) change(saved);
    const errors = [];
    host.error = (e) => errors.push(e.message);
    const { host: h2, room: r2 } = restart(host, { down, saved });
    assert.deepEqual(errors, logged, what);
    assert.equal(r2.match.phase, PHASE.VOID, what);
    assert.equal(h2.results.length, 1, what);
    assert.deepEqual([h2.results[0].reason, h2.results[0].winner, h2.results[0].room], [2, NONE, 'room-1'], what);
    if (what !== 'no players') assert.deepEqual(h2.results[0].players.map((p) => p.joined), [true, true], what);
    const [x] = back(r2, [0]);
    assert.equal(x.last(S.KICK).reason, KICK.RESTARTED, what);
    assert.equal(x.code, 4000 + KICK.RESTARTED, what);
    const old = new Phone(r2);
    old.hello('t1', NUMBERS_V - 1);
    assert.equal(old.last(S.KICK).reason, KICK.BAD_NUMBERS, `${what}: an app with the numbers before is told to update`);
    play(h2, r2, [], ticksOf(10000) + 2);
    assert.ok(r2.finished && h2.finished, what);
    assert.deepEqual(h2.saves, [], `${what}: never saved`);
    const late = new Phone(r2);
    assert.equal(late.last(S.KICK).reason, KICK.RESTARTED, what);
  }
  // the edge: a save exactly 60 s old goes on, 1 ms older is VOID
  const { host, room } = makeRoom();
  const ph = join(room, 2);
  ready(ph);
  play(host, room, ph, 400);
  const at = { ...host.saved, savedAt: 2_000_000 };
  assert.equal(restart(host, { down: PERSIST.RESUME_MS, saved: at }).room.match.phase, PHASE.PREP);
  assert.equal(restart(host, { down: PERSIST.RESUME_MS + 1, saved: at }).room.match.phase, PHASE.VOID);
  // no config a room can be made of: nothing (the host drops the save)
  const errors = [];
  const h = new FakeHost();
  h.error = (e) => errors.push(e.message);
  assert.equal(MatchRoom.restore(h, { ...host.saved, config: null }), null);
  assert.equal(errors.length, 1);
});

test('a store that fails to save: logged, and the match goes on', () => {
  const { host, room } = makeRoom();
  const errors = [];
  host.error = (e) => errors.push(e.message);
  host.store.save = () => {
    throw new Error('storage down');
  };
  const ph = join(room, 2);
  ready(ph);
  play(host, room, ph, PERSIST.SAVE_TICKS + 2);
  assert.deepEqual(errors, ['storage down', 'storage down']);
  assert.equal(room.match.phase, PHASE.PREP);
  assert.ok(ph.every((x) => x.open));
});

test('everyone away past the hold at once is VOID, whatever the slot order; a side away alone loses', () => {
  for (const gone of [[0, 1], [1, 0], [0], [1]]) {
    const { host, room } = makeRoom();
    const ph = join(room, 2);
    ready(ph);
    to(host, room, ph, PHASE.FIGHT);
    for (const s of gone) room.closed(ph[s]);
    const here = ph.filter((_, s) => !gone.includes(s));
    play(host, room, here, ticksOf(LIMITS.HOLD_MS) - 2);
    assert.equal(host.results.length, 0, `${gone}: held 30 s`);
    play(host, room, here, 4);
    const r = host.results[0];
    if (gone.length === 2) assert.deepEqual([r.reason, r.winner], [2, NONE], `${gone}`);
    else assert.deepEqual([r.reason, r.winner], [1, 1 - gone[0]], `${gone}`);
  }
  // a restart nobody comes back to
  const { host, room } = makeRoom({ perTeam: 2 });
  const ph = join(room, 4);
  ready(ph);
  to(host, room, ph, PHASE.FIGHT);
  const { host: h2, room: r2 } = restart(host);
  play(h2, r2, [], ticksOf(LIMITS.HOLD_MS) + 2);
  assert.deepEqual([h2.results[0].reason, h2.results[0].winner], [2, NONE]);
  assert.ok(h2.results[0].players.every((p) => p.left));
});

/** A match in its fight, a second into it; the phones in it (perTeam a side). */
function inFight(perTeam = 1) {
  const { host, room } = makeRoom({ perTeam });
  const ph = join(room, 2 * perTeam);
  ready(ph);
  to(host, room, ph, PHASE.FIGHT);
  play(host, room, ph, 60);
  return { host, room, ph };
}

test('every line lost (nothing is heard any more, the sockets still open): VOID, whoever was heard last and by how much', () => {
  for (const [first, gap] of [[0, 0], [0, 2], [1, 2], [0, 300], [1, 300], [0, 1500], [1, 1500]]) {
    const { host, room, ph } = inFight(), what = `${1 - first} heard ${gap} ticks longer`;
    if (gap) play(host, room, [ph[1 - first]], gap);
    // silent: IDLE after 10 s each, then the holds; over with the last one's
    const t = host.t;
    while (host.results.length === 0 && host.t - t < 60000) host.advance(TICK_MS);
    const r = host.results[0];
    assert.deepEqual([r.reason, r.winner, r.players.map((p) => p.left)], [2, NONE, [true, true]], what);
    assert.ok(Math.abs(host.t - t - LIMITS.IDLE_MS - LIMITS.HOLD_MS) < 100, `${what}: ${host.t - t} ms`);
    assert.deepEqual(host.tampered, [], what);
  }
  // DUO: a side of which one was heard last; and one that had left before
  for (const last of [0, 3]) {
    const { host, room, ph } = inFight(2);
    if (last === 3) ph[2].send({ type: CT.LEAVE });
    play(host, room, [ph[last]], 120);
    host.advance(LIMITS.IDLE_MS + LIMITS.HOLD_MS + 100);
    assert.deepEqual(host.results.map((r) => [r.reason, r.winner]), [[2, NONE]], `${last} heard last`);
  }
});

test('every socket closed within a few ms: VOID, whichever went first', () => {
  for (const order of [[0, 1], [1, 0]]) {
    for (const apart of [0, 1, 17, 900]) {
      for (const at of [0, 8, 16]) {                     // (wherever in a tick the first one goes)
        const { host, room, ph } = inFight(), what = `${order}, ${apart} ms apart, ${at} ms into a tick`;
        host.advance(at);
        room.closed(ph[order[0]]);
        host.advance(apart);
        room.closed(ph[order[1]]);
        host.advance(LIMITS.HOLD_MS + 100);
        assert.deepEqual(host.results.map((r) => [r.reason, r.winner]), [[2, NONE]], what);
      }
    }
  }
});

test('one line lost while the other side plays on: out after 10 s of silence and the 30 s hold, the other side wins', () => {
  for (const gone of [0, 1]) {
    const { host, room, ph } = inFight();
    const t = host.t;
    while (host.results.length === 0 && host.t - t < 60000) play(host, room, [ph[1 - gone]], 1);
    assert.deepEqual([host.results[0].reason, host.results[0].winner], [1, 1 - gone]);
    assert.ok(Math.abs(host.t - t - LIMITS.IDLE_MS - LIMITS.HOLD_MS) < 100, `${host.t - t} ms`);
  }
  // three of four lines lost, one player still there: his side wins, though his mate is out too
  const { host, room, ph } = inFight(2);
  for (const s of [3, 0, 2]) {
    room.closed(ph[s]);
    host.advance(1);
  }
  play(host, room, [ph[1]], ticksOf(LIMITS.HOLD_MS) + 2);
  assert.deepEqual([host.results[0].reason, host.results[0].winner], [1, 1]);
});

test('nobody\'s hold runs while nobody is here: the first one back puts nobody out, and the others have what was left of theirs', () => {
  for (const [first, after] of [[0, 25000], [1, 29900]]) {
    const { host, room, ph } = inFight();
    // the first is gone 6 s before the other; then nobody is here for `after` ms
    room.closed(ph[first]);
    play(host, room, [ph[1 - first]], ticksOf(6000));
    room.closed(ph[1 - first]);
    host.advance(after);
    assert.equal(host.results.length, 0);
    const [b] = back(room, [1 - first]);
    play(host, room, [b], ticksOf(23000));
    assert.equal(host.results.length, 0, 'the other is still held: 6 s and 23 s of his 30');
    const [a] = back(room, [first]);
    assert.ok(a.open);
    play(host, room, [a, b], 60);
    assert.ok(room.slots.every((p) => !p.left && p.conn));
    // away again: a hold of its own
    room.closed(a);
    play(host, room, [b], ticksOf(LIMITS.HOLD_MS) - 2);
    assert.equal(host.results.length, 0);
    play(host, room, [b], 4);
    assert.deepEqual([host.results[0].reason, host.results[0].winner], [1, 1 - first]);
  }
  // and the one not back by then is out
  const { host, room, ph } = inFight();
  room.closed(ph[0]);
  play(host, room, [ph[1]], ticksOf(6000));
  room.closed(ph[1]);
  host.advance(20000);
  const [b] = back(room, [1]);
  play(host, room, [b], ticksOf(24000) - 3);
  assert.equal(host.results.length, 0);
  play(host, room, [b], 6);
  assert.deepEqual([host.results[0].reason, host.results[0].winner], [1, 1]);
});

test('the machine\'s own network is gone for a while: whoever has the faster line, the match goes on or nobody lost it', () => {
  for (const paid of [false, true]) {
    for (const [ms, ends] of [[3000, []], [12000, []], [20000, []], [31000, [[2, NONE]]], [45000, [[2, NONE]]]]) {
      for (const ways of [[30, 200], [200, 30], [80, 81]]) {
        const what = `${ms} ms, ways ${ways}${paid ? ', a paid room' : ''}`;
        const { m, room, phones } = fightOn('timer', { paid, each: ways.map((way) => ({ way })) });
        for (const p of phones) p.dead = true;
        m.later(ms, () => { for (const p of phones) p.dead = false; });
        m.advance(ms + 45000);
        assert.deepEqual(m.results.map((r) => [r.reason, r.winner]), ends, what);
        assert.deepEqual([m.tampered, m.faults], [[], []], what);
        if (ends.length === 0) assert.ok(phones.every((p) => p.in) && room.slots.every((p) => !p.left), `${what}: both are back`);
      }
    }
  }
});

test('... and so it is when it is gone for about as long as the phones try to come back: one may be too late then, and has not lost', () => {
  const ends = new Map();
  for (const ways of [[30, 200], [200, 30], [80, 81]]) {
    for (const later of [0, 137, 274]) {
      const what = `ways ${ways}, ${later} ms later`;
      const { m, room, phones } = fightOn('timer', { paid: true, each: ways.map((way) => ({ way })) });
      m.advance(later);
      for (const p of phones) p.dead = true;
      m.later(27000, () => { for (const p of phones) p.dead = false; });
      m.advance(27000 + 36000);
      const back = phones.filter((p) => !p.gaveUp).length;
      assert.deepEqual(m.results.map((r) => [r.reason, r.winner]), back === 2 ? [] : [[2, NONE]], `${what}: ${back} of them back`);
      assert.deepEqual([m.tampered, m.faults], [[], []], what);
      if (back === 2) assert.ok(phones.every((p) => p.in) && room.slots.every((p) => !p.left), what);
      ends.set(back, (ends.get(back) ?? 0) + 1);
    }
  }
  assert.deepEqual([...ends.keys()].sort(), [0, 1, 2], 'nobody back, one of them, both');
});

test('every line lost at once and nobody back for 20 s: a side that stays away after that has not lost, and nobody has won', () => {
  /** Every line is lost at once, nobody is there for `gone` ms, then only the slots of `who` come back, and play on. */
  const lost = (perTeam, gone, who) => {
    const w = inFight(perTeam);
    for (const p of w.ph) w.room.closed(p);
    w.host.advance(gone);
    w.on = back(w.room, who);
    play(w.host, w.room, w.on, ticksOf(LIMITS.HOLD_MS) - 3);
    assert.equal(w.host.results.length, 0, 'held 30 s');
    play(w.host, w.room, w.on, 6);
    w.ends = w.host.results.map((r) => [r.reason, r.winner]);
    return w;
  };
  for (const one of [0, 1]) {
    const { room, host, on, ends } = lost(1, 24000, [one]);
    assert.deepEqual(ends, [[2, NONE]], `only ${one} is back: void, a paid room's fees go back`);
    assert.deepEqual([on[0].last(S.RESULT).reason, host.results[0].players.map((p) => p.left)], [2, [false, false]]);
    assert.equal(back(room, [1 - one])[0].last(S.KICK).reason, KICK.RESTARTED, 'the other one comes after all: it was called off');
    // a short one gives every phone its time: who stays away then has left, as ever
    assert.deepEqual(lost(1, 15000, [one]).ends, [[1, one]], `${one} back after 15 s`);
  }
  // both back: the time is over for him who is lost alone later
  const w = lost(1, 24000, [0, 1]);
  assert.deepEqual(w.ends, []);
  w.room.closed(w.on[1]);
  play(w.host, w.room, [w.on[0]], ticksOf(LIMITS.HOLD_MS) + 3);
  assert.deepEqual(w.host.results.map((r) => [r.reason, r.winner]), [[1, 0]]);
  // DUO: a side that stays away; one of a side: he is out, and his mate plays on
  assert.deepEqual(lost(2, 24000, [0, 2]).ends, [[2, NONE]]);
  const { room, ends } = lost(2, 24000, [0, 1, 2]);
  assert.deepEqual([ends, room.slots.map((p) => p.left)], [[], [false, false, false, true]]);
  // a restart takes every line at once too: with a save so old, and with a fresh one
  for (const [down, end] of [[24000, [2, NONE]], [3000, [1, 0]]]) {
    const { host, room: r0, ph } = inFight();
    play(host, r0, ph, 1);
    r0.saveNow();
    const { host: h, room: r } = restart(host, { down });
    const [p] = back(r, [0]);
    play(h, r, [p], ticksOf(LIMITS.HOLD_MS) + 3);
    assert.deepEqual(h.results.map((x) => [x.reason, x.winner]), [end], `down for ${down} ms`);
  }
});

test('a player who left after its round began is still out after a restart; its team plays on', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const ph = join(room, 4);
  ready(ph);
  to(host, room, ph, PHASE.FIGHT);
  ph[2].send({ type: CT.LEAVE });
  play(host, room, ph, 1);
  assert.equal(host.saved.players[2].left, true);
  assert.equal(host.saved.round.fighters[2].left, false, 'it began the round');
  const { host: h2, room: r2 } = restart(host);
  assert.equal(r2.match.phase, PHASE.PREP);
  assert.deepEqual([r2.players[2].left, r2.match.fighters[2].left, r2.match.fighters[2].alive], [true, true, false]);
  const [p2] = back(r2, [2]);
  assert.equal(p2.last(S.KICK).reason, KICK.LEFT);
  const others = back(r2, [0, 1, 3]);
  assert.ok(others.every((x) => x.open));
  winRound(h2, r2, others);
  assert.deepEqual(r2.match.scores, [1, 0]);
});
