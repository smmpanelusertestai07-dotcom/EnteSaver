-- CUPS, the columns that came after 0026 (src/cups.js, design/CUPS.txt): what a winner gets besides coins, whether the
-- players were told that the check-in is open, and a person's yes to the prizes. Columns with a default only: a cup that
-- is there already goes on, and with an entry it waits for that yes before anybody is paid.

-- What the winner gets besides coins; '': the honour.
ALTER TABLE cups ADD COLUMN award TEXT NOT NULL DEFAULT '' CHECK (award IN ('', 'plate'));
-- 1: its players were told in the INBOX that the check-in is open.
ALTER TABLE cups ADD COLUMN told INTEGER NOT NULL DEFAULT 0;
-- unix ms a person said the prizes may be paid (a cup with an entry: never before that).
ALTER TABLE cups ADD COLUMN yes INTEGER NOT NULL DEFAULT 0;
