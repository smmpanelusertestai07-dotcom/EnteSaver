#!/usr/bin/env node
// Puts the game's file into Cloudflare's store, from where the site hands it out (src/app.js):
//
//   node site/tools/load_apk.mjs <file.apk>      stores it. brand.json must already name this file
//                                                (tools/apk.mjs <file.apk> --write). Players get it
//                                                only with the next deploy, never half
//   node site/tools/load_apk.mjs --list          the files that lie in the store
//   node site/tools/load_apk.mjs --delete <id>   takes an old one out (never the one of brand.json).
//                                                Keep the one before the current: the way back needs it
//
// It wants two things from the environment, and never prints them:
//   CLOUDFLARE_API_TOKEN   a token with "Workers KV Storage: Edit"
//   CF_ACCOUNT_ID          or CLOUDFLARE_ACCOUNT_ID
//
// The file lies there in parts of 20 MiB under "s:<id>:000", "s:<id>:001", ... (id: the start of its
// SHA-256), and "s:<id>:about" says which version it is. A new file has a new id, so nothing that is
// being downloaded is ever changed. Every part is read back and compared before this tool says yes.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { setTimeout as sleep } from 'node:timers/promises';
import { PART_BYTES } from '../../dl/src/build.js';
import { buildOf } from '../src/brand.js';
import { factsOf, fileFaults, today } from './apk.mjs';
import { readFile, readJson } from './files.mjs';
import { fileChecks } from './ready.mjs';

const sha256 = (b) => createHash('sha256').update(b).digest('hex');
const partKey = (id, i) => `${id}:${String(i).padStart(3, '0')}`;

// The store as Cloudflare's API has it. A call that fails is made again (5 times); only a "not
// found" is an answer.
export function storeOf({ token, account, namespace, ask = fetch, wait = sleep, api = 'https://api.cloudflare.com/client/v4' }) {
  const base = `${api}/accounts/${account}/storage/kv/namespaces/${namespace}`;
  const call = async (method, path, body, what) => {
    let last = '';
    for (let i = 0; i < 5; i++) {
      if (i) await wait(5000);
      try {
        const r = await ask(`${base}/${path}`, { method, headers: { authorization: `Bearer ${token}`, ...(body ? { 'content-type': 'application/octet-stream' } : {}) }, body, signal: AbortSignal.timeout(900_000) });
        if (r.ok) return Buffer.from(await r.arrayBuffer());
        if (r.status === 404 && method === 'GET') return null;
        const words = await r.json().then((j) => (j.errors || []).map((e) => e.message).join('; '), () => '');
        last = `${r.status} ${words}`.trim();
        if (r.status === 401 || r.status === 403) break; // a wrong token stays wrong
      } catch (e) { last = e.cause?.code || e.name; }
    }
    throw new Error(`${what} failed: ${last}`);
  };
  return {
    put: (key, bytes) => call('PUT', `values/${encodeURIComponent(key)}`, bytes, `storing ${key}`),
    get: (key) => call('GET', `values/${encodeURIComponent(key)}`, undefined, `reading ${key}`),
    remove: (key) => call('DELETE', `values/${encodeURIComponent(key)}`, undefined, `deleting ${key}`),
    async keys(prefix) {
      const out = [];
      for (let cursor = ''; ;) {
        const page = JSON.parse(await call('GET', `keys?limit=1000&prefix=${encodeURIComponent(prefix)}${cursor && `&cursor=${encodeURIComponent(cursor)}`}`, undefined, 'the list of the store'));
        out.push(...page.result.map((k) => k.name));
        cursor = page.result_info?.cursor || '';
        if (!cursor) return out;
      }
    },
  };
}

export async function load(raw, bytes, store, { say = console.log, wait = sleep, day = today() } = {}) {
  const f = factsOf(bytes);
  const faults = [...fileFaults(f), ...fileChecks(raw, f)[0].faults];
  if (faults.length) throw new Error(`nothing was stored:\n${faults.map((x) => `  - ${x}`).join('\n')}`);
  const build = buildOf(raw);
  const part = (i) => bytes.subarray(i * PART_BYTES, (i + 1) * PART_BYTES);
  say(`${build.name}, ${build.size} bytes, in ${build.parts} parts as ${build.id}`);
  for (let i = 0; i < build.parts; i++) {
    await store.put(partKey(build.id, i), part(i));
    say(`  stored ${i + 1} of ${build.parts}`);
  }
  for (let i = 0; i < build.parts; i++) {
    for (let n = 1; ; n++) { // the store needs up to a minute until every place has a new value
      const back = await store.get(partKey(build.id, i));
      if (back && sha256(back) === sha256(part(i))) break;
      if (n === 12) throw new Error(`part ${i + 1} does not come back as it was stored: run this again`);
      await wait(10_000);
    }
    say(`  read back ${i + 1} of ${build.parts}: the same`);
  }
  await store.put(`${build.id}:about`, Buffer.from(JSON.stringify({ version: build.version, bytes: build.size, stored: day })));
  return build;
}

// The files in the store: [{id, version, bytes, stored, parts, whole, current}]
export async function listed(raw, store) {
  const keys = await store.keys('s:');
  const ids = [...new Set(keys.map((k) => /^(s:[0-9a-f]{12}):/.exec(k)?.[1]).filter(Boolean))];
  const current = buildOf(raw)?.id;
  return Promise.all(ids.map(async (id) => {
    const about = keys.includes(`${id}:about`) ? JSON.parse(await store.get(`${id}:about`)) : {};
    const parts = keys.filter((k) => new RegExp(`^${id}:\\d{3}$`).test(k)).length;
    return { id, version: '?', bytes: 0, stored: '?', ...about, parts, whole: about.bytes > 0 && parts === Math.ceil(about.bytes / PART_BYTES), current: id === current };
  }));
}

export async function forget(raw, id, store) {
  if (!/^s:[0-9a-f]{12}$/.test(id)) throw new Error('an id looks like s:0123456789ab (--list shows them)');
  if (buildOf(raw)?.id === id) throw new Error(`${id} is the file that brand.json names: players download it`);
  const keys = (await store.keys(`${id}:`)).filter((k) => k.startsWith(`${id}:`));
  for (const k of keys) await store.remove(k);
  return keys.length;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const args = process.argv.slice(2);
  const token = process.env.CLOUDFLARE_API_TOKEN;
  const account = process.env.CF_ACCOUNT_ID || process.env.CLOUDFLARE_ACCOUNT_ID;
  const namespace = /\[\[kv_namespaces\]\]\s+binding = "KV"\s+id = "([0-9a-f]{32})"/.exec(readFile('wrangler.toml').toString('utf8'))?.[1];
  try {
    if (!args.length) throw new Error('node site/tools/load_apk.mjs <file.apk> | --list | --delete <id>');
    if (!token || !account) throw new Error('set CLOUDFLARE_API_TOKEN and CF_ACCOUNT_ID first (their values stay in the environment)');
    const store = storeOf({ token, account, namespace });
    const raw = readJson('brand.json');
    if (args[0] === '--list') {
      for (const b of await listed(raw, store)) console.log(`${b.id}  ${b.version.padEnd(10)} ${(b.bytes / 1e6).toFixed(1).padStart(6)} MB  stored ${b.stored}${b.current ? '  <- brand.json' : ''}${b.whole ? '' : '  NOT WHOLE'}`);
    } else if (args[0] === '--delete') console.log(`deleted ${await forget(raw, args[1] || '', store)} keys of ${args[1]}`);
    else {
      await load(raw, readFileSync(args[0]), store);
      console.log('\nIt is in the store. Players get it with the next deploy: tools/ready.mjs, then deploy (server/SITE.txt).');
    }
  } catch (e) { console.error(`load_apk: ${e.message}`); process.exit(1); }
}
