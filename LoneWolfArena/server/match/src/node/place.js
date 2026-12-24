// Where a new room goes on the Node host, and when the host is full (design/MATCH_SERVER.txt, HOSTS
// AND STORAGE: LATE AND FULL). A process holds many rooms on one core: here is what a room costs,
// what a process measures of itself, when it takes no new room because its timers come late, and
// which process takes the next one. Plain arithmetic: the clock, the timers and the loop's own
// numbers come in from server.js. The unit of load is a percent of one core.
import { MM } from '../core/matchmaker.js';

export const PLACE = {
  LATE_MS: 8,                // a timer this long after it was due came late (half a tick)
  WINDOW_S: 10,              // busy, late, worst and skipped are those of the last 10 s
  SHUT: 1,                   // this many % of its timers late, or one skipped tick: no new room ...
  IDLE: 30,                  // ... when the process is at least this busy (%) ...
  WORST_MS: 33,              // ... or the 99 % value of its timers is over this (a hiccup of a shared
                             //     machine alone shuts no idle process)
  OPEN: 0.5,                 // it takes rooms again once late was under this (%) ...
  OPEN_S: 10,                // ... for this many seconds in a row
  OWN_S: 60,                 // what its rooms really cost against the table: the average of this long ...
  OWN_MIN: 0.3,              // ... within these two ...
  OWN_MAX: 2,
  OWN_FROM: 10,              // ... and the table itself while its rooms add up to less than this
  PAID_MORE: 10,             // a paid room may go this far over the limit (its fee is taken already)
  QUIET: 3,                  // looks (one a second) without a word from a process: no new room there
  SMALL: 8,                  // while a BR gathers, a room of up to this many players leaves it its place
};

// a room's cost by its players: [up to this many, % of a core]. 2, 8, 50 and 100 as measured (LOAD
// TEST), the ones between them estimated
const COST = [[2, 4], [4, 6], [8, 7], [16, 8], [32, 9], [50, 10], [75, 15], [100, 19]];

/** What a room of n players costs, % of a core. */
export function costOf(n) {
  for (const [most, cost] of COST) if (n <= most) return cost;
  return COST[COST.length - 1][1];
}

const BINS = 64;             // a timer's lateness in whole ms, rounded up; the last bin: 63 ms and more
const round1 = (x) => Math.round(x * 10) / 10;

/**
 * What a process measures of itself: came() at each of its rooms' timers (nothing allocated), and
 * once a second second(), which answers with the numbers of the last WINDOW_S.
 */
export class Meter {
  /** active, idle: the event loop's own times so far (ms: performance.eventLoopUtilization). */
  constructor(active = 0, idle = 0) {
    const S = PLACE.WINDOW_S;
    this.at = 0;                                     // the second being counted: its place in the rings
    this.timers = new Uint32Array(S);
    this.lates = new Uint32Array(S);
    this.worsts = new Float64Array(S);
    this.skips = new Uint32Array(S);
    this.bins = new Uint32Array(S * BINS);
    this.active = new Float64Array(S).fill(active);  // the loop's times as each second ended
    this.idle = new Float64Array(S).fill(idle);
    this.ratios = new Float64Array(PLACE.OWN_S).fill(1);
    this.ratioAt = 0;
  }

  /** A timer came ms after it was due (less than 0: early). */
  came(ms) {
    const i = this.at;
    this.timers[i]++;
    if (ms > PLACE.LATE_MS) this.lates[i]++;
    if (ms > this.worsts[i]) this.worsts[i] = ms;
    this.bins[i * BINS + (ms <= 0 ? 0 : ms >= BINS - 1 ? BINS - 1 : Math.ceil(ms))]++;
  }

  /**
   * A second is over: the loop's times now, the ticks the rooms skipped in it, and the rooms' cost.
   * -> {busy, late: %, worst, p99: ms, skipped: ticks, own}.
   */
  second(active, idle, skipped, sum) {
    const i = this.at;
    this.skips[i] = skipped;
    const a = active - this.active[i], all = a + (idle - this.idle[i]);
    const busy = all > 0 ? (100 * a) / all : 0;
    this.active[i] = active;
    this.idle[i] = idle;
    let n = 0, late = 0, worst = 0, skips = 0;
    for (let s = 0; s < PLACE.WINDOW_S; s++) {
      n += this.timers[s];
      late += this.lates[s];
      skips += this.skips[s];
      if (this.worsts[s] > worst) worst = this.worsts[s];
    }
    const out = {
      busy: round1(busy), late: n ? round1((100 * late) / n) : 0, worst: Math.round(worst), p99: this._p99(n),
      skipped: skips, own: this._own(busy, sum),
    };
    this.at = (i + 1) % PLACE.WINDOW_S;              // the next second takes the oldest one's place
    this.timers[this.at] = this.lates[this.at] = this.worsts[this.at] = this.skips[this.at] = 0;
    this.bins.fill(0, this.at * BINS, (this.at + 1) * BINS);
    return out;
  }

  /** The lateness 99 of 100 timers kept within (ms, rounded up; BINS - 1: that or more). */
  _p99(n) {
    let left = Math.ceil(n * 0.99);
    for (let ms = 0; ms < BINS; ms++) {
      for (let s = 0; s < PLACE.WINDOW_S; s++) left -= this.bins[s * BINS + ms];
      if (left <= 0) return ms;
    }
    return BINS - 1;
  }

  /** What the rooms really cost against the table, over OWN_S (a second with few rooms counts as 1). */
  _own(busy, sum) {
    const few = sum < PLACE.OWN_FROM;
    this.ratios[this.ratioAt] = few ? 1 : Math.min(PLACE.OWN_MAX, Math.max(PLACE.OWN_MIN, busy / sum));
    this.ratioAt = (this.ratioAt + 1) % PLACE.OWN_S;
    if (few) return 1;
    let t = 0;
    for (const x of this.ratios) t += x;
    return Math.round((100 * t) / PLACE.OWN_S) / 100;
  }
}

/**
 * A process as the choice sees it. on: it takes new rooms; quiet: the looks since it was heard;
 * coming: the cost of the rooms on their way to it; shut: late (calm: the seconds on time since);
 * the rest: its last word (heard).
 */
export const newPlace = () => ({
  on: true, quiet: 0, coming: 0, shut: false, calm: 0,
  busy: 0, late: 0, worst: 0, p99: 0, skipped: 0, own: 1, sum: 0, rooms: 0, players: 0,
});

/** A process's numbers of this second (Meter.second, its rooms and what they cost): they may shut it, or open it again. */
export function heard(p, load) {
  Object.assign(p, load);
  p.quiet = 0;
  if ((p.late >= PLACE.SHUT || p.skipped > 0) && (p.busy >= PLACE.IDLE || p.p99 > PLACE.WORST_MS)) {
    p.shut = true;
    p.calm = 0;
  } else if (p.shut) {
    // (an idle one opens by what shuts it, else the odd late timer of the machine alone would keep it shut for good)
    p.calm = p.late < PLACE.OPEN || (p.busy < PLACE.IDLE && !p.skipped) ? p.calm + 1 : 0;
    if (p.calm >= PLACE.OPEN_S) p.shut = false;
  }
}

/** How loaded a process is: what it measures or what its rooms cost, the higher one, and what is on its way. */
export const loadOf = (p) => Math.max(p.busy, p.sum * p.own) + p.coming;

const byLoad = (x, y) => loadOf(x) - loadOf(y) || x.rooms - y.rooms;

/**
 * The process that takes a room of n players, or null when none has room for it. places: every
 * process of the machine; limit: MATCH_FULL_AT; count: how many processes the machine is meant to
 * have (all of them together, old ones that end too, stay under count x limit); paid: a paid room;
 * br: how many players wait for a BR (0: nobody, or this room is a BR).
 */
export function choose(places, { n, limit, count = 1, paid = false, br = 0 }) {
  const cost = costOf(n);
  const most = limit + (paid ? PLACE.PAID_MORE : 0);
  let all = cost;
  for (const p of places) all += loadOf(p);
  if (all > count * most) return null;
  const open = places.filter((p) => p.on && !p.shut && p.quiet < PLACE.QUIET && loadOf(p) + cost <= most).sort(byLoad);
  if (open.length && br > 0 && n <= PLACE.SMALL) {
    // the BR will go to the emptiest process: it keeps room there for twice the players who wait now
    const big = costOf(Math.min(MM.BR_MAX, 2 * br));
    if (loadOf(open[0]) + cost + big > limit) {
      if (open.length > 1) open.shift();
      else if (!paid) return null;
    }
  }
  return open[0] ?? null;
}

/** Where a paid room goes when no process has room for it: the lowest load of those that still speak (null: none is on). */
export function least(places) {
  const on = places.filter((p) => p.on);
  const speak = on.filter((p) => p.quiet < PLACE.QUIET);
  return (speak.length ? speak : on).sort(byLoad)[0] ?? null;
}
