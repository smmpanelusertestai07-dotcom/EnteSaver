// The site's numbers: per IST day, source and version, how many came through a short link, how many
// downloads started and how many finished (table site_days, migrations/0023; the downloads also go
// into the table the admin panel shows, dl/src/count.js). Never who: no address, no browser, no
// cookie, no time finer than the day.
//
// Counting must not cost the game's database anything when many come at once: this Worker adds up in
// memory and writes the sums a few seconds later, all of them together. What was not written when
// Cloudflare ends the Worker is lost: a small gap in a statistic, never a broken download.
import { countedMany, istDay } from '../../dl/src/count.js';

const WAIT_MS = 3000;
const STUCK_MS = 30_000; // a writer that has not come back by then never will

export class Counter {
  constructor(wait = WAIT_MS) {
    this.wait = wait;
    this.sums = new Map(); // "day|source|version" -> the row
    this.since = 0; // when the writer under way began, 0: none is
  }

  // what: 'visits', 'started' or 'done'; b: the build (null for a visit before there is one)
  add(env, ctx, what, source, b, now) {
    const day = istDay(now);
    const ver = b ? b.version : '';
    const key = `${day}|${source}|${ver}`;
    const row = this.sums.get(key) || { day, source, ver, build: b ? b.id : '', now, visits: 0, started: 0, done: 0 };
    row[what] += 1;
    this.sums.set(key, row);
    if (this.since && now - this.since < STUCK_MS) return;
    this.since = now;
    ctx.waitUntil(this.write(env));
  }

  async write(env) {
    if (this.wait) await new Promise((done) => setTimeout(done, this.wait));
    const rows = [...this.sums.values()];
    this.sums.clear();
    this.since = 0;
    if (!env.DB || !rows.length) return;
    try {
      const add = env.DB.prepare(
        `INSERT INTO site_days (day, source, ver, visits, started, done) VALUES (?1, ?2, ?3, ?4, ?5, ?6)
         ON CONFLICT (day, source, ver) DO UPDATE SET visits = visits + excluded.visits, started = started + excluded.started, done = done + excluded.done`,
      );
      await env.DB.batch(rows.map((r) => add.bind(r.day, r.source, r.ver, r.visits, r.started, r.done)));
    } catch (e) {
      console.error('wa-site: the counter failed:', e && e.message ? e.message : String(e));
    }
    // the same downloads for the admin panel: per build and day, whatever their source
    const builds = new Map();
    for (const r of rows.filter((x) => x.started || x.done)) {
      const key = `${r.day}|${r.build}`;
      const sum = builds.get(key) || { ...r, started: 0, done: 0 };
      sum.started += r.started;
      sum.done += r.done;
      builds.set(key, sum);
    }
    for (const r of builds.values()) {
      await countedMany(env, { id: r.build.replace(/^s:/, ''), version: r.ver }, r.started, r.done, r.now);
    }
  }
}
