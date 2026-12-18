-- NOTES, step N1a: the INBOX. A message to one player is written inside the batch that made the
-- change it tells of (src/notify.js), with that change's own FROM and WHERE, and only while the
-- runtime setting `notes` is on. It is off by default: then no batch touches these tables and no
-- endpoint reads them, so the wa-api and wa-admin from before this file work on with it, and the
-- ones after it work without it until `notes` is turned on (wa-admin refuses to turn it on while
-- the notes table is missing). Phone alerts (the push columns, push_devices, push_runs) belong to
-- a later step (N1b): nothing in this step sends anything anywhere.
-- D1 runs this file as one batch: no BEGIN / COMMIT.

-- notes: one message to one player, kept 30 days (the daily cleanup deletes the oldest first).
-- ref: the order, withdrawal, room or admin change it tells of; num: the {n} of its text.
-- push: 0 waiting for an alert, 1 handed to the sender, 2 no alert (an INBOX-only kind, or no phone
-- with alerts), 3 failed, 4 not sent. Read or not: n <= note_prefs.read_n, so marking any number
-- of notes read writes one row.
CREATE TABLE notes (
  n INTEGER PRIMARY KEY AUTOINCREMENT,
  pid TEXT NOT NULL,
  kind TEXT NOT NULL,
  ref TEXT NOT NULL DEFAULT '',
  num INTEGER NOT NULL DEFAULT 0,
  title TEXT NOT NULL,
  body TEXT NOT NULL,
  go TEXT NOT NULL DEFAULT '',
  at INTEGER NOT NULL,
  push INTEGER NOT NULL DEFAULT 2 CHECK (push BETWEEN 0 AND 4),
  tries INTEGER NOT NULL DEFAULT 0,
  next_at INTEGER NOT NULL DEFAULT 0,
  pushed_at INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX notes_pid ON notes (pid, n);
CREATE INDEX notes_due ON notes (next_at) WHERE push = 0;
-- No index on `at`: n grows with at, so the cleanup walks the oldest n first.

-- push_devices (N1b): a phone with alerts on; fid is its Firebase installation ID, sent nowhere but
-- to Google's alert service. At most 3 per player.
CREATE TABLE push_devices (
  fid TEXT PRIMARY KEY,
  pid TEXT NOT NULL,
  app TEXT NOT NULL CHECK (app IN ('g', 'u')),
  ver INTEGER NOT NULL,
  created INTEGER NOT NULL,
  seen INTEGER NOT NULL,
  told_ver INTEGER NOT NULL DEFAULT 0,
  off TEXT NOT NULL DEFAULT ''
);
CREATE INDEX push_devices_pid ON push_devices (pid);
CREATE INDEX push_devices_seen ON push_devices (seen);

-- note_prefs: per player, the newest note read (read_n: its n) and the newest message to everybody
-- read (cast_read: its `at`, the time it began to show: one set for later gets its id when it is
-- made); news: alerts for news (N1b); cast_day: the IST day of the last cast alert (N1b).
CREATE TABLE note_prefs (
  pid TEXT PRIMARY KEY,
  news INTEGER NOT NULL DEFAULT 0 CHECK (news IN (0, 1)),
  read_n INTEGER NOT NULL DEFAULT 0,
  cast_read INTEGER NOT NULL DEFAULT 0,
  cast_day INTEGER NOT NULL DEFAULT 0,
  updated INTEGER NOT NULL
);

-- note_casts: a message to everybody, or to the players of some version codes (the panel's
-- NOTIFY). It shows from `at` until until_at, unless removed.
CREATE TABLE note_casts (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  kind TEXT NOT NULL CHECK (kind IN ('news', 'service')),
  title TEXT NOT NULL,
  body TEXT NOT NULL,
  go TEXT NOT NULL DEFAULT 'inbox' CHECK (go IN ('inbox', 'update')),
  ver_min INTEGER NOT NULL DEFAULT 0,
  ver_max INTEGER NOT NULL DEFAULT 0,
  at INTEGER NOT NULL,
  until_at INTEGER NOT NULL,
  who TEXT NOT NULL,
  op TEXT NOT NULL UNIQUE,
  state TEXT NOT NULL DEFAULT 'sending' CHECK (state IN ('sending', 'done', 'stopped', 'removed')),
  cursor TEXT NOT NULL DEFAULT '',
  sent INTEGER NOT NULL DEFAULT 0,
  failed INTEGER NOT NULL DEFAULT 0,
  skipped INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX note_casts_live ON note_casts (until_at) WHERE state != 'removed';

-- push_runs: one row (k = 1), the notes cron's state: the IST day of its last daily cleanup, and
-- the alert sender's (N1b).
CREATE TABLE push_runs (
  k INTEGER PRIMARY KEY,
  started INTEGER NOT NULL DEFAULT 0,
  at INTEGER NOT NULL DEFAULT 0,
  state TEXT NOT NULL DEFAULT 'never',
  sent INTEGER NOT NULL DEFAULT 0,
  failed INTEGER NOT NULL DEFAULT 0,
  pause_until INTEGER NOT NULL DEFAULT 0,
  min_seen INTEGER NOT NULL DEFAULT 0,
  min_since INTEGER NOT NULL DEFAULT 0,
  min_told INTEGER NOT NULL DEFAULT 0,
  upd_cursor TEXT NOT NULL DEFAULT '',
  cleaned_day TEXT NOT NULL DEFAULT ''
);
INSERT INTO push_runs (k) VALUES (1);
