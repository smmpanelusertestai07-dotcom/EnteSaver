// README.txt held to the code: whoever reads there what a check looks at, what a message means or how the watch is put
// online finds every check, every trouble, every setting, every table and every file, and nothing that is not there.
import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { describe, test } from 'node:test';
import { CHECKS } from '../src/checks/all.js';
import { WATCH_MIGRATIONS } from './helpers.mjs';

const HERE = new URL('../', import.meta.url);
const read = (f) => readFileSync(new URL(f, HERE), 'utf8');
const README = read('README.txt');
/** The lines of the part with this head, up to the next head (a line that begins at its edge). */
function part(head) {
  const lines = README.split('\n');
  const a = lines.findIndex((l) => l.startsWith(head));
  assert.ok(a >= 0, `no part "${head}"`);
  const b = lines.findIndex((l, i) => i > a && /^\S/.test(l));
  return lines.slice(a + 1, b < 0 ? undefined : b);
}

describe('the README', () => {
  test('its table has every check, how often it looks, whether it is important and whether it is told at night', () => {
    const every = (t) => (t === 'a day' ? 1440 : Number(/\d+/.exec(t)[0]) * (t.endsWith('hours') ? 60 : 1));
    const said = (rule) => (rule === true ? 'yes' : rule ? `when ${rule.join(', ')}` : '-');
    const rows = part('WHAT IT CHECKS').slice(1).map((l) => /^ {2}(\w+) +(\d+ min|\d+ hours|a day) +\S.*? {2,}(yes|-|when \w+) +(yes|-|when \w+)$/.exec(l)).filter(Boolean);
    assert.deepEqual(rows.map(([, id, e, must, night]) => [id, every(e), must, night]), CHECKS.map((c) => [c.id, c.every, said(c.must), said(c.night)]));
  });
  test('it says of every trouble what the agent does then', () => {
    const named = [];
    for (const l of part('WHAT EACH MESSAGE MEANS')) {
      const [, head] = /^ {2}([a-z_]+ [a-z_ ,;]+): /.exec(l) ?? [];
      if (!head) continue;
      let id = '';
      for (const one of head.split(/[,;] /)) {
        const words = one.split(' ');
        if (words.length === 2) [id] = words;
        named.push(`${id} ${words.at(-1)}`);
      }
    }
    assert.deepEqual(named.sort(), CHECKS.flatMap((c) => Object.keys(c.says).map((k) => `${c.id} ${k}`)).sort());
  });
  test('every setting the code reads, and none that it does not', () => {
    const files = [...readdirSync(new URL('src/', HERE)).filter((f) => f.endsWith('.js')).map((f) => `src/${f}`), ...readdirSync(new URL('src/checks/', HERE)).map((f) => `src/checks/${f}`)];
    const used = new Set(files.flatMap((f) => [...read(f).matchAll(/\b(?:env|cx\.set)\.([A-Z][A-Z_]+)\b/g)].map((m) => m[1])));
    for (const binding of ['WATCH', 'MATCH']) assert.ok(used.delete(binding), binding);
    const named = part('SETTINGS').flatMap((l) => /^ {2}([A-Z][A-Z_]+(?:, [A-Z][A-Z_]+)*) {2,}/.exec(l)?.[1].split(', ') ?? []);
    assert.deepEqual(named.sort(), [...used].sort());
  });
  test('every file of the Worker, every table of its database', () => {
    const files = part('FILES').join('\n');
    for (const f of readdirSync(new URL('src/', HERE)).filter((n) => n.endsWith('.js'))) assert.match(files, new RegExp(`(?:src/|, )${f.replace('.', '\\.')}\\b`), f);
    for (const f of readdirSync(new URL('tools/', HERE))) assert.ok(files.includes(`tools/${f}`), f);
    for (const [, f] of files.matchAll(/^ {2}((?:src|tools|test)\/[\w.]*)/gm)) assert.ok(existsSync(new URL(f, HERE)), f);
    const tables = WATCH_MIGRATIONS.flatMap((f) => [...read(`migrations/${f}`).matchAll(/^CREATE TABLE (\w+)/gm)].map((m) => m[1]));
    for (const t of tables) assert.match(files, new RegExp(`\\b${t}\\b`));
  });
  test('how it is put online says what to do when the game got its database back from a copy', () => {
    assert.match(part('PUTTING IT ONLINE').join(' ').replace(/ +/g, ' '), /RESTORE DRILL.*binding DB.*deploy again/);
  });
  test('the table a match server has to fill for the searches is the one the check reads', () => {
    const text = part('WHAT IT CANNOT SEE').join(' ');
    for (const c of ['slot', 'host', 'mode', 'begun', 'seated', 'gone', 'wait_s']) assert.match(text, new RegExp(`\\b${c}\\b`));
    assert.match(read('src/night.js'), /SUM\(begun\).*SUM\(seated\).*SUM\(gone\).*SUM\(wait_s\)/);
  });
});
