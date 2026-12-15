// wa-dl's wrangler.toml (SERVER.txt DOWNLOAD SITE): one address only (no preview URL for each
// uploaded version), and a log that never keeps the secret first path segment: Workers Logs keep
// what the code writes, without invocation logs (each request's URL, headers and IP).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { ORIGIN, TOKEN, dlEnv, fetchDl, get, makeBuild, publish } from './helpers.mjs';

const TOML = readFileSync(new URL('../wrangler.toml', import.meta.url), 'utf8');

// The keys of a wrangler.toml as "table.key" -> its value's text (enough for these checks).
function tomlKeys(text) {
  const out = {};
  let table = '';
  for (const raw of text.split('\n')) {
    const line = raw.replace(/\s+#.*$|^#.*$/, '').trim();
    if (!line) continue;
    const head = /^\[\[?\s*([^\]]+?)\s*\]\]?$/.exec(line);
    if (head) table = head[1];
    else {
      const kv = /^([\w.-]+)\s*=\s*(.+)$/.exec(line);
      if (kv) out[table ? `${table}.${kv[1]}` : kv[1]] = kv[2];
    }
  }
  return out;
}

test('wrangler.toml: no preview URLs; Workers Logs on, without invocation logs (no URL with the token, header or IP in them), no traces', () => {
  const keys = tomlKeys(TOML);
  assert.equal(keys.name, '"wa-dl"');
  assert.equal(keys.preview_urls, 'false');
  assert.equal(keys['observability.enabled'], 'true');
  assert.equal(keys['observability.logs.invocation_logs'], 'false');
  const more = Object.keys(keys).filter((k) => k.startsWith('observability.') && !['observability.enabled', 'observability.logs.invocation_logs'].includes(k));
  assert.deepEqual(more, [], 'nothing else turned on (traces, sampling, other destinations)');
  // the bundling rules stay a key of the Worker itself, not of a table above them
  assert.ok('rules' in keys, 'rules: top level');
  const settings = TOML.split('\n').filter((l) => !l.trim().startsWith('#')).join('\n');
  assert.doesNotMatch(settings, /\btoken\s*=|secret|password/i, 'no secret in the file');
});

test("what the Worker logs never holds the token: TOKEN unset, the store down, a part missing", async (t) => {
  const lines = [];
  t.mock.method(console, 'error', (...a) => lines.push(a.map(String).join(' ')));
  t.mock.method(console, 'log', (...a) => lines.push(a.map(String).join(' ')));
  t.mock.method(console, 'warn', (...a) => lines.push(a.map(String).join(' ')));
  // the store down: the page says so, the file and the test slot answer 503; a part gone: the download stops
  const down = dlEnv();
  down.KV.fail = new Error('KV is down');
  assert.equal((await get(down, `${ORIGIN}/${TOKEN}/`)).status, 503);
  assert.equal((await get(down, `${ORIGIN}/${TOKEN}/WolfArena-1.14.0.apk`)).status, 503);
  assert.equal((await get(down, `${ORIGIN}/${TOKEN}/t/${'a'.repeat(32)}/WolfArena-1.14.0.apk`)).status, 503);
  const env = dlEnv();
  const b = await publish(env, makeBuild({ size: 3000, psize: 1000 }));
  await env.KV.delete(`${b.entry.id}:001`);
  const { res, ctx } = await fetchDl(env, `${ORIGIN}/${TOKEN}/${b.entry.name}`);
  assert.equal(res.status, 200);
  await assert.rejects(res.arrayBuffer(), 'the download breaks off');
  await ctx.settle();
  // no TOKEN at all: every path 404, said once
  await get(dlEnv({ TOKEN: undefined }), `${ORIGIN}/${TOKEN}/`);
  assert.ok(lines.length >= 4, `the Worker said what went wrong (${lines.length} lines)`);
  for (const line of lines) {
    assert.ok(!line.includes(TOKEN), `no token in: ${line}`);
    assert.doesNotMatch(line, /https?:\/\//, `no address in: ${line}`);
  }
});
