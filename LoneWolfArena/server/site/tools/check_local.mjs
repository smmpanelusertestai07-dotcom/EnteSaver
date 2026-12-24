#!/usr/bin/env node
// Plays the whole site in workerd, the runtime Cloudflare runs it in, with Cloudflare's own static
// server in front (both come with wrangler): what the tests in test/ cannot see. It makes a copy of
// this folder with invented final values, lets wrangler make the very bundle a deploy would send
// (--dry-run: nothing leaves this computer), and asks over a real connection:
//   every page and file with its headers, without the Worker being called; the page "not found"; the
//   download whole, in pieces and by HEAD; the short links; "Open in Chrome"; the numbers in D1.
//
//   node site/tools/check_local.mjs [--serve]          (in the folder server/)
//
// Exit code 0: every line is ok. --serve: afterwards the site stays up, to look at in a browser on
// this computer (Ctrl-C ends it).
import { spawnSync } from 'node:child_process';
import { cpSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Miniflare, convertV4MiniflareOptions } from 'miniflare';
import { unstable_getMiniflareWorkerOptions as optionsOf } from 'wrangler';
import { PART_BYTES } from '../../dl/src/build.js';
import { PAGE_HEADERS } from '../src/headers.js';
import { makeApk } from '../test/apk-maker.mjs';
import { CHROME, FACEBOOK, FINAL, INSTAGRAM, finished, sha } from '../test/helpers.mjs';
import { factsOf, withFacts } from './apk.mjs';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));
const SERVE = process.argv.includes('--serve');
const root = mkdtempSync(join(tmpdir(), 'site-local-'));
process.on('exit', () => rmSync(root, { recursive: true, force: true })); // (also after Ctrl-C, which wrangler answers by ending the process)
const fails = [];
const check = (ok, what) => { console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) fails.push(what); };

// ---- the copy, with a file of two parts
const apk = makeApk({ library: Buffer.alloc(PART_BYTES / 2 + 4321, 9) });
const raw = withFacts(finished(), factsOf(apk), '2026-12-26');
for (const p of ['site', 'dl/src']) cpSync(join(SERVER, p), join(root, p), { recursive: true, filter: (f) => !/\/site\/(?:build|\.wrangler|private\.json)/.test(f) });
symlinkSync(join(SERVER, 'node_modules'), join(root, 'node_modules'));
writeFileSync(join(root, 'package.json'), '{"type":"module"}');
writeFileSync(join(root, 'site/brand.json'), JSON.stringify(raw));
for (const n of ['privacy', 'terms']) writeFileSync(join(root, `site/legal/${n}.txt`), FINAL(n));
const list = JSON.parse(readFileSync(join(SERVER, 'site/pictures/list.json'), 'utf8')).map((p) => ({ ...p, drawn: undefined }));
writeFileSync(join(root, 'site/pictures/list.json'), JSON.stringify(list));

let mf = null;
try {
  const wrangler = join(dirname(createRequire(import.meta.url).resolve('wrangler/package.json')), 'bin/wrangler.js');
  const dry = spawnSync(process.execPath, [wrangler, 'deploy', '--dry-run', '--outdir', join(root, 'out'), '-c', 'site/wrangler.toml'], { cwd: root, encoding: 'utf8', env: { ...process.env, WRANGLER_SEND_METRICS: 'false', CI: '1' }, timeout: 100_000 });
  check(dry.status === 0 && /site: state "live"/.test(dry.stdout + dry.stderr), 'wrangler makes the site and its bundle as for a deploy (dry run)');
  if (dry.status !== 0) throw new Error(dry.stdout + dry.stderr);
  const bundle = readdirSync(join(root, 'out')).find((f) => f.endsWith('.js'));

  // ---- the runtime with the settings of wrangler.toml
  const { workerOptions } = optionsOf(join(root, 'site/wrangler.toml'));
  mf = new Miniflare(convertV4MiniflareOptions({
    cf: false, host: '127.0.0.1', port: 0,
    workers: [{
      name: 'wa-site', compatibilityDate: workerOptions.compatibilityDate, compatibilityFlags: workerOptions.compatibilityFlags,
      modules: [{ type: 'ESModule', path: join(root, 'out', bundle) }], modulesRoot: join(root, 'out'),
      kvNamespaces: { KV: 'kv' }, d1Databases: { DB: 'db' }, assets: workerOptions.assets,
    }],
  }));
  const base = await mf.ready;
  const kv = await mf.getKVNamespace('KV');
  const db = await mf.getD1Database('DB');
  const id = `s:${sha(apk).slice(0, 12)}`;
  const part = (i) => kv.put(`${id}:${String(i).padStart(3, '0')}`, new Uint8Array(apk.subarray(i * PART_BYTES, (i + 1) * PART_BYTES)).buffer);
  for (const file of ['0010_downloads.sql', '0023_site.sql']) {
    const sql = readFileSync(join(SERVER, 'migrations', file), 'utf8').replace(/--[^\n]*/g, '');
    for (const s of sql.split(';').map((x) => x.trim()).filter(Boolean)) await db.prepare(s).run();
  }
  const ask = async (path, headers = {}, method = 'GET') => {
    const r = await fetch(new URL(path, base), { method, headers: { 'user-agent': CHROME, ...headers }, redirect: 'manual' });
    return { status: r.status, h: r.headers, to: r.headers.get('location'), body: Buffer.from(await r.arrayBuffer()) };
  };
  const rows = async () => (await db.prepare('SELECT source, ver, visits, started, done FROM site_days ORDER BY source, ver').all()).results;

  // ---- the static files, answered without the Worker
  const files = readdirSync(join(root, 'site/build/public'), { recursive: true, withFileTypes: true }).filter((e) => e.isFile()).map((e) => join(e.parentPath, e.name).slice(join(root, 'site/build/public').length));
  const strict = (h) => Object.entries(PAGE_HEADERS).filter(([k, v]) => h.get(k) !== v).map(([k]) => `${k}=${h.get(k)}`);
  for (const p of ['/', '/support', '/check', '/privacy', '/terms']) {
    const r = await ask(p);
    const want = readFileSync(join(root, 'site/build/public', p === '/' ? 'index.html' : `${p}.html`));
    check(r.status === 200 && r.body.equals(want) && r.h.get('content-type') === 'text/html; charset=utf-8', `${p} is the page we made`);
    check(strict(r.h).length === 0, `${p} has the strict headers ${strict(r.h).join(' | ')}`);
    check(!r.h.get('set-cookie') && !r.h.get('x-robots-tag') && /max-age=0/.test(r.h.get('cache-control')), `${p}: no cookie, open to search engines, always asked for anew`);
  }
  for (const f of files.filter((x) => x.startsWith('/a/'))) {
    const r = await ask(f);
    if (r.status !== 200 || r.h.get('cache-control') !== 'public, max-age=31536000, immutable' || strict(r.h).length) check(false, `${f}: ${r.status} ${r.h.get('cache-control')} ${strict(r.h)}`);
  }
  check(true, `${files.filter((x) => x.startsWith('/a/')).length} pictures, fonts and style sheets, kept for a year`);
  for (const f of ['/favicon.ico', '/icon.svg', '/icon-180.png', '/icon-192.png', '/logo-512.png', '/share-1200x630.jpg']) {
    const r = await ask(f);
    check(r.status === 200 && r.h.get('cross-origin-resource-policy') === 'cross-origin' && r.h.get('cache-control') === 'public, max-age=86400', `${f} may be shown by other sites`);
  }
  for (const [f, type] of [['/robots.txt', /^text\/plain/], ['/sitemap.xml', /xml/], ['/site.webmanifest', /manifest\+json|json/]]) { const r = await ask(f); check(r.status === 200 && type.test(r.h.get('content-type')), `${f} (${r.h.get('content-type')})`); }
  const lost = await ask('/no/such/page');
  check(lost.status === 404 && lost.body.includes('This page does not exist') && strict(lost.h).length === 0, 'an address we do not have: our page "not found", status 404, strict headers');
  check((await ask('/_headers')).status === 404, '_headers itself is not given out');
  const slash = await ask('/support/');
  check([301, 307, 308].includes(slash.status) && slash.to === '/support', '/support/ leads to /support');
  check((await ask('/?s=ig')).body.equals((await ask('/')).body), 'the source of a visit changes nothing on the page');

  // ---- the download, as tools/load_apk.mjs brings the file into the store: part by part, "about" last
  await part(0);
  const early = await ask('/get');
  check(early.status === 503 && early.body.includes('The download is not ready') && early.h.get('retry-after') === '300' && strict(early.h).length === 0, 'DOWNLOAD while half of the file is in the store: our page "not ready", strict headers');
  await part(1);
  await kv.put(`${id}:about`, '{}');
  const start = await ask('/get', { referer: new URL('/?s=ig', base).href });
  check(start.status === 302 && start.to === `/dl/${raw.short_name}-1.0.0.apk?s=ig`, 'DOWNLOAD leads to the file, with the source of the visit');
  const file = await ask(start.to);
  check(file.status === 200 && sha(file.body) === sha(apk) && +file.h.get('content-length') === apk.length, `the file comes whole (${apk.length} bytes in ${Math.ceil(apk.length / PART_BYTES)} parts)`);
  check(file.h.get('content-type') === 'application/vnd.android.package-archive' && file.h.get('content-disposition') === `attachment; filename="${raw.short_name}-1.0.0.apk"`, 'as an app, with name and version');
  const head = await ask(start.to, {}, 'HEAD');
  check(head.status === 200 && +head.h.get('content-length') === apk.length && head.body.length === 0 && head.h.get('accept-ranges') === 'bytes', 'HEAD: length, and that it can go on after a break');
  const from = PART_BYTES - 1000;
  const piece = await ask(start.to, { range: `bytes=${from}-${from + 1999}`, 'if-range': file.h.get('etag') });
  check(piece.status === 206 && piece.body.equals(apk.subarray(from, from + 2000)) && piece.h.get('content-range') === `bytes ${from}-${from + 1999}/${apk.length}`, 'a piece across two parts');
  const rest = await ask(start.to, { range: `bytes=${from}-`, 'if-range': file.h.get('etag') });
  check(rest.status === 206 && rest.body.equals(apk.subarray(from)), 'and the rest after a break');
  for (const [name, ua] of [['Instagram', INSTAGRAM], ['Facebook', FACEBOOK]]) {
    const r = await ask('/get?s=ig', { 'user-agent': ua });
    check(r.status === 200 && r.body.includes('intent://kelpvarn.example/?s=ig#Intent;scheme=https;package=com.android.chrome;end') && r.body.includes('/get?here=1&amp;s=ig'), `inside ${name}: "Open in Chrome"`);
  }
  check((await ask('/get?here=1', { 'user-agent': INSTAGRAM })).status === 302, 'and the file there all the same, if somebody wants it');
  const link = await ask('/tg');
  check(link.status === 302 && link.to === '/?s=tg', '/tg leads to the page with its source');
  check((await ask('/tgx-unknown')).status === 404, 'a code that is not in the list: "not found"');
  check((await ask('/get', {}, 'POST')).status === 405, 'only GET and HEAD');

  // ---- the numbers, written a few seconds later: first the downloads, then the visit that came after
  let got = [];
  const written = () => got.reduce((n, r) => n + r.done, 0) >= 2 && got.some((r) => r.source === 'tg');
  for (let i = 0; i < 60 && !written(); i++) { await new Promise((r) => setTimeout(r, 300)); got = await rows(); }
  const total = (k) => got.filter((r) => r.source === k).reduce((o, r) => ({ visits: o.visits + r.visits, started: o.started + r.started, done: o.done + r.done }), { visits: 0, started: 0, done: 0 });
  check(JSON.stringify(total('ig')) === JSON.stringify({ visits: 0, started: 1, done: 2 }), `counted for "ig": ${JSON.stringify(total('ig'))} (the whole file, and the rest after a break)`);
  check(total('tg').visits === 1, `counted for "tg": ${JSON.stringify(total('tg'))}`);
  const old = await db.prepare('SELECT * FROM downloads').all();
  check(old.results.length === 1, 'and the table of downloads per file goes on as today');
  if (SERVE && !fails.length) { console.log(`\nLook at it: ${base}  (Ctrl-C ends it)`); await new Promise((r) => process.once('SIGINT', r)); }
} catch (e) { check(false, e.stack || String(e)); } finally {
  await mf?.dispose();
}
console.log(fails.length ? `\n${fails.length} FAILED` : '\nall ok');
process.exit(fails.length ? 1 : 0);
