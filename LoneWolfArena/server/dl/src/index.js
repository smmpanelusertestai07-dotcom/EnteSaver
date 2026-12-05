// Wolf Arena download site ("wa-dl", SERVER.txt DOWNLOAD SITE): the private page that offers the
// game's APK, and the APK itself, under a secret first path segment (the Worker secret TOKEN); every
// other path answers the same bare 404. The APK lives in Workers KV in parts of 20 MiB with a
// manifest (src/build.js) that tools/pack.sh writes; the page's own files are bundled into the
// Worker (site/). The page loads nothing from anywhere else, runs no script, sets no cookie.
//
// This main module exports only the fetch handler (workerd refuses a main module that exports
// anything else: ../../relay/test/entry.test.mjs checks it).
import { handle } from './app.js';

export default {
  async fetch(req, env, ctx) {
    return handle(req, env, ctx, Date.now());
  },
};
