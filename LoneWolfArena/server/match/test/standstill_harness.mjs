// A machine that stands still now and then (a garbage collection, a neighbour on the same computer, a copy of its disk
// being made), for standstill.test.mjs: a match room on it in virtual time, and phones on lines of their own that know
// nothing of it. Each has a clock of its own and does what the phone's own code does (MatchClock, MatchSocket,
// OnlineMatch.Reconnect), in short: it goes on making and sending its ticks, answers the room's PINGs, goes back to the
// seq after what the room holds when a snapshot says that its ticks come early, gives a line up that said nothing for
// 5 s, and comes back with its ticket for 30 s. What reaches the machine while it stands waits in it. When it moves
// again the room's timer comes first, or the waiting messages, or the timer in the middle of them (ORDERS): it depends
// on where in its loop the machine stood.
import { MatchRoom } from '../src/core/room.js';
import { encodeClient, decodeServer, C as CT, S, KICK, PHASE, MODE, NO_SEQ, q } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { FakeHost, TICK_MS, claims, tickOf } from './room_harness.mjs';

export const ORDERS = ['timer', 'messages', 'between'];
/** A paid room's id, as wa-api makes it. */
export const PAID = `t-${'5a'.repeat(8)}-${'c3'.repeat(8)}`;
// MatchSocket.SilentMs, ConnectWaitMs and FirstWordWaitMs; OnlineMatch's REJOIN_WINDOW_MS and REJOIN_RETRY_MS
const SILENT_MS = 5000, OPEN_MS = 10000, WORD_MS = 12000, BACK_MS = 30000, AGAIN_MS = 1000;
export const LATE = 1 << 5, EARLY = 1 << 6;   // SNAPSHOT byte 9
/** A phone shows the others so many ticks behind its newest snapshot (three of them apart). */
export const SHOWN = 6;

/** The room's host on that machine. */
export class Machine extends FakeHost {
  constructor(first, o) {
    super(o);
    this.first = first;          // what comes first when it moves again (ORDERS)
    this.standing = false;
    this.inbox = [];             // what reached it while it stood
    this.events = [];            // {at, fn}: what happens on the lines and the phones
    this.behind = 0;             // ms its clock did not go on (pause)
  }

  now() {
    return this.t - this.behind;
  }

  /** fn in ms, on a line or a phone (whatever the machine does). */
  later(ms, fn) {
    const at = this.t + Math.max(0, ms), l = this.events;
    let i = l.length;
    while (i > 0 && l[i - 1].at > at) i--;
    l.splice(i, 0, { at, fn });
  }

  /** Something reaches the machine: it is read now, or once the machine moves again. */
  reach(fn) {
    if (this.standing) this.inbox.push(fn);
    else fn();
  }

  advance(ms) {
    const end = this.t + ms;
    for (;;) {
      const e = this.events[0], tm = this.standing ? null : this.timer;
      const te = e ? e.at : Infinity, tt = tm ? Math.max(this.t, tm.at) : Infinity;
      if (!(Math.min(te, tt) <= end + 1e-6)) break;
      this.t = Math.max(this.t, Math.min(te, tt));
      if (tt <= te) {
        this.timer = null;
        tm.fn();
      } else {
        this.events.shift();
        e.fn();
      }
    }
    this.t = end;
  }

  /** The machine stands still for ms: its clock goes on, nothing else of it does. */
  stand(ms, lost = 0) {
    this.standing = true;
    this.advance(ms);
    this.standing = false;
    this.behind += lost;
    if (this.timer) this.timer.at += lost;
    const box = this.inbox.splice(0), n = this.first === 'timer' ? 0 : this.first === 'between' ? box.length >> 1 : box.length;
    for (const fn of box.slice(0, n)) fn();
    this.advance(0);
    for (const fn of box.slice(n)) fn();
  }

  /** It stands still for ms and its clock with it (the computer it runs on put it aside): nothing in it can tell. */
  pause(ms) {
    this.stand(ms, ms);
  }

  send(sock, bytes) {
    const b = bytes.slice();
    this.later(sock.phone.way, () => sock.phone.receive(sock, b));
  }

  close(sock, code) {
    sock.shut = true;
    this.later(sock.phone.way, () => sock.phone.closed(sock, code));
  }
}

/** A player's phone with a clock of its own, `way` ms from the machine; its ticks come `lead` ticks early (a slow phone's more). */
export class FreePhone {
  constructor(m, room, slot, { way = 40, lead = 2, ticket = `t${slot}` } = {}) {
    Object.assign(this, { m, room, slot, way, lead, ticket });
    this.sock = null;
    this.dead = false;           // its line is: nothing comes or goes
    this.kicks = [];             // the KICKs it got
    this.lostAt = -1;            // its line lost, not back yet
    this.backs = 0;
    this.gaveUp = false;
    this.result = null;
    this.looks = new Float64Array(65536).fill(NaN);   // when it made the tick that looks there (each its own way)
    this.made = 0;
    this.play = null;            // what its player does in the tick it makes now (else it only looks round)
    this.snap = null;            // the newest snapshot it has
    this.shown = SHOWN;          // so many ticks behind it the others are shown
    this.unread = null;          // it stands still itself (nap): what came meanwhile
  }

  get in() { return this.sock !== null && this.sock.in; }

  /** How old the look is that the room has of it, ms: so late does its fighter obey now. */
  get lag() { return this.m.t - this.looks[q.yaw16(this.room.match.fighters[this.slot].m.yaw)]; }

  _up(fn) { if (!this.dead) this.m.later(this.way, () => this.m.reach(fn)); }

  send(sock, msg) {
    const bytes = encodeClient(msg);
    this._up(() => { if (!sock.shut) this.room.message(sock, bytes); });
  }

  connect() {
    const sock = this.sock = { phone: this, open: false, in: false, shut: false };
    this._up(() => {
      this.room.open(sock);
      this.m.later(this.way, () => {
        if (this.sock !== sock || this.dead) return;
        sock.open = true;
        this.send(sock, { type: CT.HELLO, proto: 1, numbers: NUMBERS_V, ticket: this.ticket });
        this.m.later(WORD_MS, () => { if (this.sock === sock && !sock.in) this.cut(); });
      });
    });
    this.m.later(OPEN_MS, () => { if (this.sock === sock && !sock.open) this.cut(); });
    if (this.lostAt >= 0) this.m.later(this.lostAt + BACK_MS - this.m.t, () => { if (this.sock === sock && !sock.in) this.cut(); });
  }

  /** It gives this line up. */
  cut() {
    const sock = this.sock;
    this.sock = null;
    this._up(() => {
      if (sock.shut) return;
      sock.shut = true;
      this.room.closed(sock);
    });
    this._back();
  }

  /** A line lost: another at once, then again every second, for 30 s from the loss. */
  _back() {
    if (this.result) return;
    const first = this.lostAt < 0;
    if (first) this.lostAt = this.m.t;
    this.m.later(first ? 0 : AGAIN_MS, () => {
      if (this.m.t - this.lostAt >= BACK_MS) this.gaveUp = true;
      else this.connect();
    });
  }

  closed(sock, code) {
    if (this.sock !== sock) return;
    this.sock = null;
    if (code === 1000 || code === 4000 + KICK.IDLE || code === 4000 + KICK.NO_HELLO) this._back();
  }

  /**
   * It stands still itself for ms (its app was paused, one long frame): it makes no tick and reads nothing. Then its clock
   * starts again where it takes the room to be by now, and only then it reads what came (MatchClock.Seen).
   */
  nap(ms) {
    this.unread = [];
    this.m.later(ms, () => {
      const box = this.unread;
      this.unread = null;
      this._run(this.next + Math.round(ms / TICK_MS), this.m.t);
      for (const [sock, bytes] of box) this.receive(sock, bytes);
    });
  }

  receive(sock, bytes) {
    if (this.sock !== sock || this.dead) return;
    if (this.unread) {
      this.unread.push([sock, bytes]);
      return;
    }
    this.heardAt = this.m.t;
    const m = decodeServer(bytes);
    if (m.type === S.PING) this.send(sock, { type: CT.PONG, time: m.time });
    else if (m.type === S.KICK) this.kicks.push(m.reason);
    else if (m.type === S.RESULT) this.result = m;
    else if (m.type === S.WELCOME) {
      sock.in = true;
      if (this.lostAt >= 0) this.backs++;
      this.lostAt = -1;
      this.trip = Math.ceil((2 * this.way) / TICK_MS);
      this.replaced = -1;
      this._run(m.nextSeq + this.trip + this.lead, this.m.t);
      this.send(sock, { type: CT.READY, ready: 1 });
      this._frame(sock);
    } else if (m.type === S.SNAPSHOT) {
      this.snap = m;
      if (m.ackSeq !== NO_SEQ) this._steer(m.ackSeq, m.queue & 31, m.queue);
    }
  }

  /** Its input clock goes on from seq `next`, the first tick made at `at`. */
  _run(next, at) {
    this.next = this.run = next;
    this.runAt = at;
    this.pending = [];
  }

  /**
   * MatchClock: the early rebase (back to what the room does not hold yet; the newest snapshot of a bunch), none while the
   * room may still get ticks of the run before that (its clock waits for the room's instead), and the late jump.
   */
  _steer(ack, waiting, flags) {
    const newest = this.next - 1, more = this.m.t === this.rebasedAt, lead = this.trip + this.lead;
    if (more || ((flags & EARLY) && ack >= this.run - 1 && ack >= this.replaced)) {
      if (!more) this.replaced = newest;
      this.rebasedAt = this.m.t;
      this._run(ack + 1 + Math.max(waiting, lead), this.m.t + Math.max(0, waiting - lead) * TICK_MS);
    } else if (flags & EARLY) {
      if (ack < this.replaced) this.runAt = Math.max(this.runAt, this.m.t + (this.next - ack - 1 - lead) * TICK_MS);
    } else if ((flags & LATE) && ack >= newest) this._run(ack + 1 + lead, this.m.t);
  }

  /** A frame: one tick of input, 2 an INPUT; a line that said nothing for too long is cut. */
  _frame(sock) {
    if (this.sock !== sock) return;
    if (!this.unread && this.m.t - this.heardAt >= SILENT_MS) return this.cut();
    if (!this.unread && this.m.t >= this.runAt - 1e-6) {
      const look = this.made++ & 0xffff;
      this.looks[look] = this.m.t;
      if (this.pending.length === 0) this.first = this.next;
      this.pending.push(tickOf(this.play ? this.play() : { yaw: q.yawOf16(look) }));
      this.next++;
      if (this.pending.length >= 2) {
        const viewTick = this.snap ? Math.max(0, this.snap.tick - this.shown) : 0;
        this.send(sock, { type: CT.INPUT, count: this.pending.length, seq: this.first, viewTick, viewFrac: 0, ticks: this.pending });
        this.pending = [];
      }
    }
    this.m.later(TICK_MS, () => this._frame(sock));
  }
}

/**
 * A room for `perTeam` a side on a machine where `first` comes first after a standstill, and its phones, not joined yet.
 * paid: a paid room's id; cap: its round-trip cap (ms); limits: the hidden numbers (core/limits.js); each: a phone's own.
 */
export function onMachine(first, { perTeam = 1, paid = false, cap = 0, limits = undefined, each = [], map = 1, rules = null } = {}) {
  const id = paid ? PAID : 'room-1', N = perTeam * 2, players = [], tickets = {};
  const mode = [MODE.SOLO, MODE.DUO, MODE.SQUAD][Math.min(perTeam, 3) - 1];
  for (let s = 0; s < N; s++) {
    players.push({ slot: s, team: s % 2, account: `acct-${s}` });
    tickets[`t${s}`] = claims(s, { room: id, mode });
  }
  const m = new Machine(first, { tickets });
  m.faults = [];
  m.error = (e) => m.faults.push(e);
  if (limits) m.limits = limits;
  if (cap) {
    let x = 0x2545f491;
    m.rttCap = () => cap;
    m.random32 = () => (x = (Math.imul(x, 1664525) + 1013904223) >>> 0);
  }
  const room = new MatchRoom(m, { id, mode, map, teams: 2, maxPlayers: N, players, rules });
  room.start();
  return { m, room, phones: players.map((p) => new FreePhone(m, room, p.slot, each[p.slot])) };
}

/** ... and in the fight, a second into it. */
export function fightOn(first, o) {
  const w = onMachine(first, o);
  for (const p of w.phones) p.connect();
  while (w.room.match.phase !== PHASE.FIGHT) w.m.advance(100);
  w.m.advance(1000);
  return w;
}
