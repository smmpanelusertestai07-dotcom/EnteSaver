// The matchmaker as both hosts run it (design/MATCH_SERVER.txt, MATCHMAKING): core/matchmaker.js
// with the clock, random room ids and codes, and each ask answered only once the rooms it filled
// are made (makeRoom(config) -> a promise of true when made, false when not: the Cloudflare host
// calls the room's object, the Node host makes the room in its process). A room that could not be
// made is given up (its players search again on their next ask), and a seat in a room still being
// made for another ask is a "wait": a phone never gets a seat in a room that does not exist yet.
//
// THE MACHINE STANDS STILL. A host with a timer says every second that it runs (running). When that word is late, the
// machine stood still: the asks of all that time lie unread, and nobody has stopped asking. So the matchmaker's clock
// leaves the standstill out (as core/room.js _clock does), and those who wait keep their places, their time and their
// lobby. A host that never says so (the Cloudflare host) keeps the plain clock.
import { MODE } from '../core/codec.js';
import { FIRST_MAP } from '../core/maps.js';
import { BAY_MAP } from '../core/bay/map.js';
import { PLACES } from '../core/bay/match.js';
import { MM, Matchmaker, askOf } from '../core/matchmaker.js';
import { MAPS } from '../core/rules.js';
import { Searches } from './searches.js';

export const MM_PATH = '/v1/mm';
export const MAX_ASK = 16384;              // bytes of one ask, at most (the largest, 200 blocks and 50 friends in it: 9,553)
const SECOND = 1000, LATE = 2000;          // the host's word comes every second; later than this, the machine stood still

export function randomHex(bytes) {
  const b = crypto.getRandomValues(new Uint8Array(bytes));
  return [...b].map((x) => x.toString(16).padStart(2, '0')).join('');
}

/**
 * A host's setting DUEL_GUN, who says the gun of a quick 1 v 1: 'pick', one of its two players (also
 * when nothing is set), or 'deal', the server (core/rules.js Match). Any other word stops the host's start.
 */
export function duelGunOf(word) {
  if (word === undefined || word === '' || word === 'pick') return 'pick';
  if (word === 'deal') return 'deal';
  throw new Error('DUEL_GUN: pick (one of the two players picks the gun of a quick 1 v 1) or deal (the server deals it)');
}

/**
 * A host's setting MATCH_MAPS, the maps the host of a custom room may pick here: their numbers, with
 * commas between them ("1,2"). The first arena is always one of them, and the only one when nothing is
 * set. A number this server has no map for, or another word, stops the host's start.
 */
export function openMapsOf(word) {
  if (word === undefined || word === '') return [FIRST_MAP];
  const list = String(word).split(',').map((w) => w.trim());
  if (!list.every((w) => /^[1-9][0-9]{0,2}$/.test(w) && Object.hasOwn(MAPS, w))) {
    throw new Error(`MATCH_MAPS: numbers of this server's maps with commas (${Object.keys(MAPS).join(',')})`);
  }
  return [...new Set([FIRST_MAP, ...list.map(Number)])];
}

/** A 6-digit room code that does not start with 0 (easy to read out). */
export const randomCode = () => String(100000 + (crypto.getRandomValues(new Uint32Array(1))[0] % 900000));

/**
 * A host's setting BAY_START ("12,6"): the big map's match begins at once with so many people in the line, and after a minute
 * with at least so many. Null when this host does not open the big map (MATCH_MAPS without it).
 */
export function bayStartOf(word, open) {
  if (!open?.includes(BAY_MAP)) return null;
  const [full, least] = word ? String(word).split(',').map((w) => (/^ *[0-9]{1,2} *$/.test(w) ? Number(w) : 0)) : [12, 6];
  if (!(least >= 2 && full >= least && full <= PLACES)) throw new Error(`BAY_START: two numbers with a comma, 2 to ${PLACES}, the larger first`);
  return { full, least, most: PLACES };
}

export class HostMatchmaker {
  /**
   * fits, full: the two questions of a host that can be full (none: it never is); back: a lobby
   * whose START got no room is there again (core/matchmaker.js; node/desk.js asks for it); duelGun:
   * duelGunOf the host's setting (none: 'pick'); maps: the host's own list of each mode's maps (none:
   * the code's own, core/maps.js); open: openMapsOf the host's setting (none: the first arena alone);
   * bay: bayStartOf the host's setting (none: 12 at once, 6 after a minute, where the big map is open).
   */
  constructor(makeRoom, now = () => Date.now(), { fits, full, back, duelGun, maps, open, bay = bayStartOf(null, open) } = {}) {
    this.makeRoom = makeRoom;
    this.hostNow = now;
    this.stood = 0;                   // ms the machine stood still, in all
    this.ran = null;                  // when the host said last that it runs (null: it never did)
    this.last = this.least = -Infinity;   // the time said last; the least there may be (_clock)
    this.made = null;                 // the rooms the ask on its way asked for
    this.making = new Set();          // ids of rooms being made (an ask waits for its makeRoom)
    this.searches = new Searches();
    this.mm = new Matchmaker({
      now: () => this._clock(),
      roomId: (prefix) => prefix + randomHex(12),
      code: randomCode,
      make: (config) => this.made.push(config),
      search: (mode, what, ms) => this.searches.add(mode, what, ms),
      fits,
      full,
      back,
      duelGun,
      maps,
      open,
      bay,
    });
  }

  /**
   * The matchmaker's clock, ms: the host's less what the machine stood still. An ask read before that was
   * noticed had a later time already: the clock stands until it is there again, it never goes back.
   */
  _clock() {
    const at = this.hostNow();
    if (this.ran !== null && at - this.ran > SECOND + LATE) {
      this.stood += at - this.ran - SECOND;
      this.ran = at - SECOND;
      this.least = this.last;
    }
    return (this.last = Math.max(at - this.stood, this.least));
  }

  /** The host runs (its timer, every second). */
  running() {
    this._clock();
    this.ran = this.hostNow();
  }

  /** What is new of the searches, once it is time to tell it (searches.js); else null. */
  told() {
    return this.searches.told(this.hostNow(), this.mm.where.size > 0);
  }

  /** One ask (wa-api's signed POST /v1/mm, its JSON): the answer. */
  async ask(v) {
    const a = askOf(v);
    if (!a) return { ok: false, err: 'bad' };
    const made = (this.made = []);
    let out;
    try {
      out = this.mm.ask(a);
    } finally {
      this.made = null;
    }
    for (const config of made) this.making.add(config.id);
    let lost = false;
    for (const config of made) {
      const ok = await this.makeRoom(config);     // (never throws: each host catches its own faults)
      this.making.delete(config.id);
      if (ok) {
        this.mm.good(config.id);
        continue;
      }
      this.mm.drop(config.id);                    // its players search again on their next ask
      if (out.room === config.id) lost = true;
    }
    if (lost || (out.room !== undefined && this.making.has(out.room))) out = { ok: true, wait: true, retry_ms: MM.POLL_MS };
    return out;
  }

  /** How many wait (the hosts' stats). */
  stats() {
    return this.mm.stats();
  }

  /** How many wait for a BR: a full host keeps it a place (node/place.js choose). */
  gathering() {
    return this.mm.waitFor(MODE.BR);
  }
}
