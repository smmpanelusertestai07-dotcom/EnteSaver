-- wa-backup's own database (D1 "wolf-arena-backup"; README.txt): the weekly copies of the game's
-- money database (wolf-arena), which wa-backup only ever reads. A copy is a run (backup_runs) and its
-- parts (backup_parts): each part holds a range of one table's rows as the JSON text SQLite built,
-- [[c1, ..., ck], ...] in rowid order, the columns as the run's manifest lists them. Tables whose
-- rows are only ever inserted (APPEND in src/snapshot.js) are copied as increments: only the rows
-- past the highest rowid a good run copied already (backup_marks). Times are unix ms.

CREATE TABLE backup_runs (
  run INTEGER PRIMARY KEY AUTOINCREMENT,
  day TEXT NOT NULL,                     -- the IST day it started, YYYY-MM-DD (one run a day at most)
  started INTEGER NOT NULL,
  state TEXT NOT NULL CHECK (state IN ('started', 'ok', 'partial', 'failed', 'too_big')),
                                         -- started: still running, or killed on the way (stays so);
                                         -- ok: every table copied; partial: the money tables copied,
                                         -- others left out for size (manifest skipped_size);
                                         -- failed: an error (error says which, never data);
                                         -- too_big: the money tables alone too big for one run
                                         -- (src/snapshot.js SIZE); nothing kept
  tables INTEGER NOT NULL DEFAULT 0,     -- tables copied
  rows INTEGER NOT NULL DEFAULT 0,       -- rows copied by this run (an APPEND table: its new rows)
  bytes INTEGER NOT NULL DEFAULT 0,      -- characters of JSON copied by this run
  schema_v TEXT NOT NULL DEFAULT '',     -- the money database's last migration and wa-pay's
  took_ms INTEGER NOT NULL DEFAULT 0,
  error TEXT NOT NULL DEFAULT '',
  manifest TEXT NOT NULL DEFAULT '{}',   -- JSON: README.txt MANIFEST
  size INTEGER NOT NULL DEFAULT 0        -- this database's size in bytes after the run's last write
);
CREATE INDEX backup_runs_state ON backup_runs (state, run);

CREATE TABLE backup_parts (
  run INTEGER NOT NULL,
  part INTEGER NOT NULL,                 -- 1, 2, ... in the order a restore inserts them
  tbl TEXT NOT NULL,
  kind TEXT NOT NULL DEFAULT 'full' CHECK (kind IN ('full', 'append')),
                                         -- full: a whole table's rows (kept with the newest 8 good
                                         -- runs); append: an APPEND table's new rows (kept for good)
  lo INTEGER NOT NULL,                   -- the rowid of its first row
  rows INTEGER NOT NULL,
  data TEXT NOT NULL,                    -- JSON [[c1, ..., ck], ...]
  PRIMARY KEY (run, part)
);

-- Per APPEND table, the highest rowid a good run has copied (the next run copies past it) and that
-- row's JSON then. When the row at hi is gone or not the same any more (another database behind DB,
-- one restored from an older run, a column added), the next run copies the table from its first
-- row: a new base.
CREATE TABLE backup_marks (
  tbl TEXT PRIMARY KEY,
  hi INTEGER NOT NULL,
  last TEXT NOT NULL DEFAULT ''
);
