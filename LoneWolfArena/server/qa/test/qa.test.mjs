// wa-qa (qa/README.txt): the download site's test slot alone, under a secret and a KV namespace of
// its own. At /<TOKEN>/t/<key>/<name> it answers exactly as wa-dl does at that address (the same
// code, dl/src/test.js), from the keys dl/tools/pack.sh --test writes; every other path and method
// is wa-dl's bare 404 and reads no KV; it reads nothing of its environment but TOKEN and KV (no
// D1). tools/deploy.sh binds only wa-qa's own namespace and refuses wa-dl's.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { ASSETS, Ctx, KVShim, handle as dlHandle, makeBuild, newDb, publish } from '../../dl/test/helpers.mjs';
import { handle } from '../src/app.js';
import worker from '../src/index.js';

const HOUR = 3600 * 1000;
const TOKEN = randomBytes(32).toString('base64url'); // a new random one every run (the real one is a Worker secret)
const ORIGIN = 'https://wa-qa.test';
const isTestKey = (k) => k === 't' || /^t:[0-9a-f]{12}:[0-9]{3}$/.test(k);

// A test build stored the way dl/tools/pack.sh --test stores it (the key "t" and its parts
// "t:<id>:000", ...): {bytes, t (its manifest), path (the link's path)}. o: name, key, until, size.
async function putTest(kv, o = {}) {
  const b = makeBuild({ size: o.size ?? 2500 });
  const { id, size, parts, psize, sha256 } = b.entry;
  const t = { id, name: o.name ?? 'WolfArenaUnity-test-0123abc.apk', size, parts, psize, sha256, key: o.key ?? randomBytes(16).toString('hex'), until: o.until ?? Date.now() + 6 * HOUR };
  for (let i = 0; i < parts; i++) {
    await kv.put(`t:${id}:${String(i).padStart(3, '0')}`, b.bytes.subarray(i * psize, Math.min(size, (i + 1) * psize)));
  }
  await kv.put('t', JSON.stringify(t));
  kv.reads.length = 0;
  return { bytes: b.bytes, t, path: `/${TOKEN}/t/${t.key}/${t.name}` };
}

// One request through a router (wa-qa's handle or wa-dl's), as a comparable whole: status, every
// header, the body; after its background work is done.
async function answer(router, env, path, init = {}, now = Date.now()) {
  const ctx = new Ctx();
  const res = await router(new Request(new URL(path, ORIGIN), init), env, ctx, now);
  const body = Buffer.from(await res.arrayBuffer());
  await ctx.settle();
  return { status: res.status, headers: [...res.headers].sort(), body };
}

const downloads = (DB) => DB.db.prepare('SELECT COUNT(*) AS n FROM downloads').get().n;

describe('the test link', () => {
  test("t/<key>/<name>: the very answers wa-dl gives at that address, from the same KV reads, never counted", async () => {
    const kv = new KVShim();
    const DB = newDb();
    const dl = { TOKEN, KV: kv, DB };
    const env = { TOKEN, KV: kv };
    const x = await putTest(kv);
    const etag = `"${x.t.sha256}"`;
    const variants = [
      {},
      { method: 'HEAD' },
      { headers: { range: 'bytes=990-1009' } },
      { headers: { range: 'bytes=1000-1999' } },
      { headers: { range: 'bytes=500-2100' } },
      { headers: { range: 'bytes=-700' } },
      { headers: { range: 'bytes=2499-' } },
      { method: 'HEAD', headers: { range: 'bytes=10-19' } },
      { headers: { range: 'bytes=2500-' } },
      { headers: { range: 'bytes=0-1,5-9' } },
      { headers: { 'if-none-match': etag } },
      { headers: { 'if-none-match': '"other"' } },
      { headers: { range: 'bytes=1200-', 'if-match': '"another build"' } },
      { method: 'HEAD', headers: { 'if-match': '"another build"' } },
      { headers: { range: 'bytes=1200-', 'if-match': etag } },
      { headers: { range: 'bytes=1000-', 'if-range': etag } },
      { headers: { range: 'bytes=1000-', 'if-range': '"0123"' } },
    ];
    const statuses = [];
    for (const init of variants) {
      kv.reads.length = 0;
      const want = await answer(dlHandle, dl, x.path, init);
      const dlReads = [...kv.reads];
      kv.reads.length = 0;
      const got = await answer(handle, env, x.path, init);
      assert.deepEqual(got, want, JSON.stringify(init));
      assert.deepEqual(kv.reads, dlReads, `the same keys, read the same way: ${JSON.stringify(init)}`);
      statuses.push(got.status);
    }
    assert.deepEqual(statuses, [200, 200, 206, 206, 206, 206, 206, 206, 416, 200, 304, 200, 412, 412, 206, 206, 200]);
    const r = await answer(handle, env, x.path);
    assert.deepEqual(r.body, x.bytes);
    const h = new Map(r.headers);
    assert.equal(h.get('content-type'), 'application/vnd.android.package-archive');
    assert.equal(h.get('content-disposition'), `attachment; filename="${x.t.name}"`);
    assert.equal(h.get('etag'), etag);
    assert.equal(h.get('accept-ranges'), 'bytes');
    assert.match(h.get('cache-control'), /(?:^|, )no-store(?:,|$)/);
    assert.equal(h.get('set-cookie'), undefined);
    const head = new Map((await answer(handle, env, x.path, { method: 'HEAD' })).headers);
    assert.equal(head.get('content-length'), String(x.bytes.length), 'HEAD: the Content-Length of the GET');
    assert.equal(downloads(DB), 0, 'a test download is never counted');
  });

  test('another key or name, no test, or its time up: the bare 404, after reading "t" alone', async () => {
    const kv = new KVShim();
    const env = { TOKEN, KV: kv };
    const bare = await answer(handle, env, '/');
    assert.deepEqual(await answer(handle, env, `/${TOKEN}/t/${'a'.repeat(32)}/WolfArena-test.apk`), bare, 'no test');
    const until = Date.now() + HOUR;
    const x = await putTest(kv, { until });
    assert.equal((await answer(handle, env, x.path, {}, until - 1)).status, 200, 'a millisecond before its time is up');
    assert.deepEqual(await answer(handle, env, x.path, {}, until), bare, 'at its time');
    for (const p of [
      `/${TOKEN}/t/${x.t.key.replace(/^./, (c) => (c === '0' ? '1' : '0'))}/${x.t.name}`,
      `/${TOKEN}/t/${'0'.repeat(32)}/${x.t.name}`,
      `/${TOKEN}/t/${x.t.key}/WolfArena-other.apk`,
    ]) {
      kv.reads.length = 0;
      assert.deepEqual(await answer(handle, env, p), bare, p);
      assert.deepEqual(kv.reads, [['t', 'json']], p);
    }
  });
});

describe('nothing else', () => {
  test("every other path and method: wa-dl's bare 404, reading no KV (no page, no build, no page files, no redirect)", async () => {
    const kv = new KVShim();
    const dl = { TOKEN, KV: kv, DB: newDb() };
    const env = { TOKEN, KV: kv };
    const build = await publish({ KV: kv }, makeBuild());
    const x = await putTest(kv);
    const bare = await answer(handle, env, '/');
    const bareHead = await answer(handle, env, '/', { method: 'HEAD' });
    assert.equal(bare.status, 404);
    assert.equal(bare.body.toString('utf8'), 'Not found\n');
    assert.deepEqual(bare, await answer(dlHandle, dl, '/'), "wa-dl's own 404");
    // what wa-dl serves under its token (the page, its redirect, its files, the build), never wa-qa
    const dlOnly = [`/${TOKEN}/`, `/${TOKEN}`, `/${TOKEN}/s/${Object.keys(ASSETS)[0]}`, `/${TOKEN}/${build.entry.name}`, `/${TOKEN}/${x.t.name}`];
    for (const p of dlOnly) assert.notEqual((await answer(dlHandle, dl, p)).status, 404, `wa-dl serves ${p}`);
    const other = [
      ...dlOnly,
      '/x', '/t', `/t/${x.t.key}/${x.t.name}`, '/robots.txt', '/favicon.ico',
      `/${TOKEN}x/t/${x.t.key}/${x.t.name}`, `/${TOKEN.slice(1)}/t/${x.t.key}/${x.t.name}`, `/${TOKEN.toUpperCase()}/t/${x.t.key}/${x.t.name}`,
      `/${randomBytes(32).toString('base64url')}/t/${x.t.key}/${x.t.name}`,
      `/${TOKEN}/T/${x.t.key}/${x.t.name}`, `/${TOKEN}/s/t/${x.t.key}/${x.t.name}`, `/${TOKEN}//t/${x.t.key}/${x.t.name}`,
      `/${TOKEN}/t`, `/${TOKEN}/t/`, `/${TOKEN}/t/${x.t.key}`, `/${TOKEN}/t/${x.t.key}/`, `/${TOKEN}/m`, `/${TOKEN}/t%2F${x.t.key}/${x.t.name}`,
    ];
    kv.reads.length = 0;
    for (const p of other) {
      assert.deepEqual(await answer(handle, env, p), bare, p);
      assert.deepEqual(await answer(handle, env, p, { method: 'HEAD' }), bareHead, `HEAD ${p}`);
      assert.deepEqual(await answer(handle, env, p, { method: 'POST' }), bare, `POST ${p}`);
    }
    for (const method of ['POST', 'PUT', 'DELETE', 'PATCH', 'OPTIONS']) {
      assert.deepEqual(await answer(handle, env, x.path, { method }), bare, `${method} on the link itself`);
    }
    assert.deepEqual(kv.reads, [], 'none of them reads KV');
    assert.equal((await answer(handle, env, x.path)).status, 200, 'while the link itself is served');
  });

  test('of its environment it reads only TOKEN and KV (no D1, no other binding), and of KV only the test keys', async () => {
    const kv = new KVShim();
    await publish({ KV: kv }, makeBuild());
    const x = await putTest(kv);
    const seen = new Set();
    const env = new Proxy({ TOKEN, KV: kv, DB: newDb(), OTHER: {} }, {
      get(o, k) {
        seen.add(String(k));
        return o[k];
      },
      has(o, k) {
        seen.add(`in ${String(k)}`);
        return k in o;
      },
    });
    for (const init of [{}, { method: 'HEAD' }, { headers: { range: 'bytes=990-1009' } }, { headers: { range: 'bytes=-10' } }]) {
      assert.ok([200, 206].includes((await answer(handle, env, x.path, init)).status), JSON.stringify(init));
    }
    for (const p of ['/', `/${TOKEN}/`, `/${TOKEN}/t/${'0'.repeat(32)}/${x.t.name}`]) assert.equal((await answer(handle, env, p)).status, 404, p);
    assert.deepEqual([...seen].sort(), ['KV', 'TOKEN']);
    assert.ok(kv.reads.length > 1 && kv.reads.every(([k]) => isTestKey(k)), JSON.stringify(kv.reads));
  });

  test('no usable TOKEN: every path answers 404, the link too, reading no KV; said once in the log', async (t) => {
    const logged = t.mock.method(console, 'error', () => {});
    const kv = new KVShim();
    const x = await putTest(kv);
    for (const bad of [undefined, '', 'short', 'x'.repeat(31), `${'x'.repeat(40)}!`, 'y'.repeat(129), 12345]) {
      const env = bad === undefined ? { KV: kv } : { TOKEN: bad, KV: kv };
      for (const p of ['/', x.path, `/${bad}/t/${x.t.key}/${x.t.name}`]) {
        assert.equal((await answer(handle, env, p)).status, 404, `${bad} ${p}`);
      }
    }
    assert.deepEqual(kv.reads, []);
    assert.equal(logged.mock.callCount(), 1);
    assert.match(logged.mock.calls[0].arguments.join(' '), /^wa-qa: the secret TOKEN is not set/);
  });

  test('the main module exports only the fetch handler, which serves the link', async () => {
    const src = readFileSync(new URL('../src/index.js', import.meta.url), 'utf8');
    assert.deepEqual(src.split('\n').filter((l) => /^export\b/.test(l)), ['export default {']);
    const kv = new KVShim();
    const x = await putTest(kv);
    const ctx = new Ctx();
    const res = await worker.fetch(new Request(new URL(x.path, ORIGIN)), { TOKEN, KV: kv }, ctx);
    assert.equal(res.status, 200);
    assert.deepEqual(Buffer.from(await res.arrayBuffer()), x.bytes);
    await ctx.settle();
  });
});

describe('tools/deploy.sh', () => {
  const DEPLOY = fileURLToPath(new URL('../tools/deploy.sh', import.meta.url));
  const MAIN = fileURLToPath(new URL('../src/index.js', import.meta.url));
  const DL_KV = readFileSync(new URL('../../dl/wrangler.toml', import.meta.url), 'utf8').match(/^id = "([0-9a-f]{32})"$/m)[1];
  const QA_KV = randomBytes(16).toString('hex');
  let dir;
  let fake;
  before(() => {
    dir = mkdtempSync(join(tmpdir(), 'wa-qa-deploy-'));
    // a stand-in for wrangler: keeps its arguments, its working folder, its config and its stdin
    fake = join(dir, 'wrangler.cjs');
    writeFileSync(fake, `#!/usr/bin/env node
const fs = require('fs');
const out = process.env.FAKE_OUT;
const args = process.argv.slice(2);
fs.writeFileSync(out + '/args.json', JSON.stringify(args));
const i = args.indexOf('--config');
if (i >= 0) {
  fs.copyFileSync(args[i + 1], out + '/config.toml');
  fs.writeFileSync(out + '/cwd', String(process.cwd() === fs.realpathSync(require('path').dirname(args[i + 1]))));
}
fs.writeFileSync(out + '/stdin', fs.readFileSync(0));
`);
    chmodSync(fake, 0o755);
  });
  after(() => rmSync(dir, { recursive: true, force: true }));

  // deploy.sh with env (and nothing else of this process's environment but PATH), args and stdin:
  // {status, stderr, out (what the stand-in kept: null when it did not run)}
  let runs = 0;
  function run(env, args = [], input = '') {
    const out = join(dir, `run${++runs}`);
    mkdirSync(out);
    const r = spawnSync('bash', [DEPLOY, ...args], { env: { PATH: process.env.PATH, WRANGLER: fake, FAKE_OUT: out, ...env }, input, encoding: 'utf8' });
    const kept = (f) => readFileSync(join(out, f), 'utf8');
    const ran = existsSync(join(out, 'args.json'));
    return { status: r.status, stderr: r.stderr, out: ran ? { args: JSON.parse(kept('args.json')), cwd: kept('cwd'), config: kept('config.toml'), stdin: kept('stdin') } : null };
  }

  const CONFIG = `name = "wa-qa"
main = "${MAIN}"
compatibility_date = "2026-11-01"
workers_dev = true
preview_urls = false

[[kv_namespaces]]
binding = "KV"
id = "${QA_KV}"
`;

  test('deploy: wrangler deploy with a config of its own that binds only KV, the namespace WA_QA_KV; the folder is gone after', () => {
    const r = run({ WA_QA_KV: QA_KV }, ['--dry-run', '--outdir', 'x']);
    assert.equal(r.status, 0, r.stderr);
    const [cmd, flag, config, ...rest] = r.out.args;
    assert.deepEqual([cmd, flag, rest], ['deploy', '--config', ['--dry-run', '--outdir', 'x']]);
    assert.equal(r.out.config, CONFIG);
    assert.equal(r.out.cwd, 'true', 'wrangler runs in the folder of that config alone');
    assert.equal(existsSync(join(config, '..')), false, 'the folder is deleted');
    assert.equal(r.out.stdin, '');
  });

  test('--token: wrangler secret put TOKEN for wa-qa, the token on stdin only', () => {
    const token = randomBytes(32).toString('base64url');
    const r = run({ WA_QA_KV: QA_KV }, ['--token'], token);
    assert.equal(r.status, 0, r.stderr);
    assert.deepEqual(r.out.args.slice(0, 4), ['secret', 'put', 'TOKEN', '--config']);
    assert.equal(r.out.args.length, 5);
    assert.equal(r.out.config, CONFIG);
    assert.equal(r.out.stdin, token);
    assert.equal(r.out.args.join(' ').includes(token), false, 'never on the command line');
  });

  test("refused, running nothing: wa-dl's namespace, no namespace or a malformed one, no wrangler, --token with more", () => {
    for (const [env, args, why] of [
      [{ WA_QA_KV: DL_KV }, [], /wa-dl's namespace/],
      [{ WA_QA_KV: DL_KV }, ['--token'], /wa-dl's namespace/],
      [{}, [], /set WA_QA_KV/],
      [{ WA_QA_KV: QA_KV.toUpperCase().replace(/^[0-9]/, 'A') }, [], /set WA_QA_KV/],
      [{ WA_QA_KV: QA_KV.slice(1) }, [], /set WA_QA_KV/],
      [{ WA_QA_KV: `${QA_KV}0` }, [], /set WA_QA_KV/],
      [{ WA_QA_KV: QA_KV, WRANGLER: join(dir, 'none') }, [], /no wrangler at/],
      [{ WA_QA_KV: QA_KV }, ['--token', 'x'], /--token takes nothing more/],
    ]) {
      const r = run(env, args);
      assert.notEqual(r.status, 0, `${JSON.stringify(env)} ${args}`);
      assert.match(r.stderr, why);
      assert.equal(r.out, null, 'wrangler never ran');
    }
  });
});
