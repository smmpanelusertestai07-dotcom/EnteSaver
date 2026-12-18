// The Workers' wrangler.toml files, read as text: one address per Worker (no preview URL for each
// uploaded version), and Workers Logs that keep only what the code writes (no invocation logs:
// those would keep every request's URL, headers and IP).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { NOTES_CRON } from '../src/notify.js';

const tomlOf = (path) => readFileSync(new URL(path, import.meta.url), 'utf8');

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

const API = tomlKeys(tomlOf('../wrangler.toml'));

test('wrangler.toml: wa-api has no preview urls', () => {
  assert.equal(API.name, '"wa-api"');
  assert.equal(API.workers_dev, 'true');
  assert.equal(API.preview_urls, 'false');
});

test('wa-api turns logs on without invocation logs', () => {
  assert.equal(API['observability.enabled'], 'true');
  assert.equal(API['observability.logs.invocation_logs'], 'false');
  const more = Object.keys(API).filter((k) => k.startsWith('observability.') && !['observability.enabled', 'observability.logs.invocation_logs'].includes(k));
  assert.deepEqual(more, [], 'nothing else turned on (traces, sampling, other destinations)');
  // the Worker's own keys stay above the tables (a key after [observability] would belong to it)
  for (const k of ['name', 'main', 'compatibility_date', 'workers_dev', 'preview_urls']) assert.ok(k in API, `${k}: top level`);
  // the 5-minute cron (the money parts), and the notes cron (src/notify.js: its schedule is how
  // scheduled() tells them apart)
  assert.deepEqual(API['triggers.crons'], `["*/5 * * * *", "${NOTES_CRON}"]`, 'the crons stay in [triggers]');
});

const PAY = tomlKeys(tomlOf('../pay/wrangler.toml'));

test('pay/wrangler.toml: wa-pay has no preview urls', () => {
  assert.equal(PAY.name, '"wa-pay"');
  assert.equal(PAY.workers_dev, 'true');
  assert.equal(PAY.preview_urls, 'false');
});

test('wa-pay turns logs on without invocation logs', () => {
  assert.equal(PAY['observability.enabled'], 'true');
  assert.equal(PAY['observability.logs.invocation_logs'], 'false');
  const more = Object.keys(PAY).filter((k) => k.startsWith('observability.') && !['observability.enabled', 'observability.logs.invocation_logs'].includes(k));
  assert.deepEqual(more, [], 'nothing else turned on (traces, sampling, other destinations)');
  for (const k of ['name', 'main', 'compatibility_date', 'workers_dev', 'preview_urls']) assert.ok(k in PAY, `${k}: top level`);
  // the binding to the game API stays its own table (a key after [observability] would belong to it)
  assert.equal(PAY['services.binding'], '"API"');
  assert.equal(PAY['services.service'], '"wa-api"');
});
