// The game's public website ("wa-site", SITE.txt): static pages, and this Worker for the download,
// the short links and the numbers (src/app.js). A Worker of its own: the private download page
// (../dl) stays as it is.
//
// This main module exports only the fetch handler (workerd refuses a main module that exports
// anything else).
import brand from '../brand.json' with { type: 'json' };
import links from '../links.json' with { type: 'json' };
import { appOf } from './app.js';
import { Counter } from './count.js';

const handle = appOf(brand, links, new Counter());

export default {
  async fetch(req, env, ctx) {
    return handle(req, env, ctx, Date.now());
  },
};
