// The landing page (SERVER.txt DOWNLOAD SITE, THE PAGE): every number of the build right, nothing
// from anywhere else, no script, no share tags, no word about money, light enough for a slow phone,
// and its files (site/, src/assets.js) in step.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { describe, test } from 'node:test';
import { gzipSync } from 'node:zlib';
import { MONEY_RE, buildOf } from '../src/build.js';
import { assetsModule } from '../tools/site_assets.mjs';
import { ASSETS, BASE, ORIGIN, TOKEN, dlEnv, get, makeBuild, page, publish } from './helpers.mjs';

const { renderPage, sizeText, dateText, SHOTS, SIGNING_CERT_SHA256 } = page;
const SITE = new URL('../site/', import.meta.url);
const GAME = new URL('../../../', import.meta.url); // LoneWolfArena/: what the page says of the game
const gameFile = (path) => readFileSync(new URL(path, GAME), 'utf8');

// a file of site/: its bytes, and a WebP's width and height (from its first chunk: VP8, VP8L or VP8X)
const bytes = (n) => (typeof ASSETS[n][1] === 'string' ? Buffer.byteLength(ASSETS[n][1]) : ASSETS[n][1].byteLength);
function webpSize(name) {
  const b = readFileSync(new URL(name, SITE));
  assert.equal(`${b.subarray(0, 4)}${b.subarray(8, 12)}`, 'RIFFWEBP', name);
  const chunk = b.subarray(12, 16).toString();
  if (chunk === 'VP8X') return [1 + b.readUIntLE(24, 3), 1 + b.readUIntLE(27, 3)];
  if (chunk === 'VP8L') return [1 + (b.readUInt32LE(21) & 0x3fff), 1 + ((b.readUInt32LE(21) >> 14) & 0x3fff)];
  if (chunk === 'VP8 ') return [b.readUInt16LE(26) & 0x3fff, b.readUInt16LE(28) & 0x3fff];
  throw new Error(`${name}: not a WebP picture (${chunk})`);
}

// a manifest as build.js gives it (src/build.js manifest(): the entry through buildOf)
function m(o = {}, prev = null) {
  return { cur: buildOf(makeBuild(o).entry), prev };
}

// the page in every state it can be in: a build with notes, a build of the first pack.sh (its
// version from its name; no date or notes), a bare build (no version, date or notes), nothing
// published, the store down
function states() {
  const first = { cur: buildOf({ ...makeBuild().entry, name: 'WolfArena-1.13.0-trial.apk', version: undefined, date: undefined, notes: undefined }), prev: null };
  const bare = m({ name: 'WolfArena.apk' });
  bare.cur.version = '';
  bare.cur.date = 0;
  return [
    ['a build', renderPage(m({ notes: ['Smoother aim', 'A new outfit'] }))],
    ['a build of the first pack.sh', renderPage(first)],
    ['a bare build', renderPage(bare)],
    ['nothing published', renderPage(null)],
    ['the store down', renderPage(null, { down: true })],
  ];
}

// the words a person sees or hears: text, alt, aria-label, title (tags, the style sheet's names and
// the icons' drawing left out)
function words(html) {
  const attrs = [...html.matchAll(/\s(?:alt|aria-label|title)="([^"]*)"/g)].map((x) => x[1]);
  const text = html
    .replace(/<svg[\s\S]*?<\/svg>/g, ' ')
    .replace(/<head>[\s\S]*?<title>([\s\S]*?)<\/title>[\s\S]*?<\/head>/, ' $1 ')
    .replace(/<[^>]+>/g, ' ');
  return `${text} ${attrs.join(' ')}`
    .replace(/&#39;/g, "'")
    .replace(/&quot;/g, '"')
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&amp;/g, '&')
    .replace(/\s+/g, ' ');
}

// site.css as its rules: {at: the @media and @supports it is in, sel, decls: [[property, value]]}
// (@font-face left out). Enough for this style sheet, which nests nothing but at-rules.
function cssRules(css) {
  const rules = [];
  const open = [];
  let buf = '';
  const add = (r, d) => {
    const i = d.indexOf(':');
    if (r?.decls && i > 0) r.decls.push([d.slice(0, i).trim(), d.slice(i + 1).trim()]);
  };
  for (const ch of css.replace(/\/\*[\s\S]*?\*\//g, '')) {
    if (ch === '{') {
      const head = buf.trim();
      const r = head.startsWith('@') ? head : { at: open.filter((x) => typeof x === 'string'), sel: head, decls: [] };
      if (typeof r !== 'string') rules.push(r);
      open.push(r);
      buf = '';
    } else if (ch === '}' || ch === ';') {
      add(open.at(-1), buf);
      if (ch === '}') open.pop();
      buf = '';
    } else buf += ch;
  }
  return rules;
}
const CSS = readFileSync(new URL('site.css', SITE), 'utf8');
const RULES = cssRules(CSS);
// the tokens as :root sets them outside any @media or @supports
const TOKENS = Object.fromEntries(RULES.filter((r) => r.sel === ':root' && !r.at.length).flatMap((r) => r.decls));

// a colour of the style sheet (#rrggbb, rgba(), or a token's name) as [r, g, b, alpha]
function colour(v) {
  if (v.startsWith('--')) return colour(TOKENS[v]);
  let x = /^#([0-9a-f]{6})$/i.exec(v);
  if (x) return [0, 2, 4].map((i) => parseInt(x[1].slice(i, i + 2), 16)).concat(1);
  x = /^rgba\((\d+), (\d+), (\d+), ([\d.]+)\)$/.exec(v);
  if (x) return [+x[1], +x[2], +x[3], +x[4]];
  throw new Error(`not a colour: ${v}`);
}
// a colour drawn over an opaque one
const over = (fg, bg) => [0, 1, 2].map((i) => fg[i] * fg[3] + bg[i] * (1 - fg[3])).concat(1);
// the WCAG 2 contrast ratio of two opaque colours
function contrast(a, b) {
  const channel = (v) => (v / 255 <= 0.03928 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4);
  const lum = ([r, g, bl]) => 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(bl);
  const [hi, lo] = [lum(a), lum(b)].sort((p, q) => q - p);
  return (hi + 0.05) / (lo + 0.05);
}

// Whether the @media and @supports a rule is in hold on a screen of w x h px (a browser with svh;
// h is also what svh is: the screen as the browser leaves it). Only width and height lay the hero
// out: a rule under any other condition (hover, reduced motion) is not counted.
function holds(at, { w, h }) {
  return at.every((a) => {
    if (a === '@supports (height: 1svh)') return true;
    const m = /^@media (.+)$/.exec(a);
    assert.ok(m, `an at-rule this test cannot read: ${a}`);
    return m[1].split(' and ').every((c) => {
      const f = /^\((min|max)-(width|height): (\d+)px\)$/.exec(c.trim());
      if (!f) return false;
      const v = f[2] === 'width' ? w : h;
      return f[1] === 'min' ? v >= Number(f[3]) : v <= Number(f[3]);
    });
  });
}

// What a property of a selector is on a screen (the last declaration of the rules that hold), and
// the tokens of :root there
const valueAt = (sel, prop, size) => RULES.filter((r) => r.sel === sel && holds(r.at, size)).flatMap((r) => r.decls.filter(([p]) => p === prop).map(([, v]) => v)).at(-1);
const tokensAt = (size) => Object.fromEntries(RULES.filter((r) => r.sel === ':root' && holds(r.at, size)).flatMap((r) => r.decls));

// A length of site.css in px on a screen: px, %, vw, svh and plain numbers, var(), calc() (+ - * /),
// min(), max() and clamp(). at: {w, h, pct (what 100% is), tok (the tokens there)}
function lengthAt(expr, at) {
  let i = 0;
  const rest = () => expr.slice(i);
  function sum() {
    let v = product();
    for (let m; (m = /^ +([+-]) +/.exec(rest())); ) {
      i += m[0].length;
      v += m[1] === '+' ? product() : -product();
    }
    return v;
  }
  function product() {
    let v = term();
    for (let m; (m = /^ *([*/]) */.exec(rest())); ) {
      i += m[0].length;
      v = m[1] === '*' ? v * term() : v / term();
    }
    return v;
  }
  function term() {
    const num = /^(-?\d*\.?\d+)(px|%|vw|svh)?/.exec(rest());
    if (num) {
      i += num[0].length;
      return Number(num[1]) * { px: 1, '%': at.pct / 100, vw: at.w / 100, svh: at.h / 100 }[num[2] ?? 'px'];
    }
    const fn = /^(calc|min|max|clamp|var)\(/.exec(rest());
    assert.ok(fn, `${expr}: cannot read "${rest()}"`);
    i += fn[0].length;
    if (fn[1] === 'var') {
      const name = /^--[a-z0-9-]+\)/.exec(rest())?.[0].slice(0, -1);
      assert.ok(name && at.tok[name], `${expr}: a token that is not set (or with a fallback) at ${i}`);
      i += name.length + 1;
      return lengthAt(at.tok[name], at);
    }
    const args = [sum()];
    for (let m; (m = /^, */.exec(rest())); ) {
      i += m[0].length;
      args.push(sum());
    }
    assert.equal(expr[i], ')', `${expr}: ")" expected at ${i}`);
    i += 1;
    if (fn[1] === 'calc') return args[0];
    if (fn[1] === 'min') return Math.min(...args);
    if (fn[1] === 'max') return Math.max(...args);
    return Math.max(args[0], Math.min(args[1], args[2]));
  }
  const v = sum();
  assert.equal(i, expr.length, `${expr}: not read past ${i}`);
  return v;
}

// the parts of a CSS function's arguments split at its own commas: "a, f(b, c), d" -> 3 parts
function topLevel(args) {
  const parts = [''];
  let depth = 0;
  for (const ch of args) {
    if (ch === ',' && !depth) parts.push('');
    else {
      depth += ch === '(' ? 1 : ch === ')' ? -1 : 0;
      parts[parts.length - 1] += ch;
    }
  }
  return parts.map((x) => x.trim());
}

// every link of a page: its own classes and those of the elements it is in
function links(html) {
  const VOID = new Set(['area', 'base', 'br', 'col', 'embed', 'hr', 'img', 'input', 'link', 'meta', 'source', 'track', 'wbr']);
  const open = [];
  const out = [];
  for (const [tag, close, name, attrs] of html.matchAll(/<(\/?)([a-zA-Z][a-zA-Z0-9-]*)([^>]*)>/g)) {
    if (close) {
      const i = open.findLastIndex((e) => e.name === name);
      if (i >= 0) open.length = i;
      continue;
    }
    const cls = (/\sclass="([^"]*)"/.exec(attrs)?.[1] ?? '').split(' ').filter(Boolean);
    if (name === 'a') out.push({ tag, cls, inside: open.flatMap((e) => e.cls) });
    if (!VOID.has(name) && !attrs.endsWith('/')) open.push({ name, cls });
  }
  return out;
}

describe('the page of a build', () => {
  test('its name, version, size, date, SHA-256 and file, with the download a relative link', () => {
    const big = m({ size: 78635212, psize: 20 * 1024 * 1024, version: '1.14.0' });
    const html = renderPage(big);
    const b = big.cur;
    assert.match(html, /<h1 id="top-h">WOLF ARENA<\/h1>/);
    assert.match(html, /FOR ANDROID · VERSION 1\.14\.0/);
    assert.match(html, /<dt>VERSION<\/dt><dd>1\.14\.0<\/dd>/);
    assert.match(html, /<dt>SIZE<\/dt><dd>78\.6 MB<\/dd>/);
    assert.match(html, /<dt>RELEASED<\/dt><dd>5 Dec 2026<\/dd>/);
    assert.match(html, new RegExp(`<dt>FILE</dt><dd>${b.name.replace(/\./g, '\\.')}</dd>`));
    assert.ok(html.includes(`<code class="sha">${b.sha256.match(/.{8}/g).join('<wbr>')}</code>`), 'the SHA-256 whole, in groups of 8');
    assert.match(html, /<dt>NEEDS<\/dt><dd>Android 7\.0 or newer<\/dd>/);
    const links = [...html.matchAll(/<a class="btn[^"]*" href="([^"]+)" download aria-label="([^"]+)"/g)];
    assert.equal(links.length, 3, 'the top bar, the hero, the build card');
    for (const [, href, label] of links) {
      assert.equal(href, 'WolfArena-1.14.0.apk');
      assert.equal(label, 'Download Wolf Arena 1.14.0 for Android, 78.6 MB');
    }
    assert.match(html, /<b>DOWNLOAD<\/b><small>1\.14\.0 · 78\.6 MB · APK<\/small>/);
  });

  test('sizes as Android shows them, the date in India', () => {
    assert.equal(sizeText(78635212), '78.6 MB');
    assert.equal(sizeText(1_000_000), '1.0 MB');
    assert.equal(sizeText(999_999), '1000 KB');
    assert.equal(sizeText(2500), '3 KB');
    assert.equal(sizeText(12), '1 KB');
    assert.equal(dateText(Date.UTC(2026, 11, 5, 18, 29)), '5 Dec 2026');
    assert.equal(dateText(Date.UTC(2026, 11, 5, 18, 30)), '6 Dec 2026');
    assert.equal(dateText(Date.UTC(2027, 0, 1, 0, 0)), '1 Jan 2027');
  });

  test("WHAT'S NEW lists the build's notes, escaped; no notes, no section", () => {
    const html = renderPage(m({ notes: ['Smoother aim', '<script>alert(1)</script> & "quotes"'] }));
    assert.match(html, /WHAT&#39;S NEW IN 1\.14\.0/);
    assert.ok(html.includes('<li>Smoother aim</li>'));
    assert.ok(html.includes('<li>&lt;script&gt;alert(1)&lt;/script&gt; &amp; &quot;quotes&quot;</li>'));
    assert.doesNotMatch(html, /<script/i);
    assert.doesNotMatch(renderPage(m({ notes: [] })), /WHAT&#39;S NEW|id="new"/);
  });

  test('a build without a version or date: no empty labels', () => {
    const x = m({ name: 'WolfArena.apk' });
    x.cur.version = '';
    x.cur.date = 0;
    const html = renderPage(x);
    assert.doesNotMatch(html, /VERSION|RELEASED|undefined|null|NaN/);
    assert.match(html, /aria-label="Download Wolf Arena for Android, 3 KB"/);
    assert.match(html, /FOR ANDROID<\/p>/);
  });

  test('the short facts of the build card: 4, 3 (no date: a build of the first pack.sh) or 2, the grid told when fewer than 4', () => {
    const dl = (html) => /<dl class="([^"]+)">([\s\S]*?)<\/dl>/.exec(html);
    const dts = (html) => [...dl(html)[2].matchAll(/<div( class="wide")?><dt>([^<]+)<\/dt>/g)].map((x) => (x[1] ? `${x[2]}*` : x[2]));
    const full = renderPage(m({ version: '1.14.0' }));
    assert.equal(dl(full)[1], 'facts');
    assert.deepEqual(dts(full), ['VERSION', 'RELEASED', 'SIZE', 'NEEDS', 'FILE*', 'SHA-256*', 'SIGNING CERTIFICATE SHA-256*']);
    const first = { cur: buildOf({ ...makeBuild().entry, name: 'WolfArena-1.13.0-trial.apk', version: undefined, date: undefined, notes: undefined }), prev: null };
    const html3 = renderPage(first);
    assert.equal(dl(html3)[1], 'facts facts-3');
    assert.deepEqual(dts(html3), ['VERSION', 'SIZE', 'NEEDS', 'FILE*', 'SHA-256*', 'SIGNING CERTIFICATE SHA-256*']);
    assert.match(html3, /<dd>1\.13\.0<\/dd>/);
    const bare = m({ name: 'WolfArena.apk' });
    bare.cur.version = '';
    bare.cur.date = 0;
    assert.equal(dl(renderPage(bare))[1], 'facts facts-2');
    const css = readFileSync(new URL('site.css', SITE), 'utf8');
    for (const rule of ['.facts-3 > div:nth-child(3)', '.facts-3 {', '.facts-2 {']) assert.ok(css.includes(rule), `site.css: ${rule}`);
  });

  test('nothing published, or the manifest unreadable: a clear word and no download link', () => {
    for (const [html, word] of [[renderPage(null), 'NEW BUILD ON THE WAY'], [renderPage(null, { down: true }), 'BACK IN A MOMENT']]) {
      assert.ok(html.includes(word), word);
      assert.doesNotMatch(html, /\.apk|download aria-label|class="btn/);
      assert.doesNotMatch(html, /undefined|null|NaN/);
      assert.match(html, /<h1 id="top-h">WOLF ARENA<\/h1>/);
      assert.match(html, /INSTALL IN FOUR STEPS/, 'the steps stay');
    }
  });

  test("the release signing certificate's SHA-256, next to the file's: whole, in groups of 8, from the Worker's own code, never from the manifest", async () => {
    assert.match(SIGNING_CERT_SHA256, /^[0-9a-f]{64}$/, 'a SHA-256 in lowercase hex, as apksigner prints it');
    const groups = (hex) => hex.match(/.{8}/g).join('<wbr>');
    const big = m({ version: '1.14.0' });
    const html = renderPage(big);
    const fileRow = `<div class="wide"><dt>SHA-256</dt><dd><code class="sha">${groups(big.cur.sha256)}</code></dd></div>`;
    const certRow = `<div class="wide"><dt>SIGNING CERTIFICATE SHA-256</dt><dd><code class="sha">${groups(SIGNING_CERT_SHA256)}</code></dd></div>`;
    assert.ok(html.includes(fileRow + certRow + '</dl>'), "the certificate's row right after the file's, the last of the card's facts");
    assert.equal(html.split(groups(SIGNING_CERT_SHA256)).length, 2, 'shown once, in the build card');
    assert.ok(html.indexOf('id="build"') < html.indexOf(certRow), 'in THIS BUILD');
    // another build, or a manifest that names a certificate of its own: the same one shown
    const other = buildOf({ ...makeBuild({ version: '1.14.1' }).entry, cert: 'f'.repeat(64), signer: '0'.repeat(64) });
    const html2 = renderPage({ cur: other, prev: null });
    assert.ok(html2.includes(certRow), 'the same certificate for every build');
    assert.doesNotMatch(html2, /f{64}|f{8}<wbr>f{8}|0{8}<wbr>0{8}/, "nothing of the manifest's own");
    // nothing to download: no certificate either (nothing to check it against)
    for (const none of [renderPage(null), renderPage(null, { down: true })]) {
      assert.doesNotMatch(none, /SIGNING CERTIFICATE/);
      assert.ok(!none.includes(groups(SIGNING_CERT_SHA256)) && !none.includes(SIGNING_CERT_SHA256));
    }
    // through the Worker: the page under the token has it; the bare 404 of every other path does not
    const env = dlEnv();
    await publish(env, makeBuild());
    const pageAnswer = await get(env, BASE);
    assert.equal(pageAnswer.status, 200);
    assert.ok(pageAnswer.text.includes(certRow));
    for (const path of ['/', `/${SIGNING_CERT_SHA256}/`, '/s/site.css', '/WolfArena-1.14.0.apk']) {
      const bare = await get(env, ORIGIN + path);
      assert.deepEqual([bare.status, bare.text], [404, 'Not found\n'], `${path}: still the bare 404`);
    }
  });

  test('with no build, the steps and the Play Protect box never point at a DOWNLOAD button or a SHA-256 that are not there', () => {
    const step1 = (html) => /<li class="card"><span class="num" aria-hidden="true">1<\/span><h3>DOWNLOAD<\/h3><p>([^<]*)<\/p><\/li>/.exec(html)[1];
    for (const html of [renderPage(null), renderPage(null, { down: true })]) {
      assert.equal(step1(html), 'Nothing to download right now: see the notice at the top. When DOWNLOAD is back, tap it. If your browser asks whether to keep the file, tap Download anyway.');
      assert.doesNotMatch(html, /SHA-256/, 'no SHA-256 is shown, so none is named');
      assert.match(html, /tap More details, then Install anyway\.<\/p>/);
    }
    const html = renderPage(m());
    assert.equal(step1(html), 'Tap DOWNLOAD. If your browser asks whether to keep the file, tap Download anyway.');
    assert.match(html, /Install anyway\. The SHA-256 below lets you check that the file is ours\.<\/p>/);
    assert.ok(html.indexOf('The SHA-256 below') < html.indexOf('<code class="sha">'), 'and it is below');
  });

  test('every screenshot opens its 1200 px file full size (a plain link: no script), named by its description', () => {
    const html = renderPage(m());
    const links = [...html.matchAll(/<figure class="shot"><a class="shot-a" href="([^"]+)"><img src="([^"]+)"[^>]* alt="([^"]+)"[^>]*><svg class="shot-zoom" aria-hidden="true"><use href="#i-expand"\/><\/svg><\/a><figcaption>/g)];
    assert.equal(links.length, SHOTS.length);
    for (const [i, [, href, img, alt]] of links.entries()) {
      const [name, , desc] = SHOTS[i];
      assert.equal(href, page.src(`${name}.webp`), name);
      assert.equal(img, href, `${name}: the same 1200 px file the picture shows on a sharp screen`);
      assert.equal(alt, desc, `${name}: the link is named by the picture's description`);
    }
    assert.match(html, /<symbol id="i-expand"/);
    const css = ASSETS['site.css'][1];
    assert.match(css, /\.shot-a \{[^}]*cursor: zoom-in/);
  });
});

describe('private, plain and safe', () => {
  const html = renderPage(m({ notes: ['A line'] }));

  test('no script, no inline style or handler, no frame, form or plug-in', () => {
    assert.doesNotMatch(html, /<script|<iframe|<form|<object|<embed|<input|<button|javascript:/i);
    assert.doesNotMatch(html, /\sstyle=|\son[a-z]+=/i);
  });

  test('nothing from anywhere else: every address is the page\'s own (relative)', () => {
    const refs = [...html.matchAll(/\s(?:src|href|srcset|action|poster|data)="([^"]*)"/g)].flatMap((x) => x[1].split(',').map((s) => s.trim().split(/\s+/)[0]));
    assert.ok(refs.length > 20);
    for (const r of refs) {
      assert.match(r, /^(?:#[a-z-]+|privacy|terms|s\/[a-z0-9.-]+\?v=[0-9a-f]{10}|WolfArena[A-Za-z0-9_.-]*\.apk)$/, r);
    }
    const css = ASSETS['site.css'][1];
    assert.doesNotMatch(css, /@import|https?:|\/\/[a-z]/i);
    for (const u of css.matchAll(/url\(([^)]*)\)/g)) assert.match(u[1], /^"[a-z0-9.-]+\?v=[0-9a-f]{10}"$/, u[1]);
    // the only absolute URL is the SVG namespace (a name, never fetched)
    assert.deepEqual([...html.matchAll(/https?:\/\/[^"' )]+/g)].map((x) => x[0]), ['http://www.w3.org/2000/svg']);
  });

  test('kept out of search engines; no share tags, no canonical link, no manifest; referrer off', () => {
    assert.match(html, /<meta name="robots" content="noindex, nofollow, noarchive, nosnippet, noimageindex">/);
    assert.match(html, /<meta name="referrer" content="no-referrer">/);
    assert.doesNotMatch(html, /og:|twitter:|fb:|property=|rel="canonical"|rel="manifest"|rel="alternate"|application\/ld\+json/i);
  });

  test('no word about money anywhere a person reads, in any state of the page', () => {
    for (const h of [html, renderPage(null), renderPage(null, { down: true }), renderPage(m({ notes: ['Coins x2', 'Smoother aim'] }))]) {
      const w = words(h);
      assert.doesNotMatch(w, MONEY_RE, (w.match(MONEY_RE) || [''])[0]);
    }
    assert.doesNotMatch(words(renderPage(m({ notes: ['Coins x2', 'Smoother aim'] }))), /Coins/);
  });

  test("this game's own money words, in a manifest written by hand (pack.sh refuses them), never reach the page", async () => {
    const MONEY_NOTES = [
      'Your WINNING balance shows in the lobby', 'Lower entry fee for custom rooms', 'Entry fees are refunded when a room closes',
      'Your winnings show in the lobby', 'Refunds arrive faster', 'Buy packs straight from the lobby', 'Cashback on your first purchase',
      'Lower prices in the shop', 'Top-up packs in the store', 'Tournament pots are bigger',
    ];
    const env = dlEnv();
    const b = makeBuild({ notes: [...MONEY_NOTES, 'Smoother aim'] });
    await publish(env, b);
    // a version with a money word: the page shows the x.y.z of the name instead
    await env.KV.put('m', JSON.stringify({ ...b.entry, version: '1.14.0-cash', prev: null }));
    const page = await get(env, BASE);
    const w = words(page.text);
    assert.doesNotMatch(w, MONEY_RE, (w.match(MONEY_RE) || [''])[0]);
    for (const line of MONEY_NOTES) assert.equal(page.text.includes(line), false, line);
    assert.match(page.text, /<ul class="notes"><li>Smoother aim<\/li><\/ul>/);
    assert.match(page.text, /VERSION 1\.14\.0</);
    assert.doesNotMatch(page.text, /cash/i);
    // a name with one: no build to offer (the page says one is on the way, the name is 404)
    for (const name of ['WolfArena-1.14.0-cash.apk', 'WolfArena_paid.apk', 'WolfArenaCoins.apk']) {
      await env.KV.put('m', JSON.stringify({ ...b.entry, name, version: '1.14.0', prev: null }));
      const p = await get(env, BASE);
      assert.match(p.text, /NEW BUILD ON THE WAY/, name);
      assert.equal(p.text.includes(name), false, name);
      assert.equal((await get(env, BASE + name)).status, 404, name);
    }
  });

  test('a person can find their way: one h1, headings in order, every picture described, the landmarks', () => {
    assert.equal(html.match(/<h1[\s>]/g).length, 1);
    assert.match(html, /<html lang="en">/);
    for (const img of html.match(/<img [^>]*>/g)) {
      assert.match(img, /\salt="[^"]*"/, img);
      assert.match(img, /\swidth="\d+" height="\d+"/, img);
    }
    for (const [name, caption, alt] of SHOTS) {
      assert.ok(html.includes(`<figcaption>${caption}</figcaption>`), caption);
      assert.ok(html.includes(`alt="${alt}"`), name);
      assert.doesNotMatch(alt, MONEY_RE, name);
    }
    assert.ok(SHOTS.length >= 4 && SHOTS.length <= 6);
    assert.match(html, /<main id="main">/);
    assert.match(html, /<a class="skip" href="#main">/);
    for (const id of ['game', 'shots', 'install', 'build']) assert.match(html, new RegExp(`id="${id}"`), id);
    for (const [, target] of html.matchAll(/href="#([a-z-]+)"/g)) assert.match(html, new RegExp(`id="${target}"`), target);
  });

  test('the install steps say what Android asks (Allow from this source; Unknown sources on Android 7), what Play Protect may do, and that installing over keeps everything', () => {
    const w = words(html);
    assert.match(w, /Tap Settings, turn on Allow from this source, then go back\./);
    assert.match(w, /On Android 7 the switch is called Unknown sources\./);
    assert.match(w, /Play Protect may warn you or offer a scan, because the game is not from the Play Store\./);
    assert.match(w, /tap More details, then Install anyway/);
    assert.match(w, /do not uninstall it first/);
    assert.match(w, /Your profile, outfits, friends and settings all stay/);
    assert.match(w, /Android 7\.0 or newer/);
  });

  test('no money word anywhere in the page, in any state: not in its text, attributes, head or tags; and the style sheet adds no text', () => {
    for (const [state, html] of states()) {
      const hit = MONEY_RE.exec(html);
      assert.equal(hit, null, hit && `${state}: "${hit[0]}" in ...${html.slice(Math.max(0, hit.index - 40), hit.index + 40)}...`);
    }
    const css = ASSETS['site.css'][1];
    for (const [, value] of css.matchAll(/(?<![\w-])content:\s*([^;]*);/g)) assert.equal(value.trim(), '""', `site.css writes text onto the page: content: ${value}`);
  });

  test('the token is never in the page, and nothing on it depends on who asks', async () => {
    const env = dlEnv();
    await publish(env, makeBuild());
    const a = await get(env, BASE, { headers: { 'user-agent': 'A', 'accept-language': 'hi' } });
    const b = await get(env, BASE, { headers: { 'user-agent': 'B', cookie: 'x=1' } });
    assert.equal(a.text.includes(TOKEN), false);
    assert.equal(a.text, b.text);
  });
});

describe('what the page says of the game holds in the game', () => {
  const w = words(renderPage(m()));

  test('its rules: first to five rounds (Game.ROUNDS_TO_WIN), a gun pick every two rounds (RoundRules.PICK_ROUNDS)', () => {
    assert.match(w, /first to five rounds/);
    assert.match(gameFile('autoload/game.gd'), /\nconst ROUNDS_TO_WIN := 5\b/);
    assert.match(w, /Every two rounds, one side picks the gun you both use\. The pick takes turns\./);
    assert.match(gameFile('scripts/round_rules.gd'), /\nconst PICK_ROUNDS := 2\b/);
  });

  test('its own names, written as the game writes them', () => {
    const game = ['scripts/lobby.gd', 'scripts/how_to_play.gd', 'scripts/login.gd', 'scripts/hud.gd'].map(gameFile).join('\n');
    for (const name of ['LONE WOLF', 'TRAINING GROUND', 'DUEL', 'DUO', 'SQUAD', 'SHIELD WALL', 'FRAG', 'MEDKIT', 'SAFE ZONE', 'PLAY WITHOUT INTERNET', 'WARDROBE', 'NAME CARD', 'VICTORY!']) {
      assert.ok(w.includes(name), `the page says ${name}`);
      assert.ok(game.includes(name), `the game says ${name}`);
    }
  });

  test('nothing that goes out of date as the game changes: no gun or outfit by name, no count of them', () => {
    const names = [
      ...[...gameFile('scripts/weapons.gd').matchAll(/"name": "([^"]+)"/g)].map((x) => x[1]),
      ...[.../const BUNDLE_INFO := \[([\s\S]*?)\n\]/.exec(gameFile('scripts/character_model.gd'))[1].matchAll(/"name": "([^"]+)"/g)].map((x) => x[1]),
    ];
    assert.ok(names.length > 10, `${names.length} names read from the game`);
    for (const name of names) {
      assert.doesNotMatch(w, new RegExp(`(?<![A-Za-z0-9])${name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(?![A-Za-z0-9])`, 'i'), name);
    }
    assert.doesNotMatch(w, /\b(?:\d+|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|twenty)\s+(?:guns?|weapons?|outfits?|maps?|arenas?)\b/i);
  });
});

describe('TERMS AND PRIVACY', () => {
  test("in every state of the page: a private build for your own use, not to be shared, as it is, the game's own Terms in the game, and all the site keeps", () => {
    for (const [state, html] of states()) {
      const w = words(html);
      assert.match(html, /<section class="sec" id="legal" aria-labelledby="legal-h">/, state);
      assert.match(html, /<h2 id="legal-h">TERMS AND PRIVACY<\/h2>/, state);
      for (const line of [...page.TERMS, ...page.PRIVACY]) assert.ok(w.includes(line), `${state}: ${line}`);
      assert.match(w, /a private test build of Wolf Arena, for your own use\./, state);
      assert.match(w, /do not share this link or the file\./, state);
      assert.match(w, /The game comes as it is/, state);
      assert.match(w, /the game's own Terms of Use and Privacy Notice apply\. Find them in the game under SETTINGS > ACCOUNT\./, state);
      assert.match(w, /how many times each build was downloaded, per day/, state);
      assert.match(w, /Nothing about who downloads it: no cookies, no device details\./, state);
      assert.match(w, /Like any website, it sees your IP address while it sends you the page or the file, and does not keep it\./, state);
      assert.match(w, /No ads, no trackers, and nothing loaded from other sites/, state);
      assert.match(w, /Only people with the link can open it/, state);
      // the footer leads to both
      assert.match(html, /<nav class="foot-nav" aria-label="The small print"><a href="#terms">Terms<\/a><a href="#privacy">Privacy<\/a><\/nav>/, state);
      assert.match(html, /<div class="card" id="terms"><h3>TERMS<\/h3>/, state);
      assert.match(html, /<div class="card" id="privacy"><h3>PRIVACY<\/h3>/, state);
    }
  });

  test("true to the game: its Terms of Use and Privacy Notice are under SETTINGS > ACCOUNT, and they too say the game is as is", () => {
    const panel = gameFile('scripts/settings_panel.gd');
    const tabs = [.../const TABS := \[([\s\S]*?)\]/.exec(panel)[1].matchAll(/"([^"]+)"/g)].map((x) => x[1]);
    const i = tabs.indexOf('ACCOUNT');
    assert.ok(i >= 0, 'SETTINGS has an ACCOUNT page');
    assert.match(panel, new RegExp(`const MENU := .*\\["ACCOUNT", \\[${i}\\]\\]`), 'with a tab of its own in the column');
    assert.match(panel, new RegExp(`\\n\\t\\t${i}:\\n\\t\\t\\tSettingsAccount\\.build\\(self\\)`), 'built by settings_account.gd');
    const account = gameFile('scripts/settings_account.gd');
    assert.match(account, /link\("Terms of Use", "TermsLink"/);
    assert.match(account, /link\("Privacy Notice", "PrivacyLink"/);
    assert.match(gameFile('scripts/login.gd'), /\["As is", "The game is provided as is/);
    // and says of its relay what this site says of itself: it sees the IP address, and keeps none
    assert.match(gameFile('scripts/login.gd'), /your phone's internet \(IP\) address while it is connected; it does not store it\./);
  });

  test("what PRIVACY says is all the site does: its code never reads who asks (no IP address, user agent, cookie or language)", () => {
    const code = readdirSync(new URL('../src/', import.meta.url)).filter((f) => f.endsWith('.js') && f !== 'assets.js');
    assert.ok(code.length >= 5, code.join());
    for (const f of code) {
      const js = readFileSync(new URL(`../src/${f}`, import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\/|\/\/.*$/gm, ''); // the code, not its comments
      assert.doesNotMatch(js, /['"`](?:cf-connecting-ip|x-forwarded-for|forwarded|x-real-ip|true-client-ip|cf-ipcountry|user-agent|cookie|accept-language)['"`]|\.cf\b/i, f);
    }
  });
});

describe('the public release: a build newer than every one of the old game', () => {
  const at = (version) => renderPage(m({ version, notes: ['Smoother aim'] }));
  const unity = (path) => gameFile(`Unity/${path}`);

  test('the version says which of the two it is; a version with a tag is a test whatever its number', () => {
    for (const v of ['1.14.2', '1.15.0', '1.100.0', '2.0.0', '10.0.0']) assert.equal(page.isPublic(v), true, v);
    for (const v of ['1.14.1', '1.14.0', '1.9.9', '0.99.99', '1.15.0-trial', '2.0.0-rc.1', '1.14.1-unity.1', '', '2', '2.0', 'x']) assert.equal(page.isPublic(v), false, v);
    // the old game's last release, as the new game's own list has it
    const old = [.../GodotReleases =\s*\{([^}]*)\}/.exec(unity('Assets/WolfArena/Scripts/Core/BuildInfo.cs'))[1].matchAll(/"([\d.]+)", (\d+)/g)];
    assert.ok(old.length > 10);
    assert.equal(old.reduce((a, b) => (Number(b[2]) > Number(a[2]) ? b : a))[1], page.LAST_PRIVATE);
    assert.ok(gameFile('server/README.txt').replace(/\s+/g, ' ').includes(`With a plain version above ${page.LAST_PRIVATE}, the old game's last one, the page is the public release's`));
  });

  test('it says that the game comes as it is and where to tell us, and nothing of a private test', () => {
    const w = words(at('2.0.0'));
    for (const line of [...page.TERMS_PUBLIC, ...page.PRIVACY]) assert.ok(w.includes(line), line);
    assert.ok(w.includes('The game comes as it is: a new game can have bugs. Tell us in the game: SETTINGS > ACCOUNT > SUPPORT.'));
    assert.match(w, /the game's own Terms of Use and Privacy Notice apply\. Find them in the game under SETTINGS > ACCOUNT\./);
    assert.doesNotMatch(at('2.0.0'), /private|\btest\b|\btrial\b|not share|your own use/i);
    assert.match(w, /Play Protect may warn you or offer a scan, because the game is not from the Play Store\./);
    assert.match(w, /tap More details, then Install anyway/);
    assert.equal(MONEY_RE.exec(at('2.0.0')), null);
    // the private test keeps its words, letter by letter
    const test = words(at('1.14.1'));
    for (const line of page.TERMS) assert.ok(test.includes(line), line);
    assert.ok(!test.includes('a new game can have bugs'));
    assert.match(test, /That is normal for a test build\./);
  });

  test('it says only what the new game has: the Android it needs, and nothing of playing without internet, which it hides', () => {
    const w = words(at('2.0.0'));
    const api = Number(/AndroidMinSdkVersion: (\d+)/.exec(unity('ProjectSettings/ProjectSettings.asset'))[1]);
    const needs = { 24: '7.0', 25: '7.1', 26: '8.0' }[api];
    assert.equal(w.match(/Android \d+\.\d+ or newer/g).join(), `Android ${needs} or newer,Android ${needs} or newer`);
    assert.match(unity('Assets/WolfArena/Scripts/UI/Screens/Lobby/LobbyRules.cs'), /bool LAN_SHOWN = false;/);
    assert.doesNotMatch(w, /internet[.!]|without internet|no internet|same Wi.Fi/i);
    assert.match(w, /Take on real players 1 vs 1, or team up with your friends\./);
    // the names on it are the new game's too
    const dir = new URL('Unity/Assets/WolfArena/Scripts/', GAME);
    const says = readdirSync(dir, { recursive: true }).filter((f) => f.endsWith('.cs'))
      .flatMap((f) => [...readFileSync(new URL(f, dir), 'utf8').matchAll(/"([^"\n]*)"/g)].map((x) => x[1])).join('\n');
    for (const name of ['LONE WOLF', 'TRAINING GROUND', 'DUEL', 'DUO', 'SQUAD', 'SHIELD WALL', 'FRAG', 'MEDKIT', 'THE FLOOD', 'WARDROBE', 'NAME CARD', 'VICTORY!']) {
      assert.ok(w.includes(name) && says.includes(name), name);
    }
    // (its zone is the water: the old game's word for it is on the old game's page alone)
    assert.doesNotMatch(w, /SAFE ZONE/i);
    assert.match(words(at('1.14.1')), /while the SAFE ZONE closes in/);
    // the old game's page is as it was
    assert.match(words(at('1.14.1')), /PLAY WITHOUT INTERNET[^]*Android 7\.0 or newer/);
  });
});

describe("the page's files", () => {
  test('src/assets.js is what tools/site_assets.mjs makes from site/ (run it after changing a file there)', () => {
    assert.equal(readFileSync(new URL('../src/assets.js', import.meta.url), 'utf8'), assetsModule());
  });

  test('every file of site/ is used by the page or its style sheet, and every one it names is there', () => {
    const html = renderPage(m({ notes: ['x'] }));
    const css = ASSETS['site.css'][1];
    const named = new Set([...`${html} ${css}`.matchAll(/(?:s\/|")([a-z0-9.-]+\.(?:webp|png|woff2|css))\?v=([0-9a-f]{10})/g)].map((x) => {
      assert.equal(ASSETS[x[1]]?.[2], x[2], `${x[1]}: its hash`);
      return x[1];
    }));
    assert.deepEqual([...named].sort(), readdirSync(SITE).filter((f) => !f.startsWith('.')).sort());
  });

  test('light: the page and everything it loads well under 1.5 MB, on a phone and on a desktop', () => {
    const html = renderPage(m({ notes: ['x'] }));
    const common = Buffer.byteLength(html) + ['site.css', 'bebas.woff2', 'rajdhani-700.woff2', 'emblem.webp', 'icon.png'].map(bytes).reduce((a, b) => a + b);
    const shots = (suffix) => SHOTS.map(([n]) => bytes(`${n}${suffix}.webp`)).reduce((a, b) => a + b);
    const phone = common + bytes('hero-m.webp') + shots(''); // the sharpest phones take the 1200 px ones
    const desk = common + bytes('hero.webp') + shots('-m'); // a desktop: 640 px, or 960 on a sharp screen
    const all = readdirSync(SITE).map((f) => readFileSync(new URL(f, SITE)).length).reduce((a, b) => a + b);
    assert.ok(phone < 700_000, `phone ${phone}`);
    assert.ok(desk < 700_000, `desktop ${desk}`);
    assert.ok(all + Buffer.byteLength(html) < 1_000_000, `every file there is ${all}`);
    for (const [n] of SHOTS) {
      assert.ok(bytes(`${n}.webp`) < 160_000 && bytes(`${n}-m.webp`) < 110_000 && bytes(`${n}-s.webp`) < 60_000, n);
    }
  });

  test("the first view is light for a slow phone (the owner's ~300 KB): the page, its style sheet, both fonts, the hero and the emblem", () => {
    const html = renderPage(m({ version: '1.14.0', notes: ['A line of what is new', 'Another line'] }));
    const first = Buffer.byteLength(html) + ['site.css', 'bebas.woff2', 'rajdhani-700.woff2', 'emblem.webp', 'icon.png'].map(bytes).reduce((a, b) => a + b);
    assert.ok(first + bytes('hero-m.webp') < 300_000, `phone ${first + bytes('hero-m.webp')}`);
    assert.ok(first + bytes('hero.webp') < 300_000, `desktop ${first + bytes('hero.webp')}`);
  });

  test("a phone on a slow link loads every screenshot with the page, and its first visit still stays under the owner's ~300 KB", () => {
    // How near is "near" for a lazy picture is Chrome's choice: 1250 px ahead on a fast link, 2500
    // on one it rates 3g (DevTools' Slow 4G), and the strip starts about 1,400 to 1,600 px below a
    // phone's first screen. So there all six come at once, in the size a 1080p phone takes (960 px,
    // SHOT_SIZES). The page and its style sheet as Cloudflare sends them, compressed (gzip here;
    // a browser's brotli is smaller still); the pictures and fonts as they are.
    const html = renderPage(m({ version: '1.14.0', notes: ['A line of what is new', 'Another line'] }));
    const text = gzipSync(html).length + gzipSync(ASSETS['site.css'][1]).length;
    const files = ['bebas.woff2', 'rajdhani-700.woff2', 'emblem.webp', 'icon.png', 'hero-m.webp', ...SHOTS.map(([n]) => `${n}-m.webp`)];
    const all = text + files.map(bytes).reduce((a, b) => a + b);
    assert.ok(all < 300_000, `a phone's first visit on a slow link: ${all} bytes`);
  });

  test('the first view never waits and the screenshots do (lazy: fetched when the page is near them), the hero comes first, both fonts are preloaded', () => {
    const html = renderPage(m());
    const gallery = /<ul class="gallery"[\s\S]*?<\/ul>/.exec(html)[0];
    const shots = gallery.match(/<img [^>]*>/g);
    assert.equal(shots.length, SHOTS.length);
    for (const img of shots) assert.match(img, / loading="lazy" decoding="async">$/, img);
    // the pictures of the first view (the top bar's and the hero's emblem, the hero) never wait
    const top = html.slice(0, html.indexOf('<section class="sec"'));
    for (const img of top.match(/<img [^>]*>/g)) assert.doesNotMatch(img, /loading="lazy"/, img);
    assert.deepEqual(html.match(/fetchpriority="high"/g), ['fetchpriority="high"'], 'the hero only');
    assert.match(html, /<img src="s\/hero\.webp\?v=[0-9a-f]{10}" [^>]*fetchpriority="high">/);
    for (const f of ['bebas.woff2', 'rajdhani-700.woff2']) {
      assert.ok(html.includes(`<link rel="preload" href="${page.src(f)}" as="font" type="font/woff2" crossorigin>`), f);
    }
  });

  test("every picture is offered in the sizes the page says: each srcset width and each width x height is the file's own", () => {
    const html = renderPage(m());
    for (const [name] of SHOTS) {
      const set = new RegExp(`srcset="s/${name}-s\\.webp\\?v=\\w+ 640w, s/${name}-m\\.webp\\?v=\\w+ 960w, s/${name}\\.webp\\?v=\\w+ 1200w"`);
      assert.match(html, set, name);
      assert.deepEqual(webpSize(`${name}-s.webp`), [640, 295], name);
      assert.deepEqual(webpSize(`${name}-m.webp`), [960, 443], name);
      assert.deepEqual(webpSize(`${name}.webp`), [1200, 554], name);
    }
    assert.match(html, /<source media="\(max-width: 719px\)" srcset="s\/hero-m\.webp\?v=\w+" width="1080" height="1080">/);
    assert.deepEqual(webpSize('hero-m.webp'), [1080, 1080]);
    assert.match(html, /<img src="s\/hero\.webp\?v=\w+" alt="[^"]+" width="1920" height="1080"/);
    assert.deepEqual(webpSize('hero.webp'), [1920, 1080]);
    // the emblem: sharp at its largest place (92 px on a phone up to 3x, 120 px on a desktop up to 2x)
    const [ew] = webpSize('emblem.webp');
    assert.ok(ew >= 240 && ew <= 300, `emblem ${ew} px`);
  });

  test('the fonts are WOFF2, and the page names them and their licence (SIL OFL)', () => {
    for (const f of ['bebas.woff2', 'rajdhani-700.woff2']) {
      const b = readFileSync(new URL(f, SITE));
      assert.equal(b.subarray(0, 4).toString(), 'wOF2', f);
    }
    assert.match(renderPage(null), /Bebas Neue and Rajdhani, under the SIL Open Font License 1\.1/);
  });
});

describe('THE WEB LOOK (design/SERVER.txt): one design system, kept in site.css', () => {
  const outside = RULES.filter((r) => r.sel !== ':root');

  test('outside :root, every colour, font, font size, letter spacing, space and radius is a token', () => {
    const NAMED = /(?<![\w-])(?:white|black|red|green|blue|yellow|orange|purple|pink|gr[ae]y|silver|gold|cyan|aqua|magenta|navy|teal|maroon|olive|lime|transparent)(?![\w-])/i;
    const SPACE = /^(?:0|auto|var\(--(?:s-\d+|hero-lift)\)|calc\(-1 \* var\(--(?:s-\d+|hero-lift)\)\))$/;
    let n = 0;
    for (const r of outside) {
      for (const [p, v] of r.decls) {
        const at = `${r.sel} { ${p}: ${v} }`;
        const bare = v.replace(/var\(--[a-z0-9-]+\)/g, 'var()');
        assert.ok(!p.startsWith('--'), `a token set outside :root: ${at}`);
        assert.doesNotMatch(bare, /#[0-9a-f]{3,8}\b|\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\(/i, `a colour that is not a token: ${at}`);
        assert.doesNotMatch(bare, NAMED, `a colour by its name: ${at}`);
        if (p === 'font-family') assert.match(v, /^var\(--font-[a-z]+\)$/, at);
        if (p === 'font') assert.match(v, /^[1-9]00 var\(--fs-[a-z0-9]+\) \/ [\d.]+ var\(--font-[a-z]+\)$/, at);
        if (p === 'font-size') assert.match(v, /^var\(--fs-[a-z0-9]+\)$/, at);
        if (p === 'letter-spacing') assert.match(v, /^(?:var\(--track-[a-z]+\)|normal)$/, at);
        if (p === 'border-radius') assert.match(v, /^(?:var\(--r(?:-[a-z]+)?\)|50%)$/, at);
        if (/^(?:margin|padding|gap|row-gap|column-gap)(?:-|$)/.test(p)) {
          for (const part of v.match(/calc\((?:[^()]|\([^()]*\))*\)|\S+/g)) assert.match(part, SPACE, at);
        }
        n += 1;
      }
    }
    assert.ok(n > 300, `${n} declarations read: the reader of site.css missed some`);
  });

  test('every token used is set in :root, and every token set is used', () => {
    const set = new Set(RULES.filter((r) => r.sel === ':root').flatMap((r) => r.decls.map(([p]) => p)).filter((p) => p.startsWith('--')));
    const used = new Set(RULES.flatMap((r) => r.decls.flatMap(([, v]) => [...v.matchAll(/var\((--[a-z0-9-]+)/g)].map((x) => x[1]))));
    assert.ok(set.size > 60, `${set.size} tokens`);
    for (const t of used) assert.ok(set.has(t), `${t} is used but never set`);
    for (const t of set) assert.ok(used.has(t), `${t} is set but never used`);
  });

  test('WCAG AA from the tokens: every text colour on every surface 4.5:1 or more, the focus ring 3:1 or more', () => {
    const c = colour;
    const surfaces = {
      '--bg': c('--bg'),
      '--bg-2': c('--bg-2'),
      '--card': c('--card'),
      '--card-2': c('--card-2'),
      '--sunk on --card': over(c('--sunk'), c('--card')),
      '--sunk on --card-2': over(c('--sunk'), c('--card-2')),
      "--sunk on the build card's glowing corner": over(c('--sunk'), over(c('--ember-glow'), c('--card-2'))),
      '--ember-soft on --bg (a note)': over(c('--ember-soft'), c('--bg')),
      '--cyan-soft on --card (a step number)': over(c('--cyan-soft'), c('--card')),
      '--shade on --bg (no build to offer)': over(c('--shade'), c('--bg')),
      // over anything, the brightest: the hero's words on its picture, the top bar on the page
      '--scrim on white': over(c('--scrim'), [255, 255, 255, 1]),
    };
    for (const [name, s] of Object.entries(surfaces)) {
      for (const t of ['--text', '--text-2', '--text-3', '--cyan', '--cyan-hi', '--ember']) {
        const r = contrast(c(t), s);
        assert.ok(r >= 4.5, `${t} on ${name}: ${r.toFixed(2)}`);
      }
    }
    // the build card's glowing corner itself carries only its title and the label above it
    for (const t of ['--text', '--cyan']) assert.ok(contrast(c(t), over(c('--ember-glow'), c('--card-2'))) >= 4.5, t);
    // the title's gradient ends in --gold-hi (a large title: 3:1)
    assert.ok(contrast(c('--gold-hi'), surfaces['--scrim on white']) >= 3);
    // DOWNLOAD: its ink on every shade of its gold, and its small line
    for (const g of ['--gold-hi', '--gold', '--gold-lo']) {
      assert.ok(contrast(c('--gold-ink'), c(g)) >= 4.5, g);
      assert.ok(contrast(over(c('--gold-ink-2'), c(g)), c(g)) >= 4.5, `--gold-ink-2 on ${g}`);
    }
    // the focus ring, against what is next to it (WCAG 1.4.11)
    for (const s of ['--bg', '--bg-2', '--card', '--card-2']) assert.ok(contrast(c('--cyan'), c(s)) >= 3, s);
  });

  test("the hero's words read on any picture: where they lie on it, it is --scrim or darker", () => {
    const fades = RULES.filter((r) => r.sel === '.hero-art::after').map((r) => [r.at.join(' '), Object.fromEntries(r.decls).background]);
    assert.equal(fades.length, 2);
    // a phone: the words reach --hero-lift up into the picture; from there down it is --scrim, then the page
    assert.equal(fades[0][0], '');
    assert.match(fades[0][1], /var\(--scrim\) calc\(100% - var\(--hero-lift\)\), var\(--bg\) 100%\)$/);
    // a wide screen: --scrim or darker over the right half, and the words' column starts right of the middle
    assert.equal(fades[1][0], '@media (min-width: 960px)');
    assert.match(fades[1][1], /^linear-gradient\(270deg, var\(--deep\) 0%, var\(--scrim\) 50%,/);
    const grid = RULES.find((r) => r.sel === '.hero-in' && r.at.join() === '@media (min-width: 960px)');
    const [a, b] = /^minmax\(0, ([\d.]+)fr\) minmax\(0, ([\d.]+)fr\)$/.exec(Object.fromEntries(grid.decls)['grid-template-columns']).slice(1).map(Number);
    assert.ok(a / (a + b) >= 0.5, 'the words are in the right half');
    assert.equal(Object.fromEntries(RULES.find((r) => r.sel === '.hero-copy' && r.at.length).decls)['grid-column'], '2');
    // the fade reaches 1 px past the picture (on a wide screen the picture ends 1 px inside the
    // hero, which cuts what is past it): on a screen of 2.625 or 1.25 pixels to a px, the picture's
    // last row of pixels would otherwise show as a light line under it
    assert.equal(Object.fromEntries(RULES.find((r) => r.sel === '.hero-art::after' && !r.at.length).decls).inset, '0 0 -1px');
    assert.equal(Object.fromEntries(RULES.find((r) => r.sel === '.hero-art' && r.at.join() === '@media (min-width: 960px)').decls).inset, '0 0 1px');
  });

  test("the hero's fade is soft on every screen under 960 px, a phone held sideways too: never a hard line across the picture", () => {
    // The picture's height (.hero-art img), the tokens and the fade's stops as site.css gives them
    // on each screen, worked out here as the browser does. A stop placed above the one before it
    // is moved down to it, so a fade that would start below its end is a hard line; it never may,
    // and from clear to --scrim it takes at least --s-12 (48 px). (From 960 px the picture is
    // behind the words, faded from the side: the test above.)
    const SCREENS = [
      [320, 480], [320, 568], [360, 640], [360, 780], [390, 844], [412, 915], // phones
      [568, 320], [640, 360], [740, 360], [844, 390], [915, 412], [932, 430], // phones held sideways
      [720, 500], [800, 600], [959, 540], [768, 1024], [820, 1180], // small windows, tablets
    ];
    for (const [w, h] of SCREENS) {
      const size = { w, h };
      const tok = tokensAt(size);
      const picture = lengthAt(valueAt('.hero-art img', 'height', size), { w, h, pct: NaN, tok });
      const inset = valueAt('.hero-art::after', 'inset', size).split(' ');
      const box = picture - lengthAt(inset[0], { w, h, tok }) - lengthAt(inset[2], { w, h, tok });
      const fade = /^linear-gradient\(180deg, (.+)\)$/.exec(valueAt('.hero-art::after', 'background', size));
      assert.ok(fade, `${w}x${h}: the fade runs from top to bottom`);
      const stops = topLevel(fade[1]).map((s) => {
        const [colour, ...pos] = s.split(' ');
        return [colour, lengthAt(pos.join(' '), { w, h, pct: box, tok })];
      });
      const at = Object.fromEntries(stops);
      const where = `${w}x${h} (a picture of ${Math.round(picture)} px, the fade ${stops.map(([c, y]) => `${c} ${y.toFixed(1)}`).join(', ')})`;
      assert.deepEqual(stops.map(([c]) => c), ['var(--clear)', 'var(--scrim)', 'var(--bg)'], where);
      for (let k = 1; k < stops.length; k++) assert.ok(stops[k][1] >= stops[k - 1][1], `${where}: a stop above the one before it (a hard line)`);
      assert.ok(at['var(--scrim)'] - at['var(--clear)'] >= lengthAt('var(--s-12)', { w, h, tok }), `${where}: a fade shorter than --s-12`);
      assert.ok(Math.abs(at['var(--scrim)'] - (box - lengthAt('var(--hero-lift)', { w, h, tok }))) < 0.01, `${where}: --scrim where the words begin`);
    }
  });

  test("the browser's own bar has the page's colour: theme-color is --bg", () => {
    assert.match(renderPage(null), new RegExp(`<meta name="theme-color" content="${TOKENS['--bg']}">`));
  });

  test('the page and the style sheet name the same classes: no rule for nothing, no class without a rule', () => {
    const inCss = new Set(RULES.flatMap((r) => [...r.sel.matchAll(/\.([a-z][a-z0-9-]*)/g)].map((x) => x[1])));
    const inPage = new Set(states().flatMap(([, html]) => [...html.matchAll(/\sclass="([^"]*)"/g)].flatMap((x) => x[1].split(' '))));
    assert.deepEqual([...inPage].filter((x) => !inCss.has(x)), [], 'classes in the page that site.css does not style');
    assert.deepEqual([...inCss].filter((x) => !inPage.has(x)), [], 'rules in site.css for classes no page has');
  });

  test('every link is at least 44 px tall and wide (--tap): a button or text link by its min-height and min-width (the big DOWNLOAD by its width), a screenshot by its picture', () => {
    // (by what the style sheet says, not by its words: a short word in a narrow font can be under 44 px)
    const decls = (sel, prop) => RULES.filter((r) => r.sel.split(/,\s*/).includes(sel)).flatMap((r) => r.decls.filter(([p]) => p === prop).map(([, v]) => v));
    const tap = (v) => v === 'var(--tap)' || (/^\d+px$/.test(v) && parseInt(v, 10) >= 44);
    assert.equal(TOKENS['--tap'], '44px');
    let n = 0;
    for (const [state, html] of states()) {
      for (const l of links(html)) {
        n += 1;
        if (l.cls.includes('shot-a')) {
          // 84% of a 320 px screen wide at 1200:554: 124 px tall
          assert.match(html, /<a class="shot-a" [^>]*><img /);
          continue;
        }
        const ways = [...l.cls.map((x) => `.${x}`), ...l.inside.map((x) => `.${x} a`)];
        assert.ok(ways.some((sel) => decls(sel, 'min-height').some(tap)), `${state}: too small to tap: ${l.tag}`);
        assert.ok(ways.some((sel) => decls(sel, 'min-width').some(tap) || decls(sel, 'width').includes('100%')), `${state}: too narrow to tap: ${l.tag}`);
      }
    }
    assert.ok(n > 60, `${n} links`);
  });

  test('a link whose words are hidden on a narrow phone (the brand under 360 px: its emblem alone) is still 44 px wide there', () => {
    // (words hidden from the eye and kept for screen readers: a 1 px box clipped away)
    const hiding = RULES.filter((r) => r.decls.some(([p, v]) => p === 'clip-path' && v === 'inset(50%)'));
    assert.ok(hiding.length >= 1, 'the rule that hides the brand under 360 px was found');
    for (const r of hiding) {
      const link = /^(\.[a-z][a-z0-9-]*) [a-z]+$/.exec(r.sel)?.[1];
      assert.ok(link, `${r.sel}: words hidden in what?`);
      assert.match(renderPage(m()), new RegExp(`<a class="${link.slice(1)}"`), `${link} is a link`);
      // (on the widest screen the words are hidden on, a min-width of --tap holds for the link)
      const w = Number(/\(max-width: (\d+)px\)/.exec(r.at.join(' '))?.[1]);
      assert.ok(w, `${r.sel}: hidden under a width`);
      for (const size of [{ w, h: 640 }, { w: 320, h: 568 }]) assert.equal(valueAt(link, 'min-width', size), 'var(--tap)', `${link} at ${size.w} px`);
    }
  });

  test('hover only where there is a mouse; no motion for who asks for none; one focus ring, never taken away', () => {
    for (const r of RULES.filter((x) => x.sel.includes(':hover'))) assert.ok(r.at.includes('@media (hover: hover)'), `${r.sel}: a tap on a phone would leave it lit`);
    const calm = RULES.filter((r) => r.at.includes('@media (prefers-reduced-motion: reduce)'));
    const off = (sel, p, v) => calm.some((r) => r.sel === sel && r.decls.some(([q, w]) => q === p && w === v));
    for (const r of RULES.filter((x) => !x.at.length)) {
      for (const [p, v] of r.decls) {
        assert.ok(!/^animation/.test(p), `${r.sel}: an animation`);
        if (p === 'transition') assert.ok(off(r.sel, 'transition', 'none'), `${r.sel}: its transition stays with reduced motion`);
        if (p === 'scroll-behavior' && v === 'smooth') assert.ok(off(r.sel, 'scroll-behavior', 'auto'), `${r.sel}: smooth scrolling stays`);
      }
    }
    const ring = RULES.find((r) => r.sel === ':focus-visible' && !r.at.length);
    assert.equal(Object.fromEntries(ring.decls).outline, '3px solid var(--cyan)');
    for (const r of RULES) for (const [p, v] of r.decls) if (p === 'outline') assert.doesNotMatch(v, /^(?:none|0)$/, `${r.sel} takes the focus ring away`);
  });
});
