// wa-dl's router: the secret first path segment, the page, its files, the APK, and the bare 404 for
// everything else.
//
//   /<TOKEN>/              the page (src/page.js), built from the manifest (src/build.js); once NEW_HOME is set, the way there
//   /<TOKEN>/s/<file>      the page's own files (site/: the style sheet, fonts, pictures)
//   /<TOKEN>/<name>.apk    the current build (src/file.js; a name as build.js NAME_RE)
//   /<TOKEN>/t/<key>/<name>  the test build, while there is one (src/test.js; never on the page)
//   /<TOKEN>/privacy, /<TOKEN>/terms  the game's own texts (src/legal_texts.js, made by ../tools/legal.mjs)
//   /<TOKEN>               308 to /<TOKEN>/
//   anything else          404 "Not found", the same answer for every path and method
import { HEADERS, PAGE_CSP, notFound, respond, tokenOf, within } from './http.js';
import { NAME_RE, manifest } from './build.js';
import { serveFile } from './file.js';
import { serveTest } from './test.js';
import { homeOf, renderLegal, renderMoved, renderPage } from './page.js';
import { ASSETS } from './assets.js';

let warned = false;

export async function handle(req, env, ctx, now) {
  const token = tokenOf(env);
  if (!token) {
    if (!warned) {
      warned = true;
      console.error('wa-dl: the secret TOKEN is not set (32 to 128 of A-Z a-z 0-9 _ -): every path answers 404');
    }
    return notFound();
  }
  const url = new URL(req.url);
  const rest = within(url.pathname, token);
  if (rest === null) return notFound();
  if (req.method !== 'GET' && req.method !== 'HEAD') {
    return respond(405, 'Method not allowed\n', 'text/plain; charset=utf-8', { allow: 'GET, HEAD' });
  }
  if (rest === undefined) return respond(308, '', 'text/plain; charset=utf-8', { location: `/${token}/` });
  if (rest.startsWith('s/')) return asset(req, url, rest.slice(2));
  if (rest.startsWith('t/')) return serveTest(req, env, ctx, rest.slice(2), now);
  const home = homeOf(env);
  if (rest === '' && home) return page(req, renderMoved(home), 200); // (the store is not asked)
  if (rest === 'privacy' || rest === 'terms') {
    const text = renderLegal(rest, undefined, home);
    return text ? page(req, text, 200) : notFound(); // (no terms here while they are a draft)
  }
  if (rest !== '' && !NAME_RE.test(rest)) return notFound(); // not the page, not an APK's name
  let m;
  try {
    m = await manifest(env);
  } catch (e) {
    console.error('wa-dl: the manifest could not be read:', e && e.message ? e.message : String(e));
    if (rest !== '') return respond(503, 'Try again in a minute\n', 'text/plain; charset=utf-8', { 'retry-after': '60' });
    return page(req, renderPage(null, { down: true }), 503);
  }
  if (rest === '') return page(req, renderPage(m), 200);
  return serveFile(req, env, ctx, m, rest, token, now);
}

function page(req, html, status) {
  const headers = {
    ...HEADERS,
    'content-security-policy': PAGE_CSP,
    'content-type': 'text/html; charset=utf-8',
    'cache-control': 'no-store',
  };
  if (status === 503) headers['retry-after'] = '60';
  return new Response(req.method === 'HEAD' ? null : html, { status, headers });
}

// A file of the page. Its address carries its hash (?v=<hash>, written by the page): with the
// current hash it may be kept a year, with any other (a page from before a deploy) not at all.
function asset(req, url, name) {
  if (!Object.hasOwn(ASSETS, name)) return notFound();
  const [type, body, hash] = ASSETS[name];
  const etag = `"${hash}"`;
  const headers = {
    ...HEADERS,
    'content-security-policy': PAGE_CSP,
    'content-type': type,
    'cache-control': url.searchParams.get('v') === hash ? 'private, max-age=31536000, immutable' : 'no-cache',
    etag,
  };
  const inm = req.headers.get('if-none-match');
  if (inm !== null && inm.split(',').some((t) => t.trim() === etag || t.trim() === `W/${etag}`)) {
    return new Response(null, { status: 304, headers });
  }
  return new Response(req.method === 'HEAD' ? null : body, { status: 200, headers });
}
