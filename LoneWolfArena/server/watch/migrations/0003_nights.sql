-- THE NIGHT COUNT (README.txt): the totals of each day in India, counted right after its midnight (src/night.js). One row
-- a day and number; only totals, never a player.
CREATE TABLE nights (
  day INTEGER NOT NULL,                  -- the IST day: days since 1 Jan 1970 in India (UTC+5:30)
  k TEXT NOT NULL,                       -- 'players', 'back1', 'matches.1', 'downloads.ig', ... (src/night.js has them all)
  v INTEGER,                             -- NULL: nobody can count it any more
  mark TEXT NOT NULL CHECK (mark IN ('ok', 'late', 'missing')),
                                         -- late: counted so long after midnight that it can be a little too high
  at INTEGER NOT NULL,                   -- unix ms it was counted
  PRIMARY KEY (day, k)
) WITHOUT ROWID;
