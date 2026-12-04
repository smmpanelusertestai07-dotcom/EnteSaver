-- The admin panel (wa-admin, admin/; SERVER.txt ADMIN PANEL): its users, sessions, the login
-- guard, the audit log, BLOCK, and indexes for its lists. (D1 runs this file as one batch: no
-- BEGIN / COMMIT here.)

-- BLOCK: the panel's BLOCK closes an account (closed = 1: the API, the relay, restore, gifts and
-- recovery refuse it as they refuse every closed account) and marks it blocked = 1; UNBLOCK opens
-- only a blocked account again (closed = 0, blocked = 0). An account a recovery closed (moved_to
-- set) has blocked = 0 and stays closed for good. A blocked account keeps its coins, its recovery
-- code and its restore blob (none of them can be used while it is blocked).
ALTER TABLE accounts ADD COLUMN blocked INTEGER NOT NULL DEFAULT 0 CHECK (blocked IN (0, 1));

-- The panel's users. No default user exists: the first one is made with admin/tools/make_admin.mjs.
CREATE TABLE admin_users (
  name TEXT PRIMARY KEY,                 -- 3..32 of a-z 0-9 _ . - (what is typed is lowercased)
  salt TEXT NOT NULL,                    -- 32 hex: 16 random bytes of this user's own
  hash TEXT NOT NULL,                    -- 64 hex: PBKDF2-HMAC-SHA256(password, salt, iter)
  iter INTEGER NOT NULL CHECK (iter BETWEEN 10000 AND 100000),
  created INTEGER NOT NULL,
  changed INTEGER NOT NULL               -- the password's last change: a session made before it is void
);

-- Sessions: the cookie "__Host-wa_admin" holds 32 random bytes; only their SHA-256 is kept here.
CREATE TABLE admin_sessions (
  id TEXT PRIMARY KEY,                   -- 64 hex: SHA-256 of the cookie's token
  user TEXT NOT NULL,
  created INTEGER NOT NULL,
  seen INTEGER NOT NULL,                 -- its last call (kept to the minute): 2 h without one ends it
  expires INTEGER NOT NULL,              -- created + 12 h
  reauth INTEGER NOT NULL DEFAULT 0,     -- when the password was last typed again in it (a password change needs it)
  ip TEXT NOT NULL,                      -- a keyed hash of the IP (never the IP)
  agent TEXT NOT NULL DEFAULT ''         -- the browser and system, in a few words
);
CREATE INDEX admin_sessions_user ON admin_sessions (user, created);

-- The login guard: password checks (written before the check; a wrong one stays a failure, kept
-- one hour) and the locks they set (an IP after 5 in 15 minutes; every login after 30 in an hour;
-- each lock for 15 minutes). admin/src/session.js.
CREATE TABLE admin_fails (
  n INTEGER PRIMARY KEY,
  at INTEGER NOT NULL,
  ip TEXT NOT NULL                       -- the secret path's tag + the keyed hash of the IP
);
CREATE INDEX admin_fails_ip ON admin_fails (ip, at);
CREATE INDEX admin_fails_at ON admin_fails (at);
CREATE TABLE admin_locks (
  k TEXT PRIMARY KEY,                    -- "ip:" + an admin_fails ip, or "all:" + the path's tag
  until INTEGER NOT NULL
);

-- The audit log: one row for every change made in the panel, written in the same batch as the
-- change (for a money change the row is the batch's gate: the change runs only where this row was
-- written). Nothing in the panel deletes or edits a row.
CREATE TABLE admin_log (
  n INTEGER PRIMARY KEY,
  at INTEGER NOT NULL,
  user TEXT NOT NULL,                    -- the admin
  action TEXT NOT NULL,                  -- login, coins_add, withdrawal_paid, block, setting, bonus_all ...
  target TEXT NOT NULL DEFAULT '',       -- the account, withdrawal, challenge, setting or admin it is about
  detail TEXT NOT NULL DEFAULT '{}',     -- JSON: what changed, before and after
  reason TEXT NOT NULL DEFAULT '',
  op TEXT UNIQUE,                        -- the panel's token of the change: the same token again changes nothing
  tok TEXT                               -- the token of the batch that wrote the row
);
CREATE INDEX admin_log_target ON admin_log (target, n);
CREATE INDEX admin_log_action ON admin_log (action, n);

-- The panel's lists: the ledger by kind and by reference (an order, a challenge, a withdrawal, an
-- admin action "L<n>"), the orders by time.
CREATE INDEX ledger_kind_n ON ledger (kind, n);
CREATE INDEX ledger_ref ON ledger (ref, n);
CREATE INDEX pay_orders_created ON pay_orders (created);
