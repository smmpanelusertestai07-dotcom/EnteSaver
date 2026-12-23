// The public site's Worker: only what a static file cannot do. Every page, picture and the style
// sheet is a file that Cloudflare's static server answers by itself, without calling this code
// (wrangler.toml run_worker_first names the addresses that do call it):
//
//   /get              DOWNLOAD: counts the start and sends on to the file; the small browsers inside
//                     Instagram and Facebook, which cannot save a file, get "Open in Chrome"; while
//                     the file is not all in the store, everybody gets the page "not ready"
//   /dl/<name>.apk    the game's file (dl/src/file.js: whole, in pieces, going on after a break)
//   /ig, /yt1, ...    the short links of our posts (../links.json, no others): count one visit, send
//                     on to the home page with ?s=<code>, the source of a later download
//   anything else     the static files again (their page "not found")
//
// The source of a download is the code in the address (?s=ig) or, on /get, in the address of our
// own page that the browser sends along; without one it is "direct". What a visitor's browser says
// of itself is looked at for the two small browsers and the robots, and never kept.
import { respond } from '../../dl/src/http.js';
import { sendFile } from '../../dl/src/file.js';
import { siteOf } from './brand.js';
import { PAGE_HEADERS } from './headers.js';

const SMALL_BROWSER = /\bInstagram\b|\bFBAN\b|\bFBAV\b/;
// link previews and search engines: they get every answer a person gets, but are not counted
const ROBOT = /(?<!cu)bot\b|crawler|spider|facebookexternalhit|meta-external|whatsapp\/|preview/i;

const go = (location) => respond(302, '', 'text/plain; charset=utf-8', { location, 'referrer-policy': 'same-origin' });

export function appOf(raw, links, counter) {
  const site = siteOf(raw);
  const { build } = site;
  const isCode = (s) => typeof s === 'string' && Object.hasOwn(links, s);

  // the source of a request: its own ?s=, else the ?s= of our page it came from
  function sourceOf(req, url) {
    if (isCode(url.searchParams.get('s'))) return url.searchParams.get('s');
    try {
      const from = new URL(req.headers.get('referer'));
      if (from.host === url.host && isCode(from.searchParams.get('s'))) return from.searchParams.get('s');
    } catch {
      // no page before this one, or one that is not ours
    }
    return 'direct';
  }

  const counts = (req) => req.method === 'GET' && !ROBOT.test(req.headers.get('user-agent') || '');

  // One of the site's own pages as an answer of the Worker; its links carry the visit's source.
  async function page(req, env, path, status, source, extra) {
    const res = await env.ASSETS.fetch(new Request(new URL(path, req.url)));
    const html = (await res.text()).replaceAll('s=direct', `s=${source}`);
    return new Response(req.method === 'HEAD' ? null : html, {
      status,
      headers: { ...PAGE_HEADERS, 'content-type': 'text/html; charset=utf-8', 'cache-control': 'no-store', 'x-robots-tag': 'noindex', ...(extra || {}) },
    });
  }

  // Is all of the file in the store? tools/load_apk.mjs says so with its last key, when every part
  // has come back as it was stored. Asked at each DOWNLOAD until the answer is yes, then no more.
  let whole = false;
  async function inStore(env) {
    if (whole) return true;
    try {
      if ((await env.KV.get(`${build.id}:about`)) !== null) whole = true;
      else console.error('wa-site: live, but the file of brand.json is not in the store: tools/load_apk.mjs puts it there');
    } catch (e) {
      console.error('wa-site: the store does not answer:', e && e.message ? e.message : String(e));
    }
    return whole;
  }

  async function start(req, env, ctx, url, now) {
    if (site.state !== 'live') return go('/'); // (the home page says when, or why not)
    const source = sourceOf(req, url);
    if (!build) console.error('wa-site: live, but brand.json does not say which file it is');
    if (!build || !(await inStore(env))) return page(req, env, '/busy', 503, source, { 'retry-after': '300' });
    if (SMALL_BROWSER.test(req.headers.get('user-agent') || '') && !url.searchParams.has('here')) {
      return page(req, env, '/open', 200, source);
    }
    if (counts(req)) counter.add(env, ctx, 'started', source, build, now);
    return go(`/dl/${build.name}?s=${source}`);
  }

  function file(req, env, ctx, url, now) {
    if (site.state !== 'live' || !build) return env.ASSETS.fetch(req);
    if (url.pathname !== `/dl/${build.name}`) {
      // an older version's address: a download that goes on must not get another file's bytes
      return req.headers.has('range') ? env.ASSETS.fetch(req) : go(`/dl/${build.name}?s=${sourceOf(req, url)}`);
    }
    // (with a source in the address /get sent it here and has counted the start)
    const known = url.searchParams.has('s');
    const count = (what, at) => {
      if (what === 'done' || !known) counter.add(env, ctx, what, sourceOf(req, url), build, at);
    };
    return sendFile(req, env, ctx, build, now, counts(req) && count);
  }

  return async function handle(req, env, ctx, now) {
    if (req.method !== 'GET' && req.method !== 'HEAD') {
      return respond(405, 'Method not allowed\n', 'text/plain; charset=utf-8', { allow: 'GET, HEAD' });
    }
    const url = new URL(req.url);
    if (url.pathname === '/get') return start(req, env, ctx, url, now);
    if (url.pathname.startsWith('/dl/')) return file(req, env, ctx, url, now);
    const code = url.pathname.slice(1);
    if (isCode(code)) {
      if (counts(req)) counter.add(env, ctx, 'visits', code, build, now);
      return go(`/?s=${code}`);
    }
    return env.ASSETS.fetch(req);
  };
}
