-- REPORT A PLAYER (README.txt REPORTS): a player reports another player from the game (POST
-- /v1/reports/send) and reads what became of his own reports (GET /v1/reports); the server settles a
-- CHEATING or QUITTING report by itself only with the data of matches its own referee played, and only
-- when the REPORT_RULES secret says so; everything else waits for the owner on the admin panel's
-- REPORTS page, which also gives and lifts the owner's bans. Only wa-api and wa-admin write these
-- tables. New tables and indexes only: nothing else changes, and a wa-api without the reports code
-- never reads them. Apply it before the wa-api that has the code (its routes, its ticket and its cron
-- read them). It waited as 0099 on its lane and got the next free number, 0014, when it was merged
-- (numbers are given at merge time, in the order of the merges).

-- One row per report (a player, a place, a day: the same reporter, target, ctx and ctx_id is taken
-- once). Kept 90 days (the cron deletes older ones); one still waiting after 30 days is closed.
CREATE TABLE reports (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  reporter TEXT NOT NULL,                -- accounts.id of the player who reported
  target TEXT NOT NULL,                  -- accounts.id of the player reported
  reason TEXT NOT NULL CHECK (reason IN ('cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other')),
  ctx TEXT NOT NULL CHECK (ctx IN ('match', 'room', 'history', 'card', 'chat')),   -- where he reported from
  ctx_id TEXT NOT NULL DEFAULT '',       -- the referee's room id, a paid challenge's tid, or the IST day (YYYY-MM-DD)
  ctx_t INTEGER NOT NULL DEFAULT 0,      -- unix ms he saw it (a match's end; the report's time when not given)
  seen TEXT NOT NULL DEFAULT '',         -- the referee's room where the server saw both players; '': none
  words TEXT NOT NULL DEFAULT '',        -- the reporter's own words, cleaned (at most 200)
  lines TEXT NOT NULL DEFAULT '',        -- ctx 'chat' only: the chat lines he copied (JSON, at most 5 x 120; unchecked)
  weight INTEGER NOT NULL DEFAULT 0 CHECK (weight IN (0, 1)),   -- 1: counts toward an automatic decision
  at INTEGER NOT NULL,                   -- unix ms wa-api took it
  day TEXT NOT NULL,                     -- its IST day, YYYY-MM-DD
  state TEXT NOT NULL DEFAULT 'open' CHECK (state IN ('open', 'owner', 'action', 'clear', 'closed')),
  why TEXT NOT NULL DEFAULT '',          -- state 'owner': the rule that sent it to the owner (admin only)
  decider TEXT NOT NULL DEFAULT '',      -- 'auto' or the admin who decided it; '': not decided, or closed
  decided INTEGER NOT NULL DEFAULT 0,    -- unix ms it was decided or closed
  shown INTEGER NOT NULL DEFAULT 0,      -- unix ms from which the reporter reads the outcome
  op TEXT NOT NULL DEFAULT '',           -- the write's token (the request's other statements run only with it)
  UNIQUE (reporter, target, ctx, ctx_id)
);
CREATE INDEX reports_target ON reports (target, state, at);
CREATE INDEX reports_reporter ON reports (reporter, day);
CREATE INDEX reports_state ON reports (state, at);

-- The newest pooled check of a reported player's refereed matches (src/reportcheck.js): reused for a
-- while instead of reading the matches again. detail is for the admin panel only, never for a player.
-- The cron deletes checks older than 90 days (report_checks_at: without it every run reads them all).
CREATE TABLE report_checks (
  target TEXT PRIMARY KEY,               -- accounts.id
  at INTEGER NOT NULL,                   -- unix ms of the check
  verdict TEXT NOT NULL CHECK (verdict IN ('ban', 'clear', 'unsure', 'nodata')),
  matches INTEGER NOT NULL DEFAULT 0,    -- the matches it pooled
  detail TEXT NOT NULL DEFAULT '{}'      -- JSON: the pooled sums and flags
);
CREATE INDEX report_checks_at ON report_checks (at);

-- Reports taken per IST day for the whole game (the day's cap). The cron deletes rows older than 7 days.
CREATE TABLE report_days (
  day INTEGER PRIMARY KEY,               -- the IST day: days since 1 Jan 1970 in India (UTC+5:30)
  n INTEGER NOT NULL DEFAULT 0 CHECK (n >= 0)
);

-- The owner's bans from the REPORTS page (the automatic ones stay in match_actions). Kept for good:
-- the account's ban history. A ban stops the tickets of the referee's online matches.
CREATE TABLE player_bans (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  account TEXT NOT NULL,                 -- accounts.id
  at INTEGER NOT NULL,                   -- unix ms
  until INTEGER NOT NULL,                -- unix s the ban ends; 0: for good
  reason TEXT NOT NULL CHECK (reason IN ('cheat', 'abuse_chat', 'abuse_voice', 'name', 'leaving', 'other')),
  note TEXT NOT NULL DEFAULT '',         -- the admin's note (admin only)
  admin TEXT NOT NULL,                   -- the admin who gave it
  op TEXT NOT NULL UNIQUE,               -- the admin change's token (a change sent twice bans once)
  lifted INTEGER NOT NULL DEFAULT 0 CHECK (lifted IN (0, 1)),
  lifted_at INTEGER NOT NULL DEFAULT 0,  -- unix ms
  lifted_by TEXT NOT NULL DEFAULT ''     -- the admin who lifted it
);
CREATE INDEX player_bans_account ON player_bans (account, lifted);
