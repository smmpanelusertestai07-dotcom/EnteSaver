-- Checks that every coin has its place, and changes nothing: one row, and in it every number whose name ends with
-- _off must be 0. The rules are test/helpers.mjs audit's, as one statement, so it is right also while people play:
--   coins_off    what all players hold and what lies in the rooms under way, less every coin ever given out
--   players_off  players whose COINS and DIAMONDS are not the sum of their ledger rows, or not what the last one says
--   rooms_off    paid rooms that hold, paid out or gave back another sum than their players paid in
--   orders_off   paid coin orders without their coins, and coins of an order that is not paid (an order closed with
--                SETTLED WITH ADD has none of its own: the ADD gave them)
--                (before 5 December 2026, 00:00 UTC, a 'buy' row's pd counts too: on the first day bought coins
--                were written to paid_coins, and an 'admin' row moved them to the balance)
--   payouts_off  withdrawals whose diamonds were not taken once, or came back though it was not refused
-- (players, coins and in_rooms are only to be read.) tools/check_bought.sql does the same for accounts.bought_paise.
-- Once a cup with an entry was made (migration 0026), coins_off here is minus what the cups hold and what the game kept of
-- them: tools/check_cups.sql counts these too, and there it must be 0.
--   npx wrangler d1 execute wolf-arena --remote --command="$(cat tools/check_money.sql)"
-- (--command and "=": why, says tools/check_bought.sql.) It works on every database from migration 0012 on: before
-- 0017 pay_orders has no column settled, and the name below then means the 0 that now carries.
WITH book AS (
    SELECT pid, SUM(d) AS d, SUM(w) AS w, SUM(pd) AS pd, MAX(n) AS last FROM ledger GROUP BY pid),
  room AS (
    SELECT tid, SUM(CASE WHEN st IN ('paid', 'in') THEN amt * held ELSE 0 END) AS held, SUM(prize) AS prizes
    FROM entries GROUP BY tid),
  moved AS (
    SELECT ref, SUM(CASE WHEN kind IN ('fee', 'refund', 'prize') THEN d ELSE 0 END) AS net,
      SUM(CASE WHEN kind = 'prize' THEN d ELSE 0 END) AS prizes,
      SUM(CASE WHEN kind = 'buy' THEN d + CASE WHEN at < 1796428800000 THEN pd ELSE 0 END ELSE 0 END) AS bought,
      SUM(CASE WHEN kind = 'withdraw' THEN -d ELSE 0 END) AS taken,
      SUM(CASE WHEN kind = 'withdraw_back' THEN d ELSE 0 END) AS back
    FROM ledger WHERE kind IN ('fee', 'refund', 'prize', 'buy', 'withdraw', 'withdraw_back') GROUP BY ref),
  now AS (
    SELECT 0 AS settled, (SELECT COUNT(*) FROM accounts) AS players, (SELECT COALESCE(SUM(coins), 0) FROM accounts) AS coins,
      (SELECT COALESCE(SUM(held), 0) FROM room) AS in_rooms)
SELECT now.players, now.coins, now.in_rooms,
  now.coins + now.in_rooms - (SELECT COALESCE(SUM(d), 0) FROM ledger
    WHERE kind NOT IN ('fee', 'refund', 'prize', 'recover_in', 'recover_out', 'gift')) AS coins_off,
  (SELECT COUNT(*) FROM accounts a LEFT JOIN book b ON b.pid = a.id LEFT JOIN ledger l ON l.n = b.last
    WHERE a.coins != COALESCE(b.d, 0) OR a.win_coins != COALESCE(b.w, 0) OR a.paid_coins != COALESCE(b.pd, 0)
      OR a.coins != COALESCE(l.bal, 0) OR a.win_coins < 0 OR a.win_coins > a.coins) AS players_off,
  (SELECT COUNT(*) FROM challenges c LEFT JOIN room r ON r.tid = c.tid LEFT JOIN moved m ON m.ref = c.tid
    WHERE COALESCE(m.net, 0) != -COALESCE(r.held, 0)
      OR (c.state = 'started' AND COALESCE(r.held, 0) != c.pot)
      OR (c.state = 'done' AND (COALESCE(r.prizes, 0) != c.pot OR COALESCE(m.prizes, 0) != c.pot))
      OR (c.state = 'refunded' AND COALESCE(m.prizes, 0) != 0)) AS rooms_off,
  (SELECT COUNT(*) FROM pay_orders o LEFT JOIN moved m ON m.ref = o.oid
    WHERE COALESCE(m.bought, 0) != CASE WHEN o.state = 'paid' AND settled = 0 THEN o.coins ELSE 0 END) AS orders_off,
  (SELECT COUNT(*) FROM withdrawals w LEFT JOIN moved m ON m.ref = w.wid
    WHERE COALESCE(m.taken, 0) != w.amount
      OR COALESCE(m.back, 0) NOT IN (0, CASE w.state WHEN 'rejected' THEN w.amount ELSE 0 END)) AS payouts_off
  FROM now
