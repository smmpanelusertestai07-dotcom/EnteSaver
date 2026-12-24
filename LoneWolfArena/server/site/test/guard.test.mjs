// What must stay true of the site's Worker whatever changes in it: what it may touch, what it may
// look at, and which addresses call it (all others are static files, free and without a limit).
import assert from 'node:assert/strict';
import { existsSync, readdirSync } from 'node:fs';
import { test } from 'node:test';
import { LINKS, SITE, read } from './helpers.mjs';

const SRC = Object.fromEntries(readdirSync(new URL('src/', SITE)).map((f) => [f, read(`src/${f}`)]));
const code = (text) => text.replace(/\/\/[^\n]*/g, '');
const ALL = Object.values(SRC).map(code).join('\n');
const TOML = read('wrangler.toml').replace(/^\s*#.*$/gm, '');

test('the main module exports only the handler', () => {
  const exported = SRC['index.js'].split('\n').filter((l) => /^export\b/.test(l));
  assert.deepEqual(exported, ['export default {']);
});

test('the only thing written into the game\'s database is a row of numbers: one statement, an INSERT into site_days', () => {
  const statements = [...ALL.matchAll(/\bprepare\(\s*(['"`])([\s\S]*?)\1/g)].map((m) => m[2]);
  assert.equal(statements.length, (ALL.match(/\bprepare\b/g) || []).length, 'each statement is written out whole');
  assert.equal(statements.length, 1);
  assert.match(statements[0], /^INSERT INTO site_days /);
  assert.doesNotMatch(statements[0], /\$\{|\b(?:DELETE|DROP|SELECT|REPLACE)\b/i);
  assert.deepEqual(Object.keys(SRC).filter((f) => /\benv\.DB\b/.test(code(SRC[f]))), ['count.js']);
  assert.doesNotMatch(ALL, /\bKV\.(?:put|delete)\b/, 'and nothing into the store');
  // no other way to the database: it is asked for with prepare, sent with batch, or missed
  const uses = new Set([...ALL.matchAll(/\bDB\b(?:\s*\.\s*(\w+))?/g)].map((m) => m[1] || 'is it there?'));
  assert.deepEqual([...uses].sort(), ['batch', 'is it there?', 'prepare']);
});

test('what the site borrows is the private page\'s download code, by name; it writes its own numbers and nothing else', () => {
  const borrowed = [...ALL.matchAll(/import \{ ([^}]*) \} from '\.\.\/\.\.\/([^']+)'/g)].map((m) => `${m[2]}: ${m[1]}`).sort();
  assert.deepEqual(borrowed, [
    'dl/src/build.js: PART_BYTES, VERSION_RE', 'dl/src/count.js: countedMany, istDay', 'dl/src/file.js: sendFile', 'dl/src/http.js: HEADERS', 'dl/src/http.js: respond',
  ]);
  assert.equal((ALL.match(/\.\.\/\.\.\//g) || []).length, borrowed.length, 'nothing else from outside this folder');
  const writes = ['build', 'count', 'file', 'http'].flatMap((f) => [...code(read(`../dl/src/${f}.js`)).matchAll(/\b(?:INSERT|UPDATE|DELETE|REPLACE|DROP|CREATE|ALTER)\s+(?:OR\s+\w+\s+)?(?:INTO|FROM|TABLE)?\s*(\w+)/g)].map((m) => m[0]));
  assert.deepEqual(writes, ['INSERT INTO downloads', 'UPDATE SET'], 'one row of numbers; the second word is its own ON CONFLICT DO UPDATE SET');
});

test('a visitor\'s address, country and cookies are never looked at, and nothing about a browser is logged', () => {
  for (const word of ['connecting-ip', 'forwarded', 'real-ip', 'client-ip', 'ipcountry', 'cookie', 'accept-language', '.cf']) {
    assert.ok(!ALL.toLowerCase().includes(word), word);
  }
  for (const line of ALL.match(/console\.\w+\([^\n]*/g)) assert.doesNotMatch(line, /req\b|url\b|headers|agent/, line);
});

test('the addresses that call the Worker are DOWNLOAD, the file and the short links; no page is among them', () => {
  const first = JSON.parse(TOML.match(/run_worker_first\s*=\s*(\[[^\]]*\])/)[1]);
  const calls = (path) => first.some((p) => (p.endsWith('*') ? path.startsWith(p.slice(0, -1)) : p === path));
  for (const path of ['/get', '/dl/x.apk', ...Object.keys(LINKS).map((c) => `/${c}`)]) assert.ok(calls(path), path);
  for (const path of ['/', '/support', '/privacy', '/terms', '/check', '/404', '/open', '/busy', '/robots.txt', '/sitemap.xml', '/a/x.css', '/favicon.ico', '/icon.svg', '/logo-512.png', '/site.webmanifest', '/share-1200x630.jpg']) {
    assert.ok(!calls(path), path);
  }
});

test('every short link has a code that says where it stands, and a note what it is for', () => {
  for (const [c, note] of Object.entries(LINKS)) {
    assert.match(c, /^(?:app|(?:tg|yt|ig|wa)[a-z0-9-]{0,20})$/, c);
    assert.ok(typeof note === 'string' && note.length > 8 && note.length <= 80, c);
  }
});

test('the settings: the static files with our own page "not found", no secret, no visitor in the logs', () => {
  assert.match(TOML, /^not_found_handling = "404-page"$/m);
  assert.match(TOML, /^html_handling = "auto-trailing-slash"$/m);
  assert.match(TOML, /^directory = "\.\/build\/public"$/m);
  assert.match(TOML, /^invocation_logs = false$/m);
  assert.match(TOML, /^preview_urls = false$/m, 'only what was deployed has an address');
  assert.doesNotMatch(TOML, /\[vars\]|routes?\s*=|custom_domain/, 'the domain is given to the deploy command, from brand.json');
  // wrangler runs it in the folder it is started in, which is LoneWolfArena/server (SITE.txt)
  const command = /\[build\]\ncommand = "node (\S+)"/.exec(TOML)[1];
  assert.ok(existsSync(new URL(`../${command}`, SITE)), `${command} is not there: a deploy could not make the pages`);
});
