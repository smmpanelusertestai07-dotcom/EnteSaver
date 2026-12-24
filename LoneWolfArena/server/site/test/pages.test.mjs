// The pages as a visitor gets them, made from a finished brand.json with invented names: the three
// states, the tags, what is said, how heavy it is, and that a phone or a screen reader can use it.
import test from 'node:test';
import assert from 'node:assert/strict';
import { FEATURES, SHOTS, WIDE } from '../pages/home.mjs';
import { RIGHTS } from '../pages/check.mjs';
import { legalHtml, legalText } from '../pages/legal.mjs';
import { siteOf } from '../src/brand.js';
import { moneyWord } from '../../dl/src/build.js';
import { source } from '../../tools/legal.mjs';
import { OPEN_PAGES, headline, siteFiles } from '../tools/files.mjs';
import { RAW, finished, read } from './helpers.mjs';
import { attributes, elements, pageOf, textOf } from './html.mjs';

const made = (o = {}, options) => siteFiles(finished(o), options);
const PAGES = ['/', '/support', '/check', '/privacy', '/terms', '/404', '/open', '/busy'];
const html = (site, path) => pageOf(site.files, path);
const attr = (tag, k) => attributes(tag)[k];
const meta = (page, key) => attr(elements(page, 'meta').find((t) => attr(t, 'name') === key || attr(t, 'property') === key) || '<meta>', 'content');

test('the home page has one thing to do in each state', () => {
  const live = html(made(), '/');
  assert.equal(elements(live, 'a').filter((a) => attr(a, 'href') === '/get').length, 2, 'the button, and again at the end');
  assert.match(textOf(live), /DOWNLOAD Version 1\.0\.0, about 90 MB, Android 7\.1 or newer/);
  assert.doesNotMatch(textOf(live), /Comes out on|paused/);

  const soon = html(made({ state: 'soon' }), '/');
  assert.doesNotMatch(soon, /href="\/get"|"\/get/);
  assert.match(textOf(soon), /Comes out on Sunday, 27 December 2026, 6 PM NEWS ON TELEGRAM/);
  assert.match(textOf(live), /What you can play today/);
  assert.match(textOf(soon), /What you will play/);
  assert.doesNotMatch(textOf(soon), /\btoday\b/, 'nothing can be played before the launch');
  assert.equal(elements(soon, 'a').filter((a) => attr(a, 'href') === 'https://t.me/kelpvarn_tg' && attr(a, 'class') === 'button').length, 2);

  const paused = html(made({ state: 'paused' }), '/');
  assert.doesNotMatch(paused, /href="\/get"/);
  assert.match(textOf(paused), /The download is paused\. We are working on our server\. The button is back here as soon as that is done\. NEWS ON TELEGRAM/);
  // everything else is there in each of them
  for (const page of [live, soon, paused]) {
    assert.match(textOf(page), /How to install/);
    assert.match(textOf(page), /Before you install/);
  }
  // no handle at all: still a whole page
  const alone = html(made({ state: 'soon', handles: { telegram: '', youtube: '', instagram: '', whatsapp: '' } }), '/');
  assert.doesNotMatch(alone, /t\.me|NEWS ON TELEGRAM/);
  assert.match(alone, /Comes out on/);
});

test('the launch is put off and no new day is known: the pages say "soon", and name no day', () => {
  const site = made({ state: 'soon', launch: { day: '', hour: 18 } }); // (the old hour still stands there)
  const home = html(site, '/');
  assert.match(textOf(home), /Comes out soon NEWS ON TELEGRAM/);
  assert.match(textOf(home), /The download opens here soon NEWS ON TELEGRAM/);
  assert.match(meta(home, 'description'), /about 90 MB\. Comes out soon\.$/i);
  assert.match(meta(home, 'og:description'), /^Comes out soon\. Free\./);
  assert.doesNotMatch(home, /datePublished/);
  assert.match(textOf(html(site, '/check')), /as soon as the download is open\./);
  for (const p of PAGES.filter((x) => !['/privacy', '/terms'].includes(x))) { // (a legal text has the day from which it applies)
    assert.doesNotMatch(textOf(html(site, p)), /\b20\d\d\b|\b6 PM\b|undefined|Comes out on|opens here on|is open:/, p);
  }
});

test('the words of the safety box and of the steps are the ones that were agreed', () => {
  const text = textOf(html(made(), '/'));
  assert.ok(text.includes('Download Kelpvarn only from kelpvarn.example. We never send the game as a file on WhatsApp, Telegram or SMS. The game never asks for your OTP, UPI PIN, SMS, contacts or accessibility. Keep Play Protect on.'));
  assert.ok(text.includes('If your phone says "Harmful app blocked" or "App blocked", stop and send us a picture: t.me/kelpvarn_tg.'));
  for (const step of [
    'Tap DOWNLOAD. Chrome may ask "File might be harmful", as for every new app from a website. Go on only if the address bar shows kelpvarn.example.',
    'When the file is there, tap Open. If Android does not allow it yet, tap Settings, turn on Allow from this source and go back.',
    'Tap Install. If Play Protect offers a scan, choose Scan app.',
    'Open the game. The microphone is asked for only when you use voice chat.',
  ]) assert.ok(text.includes(step), step);
});

test('the tags that search engines and chat apps read', () => {
  const page = html(made(), '/');
  assert.match(page, /^<!DOCTYPE html>\n<html lang="en-IN">/);
  assert.match(page, /<title>Kelpvarn: 1v1 and Squad Gun Game \| Official Android Download<\/title>/);
  assert.equal(meta(page, 'description'), 'Kelpvarn is a free online gun game for Android: 1 vs 1, duo and squad fights with friends and team voice. About 90 MB. Get the official APK here.');
  assert.equal(meta(page, 'robots'), 'index, follow, max-image-preview:large, max-snippet:-1, max-video-preview:-1');
  const want = {
    'og:type': 'website', 'og:site_name': 'Kelpvarn', 'og:title': 'Kelpvarn: 1v1 and squad gun game for Android', 'og:description': 'Free. About 90 MB. Play with your friends.',
    'og:url': 'https://kelpvarn.example/', 'og:image': 'https://kelpvarn.example/share-1200x630.jpg', 'og:image:width': '1200', 'og:image:height': '630',
    'og:image:alt': 'Kelpvarn players in a fight', 'og:locale': 'en_IN', 'twitter:card': 'summary_large_image',
  };
  for (const [k, v] of Object.entries(want)) assert.equal(meta(page, k), v, k);
  // before the launch they promise no download, and a link in a chat says when the game comes
  const early = html(made({ state: 'soon' }), '/');
  assert.match(early, /<title>Kelpvarn: 1v1 and Squad Gun Game for Android \| Official Site<\/title>/);
  assert.equal(meta(early, 'description'), 'Kelpvarn is a free online gun game for Android: 1 vs 1, duo and squad fights with friends and team voice. About 90 MB. Comes out on Sunday, 27 December 2026.');
  assert.equal(meta(early, 'og:description'), 'Comes out on Sunday, 27 December 2026, 6 PM. Free. About 90 MB.');
  assert.equal(meta(html(made({ state: 'soon', launch: { day: '2026-12-27', hour: 'HOUR' } }), '/'), 'og:description'), 'Comes out on Sunday, 27 December 2026. Free. About 90 MB.');
  assert.equal(meta(html(made({ state: 'paused' }), '/'), 'description'), meta(page, 'description'), 'a pause of some hours is nothing for a search engine');
  const links = elements(page, 'link').map(attributes);
  const rel = (r) => links.filter((l) => l.rel === r);
  assert.equal(rel('canonical')[0].href, 'https://kelpvarn.example/');
  assert.deepEqual(rel('icon').map((l) => [l.href, l.sizes, l.type]), [['/favicon.ico', '48x48', undefined], ['/icon.svg', undefined, 'image/svg+xml']]);
  assert.equal(rel('apple-touch-icon')[0].href, '/icon-180.png');
  assert.equal(rel('manifest')[0].href, '/site.webmanifest');
  assert.equal(rel('alternate').length, 0, 'no second language yet');

  const graph = JSON.parse(/<script type="application\/ld\+json">(.*?)<\/script>/.exec(page)[1]);
  const id = (k) => ({ '@id': `https://kelpvarn.example/#${k}` });
  assert.deepEqual(graph, {
    '@context': 'https://schema.org',
    '@graph': [
      { '@type': 'WebSite', ...id('site'), url: 'https://kelpvarn.example/', name: 'Kelpvarn', inLanguage: 'en-IN', publisher: id('org') },
      { '@type': 'Organization', ...id('org'), name: 'Ombrel Works', url: 'https://kelpvarn.example/', logo: 'https://kelpvarn.example/logo-512.png',
        sameAs: ['https://t.me/kelpvarn_tg', 'https://www.youtube.com/@kelpvarn_yt', 'https://www.instagram.com/kelpvarn_ig', 'https://whatsapp.com/channel/kelpvarn_wa'] },
      { '@type': ['VideoGame', 'MobileApplication'], ...id('game'), name: 'Kelpvarn', url: 'https://kelpvarn.example/',
        description: 'Free online gun game for Android: 1 vs 1, duo and squad fights with friends.', image: 'https://kelpvarn.example/share-1200x630.jpg',
        operatingSystem: 'Android 7.1 or later', applicationCategory: 'GameApplication', genre: ['Shooter', 'Action'], playMode: ['MultiPlayer', 'CoOp'],
        gamePlatform: 'Android', softwareVersion: '1.0.0', fileSize: '90 MB', downloadUrl: 'https://kelpvarn.example/get', datePublished: '2026-12-27',
        offers: { '@type': 'Offer', price: 0, priceCurrency: 'INR' }, publisher: id('org') },
    ],
  });
  // before the launch it promises no file
  const soon = JSON.parse(/<script type="application\/ld\+json">(.*?)<\/script>/.exec(html(made({ state: 'soon' }), '/'))[1])['@graph'][2];
  assert.deepEqual([soon.downloadUrl, soon.softwareVersion, soon.fileSize], [undefined, undefined, undefined]);

  for (const p of OPEN_PAGES) {
    const one = html(made(), p);
    assert.equal(attr(elements(one, 'link').find((l) => attr(l, 'rel') === 'canonical'), 'href'), `https://kelpvarn.example${p}`);
    assert.ok(meta(one, 'description').length > 25, p);
  }
  const titles = PAGES.map((p) => /<title>(.*?)<\/title>/.exec(html(made(), p))[1]);
  assert.equal(new Set(titles).size, titles.length, 'every page has a title of its own');
  for (const p of ['/404', '/open', '/busy']) {
    assert.equal(meta(html(made(), p), 'robots'), 'noindex', p);
    assert.doesNotMatch(html(made(), p), /canonical|og:/, p);
  }
});

test('robots.txt, sitemap.xml and the manifest', () => {
  const { files } = made();
  assert.equal(files.get('/robots.txt'), 'User-agent: *\nAllow: /\n\nSitemap: https://kelpvarn.example/sitemap.xml\n');
  const map = files.get('/sitemap.xml');
  assert.deepEqual([...map.matchAll(/<loc>(.*?)<\/loc><lastmod>(.*?)<\/lastmod>/g)].map((m) => [m[1], m[2]]), OPEN_PAGES.map((p) => [`https://kelpvarn.example${p}`, '2026-12-26']));
  const manifest = JSON.parse(files.get('/site.webmanifest'));
  assert.equal(manifest.name, 'Kelpvarn');
  assert.equal(manifest.display, 'browser', 'a website, not an app to install beside the game');
  for (const i of manifest.icons) assert.ok(files.has(i.src), i.src);
});

test('no page runs a script, sets a style by hand or asks another server for anything', () => {
  for (const state of ['soon', 'live', 'paused']) {
    const site = made({ state }, { draft: true });
    for (const p of PAGES) {
      const page = html(site, p);
      for (const s of elements(page, 'script')) assert.equal(attr(s, 'type'), 'application/ld+json', `${p}: a script`);
      assert.doesNotMatch(page, /<style|\sstyle=|\son[a-z]+=|javascript:|<iframe|<form|<object|<embed|http-equiv/i, p);
      assert.doesNotMatch(page, /<!--(?!\/?email_off-->)/, `${p}: a note of ours in a page for visitors`);
      for (const tag of ['img', 'source', 'video', 'audio', 'link']) {
        for (const t of elements(page, tag)) {
          for (const k of ['src', 'srcset', 'poster', 'href']) {
            const v = attr(t, k);
            if (v === undefined || attr(t, 'rel') === 'canonical') continue;
            assert.match(v, /^\/(?!\/)/, `${p}: ${tag} ${v}`);
            assert.ok(site.files.has(v), `${p}: ${tag} asks for ${v}, which the site has not`);
          }
        }
      }
    }
    for (const [name, css] of site.files) {
      if (!name.endsWith('.css')) continue;
      for (const [, u] of css.toString('utf8').matchAll(/url\(([^)]+)\)/g)) assert.ok(site.files.has(u), `${name}: ${u}`);
      assert.doesNotMatch(css.toString('utf8'), /@import|https?:|undefined|NaN|NAME_/);
    }
  }
});

test('every link leads somewhere: a page of ours, a place on it, the Worker, or one of our handles', () => {
  const outside = new Set(['https://t.me/kelpvarn_tg', 'https://www.youtube.com/@kelpvarn_yt', 'https://www.instagram.com/kelpvarn_ig', 'https://whatsapp.com/channel/kelpvarn_wa', 'mailto:support@kelpvarn.example']);
  for (const state of ['soon', 'live', 'paused']) {
    const site = made({ state }, { draft: true });
    for (const p of PAGES) {
      const page = html(site, p);
      const seen = new Set();
      for (const a of elements(page, 'a')) {
        const href = attr(a, 'href').replace(/&amp;/g, '&');
        seen.add(href);
        if (outside.has(href) || href === '/get' || href === '/get?here=1&s=direct') continue;
        if (href.startsWith('intent://')) {
          assert.equal(href, 'intent://kelpvarn.example/?s=direct#Intent;scheme=https;package=com.android.chrome;end');
          continue;
        }
        const [path, anchor] = href.split('#');
        const target = path === '' ? page : site.files.has(path) ? '' : html(site, path);
        if (anchor) assert.match(target, new RegExp(`id="${anchor}"`), `${p}: ${href}`);
      }
      for (const must of ['/', '/support', '/check', '/privacy', '/terms', '/support#contact']) assert.ok(seen.has(must), `${p} has no link to ${must}`);
    }
  }
});

test('a screen reader and a keyboard can use every page', () => {
  const site = made({}, { draft: true });
  for (const p of PAGES) {
    const page = html(site, p);
    assert.equal(elements(page, 'h1').length, 1, p);
    const levels = [...page.matchAll(/<h([1-6])[ >]/g)].map((m) => +m[1]);
    levels.forEach((l, i) => assert.ok(i === 0 ? l === 1 : l <= levels[i - 1] + 1, `${p}: h${l} after h${levels[i - 1]}`));
    for (const t of ['main', 'header', 'footer']) assert.equal(elements(page, t).length, 1, `${p}: ${t}`);
    for (const n of elements(page, 'nav')) assert.ok(attr(n, 'aria-label'), `${p}: a nav without a name`);
    assert.match(page, /<body[^>]*>\n<a class="skip" href="#main">/, `${p}: the way past the menu comes first`);
    for (const i of elements(page, 'img')) {
      assert.notEqual(attr(i, 'alt'), undefined, `${p}: a picture without alt`);
      assert.ok(+attr(i, 'width') > 0 && +attr(i, 'height') > 0, `${p}: ${attr(i, 'src')} has no size: the page would jump`);
    }
    const ids = [...page.matchAll(/ id="([^"]+)"/g)].map((m) => m[1]);
    assert.equal(new Set(ids).size, ids.length, `${p}: an id twice`);
    for (const [, id] of page.matchAll(/aria-labelledby="([^"]+)"/g)) assert.ok(ids.includes(id), `${p}: ${id}`);
    for (const a of page.matchAll(/<a\b[^>]*>([\s\S]*?)<\/a>/g)) assert.ok(textOf(a[1]).trim(), `${p}: a link without words: ${a[0]}`);
  }
  if (site.site.use('trailer.mp4')) assert.match(html(site, '/'), /<video controls preload="none" playsinline/, 'the trailer costs nothing until it is tapped');
});

test('every colour, letter and size that the style sheet calls by a name has that name', () => {
  const css = read('pages/site.css');
  const names = new Set([...css.matchAll(/(--[a-z-]+):/g)].map((m) => m[1]));
  for (const [, name] of css.matchAll(/var\((--[a-z-]+)/g)) assert.ok(names.has(name), name);
});

test('every text can be read against its ground, and every button is 48 px high', () => {
  const css = read('pages/site.css');
  const colour = Object.fromEntries([...css.matchAll(/--([a-z-]+):(#[0-9a-f]{6})/g)].map((m) => [m[1], m[2]]));
  const light = (hex) => {
    const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
  };
  const contrast = (a, b) => { const [x, y] = [light(a), light(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); };
  const c = (k) => colour[k] || k;
  for (const [ink, ground, least] of [
    ['cream', 'ink', 7], ['soft', 'ink', 7], ['quiet', 'ink', 4.5], ['soft', 'deep', 7], ['cream', 'deep', 7], ['deep', 'teal', 4.5], ['deep', 'red', 4.5],
    ['ink', 'board', 7], ['#22393c', 'board', 7], ['teal-lit', 'ink', 3], ['#16302f', 'board', 7], ['cream', '#6f7a76', 3],
  ]) assert.ok(contrast(c(ink), c(ground)) >= least, `${ink} on ${ground}: ${contrast(c(ink), c(ground)).toFixed(2)}`);
  assert.match(css, /\.button\{[^}]*min-height:66px/);
  for (const part of ['.top a', '.foot li a', '.more a']) assert.match(css, new RegExp(`${part.replace(/[.]/g, '\\.')}\\{[^}]*min-height:48px`), part);
  for (const part of ['.top .name', '.top nav a', '.foot li a']) assert.match(css, new RegExp(`${part.replace(/[.]/g, '\\.')}\\{[^}]*min-width:48px`), `${part}: a thumb needs the width too`);
  assert.match(css, /summary\{[^}]*min-height:62px/);
  assert.match(css, /@media \(prefers-reduced-motion:no-preference\)\{\s*\.sea::before\{animation/, 'nothing moves for people who do not want it');
});

test('the first page weighs less than 400 KB, whatever the screen', () => {
  const site = made({}, { draft: true });
  const page = html(site, '/');
  const size = (f) => Buffer.byteLength(site.files.get(f));
  const css = [...site.files.keys()].find((f) => f.endsWith('.css'));
  const all = new Set([css, ...[...page.matchAll(/(?:src|srcset|poster|href)="(\/a\/[^"]+|\/icon[^"]+|\/favicon\.ico|\/site\.webmanifest)"/g)].map((m) => m[1])]);
  for (const [, u] of site.files.get(css).toString('utf8').matchAll(/url\(([^)]+)\)/g)) all.add(u);
  const without = (name) => [...all].filter((f) => !f.includes(name) && !f.endsWith('.mp4')).reduce((n, f) => n + size(f), Buffer.byteLength(page));
  const phone = without('hero-wide');
  const wide = without('hero-phone');
  assert.ok(phone < 400_000, `phone: ${phone}`);
  assert.ok(wide < 400_000, `wide screen: ${wide}`);
  assert.ok(Buffer.byteLength(page) + size(css) < 40_000, 'the page and its style sheet');
});

test('no word of the money list, and nothing we cannot prove', () => {
  // The two exceptions, word for word: the warning "never asks for your ... UPI PIN", and the price
  // 0 for search engines, which stands in no text. Privacy and Terms are not asked: a true legal text
  // has to call everything by its name.
  const CLAIM = /\b(?:years?|millions?|lakhs?|crores?|thousands?|first|best|no\.? ?1|number one|leading|biggest|largest|fastest|most popular|award\w*|trusted|guarantee\w*|100 ?%|rated|stars?)\b|\b\d[\d,.]*\+? (?:players|downloads|users)\b/i;
  for (const state of ['soon', 'live', 'paused']) {
    const site = made({ state }, { draft: true });
    for (const p of PAGES.filter((q) => q !== '/privacy' && q !== '/terms')) {
      const page = html(site, p);
      const said = `${textOf(page)} ${elements(page, 'img').map((i) => attr(i, 'alt')).join(' ')} ${elements(page, 'meta').map((m) => attr(m, 'content')).join(' ')}`.replace('OTP, UPI PIN, SMS', '');
      assert.equal(moneyWord(said), '', `${p} (${state})`);
      assert.doesNotMatch(said, CLAIM, `${p} (${state})`);
    }
  }
});

test('/check shows the numbers of the file once the download is open, and every right with its reason', () => {
  const live = textOf(html(made({ app: { bytes: 91_234_567, sha256: '0123456789abcdef'.repeat(4), certificate_sha256: 'cd'.repeat(32) } }), '/check'));
  for (const t of ['Version 1.0.0', '9,12,34,567 bytes', '7.1 or newer', 'org.example.kelpvarn', '0123456789abcdef'.repeat(4), 'CD:'.repeat(31) + 'CD', 'sha256sum Kelpvarn-1.0.0.apk']) assert.ok(live.includes(t), t);
  for (const r of RAW.app.rights) assert.ok(live.includes(RIGHTS[r][0]) && live.includes(RIGHTS[r][1]), r);
  const soon = textOf(html(made({ state: 'soon' }), '/check'));
  assert.doesNotMatch(soon, /[0-9a-f]{64}|bytes/);
  assert.match(soon, /as soon as the download is open: Sunday, 27 December 2026, 6 PM/);
});

test('/support: how to reach us, who answers complaints and how fast, and the place for the later form', () => {
  const page = html(made(), '/support');
  const text = textOf(page);
  assert.match(text, /Our grievance officer is Asha Example: support@kelpvarn\.example/);
  for (const t of ['24 hours', '7 days', 'these go before everything else', 'spam folder', 'Auto Blocker', 'we show you the button OPEN IN CHROME', 'There is no version for iPhone']) assert.ok(text.includes(t), t);
  assert.doesNotMatch(text, /36 hours|2 hours/, 'no hour is promised that nobody measures');
  assert.match(text, /My child plays\. What can I do\? The game is for players from 16\./);
  // where the help sends for what stays: the Privacy page has that part, with that address
  assert.match(page, /<a href="\/privacy#delete-my-account">/);
  assert.match(html(made(), '/privacy'), /<h2 id="delete-my-account">Delete my account<\/h2>/);
  assert.match(read('pages/help.mjs'), /\/\/ THE FORM WITHOUT LOGIN comes here in a later step[^\n]*\n[^\n]*\nconst LATER_FORM = '';/);
  assert.match(read('pages/help.mjs'), /\$\{LATER_FORM\}<h3>Complaints<\/h3>/, 'between the ways to reach us and the complaints');
  // Cloudflare must not put a script in the place of an address
  assert.equal(page.match(/mailto:/g).length, page.match(/<!--email_off--><a href="mailto:[^"]+">[^<]+<\/a><!--\/email_off-->/g).length);
});

test('a visitor in the small browser of any other app is told what to do when DOWNLOAD does nothing there', () => {
  const site = made();
  const home = textOf(html(site, '/'));
  assert.match(home, /Nothing happens, or your phone says something else\? Look it up in Help/);
  const text = textOf(html(site, '/support'));
  assert.match(text, /Nothing happens when you tap DOWNLOAD You may be in the small browser of another app, such as Telegram\. Tap the three dots, then Open in browser\. Or open Chrome yourself and type kelpvarn\.example\./);
  assert.match(textOf(html(site, '/open')), /The game is for Android phones\. There is no version for iPhone\./, 'an iPhone meets that page too, and its button does nothing there');
});

test('/support before the officer is known: how to complain stands there all the same, without a hole', () => {
  const text = textOf(html(made({ state: 'soon', contact: { mail: 'support', complaints_officer: 'OFFICER' } }), '/support'));
  assert.doesNotMatch(text, /officer/i);
  assert.match(text, /Complaints Write to support@kelpvarn\.example\. Tell us what happened/);
  const early = siteOf(finished({ contact: { mail: 'support', complaints_officer: 'OFFICER' } }));
  assert.match(legalHtml(early, 'Grievance officer: {officer}, {mail}.'), /Grievance officer: \(the name follows with the launch\), /);
});

test('/support names the seller as soon as something is sold in the game, and nobody before', () => {
  const page = (seller) => html(made({ contact: { mail: 'support', complaints_officer: 'Asha Example', seller } }), '/support');
  const sold = page({ name: 'Ravi Sample', address: '12 Example Street, Example Town 100001', phone: '+91 00000-00000', hours: '10 AM to 6 PM' });
  assert.match(textOf(sold), /Seller What is sold in the game is sold by Ravi Sample, 12 Example Street, Example Town 100001\. Customer care: \+91 00000-00000, 10 AM to 6 PM, or support@kelpvarn\.example\./);
  assert.match(sold, / href="tel:\+910000000000"/);
  assert.doesNotMatch(textOf(page(null)), /seller|customer care/i);
  // the game's link SELLER AND REFUNDS opens this page: it leads on to the terms, and they say when money comes back
  const part = (p) => /<h3>Seller<\/h3>[\s\S]*?<\/section>/.exec(p)?.[0] ?? '';
  assert.match(part(sold), /<a href="\/terms">Terms<\/a>/);
  assert.match(source('terms').parts.flat(2).join(' '), /coins or money back within 7 days/);
});

test('/privacy and /terms show the texts of legal/, whatever stands there', () => {
  for (const [path, file] of [['/privacy', 'legal/privacy.txt'], ['/terms', 'legal/terms.txt']]) {
    // (by these words tools/ready.mjs knows the note that stands here before the launch)
    if (/^status: draft/.test(read(file))) assert.match(read(file), /This is a short note about this website\./, file);
    const page = html(made(), path);
    const { title, body } = legalText(read(file));
    assert.match(page, new RegExp(`<h1>${title}</h1>`));
    for (const head of body.split('\n').filter((l) => l.startsWith('# '))) assert.match(page.split(`>${head.slice(2)}</h2>`)[0], /<h2 id="[a-z0-9]+(?:-[a-z0-9]+)*"$/, head);
    assert.doesNotMatch(page, /[{}]/.exec(textOf(page)) ? /./ : /(?!)/, 'a field that was not filled in');
  }
  assert.deepEqual(legalText('status: final 2026-12-26\ntitle: T\n\n# A\nb'), { title: 'T', from: '2026-12-26', body: '# A\nb' });
  assert.throws(() => legalText('status: soon\ntitle: T\n\nx'), /draft/);
  assert.throws(() => legalText('just text'), /begins with/);
});

test('every part of Privacy and Terms has an address of its own: /privacy#delete-my-account', () => {
  const text = '# Who we are\nA.\n\n# Delete my account\nWrite to {mail}.\n\n# {name}: 3 rules & more\nB.\n\n# हमारे नियम\nC.';
  const heads = legalHtml(made().site, text).match(/<h2[^>]*>.*?<\/h2>/g);
  assert.deepEqual(heads, ['<h2 id="who-we-are">Who we are</h2>', '<h2 id="delete-my-account">Delete my account</h2>', '<h2 id="3-rules-more">Kelpvarn: 3 rules &amp; more</h2>', '<h2>हमारे नियम</h2>']);
  assert.throws(() => legalHtml(made().site, '# Your data\nA.\n\n# Your data\nB.'), /two parts called "Your data"/);
});

test('the name fills the screen, long or short, and never runs over the edge', () => {
  assert.deepEqual(headline('NAME'), { html: 'NAME', lines: 1, vw: 30, px: 230 });
  const long = headline('Kelpvarn Riverside');
  assert.equal(long.lines, 2);
  assert.equal(long.html, 'Kelpvarn<br>Riverside');
  for (const n of ['Io', 'Kelpvarn', 'Kelpvarnenburg', 'Kelpvarn Riverside', 'A & B Fight']) {
    const h = headline(n);
    assert.ok(h.vw <= 30 && h.vw >= 8 && h.px <= 230, `${n}: ${JSON.stringify(h)}`);
  }
  assert.match(headline('A & B').html, /A &amp; B/);
});

test('a long name, address, handle or file name goes on in the next line, never past the edge of a narrow phone', () => {
  const css = read('pages/site.css');
  assert.match(css, /\nbody\{[^}]*overflow-wrap:break-word/, 'every text inherits it');
  assert.match(css, /\n\.top \.name span\{[^}]*overflow-wrap:anywhere/, 'in the bar on top it makes room for the word beside it');
  // the words of a command stay whole while they fit into a line, and only then
  assert.match(css, /\ncode span\{display:inline-block;max-width:100%\}/);
  assert.doesNotMatch(css, /code span[^{]*\{[^}]*nowrap/);
  // what never breaks is short and our own: the name on top (its size follows its length), a button, a telephone number
  const nowrap = [...css.matchAll(/([^{}\n]+)\{[^}]*white-space:nowrap/g)].map((m) => m[1]);
  assert.deepEqual(nowrap, ['.nb', '.off,.skip', '.title h1']);
});

test('five pictures and four features, each a short true sentence', () => {
  assert.equal(SHOTS.length, 5);
  assert.equal(FEATURES.length, 4);
  for (const [, alt, text] of SHOTS) assert.ok(alt.length > 20 && text.length < 45, text);
  for (const [t, d] of FEATURES) assert.ok(t.length < 30 && d.length < 170, t);
});

test('a phone loads one main picture, never both, and the numbers of the file break in even lines', () => {
  const page = html(made(), '/');
  const loads = [...page.matchAll(/<link rel="preload" href="([^"]+)" as="image" type="image\/webp" media="([^"]+)"/g)].map((m) => [m[1], m[2]]);
  assert.equal(loads.length, 2);
  assert.equal(loads[0][1], `not all and ${WIDE}`, 'the phone picture is for every screen that does not get the wide one');
  assert.equal(loads[1][1], WIDE);
  assert.ok(page.includes(`<source media="${WIDE}" srcset="${loads[1][0]}"`), 'the page shows what was loaded early');
  assert.ok(page.includes(`<img src="${loads[0][0]}"`));
  const css = read('pages/site.css');
  assert.ok(css.includes(`@media ${WIDE.replace(/: /g, ':')}{.first picture img{`), 'the style sheet asks the same question');
  assert.match(css, /\.numbers \.sha\{max-width:16\.5ch\}/);
  assert.match(css, /\.numbers \.key\{max-width:24\.5ch\}/);
});
