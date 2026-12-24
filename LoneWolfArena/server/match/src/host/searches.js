// SEARCHES COUNTED. How many players began to search for a quick match, how many got a seat, how many went without one
// (they left, or their phone stopped asking), and how many seconds those with a seat had waited, together: only counts, by
// mode, nothing about who. A host tells wa-api what is new beside the answer to one of its asks, in the header SEARCHES,
// once a minute at most, or as soon as nobody waits any more (the Cloudflare host then sleeps, and forgets):
// [[mode, begun, seated, gone, seconds], ...]. wa-api keeps them (its table search_slots). An answer that gets lost loses
// its counts.
export const SEARCHES = 'x-wa-searches';
const TELL_MS = 60000;
const WHAT = ['begun', 'seated', 'gone'];

export class Searches {
  constructor() {
    this.fresh = new Map();          // mode -> [begun, seated, gone, ms waited]: what is not told yet
    this.toldAt = -Infinity;
  }

  /** What became of a player's search (core/matchmaker.js _search). */
  add(mode, what, ms) {
    const n = this.fresh.get(mode) ?? [0, 0, 0, 0];
    n[WHAT.indexOf(what)]++;
    n[3] += ms;
    this.fresh.set(mode, n);
  }

  /** What is new, once it is time to tell it, else null. now: the host's clock, ms; waiting: whether anybody waits. */
  told(now, waiting) {
    if (this.fresh.size === 0 || (waiting && now - this.toldAt < TELL_MS)) return null;
    this.toldAt = now;
    const out = [...this.fresh].map(([mode, [begun, seated, gone, ms]]) => [mode, begun, seated, gone, Math.round(ms / 1000)]);
    this.fresh.clear();
    return out;
  }
}
