// The lag allowance (design/MATCH_SERVER.txt LAG COMPENSATION, SNAPSHOT's interp_ticks): the
// phones draw the others 3 snapshot intervals behind the newest snapshot, the room believes a
// shot's view as far back as its own measure of that phone's delay (round trip + 3 x snap_every +
// its queue + 2 ticks) up to REWIND (20 ticks, 333 ms), and it keeps every fighter's positions for
// HISTORY ticks, enough for the deepest rewind. Last, a whole line: an honest phone far from the
// room (each message delayed both ways, the room's own PINGs measuring it) is believed at a round
// trip of 150 ms, the paid rooms' cap, and held to the cap at 300 ms.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { LIMITS, INTERP_SNAPS } from '../src/core/room.js';
import * as C from '../src/core/combat.js';
import { C as CT, S, MODE, encodeClient, decodeServer } from '../src/core/codec.js';
import { FakeHost, makeRoom, claims, tickOf } from './room_harness.mjs';
import { MatchRoom } from '../src/core/room.js';

test('the rewind: the round trip, 3 snapshot intervals, the queue and 2 ticks, at most 20 ticks (333 ms)', () => {
  assert.equal(INTERP_SNAPS, 3);
  assert.equal(LIMITS.REWIND, 20);
  const { room } = makeRoom();                     // 1 v 1: 30 snapshots a second (snap_every 2)
  assert.equal(room.snapEvery, 2);
  const p = room.players[0];
  p.queueAvg = 2;
  p.rtt = 100;                                     // 6 ticks
  assert.equal(room.rewindOf(p), 6 + 3 * 2 + 2 + 2);
  p.rtt = 150;                                     // the paid rooms' cap: 9 ticks, inside the rewind
  assert.equal(room.rewindOf(p), 19);
  p.rtt = 170;
  assert.equal(room.rewindOf(p), LIMITS.REWIND, 'from about 167 ms on, the cap');
  p.rtt = -1;
  p.queueAvg = 0;
  assert.equal(room.rewindOf(p), 3 * 2 + 2, 'before the first PONG: the interpolation and 2 ticks');
  // a battle royale: 20 snapshots a second (snap_every 3), whose interpolation is 9 ticks
  const br = makeRoom({ perTeam: 5, mode: MODE.BR }).room;
  assert.equal(br.snapEvery, 3);
  const q = br.players[0];
  q.queueAvg = 3;
  q.rtt = 50;                                      // 3 ticks
  assert.equal(br.rewindOf(q), 3 + 9 + 3 + 2);
  q.rtt = 110;
  assert.equal(br.rewindOf(q), LIMITS.REWIND, 'from about 100 ms on, the cap');
});

test('the room keeps every fighter\'s positions long enough for the deepest rewind (HISTORY 26)', () => {
  assert.equal(C.HISTORY, 26);
  assert.ok(C.HISTORY >= LIMITS.REWIND + 2, 'the deepest view and the tick after it, to interpolate between');
  const f = new C.Fighter(0, 0);
  for (let n = 100; n <= 140; n++) {
    f.m.body.place(n * 0.1, 0, 0);
    f.remember(n);
  }
  // tick 141 steps: the newest kept is 140; its shots are rewound at most REWIND from there
  const now = 140;
  const out = { x: 0, y: 0, z: 0, yaw: 0, stance: 0 };
  assert.ok(f.at(now - LIMITS.REWIND - 0.5, out), 'the deepest rewind, between two kept ticks');
  assert.ok(Math.abs(out.x - (now - LIMITS.REWIND - 0.5) * 0.1) < 1e-5, 'where it was then (positions are float32)');
  assert.ok(f.at(now - C.HISTORY + 1, out), 'the oldest kept');
  assert.equal(f.at(now - C.HISTORY, out), false, 'one older: gone (a view there would count as now)');
});

// ---------------------------------------------------------------- a whole line

const TICK = 60 / 1000;                            // ticks a ms

/** A host whose every message reaches its phone `down` ms later (the phone's own line). */
class LineHost extends FakeHost {
  send(conn, bytes) {
    conn.arrive(this.t + conn.downMs, Uint8Array.from(bytes));
  }
}

/**
 * An honest phone at the far end of a line of `oneWayMs` each way: it answers the room's PINGs, runs
 * its input clock a lead of half the round trip plus 2 ticks (and the batch) ahead of the room's
 * tick as the newest snapshot gives it, and draws the others INTERP_SNAPS snapshot intervals behind
 * that snapshot: the view of each INPUT is that drawing's time when it sampled the INPUT's first tick.
 */
class FarPhone {
  constructor(room, host, ticket, oneWayMs) {
    this.room = room;
    this.host = host;
    this.ticket = ticket;
    this.downMs = oneWayMs;
    this.upMs = oneWayMs;
    this.inbox = [];
    this.outbox = [];
    this.welcome = null;
    this.code = null;
    this.newest = -1;                              // the newest snapshot's tick ...
    this.newestAt = 0;                             // ... and when it came (ms)
    this.nextT = -1;                               // the room tick whose input it samples next
    this.pending = [];
    this.view = 0;
    room.open(this);
    this.send({ type: CT.HELLO, proto: 1, numbers: room.numbers, ticket });
  }

  arrive(at, bytes) {
    this.inbox.push({ at, bytes });
  }

  onClose(code) {
    this.code = code;
  }

  send(msg) {
    this.outbox.push({ at: this.host.t + this.upMs, bytes: encodeClient(msg) });
  }

  /** The room's tick now as the phone believes it (the newest snapshot, its age and the way down). */
  tickNow(now) {
    return this.newest + (now - this.newestAt + this.downMs) * TICK;
  }

  /** The time the phone draws the others at now. */
  drawn(now) {
    return this.newest + (now - this.newestAt) * TICK - INTERP_SNAPS * this.welcome.snapEvery;
  }

  pump(now) {
    while (this.outbox.length && this.outbox[0].at <= now) this.room.message(this, this.outbox.shift().bytes);
    while (this.inbox.length && this.inbox[0].at <= now) {
      const m = decodeServer(this.inbox.shift().bytes);
      if (m.type === S.WELCOME) this.welcome = m;
      else if (m.type === S.PING) this.send({ type: CT.PONG, time: m.time });
      else if (m.type === S.SNAPSHOT && m.tick > this.newest) {
        this.newest = m.tick;
        this.newestAt = now;
      }
    }
    if (!this.welcome || this.newest < 0 || this.code !== null) return;
    const b = this.welcome.inputBatch;
    const lead = Math.ceil(this.upMs * TICK) + 2 + (b - 1);
    const D = this.welcome.tick + 1 - this.welcome.nextSeq;
    const T = Math.floor(this.tickNow(now));
    if (this.nextT < 0) this.nextT = T;
    for (; this.nextT <= T; this.nextT++) {
      if (this.pending.length === 0) {
        this.first = this.nextT + lead - D;
        this.view = this.drawn(now);
      }
      this.pending.push(tickOf({}, null));
      if (this.pending.length >= b) {
        const v = Math.max(0, this.view);
        this.send({
          type: CT.INPUT, count: this.pending.length, seq: this.first >>> 0, viewTick: Math.floor(v) >>> 0,
          viewFrac: Math.floor((v - Math.floor(v)) * 256), ticks: this.pending,
        });
        this.pending = [];
      }
    }
  }
}

/** Two phones `oneWayMs` from a 1 v 1 room for `ms`: the views the room heard and what it made of them. */
function farMatch(oneWayMs, ms = 12000) {
  const tickets = { t0: claims(0), t1: claims(1) };
  const host = new LineHost({ tickets });
  const room = new MatchRoom(host, {
    id: 'room-1', mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2,
    players: [{ slot: 0, team: 0, account: 'acct-0' }, { slot: 1, team: 1, account: 'acct-1' }],
  });
  room.start();
  const views = [];
  const clamp = room._clampView;
  room._clampView = function (p, v, n) {
    const r = clamp.call(this, p, v, n);
    if (!p.inp.held && v >= 0 && host.t >= 4000) views.push({ lag: n - 1 - v, held: n - 1 - r, cap: this.rewindOf(p) });
    return r;
  };
  const phones = [new FarPhone(room, host, 't0', oneWayMs), new FarPhone(room, host, 't1', oneWayMs)];
  for (let t = 0; t < ms; t++) {
    for (const ph of phones) ph.pump(host.t);
    host.advance(1);
  }
  assert.ok(phones.every((ph) => ph.welcome && ph.code === null), 'both in, never kicked');
  return { room, views, rtt: room.players.map((p) => p.rtt), queue: room.players.map((p) => p.queueAvg) };
}

test('a phone 150 ms away (the paid rooms\' cap) drawing the others 3 intervals behind: every view believed', () => {
  const r = farMatch(75);
  assert.ok(r.rtt.every((v) => v >= 145 && v <= 170), `the room's measure of the round trip: ${r.rtt}`);
  assert.ok(r.views.length > 900, `${r.views.length} views`);
  const over = r.views.filter((v) => v.held < v.lag - 1e-9);
  assert.equal(over.length, 0, `views further back than the room believes: ${over.length}, first ${JSON.stringify(over[0])}`);
  const worst = Math.max(...r.views.map((v) => v.lag));
  assert.ok(worst <= LIMITS.REWIND, `the deepest view ${worst} ticks, inside the rewind`);
  assert.ok(worst > 12, `deeper than the old rewind of 12 ticks (${worst}): the old room clamped this phone`);
});

test('a phone 300 ms away: its views are held to the cap of 20 ticks (it leads its targets the rest)', () => {
  const r = farMatch(150);
  assert.ok(r.rtt.every((v) => v >= 295 && v <= 320), `the room's measure of the round trip: ${r.rtt}`);
  assert.ok(r.views.length > 900);
  assert.ok(r.views.every((v) => v.cap === LIMITS.REWIND));
  assert.ok(r.views.every((v) => v.held <= LIMITS.REWIND + 1e-9), 'never further back than the cap');
  const clamped = r.views.filter((v) => v.held < v.lag - 1e-9).length;
  assert.ok(clamped > 0.9 * r.views.length, `${clamped} of ${r.views.length} views held to the cap`);
});
