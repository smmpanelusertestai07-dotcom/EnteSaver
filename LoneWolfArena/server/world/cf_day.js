// THE DAY of the test world at Cloudflare (CLOUDFLARE.txt, THE BRAKE). The free plan gives the whole
// account one allowance a day, from 00:00 to 00:00 UTC, and the live game runs in the same one: when any
// part of it is used up, the live game stops as well. So this world stops itself long before: at SHARE
// per cent of any part it is closed until the next day, whatever its phones still want.
//
// One Durable Object with the name "day" (class Day, in wolf-world-api) has the sums. Nothing is written once
// a request: each part of the world counts in memory, tells the day in batches (add), and hears back
// whether the world is still open:
//   cf_front.js   the requests, and the rows the API's answers cost in the database. What it turned away itself
//                 (no right way in, or too many from one caller) is a sum of its own, which closes nothing
//   cf_count.js   the relay's hub, every match room and the matchmaker: what reaches them, how long they
//                 are awake, the rows they read and write
// The matchmaker asks before it makes a room (room): a match starts only when all of it still fits beside
// the matches under way, so one that has begun can also end.
//
// The same object is the world's clock (alarm): wa-api's sweep runs when its crons are due, but only while
// somebody plays. So this world takes none of the account's few cron triggers and costs nothing at night.

/** What the free plan gives an account a day, as Cloudflare's own pages said on 22 Dec 2026 (CLOUDFLARE.txt). */
export const ALLOWANCE = Object.freeze({
  requests: 100000,                       // requests of Workers
  objects: 100000,                        // requests of Durable Objects: calls, sockets, messages in, alarms
  gbs: 13000,                             // gigabyte-seconds they are awake
  shelfRead: 5000000,                     // rows read in their own storage ...
  shelfWritten: 100000,                   // ... and written
  dbRead: 5000000,                        // rows read in D1 ...
  dbWritten: 100000,                      // ... and written
});
const UNITS = Object.keys(ALLOWANCE);
/** This world's part of each of them, in per cent, at most. */
export const SHARE = 40;
const GB = 0.128;                         // (an object is counted with 128 MB, whatever it uses)

/** What is counted. A message is one that comes in at a socket; ms: how long objects were awake. */
export const nothing = () => ({ requests: 0, objects: 0, messages: 0, ms: 0, shelfRead: 0, shelfWritten: 0, dbRead: 0, dbWritten: 0 });

/** What was counted, in the allowance's units; ratio: how many messages Cloudflare counts as one request (1 or 20). */
export const usedOf = (n, ratio) => ({
  requests: n.requests, objects: n.objects + n.messages / ratio, gbs: n.ms / 1000 * GB,
  shelfRead: n.shelfRead, shelfWritten: n.shelfWritten, dbRead: n.dbRead, dbWritten: n.dbWritten,
});

/** The one object of a Worker's binding DAY. */
export const dayOf = (env) => env.DAY.get(env.DAY.idFromName('day'), { locationHint: 'apac' });

/** The sizes a match on this host has: 1 v 1, 2 v 2, 4 v 4. */
export const SIZES = [2, 4, 8];
/** Messages a second from a phone in a match: its input, two ticks in each, and its pings (design/MATCH_SERVER.txt COST). */
export const SENDS = 31.5;

/** What a match of this size costs at its usual length (5 minutes; 10 with teams), as measured: CLOUDFLARE.txt. */
export function matchCost(players) {
  const s = players > 2 ? 600 : 300;
  return {
    requests: 20 * players,               // the seat, asked for every 2 seconds
    objects: 20 * players + s / 10 + 20,  // the same at the matchmaker; the sockets, the alarms, the telling
    messages: players * s * SENDS,
    ms: (s + 60) * 1000,                  // (with the lobby before and the goodbye after)
    shelfRead: 500,
    shelfWritten: s / 2 + 50,
    dbRead: 200 * players,
    dbWritten: 20 * players,
  };
}

// ------------------------------------------------------------ the clock

/** Whether a cron line is due in this date's minute: world.mjs cronDue, which no Worker can load. */
export function cronDue(expr, date) {
  const parts = expr.trim().split(/\s+/);
  const now = [date.getUTCMinutes(), date.getUTCHours(), date.getUTCDate(), date.getUTCMonth() + 1, date.getUTCDay()];
  if (parts.length !== 5) throw new Error('a cron line has five fields');
  return parts.every((field, i) => field.split(',').some((one) => {
    const m = /^(?:\*|(\d+)(?:-(\d+))?)(?:\/(\d+))?$/.exec(one);
    if (!m) throw new Error('a cron field that does not read');
    const from = m[1] === undefined ? (i === 2 || i === 3 ? 1 : 0) : Number(m[1]);
    const to = m[1] === undefined || (m[3] !== undefined && m[2] === undefined) ? 59 : Number(m[2] ?? m[1]);
    return now[i] >= from && now[i] <= to && (now[i] - from) % Number(m[3] ?? 1) === 0;
  }));
}

const MINUTE = 60000;
const DAY = 86400000;
/** The next minute after t (ms) in which one of the crons is due (0: none within a day). */
export function nextDue(crons, t) {
  for (let m = Math.floor(t / MINUTE) + 1; m <= t / MINUTE + 1440; m++) {
    if (crons.some((c) => cronDue(c, new Date(m * MINUTE)))) return m * MINUTE;
  }
  return 0;
}

// ------------------------------------------------------------ the day

const AWAKE_MS = 10 * MINUTE;             // the clock runs on this long after the last request
const LOST_MS = 5 * MINUTE;               // a room not heard of for so long is gone, and so is an alarm that did not come
const HOLDS_MS = MINUTE;                  // how long a verdict may be used while the world is open
const OWN_MS = 5;                         // the day is awake this long for each telling

/**
 * The day's Durable Object class over the runtime's own. sweep(date, env): what the clock calls when a cron
 * is due; it resolves to the rows that cost ({dbRead, dbWritten}). allowance and now: the tests' own.
 */
export function makeDay(Base, { allowance = ALLOWANCE, now = () => Date.now(), sweep = null } = {}) {
  return class Day extends Base {
    constructor(ctx, env) {
      super(ctx, env);
      this.ctx = ctx;
      this.env = env;
      const share = Math.min(SHARE, Math.max(1, Number(env.WORLD_SHARE) || SHARE));
      this.share = Object.fromEntries(UNITS.map((u) => [u, allowance[u] * share / 100]));
      this.ratio = env.WORLD_MESSAGES === '20' ? 20 : 1;
      // (with money for a test the robot operator works every minute: cf_operator.js)
      this.crons = [...JSON.parse(env.WORLD_CRONS ?? '[]'), ...(env.WORLD_MONEY === 'test' ? ['* * * * *'] : [])];
      ctx.storage.sql.exec('CREATE TABLE IF NOT EXISTS day (one INTEGER PRIMARY KEY, v TEXT NOT NULL)');
      const row = ctx.storage.sql.exec('SELECT v FROM day').toArray()[0];
      // (what a world that was here before used of this day: cloudflare.mjs, down and up again)
      const before = JSON.parse(env.WORLD_BEFORE ?? 'null');
      // rooms: id -> {size, used: what it told so far, at: when}; seen: the last request; due: the alarm that is set
      this.d = row ? JSON.parse(row.v) : { day: before?.day ?? '', n: nothing(), rooms: {}, matches: before?.matches ?? 0, turned: 0, over: false, seen: 0, due: 0 };
      if (!row && before) this.plus(before.n);
      // (with another share or another ratio than the last time it may be open again, or closed)
      this.d.over = false;
      this.judge(now());
    }

    /** Somebody tells what he counted since the last time (room: {id, over}, when it is a match). The verdict. */
    async add(n, room = null) {
      const t = this.begin();
      this.plus(n);
      if (n.requests > 0) this.d.seen = t;
      if (Number.isFinite(n.turned) && n.turned > 0) this.d.turned = (this.d.turned ?? 0) + n.turned;
      const r = room && this.d.rooms[room.id];
      if (r) {
        const more = usedOf({ ...nothing(), ...n }, this.ratio);
        for (const u of UNITS) r.used[u] += more[u];
        r.at = t;
        if (room.over) delete this.d.rooms[room.id];
      }
      return this.end(t);
    }

    /** Whether a match of this many players may start now; from then on its whole cost is kept for it. */
    async room(id, players) {
      const t = this.begin();
      const size = SIZES.find((s) => s >= players);
      const yes = Object.hasOwn(this.d.rooms, id) || (size !== undefined && this.judge(t).most >= size);
      if (yes && !this.d.rooms[id]) {
        this.d.rooms[id] = { size, used: usedOf(nothing(), 1), at: t };
        this.d.matches++;
      }
      await this.end(t, true);
      return yes;
    }

    begin() {
      const t = now();
      const day = new Date(t).toISOString().slice(0, 10);
      // (a match over midnight keeps what is left of its part on the new day)
      if (day !== this.d.day) this.d = { ...this.d, day, n: nothing(), matches: 0, turned: 0, over: false };
      this.plus({ objects: 1, ms: OWN_MS, shelfWritten: 1 });
      return t;
    }

    async end(t, tell = false) {
      const was = this.said;
      this.said = this.judge(t);
      this.wake(t);
      this.keep();
      if (tell || (was && was.open !== this.said.open)) await this.write(t);
      return this.said;
    }

    plus(n) {
      for (const k in this.d.n) if (Number.isFinite(n[k]) && n[k] > 0) this.d.n[k] += n[k];
    }

    keep() {
      this.ctx.storage.sql.exec('INSERT INTO day (one, v) VALUES (1, ?) ON CONFLICT (one) DO UPDATE SET v = excluded.v', JSON.stringify(this.d));
    }

    /**
     * open: the world is open to everybody. rooms: a match under way may still be joined again. most: the
     * players of the biggest match that still fits (0: none). ms: how long this holds at most.
     */
    judge(t) {
      const used = usedOf(this.d.n, this.ratio);
      const held = usedOf(nothing(), 1);
      for (const [id, r] of Object.entries(this.d.rooms)) {
        if (t - r.at > LOST_MS) {
          delete this.d.rooms[id];
          continue;
        }
        const cost = usedOf(matchCost(r.size), this.ratio);
        for (const u of UNITS) held[u] += Math.max(0, cost[u] - r.used[u]);
      }
      if (UNITS.some((u) => used[u] >= this.share[u])) this.d.over = true;
      const open = !this.d.over && UNITS.every((u) => used[u] + held[u] < this.share[u]);
      const fits = (size) => {
        const cost = usedOf(matchCost(size), this.ratio);
        return UNITS.every((u) => used[u] + held[u] + cost[u] <= this.share[u]);
      };
      const rest = DAY - t % DAY;
      return { open, rooms: !this.d.over, most: open ? SIZES.findLast(fits) ?? 0 : 0, ms: this.d.over ? rest : Math.min(rest, HOLDS_MS) };
    }

    // ---- the clock
    wake(t) {
      if (!sweep || this.d.over || t - this.d.seen > AWAKE_MS || this.d.due > t - LOST_MS) return;
      this.d.due = nextDue(this.crons, t);
      if (!this.d.due) return;
      this.plus({ shelfWritten: 1 });
      this.ctx.storage.setAlarm(Date.now() + this.d.due - t).catch((e) => console.error('the day: no alarm:', String(e)));
    }

    async alarm() {
      const t = this.begin();
      const due = this.d.due;
      this.d.due = 0;
      if (sweep && due && !this.d.over) {
        try {
          this.plus(await sweep(new Date(due), this.env));
        } catch (e) {
          console.error('the day: the sweep failed:', String(e));
        }
      }
      await this.end(t, true);
    }

    /** The day as the tool reads it (cloudflare.mjs status): one row a day in this world's own database. */
    async write(t) {
      const { n, matches, turned = 0, over, rooms } = this.d;
      const sizes = Object.values(rooms).map((r) => r.size);
      const v = JSON.stringify({ at: t, n, matches, turned, under: sizes.length, sizes, over, ...this.said, share: this.share, ratio: this.ratio });
      try {
        const r = await this.env.DB.prepare('INSERT INTO world_days (day, v) VALUES (?1, ?2) ON CONFLICT (day) DO UPDATE SET v = excluded.v').bind(this.d.day, v).run();
        this.plus({ dbRead: r.meta.rows_read, dbWritten: r.meta.rows_written });
      } catch {
        // (the allowance of the database is used up, or the tool has not made the table yet)
      }
    }
  };
}
