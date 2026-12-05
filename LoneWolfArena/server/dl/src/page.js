// The landing page, /<TOKEN>/: the game's name and emblem, the hero picture, what the game is, real
// screenshots, what is new, the current build (version, size, date, SHA-256) with one big DOWNLOAD,
// and how to install it on Android. One HTML document with the style sheet, fonts and pictures of
// site/ (src/assets.js); no script, nothing from anywhere else, no social-share tags. Every link is
// relative to /<TOKEN>/, so the token is never written into the page.
//
// NO MONEY TALK: the game has paid features, and a page that promotes a money game is not allowed.
// This page presents the game as a game (the arena, the modes, the outfits, friends) and never
// mentions coins, prizes, winning cash, withdrawals, rupees or earning (dl/test/page.test.mjs checks
// every word of it against build.js MONEY_RE; the notes from the manifest are filtered by it too).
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

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

// unix ms -> "5 Dec 2026", the date in India
export function dateText(ms) {
  const d = new Date(istDay(ms) * 86400000);
  return `${d.getUTCDate()} ${MONTHS[d.getUTCMonth()]} ${d.getUTCFullYear()}`;
}

// [file (site/<name>.webp, and -s.webp: 640 px wide), caption, what it shows]
export const SHOTS = [
  ['shot-fight', 'IN THE FIGHT', 'A round in the warehouse arena: a headshot takes out the opponent behind the crates, with the minimap, the joystick and the fire button around'],
  ['shot-squad', 'WITH YOUR SQUAD', 'The lobby with a squad of four friends side by side, ready to start a match together'],
  ['shot-pick', 'PICK THE GUN', 'Before the round: twelve guns to pick from, from the M4A1 to the KAR98K, the same one for both fighters'],
  ['shot-victory', 'VICTORY!', 'The victory screen after an online LONE WOLF match: the winner, last one standing'],
  ['shot-results', 'MATCH RESULTS', 'The match results: both sides with their rounds, kills, damage, headshots and accuracy'],
  ['shot-wardrobe', 'THE WARDROBE', 'The wardrobe: five outfits to pick from, the fighter shown in NEON STRIKER'],
];

const FEATURES = [
  ['i-target', 'LONE WOLF', 'Real players online, 1 vs 1, first to five rounds. Warm up against bots in TRAINING GROUND.'],
  ['i-team', 'PLAY WITH FRIENDS', 'DUEL a friend, or team up in DUO and SQUAD. Push-to-talk voice and chat are built in.'],
  ['i-gun', 'PICK THE GUN', 'Twelve guns. Every two rounds a side picks the one you both carry, with the WREN 9 sidearm and your fists.'],
  ['i-shield', 'SHIELD WALL & FRAG', 'Throw up frozen-foam cover, lob a FRAG and heal up while the safe zone closes in.'],
  ['i-wifi', 'NO INTERNET? STILL ON', 'Two phones on the same Wi-Fi or hotspot can play each other with no internet at all.'],
  ['i-shirt', 'MAKE IT YOURS', 'Outfits in the wardrobe, your own name card and a HUD you lay out your way.'],
];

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

// the install steps; the first one with no build to download (the notice at the top says why)
const STEPS = [
  ['DOWNLOAD', 'Tap DOWNLOAD. If your browser asks whether to keep the file, tap Download anyway.'],
  ['OPEN IT', 'Tap Open when it has finished, or find it in Files, under Downloads.'],
  ['ALLOW YOUR BROWSER', 'The first time, Android asks you to let your browser install unknown apps: tap Settings, turn on Allow from this source, then go back.'],
  ['INSTALL', 'Tap Install. Then open Wolf Arena and play.'],
];
const STEP1_NONE = 'There is nothing to download right now: see the notice at the top. Once the DOWNLOAD button is back, tap it. If your browser asks whether to keep the file, tap Download anyway.';

// TERMS AND PRIVACY: what this site is and what it keeps (SERVER.txt DOWNLOAD SITE, THE COUNTER; true
// to the game's own Terms of Use and Privacy Notice, scripts/login.gd, which the game shows under
// SETTINGS > ACCOUNT: dl/test/page.test.mjs checks that these names and that place are still the game's).
export const TERMS = [
  'This is a private test build of Wolf Arena, for your own use.',
  'Please do not share this link or the file.',
  'The game comes as it is: a test build can have bugs.',
  "When you play, the game's own Terms of Use and Privacy Notice apply. Find them in the game under SETTINGS > ACCOUNT.",
];
export const PRIVACY = [
  'This site keeps one thing: how many times each build was downloaded, per day.',
  'Nothing about who downloads it: no IP address, no device details, no cookies.',
  'No ads, no trackers, and nothing loaded from other sites.',
  'This page is not in search engines. Only people with the link can open it.',
];

// A screenshot: shown at the width of the strip (or the grid), and a link to its 1200 px file, so
// a tap opens it full size to read (the browser's own picture view: no script, nothing more loaded
// than the picture itself).
function shot(name, caption, alt, i) {
  const big = src(`${name}.webp`);
  return `<li><figure class="shot"><a class="shot-a" href="${big}"><img src="${big}" srcset="${src(`${name}-s.webp`)} 640w, ${big} 1200w" sizes="(min-width: 960px) 30vw, (min-width: 640px) 46vw, 84vw" width="1200" height="554" alt="${esc(alt)}"${i < 2 ? '' : ' loading="lazy"'} decoding="async"><svg class="shot-zoom" aria-hidden="true"><use href="#i-expand"/></svg></a><figcaption>${esc(caption)}</figcaption></figure></li>`;
}

// m: the manifest ({cur, prev}) or null (nothing published, or o.down: it could not be read)
export function renderPage(m, now, o = {}) {
  const b = m?.cur || null;
  const ver = b && b.version ? b.version : '';
  const size = b ? sizeText(b.size) : '';
  const href = b ? esc(b.name) : '';
  const label = b ? `Download Wolf Arena${ver ? ` ${ver}` : ''} for Android, ${size}` : '';
  const dlBig = b
    ? `<a class="btn btn-xl" href="${href}" download aria-label="${esc(label)}"><svg class="ic" aria-hidden="true"><use href="#i-down"/></svg><span class="btn-t"><b>DOWNLOAD</b><small>${ver ? `${esc(ver)} · ` : ''}${size} · APK</small></span></a>`
    : `<p class="soon" role="status"><b>${o.down ? 'BACK IN A MOMENT' : 'NEW BUILD ON THE WAY'}</b><span>${o.down ? 'The download is not available right now. Try again in a minute.' : 'The download is being updated. Check again in a few minutes.'}</span></p>`;
  const dlTop = b ? `<a class="btn btn-s" href="${href}" download aria-label="${esc(label)}"><svg class="ic" aria-hidden="true"><use href="#i-down"/></svg>DOWNLOAD</a>` : '';
  const notes = b && b.notes.length
    ? `<section class="sec sec-new" id="new" aria-labelledby="new-h"><div class="wrap narrow"><p class="eyebrow">UPDATE</p><h2 id="new-h">WHAT&#39;S NEW${ver ? ` IN ${esc(ver)}` : ''}</h2><ul class="notes">${b.notes.map((n) => `<li>${esc(n)}</li>`).join('')}</ul></div></section>`
    : '';
  // the short facts (2 to 4: a build of the first pack.sh has no date), then the file and its SHA-256
  const short = b
    ? [
        ver ? `<div><dt>VERSION</dt><dd>${esc(ver)}</dd></div>` : '',
        b.date ? `<div><dt>RELEASED</dt><dd>${dateText(b.date)}</dd></div>` : '',
        `<div><dt>SIZE</dt><dd>${size}</dd></div>`,
        '<div><dt>NEEDS</dt><dd>Android 7.0 or newer</dd></div>',
      ].filter(Boolean)
    : [];
  const facts = b
    ? `<section class="sec sec-build" id="build" aria-labelledby="build-h"><div class="wrap narrow"><div class="buildcard"><div class="bc-head"><img src="${src('emblem.webp')}" alt="" width="64" height="64" loading="lazy" decoding="async"><div><p class="eyebrow">THIS BUILD</p><h2 id="build-h">WOLF ARENA${ver ? ` ${esc(ver)}` : ''}</h2></div></div><dl class="facts facts-${short.length}">${short.join('')}<div class="wide"><dt>FILE</dt><dd>${esc(b.name)}</dd></div><div class="wide"><dt>SHA-256</dt><dd><code class="sha">${shaText(b.sha256)}</code></dd></div></dl>${dlBig}</div></div></section>`
    : '';
  return `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<meta name="robots" content="noindex, nofollow, noarchive, nosnippet, noimageindex">
<meta name="referrer" content="no-referrer">
<meta name="color-scheme" content="dark">
<meta name="theme-color" content="#0e0b11">
<meta name="format-detection" content="telephone=no">
<title>Wolf Arena · Download for Android</title>
<link rel="icon" type="image/png" href="${src('icon.png')}">
<link rel="preload" href="${src('bebas.woff2')}" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="${src('site.css')}">
</head>
<body>
${SPRITE}
<a class="skip" href="#main">Skip to content</a>
<header class="top"><div class="wrap top-in"><a class="brand" href="#top"><img src="${src('emblem.webp')}" alt="" width="36" height="36"><span>WOLF ARENA</span></a><nav class="nav" aria-label="On this page"><a href="#game">THE GAME</a><a href="#shots">SCREENSHOTS</a><a href="#install">INSTALL</a></nav>${dlTop}</div></header>
<main id="main">
<section class="hero" id="top" aria-labelledby="top-h">
<picture class="hero-art"><source media="(max-width: 719px)" srcset="${src('hero-m.webp')}" width="1080" height="1080"><img src="${src('hero.webp')}" alt="A Wolf Arena fighter with his rifle raised in a container yard at sunset, the opponent waiting on a container behind him" width="1920" height="1080" fetchpriority="high"></picture>
<div class="wrap hero-in">
<div class="hero-copy">
<img class="hero-logo" src="${src('emblem.webp')}" alt="" width="132" height="132">
<p class="eyebrow">FOR ANDROID${ver ? ` · VERSION ${esc(ver)}` : ''}</p>
<h1 id="top-h">WOLF ARENA</h1>
<p class="lede">Fast gunfights, one round at a time. Take on real players 1 vs 1, team up with friends, or play face to face on the same Wi-Fi.</p>
${dlBig}
<p class="fine"><svg class="ic" aria-hidden="true"><use href="#i-phone"/></svg>Android 7.0 or newer · <a href="#install">How to install</a></p>
</div>
</div>
</section>
<section class="sec" id="game" aria-labelledby="game-h">
<div class="wrap"><p class="eyebrow">THE GAME</p><h2 id="game-h">EVERY ROUND IS A DUEL</h2>
<ul class="features">${FEATURES.map(([icon, title, text]) => `<li><svg class="fi" aria-hidden="true"><use href="#${icon}"/></svg><h3>${esc(title)}</h3><p>${esc(text)}</p></li>`).join('')}</ul></div>
</section>
<section class="sec sec-shots" id="shots" aria-labelledby="shots-h">
<div class="wrap"><p class="eyebrow">SCREENSHOTS</p><h2 id="shots-h">SEE IT IN ACTION</h2><p class="swipe" aria-hidden="true">Swipe for more, tap one to see it full size<svg class="ic"><use href="#i-arrow"/></svg></p></div>
<ul class="gallery" tabindex="0" aria-label="Screenshots">${SHOTS.map(([name, caption, alt], i) => shot(name, caption, alt, i)).join('')}</ul>
</section>
${notes}
<section class="sec" id="install" aria-labelledby="install-h">
<div class="wrap"><p class="eyebrow">INSTALL</p><h2 id="install-h">INSTALL IN FOUR STEPS</h2>
<ol class="steps">${STEPS.map(([title, text], i) => `<li><span class="num" aria-hidden="true">${i + 1}</span><h3>${esc(title)}</h3><p>${esc(i === 0 && !b ? STEP1_NONE : text)}</p></li>`).join('')}</ol>
<div class="notes2">
<aside class="callout"><svg class="ci" aria-hidden="true"><use href="#i-check"/></svg><div><h3>A WORD ON PLAY PROTECT</h3><p>Google Play Protect looks at every app that does not come from the Play Store, so it may offer to scan the game or say it does not know the developer. That is normal for a test build: tap More details, then Install anyway.${b ? ' The SHA-256 below lets you check that the file is ours.' : ''}</p></div></aside>
<aside class="callout"><svg class="ci" aria-hidden="true"><use href="#i-update"/></svg><div><h3>UPDATING?</h3><p>Install the new file over the game you have: do not uninstall it first. Your profile, outfits and settings stay. Uninstalling deletes the game&#39;s data on the phone.</p></div></aside>
</div></div>
</section>
${facts}
<section class="sec sec-legal" id="legal" aria-labelledby="legal-h">
<div class="wrap narrow"><p class="eyebrow">THE SMALL PRINT</p><h2 id="legal-h">TERMS AND PRIVACY</h2>
<div class="legal">${[['terms', 'TERMS', TERMS], ['privacy', 'PRIVACY', PRIVACY]].map(([id, title, lines]) => `<div class="legal-part" id="${id}"><h3>${title}</h3><ul>${lines.map((l) => `<li>${esc(l)}</li>`).join('')}</ul></div>`).join('')}</div></div>
</section>
</main>
<footer class="foot"><div class="wrap foot-in"><p class="foot-brand"><img src="${src('emblem.webp')}" alt="" width="28" height="28" loading="lazy" decoding="async">WOLF ARENA</p><nav class="foot-nav" aria-label="The small print"><a href="#terms">Terms</a><a href="#privacy">Privacy</a></nav><p class="small">Fonts: Bebas Neue and Rajdhani, under the SIL Open Font License 1.1.</p></div></footer>
</body>
</html>
`;
}
