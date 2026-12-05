-- Fills accounts.bought_paise again from what the database keeps (migration 0009 has the same
-- statement and says how it counts): the paid coin orders, the recover_in rows and the admin log's
-- deletes. Run it once right after wa-api with migration 0009 is deployed (server/README.txt DEPLOY):
--   npx wrangler d1 execute wolf-arena --remote --file tools/fill_bought.sql
-- An order the old wa-api paid, or a recovery it made, between the migration and that deploy did
-- not add to the column; this puts it right. It writes only that column, can run again at any
-- time and gives the same numbers (the new wa-api keeps them in step from then on).
WITH RECURSIVE node(root, id, lo, hi, n) AS (
    SELECT id, id, created, 9007199254740991, 0 FROM accounts
    UNION ALL
    SELECT node.root, l.ref,
      COALESCE((SELECT MAX(d.at) FROM admin_log d WHERE d.action = 'delete' AND d.target = l.ref AND d.at < l.at), 0),
      MIN(node.hi, COALESCE((SELECT MIN(d.at) FROM admin_log d WHERE d.action = 'delete' AND d.target = l.ref AND d.at > l.at), 9007199254740991)),
      node.n + 1
    FROM node JOIN ledger l ON l.pid = node.id AND l.kind = 'recover_in' AND l.at >= node.lo AND l.at < node.hi
    WHERE node.n < 32),
  paid(root, paise) AS (
    SELECT node.root, SUM(CAST(ROUND(CAST(o.inr AS REAL) * 100) AS INTEGER)) FROM node
      JOIN pay_orders o ON o.pid = node.id AND o.state = 'paid' AND o.paid_at >= node.lo AND o.paid_at < node.hi
    GROUP BY node.root)
UPDATE accounts SET bought_paise = COALESCE((SELECT paise FROM paid WHERE paid.root = accounts.id), 0);
