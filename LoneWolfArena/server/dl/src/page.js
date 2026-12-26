// The landing page, /<TOKEN>/: the game's name and emblem, the hero picture, what the game is, real
// screenshots, what is new, the current build (version, size, date, SHA-256, and the SHA-256 of the
// certificate it is signed with) with one big DOWNLOAD, how to install it on Android, and TERMS AND
// PRIVACY. One HTML document with the style sheet, fonts and pictures of site/ (src/assets.js; the
// look: site/site.css, design/SERVER.txt WEB LOOK); no script, nothing from anywhere else, no
// social-share tags. Every link is relative to /<TOKEN>/, so the token is never written into the
// page.
//
// TWO STATES, which the build's version tells (isPublic). Up to LAST_PRIVATE a build is the old game's, a
// private test for those who have the link: the page says so, and asks not to share it. A newer one is the
// public release, the new game's: then nothing here speaks of a private test, and the page names the Android
// that game needs and leaves out what it does not have. With no build to offer the words stay those of the
// private test. The pictures (site/) are the same in both.
//
// NO MONEY TALK: the game has paid features, and a page that promotes a money game is not allowed.
// This page presents the game as a game (the arena, the modes, the outfits, friends) and never
// mentions coins, prizes, winning cash, withdrawals, rupees or earning (dl/test/page.test.mjs checks
// every character of it against build.js MONEY_RE; the notes from the manifest are filtered by it too).
import { LEGAL } from './legal_texts.js';
import { ASSETS } from './assets.js';
import { istDay } from './count.js';

const esc = (s) =>
  String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

// a file of site/ by its name, with its hash (src/app.js: the long cache)
export function src(name) {
  const a = ASSETS[name];
  if (!a) throw new Error(`site/${name} is not in src/assets.js`);
  return `s/${name}?v=${a[2]}`;
}

// 78635212 -> "78.6 MB" (as Android shows file sizes: 1 MB = 1,000,000 bytes)
export function sizeText(bytes) {
  if (bytes < 1e6) return `${Math.max(1, Math.round(bytes / 1e3))} KB`;
  return `${(bytes / 1e6).toFixed(1)} MB`;
}

// the SHA-256 in groups of 8 that a line may end between (<wbr>: nothing between them when it is
// copied), so a phone shows it as even lines to compare, never with a stray 2 characters at the end
export const shaText = (hex) => hex.match(/.{1,8}/g).map(esc).join('<wbr>');

// The SHA-256 of the release signing certificate, the same for every build the site offers (what
// "apksigner verify --print-certs" prints for a release APK: "Signer #1 certificate SHA-256
// digest"). It is public: anyone can read it from the APK. It is written here, in the Worker's own
// code, not taken from the manifest: what the page shows does not come from the store the file
// comes from. Android itself installs an update only over a build signed with the same key.
export const SIGNING_CERT_SHA256 = '5083e7479cc27806a62abb04fe370c4780a3b57c7dce70d37449b52e7743e2b6';

// The old game's last release. dl/test/page.test.mjs holds it to the new game's list of them.
export const LAST_PRIVATE = '1.14.1';

// Is a build with this version the public release? Three plain numbers above LAST_PRIVATE; a version with
// a tag ("1.15.0-trial") is a test.
export function isPublic(version) {
  if (!/^\d+\.\d+\.\d+$/.test(version)) return false;
  const [a, b] = [version, LAST_PRIVATE].map((v) => v.split('.').map(Number));
  const i = a.findIndex((n, k) => n !== b[k]);
  return i >= 0 && a[i] > b[i];
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

// unix ms -> "5 Dec 2026", the date in India
export function dateText(ms) {
  const d = new Date(istDay(ms) * 86400000);
  return `${d.getUTCDate()} ${MONTHS[d.getUTCMonth()]} ${d.getUTCFullYear()}`;
}

// [file (site/<name>.webp, and -s.webp: 640 px wide), caption, what it shows]. The pictures are
// remade from the game (dl/tools/make_site.py) whenever it changes, so a caption and a description
// say what kind of screen it is, never what is on it now (no gun, outfit or map names, no counts).
export const SHOTS = [
  ['shot-fight', 'IN THE FIGHT', 'A fight in the arena, with the joystick, the fire button and the minimap on screen'],
  ['shot-squad', 'WITH YOUR SQUAD', 'The lobby with a squad of friends, ready to start a match'],
  ['shot-pick', 'PICK THE GUN', 'Picking the gun for the next rounds'],
  ['shot-victory', 'VICTORY!', 'The VICTORY! screen at the end of a match you won'],
  ['shot-results', 'MATCH RESULTS', 'The match results: rounds, kills and damage for every player'],
  ['shot-wardrobe', 'THE WARDROBE', 'The WARDROBE, where you pick your outfit'],
];

// What the game is, in the game's own words (DUEL, DUO, SQUAD, TRAINING GROUND, SHIELD WALL, FRAG,
// MEDKIT, SAFE ZONE, PLAY WITHOUT INTERNET, WARDROBE, NAME CARD). Its rules are named only where they hold for good: five rounds
// (autoload/game.gd ROUNDS_TO_WIN) and a gun pick every two (scripts/round_rules.gd PICK_ROUNDS),
// both checked by dl/test/page.test.mjs; no counts or names of guns and outfits, which change.
export const FEATURES = [
  ['i-target', 'LONE WOLF', '1 vs 1 against real players online, first to five rounds. Warm up against bots in TRAINING GROUND.'],
  ['i-team', 'PLAY WITH FRIENDS', 'Challenge a friend to a DUEL, or team up in DUO and SQUAD. Voice and text chat are built in.'],
  ['i-gun', 'PICK THE GUN', 'Every two rounds, one side picks the gun you both use. The pick takes turns.'],
  ['i-shield', 'SHIELD WALL & FRAG', 'Put up a SHIELD WALL for cover and throw a FRAG. Heal up with a MEDKIT while the SAFE ZONE closes in.'],
  ['i-wifi', 'PLAY WITHOUT INTERNET', 'Two phones on the same Wi‑Fi or hotspot can play each other. No internet needed.'],
  ['i-shirt', 'MAKE IT YOURS', 'Pick an outfit in the WARDROBE, set up your NAME CARD, and put the controls where you like.'],
];
const OLD_GAME_ONLY = 'PLAY WITHOUT INTERNET'; // (the new game does not show it)
// The new game's zone is water, and THE FLOOD is what its loading screen and its help call it.
const inTheNewGame = (text) => text.replace('while the SAFE ZONE closes in', 'while THE FLOOD rises');

// Our own icons (24 x 24, drawn with the current text colour).
const SPRITE = `<svg class="sprite" xmlns="http://www.w3.org/2000/svg" aria-hidden="true" focusable="false">
<symbol id="i-down" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3.5v11M7.5 10l4.5 4.5 4.5-4.5M4.5 16.5v1.5a2 2 0 0 0 2 2h11a2 2 0 0 0 2-2v-1.5"/></symbol>
<symbol id="i-target" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round"><circle cx="12" cy="12" r="7"/><path d="M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5"/><circle cx="12" cy="12" r="1.5" fill="currentColor" stroke="none"/></symbol>
<symbol id="i-team" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><circle cx="9" cy="8" r="3.3"/><path d="M2.8 20c0-3.7 2.8-6.2 6.2-6.2s6.2 2.5 6.2 6.2"/><circle cx="17.2" cy="8.8" r="2.6"/><path d="M16 13.9c3 .2 5.2 2.4 5.2 5.9"/></symbol>
<symbol id="i-gun" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M21 6.5H4.5L3 8v3.2h2.8L4.2 18.8c-.1.4.2.7.6.7h3.4c.3 0 .6-.2.7-.5l1.2-4.6h2.2c.6 0 1-.4 1-1v-2.4H21z"/><path d="M9.8 11.2v3.2"/></symbol>
<symbol id="i-shield" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M12 2.8l7.5 3v5.4c0 4.7-3.1 8.4-7.5 10-4.4-1.6-7.5-5.3-7.5-10V5.8z"/><path d="M12 7v10M7.8 10.5h8.4"/></symbol>
<symbol id="i-wifi" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round"><path d="M2.5 9.2a14 14 0 0 1 19 0M5.6 12.6a9.4 9.4 0 0 1 12.8 0M8.7 16a5 5 0 0 1 6.6 0"/><circle cx="12" cy="19.3" r="1.4" fill="currentColor" stroke="none"/></symbol>
<symbol id="i-shirt" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M8.2 3.2L3 6.3l2.1 4.3 2.4-1.2V21h9V9.4l2.4 1.2L21 6.3l-5.2-3.1c-.6 1.8-2 3-3.8 3s-3.2-1.2-3.8-3z"/></symbol>
<symbol id="i-check" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M12 2.8l7.5 3v5.4c0 4.7-3.1 8.4-7.5 10-4.4-1.6-7.5-5.3-7.5-10V5.8z"/><path d="M8.6 12.1l2.4 2.4 4.6-4.8"/></symbol>
<symbol id="i-update" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><path d="M19.5 10.5A7.7 7.7 0 0 0 5.6 7.2L4 9M4 4.5V9h4.5M4.5 13.5a7.7 7.7 0 0 0 13.9 3.3L20 15M20 19.5V15h-4.5"/></symbol>
<symbol id="i-arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M4.5 12h15M13.5 6l6 6-6 6"/></symbol>
<symbol id="i-phone" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="6.5" y="2.5" width="11" height="19" rx="2.6"/><path d="M10.5 18.3h3"/></symbol>
<symbol id="i-expand" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M14.5 4h5.5v5.5M20 4l-6.5 6.5M9.5 20H4v-5.5M4 20l6.5-6.5"/></symbol>
</svg>`;

// The install steps, in the words Android and the browser show (Download anyway, Open, Settings,
// Allow from this source, Install; Unknown sources on Android 7, the oldest the game installs on).
// With no build to download, the first step points at the notice at the top instead, and the Play
// Protect box names no SHA-256.
const STEPS = [
  ['DOWNLOAD', 'Tap DOWNLOAD. If your browser asks whether to keep the file, tap Download anyway.'],
  ['OPEN IT', 'When it has finished, tap Open. Or find it in Files, under Downloads.'],
  ['ALLOW IT ONCE', 'The first time, Android stops the install. Tap Settings, turn on Allow from this source, then go back. On Android 7 the switch is called Unknown sources.'],
  ['INSTALL', 'Tap Install. Then open Wolf Arena and play.'],
];
const STEP1_NONE = 'Nothing to download right now: see the notice at the top. When DOWNLOAD is back, tap it. If your browser asks whether to keep the file, tap Download anyway.';
const playProtect = (pub) => `Play Protect may warn you or offer a scan, because the game is not from the Play Store. That is normal for ${pub ? 'a game from a website' : 'a test build'}. If it stops the install, tap More details, then Install anyway.`;
const PLAY_PROTECT_SHA = ' The SHA-256 below lets you check that the file is ours.';
const UPDATING = 'Install the new file over the old game: do not uninstall it first. Your profile, outfits, friends and settings all stay. Uninstalling deletes them from the phone.';

// TERMS AND PRIVACY: what this site is and what it keeps (SERVER.txt DOWNLOAD SITE, THE COUNTER; true
// to the game's own Terms of Use and Privacy Notice, scripts/login.gd, which the game shows under
// SETTINGS > ACCOUNT: dl/test/page.test.mjs checks that these names and that place are still the game's).
const GAME_TERMS = "When you play, the game's own Terms of Use and Privacy Notice apply. Find them in the game under SETTINGS > ACCOUNT.";
export const TERMS = [
  'This is a private test build of Wolf Arena, for your own use.',
  'Please do not share this link or the file.',
  'The game comes as it is: a test build can have bugs.',
  GAME_TERMS,
];
export const TERMS_PUBLIC = [
  'The game comes as it is: a new game can have bugs. Tell us in the game: SETTINGS > ACCOUNT > SUPPORT.',
  GAME_TERMS,
];
export const PRIVACY = [
  'This site keeps one thing: how many times each build was downloaded, per day.',
  'Nothing about who downloads it: no cookies, no device details.',
  'Like any website, it sees your IP address while it sends you the page or the file, and does not keep it.',
  'No ads, no trackers, and nothing loaded from other sites.',
  'This page is not in search engines. Only people with the link can open it.',
];

// THE GAME'S OWN PRIVACY AND TERMS, on pages of their own beside the small print (/<TOKEN>/privacy and /<TOKEN>/terms: a true
// text calls everything by its name, which the page that offers an app does not: build.js MONEY_WORDS). For the game as people
// have it today its own notice, inside the game, holds; what the server keeps since and that notice does not say yet stands
// here (PHONE_CODE, the same sentence as in LoneWolfArena/legal/privacy_en.txt: the server writes it for every version of the
// game). Under it the whole new texts, as soon as they are final (legal_texts.js); /terms is there only then.
export const PHONE_CODE = 'Copy of your progress only this phone can open, a code for the phone and its player IDs, for reinstalls and lost coins: until DELETE MY DATA.';
const TODAY = [
  'For the game as you have it today, its own Privacy Notice holds: in the game, SETTINGS > ACCOUNT.',
  'Our server now also keeps something that notice does not name yet:',
  PHONE_CODE,
  'DELETE MY DATA is in the game under SETTINGS > ACCOUNT. It deletes the copy and the code too.',
];
const OFFICER_LATER = '(the name follows with the launch)'; // (as the website and the game say it)

// The width a screenshot is shown at, as site.css lays the strip out (.gallery: 84 % of the screen
// less its 16 px sides on a phone, 46 % from 640 px, three columns of the page's width from 960):
// the browser takes the smallest file that is sharp there, so most phones get the 960 px one.
const SHOT_SIZES = '(min-width: 1212px) 377px, (min-width: 960px) calc((100vw - 80px) / 3), (min-width: 640px) calc(46vw - 15px), calc(84vw - 27px)';

// an icon of the sprite; the words beside it say what it means, so screen readers skip it
const icon = (id, cls = 'ic') => `<svg class="${cls}" aria-hidden="true"><use href="#${id}"/></svg>`;

// A part of the page: its eyebrow and h2 (title: HTML, escaped by the caller), then its body, in the
// page's width; `after` runs outside that width (the screenshot strip goes from edge to edge).
function section(id, eyebrow, title, body, { cls = '', narrow = false, after = '' } = {}) {
  return `<section class="sec${cls && ` ${cls}`}" id="${id}" aria-labelledby="${id}-h">
<div class="wrap${narrow ? ' narrow' : ''}"><p class="eyebrow">${eyebrow}</p><h2 id="${id}-h">${title}</h2>${body}</div>${after}
</section>`;
}

// What the page offers: the current build with what it says of it (pub: it is the public release), or
// null (nothing published, or the manifest could not be read)
function offerOf(m) {
  const b = m?.cur;
  if (!b) return null;
  const ver = b.version || '';
  const size = sizeText(b.size);
  return { b, ver, size, pub: isPublic(ver), label: `Download Wolf Arena${ver ? ` ${ver}` : ''} for Android, ${size}` };
}

// DOWNLOAD: a relative link to the file, so the browser saves it under its own name. The small one
// of the top bar, or the big one with the version and the size.
function download(d, big) {
  const a = `<a class="btn btn-${big ? 'xl' : 's'}" href="${esc(d.b.name)}" download aria-label="${esc(d.label)}">${icon('i-down')}`;
  if (!big) return `${a}DOWNLOAD</a>`;
  return `${a}<span class="btn-t"><b>DOWNLOAD</b><small>${d.ver ? `${esc(d.ver)} · ` : ''}${d.size} · APK</small></span></a>`;
}

// the Android the build needs, the oldest its game is made for
const needs = (d) => `Android ${d?.pub ? '7.1' : '7.0'} or newer`;

// nothing to download: a notice in the big DOWNLOAD's place
function notice(down) {
  const [title, text] = down
    ? ['BACK IN A MOMENT', 'The download is not available right now. Try again in a minute.']
    : ['NEW BUILD ON THE WAY', 'The download is being updated. Check again in a few minutes.'];
  return `<p class="soon" role="status"><b>${title}</b><span>${text}</span></p>`;
}

function head(title = 'Download for Android') {
  return `<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="robots" content="noindex, nofollow, noarchive, nosnippet, noimageindex">
<meta name="referrer" content="no-referrer">
<meta name="color-scheme" content="dark">
<meta name="theme-color" content="#0e0b12">
<meta name="format-detection" content="telephone=no">
<title>Wolf Arena · ${title}</title>
<link rel="icon" type="image/png" href="${src('icon.png')}">
<link rel="preload" href="${src('bebas.woff2')}" as="font" type="font/woff2" crossorigin>
<link rel="preload" href="${src('rajdhani-700.woff2')}" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="${src('site.css')}">
</head>`;
}

function topBar(d) {
  return `<header class="top"><div class="wrap top-in"><a class="brand" href="#top"><img src="${src('emblem.webp')}" alt="" width="36" height="36"><span>WOLF ARENA</span></a><nav class="nav" aria-label="On this page"><a href="#game">THE GAME</a><a href="#shots">SCREENSHOTS</a><a href="#install">INSTALL</a></nav>${d ? download(d, false) : ''}</div></header>`;
}

const heroArt = () => `<picture class="hero-art"><source media="(max-width: 719px)" srcset="${src('hero-m.webp')}" width="1080" height="1080"><img src="${src('hero.webp')}" alt="A Wolf Arena fighter, ready for the next round" width="1920" height="1080" fetchpriority="high"></picture>`;

function hero(d, down) {
  return `<section class="hero" id="top" aria-labelledby="top-h">
${heroArt()}
<div class="wrap hero-in">
<div class="hero-copy">
<img class="hero-logo" src="${src('emblem.webp')}" alt="" width="132" height="132">
<p class="eyebrow">FOR ANDROID${d?.ver ? ` · VERSION ${esc(d.ver)}` : ''}</p>
<h1 id="top-h">WOLF ARENA</h1>
<p class="lede">Fast gunfights, one round at a time. Take on real players 1 vs 1, ${d?.pub ? 'or team up with your friends' : 'team up with your friends, or play the friend next to you with no internet'}.</p>
${d ? download(d, true) : notice(down)}
<p class="fine">${icon('i-phone')}${needs(d)} · <a href="#install">How to install</a></p>
</div>
</div>
</section>`;
}

function features(d) {
  const items = FEATURES.filter(([, title]) => !(d?.pub && title === OLD_GAME_ONLY)).map(([id, title, text]) => `<li class="card">${icon(id, 'feat-ic')}<h3>${esc(title)}</h3><p>${esc(d?.pub ? inTheNewGame(text) : text)}</p></li>`);
  return section('game', 'THE GAME', 'HOW YOU PLAY', `<ul class="features">${items.join('')}</ul>`);
}

// A screenshot: shown at the width of the strip (or the grid), in the size of its three (640, 960,
// 1200 px: dl/tools/make_site.py) that the screen needs, and a link to its 1200 px file, so a tap
// opens it full size to read (the browser's own picture view: no script, nothing more loaded than
// the picture itself). None is in the first view, so all are lazy: the browser fetches each when
// the page is near it, and how near is its own choice. Chrome looks 1250 px ahead on a 4G-class
// link but 2500 px on a slower one, and the strip starts about 1,400 to 1,600 px below a phone's
// first screen: there a phone fetches all six with the page, which page.test.mjs keeps under the
// owner's ~300 KB.
function shot([name, caption, alt]) {
  const big = src(`${name}.webp`);
  const set = `${src(`${name}-s.webp`)} 640w, ${src(`${name}-m.webp`)} 960w, ${big} 1200w`;
  return `<li><figure class="shot"><a class="shot-a" href="${big}"><img src="${big}" srcset="${set}" sizes="${SHOT_SIZES}" width="1200" height="554" alt="${esc(alt)}" loading="lazy" decoding="async">${icon('i-expand', 'shot-zoom')}</a><figcaption>${esc(caption)}</figcaption></figure></li>`;
}

function screenshots() {
  const swipe = `<p class="swipe" aria-hidden="true">Swipe for more. Tap a picture to see it full size.${icon('i-arrow')}</p>`;
  const strip = `<ul class="gallery" tabindex="0" aria-label="Screenshots">${SHOTS.map(shot).join('')}</ul>`;
  return section('shots', 'SCREENSHOTS', 'SEE IT IN ACTION', swipe, { cls: 'sec-shots', after: strip });
}

// WHAT'S NEW: the build's notes (build.js has kept out any line with a money word); none, no section
function whatsNew(d) {
  if (!d || !d.b.notes.length) return '';
  const notes = d.b.notes.map((n) => `<li>${esc(n)}</li>`).join('');
  return section('new', 'UPDATE', `WHAT&#39;S NEW${d.ver ? ` IN ${esc(d.ver)}` : ''}`, `<ul class="notes">${notes}</ul>`, { narrow: true });
}

const callout = (id, title, text) => `<div class="callout">${icon(id, 'callout-ic')}<div><h3>${esc(title)}</h3><p>${esc(text)}</p></div></div>`;

function install(d) {
  const steps = STEPS.map(([title, text], i) => `<li class="card"><span class="num" aria-hidden="true">${i + 1}</span><h3>${esc(title)}</h3><p>${esc(i === 0 && !d ? STEP1_NONE : text)}</p></li>`);
  const notes = callout('i-check', 'PLAY PROTECT WARNING?', playProtect(d?.pub) + (d ? PLAY_PROTECT_SHA : '')) + callout('i-update', 'UPDATING?', UPDATING);
  return section('install', 'INSTALL', 'INSTALL IN FOUR STEPS', `<ol class="steps">${steps.join('')}</ol><div class="install-notes">${notes}</div>`);
}

// THIS BUILD: the short facts (4; a build of the first pack.sh has no date, a bare one no version
// either: then the grid is told it has 3 or 2), then the file, its SHA-256, the SHA-256 of the
// certificate it is signed with, and DOWNLOAD again
function buildCard(d) {
  if (!d) return '';
  const { b, ver } = d;
  const short = [ver && ['VERSION', esc(ver)], b.date && ['RELEASED', dateText(b.date)], ['SIZE', d.size], ['NEEDS', needs(d)]].filter(Boolean);
  const facts = short.map(([k, v]) => `<div><dt>${k}</dt><dd>${v}</dd></div>`).join('');
  const sha = (k, hex) => `<div class="wide"><dt>${k}</dt><dd><code class="sha">${shaText(hex)}</code></dd></div>`;
  const file = `<div class="wide"><dt>FILE</dt><dd>${esc(b.name)}</dd></div>${sha('SHA-256', b.sha256)}${sha('SIGNING CERTIFICATE SHA-256', SIGNING_CERT_SHA256)}`;
  return `<section class="sec sec-build" id="build" aria-labelledby="build-h">
<div class="wrap narrow"><div class="build-card"><div class="build-head"><img src="${src('emblem.webp')}" alt="" width="64" height="64" loading="lazy" decoding="async"><div><p class="eyebrow">THIS BUILD</p><h2 id="build-h">WOLF ARENA${ver ? ` ${esc(ver)}` : ''}</h2></div></div><dl class="facts${short.length < 4 ? ` facts-${short.length}` : ''}">${facts}${file}</dl>${download(d, true)}</div></div>
</section>`;
}

function legal(d) {
  const part = (id, title, lines, more) => `<div class="card" id="${id}"><h3>${title}</h3><ul>${lines.map((l) => `<li>${esc(l)}</li>`).join('')}</ul>${more}</div>`;
  const link = (to, text) => `<p class="fine"><a href="${to}">${text}</a></p>`;
  return section('legal', 'THE SMALL PRINT', 'TERMS AND PRIVACY', `<div class="legal">${part('terms', 'TERMS', d?.pub ? TERMS_PUBLIC : TERMS, LEGAL ? link('terms', 'Terms of Use of the new version') : '')}${part('privacy', 'PRIVACY', PRIVACY, link('privacy', 'What the game itself keeps'))}</div>`, { narrow: true });
}

// home: where the small print stands; or its own pages (own: their names), once the page has none
function footer(home = '', own = null) {
  const link = (name, word) => (!own || own.includes(name) ? `<a href="${own ? name : `${home}#${name}`}">${word}</a>` : '');
  return `<footer class="foot"><div class="wrap foot-in"><p class="foot-brand"><img src="${src('emblem.webp')}" alt="" width="28" height="28" loading="lazy" decoding="async">WOLF ARENA</p><nav class="foot-nav" aria-label="The small print">${link('terms', 'Terms')}${link('privacy', 'Privacy')}</nav><p class="small">Fonts: Bebas Neue and Rajdhani, under the SIL Open Font License 1.1.</p></div></footer>`;
}

// The page of the game's own Privacy or Terms; null: there is no such page (yet). texts: legal_texts.js (tests: another).
// home: the website's address once the game lives there (homeOf): what stood in the small print of this link then stands here.
export function renderLegal(name, texts = LEGAL, home = '') {
  const t = texts?.[name];
  if (!t && name !== 'privacy') return null;
  const card = (title, lines) => `<div class="card"><h3>${esc(title)}</h3>${lines.map((l) => `<p>${esc(l.replace('{OFFICER}', OFFICER_LATER))}</p>`).join('')}</div>`;
  const parts = [
    ...(name === 'privacy' ? [card('THE GAME TODAY', TODAY)] : []),
    ...(name === 'privacy' && home ? [card('THIS LINK', PRIVACY)] : []),
    ...(t ? [card(`THE NEW VERSION, FROM ${t.from.split('-').reverse().join('.')}`, [t.note]), ...t.parts.map(([h, lines]) => card(h, lines))] : []),
  ];
  return `<!doctype html>
<html lang="en">
${head()}
<body>
<main id="main">
${section('legal', 'THE SMALL PRINT', t ? esc(t.title) : 'PRIVACY', `<div class="legal">${parts.join('')}</div><p class="fine"><a href="./">Back to the page</a></p>`, { narrow: true })}
</main>
${footer('./', home ? ownPages(texts) : null)}
</body>
</html>
`;
}

// THE GAME'S NEW HOME: "https://<domain>" of the website (the domain of ../../site/brand.json), written here in the hour the
// public game is out, before the settings update_url and min_version_code. The game people have today opens no address but this
// link, so the page then stays as the way there: one line and one button; beside them only the small print, on its own pages.
// '': the page offers the file. The way back: npx wrangler rollback -c dl/wrangler.toml
export const NEW_HOME = '';
const HOME_RE = /^https:\/\/(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,24}$/;
// (env.NEW_HOME: the tests' own; a value that is not a website's bare address counts as none)
export const homeOf = (env) => {
  const said = env?.NEW_HOME ?? NEW_HOME;
  return typeof said === 'string' && HOME_RE.test(said) ? said : '';
};
const ownPages = (texts = LEGAL) => ['terms', 'privacy'].filter((n) => n === 'privacy' || texts?.[n]);

export function renderMoved(home) {
  return `<!doctype html>
<html lang="en">
${head('The game has a new home')}
<body>
<main id="main">
<section class="hero" id="top" aria-labelledby="top-h">
${heroArt()}
<div class="wrap hero-in">
<div class="hero-copy">
<img class="hero-logo" src="${src('emblem.webp')}" alt="" width="132" height="132">
<h1 id="top-h">WOLF ARENA</h1>
<p class="lede">The game has a new home: ${esc(home).replace('//', '//<wbr>')}</p>
<a class="btn btn-xl" href="${esc(home)}/"><span class="btn-t"><b>OPEN THE NEW PAGE</b></span></a>
</div>
</div>
</section>
</main>
${footer('', ownPages())}
</body>
</html>
`;
}

// m: the manifest ({cur, prev}) or null (nothing published, or o.down: it could not be read)
export function renderPage(m, o = {}) {
  const d = offerOf(m);
  return `<!doctype html>
<html lang="en">
${head()}
<body>
${SPRITE}
<a class="skip" href="#main">Skip to content</a>
${topBar(d)}
<main id="main">
${hero(d, o.down)}
${features(d)}
${screenshots()}
${whatsNew(d)}
${install(d)}
${buildCard(d)}
${legal(d)}
</main>
${footer()}
</body>
</html>
`;
}
