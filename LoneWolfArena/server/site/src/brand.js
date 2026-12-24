// The site's one settings file (../brand.json) turned into what the pages and the Worker use: the
// addresses, the words for a date, a size or an Android version, and the file of the game. Nothing
// else in this folder may hold the game's name, the studio, the domain or a handle
// (test/brand.test.mjs): change brand.json, deploy, and the whole site has changed.
//
// What is not known yet stands in brand.json as a plain placeholder, one of PLACEHOLDERS: the site
// can be built and looked at with them, and tools/ready.mjs says "not ready" while one is left. Once
// the domain is there, everybody sees the pages: what is not known yet is then left out of them, and
// a name or a handle that is still a placeholder stops the deploy (tools/build.mjs).
import { PART_BYTES, VERSION_RE } from '../../dl/src/build.js';

// soon    before the launch: the day, no download
// live    the download is open
// paused  work on the server: one sentence, no download
export const STATES = ['soon', 'live', 'paused'];

export const PLACEHOLDERS = [
  'NAME', 'STUDIO', 'DOMAIN', 'TELEGRAM', 'YOUTUBE', 'INSTAGRAM', 'WHATSAPP', 'HOUR', 'OFFICER',
  'PACKAGE', 'VERSION', 'SHA256', 'CERTIFICATE', 'MATCH_HOST',
];
const PLACEHOLDER_RE = new RegExp(String.raw`(?<![A-Za-z0-9])(?:${PLACEHOLDERS.join('|')})(?![A-Za-z0-9])`);
export const isPlaceholder = (v) => typeof v === 'string' && PLACEHOLDER_RE.test(v);

// Every value of brand.json that is still a placeholder, as "app.version".
export function placeholdersOf(raw, path = '') {
  if (raw && typeof raw === 'object' && !Array.isArray(raw)) {
    return Object.entries(raw).flatMap(([k, v]) => placeholdersOf(v, path ? `${path}.${k}` : k));
  }
  return isPlaceholder(raw) ? [path] : [];
}

// minSdk -> the Android version a person knows
export const ANDROID = {
  23: '6.0', 24: '7.0', 25: '7.1', 26: '8.0', 27: '8.1', 28: '9', 29: '10', 30: '11', 31: '12',
  32: '12L', 33: '13', 34: '14', 35: '15', 36: '16', 37: '17',
};

const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

// "2026-12-27" -> "Sunday, 27 December 2026"
export function dayText(day) {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day);
  const t = m && new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
  if (!t || Number.isNaN(t.getTime()) || t.toISOString().slice(0, 10) !== day) throw new Error(`brand.json: not a day: ${day}`);
  return `${WEEKDAYS[t.getUTCDay()]}, ${t.getUTCDate()} ${MONTHS[t.getUTCMonth()]} ${t.getUTCFullYear()}`;
}

// 18 -> "6 PM"; "" while the hour is not known
export function hourText(hour) {
  if (!Number.isInteger(hour) || hour < 0 || hour > 23) return '';
  return `${hour % 12 || 12} ${hour < 12 ? 'AM' : 'PM'}`;
}

// Where our own pages elsewhere are; an empty handle is one we do not have.
const PLACES = [
  ['telegram', 'Telegram', (h) => `https://t.me/${h}`],
  ['youtube', 'YouTube', (h) => `https://www.youtube.com/@${h}`],
  ['instagram', 'Instagram', (h) => `https://www.instagram.com/${h}`],
  ['whatsapp', 'WhatsApp', (h) => `https://whatsapp.com/channel/${h}`],
];

// The name a download is saved under: letters and digits of the short name, the version (as soon as
// there is one).
export const fileName = (raw) => `${raw.short_name.replace(/[^A-Za-z0-9]+/g, '') || 'game'}${VERSION_RE.test(raw.app.version) ? `-${raw.app.version}` : ''}.apk`;

// "support" -> "support@<domain>": so the domain stands in one place only.
function mailOf(raw) {
  if (!/^[a-z0-9][a-z0-9._-]*$/.test(raw.contact.mail)) throw new Error('brand.json: contact.mail is what stands before the "@", the domain is added to it');
  return `${raw.contact.mail}@${raw.domain}`;
}

// Whether the game itself has a place to write to us (SUPPORT). Only true once the file people
// download has it and the server has it on: until then the help would send them to a closed door.
function inGameOf({ contact: { in_game } }) {
  if (in_game !== undefined && typeof in_game !== 'boolean') throw new Error('brand.json: contact.in_game is true or false');
  return in_game === true;
}

export function siteOf(raw) {
  if (!STATES.includes(raw.state)) throw new Error(`brand.json: state is one of ${STATES.join(', ')}, not ${raw.state}`);
  const places = PLACES.filter(([key]) => raw.handles[key]).map(([key, label, url]) => ({ key, label, handle: raw.handles[key], url: url(raw.handles[key]) }));
  const day = raw.launch.day === '' ? '' : dayText(raw.launch.day); // "": put off, and no new day is known yet
  const hour = hourText(raw.launch.hour);
  return {
    state: raw.state,
    name: raw.name,
    short: raw.short_name,
    studio: raw.studio,
    domain: raw.domain,
    origin: `https://${raw.domain}`,
    places,
    telegram: places.find((p) => p.key === 'telegram') || null,
    launch: { iso: raw.launch.day, day, text: day && hour ? `${day}, ${hour}` : day },
    mail: mailOf(raw),
    inGame: inGameOf(raw),
    officer: isPlaceholder(raw.contact.complaints_officer) ? '' : raw.contact.complaints_officer, // "": not known yet
    seller: raw.contact.seller || null, // null: nothing is sold in the game
    updated: raw.updated,
    app: { ...raw.app, android: ANDROID[raw.app.min_sdk] || String(raw.app.min_sdk), size: `about ${raw.app.about_mb} MB`, file: fileName(raw) },
    build: buildOf(raw),
  };
}

// The game's file as dl/src/file.js hands it out, or null while its facts are not all there. Its
// parts are in the same store as the private page's, under keys of their own ("s:<id>:000", ...:
// tools/load_apk.mjs), and brand.json alone says which build it is, so the page, the numbers on
// /check and the file change together, with one deploy.
export function buildOf(raw) {
  const { version, bytes, sha256, released } = raw.app;
  if (!VERSION_RE.test(version) || !Number.isSafeInteger(bytes) || bytes < 1 || !/^[0-9a-f]{64}$/.test(sha256)) return null;
  return {
    id: `s:${sha256.slice(0, 12)}`,
    name: fileName(raw),
    size: bytes,
    parts: Math.ceil(bytes / PART_BYTES),
    psize: PART_BYTES,
    sha256,
    version,
    date: Date.parse(`${released}T00:00:00+05:30`) || 0,
  };
}
