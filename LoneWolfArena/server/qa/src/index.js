// wa-qa, the QA download link (qa/README.txt; src/app.js the router). This main module exports only
// the fetch handler (workerd refuses a main module that exports anything else: ../test/qa.test.mjs
// checks it).
import { handle } from './app.js';

export default {
  async fetch(req, env, ctx) {
    return handle(req, env, ctx, Date.now());
  },
};
