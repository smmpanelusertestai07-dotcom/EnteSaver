-- The local money server's runtime settings [sp-e2e] (local_money.sh runs this after every migration):
-- rows of the table config as the admin panel stores them (k, JSON v), so the Unity client's money tests
-- do not depend on the server's built-in defaults. Money on: BUY COINS, paid rooms, WITHDRAW and gifts.
-- The welcome bonus (10 DEPOSIT coins) and the WITHDRAW rule (at least Rs 10 bought) are the live
-- server's; WITHDRAW offers 10 as well as 100, so a 20-diamond prize can be taken out; no gift waits.
INSERT INTO config (k, v, at, by) VALUES
  ('features', '{"buy":true,"paid":true,"withdraw":true,"gift":true}', 0, 'local'),
  ('signup_bonus', '10', 0, 'local'),
  ('withdraw_min_bought', '10', 0, 'local'),
  ('withdraw_amounts', '[10,100]', 0, 'local'),
  ('gift_amounts', '[1,5,10]', 0, 'local'),
  ('gift_daily_max', '50', 0, 'local'),
  ('gift_hold_h', '0', 0, 'local'),
  ('gift_min_age_d', '0', 0, 'local'),
  ('gift_restore_wait_h', '0', 0, 'local'),
  ('gift_receive_max', '0', 0, 'local')
ON CONFLICT (k) DO UPDATE SET v = excluded.v, by = excluded.by;
