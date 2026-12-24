// What the site's tests share: a finished brand.json with invented names, the game's file in the
// store as tools/load_apk.mjs puts it there, a stand-in for Cloudflare's static files, and one
// request through the Worker.
import { createHash, randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { Ctx, KVShim, newDb } from '../../dl/test/helpers.mjs'; // (also gives Node FixedLengthStream)
import { PART_BYTES } from '../../dl/src/build.js';
import { appOf } from '../src/app.js';
import { Counter } from '../src/count.js';

export const SITE = new URL('../', import.meta.url);
export const read = (path) => readFileSync(new URL(path, SITE), 'utf8');
export const json = (path) => JSON.parse(read(path));
export const LINKS = json('links.json');
export const RAW = json('brand.json'); // as it is in the repository
export const NOW = Date.now(); // (a finished download is counted at the clock's own time)
export const sha = (b) => createHash('sha256').update(b).digest('hex');

// An invented file of the game: it only has to be bytes.
export function fakeApk(size = 3000) {
  const bytes = randomBytes(size);
  bytes.set([0x50, 0x4b, 0x03, 0x04], 0);
  return bytes;
}

// An invented trailer: the boxes of an MP4 that tools/pictures.mjs reads, without a film in it.
export function fakeTrailer({ early = true, codec = 'avc1', width = 1280, height = 720 } = {}) {
  const box = (type, body) => { const b = Buffer.alloc(8); b.writeUInt32BE(8 + body.length); b.write(type, 4, 'latin1'); return Buffer.concat([b, body]); };
  const tkhd = Buffer.alloc(84);
  tkhd.writeUInt32BE(width * 65536, 76);
  tkhd.writeUInt32BE(height * 65536, 80);
  const moov = box('moov', box('trak', Buffer.concat([box('tkhd', tkhd), box('mdia', Buffer.from(codec))])));
  const mdat = box('mdat', Buffer.alloc(500));
  return Buffer.concat([box('ftyp', Buffer.from('isom')), ...(early ? [moov, mdat] : [mdat, moov])]);
}

// An invented final text for legal/privacy.txt or terms.txt (the repository may still have the short
// note from before the launch, which cannot go live). The help sends to its part Delete my account.
export const FINAL = (name) => `status: final 2026-12-26\ntitle: ${name}\n\n# Who we are\nThis is the text of {studio} for {name}, {domain}.\n\n# Delete my account\nWrite to {mail}.`;

// brand.json as it will be when nothing is missing, with names nobody uses. o: what differs.
export function finished(o = {}, apk = null) {
  const domain = o.domain || 'kelpvarn.example';
  return {
    state: 'live',
    name: 'Kelpvarn',
    short_name: 'Kelpvarn',
    studio: 'Ombrel Works',
    domain,
    handles: { telegram: 'kelpvarn_tg', youtube: 'kelpvarn_yt', instagram: 'kelpvarn_ig', whatsapp: 'kelpvarn_wa' },
    launch: { day: '2026-12-27', hour: 18 },
    contact: { mail: 'support', complaints_officer: 'Asha Example' },
    ...o,
    app: {
      ...RAW.app,
      package: 'org.example.kelpvarn',
      version: '1.0.0',
      version_code: 7,
      bytes: apk ? apk.length : 91_234_567,
      about_mb: 90, // (not the real file's facts: the tests must hold whatever these are)
      free_mb: 300,
      min_sdk: 25,
      released: '2026-12-27',
      sha256: apk ? sha(apk) : 'ab'.repeat(32),
      certificate_sha256: 'cd'.repeat(32),
      ...(o.app || {}),
    },
    updated: '2026-12-26',
  };
}

// Cloudflare's static files, as far as the Worker sees them: a path has its page, any other the page
// "not found".
export class Assets {
  constructor(pages = {}) {
    this.pages = { '/': 'HOME', '/open': '<a href="intent://x/?s=direct#Intent;end">', '/busy': 'BUSY', ...pages };
    this.asked = [];
  }

  async fetch(req) {
    const { pathname } = new URL(req.url);
    this.asked.push(pathname);
    const page = this.pages[pathname];
    return new Response(page ?? 'NOT FOUND PAGE', { status: page === undefined ? 404 : 200, headers: { 'content-type': 'text/html; charset=utf-8' } });
  }
}

export async function envWith(apk) {
  const env = { KV: new KVShim(), DB: newDb(), ASSETS: new Assets() };
  if (apk) {
    const id = `s:${sha(apk).slice(0, 12)}`;
    for (let i = 0; i * PART_BYTES < apk.length; i++) {
      await env.KV.put(`${id}:${String(i).padStart(3, '0')}`, apk.subarray(i * PART_BYTES, (i + 1) * PART_BYTES));
    }
    await env.KV.put(`${id}:about`, JSON.stringify({ version: '1.0.0', bytes: apk.length, stored: '2026-12-27' }));
  }
  return env;
}

// One request to the Worker of `brand`: the answer with its body, once the counting is done too.
export function client(brand, env, { links = LINKS, counter = new Counter(0) } = {}) {
  const handle = appOf(brand, links, counter);
  return async (path, headers = {}, method = 'GET', now = NOW) => {
    const ctx = new Ctx();
    const res = await handle(new Request(new URL(path, `https://${brand.domain}`), { method, headers }), env, ctx, now);
    const body = Buffer.from(await res.arrayBuffer());
    await ctx.settle();
    return { status: res.status, headers: res.headers, to: res.headers.get('location'), body, text: body.toString('utf8') };
  };
}

export const days = (env) => env.DB.db.prepare('SELECT day, source, ver, visits, started, done FROM site_days ORDER BY day, source, ver').all().map((r) => ({ ...r }));

export const CHROME = 'Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/158.0.0.0 Mobile Safari/537.36';
export const INSTAGRAM = 'Mozilla/5.0 (Linux; Android 14; K Build/UP1A; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/158.0.0.0 Mobile Safari/537.36 Instagram 410.0.0.0.0 Android';
export const FACEBOOK = 'Mozilla/5.0 (Linux; Android 14; K Build/UP1A; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/158.0.0.0 Mobile Safari/537.36 [FB_IAB/FB4A;FBAV/530.0.0.0.0;]';
