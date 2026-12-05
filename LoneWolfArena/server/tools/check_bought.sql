-- Checks accounts.bought_paise (migration 0009) and changes nothing: accounts = how many there are,
-- off = how many have a column that is not what tools/fill_bought.sql works out (the same count:
-- the paid coin orders, the recover_in rows and the admin log's deletes). Run it after the fill of
-- server/README.txt DEPLOY, and at any time after (the new wa-api keeps the column in step):
--   npx wrangler d1 execute wolf-arena --remote --command="$(cat tools/check_bought.sql)"
-- (--command, not --file: with --remote, --file prints no rows; "=" because this text starts with
-- "--", which wrangler would take for an option). off must be 0; when it is not, an old wa-api paid
-- orders or made restores after the fill: run tools/fill_bought.sql again.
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
SELECT COUNT(*) AS accounts, COALESCE(SUM(a.bought_paise != COALESCE((SELECT paise FROM paid WHERE paid.root = a.id), 0)), 0) AS off
  FROM accounts a
