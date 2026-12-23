// Every file of the site from brand.json: siteFiles(raw) -> { files: Map(address -> content), ... }.
// Nothing is written here (tools/build.mjs does that), so the tests and tools/ready.mjs look at
// exactly what a visitor would get.
//
//   pages/*.mjs, legal/*.txt   -> /index.html, /support.html, ... (Cloudflare serves /support)
//   pages/site.css, pictures/, fonts/ -> /a/<name>.<hash>.<ext>, kept by browsers for a year
//   robots.txt, sitemap.xml, site.webmanifest, _headers, the icons and the share picture: at the top
//
// draft: for looking only. Then a trailer that is still our drawn placeholder is shown too; on the
// real site it stays away until it is there (pictures/list.json).
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { placeholdersOf, siteOf } from '../src/brand.js';
import { headersFile } from '../src/headers.js';
import { esc } from '../pages/layout.mjs';
import { home } from '../pages/home.mjs';
import { help } from '../pages/help.mjs';
import { check } from '../pages/check.mjs';
import { legal } from '../pages/legal.mjs';
import { busy, notFound, open } from '../pages/small.mjs';

export const SITE = new URL('../', import.meta.url);
export const readFile = (path) => readFileSync(new URL(path, SITE));
export const readJson = (path) => JSON.parse(readFile(path).toString('utf8'));

// private.json (beside brand.json, never in git) lies over "contact" of brand.json: this repository
// is public, and the name, address and telephone number of a person would stay in its history for
// ever, whoever has the post later. The pages show them. The tools that write brand.json
// (state.mjs, apk.mjs) write what they read there, without it.
export function withPrivate(raw) {
  let own = {};
  try { own = readJson('private.json'); } catch (e) { if (e.code !== 'ENOENT') throw new Error(`site/private.json: ${e.message}`); }
  return { ...raw, contact: { ...raw.contact, ...own } };
}
export const readBrand = () => withPrivate(readJson('brand.json'));

const hash = (b) => createHash('sha256').update(b).digest('hex');
export const drawnHash = (b) => hash(b).slice(0, 12);

// The pictures as they lie in pictures/, each with its line of list.json. drawn: still the one we
// drew, not the real one.
export function pictures(list = readJson('pictures/list.json')) {
  return list.map((p) => {
    let bytes = null;
    try { bytes = readFile(`pictures/${p.file}`); } catch { /* missing: ready.mjs says so */ }
    return { ...p, bytes, drawn: Boolean(bytes && p.drawn) && drawnHash(bytes) === p.drawn };
  });
}

// Pictures that keep one address for ever: other sites and phones ask for them by name.
const AT_TOP = ['favicon.ico', 'icon.svg', 'icon-180.png', 'icon-192.png', 'logo-512.png', 'share-1200x630.jpg'];
// Pages that search engines may show, for sitemap.xml.
export const OPEN_PAGES = ['/', '/support', '/check', '/privacy', '/terms'];

const WIDTHS = readJson('fonts/khand-700.json');
const wide = (text) => [...text].reduce((w, c) => w + (WIDTHS[c] ?? 500), 0) / 1000; // in em

// The name as the headline: as big as the screen allows, on two lines when it is long and has a
// space. vw and px: its size on a phone and at most (site.css NAME_VW, NAME_PX).
export function headline(name) {
  let lines = [name];
  if (wide(name) > 4.2 && name.includes(' ')) {
    const cuts = [...name.matchAll(/ /g)].map((m) => [name.slice(0, m.index), name.slice(m.index + 1)]);
    lines = cuts.sort((a, b) => Math.max(...a.map(wide)) - Math.max(...b.map(wide)))[0];
  }
  const w = Math.max(...lines.map(wide));
  return { html: lines.map(esc).join('<br>'), lines: lines.length, vw: Math.floor(Math.min(30, 86 / w) * 10) / 10, px: Math.floor(Math.min(230, 1080 / w)) };
}

export function siteFiles(raw, { draft = false, list } = {}) {
  const s = siteOf(raw);
  const files = new Map();
  const pics = pictures(list);
  const byName = new Map(pics.map((p) => [p.file, p]));
  const left = pics.filter((p) => p.leave_out || !p.bytes || (p.drawn && p.file === 'trailer.mp4' && !draft)).map((p) => p.file);

  const at = new Map();
  const put = (file, bytes) => {
    const dot = file.lastIndexOf('.');
    const address = `/a/${file.slice(0, dot)}.${hash(bytes).slice(0, 8)}${file.slice(dot)}`;
    files.set(address, bytes);
    at.set(file, address);
    return address;
  };
  for (const p of pics) {
    if (left.includes(p.file)) continue;
    if (AT_TOP.includes(p.file)) files.set(`/${p.file}`, p.bytes); else put(p.file, p.bytes);
  }
  s.at = (file) => {
    if (!at.has(file)) throw new Error(`the site has no file ${file}`);
    return at.get(file);
  };
  s.use = (file) => byName.has(file) && !left.includes(file);
  s.size = (file) => [byName.get(file).width, byName.get(file).height];

  s.title = headline(s.name);
  put('khand-700.woff2', readFile('fonts/khand-700.woff2'));
  put('sea.svg', Buffer.from(readFile('pictures/sea.svg').toString('utf8').trim()));
  const css = readFile('pages/site.css').toString('utf8')
    .replace(/\/\*[\s\S]*?\*\//g, '')
    .replace(/url\(([a-z0-9.-]+)\)/g, (_, f) => `url(${s.at(f)})`)
    .replaceAll('NAME_VW', s.title.vw).replaceAll('NAME_PX', s.title.px).replaceAll('NAME_LINES', s.title.lines)
    .replace(/\n\s*/g, '\n').replace(/\n{2,}/g, '\n').trim();
  put('site.css', Buffer.from(css));

  files.set('/index.html', home(s));
  files.set('/support.html', help(s));
  files.set('/check.html', check(s));
  files.set('/privacy.html', legal(s, '/privacy', readFile('legal/privacy.txt').toString('utf8')));
  files.set('/terms.html', legal(s, '/terms', readFile('legal/terms.txt').toString('utf8')));
  files.set('/404.html', notFound(s));
  files.set('/open.html', open(s));
  files.set('/busy.html', busy(s));

  files.set('/robots.txt', `User-agent: *\nAllow: /\n\nSitemap: ${s.origin}/sitemap.xml\n`);
  // lastmod only as honest as brand.json's "updated": search engines stop believing it otherwise
  files.set('/sitemap.xml', `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${OPEN_PAGES.map((p) => `<url><loc>${esc(s.origin + p)}</loc><lastmod>${esc(s.updated)}</lastmod></url>`).join('\n')}
</urlset>
`);
  // display "browser": the site is a website; Chrome must not offer to "install" it beside the game
  files.set('/site.webmanifest', `${JSON.stringify({
    name: s.name,
    short_name: s.short,
    lang: 'en-IN',
    start_url: '/',
    display: 'browser',
    background_color: '#0e2329',
    theme_color: '#0e2329',
    icons: [
      { src: '/icon-192.png', sizes: '192x192', type: 'image/png' },
      { src: '/logo-512.png', sizes: '512x512', type: 'image/png' },
    ],
  }, null, 1)}\n`);
  files.set('/_headers', headersFile(AT_TOP));
  return { site: s, files, pics, left, placeholders: placeholdersOf(raw) };
}
