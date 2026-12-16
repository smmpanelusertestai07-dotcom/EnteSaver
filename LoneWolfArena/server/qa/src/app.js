// wa-qa's router (qa/README.txt): the download site's test slot (../../dl/src/test.js) alone, under
// a secret of its own and from a KV namespace of its own, so the QA test phones can install a test
// build without the players' link (wa-dl's TOKEN).
//
//   /<TOKEN>/t/<key>/<name>   the test build (GET, HEAD), while there is one and its time is not up:
//                             the very answers wa-dl gives at that address (the same code: ranges,
//                             ETag, If-Match, If-Range, HEAD), from the keys dl/tools/pack.sh --test
//                             writes ("t" and its parts "t:<id>:000", ...)
//   anything else             404 "Not found", the same answer for every path and method: no page,
//                             no build, no page files, no redirect
//
// It reads only env.TOKEN and env.KV: no D1 (a test download is never counted), no other binding.
import { notFound, tokenOf, within } from '../../dl/src/http.js';
import { serveTest } from '../../dl/src/test.js';

let warned = false;

export async function handle(req, env, ctx, now) {
  const token = tokenOf(env);
  if (!token) {
    if (!warned) {
      warned = true;
      console.error('wa-qa: the secret TOKEN is not set (32 to 128 of A-Z a-z 0-9 _ -): every path answers 404');
    }
    return notFound();
  }
  const rest = within(new URL(req.url).pathname, token);
  if (typeof rest !== 'string' || !rest.startsWith('t/')) return notFound();
  if (req.method !== 'GET' && req.method !== 'HEAD') return notFound();
  return serveTest(req, env, ctx, rest.slice(2), now);
}
