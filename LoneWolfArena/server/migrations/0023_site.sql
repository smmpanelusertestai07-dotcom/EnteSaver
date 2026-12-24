-- The public website's numbers (wa-site, site/src/count.js; SITE.txt): per IST day, source and
-- version, how many came through one of our short links, how many downloads of the game started and
-- how many finished. Nothing about who: no address, no browser, no time finer than the day. Only
-- wa-site writes it; the downloads are in the table downloads (0010) too, which the admin panel's
-- HOME reads. A new table only: nothing else changes. (IF NOT EXISTS: SITE.txt may run this file
-- alone, before the ones that wait in front of it; run again in its turn it then changes nothing.)
CREATE TABLE IF NOT EXISTS site_days (
  day INTEGER NOT NULL,                  -- the IST day: days since 1 Jan 1970 in India (UTC+5:30)
  source TEXT NOT NULL,                  -- a code of site/links.json ("ig", "yt1", ...), or "direct"
  ver TEXT NOT NULL DEFAULT '',          -- the version offered that day ('' before the launch)
  visits INTEGER NOT NULL DEFAULT 0 CHECK (visits >= 0),
  started INTEGER NOT NULL DEFAULT 0 CHECK (started >= 0),
  done INTEGER NOT NULL DEFAULT 0 CHECK (done >= 0),
  PRIMARY KEY (day, source, ver)
);
