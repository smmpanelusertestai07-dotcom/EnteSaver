// Small helpers: bytes, hashes, random tokens, the IST day, input checks.
import { DAY, IST_OFFSET } from './config.js';

const encoder = new TextEncoder();
export const utf8 = (s) => encoder.encode(s);

const HEX = Array.from({ length: 256 }, (_, i) => i.toString(16).padStart(2, '0'));

export function toHex(buf) {
  const b = buf instanceof Uint8Array ? buf : new Uint8Array(buf);
  let s = '';
  for (let i = 0; i < b.length; i++) s += HEX[b[i]];
  return s;
}

export async function sha256Hex(data) {
  return toHex(await crypto.subtle.digest('SHA-256', typeof data === 'string' ? utf8(data) : data));
}

export const EMPTY_SHA256 = 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';

export function randomHex(bytes) {
  const b = new Uint8Array(bytes);
  crypto.getRandomValues(b);
  return toHex(b);
}

// Strict standard base64 (with padding, no whitespace).
export const B64_RE = /^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?$/;

export function b64decode(s) {
  if (typeof s !== 'string' || !B64_RE.test(s)) return null;
  const bin = atob(s);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

export function b64encode(bytes) {
  let bin = '';
  for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
  return btoa(bin);
}

// The IST (UTC+5:30) day a moment falls on, as a day number and as YYYY-MM-DD.
export const istDay = (ms) => Math.floor((ms + IST_OFFSET) / DAY);
export const istDate = (ms) => new Date(istDay(ms) * DAY).toISOString().slice(0, 10);

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

// A moment as a player reads it, on India's clock: "8 Dec, 11:30 IST".
export function istTime(ms) {
  const d = new Date(ms + IST_OFFSET);
  const hm = `${String(d.getUTCHours()).padStart(2, '0')}:${String(d.getUTCMinutes()).padStart(2, '0')}`;
  return `${d.getUTCDate()} ${MONTHS[d.getUTCMonth()]}, ${hm} IST`;
}

// A statement bound to the first N of the call's parameters, N being the highest ?N its SQL uses
// (D1 wants exactly as many as it uses): one parameter list serves every statement of a batch.
export function statement(db, sql, params) {
  let n = 0;
  for (const m of sql.matchAll(/\?(\d+)/g)) n = Math.max(n, Number(m[1]));
  return db.prepare(sql).bind(...params.slice(0, n));
}

// Recovery codes: 12 letters without I and O (nothing to mix up with 1 and 0), shown ABCD-EFGH-JKLM.
export const CODE_ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ';
const CODE_LETTERS_RE = /^[ABCDEFGHJKLMNPQRSTUVWXYZ]{12}$/;

export function newRecoveryCode() {
  const out = [];
  while (out.length < 12) {
    const b = new Uint8Array(16);
    crypto.getRandomValues(b);
    // 240 = 10 * 24: bytes from 240 up are skipped so every letter is equally likely
    for (const x of b) if (x < 240 && out.length < 12) out.push(CODE_ALPHABET[x % 24]);
  }
  const s = out.join('');
  return `${s.slice(0, 4)}-${s.slice(4, 8)}-${s.slice(8)}`;
}

// A typed code as its 12 letters (case, spaces and dashes do not matter), or null.
export function recoveryLetters(v) {
  if (typeof v !== 'string' || v.length > 40) return null;
  const s = v.toUpperCase().replace(/[\s-]/g, '');
  return CODE_LETTERS_RE.test(s) ? s : null;
}

// Text a player typed: trimmed, min..max characters (code points), nothing unprintable
// (control, format such as bidi overrides or zero-width marks, surrogate halves, private use,
// line or paragraph separators). Returns the trimmed text or null.
const UNPRINTABLE = /[\p{Cc}\p{Cf}\p{Cs}\p{Co}\u2028\u2029]/u;

export function cleanText(v, min, max) {
  if (typeof v !== 'string' || v.length > max * 2 + 16) return null;
  const t = v.trim();
  const n = [...t].length;
  if (n < min || n > max || UNPRINTABLE.test(t)) return null;
  return t;
}

export const isInt = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;

// The whole rupees in an amount of paise (accounts.bought_paise as the game sees it: the runtime
// setting withdraw_min_bought is whole rupees, so floor(paise / 100) >= it exactly when paise >= 100 x it).
export const rupeesOf = (paise) => Math.floor(Number(paise) / 100);

export const ID_RE = /^[0-9a-f]{32}$/;
export const TID_RE = /^[0-9a-f]{16}$/;
