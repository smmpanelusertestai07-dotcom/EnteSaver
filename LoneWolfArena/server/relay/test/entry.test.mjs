// The Workers' main modules (wrangler.toml "main") may export only the handler (export default)
// and their Durable Object classes: workerd refuses to start a Worker whose main module exports
// anything else, such as a constant or a helper ("Incorrect type for map entry"). Node cannot
// import the relay's main module (it imports cloudflare:workers), so this reads the source.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const SERVER = new URL('../../', import.meta.url);

function entryOf(dir) {
  const toml = readFileSync(new URL(`${dir}wrangler.toml`, SERVER), 'utf8');
  const main = toml.match(/^main\s*=\s*"([^"]+)"/m)[1];
  const classes = [...toml.matchAll(/^class_name\s*=\s*"([^"]+)"/gm)].map((m) => m[1]);
  return { src: readFileSync(new URL(`${dir}${main}`, SERVER), 'utf8'), classes };
}

for (const [name, dir] of [
  ['wa-api', ''],
  ['wa-relay', 'relay/'],
  ['wa-pay', 'pay/'],
  ['wa-admin', 'admin/'],
  ['wa-dl', 'dl/'],
  ['wa-site', 'site/'],
  ['wa-match', 'match/'],
  ['wa-diag', 'diag/'],
  ['wa-backup', 'backup/'],
  ['wa-watch', 'watch/'],
]) {
  test(`${name}: the main module exports only the handler and its Durable Object classes`, () => {
    const { src, classes } = entryOf(dir);
    const exports = src.split('\n').filter((l) => /^export\b/.test(l));
    assert.equal(exports.filter((l) => /^export default\b/.test(l)).length, 1, 'one default export');
    const named = exports.filter((l) => !/^export default\b/.test(l));
    const classNames = named.map((l) => (l.match(/^export class (\w+) extends\b/) || [])[1]);
    assert.ok(!classNames.includes(undefined), `only classes besides the handler: ${named.join(' / ')}`);
    assert.deepEqual(classNames.sort(), [...classes].sort());
  });
}
