// THE WEEKLY BACKUP (README.txt): a copy of the game's money database (binding DB, wolf-arena) in
// wa-backup's own database (binding BACKUP, wolf-arena-backup). The money database is only read:
// every statement sent to DB is a SELECT (test/backup.test.mjs proves it through a proxy).
//
// WHEN. The cron runs every night at 02:53 IST. A run starts when today (IST) is a Sunday, when no
// good run ('ok' or 'partial') is newer than 7 days, or when the newest good run is BEHIND (SIZE: a
// growing table it could not copy to its end), and never twice on one IST day (any run of today, even
// one that failed or was killed while 'started', waits for the next day). The rule and the new run
// row are one statement, so two crons at the same moment cannot both start one.
//
// WHAT. Three lists of the money database's tables (a test reads every CREATE TABLE of
// server/migrations and server/pay/migrations and fails on a table in no list):
//   SKIP    not copied: match_results (anti-cheat evidence, rows up to 256 KB, never pruned), ip_days
//           (keyed IP counts of 2 days), the admin log-ins (made again with admin/tools/make_admin.mjs),
//           REPORT A PLAYER's reports, stored checks and day counters (kept 90 days at most, words
//           and lines too: no copy keeps them longer), and SQLite's, D1's and Cloudflare's own tables
//           (sqlite_, d1_, _cf_; the two migrations tables go into the manifest instead), the
//           INBOX's tables of migration 0018 (notes, push_devices, note_prefs, note_casts, push_runs:
//           messages kept 30 days and phones kept 60, which no copy may keep longer; a restore
//           starts the INBOX empty, and the coins and the ledger it told of are copied), restores (the
//           phones' reinstall copies: DELETE MY DATA deletes a player's, so no backup may keep it; the
//           phones send them again by themselves), phones (which accounts a phone has had: DELETE MY
//           DATA deletes them too), net_stats and search_slots (counts of round trips and of searches:
//           no player, no money), and SUPPORT's tables (support_tickets, support_msgs, support_days: a
//           ticket goes 90 days after it was closed, and with its account: no copy keeps it longer)
//   APPEND  tables whose rows are only ever inserted (a test reads every statement of server/ that
//           writes them): copied as increments, only the rows past the mark (backup_marks: the
//           highest rowid copied and that row's JSON then). A mark whose row is gone or not the same
//           any more (another database behind DB, one restored from an older run, a column added)
//           starts the table over from its first row: a new base.
//   FULL    every other table, a table no list knows yet too: copied whole every run
// The money tables (MONEY) come first in a run's parts.
//
// HOW (the D1 limits: a batch is one query and one transaction; a value or row at most 2,000,000
// bytes; a statement's text at most 100,000 bytes; https://developers.cloudflare.com/d1/platform/limits/):
//   Q0 BACKUP  one batch: the rule and the run row 'started' (a run killed on the way stays visible),
//              and the APPEND tables' marks
//   Q1 DB      the schema (sqlite_master): the tables, their CREATE sql and their indexes
//   Q2 DB      one batch: each copied table's columns (PRAGMA table_info) and both migrations lists
//   Q3 DB      one batch: per table the rows this run copies (APPEND: past the mark when its row is
//              still the same, else all): how many, the highest rowid, their JSON's bytes and the
//              longest row's
//   Q3a DB     (only when an APPEND table has more new rows than fit: SIZE) one batch: the oldest of
//              them that fit, by a running sum of their bytes
//   Q3b DB     one batch: per table with rows, the rowid of every `step`-th of them (a window
//              function), step = clamp(floor(PART_BYTES / the longest row), 1, STEP_MAX): the parts'
//              bounds, so a part holds `step` rows however sparse the rowids are
//   Q4 DB      ONE batch, so one read transaction and a consistent copy: per table one statement per
//              part, each
//                SELECT json_group_array(json_array("c1", ..., "ck")) ... WHERE rowid BETWEEN ?1 AND ?2
//              and a last one for the rows past the highest rowid of Q3 (rows added since); per
//              APPEND table the last row it copied (the new mark) and how many rows are past it.
//              SQLite builds the JSON; the Worker never parses it, it only hands the strings on.
//   Q5 BACKUP  one batch: every part, the APPEND marks, the run row 'ok' or 'partial' with its
//              manifest, and the pruning (a run that fails prunes too): the FULL parts of runs
//              KEEP_DAYS old or older, each only once a newer run has its table whole (APPEND parts
//              are kept for good: each holds rows no other part has; a good run's row too: its
//              manifest says which rows its APPEND parts hold), every part of a SKIP table at once
//              (a table that was copied before it came into that list: no newer run will ever have
//              it), and the rows of runs that failed or were killed, after KEEP_BAD_DAYS (they have no
//              parts: parts are written only in the batch that ends a run 'ok' or 'partial')
//   Q6 BACKUP  the run's took_ms and the backup database's size after Q5
// SIZE. Every byte a run copies passes through the Worker inside its CPU time (Free: 10 ms for a
// cron invocation, and going over ends the whole invocation): BACKUP_MAX_BYTES bounds a run's bytes
// and PARTS_MAX its statements. A run never gives up for it: what does not fit is left out and named
// (the run is 'partial', HOME says it in red), the rest is kept. Who gets the bytes first (fitOf):
//   1 accounts, withdrawals, pay_orders: who has how many coins, what went out, what came in
//   2 the rooms UNDER WAY (open or started) with their entries and seats: they hold players' fees
//   3 the ledger; a quarter of the run is left for 4 when it needs it
//   4 every other table
//   5 the finished rooms: the biggest history (nothing ever deletes a room). All of it, or none
// An APPEND table is never left out for size: its oldest new rows that fit are copied, the mark moves
// to them, and the run is BEHIND (the manifest says how many rows are to go); a run starts every
// night until it is not. A row longer than ROW_MAX cannot be copied at all: its FULL table is left
// out, its APPEND table is copied up to it.
// Any error: 'failed' with the message (never a row of data); the next night tries again.

const DAY = 86400000;
const IST_OFFSET = 19800000; // UTC+5:30
export const istDay = (ms) => Math.floor((ms + IST_OFFSET) / DAY);
export const dateOf = (day) => new Date(day * DAY).toISOString().slice(0, 10);

// THE SIZES (public constants).
//   BACKUP_MAX_BYTES  the JSON bytes one run may copy. Measured: the Worker's side of moving 1 MB of
//                     rows (the D1 result parsed into strings, the next batch written out again) took
//                     about 5 ms of CPU on the lane's machine, so about 2 MB fit in 10 ms; this is half
//                     of that. Each run row keeps its bytes and took_ms (HOME shows them), to set it
//                     again from what the live runs show.
//   PART_BYTES        a part's size at most (the longest row times step; a value may be 2,000,000)
//   ROW_MAX           a row's JSON longer than this cannot be copied
//   STEP_MAX          rows in one part at most
//   PARTS_MAX         Q4's statements in one run at most (a table's parts and its last statement):
//                     one long row among many short ones makes a small step and many parts
//   KEEP_DAYS         days a run keeps its FULL parts (8 weeks), and longer while no newer run has
//                     that table whole
//   KEEP_BAD_DAYS     days a failed or killed run is kept
export const BACKUP_MAX_BYTES = 1000000;
export const PART_BYTES = 900000;
export const ROW_MAX = 1900000;
export const STEP_MAX = 5000;
export const PARTS_MAX = 250;
export const KEEP_DAYS = 56;
export const KEEP_BAD_DAYS = 30;

// REPORT A PLAYER's reports, stored checks and day counters are left out: no copy keeps a report's
// words and lines past its 90 days (../README.txt REPORTS KEPT), and their rows never crowd the
// run's bytes. A restore loses only that moderation history; the bans (player_bans, match_actions)
// are copied, so they survive it.
export const SKIP = Object.freeze([
  'match_results', 'ip_days', 'admin_sessions', 'admin_fails', 'admin_locks', 'admin_users', 'reports', 'report_checks', 'report_days',
  'notes', 'push_devices', 'note_prefs', 'note_casts', 'push_runs',
  'restores', 'phones', 'net_stats', 'search_slots',
  'support_tickets', 'support_msgs', 'support_days',
]);
export const SKIP_PREFIXES = Object.freeze(['sqlite_', 'd1_', '_cf_']);
export const APPEND = Object.freeze(['ledger', 'admin_log', 'pay_events', 'gifts', 'gift_backs', 'cup_book']);
export const FULL = Object.freeze([
  'accounts', 'challenges', 'entries', 'pay_orders', 'withdrawals', 'config', 'match_paid', 'match_seats',
  'downloads', 'site_days', 'match_trust', 'match_actions', 'match_breaker', 'player_bans',
  'cups', 'cup_players', 'cup_games',
]);
// (the first four: in every copy, SIZE)
export const CORE = Object.freeze(['accounts', 'withdrawals', 'pay_orders', 'ledger']);
// (the rooms: whole, or only the rows of the rooms under way, all four alike: SIZE)
export const ROOMS = Object.freeze(['challenges', 'entries', 'match_paid', 'match_seats']);
export const UNDER_WAY = "tid IN (SELECT tid FROM challenges WHERE state IN ('open', 'started'))";
export const MONEY = Object.freeze([...CORE, 'config', 'gifts', 'gift_backs', 'pay_events', 'cups', 'cup_players', 'cup_book', ...ROOMS]);

// skip, append or full (a table no list knows: full).
export function kindOf(name) {
  if (SKIP.includes(name) || SKIP_PREFIXES.some((p) => name.startsWith(p))) return 'skip';
  return APPEND.includes(name) ? 'append' : 'full';
}

// A name in a statement: "..." with " doubled.
export const quoted = (name) => `"${String(name).replaceAll('"', '""')}"`;

// (Q0) today's run, when the rule says so: its number (no row: not today)
const START =
  "INSERT INTO backup_runs (day, started, state) SELECT ?1, ?2, 'started' " +
  'WHERE NOT EXISTS (SELECT 1 FROM backup_runs WHERE day = ?1) ' +
  "AND (?3 = 1 OR NOT EXISTS (SELECT 1 FROM backup_runs WHERE state IN ('ok', 'partial') AND day > ?4) " +
  "OR EXISTS (SELECT 1 FROM backup_runs WHERE run = (SELECT max(run) FROM backup_runs WHERE state IN ('ok', 'partial')) " +
  "AND json_extract(manifest, '$.behind') != '{}')) " +
  'RETURNING run';
const MARKS = 'SELECT tbl, hi, last FROM backup_marks';
// (Q1) the money database's tables and indexes, in the order they were made
const SCHEMA = "SELECT type, name, tbl_name AS tbl, sql FROM sqlite_master WHERE type IN ('table', 'index') ORDER BY rowid";
// (Q2)
const MIGRATIONS = (table) => `SELECT name FROM ${quoted(table)} ORDER BY id`;
const COLUMNS = (table) => `PRAGMA table_info(${quoted(table)})`;
// (Q3) the rows a run copies of a table: those past `after`, which is the mark ?1 when the row at
// ?1 is still the JSON ?2, else ?3 (every row). A table with no mark: ?1 = ?3 and ?2 NULL. where:
// only those rows (UNDER_WAY).
const and = (where) => (where ? ` AND ${where}` : '');
const jsonRow = (cols) => `json_array(${cols.map(quoted).join(', ')})`;
const bytesOf = (cols) => `length(CAST(${jsonRow(cols)} AS BLOB))`;
const AFTER = (t, cols) => `(SELECT CASE WHEN (SELECT ${jsonRow(cols)} FROM ${quoted(t)} WHERE rowid = ?1) IS ?2 THEN ?1 ELSE ?3 END)`;
const SIZE = (t, cols, where) =>
  `SELECT count(*) AS n, max(rowid) AS hi, coalesce(sum(${bytesOf(cols)}), 0) AS bytes, ` +
  `coalesce(max(${bytesOf(cols)}), 0) AS longest, ${AFTER(t, cols)} AS after FROM ${quoted(t)} WHERE rowid > ${AFTER(t, cols)}${and(where)}`;
// (Q3a) the oldest rows past ?1 whose JSON, a comma each, is at most ?2 bytes together, up to the
// first one over ?3 bytes
const CUT = (t, cols) =>
  'SELECT count(*) AS n, max(id) AS hi, coalesce(sum(b), 0) AS bytes, coalesce(max(b), 0) AS longest FROM ' +
  '(SELECT id, b, sum(b + 1) OVER (ORDER BY id) AS total, max(b) OVER (ORDER BY id) AS top FROM ' +
  `(SELECT rowid AS id, ${bytesOf(cols)} AS b FROM ${quoted(t)} WHERE rowid > ?1)) WHERE total <= ?2 AND top <= ?3`;
// (Q3b) the rowid of the 1st, (step+1)th, (2 step+1)th ... row past ?1, up to ?3
const BOUNDS = (t, where) =>
  `SELECT id FROM (SELECT rowid AS id, row_number() OVER (ORDER BY rowid) AS i FROM ${quoted(t)} WHERE rowid > ?1 AND rowid <= ?3${and(where)}) ` +
  'WHERE (i - 1) % ?2 = 0 ORDER BY id';
// (Q4) one part: a rowid range, or (tail) the rows past a rowid, at most ?2 of them
const ROWID = '"_wa_backup_rowid_"';
const PART = (t, cols, tail, where) =>
  `SELECT json_group_array(${jsonRow(cols)}) AS data, count(*) AS rows, min(${ROWID}) AS lo, max(${ROWID}) AS hi ` +
  `FROM (SELECT rowid AS ${ROWID}, ${cols.map(quoted).join(', ')} FROM ${quoted(t)} ` +
  `WHERE ${tail ? `rowid > ?1${and(where)} ORDER BY rowid LIMIT ?2` : `rowid BETWEEN ?1 AND ?2${and(where)} ORDER BY rowid`})`;
// (Q4) an APPEND table's last row up to ?1, its new mark, and how many are past ?1 (always one row)
const LAST = (t, cols) =>
  `SELECT l.id, l.j, (SELECT count(*) FROM ${quoted(t)} WHERE rowid > ?1) AS rest FROM (SELECT 1) ` +
  `LEFT JOIN (SELECT rowid AS id, ${jsonRow(cols)} AS j FROM ${quoted(t)} WHERE rowid <= ?1 ORDER BY rowid DESC LIMIT 1) l`;
// (Q5)
const PUT_PART = 'INSERT INTO backup_parts (run, part, tbl, kind, lo, rows, data) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)';
const PUT_MARK = 'INSERT INTO backup_marks (tbl, hi, last) VALUES (?1, ?2, ?3) ON CONFLICT (tbl) DO UPDATE SET hi = excluded.hi, last = excluded.last';
const END =
  'UPDATE backup_runs SET state = ?2, tables = ?3, rows = ?4, bytes = ?5, schema_v = ?6, took_ms = ?7, error = ?8, ' +
  "manifest = ?9 WHERE run = ?1 AND state = 'started'";
// (a run has a table whole when it copied it and the entry does not say `only`: the rooms under way)
const DROP_OLD_FULL =
  "DELETE FROM backup_parts WHERE kind = 'full' AND run IN (SELECT run FROM backup_runs WHERE day <= ?1) AND EXISTS " +
  "(SELECT 1 FROM backup_runs r WHERE r.run > backup_parts.run AND r.state IN ('ok', 'partial') " +
  `AND json_type(r.manifest, '$.tables."' || backup_parts.tbl || '"') = 'object' ` +
  `AND json_type(r.manifest, '$.tables."' || backup_parts.tbl || '".only') IS NULL)`;
const DROP_SKIPPED = `DELETE FROM backup_parts WHERE tbl IN (${SKIP.map((t) => `'${t}'`).join(', ')})`;
const DROP_BAD_RUNS = "DELETE FROM backup_runs WHERE state IN ('started', 'failed', 'too_big') AND started < ?1";
// (Q6)
const SIZE_AFTER = 'UPDATE backup_runs SET took_ms = ?2, size = ?3 WHERE run = ?1';

// The day's run on BACKUP, if the rule starts one: {run, day, marks} or null.
export async function startRun(db, now) {
  const day = istDay(now);
  const sunday = new Date(day * DAY).getUTCDay() === 0;
  const [started, marks] = await db.batch([
    db.prepare(START).bind(dateOf(day), now, sunday ? 1 : 0, dateOf(day - 7)),
    db.prepare(MARKS),
  ]);
  const run = started.results[0]?.run ?? null;
  if (run === null) return null;
  return { run, day: dateOf(day), marks: Object.fromEntries(marks.results.map((m) => [m.tbl, { hi: m.hi, last: m.last }])) };
}

// What a run copies, from sqlite_master's rows: the tables to copy (money first, then the rest in
// the order they were made) with their kind and CREATE sql, the tables left out, the schema of the
// copied tables and their indexes, and which migrations tables there are.
export function planOf(master) {
  const tables = master.filter((r) => r.type === 'table');
  const copied = tables.filter((r) => kindOf(r.name) !== 'skip');
  const money = MONEY.map((n) => copied.find((r) => r.name === n)).filter(Boolean);
  const rest = copied.filter((r) => !MONEY.includes(r.name));
  const names = new Set(copied.map((r) => r.name));
  return {
    tables: [...money, ...rest].map((r) => ({ name: r.name, kind: kindOf(r.name), sql: r.sql })),
    skipped: tables.map((r) => r.name).filter((n) => SKIP.includes(n)),
    schema: master.filter((r) => names.has(r.tbl) && r.sql).map((r) => [r.type, r.name, r.sql]),
    migrations: tables.some((r) => r.name === 'd1_migrations'),
    migrationsPay: tables.some((r) => r.name === 'd1_migrations_pay'),
  };
}

// The rows of one table a run copies (past `after`), as rowid ranges [lo, hi] from Q3b's bounds
// (the rowid of every step-th row), the first from right after `after`, the last to Q3's highest
// rowid; then [highest, null]: the rows added after Q3 (all rows past `after` when Q3 saw none). A cut
// table: at most `parts` ranges and nothing after them (its other rows wait for the next night).
export function rangesOf(bounds, size, after, parts = null) {
  const out = [];
  if (size.n > 0) {
    const starts = [after + 1, ...bounds.slice(1)];
    starts.forEach((lo, k) => out.push([lo, k + 1 < starts.length ? starts[k + 1] - 1 : size.hi]));
  }
  if (parts !== null) return out.slice(0, parts);
  out.push([size.n > 0 ? size.hi : after, null]);
  return out;
}

export const stepOf = (longest) => Math.max(1, Math.min(STEP_MAX, Math.floor(PART_BYTES / Math.max(1, longest))));
const num = (n) => n.toLocaleString('en-US');

// What one table needs of a run: its JSON's bytes and Q4's statements (its parts and the last one).
const needOf = (s) => ({ bytes: s.bytes + s.n + 2, parts: Math.ceil(s.n / s.step) + 1 });
const sumOf = (needs) => needs.reduce((a, x) => ({ bytes: a.bytes + x.bytes, parts: a.parts + x.parts }), { bytes: 0, parts: 0 });

// What a run copies of each table (SIZE above: who gets the bytes first): {copy, skippedSize}.
//   copy         the tables in their order, each with `where` when only the rooms under way are
//                copied, or `cut` {bytes, parts} when an APPEND table's rows do not all fit
//   skippedSize  the tables it leaves out, or copies only the rooms under way of
// sizes: Q3's {n, bytes, longest} and the step per table; underWay: the same of the ROOMS' rows of the
// rooms under way.
export function fitOf(tables, sizes, underWay = {}, max = BACKUP_MAX_BYTES) {
  const how = {};
  const left = { bytes: max, parts: PARTS_MAX };
  const move = (n, k) => {
    left.bytes += k * n.bytes;
    left.parts += k * n.parts;
  };
  const fits = (n) => n.bytes <= left.bytes && n.parts <= left.parts;
  const take = (t) => {
    const need = needOf(sizes[t.name]);
    if (sizes[t.name].longest > ROW_MAX || !fits(need)) {
      // (an APPEND table: its oldest new rows that fit, all that is left for them)
      if (t.kind !== 'append') return;
      how[t.name] = { cut: { ...left } };
      move(left, -1);
      return;
    }
    how[t.name] = {};
    move(need, -1);
  };
  const isRoom = (t) => ROOMS.includes(t.name);
  const core = tables.filter((t) => CORE.includes(t.name));
  const rooms = tables.filter(isRoom);
  const others = tables.filter((t) => !core.includes(t) && !isRoom(t));
  others.sort((a, b) => (a.kind === 'append') - (b.kind === 'append')); // (one that can be cut takes all that is left)

  core.filter((t) => t.kind === 'full').forEach(take);
  const held = sumOf(rooms.map((t) => needOf(underWay[t.name])));
  const holds = rooms.every((t) => underWay[t.name].longest <= ROW_MAX) && fits(held);
  if (holds) move(held, -1);
  const want = sumOf(others.map((t) => needOf(sizes[t.name])));
  const keep = { bytes: Math.min(want.bytes, Math.floor(left.bytes / 4)), parts: Math.min(want.parts, Math.floor(left.parts / 4)) };
  move(keep, -1);
  core.filter((t) => t.kind === 'append').forEach(take);
  move(keep, 1);
  others.forEach(take);
  if (holds) move(held, 1);
  if (rooms.every((t) => sizes[t.name].longest <= ROW_MAX) && fits(sumOf(rooms.map((t) => needOf(sizes[t.name]))))) rooms.forEach(take);
  // (a room table that loses no row by it is whole all the same)
  else if (holds) for (const t of rooms) how[t.name] = underWay[t.name].n < sizes[t.name].n ? { where: UNDER_WAY } : {};
  return {
    copy: tables.filter((t) => how[t.name]).map((t) => ({ ...t, ...how[t.name] })),
    skippedSize: tables.filter((t) => !how[t.name] || how[t.name].where).map((t) => t.name),
  };
}

// A batch of none is no query.
const batchOf = (db, list) => (list.length ? db.batch(list) : Promise.resolve([]));

// An error as the run keeps it: its message only (never a row of data), at most 300 characters.
const errorOf = (e) => String(e && e.message ? e.message : e).slice(0, 300);

// The pruning, in the batch that ends a run.
const pruning = (db, now) => [
  db.prepare(DROP_OLD_FULL).bind(dateOf(istDay(now) - KEEP_DAYS)),
  db.prepare(DROP_SKIPPED),
  db.prepare(DROP_BAD_RUNS).bind(now - KEEP_BAD_DAYS * DAY),
];

// The backup part of the cron: a run when the rule says so. Answers what happened (for the log).
export async function backup(env, now, max = BACKUP_MAX_BYTES) {
  if (!env.DB || !env.BACKUP) return { due: false, why: `the D1 binding ${env.DB ? 'BACKUP' : 'DB'} is missing` };
  const t0 = Date.now();
  const started = await startRun(env.BACKUP, now);
  if (!started) return { due: false };
  const { run, marks } = started;
  let schemaV = '';
  let manifest = {};
  try {
    const DB = env.DB;
    // Q1, Q2: the schema, the columns, the migrations
    const plan = planOf((await DB.prepare(SCHEMA).all()).results);
    if (!plan.tables.some((t) => t.name === 'accounts')) throw new Error('the money database has no accounts table: is DB bound to wolf-arena?');
    const migTables = [plan.migrations && 'd1_migrations', plan.migrationsPay && 'd1_migrations_pay'].filter(Boolean);
    const got = await DB.batch([...plan.tables.map((t) => DB.prepare(COLUMNS(t.name))), ...migTables.map((t) => DB.prepare(MIGRATIONS(t)))]);
    const cols = Object.fromEntries(plan.tables.map((t, i) => [t.name, got[i].results.map((c) => c.name)]));
    const migs = got.slice(plan.tables.length).map((r) => r.results.map((x) => x.name));
    const migrations = plan.migrations ? migs.shift() : [];
    const migrationsPay = plan.migrationsPay ? migs.shift() : [];
    schemaV = [migrations.at(-1) ?? '', migrationsPay.at(-1) ?? ''].join(' ').trim();
    manifest = { tables: {}, skipped: plan.skipped, skipped_size: [], behind: {}, migrations, migrations_pay: migrationsPay, schema: plan.schema };

    // Q3: what each table holds to copy: the rows past `after` (an APPEND table's mark when the row
    // there is still the one copied, else every row: a new base); of the ROOMS the same for the rooms
    // under way
    const NONE = Number.MIN_SAFE_INTEGER;
    const rooms = plan.tables.filter((t) => ROOMS.includes(t.name));
    const sized = await DB.batch([
      ...plan.tables.map((t) => {
        const m = t.kind === 'append' ? marks[t.name] : undefined;
        return DB.prepare(SIZE(t.name, cols[t.name])).bind(m ? m.hi : NONE, m ? m.last : null, NONE);
      }),
      ...rooms.map((t) => DB.prepare(SIZE(t.name, cols[t.name], UNDER_WAY)).bind(NONE, null, NONE)),
    ]);
    const sizeOf = ({ results: [r] }) =>
      ({ n: Number(r.n), hi: r.hi, bytes: Number(r.bytes), longest: Number(r.longest), step: stepOf(Number(r.longest)) });
    const after = Object.fromEntries(plan.tables.map((t, i) => [t.name, Number(sized[i].results[0].after)]));
    const sizes = Object.fromEntries(plan.tables.map((t, i) => [t.name, sizeOf(sized[i])]));
    const underWay = Object.fromEntries(rooms.map((t, i) => [t.name, sizeOf(sized[plan.tables.length + i])]));
    const { copy, skippedSize } = fitOf(plan.tables, sizes, underWay, max);
    for (const t of copy) t.size = t.where ? underWay[t.name] : sizes[t.name];

    // Q3a: of an APPEND table that does not fit, its oldest new rows that do
    const cuts = copy.filter((t) => t.cut);
    const cut = await batchOf(DB, cuts.map((t) => DB.prepare(CUT(t.name, cols[t.name])).bind(after[t.name], t.cut.bytes - 2, ROW_MAX)));
    cuts.forEach((t, i) => (t.size = sizeOf(cut[i])));

    // Q3b: the parts' bounds of every table with rows
    const full = copy.filter((t) => t.size.n > 0);
    const bounded = await batchOf(DB, full.map((t) => DB.prepare(BOUNDS(t.name, t.where)).bind(after[t.name], t.size.step, t.size.hi)));
    const bounds = Object.fromEntries(full.map((t, i) => [t.name, bounded[i].results.map((r) => r.id)]));

    // Q4: every part in one read transaction
    const asks = [];
    for (const t of copy) {
      const { step } = t.size;
      const ranges = rangesOf(bounds[t.name] ?? [], t.size, after[t.name], t.cut ? t.cut.parts : null);
      for (const [lo, hi] of ranges) {
        asks.push({ t, step, tail: hi === null, st: DB.prepare(PART(t.name, cols[t.name], hi === null, t.where)).bind(lo, hi ?? step) });
      }
      // (where the copy of an APPEND table ends)
      t.end = t.cut ? (ranges.at(-1)?.[1] ?? after[t.name]) : Number.MAX_SAFE_INTEGER;
    }
    const lasts = copy.filter((t) => t.kind === 'append');
    const read = await batchOf(DB, [...asks.map((a) => a.st), ...lasts.map((t) => DB.prepare(LAST(t.name, cols[t.name])).bind(t.end))]);

    // Q5: the parts, the marks, the run's end, the pruning
    const db = env.BACKUP;
    const puts = [];
    let rows = 0;
    let bytes = 0;
    for (const t of copy) {
      const from = after[t.name] === NONE ? 0 : after[t.name];
      manifest.tables[t.name] = {
        kind: t.kind, cols: cols[t.name], rows: 0, bytes: 0,
        ...(t.kind === 'append' ? { from, to: from } : {}),
        ...(t.where ? { only: 'under way' } : {}),
      };
    }
    asks.forEach((a, i) => {
      const r = read[i].results[0];
      const n = Number(r.rows);
      if (a.tail && n >= a.step) throw new Error(`${a.t.name} grew by ${num(a.step)} or more rows during the run`);
      if (n === 0) return;
      const { name, kind } = a.t;
      const entry = manifest.tables[name];
      entry.rows += n;
      entry.bytes += r.data.length;
      if (kind === 'append') entry.to = Math.max(entry.to, r.hi);
      rows += n;
      bytes += r.data.length;
      puts.push(db.prepare(PUT_PART).bind(run, puts.length + 1, name, kind, r.lo, n, r.data));
    });
    manifest.skipped_size = skippedSize;
    const markPuts = lasts.map((t, i) => {
      const { to } = manifest.tables[t.name];
      const { id, j, rest } = read[asks.length + i].results[0];
      if (id !== null && id !== to) throw new Error(`the last row of ${t.name} is rowid ${id}, the copy ends at ${to}`);
      if (Number(rest) > 0) manifest.behind[t.name] = Number(rest);
      return db.prepare(PUT_MARK).bind(t.name, to, j ?? '');
    });
    const state = skippedSize.length || Object.keys(manifest.behind).length ? 'partial' : 'ok';
    const done = await db.batch([
      ...puts,
      ...markPuts,
      db.prepare(END).bind(run, state, copy.length, rows, bytes, schemaV, Date.now() - t0, '', JSON.stringify(manifest)),
      ...pruning(db, now),
    ]);
    // Q6: took_ms with the last write, and the backup database's size after it
    const size = Number(done.at(-1)?.meta?.size_after ?? 0);
    await db.prepare(SIZE_AFTER).bind(run, Date.now() - t0, size).run();
    return { due: true, run, state, rows, bytes, skipped_size: skippedSize, behind: manifest.behind };
  } catch (e) {
    const error = errorOf(e);
    try {
      const db = env.BACKUP;
      await db.batch([
        db.prepare(END).bind(run, 'failed', 0, 0, 0, schemaV, Date.now() - t0, error, JSON.stringify({ ...manifest, tables: {}, behind: {} })),
        ...pruning(db, now),
      ]);
    } catch {
      // (the run stays 'started': HOME shows the newest run as not finished)
    }
    return { due: true, run, state: 'failed', error };
  }
}
