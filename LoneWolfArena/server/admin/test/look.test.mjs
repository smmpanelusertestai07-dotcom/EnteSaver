// THE WEB LOOK of the admin panel (design/SERVER.txt WEB LOOK): the download site's design system,
// kept in admin/ui/panel.css. The site's tokens with the site's values (dl/site/site.css), only
// the panel's state colours and frame sizes added; outside :root only tokens; WCAG AA from the
// tokens; the game's two fonts, the site's own files, served by the panel itself; the emblem's
// colours in the mark; hover only for a mouse, no motion for who asks for none, one focus ring.
import { describe, test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { CSP } from '../src/http.js';
import { SECRET, adminEnv, fetchAdmin, ORIGIN } from './helpers.mjs';

const UI = new URL('../ui/', import.meta.url);
const SITE = new URL('../../dl/site/', import.meta.url);

// a style sheet as its rules: {at: the @media, @supports and @container it is in, sel, decls:
// [[property, value]]} (@font-face and @keyframes left out). The same reader as
// dl/test/page.test.mjs: enough for these style sheets, which nest nothing but at-rules.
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
      // (the frames of a @keyframes are not rules of the page)
      const frames = open.some((x) => typeof x === 'string' && x.startsWith('@keyframes'));
      if (head.startsWith('@') || frames) open.push(frames ? '@frame' : head);
      else {
        const r = { at: open.filter((x) => typeof x === 'string'), sel: head, decls: [] };
        rules.push(r);
        open.push(r);
      }
      buf = '';
    } else if (ch === '}' || ch === ';') {
      add(open.at(-1), buf);
      if (ch === '}') open.pop();
      buf = '';
    } else buf += ch;
  }
  return rules;
}
const tokensOf = (rules) => Object.fromEntries(rules.filter((r) => r.sel === ':root' && !r.at.length).flatMap((r) => r.decls));

const CSS = readFileSync(new URL('panel.css', UI), 'utf8');
const HTML = readFileSync(new URL('index.html', UI), 'utf8');
const JS = readFileSync(new URL('panel.js', UI), 'utf8');
const RULES = cssRules(CSS);
const TOKENS = tokensOf(RULES);
const SITE_TOKENS = tokensOf(cssRules(readFileSync(new URL('site.css', SITE), 'utf8')));

// What the panel adds to the site's tokens: its state colours, in the site's naming (a colour, its
// -soft tint, its -line), and the sizes of its frame. Nothing else.
const PANEL_OWN = new Set([
  '--good', '--good-soft', '--good-line', // done, paid, on
  '--bad', '--bad-soft', '--bad-line', '--bad-fill', // refused, blocked, the danger button
  '--ember-ink', // the number on an ember badge
  '--gold-soft', '--violet', '--violet-soft', // a player's initial (with --cyan, --ember, --good)
  '--shadow-3', // what floats over the page: a message, a sheet
  '--r-pill', '--tap-lg', '--side', '--tabbar', '--safe-b', // the frame
]);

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

describe('THE WEB LOOK (design/SERVER.txt): the panel takes the site\'s design system', () => {
  test("the site's tokens with the site's values; only the panel's state colours and frame added", () => {
    for (const [name, value] of Object.entries(TOKENS)) {
      if (PANEL_OWN.has(name)) {
        assert.ok(!(name in SITE_TOKENS), `${name} is the site's too: take the site's, not the panel's own`);
        continue;
      }
      assert.ok(name in SITE_TOKENS, `${name} is neither a token of the site (dl/site/site.css) nor one of the panel's own`);
      assert.equal(value, SITE_TOKENS[name], `${name}: the panel's value is not the site's`);
    }
    // the look itself: the game's surfaces, text, gold, cyan and ember, its fonts, the type scale,
    // the spaces, the shapes and the 44 px target
    const core = ['--bg', '--bg-2', '--card', '--card-2', '--line', '--line-2', '--text', '--text-2', '--text-3', '--gold', '--gold-ink', '--cyan', '--cyan-soft', '--ember', '--font-title', '--font-ui', '--font-body', '--font-mono', '--fs-xs', '--fs-s', '--fs-m', '--fs-h3', '--track-ui', '--track-label', '--s-1', '--s-2', '--s-3', '--s-4', '--r-sm', '--r', '--r-lg', '--shadow-1', '--tap'];
    for (const t of core) assert.ok(t in TOKENS, `the panel does not take the site's ${t}`);
    assert.equal(TOKENS['--tap'], '44px');
  });

  test('outside :root, every colour, font, font size, letter spacing, space and radius is a token', () => {
    const NAMED = /(?<![\w-])(?:white|black|red|green|blue|yellow|orange|purple|pink|gr[ae]y|silver|gold|cyan|aqua|magenta|navy|teal|maroon|olive|lime|transparent)(?![\w-])/i;
    // a space: a step of the scale, the frame's sizes, or a calc() of those, numbers, lh and 1 px
    const SPACE = /^(?:0|auto|var\(--(?:s-\d+|tap|tap-lg|bar|tabbar|side|safe-b)\)|calc\(-1 \* var\(--s-\d+\)\))$/;
    const calcOk = (p) => /^calc\([V\d.\s*/+()-]*\)$/.test(p.replace(/var\(--[a-z0-9-]+\)/g, 'V').replace(/\b1px\b/g, '').replace(/\d*\.?\d+lh\b/g, ''));
    let n = 0;
    for (const r of RULES.filter((x) => x.sel !== ':root')) {
      for (const [p, v] of r.decls) {
        const at = `${r.sel} { ${p}: ${v} }`;
        const bare = v.replace(/var\(--[a-z0-9-]+\)/g, 'var()');
        assert.ok(!p.startsWith('--'), `a token set outside :root: ${at}`);
        assert.doesNotMatch(bare, /#[0-9a-f]{3,8}\b|\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color|color-mix)\(/i, `a colour that is not a token: ${at}`);
        assert.doesNotMatch(bare, NAMED, `a colour by its name: ${at}`);
        if (p === 'font-family') assert.match(v, /^var\(--font-[a-z]+\)$/, at);
        if (p === 'font') assert.match(v, /^(?:[1-9]00 var\(--fs-[a-z0-9]+\) \/ [\d.]+ var\(--font-[a-z]+\)|inherit)$/, at);
        // (a card's big number: the size of the scale, or smaller to fit its card: fit() in panel.js)
        if (p === 'font-size') assert.match(v, /^(?:var\(--fs-[a-z0-9]+\)|min\(var\(--fs-[a-z0-9]+\), \d+cqi \/ var\(--n, 1\)\)|inherit)$/, at);
        if (p === 'font-weight') assert.match(v, /^(?:[1-9]00|inherit)$/, at);
        if (p === 'letter-spacing') assert.match(v, /^(?:var\(--track-[a-z]+\)|normal)$/, at);
        if (p === 'border-radius') for (const part of v.split(' ')) assert.match(part, /^(?:0|50%|inherit|var\(--r(?:-[a-z]+)?\))$/, at);
        if (/^(?:margin|padding|gap|row-gap|column-gap)(?:-|$)/.test(p)) {
          for (const part of v.match(/calc\((?:[^()]|\([^()]*\))*\)|\S+/g)) assert.ok(SPACE.test(part) || (part.startsWith('calc(') && calcOk(part)), `a space that is not a token: ${at}`);
        }
        n += 1;
      }
    }
    assert.ok(n > 600, `${n} declarations read: the reader of panel.css missed some`);
  });

  test('every token used is set in :root, and every token set is used', () => {
    const set = new Set(RULES.filter((r) => r.sel === ':root').flatMap((r) => r.decls.map(([p]) => p)).filter((p) => p.startsWith('--')));
    const used = new Set(RULES.flatMap((r) => r.decls.flatMap(([, v]) => [...v.matchAll(/var\((--[a-z0-9-]+)/g)].map((x) => x[1]))));
    // (set by panel.js: --n on a big number, fit(); --toast-lift and --toast-top on the message in
    // an open sheet, place())
    for (const t of ['--n', '--toast-lift', '--toast-top']) {
      assert.ok(JS.includes(`'${t}'`), `panel.js sets ${t}`);
      used.delete(t);
    }
    assert.ok(set.size > 60, `${set.size} tokens`);
    for (const t of used) assert.ok(set.has(t), `${t} is used but never set`);
    for (const t of set) assert.ok(used.has(t), `${t} is set but never used`);
  });

  test('WCAG AA from the tokens: every text colour on every surface 4.5:1 or more, the focus ring 3:1 or more', () => {
    const c = colour;
    const surfaces = {
      '--bg': c('--bg'),
      '--bg-2 (the side bar, the tab bar)': c('--bg-2'),
      '--card': c('--card'),
      '--card-2 (a sheet, a message)': c('--card-2'),
      '--sunk on --card (a field)': over(c('--sunk'), c('--card')),
      '--sunk on --card-2 (a field in a sheet)': over(c('--sunk'), c('--card-2')),
      '--cyan-soft on --bg-2 (the page you are on)': over(c('--cyan-soft'), c('--bg-2')),
      '--cyan-soft on --card (a chosen chip, a note)': over(c('--cyan-soft'), c('--card')),
      '--ember-soft on --card (NEEDS YOU)': over(c('--ember-soft'), c('--card')),
      '--good-soft on --card (done)': over(c('--good-soft'), c('--card')),
      '--good-soft on --card-2': over(c('--good-soft'), c('--card-2')),
      '--bad-soft on --card (a blocked player)': over(c('--bad-soft'), c('--card')),
      '--bad-soft on --card-2 (an error in a sheet)': over(c('--bad-soft'), c('--card-2')),
      // over anything, the brightest: the top bar on what scrolls under it
      '--scrim on white': over(c('--scrim'), [255, 255, 255, 1]),
    };
    for (const [name, s] of Object.entries(surfaces)) {
      for (const t of ['--text', '--text-2', '--text-3', '--cyan', '--ember', '--good', '--bad']) {
        const r = contrast(c(t), s);
        assert.ok(r >= 4.5, `${t} on ${name}: ${r.toFixed(2)}`);
      }
    }
    // a player's initial on its colour
    for (const [t, soft] of [['--cyan', '--cyan-soft'], ['--gold', '--gold-soft'], ['--violet', '--violet-soft'], ['--good', '--good-soft'], ['--ember', '--ember-soft'], ['--text-2', '--card-2']]) {
      const r = contrast(c(t), over(c(soft), c('--card')));
      assert.ok(r >= 4.5, `${t} on ${soft}: ${r.toFixed(2)}`);
    }
    // the one main action: the game's START (its ink on every shade of its gold); the danger
    // button; the number of withdrawals waiting
    for (const g of ['--gold-hi', '--gold', '--gold-lo']) assert.ok(contrast(c('--gold-ink'), c(g)) >= 4.5, g);
    assert.ok(contrast(c('--text'), c('--bad-fill')) >= 4.5, '--text on --bad-fill');
    assert.ok(contrast(c('--ember-ink'), c('--ember')) >= 4.5, '--ember-ink on --ember');
    // the focus ring, against what is next to it (WCAG 1.4.11)
    for (const s of ['--bg', '--bg-2', '--card', '--card-2']) assert.ok(contrast(c('--cyan'), c(s)) >= 3, s);
  });

  test("hover only where there is a mouse; no motion for who asks for none; one focus ring, never taken away", () => {
    for (const r of RULES.filter((x) => x.sel.includes(':hover'))) assert.ok(r.at.includes('@media (hover: hover)'), `${r.sel}: a tap on a phone would leave it lit`);
    const still = RULES.find((r) => r.at.includes('@media (prefers-reduced-motion: reduce)') && r.sel.replace(/\s+/g, ' ') === '*, *::before, *::after');
    assert.ok(still, 'reduced motion: one rule stops every animation and transition');
    assert.equal(Object.fromEntries(still.decls).animation, 'none !important');
    assert.equal(Object.fromEntries(still.decls).transition, 'none !important');
    const ring = RULES.find((r) => r.sel === ':focus-visible' && !r.at.length);
    assert.equal(Object.fromEntries(ring.decls).outline, '3px solid var(--cyan)');
    for (const r of RULES) for (const [p, v] of r.decls) if (p === 'outline') assert.doesNotMatch(v, /^(?:none|0)$/, `${r.sel} takes the focus ring away`);
  });

  test('every link is as big as a finger: none is made without a class that gives it its tap area', () => {
    // (a button, a tab, a chip, or a.nm and a.ref inside a line; tools/ui_smoke.mjs measures each one)
    assert.deepEqual(JS.split('\n').filter((l) => /\bh\(\s*'a'/.test(l)).map((l) => l.trim()), []);
  });

  test('panel.css styles only what the page draws: every class it names is in panel.js or index.html', () => {
    const page = JS + HTML;
    const classes = new Set(RULES.flatMap((r) => [...r.sel.matchAll(/\.([a-z][a-z0-9-]*)/g)].map((x) => x[1])));
    assert.ok(classes.size > 150, `${classes.size} classes`);
    for (const cls of classes) {
      // (made in panel.js from a value: avatar() h0..h5, badge() b-<tone>, the audit log's t-<tone>)
      if (/^h[0-5]$/.test(cls) && page.includes('`h${hue}')) continue;
      if (/^b-[a-z]+$/.test(cls) && page.includes('`b-${tone}`') && page.includes(`'${cls.slice(2)}'`)) continue;
      if (/^t-[a-z]+$/.test(cls) && page.includes('`t-${tone}`') && page.includes(`'${cls.slice(2)}'`)) continue;
      assert.match(page, new RegExp(`[.'"\` ]${cls}(?![a-z0-9-])`), `.${cls} is styled but nothing on the page has it`);
    }
  });
});

describe("the game's fonts and colours in the panel", () => {
  test("Bebas Neue and Rajdhani Bold: the site's own files, served by the panel, preloaded, shown at once", async () => {
    const env = adminEnv();
    for (const [family, file, weight] of [['WA Title', 'bebas.woff2', '400'], ['WA UI', 'rajdhani-700.woff2', '700']]) {
      const face = [...CSS.matchAll(/@font-face\s*\{([^}]*)\}/g)].map((m) => m[1]).find((b) => b.includes(`"${family}"`));
      assert.ok(face, `@font-face ${family}`);
      assert.match(face, new RegExp(`src: url\\("${file.replace('.', '\\.')}"\\) format\\("woff2"\\);`));
      assert.match(face, new RegExp(`font-weight: ${weight};`));
      assert.match(face, /font-display: swap;/);
      assert.match(HTML, new RegExp(`<link rel="preload" href="${file.replace('.', '\\.')}" as="font" type="font/woff2" crossorigin>`));
      const want = readFileSync(new URL(file, SITE));
      for (const method of ['GET', 'HEAD']) {
        const r = await fetchAdmin(env, `${ORIGIN}/${SECRET}/${file}`, { method });
        assert.equal(r.status, 200, `${method} ${file}`);
        assert.equal(r.headers.get('content-type'), 'font/woff2');
        assert.equal(r.headers.get('cache-control'), 'no-store');
        const got = Buffer.from(await r.arrayBuffer());
        assert.ok(method === 'HEAD' ? got.length === 0 : got.equals(want), `${method} ${file}: the bytes of dl/site/${file}`);
      }
    }
    assert.match(CSP, /(?:^|; )font-src 'self'(?:;|$)/, 'the CSP lets the page load its own fonts, and only those');
    assert.equal(TOKENS['--font-title'].split(', ')[0], '"WA Title"');
    assert.equal(TOKENS['--font-ui'].split(', ')[0], '"WA UI"');
  });

  test("the browser's bar has the page's colour, and the panel's mark is the game's emblem on it", () => {
    assert.match(HTML, new RegExp(`<meta name="theme-color" content="${TOKENS['--bg']}">`));
    const mark = /<svg id="i-mark" class="art" viewBox="0 0 48 48">([\s\S]*?)<\/svg>/.exec(HTML)[1];
    const icon = readFileSync(new URL('icon.svg', UI), 'utf8');
    assert.ok(icon.includes(`<rect width="64" height="64" rx="14" fill="${TOKENS['--bg']}"/>`), 'icon.svg: the mark on --bg');
    assert.ok(icon.includes(`>${mark}</g>`), 'icon.svg draws the same mark as the page');
    // the emblem's colours (assets/icon/emblem: its orange ring and face, its yellow eyes, its
    // dark lines), none of the old panel's blue-grey
    const fills = new Set([...mark.matchAll(/(?:fill|stroke)="(#[0-9a-f]{6})"/g)].map((m) => m[1]));
    for (const want of ['#e36d27', '#f09a39', '#f9bf06']) assert.ok(fills.has(want), `the mark has the emblem's ${want}`);
    for (const old of ['#36c9e8', '#e3e8ee', '#a9b4c1', '#1a1f28']) assert.ok(!fills.has(old), `the mark still has the old ${old}`);
  });
});
