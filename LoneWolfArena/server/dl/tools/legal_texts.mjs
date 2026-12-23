#!/usr/bin/env node
// Writes dl/src/legal_texts.js: the game's Privacy Notice and Terms of Use for the Worker to serve
// (src/page.js renderLegal, at /<TOKEN>/privacy and /<TOKEN>/terms), word for word the files of
// LoneWolfArena/legal/ (its README.txt: their form), which the game itself shows too.
//
//   cd LoneWolfArena/server && node dl/tools/legal_texts.mjs
//
// Run it after a change of a file there, or of the contact address: that one is the app's own
// (Login.CONTACT, which is empty until it is decided), read out of its source, so the game and the
// site always name the same. dl/test/legal.test.mjs fails while src/legal_texts.js is not what this
// writes.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export const LEGAL_DIR = new URL('../../../legal/', import.meta.url);
export const OUT = new URL('../src/legal_texts.js', import.meta.url);
const APP = new URL('../../../Unity/Assets/WolfArena/Scripts/UI/Screens/Login/Login.cs', import.meta.url);

/** The page's name in its address -> its file. */
export const FILES = Object.freeze({ privacy: 'privacy_en.txt', terms: 'terms_en.txt' });

/** The contact address the app shows ("" while there is none). */
export function appContact() {
  const m = /\bpublic const string CONTACT = "([^"\\]*)";/.exec(readFileSync(APP, 'utf8'));
  if (!m) throw new Error('Login.cs has no `public const string CONTACT = "...";`');
  return m[1];
}

/**
 * A text of legal/ -> {title, note, parts: [[heading, [line, ...]], ...]}: blocks parted by an empty
 * line, a block's first line its heading, each other line a paragraph; the first block is the text's
 * title and the line under it. {contact: <words>} becomes the address, or while there is none the
 * words.
 */
export function readLegal(text, contact = '') {
  const said = text.replace(/\{contact: ([^{}]+)\}/g, (all, words) => contact || words);
  if (/[{}]/.test(said)) throw new Error('a brace that is no {contact: ...}');
  const blocks = said.trimEnd().split('\n\n').map((b) => b.split('\n'));
  for (const b of blocks) {
    if (b.length < 2 || b.some((l) => l === '' || l !== l.trim())) throw new Error(`a block without a heading and a line of text, or with stray spaces: ${b[0]}`);
  }
  const [[title, ...notes], ...parts] = blocks;
  if (notes.length !== 1) throw new Error(`${title}: one line under the title`);
  return { title, note: notes[0], parts: parts.map(([h, ...lines]) => [h, lines]) };
}

export function legalModule(contact = appContact()) {
  const rows = Object.entries(FILES).map(([name, file]) => {
    const t = readLegal(readFileSync(new URL(file, LEGAL_DIR), 'utf8'), contact);
    const parts = t.parts.map(([h, lines]) => `      [${JSON.stringify(h)}, [\n${lines.map((l) => `        ${JSON.stringify(l)},\n`).join('')}      ]],\n`).join('');
    return `  ${name}: {\n    title: ${JSON.stringify(t.title)},\n    note: ${JSON.stringify(t.note)},\n    parts: [\n${parts}    ],\n  },\n`;
  });
  return `// Made by tools/legal_texts.mjs from LoneWolfArena/legal/: do not edit (run it again after changing a file there).
// name: {title, the line under it, [[heading, [line, ...]], ...]}
export const LEGAL = Object.freeze({
${rows.join('')}});
`;
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  writeFileSync(OUT, legalModule());
  console.log(`wrote ${fileURLToPath(OUT)}`);
}
