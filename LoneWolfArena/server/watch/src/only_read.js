// THE DATABASES OF THE OTHERS, FOR READING ONLY. A Worker's binding to a D1 database can do everything with it;
// Cloudflare knows none that only reads. So no check ever sees a binding: it gets a Reader, which hands on one SELECT
// after another and refuses every other statement before it leaves this Worker.
//
// All that is asked in the same moment goes out together, as one batch: one call instead of a dozen, and D1 runs a batch
// as one transaction, so sums that belong together are of the same moment. When that is not answered, each check's own
// statements go out once more by themselves: a stumble of the database is over by then, and a table that is not there yet
// makes only its own check blind.
const READS = /^\s*SELECT\b/i;
const WRITES = /;|\b(?:INSERT|UPDATE|DELETE|REPLACE|CREATE|DROP|ALTER|ATTACH|DETACH|PRAGMA|VACUUM|REINDEX|ANALYZE|BEGIN|COMMIT|ROLLBACK|SAVEPOINT|RELEASE)\b/i;

/** The database is not bound to this Worker (wrangler.toml). */
export class NotThere extends Error {}

/** What the database says when a table is not there (yet). */
export const MISSING = /no such (?:table|column)/i;
const PAUSE_MS = 2000;                            // ... else it is asked again this long after

/** Whether a statement only reads. */
export const onlyReads = (sql) => READS.test(sql) && !WRITES.test(sql);

export class Reader {
  constructor(name, db, pauseMs = PAUSE_MS) {
    this.name = name;
    this.db = db ?? null;
    this.pauseMs = pauseMs;
    this.waiting = [];
    this.calls = 0;                       // what this run cost: calls, and rows read as D1 counts them
    this.rows = 0;
  }

  /** The rows of each SELECT, given as [sql, ...its values], all of one moment. */
  ask(...list) {
    if (!this.db) return Promise.reject(new NotThere(`${this.name} is not bound`));
    const wrong = list.find(([sql]) => !onlyReads(sql));
    if (wrong) return Promise.reject(new Error(`only a SELECT may be asked: ${wrong[0].trim().slice(0, 60)}`));
    return new Promise((yes, no) => {
      this.waiting.push({ list, yes, no });
      if (this.waiting.length === 1) queueMicrotask(() => this.flush());
    });
  }

  async flush() {
    const all = this.waiting.splice(0);
    try {
      this.answer(all, await this.send(all.flatMap((g) => g.list)));
    } catch (e) {
      const missing = MISSING.test(String(e?.message));
      if (missing && all.length === 1) {
        all[0].no(e);
        return;
      }
      if (!missing) await new Promise((go) => { setTimeout(go, this.pauseMs); });
      await Promise.all(all.map(async (g) => {
        try {
          this.answer([g], await this.send(g.list));
        } catch (why) {
          g.no(why);
        }
      }));
    }
  }

  answer(groups, results) {
    let i = 0;
    for (const g of groups) g.yes(results.slice(i, (i += g.list.length)));
  }

  async send(list) {
    this.calls++;
    const out = await this.db.batch(list.map(([sql, ...values]) => (values.length ? this.db.prepare(sql).bind(...values) : this.db.prepare(sql))));
    for (const r of out) this.rows += r.meta?.rows_read ?? 0;
    return out.map((r) => r.results);
  }
}
