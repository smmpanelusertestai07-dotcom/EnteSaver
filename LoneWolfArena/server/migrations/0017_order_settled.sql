-- MONEY V3, B4 (admin/src/books.js settleOrder, SETTLED WITH ADD): a new column with a default, so
-- the wa-api and wa-admin from before this file work on with it. Apply it BEFORE the wa-admin that
-- reads it. D1 runs this file as one batch: no BEGIN / COMMIT.

-- 1 = the order was closed as settled by an earlier ADD (the owner's way to settle a paid order
-- before CREDIT THIS ORDER existed): paid, with no coins through the order (the ADD gave them), so a
-- late webhook and CREDIT THIS ORDER add nothing; credited_by holds the admin who closed it.
-- 0 = any other order.
ALTER TABLE pay_orders ADD COLUMN settled INTEGER NOT NULL DEFAULT 0 CHECK (settled IN (0, 1));
