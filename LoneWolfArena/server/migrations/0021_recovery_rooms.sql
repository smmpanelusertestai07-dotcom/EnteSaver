-- A NEW RECOVERY CODE, AND ROOMS A DAY. Two new columns and two indexes only: nothing that is there
-- changes, and a wa-api from before this file ignores them. Apply it BEFORE the wa-api that reads it
-- (POST /v1/recover, /v1/recovery/new and /v1/recovery/saved name the columns: without them these
-- three answer 503 "maintenance", and every other call works). D1 runs this file as one batch: no
-- BEGIN / COMMIT.

-- The recovery code a new one replaced (src/accounts.js recoveryNew): its hash, in the form rec_hash
-- had, and until when (unix ms) it still restores the account. NULL and 0: there is none.
ALTER TABLE accounts ADD COLUMN rec_old TEXT;
ALTER TABLE accounts ADD COLUMN rec_old_until INTEGER NOT NULL DEFAULT 0;
CREATE INDEX accounts_rec_old ON accounts (rec_old) WHERE rec_old IS NOT NULL;

-- One player's rooms of the last 24 hours (src/challenges.js create counts them inside its INSERT, the
-- runtime setting paid_rooms_day_max).
CREATE INDEX challenges_host_day ON challenges (host, created);
