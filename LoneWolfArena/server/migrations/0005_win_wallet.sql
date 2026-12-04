-- Two wallets in one balance. accounts.coins stays the whole balance; accounts.win_coins is the
-- part of it that came from paid match prizes (WINNING); the rest (coins - win_coins) is DEPOSIT.
-- An entry fee takes deposit coins first, then winning ones: entries.win_amt is the winning part of
-- the fee (given back to the same wallet on a refund). ledger.w is a row's change to win_coins.
-- Withdrawals take winning coins only and are requests the owner pays by hand: 'requested', then
-- 'paid' or 'rejected' (done_at). The old TEST-MODE rows become requests.
ALTER TABLE accounts ADD COLUMN win_coins INTEGER NOT NULL DEFAULT 0 CHECK (win_coins >= 0);
ALTER TABLE entries ADD COLUMN win_amt INTEGER NOT NULL DEFAULT 0 CHECK (win_amt >= 0);
ALTER TABLE ledger ADD COLUMN w INTEGER NOT NULL DEFAULT 0;

CREATE TABLE withdrawals_v5 (
  wid TEXT PRIMARY KEY,
  pid TEXT NOT NULL,
  upi TEXT NOT NULL,
  amount INTEGER NOT NULL CHECK (amount > 0),
  state TEXT NOT NULL CHECK (state IN ('requested', 'paid', 'rejected')),
  created INTEGER NOT NULL,
  done_at INTEGER NOT NULL DEFAULT 0,
  op TEXT NOT NULL DEFAULT ''
);
INSERT INTO withdrawals_v5 (wid, pid, upi, amount, state, created, op)
  SELECT wid, pid, upi, amount, 'requested', created, op FROM withdrawals;
DROP TABLE withdrawals;
ALTER TABLE withdrawals_v5 RENAME TO withdrawals;
CREATE INDEX withdrawals_pid ON withdrawals (pid, created);
CREATE INDEX withdrawals_state ON withdrawals (state, created);
