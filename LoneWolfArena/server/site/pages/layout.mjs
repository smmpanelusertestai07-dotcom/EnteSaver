// What every page of the site has: the head with its tags, the bar on top, the foot, and the small
// pieces that several pages use. Plain functions that give HTML text; tools/build.mjs writes the
// files. s is the site (src/brand.js siteOf) with its files: s.at(name) is the address of a picture,
// a font or the style sheet, s.size(name) its width and height.
//
// No page has a script, a cookie or anything from another server (src/headers.js PAGE_CSP).

const ENT = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
export const esc = (v) => String(v).replace(/[&<>"']/g, (c) => ENT[c]);

// A mail address stands between these two marks: Cloudflare's "email obfuscation" would write a
// script in its place, which our pages do not run, and nobody could read the address.
export const mail = (s) => `<!--email_off--><a href="mailto:${esc(s.mail)}">${esc(s.mail)}</a><!--/email_off-->`;

// "1 vs 1", "90 MB", "27 December" and "Android 7.1" never break at the end of a line
const AFTER = /(\d) (MB|AM|PM|days|hours|January|February|March|April|May|June|July|August|September|October|November|December)\b/g;
export const nb = (t) => t.replace(/(\d) (vs) (\d)/g, '$1\u00a0$2\u00a0$3').replace(AFTER, '$1\u00a0$2').replace(/(Android|Version) (\d)/g, '$1\u00a0$2');

export const place = (p) => `<a href="${esc(p.url)}" rel="noopener">${esc(p.label)}</a>`;
export const short = (p) => p.url.replace(/^https:\/\/(?:www\.)?/, '');

export const image = (s, name, alt, more = '') => {
  const [w, h] = s.size(name);
  return `<img src="${s.at(name)}" width="${w}" height="${h}" alt="${esc(alt)}"${more}>`;
};

export const facts = (s) => nb(`Version ${esc(s.app.version)}, ${esc(s.app.size)}, Android ${esc(s.app.android)} or newer`);

// The one thing to do on this site, for each of its three states (src/brand.js STATES).
export function action(s, again = false) {
  if (s.state === 'live') {
    return `<a class="button" href="/get" rel="nofollow">DOWNLOAD</a>
<p class="facts">${facts(s)}</p>`;
  }
  const news = s.telegram ? `<a class="button" href="${esc(s.telegram.url)}" rel="noopener">NEWS ON TELEGRAM</a>` : '';
  if (s.state === 'paused') {
    return `<p class="day"><strong>The download is paused.</strong> We are working on our server. The button is back here as soon as that is done.</p>
${news}`;
  }
  const when = s.launch.text ? `${again ? 'The download opens here on' : 'Comes out on'} <strong>${nb(esc(s.launch.text))}</strong>` : `<strong>${again ? 'The download opens here soon' : 'Comes out soon'}</strong>`;
  return `<p class="day">${when}</p>
${news}
<p class="facts">${nb(`${esc(s.app.size[0].toUpperCase() + s.app.size.slice(1))}, for Android ${esc(s.app.android)} or newer`)}</p>`;
}

const head = (s, p) => {
  const url = `${s.origin}${p.path}`;
  const share = `${s.origin}/share-1200x630.jpg`;
  const open = p.index !== false;
  return `<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>${esc(p.title)}</title>
<meta name="description" content="${esc(p.description)}">
${open ? `<link rel="canonical" href="${esc(url)}">
<meta name="robots" content="index, follow, max-image-preview:large, max-snippet:-1, max-video-preview:-1">` : '<meta name="robots" content="noindex">'}
<meta name="theme-color" content="#0e2329">
<meta name="color-scheme" content="dark">
<link rel="icon" href="/favicon.ico" sizes="48x48">
<link rel="icon" href="/icon.svg" type="image/svg+xml">
<link rel="apple-touch-icon" href="/icon-180.png">
<link rel="manifest" href="/site.webmanifest">
${p.preload || ''}<link rel="preload" href="${s.at('khand-700.woff2')}" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="${s.at('site.css')}">
${open ? `<meta property="og:type" content="website">
<meta property="og:site_name" content="${esc(s.name)}">
<meta property="og:title" content="${esc(p.shareTitle || p.title)}">
<meta property="og:description" content="${esc(p.shareText || p.description)}">
<meta property="og:url" content="${esc(url)}">
<meta property="og:image" content="${esc(share)}">
<meta property="og:image:width" content="1200">
<meta property="og:image:height" content="630">
<meta property="og:image:alt" content="${esc(s.name)} players in a fight">
<meta property="og:locale" content="en_IN">
<meta name="twitter:card" content="summary_large_image">
` : ''}${p.data ? `<script type="application/ld+json">${JSON.stringify(p.data).replace(/</g, '\\u003c')}</script>\n` : ''}`;
};

const foot = (s) => `<footer class="foot">
<div class="wrap">
<p class="who"><strong>${esc(s.name)}</strong> is made by ${esc(s.studio)}.</p>
<nav aria-label="All pages"><ul>
<li><a href="/">Home</a></li><li><a href="/support">Help</a></li><li><a href="/check">Check your file</a></li><li><a href="/privacy">Privacy</a></li><li><a href="/support#contact">Contact and complaints</a></li><li><a href="/terms">Terms</a></li>
</ul></nav>
${s.places.length ? `<nav aria-label="${esc(s.name)} elsewhere"><ul>
${s.places.map((p) => `<li>${place(p)}</li>`).join('')}
</ul></nav>` : ''}
</div>
</footer>`;

export const page = (s, p) => `<!DOCTYPE html>
<html lang="en-IN">
<head>
${head(s, p)}</head>
<body class="${p.kind}">
<a class="skip" href="#main">Go to the text</a>
<header class="top">
<a class="name" href="/"><img src="/icon.svg" width="34" height="34" alt="">${p.path === '/' ? '<span class="off">Home</span>' : `<span>${esc(s.name)}</span>`}</a>
<nav aria-label="Main"><a href="/support">Help</a><a href="/check">Check your file</a></nav>
</header>
<main id="main">
${p.main}
</main>
${foot(s)}
</body>
</html>
`;

// The top of every page but the home page: its title stands in the water.
export const crest = (title, line = '') => `<div class="crest"><div class="wrap"><h1>${title}</h1></div><div class="sea" aria-hidden="true"></div></div>
${line ? `<p class="wrap lead">${line}</p>` : ''}`;
