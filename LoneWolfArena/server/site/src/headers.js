// The headers of the site's pages: as strict as the private page's (dl/src/http.js), with what a
// public site needs. tools/build.mjs writes them into the file that Cloudflare's static server
// reads (_headers); the Worker's own answers get them from here.
//
//   - own files only: no script at all, nothing from anywhere else; media-src for the trailer
//   - Referrer-Policy same-origin: /get reads the source of a visit (?s=ig) from the address of our
//     own page; other sites still learn nothing
//   - no "noindex": people should find the site (only the test address on workers.dev stays out)
import { HEADERS } from '../../dl/src/http.js';

export const PAGE_CSP =
  "default-src 'none'; img-src 'self'; media-src 'self'; style-src 'self'; font-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'; upgrade-insecure-requests";

const { 'x-robots-tag': NOINDEX, ...STRICT } = HEADERS;

export const PAGE_HEADERS = Object.freeze({ ...STRICT, 'content-security-policy': PAGE_CSP, 'referrer-policy': 'same-origin' });

const name = (h) => h.replace(/(^|-)([a-z])/g, (_, a, b) => a + b.toUpperCase());
const lines = (o) => Object.entries(o).map(([k, v]) => `  ${name(k)}: ${v}`);

// The text of _headers. Files under /a/ carry their hash in the name: they never change. The
// pictures other sites show (share picture, logo, icons) may be loaded from there.
export function headersFile(shown) {
  return [
    '/*', ...lines(PAGE_HEADERS), '',
    '/a/*', '  Cache-Control: public, max-age=31536000, immutable', '',
    ...shown.flatMap((f) => [`/${f}`, '  ! Cross-Origin-Resource-Policy', '  Cross-Origin-Resource-Policy: cross-origin', '  Cache-Control: public, max-age=86400', '']),
    '# the test address: never in a search engine',
    'https://:worker.:account.workers.dev/*', `  X-Robots-Tag: ${NOINDEX}`, '',
  ].join('\n');
}
