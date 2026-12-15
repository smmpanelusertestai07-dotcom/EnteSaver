// THE CRASH DATABASE'S RETENTION (../diag/README.txt RETENTION): what wa-diag keeps past its time is
// deleted by this Worker's daily cron through its DIAG binding, after the backup (src/index.js). One
// batch of DELETEs (one query), at most PRUNE_MAX rows per table a night; a backlog goes on the next
// nights. Only DELETEs reach DIAG (test/prune.test.mjs proves it through a proxy).
//   crash_samples  stored (got) more than SAMPLES_DAYS ago
//   crash_hits     of an IST day more than HITS_DAYS ago
//   crash_groups   last seen (last_at) more than GROUPS_DAYS ago, once none of their samples and day
//                  counts is left (those are older still, so they go first, in this same batch: a group
//                  never leaves orphans behind)
//   diag_ips       of an IST day before yesterday (the cap's keyed address counts: today's and
//                  yesterday's are all it needs)
//   diag_days      of an IST day more than DAYS_DAYS ago
import { dateOf, istDay } from './snapshot.js';

const DAY = 86400000;
export const PRUNE_MAX = 500;
export const SAMPLES_DAYS = 30;
export const HITS_DAYS = 90;
export const GROUPS_DAYS = 180;
export const DAYS_DAYS = 7;

// "rowid IN (... LIMIT)": D1's SQLite has no DELETE ... LIMIT.
const SAMPLES = `DELETE FROM crash_samples WHERE rowid IN (SELECT rowid FROM crash_samples WHERE got < ?1 LIMIT ${PRUNE_MAX})`;
const HITS = `DELETE FROM crash_hits WHERE rowid IN (SELECT rowid FROM crash_hits WHERE day < ?1 LIMIT ${PRUNE_MAX})`;
const GROUPS =
  'DELETE FROM crash_groups WHERE rowid IN (SELECT g.rowid FROM crash_groups g ' +
  "WHERE g.state IN ('new', 'fixed', 'ignored') AND g.last_at < ?1 " + // (state IN: the index crash_groups_last)
  'AND NOT EXISTS (SELECT 1 FROM crash_samples s WHERE s.hash = g.hash) ' +
  `AND NOT EXISTS (SELECT 1 FROM crash_hits h WHERE h.hash = g.hash) LIMIT ${PRUNE_MAX})`;
const IPS = `DELETE FROM diag_ips WHERE rowid IN (SELECT rowid FROM diag_ips WHERE day < ?1 LIMIT ${PRUNE_MAX})`;
const DAYS = `DELETE FROM diag_days WHERE rowid IN (SELECT rowid FROM diag_days WHERE day < ?1 LIMIT ${PRUNE_MAX})`;

// The prune part of the cron: {pruned: true, deleted: {table: rows}} or {pruned: false, why}.
export async function prune(env, now) {
  const db = env.DIAG;
  if (!db) return { pruned: false, why: 'the D1 binding DIAG is missing' };
  const today = istDay(now);
  const asks = [
    ['crash_samples', db.prepare(SAMPLES).bind(now - SAMPLES_DAYS * DAY)],
    ['crash_hits', db.prepare(HITS).bind(dateOf(today - HITS_DAYS))],
    ['crash_groups', db.prepare(GROUPS).bind(now - GROUPS_DAYS * DAY)],
    ['diag_ips', db.prepare(IPS).bind(dateOf(today - 1))],
    ['diag_days', db.prepare(DAYS).bind(dateOf(today - DAYS_DAYS))],
  ];
  const done = await db.batch(asks.map(([, st]) => st));
  return { pruned: true, deleted: Object.fromEntries(asks.map(([t], i) => [t, Number(done[i].meta?.changes ?? 0)])) };
}
