// wa-dl test helpers: the Worker (its site files loaded as wrangler bundles them), a Workers KV
// stand-in, FixedLengthStream for node, the game's D1 stand-in (every migration: the download
// counter's table), a context whose waitUntil work can be awaited, and builds stored the way
// tools/pack.sh stores them (parts "<id>:000", ... and the manifest "m").
import { createHash, randomBytes } from 'node:crypto';
import { register } from 'node:module';
import { D1Shim, MIGRATION_FILES, migrationSql } from '../../test/helpers.mjs';

register('./site-loader.mjs', import.meta.url);

// workerd's FixedLengthStream: an identity stream that errors when the bytes written are not the
// length it was made with (the runtime then sends that length as Content-Length).
if (typeof globalThis.FixedLengthStream !== 'function') {
  globalThis.FixedLengthStream = class FixedLengthStream extends TransformStream {
    constructor(length) {
      let seen = 0;
      super({
        transform(chunk, ctl) {
          seen += chunk.byteLength;
          if (seen > length) ctl.error(new TypeError('FixedLengthStream: too many bytes'));
          else ctl.enqueue(chunk);
        },
        flush(ctl) {
          if (seen !== length) ctl.error(new TypeError(`FixedLengthStream: ${seen} bytes of ${length}`));
        },
      });
      this.expectedLength = length;
    }
  };
}

// (imported once the hook above is in place: these load site/'s pictures and fonts)
export const worker = (await import('../src/index.js')).default;
export const { handle } = await import('../src/app.js');
export const { ASSETS } = await import('../src/assets.js');
export const page = await import('../src/page.js');

// A token like the real one: a new random one every run (the real one is a Worker secret).
export const TOKEN = randomBytes(36).toString('base64url'); // 48 characters
export const ORIGIN = 'https://wa-dl.test';
export const BASE = `${ORIGIN}/${TOKEN}/`;

// ---- Workers KV stand-in -------------------------------------------------------------------------
export class KVShim {
  constructor() {
    this.map = new Map();
    this.reads = []; // [key, type]
    this.fail = null; // an Error: every get throws it (KV down)
    this.chunk = 64 * 1024; // the size of the chunks a 'stream' read gives
  }

  async put(key, value) {
    this.map.set(key, typeof value === 'string' ? Buffer.from(value, 'utf8') : Buffer.from(value));
  }

  async delete(key) {
    this.map.delete(key);
  }

  async get(key, type = 'text') {
    await new Promise((r) => setImmediate(r));
    this.reads.push([key, type]);
    if (this.fail) throw this.fail;
    const v = this.map.get(key);
    if (v === undefined) return null;
    if (type === 'text') return v.toString('utf8');
    if (type === 'json') return JSON.parse(v.toString('utf8'));
    if (type === 'arrayBuffer') return v.buffer.slice(v.byteOffset, v.byteOffset + v.byteLength);
    if (type === 'stream') {
      let at = 0;
      const size = this.chunk;
      return new ReadableStream({
        type: 'bytes',
        pull(ctl) {
          if (at >= v.length) {
            ctl.close();
            ctl.byobRequest?.respond(0); // (a reader with a buffer of its own hears of the end so)
            return;
          }
          ctl.enqueue(new Uint8Array(v.subarray(at, Math.min(v.length, at + size))));
          at += size;
        },
      });
    }
    throw new Error(`KVShim: type ${type}`);
  }

  partReads() {
    return this.reads.filter(([k]) => k !== 'm');
  }
}

// ---- env, context, requests ---------------------------------------------------------------------
export function newDb() {
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES) DB.db.exec(migrationSql(f));
  return DB;
}

export function dlEnv(o = {}) {
  const env = { TOKEN, KV: new KVShim(), NEW_HOME: '', ...o }; // (the page that offers the file: home.test.mjs has the other)
  if (!('DB' in o)) env.DB = newDb();
  return env;
}

export class Ctx {
  constructor() {
    this.tasks = [];
  }

  waitUntil(p) {
    this.tasks.push(Promise.resolve(p));
  }

  async settle() {
    for (let i = 0; i < this.tasks.length; i++) await this.tasks[i];
  }
}

// One request through the Worker's fetch handler: {res, ctx}. path: after the origin ("/x") or a
// path under the token ("WolfArena-1.0.0.apk" -> BASE + it).
export async function fetchDl(env, path, init = {}) {
  const ctx = new Ctx();
  const url = path.startsWith('/') || path.startsWith('http') ? new URL(path, ORIGIN) : new URL(path, BASE);
  const res = await worker.fetch(new Request(url, init), env, ctx);
  return { res, ctx };
}

// The whole answer: {status, headers, body (Buffer), text}, after the background work is done.
export async function get(env, path, init = {}) {
  const { res, ctx } = await fetchDl(env, path, init);
  const body = Buffer.from(await res.arrayBuffer());
  await ctx.settle();
  return { status: res.status, headers: res.headers, body, text: body.toString('utf8') };
}

// ---- builds ---------------------------------------------------------------------------------------
const sha = (b) => createHash('sha256').update(b).digest('hex');

// A build as pack.sh makes it: bytes (a fake APK: "PK\3\4" and random bytes) and its manifest
// entry. o: size, psize, version, name, date, notes.
export function makeBuild(o = {}) {
  const size = o.size ?? 2500;
  const bytes = randomBytes(size);
  bytes.set([0x50, 0x4b, 0x03, 0x04], 0);
  const sha256 = sha(bytes);
  const psize = o.psize ?? 1000;
  const version = o.version ?? '1.14.0';
  return {
    bytes,
    entry: {
      id: sha256.slice(0, 12),
      name: o.name ?? `WolfArena-${version}.apk`,
      size,
      parts: Math.ceil(size / psize),
      psize,
      sha256,
      version,
      date: o.date ?? Date.UTC(2026, 11, 5, 6, 30),
      notes: o.notes ?? ['New: the download site', 'Faster lobby'],
    },
  };
}

// Stores the build's parts and (unless o.manifest === false) the manifest {..entry, prev}.
export async function publish(env, build, o = {}) {
  const { bytes, entry } = build;
  for (let i = 0; i < entry.parts; i++) {
    await env.KV.put(`${entry.id}:${String(i).padStart(3, '0')}`, bytes.subarray(i * entry.psize, Math.min(bytes.length, (i + 1) * entry.psize)));
  }
  if (o.manifest !== false) await env.KV.put('m', JSON.stringify({ ...entry, prev: o.prev ? o.prev.entry : null }));
  return build;
}

// The downloads counter's rows (table downloads).
export const downloads = (env) => env.DB.db.prepare('SELECT day, build, ver, started, done FROM downloads ORDER BY day, build').all().map((r) => ({ ...r }));
