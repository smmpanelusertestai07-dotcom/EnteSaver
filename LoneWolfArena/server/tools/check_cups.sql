-- THE CUPS' BOOKS (design/CUPS.txt): read only, one row; all four *_off must be 0. For a database with migration 0026, once
-- a cup with an entry was made: tools/check_money.sql knows no cups, so its coins_off is then minus what they hold and
-- what the game kept of them (in_cups + kept here).
--   npx wrangler d1 execute wolf-arena --remote --file tools/check_cups.sql
-- coins_off    all wallets + the rooms' fees + in_cups + kept, against every coin ever given out
-- books_off    cups whose book is not what their players' rows and their ledger rows say
-- ends_off     cups that are over and did not come out even: paid: in = back + house + prizes; called off: in = back
-- free_off     free cups that moved a coin
WITH book AS (
    SELECT cid, SUM(CASE WHEN kind = 'in' THEN amount ELSE 0 END) AS got, SUM(CASE WHEN kind = 'back' THEN amount ELSE 0 END) AS back,
      SUM(CASE WHEN kind = 'house' THEN amount ELSE 0 END) AS house, SUM(CASE WHEN kind = 'prize' THEN amount ELSE 0 END) AS prizes
    FROM cup_book GROUP BY cid),
  moved AS (SELECT ref, SUM(d) AS net FROM ledger WHERE kind IN ('fee', 'refund', 'prize') AND ref IN (SELECT cid FROM cups) GROUP BY ref),
  held AS (SELECT cid, SUM(amt * held) AS held, SUM(CASE WHEN held = 0 THEN prize ELSE 0 END) AS won FROM cup_players GROUP BY cid),
  one AS (
    SELECT c.cid, c.state, c.entry, COALESCE(b.got, 0) AS got, COALESCE(b.back, 0) AS back, COALESCE(b.house, 0) AS house,
      COALESCE(b.prizes, 0) AS prizes, COALESCE(m.net, 0) AS net, COALESCE(h.held, 0) AS held, COALESCE(h.won, 0) AS won
    FROM cups c LEFT JOIN book b ON b.cid = c.cid LEFT JOIN moved m ON m.ref = c.cid LEFT JOIN held h ON h.cid = c.cid)
SELECT (SELECT COUNT(*) FROM one) AS cups,
  (SELECT COALESCE(SUM(held), 0) FROM one) AS in_cups,
  (SELECT COALESCE(SUM(house), 0) FROM one WHERE state = 'paid') AS kept,
  (SELECT COALESCE(SUM(coins), 0) FROM accounts) + (SELECT COALESCE(SUM(amt * held), 0) FROM entries WHERE st IN ('paid', 'in'))
    + (SELECT COALESCE(SUM(got - back - prizes), 0) FROM one)
    - (SELECT COALESCE(SUM(d), 0) FROM ledger WHERE kind NOT IN ('fee', 'refund', 'prize', 'recover_in', 'recover_out', 'gift')) AS coins_off,
  (SELECT COUNT(*) FROM one WHERE net != -(got - back - prizes) OR prizes != won
    OR held != CASE WHEN state = 'paid' THEN 0 ELSE got - back END) AS books_off,
  (SELECT COUNT(*) FROM one WHERE (state = 'paid' AND got != back + house + prizes) OR (state = 'off' AND (got != back OR house + prizes != 0))) AS ends_off,
  (SELECT COUNT(*) FROM one WHERE entry = 0 AND (got + back + house + prizes != 0 OR net != 0)) AS free_off;
