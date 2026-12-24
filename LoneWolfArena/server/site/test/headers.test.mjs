// The headers of the pages and files. src/headers.js writes them into the file _headers, which
// Cloudflare's static server reads; here it is read by the same rules (every block whose address
// fits counts, "!" takes a header away, the same header twice becomes one with a comma).
// tools/check_local.mjs plays the same with Cloudflare's own server.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { test } from 'node:test';
import { siteFiles } from '../tools/files.mjs';
import { finished } from './helpers.mjs';

const { files } = siteFiles(finished());
const TEXT = files.get('/_headers');
const BLOCKS = TEXT.split('\n').filter((l) => l.trim() && !l.startsWith('#')).reduce((out, l) => {
  if (/^\S/.test(l)) out.push([l, []]); else out.at(-1)[1].push(l.trim());
  return out;
}, []);

function headersOf(path, origin = 'https://kelpvarn.example') {
  const got = {};
  for (const [address, lines] of BLOCKS) {
    const [, host, rest] = /^(https:\/\/[^/]+)?(\/.*)$/.exec(address);
    const like = (t) => new RegExp(`^${t.replace(/[.?+^$()[\]{}|\\]/g, '\\$&').replace(/:[a-z]+/gi, '[^/.]+').replace(/\*/g, '.*')}$`);
    if ((host && !like(host.replace('https://', '')).test(new URL(origin).host)) || !like(rest).test(path)) continue;
    for (const line of lines) {
      if (line.startsWith('! ')) { delete got[line.slice(2).toLowerCase()]; continue; }
      const [, name, value] = /^([^:]+): (.+)$/.exec(line);
      const k = name.toLowerCase();
      got[k] = k in got ? `${got[k]}, ${value}` : value;
    }
  }
  return got;
}

const ADDRESSES = [...files.keys()].filter((f) => f !== '/_headers').map((f) => (f === '/index.html' ? '/' : f.replace(/\.html$/, '')));
const FOR_OTHERS = ['/favicon.ico', '/icon.svg', '/icon-180.png', '/icon-192.png', '/logo-512.png', '/share-1200x630.jpg'];

test('every page and file is sent with the strict rule: nothing but our own files, no script, in no frame', () => {
  assert.ok(ADDRESSES.length > 20);
  for (const a of [...ADDRESSES, '/no-such-page']) {
    const h = headersOf(a);
    const rule = Object.fromEntries(h['content-security-policy'].split('; ').map((d) => [d.split(' ')[0], d.split(' ').slice(1).join(' ')]));
    assert.equal(rule['default-src'], "'none'", a);
    assert.equal(rule['frame-ancestors'], "'none'", a);
    assert.ok(!('script-src' in rule), `${a}: no script at all`);
    for (const [k, v] of Object.entries(rule)) if (k !== 'upgrade-insecure-requests') assert.match(v, /^'(?:self|none)'$/, `${a}: ${k} ${v}`);
    assert.equal(h['x-content-type-options'], 'nosniff', a);
    assert.equal(h['x-frame-options'], 'DENY', a);
    assert.match(h['strict-transport-security'], /^max-age=\d{8}/, a);
    assert.match(h['permissions-policy'], /microphone=\(\).*payment=\(\)/, a);
  }
});

test('our own pages tell each other where a visit came from, and other sites nothing', () => {
  // with "no-referrer" the button /get would no longer see "?s=ig", and every download would count as "direct"
  for (const p of ['/', '/support', '/check']) assert.equal(headersOf(p)['referrer-policy'], 'same-origin', p);
});

test('a file with its hash in the name is kept for a year; a page is asked for again each time', () => {
  for (const a of ADDRESSES) {
    const kept = headersOf(a)['cache-control'];
    if (a.startsWith('/a/')) {
      assert.equal(kept, 'public, max-age=31536000, immutable', a);
      assert.equal(/\.([0-9a-f]{8})\.\w+$/.exec(a)[1], createHash('sha256').update(files.get(a)).digest('hex').slice(0, 8), a);
    } else assert.equal(kept, FOR_OTHERS.includes(a) ? 'public, max-age=86400' : undefined, a);
  }
});

test('other sites and chat apps may show the share picture and the logo, and nothing else of ours', () => {
  for (const a of ADDRESSES) assert.equal(headersOf(a)['cross-origin-resource-policy'], FOR_OTHERS.includes(a) ? 'cross-origin' : 'same-origin', a);
});

test('search engines find the real address and never the test address', () => {
  for (const p of ['/', '/support', '/share-1200x630.jpg']) {
    assert.equal(headersOf(p)['x-robots-tag'], undefined, p);
    assert.match(headersOf(p, 'https://wa-site.somebody.workers.dev')['x-robots-tag'], /^noindex/, p);
  }
});

test('the file stays within what Cloudflare reads: 100 blocks, 2000 letters in a line', () => {
  assert.ok(BLOCKS.length <= 100, `${BLOCKS.length} blocks`);
  for (const l of TEXT.split('\n')) assert.ok(l.length <= 2000, l.slice(0, 60));
});
