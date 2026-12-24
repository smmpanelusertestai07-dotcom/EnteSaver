THE WATCH (wa-watch)
====================
One person and one agent run this game, and both sleep. This Worker does not: every five minutes, day and night, it looks
whether everything answers, whether the coins fit the book and whether anything waits too long. It remembers what it saw in
a small database of its own, writes to the owner when something is wrong, and counts every night how the day was.

It only looks. Every statement it sends to a database of the others is a SELECT (src/only_read.js lets nothing else out),
and what it asks an address changes nothing there. It never switches anything off or on: that stays with the owner.
test/never_writes.test.mjs holds this, over a whole day of runs against databases full of rows.

It costs nothing: it stays inside Cloudflare's free plan (WHAT IT COSTS) and needs no other service that wants money.

FILES
  wrangler.toml          the Worker, its one cron, its four databases (three only read) and the Workers it asks
  src/index.js           the handlers: the run, /ok/<word>, /numbers; everything else is 404
  src/run.js             one run: which checks are due, their looks, what is kept, the call
  src/look.js, say.js    what a check works with, and what it can say
  src/only_read.js       the databases of the others, for reading only
  src/checks/            the checks, one file each; all.js is the list, the most important first
  src/state.js           a look becomes a row: bad how often in a row, since when, how long it cannot tell
  src/call.js, words.js  who is told what, and when; the sentences
  src/night.js           the night count
  src/ok.js, numbers.js, http.js   the two pages: for an alarm outside, and for the agent
  migrations/            the watch's own database: checks, speeds, marks, troubles, words, nights
  tools/pulse.mjs        twelve lines from /numbers for a person
  tools/words.mjs        the sentences in the owner's language
  test/                  node --test watch/test/*.test.mjs (offline, made-up databases with the real migrations, every
                         clock from outside); local.mjs is run by hand (WHAT IT COSTS)

HOW IT DECIDES
  A look says ok, bad, off (what it looks at is not set up, or the owner closed it) or "cannot tell". A check that throws,
  or takes longer than 100 seconds, cannot tell, and all the others go on. What does not answer is asked once more half a
  minute later before the look is bad; an answer that takes more than 3 seconds is "slow". Runs whose moments are less than
  four minutes apart (one that Cloudflare began twice, many that waited) are one: only the first of them looks and writes.
  A trouble is one that was bad in two looks in a row. It becomes one message: what is wrong, since when, how bad, what
  there is to do. The same trouble again after 6 hours at the earliest (12, 24 or 72 where nothing gets worse in between),
  and one silent line when two looks in a row are good again. When an important one was over and comes back, it is a new one
  once it has lasted 20 minutes: the players' places can be used up twice in a day, and the last word must not be that all is
  well. One that comes and goes every ten minutes stays one message in 6 hours. What the owner closed meanwhile (MAINTENANCE,
  the website paused) ends without a word: nobody can say that it is well. What only falls with something else is not told by
  itself: no login while the accounts server is down is one message, not two.
  From 00:30 to 07:30 in India only money, login and the match server are told ("night" below). What is still wrong at
  07:30 is told then.
  "Important" below means: the page for the alarm outside is red while this check is (THE ALARM OUTSIDE).

WHAT IT CHECKS, AND WHY
  name         every    what it looks at                                            important  night
  api          5 min    the accounts server says its status                         yes        yes
  login        5 min    a phone nobody knows is looked up in the database: the      yes        yes
                        status above answers even when the database does not
  match        5 min    the match server the owner's setting points to (at          yes        yes
                        Cloudflare, or a machine of ours) refuses an unsigned
                        ask at its door, as one that plays does
  relay        5 min    friends, chat, rooms with friends                           yes        -
  pay          5 min    the page where the payment company tells us of a payment    yes        yes
  site         5 min    the website, by its public name and its certificate         yes        -
  file         15 min   the download button leads to an Android app, and one byte   yes        -
                        of it at another place each time is there
  ledger       60 min   all coins the players hold, and the entries under way, are  yes        yes
                        what the book says was ever given out (the rule of the
                        server's own check, test/helpers.mjs audit)
  coins        5 min    the same for each player whose coins moved since the last   yes        yes
                        look
  payments     5 min    orders that are due to be asked about are asked about, and  -          yes
                        the payment company answers
  rooms        5 min    no room with an entry goes on a quarter of an hour after    yes        yes
                        its end
  orphans      3 hours  money that came in for an account that was deleted          -          -
  withdrawals  5 min    none waits longer than a day                                -          -
  accounts     5 min    a new player can come in: the accounts there are, and the   when full  when full
                        owner's PLAYER LIMIT (from 80 percent on)
  networks     60 min   no network has used up its new accounts of today, or the    -          -
                        look-ups by which a game installed again gets its level back
  matchfull    15 min   the match server at Cloudflare is under 80 percent of the   -          -
                        rooms it may have at once and may make in a day
  matchlate    15 min   the matches of the last hour kept time and were not called  -          -
                        off
  matchouts    15 min   players were not put out of matches by mistake              -          -
  searches     5 min    not more than half of the searches of the last half hour    -          -
                        were given up (the match servers count them)
  machine      5 min    a match machine of ours says that it is well                -          -
  crashes      15 min   not twice as many crashes for each player as in the last    -          -
                        seven nights (before that: 2 for 100 players), and no new
                        kind that comes again and again
  requests     30 min   the free plan's day: requests, rows read, rows written,     -          -
                        under 80 percent
  tickets      15 min   players who wrote to us have an answer within a day, and    -          -
                        not many of them write about the same thing
  backup       6 hours  the weekly copy of the database (../backup) is not older    -          -
                        than eight days
  night        60 min   by one o'clock the day before is counted                    -          -
  domain       a day    the website's name is paid for, for 21 days at least        -          -
  eyes         5 min    the watch sees: no important check in the dark for half an  -          -
                        hour, no other one for a day
  Why these: the first nine are the ways a player gets the game, comes in, plays and keeps the coins; when one of them fails,
  nobody can do that until somebody repairs it. With payments, rooms, orphans and withdrawals somebody's money waits. With
  accounts, networks, the match checks and searches players are turned away though everything answers. The rest warns before
  something ends, or says that nobody looks.

WHAT EACH MESSAGE MEANS, AND WHAT THE AGENT DOES THEN
  At first the owner hands a message on to the agent; later it may wake the agent by itself. The agent looks at /numbers (is
  it still so, since when, what else is red), finds the cause and proposes the repair. A setting, a deploy or a correction of
  coins comes only after the owner's yes. Every command is run in the folder of the Worker it is about.
  api down, login down: npx wrangler tail wa-api and npx wrangler deployments list. Right after a deploy: npx wrangler
      rollback. The login alone: does the database answer (npx wrangler d1 execute wolf-arena --remote --command "SELECT
      1"), is a migration missing (npx wrangler d1 migrations list wolf-arena --remote). Everything at once: the free plan's
      day is used up (requests), or Cloudflare itself has trouble.
  api slow, login slow: which statement is slow: npx wrangler d1 insights wolf-arena.
  match down, off, slow: the match server's log. off: it lacks a key or a setting, and its log says which. A machine of
      ours: ask it for its state (../house). When the other match server is well, propose to the owner to change MATCH
      SERVER in the panel's SETTINGS. When there is no other one, propose NEW ONLINE MATCHES: off, until this one is
      back: so nobody pays for a room that cannot be played. This check rests while it is off.
  relay down, slow: npx wrangler tail wa-relay; right after a deploy: rollback.
  pay down, slow: the same with wa-pay. No payment is lost meanwhile: the accounts server asks about every order by itself.
  site down, certificate, slow: the website's Worker and its name at Cloudflare. A certificate renews by itself; when it did
      not, the entries of the name are wrong. Down here, but it opens on a phone: Bot Fight Mode is on for the name (Security,
      Bots). It turns programs away, this one too, and knows no exception: it has to be off.
  file down, broken, slow: the file's entry at the website and its parts; then the upload again.
  ledger more, less; coins off: nobody changes a balance by hand. Find the accounts whose coins are not the balance of their
      last row in the ledger, and the first row where it went wrong. Repair the cause, then correct with rows of their own,
      after the owner's yes. Until then no withdrawal is paid.
  payments late: the accounts server's five-minute job stands still: its log says which part failed.
  payments silent: the payment company does not answer. Nothing to do: the orders are asked about again by themselves.
  rooms stuck: the same five-minute job, its part "rooms"; or one room that it cannot decide: ROOMS in the panel shows it.
  orphans waiting: the owner's: HOME, PAYMENTS TO REFUND.
  withdrawals waiting: the owner's: WITHDRAWALS.
  accounts full, near: the owner's: SETTINGS, PLAYER LIMIT.
  networks used_up: a higher NEW_ACCOUNTS_PER_IP in the accounts server's secret API_LIMITS, and the same number here as
      PER_ADDRESS.
  networks look_ups: a higher RESTORE_FINDS_PER_IP in the accounts server's code (../src/config.js), no secret has it; then
      the accounts server and this Worker are deployed again, for both read it there.
  matchfull day, rooms: a higher number in the settings of the match server at Cloudflare, after a look at what it costs.
  matchlate called_off, late: the match server's log and load. After a new version of it: the one before.
  matchouts mistake: for which reason, and in which version of the game. The accounts server has let the players back in
      already.
  matchouts many: the same, before the server took it for a mistake. When it was one, a block is taken back in the panel:
      REPORTS, the player, LIFT.
  searches given_up: how many play at this hour, and whether matches are made at all.
  machine unwell, slow: ask the machine for its state (../house): it says what is wrong.
  crashes many, kind: the crash reports (../diag): what they have in common, a version or a phone. The day's count begins
      anew at midnight: "many" is over only once enough players came in the new day to show it.
  requests requests, reads, writes: the owner's: the paid plan. The agent looks which Worker or which statement it was.
  tickets many: read them first: mostly there is one cause for all.
  tickets old: write the answers; the owner sends them.
  backup old, none: the log of wa-backup (../backup/README.txt).
  night missing: the log of this Worker.
  domain ends: the owner's: pay for the name.
  eyes blind: /numbers says which checks are in the dark: mostly a table or a setting that is not there after a deploy.

THE ALARM OUTSIDE
  The bot can be off, and this Worker can stand still: then no message comes. So there is a second way. GET (or HEAD)
  /ok/<OK_WORD> answers 200 "ok" only while every important check is well and has looked lately; else 503 and one word: the
  name of a check, "stale" (nobody has looked for more than 12 minutes) or "memory" (its database does not answer). A free
  service that looks at an address every five minutes and calls the owner's phone by an app of its own is enough. The word
  is a secret: whoever has the address can see whether we are well, and nothing else.

THE NIGHT COUNT
  Every day in India becomes one row a number in the table nights, only totals: players of the day, new ones, how many of
  those who began 1, 3, 7, 14 and 30 days before were here, matches by mode and how they ended, rooms with an entry and their
  sum, downloads and visits by source, crashes, tickets, searches. src/night.js has every name.
  Who came back can only be counted at the day's end, because the database keeps nothing but each player's last visit. So
  that is the first thing the run at 00:00 does. Later it is a little too high: 0.2 percent after a minute, 0.8 after five.
  The rest is counted at 00:35, when the last room of the day is over.
  Twice: the first count stays. Late (a run that begins four minutes after its time goes by the clock): right as long as at
  most 1 in 100 of the day's players was here again after midnight, up to 1 in 10 it is marked "late", past that "missing".
  Not at all for some days: up to seven days back everything that is written down by day is counted, and who came back is
  marked "missing". The first day is the one the watch begins on.

THE NUMBERS FOR THE AGENT
  GET /numbers with the secret NUMBERS_KEY in the header x-watch-key: the nights of the last 35 days, what is marked in them,
  every check, the troubles, how fast the others answered, the last run, and which settings are there (their names). Nothing
  about a person. One answer is good for a minute. Without the secret set, or with another one, the page does not exist.
  WATCH_URL=... WATCH_KEY=... node watch/tools/pulse.mjs   prints twelve lines of it: the last day against the day before and
  the same weekday before, each with how far chance alone moves it (a smaller change means nothing), what is red now, what is
  missing.

SETTINGS (all optional, all set with  npx wrangler secret put <NAME>  in this folder, none ever in a file or a chat)
  CALL_BOT, CALL_CHAT     the bot's key and the number of its chat with the owner (THE BOT). Without both nothing is sent.
  OK_WORD                 the word of the page for the alarm outside: 16 to 128 letters, digits, - and _
  NUMBERS_KEY             the agent's secret for /numbers: 32 or more. Both are made with
                          node -e "console.log(require('crypto').randomBytes(24).toString('hex'))"
  SITE_URL                the website's address, https:// and no path. Without it the checks site, file and domain are off.
  MATCH_NODE_URL          the address of a match machine of ours, the same as the accounts server has. Without it: none.
  CF_ACCOUNT, CF_READ     the number of the Cloudflare account and a key that may only read its statistics (My Profile, API
                          Tokens, Create Custom Token: Account, Account Analytics, Read). Without both the check requests
                          is off.
  PLAN                    paid: with the paid plan there is no day's portion, and the check requests is off.
  PER_ADDRESS             how many new accounts one network may make in a day, when the accounts server has another number
                          than its code.

PUTTING IT ONLINE
  Every command in this folder, server/watch. After the accounts server, the relay, the pay page and the migrations of the
  game's database are live.
  1. npx wrangler d1 create wa-watch               prints a database_id: it goes into wrangler.toml, binding WATCH
  2. npx wrangler d1 migrations apply wa-watch --remote
  3. npx wrangler deploy                           says the address. Within 15 minutes the first run is there.
  4. The secrets: SITE_URL, OK_WORD and NUMBERS_KEY first, the bot's two when the bot is there.
  5. The owner's language, when it is not English (below).
  6. Look: node tools/pulse.mjs has to say RED NOW nothing. After an hour every check has looked once.
  7. Try the call: DELETE FROM marks WHERE k = 'hello' (npx wrangler d1 execute wa-watch --remote --command "..."): within
     five minutes the bot says again that it is awake.
  8. The alarm outside gets https://<the address>/ok/<OK_WORD>, asked every five minutes.
  9. The panel's HOME shows what it saw: the database_id of step 1 into the block WATCH of ../admin/wrangler.toml, the #
     before its lines away, and npx wrangler deploy in ../admin.
  Back: npx wrangler delete takes the watch away. Nobody else needs it, and its database stays. (Was step 9 done: the # back
  before the block WATCH and a deploy of ../admin, or HOME says that the watch is asleep.)
  Later: when the match server at Cloudflare is online, take the # away from its binding MATCH in wrangler.toml and deploy
  again (a binding to a Worker that is not there stops the deploy). Until then the check match says "off", and nobody is told
  when there is no match server.
  After the game got its database back from a copy (../backup/README.txt RESTORE DRILL): the new database's id goes into
  wrangler.toml here too, binding DB, then deploy again. Else this Worker goes on watching the old one, where nothing happens
  any more. It sees by itself that the book is another one and adds it up anew.
  Only one watch: a second one beside it would tell the owner everything twice. The free plan has five crons for the whole
  account; this one takes one of them.

THE BOT (eight minutes on a phone; the owner does it, for the key is seen only once)
  1. In Telegram open the chat with BotFather (the one with the blue tick) and send /newbot. It asks for a name and for a
     user name that ends in "bot", and then gives the key.
  2. Open the new bot's chat and press START: a bot cannot write to somebody who never wrote to it.
  3. In the phone's browser: https://api.telegram.org/bot<the key>/getUpdates . The number after "chat":{"id": is the chat.
  4. In the Cloudflare dashboard: Workers & Pages, wa-watch, Settings, Variables and Secrets: CALL_BOT and CALL_CHAT, both of
     the type Secret. Within five minutes the bot says that the watch is awake.
  A key that was seen by anybody else: /revoke at BotFather, and the new one goes to the same place.
  node tools/pulse.mjs says under RED NOW when the bot does not reach the owner. 401 or 404: the key is wrong. 400: the number
  of the chat is. 403: START was never pressed, or the bot is blocked. No answer, 429 or 5xx: the next run tries again.

THE OWNER'S LANGUAGE
  The sentences stand in the checks in English. For another language: node tools/words.mjs lists them all, as name = text.
  Translate the lines into a file that stays out of this repository, then
    node tools/words.mjs <file> > out.sql          says what is wrong in the file, and what is missing
    npx wrangler d1 execute wa-watch --remote --file out.sql
  What has no line is said in English. The line "agent" is what the owner reads when there is nothing for them to do: as long
  as the agent is not woken by the watch it should ask them to hand the message on; change it when it is.

WHAT IT CANNOT SEE
  - Whether a match feels good. It sees matches that were called off, steps that came late and players who left; and a match
    only when it has ended.
  - How many rooms the match server at Cloudflare has at this moment: it tells only who has its key, and that key can do more
    than ask. matchfull counts the matches that ended, so it is a little behind.
  - Every search for a match. A match server tells its counts with its answers (../match/src/host/searches.js), so
    the last ones before it starts again are lost. They stand in search_slots in the game's database: slot (unix time / 10
    minutes), host (cf, node), mode, begun, seated, gone, wait_s (the seconds those who got a seat waited, together), key
    (slot, host, mode).
  - How many days a certificate has left: no Worker can read that. A broken one shows at once (site), and a machine of ours
    counts its own days (machine).
  - Until when the website's name is paid for, where its registry does not tell: then the check domain is off, and a line in
    the owner's calendar has to do.
  - A player who moves to a new phone gets a new account: they count as a new player, and as one who did not come back.
  - Phones that cannot reach us at all. The website and the servers are asked from inside Cloudflare, not from a phone in
    India.
  - Messages of the bot that were taken but never read.

WHAT IT COSTS (measured on 23 December 2026)
  The free plan gives a run 10 ms of processor time and 50 calls, and the whole account a day 100,000 requests, 5,000,000 rows
  read and 100,000 written.
  Processor   in Node, with every answer canned, on a busy machine: 1.2 ms in the middle, 95 of 100 runs under 5 ms, the
              first run of a new copy 7 ms. Waiting for an answer does not count. So that it stays there, at most three of the
              rarer checks look in one run: their work is spread over the hour.
  Calls       at most 22 in a run: all that is asked of a database in the same moment is one call.
  Requests    about 1,200 a day, 1 percent of the free plan's: each run is one (288), the website is asked by its public name
              (about 600), and the alarm outside asks here (288). The other Workers are asked from inside, which costs none.
  Rows        node watch/test/local.mjs 10000 (from server) is a whole day in Cloudflare's own runtime on this machine, with
              10,000 accounts, 3,700 players that day and 4,000 matches: 455,000 rows read, 9 percent of the free plan's day.
              The night count is 18,214 of them: every account once, and the matches and rooms of the day. The very first run
              reads the whole book once (147,000 rows, with 120,000 in it), and so does one after a sum that did not fit.
              Written: 25 a run, about 7,100 a day, all in its own database.
              With 100,000 accounts and 36,600 players that day: the very first run 1.4 million rows in 1.3 seconds, the run
              at midnight 211,000 in 0.7, and a whole day about 4.2 million (every account is read once an hour, for the sum
              of all coins). That is most of the free plan's day; so many players need the paid plan long before that.
