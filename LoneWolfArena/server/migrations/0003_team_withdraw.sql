-- Team test coins (POST /v1/testcoins) and TEST-MODE withdrawal requests (POST /v1/withdraw).
-- A test withdrawal only records the request and takes the coins: NO money is ever sent.
CREATE TABLE withdrawals (
  wid TEXT PRIMARY KEY,                  -- "WD" + 16 hex
  pid TEXT NOT NULL,
  upi TEXT NOT NULL,                     -- the UPI id the player typed
  amount INTEGER NOT NULL CHECK (amount > 0),
  state TEXT NOT NULL CHECK (state IN ('test')),   -- test: recorded only, no payout
  created INTEGER NOT NULL,
  op TEXT NOT NULL DEFAULT ''
);
CREATE INDEX withdrawals_pid ON withdrawals (pid, created);

CREATE TABLE ledger_v3 (
  n INTEGER PRIMARY KEY,
  pid TEXT NOT NULL,
  d INTEGER NOT NULL,
  pd INTEGER NOT NULL DEFAULT 0,
  kind TEXT NOT NULL CHECK (kind IN ('start', 'daily', 'fee', 'refund', 'prize', 'recover_out', 'recover_in', 'admin', 'buy', 'test', 'withdraw')),
  ref TEXT NOT NULL DEFAULT '',
  at INTEGER NOT NULL,
  bal INTEGER NOT NULL CHECK (bal >= 0)
);
INSERT INTO ledger_v3 (n, pid, d, pd, kind, ref, at, bal) SELECT n, pid, d, pd, kind, ref, at, bal FROM ledger;
DROP TABLE ledger;
ALTER TABLE ledger_v3 RENAME TO ledger;
CREATE INDEX ledger_pid ON ledger (pid, n);
