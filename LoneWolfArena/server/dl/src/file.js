// The APK: /<TOKEN>/<name>, streamed from its KV parts, whole or one byte range (a download that
// broke off on a slow mobile network resumes where it stopped, also in the middle of a part).
//
//   GET / HEAD                  200, the whole file (Content-Length, ETag = "<sha256>", Last-Modified)
//   Range: bytes=a-b, a-, -n    206 with Content-Range (b past the end: up to the end; -n: the last
//                               n bytes, all of them when n is larger than the file)
//   a range starting at or past the end, or "-0"
//                               416 with Content-Range: bytes */<size>
//   a Range that cannot be read (another unit, several ranges, b before a, junk)
//                               ignored: 200 with the whole file (RFC 9110 14.2)
//   If-Match that is neither "*" nor the ETag (strong comparison; Android's download manager
//   resumes with it)            412: the build changed since the first part was fetched
//   If-None-Match with the ETag  304
//   If-Range not the ETag or Last-Modified (the build changed since the first part was fetched)
//                               the Range is ignored: 200 with the whole new file
// So a resume that names its build (If-Range or If-Match) never gets the bytes of another build.
// One with no validator at all (some download managers) gets the bytes of the file that has its
// name now: pack.sh never gives the name of the current or the previous build another APK.
// Any other name (an old link, or DOWNLOAD on a page opened before a publish or a rollback): 302 to
// the current build's file, so a download saves the current APK under its own name (never the
// page); a download manager resuming an old build (Range) gets 404.
import { BARE_CSP, HEADERS, notFound, respond } from './http.js';
import { partKey } from './build.js';
import { counted } from './count.js';

// A part that is not there or not the size the manifest says: the operator's to fix (pack.sh).
class PartError extends Error {}

// One range of a Range header, checked against size: null (no Range, or one to ignore: send the
// whole file), {start, end} (inclusive), or 'none' (it cannot be satisfied: 416).
export function rangeOf(header, size) {
  if (header === null || header === undefined) return null;
  const m = /^\s*bytes\s*=\s*([0-9]*)\s*-\s*([0-9]*)\s*$/i.exec(header);
  if (!m) return null;
  const [, a, b] = m;
  if (a === '' && b === '') return null;
  if (a === '') {
    const n = Number(b);
    if (n === 0) return 'none';
    return { start: Math.max(0, size - n), end: size - 1 };
  }
  const start = Number(a);
  if (b !== '' && Number(b) < start) return null;
  if (start >= size) return 'none';
  return { start, end: b === '' ? size - 1 : Math.min(Number(b), size - 1) };
}

const etagOf = (b) => `"${b.sha256}"`;

// If-Match: none, or "*" or the ETag in its list (strong comparison: a weak W/"..." never matches).
function matches(req, etag) {
  const h = req.headers.get('if-match');
  if (h === null) return true;
  return h.split(',').some((t) => {
    const v = t.trim();
    return v === '*' || v === etag;
  });
}

// If-None-Match: the ETag (also weak, W/"...") or "*" in its list.
function notModified(req, etag) {
  const h = req.headers.get('if-none-match');
  if (h === null) return false;
  return h.split(',').some((t) => {
    const v = t.trim();
    return v === '*' || v === etag || v === `W/${etag}`;
  });
}

export function fileHeaders(b) {
  const h = {
    ...HEADERS,
    'content-security-policy': BARE_CSP,
    'content-type': 'application/vnd.android.package-archive',
    'content-disposition': `attachment; filename="${b.name}"`,
    'cache-control': 'private, no-store, no-transform',
    'accept-ranges': 'bytes',
    etag: etagOf(b),
  };
  if (b.date) h['last-modified'] = new Date(b.date).toUTCString();
  return h;
}

const PIECE = 64 * 1024; // of a part that is cut, so many bytes at a time

// Bytes start..end (inclusive) of build b into a FixedLengthStream (so the answer carries its
// Content-Length). Whole parts are piped by the runtime itself (no script work per chunk, which
// would cost CPU for nothing); of a part cut by the range one small piece after another is read and
// only what belongs to the range is written, so a slow phone never keeps a whole part in memory.
// done: true once the last byte was handed over, false when the part was missing or the caller went
// away.
export function streamOf(env, b, start, end) {
  const { readable, writable } = new FixedLengthStream(end - start + 1);
  const done = (async () => {
    try {
      for (let i = Math.floor(start / b.psize); i <= Math.floor(end / b.psize); i++) {
        const first = i * b.psize; // the part's first byte in the file
        const bytes = Math.min(b.psize, b.size - first);
        const from = Math.max(start, first) - first;
        const to = Math.min(end, first + bytes - 1) - first; // inclusive
        if (from === 0 && to === bytes - 1) {
          const body = await env.KV.get(partKey(b, i), 'stream');
          if (!body) throw new PartError(`part ${i} of ${b.id} is missing`);
          await body.pipeTo(writable, { preventClose: true });
        } else {
          const body = await env.KV.get(partKey(b, i), 'stream');
          if (!body) throw new PartError(`part ${i} of ${b.id} is missing`);
          const r = body.getReader({ mode: 'byob' });
          const w = writable.getWriter();
          try {
            const wanted = to === bytes - 1 ? bytes : to; // (a range to the part's end reads on until the part ends)
            for (let at = 0; at <= wanted; ) {
              const { value, done: ended } = await r.read(new Uint8Array(PIECE));
              if (ended) {
                if (at === bytes) break;
                throw new PartError(`part ${i} of ${b.id} has ${at} bytes, not ${bytes}`);
              }
              const [a, z] = [Math.max(0, from - at), Math.min(value.length, to + 1 - at)];
              if (z > a) await w.write(value.subarray(a, z));
              at += value.length;
              if (at > bytes) throw new PartError(`part ${i} of ${b.id} has more than ${bytes} bytes`);
            }
          } finally {
            r.cancel().catch(() => {}); // (what is not wanted is not fetched)
            w.releaseLock();
          }
        }
      }
      await writable.close();
      return true;
    } catch (e) {
      // (a caller that went away is normal: nothing to log)
      if (e instanceof PartError) console.error('wa-dl:', e.message);
      try {
        await writable.abort(e);
      } catch {
        // already errored
      }
      return false;
    }
  })();
  return { readable, done };
}

// /<TOKEN>/<name> for GET and HEAD. m: the manifest (or null), token: for the redirect of an old name.
export async function serveFile(req, env, ctx, m, name, token, now) {
  const b = m?.cur;
  if (!b || name !== b.name) {
    if (req.headers.has('range') || !b) return notFound();
    // (Cache-Control no-store, as every answer of respond(): the next publish moves it)
    return respond(302, '', 'text/plain; charset=utf-8', { location: `/${token}/${b.name}` });
  }
  return sendFile(req, env, ctx, b, now, (what, at) => counted(env, b, what, at));
}

// Build b's file for GET and HEAD, by the rules above (also the test build's: src/test.js, and the
// public site's: ../../site/src/app.js). count(what, now): who counts it, what being 'started' or
// 'done'; false for nobody (a test download is never counted).
export function sendFile(req, env, ctx, b, now, count) {
  const headers = fileHeaders(b);
  // the conditions in the order of RFC 9110 13.2.2: If-Match, If-None-Match, then If-Range
  if (!matches(req, headers.etag)) {
    return respond(412, req.method === 'HEAD' ? null : 'The file has changed: download it again\n', 'text/plain; charset=utf-8', { etag: headers.etag });
  }
  if (notModified(req, headers.etag)) {
    const h = { ...headers };
    delete h['content-type'];
    delete h['content-disposition'];
    return new Response(null, { status: 304, headers: h });
  }
  let range = rangeOf(req.headers.get('range'), b.size);
  const ifRange = req.headers.get('if-range');
  if (range && ifRange !== null && ifRange.trim() !== headers.etag && ifRange.trim() !== headers['last-modified']) range = null;
  if (range === 'none') {
    return new Response(null, { status: 416, headers: { ...headers, 'content-range': `bytes */${b.size}` } });
  }
  const start = range ? range.start : 0;
  const end = range ? range.end : b.size - 1;
  const status = range ? 206 : 200;
  if (range) headers['content-range'] = `bytes ${start}-${end}/${b.size}`;
  if (req.method === 'HEAD') {
    // no body, and the Content-Length the GET would carry (workerd sends a HEAD answer's own
    // Content-Length: tools/check_local.mjs checks it there)
    return new Response(null, { status, headers: { ...headers, 'content-length': String(end - start + 1) } });
  }
  const s = streamOf(env, b, start, end);
  // A download is counted once when it starts (its first byte asked for: a resume or a second
  // connection is not a new download) and once when its last byte has gone out.
  const startsAt0 = start === 0;
  const reachesEnd = end === b.size - 1;
  if (count && startsAt0) ctx.waitUntil(count('started', now));
  ctx.waitUntil(
    s.done.then((ok) => (count && ok && reachesEnd ? count('done', Date.now()) : undefined)),
  );
  return new Response(s.readable, { status, headers });
}
