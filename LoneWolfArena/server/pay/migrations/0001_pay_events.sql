-- Payment webhook calls (pay/src/index.js). Only ids, amounts and states: never the payer's email,
-- phone, card or UPI id. verified = 1: the gateway's signature was checked with PAY_WEBHOOK_SECRET.
-- handled = 1 once coins were given for it (never while payments are not connected).
CREATE TABLE IF NOT EXISTS pay_events (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  at INTEGER NOT NULL,
  gateway TEXT NOT NULL,
  verified INTEGER NOT NULL DEFAULT 0,
  event TEXT NOT NULL DEFAULT '',
  event_id TEXT NOT NULL,
  pay_id TEXT NOT NULL DEFAULT '',
  order_id TEXT NOT NULL DEFAULT '',
  amount INTEGER NOT NULL DEFAULT 0,
  currency TEXT NOT NULL DEFAULT '',
  status TEXT NOT NULL DEFAULT '',
  player TEXT NOT NULL DEFAULT '',
  body_sha TEXT NOT NULL,
  handled INTEGER NOT NULL DEFAULT 0
);
-- A repeat of the same event is kept once; an unverified copy can never block the signed one.
CREATE UNIQUE INDEX IF NOT EXISTS pay_events_once ON pay_events (verified, gateway, event_id);
CREATE INDEX IF NOT EXISTS pay_events_at ON pay_events (verified, at);
