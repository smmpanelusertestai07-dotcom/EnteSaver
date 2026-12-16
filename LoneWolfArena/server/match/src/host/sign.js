// Signed requests between wa-api and the match hosts (design/MATCH_SERVER.txt, HOSTS AND STORAGE):
// wa-api asks a host's matchmaker (POST /v1/mm) and a host reports results and kicks to wa-api
// (POST /v1/match/report). Both directions sign the same way, with the secret MATCH_SERVER_KEY
// (at least 32 characters; set with wrangler secret put and as the VM's environment variable,
// never in a file):
//
//   X-WAM-Ts:  unix ms when it was made (accepted within 60 s either way)
//   X-WAM-Sig: base64url(HMAC-SHA256(MATCH_SERVER_KEY, "WAM1\n<METHOD>\n<PATH>\n<ts>\n<sha256 hex of the body>"))
//
// A replay within the 60 s changes nothing: every request is idempotent (an ask answers the same
// seat again; a report carries its own id). WebCrypto only: Cloudflare's runtime and Node both have it.
import { b64url, hmacKey, unb64url } from './ticket.js';

export const SIGN_SKEW_MS = 60000;
const encoder = new TextEncoder();

export async function sha256Hex(bytes) {
  const h = new Uint8Array(await crypto.subtle.digest('SHA-256', bytes));
  return [...h].map((x) => x.toString(16).padStart(2, '0')).join('');
}

const textOf = async (method, path, ts, body) => `WAM1\n${method}\n${path}\n${ts}\n${await sha256Hex(body)}`;

/** The headers of a signed request (null without a usable key). body: the exact bytes sent. */
export async function signHeaders(secret, method, path, body, now) {
  const key = await hmacKey(secret);
  if (!key) return null;
  const ts = String(Math.floor(now));
  const sig = new Uint8Array(await crypto.subtle.sign('HMAC', key, encoder.encode(await textOf(method, path, ts, body))));
  return { 'x-wam-ts': ts, 'x-wam-sig': b64url(sig) };
}

/**
 * Whether a request is signed with the secret: headers (a Headers or a plain object of lower-case
 * names), its method, path and exact body bytes, the receiver's clock.
 */
export async function checkSigned(secret, headers, method, path, body, now) {
  const get = (n) => (typeof headers?.get === 'function' ? headers.get(n) : headers?.[n]) ?? '';
  const ts = String(get('x-wam-ts'));
  if (!/^[0-9]{1,16}$/.test(ts) || Math.abs(Number(ts) - now) > SIGN_SKEW_MS) return false;
  const sig = unb64url(String(get('x-wam-sig')));
  const key = await hmacKey(secret);
  if (!sig || sig.length !== 32 || !key) return false;
  return crypto.subtle.verify('HMAC', key, sig, encoder.encode(await textOf(method, path, ts, body)));
}

/** A signed JSON request: {headers, body} ready for fetch (null without a usable key). */
export async function signedJson(secret, method, path, value, now) {
  const body = encoder.encode(JSON.stringify(value));
  const h = await signHeaders(secret, method, path, body, now);
  if (!h) return null;
  return { headers: { ...h, 'content-type': 'application/json' }, body };
}
