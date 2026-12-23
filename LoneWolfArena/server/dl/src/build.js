// The manifest: which build the site offers. One KV key, "m", that tools/pack.sh writes after every
// part of a new build is stored and read back:
//
//   {id, name, size, parts, psize, sha256, version, code, date, notes, prev}
//
//   id       the build's key prefix: its parts are "<id>:000", "<id>:001", ... (12 hex: the start of
//            its SHA-256)
//   name     the file's name, e.g. "WolfArena-1.14.0.apk" (its address: /<TOKEN>/<name>)
//   size     bytes; parts = ceil(size / psize); psize = the bytes of every part but the last
//   sha256   the whole file's (lowercase hex): the ETag, and shown on the page
//   version  e.g. "1.14.0"; date: when it was published (unix ms); notes: the "what is new" lines
//   code     the APK's version code, for pack.sh alone (the next build must have a higher one); never
//            served, and not in what an older pack.sh wrote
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
export const VERSION_RE = /^[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}(?:-[0-9A-Za-z.]{1,20})?$/;
export const NOTES_MAX = 8; // lines
export const NOTE_MAX = 140; // characters a line

// Words the site never shows (the game has paid features, and the page must not promote money
// games): pack.sh refuses notes, a version or a name with one, and a note line with one is left out
// here too (a version or a name with one: buildOf below). The game's own words for its paid parts
// are all here (COINS, DIAMONDS, WINNING, DEPOSIT, ENTRY FEE, PRIZE POOL, the pot, REFUNDED, BUY
// COINS, WITHDRAW, UPI, GIFT, the welcome BONUS), and the usual words for buying, betting and cash.
// Whole words only (any case), so "learn", "display", "payload", "restore" or "hotspot" are fine;
// "store" is one unless it is the Play Store (the install steps name it). A few harmless notes are
// refused with them ("weapon balance", "map pool", "faster entry"): say it another way. This list
// can never be complete: pack.sh also shows the notes as the page will and asks for a yes.
const MONEY_WORDS = [
  // money itself
  'money', 'cash', 'cash(?:back|out)', 'real[- ]money', 'rupees?', 'rs', 'inr', 'paise', 'paisa', 'dollars?', 'currenc(?:y|ies)',
  // the game's wallets and what moves money in and out of them
  'coins?', 'diamonds?', 'gems?', 'wallets?', 'balances?', 'deposits?', 'winnings?', 'withdraw\\w*', 'upi', 'banks?', 'banking',
  'paid', 'pays?', 'paying', 'payers?', 'payments?', 'payouts?', 'recharge\\w*', 'top-?ups?', 'refund\\w*', 'escrow', 'earn\\w*', 'profit\\w*',
  // buying and selling
  'buy\\w*', 'bought', 'purchas\\w*', 'pric\\w*', 'shop\\w*', '(?<!play )stores?', 'sales?', 'discount\\w*', 'cheap\\w*',
  // playing for money
  'prizes?', 'pools?', 'pots?', 'jackpots?', 'fees?', 'entry', 'entries', 'stak(?:e|es|ed|ing)', 'wager\\w*', 'bets?', 'betting',
  'gambl\\w*', 'tournament\\w*', 'lotter(?:y|ies)', 'raffles?', 'casino\\w*', 'rewards?', 'bonus\\w*', 'gifts?',
];
export const MONEY_RE = new RegExp(
  // the words; "Rs10", "INR 50", "100rs" (a word boundary does not part letters from digits); signs
  String.raw`\b(?:${MONEY_WORDS.join('|')})\b|\b(?:rs|inr)\.?\s?\d|\d\s?(?:rs|inr)\b|[₹$€£]`,
  'i',
);

// the word of MONEY_RE in a text ("" when none), for pack.sh to say what it refused
export const moneyWord = (s) => (MONEY_RE.exec(String(s)) || [''])[0];

// A build's name with a money word: looked for after "WolfArena" (where "WolfArenaCash" would
// hide one), "_" parting words as "-" and "." do.
const moneyName = (name) => MONEY_RE.test(name.slice('WolfArena'.length).replace(/_/g, ' '));

const isInt = (v, lo, hi) => Number.isSafeInteger(v) && v >= lo && v <= hi;

// One build of a manifest, checked; null when anything needed to serve it is missing or wrong (a
// name with a money word too: the page shows the name and links to it). A version that is not
// x.y.z(-tag), or has a money word, is replaced by the x.y.z of the name.
export function buildOf(o) {
  if (!o || typeof o !== 'object') return null;
  const psize = o.psize === undefined ? PART_BYTES : o.psize;
  if (!(typeof o.id === 'string' && ID_RE.test(o.id))) return null;
  if (!(typeof o.name === 'string' && NAME_RE.test(o.name)) || moneyName(o.name)) return null;
  if (!isInt(o.size, 1, Number.MAX_SAFE_INTEGER) || !isInt(psize, 1, KV_VALUE_MAX)) return null;
  if (o.parts !== Math.ceil(o.size / psize) || o.parts > 999) return null;
  if (!(typeof o.sha256 === 'string' && SHA_RE.test(o.sha256))) return null;
  let version = typeof o.version === 'string' && VERSION_RE.test(o.version) && !MONEY_RE.test(o.version) ? o.version : '';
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
