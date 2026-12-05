// Wolf Arena admin panel ("wa-admin", SERVER.txt ADMIN PANEL): the owner's website to answer
// withdrawals, look after players and their coins, refund stuck rooms, change the runtime settings
// and read the audit log. A Worker of its own on the game's D1 database; it serves its page itself
// (no framework, no CDN, no request anywhere else) under a secret path (the Worker secret
// ADMIN_PATH) and answers every other path with the same bare 404.
//
// This main module exports only the fetch handler (workerd refuses a main module that exports
// anything else: ../../relay/test/entry.test.mjs checks it).
import { handle } from './app.js';

export default {
  async fetch(req, env) {
    return handle(req, env, Date.now());
  },
};
