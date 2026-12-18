// TWO-STEP LOGIN (2FA): a time-based code from an authenticator app on top of the password
// (RFC 6238 TOTP, the form every authenticator app makes: HMAC-SHA1, 6 digits, a 30-second step).
//
// - A code is taken for its own step, the step before or the step after (30 seconds of clock drift
//   either way), and once only: the step of the last code taken is kept (admin_users.totp_step),
//   so a code seen over a shoulder or sent twice is refused.
// - The secret: 20 random bytes (RFC 4226's length), shown ONCE when it is set up, as a setup key
//   (base32) and as an otpauth:// link. The database keeps it only encrypted: AES-256-GCM under the
//   Worker secret ADMIN_TOTP_KEY (32 random bytes in base64), with the admin's name as additional
//   data (a value copied to another admin's row does not open). The key is never in a file.
// - Without a usable ADMIN_TOTP_KEY nobody can turn two-step login on (503 "totp_key"), and an
//   admin who has it on is refused too (503 "totp_key": no code can be checked); an admin who never
//   turned it on logs in with the password alone, as before. So the deploy, which comes before any
//   admin turns it on, never locks anybody out.
// - THE OWNER'S RESET (a lost phone): a new usable ADMIN_TOTP_KEY (npx wrangler secret put
//   ADMIN_TOTP_KEY in server/admin: only somebody who can change the Worker's secrets can do it). A
//   secret kept under the key before no longer opens: the next right password of that admin logs
//   in without a code, turns two-step login off for that admin, and writes the audit row
//   "totp_void"; the ADMIN page then offers TURN ON again. Deleting the key or setting a damaged one
//   is no reset (see above). Nothing else turns it off without a code: there is no other way around
//   it (README ADMIN PANEL, TWO-STEP LOGIN).
import { b64decode, b64encode, utf8 } from '../../src/util.js';

export const DIGITS = 6;
export const STEP_S = 30; // seconds
export const DRIFT = 1; // steps taken before and after the current one
export const SECRET_BYTES = 20;
export const SETUP_MAX = 10 * 60 * 1000; // a secret being set up waits this long for its first code
export const ISSUER = 'Wolf Arena Admin';

const CODE_RE = /^[0-9]{6}$/;
const SEALED_RE = /^v1:([A-Za-z0-9+/=]{16}):([A-Za-z0-9+/=]{40,200})$/;

// A typed code as its 6 digits (spaces and dashes do not matter), or null.
export function codeOf(v) {
  if (typeof v !== 'string' || v.length > 16) return null;
  const s = v.replace(/[\s-]/g, '');
  return CODE_RE.test(s) ? s : null;
}

// The 30-second step of a moment (unix ms).
export const stepOf = (ms) => Math.floor(ms / 1000 / STEP_S);

// The code of `secret` (bytes) for one step (RFC 4226 HOTP with the step as the counter).
export async function codeAt(secret, step, digits = DIGITS) {
  const key = await crypto.subtle.importKey('raw', secret, { name: 'HMAC', hash: 'SHA-1' }, false, ['sign']);
  const msg = new Uint8Array(8);
  let c = step;
  for (let i = 7; i >= 0; i--) {
    msg[i] = c % 256;
    c = Math.floor(c / 256);
  }
  const mac = new Uint8Array(await crypto.subtle.sign('HMAC', key, msg));
  const off = mac[mac.length - 1] & 0x0f;
  const bin = ((mac[off] & 0x7f) * 2 ** 24) + (mac[off + 1] << 16) + (mac[off + 2] << 8) + mac[off + 3];
  return String(bin % 10 ** digits).padStart(digits, '0');
}

// a === b for two texts of the same length, in a time that does not depend on where they differ
function same(a, b) {
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

// The step whose code `code` is, among now's step and DRIFT steps either side, and only a step after
// `last` (the step of the code taken last), or null. Every candidate is worked out and compared, so
// the time taken does not tell which one matched.
export async function matchStep(secret, code, now, last = 0) {
  const t = stepOf(now);
  let hit = null;
  for (let s = t - DRIFT; s <= t + DRIFT; s++) {
    const ok = same(await codeAt(secret, s), code);
    if (ok && s > last && hit === null) hit = s;
  }
  return hit;
}

// ---- the secret's text forms ------------------------------------------------------------------
const B32 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';

// RFC 4648 base32, no padding (what an authenticator app takes as the setup key).
export function base32(bytes) {
  let out = '';
  let bits = 0;
  let acc = 0;
  for (const b of bytes) {
    acc = (acc << 8) | b;
    bits += 8;
    while (bits >= 5) {
      out += B32[(acc >>> (bits - 5)) & 31];
      bits -= 5;
    }
    acc &= (1 << bits) - 1;
  }
  if (bits > 0) out += B32[(acc << (5 - bits)) & 31];
  return out;
}

// The link an authenticator app opens (Key Uri Format): the issuer and the admin's name label it.
export function otpauthUri(name, b32) {
  const label = `${encodeURIComponent(ISSUER)}:${encodeURIComponent(name)}`;
  return `otpauth://totp/${label}?secret=${b32}&issuer=${encodeURIComponent(ISSUER)}&algorithm=SHA1&digits=${DIGITS}&period=${STEP_S}`;
}

export function newSecret() {
  const b = new Uint8Array(SECRET_BYTES);
  crypto.getRandomValues(b);
  return b;
}

// ---- the key and the sealed secret --------------------------------------------------------------
const keys = new Map(); // ADMIN_TOTP_KEY's text -> its CryptoKey (one entry)
let warned = false;

// The AES-GCM key from the Worker secret ADMIN_TOTP_KEY, or null when it is not set or not 32 bytes
// in base64 (then two-step login cannot be turned on, and a secret kept before cannot be opened).
export async function totpKey(env) {
  const text = env?.ADMIN_TOTP_KEY;
  if (typeof text !== 'string' || text === '') return null;
  const hit = keys.get(text);
  if (hit) return hit;
  const raw = b64decode(text.trim());
  if (!raw || raw.length !== 32) {
    if (!warned) {
      warned = true;
      console.error('wa-admin: the secret ADMIN_TOTP_KEY is not 32 bytes in base64: two-step login cannot be turned on');
    }
    return null;
  }
  const key = await crypto.subtle.importKey('raw', raw, 'AES-GCM', false, ['encrypt', 'decrypt']);
  keys.clear();
  keys.set(text, key);
  return key;
}

const aad = (name) => utf8(`wa-admin/totp/v1|${name}`);

// The secret encrypted for one admin: "v1:<iv>:<ciphertext and tag>" (base64).
export async function seal(key, name, secret) {
  const iv = new Uint8Array(12);
  crypto.getRandomValues(iv);
  const ct = new Uint8Array(await crypto.subtle.encrypt({ name: 'AES-GCM', iv, additionalData: aad(name) }, key, secret));
  return `v1:${b64encode(iv)}:${b64encode(ct)}`;
}

// The secret back from what seal made, or null when it does not open (another key, another admin,
// a damaged value, no key).
export async function unseal(key, name, sealed) {
  if (!key || typeof sealed !== 'string') return null;
  const m = SEALED_RE.exec(sealed);
  if (!m) return null;
  const iv = b64decode(m[1]);
  const ct = b64decode(m[2]);
  if (!iv || iv.length !== 12 || !ct) return null;
  try {
    const pt = new Uint8Array(await crypto.subtle.decrypt({ name: 'AES-GCM', iv, additionalData: aad(name) }, key, ct));
    return pt.length === SECRET_BYTES ? pt : null;
  } catch {
    return null;
  }
}
