// Wolf Arena crash reports ("wa-diag", README.txt): the endpoint the Unity game sends its own crash
// reports to, POST /v1/diag (src/diag.js), on a D1 database of its own (binding DIAG, database
// wa-diag), with hard daily caps. No SDK and nobody else's service: the phone's own report, scrubbed
// on the phone and again here, with no account id, name or IP in it. It has no binding to the
// game's money database; the admin panel reads its database (CRASHES) and wa-backup's cron deletes
// what is past its time.
//
// This main module exports only the fetch handler (workerd refuses a main module that exports
// anything else: ../../relay/test/entry.test.mjs checks it).
import { handle } from './diag.js';

export default {
  async fetch(req, env) {
    return handle(req, env, Date.now());
  },
};
