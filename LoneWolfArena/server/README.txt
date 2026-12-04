WOLF ARENA SERVER (wa-api, wa-relay, wa-pay)
============================================

The backend of ../design/SERVER.txt (which is the spec): guest accounts, the two wallets (WINNING,
DEPOSIT), PAID CUSTOM challenges, BUY COINS, withdrawal requests, gifts, restore after a reinstall,
the owner's runtime settings, and the game's own MQTT relay. Cloudflare Workers (free plan) + one D1
database. Plain JavaScript ES modules, no runtime dependencies; wrangler is the only (dev)
dependency. The .gdignore keeps Godot out of this folder: none of it goes into the APK.

FILES
  wrangler.toml              Worker "wa-api": D1 binding DB (database "wolf-arena"), [vars] TEST_MODE
                             and MAX_ACCOUNTS, the cron (every 5 minutes)
  migrations/0001..0006      the schema, applied in order (SERVER.txt TABLES)
  src/index.js               the router (fetch: the routes and their gates) and the cron (scheduled)
  src/config.js              every constant and the runtime settings' defaults (SERVER.txt CONSTANTS)
  src/settings.js            the runtime settings: one check per key, the defaults, the 30 s cache
  src/auth.js                signatures, timestamps, the rate limit, the key cache
  src/accounts.js            status, hello (the welcome bonus), me, lobby, recover
  src/challenges.js          the open list, create, the challenge page, join, leave, cancel,
                             invite, start, beat, result
  src/settle.js              the decision rule, refunds, payouts, the sweep
  src/pay.js                 buy (TranzUPI), an order's state, the webhook, /v1/tx and its reasons
  src/withdraw.js            withdrawal requests (WINNING coins only)
  src/gift.js                gifts between players (DEPOSIT coins only)
  src/restore.js             restore after a reinstall
  src/http.js, src/util.js   answers, the body cap, JSON; hashes, base64, IST days, input checks
  relay/                     Worker "wa-relay" (relay/wrangler.toml: the D1 binding, the Durable
                             Object Hub): src/index.js the entry, src/hub.js the Durable Object
                             (login, rules, retained messages, the retention alarm), src/mqtt.js the
                             packets and the topic rules
  pay/                       Worker "wa-pay": the payment webhook's own address (pay/src/index.js)
  test/*.test.mjs            wa-api's tests (a D1 stand-in on node:sqlite, real RSA keys)
  relay/test/*.test.mjs      the relay's tests (stand-ins for the Durable Object's storage, sockets
                             and alarm; the game's own packets)
  pay/test/*.test.mjs        wa-pay's tests
  tools/smoke.mjs            walks the API (and with --relay the relay) against running Workers the
                             way two phones would

NEEDS
  Node 22.5 or newer (node:sqlite for the tests). npm install once (wrangler, into node_modules/,
  which git ignores).

TEST
  cd LoneWolfArena/server
  npm install
  npm test
  (= node --test test/*.test.mjs relay/test/*.test.mjs pay/test/*.test.mjs: offline, under a minute)
  The tests drive the real fetch handler and cron against an in-memory SQLite copy of the schema,
  with a fake clock: the money rules after every scenario (test/helpers.mjs audit: balances = the
  ledger, WINNING within coins, nothing made or lost by a match), the two wallets, no double pay or
  refund, races, timeouts, the decision rule, signatures, replays, limits, input checks, every
  runtime setting, restore, gifts, the welcome bonus, and migration 0006 on a database that has
  0001-0005 data in it. For the relay: the packets, the topic rules, login, the limits, retained
  messages, fan-out and the retention alarm, with the game's own subscriptions.

RUN LOCALLY (nothing here touches the deployed Workers or their database)
  npx wrangler d1 migrations apply wolf-arena --local        (a local copy of the database; again
                                                             after a new migration)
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

DEPLOY (the integrator; needs a Cloudflare login: npx wrangler login)
  The order matters: the database first, then wa-api, then wa-relay.
  1. The database exists already (database_id in the wrangler.toml files). Only when starting over:
       npx wrangler d1 create wolf-arena     and put the printed database_id into wrangler.toml,
       relay/wrangler.toml and pay/wrangler.toml.
  2. npx wrangler d1 migrations apply wolf-arena --remote
     The live database is at 0005: this applies 0006 (the tables config, restores and gifts, the
     withdrawals' note and by, the ledger's note and new kinds; every existing row is kept). The
     running wa-api works on with it; the new wa-api needs it, so it comes first.
  3. npx wrangler deploy                                     (wa-api)
     TEST_MODE and MAX_ACCOUNTS come from [vars] in wrangler.toml ("true" gives start and daily
     coins). TRANZUPI_KEY is a Worker secret (npx wrangler secret put TRANZUPI_KEY), never a file.
  4. cd relay && npx wrangler deploy                         (wa-relay)
     Its first hourly alarm deletes the retained messages older than 7 days, the chat lines older
     than chat_keep_h (24 h), and those of accounts that are closed or gone.
  5. node tools/smoke.mjs https://wa-api.wolfarena.workers.dev --live --relay wss://wa-relay.wolfarena.workers.dev/mqtt
     It makes two accounts on the live server: they count against max_accounts (100) and get the
     welcome bonus. Skip it when the accounts are needed for players. On the relay it uses only
     its own two accounts' topics and deletes its card again.
  wa-pay (pay/) is deployed on its own (cd pay && npx wrangler deploy).
  Later schema changes: a new migrations/000N_*.sql file, then step 2 again. Never edit an applied
  migration.
  The runtime settings need no deploy: a row in the table config (the admin panel) is everywhere
  within about 30 s.

LIMITS TO KEEP IN MIND (free plan)
  - 100,000 Worker requests a day for the whole game; the lobby poll (every 20 s while the lobby is
    on screen) is the biggest user.
  - D1: every signed call writes one row (the account's timestamp and rate counter), so about
    100,000 rows written a day is the real ceiling, the same order as the request limit.
  - 10 ms CPU a request: an RSA verify is well under 1 ms; imported keys are cached per isolate; the
    runtime settings are read at most once every 30 s per isolate.
  - The cron settles at most 5 due challenges a run; requests settle the ones they touch anyway.
  - wa-relay: one Durable Object for every phone (WebSocket Hibernation), at most 2000 sockets; its
    hourly alarm reads the retained messages by key ranges and checks accounts 400 ids a query.
  - Each smoke run makes 2 new accounts; one IP may make 20 a day (429 "accounts" after that).

MONEY SAFETY (how it is built)
  - Every balance change and its ledger row are in one D1 batch (one transaction). The batch starts
    with a conditional "gate" statement that stamps a random token; every other statement runs only
    where that token is stamped, so all of it happens or none of it.
  - A challenge settles once: the state change (started -> done / refunded) is the gate and
    re-checks the votes, the winners and the escrow the decision rested on.
  - A gift is idempotent: the phone's op token is the gift's key; the same op again moves nothing.
  - The schema refuses negative balances, a second entry for the same player and challenge, and a
    second live entry for a player.
  - Only WINNING coins (prizes) can be withdrawn, and a withdrawal is a request the owner pays by
    hand (there is no payout code). Bought coins are ordinary DEPOSIT coins and pay entry fees
    (ALLOW_PAID_STAKES: the owner's decision; see the LEGAL NOTE in SERVER.txt). HOUSE_CUT must stay
    0: the Worker refuses to start with any other.

PRIVACY
  - No IP address is stored: the per-IP counters keep SHA-256(ip|IST date|salt) for the day, and
    the cron deletes those rows after two days.
  - Recovery codes are shown once; only their SHA-256 is stored. Keys, signatures, codes and
    restore blobs are never logged.
  - A restore blob is encrypted on the phone: the server cannot read it, and find answers only the
    blob (never the account), the same 404 for an unknown and a closed account.
  - The relay logs nothing; it keeps retained messages only as long as SERVER.txt THE RELAY says.
