// wa-admin's answers and request checks: the headers every answer carries, the bare 404, the secret
// path, the CSRF rules and the body.
import { HttpError, parseJson, readBody } from '../../src/http.js';

export { HttpError };

// Every answer, the 404 included: the page may load only its own files (its script, style sheet,
// icons and fonts), never be framed, never be cached or indexed, never leak its address in a Referer.
export const CSP =
  "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

export const HEADERS = Object.freeze({
  'content-security-policy': CSP,
  'x-content-type-options': 'nosniff',
  'x-frame-options': 'DENY',
  'referrer-policy': 'no-referrer',
  'strict-transport-security': 'max-age=63072000; includeSubDomains',
  'cache-control': 'no-store',
  'x-robots-tag': 'noindex, nofollow, noarchive',
  'cross-origin-opener-policy': 'same-origin',
  'cross-origin-resource-policy': 'same-origin',
  'permissions-policy': 'camera=(), microphone=(), geolocation=(), payment=(), usb=()',
});

export function respond(status, body, type, extra) {
  return new Response(body, { status, headers: { ...HEADERS, 'content-type': type, ...(extra || {}) } });
}

// The one answer for every path that is not the panel's (and for a page of the panel that does not
// exist): the same status, body and headers, so a wrong path tells nothing.
export const notFound = () => respond(404, 'Not found\n', 'text/plain; charset=utf-8');

export const json = (status, obj, extra) => respond(status, JSON.stringify(obj), 'application/json; charset=utf-8', extra);
export const ok = (obj, extra) => json(200, { ok: true, ...obj }, extra);
// a 429 also says in Retry-After how many seconds to wait (the body says it too, as wait)
export const fail = (e) =>
  json(e.status, { ok: false, err: e.code, ...(e.extra || {}) }, e.status === 429 && e.extra?.wait > 0 ? { 'retry-after': String(e.extra.wait) } : undefined);

// THE SECRET PATH: the panel lives under https://<host>/<ADMIN_PATH>/, ADMIN_PATH being a Worker
// secret of 32 to 128 URL-safe characters. Without a usable one every path is the bare 404.
const SECRET_RE = /^[A-Za-z0-9_-]{32,128}$/;

export function secretOf(env) {
  const s = env?.ADMIN_PATH;
  return typeof s === 'string' && SECRET_RE.test(s) ? s : null;
}

// a === b, in a time that depends only on b's length (b: the secret)
export function sameText(a, b) {
  let d = a.length ^ b.length;
  for (let i = 0; i < b.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

// What comes after "/<secret>/" in a path: "" for the page itself, null when the path is not the
// panel's, undefined for "/<secret>" alone (the page without its slash: redirected).
export function within(pathname, secret) {
  const slash = pathname.indexOf('/', 1);
  const first = slash < 0 ? pathname.slice(1) : pathname.slice(1, slash);
  if (!sameText(first, secret)) return null;
  return slash < 0 ? undefined : pathname.slice(slash + 1);
}

// CSRF: every call of the panel's API carries X-WA-Admin: 1 (a header no other site can make a
// browser send without asking first) and, when the browser says, comes from the panel's own
// origin; a POST must also carry JSON and an Origin equal to the panel's own. GETs change nothing.
export function guard(req, url) {
  if (req.headers.get('x-wa-admin') !== '1') throw new HttpError(403, 'csrf');
  const site = req.headers.get('sec-fetch-site');
  if (site !== null && site !== 'same-origin') throw new HttpError(403, 'csrf');
  if (req.method === 'POST') {
    if (req.headers.get('origin') !== url.origin) throw new HttpError(403, 'csrf');
    const type = (req.headers.get('content-type') || '').split(';')[0].trim().toLowerCase();
    if (type !== 'application/json') throw new HttpError(403, 'csrf');
  }
}

export const ADMIN_BODY = 16 * 1024; // bytes of one POST (the largest is the coin packs)

export async function body(req) {
  return parseJson(await readBody(req, ADMIN_BODY));
}
