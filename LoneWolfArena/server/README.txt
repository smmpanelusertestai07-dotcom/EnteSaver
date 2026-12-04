WOLF ARENA SERVER (wa-api)
==========================

The backend of ../design/SERVER.txt (which is the spec): guest accounts, coins and PAID CUSTOM
challenges. One Cloudflare Worker (free plan) + one D1 database. Plain JavaScript ES modules, no
runtime dependencies; wrangler is the only (dev) dependency. The .gdignore keeps Godot out of this
folder: none of it goes into the APK.

FILES
  wrangler.toml              Worker "wa-api", D1 binding DB (database "wolf-arena"), TEST_MODE,
                             the cron (every 5 minutes)
  migrations/0001_init.sql   the schema (accounts, challenges, entries, ledger, ip_days)
  src/index.js               the router (fetch) and the cron (scheduled)
  src/config.js              every constant (SERVER.txt CONSTANTS)
  src/auth.js                signatures, timestamps, the rate limit, the key cache
  src/accounts.js            status, hello, me, lobby, recover, buy
  src/challenges.js          the open list, create, the challenge page, join, leave, cancel,
                             invite, start, beat, result
  src/settle.js              the decision rule, refunds, payouts, the sweep
  src/http.js, src/util.js   answers, the body cap, JSON; hashes, base64, IST days, input checks
  test/*.test.mjs            node --test suites (a D1 stand-in on node:sqlite, real RSA keys)
  tools/smoke.mjs            plays one paid challenge against a running Worker

NEEDS
  Node 22.5 or newer (node:sqlite for the tests). npm install once (wrangler, into node_modules/,
  which git ignores).

TEST
  cd LoneWolfArena/server
  npm install
  npm test
  (= node --disable-warning=ExperimentalWarning --test test/*.test.mjs)
  The tests drive the real fetch handler and cron against an in-memory SQLite copy of the schema,
  with a fake clock: money conservation, no double pay or refund, races, timeouts, the decision
  rule, signatures, replays, limits and input checks.

RUN LOCALLY
  npx wrangler d1 migrations apply wolf-arena --local        (once: a local copy of the database)
  npx wrangler dev --local --port 8787 --test-scheduled
  node tools/smoke.mjs http://127.0.0.1:8787
  curl "http://127.0.0.1:8787/__scheduled?cron=*/5+*+*+*+*"   (runs the cron once)
  The game uses it with the environment variable LW_SERVER_URL=http://127.0.0.1:8787 (an Android
  phone on the same network needs the computer's address and --ip 0.0.0.0).

DEPLOY (needs a Cloudflare login: npx wrangler login)
  1. The database exists already (database_id in wrangler.toml). Only when starting over:
       npx wrangler d1 create wolf-arena     and put the printed database_id into wrangler.toml.
  2. npx wrangler d1 migrations apply wolf-arena --remote
  3. npx wrangler deploy
     (TEST_MODE comes from [vars] in wrangler.toml; "true" gives start and daily coins.)
  4. node tools/smoke.mjs                      (default: https://wa-api.wolfarena.workers.dev)
  Later schema changes: a new migrations/000N_*.sql file, then step 2 again. Never edit an applied
  migration.

LIMITS TO KEEP IN MIND (free plan)
  - 100,000 Worker requests a day for the whole game; the lobby poll (every 20 s while the lobby is
    on screen) is the biggest user.
  - D1: every signed call writes one row (the account's timestamp and rate counter), so about
    100,000 rows written a day is the real ceiling, the same order as the request limit.
  - 10 ms CPU a request: an RSA verify is well under 1 ms; imported keys are cached per isolate.
  - The cron settles at most 5 due challenges a run; requests settle the ones they touch anyway.
  - Each smoke run makes 2 new accounts; one IP may make 20 a day (429 "accounts" after that).

MONEY SAFETY (how it is built)
  - Every balance change and its ledger row are in one D1 batch (one transaction). The batch starts
    with a conditional "gate" statement that stamps a random token; every other statement runs only
    where that token is stamped, so all of it happens or none of it.
  - A challenge settles once: the state change (started -> done / refunded) is the gate and
    re-checks the votes, the winners and the escrow the decision rested on.
  - The schema refuses negative balances, a second entry for the same player and challenge, and a
    second live entry for a player.
  - Coins are free (welcome + daily, test mode only). ALLOW_PAID_STAKES is false and the Worker
    refuses to start if it is changed: see the LEGAL GUARD in SERVER.txt.

PRIVACY
  - No IP address is stored: the per-IP account counter keeps SHA-256(ip|IST date|salt) for the
    day, and the cron deletes those rows after two days.
  - Recovery codes are shown once; only their SHA-256 is stored. Keys, signatures and codes are
    never logged.
