// Admin panel test helpers: the Worker (its ui files loaded as text modules, as wrangler bundles
// them), an env on the game's D1 stand-in (../../test/helpers.mjs: every migration) with a secret
// path, admin users made the way tools/make_admin.mjs makes them, and a browser stand-in that keeps
// the cookie and sends what the page sends (X-WA-Admin, Origin, JSON).
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { register } from 'node:module';
import { makeHash } from '../src/password.js';
import { makeEnv } from '../../test/helpers.mjs';

register('./ui-loader.mjs', import.meta.url);
export const admin = (await import('../src/index.js')).default;

// The secret path: a new random one for every run, set through the env object (the real one is a
// Worker secret and is in no file).
export const SECRET = randomBytes(32).toString('base64url');
export const ORIGIN = 'https://wa-admin.test';
export const BASE = `${ORIGIN}/${SECRET}/`;
export const PASSWORD = 'correct horse battery staple';

export function adminEnv(vars = {}, cfg) {
  return makeEnv({ ADMIN_PATH: SECRET, ...vars }, cfg);
}

export async function addAdmin(env, name = 'owner', password = PASSWORD, o = {}) {
  const h = await makeHash(password);
  const at = o.changed ?? Date.now();
  env.DB.db
    .prepare('INSERT INTO admin_users (name, salt, hash, iter, created, changed) VALUES (?, ?, ?, ?, ?, ?)')
    .run(name, h.salt, h.hash, h.iter, at, at);
  return { name, password };
}

export const UA_PHONE = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';

export async function fetchAdmin(env, url, init) {
  return admin.fetch(new Request(url, init), env);
}

export class Browser {
  // o.base: the panel's address (another secret path than SECRET)
  constructor(env, o = {}) {
    this.env = env;
    this.cookie = '';
    this.ip = o.ip ?? '203.0.113.5';
    this.origin = o.origin ?? ORIGIN;
    this.ua = o.ua ?? UA_PHONE;
    this.base = o.base ?? BASE;
    this.lastSetCookie = null;
  }

  async raw(method, path, body, headers = {}) {
    const h = { 'cf-connecting-ip': this.ip, 'user-agent': this.ua, ...headers };
    if (this.cookie) h.cookie = `__Host-wa_admin=${this.cookie}`;
    const res = await fetchAdmin(this.env, this.base + path, { method, headers: h, body });
    const set = res.headers.get('set-cookie');
    if (set) {
      this.lastSetCookie = set;
      const m = /^__Host-wa_admin=([^;]*)/.exec(set);
      if (m) this.cookie = m[1];
    }
    return res;
  }

  // o.headers: more or other headers; o.drop: headers the page sends that this call leaves out
  async api(method, name, body, o = {}) {
    const headers = { 'x-wa-admin': '1', 'sec-fetch-site': 'same-origin' };
    if (method === 'POST') {
      headers.origin = this.origin;
      headers['content-type'] = 'application/json';
    }
    Object.assign(headers, o.headers || {});
    for (const k of o.drop || []) delete headers[k];
    const res = await this.raw(method, `api/${name}`, method === 'POST' ? (typeof body === 'string' ? body : JSON.stringify(body ?? {})) : undefined, headers);
    const text = await res.text();
    let parsed;
    try {
      parsed = JSON.parse(text);
    } catch {
      parsed = { text };
    }
    return { status: res.status, body: parsed, headers: res.headers, text };
  }

  get(name, params, o) {
    const q = params ? `?${new URLSearchParams(params)}` : '';
    return this.api('GET', name + q, undefined, o);
  }

  post(name, body, o) {
    return this.api('POST', name, body, o);
  }

  async login(name = 'owner', password = PASSWORD) {
    const r = await this.post('login', { name, password });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    return r;
  }
}

// A browser of a logged-in admin (made first when given).
export async function loggedIn(env, name = 'owner', o = {}) {
  if (o.make !== false) await addAdmin(env, name, o.password ?? PASSWORD);
  const b = new Browser(env, o);
  await b.login(name, o.password ?? PASSWORD);
  return b;
}

let opCount = 0;
export const newOp = () => `test-op-${++opCount}-${Math.random().toString(36).slice(2, 10)}`;

// The audit rows of an action (newest last), their detail parsed.
export function logRows(env, action) {
  return env.DB.db
    .prepare('SELECT n, at, user, action, target, detail, reason FROM admin_log WHERE action = ? ORDER BY n')
    .all(action)
    .map((r) => ({ ...r, detail: JSON.parse(r.detail) }));
}
