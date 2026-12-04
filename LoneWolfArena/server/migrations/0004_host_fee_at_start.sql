-- PAID CUSTOM: the host no longer pays at create. entries.held = 1 when the entry's amt was taken
-- from the player (every join); the host's own entry starts at 0 and is charged at the start.
-- A cancel or timeout gives back only what was held.
ALTER TABLE entries ADD COLUMN held INTEGER NOT NULL DEFAULT 1 CHECK (held IN (0, 1));
