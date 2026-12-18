-- MONEY V3 (README MONEY V3): new columns and tables only, each with a default, so the wa-api and
-- wa-admin from before this file work on with it (their statements name their columns). Apply it
-- BEFORE the wa-api and wa-admin that read it. D1 runs this file as one batch: no BEGIN / COMMIT.

-- TWO-STEP LOGIN (admin/src/totp.js): an admin's second factor, a time-based code (RFC 6238) from an
-- authenticator app. The secret is never kept in the clear: AES-256-GCM under the Worker secret
-- ADMIN_TOTP_KEY, with the admin's name bound to it. '' = two-step login off (the login asks for the
-- password alone, as before).
--   totp         the secret, encrypted ('' = off)
--   totp_at      when it was turned on (0 = off)
--   totp_step    the 30-second step of the last code taken: a code is taken once, never again
--   totp_new     a secret being set up: shown once, it becomes totp when a code made from it is
--   totp_new_at  typed within 10 minutes ('' and 0 = none)
ALTER TABLE admin_users ADD COLUMN totp TEXT NOT NULL DEFAULT '';
ALTER TABLE admin_users ADD COLUMN totp_at INTEGER NOT NULL DEFAULT 0;
ALTER TABLE admin_users ADD COLUMN totp_step INTEGER NOT NULL DEFAULT 0;
ALTER TABLE admin_users ADD COLUMN totp_new TEXT NOT NULL DEFAULT '';
ALTER TABLE admin_users ADD COLUMN totp_new_at INTEGER NOT NULL DEFAULT 0;

-- money v3 B16 (the runtime setting adult_only, off by default): when the player said in the game
-- that he is 18 or older (POST /v1/adult; ms), 0 never.
ALTER TABLE accounts ADD COLUMN adult INTEGER NOT NULL DEFAULT 0;

-- money v3 B4 (admin/src/books.js creditOrder, CREDIT THIS ORDER): the admin who credited the order
-- by hand ('' = credited by a payment check or webhook, or not credited).
ALTER TABLE pay_orders ADD COLUMN credited_by TEXT NOT NULL DEFAULT '';
