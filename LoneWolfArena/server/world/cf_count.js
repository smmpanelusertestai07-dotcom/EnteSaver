// What the parts of the test world at Cloudflare count for its day (cf_day.js): the rows of the database
// (countedDb) and, around a Durable Object class of the game as it is, everything the free plan has a
// number for (counted): what reaches the object, how long it is awake, the rows of its own storage and of
// the database. The game's code is not changed and does not know of it.
//
// Nothing is told once an event: an object tells the day what it counted SOON_MS after the first of it,
// and at once when a match is over. The timer for that keeps an object awake that could sleep, which
// costs a little and loses nothing: one that fell asleep with what it counted would forget it, and at a
// relay with few phones that is most of it. An object that is awake anyway, in a match or with more than
// FEW messages each time, tells every TELL_MS. (Of the day's part, a second awake costs what one telling
// does: so the two are at their least together with a second's wait for the quiet and a long one for the busy.)
import { dayOf, nothing } from './cf_day.js';

const SOON_MS = 1000;
const TELL_MS = 15000;
const FEW = 5;
const DEAF_MS = 120000;                   // the day has not answered for so long: it counts as over

/** A D1 database that says what each statement cost: count({dbRead, dbWritten}). What the game uses of it, no more. */
export function countedDb(db, count) {
  const seen = (r) => {
    count({ dbRead: r.meta.rows_read, dbWritten: r.meta.rows_written });
    return r;
  };
  class Statement {
    constructor(own) {
      this.own = own;
    }

    bind(...values) {
      return new Statement(this.own.bind(...values));
    }

    async all() {
      return seen(await this.own.all());
    }

    async run() {
      return seen(await this.own.run());
    }

    // (D1's own first() does the same and keeps the numbers to itself)
    async first(column) {
      const row = (await this.all()).results[0] ?? null;
      if (row === null || column === undefined) return row;
      if (row[column] === undefined) throw new Error('D1_COLUMN_NOTFOUND', { cause: new Error(`Column not found (${column})`) });
      return row[column];
    }
  }
  return {
    prepare: (sql) => new Statement(db.prepare(sql)),
    batch: async (list) => (await db.batch(list.map((s) => s.own))).map(seen),
  };
}

/** The rows wa-api's answer cost, as cf_api.js says them. */
export function rowsOf(res) {
  const [dbRead, dbWritten] = (res.headers.get('x-world-rows') ?? '0,0').split(',').map(Number);
  return { dbRead, dbWritten };
}

/** One object's counts, and what the day said last. */
class Meter {
  constructor(env) {
    this.env = env;
    this.n = nothing();
    this.cursors = [];                    // (a cursor knows its rows once it has been read)
    this.since = Date.now();              // awake since then, and not told yet (0: it may sleep)
    this.told = 0;
    this.busy = false;                    // more than a FEW messages came until it was told last
    this.lost = 0;                        // the day has not answered since then (0: it does)
    this.timer = null;
    this.said = null;
  }

  count(n) {
    for (const k in n) this.n[k] += n[k] || 0;
  }

  any() {
    return this.n.objects + this.n.messages > 0;
  }

  /** Tells the day (room: {id, over}). Whether the world still goes on; what is counted stays when nobody heard it. */
  async tell(room) {
    clearTimeout(this.timer);
    this.timer = null;
    for (const c of this.cursors.splice(0)) this.count({ shelfRead: c.rowsRead, shelfWritten: c.rowsWritten });
    const now = Date.now();
    const { n } = this;
    if (this.since) n.ms += now - this.since;
    this.n = nothing();
    this.since = room && !room.over ? now : 0;
    this.told = now;
    this.busy = n.messages > FEW;
    let on = true;
    try {
      this.said = await dayOf(this.env).add(n, room);
      this.lost = 0;
      on = this.said.rooms;
    } catch (e) {
      console.error('the day did not answer:', String(e));
      this.lost ||= now;
      on = Date.now() - this.lost < DEAF_MS;
      if (on) this.count(n);
    }
    this.count({ ms: Date.now() - now });
    return on;
  }
}

/** The storage of an object, which tells the meter what it is asked for (before the game's class sees it). */
function watch(storage, meter) {
  const { sql } = storage;
  const exec = sql.exec.bind(sql);
  Object.defineProperty(sql, 'exec', {
    value: (...a) => {
      const cursor = exec(...a);
      meter.cursors.push(cursor);
      return cursor;
    },
  });
  const cost = { get: { shelfRead: 1 }, put: { shelfWritten: 1 }, delete: { shelfWritten: 1 }, setAlarm: { shelfWritten: 1 }, deleteAlarm: { shelfWritten: 1 }, deleteAll: { shelfWritten: 2 } };
  for (const [k, n] of Object.entries(cost)) {
    const own = storage[k].bind(storage);
    Object.defineProperty(storage, k, {
      value: (...a) => {
        meter.count(n);
        return own(...a);
      },
    });
  }
}

/**
 * The game's Durable Object class Base, counted. match(object): the match that keeps it awake, {id, over}
 * (null: none). calls: the names of its methods that others call.
 */
export function counted(Base, { match = () => null, calls = [] } = {}) {
  class Counted extends Base {
    constructor(ctx, env) {
      const meter = new Meter(env);
      watch(ctx.storage, meter);
      const count = (n) => meter.count(n);
      const api = env.API && { fetch: async (req) => {
        const res = await env.API.fetch(req);
        count(rowsOf(res));
        return res;
      } };
      super(ctx, { ...env, ...(env.DB ? { DB: countedDb(env.DB, count) } : {}), ...(api ? { API: api } : {}) });
      this.meter = meter;
      this.playing = false;               // a match has kept this object awake
      this.look();
    }

    /** One event: what it is, and what the game does about it. */
    event(n, work) {
      const { meter } = this;
      meter.since ||= Date.now();
      meter.count(n);
      this.look();
      return work();
    }

    /** Sees to it that what is counted is told. (What still comes after a match has ended is in what one costs.) */
    look() {
      const { meter } = this;
      const room = match(this);
      if (room && !this.playing && !room.over) this.playing = true;
      if (this.playing && room.over) {
        this.playing = false;
        this.tell();
      } else if (meter.timer === null && meter.any() && !room?.over) {
        const next = room || meter.busy ? meter.told + TELL_MS - Date.now() : 0;
        meter.timer = setTimeout(() => this.tell(), Math.max(SOON_MS, next));
      }
    }

    /** The day's verdict; when the world has had its part of the day, every socket is closed (1013: try again later). */
    async tell() {
      if (await this.meter.tell(match(this))) {
        this.look();
        return;
      }
      const [code, why] = [1013, 'closed until 00:00 UTC'];
      if (this.closeLines) this.closeLines(code, why);      // (a room keeps its phones' lines itself)
      for (const ws of this.ctx.getWebSockets()) {
        try {
          ws.close(code, why);
        } catch {
          // closed already
        }
      }
    }

    fetch(req) {
      return this.event({ objects: 1 }, () => super.fetch(req));
    }

    alarm(info) {
      return this.event({ objects: 1 }, () => super.alarm(info));
    }

    webSocketMessage(ws, msg) {
      return this.event({ messages: 1 }, () => super.webSocketMessage(ws, msg));
    }

    webSocketClose(ws, code, reason, clean) {
      return this.event({ objects: 1 }, () => super.webSocketClose(ws, code, reason, clean));
    }

    webSocketError(ws, error) {
      return this.event({ objects: 1 }, () => super.webSocketError(ws, error));
    }
  }
  for (const k of calls) {
    Counted.prototype[k] = function call(...a) {
      return this.event({ objects: 1 }, () => Base.prototype[k].apply(this, a));
    };
  }
  return Counted;
}

// ------------------------------------------------------------ one caller at the front

/** Requests one caller may make in a minute: a phone that searches or plays needs about 60, and a home's phones share an address. */
export const CALLS_A_MINUTE = 600;
const CALLERS = 5000;                      // when there are more of them in a minute, the count begins again

/**
 * How often each caller came in this minute, in the memory of one isolate. No address is kept: it is made into a number
 * with a random one that is thrown away with the minute, and of an IPv6 address only its network counts (the rest of it
 * is for the caller to choose).
 */
export class Callers {
  constructor(now = Date.now) {
    this.now = now;
    this.minute = -1;
    this.seen = new Map();
  }

  /** One more request of this caller; whether he had his of this minute already. */
  tooMany(ip) {
    const minute = Math.floor(this.now() / 60000);
    if (minute !== this.minute || this.seen.size >= CALLERS) {
      this.minute = minute;
      this.salt = crypto.getRandomValues(new Uint32Array(1))[0];
      this.seen.clear();
    }
    const from = (ip.includes(':') && ip.split('::')[0].split(':').slice(0, 4).join(':')) || ip;
    let who = this.salt;
    for (let i = 0; i < from.length; i++) who = Math.imul(who ^ from.charCodeAt(i), 16777619);
    const n = (this.seen.get(who) ?? 0) + 1;
    this.seen.set(who, n);
    return n > CALLS_A_MINUTE;
  }
}
