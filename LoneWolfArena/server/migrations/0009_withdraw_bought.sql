-- WITHDRAW NEEDS A PURCHASE (the owner's rule, 5 Dec 2026; SERVER.txt WITHDRAW): a withdrawal needs
-- the account's BOUGHT total to reach the runtime setting withdraw_min_bought (rupees). BOUGHT is
-- the price of its coin orders that were really paid (pay_orders.state 'paid': never pending,
-- failed or orphan), plus the BOUGHT total of every account RESTORE COINS moved into it, however
-- deep. accounts.bought_paise keeps it in paise, changed only in the batch that pays an order
-- (src/pay.js credit: the buyer and the accounts a recovery moved it into) and in the batch of a
-- recovery (src/accounts.js recover: the old account's total is added to the new one). Admin
-- coins, bonuses, start and daily coins, gifts and prizes never change it.
--
-- The fill below works it out from what the database already keeps: the paid orders, the ledger's
-- recover_in rows (who was restored into whom, and when) and the admin log's deletes (an admin
-- DELETE removes the account row and the same phone comes back with the same id as a new account,
-- so each account counts only what happened in its own life: its orders paid since it was made;
-- an account restored into it with what that one had until that one was deleted itself, if it
-- was, and so on down the chain; a delete of an account in the middle of a chain does not cut it:
-- a payment of the first account that comes after it still counts for the last, as src/pay.js
-- credit adds it). It is the same statement as tools/fill_bought.sql, which is run once more after
-- wa-api is deployed (server/README.txt DEPLOY): an order the old wa-api pays in between does not
-- add to the column. (D1 runs this file as one batch: no BEGIN / COMMIT here.)
ALTER TABLE accounts ADD COLUMN bought_paise INTEGER NOT NULL DEFAULT 0 CHECK (bought_paise >= 0);

WITH RECURSIVE node(root, id, lo, hi, n) AS (
    SELECT id, id, created, 9007199254740991, 0 FROM accounts
    UNION ALL
    SELECT node.root, l.ref,
      COALESCE((SELECT MAX(d.at) FROM admin_log d WHERE d.action = 'delete' AND d.target = l.ref AND d.at < l.at), 0),
      COALESCE((SELECT MIN(d.at) FROM admin_log d WHERE d.action = 'delete' AND d.target = l.ref AND d.at > l.at), 9007199254740991),
      node.n + 1
    FROM node JOIN ledger l ON l.pid = node.id AND l.kind = 'recover_in' AND l.at >= node.lo AND l.at < node.hi
    WHERE node.n < 32),
  paid(root, paise) AS (
    SELECT node.root, SUM(CAST(ROUND(CAST(o.inr AS REAL) * 100) AS INTEGER)) FROM node
      JOIN pay_orders o ON o.pid = node.id AND o.state = 'paid' AND o.paid_at >= node.lo AND o.paid_at < node.hi
    GROUP BY node.root)
UPDATE accounts SET bought_paise = COALESCE((SELECT paise FROM paid WHERE paid.root = accounts.id), 0);
