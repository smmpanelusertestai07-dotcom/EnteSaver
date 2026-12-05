// The download counter (SERVER.txt DOWNLOAD SITE, THE COUNTER; migrations/0010): per build and per IST
// day, the downloads that started (from the first byte) and the ones that finished (the last byte
// handed over); nothing about who; a failure never touches the download.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { counted, istDay } from '../src/count.js';
import { partKey } from '../src/build.js';
import { D1Shim, MIGRATION_FILES, migrationSql } from '../../test/helpers.mjs';
import { BASE, dlEnv, downloads, fetchDl, get, makeBuild, publish } from './helpers.mjs';

async function site(o) {
  const env = dlEnv();
  const b = await publish(env, makeBuild(o));
  return { env, b, url: BASE + b.entry.name };
}

const row = (b, started, done, day = istDay(Date.now())) => ({ day, build: b.entry.id, ver: b.entry.version, started, done });

describe('what is counted', () => {
  test('a whole download: one started, one done, on the IST day, with the version', async () => {
    const { env, b, url } = await site();
    await get(env, url);
    assert.deepEqual(downloads(env), [row(b, 1, 1)]);
    await get(env, url);
    assert.deepEqual(downloads(env), [row(b, 2, 2)]);
  });

  test('a download that breaks off and resumes is one download: started by its first byte, done by its last', async () => {
    const { env, b, url } = await site();
    await get(env, url, { headers: { range: 'bytes=0-1499' } });
    assert.deepEqual(downloads(env), [row(b, 1, 0)]);
    await get(env, url, { headers: { range: 'bytes=1500-' } });
    assert.deepEqual(downloads(env), [row(b, 1, 1)]);
    await get(env, url, { headers: { range: 'bytes=200-300' } });
    assert.deepEqual(downloads(env), [row(b, 1, 1)], 'a range in the middle counts nothing');
    await get(env, url, { headers: { range: 'bytes=-99999' } });
    assert.deepEqual(downloads(env), [row(b, 2, 2)], 'a suffix longer than the file is the whole file');
  });

  test('HEAD, 304, 416, an old link, a wrong path and the page count nothing', async () => {
    const { env, b, url } = await site();
    await get(env, url, { method: 'HEAD' });
    await get(env, url, { headers: { 'if-none-match': `"${b.entry.sha256}"` } });
    await get(env, url, { headers: { range: 'bytes=999999-' } });
    await get(env, `${BASE}WolfArena-1.0.0.apk`);
    await get(env, `${BASE}nope`);
    await get(env, BASE);
    await get(env, `${BASE}s/site.css`);
    assert.deepEqual(downloads(env), []);
  });

  test('a download that breaks (a part missing) or that the phone gives up: started, never done', async (t) => {
    t.mock.method(console, 'error', () => {});
    const { env, b, url } = await site();
    const { res, ctx } = await fetchDl(env, url);
    const reader = res.body.getReader();
    await reader.read();
    await reader.cancel();
    await ctx.settle();
    assert.deepEqual(downloads(env), [row(b, 1, 0)]);
    await env.KV.delete(partKey(b.entry, 2));
    const x = await fetchDl(env, url);
    await assert.rejects(x.res.arrayBuffer());
    await x.ctx.settle();
    assert.deepEqual(downloads(env), [row(b, 2, 0)]);
  });

  test('each build its own row; the previous build is not counted when the current one is downloaded', async () => {
    const env = dlEnv();
    const v13 = await publish(env, makeBuild({ version: '1.13.0' }));
    await get(env, BASE + v13.entry.name);
    const v14 = await publish(env, makeBuild({ version: '1.14.0' }), { prev: v13 });
    await get(env, BASE + v14.entry.name);
    await get(env, BASE + v14.entry.name);
    const rows = downloads(env);
    assert.equal(rows.length, 2);
    assert.deepEqual(rows.find((r) => r.ver === '1.13.0'), row(v13, 1, 1));
    assert.deepEqual(rows.find((r) => r.ver === '1.14.0'), row(v14, 2, 2));
  });
});

describe('the day and the failures', () => {
  test('the day turns at midnight in India (18:30 UTC)', async () => {
    const before = Date.UTC(2026, 11, 5, 18, 29, 59, 999);
    const after = before + 1;
    assert.equal(istDay(before) + 1, istDay(after));
    assert.equal(istDay(Date.UTC(2026, 11, 5, 0, 0)), istDay(before));
    assert.equal(istDay(0), 0);
    const env = dlEnv();
    const b = makeBuild();
    await counted(env, b.entry, 'started', before);
    await counted(env, b.entry, 'started', after);
    await counted(env, b.entry, 'done', after);
    assert.deepEqual(downloads(env), [row(b, 1, 0, istDay(before)), row(b, 1, 1, istDay(after))]);
  });

  test('no database bound, or the table not made yet (0010 not applied): the download is whole all the same', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const none = dlEnv({ DB: undefined });
    const b = await publish(none, makeBuild());
    assert.deepEqual((await get(none, BASE + b.entry.name)).body, b.bytes);
    assert.equal(logged.mock.callCount(), 0);
    const DB = new D1Shim();
    for (const f of MIGRATION_FILES.filter((x) => x < '0010')) DB.db.exec(migrationSql(f));
    const old = dlEnv({ DB });
    await publish(old, b);
    assert.deepEqual((await get(old, BASE + b.entry.name)).body, b.bytes);
    assert.equal(logged.mock.callCount(), 2, 'started and done, each logged');
    assert.match(logged.mock.calls[0].arguments.join(' '), /^wa-dl: the download counter failed: .*downloads/);
  });

  test('a D1 error is logged, never thrown', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const env = dlEnv({ DB: { prepare() { throw new Error('D1 down'); } } });
    await counted(env, makeBuild().entry, 'started', Date.now());
    assert.equal(logged.mock.calls[0].arguments.join(' '), 'wa-dl: the download counter failed: D1 down');
  });
});

describe('migration 0010', () => {
  const schema = (db) => db.prepare("SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));

  test('only adds the table downloads (day, build, ver, started, done): nothing about who', () => {
    const DB = new D1Shim();
    for (const f of MIGRATION_FILES.filter((x) => x < '0010')) DB.db.exec(migrationSql(f));
    const before = schema(DB.db);
    const counts = Object.fromEntries(before.filter((r) => r.type === 'table').map((r) => [r.name, DB.db.prepare(`SELECT COUNT(*) AS n FROM "${r.name}"`).get().n]));
    DB.db.exec(migrationSql(MIGRATION_FILES.find((f) => f.startsWith('0010'))));
    const after = schema(DB.db);
    assert.deepEqual(after.filter((r) => r.tbl_name !== 'downloads'), before, 'every other table and index as it was');
    for (const [name, n] of Object.entries(counts)) assert.equal(DB.db.prepare(`SELECT COUNT(*) AS n FROM "${name}"`).get().n, n, name);
    const cols = DB.db.prepare('PRAGMA table_info(downloads)').all().map((c) => c.name);
    assert.deepEqual(cols, ['day', 'build', 'ver', 'started', 'done']);
    assert.throws(() => DB.db.exec("INSERT INTO downloads (day, build, started) VALUES (1, 'x', -1)"), /CHECK/);
    DB.db.exec("INSERT INTO downloads (day, build) VALUES (1, 'x')");
    assert.throws(() => DB.db.exec("INSERT INTO downloads (day, build) VALUES (1, 'x')"), /UNIQUE|PRIMARY/);
  });

  test('0010 is downloads, and no other migration has its number', () => {
    const f = MIGRATION_FILES.filter((x) => x.startsWith('0010'));
    assert.deepEqual(f, ['0010_downloads.sql']);
  });
});
