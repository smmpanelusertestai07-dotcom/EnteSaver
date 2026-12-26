// THE DESK of a machine with several processes (design/MATCH_SERVER.txt, HOSTS AND STORAGE: SEVERAL
// PROCESSES): the matchmaker's place in the parent (machine.js). It answers wa-api's asks and holds
// who waits, the codes and the seats, in memory only as ever; it chooses the process each room goes
// to (place.js) and gives a seat only once that process has made the room.
//
// A PAID ROOM is never made twice. While it cannot be known whether a process has it already (its
// make was not answered, or not every process has named its rooms since the parent began), the ask
// is not answered now: HTTP 503, and the phone asks again. Never {wait}: an app that was closed
// takes a wait for a lost seat.
import { MODE } from '../core/codec.js';
import { isPaidRoom } from '../core/netcheck.js';
import { HostMatchmaker } from '../host/mm.js';
import { choose, costOf, least, loadOf } from './place.js';

const OFF = Object.freeze({ ok: false, err: 'off' });

/** The clock all processes of a machine share, in ms (since the machine began); nobody sets it. */
export function clock() {
  const [s, ns] = process.hrtime();
  return s * 1000 + ns / 1e6;
}

export class Desk {
  /**
   * procs: the machine's processes (machine.js Proc: each one a place of place.js, too); where: room
   * id -> its process; limit: MATCH_FULL_AT; count: how many processes the machine is meant to have;
   * makeMs: how long a process has to make a room; duelGun: DUEL_GUN, open: MATCH_MAPS, bay: BAY_START (host/mm.js).
   */
  constructor({ procs, where, limit, count, makeMs, now, log, duelGun, open, bay }) {
    Object.assign(this, { procs, where, limit, count, makeMs, log });
    this.n = 0;
    this.makes = new Map();                  // n -> a make not answered yet
    this.paid = new Map();                   // a paid room's id -> the last ask for it on its way (a promise)
    this.unsure = new Map();                 // a paid room's id -> the process that may have it
    const fits = (mode, n) => choose(procs, this._want(mode, n)) !== null;
    this.mm = new HostMatchmaker((config) => this.make(config), now, {
      fits,
      full: (mode, n) => !fits(mode, n) && !procs.some((p) => p.starting),
      back: true,
      duelGun,
      open,
      bay,
    });
  }

  _want(mode, n) {
    return { n, limit: this.limit, count: this.count, br: mode === MODE.BR ? 0 : this.mm.gathering() };
  }

  /** Whether each process, of old files too, has named its rooms since the parent began. */
  get named() {
    return this.procs.every((p) => p.named);
  }

  /** One of wa-api's asks (its signature checked): the answer. */
  async ask(v) {
    if (v?.leave === true) {
      // done at any time; and the answer also says whether a paid room could be made now
      const out = await this.mm.ask(v);
      return out.ok && !(this.named && this.procs.some((p) => p.on)) ? OFF : out;
    }
    const room = v?.paid?.room;
    if (room === undefined) return this.mm.ask(v);
    // its players ask one after the other: the second one finds the room made, not "being made"
    const before = this.paid.get(room) ?? Promise.resolve();
    const turn = before.catch(() => {}).then(() => this.mm.ask(v));
    this.paid.set(room, turn);
    try {
      const out = await turn;
      return out.wait ? OFF : out;
    } finally {
      if (this.paid.get(room) === turn) this.paid.delete(room);
    }
  }

  /** Has the room made (the matchmaker's call): true once a process has it, or had it (over: its phones hear ROOM_CLOSED). */
  async make(config) {
    const { id, mode, maxPlayers } = config;
    if (this.where.has(id) || this.procs.some((p) => p.done.has(id))) return true;
    const paid = isPaidRoom(id);
    if (paid && (!this.named || this.unsure.has(id))) return false;
    let p = choose(this.procs, { ...this._want(mode, maxPlayers), paid });
    if (!p && paid) {
      p = least(this.procs);
      if (p) this.log(`wa-match: no process has room for a paid room: process ${p.n} takes it, ${Math.round(loadOf(p))} % loaded`);
    }
    return p ? this._make(p, config, paid) : false;
  }

  _make(p, config, paid) {
    const n = ++this.n;
    const cost = costOf(config.maxPlayers);
    p.coming += cost;
    return new Promise((resolve) => {
      const answered = (ok) => {
        if (!m.timer) return;
        clearTimeout(m.timer);
        m.timer = null;
        p.coming -= cost;
        resolve(ok);
      };
      const m = { p, id: config.id, paid, cost, answered };
      m.timer = setTimeout(() => {
        if (paid) this.unsure.set(m.id, p);
        answered(false);
      }, this.makeMs);
      this.makes.set(n, m);
      p.send({ t: 'make', n, until: clock() + this.makeMs, config });
    });
  }

  /** A process has answered a make, in time or not. */
  made(p, { n, ok }) {
    const m = this.makes.get(n);
    if (!m || m.p !== p) return;
    this.makes.delete(n);
    this.unsure.delete(m.id);
    if (ok) {
      this.where.set(m.id, p);
      p.sum += m.cost;                       // (its next word says the same)
      p.rooms++;
    }
    m.answered(ok);
  }

  /** A process is gone: what it was asked to make, it may have made. */
  died(p) {
    for (const [n, m] of this.makes) {
      if (m.p !== p) continue;
      this.makes.delete(n);
      if (m.paid) this.unsure.set(m.id, p);
      m.answered(false);
    }
  }

  /** A process has named its rooms: nothing about it is unsure any more. */
  sure(p) {
    for (const [id, of] of this.unsure) if (of === p) this.unsure.delete(id);
  }

  /** A room that is gone with its process's file: its players search again. */
  lost(id) {
    this.mm.mm.drop(id);
  }

  stats() {
    return this.mm.stats();
  }
}
