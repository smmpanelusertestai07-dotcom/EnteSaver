// The test slot (SERVER.txt DOWNLOAD SITE, THE TEST SLOT): one private, short-lived link to a test
// build, for the integrator's own test phones (their installer fetches an address itself), beside
// the players' build and never in its place:
//
//   /<TOKEN>/t/<key>/<name>    the test build (GET, HEAD), while there is one and its time is not up
//
// tools/pack.sh --test stores it: its parts "t:<id>:000", "t:<id>:001", ... and its manifest, the KV
// key "t" = {id, name, size, parts, psize, sha256, key, until} (id, name, size, parts, psize and
// sha256 as a build's: src/build.js; key: 32 random hex, the link's own secret; until: when the link
// ends, unix ms), each with a KV expiration of the same hours. It is served by the build's own code
// (src/file.js sendFile: ranges, ETag, If-Match, If-Range, HEAD), never counted, never on the page,
// and never read by the build's routes (nor the build's keys by this one). Anything else under t/
// (no test, its time up, another key or name, a key of another form) is the bare 404 of any
// unknown path, so an address tells nothing about whether there is a test.
import { notFound, respond, sameText } from './http.js';
import { NAME_RE, buildOf } from './build.js';
import { sendFile } from './file.js';

const KEY_RE = /^[0-9a-f]{32}$/;

// The test manifest, checked: the build's fields as buildOf() reads them (with id the KV prefix of
// its parts, "t:<id>", which is what src/file.js reads them by), key and until; null when anything
// is missing or wrong.
export function testOf(o) {
  const b = buildOf(o);
  if (!b || !(typeof o.key === 'string' && KEY_RE.test(o.key)) || !Number.isSafeInteger(o.until)) return null;
  return { ...b, id: `t:${b.id}`, key: o.key, until: o.until };
}

// GET and HEAD /<TOKEN>/t/<rest>. An address that cannot be a test link reads nothing.
export async function serveTest(req, env, ctx, rest, now) {
  const slash = rest.indexOf('/');
  const key = rest.slice(0, slash);
  const name = rest.slice(slash + 1);
  if (slash < 0 || !KEY_RE.test(key) || !NAME_RE.test(name)) return notFound();
  let t = null;
  try {
    t = testOf(await env.KV.get('t', 'json'));
  } catch (e) {
    if (!(e instanceof SyntaxError)) {
      // (as the build's file: whether or not there is a test, so it tells nothing)
      console.error('wa-dl: the test manifest could not be read:', e && e.message ? e.message : String(e));
      return respond(503, 'Try again in a minute\n', 'text/plain; charset=utf-8', { 'retry-after': '60' });
    }
  }
  // the key compared in a time that depends only on its own length
  if (!t || !sameText(key, t.key) || name !== t.name || !(now < t.until)) return notFound();
  return sendFile(req, env, ctx, t, now, false);
}
