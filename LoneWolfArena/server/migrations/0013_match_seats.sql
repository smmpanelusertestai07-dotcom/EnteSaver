-- The online referee's paid rooms (design/MATCH_SERVER.txt RESULTS, paid rooms; MONEY_AUTO R9): the
-- roster players wa-api gave a seat in the room a paid challenge is bound to (match_paid). A player
-- with a seat votes through that room: its report is his vote, and his phone's own POST
-- /v1/t/<tid>/result gets 409 "referee". Every other roster player keeps his phone's vote, so one
-- player's ticket never takes another player's vote. Only wa-api writes it (src/match.js, POST
-- /v1/match/ticket). A new table only: nothing else changes. Apply it before the wa-api that reads
-- it: that wa-api reads it in every decision of a paid match (src/settle.js seatSql: until the room
-- reports, the votes wait for a seated player's), so without it its votes, beats and cron fail (500).
CREATE TABLE match_seats (
  tid TEXT NOT NULL,                     -- challenges.tid (a challenge match_paid binds)
  account TEXT NOT NULL,                 -- the roster player given the seat (accounts.id)
  at INTEGER NOT NULL,                   -- unix ms of the first ticket wa-api gave him for it
  PRIMARY KEY (tid, account)
);
