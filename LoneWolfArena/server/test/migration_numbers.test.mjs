// The migrations' numbers (README FILES, DEPLOY step 2). wrangler d1 migrations apply runs the files
// a database has not had yet in the order of their names, so in every migrations folder of the
// server (wa-api's, wa-pay's, and each Worker with a database of its own) each number names one file,
// from 0001 with no gap. A lane names its migration with a number that only waits (0099); it gets the
// next free number when it is merged, in the order of the merges, and an applied file is never
// renamed or edited.
import assert from 'node:assert/strict';
import { readdirSync, statSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { MIGRATION_FILES } from './helpers.mjs';

const SERVER = fileURLToPath(new URL('../', import.meta.url));

// Every folder named migrations under server/ (not node_modules, not wrangler's local state).
function migrationDirs(dir) {
  const out = [];
  for (const e of readdirSync(dir).sort()) {
    if (e === 'node_modules' || e.startsWith('.')) continue;
    const p = join(dir, e);
    if (!statSync(p).isDirectory()) continue;
    if (e === 'migrations') out.push(relative(SERVER, p).split(sep).join('/'));
    else out.push(...migrationDirs(p));
  }
  return out;
}

test('every migrations folder: one NNNN_name.sql file per number, from 0001 with no gap', () => {
  const dirs = migrationDirs(SERVER);
  assert.ok(dirs.includes('migrations') && dirs.includes('pay/migrations'), `found: ${dirs.join(', ')}`);
  for (const d of dirs) {
    const files = readdirSync(join(SERVER, d)).sort();
    for (const f of files) assert.match(f, /^\d{4}_[a-z0-9_]+\.sql$/, `${d}/${f}: not a migration's name`);
    const numbers = files.map((f) => Number(f.slice(0, 4)));
    assert.deepEqual(numbers, files.map((_, i) => i + 1), `${d}: ${files.join(', ')}`);
  }
});

test("the tests build wa-api's database from every file of its folder, in that order", () => {
  assert.deepEqual(MIGRATION_FILES, readdirSync(join(SERVER, 'migrations')).sort());
});
