-- CUPS (src/cups.js, design/CUPS.txt): tournaments that run by themselves, 1 against 1. Off until the owner turns the
-- runtime settings `cups` and, for a cup with an entry, `cups_paid` on. New tables only: nothing else changes. A row is
-- only ever added or moved forward, never deleted.

CREATE TABLE cups (
  cid TEXT PRIMARY KEY,                  -- 16 lowercase hex, random
  name TEXT NOT NULL,
  kind TEXT NOT NULL CHECK (kind IN ('league', 'knockout')),
  start INTEGER NOT NULL,                -- unix ms
  ends INTEGER NOT NULL DEFAULT 0,       -- a league makes no new pair from then on (a knock-out: 0)
  entry INTEGER NOT NULL DEFAULT 0 CHECK (entry IN (0, 10, 20, 50)),   -- coins; 0: a free cup, no coin ever moves
  house INTEGER NOT NULL DEFAULT 10 CHECK (house BETWEEN 0 AND 30),    -- % of what came in that the game keeps
  least INTEGER NOT NULL CHECK (least >= 2),
  most INTEGER NOT NULL CHECK (most >= least AND most <= 64),
  state TEXT NOT NULL DEFAULT 'open' CHECK (state IN ('open', 'set', 'run', 'done', 'paid', 'off')),
  why TEXT NOT NULL DEFAULT '',          -- off: few | nobody | broken | admin
  award TEXT NOT NULL DEFAULT '' CHECK (award IN ('', 'plate')),   -- what the winner gets besides coins; '': for honour
  rev INTEGER NOT NULL DEFAULT 0,        -- one more with every change of the cup, its players or its matches
  op TEXT NOT NULL DEFAULT '',           -- the token of the last change (the guard of its other statements)
  told INTEGER NOT NULL DEFAULT 0,       -- 1: its players were told in the INBOX that the check-in is open
  yes INTEGER NOT NULL DEFAULT 0,        -- unix ms a person said the prizes may be paid (with an entry: never before that)
  players INTEGER NOT NULL DEFAULT 0,    -- how many it began with: the prizes are shared by this number
  made INTEGER NOT NULL,
  began INTEGER NOT NULL DEFAULT 0,
  ended INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX cups_state ON cups (state, start);

CREATE TABLE cup_players (
  cid TEXT NOT NULL,
  pid TEXT NOT NULL,                     -- accounts.id
  name TEXT NOT NULL,
  st TEXT NOT NULL CHECK (st IN ('in', 'wait', 'left', 'out')),   -- has a place | on the waiting list | gone before the start | taken out
  why TEXT NOT NULL DEFAULT '',          -- left: self | late (no check-in) | full; out: admin | ban
  joined INTEGER NOT NULL,               -- unix ms: the order of the places and of the waiting list
  times INTEGER NOT NULL DEFAULT 1,      -- how often he signed up to this cup
  checked INTEGER NOT NULL DEFAULT 0,    -- unix ms of his check-in
  ready INTEGER NOT NULL DEFAULT 0,      -- a league: the last time his phone asked for a match
  seed INTEGER NOT NULL DEFAULT 0,       -- his number in the draw, 1 ..
  amt INTEGER NOT NULL DEFAULT 0 CHECK (amt >= 0),         -- the entry he paid
  win_amt INTEGER NOT NULL DEFAULT 0 CHECK (win_amt >= 0 AND win_amt <= amt),   -- .. of it from the coins he had won
  held INTEGER NOT NULL DEFAULT 0 CHECK (held IN (0, 1)),  -- 1 while the cup holds that entry
  hold INTEGER NOT NULL DEFAULT 0 CHECK (hold IN (0, 1)),  -- 1: the owner looks at him first, the prizes wait
  place INTEGER NOT NULL DEFAULT 0,
  prize INTEGER NOT NULL DEFAULT 0 CHECK (prize >= 0),
  op TEXT NOT NULL DEFAULT '',           -- the token of his last own change
  PRIMARY KEY (cid, pid)
);
CREATE INDEX cup_players_pid ON cup_players (pid, cid);

CREATE TABLE cup_games (
  gid TEXT PRIMARY KEY,                  -- 16 lowercase hex: what a phone asks for its seat with, as with a room's id
  cid TEXT NOT NULL,
  round INTEGER NOT NULL,                -- a knock-out: 1 the first; a league: the number of the match in the cup
  spot INTEGER NOT NULL,                 -- a knock-out: from the top of the round, 1 ..; the match for place 3: 0
  again INTEGER NOT NULL DEFAULT 0,      -- 1 ..: played again, the one before ended by the server's own fault
  a TEXT NOT NULL,                       -- team 0
  b TEXT NOT NULL,                       -- team 1
  state TEXT NOT NULL DEFAULT 'call' CHECK (state IN ('call', 'play', 'done', 'void')),
  at INTEGER NOT NULL,                   -- unix ms both were called
  here_a INTEGER NOT NULL DEFAULT 0,     -- the last time each was at the door
  here_b INTEGER NOT NULL DEFAULT 0,
  room TEXT UNIQUE,                      -- t-<gid>-<16 random hex>, once both were there
  host TEXT CHECK (host IS NULL OR host IN ('cf', 'node')),
  bound INTEGER NOT NULL DEFAULT 0,
  win INTEGER CHECK (win IS NULL OR win IN (-1, 0, 1)),   -- the team that won, -1 nobody
  ra INTEGER NOT NULL DEFAULT 0,         -- rounds won
  rb INTEGER NOT NULL DEFAULT 0,
  oa INTEGER NOT NULL DEFAULT 0,         -- outs made
  ob INTEGER NOT NULL DEFAULT 0,
  why TEXT NOT NULL DEFAULT '',          -- played | late | nobody | out; void: broken
  ended INTEGER NOT NULL DEFAULT 0,
  UNIQUE (cid, round, spot, again)
);
CREATE INDEX cup_games_cid ON cup_games (cid, state);

-- The book of a cup with an entry: in = back + house + prize once it is over.
CREATE TABLE cup_book (
  n INTEGER PRIMARY KEY,
  cid TEXT NOT NULL,
  kind TEXT NOT NULL CHECK (kind IN ('in', 'back', 'house', 'prize')),
  pid TEXT NOT NULL DEFAULT '',          -- '' the game's own part
  amount INTEGER NOT NULL CHECK (amount > 0),
  won INTEGER NOT NULL DEFAULT 0,        -- .. of it coins he had won (in, back) or wins now (prize)
  at INTEGER NOT NULL
);
CREATE INDEX cup_book_cid ON cup_book (cid, n);
CREATE UNIQUE INDEX cup_book_once ON cup_book (cid, kind, pid) WHERE kind IN ('house', 'prize');
