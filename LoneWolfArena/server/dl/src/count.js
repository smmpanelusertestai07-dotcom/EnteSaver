// The download counter: per build and per IST day, how many downloads started (the file asked for
// from its first byte) and how many finished (its last byte handed over). Nothing about who: no
// IP, no user agent, no cookie, no time finer than the day; one row a build a day in the game's D1
// database (table downloads, migrations/0010). Only this Worker and the public site write it; the
// admin panel's HOME reads it; the page never shows it. A failure (no database binding, the migration not applied
// yet, D1 down) is logged and changes nothing for the download.

const IST_OFFSET = 330 * 60 * 1000; // IST = UTC+5:30 (as ../../src/config.js)
const DAY = 24 * 60 * 60 * 1000;
export const istDay = (ms) => Math.floor((ms + IST_OFFSET) / DAY);

// what: 'started' or 'done'
export const counted = (env, b, what, now) => countedMany(env, b, what === 'started' ? 1 : 0, what === 'done' ? 1 : 0, now);

// The same for several downloads of build b at once: the public site (../../site/src/count.js) adds
// its downloads up in memory and writes them every few seconds.
export async function countedMany(env, b, started, done, now) {
  if (!env.DB) return;
  try {
    await env.DB.prepare(
      `INSERT INTO downloads (day, build, ver, started, done) VALUES (?1, ?2, ?3, ?4, ?5)
       ON CONFLICT (day, build) DO UPDATE SET started = started + excluded.started, done = done + excluded.done`,
    )
      .bind(istDay(now), b.id, b.version, started, done)
      .run();
  } catch (e) {
    console.error('wa-dl: the download counter failed:', e && e.message ? e.message : String(e));
  }
}
