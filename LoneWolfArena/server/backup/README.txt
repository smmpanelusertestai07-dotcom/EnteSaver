WOLF ARENA WEEKLY BACKUP (wa-backup)
====================================
A copy of the game's money database (D1 wolf-arena) once a week, inside our own Cloudflare account,
in a D1 database of its own (wolf-arena-backup), with a tool that turns a copy back into a database
(RESTORE DRILL) and one that seals a copy for a place outside that account (THE COPY OUTSIDE). The
money database is only ever read: every statement wa-backup sends it is a SELECT (the tests send it
through a proxy that refuses anything else). The same Worker's cron also deletes old crash reports
from wa-diag's database (RETENTION in ../diag/README.txt).

D1 Time Travel already lets Cloudflare rewind the live database to any minute of the last 7 days
(30 on Workers Paid), but only in place: it overwrites. This backup is older history, kept apart.

FILES
  wrangler.toml                the Worker (no route, no workers.dev address), its cron and its three
                               databases: DB (the money database, read only), BACKUP (the copies),
                               DIAG (wa-diag's, deletes only)
  src/index.js                 the handlers: fetch 404; scheduled: the backup, then the prune
  src/snapshot.js              when a run starts, what it copies, the run itself
  src/restore.js               a run back into SQL for a new database (RESTORE DRILL)
  tools/restore.mjs            the drill's tool: run.json and schema.json in, restore.sql out
  tools/outside.mjs            keys, seal, open: a copy that only the owner's private key opens (THE
                               COPY OUTSIDE). Its head says how the file is made
  src/prune.js                 the crash database's retention
  migrations/0001_backup.sql   backup_runs, backup_parts, backup_marks
  test/                        node --test (npm test in server/ runs them); after_copy.test.mjs is the
                               drill's steps 6 and 7 with the game's own code, outside.test.mjs the way
                               from the money database through a sealed copy to a restored one

WHEN
  The cron runs every night at 21:23 UTC (02:53 IST, quiet hours, off the busy :00). A run starts
  when it is Sunday in IST, when no good run ('ok' or 'partial') is newer than 7 days, or when the
  newest good run could not copy a growing table to its end (SIZE: every night until it is whole),
  and never twice on one IST day: a run that failed, or was killed while 'started', is tried again
  the next night when the rule says so. The run row is written 'started' before anything is read, so
  a run killed on the way stays visible.

WHAT IS COPIED (src/snapshot.js; a test fails on any table of server/migrations or
server/pay/migrations that is in no list, or in two)
  SKIP    match_results (anti-cheat evidence, not money; rows up to 256 KB), ip_days (keyed IP counts
          of 2 days), admin_users, admin_sessions, admin_fails, admin_locks (the admin log-ins: made
          again with ../admin/tools/make_admin.mjs), reports, report_checks, report_days (REPORT A
          PLAYER, kept 90 days at most, a report's words and lines too: no copy keeps them longer, and
          they never crowd a run's bytes; the bans, player_bans and match_actions, are copied), and
          SQLite's, D1's and Cloudflare's own tables (sqlite_*, d1_*, _cf_*); net_stats (wa-match's
          round-trip counts by data centre) and search_slots (how many searched for a match: both no
          player, no money); restores (the phones' encrypted reinstall copies: DELETE MY DATA deletes
          a player's, so no backup keeps it; the phones send them again by themselves) and phones
          (which accounts a phone has had: DELETE MY DATA deletes them too);
          support_tickets, support_msgs, support_days (SUPPORT: a ticket goes 90 days after it was
          closed, and with its account). The two migrations tables (d1_migrations, and wa-pay's
          d1_migrations_pay) go into the run's manifest instead.
          What an older run holds of a SKIP table (the first version copied restores) goes with the
          next run, and a restore of that run leaves it out.
  APPEND  ledger, admin_log, pay_events, gifts, gift_backs: tables whose rows are only ever
          inserted (a test reads every statement of server/ and fails on an UPDATE, DELETE,
          REPLACE or upsert of them). Copied as increments: each run only the rows past the mark
          (the highest rowid a good run copied, and that row as it was). When the row at the mark
          is gone or not the same any more (another database behind DB, one restored from an
          older run, a column added), the run copies that table from its first row: a new base.
  FULL    every other table, a table no list knows yet too: copied whole every run.
  The money tables first: accounts, withdrawals, pay_orders, ledger, config, gifts, gift_backs,
  pay_events, challenges, entries, match_paid, match_seats.
  A new table in a migration (of this lane's or any other) fails the list test until it is put in a
  list: decide SKIP, APPEND (only when nothing ever changes its rows) or FULL.

HOW A RUN COPIES (src/snapshot.js has every query)
  All the rows a run copies are read in ONE batch of the money database, so in one read transaction:
  a consistent copy. SQLite builds each part's JSON ([[c1, ..., ck], ...] in rowid order); the Worker
  hands the strings on to wolf-arena-backup without parsing them. A part holds `step` rows of one
  table, step = floor(PART_BYTES / the table's longest row as JSON), 1 to STEP_MAX. Then ONE batch of
  wolf-arena-backup writes the parts, the APPEND marks, the run row 'ok' or 'partial' with its
  manifest, and the pruning (a run that fails prunes too): the FULL parts of runs KEEP_DAYS old or
  older, each once a newer run has its table whole, so the newest whole copy of a table never goes
  (APPEND parts and good run rows are kept: a restore needs every increment), and the rows of runs
  that failed or were killed, after KEEP_BAD_DAYS. A run is 8 queries (5 on wolf-arena, 3 on
  wolf-arena-backup; one more when a growing table does not fit) of the 50 one invocation may make.
  Rows added while a run reads are in the copy when fewer than `step`; more fail the run (the next
  night tries again).

SIZE (public constants of src/snapshot.js)
    BACKUP_MAX_BYTES  1000000  JSON bytes one run copies at most
    PART_BYTES         900000  a part at most (D1: a value at most 2,000,000 bytes)
    ROW_MAX           1900000  a row's JSON longer than this cannot be copied
    STEP_MAX             5000  rows in one part at most
    PARTS_MAX             250  parts of one run at most (one long row among short ones: small steps)
    KEEP_DAYS              56  days a run keeps its FULL parts (8 weeks)
    KEEP_BAD_DAYS          30  days a failed or killed run is kept
  Every byte a run copies passes through the Worker inside its CPU time (Free: 10 ms for a cron
  invocation; going over ends the whole invocation). Measured locally: about 5 ms of CPU per MB
  moved, so about 2 MB fit; BACKUP_MAX_BYTES is half of that. Each run row keeps its bytes and its
  took_ms, and HOME shows them for the live runs.
  A run never gives up for its size. What does not fit is left out and named, the rest is kept, the
  run is 'partial' and HOME says in red what is missing. Who gets the bytes first:
    1  accounts, withdrawals, pay_orders (each whole, or left out and named)
    2  the rooms UNDER WAY (open or started) with their entries and seats: they hold players' fees
    3  the ledger; a quarter of what is left stays free for 4 when it needs it
    4  every other table
    5  the finished rooms (challenges, entries, match_paid, match_seats): all of them or none. They
       are the biggest history: nothing ever deletes a room
  A growing (APPEND) table is not left out: its oldest new rows that fit are copied and the next
  nights go on from there, so a ledger of any length is whole after some nights.
  How far that reaches (rows measured: an account about 700 bytes, a ledger row 90, an order 290, a
  room of 1v1 with its two entries 650): about 1,000 accounts with a busy week. From about 1,400
  accounts on, accounts alone is over the limit and is left out: a copy without it gives nobody his
  coins back. HOME is red then; Workers Paid lets the CPU limit go up (limits.cpu_ms in
  wrangler.toml) and BACKUP_MAX_BYTES with it. The owner decides, better before it is red. THE COPY
  OUTSIDE with --live has no such limit: it holds every account.
  ('too_big' is a state of the first version's runs, which kept nothing in such a case.)

MANIFEST (backup_runs.manifest, JSON)
  tables          {"<name>": {"kind": "full" | "append", "cols": [...], "rows": n, "bytes": n,
                  "from": rowid, "to": rowid}} in the order of the parts (money first). from and to
                  only for APPEND tables: this run's parts hold the rows past `from` up to `to`;
                  from 0 is a new base (every row). "only": "under way": the finished rooms are not
                  in it (SIZE)
  skipped         the SKIP tables the money database has
  skipped_size    the tables left out for size, or without their finished rooms ('partial')
  behind          {"<name>": rows}: the APPEND tables this run could not copy to their end, and how
                  many rows were still to go ('partial'; the next night goes on)
  migrations      d1_migrations' names in order (the money database's schema); migrations_pay:
                  d1_migrations_pay's (wa-pay's pay_events)
  schema          [[type, name, sql], ...]: the CREATE sql of every copied table and of its indexes

RESTORE DRILL (into a NEW database, never into wolf-arena; the owner, or Claude only on his go;
from server/backup; N is the run: HOME's LAST BACKUP, or SELECT run, day, state FROM backup_runs)
  For "undo the last hours" D1 Time Travel is the tool (npx wrangler d1 time-travel restore
  wolf-arena --timestamp=...: in place, within 7 days on Free, 30 on Paid). This drill is for older
  history, or a second copy to compare with, and leaves wolf-arena alone.
  1. npx wrangler d1 create wolf-arena-restore-<date>
  2. The schema of run N on it: server/migrations up to the manifest's last "migrations" entry, then
     server/pay/migrations up to its last "migrations_pay" entry (pay_events lives in the money
     database with its own migrations table). From a checkout whose migrations folders end there:
       server/:     a copy of wrangler.toml next to it whose d1 block names the new database
                    (database_name, database_id), then
                    npx wrangler d1 migrations apply wolf-arena-restore-<date> --remote -c <that copy>
       server/pay/: the same with a copy of pay/wrangler.toml next to it (it keeps
                    migrations_table "d1_migrations_pay")
     (delete the copies afterwards: they are not for git)
  3. The run and the new database's schema, then the SQL:
       npx wrangler d1 execute wolf-arena-backup --remote --json --command "SELECT run, started, state, manifest FROM backup_runs WHERE run <= <N> AND state IN ('ok', 'partial') ORDER BY run; SELECT run, part, tbl, kind, lo, rows, data FROM backup_parts WHERE run = <N> OR (run < <N> AND kind = 'append') ORDER BY run, part" > run.json
       npx wrangler d1 execute wolf-arena-restore-<date> --remote --json --command "SELECT type, name, tbl_name, sql FROM sqlite_master" > schema.json
       node tools/restore.mjs run.json schema.json restore.sql <N>
     It writes nothing when the new database's schema (every copied table and index) is not the
     run's, or when run.json lacks rows of the run (an APPEND table needs every good run from its
     last base: the SELECT above takes them all). It prints THE COPY'S TIME (step 6 needs it), the
     rows per table, and for a 'partial' run what is NOT IN it, with the newest run that has that
     table whole. Read those lines first: a run without accounts is not one to restore, one without
     the finished rooms is.
     wrangler keeps a log of all it prints, the rows too (.wrangler/logs, in the home folder or its
     .config): with WRANGLER_WRITE_LOGS=false set it writes none.
  4. npx wrangler d1 execute wolf-arena-restore-<date> --remote --file=restore.sql
  5. npx wrangler d1 execute wolf-arena-restore-<date> --remote --command "$(cat restore.check.sql)"
     One query a table (D1 takes no compound SELECT of more than 5 terms), each with a result: no
     row in any of them means every table has the rows of run N; a row names a table that has not.
  6. WHAT HAPPENED AFTER THE COPY'S TIME is not in the new database: a payout sent since then waits
     there as if nobody had paid it (PAID once more is the money sent twice), and COINS bought since
     then are gone. Only a person can enter it, BEFORE wa-api uses the new database: its cron starts
     on it within 5 minutes and gives the DIAMONDS of every request older than 3 days back while
     WITHDRAW_AUTO_RETURN is on, the paid ones too. (test/after_copy.test.mjs goes through a to d.)
     a. While the old database still answers, in the panel: SETTINGS, MAINTENANCE on, so that nothing
        more is bought, played for or asked. Then note what came after the copy's time: WITHDRAWALS
        that are PAID, COIN ORDERS that are PAID (order, player, COINS), the AUDIT LOG. The bank's
        list of UPI payments and TranzUPI's dashboard have the last word on both, and are all there
        is when the old database does not answer.
     b. wa-admin alone gets the new database: its id in the DB block of ../admin/wrangler.toml, then
        npx wrangler deploy there. Your log-in is made again (../admin/tools/make_admin.mjs, its SQL
        on wolf-arena-restore-<date>). From now on the panel shows the new database: MAINTENANCE on
        here too (its settings are those of the copy's day).
     c. Every payout the bank sent after the copy's time: its request is in WITHDRAWALS, WAITING: PAID,
        with the bank's UTR as the note. It is not there when it was asked for after the copy: PLAYERS,
        MINUS its DIAMONDS, the UTR in the reason.
     d. Every payment in TranzUPI's dashboard after the copy's time: when its order is in COIN ORDERS,
        leave it: once wa-api runs it asks TranzUPI again and adds the COINS by itself (or CREDIT THIS
        ORDER, where the panel offers it), and an ADD would give them twice. When it is not there:
        PLAYERS, ADD its COINS, the order's number in the reason. (An ADD is no purchase: the
        player's BOUGHT total stays without it. The panel's daily limit of added COINS counts it.)
     e. From the AUDIT LOG of the old one: whoever was deleted after the copy is back in it, so DELETE
        him again; BLOCK and the settings changed since then too.
     A player who came after the copy is not there until his game has started once more on the new
     database (after step 7, still in MAINTENANCE): his lines of c and d wait until then.
  7. Only then, and only on the owner's word:
     a. The paid rooms that were under way at the copy's time (ROOMS, RUNNING). In the copy the last
        sign of life of every phone is as old as the copy, so wa-api would decide such a room by the
        reports it had at that moment. With this its first cron run gives every fee of the room back
        (a room all of whose players had reported is decided as they said):
          npx wrangler d1 execute wolf-arena-restore-<date> --remote --command "UPDATE entries SET beat = (unixepoch() + 600) * 1000 WHERE st = 'in' AND vote IS NULL AND tid IN (SELECT tid FROM challenges WHERE state = 'started')"
        It holds for 10 minutes and the cron comes within 5 of wa-api's deploy: so right before b, and
        once more when b took longer. (For a few rooms, FORCE REFUND on each in the panel does it too.)
     b. Every other Worker that has the money database gets the new one's id in the DB block of its
        wrangler.toml and is deployed again, as many of them as are live: wa-api, wa-pay, wa-match,
        wa-relay, wa-dl, wa-site (../SITE.txt DEPLOY), wa-watch (../watch) and wa-backup (one that is
        forgotten goes on with the old one).
     c. A look at ROOMS, WITHDRAWALS and COIN ORDERS some minutes later, then MAINTENANCE off.
     wa-backup notices the other database by itself: its marks' rows are not there any more, so its
     next run copies the APPEND tables whole once.
  Not in a copy (SKIP): match_results, ip_days, net_stats, search_slots, the phones' reinstall copies
  (they come back by themselves), which accounts a phone has had (table phones: from then on each
  phone's account of now), the admin log-ins (make them again with
  ../admin/tools/make_admin.mjs), REPORT A PLAYER's reports, checks and day counters (the restored
  game has no report: MY REPORTS is empty, the REPORTS page shows only the bans) and SUPPORT's tickets
  (the page is empty; an open question has to be asked again). AUTOINCREMENT tables
  (pay_events, match_actions, player_bans) go on from their highest restored id; reports start again
  at id 1 (an automatic ban whose key an old one has is held for the owner: ../src/reports.js
  ACTION_SQL).

THE COPY OUTSIDE (tools/outside.mjs; by hand, by whoever runs the servers; from server/backup)
  The weekly copies lie in the same Cloudflare account as the money database: who loses the account loses
  both. So one more copy goes to places that have nothing to do with this account, sealed: the owner's
  private key opens it, and nothing else does. Without that key the file shows its size and its date.
  seal needs npm ci in server/ and npx wrangler login; keys and open need this repository and Node 22, and
  no network. (Node says that SQLite is experimental: no harm.)
  ONCE, into a folder outside the repository:
       node tools/outside.mjs keys <folder>
     outside.private.txt   opens every copy. The OWNER keeps it, in two places: his password manager, and
                           on paper or a stick in a drawer (its line that begins with private is enough).
                           Nobody else has it, and it is never in a repository, a mail or a chat. When it
                           is lost no copy opens any more: then at once a new pair and a new copy.
     outside.public.txt    only seals. It stays with whoever makes the copies. It is no secret, but it is
                           not published either: who has it can seal a file of his own. (So every copy
                           has a CHECKSUM, and the private notes have it.)
     Then one round to see that it works: seal, open, every line says "as sealed". Only after that the
     private key goes away from this computer.
  WHEN    Every Sunday, once HOME shows the new LAST BACKUP:
       node tools/outside.mjs seal outside.public.txt <folder>
     It takes the newest finished weekly copy. With --live it takes the tables as they are at that
     moment instead, in one read:
       node tools/outside.mjs seal outside.public.txt <folder> --live
     That one every evening while the game is new, right before the migrations of an update, and whenever
     the weekly copy could not hold accounts, withdrawals, pay_orders and ledger (SIZE; seal does not
     take such a one by itself). Both only read: the game goes on. No row is written to this computer's
     disk. (Up to now it has only run on the tests' databases: the first time on the live ones at a quiet
     hour, and with a look at what it prints.)
  WHO KEEPS WHAT
     the private key       the owner alone, in two places
     the public key        whoever makes the copies
     the sealed files      two places, none of them at Cloudflare: the owner's own disk, and the storage
                           of another company
     each CHECKSUM         the private notes, beside the date
     the secrets           the owner's password manager. No copy has them, and Cloudflare never shows
                           one again. REC_KEY has to be the same one again (../README.txt SECRETS)
     A copy that is 8 weeks old goes, in both places (seal names those in its folder): the Privacy page
     says that a safety copy holds what a player had deleted for 8 weeks at most.
  Once a month the owner opens the newest one, without a folder: then it only looks, and writes nothing.
  EVERYTHING BACK, when the account or its databases are gone
    1. The newest file and the private key, on a computer with this repository:
       node tools/outside.mjs open <file> outside.private.txt <folder>
       It compares every table's rows and all COINS with what was sealed, and writes run.json. Its
       CHECKSUM is the one in the private notes, else it is not our file.
    2. The account, and its databases made new, with their ids in the wrangler.toml files: ../README.txt
       DEPLOY 1, wolf-arena-backup as in 1 and 2 of DEPLOY below.
    3. RESTORE DRILL, its steps 2 to 5. In a new account the database it fills is wolf-arena itself,
       still empty, so its wrangler.toml files are used as they are. open has printed how far the
       migrations of step 2 go, and the last line of step 3: this run.json is the run, and only
       schema.json is asked for.
    4. Its step 6: what came after the copy's time, entered by hand with MAINTENANCE on. The old
       database cannot be asked any more: the bank's list and TranzUPI's dashboard are all there is.
    5. Its step 7. b is every Worker made anew there, with its secrets (../README.txt DEPLOY). With
       another REC_KEY than before nobody's keyed recovery code is found any more.
    6. The addresses that end in workers.dev are gone with the account, and the games have them inside:
       only a domain of our own, kept at another company, can be pointed at the new servers. Without one
       every player needs a new version of the game.
    7. run.json and restore.sql deleted: every player's rows stand in them in plain text.

DEPLOY (only on the owner's go; from server/backup; needs a Cloudflare login: npx wrangler login)
  1. npx wrangler d1 create wolf-arena-backup
     and put the printed database_id into wrangler.toml here (binding BACKUP).
  2. npx wrangler d1 migrations apply wolf-arena-backup --remote
     (never "d1 migrations apply wolf-arena" here: the DB block's migrations_dir names a folder that
     does not exist, so such a command stops at once instead of migrating the money database)
  3. wa-diag's database_id (../diag/README.txt DEPLOY) into the DIAG block here.
  4. npx wrangler deploy
     The cron starts with it: the first copy that night (no good run yet), then every Sunday.
  5. wa-admin: the same ids in the DIAG and BACKUP blocks of ../admin/wrangler.toml, then deploy
     wa-admin (HOME shows LAST BACKUP and NEW CRASHES; CRASHES lists the reports). Until then nobody
     sees a failed copy: SELECT run, day, state, error FROM backup_runs ORDER BY run DESC LIMIT 5
     every Monday (npx wrangler d1 execute wolf-arena-backup --remote --command "...").
  Done on 21 Dec 2026: 1 to 4 (the ids are in the files). A later version of the Worker is step 4 alone:
  the database keeps its copies.
  Rollback: npx wrangler rollback <the version of before: npx wrangler deployments list; the last one is
  what runs now>, or delete the Worker; the database wolf-arena-backup can simply be
  deleted too. Nothing here changes the money database or its schema.
