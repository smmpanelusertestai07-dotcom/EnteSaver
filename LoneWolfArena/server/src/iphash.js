// THE IP AS A KEYED HASH (SERVER.txt hello and RESTORE; README PRIVACY). Two things are counted per
// IP and IST day, each in table ip_days under its own h: new accounts (src/accounts.js,
// NEW_ACCOUNTS_PER_IP) and restore look-ups (src/restore.js, RESTORE_FINDS_PER_IP). An IP is never
// stored. h is, in hex,
//   HMAC-SHA256(IP_KEY, "wolf-arena/ip-day/v2|" + use + "|" + IST date (YYYY-MM-DD) + "|" + ip)
// where IP_KEY is a Worker secret (32 random bytes in base64; README DEPLOY) and use is the
// counter's own: "accounts" or "restore". The same IP, use and IST day always give the same h (that
// is what is counted); another day, another use or another key gives an unrelated one. Without the
// key a row tells nothing about its IP, not even to someone who tries all 2^32 IPv4 addresses (the
// SHA-256 with a constant salt, in this public repository, that wa-api stored before could be
// undone that way; such rows match nothing now and the cron deletes them within 2 days).
//
// NO KEY, NO COUNT. Without a usable IP_KEY (not set, or not 32 bytes in base64) ipDayHash throws,
// so the calls that count per IP fail closed: a NEW account's hello and restore find answer 500
// "server", and the log says why (never with the IP). Every other call works as before, the hello
// of an account that exists too. There is no fallback key: a constant one would be public again,
// and one made at random in each isolate would split an IP's count over the isolates Cloudflare
// runs side by side and start it again in every new one, so the limits would quietly stop limiting.
// The tests and wrangler dev set a key of their own (test/helpers.mjs; README RUN LOCALLY).
import { b64decode, istDate, toHex, utf8 } from './util.js';

export const IP_USES = Object.freeze(['accounts', 'restore']);
const LABEL = 'wolf-arena/ip-day/v2';
// 32 bytes in base64: 43 characters and the padding "=" (or none); the URL-safe alphabet too
const KEY_RE = /^[A-Za-z0-9+/_-]{43}=?$/;

let cached = null; // {text, key, why}: the key imported from that IP_KEY text (one per isolate)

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

// h for ip, counter `use` and the IST day of the moment ms: 64 hex. Throws without a usable IP_KEY
// (the message names the secret and what it stops, never the IP).
export async function ipDayHash(env, use, ip, ms) {
  if (!IP_USES.includes(use)) throw new Error(`ipDayHash: no such counter "${use}"`);
  const { key, why } = await keyOf(env);
  if (!key) throw new Error(`${why}: new accounts and restore look-ups are refused until it is (npx wrangler secret put IP_KEY; README DEPLOY)`);
  return toHex(await crypto.subtle.sign('HMAC', key, utf8(`${LABEL}|${use}|${istDate(ms)}|${ip}`)));
}
