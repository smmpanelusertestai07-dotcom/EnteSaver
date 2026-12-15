-- GIFT RULES (src/gift.js, admin/src/gifts.js). A new column, a new table and indexes only:
-- nothing that is there changes, and a wa-api or wa-admin from before this file ignores them.
-- Apply it BEFORE the wa-api that reads it (the gift gate and POST /v1/recover read
-- accounts.gift_block). D1 runs this file as one batch: no BEGIN / COMMIT.
-- An account's gift switches (admin panel): 1 = it cannot send gifts, 2 = it cannot get gifts,
-- 3 = neither. RESTORE COINS keeps them (src/accounts.js recover).
ALTER TABLE accounts ADD COLUMN gift_block INTEGER NOT NULL DEFAULT 0 CHECK (gift_block IN (0, 1, 2, 3));

-- Coins of a gift given back by the admin panel (REVERSE): one row per action, never changed.
-- (pid, op) is the gift (the key of gifts); the coins moved are the two 'admin' ledger rows
-- whose ref is 'L' || log. amount: coins given back (a later correction may write a negative row).
CREATE TABLE gift_backs (
  n INTEGER PRIMARY KEY,
  pid TEXT NOT NULL,                     -- the gift's sender
  op TEXT NOT NULL,                      -- the gift's op
  rid TEXT NOT NULL,                     -- the gift's receiver
  amount INTEGER NOT NULL CHECK (amount != 0),
  gat INTEGER NOT NULL,                  -- the gift's at (the sender's life it counts in)
  at INTEGER NOT NULL,
  log INTEGER NOT NULL                   -- admin_log.n of the action
);
CREATE INDEX gift_backs_gift ON gift_backs (pid, op);

-- the admin panel's gift lists: by receiver, by time
CREATE INDEX gifts_rid ON gifts (rid, at);
CREATE INDEX gifts_at ON gifts (at);
