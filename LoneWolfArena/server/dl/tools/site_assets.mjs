#!/usr/bin/env node
// Writes dl/src/assets.js: every file of dl/site/ for the Worker to serve, with its content type and
// the start of its SHA-256, which the page puts in each file's address (?v=<hash>) so a browser may
// keep the file a year and still gets a changed one at once. Images and fonts are imported as
// modules (wrangler.toml [rules] "Data": an ArrayBuffer); the style sheet is written in as text,
// its url("<file>") references given their hash the same way.
//
//   cd LoneWolfArena/server && node dl/tools/site_assets.mjs
//
// Run it after adding, changing or removing a file in dl/site/ (dl/tools/make_site.py runs it);
// dl/test/page.test.mjs fails while src/assets.js does not match dl/site/.
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const SITE = new URL('../site/', import.meta.url);
export const OUT = new URL('../src/assets.js', import.meta.url);

const BINARY = { webp: 'image/webp', png: 'image/png', woff2: 'font/woff2' };
const TEXT = { css: 'text/css; charset=utf-8' };
const hashOf = (data) => createHash('sha256').update(data).digest('hex').slice(0, 10);

export function assetsModule() {
  const files = readdirSync(SITE)
    .filter((f) => !f.startsWith('.'))
    .sort();
  const hashes = {};
  for (const f of files) {
    const ext = f.slice(f.lastIndexOf('.') + 1);
    if (!(Object.hasOwn(BINARY, ext) || Object.hasOwn(TEXT, ext)) || !/^[a-z0-9][a-z0-9.-]*$/.test(f)) {
      throw new Error(`site/${f}: not a kind of file the site serves (${[...Object.keys(BINARY), ...Object.keys(TEXT)].join(', ')}; names of a-z 0-9 . -)`);
    }
    if (Object.hasOwn(BINARY, ext)) hashes[f] = hashOf(readFileSync(new URL(f, SITE)));
  }
  const head = [
    '// Made by tools/site_assets.mjs from site/: do not edit (run it again after changing a file there).',
    '// name: [content type, the file (text, or an ArrayBuffer), the start of its SHA-256]',
  ];
  const imports = [];
  const texts = [];
  const rows = [];
  files.forEach((f, i) => {
    const ext = f.slice(f.lastIndexOf('.') + 1);
    if (Object.hasOwn(BINARY, ext)) {
      imports.push(`import f${i} from '../site/${f}';`);
      rows.push(`  '${f}': ['${BINARY[ext]}', f${i}, '${hashes[f]}'],`);
      return;
    }
    const text = readFileSync(new URL(f, SITE), 'utf8').replace(/url\("([a-z0-9][a-z0-9.-]*)"\)/g, (all, name) => {
      if (!Object.hasOwn(hashes, name)) throw new Error(`site/${f}: url("${name}") is not a picture or font in site/`);
      return `url("${name}?v=${hashes[name]}")`;
    });
    texts.push(`const f${i} = ${JSON.stringify(text)};`);
    rows.push(`  '${f}': ['${TEXT[ext]}', f${i}, '${hashOf(text)}'],`);
  });
  return `${head.join('\n')}\n${imports.join('\n')}\n\n${texts.join('\n')}\n\nexport const ASSETS = Object.freeze({\n${rows.join('\n')}\n});\n`;
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  writeFileSync(OUT, assetsModule());
  console.log(`wrote ${fileURLToPath(OUT)}`);
}
