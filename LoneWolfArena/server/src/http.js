// Responses, errors and the request body (capped, JSON).
import { MAX_BODY } from './config.js';

// A failure answer: HTTP status + {"ok": false, "err": code, ...extra}.
export class HttpError extends Error {
  constructor(status, code, extra) {
    super(code);
    this.status = status;
    this.code = code;
    this.extra = extra;
  }
}

export const bad = () => new HttpError(400, 'bad');

// (HTTPS only from the first answer on, for two years: the admin panel's value)
const HEADERS = {
  'content-type': 'application/json; charset=utf-8',
  'cache-control': 'no-store',
  'x-content-type-options': 'nosniff',
  'strict-transport-security': 'max-age=63072000; includeSubDomains',
};

// Every answer carries "now" (server unix ms).
export function reply(status, obj, now) {
  return new Response(JSON.stringify({ ...obj, now }), { status, headers: HEADERS });
}

export const ok = (obj, now) => reply(200, { ok: true, ...obj }, now);

export const fail = (status, err, extra, now) => reply(status, { ok: false, err, ...(extra || {}) }, now);

// The exact body bytes, at most `max` of them (413 "big" past that, without reading on).
export async function readBody(req, max = MAX_BODY) {
  const len = req.headers.get('content-length');
  if (len !== null && !(/^\d{1,9}$/.test(len) && Number(len) <= max)) throw new HttpError(413, 'big');
  if (!req.body) return new Uint8Array(0);
  const reader = req.body.getReader();
  const parts = [];
  let n = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    n += value.byteLength;
    if (n > max) {
      try {
        await reader.cancel();
      } catch {
        // the body is dropped either way
      }
      throw new HttpError(413, 'big');
    }
    parts.push(value);
  }
  if (parts.length === 1) return parts[0];
  const out = new Uint8Array(n);
  let at = 0;
  for (const p of parts) {
    out.set(p, at);
    at += p.byteLength;
  }
  return out;
}

const decoder = new TextDecoder('utf-8', { fatal: true });

// A POST body as a JSON object; an empty body is {}. Anything else: 400 "bad".
export function parseJson(bytes) {
  if (bytes.length === 0) return {};
  let v;
  try {
    v = JSON.parse(decoder.decode(bytes));
  } catch {
    throw bad();
  }
  if (v === null || typeof v !== 'object' || Array.isArray(v)) throw bad();
  return v;
}
