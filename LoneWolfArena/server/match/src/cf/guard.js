// WHAT THIS HOST MAY COST (server/DEPLOY_MATCH_CF.txt, THE PRICE). At Cloudflare a room is paid for by the second its
// object is awake and by the message that comes in. So this host holds only so many rooms at once and makes only so many
// new ones a day, whoever asks and for whatever reason, and no room goes on for longer than a match can last
// (room_do.js alarm). Past a number, a new search, a new room code and a START hear "full", as from a machine that has no
// room; who waits already keeps his place and plays as soon as a room is over (core/matchmaker.js, A HOST THAT CAN BE FULL),
// but once the day has no room more he hears it too: he would wait until tomorrow.
//
// A PAID ROOM is made whenever its first player comes: his fee is taken. wa-api asks this host before it starts a paid
// challenge (src/match.js refereeThere, the ask "leave"), and that is where the answer is no while there is no room, a
// quarter more than the others have: nothing is taken then.
//
// The two numbers are rows of the game's table config, as every setting of the owner's: match_cf_rooms (at once) and
// match_cf_day (a day); no row, or a value that is not a whole number up to MOST: LIMITS. 0 makes no new room at all: so
// a new version of this host can wait until the last match is over.
//
// The matchmaker's object counts (mm_do.js), for it makes every room: two rows written as a room is made, one when it is
// over, nothing in between. A room's object says when its match is over; one that never does is counted for LIFE_MS and a
// little, no longer. The count of each day in India, by the size of the match, is kept for DAYS days: GET COUNT_PATH.
import { MM } from '../core/matchmaker.js';
import { MM_PATH } from '../host/mm.js';

export const LIMITS = Object.freeze({ rooms: 50, day: 1000 });
const MOST = 100000;
export const GUARD_TTL = 30000;               // the two numbers are read this often at most, and only while somebody asks ...
const GUARD_RETRY = 5000;                     // ... this long after a read that failed
/** No match lasts as long: a room is over by then, whatever happened to it. */
export const LIFE_MS = MM.KEEP_MS;
const LATE_MS = 4 * 60000;                    // ... its alarm comes every 2 minutes, and it takes a moment to say so
export const DAYS = 62;
export const COUNT_PATH = `${MM_PATH}/count`;

/** The day in India of a time in ms: YYYY-MM-DD. */
export const dayOf = (ms) => new Date(ms + 330 * 60000).toISOString().slice(0, 10);

const limit = (v, or) => (Number.isInteger(v) && v >= 0 && v <= MOST ? v : or);
const more = (n) => n + Math.ceil(n / 4);     // (for those who pay)

/** shelf: the object's own storage (shelf.js); kept: what was on it, a Map. */
export class Guard {
  constructor(shelf, kept, env, now = () => Date.now()) {
    this.shelf = shelf;
    this.env = env;
    this.now = now;
    this.limits = LIMITS;
    this.readAt = null;                       // when the two numbers were read last (null: never)
    this.reading = null;
    this.live = new Map();                    // room id -> when it was made: the rooms that go on
    this.seats = [];                          // ... and the seats kept with each ({account: seat}, mm_do.js), the oldest room first
    this.days = new Map();                    // day -> {players: rooms made}, oldest first
    this.told = '';                           // the day the log was told that it is full
    const rooms = [];
    for (const [k, v] of [...kept].sort(([a], [b]) => (a < b ? -1 : 1))) {
      if (k.startsWith('live:')) {
        this.live.set(k.slice(5), v.at);
        rooms.push(v);
      } else if (k.startsWith('day:')) this.days.set(k.slice(4), v);
    }
    this.seats = rooms.sort((a, b) => a.at - b.at).map((r) => r.seats);
  }

  /** The owner's two numbers, as they were within GUARD_TTL. Only the first ask of an object waits for them. */
  async fresh() {
    const age = this.now() - this.readAt;     // (less than nothing: the clock was set back)
    if (this.readAt !== null && age >= 0 && age < GUARD_TTL) return;
    this.reading ??= this.read().finally(() => { this.reading = null; });
    if (this.readAt === null) await this.reading;
  }

  async read() {
    const { env } = this;
    let at = this.now();
    try {
      if (!env || !env.DB) return;
      const said = {};
      const { results } = await env.DB.prepare("SELECT k, v FROM config WHERE k IN ('match_cf_rooms', 'match_cf_day')").all();
      for (const { k, v } of results) {
        try {
          said[k] = JSON.parse(v);
        } catch {
          // no number: the code's own
        }
      }
      this.limits = { rooms: limit(said.match_cf_rooms, LIMITS.rooms), day: limit(said.match_cf_day, LIMITS.day) };
    } catch (e) {
      console.error('wa-match: the numbers of its rooms were not read:', String(e));
      at += GUARD_RETRY - GUARD_TTL;
    } finally {
      this.readAt = at;
    }
  }

  /** How many rooms go on now. */
  size() {
    const old = this.now() - LIFE_MS - LATE_MS;
    for (const [id, at] of this.live) if (!(at > old)) this.over(id);
    return this.live.size;
  }

  today() {
    const n = this.days.get(dayOf(this.now())) ?? {};
    return Object.values(n).reduce((a, b) => a + b, 0);
  }

  /** Does no match that ends make room for another: the day's rooms are used up, or the owner allows none? */
  spent() {
    return this.limits.rooms === 0 || this.today() >= this.limits.day;
  }

  /** Is there room for one more (paying: for one whose players pay)? The log hears of the first "no" of a day. */
  free(paying = false) {
    const [rooms, day] = [this.limits.rooms, this.limits.day].map((n) => (paying ? more(n) : n));
    if (this.size() < rooms && this.today() < day) return true;
    if (this.told !== dayOf(this.now())) {
      this.told = dayOf(this.now());
      console.error(`wa-match: full: ${this.live.size} rooms go on and ${this.today()} were made today (at most ${this.limits.rooms} and ${this.limits.day})`);
    }
    return false;
  }

  /** A room about to be made (config: core/room.js's) is counted, and kept with its seats; false when it was before. */
  take(config, seats) {
    if (this.live.has(config.id)) return false;
    const at = this.now();
    this.live.set(config.id, at);
    this.count(config, 1);
    this.write(() => this.shelf.put(`live:${config.id}`, { at, seats }));
    return true;
  }

  /** It was not made after all. */
  give(config) {
    this.over(config.id);
    this.count(config, -1);
  }

  /** Its match is over. */
  over(id) {
    if (this.live.delete(id)) this.write(() => this.shelf.del(`live:${id}`));
  }

  count(config, n) {
    const day = dayOf(this.now());
    const size = config.players.length;
    const had = this.days.get(day) ?? {};
    this.days.set(day, { ...had, [size]: Math.max(0, (had[size] ?? 0) + n) });
    this.write(() => {
      this.shelf.put(`day:${day}`, this.days.get(day));
      for (const old of [...this.days.keys()].slice(0, -DAYS)) {
        this.days.delete(old);
        this.shelf.del(`day:${old}`);
      }
    });
  }

  /** (what it counts goes on from memory when its storage does not take it) */
  write(fn) {
    try {
      fn();
    } catch (e) {
      console.error('wa-match: the count of its rooms was not kept:', String(e));
    }
  }

  /** The count, for GET COUNT_PATH. */
  say() {
    return {
      now: this.size(), at_once: this.limits.rooms, today: dayOf(this.now()), a_day: this.limits.day, days: Object.fromEntries(this.days),
    };
  }
}
