-- SUPPORT (README.txt SUPPORT): a player writes to the team from the game (POST /v1/support/send) and
-- reads its answers there (GET /v1/support); the team reads and answers on the admin panel's SUPPORT
-- page. Only wa-api and wa-admin write these tables, and only while the runtime setting `support` is
-- on: it is off by default, and wa-admin refuses to turn it on while a table of this file is missing.
-- New tables and indexes only: nothing that is there changes, and the Workers from before this file
-- work on with it. D1 runs this file as one batch: no BEGIN / COMMIT.

-- One row per ticket. open: the player wrote last and waits; answered: the team wrote last; closed:
-- by the team, or by itself 7 days after an answer. The hourly upkeep closes, and deletes a ticket 90
-- days after it was closed; the panel's DELETE of an account takes its tickets along.
CREATE TABLE support_tickets (
  id INTEGER PRIMARY KEY AUTOINCREMENT,  -- (a number is never given twice)
  pid TEXT NOT NULL,                     -- accounts.id of the player
  topic TEXT NOT NULL CHECK (topic IN ('payment', 'withdraw', 'room', 'account', 'bug', 'privacy', 'idea', 'other')),
  ref TEXT NOT NULL DEFAULT '',          -- his order (WA...), withdrawal (WD...) or room (a tid); '': none
  state TEXT NOT NULL DEFAULT 'open' CHECK (state IN ('open', 'answered', 'closed')),
  at INTEGER NOT NULL,                   -- unix ms it was made
  upd INTEGER NOT NULL,                  -- unix ms of its newest change (a message, an answer, the closing)
  since INTEGER NOT NULL,                -- open: unix ms of his first message without an answer; answered:
                                         -- of the newest answer; closed: of the closing
  unread INTEGER NOT NULL DEFAULT 0 CHECK (unread >= 0),   -- answers he has not read yet
  ver INTEGER NOT NULL DEFAULT 0,        -- the version code his game gave with his newest message; 0: none
  device TEXT NOT NULL DEFAULT '',       -- his phone, as his game named it (at most 60 characters)
  closed_by TEXT NOT NULL DEFAULT '',    -- the admin who closed it; '': not closed, or by itself
  op TEXT NOT NULL DEFAULT ''            -- the newest change's token (its other statements run only with it)
);
CREATE INDEX support_tickets_pid ON support_tickets (pid, upd);
CREATE INDEX support_tickets_state ON support_tickets (state, since);
-- (the lobby's poll counts through this one: a player with nothing to read costs no row)
CREATE INDEX support_tickets_unread ON support_tickets (pid) WHERE unread > 0;

-- The messages of a ticket, the player's (me) and the team's (team), as cleaned plain text.
CREATE TABLE support_msgs (
  n INTEGER PRIMARY KEY AUTOINCREMENT,
  ticket INTEGER NOT NULL,               -- support_tickets.id
  who TEXT NOT NULL CHECK (who IN ('me', 'team')),
  admin TEXT NOT NULL DEFAULT '',        -- the admin who answered (the panel only: a player never sees it)
  at INTEGER NOT NULL,                   -- unix ms
  words TEXT NOT NULL
);
CREATE INDEX support_msgs_ticket ON support_msgs (ticket, n);

-- Messages taken from the players per IST day, for the whole server (the day's cap). The upkeep
-- deletes rows older than 7 days.
CREATE TABLE support_days (
  day INTEGER PRIMARY KEY,               -- the IST day: days since 1 Jan 1970 in India (UTC+5:30)
  n INTEGER NOT NULL DEFAULT 0 CHECK (n >= 0)
);
