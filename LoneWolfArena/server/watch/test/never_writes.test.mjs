// THE WATCH NEVER WRITES to a database that is not its own, and switches nothing: whatever the world looks like, every
// statement it sends the others is a SELECT, not a row of theirs changes, and all it asks an address is to look.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { afterEach, describe, test } from 'node:test';
import { rowOf, seed } from '../../backup/test/helpers.mjs';
import { clock } from '../../test/helpers.mjs';
import { NotThere, Reader, onlyReads } from '../src/only_read.js';
import { HOUR, MACHINE, MIN, at, dumpOf, insertRow, quiet, rowsOf, searches, tickets, visits, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());

describe('the reader', () => {
  test('hands on a SELECT and nothing else', () => {
    for (const sql of ['SELECT 1', '  select n FROM ledger', '\n SELECT COALESCE(MAX(n), 0) FROM ledger WHERE n > ?1']) assert.ok(onlyReads(sql), sql);
    for (const sql of [
      'UPDATE accounts SET coins = 0', 'INSERT INTO x VALUES (1)', 'DELETE FROM x', 'REPLACE INTO x VALUES (1)', 'DROP TABLE x', 'ALTER TABLE x ADD y', 'CREATE TABLE x (y)',
      'PRAGMA table_info(x)', 'VACUUM', 'ATTACH x AS y', 'BEGIN', 'WITH a AS (SELECT 1) DELETE FROM x', 'WITH a AS (SELECT 1) SELECT * FROM a',
      'SELECT 1; DELETE FROM x', 'SELECT 1;', 'SELECT 1 /* */ ; update x set y = 1', '', 'EXPLAIN SELECT 1', '-- SELECT\nDELETE FROM x',
    ]) assert.ok(!onlyReads(sql), sql);
  });
  test('a statement that writes never reaches the database', async () => {
    const w = world();
    const r = new Reader('DB', w.db);
    await assert.rejects(r.ask(['SELECT 1 AS n'], ['UPDATE accounts SET coins = 1']), /only a SELECT/);
    assert.deepEqual(w.db.asked, []);
    assert.equal(r.calls, 0);
  });
  test('what is asked at the same moment is one call; one that fails takes no other with it', async () => {
    const w = world();
    const r = new Reader('DB', w.db);
    assert.deepEqual(await Promise.all([r.ask(['SELECT 1 AS n'], ['SELECT ?1 AS n', 2]), r.ask(['SELECT 3 AS n'])]), [[[{ n: 1 }], [{ n: 2 }]], [[{ n: 3 }]]]);
    assert.equal(r.calls, 1);
    const out = await Promise.allSettled([r.ask(['SELECT 1 AS n']), r.ask(['SELECT n FROM nowhere']), r.ask(['SELECT 3 AS n'])]);
    assert.deepEqual(out.map((o) => o.status), ['fulfilled', 'rejected', 'fulfilled']);
    assert.match(String(out[1].reason), /no such table/);
    await assert.rejects(new Reader('DB', undefined).ask(['SELECT 1']), NotThere);
  });
});

/** Every kind of request it may make: to look at something, one that is refused at the door, and a message to the owner. */
const LOOKS = [
  /^(?:API|RELAY|PAY|SITE|MACHINE|OUTSIDE) GET /, /^(?:MATCH|MACHINE) POST \/v1\/mm$/, /^OUTSIDE POST https:\/\/api\.cloudflare\.com\/client\/v4\/graphql$/,
  /^OUTSIDE POST https:\/\/api\.telegram\.org\/bot[^/]+\/sendMessage$/,
];

describe('a whole day of runs', () => {
  // (rows of every table, by the generator of the weekly copy's own tests: nothing fits, much is wrong)
  const crowded = () => {
    const w = world({ MATCH_NODE_URL: MACHINE, CF_ACCOUNT: '0'.repeat(32), CF_READ: 'x', CALL_BOT: `1:${'x'.repeat(35)}`, CALL_CHAT: '1' });
    seed(w.db, 1, 20);
    tickets(w)({ since: NOW - 30 * HOUR });
    visits(w)({ day: 20814, source: 'ig', visits: 5 });
    searches(w)(NOW, { begun: 9, gone: 9 });
    for (const [db, table] of [[w.diag, 'crash_groups'], [w.diag, 'crash_hits'], [w.copies, 'backup_runs']]) for (let i = 1; i <= 5; i++) insertRow(db, table, { ...rowOf(db, table, i), ...(table === 'crash_groups' ? { state: 'new', back: 0 } : table === 'backup_runs' ? { state: 'ok' } : {}) });
    return w;
  };
  test('no database of the others changes, and no request does anything', () => quiet(async () => {
    for (const w of [crowded(), world()]) {
      const before = [w.db, w.diag, w.copies].map(dumpOf);
      for (let h = 0; h < 26; h += 1) {
        clock.set(NOW + h * HOUR);
        await w.run(NOW + h * HOUR);
        await w.run(NOW + h * HOUR + 5 * MIN);
      }
      assert.deepEqual([w.db, w.diag, w.copies].map(dumpOf), before);
      for (const db of [w.db, w.diag, w.copies]) {
        assert.ok(db.asked.length > 0);
        assert.deepEqual(db.asked.filter((s) => !/^\s*SELECT\b/i.test(s)), []);
      }
      assert.deepEqual([...new Set(w.asked)].filter((r) => !LOOKS.some((l) => l.test(r))), []);
      assert.ok(w.sent.every(({ url, init }) => init.body === undefined || /^https:\/\/api\.(?:cloudflare|telegram)\.(?:com|org)\//.test(url)));
    }
  }));
  test('nothing that is remembered holds a text of theirs: numbers and our own words only', () => quiet(async () => {
    const w = crowded();
    for (let m = 0; m <= 60; m += 5) {
      clock.set(NOW + m * MIN);
      await w.run(NOW + m * MIN);
    }
    const numbers = (v, where) => { for (const [k, x] of Object.entries(v)) assert.ok(Number.isFinite(x), `${where} ${k}: ${x}`); };
    for (const r of rowsOf(w.own, 'SELECT * FROM checks')) {
      numbers(JSON.parse(r.n), r.id);
      numbers(JSON.parse(r.keep), r.id);
      assert.match(r.kind, /^[a-z_]*$/);
    }
  }));
});

describe('the code', () => {
  const SRC = new URL('../src/', import.meta.url);
  const files = readdirSync(SRC, { recursive: true }).filter((f) => f.endsWith('.js'));
  const text = (f) => readFileSync(new URL(f, SRC), 'utf8');
  test('only the reader gets the databases of the others', () => {
    for (const f of files) {
      const uses = text(f).match(/\benv\.(?:DB|DIAG|BACKUP)\b|\bset\.(?:DB|DIAG|BACKUP)\b/g) ?? [];
      assert.deepEqual(uses, [], f);
      if (f.startsWith('checks/')) assert.doesNotMatch(text(f), /\.prepare\(|\.batch\(|\b(?:env|set)\.WATCH\b/, f);
    }
    assert.match(text('look.js'), /const \{ DB, DIAG, BACKUP, WATCH, \.\.\.set \} = env;/);
  });
  test('its own database is the only one it writes, and only the statements of these files do', () => {
    const writers = files.filter((f) => /\b(?:INSERT INTO|UPDATE|DELETE FROM)\b/.test(text(f)) && f !== 'only_read.js');
    for (const f of writers) assert.match(f, /^(?:state|run|call|night)\.js$/);
  });
});
