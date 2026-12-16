-- MONEY_AUTO, deposits (design/MONEY_AUTO.txt D4-D9, D13; SERVER.txt BUY COINS, THE ORDER CHECKS):
-- every coin order that is not finished is asked about by the cron on its own schedule until a check
-- that TranzUPI answered ends it; a payment of another amount than the price is credited for what
-- was paid; an order paid after its account was deleted is credited when the same phone makes that
-- account again, or can be marked refunded by UPI first. Withdrawals (below): no request waits for
-- good. pay_orders is copied into a new table, because its state gets a new word and SQLite cannot
-- change a CHECK in place: every row is kept (in its order), the new columns at their defaults, then
-- its indexes again. withdrawals only gets new columns with defaults and an index. The wa-api
-- before this migration works on with both (its statements name their columns). (D1 runs this file
-- as one batch: no BEGIN / COMMIT here.)
--
-- An order is OPEN (the cron asks about it) while its state is 'pending' or 'failed' and closed_at is
-- 0. Every order open now, and every one an older wa-api makes until the new one is deployed, has
-- next_check 0: it is due at the cron's next run (after the orders the new wa-api made that are
-- due, the oldest first: src/pay.js DUE_SQL).
--   next_check   when the cron asks about it next (unix ms; due when <= now)
--   misses       the cron's checks in a row that TranzUPI did not answer (the wait before the next
--                one doubles with each: src/config.js MISS_WAIT); kept when the order is closed
--                without an answer (ORDER_GIVE_UP after its last check), which its words tell
--   failed_at    when TranzUPI first said FAILURE (the failed order's own checks count from there;
--                0: never, or said before this migration: from its creation then)
--   closed_at    when the order ended without coins (0: open, or paid): no payment came by its last
--                check, or no usable answer came ORDER_GIVE_UP after it (misses > 0 then), or
--                TranzUPI said it was paid less than one coin's price (paid_at set then),
--                or its QR could not be shown (closed at once: closed_at = created, never counted
--                or listed for the player). A payment TranzUPI confirms later is still credited, and
--                a FAILURE its webhook brings later opens the order again (failed, watched).
--   asked_inr    the price the QR asked, when TranzUPI says another amount was paid ('' when the
--   asked_coins  price was paid, and 0): inr and coins are then what was paid and what was credited,
--                so BOUGHT, tools/fill_bought.sql and the admin panel's totals count what was paid
-- D13: an 'orphan' order (paid after its account was deleted: no coins went anywhere) that became
-- one while the Worker variable CREDIT_ON_RETURN was on is credited when the same phone makes that
-- account again (src/accounts.js createAccount: 'paid' then), unless the owner marked it in the
-- admin panel, before he sent the money back by UPI: 'upi_refunded', final, never credited after
-- that, never changed back. Every orphan of today, and every one made while the variable is off,
-- has return_credit 0: never credited on return (the owner may have refunded it by UPI already,
-- with a panel that had no REFUNDED BY UPI); it waits for the owner's refund, as before.
--   return_credit  1: became an orphan while CREDIT_ON_RETURN was on (credited on return); 0 else
--   orphan_at    an order credited so: when its payment came (paid_at is then the moment its
--                account was made again, the start of the life the coins went to); 0 for every
--                other order
--   refunded_at  when it was marked REFUNDED BY UPI (0 for every other order)
--   refunded_by  the admin who marked it ('' for every other order)
CREATE TABLE pay_orders_v3 (
  oid TEXT PRIMARY KEY,                  -- our order id sent to TranzUPI: "WA" + 24 hex
  pid TEXT NOT NULL,                     -- the buyer's account
  pack TEXT NOT NULL,
  coins INTEGER NOT NULL CHECK (coins > 0),
  inr TEXT NOT NULL,                     -- the price, e.g. "10.00" (once paid: what was paid)
  vkey TEXT NOT NULL,                    -- verify_key: TranzUPI sends it back only in the webhook
  url TEXT NOT NULL,                     -- the hosted payment page
  state TEXT NOT NULL CHECK (state IN ('pending', 'paid', 'failed', 'orphan', 'upi_refunded')),
  created INTEGER NOT NULL,
  expires INTEGER NOT NULL,              -- the QR's end (a later payment is still credited)
  paid_at INTEGER NOT NULL DEFAULT 0,
  utr TEXT NOT NULL DEFAULT '',          -- the bank reference
  op TEXT NOT NULL DEFAULT '',           -- the token of the crediting batch
  next_check INTEGER NOT NULL DEFAULT 0,
  misses INTEGER NOT NULL DEFAULT 0 CHECK (misses >= 0),
  failed_at INTEGER NOT NULL DEFAULT 0,
  closed_at INTEGER NOT NULL DEFAULT 0,
  asked_inr TEXT NOT NULL DEFAULT '',
  asked_coins INTEGER NOT NULL DEFAULT 0 CHECK (asked_coins >= 0),
  orphan_at INTEGER NOT NULL DEFAULT 0,
  refunded_at INTEGER NOT NULL DEFAULT 0,
  refunded_by TEXT NOT NULL DEFAULT '',
  return_credit INTEGER NOT NULL DEFAULT 0 CHECK (return_credit IN (0, 1))
);
INSERT INTO pay_orders_v3 (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr, op)
  SELECT oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr, op FROM pay_orders ORDER BY rowid;
DROP TABLE pay_orders;
ALTER TABLE pay_orders_v3 RENAME TO pay_orders;
CREATE INDEX pay_orders_pid ON pay_orders (pid, created);
CREATE INDEX pay_orders_created ON pay_orders (created);
-- the cron's question: the open orders due first
CREATE INDEX pay_orders_due ON pay_orders (next_check) WHERE state IN ('pending', 'failed') AND closed_at = 0;

-- MONEY_AUTO, withdrawals (design/MONEY_AUTO.txt W2-W5; SERVER.txt WITHDRAW): no request waits for
-- good. For a request made while the Worker variable WITHDRAW_AUTO_RETURN is on (auto_return 1),
-- the cron returns it when nobody answered it (state 'rejected', by 'SERVER', its diamonds back to
-- WINNING) WITHDRAW_WAIT after it was made, and the player can cancel it while it is not claimed.
-- Every request waiting now has auto_return 0: it waits for the owner's answer, as before.
--   claimed_at   when the owner said "I am paying this one now" (the admin panel's CLAIM, a guarded
--                change on state 'requested' and claimed_at 0; 0: not claimed). From then on the
--                player cannot cancel it, the cron returns it no sooner than CLAIM_WAIT after the
--                claim, the panel's DELETE of its account waits for its answer, and another admin
--                cannot answer it (until CLAIM_WAIT after the claim).
--   claimed_by   the admin who claimed it ('' while not claimed)
--   req_op       the phone's token for this request (POST /v1/withdraw op: the same op again answers
--                this request and takes nothing; '' when the phone sent none)
--   auto_return  1: made while WITHDRAW_AUTO_RETURN was on: returned by the cron, cancelled by its
--                player, and in the admin panel its UPI ID shows and PAID is taken only once an
--                admin claimed it. 0 (every request made before, or while the setting is off): none
--                of that, the owner answers it.
--   bounced_at   when an admin marked a paid request BOUNCED (W5: the bank returned the payment;
--   bounced_by   its diamonds came back to WINNING, state 'rejected'); 0 and '' for every other one
ALTER TABLE withdrawals ADD COLUMN claimed_at INTEGER NOT NULL DEFAULT 0;
ALTER TABLE withdrawals ADD COLUMN claimed_by TEXT NOT NULL DEFAULT '';
ALTER TABLE withdrawals ADD COLUMN req_op TEXT NOT NULL DEFAULT '';
ALTER TABLE withdrawals ADD COLUMN auto_return INTEGER NOT NULL DEFAULT 0 CHECK (auto_return IN (0, 1));
ALTER TABLE withdrawals ADD COLUMN bounced_at INTEGER NOT NULL DEFAULT 0;
ALTER TABLE withdrawals ADD COLUMN bounced_by TEXT NOT NULL DEFAULT '';
-- one request per token and account (the gate checks it first; this is the second net)
CREATE UNIQUE INDEX withdrawals_req_op ON withdrawals (pid, req_op) WHERE req_op != '';
