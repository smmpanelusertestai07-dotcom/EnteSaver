// The small pages: "not found" (any address we do not have), "Open in Chrome" (DOWNLOAD inside
// Instagram or Facebook) and "not ready" (the file cannot be given out now). The Worker sends the
// last two; it writes the source of the visit in the place of s=direct (src/app.js).
import { crest, esc, page } from './layout.mjs';

export const notFound = (s) => page(s, {
  path: '/404',
  kind: 'plain',
  index: false,
  title: `Not found: ${s.name}`,
  description: 'This page does not exist.',
  main: `${crest('This page does not exist')}
<div class="wrap text">
<p class="lead">The address may have a typing mistake, or the page is gone.</p>
<p><a class="button" href="/">HOME PAGE</a></p>
<p class="more"><a href="/support">Or look in Help</a></p>
</div>`,
});

export const open = (s) => page(s, {
  path: '/open',
  kind: 'plain',
  index: false,
  title: `Open ${s.name} in Chrome`,
  description: 'This small browser cannot save the game.',
  main: `${crest('Open this page in Chrome')}
<div class="wrap text">
<p class="lead">You are in the small browser of another app, and it cannot save the game. Chrome can.</p>
<p><a class="button" href="intent://${esc(s.domain)}/?s=direct#Intent;scheme=https;package=com.android.chrome;end">OPEN IN CHROME</a></p>
<p class="lead">Or tap the three dots, then <b class="nb">Open in browser</b>.</p>
<p class="more"><a href="/get?here=1&amp;s=direct" rel="nofollow">Try the download here all the same</a></p>
<p>The game is for Android phones. There is no version for iPhone.</p>
</div>`,
});

export const busy = (s) => page(s, {
  path: '/busy',
  kind: 'plain',
  index: false,
  title: `The download is not ready: ${s.name}`,
  description: 'Please try again in a few minutes.',
  main: `${crest('The download is not ready')}
<div class="wrap text">
<p class="lead">Something is wrong on our side. Please try again in a few minutes.</p>
<p><a class="button" href="/">BACK</a></p>
</div>`,
});
