WOLF ARENA TEST WORLD (server/world)
====================================
The whole online side of the game on one machine of our own, for test phones: wa-api, wa-relay and
the match server's Node host (the files of this repository, not a copy of their rules), with an empty
database, keys made on the spot and no money. A test build of the game talks to it and to nothing
else. The deployed Workers, their database, their keys and their players have no part in it: this
world holds none of their keys, and neither its Workers nor its match server can call anything outside
the machine.

FILES
  compose.yaml           the whole world as one text of at most 8,192 characters (the provider's
                         limit): code (fetches one commit, once), npm (the packages of the lock file,
                         once), world, match, front (these three stay), check (once after every start),
                         and fill, six scripted players, only when asked for: COMPANY FOR TWO PHONES below
  world.mjs, main.mjs    the two Workers in workerd, the runtime Cloudflare runs them in, on one local
                         database (the head of world.mjs: what differs from the deployed ones, all of it)
  loopback.mjs           the match server's way to wa-api beside it
  Caddyfile, Caddyfile.common, front.sh
                         the front: Caddy, the only program with a way in from outside
  npm.sh, alive.sh       npm ci into a folder of the volume; a health check without curl
  vps.mjs                THE TOOL: puts the world on a machine through the provider's own API (Hostinger)
  azure.mjs, linode.mjs  the same for a machine at Microsoft Azure (Central India) and at Akamai (Linode,
                         Mumbai), which these two also make: AT ANOTHER PROVIDER below
  cloudflare.mjs         the same without a machine: in a Cloudflare account that is there already.
                         CLOUDFLARE.txt has all about it (what it is, how few matches a day it holds and
                         why); cf_front.js, cf_api.js, cf_relay.js, cf_match.js are its four Workers,
                         cf_day.js and cf_count.js its brake, cf_build.mjs makes them ready,
                         cf_operator.js the robot of a world with money for a test,
                         cf_edge.mjs is check.mjs behind Cloudflare's edge
  azure_setup.sh         what the owner of an Azure account runs once, in Azure's own Cloud Shell
  cloudinit.mjs          what such a machine does by itself at its first start; machine.mjs: what the two share
  many.yaml, procs.mjs   the match server on all cores of a machine: MORE CORES below
  load.yaml              a machine that is there for the load test only: HOW MANY PLAYERS A MACHINE HOLDS below
  extras.mjs             the words --fill and --gun of the tools: COMPANY FOR TWO PHONES below
  check.mjs              THE CHECK: plays the world from outside as two phones would
  match_only.yaml, Caddyfile.match_only
                         for later: a match host of the live game (A MATCH HOST OF THE LIVE GAME below)
  test/                  node --test world/test/*.test.mjs: offline, a few minutes, after npm install

THE ADDRESS
  https://<host>/<gate>, nothing after it. <gate> is 32 random characters. The names of machines with
  a certificate are public, so the gate is what keeps strangers out: treat it as a password. It never
  goes into the repository, a chat, a log, a screenshot or a commit.
    https://<host>/<gate>/v1/...      wa-api (it sees, and the phone signs, the path without the gate)
    wss://<host>/<gate>/mqtt          the relay
    wss://<host>/v1/match/<room>      a match (without the gate: each needs its own signed ticket)
    https://<host>/<gate>/match       how full the match server's processes are: MORE CORES below
    anything else                     404 with an empty body, always the same
  vps.mjs makes the gate at the first up and keeps the address on this computer, in the folder .lonewolf
  of the home folder, readable by its owner only: world.json (what the tool needs) and world.url (the
  address alone, one line: what check.mjs and the build of the test app read; Unity/Tools/AGENTS.txt).
  Lost (another computer, a new session)? status, health and update read it back from the machine. Only
  when it is neither here nor there is a new gate made, and then the test app has to be built again.
  The tools for other providers keep theirs in the same place: one world at a time there, or --file.

THE DAY THE MACHINE IS THERE (with vps.mjs)
  What it takes: a KVM machine of the provider with "Ubuntu 24.04 with Docker" (or one that is bought
  and not set up yet: the tool chooses that system then), Node 22.13 or newer (behind a proxy 22.21) and
  git here, the commit pushed (the machine fetches it itself), and the API token in HOSTINGER_API_TOKEN
  (where a proxy puts it into the requests, nothing: the tool sends a dummy).
    cd LoneWolfArena/server
    node world/vps.mjs machines                the machine as the provider sees it
    node world/vps.mjs plan <commit>           everything up would send, and nothing sent
    node world/vps.mjs up <commit> --go        the whole way: the machine set up if it is new, the
                                               firewall (80 and 443 open, all else shut), the world,
                                               its check on the machine and its check from here
    node world/vps.mjs status                  each part, and what is in the database
  It ends with THE WORLD IS UP, or with what is wrong. The same command again is always safe: what is
  as it should be is left alone. (Where a proxy passes no WebSocket, the check from here leaves the relay
  and the match out and says so: the machine's own check has them.) The test app is built with world.url,
  and two phones can play. That file is there before the world is (at Azure: with THE WORLD IS UP): on a
  machine that still has to set itself up from the first moment, so the build need not wait for THE WORLD
  IS UP.
  Should the check wait on while the three parts are well, the certificate is not there yet: the tool then
  shows the front's own lines, which hold the authority's reason (the name not known yet, port 80 not
  reached, no more for this name this week). The front goes on asking by itself.
  Should the deploy end in an error or leave no container: the variables may not have reached the machine
  (again with --inline), or Docker Hub had no more images for its address today (again with --mirror).

AFTERWARDS
    node world/vps.mjs status                  each part, and how many accounts and matches there are (the
                                               world writes that down when it changed, within a minute)
    node world/vps.mjs health                  the three parts, and whether it answers from outside
    node world/vps.mjs logs [service]          the last lines (they hold no address, key or name)
    node world/vps.mjs metrics [daily|weekly|monthly|6months]
                                               processor, memory, disk; says so when the provider held
                                               the processor back
    node world/vps.mjs update <commit> --go    the same world on another commit: the address and the
                                               database stay (the tool compares, and says so if not)
    node world/vps.mjs firewall [--go]         looks at the firewall (--go: puts it right)
    node world/vps.mjs down --go               the world away with all it keeps. The machine stays, and
                                               so does its cost
  An update stops the old parts before the new commit is there. So a commit that no branch of origin has (as
  far as git here knows: git fetch first) is refused before anything is sent, and one the machine cannot
  fetch, or whose check is not good, is said with the command that brings back what ran before: a commit
  that was there once needs no fetching again.
  A restart of the machine or of a part needs nobody: accounts and results stay, and a match that was
  running goes on when the match server is back within a minute (its phones rejoin by themselves). A
  certificate is asked for once and kept; only down throws it away, and the authority gives a name five
  in a week: down and up again at most a few times a week (update costs none).

THE TOKEN
  It can do everything in the owner's account, also spend money. So vps.mjs holds the whole list of the
  calls it may make (ALLOWED), and refuses anything else before it leaves this computer: no order, no
  payment, no renewal, no upgrade; no machine made again, restored or renamed; no backup or snapshot
  deleted; no password, no recovery mode; no domain, no DNS. It goes to the provider's address only and
  is never printed. The owner makes it with a short life and deletes it when the test is over.
  There is no SSH in any of this: port 22 stays shut. For an emergency the provider's panel has a
  console in the browser.

GOOD TO KNOW
  - Money: buying, paid rooms, withdrawing and gifts are off through the server's own settings, set at
    every start before anything answers; there is no payment gateway, no admin panel, no download site
    and no crash server here. Everything else is as this repository has it, but one number: how many
    accounts one address may make in a day, and this world in all (world.mjs NEW_ACCOUNTS), because test
    phones share an address.
  - Every check on the machine leaves two accounts and one match in the database; with a match server in
    several processes four accounts and two matches for each of them.
  - The front cannot count connections by address (standard Caddy has nothing for it): the gate, its
    timeouts and the limits of its container stand there, and the match server counts its own sockets.
    A caller over IPv6 comes in through Docker's own proxy, so all of them count as one address.
  - A new commit's folder joins the old ones on the volume (2 to 3 MB each); down empties it.
  - Measured in a container of 4 shared processors (22 Dec 2026), each match two phones of check.mjs:
      with                nobody     1 match     5 matches     10 matches
      processor           1 %        9 %         20 %          30 %        (of one processor)
      memory              220 MB     229 MB      242 MB        263 MB
    From nothing to healthy: 39 s, and before that about 165 MB of images; again: about 13 s.
    compose.yaml keeps the three parts together at 1.9 processors and 2 GB at most (many.yaml gives more).

TRYING IT HERE
  Without Docker: the tests (check.test.mjs plays a real match on a whole world, with a stand-in for the
  front). With Docker, the real thing with a certificate of its own making; a file world.env:
    HOST=world.test
    GATE=<24 to 40 random characters of a-z 0-9>
    COMMIT=<all 40 characters of a pushed commit>
    REPO=https://github.com/<owner>/<repository>.git
    CERTS=local_certs
  a file here.yaml, for the check: where that name is, and whom to trust:
    services:
      check:
        extra_hosts: ["world.test:host-gateway"]
        volumes: ["front:/front:ro"]
        environment: { NODE_EXTRA_CA_CERTS: /front/caddy/pki/authorities/local/root.crt }
        entrypoint: [sh, -euc, "until [ -e $$NODE_EXTRA_CA_CERTS ]; do sleep 1; done; exec sh -euc \"$$0\""]
  and then:
    docker compose -p wolf-world -f world/compose.yaml -f here.yaml --env-file world.env up -d
    docker compose -p wolf-world -f world/compose.yaml -f here.yaml --env-file world.env logs -f check
  (80 or 443 taken? HTTP_PORT and HTTPS_PORT in world.env; the address is then
  https://world.test:<HTTPS_PORT>/<gate>. The scripted players: COMPOSE_PROFILES=fill in world.env, and in
  here.yaml a service fill with the same four lines as check.)

AT ANOTHER PROVIDER (azure.mjs, linode.mjs)
  Both make the machine too, from nothing, and have the same habits: only --go sends what changes something,
  the whole list of their calls is in the file (callsOf), 80 and 443 are open and all else is shut, and there
  is no SSH and no password. The machine sets itself up from one start-up text (cloudinit.mjs): Docker from
  Docker's own archive, updates by night, the world, and the world again after every restart.

  MICROSOFT AZURE, Central India. Once, the owner runs azure_setup.sh in Azure's Cloud Shell (its head says
  what it does: an empty resource group with limits on it, mails about the cost, an alarm by mail within
  minutes when much data leaves the machine, a key for 60 days that can change this group and nothing else).
  Then, here, with the directory's id in AZURE_TENANT_ID and the key in AZURE_CLIENT_ID and
  AZURE_CLIENT_SECRET (where a proxy puts them into the login, neither of the two):
    node world/azure.mjs plan <commit>            what up would send, and the price
    node world/azure.mjs up <commit> --go         the whole way, until THE WORLD IS UP
    node world/azure.mjs update <commit> --go     another commit, the same address and database
    node world/azure.mjs status | logs [service] | health | metrics
    node world/azure.mjs sleep --go, wake --go    off and on: asleep only the disk and the address cost
    node world/azure.mjs down --go                all of it away, and nothing costs any more
  It says which kind of account it is. The free one charges no card, and Azure stops everything when its
  credit or its 30 days are over; it may be too small for the machine, and the tool says that too. After 80 GB
  out in a month the machine stops the world by itself (100 GB are free there). No limit at Azure holds what
  a machine sends out, so an account that pays must never be without that alarm: the last line of
  azure_setup.sh says limits=yes mails=yes when all of it is there.
  status then says STOPPED, and up <commit> --go starts it again, for 20 GB more. When Azure has switched the
  subscription off (the free credit is over, a payment is missing), status and down still work: down comes
  first then, because what is still there runs again, and is paid for, once the subscription is good again.
  No secret goes to Azure: the machine makes its gate itself, and the tool reads it sealed.
  The name is the one Azure gives. Let's Encrypt counts the certificates of all names under azure.com
  together, so on some day it may refuse. Then --mail <address> lets Caddy ask a second authority by itself,
  and update <commit> --name sslip --go gives the world another name (the test app is then built again).

  AKAMAI (LINODE), Mumbai. A token with Linodes and Firewalls (read and write) and Events (read), nothing
  else, in LINODE_TOKEN (or a proxy puts it in):
    node world/linode.mjs plan <commit> | up <commit> --go | update <commit> --go | status | health | metrics |
    down --go
  Nothing can be run on a machine there without SSH: so no logs, and no look from inside. update writes the
  commit into the machine's tags, and the machine follows them within a minute; update --fresh makes its disk
  new instead, which --fill and --gun need. It costs the same switched off: only down stops the price.

  CLOUDFLARE, WITHOUT A MACHINE, in an account that is there already. READ CLOUDFLARE.txt FIRST: the live game
  may run in the same account, and then it shares its day with this world.
    node world/cloudflare.mjs usage | plan <commit> | up <commit> --go | update <commit> --go | status |
    health | down --go
  It costs nothing, stands in some minutes and has the same address, check and habits, but it holds only a few
  matches a day and stands in Singapore.
  WITH MONEY FOR A TEST: up or update <commit> --money test --go, only there. Test coins, paid rooms, cups that
  begin every ten minutes, gifts, withdrawals that a robot turns down (nothing is ever paid out), and buying,
  which takes REAL rupees, 1 or 10. --money off takes it back. CLOUDFLARE.txt has a chapter about it.

  ANY OTHER MACHINE with Docker, a name of its own and ports 80 and 443 open runs the same compose.yaml with
  the first four variables (no CERTS, no here.yaml): the certificate is then a real one. The images are there
  for x86 and for Arm (tried on x86 only). Then, from here: node world/check.mjs <a file with the address>.

COMPANY FOR TWO PHONES (--fill, --gun)
  A 4 V 4 begins when eight players search it. Six scripted ones (match/load/fill.mjs) sign up as FILL 1 to
  FILL 6, search it as phones do, play it to its end and search the next one: so two phones are enough. They
  walk, shoot, heal and pick each other up, about as the offline bots of the level NORMAL. They are for a test
  world only: they refuse a server that does not look like one, and nothing of the live game holds them
  (test/kit.test.mjs).
  WHAT THE TEST TAKES
    - two phones with the test app that was built with this world's world.url (THE ADDRESS)
    - a world with room for a 4 V 4: any of these machines. At Cloudflare: CLOUDFLARE.txt, TWO PHONES AND SIX
      SCRIPTED PLAYERS
    - the six: with a word on a machine (1), or from a computer (2). Not both, that would be twelve
  1. ON A MACHINE: up or update with --fill, on the same commit too. It ends with the line COMPANY.
       node world/azure.mjs update <commit> --fill --go            (vps.mjs the same)
       node world/linode.mjs update <commit> --fresh --fill --go   (a new disk: the test accounts are gone then)
     status shows them as fill, and logs fill what they do (there are no logs at Linode).
  2. FROM A COMPUTER with an open network (not behind a proxy that passes no WebSocket) and Node 22.13 or newer,
     in LoneWolfArena/server of the commit the world runs, for any world:
       node match/load/fill.mjs <home folder>/.lonewolf/world.url --again
     world.json beside that file says that it is a test world. Where only world.url was copied to:
     touch <that file>.test. Too strong? --aim weak. It says "searching a 4 V 4: 6 of 8 are there".
  3. THE PHONES search a 4 V 4. Of the eight, the four who searched first are one side:
       both phones on one side      the six first, then the phones, one by one or as a party of two
       one against the other        with (2): one phone searches, then the six are started, then the other phone
                                    searches. Or one phone makes a custom room of 4 V 4, the other goes in on
                                    the other side, and --room <its code> in the place of --again brings the
                                    six; the one who made the room starts it
  4. THE END. (2): Ctrl+C, or kill <its number>: they leave the queue or the match within some seconds. (1): an
     update without --fill takes them away, on the same commit too (at Linode with --fresh). When nobody played
     with them for two hours they leave by themselves; on a machine six new ones come then, until that update.
  THE GUN of a quick 1 V 1: --gun deal, and the server deals it (the match server's setting DUEL_GUN,
  ../README.txt MATCH SERVER): no page to pick on, both have the same gun, another one every two rounds. Five
  matches with it and five without, on two phones, say which one is better. Also only for as long as it is said:
  the next up or update without the word gives the choice back to a player. It works in every one of these
  worlds, at Cloudflare too, and together with --fill.

MORE CORES (--procs N, --cores N)
  One process of the match server uses one core, however many the machine has. With --procs N one process
  takes all calls and N others hold the rooms, each on a core of its own; a match stays in its process to the
  end. Three quarters of the cores are right for N: the front, which everything a player sends and gets goes
  through, and the system need the rest. The address, the game and the database are the same, and without
  the word everything is as it always was.
    node world/linode.mjs up <commit> --cores 4 --go      a machine with 4 cores (or 8) in the place of 2, its
                                                          match server in 3 (or 6) processes. It costs twice
                                                          (or four times) as much: plan says the price
    node world/linode.mjs up <commit> --procs 1 --go      the usual machine with 2 cores
    node world/azure.mjs up <commit> --size Standard_D4als_v7 --procs 3 --go
    node world/vps.mjs up <commit> --procs 3 --go         (this machine is bought with its cores)
  N stays with every update. Another N: update <commit> --procs N --go; at Akamai (Linode) with --fresh too,
  which makes the disk new, so the test accounts are gone then. Back to the way without processes: down, up.
  The tool works out what the two parts may take then (procs.mjs) and lays many.yaml over compose.yaml. At
  most: MATCH_CPUS cores, MATCH_MEM of memory and MATCH_PIDS threads for the match server, FRONT_CPUS cores
  for the front:
      cores   MATCH_PROCS (N)   MATCH_CPUS   MATCH_MEM   MATCH_PIDS   FRONT_CPUS
        2            1              1.5         768m         100         0.35
        4            3              3.5        1404m         172         1.05
        8            6              6.5        2424m         280         2.1
  A process that is 70 % busy, or comes late, takes no new room. When all of them are like that, new players
  hear that the server is full, and the matches that run stay smooth.
  HOW FULL IT IS: https://<host>/<gate>/match, numbers only (rooms, players, busy and late in percent, of each
  process). check.mjs --procs N prints it before and during its matches, plays two for each process, and is
  not good when one of them does not run or took no room; the tools ask it so by themselves.
  BY HAND, on any other machine: a line of the table goes into world.env (MATCH_PROCS=3, MATCH_CPUS=3.5 and so
  on; MATCH_FULL_AT=60 there is another number than 70), and
    docker compose -p wolf-world -f world/compose.yaml -f world/many.yaml --env-file world.env up -d
  The same with match_only.yaml in the place of compose.yaml, but MATCH_MEM=1536m and FRONT_CPUS=0.5 at least:
  that file gives as much already.

HOW MANY PLAYERS A MACHINE HOLDS (linode.mjs load)
  How many play on one machine with no late moment, and whether three processes hold about three times the
  players of one, can only be measured on a machine that does nothing else. One command rents such a machine
  at Akamai (Linode), measures, and gives it back. From LoneWolfArena/server, with the token as for up:
    node world/linode.mjs load <commit>         what it costs, what it makes, what it deletes: nothing is sent
    node world/linode.mjs load <commit> --go    the whole way, about an hour. The commit has to be pushed
    node world/linode.mjs load --away --go      deletes what is left when this computer went away in the middle
  THE PRICE is said first. The machine (world-load, 8 cores) is 0.26 dollars an hour (22 Dec 2026), and every
  hour that is begun counts: two, most likely, about 57 rupees with GST. An account that may not make such a
  machine yet takes --cores 4: half the price, and one process and two are tried.
  WHAT RUNS THERE is match/load/many.mjs: the match server on one half of the cores, phones that play on the
  other. Matches are added until the server comes late: with one process, two and three, for 1 v 1, 4 v 4 and
  100 players. Then the asks for a match alone, and the same phones through the front. No world, no account and
  no key of anybody is on it, and a world that runs beside it is not touched.
  HOW TO READ THE TABLE: "players" played in time; "against 1" is how many times those of one process that is.
  PASS: 2.6 times with three processes, 1.8 times with two. FAIL with a little less than that can be the
  machine and not the server: two of its cores are often two threads of one real core, and those do less than
  two real ones. What it holds is "players" all the same. NOT VALID beside a line: the phones or another
  program took the processor, so that line says nothing about the server. --json <file> keeps the numbers.
  THE MACHINE ALWAYS GOES AGAIN: at the end, after an error, when its answers stop, after Ctrl+C, when the
  window is closed, and after 3 hours whatever it does. Leave this computer on until the last line, NOTHING OF
  THE LOAD TEST RUNS OR COSTS ANY MORE. Did the computer itself go away (no power, no network for an hour), the
  machine may still be there and cost money: load --away --go, or in Cloud Manager: Linodes, world-load, Delete.

A MATCH HOST OF THE LIVE GAME (match_only.yaml: for later, and never without the owner's yes)
  The match server's Node host (design/MATCH_SERVER.txt HOSTS AND STORAGE) behind the same kind of front,
  and nothing else: accounts, coins and the relay stay where they are. vps.mjs does not know this file on
  purpose. Tried with a stand-in for the live wa-api (a wa-api and a database of its own): a ticket, a
  match on this host, its result back at the stand-in. ../house/HOUSE.txt is the kit that does all of this
  on a machine at any provider; this is the order by hand, once there is a yes:
    1. A machine of its own (not the test world's) with a name; 80 and 443 open, all else shut.
    2. The keys: ../README.txt MATCH SERVER, THE KEYS. MATCH_TICKET_KEY is the one wa-api signs with;
       MATCH_SERVER_KEY_NODE is new and random, the same on wa-api and here. They go into the machine's
       variables and into Worker secrets, never into a file of the repository or a chat.
    3. match_only.yaml with HOST, COMMIT, REPO, MATCH_API_URL and the two keys. CHECK: https://<host>/
       answers 404, and a POST to /v1/mm that is not signed 401.
    4. wa-api: MATCH_NODE_URL = https://<host> in its [vars], and deployed. From then on it asks this
       host for the rooms that belong on it.
    THE WAY BACK: MATCH_NODE_URL out again and wa-api deployed; the rooms that run play to their end,
    then the machine can stop.
