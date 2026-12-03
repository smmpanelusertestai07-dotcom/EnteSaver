-- Wolf Arena server v1 (LoneWolfArena/design/SERVER.txt). Every time is unix ms.
--
-- Money rules the schema itself enforces (a statement that breaks one fails, and so does the
-- whole D1 batch it is in: nothing of it is written):
--   coins, paid_coins, bal and prize are never negative;
--   one entry per (challenge, player) (the primary key);
--   one live entry (paid or in) per player (entries_live): one active challenge per player.
-- Escrow (coins held by challenges) = SUM(entries.amt) over entries whose st is paid or in, so
-- SUM(accounts.coins) + escrow changes only with start, daily or admin ledger rows.

CREATE TABLE accounts (
  id TEXT PRIMARY KEY,                   -- 32 lowercase hex: the start of SHA-256(pk text)
  pk TEXT NOT NULL,                      -- the public key's PEM text (SPKI, RSA-2048)
  name TEXT NOT NULL,
  ver TEXT NOT NULL DEFAULT '',
  coins INTEGER NOT NULL DEFAULT 0 CHECK (coins >= 0),
  paid_coins INTEGER NOT NULL DEFAULT 0 CHECK (paid_coins >= 0),   -- bought coins: always 0 in v1
  last_ts INTEGER NOT NULL DEFAULT 0,    -- the newest X-WA-Ts taken from this id
  rate_win INTEGER NOT NULL DEFAULT 0,   -- start of the current rate window
  rate_n INTEGER NOT NULL DEFAULT 0,     -- calls in that window
  created INTEGER NOT NULL,
  seen INTEGER NOT NULL DEFAULT 0,
  daily_day INTEGER NOT NULL DEFAULT 0,  -- the IST day number of the last daily coins
  rec_hash TEXT UNIQUE,                  -- hex SHA-256 of the recovery code's 12 letters; NULL once used
  closed INTEGER NOT NULL DEFAULT 0 CHECK (closed IN (0, 1)),
  closed_at INTEGER NOT NULL DEFAULT 0,
  moved_to TEXT NOT NULL DEFAULT '',     -- the account a recovery moved the coins to
  op TEXT NOT NULL DEFAULT ''            -- the token of the last guarded change (daily, recover)
);

CREATE TABLE challenges (
  tid TEXT PRIMARY KEY,                  -- 16 lowercase hex, random
  host TEXT NOT NULL,
  host_name TEXT NOT NULL,
  name TEXT NOT NULL,
  code TEXT NOT NULL,                    -- the custom room's 6-digit ID
  fee INTEGER NOT NULL CHECK (fee > 0),
  size INTEGER NOT NULL CHECK (size IN (1, 2, 4)),
  total INTEGER NOT NULL CHECK (total = 2 * size),
  public INTEGER NOT NULL DEFAULT 1 CHECK (public IN (0, 1)),
  pw INTEGER NOT NULL DEFAULT 0 CHECK (pw IN (0, 1)),
  rules TEXT NOT NULL DEFAULT '',
  created INTEGER NOT NULL,
  invited INTEGER NOT NULL DEFAULT 0,
  state TEXT NOT NULL DEFAULT 'open' CHECK (state IN ('open', 'started', 'done', 'refunded')),
  started INTEGER NOT NULL DEFAULT 0,
  ended INTEGER NOT NULL DEFAULT 0,
  deadline INTEGER NOT NULL,             -- open: created + OPEN_MAX; started: started + MATCH_MAX
  pot INTEGER NOT NULL DEFAULT 0 CHECK (pot >= 0),
  first_report INTEGER NOT NULL DEFAULT 0,
  outcome TEXT,                          -- JSON, once decided
  op TEXT NOT NULL DEFAULT ''            -- the token of the last state change (the settle guard)
);
CREATE INDEX challenges_due ON challenges (state, deadline);
CREATE INDEX challenges_invites ON challenges (state, public, invited);
CREATE INDEX challenges_host ON challenges (host, invited);
CREATE INDEX challenges_code ON challenges (code, state);

CREATE TABLE entries (
  tid TEXT NOT NULL,
  pid TEXT NOT NULL,
  name TEXT NOT NULL,
  amt INTEGER NOT NULL CHECK (amt > 0),  -- the fee this entry paid (held while st is paid or in)
  st TEXT NOT NULL CHECK (st IN ('paid', 'left', 'in', 'won', 'lost', 'refunded')),
  team INTEGER NOT NULL DEFAULT -1 CHECK (team IN (-1, 0, 1)),   -- set for the roster at start
  joined INTEGER NOT NULL,
  beat INTEGER NOT NULL DEFAULT 0,
  vote INTEGER CHECK (vote IS NULL OR vote IN (-1, 0, 1)),
  voted INTEGER NOT NULL DEFAULT 0,
  cheat INTEGER NOT NULL DEFAULT 0 CHECK (cheat IN (0, 1)),
  prize INTEGER NOT NULL DEFAULT 0 CHECK (prize >= 0),
  op TEXT NOT NULL DEFAULT '',           -- the token of the last guarded change (join, leave, vote)
  PRIMARY KEY (tid, pid)
);
CREATE UNIQUE INDEX entries_live ON entries (pid) WHERE st IN ('paid', 'in');
CREATE INDEX entries_pid ON entries (pid, st);

CREATE TABLE ledger (
  n INTEGER PRIMARY KEY,
  pid TEXT NOT NULL,
  d INTEGER NOT NULL,                    -- change of coins
  pd INTEGER NOT NULL DEFAULT 0,         -- change of paid_coins (recovery only; always 0 in v1)
  kind TEXT NOT NULL CHECK (kind IN ('start', 'daily', 'fee', 'refund', 'prize', 'recover_out', 'recover_in', 'admin')),
  ref TEXT NOT NULL DEFAULT '',          -- the challenge, or the other account of a recovery
  at INTEGER NOT NULL,
  bal INTEGER NOT NULL CHECK (bal >= 0)  -- coins after this row
);
CREATE INDEX ledger_pid ON ledger (pid, n);

-- New accounts per IP and IST day. No IP address is stored: h is the hex SHA-256 of
-- "<ip>|<IST date YYYY-MM-DD>|<IP_SALT>"; the sweep deletes the rows of days before yesterday.
CREATE TABLE ip_days (
  h TEXT PRIMARY KEY,
  day INTEGER NOT NULL,                  -- IST day number
  n INTEGER NOT NULL DEFAULT 0,
  op TEXT NOT NULL DEFAULT ''
);
CREATE INDEX ip_days_day ON ip_days (day);
