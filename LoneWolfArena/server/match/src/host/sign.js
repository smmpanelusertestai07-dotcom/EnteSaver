// Signed requests between wa-api and the match hosts (design/MATCH_SERVER.txt, HOSTS AND STORAGE):
// wa-api asks a host's matchmaker (POST /v1/mm) and a host reports results and kicks to wa-api
// (POST /v1/match/report). Both directions sign the same way, with the host's own secret (HOST_KEY:
// MATCH_SERVER_KEY_CF for the Cloudflare host, MATCH_SERVER_KEY_NODE for the Node host; at least
// 32 characters; set with wrangler secret put and as the VM's environment variable, never in a
// file), so a key that leaks from one host cannot speak for the other:
//
//   X-WAM-Ts:  unix ms when it was made (accepted within 60 s either way)
//   X-WAM-Sig: base64url(HMAC-SHA256(<the host's key>, "WAM1\n<METHOD>\n<PATH>\n<ts>\n<sha256 hex of the body>"))
//
// A replay within the 60 s changes nothing: every request is idempotent (an ask answers the same
// seat again; a report carries its own id). WebCrypto only: Cloudflare's runtime and Node both have it.
//
// Until wa-api signs with a key per host, a host without its own key uses the one shared
// MATCH_SERVER_KEY both had before (hostKey); with its own key set, the shared one is never read.
//
// The room pass: while the owner's runtime setting room_pass is on, the Cloudflare host gives a
// room's Durable Object only a room id wa-api handed out (a name nobody handed out never reaches,
// and never makes, an object; cf/room_do.js roomOf). wa-api then writes the pass after the room id
// in the phone's url, /v1/match/<room id>_<pass>, made with the Cloudflare host's key (while the
// setting is off, the url carries the room id alone, and the host takes that too):
//
//   pass = base64url(the first 16 bytes of HMAC-SHA256(<the host's key>, "WAM1-ROOM\n<room id>")): 22 characters
import { b64url, hmacKey, unb64url } from './ticket.js';

export const SIGN_SKEW_MS = 60000;
const encoder = new TextEncoder();

/** Each host's own secret (the environment's name). */
export const HOST_KEY = Object.freeze({ cf: 'MATCH_SERVER_KEY_CF', node: 'MATCH_SERVER_KEY_NODE' });
/** The one key both hosts had before: read only by a host without its own. */
export const SHARED_KEY = 'MATCH_SERVER_KEY';

/** A host's signing secret from its environment ('cf' or 'node'): its own, else the shared one. */
export function hostKey(env, host) {
  if (!Object.hasOwn(HOST_KEY, host)) return undefined;
  const own = env?.[HOST_KEY[host]];
  return typeof own === 'string' && own !== '' ? own : env?.[SHARED_KEY];
}

export const ROOM_PASS_LEN = 22;
/** A room id that has room for its pass in the url's 64 characters (and the "_" before it). */
export const PASSED_ROOM_ID = /^[A-Za-z0-9_-]{1,41}$/;

/** The pass of a room id (null without a usable key, or for an id too long to carry one). */
export async function roomPass(secret, room) {
  const key = await hmacKey(secret);
  if (!key || typeof room !== 'string' || !PASSED_ROOM_ID.test(room)) return null;
  const mac = new Uint8Array(await crypto.subtle.sign('HMAC', key, encoder.encode(`WAM1-ROOM\n${room}`)));
  return b64url(mac.subarray(0, 16));
}

/** The url's last part for a room: "<room id>_<pass>" (null as roomPass). */
export async function passedRoom(secret, room) {
  const pass = await roomPass(secret, room);
  return pass === null ? null : `${room}_${pass}`;
}

/** The room id of a url's last part when it carries the room's pass, else null (no usable key: always null). */
export async function roomOfPassed(secret, part) {
  if (typeof part !== 'string' || part.length < ROOM_PASS_LEN + 2 || part.length > 64 || part[part.length - ROOM_PASS_LEN - 1] !== '_') return null;
  const room = part.slice(0, -(ROOM_PASS_LEN + 1));
  const want = await roomPass(secret, room);
  if (want === null) return null;
  const got = part.slice(-ROOM_PASS_LEN);
  let diff = 0;
  for (let i = 0; i < ROOM_PASS_LEN; i++) diff |= want.charCodeAt(i) ^ got.charCodeAt(i);
  return diff === 0 ? room : null;
}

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
