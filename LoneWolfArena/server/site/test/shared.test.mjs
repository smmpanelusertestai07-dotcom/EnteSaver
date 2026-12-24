// What the public site shares with the private download page (dl/src): the code that hands out the
// file (ranges, conditions, length) and the table of downloads the admin panel shows. The site
// counts in its own way (src/count.js), so both must take a counter from outside; the private page
// stays as it is (its own tests, dl/test).
import '../../dl/test/helpers.mjs'; // (FixedLengthStream, which Node does not have)
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Ctx, dlEnv, downloads, makeBuild, publish } from '../../dl/test/helpers.mjs';
import { countedMany, istDay } from '../../dl/src/count.js';
import { sendFile } from '../../dl/src/file.js';

const NOW = Date.UTC(2026, 11, 27, 13, 0);
const FILE = 'https://site.test/dl/x.apk';

async function handOver(headers, count) {
  const env = dlEnv();
  const b = await publish(env, makeBuild({ size: 2500, psize: 1000 }), { manifest: false });
  const ctx = new Ctx();
  const res = sendFile(new Request(FILE, { headers }), env, ctx, { ...b.entry, version: '1.0.0' }, NOW, count);
  const body = Buffer.from(await res.arrayBuffer());
  await ctx.settle();
  return { res, body, bytes: b.bytes, env };
}

test('the file code tells a counter from outside when a download starts and when its last byte went out', async () => {
  const seen = [];
  const count = async (what, at) => {
    seen.push([what, typeof at]);
  };
  const { res, body, bytes, env } = await handOver({}, count);
  assert.equal(res.status, 200);
  assert.ok(body.equals(bytes), 'every byte of the file');
  assert.deepEqual(seen, [['started', 'number'], ['done', 'number']]);
  assert.deepEqual(downloads(env), [], 'and writes nothing by itself');
});

test('a piece in the middle counts nothing, the last piece counts as finished, and without a counter nothing is asked', async () => {
  const seen = [];
  const count = async (what) => {
    seen.push(what);
  };
  assert.equal((await handOver({ range: 'bytes=100-199' }, count)).res.status, 206);
  assert.deepEqual(seen, []);
  assert.equal((await handOver({ range: 'bytes=1500-' }, count)).res.status, 206);
  assert.deepEqual(seen, ['done']);
  const none = await handOver({}, false);
  assert.equal(none.res.status, 200);
  assert.deepEqual(downloads(none.env), []);
});

test('several downloads of a build are written into the table of downloads at once', async () => {
  const env = dlEnv();
  const b = { id: 'abcdef012345', version: '1.0.0' };
  await countedMany(env, b, 5, 3, NOW);
  await countedMany(env, b, 2, 0, NOW);
  assert.deepEqual(downloads(env), [{ day: istDay(NOW), build: b.id, ver: '1.0.0', started: 7, done: 3 }]);
});
