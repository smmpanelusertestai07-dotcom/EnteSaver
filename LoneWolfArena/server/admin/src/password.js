// Admin passwords: PBKDF2-HMAC-SHA256 with a salt of 16 random bytes of each user's own, ITER
// rounds, a 32-byte result; compared in constant time. The same code makes the first user
// (tools/make_admin.mjs) and checks a login, so the two always agree.
//
// ITER was chosen by measuring (README.txt, ADMIN PANEL): one derivation in workerd (wrangler 4.163,
// `wrangler dev --local`, an Intel Xeon at 2.30 GHz with SHA extensions) took 1.2 ms at 10,000
// rounds, 2.95 ms at 25,000, 5.9 ms at 50,000 and 12.1 ms at 100,000 (the median of 15 runs of 10
// derivations each, timed from outside). The free plan gives a request 10 ms of CPU: 50,000 rounds
// leave room for the rest of the request, and no request of the panel derives more than once (a
// password change checks the old password in one call and sets the new one in the next).
// Workers refuse more than 100,000 rounds.
import { randomHex, toHex } from '../../src/util.js';

export const ITER = 50000;
export const ITER_MIN = 10000; // (the table's CHECK too)
export const ITER_MAX = 100000;
export const PW_MIN = 12; // characters
export const PW_MAX = 256;
export const NAME_RE = /^[a-z0-9][a-z0-9_.-]{2,31}$/; // an admin's name: 3 to 32, lowercase

const SALT_RE = /^[0-9a-f]{32}$/;
const HASH_RE = /^[0-9a-f]{64}$/;
const enc = new TextEncoder();

function fromHex(hex) {
  const out = new Uint8Array(hex.length / 2);
  for (let i = 0; i < out.length; i++) out[i] = parseInt(hex.slice(2 * i, 2 * i + 2), 16);
  return out;
}

// The hex of PBKDF2-HMAC-SHA256(password (NFC), salt, iter), 32 bytes.
export async function derive(password, saltHex, iter) {
  const key = await crypto.subtle.importKey('raw', enc.encode(password.normalize('NFC')), 'PBKDF2', false, ['deriveBits']);
  const bits = await crypto.subtle.deriveBits({ name: 'PBKDF2', hash: 'SHA-256', salt: fromHex(saltHex), iterations: iter }, key, 256);
  return toHex(bits);
}

export async function makeHash(password) {
  const salt = randomHex(16);
  return { salt, hash: await derive(password, salt, ITER), iter: ITER };
}

// A stored user row can be checked against (its salt, hash and rounds have the right shape).
export const usable = (u) =>
  !!u && typeof u.salt === 'string' && SALT_RE.test(u.salt) && typeof u.hash === 'string' && HASH_RE.test(u.hash) &&
  Number.isInteger(u.iter) && u.iter >= ITER_MIN && u.iter <= ITER_MAX;

// a === b for two hex texts of the same length, in a time that does not depend on where they differ
export function sameHex(a, b) {
  if (typeof a !== 'string' || typeof b !== 'string' || a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

// What is wrong with a new password, in words, or null. At least PW_MIN characters, not one
// character or a short pattern again and again, not the user's name.
export function passwordProblem(pw, name = '') {
  if (typeof pw !== 'string') return 'Type a password.';
  const chars = [...pw];
  if (chars.length < PW_MIN) return `Use at least ${PW_MIN} characters.`;
  if (chars.length > PW_MAX) return `Use at most ${PW_MAX} characters.`;
  if (/[\p{Cc}]/u.test(pw)) return 'Use letters, numbers, spaces and signs only.';
  if (new Set(chars).size < 5) return 'Too simple: use more different characters.';
  if (name && pw.toLowerCase().includes(name.toLowerCase())) return 'Do not put the user name in the password.';
  return null;
}
