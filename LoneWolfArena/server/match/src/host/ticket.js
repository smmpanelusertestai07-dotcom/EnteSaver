// Match tickets (design/MATCH_SERVER.txt TICKETS): what wa-api signs for one player's join of one
// room, and what both hosts check before the room sees what it claims. Shared by wa-api (sign) and
// the two hosts (read): WebCrypto only, which both Cloudflare's runtime and Node have.
//
//   ticket  = base64url(payload) "." base64url(HMAC-SHA256(MATCH_TICKET_KEY, "WAM1." + base64url(payload)))
//   payload = JSON {"r": room id, "p": account, "s": slot, "t": team, "m": mode, "x": expiry (unix s),
//                   "n": nonce (16 hex), "nm": the account's name, "o": the outfit id}
//
// A phone never reads a ticket: it passes it on in HELLO exactly as wa-api gave it. readTicket checks
// the MAC and the payload's form only; the room then checks the claims against itself (the room, the
// slot it expects, the expiry on a first join, the nonce: room.js _admitted).

export const TICKET_TTL_S = 120;           // a ticket is good this long after it was made (first join)
export const KEY_MIN = 32;                 // MATCH_TICKET_KEY: at least this many characters
export const MAX_TICKET = 1024;            // HELLO's limit
const ROOM_RE = /^[A-Za-z0-9_-]{1,64}$/;
const ACCOUNT_RE = /^[0-9a-f]{32}$/;
const NONCE_RE = /^[0-9a-f]{16}$/;
const B64URL_RE = /^[A-Za-z0-9_-]+$/;

const encoder = new TextEncoder();
const decoder = new TextDecoder('utf-8', { fatal: true });

export function b64url(bytes) {
  let bin = '';
  for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
  return btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export function unb64url(s) {
  if (typeof s !== 'string' || !B64URL_RE.test(s) || s.length % 4 === 1) return null;
  const bin = atob(s.replace(/-/g, '+').replace(/_/g, '/') + '='.repeat((4 - (s.length % 4)) % 4));
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  // only the one spelling of these bytes (no stray bits in the last character)
  return b64url(out) === s ? out : null;
}

const keys = new Map();                    // secret -> its HMAC key (imported once per process)

/** The HMAC-SHA256 key of a secret; null when the secret is missing or too short. */
export async function hmacKey(secret) {
  if (typeof secret !== 'string' || secret.length < KEY_MIN) return null;
  let k = keys.get(secret);
  if (!k) {
    k = await crypto.subtle.importKey('raw', encoder.encode(secret), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign', 'verify']);
    if (keys.size >= 8) keys.clear();
    keys.set(secret, k);
  }
  return k;
}

export function randomNonce() {
  const b = new Uint8Array(8);
  crypto.getRandomValues(b);
  return [...b].map((x) => x.toString(16).padStart(2, '0')).join('');
}

/** A name for ROSTER: at most 24 bytes of UTF-8, never cut inside a character, nothing unprintable. */
export function rosterName(s) {
  let out = '';
  let n = 0;
  for (const ch of String(s ?? '').replace(/[\p{Cc}\p{Cf}\p{Cs}\p{Co}\u2028\u2029]/gu, '')) {
    const len = encoder.encode(ch).length;
    if (n + len > 24) break;
    out += ch;
    n += len;
  }
  return out;
}

/** An outfit id for ROSTER: printable ASCII, at most 24 characters. */
export const outfitId = (s) => String(s ?? '').replace(/[^\x20-\x7e]/g, '').slice(0, 24);

/**
 * Signs a ticket. claims: {room, account, slot, team, mode, nonce?, name?, outfit?, ttl?}; now: unix ms.
 * Returns the ticket text, or null when the key is missing or too short (no join is possible then).
 */
export async function signTicket(secret, claims, now) {
  const key = await hmacKey(secret);
  if (!key) return null;
  const payload = {
    r: claims.room, p: claims.account, s: claims.slot, t: claims.team, m: claims.mode,
    x: Math.floor(now / 1000) + (claims.ttl ?? TICKET_TTL_S), n: claims.nonce ?? randomNonce(),
    nm: rosterName(claims.name), o: outfitId(claims.outfit),
  };
  if (!claimsOf(payload)) throw new Error('ticket: bad claims');
  const body = b64url(encoder.encode(JSON.stringify(payload)));
  const mac = new Uint8Array(await crypto.subtle.sign('HMAC', key, encoder.encode(`WAM1.${body}`)));
  const ticket = `${body}.${b64url(mac)}`;
  if (ticket.length > MAX_TICKET) throw new Error('ticket: too long');
  return ticket;
}

/** A payload's claims in the room's words, or null when anything is not of its form. */
export function claimsOf(p) {
  if (!p || typeof p !== 'object' || Array.isArray(p)) return null;
  const int = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
  if (typeof p.r !== 'string' || !ROOM_RE.test(p.r)) return null;
  if (typeof p.p !== 'string' || !ACCOUNT_RE.test(p.p)) return null;
  if (!int(p.s, 0, 254) || !int(p.t, 0, 254) || !int(p.m, 1, 4) || !int(p.x, 0, 2 ** 40)) return null;
  if (typeof p.n !== 'string' || !NONCE_RE.test(p.n)) return null;
  if (typeof p.nm !== 'string' || rosterName(p.nm) !== p.nm) return null;
  if (typeof p.o !== 'string' || outfitId(p.o) !== p.o) return null;
  return { room: p.r, account: p.p, slot: p.s, team: p.t, mode: p.m, expires: p.x, nonce: p.n, name: p.nm, outfit: p.o };
}

/**
 * The claims of a ticket whose MAC is right, else null (forged, cut, another key, not a ticket).
 * The expiry and everything else about the room are the room's to check.
 */
export async function readTicket(secret, ticket) {
  if (typeof ticket !== 'string' || ticket.length > MAX_TICKET) return null;
  const dot = ticket.indexOf('.');
  if (dot <= 0 || dot !== ticket.lastIndexOf('.')) return null;
  const key = await hmacKey(secret);
  if (!key) return null;
  const body = ticket.slice(0, dot);
  const mac = unb64url(ticket.slice(dot + 1));
  const raw = unb64url(body);
  if (!mac || mac.length !== 32 || !raw) return null;
  if (!(await crypto.subtle.verify('HMAC', key, mac, encoder.encode(`WAM1.${body}`)))) return null;
  let payload;
  try {
    payload = JSON.parse(decoder.decode(raw));
  } catch {
    return null;
  }
  return claimsOf(payload);
}

/**
 * The hosts' admit (HOSTS AND STORAGE): a ticket's claims for the room, or {kick: BAD_TICKET}
 * (BAD_TICKET is KICK 3: a ticket that is not ours, or no key on this host).
 */
export function ticketAdmit(secret) {
  return async (ticket) => (await readTicket(secret, ticket)) ?? { kick: 3 };
}
