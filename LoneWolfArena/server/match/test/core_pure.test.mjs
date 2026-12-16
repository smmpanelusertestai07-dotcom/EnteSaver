// The referee core (src/core/) runs unchanged in a Cloudflare Durable Object and in a plain Node.js
// process (design/MATCH_SERVER.txt PIECES, HOSTS AND STORAGE): it imports only its own files and
// uses no host API. The clock, the timer, the sockets, the storage and the random seed all come in
// through the host, so a room is also repeatable in a test.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

const CORE = fileURLToPath(new URL('../src/core/', import.meta.url));

function files(dir) {
  const out = [];
  for (const name of readdirSync(dir)) {
    const p = join(dir, name);
    if (statSync(p).isDirectory()) out.push(...files(p));
    else if (name.endsWith('.js')) out.push(p);
  }
  return out;
}

/** The code without its comments and string contents (so a word in a comment is no finding). */
function codeOf(src) {
  return src
    .replace(/\/\*[\s\S]*?\*\//g, ' ')
    .replace(/\/\/[^\n]*/g, ' ')
    .replace(/'(?:[^'\\\n]|\\.)*'|"(?:[^"\\\n]|\\.)*"|`(?:[^`\\]|\\.)*`/g, "''");
}

const FORBIDDEN = [
  [/\bWebSocketPair\b/, 'WebSocketPair'],
  [/\bDurableObject\b/, 'DurableObject'],
  [/\bprocess\b/, 'process'],
  [/\brequire\s*\(/, 'require()'],
  [/\bimport\s*\(/, 'import()'],
  [/\bglobalThis\b/, 'globalThis'],
  [/\bDeno\b|\bBun\b/, 'another runtime'],
  [/\benv\s*\./, 'an env binding'],
  [/\bfetch\s*\(/, 'fetch()'],
  [/\bcrypto\b/, 'crypto (the host gives the seed)'],
  [/\bsetTimeout\b|\bsetInterval\b|\bclearTimeout\b|\bqueueMicrotask\b/, 'a timer (the host gives the one timer)'],
  [/\bDate\b/, 'Date (the host gives the clock)'],
  [/\bperformance\b/, 'performance (the host gives the clock)'],
  [/\bMath\.random\b/, 'Math.random (the room has its own seeded numbers)'],
  [/\bconsole\b/, 'console'],
];

/** Every module a source imports or re-exports from (one line or several). */
function importsOf(src) {
  const specs = [...src.matchAll(/^\s*(?:import|export)\b[^'";]*?\bfrom\s*['"]([^'"]+)['"]/gm)].map((m) => m[1]);
  specs.push(...[...src.matchAll(/^\s*import\s*['"]([^'"]+)['"]/gm)].map((m) => m[1]));
  return specs;
}

test('src/core imports only src/core', () => {
  const all = files(CORE);
  assert.ok(all.length >= 9, `${all.length} files`);
  for (const f of all) {
    const src = readFileSync(f, 'utf8');
    const specs = importsOf(src);
    for (const spec of specs) {
      assert.ok(spec.startsWith('./') || spec.startsWith('../'), `${relative(CORE, f)} imports ${spec}`);
      const target = resolve(dirname(f), spec);
      assert.ok(!relative(CORE, target).startsWith('..'), `${relative(CORE, f)} imports ${spec}, outside src/core`);
    }
  }
});

test('src/core uses no host API: no Cloudflare, no Node, no clock, timer, network or random of its own', () => {
  for (const f of files(CORE)) {
    const code = codeOf(readFileSync(f, 'utf8'));
    for (const [re, what] of FORBIDDEN) assert.ok(!re.test(code), `${relative(CORE, f)} uses ${what}`);
  }
});

test('the checker itself finds what it looks for', () => {
  const bad = codeOf("import x from 'node:fs';\nconst t = Date.now(); // fine: Date in a comment\nsetTimeout(f, 1);");
  assert.ok(/\bDate\b/.test(bad));
  assert.ok(/\bsetTimeout\b/.test(bad));
  assert.ok(!/\bDate\b/.test(codeOf('// Date only in a comment\nconst s = "Date";')));
  assert.deepEqual(importsOf("import {\n  a,\n  b,\n} from 'cloudflare:workers';\nimport './x.js';\nexport * from '../y.js';"),
    ['cloudflare:workers', '../y.js', './x.js']);
});
