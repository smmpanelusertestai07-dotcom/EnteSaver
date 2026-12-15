WOLF ARENA WEEKLY BACKUP (wa-backup)
====================================
A copy of the game's money database (D1 wolf-arena) once a week, inside our own Cloudflare account,
in a D1 database of its own (wolf-arena-backup), with a tool that turns a copy back into a database
(RESTORE DRILL). The money database is only ever read: every statement wa-backup sends it is a
SELECT (the tests send it through a proxy that refuses anything else). The same Worker's cron also
deletes old crash reports from wa-diag's database (RETENTION in ../diag/README.txt).

D1 Time Travel already lets Cloudflare rewind the live database to any minute of the last 7 days
(30 on Workers Paid), but only in place: it overwrites. This backup is older history, kept apart.

FILES
  wrangler.toml                the Worker (no route, no workers.dev address), its cron and its three
                               databases: DB (the money database, read only), BACKUP (the copies),
                               DIAG (wa-diag's, deletes only)
  src/index.js                 the handlers: fetch 404; scheduled: the backup, then the prune
  src/snapshot.js              when a run starts, what it copies, the run itself
  src/prune.js                 the crash database's retention
  migrations/0001_backup.sql   backup_runs, backup_parts, backup_marks
  test/                        node --test (npm test in server/ runs them)

WHEN
  The cron runs every night at 21:23 UTC (02:53 IST, quiet hours, off the busy :00). A run starts
  when it is Sunday in IST, or when no good run ('ok' or 'partial') is newer than 7 days, and never
  twice on one IST day: a run that failed, or was killed while 'started', is tried again the next
  night when the rule says so. The run row is written 'started' before anything is read, so a run
  killed on the way stays visible.

WHAT IS COPIED (src/snapshot.js; a test fails on any table of server/migrations or
server/pay/migrations that is in no list, or in two)
  SKIP    match_results (anti-cheat evidence, not money; rows up to 256 KB), ip_days (keyed IP counts
          of 2 days), admin_users, admin_sessions, admin_fails, admin_locks (the admin log-ins: made
          again with ../admin/tools/make_admin.mjs), and SQLite's, D1's and Cloudflare's own tables
          (sqlite_*, d1_*, _cf_*). The two migrations tables (d1_migrations, and wa-pay's
          d1_migrations_pay) go into the run's manifest instead.
  APPEND  ledger, admin_log, pay_events, gifts: tables whose rows are only ever inserted (a test
          reads every statement of server/ and fails on an UPDATE, DELETE, REPLACE or upsert of
          them). Copied as increments: each run only the rows past the last good run's.
  FULL    every other table, a table no list knows yet too: copied whole every run.
  The money tables first: accounts, ledger, challenges, entries, pay_orders, withdrawals,
  pay_events, gifts, restores, config, match_paid, match_seats.
  A new table in a migration (of this lane's or any other) fails the list test until it is put in a
  list: decide SKIP, APPEND (only when nothing ever changes its rows) or FULL.

DEPLOY (only on the owner's go; from server/backup; needs a Cloudflare login: npx wrangler login)
  1. npx wrangler d1 create wolf-arena-backup
     and put the printed database_id into wrangler.toml here (binding BACKUP).
  2. npx wrangler d1 migrations apply wolf-arena-backup --remote
     (never "d1 migrations apply wolf-arena" here: the DB block's migrations_dir names a folder that
     does not exist, so such a command stops at once instead of migrating the money database)
  3. wa-diag's database_id (../diag/README.txt DEPLOY) into the DIAG block here.
  4. npx wrangler deploy
     The cron starts with it: the first copy that night (no good run yet), then every Sunday.
  5. wa-admin: uncomment the DIAG and BACKUP blocks of ../admin/wrangler.toml with the real ids,
     then deploy wa-admin (HOME shows LAST BACKUP and NEW CRASHES; CRASHES lists the reports).
  Rollback: npx wrangler rollback, or delete the Worker; the database wolf-arena-backup can simply be
  deleted too. Nothing here changes the money database or its schema.
