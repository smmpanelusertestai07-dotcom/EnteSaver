-- PAID ROOMS ACROSS APPS (src/challenges.js create and join). A new column only: nothing that is
-- there changes, and a wa-api from before this file ignores it. Apply it BEFORE the wa-api that
-- reads it (create writes challenges.app, join compares it). D1 runs this file as one batch: no
-- BEGIN / COMMIT.
-- The app a paid challenge was made in: 'unity' when the create said app "unity", else 'godot'
-- (a create without it comes from the Godot game, as every challenge made before this file did).
-- While the runtime setting paid_same_app is on, a join from the other app is refused.
ALTER TABLE challenges ADD COLUMN app TEXT NOT NULL DEFAULT 'godot' CHECK (app IN ('godot', 'unity'));
