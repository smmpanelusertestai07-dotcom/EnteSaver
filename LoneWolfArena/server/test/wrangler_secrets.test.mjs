// E3: no wrangler.toml of any Worker carries a secret. Secrets are set with npx wrangler secret put
// <NAME> and live only in Cloudflare; a wrangler.toml is in the repository for everyone to read.
// The check reads every wrangler*.toml under server/ (comments dropped) and fails when
//   - a [vars] table holds a name that is not one of the plain switches and addresses
//     (test/secret_names.mjs),
//   - a secret's name is given a value anywhere in the file (any table, any environment),
//   - a value looks like a key or a token (a private key block, a known token prefix, or a long run
//     of letters and digits), except the ids of Cloudflare databases and KV stores, which are not
//     secrets.
// The list of secret names is checked against the names the Workers' code reads, so a new secret in
// the code without its name here fails too.
// And each file says what its Worker keeps in Workers Logs: the lines its own code writes, and no
// invocation log (one holds a request's address, its headers and its IP).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ALLOWED_VARS, SECRET_NAMES } from './secret_names.mjs';

const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');

// Keys whose values are Cloudflare resource ids (a database's UUID, a KV store's 32 hex digits).
const ID_KEYS = new Set(['database_id', 'preview_database_id', 'id', 'preview_id']);
const RESOURCE_ID = /^([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|[0-9a-f]{32})$/;

const SKIP_DIRS = new Set(['node_modules', '.wrangler', '.git']);

const tomlFiles = (dir = ROOT) => readdirSync(dir, { withFileTypes: true }).flatMap((e) => {
  if (e.isDirectory()) return SKIP_DIRS.has(e.name) || e.name.startsWith('.') ? [] : tomlFiles(join(dir, e.name));
  return /^wrangler.*\.toml$/.test(e.name) ? [join(dir, e.name)] : [];
});

// The line without its comment: a # outside a quoted string starts one.
const uncommented = (line) => {
  let q = null;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (q) {
      if (c === '\\' && q === '"') i++;
      else if (c === q) q = null;
    } else if (c === '"' || c === "'") q = c;
    else if (c === '#') return line.slice(0, i);
  }
  return line;
};

const strings = (text) => [...text.matchAll(/"((?:[^"\\]|\\.)*)"|'([^']*)'/g)].map((m) => m[1] ?? m[2]);

const TOKEN_SHAPES = [
  /-----BEGIN [A-Z ]*PRIVATE KEY-----/,
  /\b[sprk]k_(live|test)_[A-Za-z0-9]/,
  /\bgh[pousr]_[A-Za-z0-9]{20,}/,
  /\bAKIA[0-9A-Z]{16}\b/,
  /\bxox[abprs]-[A-Za-z0-9-]{10,}/,
  /\brzp_(live|test)_[A-Za-z0-9]/,
];

const looksSecret = (s) => {
  if (TOKEN_SHAPES.some((re) => re.test(s))) return true;
  if (s.length < 20 || !/^[A-Za-z0-9+/=_-]+$/.test(s)) return false;
  const digits = s.replace(/[^0-9]/g, '').length;
  const letters = s.replace(/[^A-Za-z]/g, '').length;
  return digits >= 3 && letters >= 3;
};

// The keys of one table of a wrangler.toml's text, with their values as they are written.
const tableOf = (text, name) => {
  const out = {};
  let table = '';
  for (const raw of text.split(/\r?\n/)) {
    const line = uncommented(raw).trim();
    const head = /^\[\[?\s*([^\]]+?)\s*\]\]?$/.exec(line);
    if (head) table = head[1].replace(/\s+/g, '');
    const kv = head ? null : /^([A-Za-z0-9_-]+)\s*=\s*(.*)$/.exec(line);
    if (kv && table === name) out[kv[1]] = kv[2].trim();
  }
  return out;
};

// Every problem in one wrangler.toml's text, as "line N: what".
const problems = (text) => {
  const out = [];
  let table = '';
  text.split(/\r?\n/).forEach((raw, i) => {
    const line = uncommented(raw).trim();
    if (!line) return;
    const at = `line ${i + 1}`;
    const head = /^\[\[?\s*([^\]]+?)\s*\]\]?$/.exec(line);
    if (head) {
      table = head[1].replace(/\s+/g, '');
      return;
    }
    const kv = /^("?)([A-Za-z0-9_.-]+)\1\s*=\s*(.*)$/.exec(line);
    const key = kv ? kv[2] : null;
    const value = kv ? kv[3].trim() : line;
    const isVars = table === 'vars' || /^env\.[^.]+\.vars$/.test(table);
    if (key && isVars && !ALLOWED_VARS.has(key)) out.push(`${at}: [${table}] holds ${key}, which is not a plain setting`);
    if (key && SECRET_NAMES.has(key)) out.push(`${at}: the secret ${key} has a value in the file`);
    for (const s of strings(value)) {
      if (key && ID_KEYS.has(key) && RESOURCE_ID.test(s)) continue;
      if (looksSecret(s)) out.push(`${at}: a value looks like a key or a token`);
    }
  });
  return out;
};

test('E3: no wrangler.toml carries a secret (every Worker of the server)', () => {
  const files = tomlFiles().map((f) => relative(ROOT, f).split('\\').join('/')).sort();
  for (const w of ['wrangler.toml', 'admin/wrangler.toml', 'pay/wrangler.toml', 'match/wrangler.toml',
    'relay/wrangler.toml', 'diag/wrangler.toml', 'dl/wrangler.toml', 'backup/wrangler.toml', 'site/wrangler.toml',
    'watch/wrangler.toml']) {
    assert.ok(files.includes(w), `${w} is read`);
  }
  for (const f of files) {
    assert.deepEqual(problems(readFileSync(join(ROOT, f), 'utf8')), [], f);
  }
});

test('Workers Logs: every Worker keeps the lines its own code writes, no invocation log and no trace', () => {
  const files = tomlFiles().map((f) => relative(ROOT, f).split('\\').join('/')).sort();
  assert.ok(files.length >= 8, `${files.length} read`);
  const kept = (file) => {
    const text = readFileSync(join(ROOT, file), 'utf8');
    const logs = tableOf(text, 'observability.logs');
    return {
      file,
      enabled: tableOf(text, 'observability').enabled, // missing: a deploy turns the logs off
      lines: logs.enabled ?? 'true',
      invocation_logs: logs.invocation_logs, // missing: they are on
      traces: tableOf(text, 'observability.traces').enabled ?? 'false',
    };
  };
  for (const file of files) {
    assert.deepEqual(kept(file), { file, enabled: 'true', lines: 'true', invocation_logs: 'false', traces: 'false' });
  }
});

test('E3: the check finds a secret in [vars], in an environment, in any table or as a token, and passes ids and comments', () => {
  assert.deepEqual(problems('[vars]\nTEST_MODE = "false"\nMAX_ACCOUNTS = "100"   # a comment\n'), []);
  assert.deepEqual(problems('# AC_RULES = "{\\"BAN\\":{}}"\n[vars]\n# IP_KEY = "x"\n'), []);
  assert.deepEqual(problems('[[d1_databases]]\nbinding = "DB"\ndatabase_id = "0773e314-8ad7-48bb-aac5-e0d9fd98f7c7"\n'
    + '[[kv_namespaces]]\nid = "212c4494c2c247db816b401ffb957b92"\nmigrations_dir = "no-migrations-here-at-all"\n'), []);
  assert.deepEqual(problems('[triggers]\ncrons = ["*/5 * * * *"]\nname = "wa-api"\ncompatibility_date = "2026-11-01"\n'), []);

  assert.deepEqual(problems('[vars]\nAC_RULES = "{}"\n'), [
    'line 2: [vars] holds AC_RULES, which is not a plain setting',
    'line 2: the secret AC_RULES has a value in the file',
  ]);
  assert.deepEqual(problems('[env.production.vars]\nSOMETHING = "1"\n'),
    ['line 2: [env.production.vars] holds SOMETHING, which is not a plain setting']);
  assert.deepEqual(problems('[observability]\nREPORT_RULES = "{}"\n'),
    ['line 2: the secret REPORT_RULES has a value in the file']);
  assert.deepEqual(problems('[vars]\nMATCH_CF_URL = "fake0token1value2abc3def4"\n'),
    ['line 2: a value looks like a key or a token']);
  assert.deepEqual(problems('[[d1_databases]]\ndatabase_id = "notauuidbut0a1b2c3d4e5f6xyz"\n'),
    ['line 2: a value looks like a key or a token']);
  assert.deepEqual(problems('main = "-----BEGIN PRIVATE KEY-----"\n'), ['line 1: a value looks like a key or a token']);
  assert.deepEqual(problems('main = "rzp_test_fakefake"\n'), ['line 1: a value looks like a key or a token']);
});

test('E3: the secret names cover every secret the Workers read, and none is a plain setting', () => {
  for (const n of ALLOWED_VARS) assert.ok(!SECRET_NAMES.has(n), n);
  const src = ['src', 'admin/src', 'pay/src', 'match/src', 'relay/src', 'diag/src', 'dl/src', 'backup/src', 'site/src', 'watch/src'];
  const js = (dir) => readdirSync(dir, { withFileTypes: true }).flatMap((e) => (e.isDirectory()
    ? (SKIP_DIRS.has(e.name) ? [] : js(join(dir, e.name)))
    : (/\.(m?js)$/.test(e.name) ? [join(dir, e.name)] : [])));
  const read = new Set();
  for (const f of src.flatMap((d) => js(join(ROOT, d)))) {
    const text = readFileSync(f, 'utf8');
    for (const m of text.matchAll(/\benv\??\.([A-Z][A-Z0-9_]*)\b/g)) read.add(m[1]);
    for (const m of text.matchAll(/['"`]([A-Z][A-Z0-9]*(?:_[A-Z0-9]+)*)['"`]/g)) read.add(m[1]);
  }
  const secretLike = [...read].filter((n) => /(^|_)(KEY|TOKEN|SECRET|RULES|LIMITS|PATH)(_|$)/.test(n));
  assert.ok(secretLike.length >= 15, `found ${secretLike.length}`);
  for (const n of secretLike) assert.ok(SECRET_NAMES.has(n), `${n} is read by a Worker and is missing from SECRET_NAMES`);
  const ignore = readFileSync(join(ROOT, '.gitignore'), 'utf8').split(/\r?\n/).map((l) => l.trim());
  assert.ok(ignore.includes('.dev.vars'), 'the local secrets file of wrangler dev stays out of git');
});
