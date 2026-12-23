// One file changes the whole site: brand.json. Two brands with nothing in common are built, and
// after the values of the one are put in the place of the other's, both sites are the same. Then
// the folder itself: no name, domain or handle stands in any file but brand.json.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { PLACEHOLDERS, placeholdersOf, siteOf } from '../src/brand.js';
import { siteFiles } from '../tools/files.mjs';
import { RAW, SITE, finished, read } from './helpers.mjs';

const A = finished();
const B = finished({
  name: 'Zumbrota', short_name: 'Zumbrota', studio: 'Quillfjord Lab', domain: 'zumbrota.test',
  handles: { telegram: 'zz_telegram', youtube: 'zz_youtube', instagram: 'zz_instagram', whatsapp: 'zz_whatsapp' },
  contact: { mail: 'help', complaints_officer: 'Ravi Sample' },
  app: { package: 'test.zumbrota.app', version: '9.8.7', sha256: '9'.repeat(64), certificate_sha256: '8'.repeat(64) },
});
const text = (files) => [...files].filter(([, c]) => typeof c === 'string');

test('brand.json alone changes the site: name, studio, domain, handles, contact, the file\'s facts', () => {
  // from B's words to A's; the longest go first (the domain holds the name)
  const swap = [
    ['help@zumbrota.test', 'support@kelpvarn.example'], ['test.zumbrota.app', 'org.example.kelpvarn'], ['zumbrota.test', 'kelpvarn.example'],
    ['Zumbrota', 'Kelpvarn'], ['Quillfjord Lab', 'Ombrel Works'], ['zz_telegram', 'kelpvarn_tg'], ['zz_youtube', 'kelpvarn_yt'], ['zz_instagram', 'kelpvarn_ig'],
    ['zz_whatsapp', 'kelpvarn_wa'], ['Ravi Sample', 'Asha Example'], ['9.8.7', '1.0.0'], ['9'.repeat(64), 'ab'.repeat(32)], ['88:'.repeat(31) + '88', 'CD:'.repeat(31) + 'CD'],
  ];
  const back = (s) => swap.reduce((t, [b, a]) => t.replaceAll(b, a), s).replace(/site\.[0-9a-f]{8}\.css/g, 'site.css');
  for (const state of ['soon', 'live', 'paused']) {
    const a = siteFiles({ ...A, state });
    const b = siteFiles({ ...B, state });
    const other = new Map(text(b.files));
    for (const [address, page] of text(a.files)) {
      assert.equal(back(other.get(address)), back(page), `${address} (${state})`);
      assert.doesNotMatch(other.get(address), /kelpvarn|ombrel|asha/i, address);
    }
    assert.equal(b.placeholders.length, 0);
  }
});

test('with the placeholders of the repository the site can be built, and they stand there plainly', () => {
  const { files, placeholders } = siteFiles(RAW, { draft: true });
  if (!placeholders.length) return; // brand.json has its real values now
  assert.ok(placeholders.every((p) => p));
  if (RAW.name === 'NAME') assert.match(files.get('/index.html'), /<h1>NAME<\/h1>/);
  assert.deepEqual(placeholdersOf(A), [], 'and a finished brand.json has none');
});

test('the domain stands once in brand.json: the mail address is made from it', () => {
  assert.equal(siteOf(A).mail, 'support@kelpvarn.example');
  assert.equal(siteOf(B).mail, 'help@zumbrota.test');
  for (const mail of ['support@kelpvarn.example', '', 'two words']) {
    assert.throws(() => siteOf({ ...A, contact: { ...A.contact, mail } }), /contact\.mail is what stands before the "@"/, mail);
  }
});

test('"in_game" of the contact is yes or no: any other word stops the build, instead of being read as one of them', () => {
  const inGame = (in_game) => siteOf({ ...A, contact: { ...A.contact, in_game } }).inGame;
  assert.deepEqual([inGame(true), inGame(false), inGame(undefined)], [true, false, false]);
  for (const v of ['true', 'false', 'yes', 1, null]) assert.throws(() => inGame(v), /contact\.in_game is true or false/, String(v));
  assert.equal(typeof RAW.contact.in_game, 'boolean', 'it stands in brand.json, so that nobody forgets it');
});

test('this repository is public: a person\'s name, address and telephone number do not stand in it, but in site/private.json', () => {
  assert.equal(RAW.contact.complaints_officer, 'OFFICER', 'the name belongs into site/private.json (server/SITE.txt), which git does not take');
  assert.ok(!RAW.contact.seller, 'and so does the seller');
  assert.ok(read('.gitignore').split('\n').includes('private.json'));
});

test('no name, domain or handle stands in any file of the site but brand.json', () => {
  // what may stand in a file: the addresses that belong to the web itself, not to us
  const WEB = new Set(['schema.org', 'www.sitemaps.org', 'www.w3.org', 't.me', 'www.youtube.com', 'www.instagram.com', 'whatsapp.com', 'api.cloudflare.com', 'scripts.sil.org', 'x']);
  const OLD = new RegExp(['lone ?wolf', 'wolf ?arena', 'ente ?saver', 'unity ?test'].join('|'), 'i'); // the working names
  const own = [RAW.name, RAW.studio, RAW.domain, ...Object.values(RAW.handles), siteOf(RAW).mail, RAW.app.package, RAW.app.sha256, RAW.app.certificate_sha256]
    .filter((v) => v && !PLACEHOLDERS.some((p) => v.includes(p)));
  const root = fileURLToPath(SITE);
  const seen = [];
  for (const entry of readdirSync(root, { recursive: true, withFileTypes: true })) {
    const path = join(entry.parentPath, entry.name).slice(root.length);
    if (!entry.isFile() || /^(?:build|\.wrangler)\/|^private\.json$|\.(?:webp|png|jpg|ico|mp4|woff2)$/.test(path)) continue;
    seen.push(path);
    const t = readFileSync(join(root, path), 'utf8');
    if (path !== 'brand.json') for (const v of own) assert.ok(!t.includes(v), `${path} holds "${v}": it belongs into brand.json alone`);
    if (path.startsWith('test/') || path === 'wrangler.toml' || path === 'fonts/LICENCE.txt') continue; // invented names; the store's and the database's own names
    assert.doesNotMatch(t.replace(/Unity\/Assets\/\s*(?:\/\/\s*)?WolfArena\/\S*/g, ''), OLD, `${path}: a working name of the game`);
    for (const [, host] of t.matchAll(/https?:\/\/([a-z0-9.-]+)/gi)) assert.ok(WEB.has(host.toLowerCase()), `${path}: ${host}`);
  }
  assert.ok(seen.includes('brand.json') && seen.includes('pages/home.mjs') && seen.includes('src/app.js'));
});
