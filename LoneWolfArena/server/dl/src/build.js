// The manifest: which build the site offers. One KV key, "m", that tools/pack.sh writes after every
// part of a new build is stored and read back:
//
//   {id, name, size, parts, psize, sha256, version, date, notes, prev}
//
//   id       the build's key prefix: its parts are "<id>:000", "<id>:001", ... (12 hex: the start of
//            its SHA-256)
//   name     the file's name, e.g. "WolfArena-1.14.0.apk" (its address: /<TOKEN>/<name>)
//   size     bytes; parts = ceil(size / psize); psize = the bytes of every part but the last
//   sha256   the whole file's (lowercase hex): the ETag, and shown on the page
//   version  e.g. "1.14.0"; date: when it was published (unix ms); notes: the "what is new" lines
//   prev     the build before it (the same fields, no prev of its own), kept for a rollback
//            (pack.sh --rollback swaps the two); never served
//
// The current build's fields are at the top level, so the first wa-dl (which read only id, name,
// size, parts and sha256) can still serve a manifest written by pack.sh, and this one serves the
// first one's (no psize: 20 MiB parts; no version: from the name; no date, no notes, no prev).

export const PART_BYTES = 20 * 1024 * 1024; // pack.sh's part size (a KV value may be 25 MiB)
const KV_VALUE_MAX = 25 * 1024 * 1024;

const ID_RE = /^[0-9a-f]{12}$/;
export const NAME_RE = /^WolfArena[A-Za-z0-9_.-]{0,64}\.apk$/;
const SHA_RE = /^[0-9a-f]{64}$/;
const VERSION_RE = /^[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}(?:-[0-9A-Za-z.]{1,20})?$/;
export const NOTES_MAX = 8; // lines
export const NOTE_MAX = 140; // characters a line

// Words the site never shows (the game has paid features, and the page must not promote money
// games): pack.sh refuses notes with them, and a note line with one is left out here too.
export const MONEY_RE =
  /\b(?:coins?|diamonds?|prizes?|cash|money|rupees?|rs|inr|paise|withdraw\w*|earn\w*|paid|pay|payments?|payouts?|upi|wallets?|bets?|betting|stakes?|gamble\w*|jackpot|rewards?|bonus\w*|gifts?|deposits?|recharge\w*|real[- ]money)\b|[₹$€£]/i;

const isInt = (v, lo, hi) => Number.isSafeInteger(v) && v >= lo && v <= hi;

// One build of a manifest, checked; null when anything needed to serve it is missing or wrong.
export function buildOf(o) {
  if (!o || typeof o !== 'object') return null;
  const psize = o.psize === undefined ? PART_BYTES : o.psize;
  if (!(typeof o.id === 'string' && ID_RE.test(o.id))) return null;
  if (!(typeof o.name === 'string' && NAME_RE.test(o.name))) return null;
  if (!isInt(o.size, 1, Number.MAX_SAFE_INTEGER) || !isInt(psize, 1, KV_VALUE_MAX)) return null;
  if (o.parts !== Math.ceil(o.size / psize) || o.parts > 999) return null;
  if (!(typeof o.sha256 === 'string' && SHA_RE.test(o.sha256))) return null;
  let version = typeof o.version === 'string' && VERSION_RE.test(o.version) ? o.version : '';
  if (!version) version = (o.name.match(/[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}/) || [''])[0];
  const date = isInt(o.date, 1, 8.64e15) ? o.date : 0;
  const notes = (Array.isArray(o.notes) ? o.notes : [])
    .filter((n) => typeof n === 'string')
    .map((n) => n.replace(/\s+/g, ' ').trim())
    .filter((n) => n && n.length <= NOTE_MAX && !MONEY_RE.test(n))
    .slice(0, NOTES_MAX);
  return { id: o.id, name: o.name, size: o.size, parts: o.parts, psize, sha256: o.sha256, version, date, notes };
}

// The manifest as {cur, prev} (prev: null when there is none or it is unusable), or null when there
// is no usable current build (nothing published yet, or a broken manifest: the page says so and
// the file answers 404). A KV error is not caught: the caller answers 500 or 503.
export async function manifest(env) {
  let raw;
  try {
    raw = await env.KV.get('m', 'json');
  } catch (e) {
    if (e instanceof SyntaxError) return null; // not JSON
    throw e;
  }
  const cur = buildOf(raw);
  if (!cur) return null;
  return { cur, prev: buildOf(raw.prev) };
}

// The KV key of part i of build b.
export const partKey = (b, i) => `${b.id}:${String(i).padStart(3, '0')}`;
