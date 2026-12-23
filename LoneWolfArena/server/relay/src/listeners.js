// Who hears a topic. A phone's filters are topics themselves, or have a "+" as their last level and no
// other wildcard (u/<id>, r/<room>, p/+, fm/<id>/+: mqtt.js gamesWildcard). Both kinds are found by
// their text, so what a message costs grows with the sockets that hear it, not with the sockets
// there are. Only a filter with another wildcard (a "+" before the last level, a "#") is looked at
// for every message.
import { matches } from './mqtt.js';

export class Listeners {
  constructor() {
    this.by = new Map(); // filter -> the sockets that hold it
    this.wide = new Map(); // a filter with another wildcard -> what every topic it matches starts with
  }

  add(ws, filter) {
    const set = this.by.get(filter);
    if (set) {
      set.add(ws);
      return;
    }
    this.by.set(filter, new Set([ws]));
    const cut = filter.search(/[+#]/);
    if (cut >= 0 && !(filter.endsWith('+') && cut === filter.length - 1)) this.wide.set(filter, filter.slice(0, cut - 1));
  }

  remove(ws, filter) {
    const set = this.by.get(filter);
    if (!set || !set.delete(ws) || set.size > 0) return;
    this.by.delete(filter);
    this.wide.delete(filter);
  }

  // The sockets that hear a topic, each of them once.
  of(topic) {
    const sets = [this.by.get(topic), this.by.get(`${topic.slice(0, topic.lastIndexOf('/') + 1)}+`)].filter(Boolean);
    for (const [filter, start] of this.wide) if (topic.startsWith(start) && matches(filter, topic)) sets.push(this.by.get(filter));
    if (sets.length < 2) return sets[0] ?? [];
    const all = new Set();
    for (const set of sets) for (const ws of set) all.add(ws);
    return all;
  }
}
