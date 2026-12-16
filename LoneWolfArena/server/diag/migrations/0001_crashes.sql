-- wa-diag's own database (D1 "wa-diag"; README.txt): the crash reports the game sends to POST
-- /v1/diag (src/diag.js), grouped by their hash, and the counters that cap them. Nothing here names
-- a player: no account id, no IP (only a keyed hash of it, for one IST day), no device id. Only
-- wa-diag writes the groups, hits, samples and counters; the admin panel's CRASHES page reads them
-- and sets a group's state; wa-backup's cron deletes what is past its time (RETENTION in README.txt).
-- Times are unix ms; got is the server's time a report was stored (retention goes by it, never by
-- the phone's clock).

-- One row per kind of crash (the phone's grouping hash: the exception type and its top frames).
CREATE TABLE crash_groups (
  hash TEXT PRIMARY KEY,                 -- 16 hex
  kind TEXT NOT NULL,                    -- exception, crash, native, anr, oom, killed, start_fail
  type TEXT NOT NULL DEFAULT '',         -- the exception type, e.g. NullReferenceException
  top TEXT NOT NULL DEFAULT '',          -- the top frame
  first_at INTEGER NOT NULL,             -- got of its first report
  last_at INTEGER NOT NULL,              -- got of its last report
  total INTEGER NOT NULL DEFAULT 0,      -- reports in all (a phone counts repeats of one day as one report with its count)
  first_code INTEGER NOT NULL DEFAULT 0, -- the versionCode of its first report
  last_code INTEGER NOT NULL DEFAULT 0,  -- the highest versionCode it came from
  state TEXT NOT NULL DEFAULT 'new' CHECK (state IN ('new', 'fixed', 'ignored')),
  fixed_in INTEGER NOT NULL DEFAULT 0,   -- FIXED: the versionCode with the fix; a report from it or a later one brings it back
  back INTEGER NOT NULL DEFAULT 0 CHECK (back IN (0, 1)),   -- 1: it came back after FIXED (BACK AGAIN)
  note TEXT NOT NULL DEFAULT ''          -- the admin's note
);
CREATE INDEX crash_groups_last ON crash_groups (state, last_at);

-- How many reports of a group came per IST day and versionCode (the counts the CRASHES page shows).
CREATE TABLE crash_hits (
  hash TEXT NOT NULL,
  day TEXT NOT NULL,                     -- the IST day, YYYY-MM-DD
  code INTEGER NOT NULL,                 -- versionCode
  n INTEGER NOT NULL,
  PRIMARY KEY (hash, day, code)
);
CREATE INDEX crash_hits_day ON crash_hits (day);

-- A few whole reports per group (at most DIAG_RULES samples, one per sample_gap_h hours), already
-- scrubbed by the phone and again by the server.
CREATE TABLE crash_samples (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  hash TEXT NOT NULL,
  at INTEGER NOT NULL,                   -- the phone's clock when it happened (shown, never trusted)
  got INTEGER NOT NULL,                  -- the server's clock when it was stored
  code INTEGER NOT NULL,
  ver TEXT NOT NULL,
  os TEXT NOT NULL,
  api INTEGER NOT NULL,                  -- the Android SDK level
  model TEXT NOT NULL,
  gfx TEXT NOT NULL,
  mem INTEGER NOT NULL,                  -- MB
  scene TEXT NOT NULL,
  frames TEXT NOT NULL,                  -- JSON array of strings
  log TEXT NOT NULL,                     -- JSON array of strings: the last lines before it
  reason TEXT NOT NULL DEFAULT ''        -- Android's own description of how the game ended
);
CREATE INDEX crash_samples_hash ON crash_samples (hash, got);
CREATE INDEX crash_samples_got ON crash_samples (got);

-- The per-address cap: k = HMAC-SHA256(DIAG_IP_KEY, "wa-diag/ip-day/v1|" + IST date + "|" + the
-- address, an IPv6 one cut to its /64): another day gives an unrelated k. The address is never kept.
CREATE TABLE diag_ips (
  k TEXT PRIMARY KEY,                    -- 64 hex
  day TEXT NOT NULL,                     -- its IST day (the prune deletes the rows before yesterday)
  n INTEGER NOT NULL,
  tag INTEGER NOT NULL DEFAULT 0         -- the random tag of the request it counted last (src/diag.js: the
                                         -- day's counter moves in the same batch or not at all)
);

-- The whole game's cap: reports counted per IST day (at most DIAG_RULES day_max are kept).
CREATE TABLE diag_days (
  day TEXT PRIMARY KEY,                  -- YYYY-MM-DD
  n INTEGER NOT NULL DEFAULT 0
);
