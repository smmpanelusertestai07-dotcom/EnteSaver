// The landing page (SERVER.txt DOWNLOAD SITE, THE PAGE): every number of the build right, nothing
// from anywhere else, no script, no share tags, no word about money, light enough for a slow phone,
// and its files (site/, src/assets.js) in step.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { describe, test } from 'node:test';
import { MONEY_RE, buildOf } from '../src/build.js';
import { assetsModule } from '../tools/site_assets.mjs';
import { ASSETS, BASE, TOKEN, dlEnv, get, makeBuild, page, publish } from './helpers.mjs';

const { renderPage, sizeText, dateText, SHOTS } = page;
const SITE = new URL('../site/', import.meta.url);
const GAME = new URL('../../../', import.meta.url); // LoneWolfArena/: what the page says of the game
const gameFile = (path) => readFileSync(new URL(path, GAME), 'utf8');
const NOW = Date.UTC(2026, 11, 5, 12, 0);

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

// the page in every state it can be in: a build with notes, a build of the first pack.sh (no
// version, date or notes), nothing published, the store down
function states() {
  const bare = m({ name: 'WolfArena.apk' });
  bare.cur.version = '';
  bare.cur.date = 0;
  return [
    ['a build', renderPage(m({ notes: ['Smoother aim', 'A new outfit'] }), NOW)],
    ['a bare build', renderPage(bare, NOW)],
    ['nothing published', renderPage(null, NOW)],
    ['the store down', renderPage(null, NOW, { down: true })],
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

describe('the page of a build', () => {
  test('its name, version, size, date, SHA-256 and file, with the download a relative link', () => {
    const big = m({ size: 78635212, psize: 20 * 1024 * 1024, version: '1.14.0' });
    const html = renderPage(big, NOW);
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
    const html = renderPage(m({ notes: ['Smoother aim', '<script>alert(1)</script> & "quotes"'] }), NOW);
    assert.match(html, /WHAT&#39;S NEW IN 1\.14\.0/);
    assert.ok(html.includes('<li>Smoother aim</li>'));
    assert.ok(html.includes('<li>&lt;script&gt;alert(1)&lt;/script&gt; &amp; &quot;quotes&quot;</li>'));
    assert.doesNotMatch(html, /<script/i);
    assert.doesNotMatch(renderPage(m({ notes: [] }), NOW), /WHAT&#39;S NEW|id="new"/);
  });

  test('a build without a version or date: no empty labels', () => {
    const x = m({ name: 'WolfArena.apk' });
    x.cur.version = '';
    x.cur.date = 0;
    const html = renderPage(x, NOW);
    assert.doesNotMatch(html, /VERSION|RELEASED|undefined|null|NaN/);
    assert.match(html, /aria-label="Download Wolf Arena for Android, 3 KB"/);
    assert.match(html, /FOR ANDROID<\/p>/);
  });

  test('the short facts of the build card: 4, 3 (no date: a build of the first pack.sh) or 2, the grid told how many', () => {
    const dl = (html) => /<dl class="([^"]+)">([\s\S]*?)<\/dl>/.exec(html);
    const dts = (html) => [...dl(html)[2].matchAll(/<div( class="wide")?><dt>([^<]+)<\/dt>/g)].map((x) => (x[1] ? `${x[2]}*` : x[2]));
    const full = renderPage(m({ version: '1.14.0' }), NOW);
    assert.equal(dl(full)[1], 'facts facts-4');
    assert.deepEqual(dts(full), ['VERSION', 'RELEASED', 'SIZE', 'NEEDS', 'FILE*', 'SHA-256*']);
    const first = { cur: buildOf({ ...makeBuild().entry, name: 'WolfArena-1.13.0-trial.apk', version: undefined, date: undefined, notes: undefined }), prev: null };
    const html3 = renderPage(first, NOW);
    assert.equal(dl(html3)[1], 'facts facts-3');
    assert.deepEqual(dts(html3), ['VERSION', 'SIZE', 'NEEDS', 'FILE*', 'SHA-256*']);
    assert.match(html3, /<dd>1\.13\.0<\/dd>/);
    const bare = m({ name: 'WolfArena.apk' });
    bare.cur.version = '';
    bare.cur.date = 0;
    assert.equal(dl(renderPage(bare, NOW))[1], 'facts facts-2');
    const css = readFileSync(new URL('site.css', SITE), 'utf8');
    for (const rule of ['.facts-3 > div:nth-child(3)', '.facts-3 {', '.facts-2 {']) assert.ok(css.includes(rule), `site.css: ${rule}`);
  });

  test('nothing published, or the manifest unreadable: a clear word and no download link', () => {
    for (const [html, word] of [[renderPage(null, NOW), 'NEW BUILD ON THE WAY'], [renderPage(null, NOW, { down: true }), 'BACK IN A MOMENT']]) {
      assert.ok(html.includes(word), word);
      assert.doesNotMatch(html, /\.apk|download aria-label|class="btn/);
      assert.doesNotMatch(html, /undefined|null|NaN/);
      assert.match(html, /<h1 id="top-h">WOLF ARENA<\/h1>/);
      assert.match(html, /INSTALL IN FOUR STEPS/, 'the steps stay');
    }
  });

  test('with no build, the steps and the Play Protect box never point at a DOWNLOAD button or a SHA-256 that are not there', () => {
    const step1 = (html) => /<li><span class="num" aria-hidden="true">1<\/span><h3>DOWNLOAD<\/h3><p>([^<]*)<\/p><\/li>/.exec(html)[1];
    for (const html of [renderPage(null, NOW), renderPage(null, NOW, { down: true })]) {
      assert.equal(step1(html), 'Nothing to download right now: see the notice at the top. When DOWNLOAD is back, tap it. If your browser asks whether to keep the file, tap Download anyway.');
      assert.doesNotMatch(html, /SHA-256/, 'no SHA-256 is shown, so none is named');
      assert.match(html, /tap More details, then Install anyway\.<\/p>/);
    }
    const html = renderPage(m(), NOW);
    assert.equal(step1(html), 'Tap DOWNLOAD. If your browser asks whether to keep the file, tap Download anyway.');
    assert.match(html, /Install anyway\. The SHA-256 below lets you check that the file is ours\.<\/p>/);
    assert.ok(html.indexOf('The SHA-256 below') < html.indexOf('<code class="sha">'), 'and it is below');
  });

  test('every screenshot opens its 1200 px file full size (a plain link: no script), named by its description', () => {
    const html = renderPage(m(), NOW);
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
  const html = renderPage(m({ notes: ['A line'] }), NOW);

  test('no script, no inline style or handler, no frame, form or plug-in', () => {
    assert.doesNotMatch(html, /<script|<iframe|<form|<object|<embed|<input|<button|javascript:/i);
    assert.doesNotMatch(html, /\sstyle=|\son[a-z]+=/i);
  });

  test('nothing from anywhere else: every address is the page\'s own (relative)', () => {
    const refs = [...html.matchAll(/\s(?:src|href|srcset|action|poster|data)="([^"]*)"/g)].flatMap((x) => x[1].split(',').map((s) => s.trim().split(/\s+/)[0]));
    assert.ok(refs.length > 20);
    for (const r of refs) {
      assert.match(r, /^(?:#[a-z-]+|s\/[a-z0-9.-]+\?v=[0-9a-f]{10}|WolfArena[A-Za-z0-9_.-]*\.apk)$/, r);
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
    for (const h of [html, renderPage(null, NOW), renderPage(null, NOW, { down: true }), renderPage(m({ notes: ['Coins x2', 'Smoother aim'] }), NOW)]) {
      const w = words(h);
      assert.doesNotMatch(w, MONEY_RE, (w.match(MONEY_RE) || [''])[0]);
    }
    assert.doesNotMatch(words(renderPage(m({ notes: ['Coins x2', 'Smoother aim'] }), NOW)), /Coins/);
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
  const w = words(renderPage(m(), NOW));

  test('its rules: first to five rounds (Game.ROUNDS_TO_WIN), a gun pick every two rounds (RoundRules.PICK_ROUNDS)', () => {
    assert.match(w, /first to five rounds/);
    assert.match(gameFile('autoload/game.gd'), /\nconst ROUNDS_TO_WIN := 5\b/);
    assert.match(w, /Every two rounds, one side picks the gun you both use\. The pick takes turns\./);
    assert.match(gameFile('scripts/round_rules.gd'), /\nconst PICK_ROUNDS := 2\b/);
  });

  test('its own names, written as the game writes them', () => {
    const game = ['scripts/lobby.gd', 'scripts/how_to_play.gd', 'scripts/login.gd', 'scripts/hud.gd'].map(gameFile).join('\n');
    for (const name of ['LONE WOLF', 'TRAINING GROUND', 'DUEL', 'DUO', 'SQUAD', 'SHIELD WALL', 'FRAG', 'PLAY WITHOUT INTERNET', 'WARDROBE', 'VICTORY!']) {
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
      assert.match(html, /<section class="sec sec-legal" id="legal" aria-labelledby="legal-h">/, state);
      assert.match(html, /<h2 id="legal-h">TERMS AND PRIVACY<\/h2>/, state);
      for (const line of [...page.TERMS, ...page.PRIVACY]) assert.ok(w.includes(line), `${state}: ${line}`);
      assert.match(w, /a private test build of Wolf Arena, for your own use\./, state);
      assert.match(w, /do not share this link or the file\./, state);
      assert.match(w, /The game comes as it is/, state);
      assert.match(w, /the game's own Terms of Use and Privacy Notice apply\. Find them in the game under SETTINGS > ACCOUNT\./, state);
      assert.match(w, /how many times each build was downloaded, per day/, state);
      assert.match(w, /no IP address, no device details, no cookies/, state);
      assert.match(w, /No ads, no trackers, and nothing loaded from other sites/, state);
      assert.match(w, /Only people with the link can open it/, state);
      // the footer leads to both
      assert.match(html, /<nav class="foot-nav" aria-label="The small print"><a href="#terms">Terms<\/a><a href="#privacy">Privacy<\/a><\/nav>/, state);
      assert.match(html, /<div class="legal-part" id="terms"><h3>TERMS<\/h3>/, state);
      assert.match(html, /<div class="legal-part" id="privacy"><h3>PRIVACY<\/h3>/, state);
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
  });
});

describe("the page's files", () => {
  test('src/assets.js is what tools/site_assets.mjs makes from site/ (run it after changing a file there)', () => {
    assert.equal(readFileSync(new URL('../src/assets.js', import.meta.url), 'utf8'), assetsModule());
  });

  test('every file of site/ is used by the page or its style sheet, and every one it names is there', () => {
    const html = renderPage(m({ notes: ['x'] }), NOW);
    const css = ASSETS['site.css'][1];
    const named = new Set([...`${html} ${css}`.matchAll(/(?:s\/|")([a-z0-9.-]+\.(?:webp|png|woff2|css))\?v=([0-9a-f]{10})/g)].map((x) => {
      assert.equal(ASSETS[x[1]]?.[2], x[2], `${x[1]}: its hash`);
      return x[1];
    }));
    assert.deepEqual([...named].sort(), readdirSync(SITE).filter((f) => !f.startsWith('.')).sort());
  });

  test('light: the page and everything it loads well under 1.5 MB, on a phone and on a desktop', () => {
    const html = renderPage(m({ notes: ['x'] }), NOW);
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
    const html = renderPage(m({ version: '1.14.0', notes: ['A line of what is new', 'Another line'] }), NOW);
    const first = Buffer.byteLength(html) + ['site.css', 'bebas.woff2', 'rajdhani-700.woff2', 'emblem.webp', 'icon.png'].map(bytes).reduce((a, b) => a + b);
    assert.ok(first + bytes('hero-m.webp') < 300_000, `phone ${first + bytes('hero-m.webp')}`);
    assert.ok(first + bytes('hero.webp') < 300_000, `desktop ${first + bytes('hero.webp')}`);
  });

  test('only the first view loads at once: every screenshot waits until it is near, the hero comes first, both fonts are preloaded', () => {
    const html = renderPage(m(), NOW);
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
    const html = renderPage(m(), NOW);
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
    assert.match(renderPage(null, NOW), /Bebas Neue and Rajdhani, under the SIL Open Font License 1\.1/);
  });
});
