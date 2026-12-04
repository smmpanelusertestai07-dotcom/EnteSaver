-- A coin order whose payment came after the admin panel deleted its account: state 'orphan'. The
-- money came in but no coins went anywhere (there is no account to take them), so the panel shows
-- the order to be refunded by UPI (SERVER.txt BUY COINS, ADMIN PANEL). SQLite cannot change a CHECK
-- in place: the table is made again with every row, then its indexes. (D1 runs this file as one
-- batch: no BEGIN / COMMIT here.)
CREATE TABLE pay_orders_v2 (
  oid TEXT PRIMARY KEY,                  -- our order id sent to TranzUPI: "WA" + 24 hex
  pid TEXT NOT NULL,                     -- the buyer's account
  pack TEXT NOT NULL,
  coins INTEGER NOT NULL CHECK (coins > 0),
  inr TEXT NOT NULL,                     -- the price, e.g. "10.00"
  vkey TEXT NOT NULL,                    -- verify_key: TranzUPI sends it back only in the webhook
  url TEXT NOT NULL,                     -- the hosted payment page
  state TEXT NOT NULL CHECK (state IN ('pending', 'paid', 'failed', 'orphan')),
  created INTEGER NOT NULL,
  expires INTEGER NOT NULL,              -- the QR's end (a later payment is still credited)
  paid_at INTEGER NOT NULL DEFAULT 0,
  utr TEXT NOT NULL DEFAULT '',          -- the bank reference
  op TEXT NOT NULL DEFAULT ''            -- the token of the crediting batch
);
INSERT INTO pay_orders_v2 (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr, op)
  SELECT oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr, op FROM pay_orders;
DROP TABLE pay_orders;
ALTER TABLE pay_orders_v2 RENAME TO pay_orders;
CREATE INDEX pay_orders_pid ON pay_orders (pid, created);
CREATE INDEX pay_orders_created ON pay_orders (created);
