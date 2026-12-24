-- THE CALL (README.txt): the troubles the owner is told of, and the sentences they are told in.

-- One row for each trouble that was bad twice in a row, from when it began until it was over.
CREATE TABLE troubles (
  n INTEGER PRIMARY KEY AUTOINCREMENT,
  id TEXT NOT NULL,                      -- the check, and what was wrong (its row in checks: bad_kind)
  kind TEXT NOT NULL,
  since INTEGER NOT NULL,                -- when it was seen first
  told INTEGER NOT NULL DEFAULT 0,       -- when the owner was told of this check and kind last (0: not in this time)
  heard INTEGER NOT NULL DEFAULT 0 CHECK (heard IN (0, 1)),
                                         -- 1: the owner knows that something is wrong there, and not yet that it is over
  over INTEGER NOT NULL DEFAULT 0        -- when it was over (0: it goes on)
);
CREATE INDEX troubles_over ON troubles (over);

-- The sentences in the owner's language (tools/words.mjs makes the rows). What has no row is said in English.
CREATE TABLE words (
  k TEXT PRIMARY KEY,                    -- src/words.js has the names: 'match.down.what', 'match.over', 'call.bad', ...
  v TEXT NOT NULL
);
