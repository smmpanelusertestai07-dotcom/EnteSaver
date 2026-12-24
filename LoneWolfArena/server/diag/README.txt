WOLF ARENA CRASH REPORTS (wa-diag)
==================================
The game's own crash server. When the Unity game crashes, freezes or is closed by the phone in the
middle of play, it sends a report of its own making (no SDK, nobody else's service) to POST /v1/diag
the next time it starts. wa-diag checks it, scrubs it again and keeps it, under hard daily caps, on a
D1 database of its own (wa-diag). It has no binding to the game's money database (wolf-arena). The
admin panel's CRASHES page reads it; wa-backup's daily cron deletes what is past its time
(RETENTION). Godot builds never call it.

FILES
  wrangler.toml                the Worker wa-diag and its database (binding DIAG); observability on,
                               invocation logs off (they would keep each sender's IP address)
  src/index.js                 the fetch handler (the main module exports nothing else:
                               ../relay/test/entry.test.mjs)
  src/diag.js                  the route, the field checks, the caps, the address key, the store
  src/scrub.js                 the scrub rules (the phone runs the same table and removes names too)
  migrations/0001_crashes.sql  crash_groups, crash_hits, crash_samples, diag_ips, diag_days
  test/                        node --test (npm test in server/ runs them): helpers.mjs (the game's
                               D1 stand-in with these migrations, counting what is sent and the rows
                               written), diag.test.mjs, scrub.test.mjs

POST /v1/diag
  Unsigned: a crash can come before an account exists, and a report never holds an account id.
  JSON of at most 8,192 bytes (a larger Content-Length: 413 before a byte is read). The fields;
  anything else is dropped, and the first wrong one is 400 {"err": "bad", "field": <its name>}:
    v       1                              app     "unity"
    ver     "1.15.0": 2 to 4 numbers       code    the versionCode, 1 to 1,000,000
    os      at most 24 characters          api     the Android SDK level, 0 to 99
    model   at most 40 of A-Z a-z 0-9 space . _ ( ) + -
    gfx     at most 24 characters          mem     the phone's memory in MB, 0 to 65,536
    scene   at most 32 of A-Z a-z 0-9 _
    kind    exception, crash, native, anr, oom, killed or start_fail
    hash    16 hex: the phone's grouping hash (the exception type and its top frames)
    type    at most 80 characters          frames  at most 5 strings of at most 160 (a frame that
                                           is an exception's line, "Type: message", "Caused by:",
                                           "--->", is dropped: diag.js isExceptionLine)
    log     at most 50 strings of at most 200 (the game's last log lines)
    at      the phone's clock in ms (kept only in a sample; never trusted)
    count   1 to 1,000: the phone sends one report a day per hash, counting its repeats
    reason  at most 200: Android's own description of how the game ended (optional)
  Answers, JSON, each with "now" (the server's ms):
    200 {kept: true}    stored
    200 {kept: false}   over a cap (CAPS)
    400 bad, 413 big    the report is wrong or too big
    404 route           another path; 405 method: another method than POST
    503 off             DIAG_IP_KEY or the database is missing (DEPLOY): it fails closed
    503 code            a versionCode above the newest one given out (CAPS, code_max): not a build
                        of ours, or a release whose number is not raised here yet (DEPLOY 6)
    500 server          anything else (the log says what, never a word of the report or the IP)
  Every 5xx has "retry_h": 24, the hours the phone waits at least before it sends again. The phone
  deletes a report after a 200, 400 or 413 and keeps it after anything else (at most 7 days).

CAPS
  Code defaults, public (a phone only ever meets them as {kept: false}):
    ip_day        10    reports kept per address and IST day (an IPv6 address counts by its /64)
    day_max     1000    reports kept per IST day for the whole game (0: none)
    samples        5    whole reports kept per group
    sample_gap_h  24    hours at least between two samples of a group
    code_max      NEWEST  the newest versionCode given out: NEWEST in src/diag.js, the newest line of
                        ../../tools/version_codes.txt (a test compares the two): a report from a
                        later one gets 503 "code" and no query (nobody signs a report: a made-up
                        code would stay its group's highest one and bring a FIXED group back)
  The optional Worker secret DIAG_RULES (JSON with any of these keys) replaces them, each key on its
  own: a value that is not an integer in its range (ip_day 0-1000, day_max 0-100,000, samples 0-50,
  sample_gap_h 0-720, code_max from its default to 1,000,000: it can only be raised) keeps the
  default, and the log names the key (never the value). The phone itself sends at most 5 reports a
  day.
  Cost (D1's daily 5,000,000 rows read and 100,000 written are the whole account's, the money
  database's too): a kept report is 2 queries and at most 15 rows written (index rows and
  sqlite_sequence counted: the tests measure them), so day_max 1,000 is at most 15,000 rows a day.
  One over ip_day is 1 query and no row. The first one over day_max is 1 query and no row, and after
  it this Worker instance (isolate) sends no query at all until the IST day ends. Nothing ever sums
  or scans the address rows. Many phones behind one carrier's IPv4 address share its ip_day, so the
  counts on the CRASHES page are lower bounds.

PRIVACY
  - No IP address is stored. The per-address count keeps only
      k = HMAC-SHA256(DIAG_IP_KEY, "wa-diag/ip-day/v1|" + IST date + "|" + address)
    in hex (an IPv6 address cut to its /64; ::ffff:a.b.c.d counts as a.b.c.d). Another day gives an
    unrelated k, and without the key a row tells nothing about its address, not even to someone who
    tries every IPv4 address. DIAG_IP_KEY is never the same as wa-api's IP_KEY.
  - A report holds no account id, name, device id, chat or location. Every string is scrubbed on the
    phone and again here (src/scrub.js, in this order): e-mail -> <email>; UPI id (word@word, no dot
    after the @) -> <upi>; IPv6 and IPv4 addresses -> <ip>; a URL's query -> ?<q>; the app's folders
    (/data/user/<n>/<pkg>/, /data/data/<pkg>/, /storage/emulated/<n>/, /data/app/~~<x>/<pkg>-<y>/)
    -> <app>/; a recovery code -> <code>; 12 or more hex digits -> <id>; 20 or more of A-Z a-z 0-9
    + / = _ - with a digit and a letter -> <tok>; 6 or more digits -> <n>. Code names (type,
    frames, model, scene) get only the folder and hex rules. Characters that do not print become
    spaces first. The phone also replaces the names of the player, friends and recent opponents.
  - The Worker's invocation logs are off (they keep request headers, so IP addresses), and no line
    the Worker logs holds the report or the address.

RETENTION (wa-backup's daily cron through its DIAG binding, at most 500 rows per table a run)
  samples 30 days (by the server's time stored, got); the day counts (crash_hits) 90 days; a group
  180 days after it was last seen, with its samples and counts; the address rows (diag_ips) from
  before yesterday (IST); the day's counters (diag_days) after 7 days.

RUN LOCALLY (nothing here touches the deployed Worker or its database; from server/diag)
  npx wrangler d1 migrations apply wa-diag --local
  node -e "console.log('\nDIAG_IP_KEY=' + require('crypto').randomBytes(32).toString('base64'))" >> .dev.vars
                                         (once: a key of this computer's own in .dev.vars, which
                                         wrangler dev reads and git ignores; without it every
                                         report gets 503)
  npx wrangler dev --local --port 8789
  curl -s -X POST http://127.0.0.1:8789/v1/diag -H 'content-type: application/json' --data '{"v":1,"app":"unity","ver":"1.14.0","code":31,"os":"Android 13","api":33,"model":"SM-A145F","gfx":"Vulkan","mem":3800,"scene":"Arena","kind":"exception","hash":"0123456789abcdef","type":"NullReferenceException","frames":["WolfArena.Game.Arena.NextRound"],"log":["+12.3s W Arena: round 3 of 5"],"at":1765000000000,"count":1}'
                                         (answers {"ok":true,"kept":true,...}; the CRASHES page of
                                         a local admin panel run with --persist-to on the same
                                         state folder shows it)
  npx wrangler d1 execute wa-diag --local --command "SELECT hash, total, last_code FROM crash_groups"

DEPLOY (only on the owner's go; from server/diag; needs a Cloudflare login: npx wrangler login)
  1. npx wrangler d1 create wa-diag
     Put the printed database_id into wrangler.toml here and into the DIAG blocks of
     ../backup/wrangler.toml and ../admin/wrangler.toml. (Done on 21 Dec 2026: the database exists and
     its id is in all three files.)
  2. npx wrangler d1 migrations apply wa-diag --remote
  3. The secret DIAG_IP_KEY (32 random bytes in base64), in one line: node hands the new key
     straight to wrangler, which reads it from the pipe, so it is never on the screen, in the
     clipboard or in the shell history:
       node -e "process.stdout.write(require('crypto').randomBytes(32).toString('base64'))" | npx wrangler secret put DIAG_IP_KEY
     Never in a file, [vars] or a chat; nobody needs to keep it. A new one (after a leak: the same
     line) only starts each address's count of the day afresh.
  4. Optional: npx wrangler secret put DIAG_RULES (it asks for the value: the JSON of CAPS, typed or
     pasted there, never into a file or a command line).
  5. npx wrangler deploy
     npx wrangler secret list must name DIAG_IP_KEY. Until it does, every report gets 503 and each
     phone waits retry_h hours: the Unity build with the crash reporter goes to players only after
     wa-diag answers 200 with its key set.
  6. With every build of the Unity game that goes out, BEFORE it does: write it into the lists,
       python3 ../../tools/qa/release_codes.py add <code> <x.y.z>
     (its line in ../../tools/version_codes.txt, its code as NEWEST in src/diag.js, the Unity
     project's own list; npm test fails while the first two differ), commit them and deploy wa-diag.
     Until then its reports get 503 and the phones keep them, but for 7 days at most.
  Rollback: npx wrangler rollback <the version of before: npx wrangler deployments list, the last one is
  what runs now; without a version a secret put since makes it the same code again>, or delete the Worker
  (its DIAG_IP_KEY goes with it) and the database
  wa-diag: nothing else depends on them (the admin page then says CRASH SERVER NOT SET UP).
