// THE SCRUB (README.txt PRIVACY): what a crash report's text may not carry, put back as a mark. The
// phone scrubs every report before it sends it (the Unity game's DiagReport.Scrub: this same table,
// and the names of the player, friends and recent opponents as <name>), and wa-diag scrubs it again
// before anything is stored, so no phone, of an old build or a broken one, can store more. In order:
//   an e-mail address                                    -> <email>
//   a UPI id (word@word, no dot after the @)             -> <upi>
//   an IPv6 or IPv4 address                              -> <ip>
//   a URL's query (?...)                                 -> ?<q>
//   /data/user/<n>/<pkg>/, /data/data/<pkg>/, /storage/emulated/<n>/, and the random install
//     folder /data/app/~~<x>/<pkg>-<y>/                  -> <app>/
//   a recovery code (3 groups of 4 letters of CODE_ALPHABET, joined by "-", " " or nothing; in
//     any case when joined by "-")                       -> <code>
//   a run of 12 or more hex digits                       -> <id>    (account and room ids, keys, addresses)
//   a run of 20 or more of A-Z a-z 0-9 + / = _ - holding a digit and a letter
//                                                        -> <tok>   (tickets, keys, a room's pass in a socket url)
//   a run of 6 or more digits                            -> <n>
// Code names (an exception's type, its frames, a phone's model, a scene) get only the path and hex
// rules (scrubCode): the token and digit rules would eat a long name or a model number. Characters
// that do not print (control, format such as bidi overrides, private use) become spaces first.
import { CODE_ALPHABET } from '../../src/util.js';

const UNPRINTABLE = /[\p{Cc}\p{Cf}\p{Cs}\p{Co}\u2028\u2029]/gu;

const EMAIL = /[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}\b/g;
const UPI = /[A-Za-z0-9._-]+@[A-Za-z0-9]+/g;
const V4 = /\b(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\b/g;
// a candidate IPv6 address: a run of hex digits, colons and dots (dots for an IPv4 tail)
const V6_RUN = /[0-9A-Fa-f:.]{2,}/g;
const ALNUM = /[0-9A-Za-z]/;
const QUERY = /((?:\b[A-Za-z][A-Za-z0-9+.-]*:\/\/|\/)[^\s?#"']*)\?[^\s#"']+/g;
const PATHS = [
  /\/data\/user(?:_de)?\/\d+\/[A-Za-z0-9._]+(\/|(?![A-Za-z0-9._]))/g,
  /\/data\/data\/[A-Za-z0-9._]+(\/|(?![A-Za-z0-9._]))/g,
  /\/storage\/emulated\/\d+(\/|(?!\d))/g,
  /\/data\/app\/(?:~~[A-Za-z0-9_=-]+\/)?[A-Za-z0-9._]+-[A-Za-z0-9_=-]+(\/|(?![A-Za-z0-9_=-]))/g,
];
const C = `[${CODE_ALPHABET}]`;
const CODE_UPPER = new RegExp(`\\b${C}{4}[- ]?${C}{4}[- ]?${C}{4}\\b`, 'g');
const CODE_DASHED = new RegExp(`\\b${C}{4}-${C}{4}-${C}{4}\\b`, 'gi');
const HEX = /[0-9A-Fa-f]{12,}/g;
const TOKEN = /[A-Za-z0-9+/=_-]{20,}/g;
const DIGITS = /\d{6,}/g;

// s is an IPv6 address (with a zone or an IPv4 tail, or neither): true / false.
function isV6(s) {
  const t = s.replace(/%[0-9A-Za-z._-]+$/, '');
  const halves = t.split('::');
  if (halves.length > 2) return false;
  const groupsOf = (h) => (h === '' ? [] : h.split(':'));
  const head = groupsOf(halves[0]);
  const tail = halves.length === 2 ? groupsOf(halves[1]) : [];
  const all = [...head, ...tail];
  let n = all.length;
  const last = all.at(-1);
  if (last !== undefined && last.includes('.')) {
    if (!new RegExp(`^${V4.source}$`).test(last)) return false;
    all.pop();
    n += 1; // an IPv4 tail fills two groups
  }
  if (!all.every((g) => /^[0-9A-Fa-f]{1,4}$/.test(g))) return false;
  if (!/[0-9A-Fa-f]/.test(t)) return false;
  return halves.length === 2 ? n <= 7 : n === 8;
}

function ipv6(s) {
  return s.replace(V6_RUN, (run, at) => {
    // (whole runs only: never a part of a longer word, such as std::vector or Foo::Bar)
    if ((at > 0 && ALNUM.test(s[at - 1])) || ALNUM.test(s[at + run.length] ?? '')) return run;
    const body = run.replace(/\.+$/, '');
    if ((body.match(/:/g) || []).length < 2 || !isV6(body)) return run;
    return `<ip>${run.slice(body.length)}`;
  });
}

const paths = (s) => PATHS.reduce((t, re) => t.replace(re, (m, slash) => `<app>${slash}`), s);
const hexRuns = (s) => s.replace(HEX, '<id>');

// Every rule, in order (a log line, Android's exit description, a system's name).
export function scrub(v) {
  let s = String(v).replace(UNPRINTABLE, ' ');
  s = s.replace(EMAIL, '<email>');
  s = s.replace(UPI, '<upi>');
  s = ipv6(s);
  s = s.replace(V4, '<ip>');
  s = s.replace(QUERY, '$1?<q>');
  s = paths(s);
  s = s.replace(CODE_UPPER, '<code>').replace(CODE_DASHED, '<code>');
  s = hexRuns(s);
  s = s.replace(TOKEN, (m) => (/\d/.test(m) && /[A-Za-z]/.test(m) ? '<tok>' : m));
  return s.replace(DIGITS, '<n>');
}

// Only the path and hex rules (an exception's type, a frame, a model, a scene: names of code and
// of phones).
export function scrubCode(v) {
  return hexRuns(paths(String(v).replace(UNPRINTABLE, ' ')));
}

// At most max characters (code points: a cut never splits one).
export function cut(s, max) {
  if (s.length <= max) return s;
  return [...s].slice(0, max).join('');
}
