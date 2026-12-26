// THE CRASH ENDPOINT, POST /v1/diag (README.txt): one crash report of the Unity game as JSON of at
// most DIAG_BODY bytes, UNSIGNED (a crash can come before an account exists; no account id is ever
// sent). Its fields are checked (anything else is dropped; one failing check: 400 "bad" {field})
// and every string is scrubbed again (scrub.js) before anything is stored.
//
// Answers, each JSON with now: 200 {kept: true} stored; 200 {kept: false} over a cap (the phone
// deletes it either way); 400 "bad"; 413 "big"; 404 "route"; 405 "method"; 503 "off" while the
// Worker secret DIAG_IP_KEY or the database is missing (fails closed: the phone keeps the report);
// 503 "code" for a versionCode above the newest one given out (code_max below; no query: nobody
// signs a report, and a made-up code would stay its group's highest one and bring a FIXED group
// back; 503, so that a release whose number is not raised yet loses nothing: the phone keeps the
// report) and 500 "server": all three with retry_h, the hours the phone waits at least before it
// sends again.
//
// THE STORE (README.txt CAPS): a kept report costs two D1 queries and at most 15 rows written
// (index rows and sqlite_sequence counted); a refused one its first query and no row.
//   1. one batch, the two counters, both or neither: the address's row diag_ips (k, day, n) and the
//      day's row diag_days (day, n) each gain 1, unless the day has reached day_max or the address
//      ip_day. O(1): one row each, never a sum over addresses. The address's row also takes the
//      request's random tag, and the day's counter moves only where its address's row holds that
//      tag, so the two move in the same batch or not at all: requests of one address sent at the
//      same moment cannot use up the day between them. Once the day is full this isolate remembers
//      it until the IST day ends (fullDay): later requests that day get {kept: false} with no D1
//      query at all.
//      k = hex(HMAC-SHA256(DIAG_IP_KEY, "wa-diag/ip-day/v1|" + IST date + "|" + address)), the
//      address an IPv4 one as it is and an IPv6 one cut to its /64 (one phone, or one sender, holds
//      a whole /64). No address is stored, and another day gives an unrelated k.
//   2. one batch: the group (crash_groups: total, last seen, the highest versionCode; a FIXED group
//      reported from its fixed_in or a later versionCode is NEW again with back = 1), the day's
//      count per versionCode (crash_hits) and a sample (crash_samples) when the group has fewer than
//      `samples` and none in the last sample_gap_h hours.
// Many phones behind one carrier's IPv4 address share its ip_day, so the counts are lower bounds.
import { HttpError, fail, ok, parseJson, readBody } from '../../src/http.js';
import { b64decode, isInt, istDate, toHex, utf8 } from '../../src/util.js';
import { netOf } from '../../src/iphash.js';
import { cut, scrub, scrubCode } from './scrub.js';

export const DIAG_PATH = '/v1/diag';
export const DIAG_BODY = 8192; // bytes of one report
export const RETRY_H = 24; // a 5xx tells the phone to wait this many hours at least

export const KINDS = Object.freeze(['exception', 'crash', 'native', 'anr', 'oom', 'killed', 'start_fail']);

// THE CAPS' code defaults (public: a phone meets them as a plain {kept: false}). The optional Worker
// secret DIAG_RULES (JSON with any of these keys) replaces them, each key on its own: a value that is
// not an integer in its range keeps the default.
//   ip_day        reports kept per address (IPv6: per /64) and IST day
//   day_max       reports kept per IST day for the whole game (0: none kept)
//   samples       whole reports kept per group (crash_samples)
//   sample_gap_h  hours at least between two samples of a group
//   code_max      the newest versionCode given out: the newest line of ../../../tools/version_codes.txt
//                 (../../../tools/qa/release_codes.py add writes both, a test compares them);
//                 DIAG_RULES can only raise it (a forgotten lower one would refuse a new release)
const CODE_MAX = 1000000;
const NEWEST = 31;
export const RULES = Object.freeze({ ip_day: 10, day_max: 1000, samples: 5, sample_gap_h: 24, code_max: NEWEST });
export const RULE_RANGES = Object.freeze({
  ip_day: [0, 1000], day_max: [0, 100000], samples: [0, 50], sample_gap_h: [0, 720], code_max: [NEWEST, CODE_MAX],
});

const HOUR = 3600000;
const LABEL = 'wa-diag/ip-day/v1';
// DIAG_IP_KEY: 32 bytes in base64, 43 characters and the padding "=" (or none); URL-safe too
const KEY_RE = /^[A-Za-z0-9+/_-]{43}=?$/;

const VER_RE = /^\d{1,3}(?:\.\d{1,3}){1,3}$/;
const MODEL_RE = /^[A-Za-z0-9 ._()+-]*$/;
const SCENE_RE = /^[A-Za-z0-9_]*$/;
const HASH_RE = /^[0-9a-f]{16}$/;

const bad = (field) => new HttpError(400, 'bad', { field });

// A string of at most max characters (code points), or null.
function textOf(v, max) {
  if (typeof v !== 'string' || v.length > max * 2) return null;
  return v.length <= max || [...v].length <= max ? v : null;
}

// An array of at most n such strings, or null (missing: []).
function listOf(v, n, max) {
  if (v === undefined) return [];
  if (!Array.isArray(v) || v.length > n) return null;
  const out = v.map((x) => textOf(x, max));
  return out.includes(null) ? null : out;
}

// A frame that is an exception's line, not a place in the code (audit D5): "Type: message",
// "Caused by: ...", "---> Inner: ...", "--- End of ... ---", "Rethrow as ...". Its message can hold
// anything (a name, a number the player typed) and frames get only the code rules of the scrub
// (scrubCode), so such a frame is dropped, never stored. Type: a name as Java, Kotlin and C# write
// one, its parts joined by "." (and by "$" for an inner class:
// android.view.WindowManager$BadTokenException), with C#'s ` + < > [ ] , of generic and nested
// types. Its characters are Java's (Character.isJavaIdentifierStart and isJavaIdentifierPart),
// which take in Kotlin's and C#'s: it starts with a letter of any script (L), a letter number (Nl),
// a currency sign (Sc: "$" among them) or a connector (Pc: "_"), and may go on with those, digits
// (Nd), combining marks (Mn, Mc) and format characters (Cf).
const EXCEPTION_LINE =
  /^\s*(?:-{2,}|Caused by\b|Rethrow as\b|[\p{L}\p{Nl}\p{Sc}\p{Pc}][\p{L}\p{Nl}\p{Sc}\p{Pc}\p{Nd}\p{Mn}\p{Mc}\p{Cf}.`+<>[\],]*:(?:\s|$))/u;
export const isExceptionLine = (s) => EXCEPTION_LINE.test(s);

// The report a body holds, its strings scrubbed and cut to their sizes again (a mark can be a
// little longer than what it stands for), or 400 "bad" {field}: the first field that is wrong.
//   v 1; app "unity"; ver "1.15.0" (2 to 4 numbers); code the versionCode 1..1000000; os <= 24;
//   api the Android SDK level 0..99; model <= 40 of A-Z a-z 0-9 space . _ ( ) + -; gfx <= 24; mem
//   MB 0..65536; scene <= 32 of A-Z a-z 0-9 _; kind (KINDS); hash 16 hex; type <= 80; frames <= 5
//   strings <= 160 (an exception's line among them is dropped: isExceptionLine); log <= 50 strings
//   <= 200; at the phone's ms; count 1..1000 (the phone sends one
//   report a day per hash, counting its repeats); reason <= 200 (optional).
export function reportOf(b) {
  if (b.v !== 1) throw bad('v');
  if (b.app !== 'unity') throw bad('app');
  if (typeof b.ver !== 'string' || !VER_RE.test(b.ver)) throw bad('ver');
  if (!isInt(b.code, 1, CODE_MAX)) throw bad('code');
  const os = textOf(b.os, 24);
  if (os === null) throw bad('os');
  if (!isInt(b.api, 0, 99)) throw bad('api');
  const model = textOf(b.model, 40);
  if (model === null || !MODEL_RE.test(model)) throw bad('model');
  const gfx = textOf(b.gfx, 24);
  if (gfx === null) throw bad('gfx');
  if (!isInt(b.mem, 0, 65536)) throw bad('mem');
  const scene = textOf(b.scene, 32);
  if (scene === null || !SCENE_RE.test(scene)) throw bad('scene');
  if (!KINDS.includes(b.kind)) throw bad('kind');
  if (typeof b.hash !== 'string' || !HASH_RE.test(b.hash)) throw bad('hash');
  const type = textOf(b.type, 80);
  if (type === null) throw bad('type');
  const frames = listOf(b.frames, 5, 160);
  if (frames === null) throw bad('frames');
  const log = listOf(b.log, 50, 200);
  if (log === null) throw bad('log');
  if (!isInt(b.at, 0, Number.MAX_SAFE_INTEGER)) throw bad('at');
  if (!isInt(b.count, 1, 1000)) throw bad('count');
  const reason = b.reason === undefined ? '' : textOf(b.reason, 200);
  if (reason === null) throw bad('reason');
  const code = (s, max) => cut(scrubCode(s), max);
  const all = (s, max) => cut(scrub(s), max);
  const f = frames.filter((s) => !isExceptionLine(s)).map((s) => code(s, 160));
  return {
    ver: b.ver, code: b.code, os: all(os, 24), api: b.api, model: code(model, 40), gfx: all(gfx, 24), mem: b.mem,
    scene: code(scene, 32), kind: b.kind, hash: b.hash, type: code(type, 80), frames: f, top: f[0] ?? '',
    log: log.map((s) => all(s, 200)), at: b.at, count: b.count, reason: all(reason, 200),
  };
}

// The Worker's answers: every 5xx carries retry_h.
function answerFail(e, now) {
  const extra = e.status >= 500 ? { ...(e.extra || {}), retry_h: RETRY_H } : e.extra;
  return fail(e.status, e.code, extra, now);
}

// fetch: POST /v1/diag; every other path 404, another method 405.
export async function handle(req, env, now) {
  try {
    if (new URL(req.url).pathname !== DIAG_PATH) throw new HttpError(404, 'route');
    if (req.method !== 'POST') throw new HttpError(405, 'method');
    const len = req.headers.get('content-length');
    if (len !== null && !(/^\d{1,9}$/.test(len) && Number(len) <= DIAG_BODY)) throw new HttpError(413, 'big');
    return await diag(req, env, now);
  } catch (e) {
    if (e instanceof HttpError) return answerFail(e, now);
    // (never the report or the request: nothing of a phone reaches the log)
    console.error('wa-diag: internal error:', e && e.message ? e.message : String(e));
    return answerFail(new HttpError(500, 'server'), now);
  }
}

// ---- the isolate's memory (forgetIsolate() empties it: tests) ---------------------------------
let fullDay = ''; // the IST day this isolate found day_max reached: until it ends, no D1 query
let keyCache = null; // {text, key, why}: the HMAC key imported from that DIAG_IP_KEY text
let rulesCache = null; // {text, rules}
const warned = new Set(); // what the log has said once already

export function forgetIsolate() {
  fullDay = '';
  keyCache = null;
  rulesCache = null;
  warned.clear();
}

function warnOnce(line) {
  if (warned.has(line)) return;
  warned.add(line);
  console.warn(line);
}

// The caps: RULES, with the keys of the secret DIAG_RULES that are integers in their ranges.
export function rulesOf(env) {
  const text = env?.DIAG_RULES;
  if (rulesCache && rulesCache.text === text) return rulesCache.rules;
  const rules = { ...RULES };
  if (text !== undefined && text !== null && String(text).trim() !== '') {
    let v = null;
    try {
      v = JSON.parse(String(text));
    } catch {
      v = null;
    }
    if (v === null || typeof v !== 'object' || Array.isArray(v)) {
      warnOnce('wa-diag: DIAG_RULES is not a JSON object: the code defaults apply');
    } else {
      for (const [k, [lo, hi]] of Object.entries(RULE_RANGES)) {
        if (v[k] === undefined) continue;
        // (the key's name only: a value of the secret never reaches the log)
        if (isInt(v[k], lo, hi)) rules[k] = v[k];
        else warnOnce(`wa-diag: DIAG_RULES.${k} is not an integer from ${lo} to ${hi}: its default applies`);
      }
    }
  }
  rulesCache = { text, rules: Object.freeze(rules) };
  return rulesCache.rules;
}

// The HMAC key of env.DIAG_IP_KEY, or why there is none.
async function keyOf(env) {
  const text = env?.DIAG_IP_KEY;
  if (keyCache && keyCache.text === text) return keyCache;
  const t = String(text ?? '').trim();
  let key = null;
  let why = t ? 'DIAG_IP_KEY is not 32 bytes in base64' : 'DIAG_IP_KEY is not set';
  if (KEY_RE.test(t)) {
    const raw = b64decode(`${t.replace(/=$/, '').replaceAll('-', '+').replaceAll('_', '/')}=`);
    if (raw && raw.length === 32) {
      key = await crypto.subtle.importKey('raw', raw, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
      why = '';
    }
  }
  keyCache = { text, key, why };
  return keyCache;
}

// The address a day key counts: wa-api's own rule (src/iphash.js netOf: one IPv6 helper for both
// Workers) on the address trimmed and in lower case: an IPv4 one as it is; an IPv6 one by its /64
// (the first four groups of the expanded address, a zone id ignored), and one that maps an IPv4
// address (::ffff:a.b.c.d) as that IPv4 one. Anything else (never from Cloudflare) as it is, cut
// to 64 characters.
export function addressOf(ip) {
  return netOf(String(ip ?? '').trim().toLowerCase()).slice(0, 64);
}

// A request's random tag: an integer below 2^53.
function tagOf() {
  const [hi, lo] = crypto.getRandomValues(new Uint32Array(2));
  return (hi & 0x1fffff) * 0x100000000 + lo;
}

// k of an address on the IST day `day` (64 hex).
async function dayKey(key, day, ip) {
  return toHex(await crypto.subtle.sign('HMAC', key, utf8(`${LABEL}|${day}|${addressOf(ip)}`)));
}

// (query 1) the two counters: the day's row; the address's row, taking the request's tag, while the
// day is under day_max and the address under ip_day; the day's counter where that tag is; the day's
// count (to tell a full day from an address at its cap)
const DAY_ROW = 'INSERT INTO diag_days (day, n) VALUES (?1, 0) ON CONFLICT (day) DO NOTHING';
const IP_SLOT =
  'INSERT INTO diag_ips (k, day, n, tag) SELECT ?1, ?2, 1, ?5 FROM diag_days WHERE day = ?2 AND n < ?3 AND ?4 > 0 ' +
  'ON CONFLICT (k) DO UPDATE SET n = diag_ips.n + 1, tag = excluded.tag WHERE diag_ips.n < ?4';
const DAY_SLOT = 'UPDATE diag_days SET n = n + 1 WHERE day = ?2 AND n < ?3 AND (SELECT tag FROM diag_ips WHERE k = ?1) = ?5 RETURNING n';
const DAY_NOW = 'SELECT n FROM diag_days WHERE day = ?1';
// (query 2) the group, its count of the day and versionCode, a sample
const GROUP_ROW =
  'INSERT INTO crash_groups (hash, kind, type, top, first_at, last_at, total, first_code, last_code) ' +
  'VALUES (?1, ?2, ?3, ?4, ?5, ?5, ?6, ?7, ?7) ON CONFLICT (hash) DO UPDATE SET ' +
  'total = total + excluded.total, last_at = max(last_at, excluded.last_at), ' +
  'last_code = max(last_code, excluded.last_code), ' +
  "back = CASE WHEN state = 'fixed' AND excluded.last_code >= fixed_in THEN 1 ELSE back END, " +
  "state = CASE WHEN state = 'fixed' AND excluded.last_code >= fixed_in THEN 'new' ELSE state END";
const HIT_ROW =
  'INSERT INTO crash_hits (hash, day, code, n) VALUES (?1, ?2, ?3, ?4) ' +
  'ON CONFLICT (hash, day, code) DO UPDATE SET n = n + excluded.n';
const SAMPLE_ROW =
  'INSERT INTO crash_samples (hash, at, got, code, ver, os, api, model, gfx, mem, scene, frames, log, reason) ' +
  'SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14 ' +
  'WHERE (SELECT count(*) FROM crash_samples WHERE hash = ?1) < ?15 ' +
  'AND NOT EXISTS (SELECT 1 FROM crash_samples WHERE hash = ?1 AND got > ?3 - ?16)';

async function diag(req, env, now) {
  const r = reportOf(parseJson(await readBody(req, DIAG_BODY)));
  const { key, why } = await keyOf(env);
  if (!key || !env.DIAG) {
    // (fails closed: without the key the caps cannot count, so nothing is stored; the phone keeps it)
    warnOnce(`wa-diag: ${key ? 'the D1 binding DIAG is missing' : why}: every report is refused with 503 until it is (README.txt DEPLOY)`);
    throw new HttpError(503, 'off');
  }
  const rules = rulesOf(env);
  if (r.code > rules.code_max) {
    warnOnce(`wa-diag: a report from a versionCode above code_max (${rules.code_max}) was refused with 503: a new release? raise it (README.txt DEPLOY)`);
    throw new HttpError(503, 'code');
  }
  const day = istDate(now);
  if (fullDay === day) return ok({ kept: false }, now);
  const db = env.DIAG;
  const k = await dayKey(key, day, req.headers.get('cf-connecting-ip'));

  const tag = tagOf();
  const [, , slot, count] = await db.batch([
    db.prepare(DAY_ROW).bind(day),
    db.prepare(IP_SLOT).bind(k, day, rules.day_max, rules.ip_day, tag),
    db.prepare(DAY_SLOT).bind(k, day, rules.day_max, rules.ip_day, tag),
    db.prepare(DAY_NOW).bind(day),
  ]);
  if (slot.results.length === 0) {
    if (Number(count.results[0]?.n ?? 0) >= rules.day_max) fullDay = day;
    return ok({ kept: false }, now);
  }

  await db.batch([
    db.prepare(GROUP_ROW).bind(r.hash, r.kind, r.type, r.top, now, r.count, r.code),
    db.prepare(HIT_ROW).bind(r.hash, day, r.code, r.count),
    db.prepare(SAMPLE_ROW).bind(
      r.hash, r.at, now, r.code, r.ver, r.os, r.api, r.model, r.gfx, r.mem, r.scene,
      JSON.stringify(r.frames), JSON.stringify(r.log), r.reason, rules.samples, rules.sample_gap_h * HOUR,
    ),
  ]);
  return ok({ kept: true }, now);
}
