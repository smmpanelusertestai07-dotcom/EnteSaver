WOLF ARENA SERVER (wa-api, wa-relay, wa-pay, wa-admin, wa-dl, wa-site, wa-qa, wa-match, wa-diag,
wa-backup, wa-watch)
==================================================================================================

The backend of ../design/SERVER.txt (which is the spec): guest accounts, the two wallets (WINNING,
DEPOSIT), PAID CUSTOM challenges, BUY COINS, withdrawal requests, gifts, restore after a reinstall,
REPORT A PLAYER, the owner's runtime settings, the game's own MQTT relay, the owner's admin panel,
the private download site of the APK and its QA link, the public website, the referee of online
matches (not deployed yet), the Unity game's crash reports, the weekly backup of the money database
and the watch that looks whether all of it answers. Cloudflare Workers (free plan) + one D1 database
(+ one KV namespace for the APK and one for the QA link; wa-diag, wa-backup and wa-watch each have a
D1 database of their own). Plain JavaScript ES modules, no runtime dependencies; wrangler is the only
(dev) dependency. The .gdignore keeps Godot out of this folder: none of it goes into the APK.

FILES
  wrangler.toml              Worker "wa-api": D1 binding DB (database "wolf-arena"), [vars] TEST_MODE
                             and MAX_ACCOUNTS, the two crons: the sweep every 5 minutes, and the notes
                             cron at minutes 3, 8, .. 58 (THE INBOX below; src/notify.js NOTES_CRON)
  migrations/0001..0028      the schema, applied in order (SERVER.txt TABLES; DEPLOY step 2);
                             0014_reports.sql the tables of REPORT A PLAYER (REPORTS below),
                             0015_gift_rules.sql the gift rules' column, table and indexes
                             (MONEY SAFETY below), 0016_money_v3.sql the columns of MONEY V3
                             STEP 2 below (two-step login, accounts.adult,
                             pay_orders.credited_by), 0017_order_settled.sql pay_orders.settled
                             (SETTLED WITH ADD, MONEY V3 STEP 2), 0018_notify.sql the INBOX's
                             tables (THE INBOX below; unused while the setting notes is off),
                             0019_challenge_app.sql the app a paid challenge was made in
                             (paid_same_app, SETTINGS below), 0020_net_stats.sql the match
                             server's round-trip counts (design/MATCH_SERVER.txt ROUND TRIPS; a
                             new table only), 0021_recovery_rooms.sql the replaced recovery code
                             of an account (rec_old, rec_old_until) and two indexes (POST
                             /v1/recovery/new and paid_rooms_day_max: SETTINGS below),
                             0022_support.sql the tickets of SUPPORT (below; unused while the
                             setting support is off), 0023_site.sql the public website's numbers
                             per day (SITE.txt; only wa-site writes them), 0024_searches.sql how
                             many searched for a quick match and what came of it (src/match.js
                             SEARCHES COUNTED), 0025_phones.sql which accounts a phone has had
                             (src/restore.js), 0026_cups.sql the cups, their players, matches and
                             book (src/cups.js, ../design/CUPS.txt; src/calendar.js makes the
                             free ones of each evening), 0027_cup_prizes.sql three later
                             columns of the cups (a winner's award, the word in the INBOX, the yes to
                             the prizes).
                             Each number once, from 0001 with no gap: a
                             lane's new file gets the next free number when it is merged
                             (test/migration_numbers.test.mjs)
  src/index.js               the router (fetch: the routes and their gates) and the cron (scheduled)
  src/config.js              every constant and the runtime settings' defaults (SERVER.txt CONSTANTS)
  src/settings.js            the runtime settings: one check per key, the defaults, the 30 s cache
  src/auth.js                signatures, timestamps, the rate limit, the key cache
  src/accounts.js            status, hello (the welcome bonus), me, lobby, recover
  src/names.js               the reserved names (reserved_names: MONEY V3 STEP 2 below)
  src/challenges.js          the open list, create, the challenge page, join, leave, kick,
                             cancel, invite, start, beat, result
  src/settle.js              the decision rule, refunds, payouts, the sweep
  src/limits.js              API_LIMITS, the request limits' optional secret (THE HIDDEN NUMBERS)
  src/pay.js                 buy (TranzUPI), an order's state, the webhook, /v1/tx and its reasons
  src/withdraw.js            withdrawal requests (WINNING coins only, by an account that bought
                             coins: SERVER.txt POST /v1/withdraw)
  src/gift.js                gifts between players (DEPOSIT coins only; the gift rules below)
                             and GET /v1/gift/limits (what the account can send now)
  src/giftrules.js           what an account may send as gifts (only coins it bought) and the
                             gift waits' edges; constants only, so wa-admin can use it too
  src/restore.js             restore after a reinstall, and which accounts a phone has had
  src/iphash.js              the IP as a keyed hash (HMAC-SHA256 under the Worker secret IP_KEY):
                             all that the per-IP counters (new accounts, restore look-ups,
                             SUPPORT messages) keep; and the code of a phone (table phones), under
                             the same secret and a label of its own
  src/reports.js             REPORT A PLAYER (REPORTS below): its two routes, what the server
                             decides by itself, the hourly upkeep
  src/notify.js              THE INBOX (below): the texts, the note statements the coin moves
                             carry while the setting notes is on, GET /v1/notes, POST
                             /v1/notes/read, the lobby's count, the notes cron's upkeep
  src/reportcheck.js         the automatic check: the secret REPORT_RULES, the pooled numbers of a
                             player's refereed matches, the verdict
  src/support.js             SUPPORT (below): its three calls, the lobby's count of the answers not
                             read yet, the hourly upkeep
  src/http.js, src/util.js   answers, the body cap, JSON; hashes, base64, IST days, input checks
  relay/                     Worker "wa-relay" (relay/wrangler.toml: the D1 binding, the Durable
                             Object Hub): src/index.js the entry, src/hub.js the Durable Object
                             (login, rules, the daily budget, retained messages, the retention
                             alarm), src/mqtt.js the packets and the topic rules, src/front.js the
                             HTTP answers (nosniff on each; 503 when the hub does not answer)
  pay/                       Worker "wa-pay": the payment webhook's own address (pay/src/index.js)
  admin/                     Worker "wa-admin": the owner's admin panel (ADMIN PANEL below).
                             admin/wrangler.toml (the D1 binding, and wa-diag's and wa-backup's
                             databases, DIAG and BACKUP; no secret in it); src/ the
                             router and the API (app.js, http.js: the private link, the headers,
                             CSRF; session.js, password.js, totp.js: logging in; db.js: the
                             guarded change; twice.js: the same coins a second time; mint.js,
                             collusion.js: the mint limit and the review marks (MONEY V3 STEP 2
                             below);
                             home.js, withdrawals.js, users.js, books.js, rooms.js, cups.js,
                             runtime.js, log.js, reports.js, support.js, crashes.js, gifts.js: the pages);
                             ui/ the page itself (index.html, panel.css, panel.js, icon.svg,
                             served by the Worker with the game's two fonts from dl/site/);
                             tools/make_admin.mjs (an admin user);
                             tools/ui_smoke.mjs (an optional check in a real browser)
  dl/                        Worker "wa-dl": the private download site of the APK (DOWNLOAD SITE
                             below). dl/wrangler.toml (the KV binding of the APK's parts, the D1
                             binding for the download counter; no secret in it); src/ (index.js the
                             entry, app.js the router and the secret path, http.js the headers and
                             the bare 404, build.js the manifest and its checks, file.js the APK
                             with ranges, count.js the counter, page.js the page, assets.js the
                             page's files: made by tools/site_assets.mjs); site/ the style sheet,
                             fonts and pictures; tools/pack.sh (publishes a build or goes back to
                             the previous one), tools/make_site.py (the pictures, from the game's
                             own screenshots), tools/check_local.mjs (an optional check in workerd)
  site/                      Worker "wa-site": the public website, where everybody downloads the
                             game: pages that Cloudflare serves by itself and a small Worker for
                             the download, the short links and the numbers per day. All of it:
                             SITE.txt
  match/                     Worker "wa-match": the referee of online matches, one Durable Object
                             per room, and its Node host (MATCH SERVER below; design/
                             MATCH_SERVER.txt)
  diag/                      Worker "wa-diag": the Unity game's crash reports, POST /v1/diag, on a
                             D1 database of its own (diag/README.txt)
  backup/                    Worker "wa-backup": the weekly copy of the money database (which it
                             only reads) into a D1 database of its own, and the crash database's
                             retention; tools/outside.mjs, a sealed copy for a place outside
                             (backup/README.txt)
  watch/                     Worker "wa-watch": looks every five minutes whether everything answers
                             and the coins fit the ledger, writes to the owner when not, and counts
                             the day's totals at midnight. It only reads the databases of the others
                             and has one of its own (watch/README.txt)
  qa/                        Worker "wa-qa": the QA download link, the download site's test slot
                             alone, with a KV namespace and a secret of its own (qa/README.txt)
  world/                     no Worker: wa-api, wa-relay and the match server together on one machine
                             of our own, for test phones (TEST WORLD below; world/README.txt)
  house/                     no Worker: the kit for the live game's match server on a rented machine:
                             what the machine sets up by itself, how it is looked at and told what to
                             do, and the check from outside (house/HOUSE.txt; its tests, offline and
                             not part of npm test: node --test house/test/*.test.mjs)
  test/*.test.mjs            wa-api's tests (a D1 stand-in on node:sqlite, real RSA keys)
  relay/test/*.test.mjs      the relay's tests (stand-ins for the Durable Object's storage, sockets
                             and alarm; the game's own packets)
  pay/test/*.test.mjs        wa-pay's tests
  admin/test/*.test.mjs      wa-admin's tests (the same D1 stand-in, the real fetch handler)
  dl/test/*.test.mjs         wa-dl's tests (a KV stand-in, the same D1 stand-in, the real fetch
                             handler; pack.sh against a stand-in of the KV API on 127.0.0.1)
  match/test/*.test.mjs      wa-match's tests (the rooms, the referee, both hosts, offline)
  diag/test/*.test.mjs       wa-diag's tests; backup/test/*.test.mjs wa-backup's (the money
                             database behind a stand-in that refuses anything but a read)
  qa/test/*.test.mjs         wa-qa's tests (its answers are wa-dl's at the test link; deploy.sh)
  site/test/*.test.mjs       wa-site's tests (every page in its three states, the download, the tools)
  watch/test/*.test.mjs      wa-watch's tests (the real migrations, databases that only answer reads,
                             the clock from outside)
  tools/smoke.mjs            walks the API (and with --relay the relay) against running Workers the
                             way two phones would
  tools/fill_bought.sql      fills accounts.bought_paise again (migration 0009's own fill; DEPLOY)
  tools/check_bought.sql     counts the accounts whose bought_paise is not that fill's (reads only;
                             DEPLOY)
  DEPLOY_MATCH_CF.txt        the live start of wa-match, the match server at Cloudflare, as one list, for
                             the owner's yes
  DEPLOY_MONEY_V3.txt        the next live update as one list, for the owner's yes: what is live, the
                             order, each step with its check and its way back, the migrations, the
                             secrets by name, the first value of every setting, and what is not in it
                             (test/deploy_list.test.mjs holds it to the code)
  SCALE.txt                  what has to change before the player count grows (a design note,
                             nothing built): the relay's hub split, the monthly archive of
                             match_results to R2, the cost knobs, and the count by which each
                             must be live

NEEDS
  Node 22.5 or newer (node:sqlite for the tests). npm install once (wrangler, into node_modules/,
  which git ignores).

TEST
  cd LoneWolfArena/server
  npm install
  npm test
  (= node --test test/*.test.mjs relay/test/*.test.mjs pay/test/*.test.mjs admin/test/*.test.mjs
  dl/test/*.test.mjs site/test/*.test.mjs match/test/*.test.mjs diag/test/*.test.mjs
  backup/test/*.test.mjs qa/test/*.test.mjs watch/test/*.test.mjs: offline, about a minute)
  The tests drive the real fetch handler and cron against an in-memory SQLite copy of the schema,
  with a fake clock: the money rules after every scenario (test/helpers.mjs audit: balances = the
  ledger, WINNING within coins, nothing made or lost by a match, every account's BOUGHT total =
  what the fill of migration 0009 works out), the two wallets, no double pay or
  refund, races, timeouts, the decision rule, signatures, replays, limits, the IP's keyed hash
  (test/iphash.test.mjs: one per IP, counter and IST day, nothing that gives the IP away; without
  IP_KEY no new account and no restore look-up, the rest as ever), input checks, every
  runtime setting, restore, gifts, the welcome bonus (one per player), the coin packs (1 coin =
  Rs 1; the old games' packs not sold), the withdraw rule (a purchase of withdraw_min_bought
  rupees first: what counts and what not, RESTORE COINS 1 and 2 deep, the setting, a payment at
  the same moment as the withdrawal; test/bought.test.mjs), and migrations 0006 to 0009 on a
  database that has the earlier ones and data in it (0009: its fill against hand-worked totals,
  and tools/fill_bought.sql the same statement). For the relay: the packets, the topic rules,
  login, the limits, retained messages, fan-out and the retention alarm, with the game's own
  subscriptions. For the admin panel: the private link and its bare 404, the headers on every
  answer, CSRF, login, the login guard (also under many requests at once), sessions, the password
  change, make_admin.mjs, every list, every change's effect on the wallets, the ledger, the states
  and the audit log (double taps, two admins at once, the money rules after each), a payment that
  comes after a DELETE, BONUS TO ALL with the one-time "Welcome bonus", the settings and wa-api
  obeying them, names like <img src=x onerror=alert(1)> coming back as plain data, HOME's
  DOWNLOADS (also without migration 0010), the panel's look (the site's tokens, WCAG AA from them,
  the game's fonts: admin/test/look.test.mjs) and its words (short, true, the game's names:
  admin/test/panel.test.mjs). For the download site: the secret path (the bare 404
  everywhere else, the token compare, no token set), the headers on every answer, the page (every
  build field, no money word anywhere, no script, nothing from elsewhere, the token never in it),
  the APK (whole, HEAD, every Range edge: the first and the last byte, across part boundaries,
  suffixes, past the end, invalid ones, If-Range, 304, 416), the manifest switch and the rollback,
  a missing part, the counter, migration 0010, and pack.sh (publish, the previous build kept and
  older ones deleted, retries, --rollback, --show, and every refusal, with the token never printed).
  For REPORTS (test/reports.test.mjs, reportcheck.test.mjs, banreason.test.mjs,
  admin/test/reports.test.mjs): every refusal and cap, the place and the weight of a report, the
  automatic check with the tests' own rules only (shadow, ban, clear, quitting, the breaker, the
  cut after a ban), nothing automatic without REPORT_RULES, the ticket's reason, the upkeep, and
  the REPORTS page's decisions (once each, in the audit log).
  For SUPPORT (test/support.test.mjs, admin/test/support.test.mjs, support_page.test.mjs): every
  refusal and limit, also with calls at the same moment, a message that comes twice, words in any
  script, a ref that is another player's, the answers not read yet, the way to a new phone, the
  upkeep, a deleted account; and the pages: two admins at once, an answer that got lost on the way,
  every state of a ticket and of what it is about, and a player's words always as text.
  For the gift rules (test/gift.test.mjs, admin/test/gifts.test.mjs, migration 0015 in
  test/migration.test.mjs): only bought coins go, the waits, the day limits, the switches, RESTORE
  COINS, REVERSE (all or part of a gift, once). For wa-diag and wa-backup: their own READMEs. The
  non-money gate (relay/test/no_money_writes.test.mjs): wa-relay, wa-match and wa-dl send the
  game's database no SQL write but wa-dl's download counter and wa-match's round-trip counts
  (net_stats, only while that setting is on), read from their sources, and for the relay and the
  download site also while they run; the relay's daily budget (RELAY_LIMITS) is in the relay's
  tests. The migrations' numbers: test/migration_numbers.test.mjs.

RUN LOCALLY (nothing here touches the deployed Workers or their database)
  npx wrangler d1 migrations apply wolf-arena --local        (a local copy of the database; again
                                                             after a new migration)
  node -e "console.log('\nIP_KEY=' + require('crypto').randomBytes(32).toString('base64'))" >> .dev.vars
                                                             (once: an IP_KEY of this computer's
                                                             own, which wrangler dev reads and git
                                                             ignores; without one a new account
                                                             and a restore look-up get 500. The
                                                             "\n" starts it on a new line, should
                                                             the file's last line have none)
  npx wrangler dev --local --port 8787 --test-scheduled
  node tools/smoke.mjs http://127.0.0.1:8787                 (two local test accounts)
  curl "http://127.0.0.1:8787/__scheduled?cron=*/5+*+*+*+*"   (runs the cron once)
  The relay, on the same local database: once wa-api is up (two that start at the same moment can
  find the local database locked), in a second terminal:
    cd relay && npx wrangler dev --local --port 8788 --persist-to ../.wrangler/state
  It answers at ws://127.0.0.1:8788/mqtt; the smoke test checks both:
    node tools/smoke.mjs http://127.0.0.1:8787 --relay ws://127.0.0.1:8788/mqtt
  The game uses wa-api with the environment variable LW_SERVER_URL=http://127.0.0.1:8787 (an Android
  phone on the same network needs the computer's address and --ip 0.0.0.0).
  The admin panel, on the same local database, in another terminal:
    cd admin && npx wrangler dev --local --port 8798 --persist-to ../.wrangler/state --var ADMIN_PATH:<P>
  <P>: a throwaway path for this computer only (it is on a command line: never the live one), 32 or
  more random URL-safe characters, e.g. from
    node -e "console.log(require('crypto').randomBytes(32).toString('base64url'))"
  A local admin user (from LoneWolfArena/server; FIRST ADMIN USER below, with --local):
    node admin/tools/make_admin.mjs > admin_user.sql
    npx wrangler d1 execute wolf-arena --local --file admin_user.sql
    rm admin_user.sql
  Then open http://localhost:8798/<P>/ (Chrome takes the panel's Secure cookie from localhost).
  A check of the page in a real browser, with demo players: every change on a phone-sized screen,
  then every page on a tablet and a desktop (not part of npm test; needs Playwright and Chrome on
  the computer, sends nothing anywhere but localhost):
    node admin/tools/ui_smoke.mjs --out <a folder outside the repository, for its screenshots>
  The download site, in workerd (the runtime Cloudflare runs it in) with a test build of its own in
  memory: the page and its files, the APK whole and in ranges across its parts, HEAD, 304, 416, the
  bare 404, the counter, a missing part (not part of npm test; needs nothing but npm install):
    node dl/tools/check_local.mjs
  With --serve it then stays up and prints the address of the page, to look at in a browser on this
  computer (the test build is 3 MB of random bytes, not a real APK; Ctrl-C ends it).

TEST WORLD (world/; all of it: world/README.txt)
  The same code on one machine of our own, so that test phones play real online matches: wa-api and
  wa-relay in workerd, the match server's Node host, and a front with a certificate, on an empty
  database, with keys made on the spot, no money and a secret address. It has no part of the deployed
  Workers and touches none of them. One tool puts it on the machine through the provider's own API; it
  prints what it would send, sends only with --go, and cannot make a call that spends money:
    node world/vps.mjs plan <commit>
    node world/vps.mjs up <commit> --go
    node world/vps.mjs status        (also health, logs, metrics; update <commit> --go; down --go)
    node world/azure.mjs ..., node world/linode.mjs ...   the same at Azure and at Akamai (world/README.txt)
  Its tests (offline, a few minutes; not part of npm test): node --test world/test/*.test.mjs

DEPLOY (the integrator; needs a Cloudflare login: npx wrangler login)
  The next live update has its own list, from what is live today: DEPLOY_MONEY_V3.txt. Here is what each
  part of a deploy does.
  The order matters: the database first, then wa-api, then wa-relay, then wa-admin, then wa-dl.
  wa-match (MATCH SERVER below) is deployed only on the owner's go, and before the wa-api that
  binds it.
  1. The database exists already (database_id in the wrangler.toml files). Only when starting over:
       npx wrangler d1 create wolf-arena     and put the printed database_id into wrangler.toml,
       relay/wrangler.toml, pay/wrangler.toml, admin/wrangler.toml, dl/wrangler.toml,
       site/wrangler.toml, match/wrangler.toml, backup/wrangler.toml and watch/wrangler.toml (the DB
       block of the last two).
  2. npx wrangler d1 migrations apply wolf-arena --remote
     It applies, in order, only the files the database has not had yet. From 0005: 0006 (the
     tables config, restores and gifts, the withdrawals' note and by, the ledger's note and new
     kinds), then 0007 (the admin panel's tables admin_users, admin_sessions, admin_fails,
     admin_locks, admin_log; accounts.blocked; indexes for the panel's lists), then 0008
     (pay_orders copied into a new table that also allows the state 'orphan': a payment after a
     DELETE), then 0009 (accounts.bought_paise: what each account paid for coins, which a
     withdrawal now needs, filled from the paid orders, the restores and the admin deletes:
     SERVER.txt TABLES, POST /v1/withdraw), then 0010 (the table downloads: the download site's
     counter, DOWNLOAD SITE below; a new table, nothing else changes); a database that has 0009
     gets only 0010. Every existing row is kept. The running wa-api works on with all of them
     (0009 only adds a column with a default and 0010 only a new table: the wa-api before them
     passes all its own tests on that schema); the new wa-api and wa-admin need them (they read
     accounts.bought_paise: without 0009 every signed call of the new wa-api answers 503
     "maintenance", a column or table that is not there yet: MONEY V3 STEP 1 below; wa-admin's
     HOME reads downloads: without 0010 it fails), so they come first.
     0014 (REPORT A PLAYER's tables, new tables only: REPORTS below) and 0015 (the gift rules:
     accounts.gift_block, the table gift_backs and gift indexes; nothing that is there changes)
     also come before the wa-api that reads them: without 0015 POST /v1/gift and POST /v1/recover
     answer 503 "maintenance" (without 0014: REPORTS below, DEPLOY).
     0020 (net_stats: a new table only, nothing that is there changes; only wa-match writes it,
     and only while the runtime setting net_stats is on) comes before net_stats is switched on:
     without it the counts are logged as not written and dropped (design/MATCH_SERVER.txt ROUND
     TRIPS).
     0021 (two columns of accounts with defaults, two indexes; nothing that is there changes) comes
     before the wa-api that reads it: without it POST /v1/recover, /v1/recovery/new and
     /v1/recovery/saved answer 503 "maintenance"; every other call works.
     0022 (SUPPORT's tables, new tables only: SUPPORT below) comes before the setting support is
     turned on (wa-admin refuses it before); while that is off no call of a player reads them.
     0023 (site_days, a new table only) is the public website's: without it the site works and its
     numbers are not kept (SITE.txt).
     0024 (search_slots, a new table only) comes before the match servers: without it the searches are
     not counted (the log says so), and every one goes on.
     0025 (phones, a new table only) comes before the wa-api that writes it: without it POST
     /v1/restore/save and /v1/restore/forget answer 500 "server" (the phones ask again later), and
     the panel's DELETE an error; every other call works.
  3. First, once: set the secret IP_KEY (32 random bytes, base64) on wa-api before deploying this
     version (from LoneWolfArena/server; one line: node hands the new key straight to wrangler,
     which reads it from the pipe, so it is never on the screen, in the clipboard or in the shell
     history):
       node -e "process.stdout.write(require('crypto').randomBytes(32).toString('base64'))" | npx wrangler secret put IP_KEY
     (the put deploys the running wa-api again with it, which does not read it). Through the pipe
     wrangler cannot ask anything: if it stops for a login (npx wrangler login, then the line
     again) or for which account (its message says how to name it), the key went nowhere. Then
       npx wrangler secret list
     must name IP_KEY (it shows names only). Never in a file, [vars] or a chat; nobody needs to
     keep it (it is never typed again). A new one (the same line) only after a leak: it starts each
     IP's counts of the day afresh, and it gives every phone a new code (table phones), so which
     accounts a phone had before is not found again. It keys the hash that is all the per-IP
     counters keep of an IP, and that code (PRIVACY below). Without it this wa-api makes no new
     account, answers no restore look-up and takes no SUPPORT message (500 "server"; the log says
     "IP_KEY is not set"), and it writes down no phone; everything else works, the reinstall copies
     too.
     On the day of the deploy each IP's counts start afresh: the rows of the wa-api before match
     nothing now, and the cron deletes them within 2 days. Not migrated; to drop them at
     once (it only starts the day's counts afresh once more), a few minutes after the deploy
     (the wa-api before can still finish a few requests while the new one takes over; a row it
     writes after the DELETE goes with the cron within 2 days as well):
       npx wrangler d1 execute wolf-arena --remote --command "DELETE FROM ip_days"
     A rollback to a wa-api before this one (THE WAY BACK below) writes rows of its own form again.
     npx wrangler deploy                                     (wa-api)
     TEST_MODE and MAX_ACCOUNTS come from [vars] in wrangler.toml ("true" gives start and daily
     coins). TRANZUPI_KEY and IP_KEY are Worker secrets (npx wrangler secret put), never a file;
     so are the optional ones of MONEY V3 STEP 1 below.
     From this wa-api on, coins sell at 1 coin = Rs 1 (p10, p50, p100, p500): phones on 1.12.0 or
     1.13.0 show their old packs (c10 ... c1000, 10 coins a rupee), and their BUY is refused until
     they update (SERVER.txt RUNTIME SETTINGS, OLD GAMES). A COIN PACKS value saved in the admin
     panel wins over that default: after step 5, check that SETTINGS > COIN PACKS shows the packs
     meant to be sold. A saved value with c10, c100, c500 or c1000 in it is not valid any more (the
     panel says so and the default is in force); those 4 ids cannot be saved again.
     Then at once, one time:
       npx wrangler d1 execute wolf-arena --remote --file tools/fill_bought.sql
     It fills accounts.bought_paise again from the orders, restores and deletes: an order the old
     wa-api paid (or a restore it made) between step 2 and this deploy did not add to the column.
     It writes only that column and gives the same numbers when run again (forgotten: run it at
     any time). Then check it (it only reads; it must say off 0):
       npx wrangler d1 execute wolf-arena --remote --command="$(cat tools/check_bought.sql)"
     accounts = how many there are, off = how many have a column that is not what the fill works
     out. (--command: with --remote, --file prints no rows; "=": the file starts with "--", which
     wrangler would take for an option.) Not 0: run the fill again.
     From this wa-api on, a withdrawal needs coins bought for at least withdraw_min_bought rupees
     (default 10; 0 = off): an account that bought less gets 402 "buy" and nothing is taken (1.13.0
     says SERVER NOT REACHABLE); requests made before stay as they are (SERVER.txt POST
     /v1/withdraw, A WITHDRAWAL NEEDS A PURCHASE). Its switch in the admin panel's SETTINGS comes
     with the new wa-admin (step 5): the wa-admin before it refuses the setting ("No such
     setting."). Until then the rule is turned off with (wa-api obeys within about 30 s)
       npx wrangler d1 execute wolf-arena --remote --command "INSERT INTO config (k, v, at, by)
         VALUES ('withdraw_min_bought', '0', CAST(strftime('%s', 'now') AS INTEGER) * 1000, 'deploy')
         ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at, by = excluded.by"
     and on again (the default, 10) with
       npx wrangler d1 execute wolf-arena --remote --command "DELETE FROM config WHERE k = 'withdraw_min_bought'"
     THE WAY BACK: npx wrangler rollback <the version that ran before the deploy: npx wrangler
     deployments status names it> (in server/ for wa-api, in server/admin/ for wa-admin). Never
     without the version: a secret put makes one of its own, and the version before the newest may
     be the same new code. It works with 0009 in place: the
     wa-api and wa-admin before it pass all their tests on that schema (0009 only adds a column
     with a default; the database itself is never rolled back). While the old wa-api runs, no
     withdrawal needs a purchase, and the orders it pays and the restores it makes do not add to
     accounts.bought_paise: when this wa-api is deployed again, run the fill and the check again
     right after it, as above.
  4. cd relay && npx wrangler deploy                         (wa-relay)
     Its first hourly alarm deletes the retained messages older than 7 days, the chat lines older
     than chat_keep_h (24 h), and those of accounts that are closed or gone. The daily budget of
     each account (SERVER.txt THE RELAY, DAILY BUDGET) is off until the Worker secret RELAY_LIMITS
     is set (JSON {"day", "save"}; the numbers live in the secret only, never in this repository):
       npx wrangler secret put RELAY_LIMITS      (in relay/; paste the JSON when asked)
     CHECK, once deployed: in Workers Logs (the dashboard: Workers & Pages, wa-relay, Logs), open
     one of the code's own log events and confirm it carries no request url, headers or IP; if it
     does, turn [observability] off in relay/wrangler.toml (enabled = false) and deploy again.
  5. The admin panel, wa-admin (ADMIN PANEL below: DEPLOY, FIRST ADMIN USER, CHECK), then the
     one-time WELCOME BONUS for the accounts that exist (ADMIN PANEL below).
  6. The download site, wa-dl (DOWNLOAD SITE below: DEPLOY, then CHECK).
  7. node tools/smoke.mjs https://wa-api.wolfarena.workers.dev --live --relay wss://wa-relay.wolfarena.workers.dev/mqtt
     It makes two accounts on the live server: they count against max_accounts (100) and get the
     welcome bonus. Skip it when the accounts are needed for players. On the relay it uses only
     its own two accounts' topics and deletes its card again.
  wa-pay (pay/) is deployed on its own (cd pay && npx wrangler deploy).
  wa-diag (diag/) and wa-backup (backup/) are deployed on their own, only on the owner's go:
  diag/README.txt DEPLOY, backup/README.txt DEPLOY. Their databases are bound to wa-admin already
  (CRASHES, LAST BACKUP).
  wa-site (site/: SITE.txt DEPLOY) and wa-watch (watch/: watch/README.txt PUTTING IT ONLINE) each have
  their own list too; both come after the migrations of step 2.
  Later schema changes: a new migrations/000N_*.sql file, then step 2 again. Never edit an applied
  migration.
  The runtime settings need no deploy: a row in the table config (the admin panel) is everywhere
  within about 30 s.

MONEY V3 STEP 1 (in wa-api and wa-pay; deployed only on the owner's go)
  What a deployer has to know of it. Secrets: npx wrangler secret put <NAME> (in server/ for wa-api,
  in pay/ for wa-pay), never in a file, [vars] or a chat; npx wrangler secret list shows the names
  only. Settings: rows of the table config, set in the admin panel's SETTINGS, everywhere within
  about 30 s.
  SECRETS (each optional: without it everything works as before)
    REC_KEY               wa-api: 32 random bytes in base64; the owner keeps a copy outside the
                          repository (a password manager). With recovery_keyed on, new and renewed
                          recovery codes are kept as HMAC-SHA256 under it instead of a plain
                          SHA-256. It must never change or go: the codes kept with it could not be
                          found any more. A key that has to change moves to REC_KEY_OLD, and a new
                          REC_KEY takes its place.
    REC_KEY_OLD           wa-api: a REC_KEY that was replaced. Codes kept with it are still found;
                          nothing new is kept with it.
    TRANZUPI_HOOK_TOKEN   wa-api and wa-pay, the same value (32 to 128 of A-Z a-z 0-9 _ -). Once
                          it is set, the webhook's address in TranzUPI's dashboard is the address
                          used now, a "/" and the token, and the plain address answers 404. Put it
                          on both Workers and change the address in TranzUPI's dashboard one right
                          after the other: until all three agree the webhooks answer 404, and the
                          cron still credits the orders that were paid (src/pay.js, THE CRON'S
                          ORDER CHECKS). A value of another form closes every webhook path.
    PAY_WEBHOOK_SECRET    wa-pay: the webhook secret of another payment service (Razorpay,
                          Cashfree; none is connected). Without it their calls answer 404 and
                          nothing is kept; with it only their signed calls are kept.
    MATCH_SERVER_KEY_CF   wa-api and wa-match: the Cloudflare match host's own key (MATCH SERVER
                          below; without it that host makes no match).
    MATCH_SERVER_KEY_NODE wa-api and the Node host: the Node host's own key (without it, the shared
                          MATCH_SERVER_KEY as before).
  SETTINGS (off or 0 by default, but the three whose default is named)
    withdraw_restore_wait_h   WITHDRAWAL WAIT AFTER RESTORE: for that many hours (0 to 720) after
                              RESTORE COINS moved coins into an account, its withdrawal requests
                              are refused: 403 "off" {what: "withdraw", why: "restored", until}.
    paid_restore_wait_h       PAID ROOM WAIT AFTER RESTORE: for that many hours (0 to 720) after
                              RESTORE COINS an account makes and joins no paid room: 403
                              "moved_wait" {until, msg}. A room it is in goes on, and so do free
                              matches (SERVER.txt /v1/t/create, AFTER RESTORE COINS).
    recovery_keyed            KEYED RECOVERY CODES: new and renewed codes are kept with REC_KEY.
                              Set REC_KEY first: without a usable one the codes stay in the plain
                              form (the log says so once).
    room_pass                 ROOM PASS: the pass in the urls of Cloudflare match rooms; wa-match
                              makes matches only while it is on (MATCH SERVER below).
    match_host                MATCH SERVER (cf or node; default cf): which of the two match servers
                              makes the new matches, once wa-api has both; a BR is always on the
                              Node host. What goes on stays where it is: after a switch a seat, a
                              room code and a started paid room are found on the other one too
                              (src/match.js AFTER A SWITCH).
    match_cf_rooms,           (not in the panel: the command is in DEPLOY_MATCH_CF.txt 9) how many
    match_cf_day              rooms wa-match has at once (default 50) and makes a day in India
                              (default 1000), for paid rooms a quarter more; past that a search,
                              a new room and a start get 503 "full". 0: no new room at all.
    paid_same_app             PAID ROOMS: SAME APP ONLY: a join of the Godot game (it sends no app)
                              into a paid challenge of the Unity game (app "unity" on create and
                              join) is refused, 409 "other_app", and pays nothing (SERVER.txt
                              /v1/t/<tid>/join). A join of the Unity game into a challenge of the
                              Godot game is always refused so, on or off. Needs migration 0019 (as
                              the wa-api that reads it does).
    paid_sizes                PAID ROOM SIZES (players a side; default 1, 2, 4; one or more of
                              them): the sizes a paid room can be made with; another one is
                              refused, 403 "off" {what: "paid_size"}. Rooms that are open go on.
                              In cfg, for the games' create pages (a game that does not read it
                              yet still offers all three).
    paid_rooms_day_max        PAID ROOMS A DAY (0 to 1000; default 100; 0: no limit): the most
                              paid rooms one account makes in 24 hours; it joins twice as many.
                              Past it 429 "slow" {what: "paid_rooms"}, and nothing is written.
    relay_exact_subs          RELAY: NO WIDE LISTENING: a relay subscription with a wildcard other
                              than the games' own (p/+, rm/+, fr|fa|fm/<me>/+) gets SUBACK 0x80
                              (SERVER.txt THE RELAY, TOPICS). Every released version uses only
                              those.
    relay_replay_check        RELAY: NO REPEATED LOGIN: a relay login whose signed time was used
                              before by that account, or is over 5 minutes older than its newest,
                              gets CONNACK 5 (SERVER.txt THE RELAY, LOGIN).
    match_integrity_refuse    REFUSE RE-SIGNED GAMES: a quick match's or custom room's ticket
                              whose game reports "integrity": "v1 sig=mismatch ..." (its APK is
                              not signed with the game's key) is refused, 403 "integrity" (design
                              MATCH_SERVER.txt TICKETS: THE INTEGRITY REPORT), and so is the
                              create or join of a paid challenge that brings such a report, before
                              any coin moves (SERVER.txt /v1/t/create). A paid room's seat is never
                              refused: its player paid. The report is never stored or logged.
    net_stats                 ROUND-TRIP COUNTS (SETTINGS > ONLINE MATCHES ON CLOUDFLARE, as
                              room_pass and paid_rtt_cap_ms: the Node host, our own match server,
                              reads none of the three): wa-match counts the round trips of its
                              sockets by day, Cloudflare data centre, kind and bucket into
                              the table net_stats (migration 0020); nothing of a player is kept.
    paid_rtt_cap_ms           PAID ROOM LAG LIMIT (0 to 1000 ms; 0 off, planned 150): a paid
                              room's first join of a slot gets in only once the room measured its
                              round trip within it, else KICK 17 SLOW_LINE (not a ban); such a
                              room starts only with every player in (else VOID at 60 s: no
                              result). Both: design/MATCH_SERVER.txt ROUND TRIPS.
  POST /v1/recovery/new {} -> {recovery: "ABCD-EFGH-JKLM"}: a new recovery code for the caller's
  account. The one it had restores the account for 24 hours more, or until the phone says that it
  kept the new one: POST /v1/recovery/saved {code} -> {saved: true} (404 "code": not the newest).
  Both are closed by maintenance as the other money calls are; a closed account gets 403 "closed".
  POST /v1/t/<tid>/kick {id}: the host takes a player out of his open paid room; the fee goes back
  to the player, who cannot join that room again (SERVER.txt). Never closed, as leave and cancel.
  503 "maintenance" {msg}: besides a maintenance text (the money calls and new online matches:
  match_open in MATCH SERVER below), wa-api answers
  it to a call that reads a column or table the database does not have yet (a wa-api deployed
  before its migration; it was 500 "server"; one log line, with the error's message only), and to
  every call the settings can close (create, join, invite, start, buy, withdraw, gift, the recovery
  calls) while they cannot be read at all: nothing is opened on the defaults.
  The games show the message and try again.

MONEY V3 STEP 2 (wa-api, wa-admin; migration 0016_money_v3.sql; deployed only on the owner's go)
  Every rule here is off by default: with the settings as they are after the deploy, every call
  answers as before (test/owner_rules.test.mjs). Turning one on is the owner's own decision, in the
  admin panel's SETTINGS > OWNER RULES (or SWITCHES), within about 30 s; turning it off undoes it.
  SETTINGS
    features.direct_strangers  SWITCHES > DIRECT WITH STRANGERS (ON by default, as before): a free
                              match's direct path (phone to phone) also with players who are not
                              friends. Godot 1.14.1 obeys it (cfg.features.direct_strangers); the
                              Unity game plays every online match on the match server, so nothing
                              changes there. It closes no call of the server.
    bay_open                  MONSOON BAY ONLINE (off; in /v1/status): the game's MONSOON BAY looks for real
                              players (mode 4, on the Node host only) and offers the match against
                              bots after 20 s; off, it is the match against bots at once. Turn it on
                              once the Node host has the map open: MATCH_MAPS with 3 (MATCH SERVER).
    cups                      CUPS IN THE GAME (off): the page CUPS and its calls (../design/CUPS.txt).
                              Needs migrations 0026 to 0028: the panel turns it on only once they are there.
    cups_paid                 CUPS WITH AN ENTRY (off): also cups with an entry; paid rooms must be on.
    cups_teams                CUPS OF 4 AGAINST 4 (off): NEW CUP in the panel can make them. An app from before
                              them shows one as a cup of single players: on once the new app is out.
    cup_house                 THE GAME'S PART OF A CUP (0 to 30 %; default 10): what a new cup keeps.
    calendar                  A FREE CUP EVERY EVENING (off; not shown in /v1/status): the cron makes them
                              by itself, three days ahead (src/calendar.js). India time: Mon Wed Fri 22:00
                              a knock-out of 8, Sat 22:00 of 16, Tue Thu 22:00 a league of one hour, Sun
                              21:00 one of an hour and a half; at least 4 players. Needs cups on.
    calendar_skip             EVENINGS WITHOUT A CUP ("" by default; not shown): dates, "2026-12-31, ..".
    paid_min_version          PAID ROOMS NEED VERSION ("" by default: every version): a version name
                              such as 1.14.1. A paid room's create, join, invite and start refuse a
                              game whose last hello gave an older version: 403 "update" {what:
                              "paid", msg, update_url}. Leave, cancel, beat and result never do (a
                              room under way ends as before). A version code or no version counts
                              as older.
    adult_only                18+ FOR MONEY (off): paid rooms, BUY and WITHDRAW refuse a player who
                              never said in the game that he is 18 or older: 403 "adult" {what,
                              msg}. Turn it on only once the games ask that question and send it.
    reserved_names            RESERVED NAMES (off; not shown in /v1/status): hello refuses a name
                              that holds admin, support, official, staff, owner or wolf arena, in
                              any case and through look-alikes (src/names.js): 400 "name" {why:
                              "reserved", msg}. A new account is not made; an old one keeps its old
                              name and cannot go online until the player picks another.
    buy_day_max_inr           DAILY SPENDING LIMIT (0 by default: no limit): the most rupees one
                              player's coin orders of the last 24 hours may come to, counting the
                              paid ones and those still open (pending or failed, not closed), the
                              new one included. BUY past it: 429 "slow" {why: "spend", limit, msg}
                              before TranzUPI is asked; two BUYs at once are counted again inside
                              the order's INSERT, so they cannot pass it together (the refused order
                              is kept closed at once, as for ORDERS_PER_DAY). The Unity game shows
                              the msg, the Godot versions TOO MANY ORDERS TODAY.
  POST /v1/adult {"adult": true} -> {adult}: the player's "I am 18 or older" (accounts.adult = the
  moment of the first call; a later call changes nothing); signed like every call, never closed.
  The new wa-api reads accounts.adult only while adult_only is on and the version only while
  paid_min_version is set, so it works on a database without 0016 until then; apply 0016 first
  anyway (wa-admin's TWO-STEP LOGIN and POST /v1/adult need it).
  WA-ADMIN (needs 0016: pay_orders.credited_by, and 0017: pay_orders.settled)
    CREDIT THIS ORDER (B4; TRANSACTIONS > COIN ORDERS, POST orders/credit {oid, note, utr?, adds?}):
      for an order the owner saw paid that no automatic check will credit: pending or failed, never
      credited, and not open (made before ORDERS_WATCHED_FROM, or its checks ended unpaid). One
      guarded batch credits it as a SUCCESS would now (src/pay.js credit: its coins and a 'buy'
      row to the account it belongs to now, its price to BOUGHT) and closes it (state paid,
      paid_at, closed_at, credited_by). Exactly once: a SUCCESS webhook that comes later finds it
      paid and adds nothing; an order a webhook credited first is refused; two clicks or two
      admins credit once. Each refusal is 409 "state" {why, msg}: paid (already credited, by the
      payment service or by hand: by; or closed with SETTLED WITH ADD), orphan, less (less than
      one coin's price was paid), open {until} (the cron still checks it: its coins come by
      themselves), gone (no account). Two more checks inside the same batch:
      - THE ADDS SINCE THE ORDER: before CREDIT THIS ORDER, an old order was settled with an ADD,
        which leaves the order pending or failed. ORDERS lists, under every order it may credit,
        the coins added to that player by hand since the order was made (each ADD: coins, when, by
        whom, its reason; on every account of the player's chain of RESTORE COINS; a gift given
        back to him with REVERSE is no ADD), and the sheet asks the admin to say that none of them
        was for this order. The count he saw goes with the click (adds) and must still be the
        count: else 409 "adds" {adds: {n, list}, msg} and nothing is credited.
      - THE UTR: a UTR typed must be on no other order (one bank payment credits one order): else
        409 "utr" {field: "utr", oid: the other order, msg}.
      Never use ADD for an order: it would not close it.
    SETTLED WITH ADD (B4; the same page, POST orders/settled {oid, note}): for an order CREDIT THIS
      ORDER may take that the owner already settled with an ADD (there must be an ADD since the
      order was made: else 409 "state" {why: "no_adds"}). One guarded batch closes it as paid with
      no coins and no 'buy' row (the ADD gave them; they stay coins that cannot be sent as a gift,
      as every ADD's), paid_at and closed_at now, credited_by the admin, settled 1, and adds its
      price to BOUGHT (the player did pay it: tools/fill_bought.sql counts every paid order). A
      SUCCESS webhook that comes later adds nothing, and CREDIT THIS ORDER refuses it (why "paid").
    ADD and BONUS TO ALL give COINS (DEPOSIT) only (B5): DIAMONDS (WINNING, what a withdrawal pays
      out) come only from prizes. ADD to WINNING and a BONUS TO ALL in DIAMONDS answer 400 "bad"
      {field: "wallet", why: "diamonds", msg}. MINUS still takes from either wallet. A
      withdrawal's diamonds go back with its REJECT, or with BOUNCED once it was PAID; a room's
      fees with FORCE REFUND.
    A PAYOUT, STEP BY STEP (WITHDRAWALS and the player's page; admin/src/withdrawals.js):
      I AM PAYING THIS NOW (POST withdrawals/claim), before the money is sent: for 24 hours no other
      admin can answer the request, its player cannot cancel it and it does not go back by itself.
      A request made while the Worker variable WITHDRAW_AUTO_RETURN is "true" shows its UPI ID and
      its PAID button only after this step. PAID or REJECT (POST withdrawals/answer) ends it.
      BOUNCED (POST withdrawals/bounced), on a PAID request whose money the bank sent back: the
      DIAMONDS go back to the player, once. Each ended request says how it ended: PAID, REJECTED,
      BOUNCED, CANCELLED (by its player) or NOT PAID IN TIME (it went back by itself).
    REFUNDED BY UPI (ORDERS, TO REFUND; POST orders/upi_refunded): a payment that came after its
      player was deleted added no coins. It is marked with this button first, then its money is
      sent back: a marked order never adds coins to anyone, and it leaves HOME's red line.
    THE MINT LIMIT (M12; admin/src/mint.js; the wa-admin secret ADMIN_MINT_DAY_MAX, none = no
      limit, as before): the most COINS the panel may create in any 24 hours, all admins together:
      ADD, BONUS TO ALL (its total) and CREDIT THIS ORDER (its coins), each with its reason (the
      audit row's). Counted from those audit rows inside each change's own batch (its gate), so two
      at once never pass it together. Past it, nothing changes: 409 "mint" {why, limit, used, left,
      msg}; the BONUS preview gives mint_left and the panel stops before the confirm. MINUS, REJECT,
      BOUNCED, FORCE REFUND, recoveries and RESTORE COINS never count and are never refused by it.
      A secret that is not a whole number refuses those three with 503 "mint_cfg" until the owner
      fixes it (a mistake must not pass for no limit).
    REVIEW MARKS in WITHDRAWALS (M12; admin/src/collusion.js; the wa-admin secret COLLUSION_RULES,
      JSON, none = the code's own numbers): signs, in data the game keeps anyway, that a request is
      worth a look before it is paid, worked out when the list is read; a CHECK line under the
      request says which. They only ask the owner to look: nothing is held, refused or moved.
      COLLUSION_RULES {same_loser, gift_loser, free_pct, free_min, no_show, new_upi}: any of them,
      whole numbers, 0 = that mark off (admin/src/collusion.js says what each counts; the private
      notes have the numbers); a field out of range keeps its default and the log names it once. No
      IP address or device is stored for them.
    THE AUDIT LOG keeps a UPI ID masked (B8; admin/src/db.js UPI_MASKED): the first 2 characters,
      "***@" and the bank's handle ("pl***@okaxis") in the rows of CLAIM, PAID, REJECT and BOUNCED
      (rows written before this deploy keep what they have). The withdrawal itself keeps the
      whole ID: the owner pays to it.
    ONE BANK REFERENCE ON TWO ORDERS, a row of the user SERVER in the AUDIT LOG (action
      order_same_utr; detail: utr, other, player, other_player, inr): wa-api credited an order
      whose UTR is on another paid order too. One bank transfer has one UTR, so the owner looks at
      both orders and at the bank's list: did two payments come? The row takes nothing back.
  WA-API (B8): a coin order tells TranzUPI a random word of that order alone as remark1, no longer
    the player's account id (src/pay.js buy); the order id is what the owner looks up in ORDERS.

THE INBOX (NOTES step N1a: wa-api src/notify.js, migration 0018_notify.sql; the runtime setting
notes, OFF by default; deployed only on the owner's go)
  What it is: a list of short messages to one player about his own money, kept 30 days, that the new
  game shows on its page INBOX (the Godot versions have none: for them nothing changes).
  Each message is written by the same batch that made the coin move it tells of, with that move's
  own FROM and WHERE, so it exists exactly when the move does; a refused or repeated move writes
  none. Messages to everybody (note_casts) are for the panel's NOTIFY page, which is not built
  yet: nothing writes them.
  The switch: notes (SETTINGS, INBOX MESSAGES). Off: no coin move's batch touches the INBOX's
  tables (every coin move is exactly as before; only the notes cron and a DELETE's own cleanup,
  after the delete, still do), GET /v1/lobby has no `inbox`, and GET /v1/notes and POST
  /v1/notes/read answer 404 "off". wa-admin refuses to turn it on (409 notes_table) until
  migration 0018 is applied. On a money error, turn it off: wa-api follows within 30 s.
  Which moves write one (kind: to whom), each as the move's ledger statement has it:
    a coin order paid (paid: the account the coins went to; paid_short when what came was less
    than one coin's price; paid_back when CREDIT_ON_RETURN credits an old order at a hello); a
    room's fee back (room_refund: every player but a host who closed his own room; room_out: a
    paid player left out at START; room_kicked: a player the host took out of his open room); a
    room started (room_start: the roster but the host); a room won or lost (room_won with the
    prize, room_lost); a cup whose check-in opens (cup_soon: everybody on its list who has not
    checked in, with the time it begins) and one that is over (cup_won: the winner; cup_prize: every
    place that won diamonds, the winner's line with it); a withdrawal the cron returned late
    (wd_late); a gift (gift: the receiver); a
    recovery (moved_away: the old account). The admin panel's moves, the same way: CREDIT THIS
    ORDER (paid), BONUS TO ALL (bonus_all: every open account), FORCE REFUND (room_refund), ADD and
    MINUS (coins_add; coins_minus, or diamonds_minus from the WINNING wallet), a withdrawal's PAID,
    REJECT and BOUNCED (wd_paid, wd_back, wd_bounced), and DELETE of a player whose withdrawal waits
    (wd_back, to the account the player uses now); a DELETE also removes the deleted account's
    messages, phones and read marks. test/notify_hooks.test.mjs and admin/test/notify_hooks.test.mjs
    prove each, and that with notes off every batch is exactly the one without the INBOX;
    test/notes_modes.test.mjs runs the money tests (wa-admin's too) again with notes on and with the
    tables dropped.
  GET /v1/notes?v=<version code> (signed): {notes, unread, n, c, keep_days}: the newest 50 messages
    of the caller's account since it was made, and the messages to everybody showing now for that
    version code (none with a version bound when v is missing); each {id, kind, title, body, go,
    at, read}. unread stops at 10 (the game shows "9+").
  POST /v1/notes/read {n, c} (signed): everything up to n (the newest message number seen) and c
    (the newest message to everybody, by its time) is read: one row written whatever the count,
    never past the newest message nor now. -> {unread}.
  GET /v1/lobby?v=..: adds inbox {unread, n, c} while notes is on; its count reads a bounded
    number of rows (the lobby polls every 20 s).
  The notes cron (wrangler.toml's second schedule, minutes 3, 8, .. 58): from 04:00 IST once a
    day, deletes messages older than 30 days, messages to everybody gone for 30 days, phones not
    seen for 60 days or of accounts closed for 7, and rows of a player with no account; at most
    500 rows per statement, so a backlog goes on in the next run. It runs whatever notes says,
    and does nothing without the tables.
  Not in this step (N1b): phone alerts. push_devices stays empty, every message is written with
    push 2 (no alert), and nothing is sent anywhere.

ADMIN PANEL (wa-admin, admin/; the rules: SERVER.txt ADMIN PANEL)
  The owner's website, made for a phone first (360 px wide and up; a desktop too): HOME (the numbers
  at a glance, BONUS TO ALL, LAST BACKUP and NEW CRASHES: red when the last good copy is more than 8
  days old, the newest run failed or was cut off, or the last copy does not hold everything, with
  what is missing; THE WATCH, what wa-watch saw last: a red line for each thing that is wrong now,
  and one when the watch itself has stopped), WITHDRAWALS (PAID / REJECT; the gifts a player got and
  its paid-room wins),
  SUPPORT (what the players write to the team, and its answers: SUPPORT below), PLAYERS (every
  player; ADD / MINUS coins, BLOCK, UNBLOCK, DELETE, GIFT SWITCHES, its GIFTS card),
  TRANSACTIONS (everybody's coin history, the coin orders), ROOMS (FORCE REFUND), CUPS (make one,
  its players, table or tree, matches and book, CALL OFF, TAKE OUT, HOLD THE PRIZE: ../design/CUPS.txt),
  GIFTS (the coins players sent each other, TOP, REVERSE), SETTINGS (the runtime settings, no game
  update: the server obeys within about 30 s, every phone with a game that reads them within about 5
  minutes, as it asks again every CFG_REFRESH_S while its lobby shows, and the relay obeys
  chat_keep_h within an hour, at its hourly alarm; the panel says so; phones on 1.13.0 or older read
  none of them and keep their own fees, packs and withdrawal amounts, and their packs are no longer
  sold, so they cannot buy coins until they update: SERVER.txt RUNTIME SETTINGS, OLD GAMES), ADMIN
  (the password, the sessions, the audit log), REPORTS (REPORT A PLAYER: REPORTS below), CRASHES
  (the Unity game's crash reports from wa-diag's own database, the binding DIAG: NEW, FIXED in a
  versionCode, IGNORED; every field shown as text only; CRASH SERVER NOT SET UP while the binding is
  not there: diag/README.txt). One Worker on the game's D1 database (and wa-diag's,
  wolf-arena-backup's and, once it is online, wa-watch's); it serves its own page (plain HTML, CSS and
  JavaScript: no framework, nothing loaded from anywhere else).

  THE PRIVATE LINK
    https://wa-admin.wolfarena.workers.dev/<ADMIN_PATH>/
    ADMIN_PATH is a Worker secret: 32 to 128 of A-Z a-z 0-9 _ - (make 43 random ones as below). It
    is never written in a file, a test, a chat or a ticket: keep it in a password manager with the
    admin password. Every other path, and a wrong ADMIN_PATH, gets the same bare 404 "Not found"
    (the same body and headers as any missing page); without the secret, every path does. A new
    ADMIN_PATH moves the panel to a new link at once (the old one answers 404); sessions do not
    depend on it, so after a leak also use LOG OUT EVERYWHERE (ADMIN page) or change the password.
    WHEN THE LINK HAS LEAKED, OR EVERY LOGIN IS LOCKED ("Too many wrong passwords", for everybody):
    set a new ADMIN_PATH (DEPLOY below: npx wrangler secret put ADMIN_PATH). The old link answers
    404 at once, and the login guard belongs to the path: at the new link it starts afresh, so the
    owner can log in at once. Then LOG OUT EVERYWHERE (ADMIN page) and change the password if it may
    be known. A lock the owner made himself ends by itself (within the hour) or with
      npx wrangler d1 execute wolf-arena --remote --command "DELETE FROM admin_locks; DELETE FROM admin_fails"

  DEPLOY (after the migrations and wa-api: DEPLOY above)
    cd LoneWolfArena/server/admin
    npx wrangler deploy
      admin/wrangler.toml: name "wa-admin", workers_dev = true (wa-admin.wolfarena.workers.dev),
      preview_urls = false, the D1 binding DB (database "wolf-arena", the same database_id as
      wa-api), DIAG and BACKUP (CRASHES, LAST BACKUP: the databases of wa-diag and wa-backup), WATCH
      (THE WATCH; a # stands before each line of its block until wa-watch has its database), the
      page's files bundled as text, Workers Logs without invocation logs; no secret in it. Until
      ADMIN_PATH is set, every path answers 404.
    node -e "console.log(require('crypto').randomBytes(32).toString('base64url'))"
      prints a new ADMIN_PATH (43 characters): put it in the password manager, then
    npx wrangler secret put ADMIN_PATH
      and paste it when asked (it is not shown, and not kept in the shell history). It works at
      once, with no new deploy.

  FIRST ADMIN USER (there is no default user and no built-in password anywhere)
    cd LoneWolfArena/server
    node admin/tools/make_admin.mjs > admin_user.sql
      It asks for the name (3 to 32 of a-z 0-9 _ . -) and the password, twice (at least 12
      characters, not the name, not one character or a short pattern again and again; nothing is
      shown while typing), or takes them from the environment (WA_ADMIN_NAME, WA_ADMIN_PASSWORD),
      never from the command line (it would stay in the shell history). It prints ONE SQL statement:
      the name, a fresh salt and the PBKDF2 hash, never the password.
    npx wrangler d1 execute wolf-arena --remote --file admin_user.sql
    rm admin_user.sql
      (git ignores admin_user*.sql; delete it anyway.) The same name again sets a new password for
      that user (a forgotten one) and ends its sessions. A second admin: the same with another name.
      To remove one: npx wrangler d1 execute wolf-arena --remote --command
      "DELETE FROM admin_users WHERE name = '<name>'" (its sessions stop working at once).

  TWO-STEP LOGIN (admin/src/totp.js; migration 0016_money_v3.sql before this wa-admin)
    A code from an authenticator app after the password. It is OFF for every admin until that
    admin turns it on himself: until then his login is the name and the password, as before, so
    the deploy never locks anybody out. It needs one more Worker secret, ADMIN_TOTP_KEY (32 random
    bytes in base64; without it the ADMIN page says "Not set up on the server yet"):
      node -e "console.log(require('crypto').randomBytes(32).toString('base64'))"
        prints one; then, in LoneWolfArena/server/admin,
      npx wrangler secret put ADMIN_TOTP_KEY
        and paste it when asked. It is for the server only: nobody needs to keep it (a new one is
        the reset below).
    TURN ON (ADMIN page, TWO-STEP LOGIN): the password again, then the panel shows a setup key ONCE
    (32 letters and digits, and an otpauth:// link for the apps that take one). Add it to an
    authenticator app (any app for time-based codes: RFC 6238, SHA-1, 6 digits, 30 seconds), then
    type the code the app shows (within 10 minutes). From the next login on, the code is asked
    after a right password; this admin's logins on other phones and computers, made without a
    code, end at the same moment. The database keeps the key only sealed (AES-256-GCM under
    ADMIN_TOTP_KEY, bound to the admin's name); no answer, log or audit row shows it again.
    THE CODE: 6 digits; the code of the 30 seconds before or after works too (a phone's clock a
    little off); each code logs in once (the same code again, even at once from another browser, is
    refused). A wrong code counts as a wrong password in the login guard (SECURITY below) and writes
    the audit row "Wrong login code"; a right password without a code is not counted.
    TURN OFF: the password again and a code from the app.
    A LOST PHONE (the owner's reset; only somebody who can change the Worker's secrets): set a NEW
    ADMIN_TOTP_KEY as above. Every key stored before was sealed with the old one, so the next right
    password of each admin who had two-step login on logs in without a code, turns it off for him
    and writes the audit row "Two-step login reset"; he then turns it on again with a new key.
    Deleting ADMIN_TOTP_KEY, or setting a damaged one, is no reset: an admin who has two-step login
    on is then refused (503 "totp_key") until a usable key is set. There is no other way around
    it: no backup code, no master code, no switch in the panel or the API. A new password
    (FIRST ADMIN USER above: make_admin.mjs) leaves two-step login as it was.
    The API (the session cookie, the headers of the API above):
      GET  /<ADMIN_PATH>/api/totp -> {on, at, ready, setup}
      POST /<ADMIN_PATH>/api/totp/start {} -> {key, uri, until} (after POST password/check
           {"password"}, within 5 minutes; 503 "totp_key" without a usable key)
      POST /<ADMIN_PATH>/api/totp/on {"code"} and POST /<ADMIN_PATH>/api/totp/off {"code"} (both
           after password/check too)
      POST /<ADMIN_PATH>/api/login {"name", "password", "code"}: 401 "code" {msg} when the code
           is needed, {wrong: true, msg} when it was wrong.
    admin/test/totp.test.mjs runs all of this on a fixed clock.

  CHECK (once deployed; nothing here changes anything)
    - https://wa-admin.wolfarena.workers.dev/ and any other path: 404 "Not found".
    - https://wa-admin.wolfarena.workers.dev/<ADMIN_PATH>/ : the LOG IN page; curl -sI on it shows
      content-security-policy, x-frame-options DENY, referrer-policy no-referrer,
      strict-transport-security, cache-control no-store and x-robots-tag noindex.
    - Log in with the user above: HOME shows the accounts (open / the limit), the coins in both
      wallets, the withdrawals waiting, today's orders and the rooms; ADMIN lists this session and
      the AUDIT LOG has its "login" row.
    - The panel's code writes into its log only when something is wrong (a page that answered 500
      "server", a secret of the wrong form). Once it has written a line, open that log event in
      Workers Logs (the dashboard: Workers & Pages, wa-admin, Logs) and confirm it carries no
      request url, headers or IP (the url would hold the private link); if it does, turn
      [observability] off in admin/wrangler.toml (enabled = false) and deploy again.

  THE ONE-TIME WELCOME BONUS (after the new wa-api is deployed: DEPLOY step 3)
    The accounts made before this deploy never got a welcome bonus; new ones get it when they are
    made. In the panel: HOME > BONUS TO ALL: 10, DEPOSIT (COINS), the reason "Welcome bonus", the
    box "Only players who never had a bonus with this reason" ticked (the default) > PREVIEW (how
    many players get it, and the total) > YES, GIVE IT. One batch pays them all; each reads
    "Bonus: Welcome bonus" in the coin history; the audit log has one BONUS TO ALL row with the
    count and the total. The box leaves out every account that got the welcome bonus when it was
    made and everybody an earlier run paid, so a second run pays nobody; blocked accounts and
    accounts a recovery closed get nothing.
    One welcome bonus per player (the owner's rule): a player who starts on a new phone gets the
    new account's bonus, and when RESTORE COINS then brings over an old account that had a welcome
    bonus (made with it, or given this "Welcome bonus" here, any case), the new account's own bonus
    goes back in the same step, from its DEPOSIT (COINS) only, never from WINNING (DIAMONDS). The
    coin history shows "Welcome bonus taken back (one per player)", and the player's page in PLAYERS
    shows that row: Welcome bonus (one per player), DEPOSIT minus the bonus, "restored from" the
    old account (a link to its page, with its own welcome bonus). A bonus here with any other
    reason (a festival bonus) is not a welcome bonus and nothing takes it back. RESTORE COINS waits
    while the new phone is in a paid room: the player leaves the room or lets its match end, then
    restores. The whole rule: SERVER.txt hello, ONE WELCOME BONUS PER PLAYER.
    The same through the API (with the session cookie of a login):
      GET  /<ADMIN_PATH>/api/bonus/preview?amount=10&wallet=deposit&reason=Welcome%20bonus&once=1
           -> {count, total}
      POST /<ADMIN_PATH>/api/bonus {"amount": 10, "wallet": "deposit", "reason": "Welcome bonus",
           "once": true, "expect": <count>, "op": "<16 to 64 of A-Z a-z 0-9 _ ->"}
           -> {again, count, total} (the panel sends "seen" too: SECURITY below)
      Both with the header X-WA-Admin: 1; the POST also with Origin:
      https://wa-admin.wolfarena.workers.dev and Content-Type: application/json. 409 "count"
      {count}: the number changed since the preview (send it again with that expect). The same op
      again pays nothing more ({again: true}). admin/test/bonus.test.mjs runs exactly this.

  SECURITY (how it is built)
    - Passwords: PBKDF2-HMAC-SHA256, a salt of 16 random bytes per user, 40,000 rounds, compared in
      constant time. The rounds were MEASURED on 4 Dec 2026: one derivation in workerd (wrangler
      dev --local, wrangler 4.163.0, a 2.3 GHz Xeon), timed from outside the Worker as (a request
      with 10 derivations - a request with none) / 10, the median of 15 runs, in three sessions:
      10,000 rounds 1.3-1.6 ms; 25,000 3.5-4.0 ms; 40,000 5.1 ms; 50,000 6.6-7.1 ms; 100,000
      12.4-13.5 ms. The free plan gives a request 10 ms of CPU: 40,000 rounds leave about half of it
      for the rest of the login and for a slower machine. No request derives more than once. Each
      user's rounds are stored with the hash (a new ITER applies to new passwords). Under wrangler
      dev a whole login took about 18 ms of wall time, a GET about 7 ms.
    - Sessions: 32 random bytes in the cookie __Host-wa_admin (Secure, HttpOnly, SameSite=Strict,
      Path=/); only their SHA-256 is stored. A session ends 12 h after its login, after 2 h without
      a call, at LOG OUT or LOG OUT EVERYWHERE, and when the password changes (except the browser
      that changed it).
    - The login guard: every password check is counted before the password is checked, in one D1
      batch, so requests sent all at once get no more checks than requests sent one by one. Too many
      wrong passwords from one IP lock that IP for a while, too many in all lock every login for a
      while (429, with Retry-After; admin/src/session.js has the counts and times). A new ADMIN_PATH
      starts the guard afresh (THE PRIVATE LINK above). "No such user" and "wrong password" get the
      same answer after the same work. An IP is kept only as a keyed hash. A wrong code of TWO-STEP
      LOGIN (above) counts as a wrong password.
    - CSRF: every API call needs the header X-WA-Admin: 1; a change is a POST with JSON and the
      panel's own Origin; a GET never changes anything. Every answer carries the CSP (the page's
      own scripts, styles, fonts, images and calls only; never framed), nosniff, DENY,
      no-referrer, HSTS, no-store and noindex. The page has no inline script or style and shows
      players' text only as text.
    - Every change writes its audit row (who, when, what, before and after, the reason) in the same
      D1 batch as the change; a money change runs only where its audit row was written, once per op
      token, so a double tap or two admins pay or refund once. Nothing in the panel deletes the log.
    - A press whose answer got lost on the way was done all the same. Pressed again in the same
      sheet, nothing is done twice. After the page was loaded again (or from another phone) the
      panel cannot know it: before ADD, MINUS and BONUS TO ALL it looks into the audit log, and when
      the same amount was added, taken or given in the last 12 hours, the review says when, by whom
      and with which reason, and YES reads ONCE MORE. It sends the number of the newest such row
      ("seen"; 0: none): one that came in since is refused (409 "twice" {n, at, by, reason};
      admin/src/twice.js) and asked about too. A change that only sets how something is (BLOCK, a
      setting, RESET, the gift switches) starts anew with each sheet, so what somebody changed since
      is really changed again. admin/test/retry_page.test.mjs loses the answers and presses again.
    - Nothing secret is answered or logged: no password, hash, salt, session token, IP, restore blob
      or order secret.

  BLOCK, and RESTORE COINS: BLOCK closes the account (accounts.closed = 1) and marks it
  accounts.blocked = 1; UNBLOCK opens only a blocked account. An account a recovery closed (moved_to
  set, blocked 0) can be neither blocked nor opened, so RESTORE COINS keeps its meaning. A blocked
  account gets 403 "blocked" from the API at once (not "closed", which the game reads as "coins
  moved to another phone" and then stops calling for good); the relay refuses its logins at once,
  its relay connections already open close within about 5 minutes (the relay's re-check of the
  signed-in accounts), and its retained messages go at the relay's next hourly retention run;
  restore, recovery and gifts to it are refused. Its coins, recovery code and restore
  copy are kept for an UNBLOCK. DELETE removes the account row (after the panel's checks), so the
  phone can start again as a new player; the ledger, orders and withdrawals stay for the books.
  DELETE is refused while the player is blocked: BLOCK is the way to keep someone out; UNBLOCK, then
  DELETE, lets the phone start again. The phone comes back with the same id: its coin history still
  shows the old rows, the DELETE reason too (so write it for the player to read). A
  payment that comes after a DELETE adds no coins anywhere: its order turns 'orphan' and HOME shows
  a TO REFUND BY UPI tile (COIN ORDERS, state PAID, PLAYER DELETED, with the UTR): send that money
  back by UPI by hand.

REPORTS (REPORT A PLAYER: wa-api src/reports.js, src/reportcheck.js, migration 0014_reports.sql;
the admin panel's REPORTS page, admin/src/reports.js)
  A player reports another one from the new game: after an online match, in a room, from a player
  card or a chat line. A reason (CHEATING OR HACKS, ABUSIVE CHAT, ABUSIVE VOICE CHAT, OFFENSIVE
  NAME, QUITTING MATCHES ON PURPOSE, SOMETHING ELSE), his own words (200 characters at most) and,
  from the chat, up to 5 of the other player's lines (copied by the reporter: the server cannot
  check them). MY REPORTS shows his own reports of the last 30 days (the 20 newest): RECEIVED,
  ACTION TAKEN, NO VIOLATION FOUND or CLOSED. Nobody is told who reported him. Games 1.13 and 1.14
  never call this.
    POST /v1/reports/send  one report, signed like every /v1 call: a fixed number a reporter and IST
                           day (429 "reports"), one per reporter, player and place (again: nothing
                           changes), 404 "player", 409 "self", 503 "busy" (the game's reports of
                           the day are in: day_max of REPORT_RULES, or the code's own cap). Both
                           caps are decided in the write itself: calls sent at once never get past
                           them (src/reports.js)
    GET  /v1/reports       MY REPORTS
  WHAT THE SERVER DECIDES BY ITSELF: only with the data of the matches its own referee played
  (relay, P2P and LAN matches leave none), and only when the wa-api secret REPORT_RULES (JSON; its
  fields: src/reportcheck.js) says so. Without it, or with anything in it wrong, every report waits
  for the owner. With it the check first runs in shadow (shadow true, also when missing): the
  REPORTS page shows WOULD BAN or WOULD CLEAR, and nothing happens by itself. With shadow false a
  CHEATING report can bring an automatic ban (the referee's own ladder: 1 day, 7 days, for good)
  when enough players who count reported him and his matches say so, or NO VIOLATION FOUND when
  they clear him; QUITTING can be cleared, never banned; the rest waits for the owner. No automatic
  ban while a ban holds, while a paid room of his is live or while the AIM breaker is on: those
  reports wait for the owner too. Reports alone never ban. The numbers live in that secret only,
  never in this repository:
    npx wrangler secret put REPORT_RULES      (in server/; paste the JSON when asked)
  THE REPORTS PAGE (the admin panel, under MORE): NEEDS YOU, AUTOMATIC, ALL; one player: every
  report (its words and lines as typed, put in as text), the automatic check, his refereed matches,
  his bans; NO VIOLATION, BAN (1, 3, 7 or 30 days, or for good; the reason his game shows; a note
  for the audit log) and LIFT (which can tell the reporters of the reports that ban decided NO
  VIOLATION FOUND; reports another ban decided stay ACTION TAKEN). Every decision is
  in the AUDIT LOG. A ban, automatic or given there, stops the tickets of the new game's online
  matches only (403 "banned" with until, level and reason): games 1.13 and 1.14 ask for no
  ticket, so BLOCK on PLAYERS keeps their players out. The paid room a player is in goes on with
  him (he paid; SERVER.txt /v1/t/create): the page says so, and that FORCE REFUND on ROOMS ends it.
  KEPT: a report 90 days (one still waiting after 30 days is closed: its reporter reads CLOSED), a
  stored check 90 days, the day counters 7 days (the cron's run in the first 5 minutes of each
  hour, at most 100 rows a statement); the bans given on the REPORTS page for good (the account's
  history). The weekly backup (wa-backup) copies the bans but no report, check or day counter, so
  no copy keeps a report's words and lines past its 90 days (backup/README.txt WHAT IS COPIED).
  WRITES: a plain report writes at most 8 rows as D1 counts them (its indexes and the day counter
  included); a new check adds its stored row, and an automatic ban adds the ban and also moves the
  target's waiting cheat reports. The day's cap keeps them far below the daily writes.
  DEPLOY (only on the owner's go):
    1. The migration 0014_reports.sql: npx wrangler d1 migrations apply wolf-arena --remote. New
       tables only: the running wa-api and wa-admin never read them.
    2. wa-api (npx wrangler deploy). It needs the tables: without them every report, MY REPORTS
       and every ticket of an online match answer 503 "maintenance". REPORT_RULES may come later
       (until then nothing is automatic); start with shadow.
    3. wa-admin (cd admin && npx wrangler deploy): the REPORTS page.
  THE WAY BACK: a rollback of wa-api or wa-admin works with the tables in place (nothing else
  reads them). The automatic bans are match_actions rows, which the ticket of every wa-api reads;
  the bans given on the REPORTS page hold only while this wa-api runs (an older one never reads
  player_bans) and hold again once it is back.

SUPPORT (wa-api src/support.js, migration 0022_support.sql; the admin panel's pages SUPPORT and
TICKET, admin/src/support.js; the runtime setting support, OFF by default; deployed only on the
owner's go)
  A player writes to the team in the game, and the team answers in the admin panel. (Who has no game
  writes to the website's one mail address: site/pages/help.mjs.) He picks what it is about (payment,
  withdraw, room, account, bug, privacy, idea, other), may name an order, a withdrawal or a room of his
  own, and writes 10 to 500 characters in any script; the game adds its version code and the phone's
  model. No file, no address and no number is asked for. Only the player and the team ever see a
  ticket, and he reads THE TEAM, never who of it answered.
  A TICKET IS
    open      he wrote last and waits for the team
    answered  the team wrote last; a word from him opens it again
    closed    the team closed it, or it closed by itself 7 days after an answer without a word from
              him. Nobody writes in it any more: for anything else he starts a new one
  THE SWITCH: support (SETTINGS, SUPPORT IN THE GAME; the game reads it as cfg.support). Off: the
  three calls answer 404 "off" and GET /v1/lobby has no `support`; the tickets stay, the panel's
  pages work on, and an answer waits until it is on again. wa-admin refuses to turn it on (409
  support_table) until migration 0022 is applied. The setting maintenance does not close the calls:
  a player can ask for help then too.
    GET  /v1/support       {open_max, left_today, keep_days, tickets}: his own, the newest change
                           first, 10 at most: {id, topic, ref ("" none), state, at, upd, unread,
                           msgs: [{who: "me" | "team", at, words}]}, the newest 20 messages of
                           each, the oldest of them first
    POST /v1/support/send  {id?, topic, ref?, words, ver, device} -> {id, left_today}: a new
                           ticket or, with the id of one of his that is not closed, one more
                           message in it. 400 "bad"; 429 "support_day" (5 messages a player and
                           IST day); 409 "support_open" (2 of his wait already: no third one);
                           409 "support_closed" (closed, gone, or not his); 503 "support_full"
                           (the day's messages of the whole server are in: 500, the last 100 of
                           them only from players who bought coins or have an account a day old;
                           or those of his address: 50). Every limit is decided in the write
                           itself, so calls sent at once never get past one together. A ref that
                           is not his is left out without a word. The words he sent last, sent
                           again while they wait (the answer got lost on the way), write nothing:
                           the answer is the first one's
    POST /v1/support/read  {id, at?} -> {unread}: that ticket's answers are read, all of them or
                           those up to the time `at`; unread: what is left in all his tickets
    GET  /v1/lobby         adds support {unread} while the switch is on: the answers he has not
                           read, 10 at most
  THE WORDS are kept as plain text (src/support.js cleanWords): line breaks, one empty line in a row
  at most, single spaces, nothing that cannot be seen. The game and the panel show them as text.
  THE PAGES (the admin panel; on a phone SUPPORT is under MORE). SUPPORT: WAITING (the longest wait
  first, red after a day), ANSWERED and CLOSED (the newest first), each by topic; the menu and HOME
  say how many wait, HOME since when. TICKET: the talk; the order, withdrawal or room it is about as
  it stands now, with the way to it; the player (coins, diamonds, bans, his game and phone; the way
  to his PLAYER page) and his other tickets; the answer, 800 characters at most, in the admin's own
  words or from a ready one (admin/src/support.js READY: put into the box to be changed, never sent
  by itself). SEND ANSWER, SEND AND CLOSE and CLOSE ask once more, and go through only while the
  talk is still the one on the page: what another admin answered or the player wrote meanwhile is
  read first, so two admins never send two answers by accident, and the typed words stay. Each is
  one row of the AUDIT LOG: who, when, which ticket, never the words.
  FIRST DO IT, THEN WRITE IT: an answer moves no coins. CREDIT THIS ORDER, REJECT and FORCE REFUND
  come before the ready answer that tells of them. ACCOUNT DELETION is the other way round: the
  answer first, DELETE on the PLAYER page a day later, as a deleted account takes its tickets along.
  A blocked account gets 403 "blocked" here as everywhere: it can neither write nor read an answer.
  KEPT: a ticket until 90 days after it was closed. All tickets of an account go when it is deleted;
  a recovery code takes them along to the new phone. The day counters: 7 days. The upkeep runs in
  the cron's first run of each hour whatever the switch says, at most 100 tickets a statement. No
  backup copy holds a ticket (backup/README.txt WHAT IS COPIED).
  WRITES: a message writes about 10 rows as D1 counts them (its indexes and the day counters
  included), so a full day of 500 about 5,000. The lobby's count reads an index that holds only the
  tickets with an answer not read yet: for most players no row at all.
  DEPLOY (only on the owner's go):
    1. The migration 0022_support.sql: npx wrangler d1 migrations apply wolf-arena --remote. New
       tables only: the running Workers never read them.
    2. wa-backup (cd backup && npx wrangler deploy), where it runs already: one from before this
       part copies a table it does not know whole, the words of the tickets too (the first run of
       this one drops such a copy).
    3. wa-api (npx wrangler deploy): while the switch is off every call answers as before.
    4. wa-admin (cd admin && npx wrangler deploy). SUPPORT says NOBODY IS WAITING; when it says
       SUPPORT IS NOT SET UP, step 1 is missing.
    5. SETTINGS, SUPPORT IN THE GAME: ON, once somebody looks at the page every day.
  THE WAY BACK: the switch off; wa-api follows within about 30 s. A rollback of wa-api or wa-admin
  works with the tables in place (nothing else reads them): the wa-api before does no upkeep, the
  wa-admin before leaves the tickets of a player it deletes, and this wa-api's run at 04:00 IST
  deletes those.

DOWNLOAD SITE (wa-dl, dl/; the rules: SERVER.txt DOWNLOAD SITE)
  The private page where players get the game: https://wa-dl.wolfarena.workers.dev/<TOKEN>/ (the
  game's name and emblem, the hero picture, six screenshots, what the game is, what is new, the
  current build with its version, size, date and SHA-256, the SHA-256 of the release signing
  certificate (dl/src/page.js SIGNING_CERT_SHA256: the same for every build, in the Worker's own
  code), one big DOWNLOAD, the Android install steps, TERMS AND PRIVACY), and the APK itself at
  /<TOKEN>/WolfArena-<version>.apk. Every other path answers the same bare 404 "Not found". The page
  runs no script, loads nothing from anywhere else, sets no cookie, has no share tags, keeps search
  engines out, and never talks about money (a build's notes are checked too). The APK is in Workers
  KV (parts of 20 MiB and a manifest, written by pack.sh); the page's pictures and fonts are in the
  Worker itself (dl/site/, about 750 KB).

  A PRIVATE TEST, OR THE PUBLIC RELEASE: the version of the build on offer says which, and nothing has
  to be switched (SERVER.txt DOWNLOAD SITE). With a plain version above 1.14.1, the old game's last one,
  the page is the public release's: it says that a new game can have bugs and where to tell us, and
  nothing of a private test. So this wa-dl is deployed before such a build is published.

  THE LINK: TOKEN is a Worker secret, 32 to 128 of A-Z a-z 0-9 _ -, never written in a file. The
  first wa-dl had it as a plain variable ([vars]) in a wrangler.toml outside the repository: the
  secret gets THE SAME VALUE, so every link already shared keeps working; then delete that old
  wrangler.toml. A new value moves the site to a new link at once (the old one answers 404): the
  way to take the link back after it leaked. A new one (43 characters):
    node -e "console.log(require('crypto').randomBytes(32).toString('base64url'))"

  DEPLOY (after migration 0010: DEPLOY above, step 2)
    cd LoneWolfArena/server/dl
    dl/wrangler.toml: name "wa-dl", workers_dev = true, preview_urls = false, the KV binding KV (the
    namespace the first wa-dl used: the build there and its manifest stay as they are, and the new
    Worker serves them) and the D1 binding DB (database "wolf-arena", the same database_id as
    wa-api); no secret in it. Until TOKEN is set, every path answers 404.
    The live wa-dl has TOKEN as a variable, and a secret cannot take the name of a variable the
    Worker still has; a deploy from dl/ drops the variable. So, in one step, with no moment without
    the link:
      a) put the token into a file OUTSIDE the repository that only you can read, as JSON:
         {"TOKEN": "<the token>"}   (umask 077 first; with an editor, not on a command line)
      b) npx wrangler deploy --secrets-file <that file>
      c) delete the file.
    Or in two steps, if wrangler refuses that: npx wrangler deploy, then at once npx wrangler
    secret put TOKEN and paste the token when asked; between the two every path answers 404 (a few
    seconds).

  CHECK (once deployed; nothing here changes anything)
    - https://wa-dl.wolfarena.workers.dev/ and any other path: 404 "Not found".
    - https://wa-dl.wolfarena.workers.dev/<TOKEN>/ : the page, with the build that was there before
      (a build the first pack.sh stored shows its version from its name, no date and no notes);
      curl -sI on it shows content-security-policy, x-robots-tag noindex, referrer-policy
      no-referrer, cache-control no-store and no set-cookie.
    - On a phone: DOWNLOAD gives the APK; its SHA-256 (sha256sum on a computer) is the page's, and
      apksigner verify --print-certs on it prints the page's SIGNING CERTIFICATE SHA-256.
    - In Workers Logs (the dashboard: Workers & Pages, wa-dl, Logs), open one of the code's own log
      events and confirm it carries no request url, headers or IP; if it does, turn [observability]
      off in dl/wrangler.toml (enabled = false) and deploy again.
    - The admin panel's HOME shows DOWNLOADS (0 until the first download after this deploy).

  PUBLISH A BUILD, OR GO BACK (dl/tools/pack.sh, the integrator's tool: it changes what every
  player who opens the link gets, at once)
    cd LoneWolfArena/server
    read -rs CLOUDFLARE_API_TOKEN; export CLOUDFLARE_API_TOKEN
                     (an API token with "Workers KV Storage: Edit"; read -s: not shown, not in the
                     shell history. With a proxy that adds the credentials itself, any placeholder)
    export CF_ACCOUNT_ID=<the account id> WA_DL_KV=<the namespace id in dl/wrangler.toml>
    dl/tools/pack.sh <the signed APK> 1.14.0 notes.txt
      notes.txt: what is new, one line each (at most 8 lines of at most 140 characters; a leading
      "- " is dropped; an empty file for none). Never a word about money, in a note or in the
      version: pack.sh refuses it and names the word (build.js MONEY_RE: coins, diamonds, gems,
      WINNING, balance, deposit, entry, fee, prize, pool, pot, refund, buy, purchase, price, shop,
      store, top-up, cash, rupees, withdraw, earn, pay, bonus, gift, bet, stake, wager, tournament
      ...). It also refuses some harmless lines ("weapon balance", "map pool", "faster entry"): say
      them another way. Write the notes about the game (modes, guns, maps, outfits, fixes), never
      about its paid parts.
      First, before it asks or stores anything, it checks the APK's signer: apksigner verify
      --print-certs (on PATH, else the newest build-tools of ANDROID_HOME, ANDROID_SDK_ROOT or
      ~/Android/Sdk; without apksigner keytool -printcert -jarfile, v1 signatures only) must name
      the page's SIGNING CERTIFICATE SHA-256 (dl/src/page.js SIGNING_CERT_SHA256): another
      certificate, none, or no tool to read it is refused, with the expected and the found value.
      Then it reads the APK itself (aapt2 or aapt dump badging, found the same way): it must be the
      game (com.lonewolf.arena, never the Unity test app, the goldens app or the test world's app),
      of exactly the version typed, no debuggable and no marked test build (LIVETEST, TESTWORLD), and
      its version code above every code the site has offered (the current and the previous build's;
      kept in the manifest, and for a build an older pack.sh stored read back from KV once: if that
      fails, say the highest code the players may have in WA_DL_SITE_CODE).
      It shows what the site offers now, then the build and its notes exactly as the page will
      show them, and asks: type yes (anything else, or no answer, changes nothing; to script it,
      echo yes | dl/tools/pack.sh ..., once you have read the lines). A version names one APK for
      good: pack.sh refuses another APK under the name of the current or the previous build (a
      rebuilt 1.14.0 is published as 1.14.1); the same APK again (to change its notes) is fine.
      Then it stores the APK as parts of 20 MiB (each one read back and its SHA-256 compared;
      every call tried up to 5 times), and only then writes the manifest: from that moment the
      page and the link offer the new build, and the one before it is kept as the previous build,
      with its parts; the parts of every older build are deleted. A failure before the manifest
      leaves the site as it was (run it again).
    dl/tools/pack.sh --show        what the site offers now, and the previous build
    dl/tools/pack.sh --rollback    the previous build again (only when all its parts are there):
                                   the two swap places, so a second --rollback goes forward again
    A ROLLBACK HELPS ONLY PHONES THAT DO NOT HAVE THE NEW BUILD YET. Android installs no lower
    version code over a higher one ("App not installed"), and a player who uninstalls the bad build to
    go back loses his key (account and coins come back with the recovery code alone). Those phones
    are helped by one thing: a new build with a higher code. So before a release is published, make
    sure that the next one can be built the same day: the key folder, the save secret's check and the
    build tools tried with a whole release build of the same tree one code higher (never published).
    An old link (WolfArena-1.13.0.apk after 1.14.0 is out, or DOWNLOAD on a page left open since
    before a publish or a rollback) is sent to the current build's file, so the phone saves the
    current APK under its own name; a download manager resuming the old file gets 404. A resume of
    the current file never joins two builds: If-Range or If-Match of another build gets the whole
    new file or a 412, and a resume with no validator at all is safe because pack.sh never puts
    another APK under the name of the current or the previous build.

  THE TEST LINK (pack.sh --test; the rules: SERVER.txt DOWNLOAD SITE, THE TEST SLOT): a test build
  for the integrator's own test phones (their installer fetches an address itself), beside the
  players' build and never in its place: the page, the link and the counter stay as they are.
    dl/tools/pack.sh --test <the APK> [hours]    (the environment of a publish; it asks nothing)
      checks no signer (the link serves no page; a test build may carry another key) and
      stores the APK (its parts checked as a publish's) with a new key, all with a KV expiration of
      those hours (6 when not given, at most 48), replacing the test before it. Its stdout is the
      link alone: t/<key>/<name>, the path after /<TOKEN>/, or the whole link when WA_DL_URL (the
      site's address with its token) is set; what it does goes to stderr. Until those hours are up
      the link serves the APK as the build's is served (ranges, resumes); then, and for any other
      key or name, the bare 404. KV can take a minute to show a change everywhere: a link may
      answer 404 in its first minute (try again), and an old one work a minute longer.
    dl/tools/pack.sh --test-clear    the link ends now (within a minute) and its APK is deleted
  The link is ONLY for the integrator's test phones: never share it, never write it down (no file,
  note, commit, issue or chat). Hand it from pack.sh straight to their installer, never on screen:
    read -rs WA_DL_URL; export WA_DL_URL    (the site's address with its token; read -s: not shown)
    LINK="$(dl/tools/pack.sh --test <the APK>)" &&
      python3 ../tools/qa/cloudphone/vsphone.py --package com.lonewolf.arena.unity install "$LINK"
  It carries the site's token too: one that leaked means a new TOKEN (THE LINK above). A publish or
  a rollback never touches the test, and the test never the build; while it lasts it takes the KV
  space of one more build.

  THE COUNTER (table downloads, migration 0010): per build and per day (India time), how many
  downloads started (the file asked for from its first byte) and how many finished (its last byte
  handed over). Nothing about who: no IP, no user agent, no cookie. A download that breaks off and
  resumes counts once; HEAD, 304, 416 and the page count nothing. The admin panel's HOME shows it
  (DOWNLOADS: today, the last 7 days, the newest build); the download page never does. Without
  migration 0010 the downloads work all the same (each logs "the download counter failed") and
  HOME shows no DOWNLOADS. What it cannot tell: a phone that fetches the file in several pieces at
  once counts one start and one finish (the piece that ends the file); a phone that gives up
  half-way counts a start only.

  THE PAGE'S PICTURES (dl/site/): dl/tools/make_site.py makes them from the game's own screenshots,
  key art and emblem (nothing from anywhere else), and the fonts from the game's own, in one
  command; its header says how to capture the screenshots again after the game has changed
  (tests/shots_site.gd and tests/shots_results.gd play the screens with nothing about money on
  them). New pictures need no change to the page: it gives them their places and sizes, and the
  words over the hero stay readable on any picture (design/SERVER.txt WEB LOOK). Then npm test
  (dl/test/page.test.mjs: every file used, the page well under 1.5 MB, src/assets.js current, the
  style sheet true to WEB LOOK).

MATCH SERVER (wa-match, match/; the rules: design/MATCH_SERVER.txt)
  The referee of online matches: wa-match on Cloudflare (rooms of up to 8 players, a Durable Object
  each, and the matchmaker) and the Node host on a machine of its own (BR rooms; MATCH_SERVER.txt
  HOSTS AND STORAGE). With both, the runtime setting match_host says which of them makes the new
  matches (SETTINGS > MATCH SERVER). Not deployed yet, and deployed only on the owner's go: until
  wa-api has a host (the binding MATCH with MATCH_CF_URL, or MATCH_NODE_URL), POST /v1/match/ticket
  answers 503 "match_off" and the game plays as it does today.

  THE KEYS (Worker secrets, npx wrangler secret put <NAME>; never in a file, [vars] or a chat; each
  at least 32 characters):
    MATCH_TICKET_KEY        on wa-api and on each host, the same value (wa-api signs the tickets,
                            the hosts check them)
    MATCH_SERVER_KEY_CF     on wa-api and on wa-match, the same value (the signed requests between
                            them, and the room passes)
    MATCH_SERVER_KEY_NODE   on wa-api and in the Node host's environment, the same value
    MATCH_TICKET_KEY_CF, MATCH_TICKET_KEY_NODE   on wa-api only: what it signs the tickets for that host
                            with, once the host's MATCH_TICKET_KEY is a value of its own (a machine that
                            made its keys itself: house/HOUSE.txt JOINING). Not set: MATCH_TICKET_KEY
  A host without its own key, and wa-api for that host, use the one shared MATCH_SERVER_KEY
  instead, the same on both sides; once a host's own key is set, the shared one is never read for
  it (one rule for both sides: match/src/host/sign.js hostKey). wa-match alone wants its own: without
  MATCH_TICKET_KEY, MATCH_SERVER_KEY_CF or room_pass on it answers every ask "match_off", and its log
  says which of the three is missing (match/src/cf/door.js).

  THE ROOM PASS (the runtime setting room_pass, off by default: SETTINGS > ROOM PASS in the admin
  panel). On: wa-api writes each Cloudflare room's pass into the room's url,
  /v1/match/<room id>_<pass>, and wa-match makes matches. Off: wa-match makes none (its answer to
  every ask is "match_off"); a match that goes on is played to its end, and its players come back to
  it with the url they have. On or off, wa-match knows a room by its url with the pass alone: any
  other url is a 404, and no Durable Object is named. It reads the setting itself from the game's
  database (at most once every 30 s; when it cannot read it and knows no value yet, it counts as on).

  NEW ONLINE MATCHES (the runtime setting match_open, on by default: SETTINGS > NEW ONLINE MATCHES).
  Off, no new match on the match server is begun, free or paid: a ticket for a quick match or a
  custom room, and a paid room of the Unity game made, joined, invited to or started, is refused, 403
  "off" {what: "match", msg}. A MAINTENANCE text closes the same, 503 "maintenance" {msg}. A match
  under way goes on to its end, with every seat it gave and every paid seat, and the Godot game's
  rooms are not touched (SERVER.txt ONLINE MATCHES CLOSED). Before work on the match server: turn it
  off, wait until the matches under way are over (never longer than MM.KEEP_MS, 45 minutes), then
  begin.

  BLOCKS AND FRIENDS ONLY (design MATCH_SERVER.txt TICKETS and MATCHMAKING). A ticket ask may carry
  the player's block list, his DUEL CHALLENGES FROM and his friends (each optional; at most
  MM.BLOCKED_MAX and MM.FRIENDS_MAX ids of match/src/core/matchmaker.js; the ask's cap, src/match.js
  TICKET_MAX, holds 200 blocks; used for that ask only, never stored or logged). A game that keeps a
  longer list goes out only once wa-api and the match server that take it are live. Blocks always
  count: two players who block each other never share a quick room, and a custom room refuses a
  joiner a member blocks or who blocks a member. DUEL CHALLENGES FROM counts only in quick matches
  and only while the runtime setting match_friends_only is on (off by default: SETTINGS > FRIENDS
  ONLY IN MATCHMAKING): FRIENDS ONLY meets only friends, NOBODY gets 403 "nobody". Old games send
  none of it: nothing changes.

  THE HIDDEN NUMBERS. The numbers of the anti-cheat and of the request limits in this repository are
  only the code's own; the live values belong in three optional JSON secrets (npx wrangler secret put
  <NAME>; never in a wrangler.toml [vars] or a file). Each key is optional, and a key that is missing,
  of the wrong type or out of its range keeps the code's own value (one log line names the keys not
  used, never a value). Without the secrets everything works as before. The private notes have the
  values. Before a new one is set it is checked on the cloud phones and in the local match stack: an
  honest phone never reaches it.
    ROOM_LIMITS  wa-match (and the Node host's environment): BUCKET_RATE, BUCKET_DEPTH, FLOOD,
                 WINDOW_S, BAD_TICKS, BAD_VALUES and MEASURE {the aim measures, in ticks, degrees
                 and metres} (match/src/core/limits.js has each key's range).
    AC_RULES     wa-api, and the same on wa-admin (its REPORTS page shows the flags as wa-api counts
                 them): FLAG {R, S, H, A: {n, share}}, SCORE {DECAY, LOW, BAN}, BREAKER {ACCOUNTS,
                 ANY_ACCOUNTS, WINDOW_S, OFF_S, MIN_AGE_D, MIN_MATCHES} (match/src/core/anticheat.js).
                 REPORT_RULES' pooled flags are never looser than AC_RULES' FLAG.
    API_LIMITS   wa-api: RATE, RATE_WINDOW_S, NEW_ACCOUNTS_PER_IP (src/limits.js). The Godot game
                 calls the same wa-api: a value under the public one is stricter for every phone.
                 A mobile company puts thousands of phones behind one address: from the first public
                 day on NEW_ACCOUNTS_PER_IP is 300, only while WELCOME BONUS (signup_bonus) is 0, and
                 wa-watch gets the same number as PER_ADDRESS (watch/README.txt SETTINGS). How often
                 one address may ask for a reinstall copy is not in it: RESTORE_FINDS_PER_IP,
                 src/config.js.
  The ban ladder (1 day, 7 days, for good) stays public: the Privacy Notice states it.
  THE BREAKER: many players banned for one reason within a short time mean a broken build, not
  cheaters. It then lifts those bans, and that reason only kicks for a while (src/match.js
  checkBreaker). How many, within how long and for how long: AC_RULES' BREAKER. MIN_AGE_D and
  MIN_MATCHES say which accounts are established and count towards ACCOUNTS (both 0: every one);
  accounts of any age count towards ANY_ACCOUNTS.
  NO SECRET IN A WRANGLER.TOML (E3): test/wrangler_secrets.test.mjs reads every Worker's wrangler.toml
  and fails when a [vars] table holds anything but the plain switches and addresses (TEST_MODE,
  MAX_ACCOUNTS, WITHDRAW_AUTO_RETURN, CREDIT_ON_RETURN, MATCH_CF_URL, MATCH_NODE_URL, DUEL_GUN,
  MATCH_MAPS), when any secret's name has a value there, or when a value looks like a key or a token. Its
  list of secrets is checked against the names the Workers' code reads. Checked 18 Dec: no wrangler.toml
  holds one.

  DEPLOY
    wa-match has its own list, for the owner's yes: DEPLOY_MATCH_CF.txt (the plan and its limits, the
    two keys, room_pass, wa-match and then wa-api, each with its check; the first match, the price, a
    new version, the way back).
    The Node host: its one command, its keys and its address (MATCH_NODE_URL in wa-api's [vars], with
    MATCH_SERVER_KEY_NODE on wa-api): MATCH_SERVER.txt HOSTS AND STORAGE. The kit that puts it on a
    rented machine: house/HOUSE.txt.
    WHO SAYS THE GUN of a quick 1 v 1: DUEL_GUN, pick (one of its two players; also without it) or deal
    (the server), no secret: in the [vars] of match/wrangler.toml and in the Node host's environment,
    the same word on both.
    WHICH HALLS A CUSTOM ROOM MAY PLAY: MATCH_MAPS, the numbers of the maps, no secret, at the same two
    places; without it the first hall alone. With 3 in the Node host's list ("1,3") it plays MONSOON BAY
    against real players: BAY_START ("12,6") says with how many people a match begins at once, and with
    how many after a minute. Then MONSOON BAY ONLINE (bay_open) on, in the panel.

LIMITS TO KEEP IN MIND (free plan)
  - The plan's Worker requests of a day are for the whole game (Cloudflare's dashboard shows how many
    are used); the lobby poll (every 20 s while the lobby is on screen) is the biggest user.
  - D1: a signed call writes one row (the account's timestamp and rate counter; a GET at most once a
    minute), so the rows written a day grow with the calls. The dashboard shows them too.
  - 10 ms CPU a request: an RSA verify is well under 1 ms; imported keys are cached per isolate; the
    runtime settings are read at most once every 30 s per isolate.
  - The cron settles at most 5 due challenges a run; requests settle the ones they touch anyway.
  - wa-relay: one Durable Object for every phone (WebSocket Hibernation); SCALE.txt says by which
    player count it is to be split. Its hourly alarm reads the retained messages by key ranges and
    checks accounts 400 ids a query. While sockets are signed in, the alarm also comes every 5
    minutes to read their accounts again (the same query: one D1 row for each signed-in account).
  - Each smoke run makes 2 new accounts; the day's new accounts of one IP count them too (429
    "accounts" past NEW_ACCOUNTS_PER_IP).
  - wa-admin's calls count against the same requests of the day (a page is one or two calls). BONUS TO
    ALL is one batch of a few statements, whatever the number of players.
  - wa-dl: a first visit to the page is 6 requests (the page, its style sheet, two fonts, the hero
    and the emblem; each screenshot one more when the page nears it, and on a slow link, where the
    browser looks further ahead, all six come at once: 12) and 1 KV read, a later one 1 request (the
    browser keeps the rest a year); a download is 1 request (a resume 1 more), 1 KV read for the
    manifest and 1 a part, and 2 D1 rows written (the counter). Workers KV on the free plan holds 1 GB
    in all (pack.sh keeps two builds) and takes 1,000 writes and 1,000 deletes a day (pack.sh writes a
    build's parts and the manifest: 5 for an 80 MB APK, and deletes the parts of the build that drops
    out).
  - wa-diag: a crash report is 1 request and 2 D1 queries (at most 15 rows written), under its own
    daily caps (diag/README.txt CAPS); wa-backup: one cron a night (a backup run is 8 or 9 queries, the
    crash prune 1), its bytes bounded by the cron's CPU time (backup/README.txt SIZE).

MONEY SAFETY (how it is built)
  - Every balance change and its ledger row are in one D1 batch (one transaction). The batch starts
    with a conditional "gate" statement that stamps a random token; every other statement runs only
    where that token is stamped, so all of it happens or none of it.
  - A challenge settles once: the state change (started -> done / refunded) is the gate and
    re-checks the votes, the winners and the escrow the decision rested on.
  - A gift is idempotent: the phone's op token is the gift's key; the same op again moves nothing.
    An account never sends more coins than it bought on this account, less what it sent, plus its
    gifts the admin gave back (src/giftrules.js); the welcome bonus, admin coins, prizes, coins
    moved in by RESTORE COINS and gifts got do not add to it. The gift rules' settings (0 = off):
    coins bought less than gift_hold_h hours ago are not sent yet; an account sends gift_min_age_d
    days after it was made, and gift_restore_wait_h hours after RESTORE COINS moved DEPOSIT coins
    into it; a player gets at most gift_receive_max coins a day as gifts; the admin panel can
    switch sending and/or getting gifts off for one account. All of it is checked in the gift's
    gate, with gift_daily_max and gift_amounts as before.
  - The schema refuses negative balances, a second entry for the same player and challenge, and a
    second live entry for a player.
  - Only wa-api, wa-pay and wa-admin write money. wa-relay, wa-match and wa-dl hold the same
    database and write none of it (relay/test/no_money_writes.test.mjs reads their code, and runs
    the relay and the download site against tables that refuse writes); wa-site writes its numbers
    alone, site_days and downloads (site/test/guard.test.mjs); wa-backup only reads it
    (backup/test: through a stand-in that refuses anything but a read); wa-diag has no binding to
    it.
  - Only WINNING coins (prizes) can be withdrawn, and a withdrawal is a request the owner pays by
    hand (there is no payout code). 1 coin = 1 diamond = Rs 1: the packs sell a coin for Rs 1 and
    a diamond withdrawn pays Rs 1. Bought coins are ordinary DEPOSIT coins and pay entry fees
    (ALLOW_PAID_STAKES: the owner's decision; see the LEGAL NOTE in SERVER.txt). HOUSE_CUT must stay
    0: the Worker refuses to start with any other.

PRIVACY
  - No IP address is stored: the per-IP counters keep HMAC-SHA256 under the Worker secret IP_KEY
    of their counter, the IST date and the IP, for the day (src/iphash.js), and the cron deletes
    those rows after two days. Without the key a row tells nothing about its IP, not even to
    someone who tries every address.
  - Recovery codes are shown once; only a hash of each is stored (SHA-256, or with the setting
    recovery_keyed on, HMAC-SHA256 under the Worker secret REC_KEY: MONEY V3 STEP 1 above). Keys,
    signatures, codes and restore blobs are never logged.
  - A restore blob is encrypted on the phone: the server cannot read it, and find answers only the
    blob (never the account), the same 404 for an unknown and a closed account.
  - Which accounts a phone has had (table phones, for coins that stayed behind after a reinstall): a
    code of the phone under the secret IP_KEY (HMAC-SHA256 of the look-up id its reinstall copy is
    filed under, never that id), the player IDs, the first and the last day; at most 5 phones a
    player. DELETE MY DATA deletes every row of his phones, the panel's DELETE those of the account;
    no backup copy has them, no call and no log line tells them. The published Privacy page has to
    say so before this wa-api is live (DEPLOY_MONEY_V3.txt step 2).
  - The relay's own log lines have no IP, key, code or account id (a line when an account uses up
    its daily budget, when RELAY_LIMITS cannot be read, when an alarm run fails or when the hub
    does not answer), and Workers Logs keep no invocation logs; that its log events carry no
    request field either is checked once deployed (DEPLOY step 4: else its logs are turned off).
    It keeps retained messages only as long as SERVER.txt THE RELAY says.
  - A crash report (wa-diag) has no account id, name or IP: the phone scrubs it and the server
    scrubs it again; its daily caps keep only a keyed hash (DIAG_IP_KEY) of the address and the
    IST day (diag/README.txt PRIVACY). REPORT A PLAYER never tells a player who reported him; a
    report (its words and the chat lines its reporter copied) is deleted after 90 days and is in no
    backup copy.
  - A SUPPORT ticket (his words and the answers, the game's version code, the phone's model) is seen
    by the player and the team only. It is deleted 90 days after it was closed and with its account,
    and is in no backup copy. No log line and no audit row has a word of it. Of his IP address only
    the day's count is kept, under the keyed hash above.
  - The download site keeps nothing about who opens it or downloads: no IP, no user agent, no
    cookie, no analytics; its counter is a number per build and per day (DOWNLOAD SITE above).
  - The public website keeps numbers per day, short link and version (SITE.txt 9), the watch totals per
    day (watch/README.txt THE NIGHT COUNT), the match servers how many searched and how long messages
    took (the tables search_slots and net_stats): counts, nothing about who.
