// THE IP AS A KEYED HASH (SERVER.txt hello and RESTORE; README PRIVACY). Three things are counted per
// IP and IST day, each in table ip_days under its own h: new accounts (src/accounts.js,
// NEW_ACCOUNTS_PER_IP), restore look-ups (src/restore.js, RESTORE_FINDS_PER_IP) and SUPPORT messages
// (src/support.js, DAY_ADDRESS). An IP is never stored. h is, in hex,
//   HMAC-SHA256(IP_KEY, "wolf-arena/ip-day/v2|" + use + "|" + IST date (YYYY-MM-DD) + "|" + ip)
// where IP_KEY is a Worker secret (32 random bytes in base64; README DEPLOY) and use is the
// counter's own: "accounts" or "restore" (a SUPPORT message: "restore" with "support " before the
// ip). The same IP, use and IST day always give the same h (that is what is counted); another day,
// another use or another key gives an unrelated one. Without the key a row tells nothing about its
// IP, not even to someone who tries every address. (Rows of a wa-api from before this hash match
// nothing, and the cron deletes them within 2 days.)
//
// WHOSE COUNT A ROW IS stands in its op, the token of the call that wrote it last: bare for a new
// account, "restore <token>" for a look-up, "support <token>" for a message. h cannot say it, and
// the watch holds each count to its own number (watch/src/checks/networks.js).
//
// ONE NETWORK, ONE COUNT. What is hashed is netOf(ip): an IPv4 address as it is, an IPv6 address
// by its first 64 bits (one line, home or phone, gets a whole /64 of addresses), an IPv4-mapped
// IPv6 address as its IPv4. wa-diag counts its senders by the same netOf (diag/src/diag.js
// addressOf): the one IPv6 /64 helper of the Workers.
//
// NO KEY, NO COUNT. Without a usable IP_KEY (not set, or not 32 bytes in base64) ipDayHash throws,
// so the calls that count per IP fail closed: a NEW account's hello, restore find and a message to
// SUPPORT answer 500 "server", and the log says why (never with the IP). Every other call works as
// before, the hello of an account that exists too. There is no fallback key: every isolate has to
// count with the one secret key.
// The tests and wrangler dev set a key of their own (test/helpers.mjs; README RUN LOCALLY).
//
// THE CODE OF A PHONE (table phones: src/restore.js) is made with the same secret under a label of
// its own, so it shares nothing with a counter's h: phoneCode below. It does not fail closed: without
// a usable key there is no code, nothing is written of the phone and the reinstall copy goes on. It
// has no day in it, so a phone keeps its code for as long as IP_KEY stays: a new IP_KEY gives every
// phone a new one, and which accounts it had before is then not found again.
import { b64decode, istDate, toHex, utf8 } from './util.js';

export const IP_USES = Object.freeze(['accounts', 'restore']);
const LABEL = 'wolf-arena/ip-day/v2';
const PHONE_LABEL = 'wolf-arena/phone/v1';
// 32 bytes in base64: 43 characters and the padding "=" (or none); the URL-safe alphabet too
const KEY_RE = /^[A-Za-z0-9+/_-]{43}=?$/;

let cached = null; // {text, key, why}: the key imported from that IP_KEY text (one per isolate)

const V4_RE = /^(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?:\.(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3}$/;
const GROUP_RE = /^[0-9a-f]{1,4}$/;

// The 8 groups (numbers) of an IPv6 address in lower case without a zone id, or null.
function groupsOf(text) {
  let s = text;
  const last = s.lastIndexOf(':');
  const end = s.slice(last + 1);
  if (end.includes('.')) {
    // the last 32 bits written as an IPv4 address (::ffff:203.0.113.7)
    if (!V4_RE.test(end)) return null;
    const b = end.split('.').map(Number);
    s = `${s.slice(0, last + 1)}${((b[0] << 8) | b[1]).toString(16)}:${((b[2] << 8) | b[3]).toString(16)}`;
  }
  const halves = s.split('::');
  if (halves.length > 2) return null;
  const head = halves[0] === '' ? [] : halves[0].split(':');
  const tail = halves.length === 2 && halves[1] !== '' ? halves[1].split(':') : [];
  const n = head.length + tail.length;
  if (![...head, ...tail].every((g) => GROUP_RE.test(g)) || (halves.length === 2 ? n > 7 : n !== 8)) return null;
  return [...head, ...Array(8 - n).fill('0'), ...tail].map((g) => parseInt(g, 16));
}

// The part of an IP that is counted. IPv4: the address as it is. IPv6 (trimmed, any case, a zone id
// "%..." ignored): its first 4 groups in their short form and "::/64"; one that maps an IPv4
// address (::ffff:a.b.c.d) is that IPv4 address. Anything else (an address that does not parse,
// the "none" of a call without one) is kept as it is: its own count.
export function netOf(ip) {
  if (typeof ip !== 'string' || !ip.includes(':')) return ip;
  const s = ip.trim().toLowerCase();
  const g = groupsOf(s.includes('%') ? s.slice(0, s.indexOf('%')) : s);
  if (!g) return ip;
  if (g.slice(0, 5).every((x) => x === 0) && g[5] === 0xffff) return `${g[6] >> 8}.${g[6] & 255}.${g[7] >> 8}.${g[7] & 255}`;
  return `${g.slice(0, 4).map((x) => x.toString(16)).join(':')}::/64`;
}

// The HMAC key of env.IP_KEY, or why there is none.
async function keyOf(env) {
  const text = env?.IP_KEY;
  if (cached && cached.text === text) return cached;
  const t = String(text ?? '').trim();
  let key = null;
  let why = t ? 'IP_KEY is not 32 bytes in base64' : 'IP_KEY is not set';
  if (KEY_RE.test(t)) {
    const raw = b64decode(`${t.replace(/=$/, '').replaceAll('-', '+').replaceAll('_', '/')}=`);
    if (raw && raw.length === 32) {
      key = await crypto.subtle.importKey('raw', raw, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
      why = '';
    }
  }
  cached = { text, key, why };
  return cached;
}

// h for ip (its netOf), counter `use` and the IST day of the moment ms: 64 hex. Throws without a
// usable IP_KEY (the message names the secret and what it stops, never the IP).
export async function ipDayHash(env, use, ip, ms) {
  if (!IP_USES.includes(use)) throw new Error(`ipDayHash: no such counter "${use}"`);
  const { key, why } = await keyOf(env);
  if (!key) throw new Error(`${why}: new accounts and restore look-ups are refused until it is (npx wrangler secret put IP_KEY; README DEPLOY)`);
  return toHex(await crypto.subtle.sign('HMAC', key, utf8(`${LABEL}|${use}|${istDate(ms)}|${netOf(ip)}`)));
}

// The code of the phone whose look-up id is dev (64 hex), or null without a usable IP_KEY.
export async function phoneCode(env, dev) {
  const { key } = await keyOf(env);
  return key ? toHex(await crypto.subtle.sign('HMAC', key, utf8(`${PHONE_LABEL}|${dev}`))) : null;
}
