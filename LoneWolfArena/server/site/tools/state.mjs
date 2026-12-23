#!/usr/bin/env node
// The state of the site, in its one place (brand.json "state"):
//
//   node site/tools/state.mjs            says which one it is
//   node site/tools/state.mjs live       the download is open. Only when tools/ready.mjs has nothing
//                                        against it (what it needs the file or the internet for: ask
//                                        it yourself first)
//   node site/tools/state.mjs paused     work on the server: the button is away, one sentence says why
//   node site/tools/state.mjs soon       before the launch
//
// Visitors see it with the next deploy (server/SITE.txt), about half a minute later.
import { fileURLToPath } from 'node:url';
import { STATES } from '../src/brand.js';
import { today, writeBrand } from './apk.mjs';
import { readJson, withPrivate } from './files.mjs';
import { pageFaults } from './ready.mjs';

export function switched(raw, state, { day = today(), faults = (next) => pageFaults(withPrivate(next)) } = {}) {
  if (!STATES.includes(state)) throw new Error(`a state is one of ${STATES.join(', ')}`);
  const next = { ...raw, state, updated: day };
  const why = state === 'live' ? faults(next) : [];
  if (why.length) throw new Error(`the site is not ready for "live":\n${why.map((w) => `  - ${w}`).join('\n')}`);
  return next;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const raw = readJson('brand.json');
  const [state] = process.argv.slice(2);
  if (!state) console.log(`state "${raw.state}"`);
  else {
    try {
      writeBrand(switched(raw, state));
      console.log(`state "${raw.state}" -> "${state}" in brand.json. Now deploy (server/SITE.txt).`);
    } catch (e) { console.error(`state: ${e.message}`); process.exit(1); }
  }
}
