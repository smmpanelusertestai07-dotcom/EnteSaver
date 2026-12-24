-- How many players searched for a quick match and what came of it (src/match.js SEARCHES COUNTED): one row for ten
-- minutes, a match host and a mode, only totals, nothing about who. wa-api writes it when a match host tells its counts
-- and drops rows after 60 days; the watch reads it (watch/README.txt). A new table only: nothing else changes.
CREATE TABLE search_slots (
  slot INTEGER NOT NULL,                 -- unix time / 10 minutes
  host TEXT NOT NULL,                    -- 'cf' | 'node': where they searched
  mode INTEGER NOT NULL,                 -- match/src/core/codec.js MODE
  begun INTEGER NOT NULL DEFAULT 0 CHECK (begun >= 0),
  seated INTEGER NOT NULL DEFAULT 0 CHECK (seated >= 0),
  gone INTEGER NOT NULL DEFAULT 0 CHECK (gone >= 0),      -- without a seat
  wait_s INTEGER NOT NULL DEFAULT 0 CHECK (wait_s >= 0),  -- the seconds those with a seat had waited, together
  PRIMARY KEY (slot, host, mode)
) WITHOUT ROWID;
