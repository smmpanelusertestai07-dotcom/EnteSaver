// The APK (SERVER.txt DOWNLOAD SITE, THE FILE): streamed from its KV parts, whole or one byte range
// (across part boundaries too), HEAD, ETag = the SHA-256, 304, 412, 416, If-Range, If-Match, and
// what answers for a name that is not the current build's.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { describe, test } from 'node:test';
import { PART_BYTES, partKey } from '../src/build.js';
import { rangeOf } from '../src/file.js';
import { BASE, TOKEN, dlEnv, downloads, fetchDl, get, makeBuild, publish } from './helpers.mjs';

const sha = (b) => createHash('sha256').update(b).digest('hex');

// a build of 2500 bytes in parts of 1000 (000: bytes 0-999, 001: 1000-1999, 002: 2000-2499)
async function site(o = {}) {
  const env = dlEnv();
  const b = await publish(env, makeBuild(o));
  env.KV.reads.length = 0;
  return { env, b, url: BASE + b.entry.name };
}

function fileHeaders(r, b) {
  assert.equal(r.headers.get('content-type'), 'application/vnd.android.package-archive');
  assert.equal(r.headers.get('content-disposition'), `attachment; filename="${b.entry.name}"`);
  assert.equal(r.headers.get('etag'), `"${b.entry.sha256}"`);
  assert.equal(r.headers.get('accept-ranges'), 'bytes');
  assert.equal(r.headers.get('cache-control'), 'private, no-store, no-transform');
  assert.equal(r.headers.get('last-modified'), new Date(b.entry.date).toUTCString());
}

describe('rangeOf: one Range header against the size', () => {
  test('the forms of RFC 9110 that the site answers with 206', () => {
    const size = 2500;
    const cases = [
      ['bytes=0-0', { start: 0, end: 0 }],
      ['bytes=0-', { start: 0, end: 2499 }],
      ['bytes=2499-2499', { start: 2499, end: 2499 }],
      ['bytes=2499-', { start: 2499, end: 2499 }],
      ['bytes=990-1009', { start: 990, end: 1009 }],
      ['bytes=2000-99999', { start: 2000, end: 2499 }],
      ['bytes=-1', { start: 2499, end: 2499 }],
      ['bytes=-700', { start: 1800, end: 2499 }],
      ['bytes=-2500', { start: 0, end: 2499 }],
      ['bytes=-99999', { start: 0, end: 2499 }],
      ['Bytes = 5 - 9', { start: 5, end: 9 }],
      ['bytes=00010-00019', { start: 10, end: 19 }],
    ];
    for (const [h, want] of cases) assert.deepEqual(rangeOf(h, size), want, h);
  });

  test('416 for a range that starts at or past the end, and for "-0"; ignored when it cannot be read', () => {
    for (const h of ['bytes=2500-', 'bytes=2500-2600', 'bytes=99999-', 'bytes=-0', 'bytes=-000']) assert.equal(rangeOf(h, 2500), 'none', h);
    for (const h of [null, undefined, '', 'bytes=', 'bytes=-', 'bytes=5-2', 'bytes=0-1,5-9', 'bytes=0-1, 5-9', 'items=0-9', 'bytes 0-9', 'bytes=a-b',
      'bytes=1.5-2', 'bytes=-1-2', 'bytes=0x10-20', 'bytes=١-2']) {
      assert.equal(rangeOf(h, 2500), null, String(h));
    }
  });
});

describe('GET and HEAD', () => {
  test('the whole file: 200, every byte from its parts, the headers of a download', async () => {
    const { env, b, url } = await site();
    const r = await get(env, url);
    assert.equal(r.status, 200);
    fileHeaders(r, b);
    assert.equal(r.headers.get('content-range'), null);
    assert.deepEqual(r.body, b.bytes);
    assert.equal(sha(r.body), b.entry.sha256);
    assert.deepEqual(env.KV.reads, [['m', 'json'], [partKey(b.entry, 0), 'stream'], [partKey(b.entry, 1), 'stream'], [partKey(b.entry, 2), 'stream']]);
  });

  test('a part that comes in many small pieces is passed on whole', async () => {
    const { env, b, url } = await site({ size: 5000 });
    env.KV.chunk = 7;
    const r = await get(env, url);
    assert.deepEqual(r.body, b.bytes);
    const s = await get(env, url, { headers: { range: 'bytes=999-3001' } });
    assert.deepEqual(s.body, b.bytes.subarray(999, 3002));
  });

  test('HEAD: the answer a GET would have, and no part is read', async () => {
    const { env, b, url } = await site();
    const r = await get(env, url, { method: 'HEAD' });
    assert.equal(r.status, 200);
    fileHeaders(r, b);
    assert.equal(r.headers.get('content-length'), '2500');
    assert.equal(r.body.length, 0);
    const p = await get(env, url, { method: 'HEAD', headers: { range: 'bytes=990-1009' } });
    assert.equal(p.status, 206);
    assert.equal(p.headers.get('content-range'), 'bytes 990-1009/2500');
    assert.equal(p.headers.get('content-length'), '20');
    assert.equal(p.body.length, 0);
    const n = await get(env, url, { method: 'HEAD', headers: { range: 'bytes=2500-' } });
    assert.equal(n.status, 416);
    assert.deepEqual(env.KV.partReads(), []);
  });

  test('If-None-Match with the ETag (also weak, or *): 304, no body, no part read', async () => {
    const { env, b, url } = await site();
    for (const inm of [`"${b.entry.sha256}"`, `W/"${b.entry.sha256}"`, '*', `"x", "${b.entry.sha256}"`]) {
      const r = await get(env, url, { headers: { 'if-none-match': inm } });
      assert.equal(r.status, 304, inm);
      assert.equal(r.body.length, 0);
      assert.equal(r.headers.get('etag'), `"${b.entry.sha256}"`);
      assert.equal(r.headers.get('content-type'), null);
    }
    assert.equal((await get(env, url, { headers: { 'if-none-match': '"other"' } })).status, 200);
    assert.deepEqual(env.KV.partReads().length, 3, 'only the 200 read the parts');
  });
});

describe('ranges (a download that resumes)', () => {
  const cases = [
    ['the first byte', 'bytes=0-0', 0, 0, [[0, 'stream']]],
    ['the last byte', 'bytes=2499-2499', 2499, 2499, [[2, 'stream']]],
    ['the last byte (suffix)', 'bytes=-1', 2499, 2499, [[2, 'stream']]],
    ['across a part boundary', 'bytes=990-1009', 990, 1009, [[0, 'stream'], [1, 'stream']]],
    ['the last byte of a part', 'bytes=999-999', 999, 999, [[0, 'stream']]],
    ['the first byte of a part', 'bytes=1000-1000', 1000, 1000, [[1, 'stream']]],
    ['exactly one part', 'bytes=1000-1999', 1000, 1999, [[1, 'stream']]],
    ['three parts, the middle one whole', 'bytes=500-2100', 500, 2100, [[0, 'stream'], [1, 'stream'], [2, 'stream']]],
    ['from a byte to the end', 'bytes=1500-', 1500, 2499, [[1, 'stream'], [2, 'stream']]],
    ['an end past the end', 'bytes=2000-99999', 2000, 2499, [[2, 'stream']]],
    ['the last 700 bytes', 'bytes=-700', 1800, 2499, [[1, 'stream'], [2, 'stream']]],
    ['a suffix longer than the file', 'bytes=-99999', 0, 2499, [[0, 'stream'], [1, 'stream'], [2, 'stream']]],
    ['from the first byte', 'bytes=0-', 0, 2499, [[0, 'stream'], [1, 'stream'], [2, 'stream']]],
  ];
  for (const [what, range, start, end, reads] of cases) {
    test(`${what} (${range}): 206 with Content-Range, those bytes, only those parts read`, async () => {
      const { env, b, url } = await site();
      const r = await get(env, url, { headers: { range } });
      assert.equal(r.status, 206);
      fileHeaders(r, b);
      assert.equal(r.headers.get('content-range'), `bytes ${start}-${end}/2500`);
      assert.deepEqual(r.body, b.bytes.subarray(start, end + 1));
      assert.deepEqual(env.KV.partReads(), reads.map(([i, type]) => [partKey(b.entry, i), type]));
    });
  }

  test('a cut part is read piece by piece: a slow phone never keeps it whole in memory, and what it does not want is not read', async () => {
    const size = 4 * 1024 * 1024;
    const env = dlEnv();
    const b = await publish(env, makeBuild({ size, psize: size }));
    env.KV.chunk = 4096;
    let given = 0;
    const real = env.KV.get.bind(env.KV);
    env.KV.get = async (key, type) => {
      const v = await real(key, type);
      if (type === 'arrayBuffer') given += v.byteLength;
      if (type !== 'stream') return v;
      const from = v.getReader();
      return new ReadableStream({
        type: 'bytes',
        async pull(ctl) {
          const { value, done } = await from.read();
          if (done) {
            ctl.close();
            ctl.byobRequest?.respond(0);
            return;
          }
          given += value.length;
          ctl.enqueue(value);
        },
      }, { highWaterMark: 0 });
    };
    // the phone took the head of the answer and reads nothing yet
    const slow = await fetchDl(env, BASE + b.entry.name, { headers: { range: 'bytes=100-' } });
    for (let i = 0; i < 200; i++) await new Promise((r) => setImmediate(r));
    assert.ok(given <= 256 * 1024, `${given} bytes wait for a phone that reads nothing`);
    assert.deepEqual(Buffer.from(await slow.res.arrayBuffer()), Buffer.from(b.bytes.subarray(100)));
    await slow.ctx.settle();
    given = 0;
    const r = await get(env, BASE + b.entry.name, { headers: { range: 'bytes=100-199' } });
    assert.deepEqual(r.body, Buffer.from(b.bytes.subarray(100, 200)));
    assert.ok(given <= 256 * 1024, `${given} bytes read for 100`);
  });

  test('a range that starts at or past the end, or "-0": 416 with Content-Range bytes */size, no body', async () => {
    const { env, b, url } = await site();
    for (const range of ['bytes=2500-', 'bytes=2500-2600', 'bytes=99999-', 'bytes=-0']) {
      const r = await get(env, url, { headers: { range } });
      assert.equal(r.status, 416, range);
      assert.equal(r.headers.get('content-range'), 'bytes */2500');
      assert.equal(r.body.length, 0);
      fileHeaders(r, b);
    }
    assert.deepEqual(env.KV.partReads(), []);
  });

  test('a Range that cannot be read (several ranges, another unit, end before start, junk) is ignored: 200, the whole file', async () => {
    const { env, b, url } = await site();
    for (const range of ['bytes=5-2', 'bytes=0-1,5-9', 'items=0-9', 'bytes=-', 'bytes=abc', '']) {
      const r = await get(env, url, { headers: { range } });
      assert.equal(r.status, 200, range);
      assert.equal(r.headers.get('content-range'), null);
      assert.deepEqual(r.body, b.bytes);
    }
  });

  test('If-Range: the range when it names this build (ETag or Last-Modified), else the whole file (never two builds spliced)', async () => {
    const { env, b, url } = await site();
    const lm = new Date(b.entry.date).toUTCString();
    for (const ifRange of [`"${b.entry.sha256}"`, lm]) {
      const r = await get(env, url, { headers: { range: 'bytes=1000-', 'if-range': ifRange } });
      assert.equal(r.status, 206, ifRange);
      assert.deepEqual(r.body, b.bytes.subarray(1000));
    }
    for (const ifRange of ['"0123"', `W/"${b.entry.sha256}"`, new Date(b.entry.date - 1000).toUTCString(), 'junk']) {
      const r = await get(env, url, { headers: { range: 'bytes=1000-', 'if-range': ifRange } });
      assert.equal(r.status, 200, ifRange);
      assert.equal(r.headers.get('content-range'), null);
      assert.deepEqual(r.body, b.bytes);
    }
  });

  test('a build without a date: no Last-Modified, If-Range only by the ETag', async () => {
    const env = dlEnv();
    const b = makeBuild();
    delete b.entry.date;
    await publish(env, b);
    const r = await get(env, BASE + b.entry.name, { headers: { range: 'bytes=0-9', 'if-range': `"${b.entry.sha256}"` } });
    assert.equal(r.status, 206);
    assert.equal(r.headers.get('last-modified'), null);
    const w = await get(env, BASE + b.entry.name, { headers: { range: 'bytes=0-9', 'if-range': 'Thu, 01 Jan 1970 00:00:00 GMT' } });
    assert.equal(w.status, 200);
  });

  test("If-Match (Android's download manager resumes with it): 412 unless it names this build, so a resume never joins two builds", async () => {
    const env = dlEnv();
    const a = await publish(env, makeBuild());
    const url = BASE + a.entry.name;
    const first = await get(env, url, { headers: { range: 'bytes=0-1199' } });
    assert.equal(first.status, 206);
    // another APK under the same name (pack.sh refuses that; a manifest written by hand could do it)
    const b = await publish(env, makeBuild());
    assert.equal(b.entry.name, a.entry.name);
    env.KV.reads.length = 0;
    for (const [method, im] of [['GET', `"${a.entry.sha256}"`], ['HEAD', `"${a.entry.sha256}"`], ['GET', `W/"${b.entry.sha256}"`], ['GET', '"x", "y"']]) {
      const r = await get(env, url, { method, headers: { range: 'bytes=1200-', 'if-match': im } });
      assert.equal(r.status, 412, `${method} ${im}`);
      assert.equal(r.headers.get('content-range'), null);
      assert.equal(r.headers.get('content-disposition'), null, 'not a file to save');
      if (method === 'GET') assert.equal(r.text, 'The file has changed: download it again\n');
    }
    assert.deepEqual(env.KV.partReads(), [], 'no part read for a 412');
    // naming this build (strong comparison, in a list, or *): the range of it
    for (const im of [`"${b.entry.sha256}"`, `"x", "${b.entry.sha256}"`, '*']) {
      const r = await get(env, url, { headers: { range: 'bytes=1200-', 'if-match': im } });
      assert.equal(r.status, 206, im);
      assert.deepEqual(r.body, b.bytes.subarray(1200));
    }
    // and before If-None-Match (RFC 9110 13.2.2): a 412 even when If-None-Match would say 304
    const both = await get(env, url, { headers: { 'if-match': `"${a.entry.sha256}"`, 'if-none-match': `"${b.entry.sha256}"` } });
    assert.equal(both.status, 412);
    // a 412 is not a download: nothing counted for it
    const counted = downloads(env).reduce((n, x) => n + x.started + x.done, 0);
    await get(env, url, { headers: { 'if-match': '"old"' } });
    assert.equal(downloads(env).reduce((n, x) => n + x.started + x.done, 0), counted);
  });
});

describe('what goes wrong', () => {
  test('a part missing from KV: the download breaks off (no false end), and it is logged', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const { env, b, url } = await site();
    await env.KV.delete(partKey(b.entry, 1));
    const { res, ctx } = await fetchDl(env, url);
    assert.equal(res.status, 200);
    await assert.rejects(res.arrayBuffer());
    await ctx.settle();
    const { res: r2, ctx: c2 } = await fetchDl(env, url, { headers: { range: 'bytes=990-1009' } });
    await assert.rejects(r2.arrayBuffer());
    await c2.settle();
    assert.deepEqual(logged.mock.calls.map((c) => c.arguments.join(' ')), [
      `wa-dl: part 1 of ${b.entry.id} is missing`,
      `wa-dl: part 1 of ${b.entry.id} is missing`,
    ]);
  });

  test('a part of the wrong size breaks a range off too', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const { env, b, url } = await site();
    await env.KV.put(partKey(b.entry, 0), b.bytes.subarray(0, 900));
    // (a cut part is read only as far as the range goes: the range asks for more than this part has)
    const { res, ctx } = await fetchDl(env, url, { headers: { range: 'bytes=890-909' } });
    await assert.rejects(res.arrayBuffer());
    await ctx.settle();
    assert.match(logged.mock.calls[0].arguments.join(' '), /part 0 of [0-9a-f]{12} has 900 bytes, not 1000/);
  });

  test('a part with more bytes than it should have breaks off a range that goes to its end', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const { env, b, url } = await site();
    await env.KV.put(partKey(b.entry, 0), Buffer.concat([b.bytes.subarray(0, 1000), Buffer.from('more')]));
    const { res, ctx } = await fetchDl(env, url, { headers: { range: 'bytes=10-' } });
    await assert.rejects(res.arrayBuffer());
    await ctx.settle();
    assert.match(logged.mock.calls[0].arguments.join(' '), /part 0 of [0-9a-f]{12} has more than 1000 bytes/);
  });

  test("another build's name: sent to the current build's file (302, never kept), a resume (Range) gets 404", async () => {
    const { env, b } = await site();
    for (const name of ['WolfArena-1.13.0.apk', 'WolfArena-1.13.0-trial.apk', 'WolfArena.apk']) {
      const r = await get(env, BASE + name);
      assert.equal(r.status, 302, name);
      assert.equal(r.headers.get('location'), `/${TOKEN}/${b.entry.name}`);
      assert.equal(r.headers.get('cache-control'), 'no-store', 'the next publish moves it');
      assert.equal((await get(env, BASE + name, { headers: { range: 'bytes=100-' } })).status, 404, name);
      assert.equal((await get(env, BASE + name, { method: 'HEAD' })).status, 302, name);
    }
    assert.deepEqual(env.KV.partReads(), []);
  });

  test('DOWNLOAD on a page opened before a publish (or a rollback) saves the new APK, never the page', async () => {
    const env = dlEnv();
    const v13 = await publish(env, makeBuild({ version: '1.13.0' }));
    const page = await get(env, BASE); // the page, left open in a tab
    const href = /<a class="btn btn-xl" href="([^"]+)" download/.exec(page.text)[1];
    assert.equal(href, v13.entry.name);
    const v14 = await publish(env, makeBuild({ version: '1.14.0', size: 3100 }), { prev: v13 });
    // the browser follows the redirect of the old link as a download does
    const hop = await get(env, new URL(href, BASE).href);
    assert.equal(hop.status, 302);
    const file = await get(env, new URL(hop.headers.get('location'), BASE).href);
    assert.equal(file.status, 200);
    assert.equal(file.headers.get('content-type'), 'application/vnd.android.package-archive');
    assert.equal(file.headers.get('content-disposition'), 'attachment; filename="WolfArena-1.14.0.apk"');
    assert.deepEqual(file.body, v14.bytes);
    // and after a rollback, a page that showed 1.14.0 gets 1.13.0
    await env.KV.put('m', JSON.stringify({ ...v13.entry, prev: v14.entry }));
    const back = await get(env, BASE + v14.entry.name);
    assert.equal(back.headers.get('location'), `/${TOKEN}/${v13.entry.name}`);
  });

  test('nothing published yet, or a manifest that cannot be used: every .apk is 404 (the page says a build is on the way)', async () => {
    const env = dlEnv();
    assert.equal((await get(env, `${BASE}WolfArena-1.14.0.apk`)).status, 404);
    for (const bad of ['{not json', '[]', '{}', JSON.stringify({ ...makeBuild().entry, parts: 2 }), JSON.stringify({ ...makeBuild().entry, sha256: 'x' })]) {
      await env.KV.put('m', bad);
      assert.equal((await get(env, `${BASE}WolfArena-1.14.0.apk`)).status, 404, bad);
      assert.equal((await get(env, BASE)).status, 200, bad);
    }
  });

  test('KV down: 503 "try again in a minute" for the file, the page says so with 503', async (t) => {
    t.mock.method(console, 'error', () => {});
    const { env, url } = await site();
    env.KV.fail = new Error('KV is down');
    const r = await get(env, url);
    assert.equal(r.status, 503);
    assert.equal(r.headers.get('retry-after'), '60');
    assert.equal(r.text, 'Try again in a minute\n');
    const p = await get(env, BASE);
    assert.equal(p.status, 503);
    assert.equal(p.headers.get('retry-after'), '60');
    assert.match(p.text, /BACK IN A MOMENT/);
  });
});

describe('the first manifest (written by the first pack.sh)', () => {
  test('{id, name, size, parts, sha256} alone: 20 MiB parts, the version from the name, served whole and in ranges', async () => {
    const env = dlEnv();
    const size = PART_BYTES + 1500;
    const b = makeBuild({ size, psize: PART_BYTES, name: 'WolfArena-1.13.0-trial.apk' });
    await publish(env, b, { manifest: false });
    const { id, name, parts, sha256 } = b.entry;
    await env.KV.put('m', JSON.stringify({ id, name, size, parts, sha256 }));
    const url = BASE + name;
    const r = await get(env, url);
    assert.equal(r.status, 200);
    assert.equal(r.headers.get('last-modified'), null);
    assert.equal(sha(r.body), sha256);
    const s = await get(env, url, { headers: { range: `bytes=${PART_BYTES - 10}-${PART_BYTES + 9}` } });
    assert.equal(s.status, 206);
    assert.equal(s.headers.get('content-range'), `bytes ${PART_BYTES - 10}-${PART_BYTES + 9}/${size}`);
    assert.deepEqual(s.body, b.bytes.subarray(PART_BYTES - 10, PART_BYTES + 10));
    const page = await get(env, BASE);
    assert.match(page.text, /VERSION 1\.13\.0/);
    assert.match(page.text, /href="WolfArena-1\.13\.0-trial\.apk"/);
  });
});
