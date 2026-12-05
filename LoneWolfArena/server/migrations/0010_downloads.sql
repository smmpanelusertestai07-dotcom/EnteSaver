-- The download site's counter (wa-dl, dl/src/count.js; SERVER.txt DOWNLOAD SITE): per build and per
-- IST day, how many downloads of the APK started (asked for from its first byte) and how many
-- finished (its last byte handed over). Nothing about who downloaded: no IP, no user agent, no time
-- finer than the day. Only wa-dl writes it; the admin panel's HOME reads it; the download page never
-- shows it. A new table only: nothing else changes.
CREATE TABLE downloads (
  day INTEGER NOT NULL,                  -- the IST day: days since 1 Jan 1970 in India (UTC+5:30)
  build TEXT NOT NULL,                   -- the build's id (the first 12 hex of its SHA-256)
  ver TEXT NOT NULL DEFAULT '',          -- its version, e.g. "1.14.0" ('' when the build has none)
  started INTEGER NOT NULL DEFAULT 0 CHECK (started >= 0),
  done INTEGER NOT NULL DEFAULT 0 CHECK (done >= 0),
  PRIMARY KEY (day, build)
);
