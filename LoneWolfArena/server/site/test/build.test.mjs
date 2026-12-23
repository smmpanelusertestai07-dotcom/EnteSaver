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
import { drawnHash, readFile } from '../tools/files.mjs';
import { SITE, fakeTrailer, finished, json, read } from './helpers.mjs';

// a copy of the folder, with the download code beside it, and another brand.json
function copy(raw, change = () => {}) {
  const root = mkdtempSync(join(tmpdir(), 'site-'));
  const server = fileURLToPath(new URL('../', SITE));
  for (const p of ['site', 'dl/src']) cpSync(join(server, p), join(root, p), { recursive: true, filter: (f) => !/\/site\/(?:build|\.wrangler)/.test(f) });
  writeFileSync(join(root, 'package.json'), '{"type":"module"}');
  writeFileSync(join(root, 'site/brand.json'), JSON.stringify(raw, null, 2));
  writeFileSync(join(root, 'site/pictures/trailer.mp4'), fakeTrailer());
  change(join(root, 'site'));
  const r = spawnSync(process.execPath, [join(root, 'site/tools/build.mjs')], { encoding: 'utf8', cwd: root });
  const at = join(root, 'site/build/public');
  const out = { code: r.status, text: r.stdout + r.stderr, files: existsSync(at) ? readdirSync(at) : [], page: existsSync(join(at, 'index.html')) ? readFileSync(join(at, 'index.html'), 'utf8') : '' };
  rmSync(root, { recursive: true, force: true });
  return out;
}

const legal = (site, status) => { for (const n of ['privacy', 'terms']) writeFileSync(join(site, `legal/${n}.txt`), read(`legal/${n}.txt`).replace(/^status: .*/, `status: ${status}`)); };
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

test('what a deploy sends is exactly what the tests look at', () => {
  const out = mkdtempSync(join(tmpdir(), 'site-'));
  const { files } = build(finished(), out);
  for (const [address, content] of files) assert.deepEqual(readFileSync(join(out, address)), Buffer.from(content), address);
  assert.equal(readdirSync(out, { recursive: true, withFileTypes: true }).filter((e) => e.isFile()).length, files.size);
  rmSync(out, { recursive: true, force: true });
});
