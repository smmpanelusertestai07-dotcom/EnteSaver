// tools/pack.sh (README.txt DOWNLOAD SITE, PUBLISHING A BUILD) against a stand-in of the Workers KV
// API on 127.0.0.1 (never the real one): it stores the parts with retries, checks them, switches the
// manifest, keeps the previous build and deletes older ones, rolls back, refuses what the site must
// not offer, and never prints the API token. What it writes, the Worker serves.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash, randomBytes } from 'node:crypto';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { BASE, KVShim, dlEnv, get } from './helpers.mjs';

const PACK = fileURLToPath(new URL('../tools/pack.sh', import.meta.url));
const API_TOKEN = `test-${randomBytes(9).toString('hex')}`;
const sha = (b) => createHash('sha256').update(b).digest('hex');
let dir;

before(() => {
  dir = mkdtempSync(join(tmpdir(), 'wa-pack-'));
});
after(() => rmSync(dir, { recursive: true, force: true }));

// The KV API of one namespace at http://127.0.0.1:<port>/ns: values/<key> (PUT, GET, DELETE) and
// keys (two a page, so the cursor is followed). o.fail: how many PUTs answer 500 first.
async function fakeApi(o = {}) {
  const kv = new Map();
  const calls = [];
  let fail = o.fail || 0;
  const server = http.createServer((req, res) => {
    const chunks = [];
    req.on('data', (c) => chunks.push(c));
    req.on('end', () => {
      const body = Buffer.concat(chunks);
      const url = new URL(req.url, 'http://x');
      const send = (code, json) => {
        res.writeHead(code, { 'content-type': 'application/json' });
        res.end(JSON.stringify(json));
      };
      calls.push(`${req.method} ${url.pathname}`);
      if (req.headers.authorization !== `Bearer ${API_TOKEN}`) return send(403, { success: false, errors: [{ message: 'Authentication error' }] });
      const v = /^\/ns\/values\/(.+)$/.exec(url.pathname);
      if (v) {
        const key = decodeURIComponent(v[1]);
        if (req.method === 'PUT') {
          if (fail > 0) {
            fail--;
            return send(500, { success: false, errors: [{ message: 'try again' }] });
          }
          kv.set(key, body);
          return send(200, { success: true, errors: [], result: null });
        }
        if (req.method === 'GET') {
          if (!kv.has(key)) return send(404, { success: false, errors: [{ code: 10009, message: 'get: key not found' }] });
          res.writeHead(200, { 'content-type': 'application/octet-stream' });
          return res.end(kv.get(key));
        }
        if (req.method === 'DELETE') {
          kv.delete(key);
          return send(200, { success: true, errors: [], result: null });
        }
      }
      if (url.pathname === '/ns/keys' && req.method === 'GET') {
        const keys = [...kv.keys()].sort();
        const at = Number(url.searchParams.get('cursor') || 0);
        const page = keys.slice(at, at + 2);
        return send(200, { success: true, result: page.map((name) => ({ name })), result_info: { count: page.length, cursor: at + 2 < keys.length ? String(at + 2) : '' } });
      }
      return send(404, { success: false, errors: [{ message: 'no route' }] });
    });
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  const api = `http://127.0.0.1:${server.address().port}/ns`;
  return { kv, calls, api, close: () => new Promise((r) => server.close(r)), set fail(n) { fail = n; } };
}

// pack.sh with only what it needs in its environment: {code, out, err}. input: what the person types
// (publishing asks for a yes before it stores anything).
function pack(api, args, env = {}, input = 'yes\n') {
  return new Promise((resolve) => {
    const child = spawn('bash', [PACK, ...args], {
      env: { PATH: process.env.PATH, HOME: dir, CLOUDFLARE_API_TOKEN: API_TOKEN, WA_DL_API: api, WA_DL_PART_BYTES: '1000', WA_DL_RETRY_WAIT: '0', NO_PROXY: '*', ...env },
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

function apk(size, name) {
  const b = randomBytes(size);
  b.set([0x50, 0x4b, 0x03, 0x04], 0);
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
      assert.deepEqual({ ...m, date: 0 }, { id: a.id, name: 'WolfArena-1.14.0.apk', size: 2500, parts: 3, psize: 1000, sha256: a.sha256, version: '1.14.0', date: 0, notes: ['New arena lights', 'Smoother aim'], prev: null });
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
      const old = apk(1500, 'old.apk');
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
