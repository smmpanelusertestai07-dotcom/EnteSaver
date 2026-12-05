// HOME's DOWNLOADS (SERVER.txt ADMIN PANEL, HOME; DOWNLOAD SITE, THE COUNTER): the download site's
// counter as the owner reads it; HOME the same without it; and the panel only reads it.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { after, before, test } from 'node:test';
import { DAY, IST_OFFSET } from '../../src/config.js';
import { istDay } from '../../src/util.js';
import { T0, clock, q } from '../../test/helpers.mjs';
import { adminEnv, loggedIn } from './helpers.mjs';

before(() => clock.set(T0));
after(() => clock.restore());

const start = (day) => day * DAY - IST_OFFSET; // the start of that day in India

test('DOWNLOADS: today, the last 7 days and in all (started, finished), the newest builds first', async () => {
  const env = adminEnv();
  const today = istDay(T0);
  for (const r of [
    [today, 'aaaaaaaaaaaa', '1.14.0', 5, 4],
    [today - 1, 'aaaaaaaaaaaa', '1.14.0', 10, 9],
    [today - 6, 'bbbbbbbbbbbb', '1.13.0', 3, 3],
    [today - 7, 'bbbbbbbbbbbb', '1.13.0', 20, 18], // a week ago: not in the last 7 days
    [today - 30, 'cccccccccccc', '1.12.0', 2, 1],
    [today - 40, 'dddddddddddd', '', 1, 1],
  ]) {
    q(env, 'INSERT INTO downloads (day, build, ver, started, done) VALUES (?, ?, ?, ?, ?)', ...r);
  }
  const b = await loggedIn(env);
  assert.deepEqual((await b.get('home')).body.downloads, {
    today: { started: 5, done: 4 },
    week: { started: 18, done: 16 },
    all: { started: 41, done: 36 },
    builds: [
      { build: 'aaaaaaaaaaaa', ver: '1.14.0', started: 15, done: 13, first: start(today - 1), last: start(today) },
      { build: 'bbbbbbbbbbbb', ver: '1.13.0', started: 23, done: 21, first: start(today - 7), last: start(today - 6) },
      { build: 'cccccccccccc', ver: '1.12.0', started: 2, done: 1, first: start(today - 30), last: start(today - 30) },
    ],
  });
});

test('DOWNLOADS with nothing counted yet: zeros and no build', async () => {
  const b = await loggedIn(adminEnv());
  assert.deepEqual((await b.get('home')).body.downloads, {
    today: { started: 0, done: 0 }, week: { started: 0, done: 0 }, all: { started: 0, done: 0 }, builds: [],
  });
});

test('before migration 0010 (no table downloads) HOME works the same, without DOWNLOADS', async () => {
  const env = adminEnv();
  const b = await loggedIn(env);
  const before = (await b.get('home')).body;
  env.DB.db.exec('DROP TABLE downloads');
  const r = await b.get('home');
  assert.equal(r.status, 200);
  assert.equal(r.body.downloads, null);
  assert.deepEqual({ ...r.body, downloads: before.downloads }, before);
});

test('the panel only reads the counter: nothing in it writes the table downloads', () => {
  for (const dir of ['../src/', '../ui/']) {
    for (const f of readdirSync(new URL(dir, import.meta.url))) {
      const src = readFileSync(new URL(dir + f, import.meta.url), 'utf8');
      assert.doesNotMatch(src, /\b(?:INSERT|UPDATE|DELETE|REPLACE|DROP|ALTER)\b[^;`]*\bdownloads\b/i, f);
    }
  }
});
