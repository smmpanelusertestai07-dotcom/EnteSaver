// wa-dl's answers: the headers every answer carries, the bare 404, the secret first path segment.

// The page may load only its own files (no script at all, nothing from anywhere else), never be
// framed, never send a Referer. Every other answer (the APK, the 404) is a sandboxed nothing.
export const PAGE_CSP =
  "default-src 'none'; img-src 'self'; style-src 'self'; font-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
export const BARE_CSP = "default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; sandbox";

// On every answer, the 404 included. No cookie is ever set.
export const HEADERS = Object.freeze({
  'x-content-type-options': 'nosniff',
  'x-frame-options': 'DENY',
  'referrer-policy': 'no-referrer',
  'strict-transport-security': 'max-age=63072000; includeSubDomains',
  'x-robots-tag': 'noindex, nofollow, noarchive, nosnippet, noimageindex',
  'cross-origin-opener-policy': 'same-origin',
  'cross-origin-resource-policy': 'same-origin',
  'permissions-policy': 'camera=(), microphone=(), geolocation=(), payment=(), usb=(), browsing-topics=()',
});

export function respond(status, body, type, extra) {
  return new Response(body, {
    status,
    headers: { ...HEADERS, 'content-security-policy': BARE_CSP, 'cache-control': 'no-store', 'content-type': type, ...(extra || {}) },
  });
}

// The one answer for every path that is not the site's: the same status, body and headers, so a
// wrong path tells nothing (not even whether the token was close).
export const notFound = () => respond(404, 'Not found\n', 'text/plain; charset=utf-8');

// THE SECRET: the site lives under https://<host>/<TOKEN>/, TOKEN being a Worker secret of 32 to 128
// URL-safe characters. Without a usable one every path is the bare 404.
const TOKEN_RE = /^[A-Za-z0-9_-]{32,128}$/;

export function tokenOf(env) {
  const t = env?.TOKEN;
  return typeof t === 'string' && TOKEN_RE.test(t) ? t : null;
}

// a === b, in a time that depends only on b's length (b: the secret)
export function sameText(a, b) {
  let d = a.length ^ b.length;
  for (let i = 0; i < b.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

// What comes after "/<token>/" in a path: "" for the page itself, null when the path is not the
// site's, undefined for "/<token>" alone (the page without its slash: redirected).
export function within(pathname, token) {
  const slash = pathname.indexOf('/', 1);
  const first = slash < 0 ? pathname.slice(1) : pathname.slice(1, slash);
  if (!sameText(first, token)) return null;
  return slash < 0 ? undefined : pathname.slice(slash + 1);
}
