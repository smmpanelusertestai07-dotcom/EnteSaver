#!/usr/bin/env node
// Plays wa-dl in workerd, the runtime Cloudflare runs it in (miniflare, installed with wrangler), with
// a KV namespace and a D1 database of its own in memory: what the node tests (dl/test/) cannot see.
// The bundled pictures and fonts load as wrangler.toml's [rules] say, every answer goes over a real
// HTTP connection, and these hold there:
//   the page and its files (the same picture twice: whole both times), the APK whole with its
//   Content-Length and SHA-256, ranges across part boundaries, HEAD with the Content-Length a GET
//   would have and no body, 304, 412 (If-Match), 416, an old name sent to the current file, the
//   bare 404, the downloads counter in D1, and a download whose part is missing breaking off (never
//   a short file that looks whole).
// Nothing leaves the machine (no Cloudflare account, no network: cf: false).
//
//   cd LoneWolfArena/server && node dl/tools/check_local.mjs [--serve]
//
// Exit 0 when every check holds; the failures are listed otherwise. With --serve, once every check
// holds, the site stays up with its test build (3 MB of random bytes: not a real APK) and the
// address of its page is printed, to look at in a browser on this computer (Ctrl-C ends it).
import { createHash, randomBytes } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import http from 'node:http';
import { fileURLToPath } from 'node:url';
import { Miniflare, convertV4MiniflareOptions } from 'miniflare';

const DL = new URL('../', import.meta.url);
const SERVE = process.argv.includes('--serve');
const at = (path) => fileURLToPath(new URL(path, DL)); // (miniflare reads a module's path from the working directory)
const TOKEN = randomBytes(36).toString('base64url');
const SIZE = 3_000_123;
const PSIZE = 1_000_000;
const sha = (b) => createHash('sha256').update(b).digest('hex');

const apk = randomBytes(SIZE);
apk.set([0x50, 0x4b, 0x03, 0x04], 0);
const hash = sha(apk);
const build = {
  id: hash.slice(0, 12),
  name: 'WolfArena-1.14.0.apk',
  size: SIZE,
  parts: Math.ceil(SIZE / PSIZE),
  psize: PSIZE,
  sha256: hash,
  version: '1.14.0',
  date: Date.UTC(2026, 11, 5, 6, 30),
  notes: ['A line of what is new', 'Another line of what is new'],
  prev: null,
};

const fails = [];
function check(ok, what) {
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`);
  if (!ok) fails.push(what);
}

// (miniflare 5 takes its own form of options; this is the long-standing one, converted)
const mf = new Miniflare(convertV4MiniflareOptions({
  cf: false,
  host: '127.0.0.1',
  port: 0,
  workers: [
    {
      name: 'wa-dl',
      // the modules as wrangler bundles them: src/*.js, and site/'s pictures and fonts as Data
      // (wrangler.toml [rules]); src/index.js first, the main module
      modulesRoot: fileURLToPath(DL),
      modules: [
        ...['index.js', ...readdirSync(new URL('src/', DL)).filter((f) => f.endsWith('.js') && f !== 'index.js')].map((f) => ({ type: 'ESModule', path: at(`src/${f}`) })),
        ...readdirSync(new URL('site/', DL)).filter((f) => /\.(webp|woff2|png)$/.test(f)).map((f) => ({ type: 'Data', path: at(`site/${f}`) })),
      ],
      compatibilityDate: '2026-11-01',
      bindings: { TOKEN, NEW_HOME: '' }, // (the page that offers the file)
      kvNamespaces: ['KV'],
      d1Databases: ['DB'],
    },
  ],
}));

// a request over HTTP: {status, headers, body (Buffer)}
function request(base, path, method = 'GET', headers = {}) {
  return new Promise((resolve, reject) => {
    const req = http.request(new URL(path, base), { method, headers, agent: false }, (res) => {
      const chunks = [];
      res.on('data', (c) => chunks.push(c));
      res.on('end', () => resolve({ status: res.statusCode, headers: res.headers, body: Buffer.concat(chunks) }));
      res.on('error', reject);
    });
    req.on('error', reject);
    req.end();
  });
}

try {
  const base = await mf.ready;
  const kv = await mf.getKVNamespace('KV');
  for (let i = 0; i < build.parts; i++) {
    await kv.put(`${build.id}:${String(i).padStart(3, '0')}`, apk.subarray(i * PSIZE, Math.min(SIZE, (i + 1) * PSIZE)));
  }
  await kv.put('m', JSON.stringify(build));
  const db = await mf.getD1Database('DB');
  const ddl = readFileSync(new URL('../migrations/0010_downloads.sql', DL), 'utf8').replace(/--[^\n]*/g, '').replace(/\s+/g, ' ').trim();
  await db.prepare(ddl.replace(/;$/, '')).run();

  const T = `/${TOKEN}/`;
  const page = await request(base, T);
  check(page.status === 200 && page.headers['content-type'] === 'text/html; charset=utf-8', 'the page: 200, HTML');
  check(/default-src 'none'/.test(page.headers['content-security-policy'] || '') && page.headers['set-cookie'] === undefined, 'the page: the CSP, no cookie');
  check(page.body.toString().includes('WOLF ARENA') && !page.body.toString().includes(TOKEN), 'the page: its words, never the token');
  const refs = [...page.body.toString().matchAll(/(?:src|href|srcset)="(s\/[^"? ]+\?v=[0-9a-f]{10})/g)].map((m) => m[1]);
  check(refs.length > 5, `the page names its files (${refs.length})`);
  for (const ref of [...new Set(refs)]) {
    const name = ref.slice(2, ref.indexOf('?'));
    const a = await request(base, T + ref);
    const b = await request(base, T + ref);
    const file = readFileSync(new URL(`site/${name}`, DL));
    const css = name.endsWith('.css');
    check(a.status === 200 && b.status === 200 && (css ? a.body.length > 1000 : a.body.equals(file)) && b.body.equals(a.body),
      `${name}: whole, twice (${a.body.length} bytes)`);
    check(a.headers['cache-control'] === 'private, max-age=31536000, immutable' && Number(a.headers['content-length']) === a.body.length,
      `${name}: a year's cache, Content-Length`);
  }

  const url = T + build.name;
  const whole = await request(base, url);
  check(whole.status === 200 && whole.body.length === SIZE && sha(whole.body) === hash, 'the APK: 200, every byte (SHA-256)');
  check(whole.headers['content-length'] === String(SIZE), `the APK: Content-Length ${whole.headers['content-length']}`);
  check(whole.headers['content-type'] === 'application/vnd.android.package-archive' && whole.headers.etag === `"${hash}"`, 'the APK: type and ETag');
  check(whole.headers['content-disposition'] === `attachment; filename="${build.name}"`, 'the APK: its file name');

  const r = await request(base, url, 'GET', { range: `bytes=${PSIZE - 5}-${2 * PSIZE + 4}` });
  check(r.status === 206 && r.headers['content-range'] === `bytes ${PSIZE - 5}-${2 * PSIZE + 4}/${SIZE}`, 'a range across two part boundaries: 206, Content-Range');
  check(r.body.equals(apk.subarray(PSIZE - 5, 2 * PSIZE + 5)) && r.headers['content-length'] === String(PSIZE + 10), 'the range: its bytes, its Content-Length');
  const last = await request(base, url, 'GET', { range: 'bytes=-1' });
  check(last.status === 206 && last.body.length === 1 && last.body[0] === apk[SIZE - 1], 'the last byte');

  const head = await request(base, url, 'HEAD');
  check(head.status === 200 && head.headers['content-length'] === String(SIZE) && head.body.length === 0, `HEAD: 200, Content-Length ${head.headers['content-length']}, no body`);
  const headR = await request(base, url, 'HEAD', { range: 'bytes=10-19' });
  check(headR.status === 206 && headR.headers['content-length'] === '10' && headR.headers['content-range'] === `bytes 10-19/${SIZE}`, `HEAD with a range: 206, Content-Length ${headR.headers['content-length']}`);
  check((await request(base, url, 'GET', { range: `bytes=${SIZE}-` })).status === 416, 'a range past the end: 416');
  check((await request(base, url, 'GET', { 'if-none-match': `"${hash}"` })).status === 304, 'If-None-Match: 304');
  const im = await request(base, url, 'GET', { range: 'bytes=100-', 'if-match': '"another build"' });
  check(im.status === 412 && im.headers['content-range'] === undefined && !im.headers['content-disposition'], 'If-Match of another build: 412, no bytes');
  const imOk = await request(base, url, 'GET', { range: 'bytes=100-109', 'if-match': `"${hash}"` });
  check(imOk.status === 206 && imOk.body.equals(apk.subarray(100, 110)), 'If-Match of this build: the range');
  const old = await request(base, `${T}WolfArena-1.13.0.apk`);
  check(old.status === 302 && old.headers.location === url && old.headers['cache-control'] === 'no-store', `an old name: 302 to the current file (${old.headers.location})`);
  const nf = await request(base, `/x${TOKEN}/${build.name}`);
  check(nf.status === 404 && nf.body.toString() === 'Not found\n', 'a wrong token: the bare 404');

  await new Promise((res) => setTimeout(res, 300));
  const rows = (await db.prepare('SELECT build, ver, started, done FROM downloads').all()).results;
  // started: the whole file (from byte 0); done: the whole file and the last byte (both reach the end)
  check(rows.length === 1 && rows[0].build === build.id && rows[0].ver === '1.14.0' && rows[0].started === 1 && rows[0].done === 2,
    `the counter in D1: ${JSON.stringify(rows)}`);

  await kv.delete(`${build.id}:001`);
  let broke = false;
  try {
    broke = (await request(base, url)).body.length < SIZE;
  } catch {
    broke = true;
  }
  check(broke, 'a part missing: the download breaks off (never a short file that looks whole)');
  await kv.put(`${build.id}:001`, apk.subarray(PSIZE, 2 * PSIZE));

  if (SERVE && !fails.length) {
    console.log(`\nall checks hold in workerd. The page, with the test build: ${new URL(T, base)}  (Ctrl-C ends it)`);
    await new Promise(() => {}); // until Ctrl-C
  }
} catch (e) {
  fails.push(String(e && e.stack ? e.stack : e));
  console.log('FAIL', e);
} finally {
  await mf.dispose();
}
console.log(fails.length ? `\n${fails.length} FAILED` : '\nall checks hold in workerd');
process.exit(fails.length ? 1 : 0);
