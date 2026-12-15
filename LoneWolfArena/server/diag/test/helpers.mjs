// wa-diag test helpers: its own database on the game's D1 stand-in (../../test/helpers.mjs) with
// every migration of diag/migrations, a crash report the way the Unity game makes one, and POST
// /v1/diag through the Worker's own fetch handler.
import { randomBytes } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { D1Shim } from '../../test/helpers.mjs';
import worker from '../src/index.js';

const DIR = new URL('../migrations/', import.meta.url);
export const DIAG_MIGRATIONS = readdirSync(DIR).filter((f) => /^\d{4}_.*\.sql$/.test(f)).sort();
export const diagSql = (f) => readFileSync(new URL(f, DIR), 'utf8');

// A fresh wa-diag database (every migration, in order, as `wrangler d1 migrations apply` runs them).
export function diagDb() {
  const db = new D1Shim();
  for (const f of DIAG_MIGRATIONS) db.db.exec(diagSql(f));
  return db;
}

// The Worker secret DIAG_IP_KEY: a new random one for every run, set through the env object.
export const DIAG_IP_KEY = randomBytes(32).toString('base64');

export function diagEnv(vars = {}) {
  return { DIAG: diagDb(), DIAG_IP_KEY, ...vars };
}

// A report as the game sends one (o: fields to change; undefined drops one).
export function report(o = {}) {
  const r = {
    v: 1, app: 'unity', ver: '1.15.0', code: 33, os: 'Android 13', api: 33, model: 'SM-A145F', gfx: 'Vulkan', mem: 3800,
    scene: 'Arena', kind: 'exception', hash: '0123456789abcdef', type: 'NullReferenceException',
    frames: ['WolfArena.Game.Arena.NextRound', 'WolfArena.Game.Arena.Update'], log: ['+12.3s W Arena: round 3 of 5'],
    at: 1765000000000, count: 1, reason: '',
    ...o,
  };
  for (const k of Object.keys(r)) if (r[k] === undefined) delete r[k];
  return r;
}

// POST /v1/diag (o: ip, path, method, headers, raw: a body as it is).
export async function send(env, body, o = {}) {
  const method = o.method ?? 'POST';
  const headers = { 'content-type': 'application/json', 'cf-connecting-ip': o.ip ?? '203.0.113.9', ...(o.headers || {}) };
  const init = { method, headers };
  if (method !== 'GET' && method !== 'HEAD') {
    init.body = o.raw ?? (typeof body === 'string' ? body : JSON.stringify(body));
    if (init.body instanceof ReadableStream) init.duplex = 'half';
  }
  const res = await worker.fetch(new Request(`http://wa-diag.test${o.path ?? '/v1/diag'}`, init), env);
  const out = await res.json();
  return { status: res.status, body: out, headers: res.headers };
}
