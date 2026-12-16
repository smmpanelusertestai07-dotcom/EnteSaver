-- The match server (design/MATCH_SERVER.txt RESULTS, ANTI-CHEAT, MATCHMAKING): what the referee's
-- hosts report and what wa-api decides of it, all automatically. Only wa-api writes these tables
-- (src/match.js: POST /v1/match/report from a host, POST /v1/match/ticket from a phone); nothing
-- shows them (no admin page, no coins, no rank). New tables only: nothing else changes.

-- One row per match a host reported at its end.
CREATE TABLE match_results (
  room TEXT PRIMARY KEY,                 -- the room id: q-... (quick), c-... (custom), t-<tid>-<16 hex> (paid)
  report TEXT NOT NULL UNIQUE,           -- the host's id of the report (a report sent twice counts once)
  host TEXT NOT NULL CHECK (host IN ('cf', 'node')),
  mode INTEGER NOT NULL,                 -- 1 SOLO, 2 DUO, 3 SQUAD, 4 BR
  reason INTEGER NOT NULL,               -- RESULT reason: 0 rounds, 1 the other side left, 2 VOID
  winner INTEGER NOT NULL,               -- the winning team; 255: none (a draw, VOID)
  players INTEGER NOT NULL,              -- seats
  row TEXT NOT NULL,                     -- the room's result row (JSON): per player its numbers, counts, aim measures
  op TEXT NOT NULL,                      -- the write's token (the report's other statements run only with it)
  at INTEGER NOT NULL                    -- unix ms wa-api wrote it
);
CREATE INDEX match_results_at ON match_results (at);

-- Each account's aim scores (ANTI-CHEAT c, the server's core/anticheat.js): t decides the
-- low-trust pool, k the temporary bans. No row: both 0.
CREATE TABLE match_trust (
  account TEXT PRIMARY KEY,              -- accounts.id
  t REAL NOT NULL DEFAULT 0 CHECK (t >= 0),
  k REAL NOT NULL DEFAULT 0 CHECK (k >= 0),
  low INTEGER NOT NULL DEFAULT 0 CHECK (low IN (0, 1)),   -- 1: plays in the low-trust pool (t >= 3)
  matches INTEGER NOT NULL DEFAULT 0,    -- matches that changed the scores
  updated INTEGER NOT NULL DEFAULT 0     -- unix ms
);

-- Every automatic kick and ban (ANTI-CHEAT b and c): nothing for a person to look at.
CREATE TABLE match_actions (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  report TEXT NOT NULL UNIQUE,           -- '<report id>:<account>' (written once per report and account)
  account TEXT NOT NULL,
  at INTEGER NOT NULL,                   -- unix ms
  reason TEXT NOT NULL CHECK (reason IN ('BAD_MESSAGE', 'TOO_BIG', 'FLOOD', 'IMPOSSIBLE', 'AIM')),
  level INTEGER NOT NULL CHECK (level >= 0),   -- 1, 2, 3...: the account's ban number; 0: a kick only (the breaker was on)
  until INTEGER NOT NULL,                -- unix s the ban ends; 0: for good; -1: no ban (level 0)
  evidence TEXT NOT NULL DEFAULT '',     -- a short text, e.g. "FLOOD 172 dropped in 10 s, room q-..."
  room TEXT NOT NULL DEFAULT '',
  lifted INTEGER NOT NULL DEFAULT 0 CHECK (lifted IN (0, 1))   -- 1: lifted by the breaker (counts for nothing)
);
CREATE INDEX match_actions_account ON match_actions (account, lifted, level);
CREATE INDEX match_actions_reason ON match_actions (reason, at);

-- The breaker (ANTI-CHEAT b): a reason that banned more than 20 accounts within an hour only kicks
-- until `until`, and those bans were lifted.
CREATE TABLE match_breaker (
  reason TEXT PRIMARY KEY,
  until INTEGER NOT NULL,                -- unix ms
  at INTEGER NOT NULL                    -- unix ms it tripped
);

-- Paid challenges the referee decides (RESULTS, paid rooms): bound at the first ticket one of its
-- players asks for; from then on the phones' own votes are refused and the room's report is the vote
-- of every player. A challenge never bound is decided as before (the phones' votes).
CREATE TABLE match_paid (
  tid TEXT PRIMARY KEY,                  -- challenges.tid
  room TEXT NOT NULL UNIQUE,             -- t-<tid>-<16 random hex> (the tid is public, the room's id is not)
  host TEXT NOT NULL CHECK (host IN ('cf', 'node')),   -- every player of it goes to this host
  at INTEGER NOT NULL,                   -- unix ms it was bound
  verdict INTEGER CHECK (verdict IS NULL OR verdict IN (-1, 0, 1)),   -- the winning team, -1 refund; NULL until reported
  reported INTEGER NOT NULL DEFAULT 0    -- unix ms of the room's report
);
