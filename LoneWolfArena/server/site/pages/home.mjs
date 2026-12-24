// The home page, which is the download page too: picture, name, one line and the button on the first
// screen; then the trailer, five pictures, what can be played today, how to install, what we never
// do, and the button again. What it says of the game is what the app does today (Unity/Assets/
// Scripts; test/game.test.mjs reads the rules and the words there).
import { action, esc, image, nb, page, short } from './layout.mjs';

export const SHOTS = [
  ['shot-1.webp', 'Two players aim at each other across a flooded yard', 'One against one: win five rounds.'],
  ['shot-2.webp', 'Four players of one team walk towards two opponents', 'A squad of four, on team voice.'],
  ['shot-3.webp', 'Six guns on a rack, one of them chosen', 'You pick the gun, both fight with it.'],
  ['shot-4.webp', 'Four rain capes under a plate with the number of a room', 'Your own room, open to your friends.'],
  ['shot-5.webp', 'A player aims at a practice dummy made of straw', 'Practise against bots, from easy to hard.'],
];

export const FEATURES = [
  ['1 vs 1, 2 vs 2, 4 vs 4', 'Meet one opponent, or go in as a duo or a squad. Win five rounds in a 1 vs 1, four as a team, and the match is yours.'],
  ['One gun for both', 'In a 1 vs 1 both of you fight with the same gun. Every two rounds the other side picks it, so it is about how you play, not what you own.'],
  ['Get your friends back up', 'In duo and squad a teammate who goes down is not out. Stay close, help them up, and tell each other where the others are: team voice is built in.'],
  ['A room of your own', 'Make a private room and send your friends its room ID and password: then only the people you know come in.'],
];

// What the phone says and what its buttons are called, in the order they come. The words are the
// phone's own (test/phone.test.mjs says where they were read).
export const steps = (s) => [
  `Tap <b>DOWNLOAD</b>. Chrome may ask "File might be harmful", as for every new app from a website. Go on only if the address bar shows <b>${esc(s.domain)}</b>.`,
  'When the file is there, tap <b>Open</b>. If Android does not allow it yet, tap <b>Settings</b>, turn on <b>Allow from this source</b> and go back.',
  'Tap <b>Install</b>. If Play Protect offers a scan, choose <b>Scan app</b>.',
  'Open the game. The microphone is asked for only when you use voice chat.',
];

export const stepList = (s) => `<ol class="steps">${steps(s).map((t) => `<li><p>${t}</p></li>`).join('')}</ol>`;

export const safety = (s) => `<section class="board" aria-labelledby="safe">
<h2 id="safe">Before you install</h2>
<p>Download ${esc(s.name)} only from <b>${esc(s.domain)}</b>. We never send the game as a file on WhatsApp, Telegram or SMS. The game never asks for your OTP, UPI PIN, SMS, contacts or accessibility. Keep Play Protect on.</p>
<p class="stop">If your phone says "Harmful app blocked" or "App blocked", stop and send us a picture: ${s.telegram ? `<a href="${esc(s.telegram.url)}" rel="noopener">${esc(short(s.telegram))}</a>` : `<a href="/support#contact">how to reach us</a>`}.</p>
</section>`;

const NAME = (s) => esc(s.name);

// the screens that get the wide picture: a tablet held upright takes the one made for phones
// (pages/site.css says the same)
export const WIDE = '(min-width: 560px) and (orientation: landscape)';

// What search engines and chat apps show of the page. Before the launch it says when, and promises
// no download that is not there.
const on = (day) => (day ? `on ${day}` : 'soon');
const SIZE = (s) => `${s.app.size[0].toUpperCase()}${s.app.size.slice(1)}`;
const TITLE = (s) => `${s.name}: 1v1 and Squad Gun Game${s.state === 'soon' ? ' for Android | Official Site' : ' | Official Android Download'}`;
export const DESCRIPTION = (s) => `${s.name} is a free online gun game for Android: 1 vs 1, duo and squad fights with friends and team voice. ${SIZE(s)}. ${s.state === 'soon' ? `Comes out ${on(s.launch.day)}.` : 'Get the official APK here.'}`;
const SHARED = (s) => (s.state === 'soon' ? `Comes out ${on(s.launch.text)}. Free. ${SIZE(s)}.` : `Free. ${SIZE(s)}. Play with your friends.`);

// What search engines read about the site, the studio and the game (schema.org). No stars, no
// number of players: only what is true and stands on the page.
export function data(s) {
  const at = (id) => ({ '@id': `${s.origin}/#${id}` });
  const live = s.state === 'live';
  return {
    '@context': 'https://schema.org',
    '@graph': [
      { '@type': 'WebSite', ...at('site'), url: `${s.origin}/`, name: s.name, inLanguage: 'en-IN', publisher: at('org') },
      { '@type': 'Organization', ...at('org'), name: s.studio, url: `${s.origin}/`, logo: `${s.origin}/logo-512.png`, sameAs: s.places.map((p) => p.url) },
      {
        '@type': ['VideoGame', 'MobileApplication'],
        ...at('game'),
        name: s.name,
        url: `${s.origin}/`,
        description: 'Free online gun game for Android: 1 vs 1, duo and squad fights with friends.',
        image: `${s.origin}/share-1200x630.jpg`,
        operatingSystem: `Android ${s.app.android} or later`,
        applicationCategory: 'GameApplication',
        genre: ['Shooter', 'Action'],
        playMode: ['MultiPlayer', 'CoOp'],
        gamePlatform: 'Android',
        ...(live ? { softwareVersion: s.app.version, fileSize: `${s.app.about_mb} MB`, downloadUrl: `${s.origin}/get` } : {}),
        ...(s.launch.iso ? { datePublished: s.launch.iso } : {}),
        offers: { '@type': 'Offer', price: 0, priceCurrency: 'INR' },
        publisher: at('org'),
      },
    ],
  };
}

export function home(s) {
  const trailer = s.use('trailer.mp4');
  const shots = SHOTS.filter(([name]) => s.use(name));
  const [tw, th] = s.size('trailer-poster.webp');
  const main = `<section class="first">
<picture><source media="${WIDE}" srcset="${s.at('hero-wide.webp')}" width="${s.size('hero-wide.webp')[0]}" height="${s.size('hero-wide.webp')[1]}">${image(s, 'hero-phone.webp', 'A player in a rain cape stands in a flooded yard; two opponents wait across the water', ' fetchpriority="high"')}</picture>
<div class="wrap title"><h1>${s.title.html}</h1></div>
<div class="sea" aria-hidden="true"></div>
<div class="wrap go">
<p class="say"><span>Free gun fights on your phone:</span> <span>${nb('1 vs 1, duo or squad.')}</span></p>
<div class="act">
${action(s)}
<p class="facts">For players from 16. Under 18? Read <a href="/privacy">Privacy</a> and <a href="/terms">Terms</a> with your parents.</p>
</div>
</div>
</section>
${trailer ? `<section class="wrap row trailer" aria-labelledby="trailer">
<h2 id="trailer">Watch the trailer</h2>
<video controls preload="none" playsinline width="${tw}" height="${th}" poster="${s.at('trailer-poster.webp')}" aria-label="Trailer of ${NAME(s)}"><source src="${s.at('trailer.mp4')}" type="video/mp4"><a href="${s.at('trailer.mp4')}">Open the trailer</a></video>
</section>` : ''}
${shots.length ? `<section class="shots" aria-labelledby="shots">
<h2 id="shots" class="wrap">How it plays</h2>
<ul tabindex="0" aria-labelledby="shots">
${shots.map(([name, alt, text]) => `<li><figure>${image(s, name, alt, ' loading="lazy" decoding="async"')}<figcaption>${nb(esc(text))}</figcaption></figure></li>`).join('\n')}
</ul>
</section>` : ''}
<section class="wrap row play" aria-labelledby="play">
<h2 id="play">${s.state === 'soon' ? 'What you will play' : 'What you can play today'}</h2>
<ul>
${FEATURES.map(([t, d]) => `<li><h3>${nb(esc(t))}</h3><p>${nb(esc(d))}</p></li>`).join('\n')}
</ul>
</section>
<div class="wrap pair">
<section class="install" aria-labelledby="install">
<h2 id="install">How to install</h2>
${stepList(s)}
<p class="more">Nothing happens, or your phone says something else? <a href="/support">Look it up in Help</a></p>
</section>
${safety(s)}
</div>
<section class="wrap go again" aria-labelledby="again">
<h2 id="again">${NAME(s)} for Android</h2>
<div class="act">
${action(s, true)}
</div>
</section>`;
  return page(s, {
    path: '/',
    kind: 'home',
    title: TITLE(s),
    description: DESCRIPTION(s),
    shareTitle: `${s.name}: 1v1 and squad gun game for Android`,
    shareText: SHARED(s),
    preload: `<link rel="preload" href="${s.at('hero-phone.webp')}" as="image" type="image/webp" media="not all and ${WIDE}" fetchpriority="high">
<link rel="preload" href="${s.at('hero-wide.webp')}" as="image" type="image/webp" media="${WIDE}" fetchpriority="high">
`,
    data: data(s),
    main,
  });
}
