// THE NODE CHECK (PLAN 2.6, PLAN 7 kind 8): the game server's own WA1 verifier, run under node 22 on requests
// the Unity game made in C#. It imports the server's code from this repository by relative path
// (LoneWolfArena/server/src: auth.js, http.js, util.js, config.js), the same code wa-api runs: no npm install,
// no network, nothing sent anywhere.
//
//   node LoneWolfArena/Unity/Goldens/Server/check_wa1.mjs <requests.json>
//
// <requests.json> is written by Tests/Server/Wa1NodeCheckTests.cs:
//   {"requests": [{"name": "...", "method": "GET" | "POST", "url": "<base URL><path with query>",
//                  "headers": ["X-WA-Id: ...", "X-WA-Ts: ...", "X-WA-Sig: ...", ...], "body": "<text>",
//                  "pk": "<the phone's public key text>", "expect": "ok" | "<status> <code>"}, ...]}
// Each request is taken as the phone sends it (UnityHttp: POST for "POST" and GET else, each header line cut at
// its first ":" and trimmed, the body's UTF-8 bytes) and checked as the Worker checks it:
//   - src/index.js handle(): the signed path is the URL's pathname + search; a POST's body is read by
//     http.js readBody (4096 bytes at most) and its SHA-256 (hex) taken, the empty body's hash otherwise;
//   - POST /v1/hello as src/accounts.js hello(): the body parsed (parseJson), name / ver / pk checked, the id
//     the first 32 hex of the SHA-256 of the body's pk, keyFor, verifySig;
//   - any other call as src/auth.js authenticate(): authHeaders, the account's key (the request's "pk": the
//     account hello made for it, whose id is the SHA-256 of that text: else 401 "hello"), keyFor, verifySig
//     over signedText.
// The database steps after the signature (the ts newer than the last one, the rate limit) are not WA1's and
// are not run. Prints one line per request and a last line "check_wa1: <n> of <m> as expected"; exit 0 when
// every request came out as its "expect" says, 1 otherwise, 2 when the file cannot be read.
import { readFileSync } from 'node:fs';
import { authHeaders, keyFor, signedText, verifySig } from '../../../server/src/auth.js';
import { PK_MAX } from '../../../server/src/config.js';
import { HttpError, bad, parseJson, readBody } from '../../../server/src/http.js';
import { EMPTY_SHA256, cleanText, isInt, sha256Hex } from '../../../server/src/util.js';

const utf8 = new TextEncoder();

// The request as it reaches the Worker: UnityHttp's method rule, header lines and body bytes.
function asSent(r) {
  const method = r.method === 'POST' ? 'POST' : 'GET';
  const headers = new Headers();
  for (const line of r.headers) {
    const colon = line.indexOf(':');
    if (colon <= 0) throw new Error(`a header line is not "Name: value": ${JSON.stringify(line)}`);
    headers.append(line.slice(0, colon).trim(), line.slice(colon + 1).trim());
  }
  const body = method === 'POST' && r.body.length > 0 ? utf8.encode(r.body) : undefined;
  return new Request(r.url, { method, headers, body });
}

// What the server answers this request's signature: "ok", or the HttpError's "<status> <code>".
async function verdict(r) {
  const req = asSent(r);
  // src/index.js handle(): what the client signed is the path with its query string
  const url = new URL(req.url);
  const cx = { req, method: req.method, pathq: url.pathname + url.search, raw: new Uint8Array(0), bodyHash: EMPTY_SHA256 };
  try {
    if (cx.method !== 'GET') {
      cx.raw = await readBody(req);
      if (cx.raw.length > 0) cx.bodyHash = await sha256Hex(cx.raw);
    }
    if (url.pathname.endsWith('/v1/hello')) {
      // src/accounts.js hello(), up to the signature
      const b = parseJson(cx.raw);
      const name = cleanText(b.name, 1, 16);
      const ver = b.ver === undefined ? '' : isInt(b.ver, 0, 1e9) ? String(b.ver) : cleanText(b.ver, 0, 24);
      if (typeof b.pk !== 'string' || b.pk.length > PK_MAX || name === null || ver === null) throw bad();
      const h = authHeaders(cx.req);
      const id = (await sha256Hex(b.pk)).slice(0, 32);
      if (id !== h.id) throw new HttpError(401, 'sig');
      const key = await keyFor(id, b.pk);
      if (!key) throw bad();
      if (!(await verifySig(key, signedText(cx, h.tsText), h.sig))) throw new HttpError(401, 'sig');
      return 'ok';
    }
    // src/auth.js authenticate(), with the account row hello made for this key (accounts.pk)
    const h = authHeaders(cx.req);
    if ((await sha256Hex(r.pk)).slice(0, 32) !== h.id) throw new HttpError(401, 'hello');
    const key = await keyFor(h.id, r.pk);
    if (!key || !(await verifySig(key, signedText(cx, h.tsText), h.sig))) throw new HttpError(401, 'sig');
    return 'ok';
  } catch (e) {
    if (e instanceof HttpError) return `${e.status} ${e.code}`;
    throw e;
  }
}

async function main() {
  if (process.argv.length !== 3) {
    console.error('usage: node check_wa1.mjs <requests.json>');
    return 2;
  }
  let requests;
  try {
    requests = JSON.parse(readFileSync(process.argv[2], 'utf8')).requests;
    if (!Array.isArray(requests) || requests.length === 0) throw new Error('no "requests" list');
  } catch (e) {
    console.error(`check_wa1: cannot read ${process.argv[2]}: ${e.message}`);
    return 2;
  }
  let good = 0;
  for (const r of requests) {
    let got;
    try {
      got = await verdict(r);
    } catch (e) {
      got = `not a request: ${e.message}`;
    }
    const as = got === r.expect;
    if (as) good++;
    console.log(`${as ? 'as expected' : 'NOT AS EXPECTED'}: ${r.name}: ${got}${as ? '' : ` (expected ${r.expect})`}`);
  }
  console.log(`check_wa1: ${good} of ${requests.length} as expected`);
  return good === requests.length ? 0 : 1;
}

process.exitCode = await main();
