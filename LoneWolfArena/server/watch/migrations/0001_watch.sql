-- wa-watch's own database (D1 "wa-watch"; README.txt): what the watch remembers from one look to the next. Totals only:
-- no player, no order, no address, no amount of one person. Only wa-watch writes it. Times are unix ms.

-- One row a check: what its last look said.
CREATE TABLE checks (
  id TEXT PRIMARY KEY,                   -- the check (src/checks/): 'api', 'match', 'coins', ...
  state TEXT NOT NULL CHECK (state IN ('ok', 'bad', 'unknown', 'off')),
                                         -- unknown: it could not tell; off: what it looks at is not set up
  kind TEXT NOT NULL DEFAULT '',         -- bad: which trouble ('down', 'slow', ...); else a word why
  at INTEGER NOT NULL,                   -- when it looked
  since INTEGER NOT NULL,                -- since when it says just this
  bad_n INTEGER NOT NULL DEFAULT 0,      -- how many looks in a row were bad (one that could not tell counts as none)
  bad_kind TEXT NOT NULL DEFAULT '',     -- ... with which trouble, and since when
  bad_since INTEGER NOT NULL DEFAULT 0,
  ok_n INTEGER NOT NULL DEFAULT 0,       -- how many were good since the last bad one
  dark INTEGER NOT NULL DEFAULT 0,       -- since when it cannot tell (0: it can)
  ms INTEGER,                            -- how long the answer took (NULL: nothing was asked)
  n TEXT NOT NULL DEFAULT '{}',          -- the totals it saw (JSON, numbers only)
  keep TEXT NOT NULL DEFAULT '{}'        -- what it wants to know at its next look (JSON, numbers only)
);

-- The addresses it asks, a day in India: how often each was asked, how often it was bad, and how fast it was.
CREATE TABLE speeds (
  day INTEGER NOT NULL,                  -- the IST day: days since 1 Jan 1970 in India (UTC+5:30)
  id TEXT NOT NULL,
  looks INTEGER NOT NULL DEFAULT 0,
  bad INTEGER NOT NULL DEFAULT 0,
  ms_n INTEGER NOT NULL DEFAULT 0,       -- answers that came, the sum of their times, the slowest
  ms_sum INTEGER NOT NULL DEFAULT 0,
  ms_max INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (day, id)
) WITHOUT ROWID;

-- Single facts: 'run' (the last run: when, how long, how many calls, how many rows it read) and what other files name.
CREATE TABLE marks (
  k TEXT PRIMARY KEY,
  v TEXT NOT NULL,                       -- JSON
  at INTEGER NOT NULL
);
