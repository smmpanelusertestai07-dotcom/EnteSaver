-- Runtime settings, restore after a reinstall, gifts between players, the owner's word on a
-- withdrawal, and the ledger's note. (D1 runs this file as one batch: no BEGIN / COMMIT here.)
--
-- config: what the owner changes in the admin panel with no game update (src/settings.js has the
-- keys, their checks and their defaults). One row per key that was ever changed, v is JSON text.
-- A key with no row, or with a value that does not pass its check, has its default.
CREATE TABLE config (
  k TEXT PRIMARY KEY,
  v TEXT NOT NULL,                       -- JSON
  at INTEGER NOT NULL DEFAULT 0,         -- when it was last changed
  by TEXT NOT NULL DEFAULT ''            -- the admin who changed it
);

-- restores: RESTORE AFTER A REINSTALL (src/restore.js). dev is an id the phone derives from its own
-- install-independent id, blob is the account's key encrypted on the phone with a key derived from
-- that same id: the server can neither read the blob nor tell which phone a row belongs to.
-- One row per phone (the primary key) and one per account (restores_pid).
CREATE TABLE restores (
  dev TEXT PRIMARY KEY,                  -- 64 lowercase hex
  pid TEXT NOT NULL,                     -- the account whose key the blob holds
  blob TEXT NOT NULL,                    -- base64, at most 8192 characters
  at INTEGER NOT NULL
);
CREATE UNIQUE INDEX restores_pid ON restores (pid);

-- A withdrawal's answer (the admin panel writes both): note is what the player reads with the
-- state in GET /v1/tx (the bank reference of a paid one, the reason of a rejected one), by is the
-- admin who answered.
ALTER TABLE withdrawals ADD COLUMN note TEXT NOT NULL DEFAULT '';
ALTER TABLE withdrawals ADD COLUMN by TEXT NOT NULL DEFAULT '';

-- gifts: POST /v1/gift (src/gift.js), one row per gift sent. (pid, op): op is the sender phone's
-- idempotency token; the same op again gets this row's answer and moves nothing.
CREATE TABLE gifts (
  pid TEXT NOT NULL,                     -- the sender
  op TEXT NOT NULL,                      -- the sender phone's token (16..64 of A-Z a-z 0-9 _ -)
  rid TEXT NOT NULL,                     -- the receiver
  amount INTEGER NOT NULL CHECK (amount > 0),
  name TEXT NOT NULL,                    -- the receiver's name when it was sent
  at INTEGER NOT NULL,
  coins INTEGER NOT NULL,                -- the sender's coins and winning coins right after it
  win_coins INTEGER NOT NULL,
  PRIMARY KEY (pid, op)
);

-- The ledger again (SQLite cannot change a CHECK in place), with
--   note: the text a row's reason shows: the admin's reason (admin, admin_bonus, withdraw_back),
--         the other player's name (gift); '' for the rest;
--   kinds: bonus (the welcome bonus a new account gets), gift (both sides of a gift), and the
--         admin panel's: admin_bonus (BONUS TO ALL), withdraw_back (the coins of a rejected
--         withdrawal back to WINNING), writeoff (the coins of a deleted account).
-- n keeps its values (the order of every account's history).
CREATE TABLE ledger_v6 (
  n INTEGER PRIMARY KEY,
  pid TEXT NOT NULL,
  d INTEGER NOT NULL,                    -- change of coins (the whole balance)
  pd INTEGER NOT NULL DEFAULT 0,         -- change of paid_coins (old rows only)
  w INTEGER NOT NULL DEFAULT 0,          -- change of win_coins (WINNING)
  kind TEXT NOT NULL CHECK (kind IN ('start', 'daily', 'fee', 'refund', 'prize', 'recover_out', 'recover_in', 'admin',
    'buy', 'test', 'withdraw', 'bonus', 'gift', 'admin_bonus', 'withdraw_back', 'writeoff')),
  ref TEXT NOT NULL DEFAULT '',          -- the challenge, order, withdrawal or other account
  at INTEGER NOT NULL,
  bal INTEGER NOT NULL CHECK (bal >= 0), -- coins after this row
  note TEXT NOT NULL DEFAULT ''
);
INSERT INTO ledger_v6 (n, pid, d, pd, w, kind, ref, at, bal) SELECT n, pid, d, pd, w, kind, ref, at, bal FROM ledger;
DROP TABLE ledger;
ALTER TABLE ledger_v6 RENAME TO ledger;
CREATE INDEX ledger_pid ON ledger (pid, n);
-- a player's rows of one kind by time (the day's gifts; the admin panel's filters)
CREATE INDEX ledger_kind ON ledger (pid, kind, at);
