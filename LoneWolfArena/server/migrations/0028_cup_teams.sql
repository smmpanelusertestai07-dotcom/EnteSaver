-- CUPS, 4 against 4 (src/cups.js, design/CUPS.txt): a cup may be one of teams. Columns with a default only: a cup that is
-- there already is one of 1 against 1 and goes on as it was. In a cup of teams least, most and players count teams, the players
-- of one team have the same seed and place, and cup_games.a and b hold the teams' codes in place of the players' ids: here_a and
-- here_b are then the last time a whole side was at the door.

-- How many play on one side.
ALTER TABLE cups ADD COLUMN team INTEGER NOT NULL DEFAULT 1 CHECK (team IN (1, 4));
-- His team's code (6 digits), the same for its four; '': he is in none. (why knows 'team' too: it had not its four.)
ALTER TABLE cup_players ADD COLUMN side TEXT NOT NULL DEFAULT '';
-- The last time he was at the door of a called match.
ALTER TABLE cup_players ADD COLUMN here INTEGER NOT NULL DEFAULT 0;
