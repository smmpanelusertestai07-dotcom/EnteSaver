// THE SENTENCES IN THE OWNER'S LANGUAGE (src/words.js). They are not kept in this repository, which is in English.
//
//   node tools/words.mjs                    every sentence of the watch, one a line: name = English text
//   node tools/words.mjs <file> > out.sql   the same lines in another language, checked, as the SQL that puts them into
//                                           the watch's own database:
//                                           npx wrangler d1 execute wa-watch --remote --file out.sql
//
// "\n" in a text is a new line, and a line that begins with # is a remark. A name that is missing is said in English.
import { readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { CHECKS } from '../src/checks/all.js';
import { AGENT } from '../src/say.js';
import { english } from '../src/words.js';

const names = (text) => new Set(text.match(/\{[a-z0-9]+\}/g) ?? []);

/** { sql, wrong: what is not right in the lines (then there is no sql), missing: the names without a line }. */
export function load(lines, all = english(CHECKS)) {
  const said = new Map();
  const wrong = [];
  lines.split(/\r?\n/).forEach((line, i) => {
    if (!line.trim() || line.startsWith('#')) return;
    const [, k, v] = /^(\S+)\s*=\s*(.+?)\s*$/.exec(line) ?? [];
    const here = `line ${i + 1}`;
    if (!k) wrong.push(`${here}: not "name = text"`);
    else if (!all.has(k)) wrong.push(`${here}: there is no sentence ${k}`);
    else if (said.has(k)) wrong.push(`${here}: ${k} is there twice`);
    else {
      for (const n of names(v)) if (!names(all.get(k)).has(n)) wrong.push(`${here}: ${k} has no number ${n}`);
      said.set(k, v.replaceAll('\\n', '\n'));
    }
  });
  const text = (v) => v.split('\n').map((l) => `'${l.replaceAll("'", "''")}'`).join(' || char(10) || ');
  const sql = ['DELETE FROM words;', ...[...said].map(([k, v]) => `INSERT INTO words (k, v) VALUES ('${k}', ${text(v)});`)].join('\n');
  // (the one sentence "agent" stands for many)
  const missing = [...all].filter(([k, v]) => !said.has(k) && !(v === AGENT && said.has('agent'))).map(([k]) => k);
  return { sql: wrong.length ? '' : `${sql}\n`, wrong, missing };
}

/** Every sentence in English, as lines. */
export const list = () => [...english(CHECKS)].map(([k, v]) => `${k} = ${v.replaceAll('\n', '\\n')}`).join('\n');

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  const file = process.argv[2];
  if (!file) console.log(list());
  else {
    const { sql, wrong, missing } = load(readFileSync(file, 'utf8'));
    for (const w of wrong) console.error(w);
    if (missing.length) console.error(`said in English: ${missing.join(', ')}`);
    if (wrong.length) process.exitCode = 1;
    else process.stdout.write(sql);
  }
}
