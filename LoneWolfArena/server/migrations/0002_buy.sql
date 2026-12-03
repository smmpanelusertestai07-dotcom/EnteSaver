-- BUY COINS (src/pay.js): TranzUPI orders, and 'buy' ledger rows. Bought coins go to
-- accounts.paid_coins only, which never pay an entry fee (config ALLOW_PAID_STAKES false).
CREATE TABLE pay_orders (
  oid TEXT PRIMARY KEY,                  -- our order id sent to TranzUPI: "WA" + 24 hex
  pid TEXT NOT NULL,                     -- the buyer's account
  pack TEXT NOT NULL,
  coins INTEGER NOT NULL CHECK (coins > 0),
  inr TEXT NOT NULL,                     -- the price, e.g. "10.00"
  vkey TEXT NOT NULL,                    -- verify_key: TranzUPI sends it back only in the webhook
  url TEXT NOT NULL,                     -- the hosted payment page
  state TEXT NOT NULL CHECK (state IN ('pending', 'paid', 'failed')),
  created INTEGER NOT NULL,
  expires INTEGER NOT NULL,              -- the QR's end (a later payment is still credited)
  paid_at INTEGER NOT NULL DEFAULT 0,
  utr TEXT NOT NULL DEFAULT '',          -- the bank reference
  op TEXT NOT NULL DEFAULT ''            -- the token of the crediting batch
);
CREATE INDEX pay_orders_pid ON pay_orders (pid, created);

-- The ledger again, with kind 'buy' allowed (SQLite cannot change a CHECK in place).
CREATE TABLE ledger_v2 (
  n INTEGER PRIMARY KEY,
  pid TEXT NOT NULL,
  d INTEGER NOT NULL,
  pd INTEGER NOT NULL DEFAULT 0,         -- change of paid_coins (buy, recovery)
  kind TEXT NOT NULL CHECK (kind IN ('start', 'daily', 'fee', 'refund', 'prize', 'recover_out', 'recover_in', 'admin', 'buy')),
  ref TEXT NOT NULL DEFAULT '',
  at INTEGER NOT NULL,
  bal INTEGER NOT NULL CHECK (bal >= 0)
);
INSERT INTO ledger_v2 (n, pid, d, pd, kind, ref, at, bal) SELECT n, pid, d, pd, kind, ref, at, bal FROM ledger;
DROP TABLE ledger;
ALTER TABLE ledger_v2 RENAME TO ledger;
CREATE INDEX ledger_pid ON ledger (pid, n);
