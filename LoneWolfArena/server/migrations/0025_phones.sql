-- PHONES (src/restore.js): which accounts a phone has had, so that a player who comes back on the same phone as a
-- new account can be found again. phone is a code: HMAC-SHA256, under the Worker secret IP_KEY, of the look-up id the
-- phone sends with its reinstall copy (src/iphash.js phoneCode), so the table keeps nothing the phone sent and says
-- nothing without the key. Written with that copy, at most 5 phones an account; DELETE MY DATA deletes every row of
-- the player's phones, the admin panel's DELETE the account's. No backup keeps it. A new table only: nothing else
-- changes.
CREATE TABLE phones (
  phone TEXT NOT NULL CHECK (length(phone) = 64),  -- 64 lowercase hex
  pid TEXT NOT NULL,                               -- the account
  first INTEGER NOT NULL,                          -- unix ms: its first copy from this phone
  last INTEGER NOT NULL,                           -- its newest one (written at most once a day)
  PRIMARY KEY (phone, pid)
);
CREATE INDEX phones_pid ON phones (pid);
