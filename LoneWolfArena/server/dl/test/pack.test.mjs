// tools/pack.sh (README.txt DOWNLOAD SITE, PUBLISHING A BUILD) against a stand-in of the Workers KV
// API on 127.0.0.1 (never the real one): it stores the parts with retries, checks them, switches the
// manifest, keeps the previous build and deletes older ones, rolls back, refuses what the site must
// not offer, and never prints the API token. What it writes, the Worker serves. The test slot
// (--test, --test-clear: README.txt DOWNLOAD SITE, THE TEST LINK) beside it, never touching it.
import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { createHash, randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { BASE, KVShim, dlEnv, get } from './helpers.mjs';

const PACK = fileURLToPath(new URL('../tools/pack.sh', import.meta.url));
const API_TOKEN = `test-${randomBytes(9).toString('hex')}`;
const sha = (b) => createHash('sha256').update(b).digest('hex');
// the release certificate the page names (src/page.js), which a publish checks the APK against
const CERT = /^export const SIGNING_CERT_SHA256 = '([0-9a-f]{64})';$/m.exec(readFileSync(new URL('../src/page.js', import.meta.url), 'utf8'))[1];
let dir;
// PATH directories (beside dir, whose files a test reads): a stand-in apksigner, a stand-in keytool
// (its v1 output), a stand-in aapt2, and only the tools pack.sh runs besides those (no real one of
// them, wherever the tests run)
const bin = {};

before(() => {
  dir = mkdtempSync(join(tmpdir(), 'wa-pack-'));
  bin.root = mkdtempSync(join(tmpdir(), 'wa-pack-bin-'));
  const make = (name, files) => {
    const d = join(bin.root, name);
    mkdirSync(d);
    for (const [f, text] of Object.entries(files)) writeFileSync(join(d, f), text, { mode: 0o755 });
    return d;
  };
  // STUB_CERT: the certificate it prints (none when empty); STUB_FAIL: the APK does not verify
  bin.apksigner = make('stub-apksigner', {
    apksigner: [
      '#!/bin/sh',
      '[ "$1" = verify ] && [ "$2" = --print-certs ] || exit 2',
      '[ -z "$STUB_FAIL" ] || { echo "DOES NOT VERIFY" >&2; exit 1; }',
      'echo "Signer #1 certificate DN: CN=Test"',
      '[ -z "$STUB_CERT" ] || echo "Signer #1 certificate SHA-256 digest: $STUB_CERT"',
      'echo "Signer #1 certificate SHA-1 digest: 0123456789012345678901234567890123456789"',
      '',
    ].join('\n'),
  });
  bin.keytool = make('stub-keytool', {
    keytool: [
      '#!/bin/sh',
      '[ "$1" = -printcert ] && [ "$2" = -jarfile ] || exit 2',
      '[ -n "$STUB_CERT" ] || { echo "Not a signed jar file"; exit 0; }',
      'printf "Signer #1:\\n\\nCertificate #1:\\nCertificate fingerprints:\\n\\t SHA1: 01:23\\n\\t SHA256: %s\\n" "$(echo "$STUB_CERT" | tr a-f A-F | sed "s/../&:/g; s/:$//")"',
      '',
    ].join('\n'),
  });
  // what an APK says about itself, as aapt2 dump badging prints it: PK=...;VC=...;VN=...;DBG; right
  // after the stand-in's zip header, else STUB_PKG, STUB_CODE and STUB_NAME (the game's own package,
  // the typed version and a code that rises with it: pack() below); BROKEN there: no manifest
  bin.aapt = make('stub-aapt2', {
    aapt2: [
      '#!/bin/bash',
      '[ "$1" = dump ] && [ "$2" = badging ] || exit 2',
      'own="$(head -c 200 "$3" | tr -dc "[:print:]")"',
      'field() { local re="$1=([^;]*);"; if [[ "$own" =~ $re ]]; then echo "${BASH_REMATCH[1]}"; else echo "$2"; fi; }',
      '[[ "$own" != *BROKEN* ]] || { echo "error: no manifest" >&2; exit 1; }',
      `echo "package: name='$(field PK "$STUB_PKG")' versionCode='$(field VC "$STUB_CODE")' versionName='$(field VN "$STUB_NAME")' platformBuildVersionName='16' compileSdkVersion='36'"`,
      `echo "minSdkVersion:'24'"`,
      'if [[ "$own" == *"DBG;"* ]]; then echo application-debuggable; fi',
      '',
    ].join('\n'),
  });
  bin.tools = make('tools', {});
  const tools = ['bash', 'basename', 'cat', 'chmod', 'cp', 'curl', 'cut', 'dirname', 'grep', 'head', 'ls', 'mkdir', 'mktemp', 'od', 'rm', 'sed', 'sha256sum', 'sleep', 'sort', 'split', 'stat', 'tail', 'tr', 'wc'];
  // (the system's own copy first: a wrapper earlier on PATH may need what this PATH leaves out)
  const where = (t) => ['/usr/bin', '/bin'].map((d) => join(d, t)).find((f) => existsSync(f)) ?? execFileSync('bash', ['-c', `command -v ${t}`], { encoding: 'utf8' }).trim();
  for (const t of tools) symlinkSync(where(t), join(bin.tools, t));
  symlinkSync(process.execPath, join(bin.tools, 'node'));
});
after(() => {
  rmSync(dir, { recursive: true, force: true });
  rmSync(bin.root, { recursive: true, force: true });
});

// The KV API of one namespace at http://127.0.0.1:<port>/ns: values/<key> (PUT, GET, DELETE) and
// keys (two a page, so the cursor is followed). o.fail: how many PUTs answer 500 first. o.drop(method,
// path): true for a call the network breaks off (the connection closes, no answer). o.cut(method,
// path): for a call whose answer breaks off on its way (curl: (18)), how many bytes of its body
// arrive first (Infinity: all of them; its headers promise 64 more), else undefined. o is read at
// each call. o.lag: how many GETs of a key answer "key not found" after each PUT of it (real KV can
// take up to a minute to show a value just stored). ttl: the expiration_ttl of each key's last PUT
// (seconds; no entry: none); lists: the prefix of each keys listing ('' for none).
async function fakeApi(o = {}) {
  const kv = new Map();
  const ttl = new Map();
  const unseen = new Map(); // key -> GETs left that answer "key not found" (o.lag)
  const calls = [];
  const lists = [];
  let fail = o.fail || 0;
  const server = http.createServer((req, res) => {
    const chunks = [];
    req.on('data', (c) => chunks.push(c));
    req.on('end', () => {
      const body = Buffer.concat(chunks);
      const url = new URL(req.url, 'http://x');
      const answer = (code, type, data) => {
        const n = o.cut && o.cut(req.method, url.pathname);
        if (typeof n !== 'number') {
          res.writeHead(code, { 'content-type': type });
          return res.end(data);
        }
        res.writeHead(code, { 'content-type': type, 'content-length': data.length + 64 });
        res.flushHeaders();
        res.write(data.subarray(0, n), () => req.socket.destroy());
      };
      const send = (code, json) => answer(code, 'application/json', Buffer.from(JSON.stringify(json)));
      calls.push(`${req.method} ${url.pathname}`);
      if (o.drop && o.drop(req.method, url.pathname)) return req.socket.destroy();
      if (req.headers.authorization !== `Bearer ${API_TOKEN}`) return send(403, { success: false, errors: [{ message: 'Authentication error' }] });
      const v = /^\/ns\/values\/(.+)$/.exec(url.pathname);
      if (v) {
        const key = decodeURIComponent(v[1]);
        if (req.method === 'PUT') {
          if (fail > 0) {
            fail--;
            return send(500, { success: false, errors: [{ message: 'try again' }] });
          }
          const t = url.searchParams.get('expiration_ttl');
          if (t !== null && !(Number(t) >= 60)) return send(400, { success: false, errors: [{ code: 10014, message: 'Invalid expiration_ttl: at least 60' }] });
          kv.set(key, body);
          if (o.lag) unseen.set(key, o.lag);
          if (t === null) ttl.delete(key);
          else ttl.set(key, Number(t));
          return send(200, { success: true, errors: [], result: null });
        }
        if (req.method === 'GET') {
          if (unseen.get(key) > 0) {
            unseen.set(key, unseen.get(key) - 1);
            return send(404, { success: false, errors: [{ code: 10009, message: 'get: key not found' }] });
          }
          if (!kv.has(key)) return send(404, { success: false, errors: [{ code: 10009, message: 'get: key not found' }] });
          return answer(200, 'application/octet-stream', kv.get(key));
        }
        if (req.method === 'DELETE') {
          kv.delete(key);
          ttl.delete(key);
          return send(200, { success: true, errors: [], result: null });
        }
      }
      if (url.pathname === '/ns/keys' && req.method === 'GET') {
        const prefix = url.searchParams.get('prefix') || '';
        lists.push(prefix);
        const keys = [...kv.keys()].filter((k) => k.startsWith(prefix)).sort();
        const at = Number(url.searchParams.get('cursor') || 0);
        const page = keys.slice(at, at + 2);
        return send(200, { success: true, result: page.map((name) => ({ name })), result_info: { count: page.length, cursor: at + 2 < keys.length ? String(at + 2) : '' } });
      }
      return send(404, { success: false, errors: [{ message: 'no route' }] });
    });
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  const api = `http://127.0.0.1:${server.address().port}/ns`;
  return { kv, ttl, calls, lists, api, close: () => new Promise((r) => server.close(r)), set fail(n) { fail = n; } };
}

// pack.sh with only what it needs in its environment: {code, out, err}. input: what the person types
// (publishing asks for a yes before it stores anything). Its apksigner is the stand-in, which says
// the APK is signed with the page's certificate unless env says otherwise, and its aapt2 says that
// the APK is the game, of the version typed, unless the APK or env says otherwise.
const PKG = 'com.lonewolf.arena';
const codeOf = (version) => version.split(/[.-]/).slice(0, 3).reduce((n, x) => n * 100 + (Number(x) || 0), 0);
function pack(api, args, env = {}, input = 'yes\n') {
  const version = args.length === 3 && !args[0].startsWith('-') ? args[1] : '1.0.0';
  return new Promise((resolve) => {
    const child = spawn('bash', [PACK, ...args], {
      env: { PATH: `${bin.apksigner}:${bin.aapt}:${process.env.PATH}`, STUB_CERT: CERT, STUB_PKG: PKG, STUB_NAME: version, STUB_CODE: String(codeOf(version)), HOME: dir, CLOUDFLARE_API_TOKEN: API_TOKEN, WA_DL_API: api, WA_DL_PART_BYTES: '1000', WA_DL_RETRY_WAIT: '0', WA_DL_READBACK_WAIT: '0', NO_PROXY: '*', ...env },
    });
    let out = '';
    let err = '';
    child.stdout.on('data', (d) => (out += d));
    child.stderr.on('data', (d) => (err += d));
    child.stdin.on('error', () => {}); // (pack.sh may end before it reads)
    child.stdin.end(input);
    child.on('close', (code) => {
      assert.equal(`${out}${err}`.includes(API_TOKEN), false, 'the API token is never printed');
      resolve({ code, out, err });
    });
  });
}

// an APK of random bytes behind its zip header (text: right after the header, for a test to look for)
function apk(size, name, text = '') {
  const b = randomBytes(size);
  b.set([0x50, 0x4b, 0x03, 0x04], 0);
  b.fill(0, 4, 200); // (what the stand-in aapt2 reads is the text alone: random bytes can spell "PK=...;" too)
  b.write(text, 4);
  const path = join(dir, name);
  writeFileSync(path, b);
  return { bytes: b, path, sha256: sha(b), id: sha(b).slice(0, 12) };
}

function notes(name, lines) {
  const path = join(dir, name);
  writeFileSync(path, lines.join('\n'));
  return path;
}

const manifestOf = (f) => JSON.parse(f.kv.get('m').toString());
const partsOf = (f, id) => [...f.kv.keys()].filter((k) => k.startsWith(`${id}:`)).sort();

// the Worker on what pack.sh wrote
async function served(f) {
  const env = dlEnv({ KV: new KVShim() });
  for (const [k, v] of f.kv) await env.KV.put(k, v);
  return env;
}

describe('publishing', () => {
  test('a first build: its parts stored and checked, then the manifest; the Worker serves it', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a.apk');
      const r = await pack(f.api, [a.path, '1.14.0', notes('n1.txt', ['- New arena lights', '', '  Smoother   aim  '])]);
      assert.equal(r.code, 0, r.err);
      assert.deepEqual(partsOf(f, a.id), [`${a.id}:000`, `${a.id}:001`, `${a.id}:002`]);
      const m = manifestOf(f);
      assert.deepEqual({ ...m, date: 0 }, { id: a.id, name: 'WolfArena-1.14.0.apk', size: 2500, parts: 3, psize: 1000, sha256: a.sha256, version: '1.14.0', code: 11400, date: 0, notes: ['New arena lights', 'Smoother aim'], prev: null });
      assert.ok(Math.abs(m.date - Date.now()) < 60_000);
      const lastPart = Math.max(...f.calls.map((c, i) => (/^(?:PUT|GET) \/ns\/values\/[0-9a-f]{12}:/.test(c) ? i : -1)));
      assert.ok(f.calls.indexOf('PUT /ns/values/m') > lastPart, 'the manifest is written after every part is stored and read back');
      assert.match(r.out, /current : WolfArena-1\.14\.0\.apk {2}1\.14\.0 {2}2500 bytes/);
      // before anything is stored: the lines as the page will show them, and the question
      assert.match(r.out, /to publish: WolfArena-1\.14\.0\.apk {2}1\.14\.0 {2}2500 bytes {2}sha256 [0-9a-f]{64}\n/);
      assert.match(r.out, /the page will show, under WHAT'S NEW IN 1\.14\.0:\n {2}- New arena lights\n {2}- Smoother aim\n/);
      assert.ok(r.out.indexOf("WHAT'S NEW IN") < r.out.indexOf('stored and checked part 1'), 'shown before the first part is stored');
      assert.match(r.err, /the page must never talk about money .* Publish this build to every player who opens the link\? Type yes: /);
      const env = await served(f);
      const file = await get(env, `${BASE}WolfArena-1.14.0.apk`);
      assert.deepEqual(file.body, a.bytes);
      const page = await get(env, BASE);
      assert.match(page.text, /VERSION 1\.14\.0/);
      assert.match(page.text, /<li>Smoother aim<\/li>/);
    } finally {
      await f.close();
    }
  });

  test('the next builds: the current one becomes the previous and keeps its parts, older ones are deleted', async () => {
    const f = await fakeApi();
    try {
      f.kv.set('other', Buffer.from('not a part: left alone'));
      const a = apk(2500, 'a1.apk');
      const b = apk(1800, 'b1.apk');
      const c = apk(900, 'c1.apk');
      const n = notes('n2.txt', ['Fixes']);
      assert.equal((await pack(f.api, [a.path, '1.13.0', n])).code, 0);
      assert.equal((await pack(f.api, [b.path, '1.14.0', n])).code, 0);
      let m = manifestOf(f);
      assert.equal(m.version, '1.14.0');
      assert.equal(m.prev.version, '1.13.0');
      assert.equal(m.prev.prev, undefined, 'one previous build, not a chain');
      assert.equal(partsOf(f, a.id).length, 3);
      assert.equal(partsOf(f, b.id).length, 2);
      const r = await pack(f.api, [c.path, '1.15.0', n]);
      assert.equal(r.code, 0, r.err);
      m = manifestOf(f);
      assert.deepEqual([m.version, m.prev.version], ['1.15.0', '1.14.0']);
      assert.deepEqual(partsOf(f, a.id), [], 'the build before the previous one is deleted');
      assert.equal(partsOf(f, b.id).length, 2);
      assert.equal(partsOf(f, c.id).length, 1);
      assert.equal(f.kv.get('other').toString(), 'not a part: left alone');
      assert.match(r.out, /deleted [0-9a-f]{12}:000 \(an older build\)/);
    } finally {
      await f.close();
    }
  });

  test('the live manifest of the first pack.sh becomes the previous build, its parts kept', async () => {
    const f = await fakeApi();
    try {
      const old = apk(1500, 'old.apk', 'VC=30;');
      f.kv.set(`${old.id}:000`, old.bytes);
      f.kv.set('m', Buffer.from(JSON.stringify({ id: old.id, name: 'WolfArena-1.13.0-trial.apk', size: 1500, parts: 1, sha256: old.sha256 })));
      const a = apk(2500, 'a2.apk');
      const r = await pack(f.api, [a.path, '1.14.0', notes('n3.txt', [])]);
      assert.equal(r.code, 0, r.err);
      assert.match(r.out, /current : WolfArena-1\.13\.0-trial\.apk/, 'what was on the site before is shown first');
      const m = manifestOf(f);
      assert.deepEqual(m.prev, { id: old.id, name: 'WolfArena-1.13.0-trial.apk', size: 1500, parts: 1, sha256: old.sha256 });
      assert.deepEqual(m.notes, []);
      assert.deepEqual(partsOf(f, old.id), [`${old.id}:000`]);
      const back = await pack(f.api, ['--rollback']);
      assert.equal(back.code, 0, back.err);
      const env = await served(f);
      assert.deepEqual((await get(env, `${BASE}WolfArena-1.13.0-trial.apk`)).body, old.bytes);
    } finally {
      await f.close();
    }
  });

  test('a call that fails is tried again; when it keeps failing nothing is switched', async () => {
    const f = await fakeApi({ fail: 2 });
    try {
      const a = apk(2500, 'a3.apk');
      const r = await pack(f.api, [a.path, '1.14.0', notes('n4.txt', ['x'])]);
      assert.equal(r.code, 0, r.err);
      assert.match(r.err, /HTTP 500 \(try 1 of 5\)/);
      assert.equal(manifestOf(f).id, a.id);
      const b = apk(2500, 'b3.apk');
      f.fail = 99;
      const x = await pack(f.api, [b.path, '1.15.0', notes('n5.txt', ['y'])], { WA_DL_RETRIES: '2' });
      assert.notEqual(x.code, 0);
      assert.match(x.err, /failed 2 times: nothing more is changed/);
      assert.equal(manifestOf(f).id, a.id, 'the site still offers the build it had');
      // a refusal that came whole (a wrong API token), even of a value's read: the API's own words
      const y = await pack(f.api, ['--show'], { CLOUDFLARE_API_TOKEN: 'a-wrong-made-up-token', WA_DL_RETRIES: '1' });
      assert.notEqual(y.code, 0);
      assert.match(y.err, /^pack\.sh: GET values\/m: HTTP 403 \(try 1 of 1\) \{"success":false,"errors":\[\{"message":"Authentication error"\}\]\}$/m);
    } finally {
      await f.close();
    }
  });
});

describe('going back, and looking', () => {
  test('--rollback swaps the current and the previous build; --show says what is on the site', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a4.apk');
      const b = apk(2100, 'b4.apk');
      const n = notes('n6.txt', ['Line']);
      await pack(f.api, [a.path, '1.13.0', n]);
      await pack(f.api, [b.path, '1.14.0', n]);
      const r = await pack(f.api, ['--rollback']);
      assert.equal(r.code, 0, r.err);
      const m = manifestOf(f);
      assert.deepEqual([m.version, m.prev.version], ['1.13.0', '1.14.0']);
      assert.equal(partsOf(f, b.id).length, 3, 'the build rolled back from keeps its parts (to go forward again)');
      const env = await served(f);
      assert.deepEqual((await get(env, `${BASE}WolfArena-1.13.0.apk`)).body, a.bytes);
      const s = await pack(f.api, ['--show']);
      assert.equal(s.code, 0);
      assert.match(s.out, /current : WolfArena-1\.13\.0\.apk/);
      assert.match(s.out, /previous: WolfArena-1\.14\.0\.apk/);
      assert.match(s.out, /^ {2}- Line$/m);
    } finally {
      await f.close();
    }
  });

  test('--rollback refuses when there is no previous build, or its parts are gone', async () => {
    const f = await fakeApi();
    try {
      const none = await pack(f.api, ['--rollback']);
      assert.notEqual(none.code, 0);
      assert.match(none.err, /no previous build/);
      const a = apk(2500, 'a5.apk');
      const b = apk(2500, 'b5.apk');
      const n = notes('n7.txt', []);
      await pack(f.api, [a.path, '1.13.0', n]);
      await pack(f.api, [b.path, '1.14.0', n]);
      f.kv.delete(`${a.id}:001`);
      const r = await pack(f.api, ['--rollback']);
      assert.notEqual(r.code, 0);
      assert.match(r.err, /has 2 of its 3 parts in KV: not going back to it/);
      assert.equal(manifestOf(f).version, '1.14.0');
    } finally {
      await f.close();
    }
  });
});

describe('what pack.sh refuses (and then writes nothing)', () => {
  test('not an APK, a bad version, notes about money or too many, no token, no namespace', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a6.apk');
      const zip = join(dir, 'x.txt');
      writeFileSync(zip, 'hello, not a zip');
      const ok = notes('ok.txt', ['Fine']);
      const cases = [
        [[zip, '1.14.0', ok], {}, /is not an APK/],
        [[join(dir, 'missing.apk'), '1.14.0', ok], {}, /no file/],
        [[a.path, '1.14', ok], {}, /version "1\.14"/],
        [[a.path, '1.14.0;rm', ok], {}, /version/],
        [[a.path, '1.14.0', join(dir, 'missing.txt')], {}, /no notes file/],
        [[a.path, '1.14.0', notes('money.txt', ['Smoother aim', 'Win coins every day'])], {}, /a note about money/],
        [[a.path, '1.14.0', notes('rupee.txt', ['Get ₹10 back'])], {}, /a note about money/],
        [[a.path, '1.14.0', notes('nine.txt', Array.from({ length: 9 }, (_, i) => `Line ${i}`))], {}, /9 notes: at most 8 lines/],
        [[a.path, '1.14.0', notes('long.txt', ['x'.repeat(141)])], {}, /a note of 141 characters/],
        [[a.path, '1.14.0', ok], { CLOUDFLARE_API_TOKEN: '' }, /set CLOUDFLARE_API_TOKEN/],
        [[a.path, '1.14.0', ok], { WA_DL_API: '', CF_ACCOUNT_ID: 'f'.repeat(32), WA_DL_KV: '' }, /set WA_DL_KV/],
        [[a.path, '1.14.0', ok], { WA_DL_API: '', WA_DL_KV: 'f'.repeat(32) }, /set CF_ACCOUNT_ID/],
        [[a.path, '1.14.0'], {}, /dl\/tools\/pack\.sh <app\.apk> <version> <notes\.txt>/],
      ];
      for (const [args, env, why] of cases) {
        const r = await pack(f.api, args, env);
        assert.notEqual(r.code, 0, String(why));
        assert.match(r.err, why);
      }
      assert.deepEqual(f.calls.filter((c) => !c.startsWith('GET')), [], 'nothing written');
      assert.equal(f.kv.size, 0);
    } finally {
      await f.close();
    }
  });

  test('the signer: another certificate, none, or an APK that does not verify is refused before anything is asked or stored; without apksigner keytool is read; with neither tool, refused; --test does not check', async () => {
    const f = await fakeApi();
    try {
      const a = apk(1500, 'signed.apk');
      const n = notes('signed.txt', ['Faster aim']);
      const other = 'ab'.repeat(32);
      const refused = [
        [{ STUB_CERT: other }, new RegExp(`is signed with another certificate: found SHA-256 ${other}, expected ${CERT} \\(dl/src/page\\.js SIGNING_CERT_SHA256\\)`)],
        [{ STUB_CERT: '' }, new RegExp(`no signer certificate found \\(expected SHA-256 ${CERT}`)],
        [{ STUB_FAIL: '1' }, /apksigner does not verify .*DOES NOT VERIFY/],
        [{ PATH: `${bin.keytool}:${bin.aapt}:${bin.tools}`, STUB_CERT: other }, new RegExp(`found SHA-256 ${other}, expected ${CERT}`)],
        [{ PATH: `${bin.keytool}:${bin.aapt}:${bin.tools}`, STUB_CERT: '' }, /no signer certificate found/],
        [{ PATH: `${bin.aapt}:${bin.tools}` }, /needs apksigner \(Android build-tools\) or keytool/],
      ];
      for (const [env, why] of refused) {
        const r = await pack(f.api, [a.path, '1.14.0', n], env);
        assert.equal(r.code, 1, String(why));
        assert.match(r.err, why);
        assert.ok(!r.err.includes('Type yes'), 'refused before the question');
      }
      assert.deepEqual([f.calls, f.kv.size], [[], 0], 'nothing asked of KV or stored');
      // keytool (v1 signatures) when there is no apksigner; apksigner found in ANDROID_HOME's newest build-tools
      let r = await pack(f.api, [a.path, '1.14.0', n], { PATH: `${bin.keytool}:${bin.aapt}:${bin.tools}` });
      assert.equal(r.code, 0, r.err);
      assert.match(r.out, new RegExp(`signed with the release certificate \\(SHA-256 ${CERT}\\)`));
      const sdk = join(bin.root, 'sdk');
      for (const v of ['9.0.0', '35.0.0']) {
        mkdirSync(join(sdk, 'build-tools', v), { recursive: true });
        writeFileSync(join(sdk, 'build-tools', v, 'apksigner'), readFileSync(join(bin.apksigner, 'apksigner'), 'utf8').replace('$STUB_CERT', v === '35.0.0' ? '$STUB_CERT' : other), { mode: 0o755 });
      }
      const b = apk(1200, 'signed2.apk');
      r = await pack(f.api, [b.path, '1.14.1', n], { PATH: `${bin.aapt}:${bin.tools}`, ANDROID_HOME: sdk });
      assert.equal(r.code, 0, r.err);
      assert.equal(manifestOf(f).name, 'WolfArena-1.14.1.apk');
      // --test serves no page: it does not check the signer
      r = await pack(f.api, ['--test', a.path], { STUB_CERT: other });
      assert.equal(r.code, 0, r.err);
    } finally {
      await f.close();
    }
  });

  test('the APK itself says what it is: only the game, with the version typed, never a test build; read before anything is asked or stored', async () => {
    const f = await fakeApi();
    try {
      const n = notes('itself.txt', ['Faster aim']);
      const game = apk(1500, 'game.apk');
      const refused = [
        // an app that is not the game: the Unity test app, the goldens app, the test world's
        [apk(900, 'unity.apk', 'PK=com.lonewolf.arena.unity;VC=1002;'), '1.15.0', /is com\.lonewolf\.arena\.unity, not the game \(com\.lonewolf\.arena\)/],
        [apk(900, 'goldens.apk', 'PK=com.lonewolf.arena.unity.goldens;VC=1002;'), '1.15.0', /is com\.lonewolf\.arena\.unity\.goldens, not the game/],
        [apk(900, 'world.apk', 'PK=com.lonewolf.arena.world;VC=1002;'), '1.15.0', /is com\.lonewolf\.arena\.world, not the game/],
        [apk(900, 'other.apk', 'PK=com.example.app;'), '1.15.0', /is com\.example\.app, not the game/],
        // another version than the one typed: an old file under a new name
        [apk(900, 'wrong.apk', 'VC=33;VN=1.15.0;'), '1.15.1', /is version 1\.15\.0 \(code 33\), not the 1\.15\.1 typed/],
        // a marked test build, whatever its package
        [game, '1.14.1-LIVETEST', /1\.14\.1-LIVETEST".*test build, never for players/],
        [game, '1.14.1-TESTWORLD', /1\.14\.1-TESTWORLD".*test build, never for players/],
        [game, '1.14.1-livetest.2', /test build, never for players/],
        [apk(900, 'debug.apk', 'DBG;'), '1.15.0', /is a debuggable build/],
        [apk(900, 'broken.apk', 'BROKEN'), '1.15.0', /cannot read .*error: no manifest/],
        [apk(900, 'nocode.apk', 'VC=;'), '1.15.0', /cannot read/],
      ];
      for (const [a, version, why] of refused) {
        const r = await pack(f.api, [a.path, version, n]);
        assert.equal(r.code, 1, String(why));
        assert.match(r.err, why);
        assert.ok(!r.err.includes('Type yes'), 'refused before the question');
      }
      const none = await pack(f.api, [game.path, '1.15.0', n], { PATH: `${bin.apksigner}:${bin.tools}` });
      assert.match(none.err, /needs aapt2 or aapt \(Android build-tools\)/);
      assert.deepEqual([f.calls, f.kv.size], [[], 0], 'nothing asked of KV or stored');
      // aapt2, or aapt, of the newest build-tools
      const sdk = join(bin.root, 'sdk-aapt');
      for (const [v, tool] of [['9.0.0', 'aapt2'], ['35.0.0', 'aapt']]) {
        mkdirSync(join(sdk, 'build-tools', v), { recursive: true });
        writeFileSync(join(sdk, 'build-tools', v, tool), v === '9.0.0' ? '#!/bin/sh\nexit 1\n' : readFileSync(join(bin.aapt, 'aapt2')), { mode: 0o755 });
      }
      const ok = await pack(f.api, [game.path, '1.15.0', n], { PATH: `${bin.apksigner}:${bin.tools}`, ANDROID_SDK_ROOT: sdk });
      assert.equal(ok.code, 0, ok.err);
      assert.match(ok.out, /the APK is com\.lonewolf\.arena 1\.15\.0 \(code 11500\)/);
      // (the game's package, as its Android presets have it)
      const presets = readFileSync(new URL('../../../export_presets.cfg', import.meta.url), 'utf8');
      assert.deepEqual([...new Set([...presets.matchAll(/^package\/unique_name="([^"]*)"$/gm)].map((m) => m[1]))], [PKG]);
      assert.equal(/^GAME="([^"]*)"$/m.exec(readFileSync(PACK, 'utf8'))[1], PKG);
    } finally {
      await f.close();
    }
  });

  test("a build's version code must be above every code the site has offered: Android installs no lower one over a higher", async () => {
    const f = await fakeApi();
    try {
      const n = notes('codes.txt', ['Faster aim']);
      const at = (code, name) => apk(1500, name, `VC=${code};`);
      const a = at(31, 'c31.apk');
      const b = at(32, 'c32.apk');
      assert.equal((await pack(f.api, [a.path, '1.14.0', n])).code, 0);
      const writes = () => f.calls.filter((x) => !x.startsWith('GET')).length;
      let before = writes();
      for (const code of [31, 30, 1]) {
        const r = await pack(f.api, [at(code, `low${code}.apk`).path, '1.14.1', n]);
        assert.equal(r.code, 1, String(code));
        assert.match(r.err, new RegExp(`version code ${code} is not above 31 \\(WolfArena-1\\.14\\.0\\.apk`));
        assert.ok(!r.err.includes('Type yes'), 'refused before the question');
      }
      assert.equal(writes(), before, 'nothing written');
      assert.equal((await pack(f.api, [b.path, '1.14.1', n])).code, 0);
      assert.deepEqual([manifestOf(f).code, manifestOf(f).prev.code], [32, 31]);
      // the same APK again (new notes) is no new build; the one before it goes back with --rollback alone
      assert.equal((await pack(f.api, [b.path, '1.14.1', notes('codes2.txt', ['Better said'])])).code, 0);
      const old = await pack(f.api, [a.path, '1.14.0', n]);
      assert.equal(old.code, 1);
      assert.match(old.err, /version code 31 is not above 32 .*--rollback/s);
      // --rollback says whom it does not help; the next build must be above the one that was taken back too
      const r = await pack(f.api, ['--rollback']);
      assert.equal(r.code, 0, r.err);
      assert.match(r.out, /a phone that has 1\.14\.1 \(code 32\) already is not helped.*a new build with a code above 32/s);
      assert.deepEqual([manifestOf(f).code, manifestOf(f).prev.code], [31, 32]);
      before = writes();
      const same = await pack(f.api, [at(32, 'fix32.apk').path, '1.14.2', n]);
      assert.equal(same.code, 1);
      assert.match(same.err, /version code 32 is not above 32 \(WolfArena-1\.14\.1\.apk/);
      assert.equal(writes(), before, 'nothing written');
      assert.equal((await pack(f.api, [at(33, 'fix33.apk').path, '1.14.2', n])).code, 0);
      // going forward again (a second --rollback) puts the higher code back: nothing to say
      const g = await fakeApi();
      try {
        assert.equal((await pack(g.api, [a.path, '1.14.0', n])).code, 0);
        assert.equal((await pack(g.api, [b.path, '1.14.1', n])).code, 0);
        assert.equal((await pack(g.api, ['--rollback'])).code, 0);
        assert.doesNotMatch((await pack(g.api, ['--rollback'])).out, /is not helped/);
      } finally {
        await g.close();
      }
    } finally {
      await f.close();
    }
  });

  test('a build that an older pack.sh stored (no code in its manifest) is read back from KV for it; when that cannot be done, the code is asked for', async () => {
    const f = await fakeApi();
    try {
      const n = notes('older.txt', ['Faster aim']);
      const old = apk(2500, 'older.apk', 'VC=30;');
      const store = () => {
        for (let i = 0; i < 3; i++) f.kv.set(`${old.id}:00${i}`, old.bytes.subarray(i * 1000, (i + 1) * 1000));
        f.kv.set('m', Buffer.from(JSON.stringify({ id: old.id, name: 'WolfArena-1.13.0.apk', size: 2500, parts: 3, psize: 1000, sha256: old.sha256, version: '1.13.0' })));
      };
      store();
      const low = await pack(f.api, [apk(900, 'n30.apk', 'VC=30;').path, '1.14.0', n]);
      assert.equal(low.code, 1);
      assert.match(low.err, /version code 30 is not above 30 \(WolfArena-1\.13\.0\.apk/);
      const next = apk(900, 'n31.apk', 'VC=31;');
      f.kv.delete(`${old.id}:001`);
      const gone = await pack(f.api, [next.path, '1.14.0', n]);
      assert.equal(gone.code, 1);
      assert.match(gone.err, /cannot read the version code of WolfArena-1\.13\.0\.apk.*WA_DL_SITE_CODE/s);
      assert.equal(manifestOf(f).id, old.id);
      const said = await pack(f.api, [next.path, '1.14.0', n], { WA_DL_SITE_CODE: '31' });
      assert.match(said.err, /version code 31 is not above 31 \(WA_DL_SITE_CODE\)/);
      assert.match((await pack(f.api, [next.path, '1.14.0', n], { WA_DL_SITE_CODE: 'x' })).err, /WA_DL_SITE_CODE: a version code/);
      assert.equal((await pack(f.api, [next.path, '1.14.0', n], { WA_DL_SITE_CODE: '30' })).code, 0);
      store();
      assert.equal((await pack(f.api, [next.path, '1.14.0', n])).code, 0);
      assert.equal(manifestOf(f).code, 31);
    } finally {
      await f.close();
    }
  });

  test('WA_DL_SITE_CODE stands in for a code nobody can read, never for one the site knows: left set from an earlier run it lets no lower code through', async () => {
    const f = await fakeApi();
    try {
      const n = notes('given.txt', ['Faster aim']);
      const at = (code) => apk(1500, `given${code}.apk`, `VC=${code};`);
      const now = at(33);
      // (nothing on the site yet: the players have theirs from elsewhere)
      const first = await pack(f.api, [at(31).path, '1.15.0', n], { WA_DL_SITE_CODE: '31' });
      assert.match(first.err, /version code 31 is not above 31 \(WA_DL_SITE_CODE\)/);
      assert.equal((await pack(f.api, [now.path, '1.15.0', n], { WA_DL_SITE_CODE: '31' })).code, 0);
      const writes = () => f.calls.filter((x) => !x.startsWith('GET')).length;
      const before = writes();
      const low = await pack(f.api, [at(32).path, '1.15.1', n], { WA_DL_SITE_CODE: '31' });
      assert.equal(low.code, 1);
      assert.match(low.err, /version code 32 is not above 33 \(WolfArena-1\.15\.0\.apk\)/);
      const high = await pack(f.api, [at(34).path, '1.15.1', n], { WA_DL_SITE_CODE: '40' });
      assert.equal(high.code, 1);
      assert.match(high.err, /version code 34 is not above 40 \(WA_DL_SITE_CODE\)/);
      assert.equal(writes(), before, 'nothing written');
      // the same APK again (new notes) is no new build
      const again = await pack(f.api, [now.path, '1.15.0', notes('given2.txt', ['Better said'])], { WA_DL_SITE_CODE: '33' });
      assert.equal(again.code, 0, again.err);
      assert.deepEqual([manifestOf(f).code, manifestOf(f).notes], [33, ['Better said']]);
    } finally {
      await f.close();
    }
  });

  test("this game's own money words, in a note or in the version (the page shows both): refused, the word named", async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a7.apk');
      // what a changelog of 1.14.0 would say about its paid parts
      const phrases = [
        ['Your WINNING balance shows in the lobby', 'WINNING'],
        ['Lower entry fee for custom rooms', 'entry'],
        ['Entry fees are refunded when a room closes', 'Entry'],
        ['Your winnings show in the lobby', 'winnings'],
        ['Refunds arrive faster', 'Refunds'],
        ['Buy packs straight from the lobby', 'Buy'],
        ['Cashback on your first purchase', 'Cashback'],
        ['Lower prices in the shop', 'prices'],
        ['Top-up packs in the store', 'Top-up'],
        ['Tournament pots are bigger', 'Tournament'],
        ['The prize pool goes to the winners', 'prize'],
        ['Wager on your next duel', 'Wager'],
        ['Send DIAMONDS to a friend', 'DIAMONDS'],
        ['Get Rs10 back', 'Rs1'],
      ];
      for (const [i, [line, word]] of phrases.entries()) {
        const r = await pack(f.api, [a.path, '1.14.0', notes(`m${i}.txt`, ['Smoother aim', line])]);
        assert.notEqual(r.code, 0, line);
        assert.ok(r.err.includes(`a note about money ("${word}"`), `${line}: ${r.err}`);
      }
      for (const version of ['1.14.0-cash', '1.14.0-paid.1', '1.14.0-coins', '1.14.0-Rs10']) {
        const r = await pack(f.api, [a.path, version, notes('v.txt', ['Smoother aim'])]);
        assert.notEqual(r.code, 0, version);
        assert.match(r.err, /a word about money .* the page shows the version/, version);
      }
      assert.deepEqual(f.calls.filter((c) => !c.startsWith('GET')), [], 'nothing written');
      assert.equal(f.kv.size, 0);
    } finally {
      await f.close();
    }
  });

  test('anything but a yes (or no answer at all, as with no terminal): nothing is stored; a yes in any case goes ahead', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a8.apk');
      const n = notes('n8.txt', ['Smoother aim']);
      for (const input of ['', 'no\n', 'y\n', 'yes please\n', '\n']) {
        const r = await pack(f.api, [a.path, '1.14.0', n], {}, input);
        assert.notEqual(r.code, 0, JSON.stringify(input));
        assert.match(r.err, /not published \(the answer was not yes\): nothing is changed/);
        assert.match(r.out, /- Smoother aim/, 'the notes were shown first');
      }
      assert.deepEqual(f.calls.filter((c) => !c.startsWith('GET')), [], 'nothing written');
      assert.equal(f.kv.size, 0);
      const r = await pack(f.api, [a.path, '1.14.0', n], {}, ' YES');
      assert.equal(r.code, 0, r.err);
      assert.equal(manifestOf(f).id, a.id);
    } finally {
      await f.close();
    }
  });

  test('a version names one APK: another file under the current or the previous build\'s name is refused; the same file again is fine', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a9.apk');
      const b = apk(2300, 'b9.apk');
      const c = apk(2100, 'c9.apk');
      await pack(f.api, [a.path, '1.13.0', notes('n9.txt', ['First'])]);
      await pack(f.api, [b.path, '1.14.0', notes('n10.txt', ['Second'])]);
      const writes = () => f.calls.filter((x) => !x.startsWith('GET')).length;
      const before = writes();
      for (const [version, what, other] of [['1.14.0', 'current', b], ['1.13.0', 'previous', a]]) {
        const r = await pack(f.api, [c.path, version, notes('n11.txt', ['Third'])]);
        assert.notEqual(r.code, 0, version);
        assert.ok(r.err.includes(`WolfArena-${version}.apk is the name of the ${what} build, another APK (sha256 ${other.sha256}): give this one a new version`), r.err);
      }
      assert.equal(writes(), before, 'nothing written');
      // the same APK again under its own name (new notes): fine, and the previous build stays
      const again = await pack(f.api, [b.path, '1.14.0', notes('n12.txt', ['Second, better said'])]);
      assert.equal(again.code, 0, again.err);
      let m = manifestOf(f);
      assert.deepEqual([m.version, m.notes, m.prev.version], ['1.14.0', ['Second, better said'], '1.13.0']);
      // the new APK under a new version
      assert.equal((await pack(f.api, [c.path, '1.15.0', notes('n13.txt', ['Third'])])).code, 0);
      m = manifestOf(f);
      assert.deepEqual([m.version, m.sha256, m.prev.version], ['1.15.0', c.sha256, '1.14.0']);
    } finally {
      await f.close();
    }
  });
});

describe('the test slot (--test, --test-clear)', () => {
  const HOURS6 = 6 * 3600;
  const isTest = (k) => k === 't' || k.startsWith('t:');
  const testManifest = (f) => JSON.parse(f.kv.get('t').toString());
  const testKeys = (f) => [...f.kv.keys()].filter(isTest).sort();
  // a call on the value of a test key ("t", "t:<id>:000", ...)
  const onTest = (x) => /^(?:PUT|GET|DELETE) \/ns\/values\/t(?::|$)/.test(x);

  test('--test: its parts "t:<id>:000", ... each read back, then "t" with a new key, all for 6 hours; no question; stdout the link alone; the Worker serves it', async () => {
    const f = await fakeApi();
    const tmp = mkdtempSync(join(tmpdir(), 'wa-pack-tmp-'));
    try {
      const a = apk(2500, 'WolfArena-unity-0.1.0.apk');
      const before = Date.now();
      const r = await pack(f.api, ['--test', a.path], { TMPDIR: tmp }, '');
      assert.equal(r.code, 0, r.err);
      assert.deepEqual(testKeys(f), ['t', `t:${a.id}:000`, `t:${a.id}:001`, `t:${a.id}:002`]);
      for (let i = 0; i < 3; i++) assert.deepEqual(f.kv.get(`t:${a.id}:00${i}`), a.bytes.subarray(i * 1000, Math.min(2500, (i + 1) * 1000)));
      const t = testManifest(f);
      assert.match(t.key, /^[0-9a-f]{32}$/);
      assert.deepEqual({ ...t, key: '', until: 0 }, { id: a.id, name: 'WolfArena-unity-0.1.0.apk', size: 2500, parts: 3, psize: 1000, sha256: a.sha256, key: '', until: 0 });
      assert.ok(t.until >= before + HOURS6 * 1000 && t.until <= Date.now() + HOURS6 * 1000, 'until: 6 hours on');
      for (const k of testKeys(f)) assert.equal(f.ttl.get(k), HOURS6, `${k}: KV deletes it after 6 hours`);
      for (let i = 0; i < 3; i++) {
        const put = f.calls.indexOf(`PUT /ns/values/t:${a.id}:00${i}`);
        assert.ok(put >= 0 && f.calls.indexOf(`GET /ns/values/t:${a.id}:00${i}`) > put, `part ${i} read back`);
      }
      const lastPart = Math.max(...f.calls.map((c, i) => (c.includes('/ns/values/t:') ? i : -1)));
      assert.ok(f.calls.indexOf('PUT /ns/values/t') > lastPart, 'the manifest after every part is stored and read back');
      // what it did on stderr; stdout the link alone (the path after the site's token), so
      // LINK="$(pack.sh --test ...)" takes it unseen; the key nowhere else
      assert.match(r.err, /stored and checked part 3 \(t:[0-9a-f]{12}:002, 500 bytes\)/);
      const until = `${new Date(t.until).toISOString().slice(0, 19)}Z`;
      assert.ok(r.err.includes(`the test build: WolfArena-unity-0.1.0.apk  2500 bytes  sha256 ${a.sha256}  until ${until}\n`), r.err);
      assert.equal(r.out, `t/${t.key}/WolfArena-unity-0.1.0.apk\n`);
      assert.equal(r.err.includes(t.key), false, 'never on stderr');
      assert.deepEqual(readdirSync(tmp), [], 'its work files are gone');
      for (const name of readdirSync(dir)) assert.equal(readFileSync(join(dir, name)).includes(t.key), false, name);
      const env = await served(f);
      const got = await get(env, BASE + r.out.trim());
      assert.equal(got.status, 200);
      assert.deepEqual(got.body, a.bytes);
    } finally {
      await f.close();
      rmSync(tmp, { recursive: true, force: true });
    }
  });

  test('a part KV does not show yet is read again until it does; one that never shows stops the run before the manifest (a publish too)', async () => {
    // (seen on the real KV on 5 Dec 2026: a 20 MiB part answered "key not found" right after its PUT)
    const a = apk(2500, 'WolfArena-unity-0.1.0.apk');
    let f = await fakeApi({ lag: 2 });
    try {
      const r = await pack(f.api, ['--test', a.path], {}, '');
      assert.equal(r.code, 0, r.err);
      for (let i = 0; i < 3; i++) assert.equal(f.calls.filter((c) => c === `GET /ns/values/t:${a.id}:00${i}`).length, 3, `part ${i}: read until it shows`);
      assert.match(r.err, /part t:[0-9a-f]{12}:000 does not show yet \(KV can take up to a minute; read 1 of 12\)/);
      assert.ok(f.kv.has('t'), 'the link is made once every part shows');
      assert.match(r.out, /^t\/[0-9a-f]{32}\/WolfArena-unity-0\.1\.0\.apk\n$/);
    } finally {
      await f.close();
    }
    f = await fakeApi({ lag: 100 });
    try {
      const r = await pack(f.api, ['--test', a.path], { WA_DL_READBACK_TRIES: '3' }, '');
      assert.equal(r.code, 1);
      assert.match(r.err, /part t:[0-9a-f]{12}:000 is not there after it was stored/);
      assert.equal(f.calls.filter((c) => c === `GET /ns/values/t:${a.id}:000`).length, 3);
      assert.equal(f.kv.has('t'), false, 'no link to a test whose parts do not show');
      assert.equal(r.out, '');
    } finally {
      await f.close();
    }
    f = await fakeApi({ lag: 1 });
    try {
      const n = notes('notes-lag.txt', ['Faster start']);
      const b = apk(2500, 'WolfArena-1.15.0.apk');
      const r = await pack(f.api, [b.path, '1.15.0', n]);
      assert.equal(r.code, 0, r.err);
      assert.equal(manifestOf(f).id, b.id, 'a publish waits for its parts the same way');
    } finally {
      await f.close();
    }
  });

  test('a new --test replaces the old one (its parts deleted, its link gone); [hours] 1 to 48; WA_DL_URL: the whole link; another file name: WolfArena-test.apk', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'app-release.apk');
      const b = apk(1800, 'LoneWolfArena.apk');
      const r1 = await pack(f.api, ['--test', a.path, '1']);
      assert.equal(r1.code, 0, r1.err);
      const t1 = testManifest(f);
      assert.equal(t1.name, 'WolfArena-test.apk', 'a file name the site does not serve: the test name');
      assert.equal(f.ttl.get('t'), 3600);
      assert.equal(r1.out, `t/${t1.key}/WolfArena-test.apk\n`);
      f.kv.set('t:0123456789ab:000', Buffer.from('a part of a --test that broke off before its manifest'));
      const site = 'https://wa-dl.test/made-up-site-token-for-the-tests-0123456789';
      const r2 = await pack(f.api, ['--test', b.path, '48'], { WA_DL_URL: `${site}/` });
      assert.equal(r2.code, 0, r2.err);
      const t2 = testManifest(f);
      assert.notEqual(t2.key, t1.key);
      assert.deepEqual(testKeys(f), ['t', `t:${b.id}:000`, `t:${b.id}:001`], 'the parts of the tests before it deleted');
      for (const k of testKeys(f)) assert.equal(f.ttl.get(k), 48 * 3600, k);
      assert.ok(Math.abs(t2.until - (Date.now() + 48 * 3600e3)) < 60_000);
      assert.equal(r2.out, `${site}/t/${t2.key}/WolfArena-test.apk\n`);
      assert.match(r2.err, /deleted t:0123456789ab:000 \(the test before\)/);
      const env = await served(f);
      assert.equal((await get(env, `${BASE}t/${t1.key}/WolfArena-test.apk`)).status, 404, 'the old link is gone');
      assert.deepEqual((await get(env, `${BASE}t/${t2.key}/WolfArena-test.apk`)).body, b.bytes);
      // the same APK again: its parts written again (a new expiration), a new key
      const r3 = await pack(f.api, ['--test', b.path], { WA_DL_URL: site });
      assert.equal(r3.code, 0, r3.err);
      const t3 = testManifest(f);
      assert.notEqual(t3.key, t2.key);
      assert.deepEqual(testKeys(f), ['t', `t:${b.id}:000`, `t:${b.id}:001`]);
      for (const k of testKeys(f)) assert.equal(f.ttl.get(k), HOURS6, k);
      assert.equal(r3.out, `${site}/t/${t3.key}/WolfArena-test.apk\n`, 'WA_DL_URL with or without its last slash');
    } finally {
      await f.close();
    }
  });

  test('--test refuses a file that is not an APK, hours that are not 1 to 48, and wrong arguments, before it asks KV anything', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a-t3.apk');
      const zip = join(dir, 'not-an-apk.txt');
      writeFileSync(zip, 'hello, not a zip');
      const usage = /dl\/tools\/pack\.sh --test <app\.apk> \[hours\]/;
      const cases = [
        [['--test', zip], /is not an APK/],
        [['--test', join(dir, 'missing.apk')], /no file/],
        ...['0', '49', '100', '-1', '1.5', 'x', '', ' 6', '6h'].map((h) => [['--test', a.path, h], /hours: 1 to 48/]),
        [['--test'], usage],
        [['--test', a.path, '6', 'x'], usage],
        [['--test-clear', 'x'], usage],
      ];
      for (const [args, why] of cases) {
        const r = await pack(f.api, args);
        assert.notEqual(r.code, 0, JSON.stringify(args));
        assert.match(r.err, why, JSON.stringify(args));
      }
      assert.deepEqual(f.calls, [], 'nothing asked of KV');
    } finally {
      await f.close();
    }
  });

  test('--test-clear: the link ends first (its manifest deleted, never read), then every part of a test is deleted; with no test it is fine too', async () => {
    const f = await fakeApi();
    try {
      const a = apk(2500, 'a-t4.apk');
      assert.equal((await pack(f.api, ['--test', a.path])).code, 0);
      const t = testManifest(f);
      f.kv.set('t:0123456789ab:000', Buffer.from('a stray part'));
      f.kv.set('other', Buffer.from('not the test: left alone'));
      const from = f.calls.length;
      const r = await pack(f.api, ['--test-clear'], {}, '');
      assert.equal(r.code, 0, r.err);
      assert.deepEqual([...f.kv.keys()], ['other']);
      const calls = f.calls.slice(from);
      assert.equal(calls[0], 'DELETE /ns/values/t', `its first call, before any that could fail:\n${calls.join('\n')}`);
      assert.equal(calls.includes('GET /ns/values/t'), false, 'the test manifest (the key) is never fetched');
      assert.equal(r.out, 'pack.sh: no test link now (4 parts of a test deleted)\n');
      const env = await served(f);
      assert.equal((await get(env, `${BASE}t/${t.key}/${t.name}`)).status, 404);
      const again = await pack(f.api, ['--test-clear']);
      assert.equal(again.code, 0, again.err);
      assert.equal(again.out, 'pack.sh: no test link now (0 parts of a test deleted)\n');
      assert.deepEqual([...f.kv.keys()], ['other']);
    } finally {
      await f.close();
    }
  });

  test("a call that breaks off shows curl's error, never an answer: not an earlier call's, nor what came of its own (a value: an APK's bytes)", async () => {
    const o = {};
    const f = await fakeApi(o);
    const MARK = 'apk-bytes-never-printed';
    try {
      // the read-back of the first part breaks off on its way: after the whole part, then after its
      // first 40 bytes (MARK is in both); the third try gets it
      const a = apk(2500, 'a-t6.apk', MARK);
      const cuts = [Infinity, 40];
      o.cut = (method, path) => (method === 'GET' && path === `/ns/values/t:${a.id}:000` ? cuts.shift() : undefined);
      const r = await pack(f.api, ['--test', a.path]);
      assert.equal(r.code, 0, r.err);
      // (each line ends with curl's error: nothing of the answer after it). curl words its error 18 in
      // one of two ways: older curl (8.5.0) "transfer closed with N bytes remaining to read", newer curl
      // (the CI runner's) "end of response with N bytes missing"; either is curl's own line.
      const partial = (n) => `(?:transfer closed with ${n} bytes remaining to read|end of response with ${n} bytes missing)`;
      assert.match(r.err, new RegExp(`^pack\\.sh: GET values/t:${a.id}:000: HTTP 000 \\(try 1 of 5\\) curl: \\(18\\) ${partial(64)} $`, 'm'));
      assert.match(r.err, new RegExp(`^pack\\.sh: GET values/t:${a.id}:000: HTTP 000 \\(try 2 of 5\\) curl: \\(18\\) ${partial(1024)} $`, 'm'));
      assert.equal(r.err.includes(MARK), false, r.err);
      assert.equal(testManifest(f).sha256, a.sha256, 'stored, every part checked');
      // a write that never gets an answer, after the read-back of a part (a value) filled the answer
      // file: the run fails with no link, and that earlier answer is not shown either
      o.cut = undefined;
      o.drop = (method, path) => method === 'PUT' && path === '/ns/values/t';
      const b = apk(900, 'b-t6.apk', MARK);
      const from = f.calls.length;
      const x = await pack(f.api, ['--test', b.path], { WA_DL_RETRIES: '2' });
      assert.notEqual(x.code, 0);
      const calls = f.calls.slice(from);
      assert.equal(calls[calls.indexOf('PUT /ns/values/t') - 1], `GET /ns/values/t:${b.id}:000`, `the call before it read a value:\n${calls.join('\n')}`);
      assert.match(x.err, /^pack\.sh: PUT values\/t\?expiration_ttl=21600: HTTP 000 \(try 1 of 2\) curl: \(52\) Empty reply from server $/m);
      assert.match(x.err, /PUT values\/t\?expiration_ttl=21600 failed 2 times: nothing more is changed/);
      assert.equal(x.err.includes(MARK), false, x.err);
      assert.equal(x.out, '', 'no link');
      assert.equal(testManifest(f).sha256, a.sha256, 'the test before is still the test');
    } finally {
      await f.close();
    }
  });

  test('--test-clear never fetches the key: when every read of "t" would break off after the key came, nothing shows it and the link still ends; when it cannot end the link, it says so', async () => {
    const o = {};
    const f = await fakeApi(o);
    try {
      const a = apk(2500, 'a-t7.apk');
      assert.equal((await pack(f.api, ['--test', a.path])).code, 0);
      let t = testManifest(f);
      // a read of "t" breaks off after its whole answer (the key) came, every time
      o.cut = (method, path) => (method === 'GET' && path === '/ns/values/t' ? Infinity : undefined);
      const r = await pack(f.api, ['--test-clear'], { WA_DL_RETRIES: '2' });
      assert.equal(`${r.out}${r.err}`.includes(t.key), false, 'the key is never printed');
      assert.equal(r.code, 0, r.err);
      assert.deepEqual(testKeys(f), [], 'the link and its APK are gone');
      // its DELETE of "t" never gets an answer, every time: it fails and says the link is still there
      o.cut = undefined;
      assert.equal((await pack(f.api, ['--test', a.path])).code, 0);
      t = testManifest(f);
      o.drop = (method, path) => method === 'DELETE' && path === '/ns/values/t';
      const x = await pack(f.api, ['--test-clear'], { WA_DL_RETRIES: '2' });
      assert.notEqual(x.code, 0);
      assert.match(x.err, /DELETE values\/t: HTTP 000 \(try 1 of 2\) curl: \(52\)/);
      assert.match(x.err, /DELETE values\/t failed 2 times: nothing more is changed/);
      assert.equal(`${x.out}${x.err}`.includes(t.key), false, 'the key is never printed');
      assert.deepEqual(testManifest(f), t, 'nothing changed');
    } finally {
      await f.close();
    }
  });

  test("a publish, a rollback and --show never read, write or delete a test key; --test and --test-clear never the build's (they list only the test's)", async () => {
    const f = await fakeApi();
    try {
      const n = notes('n-t5.txt', ['Fixes']);
      const [a, b, c, t] = [apk(2500, 'a-t5.apk'), apk(2100, 'b-t5.apk'), apk(1900, 'c-t5.apk'), apk(1500, 't-t5.apk')];
      assert.equal((await pack(f.api, [a.path, '1.13.0', n])).code, 0);
      assert.equal((await pack(f.api, [b.path, '1.14.0', n])).code, 0);
      // [key, value, expiration] of the keys that are (or are not) a test's
      const snap = (which) => [...f.kv].filter(([k]) => which(k)).map(([k, v]) => [k, v.toString('base64'), f.ttl.get(k)]).sort();
      const notTest = (k) => !isTest(k);
      const own = (calls) => calls.filter((x) => x !== 'GET /ns/keys');
      // --test beside the two builds
      const builds = snap(notTest);
      let from = f.calls.length;
      let lists = f.lists.length;
      assert.equal((await pack(f.api, ['--test', t.path])).code, 0);
      assert.deepEqual(snap(notTest), builds, "the builds' keys as they were");
      assert.ok(own(f.calls.slice(from)).every(onTest), f.calls.slice(from).join('\n'));
      assert.deepEqual([...new Set(f.lists.slice(lists))], ['t:'], 'it lists the keys of a test only');
      // a publish (which deletes the parts of the build before the previous one), a rollback and
      // --show beside the test
      const tests = snap(isTest);
      assert.equal(tests.length, 3);
      from = f.calls.length;
      assert.equal((await pack(f.api, [c.path, '1.15.0', n])).code, 0);
      assert.deepEqual(partsOf(f, a.id), [], 'the publish deleted the oldest build');
      assert.equal((await pack(f.api, ['--rollback'])).code, 0);
      assert.equal((await pack(f.api, ['--show'])).code, 0);
      assert.deepEqual(snap(isTest), tests, "the test's keys as they were, their expiration too");
      assert.equal(f.calls.slice(from).some(onTest), false, f.calls.slice(from).join('\n'));
      // --test-clear beside the builds
      const builds2 = snap(notTest);
      from = f.calls.length;
      lists = f.lists.length;
      assert.equal((await pack(f.api, ['--test-clear'])).code, 0);
      assert.deepEqual(snap(isTest), []);
      assert.deepEqual(snap(notTest), builds2, "the builds' keys as they were");
      assert.ok(own(f.calls.slice(from)).every(onTest), f.calls.slice(from).join('\n'));
      assert.deepEqual([...new Set(f.lists.slice(lists))], ['t:']);
      const env = await served(f);
      assert.deepEqual((await get(env, `${BASE}WolfArena-1.14.0.apk`)).body, b.bytes, 'the site offers what the rollback left');
    } finally {
      await f.close();
    }
  });
});
