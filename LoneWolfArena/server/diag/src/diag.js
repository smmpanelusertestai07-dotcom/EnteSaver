// THE CRASH ENDPOINT, POST /v1/diag (README.txt): one crash report of the Unity game as JSON of at
// most DIAG_BODY bytes, UNSIGNED (a crash can come before an account exists; no account id is ever
// sent). Its fields are checked (anything else is dropped; one failing check: 400 "bad" {field})
// and every string is scrubbed again (scrub.js) before anything is stored.
//
// Answers, each JSON with now: 200 {kept: true} stored; 200 {kept: false} over a cap (the phone
// deletes it either way); 400 "bad"; 413 "big"; 404 "route"; 405 "method"; 503 "off" while the
// Worker secret DIAG_IP_KEY or the database is missing (fails closed: the phone keeps the report)
// and 500 "server": both with retry_h, the hours the phone waits at least before it sends again.
import { HttpError, fail, parseJson, readBody } from '../../src/http.js';
import { isInt } from '../../src/util.js';
import { cut, scrub, scrubCode } from './scrub.js';

export const DIAG_PATH = '/v1/diag';
export const DIAG_BODY = 8192; // bytes of one report
export const RETRY_H = 24; // a 5xx tells the phone to wait this many hours at least

export const KINDS = Object.freeze(['exception', 'crash', 'native', 'anr', 'oom', 'killed', 'start_fail']);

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

// The report a body holds, its strings scrubbed and cut to their sizes again (a mark can be a
// little longer than what it stands for), or 400 "bad" {field}: the first field that is wrong.
//   v 1; app "unity"; ver "1.15.0" (2 to 4 numbers); code the versionCode 1..1000000; os <= 24;
//   api the Android SDK level 0..99; model <= 40 of A-Z a-z 0-9 space . _ ( ) + -; gfx <= 24; mem
//   MB 0..65536; scene <= 32 of A-Z a-z 0-9 _; kind (KINDS); hash 16 hex; type <= 80; frames <= 5
//   strings <= 160; log <= 50 strings <= 200; at the phone's ms; count 1..1000 (the phone sends one
//   report a day per hash, counting its repeats); reason <= 200 (optional).
export function reportOf(b) {
  if (b.v !== 1) throw bad('v');
  if (b.app !== 'unity') throw bad('app');
  if (typeof b.ver !== 'string' || !VER_RE.test(b.ver)) throw bad('ver');
  if (!isInt(b.code, 1, 1000000)) throw bad('code');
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
  const f = frames.map((s) => code(s, 160));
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

// (the store, its caps and the address key come next: until then a good report is checked and
// refused like one sent while the store is off, so the phone keeps it)
async function diag(req) {
  reportOf(parseJson(await readBody(req, DIAG_BODY)));
  throw new HttpError(503, 'off');
}
