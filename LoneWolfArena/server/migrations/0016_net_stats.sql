-- ROUND TRIPS (design/MATCH_SERVER.txt): how far the phones are from the online referee (wa-match),
-- per Cloudflare data centre and day, as counts of round trips in buckets. Only wa-match writes it,
-- and only while the runtime setting net_stats is on (off by default): each room's object adds its
-- counts once its match is over (match/src/cf/net.js). The owner and the integrator read it (SELECT
-- ... GROUP BY colo, kind). It holds no account, device, address or name: a day, a colo code, the
-- kind of a measure, a bucket of round trips and a count. A new table only: nothing else changes, and
-- no Worker of today reads it. Apply it before the wa-match that writes it is switched on (with the
-- table missing and net_stats on, the counts are logged as not written and dropped: no room fails).
-- A table with rowids, as every other: wa-backup reads by rowid (its new SKIP list leaves this one
-- out; the wa-backup of today copies its few rows like any table it does not know).
CREATE TABLE net_stats (
  day TEXT NOT NULL,                     -- UTC, YYYY-MM-DD
  colo TEXT NOT NULL,                    -- the Cloudflare colo code the phone came through ('' not known)
  kind INTEGER NOT NULL CHECK (kind IN (0, 1, 2)),   -- 0 Cloudflare's TCP round trip at the upgrade,
                                         -- 1 the room's own PINGs, 2 a capped join's best probe
  le_ms INTEGER NOT NULL,                -- the bucket: round trips up to this many ms (over the bucket before)
  n INTEGER NOT NULL,                    -- how many
  PRIMARY KEY (day, colo, kind, le_ms)
);
