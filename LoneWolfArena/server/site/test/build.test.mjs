// What a deploy sends out (tools/build.mjs, which wrangler runs before every deploy): in state
// "live" nothing goes out while the site is not ready.
import test from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { cpSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { build } from '../tools/build.mjs';
import { PLACEHOLDERS } from '../src/brand.js';
import { drawnHash, readFile, siteFiles } from '../tools/files.mjs';
import { SITE, fakeTrailer, finished, json, read } from './helpers.mjs';

// a copy of the folder, with the download code beside it, and another brand.json. then: what is done
// in the copy after the build
function copy(raw, change = () => {}, then = () => {}) {
  const root = mkdtempSync(join(tmpdir(), 'site-'));
  const server = fileURLToPath(new URL('../', SITE));
  for (const p of ['site', 'dl/src']) cpSync(join(server, p), join(root, p), { recursive: true, filter: (f) => !/\/site\/(?:build|\.wrangler|private\.json)/.test(f) });
  writeFileSync(join(root, 'package.json'), '{"type":"module"}');
  writeFileSync(join(root, 'site/brand.json'), JSON.stringify(raw, null, 2));
  writeFileSync(join(root, 'site/pictures/trailer.mp4'), fakeTrailer());
  change(join(root, 'site'));
  const r = spawnSync(process.execPath, [join(root, 'site/tools/build.mjs')], { encoding: 'utf8', cwd: root });
  const at = join(root, 'site/build/public');
  const out = { code: r.status, text: r.stdout + r.stderr, files: existsSync(at) ? readdirSync(at) : [], page: existsSync(join(at, 'index.html')) ? readFileSync(join(at, 'index.html'), 'utf8') : '' };
  out.then = then(join(root, 'site'));
  rmSync(root, { recursive: true, force: true });
  return out;
}

const legal = (site, status) => { for (const n of ['privacy', 'terms']) writeFileSync(join(site, `legal/${n}.txt`), `status: ${status}\ntitle: ${n}\n\n# Who we are\nThe text of {studio} for {name}.\n`); };
const list = (site, change) => writeFileSync(join(site, 'pictures/list.json'), JSON.stringify(json('pictures/list.json').map((p) => ({ ...p, leave_out: undefined, ...change(p) }))));
const ours = (p) => ({ drawn: drawnHash(p.file === 'trailer.mp4' ? fakeTrailer() : readFile(`pictures/${p.file}`)) }); // as if it were still our drawing
const real = () => ({ drawn: undefined });

test('state "soon" goes out with the drawings and the short legal notes; the placeholder clip stays at home', () => {
  const r = copy(finished({ state: 'soon' }), (site) => { legal(site, 'draft'); list(site, ours); });
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /state "soon", \d+ files, \d+ KB -> /);
  assert.match(r.text, /not on the pages: trailer\.mp4/);
  assert.ok(r.files.includes('index.html') && r.files.includes('_headers') && r.files.includes('404.html'));
  assert.match(r.page, /Comes out on/);
  assert.doesNotMatch(r.page, /<video/);
});

test('state "live" does not go out while something is missing, and goes out once it is there', () => {
  const missing = copy(finished(), (site) => { legal(site, 'draft'); list(site, ours); });
  assert.equal(missing.code, 1);
  assert.match(missing.text, /NOT built, brand\.json says "live" but \d+ thing\(s\) are missing/);
  assert.match(missing.text, /legal\/privacy\.txt is a draft/);
  assert.match(missing.text, /still our own drawings/);
  assert.deepEqual(missing.files, [], 'and nothing lies there that a deploy could send');

  const ready = copy(finished(), (site) => { legal(site, 'final 2026-12-26'); list(site, real); });
  assert.equal(ready.code, 0, ready.text);
  assert.match(ready.page, /href="\/get"/);
  assert.match(ready.page, /<video/);
});

// The facts of the file, the hour and the officer's name are often known only days after the domain.
const EARLY = { state: 'soon', launch: { day: '2026-12-27', hour: 'HOUR' }, contact: { mail: 'support', complaints_officer: 'OFFICER' }, app: { package: 'PACKAGE', version: 'VERSION', version_code: 0, bytes: 0, sha256: 'SHA256', certificate_sha256: 'CERTIFICATE' } };

test('once the domain is ours everybody sees the pages: what is not known yet is left out of them, no placeholder shows', () => {
  const { files } = siteFiles(finished(EARLY));
  for (const [address, page] of files) {
    if (typeof page !== 'string') continue;
    // (TELEGRAM stands on a button, SHA256 in the command that a person types)
    assert.doesNotMatch(page.replaceAll('NEWS ON TELEGRAM', '').replace(/<span>SHA256<\/span>/g, ''), new RegExp(`(?<![A-Za-z0-9])(?:${PLACEHOLDERS.join('|')})(?![A-Za-z0-9])`), address);
  }
  assert.match(files.get('/index.html'), /Comes out on <strong>Sunday, 27\u00a0December 2026<\/strong>/);
  assert.match(files.get('/check.html'), /<span>Kelpvarn\.apk<\/span>/);
  const r = copy(finished(EARLY), (site) => { legal(site, 'draft'); list(site, ours); });
  assert.equal(r.code, 0, r.text);
});

test('a name or a page elsewhere that is still a placeholder stops the deploy as soon as the domain is ours', () => {
  const now = finished(EARLY);
  const drawn = (site) => { legal(site, 'draft'); list(site, ours); };
  const r = copy({ ...now, handles: { ...now.handles, youtube: 'YOUTUBE' } }, drawn);
  assert.equal(r.code, 1, r.text);
  assert.match(r.text, /NOT built, brand\.json says "soon" but 1 thing\(s\) are missing:\n  - handles\.youtube is still a placeholder: fill it in, or "" while there is no such page/);
  assert.deepEqual(r.files, []);
  assert.equal(copy({ ...now, studio: 'STUDIO' }, drawn).code, 1);
  const half = copy({ ...now, contact: { ...now.contact, seller: { name: 'Asha Example' } } }, drawn);
  assert.equal(half.code, 1);
  assert.match(half.text, /seller: the full address with its PIN code is missing/);
  const none = copy({ ...now, handles: { ...now.handles, youtube: '' } }, drawn);
  assert.equal(none.code, 0, none.text);
  assert.doesNotMatch(none.page, /YouTube/i, 'a page we do not have is not named');
  const test = copy({ ...now, domain: 'DOMAIN', name: 'NAME', short_name: 'NAME', studio: 'STUDIO' }, drawn);
  assert.equal(test.code, 0, 'on the test address the placeholders may be seen');
});

test('the officer\'s name comes from private.json, which is not in the repository, and no tool writes it into brand.json', () => {
  const now = finished({ contact: { mail: 'support', complaints_officer: 'OFFICER' } });
  const own = (site) => { legal(site, 'final 2026-12-26'); list(site, real); writeFileSync(join(site, 'private.json'), '{ "complaints_officer": "Asha Example" }'); };
  const r = copy({ ...now, state: 'live' }, own, (site) => {
    const support = readFileSync(join(site, 'build/public/support.html'), 'utf8');
    const run = (state) => spawnSync(process.execPath, [join(site, 'tools/state.mjs'), state], { encoding: 'utf8' });
    const switches = [run('paused'), run('live')].map((x) => `${x.status} ${x.stdout}${x.stderr}`);
    return { support, switches, brand: readFileSync(join(site, 'brand.json'), 'utf8') };
  });
  assert.equal(r.code, 0, r.text);
  assert.match(r.then.support, /Our grievance officer is <b>Asha Example<\/b>/);
  assert.match(r.then.switches.join(), /^0 state "live" -> "paused".*0 state "paused" -> "live"/s);
  assert.match(r.then.brand, /"complaints_officer": "OFFICER"/);
  assert.doesNotMatch(r.then.brand, /Asha/);

  const lost = copy(now, (site) => { own(site); rmSync(join(site, 'private.json')); });
  assert.equal(lost.code, 1);
  assert.match(lost.text, /grievance officer must be a person.*site\/private\.json/);
  const broken = copy(now, (site) => { own(site); writeFileSync(join(site, 'private.json'), '{ "complaints_officer": '); });
  assert.notEqual(broken.code, 0);
  assert.match(broken.text, /site\/private\.json: /);
});

test('what a deploy sends is exactly what the tests look at', () => {
  const out = mkdtempSync(join(tmpdir(), 'site-'));
  const { files } = build(finished(), out);
  for (const [address, content] of files) assert.deepEqual(readFileSync(join(out, address)), Buffer.from(content), address);
  assert.equal(readdirSync(out, { recursive: true, withFileTypes: true }).filter((e) => e.isFile()).length, files.size);
  rmSync(out, { recursive: true, force: true });
});
