#!/usr/bin/env node
// Writes the site into build/public. wrangler runs this before every deploy (wrangler.toml [build]);
// by hand:
//
//   node site/tools/build.mjs                      as brand.json says
//   node site/tools/build.mjs --draft [--state=live] [--out=<folder>]
//                                                  only for looking (never what a deploy sends)
//
// In state "live" the pages must be fit to be seen: whatever tools/ready.mjs can find without the
// game's file and without the internet stops the build, and with it the deploy. Before that, as soon
// as the domain is ours, no page may show a name or a link that is still a placeholder.
import { mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isPlaceholder, placeholdersOf } from '../src/brand.js';
import { SITE, readBrand, siteFiles } from './files.mjs';
import { pageFaults, sellerFaults } from './ready.mjs';

// What of brand.json stands on the pages in every state. (The hour, the officer's name and the facts
// of the file are left out while nobody knows them: src/brand.js, pages/.)
const SHOWN = /^(?:name|short_name|studio|handles\..+)$/;
export const openFaults = (raw) => (isPlaceholder(raw.domain) ? [] : [
  ...placeholdersOf(raw).filter((k) => SHOWN.test(k)).map((k) => `${k} is still a placeholder: fill it in${k.startsWith('handles.') ? ', or "" while there is no such page' : ''}`),
  ...sellerFaults(raw),
]);

export function build(raw, out, options = {}) {
  const made = siteFiles(raw, options);
  rmSync(out, { recursive: true, force: true });
  for (const [address, content] of made.files) {
    const path = join(out, address);
    mkdirSync(dirname(path), { recursive: true });
    writeFileSync(path, content);
  }
  return made;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const value = (k) => args.find((a) => a.startsWith(`--${k}=`))?.slice(k.length + 3);
  const draft = args.includes('--draft');
  const raw = readBrand();
  if (draft && value('state')) raw.state = value('state');
  const out = draft ? value('out') || fileURLToPath(new URL('build/draft', SITE)) : fileURLToPath(new URL('build/public', SITE));
  const faults = draft ? [] : raw.state === 'live' ? pageFaults(raw) : openFaults(raw);
  if (faults.length) {
    console.error(`site: NOT built, brand.json says "${raw.state}" but ${faults.length} thing(s) are missing:`);
    for (const f of faults) console.error(`  - ${f}`);
    process.exit(1);
  }
  const { files, left, placeholders } = build(raw, out, { draft });
  const kb = [...files.values()].reduce((n, c) => n + Buffer.byteLength(c), 0) / 1000;
  console.log(`site: state "${raw.state}", ${files.size} files, ${Math.round(kb)} KB${draft ? ', DRAFT' : ''} -> ${out}`);
  if (left.length) console.log(`site: not on the pages: ${left.join(', ')}`);
  if (placeholders.length) console.log(`site: not known yet: ${placeholders.join(', ')}`);
}
